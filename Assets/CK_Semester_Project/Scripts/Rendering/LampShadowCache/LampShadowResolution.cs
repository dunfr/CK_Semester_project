using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 카메라에 가까운 램프일수록 그림자 해상도를 높게 준다. 플레이/빌드에서만 동작하고 씬 파일은 바꾸지 않는다.
    /// URP 는 램프 그림자를 아틀라스 한 장에 모아 그리는데, 넘치면 모든 램프를 같은 비율로 줄인다.
    /// 그래서 매 프레임 화면에 걸리는 램프를 거리순으로 세워, 아틀라스에 들어가는 만큼만 가까운 램프부터 High/Medium 을 준다.
    /// 끄려면 AutoCreate 를 false 로 바꾸거나, 플레이 중에 LampShadowResolution.Instance.enabled = false (원래 등급으로 돌아간다).
    /// </summary>
    [DefaultExecutionOrder(9100)]
    public sealed class LampShadowResolution : MonoBehaviour
    {
        public const bool AutoCreate = true;

        public static LampShadowResolution Instance { get; private set; }

        [Tooltip("아틀라스를 이 비율까지만 채운다. 1 이면 꽉 채운다.")]
        [Range(0.5f, 1f)] public float atlasFill = 0.95f;

        [Tooltip("High(가장 선명) 를 줄 수 있는 램프 수의 최대값입니다. 크게 두면 아틀라스가 허락하는 만큼 가까운 램프부터 High 가 된다.")]
        [Min(0)] public int maxHigh = 64;

        [Tooltip("이미 높은 등급인 램프는 이 거리(m)만큼 더 가깝게 쳐서, 순위가 비슷할 때 등급이 자꾸 바뀌지 않게 한다.")]
        [Min(0f)] public float keepBonus = 2f;

        [Tooltip("램프 목록을 다시 찾는 간격(초)입니다.")]
        [Min(0.2f)] public float rescanSeconds = 2f;

        // 디버그: 마지막 프레임 결과
        public int lastVisible;
        public int lastHigh;
        public int lastMedium;
        public float lastFill;

        private const int Low = 0;
        private const int Medium = 1;
        private const int High = 2;

        private static readonly FieldInfo TierField = typeof(UniversalAdditionalLightData).GetField(
            "m_AdditionalLightsShadowResolutionTier", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly List<Lamp> _lamps = new List<Lamp>();
        private readonly List<Lamp> _visible = new List<Lamp>();
        private readonly Plane[] _planes = new Plane[6];
        private float _nextScan;

        private sealed class Lamp
        {
            public Light light;
            public UniversalAdditionalLightData data;
            public int original;
            public int current;
            public float key;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!AutoCreate || Instance != null || TierField == null)
            {
                return;
            }
            var go = new GameObject("LampShadowResolution");
            DontDestroyOnLoad(go);
            go.AddComponent<LampShadowResolution>();
        }

        private void OnEnable()
        {
            Instance = this;
            _nextScan = 0f;
        }

        private void OnDisable()
        {
            foreach (Lamp lamp in _lamps)
            {
                SetTier(lamp, lamp.original);
            }
            _lamps.Clear();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Rescan()
        {
            var known = new HashSet<Light>();
            for (int i = _lamps.Count - 1; i >= 0; i--)
            {
                if (_lamps[i].light == null)
                {
                    _lamps.RemoveAt(i);
                    continue;
                }
                known.Add(_lamps[i].light);
            }
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (light.type != LightType.Point || known.Contains(light))
                {
                    continue;
                }
                if (!light.TryGetComponent(out UniversalAdditionalLightData data))
                {
                    continue;
                }
                int tier = data.additionalLightsShadowResolutionTier;
                if (tier == UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierCustom)
                {
                    continue; // 직접 해상도를 정한 램프는 건드리지 않는다.
                }
                _lamps.Add(new Lamp { light = light, data = data, original = tier, current = tier });
            }
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= _nextScan)
            {
                Rescan();
                _nextScan = Time.unscaledTime + rescanSeconds;
            }

            Camera camera = Camera.main;
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (camera == null || asset == null)
            {
                return;
            }

            GeometryUtility.CalculateFrustumPlanes(camera, _planes);
            Vector3 eye = camera.transform.position;
            _visible.Clear();
            foreach (Lamp lamp in _lamps)
            {
                Light light = lamp.light;
                if (light == null || !light.isActiveAndEnabled || light.shadows == LightShadows.None)
                {
                    continue;
                }
                Vector3 p = light.transform.position;
                float r = light.range;
                if (!GeometryUtility.TestPlanesAABB(_planes, new Bounds(p, new Vector3(r, r, r) * 2f)))
                {
                    continue;
                }
                float bonus = lamp.current == High ? keepBonus * 2f : lamp.current == Medium ? keepBonus : 0f;
                lamp.key = Vector3.Distance(eye, p) - bonus;
                _visible.Add(lamp);
            }
            _visible.Sort((a, b) => a.key.CompareTo(b.key));

            long atlas = asset.additionalLightsShadowmapResolution;
            long budget = (long)(atlas * atlas * atlasFill);
            long low = Cost(asset.additionalLightsShadowResolutionTierLow);
            long medium = Cost(asset.additionalLightsShadowResolutionTierMedium);
            long high = Cost(asset.additionalLightsShadowResolutionTierHigh);

            long used = low * _visible.Count;
            int highCount = 0;
            int mediumCount = 0;
            foreach (Lamp lamp in _visible)
            {
                int tier = Low;
                if (highCount < maxHigh && used - low + high <= budget)
                {
                    tier = High;
                    used += high - low;
                    highCount++;
                }
                else if (used - low + medium <= budget)
                {
                    tier = Medium;
                    used += medium - low;
                    mediumCount++;
                }
                SetTier(lamp, tier);
            }

            lastVisible = _visible.Count;
            lastHigh = highCount;
            lastMedium = mediumCount;
            lastFill = atlas > 0 ? (float)used / (atlas * atlas) : 0f;
        }

        // 포인트 라이트는 큐브 6면을 그린다.
        private static long Cost(int resolution)
        {
            return 6L * resolution * resolution;
        }

        private static void SetTier(Lamp lamp, int tier)
        {
            if (lamp.current == tier || lamp.data == null)
            {
                return;
            }
            TierField.SetValue(lamp.data, tier);
            lamp.current = tier;
        }
    }
}
