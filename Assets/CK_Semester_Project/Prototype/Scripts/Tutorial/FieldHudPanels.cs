using System.Collections.Generic;
using CK.SemesterProject.Battle;
using CK.SemesterProject.LevelDesign;
using UnityEngine;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 필드 화면(UI 담당자 배치본의 FieldPanel)에서 게임 상황을 따라가는 부분을 맡는다.
    /// 플로어 배너는 새 장소에 도착했을 때만 잠깐 떴다가 사라지고, 학생증 패널의 바는 캐릭터 수치를 실시간으로 따라간다.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    [DisallowMultipleComponent]
    public sealed class FieldHudPanels : MonoBehaviour
    {
        [SerializeField] private LevelProgress _progress;
        [SerializeField] private TutorialBattleController _battle;

        [Header("플로어 배너 (FloorBanner)")]
        [SerializeField, Tooltip("새 장소에 도착했을 때만 뜨는 배너")]
        private GameObject _floorBanner;
        [SerializeField, Min(0f), Tooltip("배너가 다 열린 뒤 머무는 시간(초). 지나면 닫힘 연출 뒤 사라진다.")]
        private float _bannerSeconds = 1.6f;

        [Header("학생증 패널 (StudentCardPanel)")]
        [SerializeField] private Slider _hpBar;
        [SerializeField, Tooltip("폭주 에너지(0~100). 전투 밖에서는 0이다.")]
        private Slider _rageBar;
        [SerializeField] private Slider _memoryBar;

        [Header("필드 UI 등장 연출")]
        [SerializeField, Tooltip("UI 애니메이션(UIAnimationPlayer)이 붙은 필드 UI. 첫 컷신과 시작 배너가 지나갈 때까지 꺼 두었다가, 배너가 사라질 때 켜서 각자의 열림 애니메이션을 재생한다.")]
        private GameObject[] _animatedPanels = new GameObject[0];
        [SerializeField, Tooltip("UI 애니메이션이 없는 UI 중 화면 왼쪽에서 미끄러져 들어올 것")]
        private RectTransform[] _leftPanels = new RectTransform[0];
        [SerializeField, Tooltip("UI 애니메이션이 없는 UI 중 화면 오른쪽에서 미끄러져 들어올 것")]
        private RectTransform[] _rightPanels = new RectTransform[0];
        [SerializeField, Min(0f), Tooltip("화면 밖으로 빼 두는 거리(px). 이만큼 옆에서 미끄러져 들어온다.")]
        private float _sideDistance = 560f;
        [SerializeField, Min(0.01f), Tooltip("UI 하나가 들어오는 데 걸리는 시간(초)")]
        private float _sideSeconds = 0.45f;
        [SerializeField, Min(0f), Tooltip("위에서부터 하나씩 늦게 들어오는 간격(초)")]
        private float _sideStagger = 0.06f;
        [SerializeField, Min(0f), Tooltip("전투가 끝나 필드 화면이 돌아온 뒤 들어오기 시작할 때까지의 시간(초)")]
        private float _sideDelayAfterBattle = 0.35f;

        private const float MaxSideStep = 0.05f;

        private bool _isBannerPending;
        private float _bannerUntil = -1f;
        private string _shownArea;
        private Vector2[] _leftHome;
        private Vector2[] _rightHome;
        // 음수면 들어오는 중이 아니다. 0 이상이면 들어오기 시작한 뒤 지난 시간(초).
        private float _sideElapsed = -1f;
        private bool _revealsSidesAfterBanner;
        private bool _wasInBattle;

        private void OnEnable()
        {
            if (_progress != null)
            {
                _progress.AreaChanged += OnAreaChanged;
                // 시작 장소도 도착으로 본다.
                _isBannerPending = !string.IsNullOrEmpty(_progress.AreaName);
                _shownArea = _progress.AreaName;
            }
            PlayerSessionState.Current.Changed += RefreshBars;
            if (_battle != null)
            {
                _battle.BattleEntryStarting += OnBattleEntryStarting;
                _battle.BattleEntryCancelled += OnBattleEntryCancelled;
            }
            PrototypeHudPresenter.SetActiveIfNeeded(_floorBanner, false);
            RefreshBars();
            CacheSideHomes();
            // 첫 컷신과 시작 배너가 지나갈 때까지 좌우 UI를 화면 밖에 두었다가, 배너가 사라질 때 들여보낸다.
            // 시작 장소 이름은 LevelProgress가 조금 뒤에 정할 수도 있으므로, 배너가 대기 중인지와 상관없이 숨겨 둔다.
            if (_floorBanner != null && _progress != null)
            {
                HideSides();
                SetAnimatedPanels(false);
                _revealsSidesAfterBanner = true;
                _enabledAt = Time.unscaledTime;
            }
        }

        private void OnDisable()
        {
            if (_progress != null)
            {
                _progress.AreaChanged -= OnAreaChanged;
            }
            PlayerSessionState.Current.Changed -= RefreshBars;
            if (_battle != null)
            {
                _battle.BattleEntryStarting -= OnBattleEntryStarting;
                _battle.BattleEntryCancelled -= OnBattleEntryCancelled;
            }
            ShowSidesNow();
        }

        // 전투에 들어가기 직전: 필드 UI가 각자의 닫힘 애니메이션으로 사라진다(닫힘이 끝나면 스스로 꺼진다).
        private void OnBattleEntryStarting()
        {
            _closedForBattle = true;
            foreach (GameObject panel in _animatedPanels)
            {
                PrototypeHudPresenter.SetShown(panel, false);
            }
            PrototypeHudPresenter.SetShown(_floorBanner, false);
        }

        private void OnBattleEntryCancelled()
        {
            if (_closedForBattle)
            {
                _closedForBattle = false;
                SetAnimatedPanels(true);
            }
        }

        private bool _closedForBattle;

        private void CacheSideHomes()
        {
            if (_leftHome != null)
            {
                return;
            }
            _leftHome = new Vector2[_leftPanels.Length];
            _rightHome = new Vector2[_rightPanels.Length];
            for (int index = 0; index < _leftPanels.Length; index++)
            {
                _leftHome[index] = _leftPanels[index] != null ? _leftPanels[index].anchoredPosition : Vector2.zero;
            }
            for (int index = 0; index < _rightPanels.Length; index++)
            {
                _rightHome[index] = _rightPanels[index] != null ? _rightPanels[index].anchoredPosition : Vector2.zero;
            }
        }

        // progress 0 = 화면 밖, 1 = 제자리. 패널마다 조금씩 늦게 출발한다.
        private void PlaceSides(float elapsed)
        {
            PlaceSide(_leftPanels, _leftHome, -1f, elapsed);
            PlaceSide(_rightPanels, _rightHome, 1f, elapsed);
        }

        private void PlaceSide(RectTransform[] panels, Vector2[] homes, float direction, float elapsed)
        {
            for (int index = 0; index < panels.Length; index++)
            {
                if (panels[index] == null)
                {
                    continue;
                }
                float progress = elapsed < 0f ? 0f : Mathf.Clamp01((elapsed - index * _sideStagger) / _sideSeconds);
                float eased = 1f - (1f - progress) * (1f - progress) * (1f - progress);
                panels[index].anchoredPosition = homes[index] + new Vector2(direction * _sideDistance * (1f - eased), 0f);
            }
        }

        private void SetAnimatedPanels(bool shown)
        {
            foreach (GameObject panel in _animatedPanels)
            {
                if (panel == null)
                {
                    continue;
                }
                if (shown)
                {
                    // 켜지면 UI 담당자가 만든 열림 애니메이션이 재생된다.
                    PrototypeHudPresenter.SetShown(panel, true);
                }
                else
                {
                    PrototypeHudPresenter.SetActiveIfNeeded(panel, false);
                }
            }
        }

        private void HideSides()
        {
            _sideElapsed = -1f;
            PlaceSides(-1f);
        }

        private void BeginSides(float delay)
        {
            _sideElapsed = 0f;
            _sideStartDelay = delay;
            PlaceSides(-1f);
        }

        private float _sideStartDelay;
        private float _enabledAt;
        // 시작 배너가 끝내 뜨지 않는 경우(장소 이름이 비어 있는 씬)에 UI가 숨은 채 남지 않게 하는 기다림(초).
        private const float RevealFallbackSeconds = 3f;

        private void ShowSidesNow()
        {
            if (_leftHome == null)
            {
                return;
            }
            _sideElapsed = -1f;
            if (_revealsSidesAfterBanner)
            {
                SetAnimatedPanels(true);
            }
            _revealsSidesAfterBanner = false;
            PlaceSides(float.MaxValue);
        }

        private void UpdateSides()
        {
            bool isInBattle = _battle != null && _battle.IsInBattle;
            if (isInBattle && !_wasInBattle)
            {
                // 전투 중에는 필드 UI가 꺼져 있다. 돌아올 때 옆에서 들어오도록 미리 빼 둔다.
                HideSides();
                _revealsSidesAfterBanner = false;
            }
            else if (!isInBattle && _wasInBattle)
            {
                // 닫힘 애니메이션으로 꺼진 필드 UI를 다시 켠다(열림 애니메이션이 재생된다).
                if (_closedForBattle)
                {
                    _closedForBattle = false;
                    SetAnimatedPanels(true);
                }
                BeginSides(_sideDelayAfterBattle);
            }
            _wasInBattle = isInBattle;
            if (_sideElapsed < 0f)
            {
                return;
            }
            // 화면 전환 등으로 생긴 긴 프레임이 연출을 건너뛰지 않게 한다.
            _sideElapsed += Mathf.Min(Time.unscaledDeltaTime, MaxSideStep);
            float elapsed = _sideElapsed - _sideStartDelay;
            PlaceSides(elapsed);
            int count = Mathf.Max(_leftPanels.Length, _rightPanels.Length);
            if (elapsed >= _sideSeconds + Mathf.Max(0, count - 1) * _sideStagger)
            {
                _sideElapsed = -1f;
            }
        }

        private void OnAreaChanged()
        {
            if (_progress.AreaName == _shownArea)
            {
                return;
            }
            _shownArea = _progress.AreaName;
            _isBannerPending = true;
        }

        private void Update()
        {
            RefreshBars();
            UpdateSides();
            if (_floorBanner == null)
            {
                return;
            }
            if (_revealsSidesAfterBanner && !_isBannerPending && _bannerUntil < 0f
                && Time.unscaledTime - _enabledAt > RevealFallbackSeconds
                && (_battle == null || (!_battle.IsInBattle && !_battle.IsFieldEventPlaying())))
            {
                _revealsSidesAfterBanner = false;
                SetAnimatedPanels(true);
                BeginSides(0f);
            }
            Transform parent = _floorBanner.transform.parent;
            bool isFieldShown = parent == null || parent.gameObject.activeInHierarchy;
            // 컷신·대사·연출로 조작이 잠긴 동안에는 미뤘다가, 플레이어가 그 장소에서 움직일 수 있게 되면 띄운다.
            bool isFieldEvent = _battle != null && (_battle.IsInBattle || _battle.IsFieldEventPlaying());
            if (_isBannerPending && isFieldShown && !isFieldEvent)
            {
                // 이미 떠 있으면 처음부터 다시 연다.
                _isBannerPending = false;
                PrototypeHudPresenter.SetActiveIfNeeded(_floorBanner, false);
                PrototypeHudPresenter.SetShown(_floorBanner, true);
                _bannerUntil = Time.unscaledTime + _bannerSeconds;
            }
            if (_bannerUntil >= 0f && Time.unscaledTime >= _bannerUntil && isFieldShown)
            {
                _bannerUntil = -1f;
                PrototypeHudPresenter.SetShown(_floorBanner, false);
                // 시작 배너가 사라질 때 좌우 UI가 양옆에서 들어온다.
                if (_revealsSidesAfterBanner)
                {
                    _revealsSidesAfterBanner = false;
                    SetAnimatedPanels(true);
                    BeginSides(0f);
                }
            }
        }

        private void RefreshBars()
        {
            PlayerRuntimeState state = PlayerSessionState.Current;
            if (state.MaxHp <= 0)
            {
                return;
            }
            SetBar(_hpBar, state.Hp, state.MaxHp);
            SetBar(_memoryBar, state.Memory, Mathf.Max(1, state.MaxMemory));
            // 폭주 에너지는 전투 안에서만 쌓인다. 전투 중이면 그 값을, 아니면 다음 전투가 시작할 값을 보여 준다.
            int rage = _battle != null ? _battle.FieldRageEnergy : 0;
            BattleSnapshot snapshot = _battle != null ? _battle.Snapshot : null;
            if (snapshot != null)
            {
                // IReadOnlyList를 foreach로 돌면 열거자가 박싱되어 매 프레임 GC가 생긴다.
                IReadOnlyList<CombatantState> units = snapshot.Combatants;
                for (int i = 0; i < units.Count; i++)
                {
                    CombatantState unit = units[i];
                    if (unit.Data.Team == BattleTeam.Player)
                    {
                        rage = unit.RageEnergy;
                        break;
                    }
                }
            }
            SetBar(_rageBar, rage, 100);
        }

        private static void SetBar(Slider bar, int value, int maximum)
        {
            if (bar == null)
            {
                return;
            }
            if (!Mathf.Approximately(bar.maxValue, maximum))
            {
                bar.minValue = 0;
                bar.maxValue = maximum;
            }
            if (!Mathf.Approximately(bar.value, value))
            {
                bar.SetValueWithoutNotify(value);
            }
        }
    }
}
