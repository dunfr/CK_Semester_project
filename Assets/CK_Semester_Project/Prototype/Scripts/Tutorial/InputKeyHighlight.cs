using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 키 안내 버튼(SHIFT, Left-click, ESC, K)을 해당 입력이 눌린 동안 파랗게 물들인다.
    /// 입력이 들어온 프레임에 바로 켜지고, 떼는 프레임에 바로 꺼진다.
    /// 게임이 멈춰 있는 동안(Esc 메뉴, 스킬 강화 창, 전투 일시정지, 안내 팝업)에는 켜지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InputKeyHighlight : MonoBehaviour
    {
        [SerializeField, Tooltip("색을 바꿀 그림. 비우면 이 오브젝트의 Graphic을 쓴다.")]
        private Graphic _graphic;
        [SerializeField, Tooltip("눌린 동안 켜지는 키. None이면 키보드를 보지 않는다.")]
        private Key _key = Key.None;
        [SerializeField, Tooltip("마우스 왼쪽 버튼이 눌린 동안에도 켠다.")]
        private bool _leftMouseButton;
        [SerializeField, Tooltip("달리기 버튼 전용. 버튼 클릭으로 달리기를 켜 둔 동안에도 켜진 채로 둔다. 비우면 입력만 본다.")]
        private PlayerMovement _sprintToggle;
        [SerializeField, Tooltip("눌린 동안의 색.")]
        private Color _highlightColor = new Color(.35f, 1f, 1f);

        private bool _isHighlighted;
        private Color _restoreColor = Color.white;

        private void Awake()
        {
            if (_graphic == null)
            {
                _graphic = GetComponent<Graphic>();
            }
        }

        // UI 애니메이션(Animator)이 색을 쓴 뒤에 덮어야 하므로 LateUpdate에서 칠한다.
        private void LateUpdate()
        {
            if (_graphic == null)
            {
                return;
            }
            bool isPressed = IsPressed();
            if (isPressed)
            {
                if (!_isHighlighted)
                {
                    // 떼는 순간 되돌릴 색: 애니메이션이 지금 그리고 있는 색.
                    _restoreColor = _graphic.color;
                    _isHighlighted = true;
                }
                _graphic.color = new Color(_highlightColor.r, _highlightColor.g, _highlightColor.b, _graphic.color.a);
            }
            else if (_isHighlighted)
            {
                _isHighlighted = false;
                _graphic.color = new Color(_restoreColor.r, _restoreColor.g, _restoreColor.b, _graphic.color.a);
            }
        }

        private void OnDisable()
        {
            if (_isHighlighted && _graphic != null)
            {
                _isHighlighted = false;
                _graphic.color = _restoreColor;
            }
        }

        private bool IsPressed()
        {
            // 게임이 멈춘 동안의 입력은 메뉴·창을 조작하는 것이지 이 버튼의 동작이 아니다.
            if (Time.timeScale <= 0f)
            {
                return false;
            }
            if (_sprintToggle != null && _sprintToggle.IsSprintToggled)
            {
                return true;
            }
            if (!Application.isFocused)
            {
                return false;
            }
            Keyboard keyboard = Keyboard.current;
            if (_key != Key.None && keyboard != null && keyboard[_key].isPressed)
            {
                return true;
            }
            Mouse mouse = Mouse.current;
            return _leftMouseButton && mouse != null && mouse.leftButton.isPressed;
        }
    }
}
