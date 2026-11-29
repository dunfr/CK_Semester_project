using TMPro;
using UnityEngine;

namespace Semester.Enemies
{
    /// <summary>
    /// 적 머리 위에 뜨는 ? / ! 표시. EnemyStateMachine이 실행 중에 만들어 쓴다.
    /// 위치는 적의 실제 키(렌더러 범위)에서 계산하므로 몸과 겹치지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyAwarenessMark : MonoBehaviour
    {
        private enum Kind { None, Question, Alert }

        private const string QuestionText = "?";
        private const string AlertText = "!";

        private Transform _owner;
        private TextMeshPro _main;
        private TextMeshPro _echo;
        private EnemyAwarenessMarkStyle _style;
        private Kind _kind;
        private float _age;
        private float _hideAge = -1f;
        private float _headTop;

        public bool IsVisible => _kind != Kind.None;

        public static EnemyAwarenessMark Create(Transform owner)
        {
            var root = new GameObject("Awareness Mark");
            root.transform.SetParent(owner, false);
            var mark = root.AddComponent<EnemyAwarenessMark>();
            mark._owner = owner;
            mark._style = EnemyAwarenessMarkStyle.Shared;
            mark._echo = mark.CreateText("Echo", false);
            mark._main = mark.CreateText("Text", true);
            root.SetActive(false);
            return mark;
        }

        public void ShowQuestion() => Show(Kind.Question);
        public void ShowAlert() => Show(Kind.Alert);

        public void Hide()
        {
            if (_kind == Kind.None || _hideAge >= 0f) return;
            if (_style.hideSeconds <= 0f || !gameObject.activeInHierarchy) { HideNow(); return; }
            _hideAge = 0f;
        }

        private void Show(Kind kind)
        {
            // 같은 표시가 이미 떠 있으면(예: 발견 → 추적) 다시 튀어나오지 않고 그대로 이어 간다.
            if (_kind == kind && gameObject.activeSelf)
            {
                _hideAge = -1f;
                return;
            }

            _kind = kind;
            _age = 0f;
            _hideAge = -1f;
            _headTop = MeasureHeadTop();

            bool isAlert = kind == Kind.Alert;
            _main.text = isAlert ? AlertText : QuestionText;
            _main.maxVisibleCharacters = isAlert ? AlertText.Length : 1;
            _main.fontSize = _style.size;
            _main.color = isAlert ? Color.white : _style.questionColor;
            if (_style.outlineMaterial != null)
            {
                _main.outlineColor = _style.outlineColor;
                _main.outlineWidth = _style.outlineWidth;
            }

            _echo.gameObject.SetActive(isAlert && _style.alertEchoSeconds > 0f);
            _echo.text = AlertText;
            _echo.fontSize = _style.size;
            // 잔상은 글자 한가운데에서 사방으로 퍼지도록 글자 중심에 둔다.
            _echo.transform.localPosition = new Vector3(0f, _style.size * 0.1f * 0.55f, 0f);

            gameObject.SetActive(true);
            Apply();
        }

        private void HideNow()
        {
            _kind = Kind.None;
            _hideAge = -1f;
            gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_kind == Kind.None) return;
            _age += Time.deltaTime;
            if (_hideAge >= 0f)
            {
                _hideAge += Time.deltaTime;
                if (_hideAge >= _style.hideSeconds) { HideNow(); return; }
            }
            Apply();
        }

