using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Battle;
using CK.SemesterProject.Data;
using CK.SemesterProject.Effects;
using CK.SemesterProject.SkillSequence;
using Semester.Enemies;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    public sealed class TutorialBattleController : MonoBehaviour
    {
        [SerializeField, Min(0.1f), Tooltip("행동 결과를 표시한 뒤 다음 행동으로 넘어가는 시간(초)")]
        private float _actionSeconds = 1.2f;
        private const float MinimumBattleSpacing = 4f;
        private const float ArenaMemberSpacing = 2f;
        private static readonly float[] FallbackSpacingScales = { 1f, 0.75f, 0.55f };

        [SerializeField, Min(2f), Tooltip("전투 진입 시 플레이어와 몬스터 사이의 목표 간격(m)")]
        private float _battleSpacing = 7.5f;
        // 기존 씬의 Vector3 설정을 새 XY / Distance 필드로 한 번 이전한다.
        [SerializeField, HideInInspector]
        private Vector3 _battleCameraOffset = new Vector3(2.5f, 1.25f, -1.75f);
        [SerializeField, HideInInspector] private bool _cameraSettingsMigrated;
        [Header("Battle Camera")]
        [SerializeField, Tooltip("플레이어 기준 X: 오른쪽, Y: 높이(m). 전투 간격에 따라 확대되며 실제 전투에서는 장애물/화면 보정을 적용합니다.")]
        private Vector2 _battleCameraOffsetXY = new Vector2(2.5f, 1.25f);
        [SerializeField, Min(0.1f), Tooltip("플레이어 뒤쪽으로 떨어지는 기본 거리(m). 양수일수록 멀어집니다.")]
        private float _battleCameraDistance = 1.75f;
        [SerializeField, Tooltip("전투 방향 기준 카메라 회전(도). X: 내려다보는 각, Y: 좌우(음수 = 적 쪽으로 왼쪽), Z: 롤")]
        private Vector3 _battleCameraAngles = TutorialBattleCamera.DefaultAngles;
        [SerializeField, Tooltip("Play 모드 디버그: true = 전투 구도, false = 탐색 구도. 비전투에서는 카메라만 미리 봅니다. 실제 전투 진입/종료 시 자동 전환됩니다.")]
        private bool _debugBattleCamera;
        [SerializeField, Tooltip("비전투 카메라 미리보기의 대상(선택). 비어 있으면 플레이어 전방 Battle Spacing 지점을 바라봅니다.")]
        private Transform _debugCameraTarget;
        [SerializeField, Range(35f, 65f), Tooltip("전투 카메라의 수직 시야각(도)")]
        private float _battleFieldOfView = 56f;
        [SerializeField, Min(0.1f), Tooltip("전투 진입 카메라가 자리를 잡는 시간(초)")]
        private float _cameraEntrySeconds = 0.85f;
        [SerializeField, Min(0f), Tooltip("대기 중 카메라의 좌우 이동 폭(m)")]
        private float _cameraDrift = 0.09f;
        [SerializeField, Min(0f), Tooltip("행동 시 카메라의 이동 폭(m)")]
        private float _cameraActionTravel = 0.45f;
        [Header("Battle Camera Lock-On")]
        [SerializeField, Range(0f, 1f), Tooltip("전투 카메라 시선이 선택한 적 쪽으로 옮겨 가는 정도. 0이면 적 무리 중심, 1이면 선택한 적")]
        private float _lockOnWeight = 0.65f;
        [SerializeField, Min(0.1f), Tooltip("타깃을 바꿨을 때 록온 시선이 따라가는 속도(1/초)")]
        private float _lockOnFollowSpeed = 5f;
        [Header("Hit Feel")]
        [SerializeField, Range(1f, 2f), Tooltip("플레이어 공격 연출 속도 배율. 클수록 빠르다(궁극기 모션·스킬 시퀀스는 제외).")]
        private float _attackTempo = 1.25f;
        [SerializeField, Range(0f, 0.2f), Tooltip("플레이어 공격이 적중한 순간 동작을 멈추는 시간(초)")]
        private float _hitStopSeconds = 0.07f;
        [SerializeField, Range(0f, 0.3f), Tooltip("적중 순간 화면 흔들림 세기(m)")]
        private float _hitShake = 0.08f;
        [SerializeField, Range(0f, 1f), Tooltip("적중 순간 카메라가 앞으로 튀어 나가는 거리(m)")]
        private float _hitPunch = 0.32f;
        [Header("Attack Camera")]
        [SerializeField, Tooltip("플레이어 공격 시 타격 지점 기준 클로즈업 카메라 오프셋(우/상/전방, m)")]
        private Vector3 _attackCameraOffset = new Vector3(3.2f, 1.1f, -3.95f);
        [SerializeField, Range(0f, 20f), Tooltip("플레이어 공격 클로즈업 시 좁아지는 시야각(도)")]
        private float _attackCameraFovDrop = 2.5f;
        [SerializeField, Range(4f, 30f), Tooltip("공격 클로즈업으로 파고드는 카메라 속도")]
        private float _attackCameraEnterSpeed = 16f;
        [SerializeField, Range(4f, 25f), Tooltip("공격 후 기본 전투 구도로 돌아오는 카메라 속도")]
        private float _attackCameraReturnSpeed = 11f;
        [SerializeField, Range(0.2f, 3f), Tooltip("몬스터 처치 후 HP 바 감소·잔상 연출을 보여 주고 전투를 종료하기까지의 대기 시간(초)")]
        private float _finishDelaySeconds = 1.15f;
        [SerializeField, Min(0f), Tooltip("전투가 끝난 뒤 전투 종료 패널을 보여 주는 최소 시간(초). 이 시간이 지나야 필드로 돌아가는 전환이 시작된다.")]
        private float _finishMinSeconds = 1.4f;
        [SerializeField, Min(0f), Tooltip("전투에 들어가기 전에 필드 UI의 닫힘 애니메이션을 보여 주는 시간(초). 0이면 기다리지 않는다.")]
        private float _fieldCloseSeconds = 0.2f;
        [Header("Battle Setup")]
        [SerializeField, Min(1), Tooltip("DT 미제공 몬스터의 임시 HP. 밸런스 확정값이 아닙니다.")]
        private int _monsterHp = 600;
        [SerializeField, Min(1), Tooltip("DT 미제공 몬스터의 임시 초기 메모리")]
        private int _monsterMemory = 100;
        [SerializeField, Min(0), Tooltip("몬스터 접촉으로 진입할 때 몬스터가 얻는 추가 메모리")]
        private int _collisionMemoryBonus = 1;
        [SerializeField, Range(1, 3), Tooltip("전투 참여 몬스터 수. 접촉한 몬스터와 가까운 살아 있는 필드 몬스터를 선택합니다. 부족하면 현재 수로 진입합니다.")]
        private int _encounterSize = 1;
        [SerializeField, Tooltip("필드 좌클릭/접촉 자동 진입 사용. 조합 선택 테스트 씬에서는 끕니다.")]
        private bool _automaticEncounters = true;
        [SerializeField, Tooltip("전투 전용 장소의 중심(선택). 지정하면 전투 시작 시 플레이어와 참여 몬스터를 이곳으로 옮겨 싸우고, 종료 후 원래 자리로 돌려보냅니다. 플레이어는 중심의 -Z(뒤), 몬스터는 +Z(앞) 쪽에 섭니다.")]
        private Transform _battleArena;
        [SerializeField, Tooltip("튜토리얼 플레이어 이동 컴포넌트")]
        private PlayerMovement _movement;
        [SerializeField, Tooltip("필드 카메라 입력")]
        private CameraController _orbit;
        [SerializeField, Tooltip("메인 카메라")]
        private Camera _camera;
        [SerializeField, Tooltip("필드 카메라 제어기")]
        private CinemachineBrain _brain;
        [SerializeField, Tooltip("탐색 중 동작할 박스 몬스터")]
        private EnemyStateMachine[] _enemies = Array.Empty<EnemyStateMachine>();
        [SerializeField, Tooltip("가져온 캐릭터 DT")]
        private CharacterDatabase _characters;
        [SerializeField, Tooltip("사용할 캐릭터 ID")]
        private string _characterId = "CH00";
        [SerializeField, Tooltip("기존 Skill_DT CSV")]
        private TextAsset _skillTable;
        [SerializeField, Tooltip("기본 스킬의 각성 전·후 데이터와 연출, 각성 BP 비용")]
        private BasicSkillEnhancementAsset _basicSkillEnhancement;
        [SerializeField, Tooltip("원본 필드 UI. 전투 중 표시만 잠시 숨깁니다.")]
        private GameObject _fieldUI;
        [SerializeField, Tooltip("필드 UI와 별개인 전투 조작 패널")]
        private GameObject _battleUI;
        [SerializeField, Tooltip("전투 전용 HP 슬라이더")]
        private Slider _hpBar;
        [SerializeField, Tooltip("필드 HP 표시. 전투와 같은 플레이어 상태를 사용합니다.")]
        private Slider _fieldHpBar;
        [SerializeField, Tooltip("선택: 필드 학생증의 메모리 바. 비워 두면 갱신하지 않는다.")]
        private Slider _fieldMemoryBar;
        [SerializeField, Tooltip("필드 HP·메모리 수치 표시")]
        private TMP_Text _fieldVitals;
        [SerializeField, Tooltip("필드 HP·메모리 글자(_fieldVitals)가 비어 있을 때 HP 바 위에 새로 만든다. 글자를 뺀 배치에서는 끈다.")]
        private bool _createsFieldVitalsLabel = true;
        [SerializeField, Tooltip("전투 전용 스킬 버튼 3개")]
        private Button[] _skillButtons;
        [SerializeField, Tooltip("투자 단계 버튼")]
        private Button _investmentButton;
        [SerializeField, Tooltip("방어 버튼")]
        private Button _defendButton;
        [SerializeField, Tooltip("결과 확인 버튼")]
        private Button _continueButton;
        [SerializeField, Tooltip("HP·메모리·폭주 표시")]
        private TMP_Text _status;
        [SerializeField, Tooltip("행동 순서와 몬스터 상태 표시")]
        private TMP_Text _enemyStatus;
        [SerializeField, Tooltip("행동 결과와 탐색 조작 안내")]
        private TMP_Text _notice;
        [SerializeField, Tooltip("메모리 투자 비용 표시")]
        private TMP_Text _investmentLabel;
        [SerializeField, Tooltip("전투 대상 선택 버튼 3개. 숫자 1~3 키로도 선택할 수 있습니다.")]
        private Button[] _targetButtons;

        [Serializable]
        private struct SkillCinematicBinding
        {
            public string SkillId;
            public SkillCinematic Cinematic;
        }

        [Header("Skill Cinematics")]
        [SerializeField, Tooltip("끄면 플레이어 스킬의 시퀀스·궁극기 컷신·스킬 모션·공격 클로즈업(줌인) 카메라를 모두 건너뜁니다. 몬스터 공격 연출은 그대로입니다")]
        private bool _isSkillPresentationEnabled;
        [SerializeField, Tooltip("전투에서 쓰러진 적의 퇴장 연출(피격 모션 → 글리치·파편 → 사라짐). 글리치 머티리얼을 비우면 바로 사라집니다")]
        private EnemyDeathEffect.Settings _enemyDeath = new EnemyDeathEffect.Settings();
        [SerializeField, Tooltip("스킬별 타임라인 연출(이펙터 시네머신 연출). 지정하면 사용 시 연출 카메라로 넘겨 재생합니다")]
        private SkillCinematicBinding[] _skillCinematics = Array.Empty<SkillCinematicBinding>();

        [Header("Skill Cutscene")]
        [SerializeField, Tooltip("스킬별 완성 컷신(Timeline 프리팹) 재생을 맡는 컴포넌트. 비워 두면 같은 오브젝트에서 찾습니다")]
        private TutorialSkillCutscene _skillCutscene;
        // 스킬 연출 스튜디오 시퀀스 재생기(선택). 연결된 스킬은 기존 임시 연출 대신 시퀀스를 재생한다.
        private TutorialSkillSequenceRunner _sequenceRunner;
        private long _sequenceActionId = -1;
        private long _teleportSequenceActionId = -1;

        [Header("Screen Transition")]
        [SerializeField, Tooltip("전투 진입(깨짐·갈라짐)과 자동 전투 종료(겹 띠)의 화면 전환. 비워 두면 씬에서 찾고, 없으면 전환 없이 바로 바뀝니다")]
        private BattleTransitionPlayer _transitionPlayer;
        // 전투 종료 전환이 화면을 덮는 중이면 종료 처리를 다시 시작하지 않는다.
        private bool _isEndTransitionPlaying;

        [Header("Cinematic Camera")]
        [SerializeField, Min(0f), Tooltip("스킬 연출 카메라(Ult_cam 등)를 시선 반대 방향으로 물리는 거리(m). 이펙트가 화면에 들어오도록 원본 카메라보다 멀리 잡습니다")]
        private float _cinematicPullback = 1.5f;
        [SerializeField, Range(1f, 2f), Tooltip("스킬 연출 카메라 시야각 배율. 1이면 원본 그대로")]
        private float _cinematicFieldOfViewScale = 1.25f;

        [Header("Cheat (Editor/Development)")]
        [SerializeField, Tooltip("치트 키 사용. 켜 두면 에디터와 빌드(exe) 모두에서 동작합니다. 배포용 빌드에서는 끄세요")]
        private bool _enableCheats = true;
        [Header("대상 지정")]
        [SerializeField, Tooltip("살아 있는 적이 하나뿐이면 플레이어 차례에 클릭 없이 그 적을 대상으로 지정한다.")]
        private bool _autoSelectsOnlyTarget = true;
        [SerializeField, Tooltip("누르면 플레이어 폭주 게이지를 채웁니다(특수·궁극기 테스트용)")]
        private Key _rageCheatKey = Key.F9;
        [SerializeField, Range(0, 90), Tooltip("치트로 채울 폭주 값. 91 이상은 폭주(과열)로 행동 불능이 되므로 90까지")]
        private int _rageCheatValue = 90;
        [SerializeField, Tooltip("켜면 전투에서 플레이어 메모리가 늘 최대이고, 폭주는 과열 직전(90)으로 유지되며, 과열·메모리 고갈로 턴을 잃지 않습니다. 빌드에서도 적용됩니다.")]
        private bool _unlimitedPlayerResources;
        [SerializeField, Tooltip("TODO 테스트 버전: 보스 페이즈 약점 변경, 약점 처치 추가 행동, 각성 잔상 반격·각인 도트·망각 추가 사출을 켭니다. 다음 전투부터 적용됩니다")]
        private bool _useBattleExperiment;
        [SerializeField, Tooltip("전투 중: 몬스터를 모두 쓰러뜨려 바로 승리합니다(행동 입력 차례일 때)")]
        private Key _winCheatKey = Key.F10;
        [SerializeField, Tooltip("필드·전투: 플레이어 HP·메모리를 최대로 채웁니다")]
        private Key _healCheatKey = Key.F11;
        [SerializeField, Tooltip("필드·전투: 게임을 처음(시작 연출)부터 다시 시작합니다. 플레이 상태도 초기화됩니다")]
        private Key _restartCheatKey = Key.F12;
        [SerializeField, Tooltip("필드: 보스방 입구(재시작 지점)로 순간이동합니다")]
        private Key _bossWarpCheatKey = Key.F8;
        [SerializeField, Tooltip("보스방 순간이동 위치. 비우면 이름이 Boss_RetryPoint인 오브젝트를 찾습니다")]
        private Transform _bossWarpPoint;
        [SerializeField, Tooltip("필드: 다음 중간 체크포인트로 순간이동합니다. Shift와 함께 누르면 이전 체크포인트로 갑니다")]
        private Key _checkpointCheatKey = Key.F7;

        [SerializeField, Min(0f), Tooltip("걷기 발소리 반경(m)")]
        private float _walkNoiseRadius = 3f;
        [SerializeField, Min(0f), Tooltip("달리기 발소리 반경(m)")]
        private float _sprintNoiseRadius = 8f;

        [Header("필드 선제공격")]
        [SerializeField, Min(0.5f), Tooltip("좌클릭 선제공격 사거리(m). 이 안에서 시야가 트인 가장 가까운 몬스터가 외곽선으로 강조되고, 클릭하면 그 앞까지 돌진해 벱니다.")]
        private float _fieldStrikeRange = 4.5f;
        [SerializeField, Min(0f), Tooltip("사거리 안에 몬스터가 없을 때 헛스윙하며 앞으로 돌진하는 거리(m). 0이면 제자리에서 휘두릅니다.")]
        private float _fieldStrikeWhiffDashDistance = 1.5f;
        [SerializeField, Min(0f), Tooltip("몬스터와 맞닿은 뒤 몬스터 선공 전투가 시작되기까지 기다리는 시간(초). 이 사이에 좌클릭하면 선제공격이 됩니다.")]
        private float _monsterCollisionGraceSeconds = 0.4f;
        [SerializeField, Range(0f, 0.5f), Tooltip("선제공격이 적중한 순간 화면을 멈추고 흔드는 시간(초). 이 뒤에 전투 전환이 시작됩니다. 0이면 바로 진입합니다.")]
        private float _fieldStrikeHitStopSeconds = 0.18f;
        [SerializeField, Tooltip("선제공격 적중 소리(선택)")]
        private AudioClip _fieldStrikeHitClip;
        [SerializeField, Tooltip("사거리 안에 대상이 없을 때 좌클릭하면 나는 헛스윙 소리(선택)")]
        private AudioClip _fieldStrikeWhiffClip;
        [SerializeField, Tooltip("선제공격 때 재생할 플레이어 Animator 상태 이름. 비우거나 컨트롤러에 없으면 모션·돌진 없이 바로 판정합니다. TODO: 애니메이터가 만든 선제공격 모션을 넣고 아래 시점들을 맞춘다.")]
        private string _fieldStrikeAnimatorState = "";
        [SerializeField, Min(0f), Tooltip("모션에서 잘라 쓸 구간의 시작(원본 클립 기준 초). 대기 자세와 같은 프레임에서 시작해야 튀지 않고 이어집니다.")]
        private float _fieldStrikeStartSeconds = 0f;
        [SerializeField, Min(0f), Tooltip("칼이 닿는 순간(원본 클립 기준 초). 이때 소리·히트스톱이 납니다.")]
        private float _fieldStrikeImpactSeconds = 0.3f;
        [SerializeField, Min(0f), Tooltip("칼 궤적을 그만 그리는 시점(원본 클립 기준 초). 내리치기가 끝난 순간에 맞춥니다.")]
        private float _fieldStrikeSwingEndSeconds = 0.42f;
        [SerializeField, Min(0f), Tooltip("적중 때 슬로우모션으로 보여 줄 구간의 끝(원본 클립 기준 초). 베고 난 끝 자세에서 멈춘 순간에 맞춥니다.")]
        private float _fieldStrikeEndSeconds = 0.6f;
        [SerializeField, Min(0f), Tooltip("헛스윙 때 이동 모션으로 돌아가는 시점(원본 클립 기준 초). 내딛은 발이 대기 자리로 돌아온 순간에 맞춥니다.")]
        private float _fieldStrikeWhiffEndSeconds = 1.1f;
        [SerializeField, Tooltip("칼 궤적 재질(CK/FieldSlashTrail). 비우면 궤적을 그리지 않습니다.")]
        private Material _fieldSlashTrailMaterial;
        [SerializeField, Range(0.5f, 3f), Tooltip("필드 선제공격 모션 재생 배속. 클수록 클릭 후 타격까지 짧아집니다.")]
        private float _fieldStrikeMotionSpeed = 1.4f;
        [SerializeField, Range(0.05f, 1f), Tooltip("선제공격 적중 뒤 남은 베기 모션을 보여 주는 슬로우모션 시간 배율. 1이면 슬로우 없이 바로 전투에 들어갑니다.")]
        private float _fieldStrikeSlowTimeScale = 0.25f;
        [SerializeField, Range(0f, 0.8f), Tooltip("적중 연출 동안 카메라가 두 캐릭터 사이로 다가가는 비율(카메라~초점 거리 기준). 0이면 확대하지 않습니다.")]
        private float _fieldStrikeZoom = 0.3f;

        private const float HitImpulseDecay = 14f;
        private const float FieldStrikeFadeSeconds = 0.1f;
        private const float FieldStrikeVanishStart = 2f / 30f;
        private const float FieldStrikeVanishEnd = 9f / 30f;
        private const float HitShakeFrequency = 55f;
        // 선제공격 히트스톱 동안의 시간 배율. 0이면 코루틴 대기가 멈추지 않도록 실제 시간으로 잰다.
        private const float FieldStrikeTimeScale = 0.05f;
        private const float MonsterCollisionDistance = 1.15f;
        // 돌진이 멈추는 몬스터 중심까지의 거리(m). 칼이 닿을 만큼 붙되 몸이 겹치지 않게 한다.
        private const float StrikeContactDistance = 1.4f;
        // 적중 연출의 카메라 초점 높이(m)·위치(플레이어 0~적 1)와 초점에 다가갈 수 있는 최소 거리(m), 끝 자세를 보여 주는 시간(실제 초).
        private const float StrikeFocusHeight = 1.1f;
        private const float StrikeFocusTowardEnemy = 0.6f;
        private const float StrikeZoomMinDistance = 2.6f;
        private const float StrikeZoomRollDegrees = 4f;
        private const float StrikeEndHoldSeconds = 0.15f;
        // 적중 순간 화면에 빛줄기가 그어지는 시간(실제 초)과, 전투 전환이 이어받지 못했을 때 더 기다리는 여유(실제 초).
        private const float StrikeSlashDrawSeconds = 0.3f;
        private const float StrikeSlashHoldMarginSeconds = 0.3f;

        private AudioSource _fieldStrikeAudio;
        private EnemyStateMachine _fieldStrikeTarget;
        private bool _isFieldStrikePlaying;
        // 몬스터와 맞닿기 시작한 시각. 떨어지면 -1.
        private float _monsterContactTime = -1f;
        private bool _hasFieldStrikeMotion;
        private readonly SlashActorVisibility _fieldStrikeVisibility = new();
        private FieldSlashTrail _fieldSlashTrail;
        private float _fieldStrikeAnimatorSpeed = 1f;
        // 선제공격 적중 뒤 전투 전환 화면을 찍을 때까지 확대 구도를 유지할 대상. null이면 유지하지 않는다.
        private EnemyStateMachine _strikeCameraEnemy;

        private Vector3 _lockOnPoint;
        private bool _hasLockOnPoint;
        private float _hitStopRemaining;
        private float _hitImpulse;
        private long _hitStopActionId = -1;
        private float _attackCameraWeight;
        private float _finishDelayRemaining = -1f;
        private float _lastEnemyDamageTime = float.NegativeInfinity;
        private BattleSnapshot _cachedSnapshot;
        private readonly Dictionary<GameObject, bool> _backgroundEnemyStates = new Dictionary<GameObject, bool>();
        private readonly MonsterAi _ai = new MonsterAi();
        private BattleSession _session;
        private CombatantData _playerData;
        private SkillData[] _baseSkills;
        private SkillData[] _skills;
        private TMP_Text[] _skillLabels;
        private BattleActionResolver _damagePredictor;
        private bool _isTestAwakeningAll;
        private bool _hasRecordedBattleResult;
        private EnemyStateMachine _encounter;
        private TutorialBattleFormation _formation;
        private EnemyStateMachine[] _encounterMembers = Array.Empty<EnemyStateMachine>();
        private TutorialBattleActionPresentation[] _presentations = Array.Empty<TutorialBattleActionPresentation>();
        private TutorialBattleActionPresentation[] _monsterPresentations = Array.Empty<TutorialBattleActionPresentation>();
        private BattleDamageLabels _damageLabels;
        // 이번 플레이어 공격으로 적마다 띄울 피해 숫자 합계·약점 여부와, 그중 이미 띄운 비율(0 = 아직 안 띄움, 1 = 다 띄움).
        private readonly Dictionary<string, int> _enemyLabelDamage = new Dictionary<string, int>();
        private readonly Dictionary<string, bool> _enemyLabelWeak = new Dictionary<string, bool>();
        private float _enemyLabelShown = 1f;
        private string _targetId = "monster";
        private Vector3 _playerHome;
        private Vector3 _enemyCenter;
        private UnityEngine.Events.UnityAction[] _targetActions;
        private CharacterController _characterController;
        private Animator _animator;
        private PlayerBattleAnimation _battleAnimation;
        // 플레이어 행동 모션(궁극기 등)을 재생 중인 행동과 그 길이. 연출은 모션이 끝날 때까지 기다린다.
        private long _playerMotionActionId = -1;
        // 몬스터 공격이 플레이어에게 닿는 순간을 기다리는 행동. 닿기 전까지 화면에는 맞기 전 HP를 보여 주고,
        // 닿는 순간 HP 표시를 줄이며 피격 모션을 재생한다. 전투 계산(세션)은 행동 제출 때 이미 끝나 있다.
        private const float MaxHitWaitSeconds = 4f;
        private long _monsterHitActionId = -1;
        private bool _hasMonsterHitLanded = true;
        private float _monsterHitElapsed;
        private float _monsterHitTailSeconds;
        private int _playerHpBeforeHit;
        // TODO 테스트 버전: 실험 규칙의 잔상 반격. 몬스터 공격과 피격 모션이 끝나면 플레이어가 잔상 일반 공격(SK00) 시퀀스로 되받아친다.
        // 공격자 HP 표시는 반격 모션이 닿는 순간까지 맞기 전 값으로 둔다. 반격이 닿으면 _counterAttackerId를 비운다.
        private const string CounterSkillId = "SK00";
        private string _counterAttackerId;
        private int _counterAttackerHpBeforeHit;
        private long _counterActionId = -1;
        private LevelDesign.MonsterAnimationDriver _monsterHitDriver;
        // 플레이어 공격이 적에게 닿는 순간을 기다리는 행동. 닿기 전까지 적 HP는 맞기 전 값으로 보이고,
        // 타격마다(다단 히트면 나눠서) 줄어든다. 키는 적 InstanceId, 값은 맞기 전 HP.
        private readonly Dictionary<string, int> _enemyHpBeforeHit = new Dictionary<string, int>();
        private float _enemyDamageShown = 1f;
        private int _monsterHitAttackCount;
        private float _playerMotionSeconds;
        private bool _playerMotionApproaches = true;
        // 연출 카메라(궁극기의 Ult_cam)로 보고 있는지와, 끝나면 되돌아갈 그 직전의 전투 시점.
        private bool _isCinematicCameraActive;
        private Pose _cinematicReturnPose;
        private float _cinematicReturnFieldOfView;
        private bool[] _enemyEnabled;
        private bool _enemiesPaused;
        private LevelDesign.LevelProgress _levelProgress;

        /// <summary>
        /// 전투·컷신으로 필드 몬스터가 멈춘 동안 true. 몬스터 AI(EnemyStateMachine)를 거치지 않고
        /// 에이전트를 직접 움직이는 연출(EnemyRoutePreset 등)도 이 값을 보고 멈춘다.
        /// </summary>
        public static bool AreFieldEnemiesPaused { get; private set; }
        private bool _fieldUIWasActive;
        private bool _movementEnabled;
        private bool _orbitEnabled;
        private bool _brainEnabled;
        private bool _isInBattleArena;
        private Pose _arenaReturnPlayerPose;
        private Pose[] _arenaReturnMemberPoses = Array.Empty<Pose>();
        private float _animatorSpeed;
        private Vector3 _spawn;
        private Vector3 _cameraPosition;
        private Quaternion _cameraRotation;
        private float _cameraFieldOfView;
        private bool _cameraWasOrthographic;
        private Pose _battleCameraPose;
        private float _cameraTime;
        private PlayerRuntimeState _playerState;
        private int _investment;
        private float _elapsed;
        private BattleActionResult _timedPresentation;
        private float _presentationSeconds;
        private float _encounterCooldown;
        private float _nextFootstep;
        private Vector3 _lastPlayerPosition;
        private UnityEngine.Events.UnityAction[] _skillActions;
        private TutorialBattleCameraPreview _cameraPreview;
        private readonly TutorialBattleTargetHighlight _targetHighlight = new TutorialBattleTargetHighlight();
        private bool _isBattleCameraActive;

        private Vector3 ConfiguredCameraOffset => new Vector3(
            _battleCameraOffsetXY.x, _battleCameraOffsetXY.y, -_battleCameraDistance);

        private float PresentationSeconds
        {
            get
            {
                BattleActionResult pending = _session?.PendingResult;
                if (pending == null)
                {
                    _timedPresentation = null;
                    return _actionSeconds;
                }
                if (ReferenceEquals(_timedPresentation, pending))
                {
                    return GetMotionAwareSeconds(pending, _presentationSeconds);
                }
                bool isPlayerSkill = pending != null && pending.Request.ActorId == "player"
                    && pending.Request.Kind == BattleActionKind.Skill && !pending.WasSkipped
                    && !pending.IsTurnStartEffect && _basicSkillEnhancement != null;
                _timedPresentation = pending;
                _presentationSeconds = _actionSeconds;
                if (isPlayerSkill)
                {
                    string skillId = pending.Request.SkillId;
                    int stage = _basicSkillEnhancement.GetStage(skillId);
                    // 스킬 시퀀스는 자체 타임라인 길이를 따르므로 빠르게 돌리지 않는다.
                    _presentationSeconds = pending.ActionId == _sequenceActionId
                        ? _basicSkillEnhancement.GetPresentationSeconds(skillId, stage, _actionSeconds)
                        : _basicSkillEnhancement.GetPlayerPresentationSeconds(skillId, stage, _actionSeconds, _attackTempo);
                }
                return GetMotionAwareSeconds(pending, _presentationSeconds);
            }
        }

        // 플레이어 행동 모션(궁극기 등)이 연출 시간보다 길면 모션이 끝날 때까지 기다린다.
        private float GetMotionAwareSeconds(BattleActionResult pending, float seconds)
        {
            return pending != null && pending.ActionId == _playerMotionActionId ? Mathf.Max(seconds, _playerMotionSeconds) : seconds;
        }

        public event Action<BattleOutcome> FieldBattleEnded;

        public void SetRespawnPoint(Vector3 position)
        {
            _spawn = position;
        }

        public bool IsInBattle => _session != null;

        // TutorialSkillCutscene이 컷신 동안 카메라·플레이어·적을 다루기 위한 최소한의 접근.
        public Camera BattleCamera => _camera;
        public CinemachineBrain BattleBrain => _brain;
        public Transform PlayerRoot => _movement.transform;
        public IReadOnlyList<EnemyStateMachine> EncounterMembers => _encounterMembers;
        public void PlacePlayer(Vector3 position, Quaternion rotation) => SetPlayerPose(position, rotation);

        public void SetBattleUiVisible(bool visible)
        {
            _battleUI.SetActive(visible);
            if (visible && IsInBattle)
            {
                RefreshUI();
            }
        }

        private bool IsSkillCutscenePlaying => _skillCutscene != null && _skillCutscene.IsPlaying;
        public bool IsTestAwakeningAll => _isTestAwakeningAll;
        public bool IsBattleExperimentOn => _useBattleExperiment;
        // BattleExperimentPresenter가 실험 규칙 결과를 연출하기 위한 최소한의 접근.
        public BattleActionResult PendingResult => _session?.PendingResult;
        // 보스 페이즈(속성 변경) 규칙. 실험 규칙이 꺼져 있으면 null.
        public BattleExperimentRules ExperimentRules => _session?.Rules.Experiment;
        public bool HasMonsterHitLanded => _hasMonsterHitLanded;
        public PlayerRuntimeState PlayerState => _playerState;
        public IReadOnlyList<SkillData> BaseSkills => _baseSkills;
        public BasicSkillEnhancementAsset SkillEnhancement => _basicSkillEnhancement;

        public bool IsAwakened(SkillData skill)
        {
            return skill != null && skill.IsAwakened;
        }

        public void ToggleTestAwakening()
        {
            if (IsInBattle || _playerData == null || !enabled)
            {
                return;
            }
            // 테스트 편의를 위한 전체 각성 전환이다. 실제 BP·각성 기록은 변경하지 않는다.
            _isTestAwakeningAll = !_isTestAwakeningAll;
            RefreshPlayerData();
        }

        // TODO 테스트 버전: 실험 전투 규칙 전환. 전투 중에는 바꾸지 않는다.
        public void ToggleBattleExperiment()
        {
            if (!IsInBattle)
            {
                _useBattleExperiment = !_useBattleExperiment;
            }
        }

        public void AppendNotice(string text)
        {
            if (_notice != null && !string.IsNullOrEmpty(text))
            {
                _notice.text += " · " + text;
            }
        }
        private IReadOnlyList<BattleHistoryEntry> _lastHistory = Array.Empty<BattleHistoryEntry>();
        public IReadOnlyList<BattleHistoryEntry> History => _session?.History ?? _lastHistory;
        public BattleSnapshot Snapshot => _session == null ? null : _cachedSnapshot ?? (_cachedSnapshot = _session.GetSnapshot());
        public IReadOnlyList<SkillData> Skills => _skills ?? Array.Empty<SkillData>();
        public CombatantData PlayerData => _playerData;
        public int InvestmentStage => _investment;
        public string TargetId => _targetId;
        public bool HasSelectedBattleTarget { get; private set; }
        public bool CanChooseAction => CanInput(Snapshot);
        /// <summary>켜 두면 몬스터가 자기 차례에도 행동을 시작하지 않고 기다린다. 보스 설명 화면이 떠 있는 동안 쓴다.</summary>
        public bool HoldsMonsterTurns { get; set; }
        /// <summary>전투 안내 팝업이 뜨기를 기다리는 동안 몬스터가 먼저 행동하지 않게 한다. 안내가 뜨면 풀린다.</summary>
        public bool HoldsMonsterTurnsForGuide { get; set; }
        /// <summary>전투 진입·종료 화면 전환(깨짐, 줄무늬)이 아직 화면을 덮고 있는지.</summary>
        public bool IsTransitionPlaying => _transitionPlayer != null && _transitionPlayer.IsPlaying;
        /// <summary>이번 전투의 기본 카메라 구도(전투 진입 때 정한 자리).</summary>
        public Pose BattleCameraPose => _battleCameraPose;
        /// <summary>전투마다 새로 만들어지는 값. 같은 프레임에 전투가 끝나고 다시 시작돼도 서로 다른 전투임을 알 수 있다.</summary>
        public object BattleIdentity => _session;
        /// <summary>
        /// 전투 밖에서 보여 줄 폭주 에너지. 다음 전투가 시작할 값과 같다
        /// (자원 무제한 설정이면 과열 직전 값으로 유지되고, 아니면 0에서 시작한다).
        /// </summary>
        public int FieldRageEnergy => _unlimitedPlayerResources ? BattleCombatRules.OverheatThreshold - 1 : 0;

        private bool _hasCameraOverride;
        private Vector3 _cameraOverridePosition;
        private Quaternion _cameraOverrideRotation = Quaternion.identity;
        private float _cameraOverrideFieldOfView;

        /// <summary>전투의 기본 화각(도).</summary>
        public float BattleFieldOfView => _battleFieldOfView;

        /// <summary>
        /// 전투 카메라를 잠시 바깥(보스 등장 연출 등)에서 정한 자리에 둔다. 매 프레임 불러 움직일 수 있다.
        /// fieldOfView가 0 이하면 화각은 건드리지 않는다.
        /// </summary>
        public void SetCameraOverride(Vector3 position, Quaternion rotation, float fieldOfView = 0f)
        {
            _hasCameraOverride = true;
            _cameraOverridePosition = position;
            _cameraOverrideRotation = rotation;
            _cameraOverrideFieldOfView = fieldOfView;
        }

        /// <summary>카메라를 전투의 기본 구도 계산으로 돌려준다.</summary>
        public void ClearCameraOverride()
        {
            _hasCameraOverride = false;
        }

        public int GetInvestmentCost(int stage)
        {
            return _session == null ? 0 : _session.Rules.GetStageCost(_playerData, stage);
        }

        public void SetInvestmentStage(int stage)
        {
            if (!CanChooseAction || stage < 0 || stage > 5)
            {
                return;
            }
            _investment = stage;
            RefreshUI();
        }

        private void Awake()
        {
            // 씬을 다시 불러와도 지난 판의 멈춤 상태가 남지 않게 한다.
            AreFieldEnemiesPaused = false;
            MigrateCameraSettings();
            if (_skillCutscene == null)
            {
                _skillCutscene = GetComponent<TutorialSkillCutscene>();
            }
            if (_transitionPlayer == null)
            {
                _transitionPlayer = FindFirstObjectByType<BattleTransitionPlayer>();
            }
            if (_skillCutscene != null)
            {
                _skillCutscene.HitReached += OnCutsceneHitReached;
            }
            _damageLabels = GetComponent<BattleDamageLabels>();
            _fieldStrikeAudio = gameObject.AddComponent<AudioSource>();
            _fieldStrikeAudio.playOnAwake = false;
            CK.SemesterProject.Audio.GameAudioSettings.Register(_fieldStrikeAudio, CK.SemesterProject.Audio.AudioChannel.Sfx);
            if (_movement != null)
            {
                _fieldSlashTrail = FieldSlashTrail.Create(_movement.transform, _fieldSlashTrailMaterial);
            }
            _sequenceRunner = GetComponent<TutorialSkillSequenceRunner>();
            if (_sequenceRunner != null)
            {
                _sequenceRunner.HitReached += OnSequenceHitReached;
            }
            // 에디터에서 지운 적이 목록에 빈 칸으로 남아 있을 수 있으므로 빼고 쓴다.
            _enemies = _enemies == null ? Array.Empty<EnemyStateMachine>() : _enemies.Where(enemy => enemy != null).ToArray();
            if (_movement == null || _orbit == null || _camera == null || _brain == null || _characters == null
                || _fieldUI == null || _skillTable == null || _basicSkillEnhancement == null
                || _battleUI == null
                || _hpBar == null || _skillButtons == null || _skillButtons.Length != 3
                || _investmentButton == null || _defendButton == null || _continueButton == null
                || _status == null || _enemyStatus == null || _notice == null || _investmentLabel == null)
            {
                Debug.LogError("TutorialBattleController: 씬의 전투 참조가 누락되었습니다.", this);
                enabled = false;
                return;
            }
            try
            {
                _baseSkills = SkillTable.LoadCsv(_skillTable.text).ToArray();
                CreateAdditionalSkillButtons();
                _playerState = PlayerSessionState.Current;
                RefreshPlayerData();
            }
            catch (Exception exception)
            {
                Debug.LogError("TutorialBattleController: " + exception.Message, this);
                enabled = false;
                return;
            }
            _characterController = _movement.GetComponent<CharacterController>();
            _animator = _movement.GetComponentsInChildren<Animator>()
                .FirstOrDefault(animator => animator.enabled && animator.runtimeAnimatorController != null);
            _battleAnimation = _movement.GetComponentInChildren<PlayerBattleAnimation>();
            _spawn = _movement.transform.position;
            _lastPlayerPosition = _spawn;
            _playerState.Initialize(_playerData);
            _playerState.RestoreFieldMemory();
            InitializeFieldVitals();
            _playerState.Changed += RefreshFieldVitals;
            RefreshFieldVitals();
            _enemyEnabled = new bool[_enemies.Length];
            ConfigureSkillLayout();
            _skillActions = new UnityEngine.Events.UnityAction[_skills.Length];
            for (int i = 0; i < _skills.Length; i++)
            {
                int index = i;
                _skillActions[i] = () => UseSkill(index);
                _skillButtons[i].onClick.AddListener(_skillActions[i]);
            }
            _investmentButton.onClick.AddListener(CycleInvestment);
            _defendButton.onClick.AddListener(Defend);
            _continueButton.onClick.AddListener(ReturnToExploration);
            if (_targetButtons != null)
            {
                _targetActions = new UnityEngine.Events.UnityAction[_targetButtons.Length];
                for (int i = 0; i < _targetButtons.Length; i++)
                {
                    int index = i;
                    _targetActions[i] = () => SelectTarget(index);
                    if (_targetButtons[i] != null)
                    {
                        _targetButtons[i].onClick.AddListener(_targetActions[i]);
                    }
                }
            }
            _battleUI.SetActive(false);
            _notice.text = _enemies.Any(enemy => enemy != null)
                ? "WASD 이동 · 가까운 몬스터에 좌클릭 선제 진입 · Q 소리"
                : "WASD 이동 · SHIFT 달리기";
        }

        private void Update()
        {
            if (HandleCheatKeys())
            {
                return;
            }
            if (!IsInBattle)
            {
                UpdateCameraPreview();
                if (_cameraPreview != null)
                {
                    return;
                }
                if (_automaticEncounters)
                {
                    UpdateExploration();
                }
                return;
            }
            if (_enableCheats && GameInputFocus.HasFocus && Keyboard.current != null
                && Keyboard.current[_rageCheatKey].wasPressedThisFrame)
            {
                DebugFillRage();
            }
            if (_cameraTime < _cameraEntrySeconds)
            {
                return;
            }
            Mouse targetingMouse = Mouse.current;
            if (CanInput(Snapshot) && GameInputFocus.HasFocus && targetingMouse != null
                && targetingMouse.leftButton.wasPressedThisFrame
                && (UnityEngine.EventSystems.EventSystem.current == null
                    || !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()))
            {
                TrySelectBattleTargetAtScreenPoint(targetingMouse.position.ReadValue());
            }
            // 히트스톱 동안에는 연출 시간을 멈춰 공격 모션·밀림이 그 자리에 잠깐 멈춘다.
            if (_hitStopRemaining > 0f)
            {
                _hitStopRemaining -= Time.unscaledDeltaTime;
            }
            else
            {
                _elapsed += Time.deltaTime;
            }
            BattleSnapshot snapshot = Snapshot;
            if (snapshot != null && snapshot.Phase == BattlePhase.Finished)
            {
                if (_isEndTransitionPlaying)
                {
                    // 전환 오브젝트가 도중에 꺼져 덮임 콜백이 오지 않으면 그대로 필드로 돌아간다.
                    if (_transitionPlayer == null || !_transitionPlayer.IsPlaying)
                    {
                        OnEndTransitionCovered();
                    }
                    return;
                }
                // 몬스터가 쓰러진 직후에는 HP 바 감소·잔상 연출이 끝날 때까지 잠시 기다린 뒤 전투를 종료한다.
                if (_finishDelayRemaining < 0f)
                {
                    float elapsedSinceDamage = Time.unscaledTime - _lastEnemyDamageTime;
                    _finishDelayRemaining = Mathf.Max(0.45f, _finishMinSeconds, _finishDelaySeconds - elapsedSinceDamage);
                    // 지속 피해처럼 맞는 순간이 없는 피해로 쓰러졌으면 여기서 사망 모션을 재생하고 다 보여 준 뒤 닫는다.
                    if (_battleAnimation != null && !_battleAnimation.IsDead
                        && snapshot.Combatants.Any(unit => unit.InstanceId == "player" && unit.IsDead))
                    {
                        _finishDelayRemaining = Mathf.Max(_finishDelayRemaining, _battleAnimation.PlayDeath() + _finishMinSeconds);
                    }
                }
                _finishDelayRemaining = Mathf.Max(0f, _finishDelayRemaining - Time.unscaledDeltaTime);
                // 쓰러진 적의 퇴장 연출(글리치)이 끝난 뒤에 전투를 닫는다.
                if (_finishDelayRemaining <= 0f && EnemyDeathEffect.PlayingCount == 0)
                {
                    _finishDelayRemaining = -1f;
                    ReturnToExplorationWithTransition();
                }
                return;
            }
            _finishDelayRemaining = -1f;
            // 연출 시간이 끝났어도 몬스터 공격이 아직 닿지 않았거나 피격 모션이 재생 중이면 다음 차례로 넘기지 않는다.
            bool holdsForHit = snapshot.Phase == BattlePhase.AwaitingPresentation && _elapsed >= PresentationSeconds
                && ShouldHoldPresentationForHit(_session.PendingResult);
            if (snapshot.Phase == BattlePhase.AwaitingPresentation)
            {
                BattleActionResult pending = _session.PendingResult;
                // 시퀀스가 재생 중인 행동은 시퀀스가 시전자 이동·포즈를 맡고, 피격 대상 리액션은 계속 재생한다.
                bool isSequence = pending.ActionId == _sequenceActionId;
                for (int i = 0; i < _presentations.Length; i++)
                {
                    if (pending.Request.ActorId == "player" && pending.Request.TargetId == GetMonsterId(i))
                    {
                        bool approach = !isSequence && (pending.ActionId != _playerMotionActionId || _playerMotionApproaches);
                        _presentations[i].Sample(pending, _elapsed / PresentationSeconds,
                            approach, PresentationSeconds, playAnimation: !isSequence);
                        if (!isSequence && _presentations[i].TargetIsReacting && pending.ActionId != _hitStopActionId)
                        {
                            StartHitImpact(pending.ActionId);
                        }
                    }
                    else if (pending.Request.ActorId == GetMonsterId(i) && pending.Request.TargetId == "player")
                    {
                        bool tracksHit = pending.ActionId == _monsterHitActionId;
                        bool usesTeleportSequence = pending.ActionId == _teleportSequenceActionId;
                        // 공격 모션에 타격 프레임이 지정된 몬스터는 피격 리액션도 그 순간에 맞춘다.
                        bool usesMotionTiming = !usesTeleportSequence && tracksHit && _monsterHitDriver != null && _monsterHitDriver.HasAttackHitTiming;
                        float sinceImpact = !usesMotionTiming && !usesTeleportSequence
                            ? float.NaN : tracksHit && _hasMonsterHitLanded ? _elapsed - _monsterHitElapsed : -1f;
                        float progress = _elapsed / PresentationSeconds;
                        // 타격을 기다리는 동안에는 연출을 끝내지 않아야 리액션이 재생된다.
                        _monsterPresentations[i].Sample(pending, holdsForHit ? Mathf.Min(progress, .999f) : progress,
                            approachTarget: !isSequence, presentationSeconds: PresentationSeconds, playAnimation: !isSequence,
                            secondsSinceImpact: sinceImpact, sequenceOwnsActor: usesTeleportSequence);
                        if (tracksHit && !_hasMonsterHitLanded && !usesTeleportSequence)
                        {
                            bool hasLanded = usesMotionTiming
                                ? _monsterHitDriver.AttackCount != _monsterHitAttackCount && _monsterHitDriver.HasAttackLanded
                                : _monsterPresentations[i].HasReachedImpact;
                            if (hasLanded)
                            {
                                LandMonsterHit();
                            }
                        }
                    }
                }
            }
            // 컷신이 끝나기 전에는 결과 연출을 끝내지 않는다(컷신 길이와 연출 시간이 달라도 컷신이 잘리지 않게).
            bool isPresentationDone = _elapsed >= PresentationSeconds && snapshot.Phase == BattlePhase.AwaitingPresentation
                && !IsSkillCutscenePlaying && (_sequenceRunner == null || !_sequenceRunner.IsSonaAttackVfxPlaying)
                && !holdsForHit;
            if (isPresentationDone && !ShouldHoldPresentationForCounter(_session.PendingResult))
            {
                // 타격 신호가 없던 연출(컷신 등)도 끝날 때는 피해를 모두 보여 준다.
                ShowEnemyDamage(1f);
                _session.CompletePresentation(_session.PendingResult.ActionId);
                _cachedSnapshot = null;
                _elapsed = 0;
                RefreshUI();
            }
            else if (_elapsed >= _actionSeconds && snapshot.Phase == BattlePhase.AwaitingAction && !HoldsMonsterTurns && !HoldsMonsterTurnsForGuide
                && snapshot.CurrentActorId != "player" && _ai.TryChooseAction(_session, out BattleActionRequest request))
            {
                Submit(request);
            }
        }

        private void LateUpdate()
        {
            if (!IsInBattle)
            {
                UpdateFieldStrikeHighlight();
                UpdateCameraPreview();
                return;
            }
            UpdateTargetHighlight();
            bool wasEntering = _cameraTime < _cameraEntrySeconds;
            _cameraTime += Time.deltaTime;
            if (wasEntering && _cameraTime >= _cameraEntrySeconds)
            {
                RefreshUI();
            }
            SetBattleCameraActive(_debugBattleCamera);
            UpdateHitImpulse();
            AutoSelectOnlyTarget();
            // 컷신 재생 중에는 Cinemachine Brain이 카메라를 쥐고 있으므로 전투 카메라를 움직이지 않는다.
            if (IsSkillCutscenePlaying || (_sequenceRunner != null && _sequenceRunner.IsSlashCameraActive)
                || !_isBattleCameraActive || UpdateCinematicCamera())
            {
                return;
            }
            if (_hasCameraOverride)
            {
                _camera.transform.SetPositionAndRotation(_cameraOverridePosition, _cameraOverrideRotation);
                if (_cameraOverrideFieldOfView > 0f)
                {
                    _camera.fieldOfView = _cameraOverrideFieldOfView;
                }
                return;
            }
            UpdateLockOnPoint();
            BattleActionResult result = _session.PendingResult;
            // 플레이어 피격 중에는 공격에 따른 카메라 이동·줌을 적용하지 않는다.
            // 베기 타임라인이 맡은 공격은 타임라인 카메라만 쓰고, 넘겨받기 전·돌려준 뒤에도 기존 공격 카메라를 섞지 않는다.
            bool isSlashTimelineAttack = _sequenceRunner != null && _sequenceRunner.IsSlashTimelineAttack;
            bool isAttack = result != null && !result.WasSkipped && !result.IsTurnStartEffect
                && result.Request.Kind == BattleActionKind.Skill && result.Request.ActorId == "player"
                && !isSlashTimelineAttack && _isSkillPresentationEnabled;
            float progress = isAttack ? Mathf.Clamp01(_elapsed / PresentationSeconds) : 0f;
            float direction = isAttack && result.Request.ActorId != "player" ? -1f : 1f;
            float opening = 1f - Mathf.SmoothStep(0f, 1f, _cameraTime / _cameraEntrySeconds);
            // 대기 흔들림은 구도 판정에 넣지 않는다. 넣으면 흔들림 끝에서 판정이 실패해 카메라가 주기적으로 뒤로 물러난다(줌아웃).
            Vector3 offset = TutorialBattleCamera.GetMotionOffset(ConfiguredCameraOffset,
                _cameraTime, opening, progress, direction, 0f, _cameraActionTravel);
            float actionFieldOfView = _battleFieldOfView - 2f * Mathf.Sin(progress * Mathf.PI);
            float fieldOfView;
            Pose target;
            // 선택한 적 쪽으로 옮긴 시선이 막히거나 다른 적이 화면 밖으로 나가면 적 무리 중심 구도로 돌아간다.
            if (!TryGetBattleFramePose(_lockOnPoint, offset, actionFieldOfView, out target, out fieldOfView)
                && !TryGetBattleFramePose(_enemyCenter, offset, actionFieldOfView, out target, out fieldOfView))
            {
                return;
            }
            // 구도가 정해진 뒤에 대기 흔들림만 좌우·상하로 얹는다(거리는 그대로).
            target.position += target.rotation * new Vector3(
                Mathf.Sin(_cameraTime * 0.55f) * _cameraDrift,
                Mathf.Sin(_cameraTime * 0.4f) * _cameraDrift * 0.25f, 0f);
            float desiredAttackWeight = isAttack ? EvaluateAttackCameraWeight(result, progress) : 0f;
            float weightSpeed = desiredAttackWeight > _attackCameraWeight ? _attackCameraEnterSpeed : _attackCameraReturnSpeed;
            _attackCameraWeight = Mathf.Lerp(_attackCameraWeight, desiredAttackWeight, 1f - Mathf.Exp(-weightSpeed * Time.deltaTime));
            if (_attackCameraWeight < 0.001f && desiredAttackWeight <= 0f)
            {
                _attackCameraWeight = 0f;
            }
            bool inAttackCloseup = _attackCameraWeight > 0.001f;
            if (inAttackCloseup)
            {
                Transform targetTransform = _encounter != null ? _encounter.transform : null;
                Vector3 targetPos = _enemyCenter;
                string attackTargetId = result != null && !string.IsNullOrEmpty(result.Request.TargetId)
                    ? result.Request.TargetId
                    : _targetId;
                if (!string.IsNullOrEmpty(attackTargetId) && TryGetMonsterTransform(attackTargetId, out Transform monsterTransform))
                {
                    targetTransform = monsterTransform;
                    targetPos = monsterTransform.position;
                }
                Pose closeupPose = TutorialBattleCamera.GetAttackCloseupPose(_playerHome, _movement.transform.position,
                    targetPos, _attackCameraOffset, _movement.transform, targetTransform);
                target = new Pose(
                    Vector3.Lerp(target.position, closeupPose.position, _attackCameraWeight),
                    Quaternion.Slerp(target.rotation, closeupPose.rotation, _attackCameraWeight));
                fieldOfView = Mathf.Lerp(fieldOfView, _battleFieldOfView - _attackCameraFovDrop, _attackCameraWeight);
            }
            // 적중 순간 짧은 FOV 펀치로 베는 타격감을 더한다.
            fieldOfView = Mathf.Max(28f, fieldOfView - _hitImpulse * 1.5f);
            float blendSpeed = inAttackCloseup
                ? (desiredAttackWeight >= _attackCameraWeight ? _attackCameraEnterSpeed : _attackCameraReturnSpeed)
                : 6f;
            float blend = 1f - Mathf.Exp(-blendSpeed * Time.deltaTime);
            Vector3 position = Vector3.Lerp(_camera.transform.position, target.position, blend);
            if (inAttackCloseup || TutorialBattleCamera.CanTravel(_camera.transform.position, position,
                _movement.transform, _encounter.transform))
            {
                _camera.transform.SetPositionAndRotation(position,
                    Quaternion.Slerp(_camera.transform.rotation, target.rotation, blend));
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fieldOfView, blend);
            }
        }

        // 공격 돌진·타격 구간에 맞춰 빠르게 파고들고 복귀하는 카메라 가중치(0 = 기본 구도, 1 = 클로즈업).
        private float EvaluateAttackCameraWeight(BattleActionResult result, float fallbackProgress)
        {
            if (result != null && result.ActionId == _sequenceActionId
                && _sequenceRunner != null && _sequenceRunner.IsPlaying
                && _sequenceRunner.CurrentSequence != null)
            {
                CK.SemesterProject.SkillSequence.SkillSequenceAsset seq = _sequenceRunner.CurrentSequence;
                float t = _sequenceRunner.CurrentTime;
                if (seq.UseMovement && seq.ApproachEnd > seq.ApproachStart && seq.ReturnEnd > seq.ReturnStart)
                {
                    // 돌진 시작 직전부터 빠르게 스냅 진입해 타격 구간 동안 클로즈업을 유지한다.
                    float enterStart = Mathf.Max(0f, seq.ApproachStart - 0.08f);
                    if (t < enterStart)
                    {
                        return 0f;
                    }
                    if (t < seq.ApproachEnd)
                    {
                        float u = Mathf.Clamp01((t - enterStart) / Mathf.Max(0.05f, seq.ApproachEnd - enterStart));
                        return 1f - Mathf.Pow(1f - u, 3f);
                    }
                    if (t < seq.ReturnStart)
                    {
                        return 1f;
                    }
                    if (t < seq.ReturnEnd)
                    {
                        float u = Mathf.Clamp01((t - seq.ReturnStart) / Mathf.Max(0.05f, seq.ReturnEnd - seq.ReturnStart));
                        return 1f - Mathf.SmoothStep(0f, 1f, u);
                    }
                    return 0f;
                }
            }
            // 일반 공격 연출: 초반(0~0.22) 빠르게 진입 → 타격 구간(0.22~0.72) 유지 → 복귀(0.72~1.0)
            if (fallbackProgress < 0.22f)
            {
                float u = Mathf.Clamp01(fallbackProgress / 0.22f);
                return 1f - Mathf.Pow(1f - u, 3f);
            }
            if (fallbackProgress < 0.72f)
            {
                return 1f;
            }
            float back = Mathf.Clamp01((fallbackProgress - 0.72f) / 0.28f);
            return 1f - Mathf.SmoothStep(0f, 1f, back);
        }

        // 고정 구도: 플레이어가 록온 초점을 바라보는 방향 기준으로 오프셋/각도를 적용한다. 수동 회전은 없다.
        private bool TryGetBattleFramePose(Vector3 enemyFocus, Vector3 offset, float actionFieldOfView,
            out Pose pose, out float fieldOfView)
        {
            fieldOfView = actionFieldOfView;
            if (!TryGetGroupPose(_playerHome, enemyFocus, _formation.EnemySlots, offset, fieldOfView, out pose))
            {
                pose = _battleCameraPose;
                fieldOfView = _battleFieldOfView;
            }
            return IsGroupFramed(pose, _formation.EnemySlots, fieldOfView)
                && TutorialBattleCamera.CanTravel(_camera.transform.position, pose.position,
                    _movement.transform, _encounter.transform);
        }

        // 전투 카메라 시선을 선택한 적의 전투 자리 쪽으로 부드럽게 옮긴다(록온). 적이 공격하러 움직여도 시선은 자리 기준이라 흔들리지 않는다.
        private void UpdateLockOnPoint()
        {
            Vector3 desired = _enemyCenter;
            Vector3[] slots = _formation != null ? _formation.EnemySlots : null;
            for (int i = 0; slots != null && i < slots.Length; i++)
            {
                if (GetMonsterId(i) == _targetId)
                {
                    Vector3 slot = slots[i];
                    slot.y = _enemyCenter.y;
                    desired = Vector3.Lerp(_enemyCenter, slot, _lockOnWeight);
                    break;
                }
            }
            if (!_hasLockOnPoint)
            {
                _lockOnPoint = desired;
                _hasLockOnPoint = true;
                return;
            }
            _lockOnPoint = Vector3.Lerp(_lockOnPoint, desired, 1f - Mathf.Exp(-_lockOnFollowSpeed * Time.deltaTime));
        }

        private void StartHitImpact(long actionId)
        {
            ShowEnemyDamage(1f);
            _hitStopActionId = actionId;
            _hitStopRemaining = _hitStopSeconds;
            _hitImpulse = 1f;
        }

        // 적중 순간의 화면 흔들림과 앞으로 튀는 카메라 펀치. 렌더링 직전에만 더하므로 전투 카메라 계산에는 섞이지 않는다.
        private void UpdateHitImpulse()
        {
            if (_hitImpulse <= 0f)
            {
                return;
            }
            _hitImpulse *= Mathf.Exp(-HitImpulseDecay * Time.unscaledDeltaTime);
            if (_hitImpulse < 0.01f || _camera == null)
            {
                _hitImpulse = 0f;
                CK.SemesterProject.SkillSequence.SkillCameraShake.Clear();
                return;
            }
            float time = Time.unscaledTime * HitShakeFrequency;
            Vector3 position = new Vector3(Mathf.Sin(time) * _hitShake, Mathf.Cos(time * 1.3f) * _hitShake * 0.6f, _hitPunch)
                * _hitImpulse;
            Vector3 rotation = new Vector3(0f, 0f, Mathf.Sin(time * 0.8f) * 1.5f * _hitImpulse);
            CK.SemesterProject.SkillSequence.SkillCameraShake.SetOffset(_camera, position, rotation);
        }

        // 플레이어 행동 모션에 연출 카메라가 있으면(궁극기의 Ult_cam) 재생하는 동안 그 시점으로 바꾸고, 참을 돌려준다.
        // 모션이 끝나면 연출 직전의 전투 시점으로 되돌리고 거짓을 돌려줘, 기존 전투 카메라가 그 시점에서 이어서 움직인다.
        private bool UpdateCinematicCamera()
        {
            Pose pose = default;
            float horizontalFieldOfView = 0f;
            if (_battleAnimation != null && _battleAnimation.TryGetCinematicCamera(out pose, out horizontalFieldOfView))
            {
                if (!_isCinematicCameraActive)
                {
                    _isCinematicCameraActive = true;
                    _cinematicReturnPose = new Pose(_camera.transform.position, _camera.transform.rotation);
                    _cinematicReturnFieldOfView = _camera.fieldOfView;
                }
                // 모션의 컷 전환을 그대로 보여 주도록 따라가지 않고 바로 맞춘다.
                _camera.transform.SetPositionAndRotation(pose.position - pose.rotation * Vector3.forward * _cinematicPullback,
                    pose.rotation);
                if (horizontalFieldOfView > 0f)
                {
                    _camera.fieldOfView = Camera.HorizontalToVerticalFieldOfView(
                        Mathf.Min(120f, horizontalFieldOfView * _cinematicFieldOfViewScale), _camera.aspect);
                }
                return true;
            }

            if (_isCinematicCameraActive)
            {
                _isCinematicCameraActive = false;
                _camera.transform.SetPositionAndRotation(_cinematicReturnPose.position, _cinematicReturnPose.rotation);
                _camera.fieldOfView = _cinematicReturnFieldOfView;
            }
            return false;
        }

        private void OnValidate()
        {
            MigrateCameraSettings();
            _battleCameraDistance = Mathf.Max(0.1f, _battleCameraDistance);
        }

        private void MigrateCameraSettings()
        {
            if (_cameraSettingsMigrated)
            {
                return;
            }
            _battleCameraOffsetXY = new Vector2(_battleCameraOffset.x, _battleCameraOffset.y);
            _battleCameraDistance = Mathf.Max(0.1f, -_battleCameraOffset.z);
            _cameraSettingsMigrated = true;
        }

        private void UpdateCameraPreview()
        {
            if (!_debugBattleCamera)
            {
                EndCameraPreview();
                return;
            }
            if (_cameraPreview == null)
            {
                _cameraPreview = new TutorialBattleCameraPreview(_camera, _brain, _orbit, _movement);
            }
            _cameraPreview.Show(_debugCameraTarget, _battleSpacing, ConfiguredCameraOffset, _battleCameraAngles, _battleFieldOfView);
        }

        private void EndCameraPreview()
        {
            _cameraPreview?.Restore();
            _cameraPreview = null;
        }

        private void SetBattleCameraActive(bool active)
        {
            if (_isBattleCameraActive == active)
            {
                return;
            }
            _isBattleCameraActive = active;
            _isCinematicCameraActive = false;
            if (active)
            {
                _orbit.enabled = false;
                _brain.enabled = false;
                _camera.orthographic = false;
                _camera.fieldOfView = _battleFieldOfView;
                _camera.transform.SetPositionAndRotation(_battleCameraPose.position, _battleCameraPose.rotation);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                _camera.transform.SetPositionAndRotation(_cameraPosition, _cameraRotation);
                _camera.fieldOfView = _cameraFieldOfView;
                _camera.orthographic = _cameraWasOrthographic;
                _brain.enabled = _brainEnabled;
                _orbit.enabled = _orbitEnabled;
            }
        }

        private void RefreshPlayerData()
        {
            if (!_characters.TryGet(_characterId, out CharacterData character))
            {
                throw new InvalidOperationException("Character_DT: 캐릭터 ID " + _characterId + "를 찾을 수 없습니다.");
            }
            IReadOnlyCollection<string> awakened = _isTestAwakeningAll ? _basicSkillEnhancement.BasicSkillIds.ToArray()
                : _playerState.CharacterId == character.Id ? _playerState.AwakenedSkillIds : Array.Empty<string>();
            _skills = _basicSkillEnhancement.CreateSkills(_baseSkills, awakened);
            if (_skills.Length != _skillButtons.Length)
            {
                throw new InvalidOperationException("Skill_DT: 현재 단계 스킬 수와 버튼 수가 다릅니다.");
            }
            _playerData = new CombatantData(character.Id, character.Name, BattleTeam.Player,
                checked((int)character.Hp), checked((int)character.BaseMemory), checked((int)character.BaseMemory),
                _skills, baseCriticalChance: character.BaseCriticalChance,
                criticalDamageMultiplier: character.CriticalDamage);
        }

        private void UpdateExploration()
        {
            Vector3 position = _movement.transform.position;
            if (Time.time >= _nextFootstep && Vector3.Distance(position, _lastPlayerPosition) >= 0.7f)
            {
                EnemyNoise.Emit(position, _movement.IsSprinting ? _sprintNoiseRadius : _walkNoiseRadius, _movement.gameObject);
                _lastPlayerPosition = position;
                _nextFootstep = Time.time + 0.4f;
            }
            Keyboard keyboard = Keyboard.current;
            if (!GameInputFocus.HasFocus || !GameInputFocus.IsCursorLocked)
            {
                return;
            }
            // Space는 점프(PlayerMovement)라 유인 소리는 Q로 낸다.
            if (keyboard != null && keyboard.qKey.wasPressedThisFrame)
            {
                EnemyNoise.Emit(position, 12f, _movement.gameObject);
            }
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame
                && (UnityEngine.EventSystems.EventSystem.current == null
                    || !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()))
            {
                TryInitiateNearbyBattle();
                return;
            }
            EnemyStateMachine nearest = FindNearbyFieldEnemy(_fieldStrikeRange);
            if (nearest == null || Vector3.Distance(nearest.transform.position, position) > MonsterCollisionDistance)
            {
                _monsterContactTime = -1f;
                return;
            }
            // 맞닿자마자 몬스터 선공으로 들어가면 가까이 붙은 상태에서 선제공격을 누를 틈이 없다.
            if (_monsterContactTime < 0f)
            {
                _monsterContactTime = Time.time;
            }
            if (Time.time - _monsterContactTime >= _monsterCollisionGraceSeconds)
            {
                _monsterContactTime = -1f;
                BeginBattle(nearest, BattleEntryCondition.MonsterCollision);
            }
        }

        public bool CanInitiateNearbyBattle => NearbyStrikeTarget != null;

        /// <summary>지금 좌클릭하면 선제공격할 몬스터. 없거나 선제공격 연출 중이면 null.</summary>
        public Transform NearbyStrikeTarget
        {
            get
            {
                EnemyStateMachine enemy = FindNearbyFieldEnemy(_fieldStrikeRange);
                return enemy != null ? enemy.transform : null;
            }
        }

        public bool TryInitiateNearbyBattle()
        {
            if (!CanFieldStrike)
            {
                return false;
            }
            EnemyStateMachine enemy = FindNearbyFieldEnemy(_fieldStrikeRange);
            if (!isActiveAndEnabled)
            {
                return enemy != null && BeginBattle(enemy, BattleEntryCondition.PlayerInitiated);
            }
            // 모션·히트스톱이 0이면 코루틴이 첫 yield 전에 끝나 이 프레임에 바로 진입한다.
            StartCoroutine(PlayFieldStrike(enemy));
            return enemy != null;
        }

        // 공격 모션을 재생하고 칼이 닿는 순간 판정을 보여 준다. 맞으면 번쩍임·히트스톱·흔들림 뒤 슬로우모션·확대로 베기를 끝까지 보여 주고 전투에 들어가며,
        // 사거리 안에 대상이 없었으면 헛스윙 소리만 내고 모션이 끝나면 이동 모션으로 돌아간다.
        private System.Collections.IEnumerator PlayFieldStrike(EnemyStateMachine enemy)
        {
            _isFieldStrikePlaying = true;
            _isEntryDelayed = true;
            _fieldStrikeTarget = enemy;
            // 휘두르는 동안 WASD로 모션이 끊기거나 미끄러지지 않게 이동 입력을 막는다(EndFieldStrike에서 푼다).
            _movement.SetInputLocked(true);
            if (enemy != null)
            {
                FacePlayerToward(enemy.transform.position);
            }
            bool hasMotion = PlayFieldStrikeMotion();
            float impactSeconds = ToStrikeSeconds(hasMotion, _fieldStrikeStartSeconds, _fieldStrikeImpactSeconds);
            if (impactSeconds > 0f)
            {
                if (_fieldSlashTrail != null)
                {
                    _fieldSlashTrail.Begin();
                }
                yield return DashUntilImpact(enemy, impactSeconds);
            }
            if (enemy == null)
            {
                PlayFieldStrikeSound(_fieldStrikeWhiffClip);
                float swingSeconds = ToStrikeSeconds(hasMotion, _fieldStrikeImpactSeconds, _fieldStrikeSwingEndSeconds);
                if (swingSeconds > 0f)
                {
                    yield return new WaitForSeconds(swingSeconds);
                }
                StopSlashTrail();
                float recoverSeconds = ToStrikeSeconds(hasMotion, Mathf.Max(_fieldStrikeImpactSeconds, _fieldStrikeSwingEndSeconds), _fieldStrikeWhiffEndSeconds);
                if (recoverSeconds > 0f)
                {
                    yield return new WaitForSeconds(recoverSeconds);
                }
                EndFieldStrike();
                // 공격 모션을 재생했을 때만 이동 모션으로 되돌린다. 모션이 없으면 이동 모션이 끊긴 적이 없으므로,
                // 다시 틀면 걷기·달리기가 클릭할 때마다 처음부터 재생된다.
                if (hasMotion)
                {
                    _movement.ReplayStateAnimation();
                }
                yield break;
            }
            PlayFieldStrikeSound(_fieldStrikeHitClip);
            _targetHighlight.TriggerSelectPulse(enemy.transform);
            PlayEnemyHitReaction(enemy);
            // 맞는 순간 멈췄다가, 슬로우모션으로 남은 베기를 끝까지 보여 주며 카메라를 밀어 넣는다.
            bool isSlowMotion = _fieldStrikeSlowTimeScale < 1f;
            float followSeconds = isSlowMotion
                ? ToStrikeSeconds(hasMotion, _fieldStrikeImpactSeconds, _fieldStrikeEndSeconds) / _fieldStrikeSlowTimeScale + StrikeEndHoldSeconds
                : 0f;
            float zoomSeconds = _fieldStrikeHitStopSeconds + followSeconds;
            // 베는 순간 화면에 대각선 빛줄기를 긋고, 전투 전환이 그 선을 따라 화면을 가른다(필드 UI 닫힘 대기까지 유지).
            if (_transitionPlayer != null)
            {
                _transitionPlayer.ShowSlashLines(StrikeSlashDrawSeconds, zoomSeconds + _fieldCloseSeconds + StrikeSlashHoldMarginSeconds);
            }
            if (_fieldStrikeHitStopSeconds > 0f)
            {
                Time.timeScale = FieldStrikeTimeScale;
            }
            float startedAt = Time.unscaledTime;
            while (Time.unscaledTime - startedAt < _fieldStrikeHitStopSeconds)
            {
                float impulse = 1f - (Time.unscaledTime - startedAt) / _fieldStrikeHitStopSeconds;
                float time = Time.unscaledTime * HitShakeFrequency;
                Vector3 shake = new Vector3(Mathf.Sin(time), Mathf.Cos(time * 1.3f) * 0.6f, 0f) * (_hitShake * impulse);
                ApplyStrikeCamera(enemy, (Time.unscaledTime - startedAt) / zoomSeconds, shake);
                yield return null;
            }
            if (followSeconds > 0f)
            {
                Time.timeScale = _fieldStrikeSlowTimeScale;
                while (Time.unscaledTime - startedAt < zoomSeconds)
                {
                    ApplyStrikeCamera(enemy, (Time.unscaledTime - startedAt) / zoomSeconds, Vector3.zero);
                    yield return null;
                }
            }
            EndFieldStrike();
            // 필드 UI 닫힘을 기다리는 동안과 전투 전환 화면을 찍는 순간까지 확대 구도를 유지한다(BeginBattleNow에서 푼다).
            if (zoomSeconds > 0f)
            {
                _strikeCameraEnemy = enemy;
                ApplyStrikeCamera(enemy, 1f, Vector3.zero);
            }
            BeginBattle(enemy, BattleEntryCondition.PlayerInitiated);
        }

        // 적중 연출 카메라: 플레이어와 적 사이 초점으로 다가가며 바라보고 살짝 기운다. Cinemachine이 정한 자리에
        // 렌더링 때만 더하는 오프셋이라 연출이 끝나면 원래 카메라로 그대로 돌아간다.
        private void ApplyStrikeCamera(EnemyStateMachine enemy, float progress, Vector3 shake)
        {
            if (!GetStrikeCameraPose(enemy, progress, out Vector3 position, out Quaternion rotation))
            {
                return;
            }
            Transform cameraTransform = _camera.transform;
            Quaternion inverse = Quaternion.Inverse(cameraTransform.rotation);
            Vector3 localRotation = (inverse * rotation).eulerAngles;
            CK.SemesterProject.SkillSequence.SkillCameraShake.SetOffset(_camera, inverse * (position - cameraTransform.position) + shake, localRotation);
        }

        private bool GetStrikeCameraPose(EnemyStateMachine enemy, float progress, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            if (_camera == null || enemy == null)
            {
                return false;
            }
            float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), 3f);
            Transform cameraTransform = _camera.transform;
            Vector3 focus = Vector3.Lerp(_movement.transform.position, enemy.transform.position, StrikeFocusTowardEnemy)
                + Vector3.up * StrikeFocusHeight;
            Vector3 toFocus = focus - cameraTransform.position;
            float approach = Mathf.Min(toFocus.magnitude * _fieldStrikeZoom, Mathf.Max(0f, toFocus.magnitude - StrikeZoomMinDistance)) * eased;
            position = cameraTransform.position + toFocus.normalized * approach;
            Quaternion look = Quaternion.LookRotation(focus - position) * Quaternion.Euler(0f, 0f, StrikeZoomRollDegrees * eased);
            rotation = Quaternion.Slerp(cameraTransform.rotation, look, eased);
            return true;
        }

        // 맞은 적이 플레이어 쪽을 보고 피격 모션을 재생한다(필드 AI는 그대로 두고 모션만 바꾼다).
        private void PlayEnemyHitReaction(EnemyStateMachine enemy)
        {
            Vector3 toPlayer = _movement.transform.position - enemy.transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.0001f)
            {
                enemy.transform.rotation = Quaternion.LookRotation(toPlayer);
            }
            var driver = enemy.GetComponentInChildren<CK.SemesterProject.LevelDesign.MonsterAnimationDriver>();
            if (driver != null)
            {
                driver.PlayHit();
            }
        }

        private void EndFieldStrike()
        {
            if (!_isFieldStrikePlaying)
            {
                return;
            }
            _isFieldStrikePlaying = false;
            _isEntryDelayed = false;
            _fieldStrikeTarget = null;
            _fieldStrikeVisibility.Restore();
            Time.timeScale = 1f;
            CK.SemesterProject.SkillSequence.SkillCameraShake.Clear();
            StopSlashTrail();
            _movement.SetInputLocked(false);
            // 전투 진입이 지금 Animator 속도를 저장했다가 되돌리므로, 그 전에 원래 속도로 돌려 둔다.
            if (_hasFieldStrikeMotion && _animator != null)
            {
                _animator.speed = _fieldStrikeAnimatorSpeed;
            }
            _hasFieldStrikeMotion = false;
        }

        // 전투 스킬 모션에서 베는 구간만 잘라 배속으로 재생한다. 재생할 모션이 없으면 false.
        private bool PlayFieldStrikeMotion()
        {
            if (_animator == null || !_animator.isActiveAndEnabled || string.IsNullOrEmpty(_fieldStrikeAnimatorState))
            {
                return false;
            }
            int hash = Animator.StringToHash(_fieldStrikeAnimatorState);
            if (!_animator.HasState(0, hash))
            {
                return false;
            }
            _fieldStrikeAnimatorSpeed = _animator.speed;
            _hasFieldStrikeMotion = true;
            _animator.speed = _fieldStrikeMotionSpeed;
            _animator.CrossFadeInFixedTime(hash, FieldStrikeFadeSeconds, 0, _fieldStrikeStartSeconds);
            return true;
        }

        // 원본 클립의 두 시점 사이가 실제로 몇 초 걸리는지(배속 반영). 모션이 없으면 0.
        private float ToStrikeSeconds(bool hasMotion, float fromClipSeconds, float toClipSeconds)
        {
            return hasMotion ? Mathf.Max(0f, toClipSeconds - fromClipSeconds) / _fieldStrikeMotionSpeed : 0f;
        }

        private void StopSlashTrail()
        {
            if (_fieldSlashTrail != null)
            {
                _fieldSlashTrail.Stop();
            }
        }

        // 칼이 닿는 순간까지 적 앞(없으면 바라보는 방향)으로 달려든다. 처음에 빠르고 닿을 때 감속하며, 벽·지형은 CharacterController가 막는다.
        private System.Collections.IEnumerator DashUntilImpact(EnemyStateMachine enemy, float seconds)
        {
            Transform player = _movement.transform;
            Vector3 direction = player.forward;
            float distance = _fieldStrikeWhiffDashDistance;
            if (enemy != null)
            {
                Vector3 toEnemy = enemy.transform.position - player.position;
                toEnemy.y = 0f;
                direction = toEnemy.normalized;
                distance = Mathf.Max(0f, toEnemy.magnitude - StrikeContactDistance);
            }
            float elapsed = 0f;
            float travelled = 0f;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Time.deltaTime;
                float motionTime = elapsed * _fieldStrikeMotionSpeed;
                if (enemy != null && elapsed < seconds && motionTime >= FieldStrikeVanishStart && motionTime < FieldStrikeVanishEnd)
                    _fieldStrikeVisibility.Hide(player);
                else
                    _fieldStrikeVisibility.Restore();
                float progress = Mathf.Clamp01(elapsed / seconds);
                float target = distance * (1f - (1f - progress) * (1f - progress));
                if (_characterController != null && _characterController.enabled)
                {
                    _characterController.Move(direction * (target - travelled));
                }
                travelled = target;
            }
        }

        private void FacePlayerToward(Vector3 point)
        {
            Vector3 direction = point - _movement.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
            {
                _movement.transform.rotation = Quaternion.LookRotation(direction);
            }
        }

        private void PlayFieldStrikeSound(AudioClip clip)
        {
            if (clip != null && _fieldStrikeAudio != null)
            {
                _fieldStrikeAudio.PlayOneShot(clip);
            }
        }

        // 필드에서는 선제공격 대상(연출 중이면 맞은 몬스터)에 전투 타깃과 같은 외곽선·림 강조를 씌운다.
        private void UpdateFieldStrikeHighlight()
        {
            Transform target = _isFieldStrikePlaying && _fieldStrikeTarget != null ? _fieldStrikeTarget.transform
                : _automaticEncounters ? NearbyStrikeTarget : null;
            if (target == null)
            {
                _targetHighlight.Clear();
                return;
            }
            _targetHighlight.UpdateHighlight(target, default, true, true);
        }

        private bool CanFieldStrike => enabled && !IsInBattle && !_isEntryDelayed && _movement.isActiveAndEnabled
            && Time.time >= _encounterCooldown && !IsFieldEventPlaying();

        private EnemyStateMachine FindNearbyFieldEnemy(float range)
        {
            if (!CanFieldStrike)
            {
                return null;
            }
            Vector3 position = _movement.transform.position;
            EnemyStateMachine nearest = null;
            float nearestDistanceSquared = range * range;
            foreach (EnemyStateMachine enemy in _enemies)
            {
                if (enemy == null || !enemy.isActiveAndEnabled)
                {
                    continue;
                }
                float distanceSquared = (enemy.transform.position - position).sqrMagnitude;
                if (distanceSquared > nearestDistanceSquared)
                {
                    continue;
                }
                Vector3 start = position + Vector3.up * 0.8f;
                Vector3 end = enemy.transform.position + Vector3.up * 0.8f;
                if (Physics.Linecast(start, end, out RaycastHit obstacle, ~0, QueryTriggerInteraction.Ignore)
                    && !obstacle.transform.IsChildOf(enemy.transform) && !obstacle.transform.IsChildOf(_movement.transform))
                {
                    continue;
                }
                nearest = enemy;
                nearestDistanceSquared = distanceSquared;
            }
            return nearest;
        }

        /// <summary>전투에 들어가기 직전, 필드 UI가 닫힘 애니메이션을 재생하도록 알린다.</summary>
        public event Action BattleEntryStarting;
        /// <summary>닫힘 애니메이션을 기다린 뒤 전투에 들어가지 못했을 때. 닫은 필드 UI를 다시 열어야 한다.</summary>
        public event Action BattleEntryCancelled;

        private bool _isEntryDelayed;

        private bool IsBattleStartAllowed(EnemyStateMachine enemy)
        {
            return enabled && _playerData != null && !IsInBattle && Time.time >= _encounterCooldown
                && enemy != null && enemy.isActiveAndEnabled && _enemies.Contains(enemy)
                && !IsFieldEventPlaying();
        }

        public bool BeginBattle(EnemyStateMachine enemy, BattleEntryCondition entry,
            IReadOnlyList<EnemyStateMachine> members = null)
        {
            if (_isEntryDelayed)
            {
                return false;
            }
            // 필드 UI가 떠 있고 닫힘 애니메이션을 맡은 쪽이 있으면, 그것이 끝날 때까지 잠깐 기다렸다가 전투에 들어간다.
            if (_fieldCloseSeconds > 0f && BattleEntryStarting != null && isActiveAndEnabled
                && _fieldUI != null && _fieldUI.activeInHierarchy && IsBattleStartAllowed(enemy))
            {
                StartCoroutine(BeginBattleAfterFieldClose(enemy, entry, members));
                return true;
            }
            return BeginBattleNow(enemy, entry, members);
        }

        private System.Collections.IEnumerator BeginBattleAfterFieldClose(EnemyStateMachine enemy, BattleEntryCondition entry,
            IReadOnlyList<EnemyStateMachine> members)
        {
            _isEntryDelayed = true;
            BattleEntryStarting?.Invoke();
            float until = Time.unscaledTime + _fieldCloseSeconds;
            while (Time.unscaledTime < until)
            {
                if (_strikeCameraEnemy != null)
                {
                    ApplyStrikeCamera(_strikeCameraEnemy, 1f, Vector3.zero);
                }
                yield return null;
            }
            _isEntryDelayed = false;
            if (!BeginBattleNow(enemy, entry, members))
            {
                BattleEntryCancelled?.Invoke();
            }
        }

        private bool BeginBattleNow(EnemyStateMachine enemy, BattleEntryCondition entry,
            IReadOnlyList<EnemyStateMachine> members = null)
        {
            EnemyStateMachine strikeCameraEnemy = _strikeCameraEnemy;
            _strikeCameraEnemy = null;
            if (strikeCameraEnemy != null)
            {
                CK.SemesterProject.SkillSequence.SkillCameraShake.Clear();
            }
            if (!IsBattleStartAllowed(enemy))
            {
                return false;
            }
            // 조우 그룹(EncounterFollower)이 있으면 리더와 동료를 한 전투에 넣는다.
            if (members == null)
            {
                members = CK.SemesterProject.LevelDesign.EncounterFollower.GetEncounterMembers(enemy);
            }
            if (members != null && (members.Count < 1 || members.Count > 3 || members[0] != enemy
                || members.Distinct().Count() != members.Count
                || members.Any(member => member == null || !member.isActiveAndEnabled || !_enemies.Contains(member))))
            {
                return false;
            }
            // 미리보기에서 진입해도 실제 탐색 카메라와 이동 상태를 복원 대상으로 저장한다.
            EndCameraPreview();
            _encounterMembers = members != null ? members.ToArray() : new[] { enemy }.Concat(_enemies
                .Where(other => other != null && other != enemy && other.isActiveAndEnabled)
                .Distinct().OrderBy(other => (other.transform.position - enemy.transform.position).sqrMagnitude))
                .Take(Mathf.Clamp(_encounterSize, 1, 3)).ToArray();
            var participants = new List<BattleParticipant>();
            try
            {
                // 강화는 전투 시작에만 반영해 진행 중인 전투의 스킬 계산을 고정한다.
                RefreshPlayerData();
                participants.Add(new BattleParticipant("player", _playerData,
                    initialHp: _playerState.Hp, initialMemory: _playerState.Memory));
                for (int i = 0; i < _encounterMembers.Length; i++)
                {
                    participants.Add(new BattleParticipant(GetMonsterId(i), GetMonsterData(_encounterMembers[i])));
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("전투 데이터 오류: " + exception.Message, enemy);
                _encounterMembers = Array.Empty<EnemyStateMachine>();
                return false;
            }
            var session = new BattleSession(rules: new BattleRules(monsterCollisionMemoryBonus: _collisionMemoryBonus,
                experiment: _useBattleExperiment ? new BattleExperimentRules() : null))
            {
                PlayerHasUnlimitedResources = _unlimitedPlayerResources
            };
            session.Start(participants, entry, entry == BattleEntryCondition.PlayerInitiated ? "player"
                : entry == BattleEntryCondition.MonsterCollision ? GetMonsterId(0) : null);
            // 전투 무대로 옮기기 전의 필드 화면을 찍어 두고, 진입이 확정되면 그 위에서 깨짐·갈라짐 전환을 재생한다.
            // 선제공격 확대 구도는 렌더링 때만 더하는 오프셋이라 이 캡처에는 붙지 않으므로, 카메라를 그 자리로 실제로 옮긴다.
            if (strikeCameraEnemy != null && GetStrikeCameraPose(strikeCameraEnemy, 1f, out Vector3 zoomPosition, out Quaternion zoomRotation))
            {
                _camera.transform.SetPositionAndRotation(zoomPosition, zoomRotation);
            }
            bool hasTransitionCapture = _transitionPlayer != null && _transitionPlayer.CaptureCameraView(_camera);
            MoveToBattleArena();
            var formation = new TutorialBattleFormation(_characterController,
                _encounterMembers.Select(member => member.GetComponent<NavMeshAgent>()).ToArray(), _battleCameraAngles.y);
            _encounter = enemy;
            SetBackgroundEnemiesHidden(true);
            if (!TryPlaceFormation(formation, out Pose battlePose))
            {
                if (hasTransitionCapture)
                {
                    _transitionPlayer.DiscardCapture();
                }
                ReturnFromBattleArena(false);
                SetBackgroundEnemiesHidden(false);
                _encounterMembers = Array.Empty<EnemyStateMachine>();
                _encounterCooldown = Time.time + 1;
                Debug.LogWarning("전투 자리를 확보할 수 없습니다. 넓은 공간에서 다시 진입하세요.", enemy);
                return false;
            }
            _session = session;
            _debugBattleCamera = true;
            _isBattleCameraActive = true;
            _damagePredictor = new BattleActionResolver(session.Rules);
            _hasRecordedBattleResult = false;
            _cachedSnapshot = null;
            _hasLockOnPoint = false;
            _hitStopRemaining = 0f;
            _hitStopActionId = -1;
            _attackCameraWeight = 0f;
            _finishDelayRemaining = -1f;
            _lastEnemyDamageTime = float.NegativeInfinity;
            _formation = formation;
            _presentations = _encounterMembers.Select((member, index) =>
                new TutorialBattleActionPresentation(_movement.transform, member.transform, 1.6f, GetMonsterId(index),
                    enhancement: _basicSkillEnhancement)).ToArray();
            _monsterPresentations = _encounterMembers.Select((member, index) =>
                new TutorialBattleActionPresentation(member.transform, _movement.transform, 1.6f, "player", GetMonsterId(index),
                    enhancement: _basicSkillEnhancement)).ToArray();
            _playerHome = _movement.transform.position;
            _enemyCenter = Vector3.zero;
            foreach (Vector3 slot in formation.EnemySlots)
            {
                _enemyCenter += slot / formation.EnemySlots.Length;
            }
            _targetId = GetMonsterId(0);
            HasSelectedBattleTarget = false;
            _encounter = enemy;
            _investment = 0;
            _elapsed = 0;
            _fieldUIWasActive = _fieldUI.activeSelf;
            _fieldUI.SetActive(false);
            _movementEnabled = _movement.enabled;
            _orbitEnabled = _orbit.enabled;
            _brainEnabled = _brain.enabled;
            _movement.enabled = false;
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animatorSpeed = _animator.speed;
                // 이동을 끄면 PlayerMovement가 멈추고, PlayerBattleAnimation이 전투 대기 모션을 반복한다.
                // 전투 모션이 없는 캐릭터는 PlayerMovement의 Idle 대기 모션을 그대로 반복한다.
                _animator.speed = 1f;
                if (_battleAnimation != null)
                {
                    _battleAnimation.EnterBattle();
                }
                _animator.Update(0f);
            }
            _orbit.enabled = false;
            SetEnemiesPaused(true);
            SetBackgroundEnemiesHidden(true);
            _cameraPosition = _camera.transform.position;
            _cameraRotation = _camera.transform.rotation;
            _cameraFieldOfView = _camera.fieldOfView;
            _cameraWasOrthographic = _camera.orthographic;
            _brain.enabled = false;
            _camera.orthographic = false;
            _camera.fieldOfView = _battleFieldOfView;
            _battleCameraPose = battlePose;
            _cameraTime = 0f;
            Pose openingPose;
            Vector3 openingOffset = TutorialBattleCamera.GetMotionOffset(ConfiguredCameraOffset,
                0f, 1f, 0f, 1f, _cameraDrift, _cameraActionTravel);
            if (TryGetGroupPose(_playerHome, _enemyCenter, _formation.EnemySlots, openingOffset, _battleFieldOfView, out openingPose)
                && TutorialBattleCamera.CanTravel(openingPose.position, battlePose.position,
                    _movement.transform, enemy.transform))
            {
                battlePose = openingPose;
            }
            _camera.transform.SetPositionAndRotation(battlePose.position, battlePose.rotation);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _battleUI.SetActive(true);
            _notice.text = entry == BattleEntryCondition.PlayerInitiated ? "플레이어 선제 행동 +1"
                : entry == BattleEntryCondition.MonsterCollision ? enemy.name + " 선제 행동 +1" : "전투 진입";
            RefreshUI();
            if (hasTransitionCapture)
            {
                _transitionPlayer.PlayShatterFromCapture();
            }
            return true;
        }

        public bool TryGetMonsterTransform(string instanceId, out Transform monster)
        {
            monster = null;
            if (!IsInBattle || string.IsNullOrEmpty(instanceId))
            {
                return false;
            }
            for (int index = 0; index < _encounterMembers.Length; index++)
            {
                if (instanceId == GetMonsterId(index) && _encounterMembers[index] != null)
                {
                    monster = _encounterMembers[index].transform;
                    return true;
                }
            }
            return false;
        }

        internal const string FirstMonsterId = "monster";

        private static string GetMonsterId(int index)
        {
            return index == 0 ? FirstMonsterId : "monster_" + index;
        }

        private CombatantData GetMonsterData(EnemyStateMachine enemy)
        {
            TutorialMonster definition = enemy.GetComponent<TutorialMonster>();
            if (definition != null)
            {
                return definition.GetData();
            }
            var skill = new SkillData("monster_attack", "공격", 90);
            return new CombatantData("tutorial_box", enemy.name, BattleTeam.Monster,
                _monsterHp, _monsterMemory, _monsterMemory, new[] { skill }, BattleElement.Imprint);
        }

        public bool TrySelectBattleTargetAtScreenPoint(Vector2 screenPoint)
        {
            if (!CanInput(Snapshot))
            {
                return false;
            }
            // 모델은 애니메이션 때문에 루트(콜라이더)와 다른 자리에 보일 수 있다. 체력바처럼 화면에 보이는 모델 자리를 먼저 본다.
            int visibleIndex = FindVisibleEnemyAtScreenPoint(screenPoint);
            if (visibleIndex >= 0)
            {
                SelectTarget(visibleIndex);
                return true;
            }
            // 모델이 화면에 잡히지 않는 적은 콜라이더로 고른다. 씬 적 다수는 콜라이더가 트리거뿐이고 앞을 가리는 콜라이더도 있으므로, 트리거를 포함한 모든 충돌 중 가장 가까운 살아 있는 전투 적을 고른다.
            RaycastHit[] hits = Physics.RaycastAll(_camera.ScreenPointToRay(screenPoint), _camera.farClipPlane,
                ~0, QueryTriggerInteraction.Collide);
            foreach (RaycastHit hit in hits.OrderBy(item => item.distance))
            {
                for (int index = 0; index < _encounterMembers.Length; index++)
                {
                    if (hit.transform.IsChildOf(_encounterMembers[index].transform)
                        && Snapshot.Combatants.Any(unit => unit.InstanceId == GetMonsterId(index) && unit.Hp > 0))
                    {
                        SelectTarget(index);
                        return true;
                    }
                }
            }
            return false;
        }

        // 살아 있는 적마다 화면에 보이는 몸(머리·몸통·다리)을 눌렀는지 보고, 누른 적을 돌려준다. 무기와 몸 옆 빈 공간은 치지 않는다.
        // 두 적의 몸이 겹쳐 보이면 누른 점이 몸 중심선에 더 가까운 적을 고른다. 없으면 -1.
        private int FindVisibleEnemyAtScreenPoint(Vector2 screenPoint)
        {
            int best = -1;
            float bestScore = 1f;
            for (int index = 0; index < _encounterMembers.Length; index++)
            {
                EnemyStateMachine member = _encounterMembers[index];
                string id = GetMonsterId(index);
                if (member == null || !Snapshot.Combatants.Any(unit => unit.InstanceId == id && unit.Hp > 0))
                {
                    continue;
                }
                float score = GetBodyHitScore(member.transform, screenPoint);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = index;
                }
            }
            return best;
        }

        // 0 = 몸 중심선 위, 1 = 몸 가장자리. 1 이상이면 몸 밖이다.
        private float GetBodyHitScore(Transform enemy, Vector2 screenPoint)
        {
            // 이 프로젝트의 적 모델은 휴머노이드로 가져오지 않았으므로 뼈를 이름으로 찾는다(예: Bip001 Head, Bip001 Pelvis, Bip001 L Foot).
            Transform head = null;
            Transform hips = null;
            Transform leftFoot = null;
            Transform rightFoot = null;
            foreach (Transform bone in enemy.GetComponentsInChildren<Transform>(false))
            {
                string name = bone.name;
                if (head == null && name.EndsWith("Head", StringComparison.OrdinalIgnoreCase))
                {
                    head = bone;
                }
                else if (hips == null && (name.EndsWith("Pelvis", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith("Hips", StringComparison.OrdinalIgnoreCase)))
                {
                    hips = bone;
                }
                else if (leftFoot == null && (name.EndsWith("L Foot", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith("LeftFoot", StringComparison.OrdinalIgnoreCase)))
                {
                    leftFoot = bone;
                }
                else if (rightFoot == null && (name.EndsWith("R Foot", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith("RightFoot", StringComparison.OrdinalIgnoreCase)))
                {
                    rightFoot = bone;
                }
            }
            if (head != null && hips != null)
            {
                // 몸 굵기는 머리~골반 길이에 비례시켜 모델 크기가 달라도 맞게 한다.
                float torso = Vector3.Distance(head.position, hips.position);
                float score = GetSegmentHitScore(head.position + Vector3.up * torso * 0.2f, hips.position, torso * 0.5f, screenPoint);
                if (leftFoot != null)
                {
                    score = Mathf.Min(score, GetSegmentHitScore(hips.position, leftFoot.position, torso * 0.26f, screenPoint));
                }
                if (rightFoot != null)
                {
                    score = Mathf.Min(score, GetSegmentHitScore(hips.position, rightFoot.position, torso * 0.26f, screenPoint));
                }
                return score;
            }
            // 머리·골반 뼈를 찾지 못한 적은 몸통 메시(정점이 가장 많은 스킨 메시)가 화면에서 차지하는 사각형으로 본다.
            SkinnedMeshRenderer body = null;
            foreach (SkinnedMeshRenderer skin in enemy.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (skin.enabled && skin.sharedMesh != null
                    && (body == null || skin.sharedMesh.vertexCount > body.sharedMesh.vertexCount))
                {
                    body = skin;
                }
            }
            if (body == null)
            {
                return float.MaxValue;
            }
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            Bounds bounds = body.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 screen = _camera.WorldToScreenPoint(bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f)));
                if (screen.z <= 0f)
                {
                    return float.MaxValue;
                }
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            Vector2 half = (max - min) * 0.5f;
            if (half.x < 0.5f || half.y < 0.5f)
            {
                return float.MaxValue;
            }
            Vector2 offset = screenPoint - (min + max) * 0.5f;
            return Mathf.Max(Mathf.Abs(offset.x) / half.x, Mathf.Abs(offset.y) / half.y);
        }

        // 월드의 굵은 선분(캡슐)을 화면에 옮겨, 누른 점이 선분에서 얼마나 떨어졌는지를 굵기 대비 비율로 돌려준다.
        private float GetSegmentHitScore(Vector3 start, Vector3 end, float radius, Vector2 screenPoint)
        {
            Vector3 a = _camera.WorldToScreenPoint(start);
            Vector3 b = _camera.WorldToScreenPoint(end);
            if (a.z <= 0f || b.z <= 0f)
            {
                return float.MaxValue;
            }
            Vector2 line = (Vector2)b - (Vector2)a;
            float t = line.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot(screenPoint - (Vector2)a, line) / line.sqrMagnitude) : 0f;
            float depth = Mathf.Lerp(a.z, b.z, t);
            float pixelsPerMeter = _camera.pixelHeight / (2f * depth * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            return Vector2.Distance(screenPoint, (Vector2)a + line * t) / Mathf.Max(1f, radius * pixelsPerMeter);
        }

        // 테스트용 치트: 전투 중 플레이어 폭주 게이지를 채운다. 에디터·Development 빌드에서만 동작한다.
        public bool DebugFillRage()
        {
            if (!_enableCheats || _session == null || !_session.DebugSetRageEnergy("player", _rageCheatValue))
            {
                return false;
            }
            _cachedSnapshot = null;
            RefreshUI();
            return true;
        }

        // 테스트용 치트 키. 에디터와 Development 빌드에서만 동작한다. 씬을 다시 여는 경우 true를 돌려 이번 프레임을 끝낸다.
        private CK.SemesterProject.LevelDesign.LevelTriggerZone[] _cheatCheckpoints;
        private int _cheatCheckpointIndex = -1;

        private bool HandleCheatKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (!_enableCheats || keyboard == null || !GameInputFocus.HasFocus)
            {
                return false;
            }
            if (keyboard[_restartCheatKey].wasPressedThisFrame)
            {
                DebugRestartGame();
                return true;
            }
            if (keyboard[_healCheatKey].wasPressedThisFrame)
            {
                DebugRestorePlayer();
            }
            if (IsInBattle)
            {
                if (keyboard[_winCheatKey].wasPressedThisFrame)
                {
                    DebugWinBattle();
                }
            }
            else if (keyboard[_bossWarpCheatKey].wasPressedThisFrame)
            {
                DebugWarpToBoss();
            }
            else if (keyboard[_checkpointCheatKey].wasPressedThisFrame)
            {
                DebugWarpToCheckpoint(keyboard.shiftKey.isPressed ? -1 : 1);
            }
            return false;
        }

        // 체크포인트 구역(LevelTriggerZone, 체크포인트 켜짐)을 하이어라키 순서(구역 진행 순서)로 돌며 순간이동한다.
        // 구역 안으로 들어가므로 구역 진입 처리(위치 이름·목표·재시작 지점)도 그대로 실행된다.
        public void DebugWarpToCheckpoint(int step)
        {
            if (!_enableCheats || IsInBattle)
            {
                return;
            }
            if (_cheatCheckpoints == null)
            {
                _cheatCheckpoints = FindObjectsByType<CK.SemesterProject.LevelDesign.LevelTriggerZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(zone => zone.IsCheckpoint)
                    .OrderBy(zone => GetHierarchyOrder(zone.transform), StringComparer.Ordinal)
                    .ToArray();
            }
            if (_cheatCheckpoints.Length == 0)
            {
                return;
            }
            int count = _cheatCheckpoints.Length;
            _cheatCheckpointIndex = ((_cheatCheckpointIndex < 0 && step < 0 ? 0 : _cheatCheckpointIndex + step) % count + count) % count;
            CK.SemesterProject.LevelDesign.LevelTriggerZone checkpoint = _cheatCheckpoints[_cheatCheckpointIndex];
            Bounds bounds = checkpoint.GetComponent<Collider>().bounds;
            Vector3 target = new Vector3(bounds.center.x, bounds.min.y + 0.1f, bounds.center.z);
            if (NavMesh.SamplePosition(target, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                target = hit.position;
            }
            SetPlayerPose(target, _movement.transform.rotation);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// 마지막 체크포인트(전투 패배 시 다시 시작하는 위치)로 플레이어를 옮긴다. 구멍에 떨어졌을 때 FallRecovery가 부른다.
        /// 전투 중이면 아무것도 하지 않고 false를 돌려준다.
        /// </summary>
        public bool RecoverToRespawnPoint()
        {
            return RecoverToPosition(_spawn);
        }

        /// <summary>
        /// 플레이어를 지정한 자리(가까운 NavMesh 위)로 옮긴다. 낙하 직전 서 있던 안전 지점으로 되돌릴 때 FallRecovery가 부른다.
        /// 전투 중이면 아무것도 하지 않고 false를 돌려준다.
        /// </summary>
        public bool RecoverToPosition(Vector3 target)
        {
            if (IsInBattle || _movement == null || _characterController == null)
            {
                return false;
            }
            if (NavMesh.SamplePosition(target, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                target = hit.position;
            }
            SetPlayerPose(target, _movement.transform.rotation);
            _movement.ResetFall();
            _lastPlayerPosition = target;
            // 돌아온 자리 근처 몬스터와 바로 부딪혀 전투가 시작되지 않게 잠시 쉰다.
            _encounterCooldown = Mathf.Max(_encounterCooldown, Time.time + 2f);
            Physics.SyncTransforms();
            return true;
        }

        private static string GetHierarchyOrder(Transform transform)
        {
            var order = new System.Text.StringBuilder();
            for (Transform current = transform; current != null; current = current.parent)
            {
                order.Insert(0, current.GetSiblingIndex().ToString("D4") + "/");
            }
            return order.ToString();
        }

        public bool DebugWinBattle()
        {
            if (!_enableCheats || _session == null || _skillCutscene != null && _skillCutscene.IsPlaying || !_session.DebugWinBattle())
            {
                return false;
            }
            if (_sequenceRunner != null)
            {
                _sequenceRunner.Abort();
            }
            _cachedSnapshot = null;
            _elapsed = 0f;
            RefreshUI();
            return true;
        }

        public void DebugRestorePlayer()
        {
            if (!_enableCheats || _playerState == null)
            {
                return;
            }
            if (IsInBattle && _session != null && _session.DebugRestore("player"))
            {
                _cachedSnapshot = null;
                RefreshUI();
            }
            _playerState.RestoreFull();
        }

        public void DebugWarpToBoss()
        {
            if (!_enableCheats || IsInBattle)
            {
                return;
            }
            if (_bossWarpPoint == null)
            {
                GameObject point = GameObject.Find("Boss_RetryPoint");
                _bossWarpPoint = point != null ? point.transform : null;
            }
            if (_bossWarpPoint == null)
            {
                return;
            }
            SetPlayerPose(_bossWarpPoint.position, _bossWarpPoint.rotation);
            Physics.SyncTransforms();
        }

        public void DebugRestartGame()
        {
            if (!_enableCheats)
            {
                return;
            }
            Time.timeScale = 1f;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (!CK.SemesterProject.UI.SceneFadeTransition.Run(scene, 0.4f, 0.6f, PlayerSessionState.ResetSession))
            {
                PlayerSessionState.ResetSession();
                UnityEngine.SceneManagement.SceneManager.LoadScene(scene);
            }
        }

        // 살아 있는 적이 하나뿐이면 고를 것이 없으므로, 플레이어 차례가 오면 클릭 없이 바로 그 적을 대상으로 지정한다.
        // 진입 UI 연출이나 안내 팝업·보스 설명을 기다리는 동안에는 미룬다.
        private void AutoSelectOnlyTarget()
        {
            if (!_autoSelectsOnlyTarget || HasSelectedBattleTarget || HoldsMonsterTurns || HoldsMonsterTurnsForGuide
                || BattleHudPanels.IsEntryAnimating || !CanInput(Snapshot))
            {
                return;
            }
            int only = -1;
            for (int index = 0; index < _encounterMembers.Length; index++)
            {
                string id = GetMonsterId(index);
                if (Snapshot.Combatants.Any(unit => unit.InstanceId == id && unit.Hp > 0))
                {
                    if (only >= 0)
                    {
                        return;
                    }
                    only = index;
                }
            }
            if (only >= 0)
            {
                SelectTarget(only);
            }
        }

        public void SelectTarget(int index)
        {
            if (!CanInput(Snapshot) || index < 0 || index >= _encounterMembers.Length)
            {
                return;
            }
            string id = GetMonsterId(index);
            if (Snapshot.Combatants.Any(unit => unit.InstanceId == id && unit.Hp > 0))
            {
                _targetId = id;
                HasSelectedBattleTarget = true;
                RefreshUI();
            }
        }

        // 필드 지형과 관계없이 넓은 전용 장소에서 전투하도록 참여자를 옮긴다. 장소가 없으면 기존처럼 현재 자리에서 배치한다.
        private void MoveToBattleArena()
        {
            if (_battleArena == null || _isInBattleArena)
            {
                return;
            }
            _arenaReturnPlayerPose = new Pose(_movement.transform.position, _movement.transform.rotation);
            _arenaReturnMemberPoses = _encounterMembers.Select(member => new Pose(member.transform.position, member.transform.rotation)).ToArray();
            Vector3 forward = Vector3.ProjectOnPlane(_battleArena.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 center = _battleArena.position;
            Vector3 playerPosition = center - forward * (_battleSpacing * 0.5f);
            SetPlayerPose(playerPosition, Quaternion.LookRotation(forward));
            // 적 줄을 카메라 yaw만큼 돌려 화면과 나란히 세운다. 옆으로만 벌리면 오른쪽 적이 카메라에 붙어 크게 잘린다.
            Vector3 row = Quaternion.AngleAxis(_battleCameraAngles.y, Vector3.up) * right;
            for (int i = 0; i < _encounterMembers.Length; i++)
            {
                // 진형은 '플레이어→첫 적' 방향을 전투 정면으로 삼으므로 첫 적을 정면에 두고 나머지는 진형과 같은 순서(왼쪽, 오른쪽)로 세운다.
                // 첫 적을 줄 끝에 두면 여러 마리 전투 전체가 경기장에서 20° 넘게 돌아가 화각이 틀어진다.
                float sideOffset = i == 0 ? 0f : i == 1 ? -ArenaMemberSpacing : ArenaMemberSpacing;
                Vector3 position = center + forward * (_battleSpacing * 0.5f) + row * sideOffset;
                WarpEnemy(_encounterMembers[i], position, Quaternion.LookRotation(Vector3.ProjectOnPlane(playerPosition - position, Vector3.up)));
            }
            Physics.SyncTransforms();
            _isInBattleArena = true;
        }

        private void ReturnFromBattleArena(bool keepPlayerPosition)
        {
            if (!_isInBattleArena)
            {
                return;
            }
            _isInBattleArena = false;
            // 패배 시에는 Formation이 플레이어를 체크포인트로 옮겼으므로 플레이어 위치는 유지한다.
            if (!keepPlayerPosition)
            {
                SetPlayerPose(_arenaReturnPlayerPose.position, _arenaReturnPlayerPose.rotation);
            }
            for (int i = 0; i < _encounterMembers.Length && i < _arenaReturnMemberPoses.Length; i++)
            {
                if (_encounterMembers[i] != null)
                {
                    WarpEnemy(_encounterMembers[i], _arenaReturnMemberPoses[i].position, _arenaReturnMemberPoses[i].rotation);
                }
            }
            _arenaReturnMemberPoses = Array.Empty<Pose>();
            Physics.SyncTransforms();
        }

        private void SetPlayerPose(Vector3 position, Quaternion rotation)
        {
            bool wasEnabled = _characterController.enabled;
            _characterController.enabled = false;
            _movement.transform.SetPositionAndRotation(position, rotation);
            _characterController.enabled = wasEnabled;
            CinemachineCamera follow = _movement.GetComponentInChildren<CinemachineCamera>();
            if (follow != null)
            {
                follow.PreviousStateIsValid = false;
            }
        }

        internal static void WarpEnemy(EnemyStateMachine enemy, Vector3 position, Quaternion rotation)
        {
            NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(position);
            }
            else
            {
                enemy.transform.position = position;
            }
            enemy.transform.rotation = rotation;
        }

        // 좁은 방(튜토리얼 캡슐 구역 등)에서도 진입할 수 있도록 기본 간격으로 자리가 없으면 간격을 줄여 다시 찾는다.
        private bool TryPlaceFormation(TutorialBattleFormation formation, out Pose battlePose)
        {
            foreach (float scale in FallbackSpacingScales)
            {
                float spacing = Mathf.Max(MinimumBattleSpacing, _battleSpacing * scale);
                Pose candidatePose = default;
                if (formation.TryPlace(spacing, (playerSlot, enemySlot) => TryGetGroupPose(
                    playerSlot, enemySlot, formation.EnemySlots, ConfiguredCameraOffset,
                    _battleFieldOfView, out candidatePose)))
                {
                    battlePose = candidatePose;
                    return true;
                }
            }
            battlePose = default;
            return false;
        }

        private bool TryGetGroupPose(Vector3 playerSlot, Vector3 enemyCenter, Vector3[] slots,
            Vector3 offset, float fieldOfView, out Pose pose)
        {
            for (int step = 0; step < 5; step++)
            {
                Vector3 adjusted = offset + new Vector3(step * 0.3f, step * 0.15f, -step * 0.65f);
                if (TutorialBattleCamera.TryGetPose(playerSlot, enemyCenter, _movement.transform,
                    _encounter.transform, adjusted, _battleCameraAngles, fieldOfView, _camera.aspect, out pose)
                    && IsGroupFramed(pose, slots, fieldOfView))
                {
                    return true;
                }
            }
            pose = default;
            return false;
        }

        private bool IsGroupFramed(Pose pose, Vector3[] slots, float fieldOfView)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (!TutorialBattleCamera.IsFramed(slots[i] + Vector3.up * 0.2f, pose, fieldOfView,
                    _camera.aspect, _movement.transform, _encounterMembers[i].transform)
                    || !TutorialBattleCamera.IsFramed(slots[i] + Vector3.up * 1.5f, pose, fieldOfView,
                    _camera.aspect, _movement.transform, _encounterMembers[i].transform))
                {
                    return false;
                }
            }
            return true;
        }

        public void UseSkill(int index)
        {
            BattleSnapshot state = Snapshot;
            if (!CanInput(state) || index < 0 || index >= _skills.Length)
            {
                return;
            }
            Submit(new BattleActionRequest(state.TurnId, "player", BattleActionKind.Skill,
                _skills[index].Id, _targetId, investmentStage: _investment));
        }

        public void Defend()
        {
            BattleSnapshot state = Snapshot;
            if (CanInput(state))
            {
                Submit(new BattleActionRequest(state.TurnId, "player", BattleActionKind.Defend, investmentStage: _investment));
            }
        }

        public void CycleInvestment()
        {
            if (CanInput(Snapshot))
            {
                _investment = (_investment + 1) % 6;
                RefreshUI();
            }
        }

        private void Submit(BattleActionRequest request)
        {
            if (!_session.TrySubmit(request, out BattleActionResult result, out BattleActionError error))
            {
                _notice.text = error == BattleActionError.InsufficientMemory ? "메모리가 부족합니다. 투자 단계를 줄이거나 방어하세요."
                    : error == BattleActionError.InsufficientRage ? "폭주 에너지가 부족합니다." : "현재 행동할 수 없습니다.";
                return;
            }
            _cachedSnapshot = null;
            _elapsed = 0;
            BeginMonsterHitWait(request, result);
            BeginEnemyHitWait(request, result);
            RefreshUI();
            bool startedCutscene = request.ActorId == "player" && request.Kind == BattleActionKind.Skill
                && !result.WasSkipped && TryPlaySkillCutscene(request, result);
            bool startedSequence = !startedCutscene && request.Kind == BattleActionKind.Skill
                && !result.WasSkipped && !result.IsTurnStartEffect && TryPlaySkillSequence(request, result);
            startedCutscene |= startedSequence;
            if (!startedCutscene && request.ActorId == "player" && request.Kind == BattleActionKind.Skill && !result.WasSkipped
                && _battleAnimation != null && _isSkillPresentationEnabled)
            {
                _playerMotionSeconds = _battleAnimation.PlaySkill(request.SkillId, out _playerMotionApproaches);
                _playerMotionActionId = _playerMotionSeconds > 0f ? result.ActionId : -1;
            }
            if (!startedCutscene && request.ActorId == "player" && request.Kind == BattleActionKind.Skill && !result.WasSkipped
                && _isSkillPresentationEnabled)
            {
                foreach (SkillCinematicBinding binding in _skillCinematics)
                {
                    if (binding.Cinematic != null && binding.SkillId == request.SkillId)
                    {
                        // 연출이 끝날 때까지 결과 연출(피해 반영·다음 행동)을 기다린다.
                        _playerMotionSeconds = Mathf.Max(_playerMotionSeconds, binding.Cinematic.Play(_camera));
                        _playerMotionActionId = result.ActionId;
                        break;
                    }
                }
            }
            string actor = Snapshot.Combatants.First(unit => unit.InstanceId == request.ActorId).Data.DisplayName;
            _notice.text = result.WasSkipped ? actor + " 행동 불능" : request.Kind == BattleActionKind.Defend ? actor + " 방어"
                : actor + " 행동 완료";
            foreach (BattleStateChange change in result.Changes)
            {
                if (change.HpDelta < 0)
                {
                    _notice.text += " · 피해 " + -change.HpDelta;
                }
            }
            RefreshUI();
        }

        /// <summary>
        /// 화면에 보여 줄 HP. 몬스터 공격이 아직 플레이어에게 닿지 않았으면 맞기 전 HP를, 그 밖에는 실제 HP를 돌려준다.
        /// </summary>
        public int GetDisplayedHp(CombatantState unit)
        {
            if (unit == null)
            {
                return 0;
            }
            bool isMonsterHitPending = _session != null && _session.PendingResult != null
                && _session.PendingResult.ActionId == _monsterHitActionId;
            if (isMonsterHitPending && !_hasMonsterHitLanded && unit.InstanceId == "player")
            {
                return _playerHpBeforeHit;
            }
            if (isMonsterHitPending && unit.InstanceId == _counterAttackerId)
            {
                return _counterAttackerHpBeforeHit;
            }
            if (_enemyHpBeforeHit.TryGetValue(unit.InstanceId, out int before))
            {
                return Mathf.RoundToInt(Mathf.Lerp(before, unit.Hp, _enemyDamageShown));
            }
            return unit.Hp;
        }

        // 플레이어 공격으로 적 HP가 줄었으면, 공격이 닿을 때까지 적 HP 표시를 맞기 전 값으로 둔다.
        private void BeginEnemyHitWait(BattleActionRequest request, BattleActionResult result)
        {
            _enemyHpBeforeHit.Clear();
            _enemyDamageShown = 1f;
            _enemyLabelDamage.Clear();
            _enemyLabelWeak.Clear();
            _enemyLabelShown = 1f;
            if (request.ActorId != "player" || request.Kind != BattleActionKind.Skill || result.WasSkipped || result.IsTurnStartEffect)
            {
                return;
            }
            foreach (BattleStateChange change in result.Changes)
            {
                string id = change.After.InstanceId;
                if (id == "player" || change.HpDelta >= 0)
                {
                    continue;
                }
                if (!_enemyHpBeforeHit.ContainsKey(id))
                {
                    _enemyHpBeforeHit.Add(id, change.Before.Hp);
                }
                _enemyLabelDamage.TryGetValue(id, out int total);
                _enemyLabelDamage[id] = total - change.HpDelta;
                _enemyLabelWeak[id] = IsWeakHit(result, id);
            }
            if (_enemyLabelDamage.Count > 0)
            {
                _enemyLabelShown = 0f;
            }
            if (_enemyHpBeforeHit.Count > 0)
            {
                _enemyDamageShown = 0f;
                DisplayRevision++;
            }
        }

        // 보여 줄 피해 비율(0 = 맞기 전, 1 = 실제 HP)을 올린다. 다 보여 주면 대기를 끝낸다.
        private void ShowEnemyDamage(float shown)
        {
            // 컷신이 타격 시점을 알려 주는 동안에는 피해 숫자를 그 시점에만 띄운다(여기서 남은 피해를 한꺼번에 띄우지 않는다).
            if (_skillCutscene == null || !_skillCutscene.HasHitTimings)
            {
                ShowEnemyDamageLabels(shown);
            }
            if (_enemyHpBeforeHit.Count == 0 || shown <= _enemyDamageShown)
            {
                return;
            }
            _enemyDamageShown = Mathf.Clamp01(shown);
            _lastEnemyDamageTime = Time.unscaledTime;
            if (_enemyDamageShown >= 1f)
            {
                _enemyHpBeforeHit.Clear();
            }
            DisplayRevision++;
        }

        // 타격 순간 맞은 적마다 피해 숫자를 띄운다. shown은 지금까지 보여 준 피해 비율이며, 다단 히트는 이번에 늘어난 만큼만 띄운다.
        private void ShowEnemyDamageLabels(float shown)
        {
            shown = Mathf.Clamp01(shown);
            if (_enemyLabelDamage.Count == 0 || shown <= _enemyLabelShown)
            {
                return;
            }
            if (_damageLabels != null)
            {
                foreach (KeyValuePair<string, int> pair in _enemyLabelDamage)
                {
                    int amount = Mathf.RoundToInt(pair.Value * shown) - Mathf.RoundToInt(pair.Value * _enemyLabelShown);
                    if (amount > 0 && TryGetMonsterTransform(pair.Key, out Transform monster))
                    {
                        _damageLabels.Show(monster, amount, false, _enemyLabelWeak[pair.Key], _camera);
                    }
                }
            }
            _enemyLabelShown = shown;
            if (shown >= 1f)
            {
                _enemyLabelDamage.Clear();
                _enemyLabelWeak.Clear();
            }
        }

        // 약점을 맞았는지(속성 배율이 1보다 큼). 약점 연쇄 중에도 배율이 올라가므로 함께 잡힌다.
        private static bool IsWeakHit(BattleActionResult result, string targetId)
        {
            BattleHitResult hit = result.TargetHits.TryGetValue(targetId, out BattleHitResult found) ? found : result.Hit;
            return hit != null && hit.ElementMultiplier > 1.0001;
        }

        // 컷신(궁극기) 타임라인의 타격 시점마다 피해 숫자를 나눠 띄운다. 전투 UI가 꺼져 있는 동안이라 HP 바는 컷신이 끝난 뒤 기존대로 줄어든다.
        private void OnCutsceneHitReached(int index, int count)
        {
            if (_session == null || _session.PendingResult == null || _session.PendingResult.ActionId != _playerMotionActionId
                || _session.PendingResult.Request.ActorId != "player")
            {
                return;
            }
            ShowEnemyDamageLabels(count > 0 ? (index + 1f) / count : 1f);
        }

        // 스킬 시퀀스의 타격 지점마다 피해를 나눠 보여 주고(다단 히트는 여러 번에 걸쳐 줄어든다), 타격 임팩트도 함께 준다.
        private void OnSequenceHitReached(int index, int count)
        {
            BattleActionResult pending = _session?.PendingResult;
            if (pending != null && pending.ActionId == _counterActionId)
            {
                LandCounter();
                return;
            }
            if (pending == null || pending.ActionId != _sequenceActionId)
            {
                return;
            }
            if (pending.Request.ActorId != "player")
            {
                if (pending.ActionId == _teleportSequenceActionId && pending.ActionId == _monsterHitActionId)
                    LandMonsterHit();
                return;
            }
            ShowEnemyDamage(count > 0 ? (index + 1f) / count : 1f);
            // 베기 타임라인은 자체 히트스톱·카메라 흔들림을 쓰므로 기존 히트스톱·FOV 펀치를 겹치지 않는다.
            if (_sequenceRunner != null && _sequenceRunner.IsSlashTimelineAttack)
            {
                return;
            }
            _hitStopActionId = pending.ActionId;
            _hitStopRemaining = _hitStopSeconds;
            _hitImpulse = 1f;
        }

        /// <summary>GetDisplayedHp 값이 바뀔 때마다 늘어난다. HUD가 다시 그릴 때를 아는 데 쓴다.</summary>
        public int DisplayRevision { get; private set; }

        // 몬스터 공격으로 플레이어 HP가 줄었으면, 공격이 닿는 순간까지 HP 표시와 피격 모션을 미룬다.
        private void BeginMonsterHitWait(BattleActionRequest request, BattleActionResult result)
        {
            _monsterHitActionId = -1;
            _hasMonsterHitLanded = true;
            _monsterHitDriver = null;
            _monsterHitTailSeconds = 0f;
            _counterAttackerId = null;
            _counterActionId = -1;
            if (request.ActorId == "player" || request.Kind != BattleActionKind.Skill || result.WasSkipped || result.IsTurnStartEffect)
            {
                return;
            }
            BattleStateChange damage = result.Changes.FirstOrDefault(change => change.After.InstanceId == "player" && change.HpDelta < 0);
            if (damage == null)
            {
                return;
            }
            _monsterHitActionId = result.ActionId;
            _hasMonsterHitLanded = false;
            _playerHpBeforeHit = damage.Before.Hp;
            BattleStateChange counter = result.Changes.FirstOrDefault(change => change.After.InstanceId == request.ActorId && change.HpDelta < 0);
            if (counter != null)
            {
                _counterAttackerId = request.ActorId;
                _counterAttackerHpBeforeHit = counter.Before.Hp;
            }
            if (TryGetMonsterTransform(request.ActorId, out Transform attacker))
            {
                _monsterHitDriver = attacker.GetComponentInChildren<LevelDesign.MonsterAnimationDriver>();
                _monsterHitAttackCount = _monsterHitDriver != null ? _monsterHitDriver.AttackCount : 0;
            }
            DisplayRevision++;
        }

        // 공격이 닿은 순간: HP 표시를 실제 값으로 줄이고 플레이어 피격 모션을 재생한다. 이 공격으로 쓰러지면 사망 모션을 재생한다.
        private void LandMonsterHit()
        {
            if (_hasMonsterHitLanded)
            {
                return;
            }
            _hasMonsterHitLanded = true;
            _monsterHitElapsed = _elapsed;
            ShowPlayerDamageLabel();
            _monsterHitTailSeconds = PlayPlayerHitMotion();
            DisplayRevision++;
            RefreshUI();
        }

        // 맞은 결과에 맞는 플레이어 모션(사망 또는 피격)을 재생하고 그 길이(초)를 돌려준다.
        private float PlayPlayerHitMotion()
        {
            if (_battleAnimation == null)
            {
                return 0f;
            }
            BattleActionResult pending = _session != null ? _session.PendingResult : null;
            bool isDead = pending != null && pending.Changes.Any(change => change.After.InstanceId == "player" && change.After.IsDead);
            float deathSeconds = isDead ? _battleAnimation.PlayDeath() : 0f;
            return deathSeconds > 0f ? deathSeconds : _battleAnimation.PlayHit();
        }

        // 몬스터 공격이 닿은 순간 플레이어 캐릭터가 맞은 자리에 피해 숫자를 띄운다.
        private void ShowPlayerDamageLabel()
        {
            BattleActionResult pending = _session != null ? _session.PendingResult : null;
            if (_damageLabels == null || pending == null || pending.ActionId != _monsterHitActionId)
            {
                return;
            }
            int damage = 0;
            foreach (BattleStateChange change in pending.Changes)
            {
                if (change.After.InstanceId == "player" && change.HpDelta < 0)
                {
                    damage -= change.HpDelta;
                }
            }
            _damageLabels.Show(_movement.transform, damage, true, IsWeakHit(pending, "player"), _camera);
        }

        // 연출 시간이 끝났을 때 부른다. 공격 모션이 시작됐으면 타격 프레임까지 기다리고, 시작하지 못했으면 지금 닿은 것으로 처리한다.
        // 닿은 뒤에는 피격 모션이 끝날 때까지 다음 차례로 넘기지 않는다.
        private bool ShouldHoldPresentationForHit(BattleActionResult pending)
        {
            if (pending == null || pending.ActionId != _monsterHitActionId || _elapsed >= PresentationSeconds + MaxHitWaitSeconds)
            {
                return false;
            }
            if (!_hasMonsterHitLanded)
            {
                bool hasMotionStarted = _monsterHitDriver != null && _monsterHitDriver.HasAttackHitTiming
                    && _monsterHitDriver.AttackCount != _monsterHitAttackCount;
                if (hasMotionStarted)
                {
                    return true;
                }
                LandMonsterHit();
            }
            return _elapsed - _monsterHitElapsed < _monsterHitTailSeconds;
        }

        // 몬스터 공격 연출이 끝났을 때 부른다. 잔상 반격이 있으면 반격 모션을 시작하고, 그 모션이 끝날 때까지 다음 차례로 넘기지 않는다.
        private bool ShouldHoldPresentationForCounter(BattleActionResult pending)
        {
            if (pending.ActionId != _counterActionId)
            {
                if (_counterAttackerId == null || pending.ActionId != _monsterHitActionId)
                {
                    return false;
                }
                _counterActionId = pending.ActionId;
                if (PlayCounterSequence(_counterAttackerId))
                {
                    return true;
                }
            }
            else if (_sequenceRunner != null && _sequenceRunner.IsPlaying)
            {
                return true;
            }
            // 반격 모션을 재생할 수 없었거나 타격 신호 없이 끝났으면 지금 반격 피해를 보여 준다.
            LandCounter();
            return false;
        }

        private bool PlayCounterSequence(string attackerId)
        {
            SkillSequenceAsset sequence = _sequenceRunner != null && _isSkillPresentationEnabled
                ? _sequenceRunner.FindPlayerSequence(CounterSkillId) : null;
            if (sequence == null || !TryGetMonsterTransform(attackerId, out Transform attacker))
            {
                return false;
            }
            // 차징 없이 바로 달려 나가 휘두르도록 돌진 시작 시점부터 재생한다.
            return _sequenceRunner.Play(sequence, _movement.transform, new[] { attacker }, 0, battleCamera: _camera,
                startTime: sequence.ApproachStart) > 0f;
        }

        // 반격이 공격자에게 닿은 순간: 공격자 HP 표시를 줄이고 반격 피해 숫자와 피격 모션을 보여 준다.
        private void LandCounter()
        {
            BattleActionResult pending = _session?.PendingResult;
            if (_counterAttackerId == null || pending?.Hit == null)
            {
                return;
            }
            if (TryGetMonsterTransform(_counterAttackerId, out Transform attacker))
            {
                if (_damageLabels != null)
                {
                    _damageLabels.Show(attacker, pending.Hit.CounterDamage, false, false, _camera);
                }
                LevelDesign.MonsterAnimationDriver driver = attacker.GetComponentInChildren<LevelDesign.MonsterAnimationDriver>();
                if (driver != null)
                {
                    driver.PlayHit();
                }
            }
            AppendNotice("잔상 반격 " + pending.Hit.CounterDamage);
            _counterAttackerId = null;
            _lastEnemyDamageTime = Time.unscaledTime;
            DisplayRevision++;
            RefreshUI();
        }

        // 스킬에 완성 컷신이 지정돼 있으면 컷신 컴포넌트가 재생한다. 컷신이 카메라·플레이어를 쥐므로 기존 접근·모션은 쓰지 않는다.
        private bool TryPlaySkillCutscene(BattleActionRequest request, BattleActionResult result)
        {
            if (_skillCutscene == null || !_isSkillPresentationEnabled)
            {
                return false;
            }
            TryGetMonsterTransform(string.IsNullOrEmpty(request.TargetId) ? _targetId : request.TargetId, out Transform target);
            if (!_skillCutscene.TryPlay(request.SkillId, target, out float seconds))
            {
                return false;
            }
            // 컷신이 끝날 때까지 결과 연출(피해 반영·다음 행동)을 기다린다.
            _playerMotionSeconds = seconds;
            _playerMotionActionId = result.ActionId;
            _playerMotionApproaches = false;
            return true;
        }

        // 스튜디오에서 만든 스킬 시퀀스가 연결돼 있으면 재생한다. 플레이어 스킬은 스킬 ID, 몬스터 공격은 몬스터 정의·속성으로 찾는다.
        private bool TryPlaySkillSequence(BattleActionRequest request, BattleActionResult result)
        {
            if (_sequenceRunner == null)
            {
                return false;
            }
            SkillSequenceAsset sequence;
            Transform caster;
            var targets = new List<Transform>();
            int selected = 0;
            bool usesOwnAttackMotion = false;
            if (request.ActorId == "player")
            {
                sequence = _isSkillPresentationEnabled ? _sequenceRunner.FindPlayerSequence(request.SkillId) : null;
                if (sequence == null)
                {
                    return false;
                }
                caster = _movement.transform;
                string targetId = string.IsNullOrEmpty(request.TargetId) ? _targetId : request.TargetId;
                for (int i = 0; i < _encounterMembers.Length; i++)
                {
                    EnemyStateMachine member = _encounterMembers[i];
                    if (member == null || !member.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    if (GetMonsterId(i) == targetId)
                    {
                        selected = targets.Count;
                    }
                    targets.Add(member.transform);
                }
            }
            else
            {
                if (!TryGetMonsterTransform(request.ActorId, out caster))
                {
                    return false;
                }
                TutorialMonster monster = caster.GetComponent<TutorialMonster>();
                sequence = _sequenceRunner.FindMonsterSequence(monster != null ? monster.Definition : null);
                // 보스(소나)는 뼈대가 일반 몬스터와 달라 적 기본 공격 시퀀스의 시전 클립이 맞지 않는다. 자기 공격 모션을 그대로 쓴다.
                usesOwnAttackMotion = monster != null && monster.Definition != null && monster.Definition.IsBoss;
                if (sequence == null)
                {
                    return false;
                }
                targets.Add(_movement.transform);
            }
            // 시퀀스가 끝날 때까지 결과 연출(피해 반영·다음 행동)을 기다린다.
            _playerMotionSeconds = _sequenceRunner.Play(sequence, caster, targets, selected,
                casterIsMonster: request.ActorId != "player", battleCamera: _camera,
                usesOwnAttackMotion: usesOwnAttackMotion);
            _teleportSequenceActionId = _sequenceRunner.UsesEnemyTeleport ? result.ActionId : -1;
            _playerMotionActionId = result.ActionId;
            _playerMotionApproaches = false;
            _sequenceActionId = result.ActionId;
            return true;
        }

        private bool CanInput(BattleSnapshot state)
        {
            return _cameraTime >= _cameraEntrySeconds && state != null && state.Phase == BattlePhase.AwaitingAction && state.CurrentActorId == "player";
        }

        private void RefreshUI()
        {
            BattleSnapshot state = Snapshot;
            CombatantState player = state.Combatants.First(unit => unit.InstanceId == "player");
            _playerState.ApplyBattleState(player);
            CombatantState[] monsters = state.Combatants.Where(unit => unit.Data.Team == BattleTeam.Monster).ToArray();
            if (!monsters.Any(unit => unit.InstanceId == _targetId && unit.Hp > 0))
            {
                _targetId = monsters.FirstOrDefault(unit => unit.Hp > 0)?.InstanceId;
            }
            for (int i = 0; i < _encounterMembers.Length; i++)
            {
                if (state.Phase != BattlePhase.AwaitingPresentation && monsters[i].Hp <= 0
                    && !EnemyDeathEffect.Play(_encounterMembers[i].gameObject, _enemyDeath,
                        TutorialBattleTargetHighlight.GetElementHighlightColor(monsters[i].CurrentElement)))
                {
                    _encounterMembers[i].gameObject.SetActive(false);
                }
                if (_targetButtons == null || i >= _targetButtons.Length || _targetButtons[i] == null)
                {
                    continue;
                }
                _targetButtons[i].gameObject.SetActive(true);
                _targetButtons[i].interactable = CanInput(state) && monsters[i].Hp > 0;
                TMP_Text label = _targetButtons[i].GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.text = (_targetId == monsters[i].InstanceId ? "▶ " : "") + (i + 1) + ". "
                        + monsters[i].Data.DisplayName + " [" + TutorialMonster.GetElementName(monsters[i].CurrentElement) + "]"
                        + (monsters[i].Hp <= 0 ? " (사망)" : "");
                }
            }
            if (_targetButtons != null)
            {
                for (int i = _encounterMembers.Length; i < _targetButtons.Length; i++)
                {
                    if (_targetButtons[i] != null)
                    {
                        _targetButtons[i].gameObject.SetActive(false);
                    }
                }
            }
            int shownHp = GetDisplayedHp(player);
            _hpBar.maxValue = player.Data.MaxHp;
            _hpBar.value = shownHp;
            _status.text = "HP " + shownHp + "/" + player.Data.MaxHp + "  메모리 " + player.Memory + "  폭주 " + player.RageEnergy
                + (player.ImprintDamage > 0 ? "  각인 " + player.ImprintDamage : "")
                + (player.HasAfterimageRecovery ? "  다음 방어 회복" : "") + (player.HasMemoryLoss ? "  메모리 고갈" : "");
            _enemyStatus.text = string.Join("\n", monsters.Select((monster, index) =>
                (monster.InstanceId == _targetId ? "▶ " : "") + (index + 1) + ". " + monster.Data.DisplayName
                + " [" + TutorialMonster.GetElementName(monster.CurrentElement) + "]  HP " + monster.Hp + "/" + monster.Data.MaxHp
                + "  메모리 " + monster.Memory
                + (monster.ImprintDamage > 0 ? "  각인 " + monster.ImprintDamage : "")
                + (monster.HasAfterimageRecovery ? "  다음 방어 회복" : "")))
                + "\n순서: " + string.Join(" → ", state.TurnOrder.Select(id =>
                    state.Combatants.First(unit => unit.InstanceId == id).Data.DisplayName));
            _investmentLabel.text = "투자 " + _investment + "단계 (" + _session.Rules.GetStageCost(_playerData, _investment) + ")";
            for (int i = 0; i < _skillButtons.Length; i++)
            {
                int cost = _session.Rules.GetStageCost(_playerData, _investment) + _skills[i].MemoryCost;
                _skillButtons[i].interactable = CanInput(state) && player.Memory >= cost && player.RageEnergy >= _skills[i].RageCost;
                if (_skillLabels[i] != null)
                {
                    _skillLabels[i].text = (i < 3 ? TutorialMonster.GetElementName(_skills[i].Element)
                        + (IsAwakened(_skills[i]) ? " 각성" : "") : _skills[i].DisplayName + (_skills[i].IsAreaOfEffect ? " (광역)" : ""))
                        + "\n위력 " + _skills[i].Power + " · M" + _skills[i].MemoryCost
                        + (_skills[i].RageCost > 0 ? " · 폭주-" + _skills[i].RageCost : " · 폭주+" + _skills[i].RageGain)
                        + "\n" + GetDamagePreview(state, _skills[i]);
                }
            }
            _investmentButton.interactable = CanInput(state);
            _defendButton.interactable = CanInput(state);
            _continueButton.gameObject.SetActive(false);
            if (state.Phase == BattlePhase.Finished)
            {
                if (!_hasRecordedBattleResult)
                {
                    _hasRecordedBattleResult = true;
                    _playerState.RecordBattleOutcome(state.Outcome);
                }
                _notice.text = state.Outcome == BattleOutcome.Victory ? "승리" : state.Outcome == BattleOutcome.Defeat ? "패배 · 시작 위치로 돌아갑니다" : "무승부";
                if (state.Outcome == BattleOutcome.Victory)
                {
                    _notice.text += " · BP +1 (보유 " + _playerState.BattlePoints + ")";
                }
            }
        }

        private void CreateAdditionalSkillButtons()
        {
            // 기본 스킬 각성 전·후 6행 + 특수·궁극기 2행
            if (_baseSkills.Length == 8)
            {
                var buttons = _skillButtons.ToList();
                for (int i = 0; i < 2; i++)
                {
                    Button button = Instantiate(_skillButtons[0], _skillButtons[0].transform.parent);
                    button.name = i == 0 ? "Special Skill" : "Ultimate Skill";
                    button.onClick = new Button.ButtonClickedEvent();
                    RectTransform rect = button.GetComponent<RectTransform>();
                    RectTransform sourceRect = _skillButtons[i].GetComponent<RectTransform>();
                    rect.anchoredPosition = sourceRect.anchoredPosition + new Vector2(0, -55);
                    buttons.Add(button);
                }
                _skillButtons = buttons.ToArray();
            }
        }

        private void ConfigureSkillLayout()
        {
            _skillLabels = _skillButtons.Select(button => button.GetComponentInChildren<TMP_Text>(true)).ToArray();
            foreach (TMP_Text label in _skillLabels.Where(label => label != null))
            {
                label.fontSize = 16;
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(6, 4);
                label.rectTransform.offsetMax = new Vector2(-6, -4);
            }
            for (int i = 0; i < _skillButtons.Length; i++)
            {
                RectTransform rect = _skillButtons[i].GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(1, 0);
                rect.sizeDelta = new Vector2(280, 95);
                int column = i < 3 ? i : i - 3;
                rect.anchoredPosition = new Vector2(-735 + column * 290, i < 3 ? 150 : 50);
            }
            _investmentButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-435, 225);
            _defendButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-145, 225);
            _status.rectTransform.anchoredPosition = new Vector2(0, 275);
            _hpBar.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 305);
            _continueButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-240, 340);
            _notice.rectTransform.anchorMin = _notice.rectTransform.anchorMax = new Vector2(0, 1);
            _notice.rectTransform.anchoredPosition = new Vector2(350, -30);
            _notice.rectTransform.sizeDelta = new Vector2(660, 48);
            _notice.fontSize = 18;
        }

        private string GetDamagePreview(BattleSnapshot state, SkillData skill)
        {
            if (_damagePredictor == null || _targetId == null || state.Outcome != BattleOutcome.None)
            {
                return "대상 없음";
            }
            var request = new BattleActionRequest(state.TurnId, "player", BattleActionKind.Skill,
                skill.Id, _targetId, investmentStage: _investment);
            BattleActionError error = _damagePredictor.ResolveOutcome(state, request, false, out _, out _);
            if (error != BattleActionError.None)
            {
                return error == BattleActionError.InsufficientRage ? "폭주 부족" : "메모리 부족";
            }
            BattleHitResult[] normal = _damagePredictor.TargetHits.Values.ToArray();
            _damagePredictor.ResolveOutcome(state, request, true, out _, out _);
            BattleHitResult[] critical = _damagePredictor.TargetHits.Values.ToArray();
            CombatantState player = state.Combatants.First(unit => unit.InstanceId == "player");
            string normalText = DamageRange(normal);
            string criticalText = DamageRange(critical);
            return (skill.IsAreaOfEffect ? "적별 " : "") + "일반 " + normalText + " / 치명 " + criticalText
                + "\n치명 확률 " + (_damagePredictor.GetCriticalChance(player, skill) * 100).ToString("0") + "%";
        }

        private static string DamageRange(BattleHitResult[] hits)
        {
            if (hits.Length == 0)
            {
                return "0";
            }
            int min = hits.Min(hit => hit.Damage);
            int max = hits.Max(hit => hit.Damage);
            return min == max ? min.ToString() : min + "~" + max;
        }

        /// <summary>컷신·대사·연출 잠금 중이면 true. 이 동안 필드 몬스터는 멈추고 전투도 시작하지 않는다.</summary>
        private const float LevelProgressSearchInterval = 1f;
        private float _nextLevelProgressSearchTime;

        public bool IsFieldEventPlaying()
        {
            if (LevelDesign.CutsceneDialogueView.IsShowing || LevelDesign.CutscenePreset.IsAnyCutscenePlaying)
            {
                return true;
            }
            // LevelProgress가 없는 씬에서 매 프레임 씬 전체를 뒤지지 않도록 1초에 한 번만 다시 찾는다.
            if (_levelProgress == null && Time.unscaledTime >= _nextLevelProgressSearchTime)
            {
                _nextLevelProgressSearchTime = Time.unscaledTime + LevelProgressSearchInterval;
                _levelProgress = FindFirstObjectByType<LevelDesign.LevelProgress>();
            }
            return _levelProgress != null && _levelProgress.IsControlLocked;
        }

        public void SetEnemiesCutscenePaused(bool isPaused)
        {
            if (IsInBattle)
            {
                return;
            }
            // 컷신과 연출 잠금은 따로 끝나므로, 한쪽이 끝나도 다른 쪽이 남아 있으면 계속 멈춰 둔다.
            // Esc 메뉴·스킬 강화 창처럼 시간을 멈추는 화면의 잠금은 몬스터 AI를 끄지 않는다(껐다 켜면 순찰이 처음부터 다시 시작된다).
            bool isFieldEvent = IsFieldEventPlaying();
            isPaused |= isFieldEvent && (_levelProgress == null || _levelProgress.PausesFieldEnemies
                || LevelDesign.CutsceneDialogueView.IsShowing || LevelDesign.CutscenePreset.IsAnyCutscenePlaying);
            SetEnemiesPaused(isPaused);
            if (isPaused)
            {
                _encounterCooldown = Time.time + 1.5f;
            }
        }

        public void ReturnToExploration()
        {
            if (!IsInBattle || Snapshot.Phase != BattlePhase.Finished)
            {
                return;
            }
            BattleSnapshot state = Snapshot;
            CombatantState player = state.Combatants.First(unit => unit.InstanceId == "player");
            if (state.Outcome == BattleOutcome.Victory)
            {
                _playerState.ApplyBattleState(player);
                foreach (EnemyStateMachine member in _encounterMembers)
                {
                    member.gameObject.SetActive(false);
                }
            }
            else
            {
                _playerState.RestoreFull();
            }
            _lastHistory = _session.History;
            _session = null;
            HasSelectedBattleTarget = false;
            _encounterCooldown = Time.time + 3;
            RestoreExploration(state.Outcome != BattleOutcome.Victory, state.Outcome == BattleOutcome.Victory);
            _battleUI.SetActive(false);
            FieldBattleEnded?.Invoke(state.Outcome);
            _notice.text = _enemies.All(enemy => enemy == null || !enemy.gameObject.activeSelf) ? "모든 몬스터를 처치했습니다." : "WASD 이동 · 좌클릭 선제 진입 · Q 소리";
        }

        // 겹 띠 전환으로 화면을 덮은 뒤 필드로 돌아가고, 띠가 걷히며 필드가 드러난다.
        // 전환이 없거나 재생할 수 없으면 바로 돌아간다. 직접 부르는 ReturnToExploration은 늘 즉시 처리된다.
        private void ReturnToExplorationWithTransition()
        {
            bool isPlaying = _transitionPlayer != null
                && _transitionPlayer.Play(BattleTransitionStyle.LayeredStripe, OnEndTransitionCovered);
            if (!isPlaying)
            {
                ReturnToExploration();
                return;
            }
            _isEndTransitionPlaying = true;
        }

        private void OnEndTransitionCovered()
        {
            _isEndTransitionPlaying = false;
            ReturnToExploration();
        }

        public void CancelBattle()
        {
            _isEndTransitionPlaying = false;
            _debugBattleCamera = false;
            EndCameraPreview();
            if (IsInBattle)
            {
                RestoreExploration();
                _lastHistory = _session.History;
                _session = null;
                HasSelectedBattleTarget = false;
                _cachedSnapshot = null;
                _battleUI.SetActive(false);
            }
            _encounterCooldown = 0f;
        }

        // 선택한 대상 몬스터의 발밑 링·하이라이트를 갱신한다. 전투 카메라가 자리 잡은 뒤, 컷신이 아닐 때만 보인다.
        private void UpdateTargetHighlight()
        {
            Transform target = null;
            BattleElement element = default;
            if (!string.IsNullOrEmpty(_targetId) && TryGetMonsterTransform(_targetId, out target))
            {
                TutorialMonster monster = target.GetComponent<TutorialMonster>();
                if (monster != null && monster.Definition != null)
                {
                    element = monster.Definition.Element;
                }
            }
            bool visible = target != null && !IsSkillCutscenePlaying && _cameraTime >= _cameraEntrySeconds
                && _sequenceRunner?.HasTeleportVfxFor(target) != true;
            _targetHighlight.UpdateHighlight(target, element, visible, CanInput(Snapshot));
        }

        private void RestoreExploration(bool respawn = false, bool defeated = false)
        {
            _targetHighlight.Clear();
            if (_skillCutscene != null)
            {
                _skillCutscene.Abort();
            }
            if (_sequenceRunner != null)
            {
                _sequenceRunner.Abort();
            }
            _sequenceActionId = -1;
            _teleportSequenceActionId = -1;
            _enemyHpBeforeHit.Clear();
            _enemyDamageShown = 1f;
            _debugBattleCamera = false;
            _isBattleCameraActive = false;
            _hitStopRemaining = 0f;
            _hitImpulse = 0f;
            _attackCameraWeight = 0f;
            _finishDelayRemaining = -1f;
            _lastEnemyDamageTime = float.NegativeInfinity;
            CK.SemesterProject.SkillSequence.SkillCameraShake.Clear();
            // 필드에서는 HP를 보존하고 메모리만 최초값으로 회복한다.
            _playerState.RestoreFieldMemory();
            _cachedSnapshot = null;
            foreach (TutorialBattleActionPresentation presentation in _presentations)
            {
                presentation.Restore();
            }
            _presentations = Array.Empty<TutorialBattleActionPresentation>();
            foreach (TutorialBattleActionPresentation presentation in _monsterPresentations)
            {
                presentation.Restore();
            }
            _monsterPresentations = Array.Empty<TutorialBattleActionPresentation>();
            _formation?.Restore(respawn ? (Vector3?)_spawn : null);
            ReturnFromBattleArena(respawn);
            _formation = null;
            if (_fieldUI != null)
            {
                _fieldUI.SetActive(_fieldUIWasActive);
            }
            _camera.transform.SetPositionAndRotation(_cameraPosition, _cameraRotation);
            _camera.fieldOfView = _cameraFieldOfView;
            _camera.orthographic = _cameraWasOrthographic;
            _brain.enabled = _brainEnabled;
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animator.speed = _animatorSpeed;
            }
            // 전투 모션을 비우면 다시 켜지는 PlayerMovement가 필드 모션으로 되돌린다.
            if (_battleAnimation != null)
            {
                _battleAnimation.ExitBattle();
            }
            _playerMotionActionId = -1;
            _monsterHitActionId = -1;
            _hasMonsterHitLanded = true;
            _monsterHitDriver = null;
            _playerMotionSeconds = 0f;
            _isCinematicCameraActive = false;
            _movement.enabled = _movementEnabled;
            _orbit.enabled = _orbitEnabled;
            SetBackgroundEnemiesHidden(false);
            foreach (EnemyStateMachine member in _encounterMembers)
            {
                if (member != null)
                {
                    EnemyDeathEffect.Cancel(member.gameObject);
                    member.gameObject.SetActive(!defeated);
                }
            }
            _encounterMembers = Array.Empty<EnemyStateMachine>();
            SetEnemiesPaused(false);
            _lastPlayerPosition = _movement.transform.position;
        }

        private void SetBackgroundEnemiesHidden(bool isHidden)
        {
            if (isHidden)
            {
                foreach (EnemyStateMachine enemy in _enemies)
                {
                    if (enemy == null || _encounterMembers.Contains(enemy) || _backgroundEnemyStates.ContainsKey(enemy.gameObject))
                    {
                        continue;
                    }
                    _backgroundEnemyStates.Add(enemy.gameObject, enemy.gameObject.activeSelf);
                    enemy.gameObject.SetActive(false);
                }
                return;
            }
            foreach (KeyValuePair<GameObject, bool> entry in _backgroundEnemyStates)
            {
                if (entry.Key != null)
                {
                    entry.Key.SetActive(entry.Value);
                }
            }
            _backgroundEnemyStates.Clear();
        }

        private void SetEnemiesPaused(bool isPaused)
        {
            // 연출 잠금이 겹치거나(멈춤 중 다시 멈춤) 멈춘 적 없이 풀면 저장해 둔 켜짐 상태가 꺼짐으로 덮여
            // 필드 AI가 전부 꺼진 채 남는다. 상태가 바뀔 때만 저장·복원한다.
            if (_enemiesPaused == isPaused)
            {
                return;
            }
            _enemiesPaused = isPaused;
            AreFieldEnemiesPaused = isPaused;
            for (int i = 0; i < _enemies.Length; i++)
            {
                EnemyStateMachine enemy = _enemies[i];
                // 삭제되었거나 Inspector 연결이 비어 있는 몬스터는 제외한다.
                if (enemy == null)
                {
                    continue;
                }
                if (isPaused)
                {
                    _enemyEnabled[i] = enemy.enabled;
                    enemy.enabled = false;
                }
                else
                {
                    // 아직 꺼져 있는 구역의 몬스터도 되돌려야 나중에 구역이 켜졌을 때 필드 AI가 움직인다.
                    enemy.enabled = _enemyEnabled[i];
                }
            }
        }

        // 스킬 강화 창에서 부른다. 필드에서만 BP를 소모해 기본 스킬을 각성한다.
        public bool TryAwakenSkill(string skillId)
        {
            if (IsInBattle || !enabled || _playerState == null
                || !_playerState.TryAwaken(skillId, _basicSkillEnhancement.AwakeningCost))
            {
                return false;
            }
            RefreshPlayerData();
            return true;
        }

        private void OnDisable()
        {
            EndFieldStrike();
            _debugBattleCamera = false;
            EndCameraPreview();
            if (IsInBattle && _camera != null && _movement != null && _orbit != null && _brain != null)
            {
                RestoreExploration();
                _session = null;
                HasSelectedBattleTarget = false;
                _battleUI.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            _targetHighlight.Dispose();
            if (_sequenceRunner != null)
            {
                _sequenceRunner.HitReached -= OnSequenceHitReached;
            }
            if (_playerState != null)
            {
                _playerState.Changed -= RefreshFieldVitals;
            }
            if (_targetActions != null)
            {
                for (int i = 0; i < _targetActions.Length; i++)
                {
                    if (_targetButtons[i] != null)
                    {
                        _targetButtons[i].onClick.RemoveListener(_targetActions[i]);
                    }
                }
            }
            if (_skillActions == null)
            {
                return;
            }
            for (int i = 0; i < _skillButtons.Length; i++)
            {
                if (_skillButtons[i] != null)
                {
                    _skillButtons[i].onClick.RemoveListener(_skillActions[i]);
                }
            }
            if (_investmentButton != null)
            {
                _investmentButton.onClick.RemoveListener(CycleInvestment);
            }
            if (_defendButton != null)
            {
                _defendButton.onClick.RemoveListener(Defend);
            }
            if (_continueButton != null)
            {
                _continueButton.onClick.RemoveListener(ReturnToExploration);
            }
        }

        private void InitializeFieldVitals()
        {
            // 기존 TutorialDemo 연결도 사용할 수 있도록 필드 UI 안에서만 참조를 보완한다.
            if (_fieldHpBar == null)
            {
                _fieldHpBar = _fieldUI.GetComponentsInChildren<Slider>(true)
                    .FirstOrDefault(slider => slider.name == "hp_bar");
            }
            if (_fieldHpBar == null)
            {
                Debug.LogError("TutorialBattleController: 필드 HP 바 연결이 없습니다.", this);
                return;
            }
            _fieldHpBar.interactable = false;
            if (_fieldVitals != null || !_createsFieldVitalsLabel)
            {
                return;
            }
            Transform parent = _fieldHpBar.transform.parent;
            Transform existing = parent.Find("Player Field Vitals");
            if (existing != null)
            {
                _fieldVitals = existing.GetComponent<TMP_Text>();
            }
            if (_fieldVitals == null)
            {
                var label = new GameObject("Player Field Vitals", typeof(RectTransform), typeof(TextMeshProUGUI));
                label.layer = _fieldHpBar.gameObject.layer;
                label.transform.SetParent(parent, false);
                _fieldVitals = label.GetComponent<TMP_Text>();
                RectTransform bar = _fieldHpBar.GetComponent<RectTransform>();
                RectTransform rect = _fieldVitals.rectTransform;
                rect.anchorMin = bar.anchorMin;
                rect.anchorMax = bar.anchorMax;
                rect.pivot = bar.pivot;
                rect.anchoredPosition = bar.anchoredPosition + Vector2.up * 48f;
                rect.sizeDelta = new Vector2(bar.sizeDelta.x, 36f);
                _fieldVitals.font = _status.font;
                _fieldVitals.fontSize = 24f;
                _fieldVitals.alignment = TextAlignmentOptions.MidlineLeft;
                _fieldVitals.raycastTarget = false;
            }
        }

        private void RefreshFieldVitals()
        {
            if (_fieldHpBar != null)
            {
                _fieldHpBar.minValue = 0;
                _fieldHpBar.maxValue = _playerState.MaxHp;
                _fieldHpBar.SetValueWithoutNotify(_playerState.Hp);
            }
            if (_fieldMemoryBar != null)
            {
                _fieldMemoryBar.minValue = 0;
                _fieldMemoryBar.maxValue = Mathf.Max(1, _playerState.MaxMemory);
                _fieldMemoryBar.SetValueWithoutNotify(_playerState.Memory);
            }
            if (_fieldVitals != null)
            {
                _fieldVitals.text = "HP " + _playerState.Hp + "/" + _playerState.MaxHp
                    + "   메모리 " + _playerState.Memory + "/" + _playerState.MaxMemory;
            }
        }
    }
}
