using System.Linq;
using CK.SemesterProject.Battle;
using CK.SemesterProject.UIAnimation;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 전투 상황에 맞춰 뜨고 사라지는 패널을 맡는다(UI 담당자 배치본의 BattlePanel).
    /// 전투 진입 연출, 대상 이름(고른 적), 공격 표시(아군·적이 기술을 쓸 때), 전투 종료, 보스 등장 안내와 보스 설명.
    /// 패널에 UI 애니메이션(UIAnimationPlayer)이 붙어 있으면 열림·닫힘 연출을 거친다. 연결하지 않은 패널은 건너뛴다.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    [DisallowMultipleComponent]
    public sealed class BattleHudPanels : MonoBehaviour
    {
        [SerializeField] private TutorialBattleController _battle;
        [SerializeField, Tooltip("턴 순서 등장 연출과 메뉴 보류를 요청할 HUD")]
        private PrototypeHudPresenter _hud;

        [Header("전투 진입")]
        [SerializeField, Tooltip("전투 화면에 늘 떠 있는 패널(턴 순서, 플레이어 상태, 웨이브 등). 전투에 들어가며 화면이 멈칫하는 동안에는 꺼 두었다가, 화면이 다시 부드럽게 돌기 시작하면 켜서 열림 애니메이션이 보이게 한다.")]
        private GameObject[] _entryPanels = new GameObject[0];
        [SerializeField, Min(0f), Tooltip("화면이 안정된 뒤 패널을 켜기까지 더 기다리는 시간(초)")]
        private float _entryDelay = 0.1f;

        [Header("대상 이름 (TargetNamePanel)")]
        [SerializeField, Tooltip("공격 대상으로 고른 적의 이름 패널. 대상이 바뀌면 다시 열린다.")]
        private GameObject _targetNamePanel;

        [Header("공격 표시 (SkillNamePanel)")]
        [SerializeField] private GameObject _skillNamePanel;
        [SerializeField, Tooltip("아군이 기술을 쓸 때 켜는 묶음")]
        private GameObject _playerSkill;
        [SerializeField] private TMP_Text _playerSkillName;
        [SerializeField, Tooltip("적이 기술을 쓸 때 켜는 묶음")]
        private GameObject _enemySkill;
        [SerializeField] private TMP_Text _enemySkillName;
        [SerializeField, Min(0f), Tooltip("기술 연출이 짧아도 이름을 보여 주는 최소 시간(초)")]
        private float _skillNameMinSeconds = 1.1f;

        [Header("전투 종료 (BattleEndPanel)")]
        [SerializeField] private GameObject _battleEndPanel;

        [Header("보스 등장 (BattleInfoPanel)")]
        [SerializeField, Tooltip("보스가 있는 전투에서만, 전투 화면이 자리 잡은 뒤 잠깐 뜬다.")]
        private GameObject _battleInfoPanel;
        [SerializeField, Tooltip("보스 이름이 들어갈 글자")]
        private TMP_Text _battleInfoName;
        [SerializeField, Min(0f), Tooltip("보스 등장 안내를 보여 주는 시간(초)")]
        private float _battleInfoSeconds = 3f;

        [Header("보스 설명 (EnemyDescriptionPanel) — 보스 전투에 들어갈 때만 뜬다")]
        [SerializeField] private GameObject _enemyDescriptionPanel;
        [SerializeField] private TMP_Text _descriptionName;
        [SerializeField] private TMP_Text _descriptionHp;
        [SerializeField] private TMP_Text _descriptionMemory;
        [SerializeField, Tooltip("\"속성 : 잔상\" 형식")]
        private TMP_Text _descriptionAttribute;
        [SerializeField] private Image _descriptionAttributeIcon;
        [SerializeField, Tooltip("\"약점 : 망각\" 형식")]
        private TMP_Text _descriptionWeakness;
        [SerializeField] private Image _descriptionWeaknessIcon;
        [SerializeField] private Sprite _afterimageIcon;
        [SerializeField] private Sprite _imprintIcon;
        [SerializeField] private Sprite _oblivionIcon;
        [SerializeField, Min(0f), Tooltip("자동으로 닫히는 시간(초). 0이면 R, Enter 또는 뒤로 가기를 누를 때까지 떠 있다.")]
        private float _descriptionSeconds = 0f;
        [SerializeField, Min(0f), Tooltip("전투 진입 연출(카메라가 자리 잡는 시간)이 끝난 뒤 설명을 띄우기까지 기다리는 시간(초)")]
        private float _descriptionDelay = 0.9f;
        [SerializeField, Tooltip("설명이 떠 있는 동안 꺼 둘 것(적 체력바·조준 표시 묶음 등). 설명 화면에는 설명과 뒤로 가기만 보인다.")]
        private GameObject[] _hiddenWithDescription = new GameObject[0];

        [Header("보스 설명 카메라 — 보스를 정면에서 잡았다가, 뒤로 가기를 누르면 보스를 중심으로 돌아 전투 구도로 간다")]
        [SerializeField, Tooltip("끄면 카메라는 건드리지 않는다.")]
        private bool _usesBossCamera = true;
        [SerializeField, Min(0f), Tooltip("보스 발밑에서 화면 기준점(몸통)까지의 높이(m). 이 점이 전투 구도와 같은 화면 위치에 온다.")]
        private float _bossPivotHeight = 1.05f;
        [SerializeField, Range(0f, 60f), Tooltip("설명 구도에서 전투 구도보다 보스 정면 쪽으로 도는 각도(도). 살짝만 돈다.")]
        private float _bossCameraTurn = 18f;
        [SerializeField, Range(0.8f, 1.5f), Tooltip("설명 구도에서 보스가 화면에 보이는 크기(전투 구도 대비). 1이면 같고, 1보다 크면 조금 크게 보인다.")]
        private float _bossCameraSizeRatio = 1.1f;
        [SerializeField, Range(30f, 100f), Tooltip("원근을 세게 할 때 넓힐 수 있는 화각의 한계(도)")]
        private float _bossCameraMaxFov = 78f;
        [SerializeField, Min(1f), Tooltip("설명 구도에서 보스와 카메라 사이의 최소 거리(m)")]
        private float _bossCameraMinDistance = 2.5f;
        [SerializeField, Range(0f, 5f), Tooltip("설명이 떠 있는 동안 화면이 멈춘 것처럼 보이지 않게 카메라가 좌우로 천천히 흔들리는 각도(도)")]
        private float _bossCameraSway = 1.6f;
        [SerializeField, Min(0.05f), Tooltip("뒤로 가기를 누른 뒤 전투 구도로 돌아가는 시간(초)")]
        private float _bossCameraReturnSeconds = 1.2f;
        [SerializeField, Tooltip("설명이 떠 있는 동안 함께 보이는 뒤로 가기 버튼. 눌러도 닫힌다.")]
        private Button _descriptionBackButton;

        private const float StableFrameSeconds = 0.1f;
        // 전환이 끝났다는 신호가 오지 않아도 전투 UI가 영영 안 뜨는 일이 없게 하는 한계(초).
        private const float MaxTransitionWaitSeconds = 6f;
        private const float DescriptionCloseSeconds = 0.3f;

        private static bool s_isEntryPending;
        private static float s_entryShownAt = float.NegativeInfinity;
        // 진입 패널이 켜진 뒤 열림 애니메이션이 끝날 때까지의 시간(초).
        private const float EntrySettleSeconds = 0.7f;

        /// <summary>
        /// 전투 UI가 아직 뜨지 않았거나 막 열리는 중이면 true. 전투 안내 팝업은 이것이 끝난 뒤에 띄운다.
        /// </summary>
        public static bool IsEntryAnimating => s_isEntryPending || s_isCameraReturning
            || UIAnimationTime.Now < s_entryShownAt + EntrySettleSeconds;

        // 보스 설명을 닫고 카메라가 전투 구도로 돌아가는 동안에도 안내 팝업을 미룬다.
        private static bool s_isCameraReturning;

        private bool _wasInBattle;
        private object _battleIdentity;
        private string _shownTargetId;
        private long _shownActionId = -1;
        private bool _isSkillNameShown;
        private float _skillNameUntil;
        private bool _isEndShown;
        private bool _isBossIntroPending;
        private float _bossIntroUntil = -1f;
        private bool _isEntryPending;
        private int _stableFrames;
        private float _entryAt = -1f;
        private float _entryBeganAt;
        private CombatantState _boss;
        private float _descriptionUntil = -1f;
        private float _descriptionOffAt = -1f;
        private bool _releasesMenusNextFrame;
        private bool _isDescriptionDone;
        // 0 = 맡지 않음, 1 = 정면 구도 유지, 2 = 전투 구도로 돌아가는 중
        private int _cameraPhase;
        private float _cameraReturnElapsed;
        private bool _hasIntroPose;
        private float _introYaw;
        private float _introRadius;
        private float _introHeight;
        private float _introFov;
        private float _cameraHoldTime;

        // 보스 전투는 진입 연출 뒤 설명 화면부터 띄우고, 뒤로 가기를 눌러야 전투 UI가 나온다.
        private bool StartsWithDescription => _boss != null && _enemyDescriptionPanel != null && !_isDescriptionDone;

        private void OnEnable()
        {
            if (_descriptionBackButton != null)
            {
                _descriptionBackButton.onClick.AddListener(CloseDescription);
            }
        }

        private void Update()
        {
            if (_releasesMenusNextFrame)
            {
                // 닫는 데 쓴 Enter가 같은 프레임에 커맨드 실행으로 이어지지 않게 한 프레임 뒤에 푼다.
                _releasesMenusNextFrame = false;
                SetMenusHeld(false);
            }
            BattleSnapshot state = _battle != null ? _battle.Snapshot : null;
            if (state != null && _hud != null)
            {
                _hud.RefreshWhileBlocked();
            }
            if (state == null)
            {
                if (_wasInBattle)
                {
                    _wasInBattle = false;
                    HideAll();
                }
                return;
            }
            // 전투가 끝나자마자 같은 프레임에 다음 전투가 시작돼도, 전투마다 새로 만들어지는 데이터로 구분한다.
            if (!_wasInBattle || !ReferenceEquals(_battleIdentity, _battle.BattleIdentity))
            {
                _wasInBattle = true;
                HideAll();
                _battleIdentity = _battle.BattleIdentity;
                _boss = state.Combatants.FirstOrDefault(unit =>
                    unit.Data.Team == BattleTeam.Monster && unit.Data.BossProfile != null);
                _isBossIntroPending = _boss != null && (_battleInfoPanel != null || _enemyDescriptionPanel != null);
                if (_boss != null && _battleInfoName != null)
                {
                    _battleInfoName.text = _boss.Data.DisplayName;
                }
                BeginEntry();
            }
            UpdateEntry();
            UpdateBossCamera();
            bool isFinished = state.Phase == BattlePhase.Finished;
            UpdateTargetName(isFinished);
            UpdateSkillName(state, isFinished);
            UpdateBossIntro(isFinished);
            UpdateDescription(isFinished);
            if (isFinished && !_isEndShown)
            {
                _isEndShown = true;
                PrototypeHudPresenter.SetShown(_battleEndPanel, true);
            }
        }

        private void OnDisable()
        {
            if (_descriptionBackButton != null)
            {
                _descriptionBackButton.onClick.RemoveListener(CloseDescription);
            }
            _wasInBattle = false;
            HideAll();
        }

        // 전투에 들어가는 프레임은 길어서, 그때 켜진 패널의 열림 애니메이션은 한 프레임에 끝나 버린다.
        // 화면이 다시 부드럽게 돌 때까지 꺼 두었다가 켠다.
        private void BeginEntry()
        {
            if (_entryPanels.Length == 0)
            {
                return;
            }
            _isEntryPending = true;
            s_isEntryPending = true;
            _stableFrames = 0;
            _entryAt = -1f;
            _entryBeganAt = UIAnimationTime.Now;
            foreach (GameObject panel in _entryPanels)
            {
                PrototypeHudPresenter.SetActiveIfNeeded(panel, false);
            }
            if (StartsWithDescription)
            {
                // 설명 화면이 닫힐 때까지 메뉴, 적 체력바, 몬스터의 행동을 모두 미뤄 둔다.
                SetMenusHeld(true);
                SetHiddenWithDescription(true);
                _battle.HoldsMonsterTurns = true;
                if (_usesBossCamera)
                {
                    // 진입 화면 전환에 가려진 동안 정면 구도로 옮겨 둔다.
                    _cameraPhase = 1;
                    _cameraReturnElapsed = 0f;
                    _hasIntroPose = false;
                    _cameraHoldTime = 0f;
                    UpdateBossCamera();
                }
            }
        }

        // 설명 구도(t = 0)와 전투 기본 구도(t = 1) 사이를 보스 둘레로 움직인다. 보스는 화면의 같은 자리, 비슷한 크기로 남는다.
        // 설명 구도는 전투 구도에서 살짝만 돌고, 카메라를 보스 쪽으로 당기면서 화각을 넓혀(원근을 세게 해) 플레이어를 화면 밖으로 내보낸다.
        private void UpdateBossCamera()
        {
            if (_cameraPhase == 0)
            {
                return;
            }
            Transform bossTransform = null;
            if (_boss == null || !_battle.TryGetMonsterTransform(_boss.InstanceId, out bossTransform) || bossTransform == null)
            {
                EndBossCamera();
                return;
            }
            float progress = 0f;
            if (_cameraPhase == 2)
            {
                _cameraReturnElapsed += Mathf.Min(UIAnimationTime.DeltaTime, 0.05f);
                progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_cameraReturnElapsed / _bossCameraReturnSeconds));
            }
            Vector3 pivot = bossTransform.position + Vector3.up * _bossPivotHeight;
            Pose battlePose = _battle.BattleCameraPose;
            float battleFov = _battle.BattleFieldOfView;
            // 전투 구도에서 보스가 화면 어디에 있는지(카메라 기준 방향).
            Vector3 pivotInCamera = Quaternion.Inverse(battlePose.rotation) * (pivot - battlePose.position);
            Vector3 battleOffset = battlePose.position - pivot;
            float battleRadius = new Vector2(battleOffset.x, battleOffset.z).magnitude;
            float battleYaw = Mathf.Atan2(battleOffset.x, battleOffset.z) * Mathf.Rad2Deg;
            if (!_hasIntroPose)
            {
                _hasIntroPose = true;
                FindIntroPose(bossTransform, pivot, pivotInCamera, battleYaw, battleRadius, battleOffset.y, battleFov);
            }
            float sway = 0f;
            if (_cameraPhase == 1)
            {
                _cameraHoldTime += Mathf.Min(UIAnimationTime.DeltaTime, 0.05f);
                sway = Mathf.Sin(_cameraHoldTime * 0.55f) * _bossCameraSway;
            }
            if (_cameraPhase == 2 && _cameraReturnElapsed >= _bossCameraReturnSeconds)
            {
                // 전투 구도에 도착했다. 카메라와 몬스터의 행동을 전투에 돌려준다.
                _battle.SetCameraOverride(battlePose.position, battlePose.rotation, battleFov);
                EndBossCamera();
                return;
            }
            float yaw = Mathf.LerpAngle(_introYaw + sway, battleYaw, progress);
            float radius = Mathf.Lerp(_introRadius, battleRadius, progress);
            float height = Mathf.Lerp(_introHeight, battleOffset.y, progress);
            float fieldOfView = Mathf.Lerp(_introFov, battleFov, progress);
            ComposeBossCamera(pivot, pivotInCamera, battleFov, yaw, radius, height, fieldOfView,
                out Vector3 position, out Quaternion rotation);
            _battle.SetCameraOverride(position, rotation, fieldOfView);
        }

        // 보스 둘레의 한 자리(방위각, 거리, 높이)와 화각에서, 보스가 전투 구도와 같은 화면 위치에 오도록 바라보는 자세.
        private static void ComposeBossCamera(Vector3 pivot, Vector3 pivotInCamera, float battleFov, float yaw, float radius,
            float height, float fieldOfView, out Vector3 position, out Quaternion rotation)
        {
            position = pivot + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * radius + Vector3.up * height;
            // 화각이 달라지면 같은 화면 위치에 해당하는 카메라 기준 방향도 달라진다.
            float scale = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(battleFov * 0.5f * Mathf.Deg2Rad);
            Vector3 direction = new Vector3(pivotInCamera.x * scale, pivotInCamera.y * scale, pivotInCamera.z);
            rotation = Quaternion.LookRotation(pivot - position, Vector3.up)
                * Quaternion.Inverse(Quaternion.LookRotation(direction, Vector3.up));
            Vector3 euler = rotation.eulerAngles;
            rotation = Quaternion.Euler(euler.x, euler.y, 0f);
        }

        // 전투 구도에서 가장 덜 벗어나면서 플레이어가 화면에 들어오지 않는 설명 구도를 찾는다.
        private void FindIntroPose(Transform bossTransform, Vector3 pivot, Vector3 pivotInCamera, float battleYaw,
            float battleRadius, float battleHeight, float battleFov)
        {
            Vector3 toPlayer = _battle.PlayerRoot.position - bossTransform.position;
            toPlayer.y = 0f;
            float playerYaw = toPlayer.sqrMagnitude > 0.0001f ? Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg : battleYaw;
            // 보스의 정면(플레이어 쪽)으로 살짝만 돈다.
            float turn = Mathf.Clamp(Mathf.DeltaAngle(battleYaw, playerYaw), -_bossCameraTurn, _bossCameraTurn);
            _introYaw = battleYaw + turn;
            _introRadius = battleRadius;
            _introHeight = battleHeight;
            _introFov = battleFov;
            Camera camera = Camera.main;
            float aspect = camera != null ? camera.aspect : 16f / 9f;
            Vector3 playerChest = _battle.PlayerRoot.position + Vector3.up * 1f;
            float tanBattle = Mathf.Tan(battleFov * 0.5f * Mathf.Deg2Rad);
            for (float ratio = 1f; ratio >= 0.25f; ratio -= 0.05f)
            {
                // 가까이 갈수록 화각을 넓혀 보스가 화면에서 차지하는 크기를 유지한다.
                float fieldOfView = 2f * Mathf.Atan(tanBattle / (ratio * _bossCameraSizeRatio)) * Mathf.Rad2Deg;
                if (fieldOfView > _bossCameraMaxFov)
                {
                    break;
                }
                float radius = Mathf.Max(_bossCameraMinDistance, battleRadius * ratio);
                float height = battleHeight * ratio;
                _introRadius = radius;
                _introHeight = height;
                _introFov = fieldOfView;
                ComposeBossCamera(pivot, pivotInCamera, battleFov, _introYaw, radius, height, fieldOfView,
                    out Vector3 position, out Quaternion rotation);
                Vector3 local = Quaternion.Inverse(rotation) * (playerChest - position);
                float halfWidth = local.z * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * aspect;
                // 카메라 뒤에 있거나, 몸 너비를 감안해도 화면 좌우 밖이면 보이지 않는다.
                if (local.z < 0.3f || Mathf.Abs(local.x) - PlayerHalfWidth > halfWidth)
                {
                    return;
                }
            }
        }

        // 플레이어가 든 무기까지 화면 밖으로 나가도록 넉넉히 잡는다.
        private const float PlayerHalfWidth = 1.2f;

        private void EndBossCamera()
        {
            _cameraPhase = 0;
            s_isCameraReturning = false;
            if (_battle != null)
            {
                _battle.ClearCameraOverride();
                if (_isDescriptionDone)
                {
                    _battle.HoldsMonsterTurns = false;
                }
            }
        }

        private void SetHiddenWithDescription(bool hidden)
        {
            foreach (GameObject item in _hiddenWithDescription)
            {
                PrototypeHudPresenter.SetActiveIfNeeded(item, !hidden);
            }
        }

        private void UpdateEntry()
        {
            if (!_isEntryPending)
            {
                return;
            }
            // 진입 화면 전환이 화면을 덮고 있는 동안에는 기다린다. 전환이 다 걷힌 뒤에 켜야 열림 애니메이션이 보인다.
            if (_battle.IsTransitionPlaying && UIAnimationTime.Now - _entryBeganAt < MaxTransitionWaitSeconds)
            {
                _stableFrames = 0;
                return;
            }
            _stableFrames = Time.unscaledDeltaTime < StableFrameSeconds ? _stableFrames + 1 : 0;
            if (_stableFrames < 2)
            {
                return;
            }
            if (_entryAt < 0f)
            {
                _entryAt = UIAnimationTime.Now + _entryDelay + (StartsWithDescription ? _descriptionDelay : 0f);
            }
            if (UIAnimationTime.Now < _entryAt)
            {
                return;
            }
            if (StartsWithDescription)
            {
                // 설명이 닫힐 때까지 전투 UI는 띄우지 않는다.
                if (_descriptionUntil < 0f && _descriptionOffAt < 0f)
                {
                    OpenDescription();
                }
                return;
            }
            ShowEntryPanels();
            if (_hud != null)
            {
                _hud.PlayTurnOrderIntro();
            }
        }

        private void ShowEntryPanels()
        {
            _isEntryPending = false;
            s_isEntryPending = false;
            s_entryShownAt = UIAnimationTime.Now;
            foreach (GameObject panel in _entryPanels)
            {
                PrototypeHudPresenter.SetShown(panel, true);
            }
        }

        private void UpdateTargetName(bool isFinished)
        {
            if (_targetNamePanel == null)
            {
                return;
            }
            string targetId = !isFinished && !_isEntryPending && _battle.HasSelectedBattleTarget ? _battle.TargetId : null;
            if (targetId == _shownTargetId)
            {
                return;
            }
            // 지정한 채로 다른 적을 고르면 패널은 그대로 두고 이름만 바뀐다(이름 글자는 HUD가 갱신한다).
            // 패널은 지정이 풀릴 때만 닫는다.
            if (_shownTargetId != null && targetId != null)
            {
                _shownTargetId = targetId;
                return;
            }
            _shownTargetId = targetId;
            PrototypeHudPresenter.SetShown(_targetNamePanel, targetId != null);
        }

        private void UpdateSkillName(BattleSnapshot state, bool isFinished)
        {
            if (_skillNamePanel == null)
            {
                return;
            }
            BattleActionResult pending = _battle.PendingResult;
            bool isAttack = pending != null && !pending.WasSkipped && !pending.IsTurnStartEffect
                && pending.Request.Kind == BattleActionKind.Skill;
            // 몬스터가 방어·대기하거나 행동 불능으로 넘긴 차례도 이름을 띄운다. 안 띄우면 아무것도 안 하고 넘긴 것처럼 보인다.
            bool isMonsterPass = pending != null && !isAttack && !pending.IsTurnStartEffect && pending.Request.ActorId != "player";
            bool isShownAction = isAttack || isMonsterPass;
            if (isShownAction && pending.ActionId != _shownActionId)
            {
                _shownActionId = pending.ActionId;
                // 람다가 메서드 첫머리의 pending을 잡으면 클로저가 매 프레임 만들어지므로, 이 블록 안의 지역 변수만 잡게 한다.
                BattleActionRequest request = pending.Request;
                CombatantState actor = state.Combatants.FirstOrDefault(unit => unit.InstanceId == request.ActorId);
                SkillData skill = actor?.Data.Skills.FirstOrDefault(item => item.Id == request.SkillId);
                // 각성 등으로 바뀐 플레이어 기술 이름은 전투 컨트롤러의 목록이 가지고 있다.
                bool isPlayer = actor != null && actor.Data.Team == BattleTeam.Player;
                if (isPlayer)
                {
                    skill = _battle.Skills.FirstOrDefault(item => item.Id == request.SkillId) ?? skill;
                }
                string actionName = !isMonsterPass ? skill?.DisplayName
                    : pending.WasSkipped ? "행동 불능" : request.Kind == BattleActionKind.Defend ? "방어" : "대기";
                if (actionName != null)
                {
                    PrototypeHudPresenter.SetActiveIfNeeded(_playerSkill, isPlayer);
                    PrototypeHudPresenter.SetActiveIfNeeded(_enemySkill, !isPlayer);
                    TMP_Text label = isPlayer ? _playerSkillName : _enemySkillName;
                    if (label != null)
                    {
                        label.text = actionName;
                    }
                    // 앞 기술의 패널이 남아 있으면 끄고 새로 연다.
                    PrototypeHudPresenter.SetActiveIfNeeded(_skillNamePanel, false);
                    PrototypeHudPresenter.SetShown(_skillNamePanel, true);
                    _isSkillNameShown = true;
                    _skillNameUntil = UIAnimationTime.Now + _skillNameMinSeconds;
                }
            }
            bool isStillActing = isShownAction && pending.ActionId == _shownActionId && !isFinished;
            if (_isSkillNameShown && !isStillActing && UIAnimationTime.Now >= _skillNameUntil)
            {
                _isSkillNameShown = false;
                PrototypeHudPresenter.SetShown(_skillNamePanel, false);
            }
        }

        private void UpdateBossIntro(bool isFinished)
        {
            // 설명 화면이 닫히고 전투 UI가 켜질 때 함께 띄운다.
            if (_isBossIntroPending && !_isEntryPending && !isFinished)
            {
                _isBossIntroPending = false;
                if (_battleInfoPanel != null)
                {
                    _bossIntroUntil = UIAnimationTime.Now + _battleInfoSeconds;
                    PrototypeHudPresenter.SetShown(_battleInfoPanel, true);
                }
            }
            if (_bossIntroUntil >= 0f && (UIAnimationTime.Now >= _bossIntroUntil || isFinished))
            {
                _bossIntroUntil = -1f;
                PrototypeHudPresenter.SetShown(_battleInfoPanel, false);
            }
        }

        private void OpenDescription()
        {
            if (_enemyDescriptionPanel == null || _boss == null)
            {
                return;
            }
            CombatantData data = _boss.Data;
            BattleElement element = _boss.CurrentElement;
            BattleElement weakness = BattleMath.WeaknessOf(element);
            SetText(_descriptionName, data.DisplayName);
            SetText(_descriptionHp, data.MaxHp.ToString());
            SetText(_descriptionMemory, data.MaxMemory.ToString());
            // 배치본의 표기("속성 : 잔상")를 그대로 따른다.
            SetText(_descriptionAttribute, "속성 : " + TutorialMonster.GetElementName(element));
            SetText(_descriptionWeakness, "약점 : " + TutorialMonster.GetElementName(weakness));
            SetIcon(_descriptionAttributeIcon, element);
            SetIcon(_descriptionWeaknessIcon, weakness);
            // 앞서 닫힘 애니메이션으로 꺼진 자식 패널을 다시 켜 두어야 열림 애니메이션이 재생된다.
            foreach (Transform child in _enemyDescriptionPanel.transform)
            {
                PrototypeHudPresenter.SetActiveIfNeeded(child.gameObject, true);
            }
            PrototypeHudPresenter.SetActiveIfNeeded(_enemyDescriptionPanel, true);
            _descriptionUntil = _descriptionSeconds > 0f ? UIAnimationTime.Now + _descriptionSeconds : float.PositiveInfinity;
            _descriptionOffAt = -1f;
            SetMenusHeld(true);
            if (_descriptionBackButton != null)
            {
                PrototypeHudPresenter.SetShown(_descriptionBackButton.gameObject, true);
            }
        }

        private void UpdateDescription(bool isFinished)
        {
            if (_descriptionOffAt >= 0f && UIAnimationTime.Now >= _descriptionOffAt)
            {
                // 설명이 다 닫혔다. 이제 전투 UI가 켜지고 전투가 진행된다.
                _descriptionOffAt = -1f;
                PrototypeHudPresenter.SetActiveIfNeeded(_enemyDescriptionPanel, false);
                _isDescriptionDone = true;
                SetHiddenWithDescription(false);
                // 카메라가 전투 구도로 돌아가는 중이면 도착한 뒤에 몬스터가 움직이기 시작한다.
                if (_cameraPhase == 0)
                {
                    _battle.HoldsMonsterTurns = false;
                }
                _releasesMenusNextFrame = true;
            }
            if (_descriptionUntil < 0f)
            {
                return;
            }
            Keyboard keyboard = Keyboard.current;
            bool isDismissed = GameInputFocus.HasFocus && keyboard != null
                && (keyboard.rKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame);
            if (isDismissed || isFinished || UIAnimationTime.Now >= _descriptionUntil)
            {
                CloseDescription();
            }
        }

        private void CloseDescription()
        {
            if (_descriptionUntil < 0f || _enemyDescriptionPanel == null)
            {
                return;
            }
            _descriptionUntil = -1f;
            // 자식 패널의 닫힘 애니메이션이 끝난 뒤 묶음을 끈다.
            foreach (UIAnimationPlayer player in _enemyDescriptionPanel.GetComponentsInChildren<UIAnimationPlayer>(false))
            {
                player.Close();
            }
            _descriptionOffAt = UIAnimationTime.Now + DescriptionCloseSeconds;
            if (_descriptionBackButton != null)
            {
                PrototypeHudPresenter.SetShown(_descriptionBackButton.gameObject, false);
            }
            if (_cameraPhase == 1)
            {
                // 설명이 닫히는 것과 함께 보스를 중심으로 돌아 전투 구도로 간다.
                _cameraPhase = 2;
                _cameraReturnElapsed = 0f;
                s_isCameraReturning = true;
            }
        }

        private void SetMenusHeld(bool held)
        {
            if (_hud != null)
            {
                _hud.HoldsMenus = held;
            }
        }

        private void SetIcon(Image icon, BattleElement element)
        {
            Sprite sprite = element == BattleElement.Afterimage ? _afterimageIcon
                : element == BattleElement.Imprint ? _imprintIcon
                : element == BattleElement.Oblivion ? _oblivionIcon : null;
            if (icon != null && sprite != null)
            {
                icon.sprite = sprite;
            }
        }

        private static void SetText(TMP_Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        private void HideAll()
        {
            PrototypeHudPresenter.SetActiveIfNeeded(_targetNamePanel, false);
            PrototypeHudPresenter.SetActiveIfNeeded(_skillNamePanel, false);
            PrototypeHudPresenter.SetActiveIfNeeded(_battleEndPanel, false);
            PrototypeHudPresenter.SetActiveIfNeeded(_battleInfoPanel, false);
            PrototypeHudPresenter.SetActiveIfNeeded(_enemyDescriptionPanel, false);
            // 진입 패널은 다음 전투와 컷신 뒤 복귀를 위해 켜진 상태로 돌려 둔다.
            foreach (GameObject panel in _entryPanels)
            {
                PrototypeHudPresenter.SetActiveIfNeeded(panel, true);
            }
            _isEntryPending = false;
            s_isEntryPending = false;
            _shownTargetId = null;
            _shownActionId = -1;
            _isSkillNameShown = false;
            _isEndShown = false;
            _isBossIntroPending = false;
            _bossIntroUntil = -1f;
            _descriptionUntil = -1f;
            _descriptionOffAt = -1f;
            _releasesMenusNextFrame = false;
            _isDescriptionDone = false;
            _boss = null;
            SetMenusHeld(false);
            SetHiddenWithDescription(false);
            _cameraPhase = 0;
            s_isCameraReturning = false;
            if (_battle != null)
            {
                _battle.HoldsMonsterTurns = false;
                _battle.ClearCameraOverride();
            }
        }
    }
}