        private void Apply()
        {
            Vector3 scale = Vector3.one;
            Vector3 offset = Vector3.zero;
            float tilt = 0f;

            if (_kind == Kind.Question)
            {
                float step = Mathf.Max(0.02f, _style.questionStepSeconds);
                int shown = Mathf.Min(QuestionText.Length, 1 + Mathf.FloorToInt(_age / step));
                _main.maxVisibleCharacters = shown;
                // 글자가 하나 찍힐 때마다 살짝 커졌다가 돌아온다.
                float sinceStep = _age - (shown - 1) * step;
                float punch = _style.questionPunch * Mathf.Exp(-14f * sinceStep);
                scale *= 1f + punch;
                if (shown == QuestionText.Length)
                {
                    // ?가 찍히면 갸웃하고, 그 뒤로는 천천히 떠 있는다.
                    tilt = _style.questionTilt * Mathf.Exp(-6f * sinceStep) * Mathf.Cos(14f * sinceStep);
                    offset.y += _style.idleBob * Mathf.Sin(3f * sinceStep);
                }
            }
            else
            {
                // 작게 시작해 목표 크기를 넘었다가 출렁이며 자리 잡는다(스프링).
                float spring = Mathf.Exp(-_style.alertSpring * _age);
                float s = 1f - (1f - _style.alertStartScale) * spring * Mathf.Cos(_style.alertBounce * _age);
                float stretch = _style.alertStretch * Mathf.Exp(-14f * _age);
                scale = new Vector3(s * (1f - stretch * 0.5f), s * (1f + stretch), s);
                offset.x += _style.alertShake * Mathf.Exp(-10f * _age) * Mathf.Sin(60f * _age);
                float flash = _style.alertFlashSeconds <= 0f ? 1f : Mathf.Clamp01(_age / _style.alertFlashSeconds);
                _main.color = Color.Lerp(Color.white, _style.alertColor, flash);

                if (_echo.gameObject.activeSelf)
                {
                    float e = _age / _style.alertEchoSeconds;
                    if (e >= 1f)
                    {
                        _echo.gameObject.SetActive(false);
                    }
                    else
                    {
                        float eased = 1f - (1f - e) * (1f - e);
                        _echo.transform.localScale = Vector3.one * Mathf.Lerp(1f, _style.alertEchoScale, eased);
                        Color c = _style.alertColor;
                        c.a = 0.55f * (1f - e);
                        _echo.color = c;
                    }
                }
            }

            if (_hideAge >= 0f) scale *= 1f - Mathf.Clamp01(_hideAge / Mathf.Max(0.0001f, _style.hideSeconds));

            Camera cam = Camera.main;
            Quaternion facing = cam != null ? cam.transform.rotation : Quaternion.identity;
            Transform root = transform;
            root.rotation = facing * Quaternion.Euler(0f, 0f, tilt);
            root.position = _owner.position + Vector3.up * (_headTop + _style.gapAboveHead) + facing * offset;
            // 적의 크기가 1이 아니어도 표시 크기는 같게 유지한다.
            Vector3 parent = _owner.lossyScale;
            root.localScale = new Vector3(
                scale.x / Mathf.Max(0.0001f, Mathf.Abs(parent.x)),
                scale.y / Mathf.Max(0.0001f, Mathf.Abs(parent.y)),
                scale.z / Mathf.Max(0.0001f, Mathf.Abs(parent.z)));
        }

        // 적 발밑에서 몸 꼭대기까지의 높이. 표시가 몸과 겹치지 않도록 실제 렌더러 범위에서 잰다.
        private float MeasureHeadTop()
        {
            float top = float.NegativeInfinity;
            foreach (Renderer r in _owner.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.transform.IsChildOf(transform)) continue;
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (r.GetComponent<TextMesh>() != null || r.GetComponent<TMP_Text>() != null) continue;
                top = Mathf.Max(top, r.bounds.max.y);
            }
            return float.IsNegativeInfinity(top) ? 1.8f : top - _owner.position.y;
        }

        private TextMeshPro CreateText(string objectName, bool outlined)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            var text = go.AddComponent<TextMeshPro>();
            if (_style.font != null) text.font = _style.font;
            // 본 글자는 아래쪽을 기준으로(위로 솟게), 잔상은 가운데를 기준으로(사방으로 퍼지게) 커진다.
            text.alignment = outlined ? TextAlignmentOptions.Bottom : TextAlignmentOptions.Midline;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            text.raycastTarget = false;
            text.rectTransform.pivot = new Vector2(0.5f, outlined ? 0f : 0.5f);
            text.rectTransform.sizeDelta = new Vector2(4f, 1f);
            text.fontSize = _style.size;
            var meshRenderer = text.GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            if (outlined && _style.outlineMaterial != null)
            {
                text.fontSharedMaterial = _style.outlineMaterial;
                text.outlineColor = _style.outlineColor;
                text.outlineWidth = _style.outlineWidth;
                meshRenderer.sortingOrder = 1;
            }
            return text;
        }
    }
}
