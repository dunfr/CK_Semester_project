using CK.SemesterProject.UIAnimation;
using CK.SemesterProject.UI.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 체력바 피해 잔상. 체력바 그림을 하나 더 복사해 하얗게 칠해 뒤에 깔아 둔다.
    /// 맞는 순간 체력바는 한 번에 줄고, 뒤의 하얀 바가 잠깐 머물렀다가 체력바 끝까지 부드럽게 따라 줄어든다.
    /// 잔상 이미지는 플레이 중에만 만들어 쓰므로 프리팹과 씬의 구조는 그대로다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyHpFillTrail : MonoBehaviour
    {
        private const float Epsilon = 0.0005f;
        private const string TrailName = "Damage Trail";
        private const string WhiteMaterialPath = "UISolidColor";
        private static readonly Color TrailColor = new Color(1f, 1f, 1f, 0.95f);
        private const float HoldSeconds = 0.35f;
        private const float DrainSeconds = 0.55f;

        private static Material s_whiteMaterial;
        private static bool s_materialSearched;

        private Image _fill;
        private Image _trail;
        private float _trailValue = -1f;
        private float _lastValue = -1f;
        private float _drainFrom;
        private float _hitAt = float.NegativeInfinity;

        /// <summary>잔상이 아직 머물거나 줄어드는 중이면 true.</summary>
        public bool IsAnimating
        {
            get
            {
                if (_fill == null)
                {
                    return false;
                }
                float current = _fill.fillAmount;
                return _trailValue > current + Epsilon || (_lastValue >= 0f && current < _lastValue - Epsilon);
            }
        }

        /// <summary>적 체력바 프리팹(EnemyHpView)에 잔상을 붙인다.</summary>
        public static EnemyHpFillTrail Attach(EnemyHpView view)
        {
            return view == null ? null : Attach(view.gameObject, view.HpFill);
        }

        /// <summary>채움(Filled) 이미지로 만든 체력바에 잔상을 붙인다(이미 있으면 그대로 쓴다).</summary>
        public static EnemyHpFillTrail Attach(Image fill)
        {
            return fill == null ? null : Attach(fill.gameObject, fill);
        }

        private static EnemyHpFillTrail Attach(GameObject host, Image fill)
        {
            if (host == null || fill == null)
            {
                return null;
            }
            EnemyHpFillTrail trail = host.GetComponent<EnemyHpFillTrail>();
            if (trail == null)
            {
                trail = host.AddComponent<EnemyHpFillTrail>();
                trail.Create(fill);
            }
            return trail;
        }

        private static Material WhiteMaterial
        {
            get
            {
                if (!s_materialSearched)
                {
                    s_materialSearched = true;
                    s_whiteMaterial = Resources.Load<Material>(WhiteMaterialPath);
                }
                return s_whiteMaterial;
            }
        }

        private void Create(Image fill)
        {
            _fill = fill;
            var trailObject = new GameObject(TrailName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            trailObject.layer = fill.gameObject.layer;
            RectTransform source = fill.rectTransform;
            RectTransform rect = (RectTransform)trailObject.transform;
            rect.SetParent(source.parent, false);
            // 실제 체력바 바로 뒤에 그린다.
            rect.SetSiblingIndex(source.GetSiblingIndex());
            rect.anchorMin = source.anchorMin;
            rect.anchorMax = source.anchorMax;
            rect.pivot = source.pivot;
            rect.anchoredPosition = source.anchoredPosition;
            rect.sizeDelta = source.sizeDelta;
            rect.localRotation = source.localRotation;
            rect.localScale = source.localScale;
            _trail = trailObject.GetComponent<Image>();
            _trail.raycastTarget = false;
            _trail.sprite = fill.sprite;
            _trail.type = fill.type;
            _trail.fillMethod = fill.fillMethod;
            _trail.fillOrigin = fill.fillOrigin;
            _trail.fillClockwise = fill.fillClockwise;
            _trail.preserveAspect = fill.preserveAspect;
            // 그림의 색은 버리고 모양만 써서 하얗게 칠한다. 재질이 없으면 그림에 흰색을 곱한 모습으로 대신한다.
            if (WhiteMaterial != null)
            {
                _trail.material = WhiteMaterial;
            }
            _trail.color = TrailColor;
            _trail.enabled = false;
        }

        private void OnDisable()
        {
            // 다시 켜질 때 지난 값으로 잔상이 남지 않게 한다.
            _trailValue = -1f;
            _lastValue = -1f;
            if (_trail != null)
            {
                _trail.enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (_fill == null || _trail == null)
            {
                return;
            }
            float value = _fill.fillAmount;
            float now = UIAnimationTime.Now;
            if (_trailValue < 0f)
            {
                _trailValue = value;
                _lastValue = value;
            }
            if (value < _lastValue - Epsilon)
            {
                // 새로 깎였다. 하얀 바는 깎이기 전 위치(또는 아직 남은 더 높은 위치)에서 다시 머문다.
                _trailValue = Mathf.Max(_trailValue, _lastValue);
                _drainFrom = _trailValue;
                _hitAt = now;
            }
            if (value >= _trailValue)
            {
                _trailValue = value;
            }
            else
            {
                float drain = Mathf.Clamp01((now - _hitAt - HoldSeconds) / DrainSeconds);
                _trailValue = Mathf.Lerp(_drainFrom, value, drain * drain * (3f - 2f * drain));
            }
            _lastValue = value;
            bool isVisible = _trailValue > value + Epsilon;
            _trail.enabled = isVisible && _fill.enabled && _fill.gameObject.activeInHierarchy;
            if (isVisible)
            {
                _trail.fillAmount = _trailValue;
            }
        }
    }
}
