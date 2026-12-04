using CK.SemesterProject.UIAnimation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 전투 웨이브 패널의 배속 버튼과 일시정지 버튼.
    /// 배속은 X1 → X2 → X4 → X1 순서로 돌고, 전투가 끝나면 X1로 돌아간다.
    /// 일시정지는 게임 시간을 멈추고 아이콘을 재생 모양으로 바꾼다. 다시 누르면 이어서 진행한다.
    /// 웨이브 패널은 전투 중에도 꺼졌다 켜지므로, 항상 켜져 있는 오브젝트에 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleWaveControls : MonoBehaviour
    {
        [SerializeField] private TutorialBattleController _battle;
        [SerializeField, Tooltip("배속 버튼(SpeedButton)")]
        private Button _speedButton;
        [SerializeField, Tooltip("배속 글자(X1, X2, X4)")]
        private TMP_Text _speedLabel;
        [SerializeField, Tooltip("일시정지 버튼(PlayButton)")]
        private Button _pauseButton;
        [SerializeField, Tooltip("진행 중에 보이는 아이콘(멈춤 모양 ❚❚)")]
        private GameObject _runningIcon;
        [SerializeField, Tooltip("멈춘 동안 보이는 아이콘(재생 모양 ▶)")]
        private GameObject _pausedIcon;
        [SerializeField, Tooltip("배속 단계. 첫 값이 기본 배속이다.")]
        private float[] _speeds = { 1f, 2f, 4f };
        [SerializeField, Tooltip("배속 글자 앞에 붙는 글자.")]
        private string _speedPrefix = "X";

        private int _speedIndex;
        private bool _wasInBattle;
        // 전투가 끝난 프레임에 곧바로 다음 전투가 시작돼도 새 전투로 알아보기 위한 값.
        private object _battleIdentity;

        /// <summary>일시정지 버튼으로 전투가 멈춰 있는 동안 true. 전투 입력을 막는 데 쓴다.</summary>
        public static bool IsPaused { get; private set; }

        public float CurrentSpeed => _speeds.Length == 0 ? 1f : _speeds[Mathf.Clamp(_speedIndex, 0, _speeds.Length - 1)];

        private void Awake()
        {
            if (_speedButton != null)
            {
                _speedButton.onClick.AddListener(CycleSpeed);
            }
            if (_pauseButton != null)
            {
                _pauseButton.onClick.AddListener(TogglePause);
            }
            RefreshVisuals();
        }

        private void OnDestroy()
        {
            if (_speedButton != null)
            {
                _speedButton.onClick.RemoveListener(CycleSpeed);
            }
            if (_pauseButton != null)
            {
                _pauseButton.onClick.RemoveListener(TogglePause);
            }
        }

        private void OnDisable()
        {
            ResetToDefault();
        }

        public void CycleSpeed()
        {
            if (!IsBattleRunning() || _speeds.Length == 0)
            {
                return;
            }
            _speedIndex = (_speedIndex + 1) % _speeds.Length;
            RefreshVisuals();
            ApplyTimeScale();
        }

        public void TogglePause()
        {
            if (!IsBattleRunning())
            {
                return;
            }
            // Esc 메뉴나 안내 팝업이 이미 시간을 멈춘 동안에는 건드리지 않는다.
            if (!IsPaused && Time.timeScale <= 0f)
            {
                return;
            }
            IsPaused = !IsPaused;
            UIAnimationTime.IsFrozen = IsPaused;
            RefreshVisuals();
            if (IsPaused)
            {
                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = CurrentSpeed;
            }
        }

        private void Update()
        {
            bool isInBattle = IsBattleRunning();
            if (!isInBattle)
            {
                if (_wasInBattle)
                {
                    ResetToDefault();
                }
                _wasInBattle = false;
                return;
            }
            object identity = _battle.BattleIdentity;
            if (_wasInBattle && !ReferenceEquals(identity, _battleIdentity))
            {
                ResetToDefault();
            }
            _battleIdentity = identity;
            _wasInBattle = true;
            ApplyTimeScale();
        }

        // 다른 화면(Esc 메뉴, 안내 팝업)이 멈춘 시간(0)과 슬로모션(1 미만)은 그대로 두고,
        // 평소 속도로 흐르는 동안에만 고른 배속을 건다.
        private void ApplyTimeScale()
        {
            if (IsPaused)
            {
                Time.timeScale = 0f;
                UIAnimationTime.Scale = 1f;
                UIAnimationTime.IsFrozen = true;
                return;
            }
            float speed = CurrentSpeed;
            if (Time.timeScale >= 0.999f && !Mathf.Approximately(Time.timeScale, speed))
            {
                Time.timeScale = speed;
            }
            // UI 애니메이션은 실제 시간으로 움직이므로 배속을 따로 알려 준다.
            // 시간이 멈췄거나(Esc 메뉴, 안내 팝업) 슬로모션인 동안에는 UI를 평소 속도로 둔다.
            UIAnimationTime.Scale = Time.timeScale >= 0.999f ? speed : 1f;
        }

        private void ResetToDefault()
        {
            bool wasPaused = IsPaused;
            bool wasFast = _speedIndex != 0;
            IsPaused = false;
            _speedIndex = 0;
            _wasInBattle = false;
            _battleIdentity = null;
            UIAnimationTime.Scale = 1f;
            UIAnimationTime.IsFrozen = false;
            // 이 기능이 바꿔 둔 시간만 되돌린다(다른 화면이 멈춘 시간은 건드리지 않는다).
            if (wasPaused || (wasFast && Time.timeScale > 1.001f))
            {
                Time.timeScale = 1f;
            }
            RefreshVisuals();
        }

        private bool IsBattleRunning()
        {
            return _battle != null && _battle.isActiveAndEnabled && _battle.IsInBattle;
        }

        private void RefreshVisuals()
        {
            if (_speedLabel != null)
            {
                _speedLabel.text = _speedPrefix + CurrentSpeed.ToString("0.##");
            }
            if (_runningIcon != null && _runningIcon.activeSelf == IsPaused)
            {
                _runningIcon.SetActive(!IsPaused);
            }
            if (_pausedIcon != null && _pausedIcon.activeSelf != IsPaused)
            {
                _pausedIcon.SetActive(IsPaused);
            }
        }
    }
}
