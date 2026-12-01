using TMPro;
using UnityEngine;

namespace CK.SemesterProject.UI
{
    /// <summary>
    /// 글자를 전광판처럼 옆으로 흘린다. 제자리에서 잠깐 멈췄다가 왼쪽으로 빠져나가고, 오른쪽에서 다시 들어와 제자리에 선다.
    /// 글자 영역(RectTransform) 밖으로 나가는 글자는 가장자리에서 옅어지며 사라진다.
    /// 오브젝트를 추가하지 않고 글자 메시의 위치와 투명도만 바꾸므로, 배치와 글자 속성은 그대로다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    [AddComponentMenu("UI/UI Marquee Text")]
    public sealed class UIMarqueeText : MonoBehaviour
    {
        [SerializeField, Min(1f), Tooltip("흐르는 속도(px/초)")]
        private float _speed = 70f;
        [SerializeField, Min(0f), Tooltip("제자리에 멈춰 있는 시간(초)")]
        private float _holdSeconds = 2.5f;
        [SerializeField, Min(1f), Tooltip("가장자리에서 옅어지는 폭(px)")]
        private float _fadeWidth = 18f;
        [SerializeField, Tooltip("켜면 왼쪽에서 오른쪽으로 흐른다. 끄면 오른쪽에서 왼쪽으로 흐른다.")]
        private bool _movesRight = true;
        [SerializeField, Tooltip("켜면 게임이 멈춘 동안(ESC 메뉴, 팝업 등 Time.timeScale = 0)에도 계속 흐른다.")]
        private bool _ignoresPause;

        private TMP_Text _label;
        private Vector3[][] _baseVertices;
        private Color32[][] _baseColors;
        private float _minX;
        private float _maxX;
        private float _offset;
        private float _holdRemaining;
        private bool _isEntering;
        private bool _hasCache;
        private bool _isApplying;

        private void Awake()
        {
            _label = GetComponent<TMP_Text>();
        }

        private void OnEnable()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            _hasCache = false;
            Restart();
        }

        private void OnDisable()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            if (_hasCache && _label != null)
            {
                // 꺼질 때는 원래 자리로 되돌린다.
                _offset = 0f;
                Apply();
            }
            _hasCache = false;
        }

        private void Restart()
        {
            _offset = 0f;
            _isEntering = false;
            _holdRemaining = _holdSeconds;
        }

        private void OnTextChanged(Object changed)
        {
            if (changed != _label || _isApplying)
            {
                return;
            }
            // 글자가 바뀌거나 메시가 다시 만들어지면 기준 메시를 새로 잡는다.
            string previous = _cachedText;
            Cache();
            if (previous != _cachedText)
            {
                Restart();
            }
            Apply();
        }

        private string _cachedText;

        private void Cache()
        {
            TMP_TextInfo info = _label.textInfo;
            _cachedText = _label.text;
            _hasCache = false;
            if (info == null || info.meshInfo == null)
            {
                return;
            }
            if (_baseVertices == null || _baseVertices.Length != info.meshInfo.Length)
            {
                _baseVertices = new Vector3[info.meshInfo.Length][];
                _baseColors = new Color32[info.meshInfo.Length][];
            }
            for (int index = 0; index < info.meshInfo.Length; index++)
            {
                Vector3[] vertices = info.meshInfo[index].vertices;
                Color32[] colors = info.meshInfo[index].colors32;
                if (vertices == null || colors == null)
                {
                    _baseVertices[index] = null;
                    continue;
                }
                _baseVertices[index] = (Vector3[])vertices.Clone();
                _baseColors[index] = (Color32[])colors.Clone();
            }
            _minX = float.MaxValue;
            _maxX = float.MinValue;
            for (int index = 0; index < info.characterCount; index++)
            {
                TMP_CharacterInfo character = info.characterInfo[index];
                if (!character.isVisible)
                {
                    continue;
                }
                _minX = Mathf.Min(_minX, character.bottomLeft.x);
                _maxX = Mathf.Max(_maxX, character.topRight.x);
            }
            _hasCache = _maxX > _minX;
        }

        private void LateUpdate()
        {
            if (!_hasCache)
            {
                if (_label.textInfo == null || _label.textInfo.characterCount == 0)
                {
                    return;
                }
                Cache();
                if (!_hasCache)
                {
                    return;
                }
            }
            Rect rect = _label.rectTransform.rect;
            float delta = _ignoresPause ? Time.unscaledDeltaTime : Time.deltaTime;
            if (_holdRemaining > 0f)
            {
                _holdRemaining -= delta;
            }
            else if (_movesRight)
            {
                _offset += _speed * delta;
                if (_isEntering && _offset >= 0f)
                {
                    // 제자리에 도착했다.
                    Restart();
                }
                else if (!_isEntering && _minX + _offset > rect.xMax)
                {
                    // 오른쪽으로 다 빠져나갔으면 왼쪽 끝에서 다시 들어온다.
                    _offset = rect.xMin - _fadeWidth - _maxX;
                    _isEntering = true;
                }
            }
            else
            {
                _offset -= _speed * delta;
                if (_isEntering && _offset <= 0f)
                {
                    Restart();
                }
                else if (!_isEntering && _maxX + _offset < rect.xMin - _fadeWidth)
                {
                    // 왼쪽으로 다 빠져나갔으면 오른쪽 끝에서 다시 들어온다.
                    _offset = rect.xMax - _minX;
                    _isEntering = true;
                }
            }
            Apply();
        }

        private void Apply()
        {
            TMP_TextInfo info = _label.textInfo;
            if (!_hasCache || info == null)
            {
                return;
            }
            Rect rect = _label.rectTransform.rect;
            float left = rect.xMin - _fadeWidth;
            float right = rect.xMax;
            for (int index = 0; index < info.characterCount; index++)
            {
                TMP_CharacterInfo character = info.characterInfo[index];
                if (!character.isVisible)
                {
                    continue;
                }
                int mesh = character.materialReferenceIndex;
                int start = character.vertexIndex;
                if (mesh >= _baseVertices.Length || _baseVertices[mesh] == null || start + 3 >= _baseVertices[mesh].Length
                    || start + 3 >= info.meshInfo[mesh].vertices.Length)
                {
                    continue;
                }
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 vertex = _baseVertices[mesh][start + corner];
                    vertex.x += _offset;
                    info.meshInfo[mesh].vertices[start + corner] = vertex;
                    // 제자리에서는 온전히 보인다. 왼쪽은 영역을 벗어나는 만큼, 오른쪽은 영역 끝에 닿기 전에 옅어진다.
                    float visible = Mathf.Clamp01((vertex.x - left) / _fadeWidth) * Mathf.Clamp01((right - vertex.x) / _fadeWidth);
                    Color32 color = _baseColors[mesh][start + corner];
                    color.a = (byte)Mathf.RoundToInt(color.a * visible);
                    info.meshInfo[mesh].colors32[start + corner] = color;
                }
            }
            _isApplying = true;
            _label.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
            _isApplying = false;
        }
    }
}
