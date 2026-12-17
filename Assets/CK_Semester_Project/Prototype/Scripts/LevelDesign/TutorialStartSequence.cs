using System.Collections;
using CK.SemesterProject.Audio;
using CK.SemesterProject.Battle;
using Semester.Enemies;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>
    /// 01 튜토리얼 구역 흐름. T01 시작 시퀀스(시나리오 영상 또는 페이드 인 → 캡슐 안에 누운 1인칭 시점 → 경비병 버튼 → 적색 점등 → 가스 분출
    /// → 캡슐 오류(깜빡임·스파크·흔들림) → 덮개가 터짐 → 1인칭 그대로(또는 캡슐 바깥 컷으로) 일어나 앉기 → 다리 내리기 → 뛰어내려 착지
    /// → 머리 뒤로 빠지며 플레이 카메라),
    /// C02 20초 대기 후 경비병 접근, 경비병 처치(C03) 후 T02 카드 키 상승.
    /// </summary>
    public sealed class TutorialStartSequence : MonoBehaviour
    {
        [Header("Timing")]
        [SerializeField, Min(0f), Tooltip("경비병이 버튼까지 걷는 시간(초). 1-4-A01")]
        private float _guardWalkSeconds = 2.5f;
        [SerializeField, Min(0f), Tooltip("버튼 누르기 시간(초). 1-4-A02")]
        private float _buttonPressSeconds = 1.5f;
        [SerializeField, Min(0f), Tooltip("플레이 시작 후 1인칭으로 적을 바라보기만 하는 시간(초)")]
        private float _openingHoldSeconds = 1f;
        [SerializeField, Min(0f), Tooltip("적색 점등 후 가스가 나오기까지의 시간(초)")]
        private float _alarmToGasSeconds = 0.6f;
        [SerializeField, Min(0f), Tooltip("가스가 차오르는 시간(초). 이후 캡슐 오류가 시작됩니다.")]
        private float _gasSeconds = 2.5f;
        [SerializeField, Min(0f), Tooltip("화면이 검은색에서 밝아지는 시간(초)")]
        private float _fadeInSeconds = 1.5f;
        [SerializeField, Min(0f), Tooltip("캡슐 오류(깜빡임·스파크·흔들림) 시간(초)")]
        private float _errorSeconds = 1.6f;
        [SerializeField, Min(0.01f), Tooltip("덮개가 튕겨 열리는 시간(초)")]
        private float _lidOpenSeconds = 0.35f;
        [SerializeField, Min(0f), Tooltip("덮개가 열린 뒤 일어나기 시작할 때까지의 시간(초)")]
        private float _openToThirdPersonSeconds = 0.5f;
        [SerializeField, Min(0.01f), Tooltip("캐릭터가 누운 자세에서 상체를 일으켜 앉는 시간(초)")]
        private float _riseSeconds = 1.4f;
        [SerializeField, Min(0.01f), Tooltip("무릎을 당겨 힘을 모은 뒤 발로 밀어 캡슐 벽 위에 걸터앉는 시간(초)")]
        private float _rimHoistSeconds = 1.1f;
        [SerializeField, Min(0.01f), Tooltip("벽 위에 앉은 채 상체를 젖히고 두 다리를 들어 엉덩이를 축으로 돌아 캡슐 밖으로 넘기는 시간(초)")]
        private float _swingSeconds = 0.8f;
        [SerializeField, Min(0.01f), Tooltip("벽 위에서 엉덩이를 밀고 나가 미끄러지듯 내려와 발이 바닥에 닿는 시간(초)")]
        private float _stepOutSeconds = 0.7f;
        [SerializeField, Min(0.01f), Tooltip("착지해 무릎을 굽혔다가 일어서는 시간(초)")]
        private float _landSeconds = 0.55f;
        [SerializeField, Min(0f), Tooltip("착지 뒤 연출 카메라에서 플레이 카메라로 넘어가는 시간(초)")]
        private float _returnBlendSeconds = 1.1f;
        [SerializeField, Min(0.1f), Tooltip("조작 해제 후 플레이어가 공격하지 않으면 경비병이 다가오기까지의 시간(초). C02")]
        private float _guardWaitSeconds = 20f;
        [SerializeField, Min(0f), Tooltip("경비병 뒤돌기·놀람 시간(초). 1-4-A03")]
        private float _guardSurpriseSeconds = 1.5f;
        [SerializeField, Min(0f), Tooltip("카드 키 상승을 비추는 시간(초). T02")]
        private float _cardFocusSeconds = 1.5f;

        [Header("References")]
        [SerializeField] private LevelProgress _progress;
        [SerializeField, Tooltip("콘솔 데스크 앞 경비병(1-4). 비우면 경비병 연출 없이 캡슐 연출 뒤 바로 카드 키가 올라옵니다.")]
        private EnemyStateMachine _guard;
        [SerializeField, Tooltip("경비병이 버튼을 누르는 위치·방향")]
        private Transform _guardButtonPoint;
        [SerializeField] private CardKeyDesk _desk;
        [SerializeField, Tooltip("카드 키 상승을 비출 카메라 위치")]
        private Transform _deskView;
        [SerializeField, Tooltip("카메라가 바라볼 데스크 지점")]
        private Transform _deskFocus;
        [SerializeField, Tooltip("'경비병을 처치하거나 출입문 확인' 목표 때 미니맵이 안내할 곳(출입문). 비우면 안내선을 숨깁니다.")]
        private Transform _exitDoorTarget;
        [SerializeField, Tooltip("캡슐 안 1인칭 시점 카메라. 시작할 때 켜고, 연출이 끝나면 꺼서 3인칭 카메라로 블렌드합니다.")]
        private CinemachineCamera _firstPersonCamera;
        [SerializeField, Tooltip("1인칭 카메라 위치(캡슐 안 눈높이). 머리 뼈가 지정되면 머리 뼈를 따라갑니다.")]
        private Transform _firstPersonEye;
        [SerializeField, Tooltip("1인칭 카메라가 따라갈 캐릭터 머리 뼈(예: Bip001 Head)")]
        private Transform _firstPersonHeadBone;
        [SerializeField, Tooltip("머리 뼈에서 눈까지의 거리(얼굴 쪽, 정수리 쪽, m)")]
        private Vector2 _eyeOffsetFromHeadBone = new Vector2(0.14f, 0.05f);
        [SerializeField, Range(0f, 45f), Tooltip("캡슐 안에서 상체가 기대어 들려 있는 각도(도). 0이면 완전히 평평하게 눕습니다.")]
        private float _lyingReclineAngle = 15f;
        [SerializeField, Tooltip("1인칭 동안 숨길 렌더러(얼굴·머리카락·안경·손에 든 무기). 비우면 캐릭터 전체를 숨깁니다. 몸은 보여야 고개를 숙였을 때 자연스럽습니다.")]
        private Renderer[] _firstPersonHiddenRenderers;
        [SerializeField, Tooltip("캡슐 안에서 일어나 앉는 동안 캡슐 벽을 뚫고 보이는 렌더러(손에 든 무기 등). 캡슐 가장자리에서 뛰어내릴 때 다시 보입니다.")]
        private Renderer[] _podClippingRenderers;
        [SerializeField, Tooltip("1인칭 시선이 따라갈 경비병 지점(머리 등). 비우면 경비병 위치 + 1.5m")]
        private Transform _guardLookTarget;
        [SerializeField, Min(0f), Tooltip("1인칭 시선이 대상을 따라가는 속도. 클수록 빠르게 따라갑니다.")]
        private float _lookFollowSharpness = 3f;
        [SerializeField, Range(10f, 90f), Tooltip("누운 채 얼굴(천장 방향)에서 고개를 돌릴 수 있는 최대 각도(도). 대상이 이보다 바깥이면 이 각도까지만 돌립니다.")]
        private float _maxNeckAngle = 60f;
        [SerializeField, Range(0f, 45f), Tooltip("베개를 벤 것처럼 얼굴이 발 쪽으로 들려 있는 각도(도)")]
        private float _headLiftAngle = 22f;
        [SerializeField, Tooltip("캡슐에서 분출할 가스 파티클")]
        private ParticleSystem[] _gasVents;

        [Header("Pod")]
        [SerializeField, Tooltip("캡슐 덮개 회전축(경첩). 로컬 Z축 기준으로 돌려 엽니다.")]
        private Transform _podLidPivot;
        [SerializeField, Tooltip("덮개가 열리는 각도(도). 회전축은 아래 '덮개 회전축 방향'을 따릅니다.")]
        private float _podLidOpenAngle = -105f;
        [SerializeField, Tooltip("덮개 회전축 방향(덮개의 로컬 축). 기본은 Z축(0,0,1)입니다. 인스펙터 Rotation X만 바뀌고 Y 90·Z -90이 고정인 모델링 덮개는 (0,1,0)입니다.")]
        private Vector3 _podLidOpenAxis = Vector3.forward;
        [SerializeField, Tooltip("덮개와 함께 같은 각도로 열리는 추가 부품(유리 등). 덮개가 여러 메시로 나뉜 모델일 때 넣습니다.")]
        private Transform[] _podLidExtraParts = System.Array.Empty<Transform>();
        [SerializeField, Tooltip("캐릭터가 누워 있는 기준점(캡슐 바닥 윗면 중앙). 이 오브젝트의 -Z 방향이 머리 쪽입니다.")]
        private Transform _podLyingAnchor;
        [SerializeField, Tooltip("캡슐에서 나온 뒤 서 있을 위치·방향")]
        private Transform _podExitPoint;
        [SerializeField, Min(0f), Tooltip("누운 기준점에서 출구 쪽 캡슐 벽 윗면까지의 높이(m). 다리를 이 높이 위로 넘기고 벽 위에 걸터앉습니다.")]
        private float _podRimHeight = 0.38f;
        [SerializeField, Min(0f), Tooltip("누운 기준점에서 출구 쪽 캡슐 벽(걸터앉을 자리)까지의 수평 거리(m)")]
        private float _podRimDistance = 0.5f;
        [SerializeField, Tooltip("오류 때 튀는 스파크")]
        private ParticleSystem _errorSparks;
        [SerializeField, Tooltip("시작 페이드용 검은 화면")]
        private CanvasGroup _fadeOverlay;
        [SerializeField, Tooltip("오류 안내 문구")]
        private string _errorMessage = "[경고] 캡슐 시스템 오류 - 비상 개방";
        [SerializeField, Tooltip("적색 점등할 캡슐 램프")]
        private Renderer[] _alarmRenderers;
        [SerializeField] private Color _alarmColor = new Color(1f, 0.08f, 0.05f);

        [Header("Pod Escape Camera")]
        [SerializeField, Tooltip("켜면 캡슐에서 나오는 동안 머리를 따라가는 1인칭을 유지하고, 착지 뒤 머리 뒤로 빠지며 플레이 카메라로 넘어갑니다. 끄면 아래 캡슐 바깥 컷으로 보여 줍니다.")]
        private bool _isEscapeFirstPerson = true;
        [SerializeField, Tooltip("덮개가 터질 때 컷. 위치·시선은 누운 기준점 기준(+X 출구 쪽, +Y 위, +Z 발 쪽, m)")]
        private PodCameraShot _lidBurstShot = new PodCameraShot(new Vector3(1.9f, 0.55f, 1.5f), new Vector3(-0.2f, 0.45f, -0.2f), 50f);
        [SerializeField, Tooltip("일어나 앉을 때 컷. 머리 쪽(열린 덮개 앞)에서 등을 잡습니다.")]
        private PodCameraShot _sitUpShot = new PodCameraShot(new Vector3(0.35f, 1.6f, -0.85f), new Vector3(0.05f, 0.5f, 0.35f), 50f);
        [SerializeField, Tooltip("벽 위로 올라앉아 다리를 넘기는 전반까지의 컷. 출구 쪽 뒤에서 등을 잡습니다.")]
        private PodCameraShot _rimHoistShot = new PodCameraShot(new Vector3(1.5f, 1.35f, -1f), new Vector3(0.4f, 0.6f, 0.1f), 45f);
        [SerializeField, Tooltip("다리를 벽 밖으로 넘기는 후반부터 내려올 때까지의 컷. 캡슐 안쪽 위에서 등을 잡고, 끝나면 플레이 카메라로 넘어갑니다.")]
        private PodCameraShot _stepOutShot = new PodCameraShot(new Vector3(-0.6f, 1.35f, -0.45f), new Vector3(0.8f, 0.35f, 0.25f), 50f);

        [Header("Sound")]
        [SerializeField, Tooltip("적색 점등 동안 반복 재생할 경보음")]
        private AudioClip _alarmLoopSound;
        [SerializeField, Tooltip("가스 분출음. 가스가 나올 때와 덮개가 터질 때 재생합니다.")]
        private AudioClip _gasSound;
        [SerializeField, Tooltip("캡슐 오류(스파크·덜컹거림)음")]
        private AudioClip _malfunctionSound;
        [SerializeField, Tooltip("덮개가 터지며 열리는 소리")]
        private AudioClip _lidBurstSound;
        [SerializeField, Tooltip("바닥에 착지하는 소리")]
        private AudioClip _landSound;

        [Header("Intro Video")]
        [SerializeField, Tooltip("게임 시작 시 전체 화면으로 재생할 시나리오 영상(캡슐 안에서 눈을 뜨는 장면). 끝나면 경비병을 바라보는 1인칭 화면으로 이어집니다. 비우면 기존처럼 페이드 인으로 시작합니다.")]
        private VideoClip _introVideo;
        [SerializeField, Min(0.01f), Tooltip("영상이 검은 화면으로 끝난 뒤 캡슐 1인칭 화면이 밝아지는 시간(초)")]
        private float _videoToGameFadeSeconds = 0.6f;
        [SerializeField, Tooltip("영상이 끝난 검은 화면에 차례로 띄울 시스템 문구. 영상(과거 기억)이 끊기고 현재(폐기 절차)로 넘어왔음을 알립니다.")]
        private string[] _videoEndCaptions = { "[기억 데이터 손상]", "[실험체 폐기 절차 개시]" };
        [SerializeField, Min(0.1f), Tooltip("시스템 문구 한 줄을 보여 주는 시간(초)")]
        private float _captionSeconds = 1.2f;
        [SerializeField, Min(0f), Tooltip("1인칭 화면이 밝아질 때 영상의 글리치를 이어받는 깜빡임·흔들림 시간(초)")]
        private float _glitchCarrySeconds = 0.35f;
        [SerializeField, Tooltip("경비병이 버튼을 누를 때 띄울 폐기 안내 문구")]
        private string _disposalMessage = "[폐기 승인] 실험체 처분 가스 주입";

        [Header("Skip")]
        [SerializeField, Tooltip("시작 연출을 건너뛰는 키. 길게 누르고 있어야 합니다. Esc(메뉴)·숫자 1~3(전투 대상 선택)은 피하세요.")]
        private Key _skipKey = Key.Space;
        [SerializeField, Min(0.1f), Tooltip("스킵 키를 누르고 있어야 하는 시간(초)")]
        private float _skipHoldSeconds = 1f;
        [SerializeField, Tooltip("화면 오른쪽 아래에 표시할 스킵 안내 문구(앞에 키 이름이 붙습니다)")]
        private string _skipHintMessage = "길게 눌러 건너뛰기";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private NavMeshAgent _guardAgent;
        private Animator _guardAnimator;
        private MonsterAnimationDriver _guardDriver;
        private float _waitElapsed;
        private bool _isWaitingForAttack;
        private bool _hasRaisedCardKey;
        private bool _isFirstPerson;
        // Head: 캡슐에서 나오는 동안 머리 뼈가 향하는 쪽을 본다.
        private enum Gaze { Canopy, Guard, Lid, Head }
        private Gaze _gaze = Gaze.Canopy;
        private float _cameraShake;
        // 누운 자세에서 잡아 둔 눈 위치·얼굴·정수리 방향(머리 뼈 기준). 탈출하는 동안 1인칭 시점이 머리를 따라간다.
        private Vector3 _eyeInHead;
        private Vector3 _faceInHead;
        private Vector3 _topInHead;
        private Renderer[] _hiddenPlayerRenderers = System.Array.Empty<Renderer>();
        private Renderer[] _hiddenClippingRenderers = System.Array.Empty<Renderer>();
        private CK.SemesterProject.Tutorial.CameraController _playCamera;
        private CK.SemesterProject.Tutorial.PlayerCameraFade _playerFade;
        private Quaternion _lidClosedRotation;
        private Quaternion[] _lidExtraClosedRotations = System.Array.Empty<Quaternion>();
        private bool _isOpeningPlaying;
        private bool _hasGuardSequence;
        private float _skipHeldSeconds;
        private CinemachineBrain _cutBrain;
        private CinemachineBlendDefinition _savedBlend;
        private CinemachineBlenderSettings _savedCustomBlends;
        private GameObject _skipHintRoot;
        private RectTransform _skipHintFill;
        private const int SkipHintSortingOrder = 32000;
        private GameObject _introVideoRoot;
        private RenderTexture _introVideoTexture;
        // 영상 준비·재생 신호가 오지 않을 때 시작 연출이 멈추지 않게 하는 여유 시간(초).
        private const float IntroVideoTimeoutPadding = 5f;
        private const float GlitchShakeDegrees = 1.5f;
        private const float GlitchEndAlpha = 0.6f;
        private static readonly Color CaptionColor = new Color(0.55f, 0.85f, 1f);
        private CinemachineCamera _shotCamera;
        private PodCameraShot _currentShot;
        private float _shotElapsed;
        private AudioSource _sfxSource;
        private AudioSource _alarmSource;
        private Animator _playerAnimator;
        private PodEscapePose _escapePose;
        // 연출 카메라가 시선 쪽으로 천천히 다가가는 속도(m/초).
        private const float ShotDriftSpeed = 0.12f;
        private const int ShotPriority = 1000;
        // 플레이 카메라로 넘겨줄 때 연출 카메라를 지우지 않고 우선순위만 이 값으로 내린다.
        private const int ShotReleasedPriority = -1000;
        // 1인칭에서 빠져나가는 카메라가 머리에서 이만큼(m) 멀어지면 숨겼던 얼굴·머리카락을 다시 보인다.
        private const float HeadRevealDistance = 0.35f;
        // 캡슐 바닥에 앉았을 때 바닥에서 골반까지의 높이(m).
        private const float SeatedPelvisHeight = 0.13f;
        private const float AlarmFadeSeconds = 0.6f;
        private const float AlarmVolume = 0.6f;
        // 벽 위에 앉을 때 몸이 캡슐 안쪽으로 비스듬히 향하는 각도(도). 다리가 벽 위가 아니라 캡슐 안쪽에 놓인다.
        private const float RimSitInwardYaw = -45f;
        // 벽 위에 앉을 때 깔고 앉은 허벅지 두께만큼 골반을 더 올리는 높이(m). 허벅지가 벽 윗면을 파고들지 않는다.
        private const float RimSitThighThickness = 0.06f;
        // 다리를 들 때 상체를 뒤로 젖혀 균형을 잡는 각도(도).
        private const float SwingLeanBack = 20f;
        // 일어나 앉을 때 힘을 주며 더 숙이는 각도(도).
        private const float SitUpEffortCurl = 20f;
        // 앉은 뒤 출구 쪽으로 고개를 돌리는 각도(도).
        private const float LookAtExitYaw = 35f;
        // 일어나 앉기 시작할 때 팔꿈치로 바닥을 받치며 팔을 뒤로 빼는 각도와 팔꿈치를 굽히는 각도(도).
        private const float SitUpArmPush = 55f;
        private const float SitUpElbowProp = 70f;

        /// <summary>시작 연출(캡슐에서 나와 조작이 풀릴 때까지)이 재생 중인지.</summary>
        public bool IsOpeningPlaying => _isOpeningPlaying;

        /// <summary>시작 연출이 끝나 조작이 풀렸을 때. 끝까지 보았을 때와 스킵했을 때 모두 한 번 호출된다.</summary>
        public event System.Action OpeningFinished;

        private void Awake()
        {
            if (_progress == null || _desk == null || _deskView == null || _deskFocus == null)
            {
                Debug.LogError("TutorialStartSequence: 연출 참조가 누락되었습니다.", this);
                enabled = false;
                return;
            }
            _guardAgent = _guard != null ? _guard.GetComponent<NavMeshAgent>() : null;
            _guardAnimator = _guard != null ? _guard.GetComponentInChildren<Animator>() : null;
            _guardDriver = _guard != null ? _guard.GetComponentInChildren<MonsterAnimationDriver>() : null;
            foreach (ParticleSystem gas in _gasVents)
            {
                if (gas != null)
                {
                    gas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            if (_fadeOverlay != null)
            {
                _fadeOverlay.alpha = 1f;
                _fadeOverlay.gameObject.SetActive(true);
            }
            _lidClosedRotation = _podLidPivot != null ? _podLidPivot.localRotation : Quaternion.identity;
            _podLidExtraParts = _podLidExtraParts == null ? System.Array.Empty<Transform>() : System.Array.FindAll(_podLidExtraParts, part => part != null);
            _lidExtraClosedRotations = new Quaternion[_podLidExtraParts.Length];
            for (int i = 0; i < _podLidExtraParts.Length; i++)
            {
                _lidExtraClosedRotations[i] = _podLidExtraParts[i].localRotation;
            }
            _playerFade = _progress.Player != null ? _progress.Player.GetComponent<CK.SemesterProject.Tutorial.PlayerCameraFade>() : null;
            _playCamera = FindFirstObjectByType<CK.SemesterProject.Tutorial.CameraController>();
            PlacePlayerLying();
            // 첫 프레임부터 1인칭으로 시작하도록 Awake에서 켠다(시작 시 블렌드 없이 바로 컷).
            _gaze = Gaze.Canopy;
            EnterFirstPerson();
        }

        private void OnEnable()
        {
            if (_progress != null && _progress.Battle != null)
            {
                _progress.Battle.FieldBattleEnded += OnBattleEnded;
            }
        }

        private void Start()
        {
            _progress.LockControls(this);
            _progress.SetObjective("상황 지켜보기");
            _hasGuardSequence = _guard != null && _guardButtonPoint != null;
            if (_hasGuardSequence)
            {
                _guard.enabled = false;
            }
            _isOpeningPlaying = true;
            CreateSkipHint();
            StartCoroutine(PlayOpening());
        }

        private IEnumerator PlayOpening()
        {
            bool hasGuard = _hasGuardSequence;
            yield return null;
            // 메인 씬 로딩 화면이 이펙트 워밍업을 가리는 동안에는 영상을 시작하지 않는다.
            while (CK.SemesterProject.UI.StartSceneFlow.IsLoadingOverNextScene)
            {
                yield return null;
            }
            // 1단계: 플레이 시작 - 캡슐 안에서 눈을 뜬다.
            if (_introVideo != null)
            {
                // 시나리오 영상(과거 기억) → 기억 손상·폐기 절차 문구 → 글리치를 이어받으며 현재의 캡슐 1인칭으로 밝아진다.
                // 영상 동안 시선을 미리 경비병에게 돌려 둔다.
                _gaze = Gaze.Guard;
                yield return PlayIntroVideo();
                yield return GlitchOverlay(_glitchCarrySeconds);
                yield return FadeOverlay(GlitchEndAlpha, 0f, _videoToGameFadeSeconds);
            }
            else
            {
                // 페이드 인, 천장을 보다가 경비병 쪽으로 시선.
                yield return FadeOverlay(1f, 0f, _fadeInSeconds);
                yield return new WaitForSeconds(_openingHoldSeconds);
            }
            // 2단계: 1인칭(캡슐 안), 조작 잠금. 시선은 경비병에게 고정.
            _gaze = Gaze.Guard;
            if (hasGuard)
            {
                yield return WalkGuardToButton();
                // 영상 속 연구원과 달리, 지금 이 경비병은 나를 폐기하는 쪽임을 보여 준다.
                _progress.ShowMessage(_disposalMessage, _buttonPressSeconds + _alarmToGasSeconds + _gasSeconds);
                yield return new WaitForSeconds(_buttonPressSeconds);
            }
            SetAlarm(true);
            StartAlarmSound();
            yield return new WaitForSeconds(_alarmToGasSeconds);
            SetGas(true);
            PlaySound(_gasSound);
            yield return new WaitForSeconds(_gasSeconds);
            // 캡슐 오류: 램프 깜빡임, 스파크, 덮개·화면 흔들림.
            _progress.ShowMessage(_errorMessage, _errorSeconds + 1f);
            _gaze = Gaze.Lid;
            PlaySound(_malfunctionSound);
            yield return PodMalfunction();
            // 3단계: 덮개가 터지며 가스가 한꺼번에 빠져나온다. 1인칭 탈출이 아니면 이 순간 캡슐 바깥 카메라로 컷한다.
            if (!_isEscapeFirstPerson || !_isFirstPerson)
            {
                ExitFirstPerson();
                ShowShot(_lidBurstShot);
            }
            PlaySound(_lidBurstSound);
            PlaySound(_gasSound);
            foreach (ParticleSystem gas in _gasVents)
            {
                if (gas != null)
                {
                    gas.Emit(120);
                }
            }
            yield return OpenLid();
            yield return new WaitForSeconds(_openToThirdPersonSeconds);
            // 분출을 멈춰, 일어나는 동안 가스가 걷히며 캐릭터가 드러나게 한다.
            SetGas(false);
            yield return ClimbOutOfPod();
            yield return ReturnToPlayCamera();
            FinishOpening();
        }

        private void LateUpdate()
        {
            if (_shotCamera != null)
            {
                UpdateShotCamera();
            }
            if (!_isFirstPerson || _firstPersonCamera == null)
            {
                return;
            }
            Transform cameraTransform = _firstPersonCamera.transform;
            cameraTransform.position = GetEyePosition();
            float blend = 1f - Mathf.Exp(-_lookFollowSharpness * Time.deltaTime);
            cameraTransform.rotation = Quaternion.Slerp(cameraTransform.rotation, GetGazeRotation(), blend);
            if (_cameraShake > 0f)
            {
                cameraTransform.rotation *= Quaternion.Euler(Random.insideUnitSphere * _cameraShake);
            }
        }

        /// <summary>
        /// 누운 몸 기준 시선. 얼굴은 위(천장), 화면 위쪽은 머리 방향으로 고정하고,
        /// 목이 돌아갈 수 있는 범위(_maxNeckAngle) 안에서만 대상 쪽으로 고개를 돌린다.
        /// </summary>
        private Quaternion GetGazeRotation()
        {
            if (_gaze == Gaze.Head)
            {
                return GetHeadFollowRotation();
            }
            Vector3 head = _podLyingAnchor != null ? -_podLyingAnchor.forward : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, head);
            // 베개를 벤 만큼 얼굴이 발 쪽으로 들려 있다.
            Vector3 face = Quaternion.AngleAxis(-_headLiftAngle, side) * Vector3.up;
            Vector3 eye = GetEyePosition();
            Vector3 desired;
            switch (_gaze)
            {
                case Gaze.Canopy:
                    // 눈을 막 떴을 때: 덮개 너머 천장을 보고, 살짝 발 쪽을 향한다.
                    desired = face;
                    break;
                case Gaze.Lid:
                    // 오류 때: 덜컹거리는 덮개 쪽(경첩 반대편 위)을 올려다본다.
                    Vector3 toHinge = _podLidPivot != null ? Vector3.ProjectOnPlane(_podLidPivot.position - eye, Vector3.up).normalized : Vector3.zero;
                    desired = (face * 3f + Vector3.up * 1.5f + toHinge * 0.7f).normalized;
                    break;
                default:
                    Vector3 target = _guardLookTarget != null ? _guardLookTarget.position
                        : _guard != null ? _guard.transform.position + Vector3.up * 1.5f : _deskFocus.position;
                    desired = (target + Vector3.up * 0.3f - eye).normalized;
                    break;
            }
            // 머리 뒤쪽(정수리 너머)으로는 보지 않는다.
            if (Vector3.Dot(desired, head) > 0.25f)
            {
                desired = (desired - head * (Vector3.Dot(desired, head) - 0.25f)).normalized;
            }
            float angle = Vector3.Angle(face, desired);
            if (angle > _maxNeckAngle)
            {
                desired = Vector3.Slerp(face, desired, _maxNeckAngle / angle).normalized;
            }
            // 천장을 볼 때는 화면 위쪽이 머리 방향, 고개를 들어 앞을 볼수록 수평선이 바로 선다.
            float level = Mathf.Clamp01(Vector3.Angle(Vector3.up, desired) / 70f);
            Vector3 upHint = Vector3.Slerp(Quaternion.AngleAxis(-_headLiftAngle, side) * head, Vector3.up, level * level);
            return Quaternion.LookRotation(desired, upHint);
        }

        // 캡슐에서 나오는 동안의 시선. 머리 뼈의 얼굴 방향을 보고, 누워서는 화면 위쪽이 정수리 쪽, 앞을 볼수록 수평선이 바로 선다.
        private Quaternion GetHeadFollowRotation()
        {
            Vector3 face = _firstPersonHeadBone.TransformDirection(_faceInHead);
            Vector3 top = _firstPersonHeadBone.TransformDirection(_topInHead);
            float level = Mathf.Clamp01(Vector3.Angle(Vector3.up, face) / 70f);
            return Quaternion.LookRotation(face, Vector3.Slerp(top, Vector3.up, level * level));
        }

        private Vector3 GetEyePosition()
        {
            if (_firstPersonHeadBone != null)
            {
                if (_gaze == Gaze.Head)
                {
                    return _firstPersonHeadBone.TransformPoint(_eyeInHead);
                }
                Vector3 head = _podLyingAnchor != null ? -_podLyingAnchor.forward : Vector3.forward;
                // 누운 상태: 얼굴은 위, 정수리는 머리 방향.
                Vector3 side = Vector3.Cross(Vector3.up, head);
                Quaternion recline = Quaternion.AngleAxis(-_lyingReclineAngle, side);
                return _firstPersonHeadBone.position + recline * (Vector3.up * _eyeOffsetFromHeadBone.x + head * _eyeOffsetFromHeadBone.y);
            }
            return _firstPersonEye != null ? _firstPersonEye.position : _firstPersonCamera.transform.position;
        }

        private void EnterFirstPerson()
        {
            if (_firstPersonCamera == null)
            {
                return;
            }
            _isFirstPerson = true;
            Transform cameraTransform = _firstPersonCamera.transform;
            cameraTransform.position = GetEyePosition();
            cameraTransform.rotation = GetGazeRotation();
            _firstPersonCamera.gameObject.SetActive(true);
            // 1인칭에서 내려다보는 몸이 카메라 근접 반투명 처리로 비쳐 보이지 않게 한다.
            if (_playerFade != null)
            {
                _playerFade.SetSuppressed(true);
            }
            // 1인칭 동안 얼굴·머리카락처럼 카메라를 가리는 부분만 숨긴다(몸은 보이게 둔다).
            Transform player = _progress.Player;
            if (_firstPersonHiddenRenderers != null && _firstPersonHiddenRenderers.Length > 0)
            {
                _hiddenPlayerRenderers = System.Array.FindAll(_firstPersonHiddenRenderers, r => r != null && r.enabled);
            }
            else
            {
                _hiddenPlayerRenderers = player != null
                    ? System.Array.FindAll(player.GetComponentsInChildren<Renderer>(), r => r.enabled)
                    : System.Array.Empty<Renderer>();
            }
            foreach (Renderer r in _hiddenPlayerRenderers)
            {
                r.enabled = false;
            }
        }

        // 1인칭 카메라를 끄고 숨겼던 얼굴·머리를 다시 보인다. 연출 컷이 끝날 때(ReturnToPlayCamera)까지 블렌드는 컷으로 둔다.
        private void ExitFirstPerson()
        {
            BeginCameraCut();
            // 앉아 있는 동안 손에 든 무기가 캡슐 벽 밖으로 삐져나오지 않게 뛰어내릴 때까지 숨긴다.
            _hiddenClippingRenderers = _podClippingRenderers != null
                ? System.Array.FindAll(_podClippingRenderers, r => r != null && r.enabled)
                : System.Array.Empty<Renderer>();
            SetRenderersEnabled(_hiddenClippingRenderers, false);
            // 근접 반투명 처리는 플레이 카메라용이다. 연출 컷은 몸에 가까이 붙어 찍으므로 플레이 카메라로 돌아갈 때까지 계속 끈다.
        }

        // 캡슐 바깥 연출 컷. 같은 카메라를 옮겨 쓰므로 컷 사이는 블렌드 없이 바로 바뀐다.
        private void ShowShot(PodCameraShot shot)
        {
            if (_podLyingAnchor == null)
            {
                return;
            }
            if (_shotCamera == null)
            {
                var cameraObject = new GameObject("Intro_PodEscapeShot");
                cameraObject.transform.SetParent(transform, false);
                _shotCamera = cameraObject.AddComponent<CinemachineCamera>();
                _shotCamera.Priority = ShotPriority;
            }
            _currentShot = shot;
            _shotElapsed = 0f;
            _shotCamera.Lens.FieldOfView = shot.FieldOfView;
            UpdateShotCamera();
        }

        private void UpdateShotCamera()
        {
            _shotElapsed += Time.deltaTime;
            Vector3 position = ToPodSpace(_currentShot.Position);
            Vector3 target = ToPodSpace(_currentShot.LookAt);
            Vector3 toTarget = target - position;
            // 시선 쪽으로 천천히 다가가되 대상과 겹치지 않게 거리의 절반까지만.
            float drift = Mathf.Min(_shotElapsed * ShotDriftSpeed, toTarget.magnitude * 0.5f);
            position += toTarget.normalized * drift;
            Quaternion rotation = Quaternion.LookRotation(target - position);
            if (_cameraShake > 0f)
            {
                rotation *= Quaternion.Euler(Random.insideUnitSphere * _cameraShake * 0.5f);
            }
            _shotCamera.transform.SetPositionAndRotation(position, rotation);
        }

        // 누운 기준점 기준 좌표(+X 출구 쪽, +Y 위, +Z 발 쪽)를 월드 좌표로. 캡슐 크기와 관계없이 m 단위로 쓴다.
        private Vector3 ToPodSpace(Vector3 local)
        {
            return _podLyingAnchor.position + _podLyingAnchor.rotation * local;
        }

        private IEnumerator ReturnToPlayCamera()
        {
            OverrideBlend(new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, _returnBlendSeconds));
            // 연출 카메라를 바로 지우거나 끄면 블렌드 출발점이 사라져 한 프레임 만에 플레이 카메라로 튄다. 블렌드가 끝날 때까지 살려 두고 우선순위만 내린다.
            if (_shotCamera != null)
            {
                _shotCamera.Priority = ShotReleasedPriority;
            }
            bool wasFirstPerson = _isFirstPerson;
            if (wasFirstPerson)
            {
                // 1인칭 카메라는 마지막 눈 위치에 세워 두고, 블렌드로 머리 뒤 플레이 카메라까지 빠져나간다.
                _isFirstPerson = false;
                _firstPersonCamera.Priority = ShotReleasedPriority;
            }
            Transform view = Camera.main != null ? Camera.main.transform : null;
            for (float elapsed = 0f; elapsed < _returnBlendSeconds; elapsed += Time.deltaTime)
            {
                // 빠져나가는 카메라가 머리를 지나가므로, 머리에서 충분히 멀어진 뒤에 얼굴·머리카락을 다시 보인다.
                bool isClearOfHead = view == null || _firstPersonHeadBone == null
                    || (view.position - _firstPersonHeadBone.position).sqrMagnitude > HeadRevealDistance * HeadRevealDistance;
                if (isClearOfHead)
                {
                    ShowHiddenPlayerRenderers();
                }
                yield return null;
            }
            ShowHiddenPlayerRenderers();
            if (_playerFade != null)
            {
                _playerFade.SetSuppressed(false);
            }
            DestroyShotCamera();
            if (wasFirstPerson)
            {
                _firstPersonCamera.gameObject.SetActive(false);
            }
            RestoreBlend();
        }

        private void DestroyShotCamera()
        {
            if (_shotCamera != null)
            {
                Destroy(_shotCamera.gameObject);
                _shotCamera = null;
            }
        }

        // 블렌드를 컷으로 바꾸고 1인칭 카메라를 끈다.
        private void BeginCameraCut()
        {
            _isFirstPerson = false;
            OverrideBlend(new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f));
            if (_firstPersonCamera != null)
            {
                _firstPersonCamera.gameObject.SetActive(false);
            }
            ShowHiddenPlayerRenderers();
        }

        // 원래 블렌드 설정은 처음 바꿀 때 필드에 보관해, 스킵으로 중간에 끊겨도 복원할 수 있게 한다.
        private void OverrideBlend(CinemachineBlendDefinition blend)
        {
            if (_cutBrain == null)
            {
                _cutBrain = Camera.main != null ? Camera.main.GetComponent<CinemachineBrain>() : null;
                if (_cutBrain == null)
                {
                    return;
                }
                _savedBlend = _cutBrain.DefaultBlend;
                _savedCustomBlends = _cutBrain.CustomBlends;
                _cutBrain.CustomBlends = null;
            }
            _cutBrain.DefaultBlend = blend;
        }

        private void ShowHiddenPlayerRenderers()
        {
            foreach (Renderer r in _hiddenPlayerRenderers)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }
            _hiddenPlayerRenderers = System.Array.Empty<Renderer>();
        }

        private IEnumerator RestoreBlendNextFrame()
        {
            yield return null;
            RestoreBlend();
        }

        private void RestoreBlend()
        {
            if (_cutBrain != null)
            {
                _cutBrain.DefaultBlend = _savedBlend;
                _cutBrain.CustomBlends = _savedCustomBlends;
                _cutBrain = null;
            }
        }

        private void Update()
        {
            if (_isOpeningPlaying)
            {
                // 로딩 화면이 덮고 있는 동안에는 스킵을 받지 않는다.
                if (!CK.SemesterProject.UI.StartSceneFlow.IsLoadingOverNextScene)
                {
                    UpdateSkipInput();
                }
                return;
            }
            if (!_isWaitingForAttack || _guard == null)
            {
                return;
            }
            if (_progress.IsInBattle || !_guard.gameObject.activeInHierarchy)
            {
                // I02 전투가 발생하면 대기 시간은 더 이상 증가하지 않는다.
                _isWaitingForAttack = false;
                return;
            }
            _waitElapsed += Time.deltaTime;
            if (_waitElapsed >= _guardWaitSeconds)
            {
                _isWaitingForAttack = false;
                StartCoroutine(ApproachPlayer());
            }
        }

        private void OnDisable()
        {
            if (_progress != null && _progress.Battle != null)
            {
                _progress.Battle.FieldBattleEnded -= OnBattleEnded;
            }
            DestroyIntroVideo();
        }

        private IEnumerator WalkGuardToButton()
        {
            Vector3 destination = _guardButtonPoint.position;
            if (_guardDriver != null) _guardDriver.IsCutsceneControlled = true;
            if (_guardAnimator != null)
            {
                _guardAnimator.SetBool("InBattle", false);
                _guardAnimator.SetFloat("Speed", 1.8f);
            }
            bool canWalk = _guardAgent != null && _guardAgent.isOnNavMesh;
            if (canWalk)
            {
                float distance = Vector3.Distance(_guard.transform.position, destination);
                _guardAgent.isStopped = false;
                _guardAgent.speed = Mathf.Max(0.5f, distance / Mathf.Max(0.1f, _guardWalkSeconds));
                _guardAgent.SetDestination(destination);
            }
            Vector3 start = _guard.transform.position;
            for (float elapsed = 0f; elapsed < _guardWalkSeconds; elapsed += Time.deltaTime)
            {
                if (!canWalk)
                {
                    _guard.transform.position = Vector3.Lerp(start, destination, elapsed / _guardWalkSeconds);
                }
                yield return null;
            }
            if (canWalk)
            {
                _guardAgent.ResetPath();
                _guardAgent.Warp(destination);
            }
            else
            {
                _guard.transform.position = destination;
            }
            _guard.transform.rotation = Quaternion.Euler(0f, _guardButtonPoint.eulerAngles.y, 0f);
            if (_guardAnimator != null)
            {
                _guardAnimator.SetFloat("Speed", 0f);
            }
            if (_guardDriver != null) _guardDriver.IsCutsceneControlled = false;
        }

        // 시나리오 영상을 스킵 안내 바로 아래(검은 화면·HUD 위)에 전체 화면으로 재생하고, 끝나면 지운다. 씬을 수정하지 않도록 실행 중에 만든다.
        private IEnumerator PlayIntroVideo()
        {
            _introVideoRoot = new GameObject("IntroVideo", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(Image), typeof(VideoPlayer), typeof(AudioSource));
            _introVideoRoot.transform.SetParent(transform, false);
            var canvas = _introVideoRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SkipHintSortingOrder - 1;
            var scaler = _introVideoRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            // 화면 비율이 영상과 달라도 남는 부분은 검게 둔다.
            _introVideoRoot.GetComponent<Image>().color = Color.black;

            _introVideoTexture = new RenderTexture((int)_introVideo.width, (int)_introVideo.height, 0);
            var screen = new GameObject("Screen", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            screen.transform.SetParent(_introVideoRoot.transform, false);
            screen.GetComponent<RawImage>().texture = _introVideoTexture;
            screen.GetComponent<RawImage>().raycastTarget = false;
            var fitter = screen.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = (float)_introVideo.width / _introVideo.height;

            var player = _introVideoRoot.GetComponent<VideoPlayer>();
            var audioSource = _introVideoRoot.GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            player.playOnAwake = false;
            player.isLooping = false;
            player.clip = _introVideo;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = _introVideoTexture;
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.SetTargetAudioSource(0, audioSource);
            bool isDone = false;
            player.loopPointReached += _ => isDone = true;
            player.errorReceived += (_, message) =>
            {
                Debug.LogError($"TutorialStartSequence: 시나리오 영상 '{_introVideo.name}' 재생 실패 - {message}", this);
                isDone = true;
            };
            player.Prepare();
            float deadline = Time.unscaledTime + (float)_introVideo.length + IntroVideoTimeoutPadding;
            while (!player.isPrepared && !isDone && Time.unscaledTime < deadline)
            {
                yield return null;
            }
            player.Play();
            while (!isDone && Time.unscaledTime < deadline)
            {
                yield return null;
            }
            screen.SetActive(false);
            yield return ShowVideoEndCaptions();
            DestroyIntroVideo();
        }

        // 영상이 끝난 검은 화면 위에 시스템 문구를 한 줄씩 띄운다.
        private IEnumerator ShowVideoEndCaptions()
        {
            if (_videoEndCaptions == null || _videoEndCaptions.Length == 0)
            {
                yield break;
            }
            var label = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = (RectTransform)label.transform;
            rect.SetParent(_introVideoRoot.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var text = label.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = _progress.HudFont;
            if (font != null)
            {
                text.font = font;
            }
            text.fontSize = 36f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = CaptionColor;
            text.raycastTarget = false;
            foreach (string caption in _videoEndCaptions)
            {
                text.text = caption;
                yield return new WaitForSeconds(_captionSeconds);
            }
        }

        // 검은 화면을 불규칙하게 깜빡이고 1인칭 시점을 흔들어 영상 끝의 글리치를 게임 화면으로 이어받는다.
        private IEnumerator GlitchOverlay(float seconds)
        {
            if (_fadeOverlay == null || seconds <= 0f)
            {
                yield break;
            }
            _fadeOverlay.gameObject.SetActive(true);
            for (float elapsed = 0f; elapsed < seconds; elapsed += Time.deltaTime)
            {
                _fadeOverlay.alpha = Random.Range(GlitchEndAlpha * 0.5f, 1f);
                _cameraShake = GlitchShakeDegrees;
                yield return null;
            }
            _cameraShake = 0f;
        }

        private void DestroyIntroVideo()
        {
            if (_introVideoRoot != null)
            {
                Destroy(_introVideoRoot);
                _introVideoRoot = null;
            }
            if (_introVideoTexture != null)
            {
                _introVideoTexture.Release();
                Destroy(_introVideoTexture);
                _introVideoTexture = null;
            }
        }

        private IEnumerator FadeOverlay(float from, float to, float seconds)
        {
            if (_fadeOverlay == null)
            {
                yield break;
            }
            _fadeOverlay.gameObject.SetActive(true);
            for (float elapsed = 0f; elapsed < seconds; elapsed += Time.deltaTime)
            {
                _fadeOverlay.alpha = Mathf.Lerp(from, to, elapsed / seconds);
                yield return null;
            }
            _fadeOverlay.alpha = to;
            _fadeOverlay.gameObject.SetActive(to > 0.001f);
        }

        private void SetGas(bool isOn)
        {
            foreach (ParticleSystem gas in _gasVents)
            {
                if (gas == null)
                {
                    continue;
                }
                if (isOn)
                {
                    var main = gas.main;
                    main.loop = true;
                    gas.Play(true);
                }
                else
                {
                    gas.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        private IEnumerator PodMalfunction()
        {
            float nextFlicker = 0f;
            float nextJolt = 0.25f;
            bool alarmOn = true;
            for (float elapsed = 0f; elapsed < _errorSeconds; elapsed += Time.deltaTime)
            {
                if (elapsed >= nextFlicker)
                {
                    alarmOn = !alarmOn;
                    SetAlarm(alarmOn);
                    nextFlicker = elapsed + Random.Range(0.04f, 0.16f);
                }
                if (elapsed >= nextJolt)
                {
                    if (_errorSparks != null)
                    {
                        _errorSparks.Emit(Random.Range(12, 24));
                    }
                    nextJolt = elapsed + Random.Range(0.3f, 0.5f);
                    _cameraShake = 2.5f;
                }
                _cameraShake = Mathf.MoveTowards(_cameraShake, 0.4f, Time.deltaTime * 8f);
                if (_podLidPivot != null)
                {
                    // 잠금이 풀리려는 듯 덮개가 덜컹거린다.
                    SetLidAngle(Mathf.Sign(_podLidOpenAngle) * Mathf.Abs(Mathf.Sin(elapsed * 40f)) * _cameraShake * 1.2f);
                }
                yield return null;
            }
            SetAlarm(true);
            if (_podLidPivot != null)
            {
                SetLidAngle(0f);
            }
        }

        private IEnumerator OpenLid()
        {
            if (_errorSparks != null)
            {
                _errorSparks.Emit(40);
            }
            _cameraShake = 3f;
            if (_podLidPivot == null)
            {
                yield break;
            }
            for (float elapsed = 0f; elapsed < _lidOpenSeconds; elapsed += Time.deltaTime)
            {
                float t = elapsed / _lidOpenSeconds;
                // 튕겨 열린 뒤 살짝 되돌아오는 느낌(오버슈트).
                float eased = 1f + 1.6f * Mathf.Pow(t - 1f, 3f) + 0.6f * Mathf.Pow(t - 1f, 2f);
                SetLidAngle(_podLidOpenAngle * eased);
                _cameraShake = Mathf.MoveTowards(_cameraShake, 0f, Time.deltaTime * 6f);
                yield return null;
            }
            SetLidAngle(_podLidOpenAngle);
            _cameraShake = 0f;
        }

        /// <summary>덮개(와 함께 열리는 추가 부품)를 닫힌 자세에서 angle도만큼 회전축 둘레로 돌린다.</summary>
        private void SetLidAngle(float angle)
        {
            Vector3 axis = _podLidOpenAxis.sqrMagnitude > 0.0001f ? _podLidOpenAxis.normalized : Vector3.forward;
            Quaternion delta = Quaternion.AngleAxis(angle, axis);
            if (_podLidPivot != null)
            {
                _podLidPivot.localRotation = _lidClosedRotation * delta;
            }
            for (int i = 0; i < _podLidExtraParts.Length; i++)
            {
                _podLidExtraParts[i].localRotation = _lidExtraClosedRotations[i] * delta;
            }
        }

        private void PlacePlayerLying()
        {
            Transform player = _progress.Player;
            if (player == null || _podLyingAnchor == null)
            {
                return;
            }
            _playerAnimator = player.GetComponentInChildren<Animator>();
            if (_playerAnimator == null)
            {
                return;
            }
            _escapePose = new PodEscapePose(_playerAnimator.transform);
            var controller = player.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
            }
            // 플레이어 -Z가 머리 쪽이 되도록 앵커 방향을 그대로 쓴다.
            player.SetPositionAndRotation(_podLyingAnchor.position, _podLyingAnchor.rotation);
            _escapePose.Apply(LyingPose, player);
        }

        // 등을 대고 누운 자세. 상체를 _lyingReclineAngle만큼 들고, 곧게 편 다리가 캡슐 바닥을 뚫지 않게 골반을 올린다.
        private PodEscapePose.Pose LyingPose
        {
            get
            {
                float tilt = 90f - _lyingReclineAngle;
                float lift = Mathf.Lerp(0.18f, PodEscapePose.StandingPelvisHeight, _lyingReclineAngle / 90f);
                float legClearance = PodEscapePose.StandingPelvisHeight * Mathf.Cos(tilt * Mathf.Deg2Rad) + 0.02f;
                return new PodEscapePose.Pose { Tilt = tilt, PelvisHeight = Mathf.Max(lift, legClearance) };
            }
        }

        // 일어나 앉기 → 벽 위에 걸터앉기 → 다리를 들어 벽 밖으로 넘기기 → 미끄러져 내려와 착지 → 일어서기.
        // 1인칭 탈출이면 시점이 머리를 따라간다. 아니면 세 컷 모두 등 뒤에서 잡아, 다리를 든 자세의 정면(치마 앞)이 화면에 나오지 않게 한다.
        // 컷은 몸이 도는 방향에 맞춰 벽 위로 올라갈 때와 다리를 넘기며 절반쯤 돌았을 때 바뀐다.
        private IEnumerator ClimbOutOfPod()
        {
            Transform player = _progress.Player;
            if (player == null || _escapePose == null || _podExitPoint == null)
            {
                PlacePlayerAtExit();
                yield break;
            }
            // 굽힘이 매 프레임 같은 기준 자세에 더해지도록 Animator를 멈추고 지금 자세를 기준으로 쓴다.
            _playerAnimator.enabled = false;
            _escapePose.CaptureBones();
            if (_isFirstPerson && _firstPersonHeadBone != null)
            {
                // 누운 자세의 눈 위치·얼굴·정수리 방향을 머리 뼈 기준으로 잡아 두면, 이후 자세가 바뀌어도 머리를 그대로 따라간다.
                Transform visual = _playerAnimator.transform;
                _eyeInHead = _firstPersonHeadBone.InverseTransformPoint(GetEyePosition());
                _faceInHead = _firstPersonHeadBone.InverseTransformDirection(visual.forward);
                _topInHead = _firstPersonHeadBone.InverseTransformDirection(visual.up);
                _gaze = Gaze.Head;
            }

            // 누운 자세부터 착지해 일어설 때까지 키 자세를 이어 붙인 한 흐름으로 움직여, 동작 사이에서 멈칫하지 않는다.
            PodEscapePose.Pose lying = LyingPose;
            // 팔은 엉덩이 옆 바닥을 짚는다.
            var seated = new PodEscapePose.Pose { PelvisHeight = SeatedPelvisHeight, HipFlex = 85f, KneeFlex = 25f, SpineCurl = 10f, HeadYaw = LookAtExitYaw,
                ArmSwing = 10f, ArmSpread = 8f, ElbowBend = 15f };
            // 일어나는 도중 자세: 누운 자세와 앉은 자세 사이에서 힘을 주며 더 숙이고, 고개는 끝으로 갈수록 출구 쪽으로 돈다.
            // 팔은 팔꿈치로 바닥을 받쳤다가(elbowProp) 손바닥으로 밀며 편다.
            PodEscapePose.Pose SitUpPose(float progress, float effort, float headYaw, float elbowProp)
            {
                PodEscapePose.Pose pose = PodEscapePose.Pose.Lerp(lying, seated, progress);
                pose.SpineCurl += SitUpEffortCurl * effort;
                pose.HeadYaw = headYaw;
                pose.ArmSwing += SitUpArmPush * elbowProp;
                pose.ElbowBend += SitUpElbowProp * elbowProp;
                return pose;
            }
            float rimSeatHeight = _podRimHeight + SeatedPelvisHeight + RimSitThighThickness;
            Vector3 seatPosition = player.position;
            Quaternion seatRotation = player.rotation;
            Vector3 toExit = Vector3.ProjectOnPlane(_podExitPoint.position - seatPosition, Vector3.up).normalized;
            Vector3 edgePosition = seatPosition + toExit * _podRimDistance;
            Vector3 exitPosition = _podExitPoint.position;
            Quaternion exitRotation = _podExitPoint.rotation;
            // 벽에 앉은 방향에서 출구 방향까지 짧은 쪽으로 돈다.
            float rawExitYaw = Vector3.SignedAngle(seatRotation * Vector3.forward, exitRotation * Vector3.forward, Vector3.up);
            float exitYaw = RimSitInwardYaw + Mathf.DeltaAngle(RimSitInwardYaw, rawExitYaw);
            float seatPelvisY = seatPosition.y + SeatedPelvisHeight;
            float rimPelvisY = edgePosition.y + rimSeatHeight;
            // 내려오는 도중 루트는 벽 높이를 유지한 채 출구 쪽으로 나간다(골반 높이는 따로 정한다).
            Vector3 slidePosition = Vector3.Lerp(edgePosition, new Vector3(exitPosition.x, edgePosition.y, exitPosition.z), 0.45f);

            // 종아리는 수직으로 늘어뜨려 벽 안쪽 면에 닿지 않게 한다.
            // 팔은 엉덩이 옆 벽 윗면을 짚어 몸을 받친다.
            var rimInside = new PodEscapePose.Pose { HipFlex = 80f, KneeFlex = 40f, SpineCurl = 15f, HeadYaw = LookAtExitYaw,
                ArmSwing = 18f, ArmSpread = 10f, ElbowBend = 10f };
            // 상체를 살짝 젖혀 균형을 잡고, 무릎을 조금 굽힌 두 다리를 벽 윗면을 넘을 만큼만 든 자세. 다리가 벽 위를 지나는 순간에만 쓴다.
            // 리그 기본 자세상 오른발이 왼발보다 낮아 오른 허벅지를 더 들어 두 발 높이를 맞춘다.
            // 무릎을 바짝 접으면 발끝이 아래로 처져 벽 위를 긁으므로 다리를 접지 않는다.
            // 젖힌 상체는 뒤로 뻗은 두 팔로 벽 위를 짚어 받친다.
            var legsRaised = new PodEscapePose.Pose { Tilt = SwingLeanBack, HipFlex = 72f, KneeFlex = -8f, SpineCurl = 22f, HeadYaw = 10f, RightLegLift = 18f,
                ArmSwing = 28f, ArmSpread = 10f, ElbowBend = 5f };
            // 벽을 넘자마자 돌면서 무릎부터 굽혀 종아리를 떨어뜨리는 중간 자세들. 허벅지는 앉은 높이로 천천히 따라 내려온다.
            var legsDropping = new PodEscapePose.Pose { Tilt = 14f, HipFlex = 74f, KneeFlex = 14f, SpineCurl = 20f, HeadYaw = 15f, RightLegLift = 12f,
                ArmSwing = 24f, ArmSpread = 10f, ElbowBend = 8f };
            var legsHanging = new PodEscapePose.Pose { Tilt = 7f, HipFlex = 80f, KneeFlex = 30f, SpineCurl = 18f, HeadYaw = 8f, RightLegLift = 5f,
                ArmSwing = 20f, ArmSpread = 10f, ElbowBend = 10f };
            // 이 리그는 기본 자세부터 무릎이 굽어 있어, 40도만 더 굽혀도 종아리가 벽 바깥으로 수직으로 늘어진다.
            // 가장자리에서는 엉덩이 옆 벽 윗면을 짚고, 착지할 때는 균형을 잡으려 팔을 앞으로 든다.
            var onEdge = new PodEscapePose.Pose { HipFlex = 85f, KneeFlex = 40f, SpineCurl = 18f, ArmSwing = 12f, ArmSpread = 10f, ElbowBend = 15f };
            var landing = new PodEscapePose.Pose { HipFlex = 30f, KneeFlex = 45f, SpineCurl = 20f, ArmSwing = -20f, ArmSpread = 12f, ElbowBend = 35f };
            var crouch = new PodEscapePose.Pose { HipFlex = 50f, KneeFlex = 85f, SpineCurl = 28f, ArmSwing = -25f, ArmSpread = 14f, ElbowBend = 40f };
            float landingPelvisY = exitPosition.y + PodEscapePose.StandingPelvisHeight - PodEscapePose.LegDip(landing.HipFlex, landing.KneeFlex);
            float crouchPelvisY = exitPosition.y + PodEscapePose.StandingPelvisHeight - PodEscapePose.LegDip(crouch.HipFlex, crouch.KneeFlex);

            float hoistStart = _riseSeconds;
            float swingStart = hoistStart + _rimHoistSeconds;
            float dismountStart = swingStart + _swingSeconds;
            float touchTime = dismountStart + _stepOutSeconds;
            PodEscapePose.Pose sitUp1 = SitUpPose(0.18f, 0.7f, 0f, 1f);
            PodEscapePose.Pose sitUp2 = SitUpPose(0.62f, 1f, 5f, 0.4f);
            PodEscapePose.Pose sitUp3 = SitUpPose(0.93f, 0.3f, 25f, 0f);
            var keys = new[]
            {
                // 일어나 앉기: 고개와 어깨부터 들고, 힘을 주며 앞으로 숙인 채 올라와 허리를 펴고 출구 쪽을 본다.
                new EscapeKey(0f, seatPosition, 0f, seatPosition.y + lying.PelvisHeight, lying),
                new EscapeKey(0.3f * _riseSeconds, seatPosition, 0f, seatPosition.y + sitUp1.PelvisHeight, sitUp1),
                new EscapeKey(0.62f * _riseSeconds, seatPosition, 0f, seatPosition.y + sitUp2.PelvisHeight, sitUp2),
                new EscapeKey(0.85f * _riseSeconds, seatPosition, 0f, seatPosition.y + sitUp3.PelvisHeight, sitUp3),
                new EscapeKey(hoistStart, seatPosition, 0f, seatPelvisY, seated),
                // 벽 위에 걸터앉기: 벽을 보며 무릎을 당겨 몸을 숙여 힘을 모은 뒤, 발로 밀어 엉덩이를 벽보다 조금 높이 올렸다가
                // 뒤로 내려앉는다. 엉덩이는 벽 안쪽 모서리를 넘기 전에 이미 벽보다 높다.
                new EscapeKey(hoistStart + 0.15f * _rimHoistSeconds, seatPosition, -5f, seatPelvisY,
                    new PodEscapePose.Pose { HipFlex = 95f, KneeFlex = 55f, SpineCurl = 18f, HeadYaw = 30f, ArmSwing = 15f, ArmSpread = 10f, ElbowBend = 25f }),
                new EscapeKey(hoistStart + 0.35f * _rimHoistSeconds, Vector3.Lerp(seatPosition, edgePosition, 0.15f), -15f, seatPelvisY - 0.02f,
                    new PodEscapePose.Pose { HipFlex = 115f, KneeFlex = 105f, SpineCurl = 38f, HeadYaw = 15f, ArmSwing = 5f, ArmSpread = 12f, ElbowBend = 30f }),
                new EscapeKey(hoistStart + 0.55f * _rimHoistSeconds, Vector3.Lerp(seatPosition, edgePosition, 0.4f), -28f, seatPelvisY + 0.18f,
                    new PodEscapePose.Pose { HipFlex = 100f, KneeFlex = 85f, SpineCurl = 40f, HeadYaw = 15f, ArmSwing = 20f, ArmSpread = 12f, ElbowBend = 5f }),
                new EscapeKey(hoistStart + 0.75f * _rimHoistSeconds, Vector3.Lerp(seatPosition, edgePosition, 0.75f), -40f, rimPelvisY + 0.07f,
                    new PodEscapePose.Pose { HipFlex = 75f, KneeFlex = 55f, SpineCurl = 25f, HeadYaw = 25f, ArmSwing = 20f, ArmSpread = 10f, ElbowBend = 10f }),
                new EscapeKey(hoistStart + 0.9f * _rimHoistSeconds, Vector3.Lerp(seatPosition, edgePosition, 0.95f), -44f, rimPelvisY + 0.02f,
                    new PodEscapePose.Pose { HipFlex = 78f, KneeFlex = 45f, SpineCurl = 12f, HeadYaw = 30f, ArmSwing = 18f, ArmSpread = 10f, ElbowBend = 12f }),
                new EscapeKey(swingStart, edgePosition, RimSitInwardYaw, rimPelvisY, rimInside),
                // 다리 넘기기: 상체를 젖히며 다리를 들고, 엉덩이를 축으로 고르게 돈다. 다리는 벽 위를 지나는 동안만 들고,
                // 벽을 넘자마자 계속 돌면서 무릎을 굽혀 종아리를 떨어뜨려, 출구를 향할 때는 이미 벽 밖으로 늘어져 있다.
                new EscapeKey(swingStart + 0.12f * _swingSeconds, edgePosition, Mathf.Lerp(RimSitInwardYaw, exitYaw, 0.03f), rimPelvisY,
                    PodEscapePose.Pose.Lerp(rimInside, legsRaised, 0.4f)),
                new EscapeKey(swingStart + 0.3f * _swingSeconds, edgePosition, Mathf.Lerp(RimSitInwardYaw, exitYaw, 0.15f), rimPelvisY, legsRaised),
                new EscapeKey(swingStart + 0.44f * _swingSeconds, edgePosition, Mathf.Lerp(RimSitInwardYaw, exitYaw, 0.4f), rimPelvisY, legsRaised),
                new EscapeKey(swingStart + 0.56f * _swingSeconds, edgePosition, Mathf.Lerp(RimSitInwardYaw, exitYaw, 0.62f), rimPelvisY, legsDropping),
                new EscapeKey(swingStart + 0.68f * _swingSeconds, edgePosition, Mathf.Lerp(RimSitInwardYaw, exitYaw, 0.82f), rimPelvisY, legsHanging),
                new EscapeKey(swingStart + 0.82f * _swingSeconds, edgePosition, Mathf.Lerp(RimSitInwardYaw, exitYaw, 0.96f), rimPelvisY,
                    PodEscapePose.Pose.Lerp(legsHanging, onEdge, 0.6f)),
                new EscapeKey(dismountStart, edgePosition, exitYaw, rimPelvisY, onEdge),
                // 내려오기: 가장자리를 짚고 상체를 숙이며 엉덩이를 앞으로 밀고, 엉덩이가 벽을 떠나면 다리를 아래로 뻗으며
                // 미끄러지듯 내려와 발부터 닿는다. 위로 뛰지 않는다.
                new EscapeKey(dismountStart + 0.15f * _stepOutSeconds, edgePosition, exitYaw, rimPelvisY,
                    new PodEscapePose.Pose { HipFlex = 82f, KneeFlex = 38f, SpineCurl = 25f, ArmSwing = 15f, ArmSpread = 10f, ElbowBend = 15f }),
                new EscapeKey(dismountStart + 0.35f * _stepOutSeconds, Vector3.Lerp(edgePosition, slidePosition, 0.2f), exitYaw, rimPelvisY + 0.01f,
                    new PodEscapePose.Pose { HipFlex = 70f, KneeFlex = 30f, SpineCurl = 30f, ArmSwing = 25f, ArmSpread = 10f, ElbowBend = 8f }),
                new EscapeKey(dismountStart + 0.52f * _stepOutSeconds, Vector3.Lerp(edgePosition, slidePosition, 0.55f), exitYaw, rimPelvisY - 0.02f,
                    new PodEscapePose.Pose { HipFlex = 55f, KneeFlex = 22f, SpineCurl = 28f, ArmSwing = 32f, ArmSpread = 10f, ElbowBend = 5f }),
                new EscapeKey(dismountStart + 0.7f * _stepOutSeconds, slidePosition, exitYaw, rimPelvisY - 0.08f,
                    new PodEscapePose.Pose { HipFlex = 35f, KneeFlex = 15f, SpineCurl = 22f, ArmSwing = 12f, ArmSpread = 10f, ElbowBend = 20f }),
                new EscapeKey(dismountStart + 0.86f * _stepOutSeconds, Vector3.Lerp(slidePosition, exitPosition, 0.6f), exitYaw,
                    Mathf.Lerp(rimPelvisY - 0.08f, landingPelvisY, 0.6f), new PodEscapePose.Pose { HipFlex = 30f, KneeFlex = 25f, SpineCurl = 20f, ArmSwing = -10f, ArmSpread = 12f, ElbowBend = 30f }),
                new EscapeKey(touchTime, exitPosition, exitYaw, landingPelvisY, landing),
                // 착지: 무릎을 깊게 굽혀 충격을 받고, 반쯤 일어났다가 허리를 펴고 선다.
                new EscapeKey(touchTime + 0.25f * _landSeconds, exitPosition, exitYaw, crouchPelvisY, crouch),
                new EscapeKey(touchTime + 0.6f * _landSeconds, exitPosition, exitYaw,
                    exitPosition.y + PodEscapePose.StandingPelvisHeight - PodEscapePose.LegDip(25f, 40f),
                    new PodEscapePose.Pose { HipFlex = 25f, KneeFlex = 40f, SpineCurl = 14f, ArmSwing = -8f, ArmSpread = 8f, ElbowBend = 20f }),
                new EscapeKey(touchTime + _landSeconds, exitPosition, exitYaw, exitPosition.y + PodEscapePose.StandingPelvisHeight, default),
            };
            float[] times = System.Array.ConvertAll(keys, key => key.Time);
            float[][] channels = new float[EscapeKey.ChannelCount][];
            for (int channel = 0; channel < EscapeKey.ChannelCount; channel++)
            {
                channels[channel] = System.Array.ConvertAll(keys, key => key.Channel(channel));
            }

            // 다리를 넘기며 몸이 135° 도는 동안 등 방향이 출구 쪽에서 반대쪽으로 옮겨 간다. 절반쯤 돌았을 때 반대쪽 컷으로 바꾼다.
            float stepOutCutTime = swingStart + 0.5f * _swingSeconds;
            bool isWeaponShown = false;
            bool hasLanded = false;
            float endTime = times[times.Length - 1];
            for (float elapsed = 0f; elapsed < endTime; elapsed += Time.deltaTime)
            {
                PodCameraShot shot = elapsed >= stepOutCutTime ? _stepOutShot : elapsed >= hoistStart ? _rimHoistShot : _sitUpShot;
                if (!_isFirstPerson && shot != _currentShot)
                {
                    ShowShot(shot);
                }
                if (!isWeaponShown && elapsed >= dismountStart)
                {
                    // 가장자리에서는 무기가 캡슐 벽에 가려 있어, 여기서 다시 켜면 내려오며 자연스럽게 드러난다.
                    ShowClippingRenderers();
                    isWeaponShown = true;
                }
                if (!hasLanded && elapsed >= touchTime)
                {
                    LandFromPod();
                    hasLanded = true;
                }
                ApplyEscapeFrame(player, seatRotation, times, channels, elapsed);
                yield return null;
            }
            if (!hasLanded)
            {
                LandFromPod();
            }
            PlacePlayerAtExit();
        }

        // 발이 바닥에 닿는 순간: 착지음을 내고 경보를 끈다.
        private void LandFromPod()
        {
            PlaySound(_landSound);
            SetAlarm(false);
            StartCoroutine(FadeOutAlarmSound());
        }

        private void ApplyEscapeFrame(Transform player, Quaternion seatRotation, float[] times, float[][] channels, float time)
        {
            var root = new Vector3(
                MonotoneCubic(times, channels[0], time),
                MonotoneCubic(times, channels[1], time),
                MonotoneCubic(times, channels[2], time));
            player.SetPositionAndRotation(root, seatRotation * Quaternion.Euler(0f, MonotoneCubic(times, channels[3], time), 0f));
            var pose = new PodEscapePose.Pose
            {
                PelvisHeight = MonotoneCubic(times, channels[4], time) - root.y,
                Tilt = MonotoneCubic(times, channels[5], time),
                HipFlex = MonotoneCubic(times, channels[6], time),
                KneeFlex = MonotoneCubic(times, channels[7], time),
                SpineCurl = MonotoneCubic(times, channels[8], time),
                HeadYaw = MonotoneCubic(times, channels[9], time),
                RightLegLift = MonotoneCubic(times, channels[10], time),
                ArmSwing = MonotoneCubic(times, channels[11], time),
                ArmSpread = MonotoneCubic(times, channels[12], time),
                ElbowBend = MonotoneCubic(times, channels[13], time)
            };
            _escapePose.Apply(pose, player);
        }

        // 키 값 사이를 3차 곡선으로 잇는다. 키를 지날 때 멈추지 않고 이어지되, 값이 앞뒤 키 범위를 넘어 튀지 않아
        // (단조 보간) 몸이 벽을 뚫고 지나가는 일이 없다. 처음과 끝 키에서는 멈춘 상태로 시작·끝난다.
        private static float MonotoneCubic(float[] times, float[] values, float time)
        {
            int last = times.Length - 1;
            if (time <= times[0])
            {
                return values[0];
            }
            if (time >= times[last])
            {
                return values[last];
            }
            int index = 0;
            while (time > times[index + 1])
            {
                index++;
            }
            float span = times[index + 1] - times[index];
            float s = (time - times[index]) / span;
            float startSlope = KeySlope(times, values, index) * span;
            float endSlope = KeySlope(times, values, index + 1) * span;
            float s2 = s * s;
            float s3 = s2 * s;
            return (2f * s3 - 3f * s2 + 1f) * values[index] + (s3 - 2f * s2 + s) * startSlope
                + (3f * s2 - 2f * s3) * values[index + 1] + (s3 - s2) * endSlope;
        }

        private static float KeySlope(float[] times, float[] values, int index)
        {
            if (index == 0 || index == times.Length - 1)
            {
                return 0f;
            }
            float before = (values[index] - values[index - 1]) / (times[index] - times[index - 1]);
            float after = (values[index + 1] - values[index]) / (times[index + 1] - times[index]);
            // 키에서 방향이 바뀌거나 멈추면 기울기 0. 아니면 조화 평균을 써 다음 키를 넘어서지 않게 한다.
            if (before * after <= 0f)
            {
                return 0f;
            }
            return 2f * before * after / (before + after);
        }

        // 탈출 연출의 한 키: 시각(초), 캐릭터 루트 위치·돌린 각도(앉은 방향 기준, 도), 골반의 월드 높이(m), 자세.
        private readonly struct EscapeKey
        {
            public const int ChannelCount = 14;
            public readonly float Time;
            private readonly Vector3 _root;
            private readonly float _yaw;
            private readonly float _pelvisY;
            private readonly PodEscapePose.Pose _pose;

            public EscapeKey(float time, Vector3 root, float yaw, float pelvisY, PodEscapePose.Pose pose)
            {
                Time = time;
                _root = root;
                _yaw = yaw;
                _pelvisY = pelvisY;
                _pose = pose;
            }

            public float Channel(int index)
            {
                switch (index)
                {
                    case 0: return _root.x;
                    case 1: return _root.y;
                    case 2: return _root.z;
                    case 3: return _yaw;
                    case 4: return _pelvisY;
                    case 5: return _pose.Tilt;
                    case 6: return _pose.HipFlex;
                    case 7: return _pose.KneeFlex;
                    case 8: return _pose.SpineCurl;
                    case 9: return _pose.HeadYaw;
                    case 10: return _pose.RightLegLift;
                    case 11: return _pose.ArmSwing;
                    case 12: return _pose.ArmSpread;
                    default: return _pose.ElbowBend;
                }
            }
        }

        private IEnumerator ApproachPlayer()
        {
            _guard.enabled = false;
            Quaternion start = _guard.transform.rotation;
            for (float elapsed = 0f; elapsed < _guardSurpriseSeconds; elapsed += Time.deltaTime)
            {
                Vector3 direction = Vector3.ProjectOnPlane(_progress.Player.position - _guard.transform.position, Vector3.up);
                if (direction.sqrMagnitude > 0.0001f)
                {
                    _guard.transform.rotation = Quaternion.Slerp(start, Quaternion.LookRotation(direction), elapsed / _guardSurpriseSeconds);
                }
                yield return null;
            }
            if (_progress.IsInBattle || !_guard.gameObject.activeInHierarchy)
            {
                yield break;
            }
            _guard.enabled = true;
            _guard.InvestigatePosition(_progress.Player.position);
        }

        private void OnBattleEnded(BattleOutcome outcome)
        {
            if (_hasRaisedCardKey || outcome != BattleOutcome.Victory || _guard == null || _guard.gameObject.activeSelf)
            {
                return;
            }
            _hasRaisedCardKey = true;
            _isWaitingForAttack = false;
            StartCoroutine(RaiseCardKey());
        }

        private IEnumerator RaiseCardKey()
        {
            _progress.LockControls(this);
            // 카메라는 아래 대기 + 카드 키 상승 + 올라온 뒤 대기를 합친 시간만큼 데스크를 비춘다.
            float afterRaise = Mathf.Max(0f, _cardFocusSeconds - 0.5f);
            _progress.FocusCamera(_deskView, _deskFocus, 0.3f + _desk.RaiseSeconds + afterRaise);
            yield return new WaitForSeconds(0.3f);
            yield return _desk.Raise();
            yield return new WaitForSeconds(afterRaise);
            // 카메라가 플레이 카메라로 다 돌아온 뒤에 조작을 푼다(돌아오는 도중 움직이면 화면이 끌려간다).
            yield return new WaitForSeconds(_progress.FocusBlendSeconds);
            _progress.UnlockControls(this);
            _progress.SetObjective("콘솔 데스크에서 카드 키 획득", _desk.transform);
        }

        // 연출이 끝난 뒤 상태(끝까지 보았을 때와 스킵했을 때 공통).
        private void FinishOpening()
        {
            _isOpeningPlaying = false;
            _skipHeldSeconds = 0f;
            if (_skipHintRoot != null)
            {
                Destroy(_skipHintRoot);
                _skipHintRoot = null;
                _skipHintFill = null;
            }
            _progress.UnlockControls(this);
            if (!_hasGuardSequence)
            {
                // 경비병이 배치되지 않았으면 처치 조건 없이 카드 키를 올린다.
                _hasRaisedCardKey = true;
                StartCoroutine(RaiseCardKey());
            }
            else
            {
                _progress.SetObjective("경비병을 처치하거나 출입문 확인", _exitDoorTarget);
                _guard.enabled = true;
                _isWaitingForAttack = true;
            }
            OpeningFinished?.Invoke();
        }

        private void UpdateSkipInput()
        {
            Keyboard keyboard = Keyboard.current;
            bool isHeld = GameInputFocus.HasFocus && keyboard != null && keyboard[_skipKey].isPressed;
            // 메뉴로 일시정지(timeScale 0)된 동안에는 진행되지 않도록 deltaTime을 쓴다.
            _skipHeldSeconds = isHeld ? _skipHeldSeconds + Time.deltaTime : 0f;
            if (_skipHintFill != null)
            {
                _skipHintFill.anchorMax = new Vector2(Mathf.Clamp01(_skipHeldSeconds / _skipHoldSeconds), 1f);
            }
            if (_skipHeldSeconds >= _skipHoldSeconds)
            {
                SkipOpening();
            }
        }

        /// <summary>
        /// 시작 연출을 즉시 끝낸다. 진행 중인 연출 코루틴을 모두 멈추고, 연출이 끝났을 때의 상태
        /// (3인칭, 덮개 열림, 경보·가스 꺼짐, 출구에 선 플레이어, 버튼 앞 경비병)로 맞춘 뒤 조작을 푼다.
        /// </summary>
        public void SkipOpening()
        {
            if (!_isOpeningPlaying)
            {
                return;
            }
            // 연출 중에는 시작 연출 코루틴(및 그 안의 페이드·이동)만 돌고 있다.
            StopAllCoroutines();
            DestroyIntroVideo();
            DestroyShotCamera();
            StopAlarmSound();
            _cameraShake = 0f;
            if (_hasGuardSequence)
            {
                PlaceGuardAtButton();
            }
            SetAlarm(false);
            foreach (ParticleSystem gas in _gasVents)
            {
                if (gas != null)
                {
                    gas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            if (_errorSparks != null)
            {
                _errorSparks.Clear(true);
            }
            if (_podLidPivot != null)
            {
                SetLidAngle(_podLidOpenAngle);
            }
            _progress.HideMessage();
            BeginCameraCut();
            if (_playerFade != null)
            {
                _playerFade.SetSuppressed(false);
            }
            PlacePlayerAtExit();
            if (_fadeOverlay != null)
            {
                _fadeOverlay.alpha = 0f;
                _fadeOverlay.gameObject.SetActive(false);
            }
            StartCoroutine(RestoreBlendNextFrame());
            FinishOpening();
        }

        private void PlaceGuardAtButton()
        {
            if (_guardAgent != null && _guardAgent.isOnNavMesh)
            {
                _guardAgent.ResetPath();
                _guardAgent.Warp(_guardButtonPoint.position);
            }
            else
            {
                _guard.transform.position = _guardButtonPoint.position;
            }
            _guard.transform.rotation = Quaternion.Euler(0f, _guardButtonPoint.eulerAngles.y, 0f);
            if (_guardAnimator != null)
            {
                _guardAnimator.SetFloat("Speed", 0f);
            }
            if (_guardDriver != null)
            {
                _guardDriver.IsCutsceneControlled = false;
            }
        }

        private void PlacePlayerAtExit()
        {
            Transform player = _progress.Player;
            if (player == null)
            {
                return;
            }
            if (_podExitPoint != null)
            {
                player.SetPositionAndRotation(_podExitPoint.position, _podExitPoint.rotation);
            }
            _escapePose?.ResetVisual();
            ShowClippingRenderers();
            if (_playerAnimator != null)
            {
                _playerAnimator.enabled = true;
            }
            // 연출 중 마우스로 돌았거나 기본 각도가 옆을 보고 있어도, 플레이 카메라가 캐릭터 등 뒤에서 시작하게 한다.
            if (_playCamera != null)
            {
                _playCamera.FaceDirection(player.forward);
            }
            Physics.SyncTransforms();
            var controller = player.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = true;
            }
        }

        // 화면 오른쪽 아래 "[Space] 길게 눌러 건너뛰기" 안내와 누른 시간 막대. 씬을 수정하지 않도록 실행 중에 만든다.
        private void CreateSkipHint()
        {
            var root = new GameObject("OpeningSkipHint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 시작 페이드(검은 화면) 위에 보이도록 가장 위에 그린다.
            canvas.sortingOrder = SkipHintSortingOrder;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Panel", typeof(RectTransform));
            var panelRect = (RectTransform)panel.transform;
            panelRect.SetParent(root.transform, false);
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.pivot = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-48f, 48f);
            panelRect.sizeDelta = new Vector2(360f, 52f);

            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var labelRect = (RectTransform)label.transform;
            labelRect.SetParent(panelRect, false);
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(0f, 12f);
            labelRect.offsetMax = Vector2.zero;
            var text = label.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = _progress.HudFont;
            if (font != null)
            {
                text.font = font;
            }
            text.text = "[" + GetSkipKeyLabel() + "] " + _skipHintMessage;
            text.fontSize = 26f;
            text.alignment = TextAlignmentOptions.BottomRight;
            text.color = new Color(1f, 1f, 1f, 0.85f);
            text.raycastTarget = false;

            var track = new GameObject("Track", typeof(RectTransform), typeof(Image));
            var trackRect = (RectTransform)track.transform;
            trackRect.SetParent(panelRect, false);
            trackRect.anchorMin = new Vector2(0f, 0f);
            trackRect.anchorMax = new Vector2(1f, 0f);
            trackRect.pivot = new Vector2(0.5f, 0f);
            trackRect.anchoredPosition = Vector2.zero;
            trackRect.sizeDelta = new Vector2(0f, 4f);
            var trackImage = track.GetComponent<Image>();
            trackImage.color = new Color(1f, 1f, 1f, 0.2f);
            trackImage.raycastTarget = false;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            _skipHintFill = (RectTransform)fill.transform;
            _skipHintFill.SetParent(trackRect, false);
            _skipHintFill.anchorMin = Vector2.zero;
            _skipHintFill.anchorMax = new Vector2(0f, 1f);
            _skipHintFill.offsetMin = Vector2.zero;
            _skipHintFill.offsetMax = Vector2.zero;
            var fillImage = fill.GetComponent<Image>();
            fillImage.color = Color.white;
            fillImage.raycastTarget = false;

            _skipHintRoot = root;
        }

        private string GetSkipKeyLabel()
        {
            if (_skipKey == Key.Space)
            {
                return "Space";
            }
            Keyboard keyboard = Keyboard.current;
            return keyboard != null ? keyboard[_skipKey].displayName : _skipKey.ToString();
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }
            if (_sfxSource == null)
            {
                _sfxSource = CreateSoundSource("Intro_Sfx");
            }
            _sfxSource.PlayOneShot(clip);
        }

        private void StartAlarmSound()
        {
            if (_alarmLoopSound == null)
            {
                return;
            }
            if (_alarmSource == null)
            {
                _alarmSource = CreateSoundSource("Intro_Alarm");
                // 볼륨 설정이 바뀌어도 유지되도록 GameAudioSource 기준 볼륨으로 넣는다.
                _alarmSource.GetComponent<GameAudioSource>().BaseVolume = AlarmVolume;
            }
            _alarmSource.clip = _alarmLoopSound;
            _alarmSource.loop = true;
            _alarmSource.Play();
        }

        private IEnumerator FadeOutAlarmSound()
        {
            if (_alarmSource == null)
            {
                yield break;
            }
            float startVolume = _alarmSource.volume;
            for (float elapsed = 0f; elapsed < AlarmFadeSeconds; elapsed += Time.deltaTime)
            {
                _alarmSource.volume = Mathf.Lerp(startVolume, 0f, elapsed / AlarmFadeSeconds);
                yield return null;
            }
            StopAlarmSound();
        }

        private void StopAlarmSound()
        {
            if (_alarmSource != null)
            {
                _alarmSource.Stop();
            }
        }

        // 연출 효과음은 화면 소리(2D)로 SFX 볼륨 설정을 따른다. 씬을 수정하지 않도록 실행 중에 만든다.
        private AudioSource CreateSoundSource(string objectName)
        {
            var soundObject = new GameObject(objectName, typeof(AudioSource));
            soundObject.transform.SetParent(transform, false);
            var source = soundObject.GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            soundObject.AddComponent<GameAudioSource>();
            return source;
        }

        private void ShowClippingRenderers()
        {
            SetRenderersEnabled(_hiddenClippingRenderers, true);
            _hiddenClippingRenderers = System.Array.Empty<Renderer>();
        }

        private static void SetRenderersEnabled(Renderer[] renderers, bool isEnabled)
        {
            foreach (Renderer r in renderers)
            {
                if (r != null)
                {
                    r.enabled = isEnabled;
                }
            }
        }

        private void SetAlarm(bool isOn)
        {
            var block = new MaterialPropertyBlock();
            foreach (Renderer alarmRenderer in _alarmRenderers)
            {
                if (alarmRenderer == null)
                {
                    continue;
                }
                alarmRenderer.GetPropertyBlock(block);
                if (isOn)
                {
                    block.SetColor(BaseColorId, _alarmColor);
                    block.SetColor(EmissionColorId, _alarmColor * 2f);
                }
                else
                {
                    block.Clear();
                }
                alarmRenderer.SetPropertyBlock(block);
            }
        }
    }
}
