using System.Collections.Generic;
using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    // 대상(기본: 메인 카메라)에서 먼 실시간 광원의 그림자와 조명을 끈다.
    // URP는 한 프레임에 보이는 그림자 광원이 많으면 그림자 아틀라스에 다 못 넣어 해상도를 깎는다(포인트 라이트 하나가 그림자맵 6장).
    // 플레이 중에만 동작하고, 컴포넌트를 끄거나 지우면 처음 상태(켜짐/그림자 종류)로 되돌린다. 씬에 저장된 값은 건드리지 않는다.
    // 방향광은 다루지 않는다.
    [DisallowMultipleComponent]
    public sealed class LightDistanceCuller : MonoBehaviour
    {
        private struct Entry
        {
            public Light Light;
            public LightShadows OriginalShadows;
            public bool OriginalEnabled;
            public bool LightOn;
            public bool ShadowOn;
            public float SqrDistance;
        }

        [SerializeField, Tooltip("거리를 잴 기준입니다. 비워 두면 메인 카메라(Camera.main)를 씁니다.")]
        private Transform _target;

        [Header("거리")]
        [SerializeField, Min(0f), Tooltip("이 거리(m)보다 먼 광원은 조명 자체를 끕니다.")]
        private float _lightDistance = 50f;

        [SerializeField, Min(0f), Tooltip("이 거리(m)보다 먼 광원은 그림자를 끕니다. 조명 거리보다 짧게 두면 조명은 남기고 그림자만 먼저 끕니다.")]
        private float _shadowDistance = 50f;

        [SerializeField, Min(0f), Tooltip("경계에서 켜졌다 꺼졌다 반복하지 않도록, 끌 때는 거리 + 이 값(m)을 넘어야 끕니다.")]
        private float _hysteresis = 2f;

        [SerializeField, Min(0), Tooltip("그림자를 켜 둘 광원의 최대 개수입니다. 거리 안에서도 가까운 순으로 이만큼만 켭니다. 0이면 제한하지 않습니다. "
            + "4096 아틀라스·Low(256) 해상도 기준으로 포인트 라이트는 약 40개까지 들어갑니다.")]
        private int _maxShadowedLights;

        [Header("갱신")]
        [SerializeField, Min(0f), Tooltip("검사 간격(초)입니다. 0이면 매 프레임 검사합니다.")]
        private float _updateInterval = .2f;

        [Header("대상 광원")]
        [SerializeField, Tooltip("켜면 시작할 때 씬의 모든 포인트/스팟/면 광원을 자동으로 모읍니다.")]
        private bool _collectAllLightsOnStart = true;

        [SerializeField, Tooltip("자동 수집을 끈 경우 이 목록의 광원만 다룹니다.")]
        private List<Light> _lights = new List<Light>();

        [SerializeField, Tooltip("이 목록의 광원은 거리와 상관없이 건드리지 않습니다.")]
        private List<Light> _excludedLights = new List<Light>();

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<int> _shadowCandidates = new List<int>();
        private float _nextUpdateTime;

        public float LightDistance
        {
            get => _lightDistance;
            set => _lightDistance = Mathf.Max(0f, value);
        }

        public float ShadowDistance
        {
            get => _shadowDistance;
            set => _shadowDistance = Mathf.Max(0f, value);
        }

        private void OnEnable()
        {
            Collect();
            _nextUpdateTime = 0f;
            Refresh();
        }

        private void OnDisable()
        {
            RestoreAll();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextUpdateTime)
            {
                return;
            }

            _nextUpdateTime = Time.unscaledTime + _updateInterval;
            Refresh();
        }

        // 런타임에 생긴 광원을 다시 모을 때 호출한다. 기존에 끈 광원은 먼저 되돌린 뒤 다시 모은다.
        public void Recollect()
        {
            RestoreAll();
            Collect();
            Refresh();
        }

        private void Collect()
        {
            _entries.Clear();

            IEnumerable<Light> source = _collectAllLightsOnStart
                ? FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                : (IEnumerable<Light>)_lights;

            foreach (Light light in source)
            {
                if (light == null || light.type == LightType.Directional || _excludedLights.Contains(light))
                {
                    continue;
                }

                _entries.Add(new Entry
                {
                    Light = light,
                    OriginalShadows = light.shadows,
                    OriginalEnabled = light.enabled,
                    LightOn = light.enabled,
                    ShadowOn = light.shadows != LightShadows.None,
                });
            }
        }

        private void Refresh()
        {
            Transform target = _target;
            if (target == null)
            {
                Camera main = Camera.main;
                if (main == null)
                {
                    return;
                }

                target = main.transform;
            }

            Vector3 origin = target.position;
            float lightOn = _lightDistance * _lightDistance;
            float lightOff = Square(_lightDistance + _hysteresis);
            float shadowOn = _shadowDistance * _shadowDistance;
            float shadowOff = Square(_shadowDistance + _hysteresis);

            _shadowCandidates.Clear();

            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.Light == null || !e.OriginalEnabled)
                {
                    continue;
                }

                float sqr = (e.Light.transform.position - origin).sqrMagnitude;
                e.SqrDistance = sqr;

                if (e.LightOn ? sqr > lightOff : sqr < lightOn)
                {
                    e.LightOn = !e.LightOn;
                    e.Light.enabled = e.LightOn;
                }

                bool wantShadow = e.OriginalShadows != LightShadows.None
                    && e.LightOn
                    && (e.ShadowOn ? sqr <= shadowOff : sqr < shadowOn);

                if (wantShadow)
                {
                    _shadowCandidates.Add(i);
                }

                _entries[i] = e;
            }

            if (_maxShadowedLights > 0 && _shadowCandidates.Count > _maxShadowedLights)
            {
                _shadowCandidates.Sort((a, b) => _entries[a].SqrDistance.CompareTo(_entries[b].SqrDistance));
                _shadowCandidates.RemoveRange(_maxShadowedLights, _shadowCandidates.Count - _maxShadowedLights);
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.Light == null || e.OriginalShadows == LightShadows.None)
                {
                    continue;
                }

                bool shadowOnNow = _shadowCandidates.Contains(i);
                if (shadowOnNow == e.ShadowOn)
                {
                    continue;
                }

                e.ShadowOn = shadowOnNow;
                e.Light.shadows = shadowOnNow ? e.OriginalShadows : LightShadows.None;
                _entries[i] = e;
            }
        }

        private void RestoreAll()
        {
            foreach (Entry e in _entries)
            {
                if (e.Light == null)
                {
                    continue;
                }

                e.Light.enabled = e.OriginalEnabled;
                e.Light.shadows = e.OriginalShadows;
            }

            _entries.Clear();
        }

        private static float Square(float value) => value * value;

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Transform target = _target != null ? _target : (Camera.main != null ? Camera.main.transform : null);
            if (target == null)
            {
                return;
            }

            Gizmos.color = new Color(1f, .85f, .2f, .6f);
            Gizmos.DrawWireSphere(target.position, _lightDistance);
            Gizmos.color = new Color(.3f, .6f, 1f, .6f);
            Gizmos.DrawWireSphere(target.position, _shadowDistance);
        }
#endif
    }
}
