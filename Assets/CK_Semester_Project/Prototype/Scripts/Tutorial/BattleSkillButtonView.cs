using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 전투 스킬 버튼 하나의 표시(UI 담당자 배치본 구조).
    /// 버튼 아래에 평소 모습(Normal)과 선택된 모습(Selected) 묶음이 따로 있고,
    /// 코드는 둘을 켜고 끄기만 한다. 이름·레벨·비용 글자는 두 묶음에 각각 있어서 둘 다 채운다.
    /// 메모리 투자 패널은 Selected 안에 버튼마다 들어 있다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleSkillButtonView : MonoBehaviour
    {
        [Header("상태 묶음")]
        [SerializeField] private GameObject _normal;
        [SerializeField] private GameObject _selected;
        [SerializeField, Tooltip("대상의 약점을 찌르는 스킬일 때 켜지는 표시")]
        private GameObject _weakLabel;

        [Header("글자 (Normal, Selected 순서)")]
        [SerializeField] private TMP_Text[] _nameLabels = new TMP_Text[0];
        [SerializeField] private TMP_Text[] _levelLabels = new TMP_Text[0];
        [SerializeField] private TMP_Text[] _costLabels = new TMP_Text[0];
        [SerializeField, Tooltip("메모리가 모자랄 때의 비용 글자색. 충분하면 디자인 색을 그대로 쓴다.")]
        private Color _insufficientCostColor = new Color(1f, 0.4f, 0.4f);

        [Header("레벨 벚꽃 (왼쪽부터. 각성 전 1칸, 각성하면 전부 채워진다)")]
        [SerializeField] private Image[] _normalStars = new Image[0];
        [SerializeField] private Image[] _selectedStars = new Image[0];
        [SerializeField] private Sprite _starOn;
        [SerializeField] private Sprite _starOff;

        [Header("메모리 투자 (Selected 안)")]
        [SerializeField] private Button _investmentButton;
        [SerializeField, Tooltip("투자 단계만큼 왼쪽부터 켜지는 표시")]
        private GameObject[] _investmentGlow = new GameObject[0];
        [SerializeField] private TMP_Text _investmentCurrent;
        [SerializeField] private TMP_Text _investmentCapacity;

        private Color[] _costColors;
        private Vector2[] _normalStarSizes;
        private Vector2[] _selectedStarSizes;

        public Button InvestmentButton => _investmentButton;

        private void Awake()
        {
            Cache();
        }

        private void Cache()
        {
            if (_costColors != null) return;
            _costColors = new Color[_costLabels.Length];
            for (int index = 0; index < _costLabels.Length; index++)
            {
                _costColors[index] = _costLabels[index] != null ? _costLabels[index].color : Color.white;
            }
            _normalStarSizes = CacheStarSizes(_normalStars);
            _selectedStarSizes = CacheStarSizes(_selectedStars);
        }

        // 켜진 별과 꺼진 별은 그림 크기가 다르다. 디자인에서 첫 별은 켜진 크기, 둘째 별은 꺼진 크기다.
        private static Vector2[] CacheStarSizes(Image[] stars)
        {
            Vector2 on = stars.Length > 0 && stars[0] != null ? stars[0].rectTransform.sizeDelta : Vector2.zero;
            Vector2 off = stars.Length > 1 && stars[1] != null ? stars[1].rectTransform.sizeDelta : on;
            return new[] { on, off };
        }

        public void Apply(string skillName, int cost, bool isAffordable, bool isAwakened, bool isSelected,
            int investmentStage, bool isWeakness)
        {
            Cache();
            SetActive(_normal, !isSelected);
            SetActive(_selected, isSelected);
            SetActive(_weakLabel, isWeakness);

            foreach (TMP_Text label in _nameLabels)
            {
                if (label != null) label.text = skillName;
            }
            // 디자인 표기: "Lv. 1" (점 뒤에 한 칸)
            string level = isAwakened ? "Lv. 2" : "Lv. 1";
            foreach (TMP_Text label in _levelLabels)
            {
                if (label != null) label.text = level;
            }
            string costText = "MEM " + cost;
            for (int index = 0; index < _costLabels.Length; index++)
            {
                TMP_Text label = _costLabels[index];
                if (label == null) continue;
                label.text = costText;
                label.color = isAffordable ? _costColors[index] : _insufficientCostColor;
            }

            // 스킬 강화(각성)는 한 번뿐이다. 각성 전에는 첫 벚꽃만, 각성하면 모든 칸이 채워진다.
            ApplyStars(_normalStars, _normalStarSizes, isAwakened ? _normalStars.Length : 1);
            ApplyStars(_selectedStars, _selectedStarSizes, isAwakened ? _selectedStars.Length : 1);

            for (int index = 0; index < _investmentGlow.Length; index++)
            {
                SetActive(_investmentGlow[index], index < investmentStage);
            }
            if (_investmentCurrent != null) _investmentCurrent.text = investmentStage.ToString();
            if (_investmentCapacity != null) _investmentCapacity.text = _investmentGlow.Length.ToString();
        }

        public void SetInvestmentInteractable(bool interactable)
        {
            if (_investmentButton != null) _investmentButton.interactable = interactable;
        }

        private void ApplyStars(Image[] stars, Vector2[] sizes, int starsOn)
        {
            for (int index = 0; index < stars.Length; index++)
            {
                Image star = stars[index];
                if (star == null) continue;
                bool on = index < starsOn;
                Sprite sprite = on ? _starOn : _starOff;
                if (sprite != null) star.sprite = sprite;
                if (sizes[0] != Vector2.zero) star.rectTransform.sizeDelta = on ? sizes[0] : sizes[1];
            }
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active) target.SetActive(active);
        }
    }
}
