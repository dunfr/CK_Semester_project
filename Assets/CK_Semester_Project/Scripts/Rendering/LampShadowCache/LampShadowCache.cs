using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace CK.SemesterProject.Rendering
{
    // 램프(Point Light) 그림자맵을 매 프레임 다시 그리지 않고 저장해 두고 쓴다.
    //
    // - 움직이지 않는 배경의 그림자는 램프마다 한 번만 그려서 "저장본"에 둔다.
    // - 움직이는 것(캐릭터, 몬스터, 문, 엘리베이터)은 근처 램프에만 매 프레임 덧그린다.
    // - 셰이더와 머티리얼은 그대로다. URP가 그림자를 읽는 전역 값에 저장본을 넣어 준다.
    //
    // 플레이 모드와 빌드에서만 동작하고, 씬이나 에셋은 바꾸지 않는다.
    // 끄려면 실행 중 생기는 "LampShadowCache" 오브젝트의 이 컴포넌트를 끄거나,
    // 아예 안 쓰려면 아래 AutoCreate를 false로 바꾼다. 꺼지면 URP 기본 그림자로 돌아간다.
    [DefaultExecutionOrder(10000)]
    [DisallowMultipleComponent]
    public sealed class LampShadowCache : MonoBehaviour
    {
        // false로 바꾸면 자동으로 켜지지 않는다(URP 기본 그림자 사용).
        public const bool AutoCreate = false; // 2026-12-06: 화질 문제로 끔. 실시간 그림자 + FarAreaCuller 로 간다.

        // true면 평소엔 꺼 두고, FarAreaCuller가 정한 구역(캡슐방)에서만 켠다. AutoCreate가 false일 때만 의미가 있다.
        public const bool ZoneOnly = false; // 2026-12-06: 캡슐방 전용 캐시도 끔. 실시간 그림자 + 구역별 최적화로 간다.
        private static LampShadowCache _zoneInstance;

        /// <summary>구역 전용 모드에서 캐시를 켜고 끈다. 꺼지면 URP 기본 그림자로 돌아간다.</summary>
        public static void SetZoneActive(bool active)
        {
            if (_zoneInstance != null && _zoneInstance.enabled != active)
            {
                _zoneInstance.enabled = active;
            }
        }

        public static bool ZoneActive
        {
            get { return _zoneInstance != null && _zoneInstance.enabled; }
        }

        private const int AtlasWidth = 16384;       // 512 해상도 조각을 한 줄에 32개
        private const int MaxSlices = 256;          // URP 셰이더가 받는 그림자 조각 수 한도
        private const int FacesPerLamp = 6;
        private const int ChunkLamps = 40;          // 한 번의 컬링에서 다루는 램프 수
        private const int BackgroundBakesPerFrame = 2;
        // 한 프레임에 다시 그리는 저장본 수(화면 안 램프 포함). 예전 저장본이 있는 램프는 차례가 올 때까지 그것을 그대로 쓴다.
        private const int BakesPerFrame = 2;
        // 램프 그림자 한 면의 해상도. 256은 URP 기본과 같은 품질, 512는 두 배로 선명하다(VRAM 약 870MB).
        private const int LampResolution = 512;
        private const bool UseSplitIndex = true;

        public static LampShadowCache Instance { get; private set; }

        [Tooltip("이번 프레임에 저장본을 새로 그린 램프 수(확인용).")]
        public int lastBakedLamps;
        [Tooltip("이번 프레임에 움직이는 물체를 덧그린 램프 수(확인용).")]
        public int lastOverlayLamps;
        [Tooltip("이번 카메라에서 그림자를 쓰는 램프 수(확인용).")]
        public int lastSelectedLamps;
        [Tooltip("관리 중인 램프 수(확인용).")]
        public int lampCount;
        [Tooltip("움직이는 물체로 보는 렌더러 수(확인용).")]
        public int dynamicCount;

        [Tooltip("움직이는 물체가 카메라에서 이 거리(m) 안에 있으면, 그 물체를 비추는 램프의 그림자를 매 프레임 갱신합니다.")]
        public float nearDynamicDistance = 10f;
        [Tooltip("그보다 먼 물체의 그림자는 이 프레임 수마다 한 번씩 번갈아 갱신합니다. 1이면 전부 매 프레임.")]
        public int farOverlayInterval = 4;

        [System.NonSerialized] public double msSelect;
        [System.NonSerialized] public double msCull;
        [System.NonSerialized] public double msCasters;
        [System.NonSerialized] public double msBuild;
        [System.NonSerialized] public double msSubmit;
        private readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
        private Vector3 _cameraPosition;

        private sealed class Lamp
        {
            public Light light;
            public Transform transform;
            public UniversalAdditionalLightData data;
            public LightShadows originalShadows;
            public int resolution;
            public readonly Vector2Int[] offset = new Vector2Int[FacesPerLamp];
            public readonly Matrix4x4[] view = new Matrix4x4[FacesPerLamp];
            public readonly Matrix4x4[] proj = new Matrix4x4[FacesPerLamp];
            public readonly Matrix4x4[] worldToShadow = new Matrix4x4[FacesPerLamp];
            public bool baked;          // 저장본이 최신인가
            public bool hasCasters;     // 그림자를 만드는 물체가 있는가
            public bool hasData;        // 저장본이 한 번이라도 그려졌는가
            public int liveDirtyMask;   // 실제로 쓰는 판에서 움직이는 물체가 덧그려져 있는 면(비트)
            public int wantMask;        // 이번에 움직이는 물체를 덧그릴 면(비트)
            public Vector3 position;
            public float range;
            public Vector3 bakedPosition;
            public float bakedRange;
            public float bakedAt;       // 저장본을 그린 시각(Time.unscaledTime)
            public int sliceBase = -1;  // 이번 카메라에서의 첫 조각 번호
            public int cullIndex;
            public bool valid;
            public bool wantBake;
            public bool wantOverlay;
            public float score;
            public Vector4 bias;
            public float softParam;
            public float fovBias;
            public int slot;
        }

        private struct Tracked
        {
            public Renderer renderer;
            public Transform transform;
            public Bounds bounds;
            public bool on;
        }

        // 움직여서 저장본에서 빠진 메쉬. 한동안 멈춰 있으면 다시 저장본으로 돌려보낸다.
        private struct Moved
        {
            public Renderer renderer;
            public Transform transform;
            public float lastMove;
        }

        private const float SettleSeconds = 2f;
        private readonly List<Moved> _moved = new List<Moved>();

        private readonly List<Lamp> _lamps = new List<Lamp>();
        private readonly Dictionary<int, Lamp> _lampById = new Dictionary<int, Lamp>();
        private readonly List<Tracked> _tracked = new List<Tracked>();
        private readonly List<Renderer> _staticMarked = new List<Renderer>();
        private readonly List<Renderer> _dynamic = new List<Renderer>();
        private readonly List<Bounds> _dynamicBounds = new List<Bounds>();
        private readonly List<Lamp> _candidates = new List<Lamp>();
        private readonly List<Lamp> _selected = new List<Lamp>();
        private readonly List<Lamp> _work = new List<Lamp>();
        private readonly List<Lamp> _restore = new List<Lamp>();
        private readonly Plane[] _planes = new Plane[6];

        private RenderTexture _staticAtlas;
        private RenderTexture _liveAtlas;
        private int _atlasHeight;
        private Material _copyMaterial;
        private Camera _cullCamera;
        private GlobalsPass _pass;
        private bool _bakeAll;
        private bool _needRebuild;
        private float _nextDynamicScan;
        private float _nextLampScan;
        private float _assetSoftQuality = 3f;
        private bool _ready;

        private GlobalKeyword _kwAdditionalShadows;
        private GlobalKeyword _kwSoftShadows;
        private GlobalKeyword _kwCastingPunctual;

        private static readonly int IdShadowmap = Shader.PropertyToID("_AdditionalLightsShadowmapTexture");
        private static readonly int IdWorldToShadow = Shader.PropertyToID("_AdditionalLightsWorldToShadow");
        private static readonly int IdShadowParams = Shader.PropertyToID("_AdditionalShadowParams");
        private static readonly int IdShadowOffset0 = Shader.PropertyToID("_AdditionalShadowOffset0");
        private static readonly int IdShadowOffset1 = Shader.PropertyToID("_AdditionalShadowOffset1");
        private static readonly int IdShadowFade = Shader.PropertyToID("_AdditionalShadowFadeParams");
        private static readonly int IdShadowmapSize = Shader.PropertyToID("_AdditionalShadowmapSize");
        private static readonly int IdShadowBias = Shader.PropertyToID("_ShadowBias");
        private static readonly int IdLightPosition = Shader.PropertyToID("_LightPosition");
        private static readonly int IdCopySource = Shader.PropertyToID("_LampShadowCacheSource");
        private static readonly int IdCopyFar = Shader.PropertyToID("_LampShadowCacheFar");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
#pragma warning disable CS0162
            if ((!AutoCreate && !ZoneOnly) || Instance != null || _zoneInstance != null)
            {
                return;
            }
            if (!AutoCreate)
            {
                // 꺼진 채로 만들어 두고, 구역에 들어갈 때만 켠다.
                var zoneGo = new GameObject("LampShadowCache (구역 전용)");
                zoneGo.SetActive(false);
                DontDestroyOnLoad(zoneGo);
                _zoneInstance = zoneGo.AddComponent<LampShadowCache>();
                _zoneInstance.enabled = false;
                zoneGo.SetActive(true);
                return;
            }
#pragma warning restore CS0162
            if (FindFirstObjectByType<LampShadowCache>(FindObjectsInactive.Include) != null)
            {
                return;
            }
            var go = new GameObject("LampShadowCache");
            DontDestroyOnLoad(go);
            go.AddComponent<LampShadowCache>();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying)
            {
                return;
            }
            if (Instance != null && Instance != this)
            {
                enabled = false;
                return;
            }
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Shader shader = Resources.Load<Shader>("LampShadowCacheCopy");
            if (asset == null || shader == null || !asset.supportsAdditionalLightShadows)
            {
                Debug.LogWarning("[LampShadowCache] 사용할 수 없어 URP 기본 그림자를 씁니다.");
                enabled = false;
                return;
            }
            Instance = this;
            _kwAdditionalShadows = GlobalKeyword.Create("_ADDITIONAL_LIGHT_SHADOWS");
            _kwSoftShadows = GlobalKeyword.Create("_SHADOWS_SOFT");
            _kwCastingPunctual = GlobalKeyword.Create("_CASTING_PUNCTUAL_LIGHT_SHADOW");
            _copyMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _assetSoftQuality = ReadAssetSoftQuality(asset);

            var camGo = new GameObject("LampShadowCache Cull Camera") { hideFlags = HideFlags.HideAndDontSave };
            _cullCamera = camGo.AddComponent<Camera>();
            _cullCamera.enabled = false;
            _cullCamera.orthographic = true;
            _cullCamera.cullingMask = ~0;

            _pass = new GlobalsPass(this);
            _needRebuild = true;
            _ready = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnDisable()
        {
            if (!_ready)
            {
                return;
            }
            _ready = false;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            ReleaseLamps();
            ReleaseStaticMarks();
            ReleaseAtlas();
            if (_copyMaterial != null)
            {
                Destroy(_copyMaterial);
            }
            if (_cullCamera != null)
            {
                Destroy(_cullCamera.gameObject);
            }
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _needRebuild = true;
        }

        private void OnSceneUnloaded(Scene scene)
        {
            _needRebuild = true;
        }

        private static float ReadAssetSoftQuality(UniversalRenderPipelineAsset asset)
        {
            try
            {
                PropertyInfo property = typeof(UniversalRenderPipelineAsset).GetProperty("softShadowQuality", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (property != null)
                {
                    return Mathf.Max((int)property.GetValue(asset), 1);
                }
            }
            catch (System.Exception)
            {
            }
            return 3f;
        }

        // ---------------------------------------------------------------- 준비

        private void ReleaseLamps()
        {
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.light != null)
                {
                    lamp.light.shadows = lamp.originalShadows;
                }
            }
            _lamps.Clear();
            _lampById.Clear();
        }

        private void ReleaseStaticMarks()
        {
            foreach (Renderer renderer in _staticMarked)
            {
                if (renderer != null)
                {
                    renderer.staticShadowCaster = false;
                }
            }
            _staticMarked.Clear();
            _tracked.Clear();
            _moved.Clear();
            _dynamic.Clear();
            _dynamicBounds.Clear();
        }

        private void ReleaseAtlas()
        {
            if (_staticAtlas != null)
            {
                _staticAtlas.Release();
                Destroy(_staticAtlas);
                _staticAtlas = null;
            }
            if (_liveAtlas != null)
            {
                _liveAtlas.Release();
                Destroy(_liveAtlas);
                _liveAtlas = null;
            }
        }

        private void Rebuild()
        {
            _needRebuild = false;
            ReleaseLamps();
            ReleaseStaticMarks();

            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!IsCacheable(light))
                {
                    continue;
                }
                var lamp = new Lamp
                {
                    light = light,
                    transform = light.transform,
                    data = light.GetComponent<UniversalAdditionalLightData>(),
                    originalShadows = light.shadows,
                };
                _lamps.Add(lamp);
            }
            // 큰 해상도 램프를 먼저 놓는다.
            foreach (Lamp lamp in _lamps)
            {
                lamp.resolution = LampResolution;
            }
            _lamps.Sort((a, b) => b.resolution.CompareTo(a.resolution));
            int x = 0;
            int y = 0;
            int rowHeight = 0;
            foreach (Lamp lamp in _lamps)
            {
                for (int f = 0; f < FacesPerLamp; f++)
                {
                    if (lamp.resolution != rowHeight || x + lamp.resolution > AtlasWidth)
                    {
                        y += rowHeight;
                        x = 0;
                        rowHeight = lamp.resolution;
                    }
                    lamp.offset[f] = new Vector2Int(x, y);
                    x += lamp.resolution;
                }
            }
            int height = Mathf.Max(y + rowHeight, 256);
            if (_staticAtlas == null || _atlasHeight != height)
            {
                ReleaseAtlas();
                _atlasHeight = height;
                _staticAtlas = CreateAtlas("LampShadowCache Static", height);
                _liveAtlas = CreateAtlas("LampShadowCache Live", height);
            }
            ClearAtlas(_staticAtlas);
            ClearAtlas(_liveAtlas);

            for (int i = 0; i < _lamps.Count; i++)
            {
                _lamps[i].slot = i;
            }
            foreach (Lamp lamp in _lamps)
            {
                SetupLampConstants(lamp, asset);
                lamp.light.shadows = LightShadows.None;
                _lampById[lamp.light.GetInstanceID()] = lamp;
            }
            lampCount = _lamps.Count;

            // 움직이지 않는 메쉬는 "정적 그림자" 표시를 해서 저장본에만 그리게 한다.
            foreach (MeshRenderer renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (renderer.shadowCastingMode == ShadowCastingMode.Off)
                {
                    continue;
                }
                if (!renderer.staticShadowCaster)
                {
                    renderer.staticShadowCaster = true;
                    _staticMarked.Add(renderer);
                }
                if (renderer.isPartOfStaticBatch)
                {
                    continue;
                }
                Transform t = renderer.transform;
                t.hasChanged = false;
                _tracked.Add(new Tracked
                {
                    renderer = renderer,
                    transform = t,
                    bounds = renderer.bounds,
                    on = renderer.enabled && renderer.gameObject.activeInHierarchy,
                });
            }
            ScanDynamic();
            _nextLampScan = Time.unscaledTime + 2f;
            _bakeAll = true;
        }

        private static bool IsCacheable(Light light)
        {
            return light != null
                && light.type == LightType.Point
                && light.shadows != LightShadows.None
                && light.shadowStrength > 0f
                && IsRealtime(light);
        }

        private static bool IsRealtime(Light light)
        {
#if UNITY_EDITOR
            return light.lightmapBakeType == LightmapBakeType.Realtime;
#else
            // Light.lightmapBakeType 은 에디터에만 있다. 빌드에서는 구운 결과를 보고 판단한다.
            LightBakingOutput baked = light.bakingOutput;
            return !baked.isBaked || baked.lightmapBakeType == LightmapBakeType.Realtime;
#endif
        }

        private RenderTexture CreateAtlas(string atlasName, int height)
        {
            var descriptor = new RenderTextureDescriptor(AtlasWidth, height, GraphicsFormat.None, GraphicsFormat.D16_UNorm)
            {
                shadowSamplingMode = ShadowSamplingMode.CompareDepths,
                msaaSamples = 1,
                useMipMap = false,
            };
            var texture = new RenderTexture(descriptor)
            {
                name = atlasName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
            return texture;
        }

        private static void ClearAtlas(RenderTexture atlas)
        {
            RenderTexture previous = RenderTexture.active;
            Graphics.SetRenderTarget(atlas);
            GL.Clear(true, false, Color.black, 1f);
            RenderTexture.active = previous;
        }

        // URP가 램프 하나에 쓰는 값(가장자리 여유각, 바이어스, 부드러운 그림자 단계)을 같은 식으로 구한다.
        private void SetupLampConstants(Lamp lamp, UniversalRenderPipelineAsset asset)
        {
            bool soft = lamp.originalShadows == LightShadows.Soft;
            int res = lamp.resolution;
            float fovBias = res <= 256 ? 2.03f : 1.00f;
            if (soft)
            {
                fovBias += res <= 256 ? 0.85f : 0.39f;
            }
            lamp.fovBias = fovBias;

            bool softSupported = asset != null && asset.supportsSoftShadows;
            SoftShadowQuality quality = lamp.data != null ? lamp.data.softShadowQuality : SoftShadowQuality.Medium;
            float resolved = quality == SoftShadowQuality.UsePipelineSettings ? _assetSoftQuality : Mathf.Max((int)quality, 1);
            lamp.softParam = softSupported && soft ? (lamp.data != null ? resolved : 1f) : 0f;
        }

        private void UpdateLampBias(Lamp lamp, UniversalRenderPipelineAsset asset)
        {
            bool pipelineBias = lamp.data == null || lamp.data.usePipelineSettings;
            float depth = pipelineBias ? asset.shadowDepthBias : lamp.light.shadowBias;
            float frustumSize = Mathf.Tan((90f + lamp.fovBias) * 0.5f * Mathf.Deg2Rad) * lamp.range;
            float texelSize = frustumSize / lamp.resolution;
            float depthBias = -depth * texelSize;
            if (asset.supportsSoftShadows && lamp.originalShadows == LightShadows.Soft)
            {
                SoftShadowQuality quality = lamp.data != null ? lamp.data.softShadowQuality : SoftShadowQuality.Medium;
                float kernel = 2.5f;
                switch (quality)
                {
                    case SoftShadowQuality.High: kernel = 3.5f; break;
                    case SoftShadowQuality.Medium: kernel = 2.5f; break;
                    case SoftShadowQuality.Low: kernel = 1.5f; break;
                }
                depthBias *= kernel;
            }
            lamp.bias = new Vector4(depthBias, 0f, (float)LightType.Point, 0f);
        }

        // ---------------------------------------------------------------- 매 프레임 추적

        private void LateUpdate()
        {
            if (!_ready)
            {
                return;
            }
            if (_needRebuild)
            {
                Rebuild();
            }
            float now = Time.unscaledTime;
            if (now >= _nextLampScan)
            {
                _nextLampScan = now + 2f;
                if (LampSetChanged())
                {
                    Rebuild();
                }
            }

            // 저장본에 들어간 메쉬가 움직이거나 켜지고 꺼지면, 근처 램프의 저장본을 다시 그리게 한다.
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                Tracked item = _tracked[i];
                if (item.renderer == null)
                {
                    if (item.on)
                    {
                        Invalidate(item.bounds);
                    }
                    RemoveTracked(i);
                    continue;
                }
                if (item.transform.hasChanged)
                {
                    item.transform.hasChanged = false;
                    item.renderer.staticShadowCaster = false;
                    _dynamic.Add(item.renderer);
                    _moved.Add(new Moved { renderer = item.renderer, transform = item.transform, lastMove = now });
                    if (item.on)
                    {
                        Invalidate(item.bounds);
                    }
                    RemoveTracked(i);
                    continue;
                }
                bool on = item.renderer.enabled && item.renderer.gameObject.activeInHierarchy;
                if (on != item.on)
                {
                    if (on)
                    {
                        item.bounds = item.renderer.bounds;
                    }
                    Invalidate(item.bounds);
                    item.on = on;
                    _tracked[i] = item;
                }
            }

            // 멈춘 지 오래된 메쉬(열린 문, 도착한 엘리베이터, 시작할 때 자리 잡은 물체)는 다시 저장본에 넣는다.
            for (int i = _moved.Count - 1; i >= 0; i--)
            {
                Moved item = _moved[i];
                if (item.renderer == null)
                {
                    _moved.RemoveAt(i);
                    continue;
                }
                if (item.transform.hasChanged)
                {
                    item.transform.hasChanged = false;
                    item.lastMove = now;
                    _moved[i] = item;
                    continue;
                }
                if (now - item.lastMove < SettleSeconds)
                {
                    continue;
                }
                item.renderer.staticShadowCaster = true;
                _dynamic.Remove(item.renderer);
                bool on = item.renderer.enabled && item.renderer.gameObject.activeInHierarchy;
                Bounds bounds = item.renderer.bounds;
                _tracked.Add(new Tracked { renderer = item.renderer, transform = item.transform, bounds = bounds, on = on });
                if (on)
                {
                    InvalidateAll(bounds);
                }
                _moved.RemoveAt(i);
            }

            if (now >= _nextDynamicScan)
            {
                ScanDynamic();
            }
            _dynamicBounds.Clear();
            for (int i = 0; i < _dynamic.Count; i++)
            {
                Renderer renderer = _dynamic[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }
                _dynamicBounds.Add(renderer.bounds);
            }
            dynamicCount = _dynamicBounds.Count;
        }

        private void RemoveTracked(int index)
        {
            int last = _tracked.Count - 1;
            _tracked[index] = _tracked[last];
            _tracked.RemoveAt(last);
        }

        private void ScanDynamic()
        {
            _nextDynamicScan = Time.unscaledTime + 1f;
            _dynamic.Clear();
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (renderer.staticShadowCaster || renderer.shadowCastingMode == ShadowCastingMode.Off)
                {
                    continue;
                }
                _dynamic.Add(renderer);
            }
        }

        private bool LampSetChanged()
        {
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.light == null)
                {
                    return true;
                }
            }
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (IsCacheable(light) && !_lampById.ContainsKey(light.GetInstanceID()))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>이 범위에 빛이 닿는 램프의 그림자 저장본을 다시 그리게 한다(배경을 껐다 켠 뒤 호출).</summary>
        public void InvalidateArea(Bounds bounds, float bakedSince)
        {
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.baked && lamp.bakedAt >= bakedSince && lamp.light != null
                    && bounds.SqrDistance(lamp.transform.position) < lamp.light.range * lamp.light.range)
                {
                    lamp.baked = false;
                }
            }
        }

        private void InvalidateAll(Bounds bounds)
        {
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.baked && lamp.light != null && bounds.SqrDistance(lamp.transform.position) < lamp.light.range * lamp.light.range)
                {
                    lamp.baked = false;
                }
            }
        }

        private void Invalidate(Bounds bounds)
        {
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.baked && bounds.SqrDistance(lamp.bakedPosition) < lamp.bakedRange * lamp.bakedRange)
                {
                    lamp.baked = false;
                }
            }
        }

        // ---------------------------------------------------------------- 카메라마다

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!_ready || _needRebuild || _staticAtlas == null)
            {
                return;
            }
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)
            {
                return;
            }
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
            {
                return;
            }
            if (!camera.TryGetComponent(out UniversalAdditionalCameraData cameraData))
            {
                cameraData = null;
            }
            // 카메라에 URP 추가 데이터가 없으면 URP도 기본 렌더러를 쓴다.
            ScriptableRenderer renderer = cameraData != null && camera.cameraType != CameraType.SceneView
                ? cameraData.scriptableRenderer
                : asset.scriptableRenderer;
            if (renderer == null)
            {
                return;
            }

            _watch.Restart();
            Select(camera, asset);
            msSelect = _watch.Elapsed.TotalMilliseconds;
            msCull = msCasters = msBuild = msSubmit = 0;
            Draw(context, asset);
            renderer.EnqueuePass(_pass);
        }

        // 이 카메라에서 그림자를 쓸 램프를 가까운 순서로 고른다(조각 256개 = 램프 42개 한도, URP와 같다).
        private void Select(Camera camera, UniversalRenderPipelineAsset asset)
        {
            GeometryUtility.CalculateFrustumPlanes(camera, _planes);
            Vector3 cameraPosition = camera.transform.position;
            _cameraPosition = cameraPosition;
            float shadowDistance = Mathf.Min(asset.shadowDistance, camera.farClipPlane);
            _candidates.Clear();
            _selected.Clear();
            foreach (Lamp lamp in _lamps)
            {
                lamp.sliceBase = -1;
                if (lamp.light == null || !lamp.light.isActiveAndEnabled)
                {
                    continue;
                }
                lamp.position = lamp.transform.position;
                lamp.range = lamp.light.range;
                if (lamp.baked && (lamp.position != lamp.bakedPosition || lamp.range != lamp.bakedRange))
                {
                    lamp.baked = false;
                }
                float distance = Vector3.Distance(cameraPosition, lamp.position);
                if (distance - lamp.range > shadowDistance)
                {
                    continue;
                }
                bool inside = true;
                for (int p = 0; p < 6; p++)
                {
                    if (_planes[p].GetDistanceToPoint(lamp.position) < -lamp.range)
                    {
                        inside = false;
                        break;
                    }
                }
                if (!inside)
                {
                    continue;
                }
                lamp.score = Mathf.Max(0f, distance - lamp.range) * 1000f + distance;
                _candidates.Add(lamp);
            }
            _candidates.Sort((a, b) => a.score.CompareTo(b.score));
            int slices = 0;
            foreach (Lamp lamp in _candidates)
            {
                if (slices + FacesPerLamp > MaxSlices)
                {
                    break;
                }
                lamp.sliceBase = slices;
                slices += FacesPerLamp;
                _selected.Add(lamp);
            }
            lastSelectedLamps = _selected.Count;
        }

        // 램프 범위 안의 움직이는 물체 중 카메라에 가장 가까운 것까지의 거리. 없으면 -1.
        private float NearestDynamicCaster(Lamp lamp)
        {
            float sqrRange = lamp.range * lamp.range;
            float nearest = -1f;
            int mask = 0;
            for (int i = 0; i < _dynamicBounds.Count; i++)
            {
                Bounds bounds = _dynamicBounds[i];
                if (bounds.SqrDistance(lamp.position) < sqrRange)
                {
                    float distance = Mathf.Sqrt(bounds.SqrDistance(_cameraPosition));
                    if (nearest < 0f || distance < nearest)
                    {
                        nearest = distance;
                    }
                    mask |= FaceMask(bounds.min - lamp.position, bounds.max - lamp.position);
                }
            }
            lamp.wantMask = mask;
            return nearest;
        }

        // 램프에서 본 상자가 6면(+X, -X, +Y, -Y, +Z, -Z) 중 어느 면에 걸치는지. 넉넉하게 잡는다.
        private static int FaceMask(Vector3 min, Vector3 max)
        {
            const float margin = 1.12f;
            int mask = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                int b = (axis + 1) % 3;
                int c = (axis + 2) % 3;
                float minAbsB = min[b] <= 0f && max[b] >= 0f ? 0f : Mathf.Min(Mathf.Abs(min[b]), Mathf.Abs(max[b]));
                float minAbsC = min[c] <= 0f && max[c] >= 0f ? 0f : Mathf.Min(Mathf.Abs(min[c]), Mathf.Abs(max[c]));
                float positive = max[axis];
                if (positive > 0f && minAbsB <= positive * margin && minAbsC <= positive * margin)
                {
                    mask |= 1 << (axis * 2);
                }
                float negative = -min[axis];
                if (negative > 0f && minAbsB <= negative * margin && minAbsC <= negative * margin)
                {
                    mask |= 1 << (axis * 2 + 1);
                }
            }
            return mask;
        }

        private void Draw(ScriptableRenderContext context, UniversalRenderPipelineAsset asset)
        {
            _work.Clear();
            _restore.Clear();
            foreach (Lamp lamp in _lamps)
            {
                lamp.wantBake = false;
                lamp.wantOverlay = false;
            }
            int baked = 0;
            int overlay = 0;
            int bakeBudget = _bakeAll ? int.MaxValue : BakesPerFrame;
            int interval = Mathf.Max(farOverlayInterval, 1);
            int frame = Time.frameCount;
            for (int s = 0; s < _selected.Count; s++)
            {
                Lamp lamp = _selected[s];
                // 저장본이 아예 없는 램프는 바로 그린다(안 그리면 그림자 없이 빛이 샌다). 나머지는 한 프레임에 몇 개씩만.
                if (!lamp.baked && (!lamp.hasData || baked < bakeBudget))
                {
                    lamp.wantBake = true;
                    baked++;
                }
                float nearest = NearestDynamicCaster(lamp);
                bool hasDynamic = nearest >= 0f && lamp.wantMask != 0;
                if (hasDynamic)
                {
                    // 가까운 물체는 매 프레임, 먼 물체는 번갈아 가며 갱신한다. 갱신하지 않는 프레임에는 지난 그림자가 그대로 남는다.
                    bool due = nearest <= nearDynamicDistance || (lamp.wantMask & ~lamp.liveDirtyMask) != 0 || lamp.wantBake || (frame + lamp.slot) % interval == 0;
                    if (due)
                    {
                        lamp.wantOverlay = true;
                        overlay++;
                    }
                }
                if (lamp.wantBake || lamp.wantOverlay)
                {
                    _work.Add(lamp);
                }
                else if (lamp.liveDirtyMask != 0 && !hasDynamic)
                {
                    _restore.Add(lamp);
                }
            }
            // 화면 밖 램프도 조금씩 미리 그려 둔다. 처음에는 전부 그린다.
            int budget = _bakeAll ? int.MaxValue : Mathf.Min(BackgroundBakesPerFrame, BakesPerFrame - baked);
            foreach (Lamp lamp in _lamps)
            {
                if (budget <= 0)
                {
                    break;
                }
                if (lamp.baked || lamp.wantBake || lamp.light == null || !lamp.light.isActiveAndEnabled)
                {
                    continue;
                }
                lamp.position = lamp.transform.position;
                lamp.range = lamp.light.range;
                lamp.wantBake = true;
                _work.Add(lamp);
                baked++;
                budget--;
            }
            _bakeAll = false;
            lastBakedLamps = baked;
            lastOverlayLamps = overlay;

            if (_work.Count == 0 && _restore.Count == 0)
            {
                return;
            }

            CommandBuffer cmd = CommandBufferPool.Get("Lamp Shadow Cache");
            cmd.SetGlobalFloat(IdCopyFar, SystemInfo.usesReversedZBuffer ? 0f : 1f);

            if (_restore.Count > 0)
            {
                cmd.SetRenderTarget(_liveAtlas, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
                cmd.SetGlobalTexture(IdCopySource, _staticAtlas);
                foreach (Lamp lamp in _restore)
                {
                    CopyFaces(cmd, lamp, lamp.liveDirtyMask);
                    lamp.liveDirtyMask = 0;
                }
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
            }

            for (int start = 0; start < _work.Count; start += ChunkLamps)
            {
                DrawChunk(context, cmd, asset, start, Mathf.Min(ChunkLamps, _work.Count - start));
            }
            CommandBufferPool.Release(cmd);
        }

        private void CopyFaces(CommandBuffer cmd, Lamp lamp, int mask)
        {
            for (int f = 0; f < FacesPerLamp; f++)
            {
                if ((mask & (1 << f)) == 0)
                {
                    continue;
                }
                cmd.SetViewport(new Rect(lamp.offset[f].x, lamp.offset[f].y, lamp.resolution, lamp.resolution));
                cmd.DrawProcedural(Matrix4x4.identity, _copyMaterial, 0, MeshTopology.Triangles, 3);
            }
        }

        private void ClearFaces(CommandBuffer cmd, Lamp lamp)
        {
            for (int f = 0; f < FacesPerLamp; f++)
            {
                cmd.SetViewport(new Rect(lamp.offset[f].x, lamp.offset[f].y, lamp.resolution, lamp.resolution));
                cmd.DrawProcedural(Matrix4x4.identity, _copyMaterial, 1, MeshTopology.Triangles, 3);
            }
        }

        private void DrawChunk(ScriptableRenderContext context, CommandBuffer cmd, UniversalRenderPipelineAsset asset, int start, int count)
        {
            // 1) 이 묶음의 램프만 잠깐 그림자를 켜고, 램프들을 감싸는 상자 카메라로 컬링한다.
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = start; i < start + count; i++)
            {
                Lamp lamp = _work[i];
                lamp.light.shadows = lamp.originalShadows;
                lamp.cullIndex = -1;
                lamp.valid = false;
                // 상자는 램프의 빛이 닿는 범위 전체를 덮어야 한다. 램프 위치만 감싸면 Unity가
                // "이 카메라에 그림자를 드리우지 못하는 물체"로 보고 캐릭터나 벽을 빼 버린다.
                Vector3 reach = Vector3.one * lamp.range;
                min = Vector3.Min(min, lamp.position - reach);
                max = Vector3.Max(max, lamp.position + reach);
            }
            Vector3 center = (min + max) * 0.5f;
            Vector3 extent = (max - min) * 0.5f + Vector3.one;
            Transform cullTransform = _cullCamera.transform;
            cullTransform.SetPositionAndRotation(new Vector3(center.x, max.y + 1f, center.z), Quaternion.LookRotation(Vector3.down, Vector3.forward));
            _cullCamera.orthographicSize = extent.z;
            _cullCamera.aspect = extent.x / extent.z;
            _cullCamera.nearClipPlane = 0.01f;
            _cullCamera.farClipPlane = extent.y * 2f + 2f;

            bool culled = _cullCamera.TryGetCullingParameters(out ScriptableCullingParameters parameters);
            if (!culled)
            {
                for (int i = start; i < start + count; i++)
                {
                    _work[i].light.shadows = LightShadows.None;
                }
                return;
            }
            parameters.cullingOptions |= CullingOptions.ShadowCasters;
            parameters.cullingOptions &= ~CullingOptions.OcclusionCull;
            parameters.shadowDistance = 100000f;
            parameters.maximumVisibleLights = 1024;
            double t0 = _watch.Elapsed.TotalMilliseconds;
            CullingResults cull = context.Cull(ref parameters);
            msCull += _watch.Elapsed.TotalMilliseconds - t0;
            t0 = _watch.Elapsed.TotalMilliseconds;

            NativeArray<VisibleLight> visible = cull.visibleLights;
            var splitBuffer = new NativeArray<ShadowSplitData>(Mathf.Max(visible.Length, 1) * FacesPerLamp, Allocator.Temp);
            var perLight = new NativeArray<LightShadowCasterCullingInfo>(visible.Length, Allocator.Temp);
            int splitOffset = 0;
            for (int v = 0; v < visible.Length; v++)
            {
                Light light = visible[v].light;
                if (light == null || !_lampById.TryGetValue(light.GetInstanceID(), out Lamp lamp))
                {
                    continue;
                }
                if (!(lamp.wantBake || lamp.wantOverlay) || lamp.cullIndex >= 0 || _work.IndexOf(lamp, start, count) < 0)
                {
                    continue;
                }
                bool ok = true;
                for (int f = 0; f < FacesPerLamp; f++)
                {
                    bool faceOk = cull.ComputePointShadowMatricesAndCullingPrimitives(v, (CubemapFace)f, lamp.fovBias, out Matrix4x4 view, out Matrix4x4 proj, out ShadowSplitData split);
                    // URP와 같은 보정: 점광원 뷰 행렬의 둘째 행 부호를 뒤집는다.
                    view.m10 = -view.m10;
                    view.m11 = -view.m11;
                    view.m12 = -view.m12;
                    view.m13 = -view.m13;
                    lamp.view[f] = view;
                    lamp.proj[f] = proj;
                    splitBuffer[splitOffset + f] = split;
                    ok &= faceOk;
                }
                perLight[v] = new LightShadowCasterCullingInfo
                {
                    splitRange = new RangeInt(splitOffset, FacesPerLamp),
                    projectionType = BatchCullingProjectionType.Perspective,
                };
                splitOffset += FacesPerLamp;
                lamp.cullIndex = v;
                lamp.valid = ok;
            }
            context.CullShadowCasters(cull, new ShadowCastersCullingInfos
            {
                splitBuffer = splitBuffer.GetSubArray(0, splitOffset),
                perLightInfos = perLight,
            });
            // 그림자를 만들 물체가 없는 램프는 그리지 않는다(그리면 Unity가 오류를 낸다).
            for (int i = start; i < start + count; i++)
            {
                Lamp lamp = _work[i];
                if (lamp.cullIndex >= 0 && lamp.valid && !cull.GetShadowCasterBounds(lamp.cullIndex, out Bounds _))
                {
                    lamp.valid = false;
                }
            }
            msCasters += _watch.Elapsed.TotalMilliseconds - t0;
            t0 = _watch.Elapsed.TotalMilliseconds;

            // 2) 저장본: 배경(정적)만 그린다.
            bool anyBake = false;
            for (int i = start; i < start + count; i++)
            {
                anyBake |= _work[i].wantBake;
            }
            cmd.SetKeyword(_kwCastingPunctual, true);
            if (anyBake)
            {
                cmd.SetRenderTarget(_staticAtlas, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
                for (int i = start; i < start + count; i++)
                {
                    Lamp lamp = _work[i];
                    if (!lamp.wantBake)
                    {
                        continue;
                    }
                    ClearFaces(cmd, lamp);
                    lamp.bakedPosition = lamp.position;
                    lamp.bakedRange = lamp.range;
                    lamp.bakedAt = Time.unscaledTime;
                    lamp.baked = true;
                    lamp.hasData = true;
                    lamp.hasCasters = lamp.valid;
                    if (!lamp.valid)
                    {
                        continue;
                    }
                    UpdateLampBias(lamp, asset);
                    float invW = 1f / AtlasWidth;
                    float invH = 1f / _atlasHeight;
                    for (int f = 0; f < FacesPerLamp; f++)
                    {
                        Matrix4x4 slice = Matrix4x4.identity;
                        slice.m00 = lamp.resolution * invW;
                        slice.m11 = lamp.resolution * invH;
                        slice.m03 = lamp.offset[f].x * invW;
                        slice.m13 = lamp.offset[f].y * invH;
                        lamp.worldToShadow[f] = slice * ShadowTransform(lamp.proj[f], lamp.view[f]);
                    }
                    DrawFaces(context, cmd, cull, lamp, ShadowObjectsFilter.StaticOnly, 63);
                }
            }

            // 3) 실제로 쓰는 판: 저장본을 복사하고, 움직이는 것만 덧그린다.
            cmd.SetRenderTarget(_liveAtlas, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
            cmd.SetGlobalTexture(IdCopySource, _staticAtlas);
            for (int i = start; i < start + count; i++)
            {
                Lamp lamp = _work[i];
                bool overlay = lamp.wantOverlay && lamp.valid;
                int copyMask = lamp.wantBake ? 63 : lamp.liveDirtyMask | (overlay ? lamp.wantMask : 0);
                CopyFaces(cmd, lamp, copyMask);
                lamp.liveDirtyMask = 0;
            }
            for (int i = start; i < start + count; i++)
            {
                Lamp lamp = _work[i];
                if (!lamp.wantOverlay || !lamp.valid)
                {
                    continue;
                }
                DrawFaces(context, cmd, cull, lamp, ShadowObjectsFilter.DynamicOnly, lamp.wantMask);
                lamp.liveDirtyMask = lamp.wantMask;
            }
            cmd.SetKeyword(_kwCastingPunctual, false);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            msBuild += _watch.Elapsed.TotalMilliseconds - t0;
            t0 = _watch.Elapsed.TotalMilliseconds;
            context.Submit();
            msSubmit += _watch.Elapsed.TotalMilliseconds - t0;

            splitBuffer.Dispose();
            perLight.Dispose();
            for (int i = start; i < start + count; i++)
            {
                _work[i].light.shadows = LightShadows.None;
            }
        }

        private void DrawFaces(ScriptableRenderContext context, CommandBuffer cmd, CullingResults cull, Lamp lamp, ShadowObjectsFilter filter, int mask)
        {
            cmd.SetGlobalVector(IdShadowBias, lamp.bias);
            cmd.SetGlobalVector(IdLightPosition, new Vector4(lamp.position.x, lamp.position.y, lamp.position.z, 1f));
            for (int f = 0; f < FacesPerLamp; f++)
            {
                if ((mask & (1 << f)) == 0)
                {
                    continue;
                }
                var settings = new ShadowDrawingSettings(cull, lamp.cullIndex)
                {
                    useRenderingLayerMaskTest = true,
                    objectsFilter = filter,
                };
#pragma warning disable CS0162
                if (UseSplitIndex)
                {
                    settings.splitIndex = f;
                }
#pragma warning restore CS0162
                RendererList list = context.CreateShadowRendererList(ref settings);
                cmd.SetGlobalDepthBias(1f, 2.5f);
                cmd.SetViewport(new Rect(lamp.offset[f].x, lamp.offset[f].y, lamp.resolution, lamp.resolution));
                cmd.SetViewProjectionMatrices(lamp.view[f], lamp.proj[f]);
                cmd.DrawRendererList(list);
                cmd.DisableScissorRect();
                cmd.SetGlobalDepthBias(0f, 0f);
            }
        }

        private static Matrix4x4 ShadowTransform(Matrix4x4 proj, Matrix4x4 view)
        {
            if (SystemInfo.usesReversedZBuffer)
            {
                proj.m20 = -proj.m20;
                proj.m21 = -proj.m21;
                proj.m22 = -proj.m22;
                proj.m23 = -proj.m23;
            }
            Matrix4x4 worldToShadow = proj * view;
            Matrix4x4 scaleBias = Matrix4x4.identity;
            scaleBias.m00 = 0.5f;
            scaleBias.m11 = 0.5f;
            scaleBias.m22 = 0.5f;
            scaleBias.m03 = 0.5f;
            scaleBias.m23 = 0.5f;
            scaleBias.m13 = 0.5f;
            return scaleBias * worldToShadow;
        }

        // ---------------------------------------------------------------- URP에 값 넘기기

        // URP의 그림자 단계가 끝난 뒤, 램프 그림자를 읽는 전역 값을 저장본 것으로 바꾼다.
        private sealed class GlobalsPass : ScriptableRenderPass
        {
            private readonly LampShadowCache _owner;
            private readonly Vector4[] _params = new Vector4[MaxSlices];
            private readonly Matrix4x4[] _matrices = new Matrix4x4[MaxSlices];
            private Vector4 _fade;
            private bool _soft;

            private sealed class PassData
            {
                public GlobalsPass pass;
            }

            public GlobalsPass(LampShadowCache owner)
            {
                _owner = owner;
                renderPassEvent = RenderPassEvent.AfterRenderingShadows;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_owner == null || !_owner._ready || _owner._liveAtlas == null)
                {
                    return;
                }
                UniversalLightData lightData = frameData.Get<UniversalLightData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalShadowData shadowData = frameData.Get<UniversalShadowData>();

                for (int i = 0; i < MaxSlices; i++)
                {
                    _params[i] = new Vector4(0f, 0f, 0f, -1f);
                    _matrices[i] = Matrix4x4.identity;
                }
                NativeArray<VisibleLight> visible = lightData.visibleLights;
                int additionalIndex = 0;
                for (int v = 0; v < visible.Length; v++)
                {
                    if (v == lightData.mainLightIndex)
                    {
                        continue;
                    }
                    int index = additionalIndex++;
                    if (index >= MaxSlices)
                    {
                        break;
                    }
                    Light light = visible[v].light;
                    if (light == null)
                    {
                        continue;
                    }
                    if (_owner._lampById.TryGetValue(light.GetInstanceID(), out Lamp lamp))
                    {
                        bool use = lamp.sliceBase >= 0 && lamp.hasData && lamp.hasCasters;
                        _params[index] = new Vector4(light.shadowStrength, lamp.softParam, 1f, use ? lamp.sliceBase : -1f);
                        if (use)
                        {
                            for (int f = 0; f < FacesPerLamp; f++)
                            {
                                _matrices[lamp.sliceBase + f] = lamp.worldToShadow[f];
                            }
                        }
                    }
                    else
                    {
                        float type = visible[v].lightType == LightType.Point ? 1f : 0f;
                        _params[index] = new Vector4(light.shadowStrength, 0f, type, -1f);
                    }
                }

                float distance = cameraData.maxShadowDistance;
                GetFade(distance * distance, shadowData.mainLightShadowCascadeBorder, out float scale, out float bias);
                _fade = new Vector4(scale, bias, 0f, 0f);
                _soft = shadowData.supportsSoftShadows;

                using (var builder = renderGraph.AddUnsafePass<PassData>("Lamp Shadow Cache Globals", out var data))
                {
                    data.pass = this;
                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (PassData d, UnsafeGraphContext context) =>
                    {
                        CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                        d.pass.Apply(cmd);
                    });
                }
            }

            private void Apply(CommandBuffer cmd)
            {
                LampShadowCache owner = _owner;
                if (owner == null || owner._liveAtlas == null)
                {
                    return;
                }
                cmd.SetGlobalTexture(IdShadowmap, owner._liveAtlas);
                cmd.SetGlobalVectorArray(IdShadowParams, _params);
                cmd.SetGlobalMatrixArray(IdWorldToShadow, _matrices);
                cmd.SetGlobalVector(IdShadowFade, _fade);
                cmd.SetKeyword(owner._kwAdditionalShadows, true);
                if (_soft)
                {
                    cmd.SetKeyword(owner._kwSoftShadows, true);
                    float invW = 1f / AtlasWidth;
                    float invH = 1f / owner._atlasHeight;
                    cmd.SetGlobalVector(IdShadowOffset0, new Vector4(-invW * 0.5f, -invH * 0.5f, invW * 0.5f, -invH * 0.5f));
                    cmd.SetGlobalVector(IdShadowOffset1, new Vector4(-invW * 0.5f, invH * 0.5f, invW * 0.5f, invH * 0.5f));
                    cmd.SetGlobalVector(IdShadowmapSize, new Vector4(invW, invH, AtlasWidth, owner._atlasHeight));
                }
            }

            private static void GetFade(float fadeDistance, float border, out float scale, out float bias)
            {
                if (border < 0.0001f)
                {
                    const float multiplier = 1000f;
                    scale = multiplier;
                    bias = -fadeDistance * multiplier;
                    return;
                }
                border = 1f - border;
                border *= border;
                float near = border * fadeDistance;
                scale = 1f / (fadeDistance - near);
                bias = -near / (fadeDistance - near);
            }
        }
    }
}
