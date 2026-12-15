using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 조명 그림자를 카메라 거리에 따라 나눠 준다. 가까울수록 고해상도, 멀면 저해상도, 예산을 넘으면 그림자 끔.
    /// 플레이/빌드에서만 동작하고 씬 파일은 바꾸지 않는다.
    ///
    /// URP는 화면에 보이는 그림자 조명을 전부 그림자 아틀라스 한 장에 넣는다. 포인트 조명은 6장(큐브 6면)이 필요해서
    /// 조명이 많이 보이면 아틀라스가 넘치고, URP가 모든 그림자 해상도를 똑같이 낮춘다("Reduced additional punctual light
    /// shadows resolution" 경고). 포인트·스폿 조명에는 방향광 같은 캐스케이드도 없다.
    ///
    /// 그래서 이 스크립트가 캐스케이드처럼 나눈다.
    ///   1) 화면에 빛이 닿는 그림자 조명을 카메라 거리순으로 세운다.
    ///   2) 우선 전부 Low(256) 로 넣어 보고, 아틀라스에 안 들어가는 먼 조명은 그림자를 끈다.
    ///   3) 가까운 조명부터 High(1024), 그다음 Medium(512) 으로 올린다. 아틀라스에 들어가는 만큼만.
    /// 조명 자체(빛, 밝기, APV 반사광)는 그대로다. 그림자가 켜지고 꺼질 때는 세기를 짧게 페이드한다.
    /// 해상도 값은 URP 에셋의 Low/Medium/High 단계를 그대로 쓰고, 조명에 원래 정해 둔 단계보다 높이지는 않는다.
    /// 구역마다 거리(그림자 최대 / High 최대 / Medium 최대)를 다르게 주려면 APV 박스에 LampShadowZone 을 붙인다.
    ///
    /// 끄려면 AutoCreate 를 false 로 바꾸거나, 플레이 중에 LampShadowLimiter.Instance.enabled = false (원래 그림자로 돌아간다).
    /// </summary>
    [DefaultExecutionOrder(9100)] // FarAreaCuller(9000)가 조명을 켜고 끈 뒤에 돈다.
    public sealed class LampShadowLimiter : MonoBehaviour
    {
        public const bool AutoCreate = true;

        public static LampShadowLimiter Instance { get; private set; }

        private const int TierOff = -2;
        private const int TierLow = 0;
        private const int TierMedium = 1;
        private const int TierHigh = 2;

        [Tooltip("아틀라스를 이 비율까지만 채운다. 1에 가까우면 URP가 해상도를 낮출 수 있다.")]
        [Range(0.5f, 1f)] public float atlasFill = 0.95f;
        [Tooltip("High 단계를 줄 조명 수 상한. 0이면 아틀라스 크기만으로 정한다.")]
        public int maxHigh = 0;

        [Header("기본 거리 (m, 0 = 제한 없음). 카메라가 LampShadowZone 안에 있으면 그 값을 쓴다.")]
        [Tooltip("이보다 먼 조명은 그림자를 끈다(빛은 그대로).")]
        public float shadowMaxDistance = 0f;
        [Tooltip("이보다 먼 조명은 High 를 주지 않는다.")]
        public float highMaxDistance = 0f;
        [Tooltip("이보다 먼 조명은 Medium 도 주지 않는다.")]
        public float mediumMaxDistance = 0f;
        [Tooltip("지금 단계를 유지하는 쪽으로 이 거리(m)만큼 가깝게 친다. 경계에서 해상도가 왔다 갔다 하지 않게 한다.")]
        public float keepBonus = 3f;
        [Tooltip("그림자가 켜지고 꺼지는 페이드 시간(초).")]
        public float fadeTime = 0.25f;
        [Tooltip("조명 목록을 다시 찾는 간격(초).")]
        public float rescanInterval = 2f;

        [Header("상태 (읽기 전용)")]
        public int candidateCount;
        public int highCount;
        public int mediumCount;
        public int lowCount;
        public int offCount;
        public float atlasUsed;
        public string currentZone;

        private sealed class Entry
        {
            public Light light;
            public UniversalAdditionalLightData data;
            public LightShadows originalShadows;
            public float originalStrength;
            public int originalTier;
            public int maxTier;          // 이보다 높이지 않는다(원래 단계)
            public int tier = TierHigh;  // 지금 적용된 단계
            public int target = TierHigh;
            public float weight = 1f;    // 0 = 그림자 꺼짐, 1 = 원래 세기
            public float distance;
            public float score;
            public bool tooFar;
            public int faces;
        }

        private static readonly FieldInfo TierField = typeof(UniversalAdditionalLightData)
            .GetField("m_AdditionalLightsShadowResolutionTier", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<Light, Entry> _byLight = new Dictionary<Light, Entry>();
        private readonly List<Entry> _candidates = new List<Entry>();
        private readonly Plane[] _planes = new Plane[6];
        private float _nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!AutoCreate || Instance != null)
            {
                return;
            }
            var go = new GameObject("LampShadowLimiter");
            DontDestroyOnLoad(go);
            go.AddComponent<LampShadowLimiter>();
        }

        private void OnEnable()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _nextScan = 0f;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreAll();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _nextScan = 0f;
        }

        private void Rescan()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].light == null)
                {
                    _byLight.Remove(_entries[i].light);
                    _entries.RemoveAt(i);
                }
            }

            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (_byLight.ContainsKey(light))
                {
                    continue;
                }
                if (light.type != LightType.Point && light.type != LightType.Spot)
                {
                    continue;
                }
                if (light.shadows == LightShadows.None)
                {
                    continue; // 원래 그림자가 없는 조명은 건드리지 않는다.
                }
                var data = light.GetComponent<UniversalAdditionalLightData>();
                int originalTier = data != null ? data.additionalLightsShadowResolutionTier : TierHigh;
                int maxTier = originalTier >= TierLow && originalTier <= TierHigh ? originalTier : TierHigh;
                var entry = new Entry
                {
                    light = light,
                    data = data,
                    originalShadows = light.shadows,
                    originalStrength = light.shadowStrength,
                    originalTier = originalTier,
                    maxTier = maxTier,
                    tier = maxTier,
                    target = maxTier,
                    faces = light.type == LightType.Point ? 6 : 1,
                };
                _entries.Add(entry);
                _byLight.Add(light, entry);
            }
        }

        private static long Pixels(UniversalRenderPipelineAsset asset, int faces, int tier)
        {
            int res;
            switch (tier)
            {
                case TierLow: res = asset.additionalLightsShadowResolutionTierLow; break;
                case TierMedium: res = asset.additionalLightsShadowResolutionTierMedium; break;
                case TierHigh: res = asset.additionalLightsShadowResolutionTierHigh; break;
                default: return 0;
            }
            return (long)faces * res * res;
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= _nextScan)
            {
                Rescan();
                _nextScan = Time.unscaledTime + rescanInterval;
            }

            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Camera cam = Camera.main;
            if (asset == null || cam == null || !asset.supportsAdditionalLightShadows || TierField == null)
            {
                return;
            }

            long atlas = asset.additionalLightsShadowmapResolution;
            long budget = (long)(atlas * atlas * atlasFill);
            Vector3 camPos = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);

            LampShadowZone zone = LampShadowZone.Find(camPos);
            float shadowMax = zone != null ? zone.shadowMaxDistance : shadowMaxDistance;
            float highMax = zone != null ? zone.highMaxDistance : highMaxDistance;
            float mediumMax = zone != null ? zone.mediumMaxDistance : mediumMaxDistance;
            currentZone = zone != null ? zone.name : "(기본)";

            // 1) 화면에 빛이 닿는 조명만 후보. 화면 밖 조명은 URP도 그림자를 그리지 않는다.
            _candidates.Clear();
            foreach (Entry e in _entries)
            {
                Light light = e.light;
                if (light == null)
                {
                    continue;
                }
                bool lit = light.enabled && light.gameObject.activeInHierarchy;
                float range = light.range;
                bool inView = lit && GeometryUtility.TestPlanesAABB(_planes,
                    new Bounds(light.transform.position, new Vector3(range, range, range) * 2f));
                if (!inView)
                {
                    e.target = TierOff;
                    e.weight = 0f; // 안 보이는 조명은 페이드 없이 바로 끈다.
                    continue;
                }
                e.distance = Vector3.Distance(camPos, light.transform.position);
                float keep = e.weight > 0f && e.target != TierOff ? keepBonus : 0f;
                e.score = e.distance - keep;
                e.tooFar = shadowMax > 0f && e.distance - keep > shadowMax;
                _candidates.Add(e);
            }
            _candidates.Sort((a, b) => a.score.CompareTo(b.score));

            // 2) 꺼지는 중(페이드 아웃)인 조명은 아직 자리를 차지하므로 먼저 뺀다.
            long used = 0;
            foreach (Entry e in _candidates)
            {
                if (e.target == TierOff && e.weight > 0f)
                {
                    used += Pixels(asset, e.faces, e.tier);
                }
            }

            // 3) 가까운 순으로 전부 Low 로 넣어 보고, 안 들어가면 그림자 끔.
            foreach (Entry e in _candidates)
            {
                bool fadingOut = e.target == TierOff && e.weight > 0f;
                long low = Pixels(asset, e.faces, TierLow);
                if (!fadingOut && !e.tooFar && used + low <= budget)
                {
                    used += low;
                    e.target = TierLow;
                }
                else if (!fadingOut)
                {
                    e.target = TierOff;
                }
            }

            // 4) 가까운 순으로 High, 그다음 Medium 으로 올린다. 한 번 못 올라간 단계는 더 먼 조명에도 주지 않는다.
            bool allowHigh = true;
            bool allowMedium = true;
            int high = 0;
            foreach (Entry e in _candidates)
            {
                if (e.target != TierLow)
                {
                    continue;
                }
                long low = Pixels(asset, e.faces, TierLow);
                float bonus = 0f;

                if (allowHigh && e.maxTier >= TierHigh)
                {
                    bonus = e.tier == TierHigh ? keepBonus : 0f;
                    bool near = highMax <= 0f || e.distance - bonus <= highMax;
                    long cost = Pixels(asset, e.faces, TierHigh) - low;
                    if (near && (maxHigh <= 0 || high < maxHigh) && used + cost <= budget)
                    {
                        used += cost;
                        e.target = TierHigh;
                        high++;
                        continue;
                    }
                    allowHigh = false;
                }

                if (allowMedium && e.maxTier >= TierMedium)
                {
                    bonus = e.tier >= TierMedium ? keepBonus : 0f;
                    bool near = mediumMax <= 0f || e.distance - bonus <= mediumMax;
                    long cost = Pixels(asset, e.faces, TierMedium) - low;
                    if (near && used + cost <= budget)
                    {
                        used += cost;
                        e.target = TierMedium;
                        continue;
                    }
                    allowMedium = false;
                }
            }

            // 5) 적용: 단계는 바로, 켜고 끄는 것은 페이드.
            float step = fadeTime > 0f ? Time.unscaledDeltaTime / fadeTime : 1f;
            int h = 0, m = 0, l = 0, off = 0;
            foreach (Entry e in _entries)
            {
                if (e.light == null)
                {
                    continue;
                }
                bool on = e.target != TierOff;
                if (on && e.tier != e.target)
                {
                    SetTier(e, e.target);
                }
                e.weight = Mathf.MoveTowards(e.weight, on ? 1f : 0f, step);
                if (e.weight <= 0f)
                {
                    if (e.light.shadows != LightShadows.None)
                    {
                        e.light.shadows = LightShadows.None;
                    }
                }
                else
                {
                    if (e.light.shadows != e.originalShadows)
                    {
                        e.light.shadows = e.originalShadows;
                    }
                    e.light.shadowStrength = e.originalStrength * e.weight;
                }

                if (!e.light.enabled || !e.light.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (!on) { if (_candidates.Contains(e)) off++; }
                else if (e.target == TierHigh) h++;
                else if (e.target == TierMedium) m++;
                else l++;
            }

            candidateCount = _candidates.Count;
            highCount = h;
            mediumCount = m;
            lowCount = l;
            offCount = off;
            atlasUsed = (float)used / (atlas * atlas);
        }

        private static void SetTier(Entry e, int tier)
        {
            e.tier = tier;
            if (e.data != null)
            {
                TierField.SetValue(e.data, tier);
            }
        }

        private void RestoreAll()
        {
            foreach (Entry e in _entries)
            {
                if (e.light == null)
                {
                    continue;
                }
                e.light.shadows = e.originalShadows;
                e.light.shadowStrength = e.originalStrength;
                if (e.data != null && TierField != null)
                {
                    TierField.SetValue(e.data, e.originalTier);
                }
                e.tier = e.maxTier;
                e.target = e.maxTier;
                e.weight = 1f;
            }
        }
    }
}
