using TMPro;
using UnityEngine;

namespace CK.SemesterProject.UI
{
    /// <summary>
    /// 플로어 배너의 위치 핀. 장소 이름이 길어지면 글자와 겹치지 않도록 핀을 왼쪽으로 옮긴다.
    /// 이름이 짧을 때는 배치한 자리에 그대로 둔다.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("UI/Floor Banner Pin")]
    public sealed class FloorBannerPin : MonoBehaviour
    {
        [SerializeField, Tooltip("한글 장소 이름")]
        private TMP_Text _areaLabel;
        [SerializeField, Tooltip("영문 장소 이름. 비워도 된다.")]
        private TMP_Text _areaEnglishLabel;
        [SerializeField, Min(0f), Tooltip("핀 오른쪽 끝과 한글 이름 왼쪽 끝 사이에 남길 간격(px)")]
        private float _gap = 30f;
        [SerializeField, Tooltip("영문 이름은 핀 아래쪽 뾰족한 부분 옆에 놓여서 이만큼 더 가까이 와도 된다(px).")]
        private float _englishAllowance = 28f;
        [SerializeField, Tooltip("핀이 넘어가면 안 되는 왼쪽 한계(부모 기준 x, px). 배너의 세로 구분선 바로 오른쪽이다.")]
        private float _leftLimit = -152f;

        private RectTransform _rect;
        private float _homeX;
        private bool _hasHome;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _homeX = _rect.anchoredPosition.x;
            _hasHome = true;
        }

        private void LateUpdate()
        {
            if (!_hasHome || _areaLabel == null)
            {
                return;
            }
            float left = LeftEdge(_areaLabel);
            if (_areaEnglishLabel != null)
            {
                left = Mathf.Min(left, LeftEdge(_areaEnglishLabel) + _englishAllowance);
            }
            float halfWidth = _rect.rect.width * 0.5f;
            // 글자가 닿지 않으면 제자리, 닿으면 그만큼만 왼쪽으로. 구분선은 넘지 않는다.
            float x = Mathf.Min(_homeX, left - _gap - halfWidth);
            x = Mathf.Max(x, _leftLimit + halfWidth);
            Vector2 position = _rect.anchoredPosition;
            if (!Mathf.Approximately(position.x, x))
            {
                position.x = x;
                _rect.anchoredPosition = position;
            }
        }

        // 글자가 실제로 차지하는 왼쪽 끝(핀의 부모 기준 x).
        private float LeftEdge(TMP_Text label)
        {
            RectTransform labelRect = label.rectTransform;
            float width = label.preferredWidth;
            float centre = labelRect.rect.center.x;
            float localLeft;
            switch (label.horizontalAlignment)
            {
                case HorizontalAlignmentOptions.Left:
                    localLeft = labelRect.rect.xMin;
                    break;
                case HorizontalAlignmentOptions.Right:
                    localLeft = labelRect.rect.xMax - width;
                    break;
                default:
                    localLeft = centre - width * 0.5f;
                    break;
            }
            Vector3 world = labelRect.TransformPoint(new Vector3(localLeft, 0f, 0f));
            return _rect.parent.InverseTransformPoint(world).x;
        }
    }
}
