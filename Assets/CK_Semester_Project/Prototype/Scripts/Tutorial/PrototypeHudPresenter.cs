using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Battle;
using CK.SemesterProject.UIAnimation;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    // 표현·선택만 담당한다. 피해/비용/행동 가능 여부는 기존 전투 세션을 사용한다.
    [DefaultExecutionOrder(-40)]
    public sealed class PrototypeHudPresenter : MonoBehaviour
    {
        [Serializable]
        private sealed class EnemyHeadBar
        {
            [SerializeField] private RectTransform _root;
            [SerializeField] private Image _background;
            [SerializeField] private Slider _hp;

            public RectTransform Root => _root;
            public Image Background => _background;
            public Slider Hp => _hp;
            // 머리 뼈(목 위쪽)에서 정수리까지의 대략적인 거리(m).
            private const float HeadTopAboveBone = 0.22f;

            private Transform _monster;
            private Renderer[] _renderers;
            private Collider[] _colliders;
            private Transform _head;

            public Vector3 GetWorldPosition(Transform monster, float height)
            {
                if (monster == null)
                {
                    return Vector3.zero;
                }

                if (_monster != monster || _renderers == null || _colliders == null)
                {
                    _monster = monster;
                    // 목록만 캐시하고 활성 상태와 Bounds는 매번 확인한다.
                    _renderers = monster.GetComponentsInChildren<Renderer>(true);
                    _colliders = monster.GetComponentsInChildren<Collider>(true);
                    _head = null;
                    foreach (Animator animator in monster.GetComponentsInChildren<Animator>(true))
                    {
                        if (animator.isHuman)
                        {
                            _head = animator.GetBoneTransform(HumanBodyBones.Head);
                            if (_head != null)
                            {
                                break;
                            }
                        }
                    }
                    if (_head == null)
                    {
                        // 휴머노이드로 가져오지 않은 모델은 이름이 Head로 끝나는 뼈(예: Bip001 Head)를 쓴다.
                        foreach (Transform bone in monster.GetComponentsInChildren<Transform>(true))
                        {
                            if (bone.name.EndsWith("Head", StringComparison.OrdinalIgnoreCase))
                            {
                                _head = bone;
                                break;
                            }
                        }
                    }
                }

                Vector3 rootPos = monster.position;
                float defaultHeight = 1.8f;

                // NavMeshAgent 또는 CapsuleCollider로부터 표준 신장 파악
                UnityEngine.AI.NavMeshAgent agent = monster.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent != null && agent.height > 0.5f && agent.height < 3.5f)
                {
                    defaultHeight = agent.height;
                }
                else
                {
                    CapsuleCollider cap = monster.GetComponent<CapsuleCollider>();
                    if (cap != null && cap.height > 0.5f && cap.height < 3.5f)
                    {
                        defaultHeight = cap.center.y + cap.height * 0.5f;
                    }
                }

                Bounds bounds = default;
                bool hasBounds = false;

                // 몬스터 루트를 기준으로 정상적인 높이(0.2m~2.5m) 및 반경(2m 이내)의 콜라이더만 선별
                foreach (Collider collider in _colliders)
                {
                    if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    Bounds b = collider.bounds;
                    float relY = b.max.y - rootPos.y;
                    float horizDistSq = (b.center.x - rootPos.x) * (b.center.x - rootPos.x) + (b.center.z - rootPos.z) * (b.center.z - rootPos.z);
                    if (relY < 0.2f || relY > 2.5f || horizDistSq > 4.0f)
                    {
                        continue;
                    }

                    if (hasBounds)
                    {
                        bounds.Encapsulate(b);
                    }
                    else
                    {
                        bounds = b;
                        hasBounds = true;
                    }
                }

                if (!hasBounds)
                {
                    foreach (Renderer renderer in _renderers)
                    {
                        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                        {
                            continue;
                        }

                        // 파티클, 트레일 등 시각 이펙트는 체형 바운드에서 제외
                        if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                        {
                            continue;
                        }

                        Bounds b = renderer.bounds;
                        float relY = b.max.y - rootPos.y;
                        float horizDistSq = (b.center.x - rootPos.x) * (b.center.x - rootPos.x) + (b.center.z - rootPos.z) * (b.center.z - rootPos.z);
                        if (relY < 0.2f || relY > 2.5f || horizDistSq > 4.0f)
                        {
                            continue;
                        }

                        if (hasBounds)
                        {
                            bounds.Encapsulate(b);
                        }
                        else
                        {
                            bounds = b;
                            hasBounds = true;
                        }
                    }
                }

                float headY;
                float headX = rootPos.x;
                float headZ = rootPos.z;

                if (hasBounds)
                {
                    // 몬스터 머리 높이가 비정상적으로 치솟지 않도록 클램프
                    headY = Mathf.Clamp(bounds.max.y, rootPos.y + 1.2f, rootPos.y + 2.2f);
                    if (Mathf.Abs(bounds.center.x - rootPos.x) < 0.8f) headX = bounds.center.x;
                    if (Mathf.Abs(bounds.center.z - rootPos.z) < 0.8f) headZ = bounds.center.z;
                }
                else
                {
                    headY = rootPos.y + Mathf.Clamp(defaultHeight, 1.2f, 2.2f);
                }
                // 무기나 자세 때문에 몸 전체의 중심은 한쪽으로 쏠린다. 머리 뼈가 있으면 체력바를 머리 바로 위 가운데에 둔다.
                if (_head != null && _head.gameObject.activeInHierarchy)
                {
                    Vector3 head = _head.position;
                    if ((head.x - rootPos.x) * (head.x - rootPos.x) + (head.z - rootPos.z) * (head.z - rootPos.z) < 4.0f)
                    {
                        headX = head.x;
                        headZ = head.z;
                        if (head.y - rootPos.y > 0.5f && head.y - rootPos.y < 3.0f)
                        {
                            return new Vector3(headX, head.y + HeadTopAboveBone + height, headZ);
                        }
                    }
                }

                return new Vector3(headX, headY + height, headZ);
            }
        }

        [Serializable]
        private sealed class TurnSlot
        {
            [SerializeField] private GameObject _root;
            [SerializeField] private GameObject _highlight;
            [SerializeField] private Slider _hp;
            [SerializeField, Tooltip("슬라이더 대신 채움(Filled) 이미지로 HP를 보여 줄 때 연결한다.")]
            private Image _hpFill;
            [SerializeField] private TMP_Text _name;
            [SerializeField, Tooltip("슬롯 창에 보일 초상화. 유닛에 맞는 이미지로 바뀐다.")]
            private Image _portrait;
            [SerializeField, Tooltip("선택: 칸의 틀 이미지. 플레이어 전용 그림이 구워진 틀을 다른 유닛 차례에 테두리만 있는 틀로 바꿀 때 연결한다.")]
            private Image _frame;
            private Sprite _designFrame;

            /// <summary>플레이어가 아닌 유닛이 이 칸에 오면 테두리만 있는 틀을 쓰고, 플레이어면 배치본의 틀로 되돌린다.</summary>
            public void SetFrame(Sprite plainFrame, bool usePlain)
            {
                if (_frame == null)
                {
                    return;
                }
                if (_designFrame == null)
                {
                    _designFrame = _frame.sprite;
                }
                _frame.sprite = usePlain && plainFrame != null ? plainFrame : _designFrame;
            }

            public GameObject Root => _root;
            public GameObject Highlight => _highlight;
            public Slider Hp => _hp;
            public Image HpFill => _hpFill;
            public TMP_Text Name => _name;
            public Image Portrait => _portrait;

            private RectTransform _rect;
            private Vector2 _originalPosition;
            private Vector2 _moveStart;
            private Vector2 _moveTarget;
            private float _moveElapsed;
            private CanvasGroup _group;
            private bool _groupSearched;
            private float _baseAlpha = 1f;
            private float _introDelay;
            private float _introElapsed = -1f;
            private const float MaxIntroStep = 0.05f;

            /// <summary>죽은 유닛의 흐림처럼, 등장 연출과 곱해지는 칸의 기본 투명도.</summary>
            public void SetBaseAlpha(float alpha)
            {
                _baseAlpha = alpha;
                if (_introElapsed < 0f)
                {
                    ApplyAlpha(1f);
                }
            }

            /// <summary>칸이 옆에서 미끄러져 들어오며 나타나는 연출을 delay초 뒤에 시작한다.</summary>
            public void BeginIntro(float delay)
            {
                _hasShift = false;
                _introDelay = Mathf.Max(0f, delay);
                _introElapsed = 0f;
                ApplyAlpha(0f);
            }

            private bool _hasShift;
            private Vector2 _shiftOffset;
            private float _shiftSeconds;
            private bool _shiftFades;

            /// <summary>배치본에서 칸이 놓인 자리.</summary>
            public bool TryGetDesignPosition(out Vector2 position)
            {
                position = _originalPosition;
                return _rect != null;
            }

            /// <summary>
            /// 차례가 넘어갈 때: 칸이 offset만큼 떨어진 자리(바로 아래 칸)에서 제자리로 밀려 올라온다.
            /// fades면 새로 들어오는 칸처럼 투명한 상태에서 나타난다.
            /// </summary>
            public void BeginShift(Vector2 offset, float seconds, float delay, bool fades)
            {
                _hasShift = true;
                _shiftOffset = offset;
                _shiftSeconds = seconds;
                _shiftFades = fades;
                _introDelay = Mathf.Max(0f, delay);
                _introElapsed = 0f;
                if (fades)
                {
                    ApplyAlpha(0f);
                }
            }

            private void ApplyAlpha(float intro)
            {
                if (!_groupSearched)
                {
                    _groupSearched = true;
                    _group = _root != null ? _root.GetComponent<CanvasGroup>() : null;
                }
                if (_group != null)
                {
                    _group.alpha = _baseAlpha * intro;
                }
            }

            public void SetPositionOffset(Vector2 offset, float seconds)
            {
                if (_root == null)
                {
                    return;
                }
                if (_rect == null)
                {
                    _rect = _root.transform as RectTransform;
                    if (_rect == null)
                    {
                        return;
                    }
                    // 최초 위치는 한 번만 기억한다.
                    _originalPosition = _rect.anchoredPosition;
                    _moveStart = _originalPosition;
                    _moveTarget = _originalPosition;
                }
                Vector2 target = _originalPosition + offset;
                if (_moveTarget != target)
                {
                    _moveStart = _rect.anchoredPosition;
                    _moveTarget = target;
                    _moveElapsed = 0f;
                }
                if (seconds <= 0f)
                {
                    _rect.anchoredPosition = _moveTarget;
                }
            }

            public void UpdatePosition(float seconds, bool reset, Vector2 introOffset = default, float introSeconds = 0f)
            {
                if (_rect == null)
                {
                    return;
                }
                if (reset || _root == null || !_root.activeInHierarchy)
                {
                    _rect.anchoredPosition = _originalPosition;
                    _moveStart = _originalPosition;
                    _moveTarget = _originalPosition;
                    _moveElapsed = 0f;
                    _introElapsed = -1f;
                    ApplyAlpha(1f);
                    return;
                }
                _moveElapsed += UIAnimationTime.DeltaTime;
                float progress = seconds <= 0f ? 1f : Mathf.Clamp01(_moveElapsed / seconds);
                Vector2 position = Vector2.Lerp(_moveStart, _moveTarget, Mathf.SmoothStep(0f, 1f, progress));
                if (_introElapsed >= 0f)
                {
                    // 전투에 들어가며 생긴 긴 프레임 하나가 등장 연출을 통째로 건너뛰지 않게 한다.
                    _introElapsed += Mathf.Min(UIAnimationTime.DeltaTime, MaxIntroStep);
                    float duration = _hasShift ? _shiftSeconds : introSeconds;
                    float intro = duration <= 0f ? 1f : Mathf.Clamp01((_introElapsed - _introDelay) / duration);
                    // 빠르게 들어와 끝에서 느려진다.
                    float eased = 1f - (1f - intro) * (1f - intro) * (1f - intro);
                    position += (_hasShift ? _shiftOffset : introOffset) * (1f - eased);
                    ApplyAlpha(_hasShift && !_shiftFades ? 1f : eased);
                    if (intro >= 1f)
                    {
                        _introElapsed = -1f;
                        _hasShift = false;
                    }
                }
                _rect.anchoredPosition = position;
            }
        }

        [SerializeField] private TutorialBattleController _battle;
        [SerializeField] private FloorTravelButtons _floorTravel;
        [SerializeField] private GameObject _playerTurn;
        [SerializeField] private TMP_Text _fieldName;
        // 위치 문구는 LevelProgress가 맡는다. 기존 에디터 도구 호환용으로만 남긴다.
        [SerializeField] private TMP_Text _fieldLocation;
        // 층 표기도 LevelProgress가 맡는다. 씬에 연결된 참조를 잃지 않도록 필드만 남긴다.
        [SerializeField] private TMP_Text _floorBanner;
        [SerializeField] private TMP_Text _fieldMemory;
        [SerializeField] private Slider _fieldHp;
        [SerializeField] private TMP_Text _enemyName;
        [SerializeField] private TMP_Text _enemyCardName;
        [SerializeField] private TMP_Text _enemyDetails;
        [SerializeField] private Slider _enemyHp;
        [SerializeField] private EnemyHeadBar[] _enemyHeadBars = Array.Empty<EnemyHeadBar>();
        [SerializeField, Tooltip("잔상 몬스터 머리 위 체력바의 배경. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _afterimageHeadBar;
        [SerializeField, Tooltip("각인 몬스터 머리 위 체력바의 배경. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _imprintHeadBar;
        [SerializeField, Tooltip("망각 몬스터 머리 위 체력바의 배경. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _oblivionHeadBar;
        [SerializeField, Tooltip("몬스터 렌더러 Bounds 윗면에서 체력바를 위로 띄우는 월드 거리(m).")]
        private float _enemyHeadBarHeight = 0.35f;
        [SerializeField, Tooltip("머리 위 체력바의 화면 위치 보정(px).")]
        private Vector2 _enemyHeadBarScreenOffset = Vector2.zero;
        [SerializeField, Tooltip("보스 전용 체력바(머리 위에 뜨는 가로로 긴 바). 비우면 보스도 일반 체력바를 쓴다.")]
        private EnemyHeadBar _bossHeadBar;
        [SerializeField, Tooltip("보스 체력바만 화면에서 더 띄우는 거리(px). 바가 길어 머리에 붙어 보이지 않도록 일반 체력바보다 위에 둔다.")]
        private Vector2 _bossHeadBarScreenOffset = new Vector2(0f, 26f);
        [SerializeField, Tooltip("보스 체력바 옆에 쓰는 보스 이름. 비워도 된다.")]
        private TMP_Text _bossHeadBarName;
        [SerializeField] private Slider _enemyCardHp;
        [SerializeField] private Slider _playerHp;
        [SerializeField] private Slider _playerMemory;
        [SerializeField] private TMP_Text _playerVitals;
        [SerializeField] private TMP_Text _memoryCurrent;
        [SerializeField] private TMP_Text _memoryCapacity;
        [SerializeField] private TMP_Text _skillMemory;
        [SerializeField, Tooltip("현재 메모리 투자 단계. 비어 있으면 건너뛴다.")]
        private TMP_Text _investmentStageText;
        [SerializeField, Tooltip("최대 메모리 투자 단계. 투자 칸 수를 표시하며 비어 있으면 건너뛴다.")]
        private TMP_Text _investmentStageMaxText;
        [SerializeField] private TMP_Text _round;
        [SerializeField] private TMP_Text _investmentCost;
        [SerializeField] private TMP_Text _skillName;
        [SerializeField] private TMP_Text _skillType;
        [SerializeField] private TMP_Text _skillDescription;
        [SerializeField] private GameObject _skillDetailsPanel;
        [SerializeField, Tooltip("스킬 설명 패널의 기본 배경. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _skillPanelDefault;
        [SerializeField, Tooltip("잔상 스킬의 설명 패널 배경. 비어 있으면 기본 배경을 사용한다.")]
        private Sprite _skillPanelAfterimage;
        [SerializeField, Tooltip("각인 스킬의 설명 패널 배경. 비어 있으면 기본 배경을 사용한다.")]
        private Sprite _skillPanelImprint;
        [SerializeField, Tooltip("망각 스킬의 설명 패널 배경. 비어 있으면 기본 배경을 사용한다.")]
        private Sprite _skillPanelOblivion;
        [SerializeField, Tooltip("특수기의 설명 패널 배경. 비어 있으면 기본 배경을 사용한다.")]
        private Sprite _skillPanelSpecial;
        [SerializeField, Tooltip("궁극기의 설명 패널 배경. 비어 있으면 기본 배경을 사용한다.")]
        private Sprite _skillPanelUltimate;
        [SerializeField, Tooltip("특수기 배경을 사용할 스킬 ID 목록. 궁극기 목록을 우선한다.")]
        private string[] _specialSkillIds = { "SK09" };
        [SerializeField, Tooltip("궁극기 배경을 사용할 스킬 ID 목록.")]
        private string[] _ultimateSkillIds = { "SK10" };
        [SerializeField] private GameObject _commandPanel;
        [SerializeField] private GameObject _skillPanel;
        [SerializeField] private GameObject _backHint;
        [SerializeField, Tooltip("전투 화면 하단 조작 키 안내 문구. 비우면 표시하지 않는다.")]
        private TMP_Text _skillNavigationHint;
        [SerializeField] private Button[] _commands = Array.Empty<Button>();
        [SerializeField] private Image[] _commandImages = Array.Empty<Image>();
        [SerializeField] private TMP_Text[] _commandLabels = Array.Empty<TMP_Text>();
        [SerializeField] private Sprite _normalCommand;
        [SerializeField] private Sprite _selectedCommandSprite;
        [SerializeField, Tooltip("선택된 커맨드 버튼의 크기 배율.")]
        private float _selectedCommandScale = 1f;
        [SerializeField, Tooltip("나머지 커맨드 버튼의 기본 크기 배율.")]
        private float _normalCommandScale = 1f;
        [Header("새 UI 배치본(ui-layout) 연결 — 비워 두면 예전 방식 그대로 동작한다")]
        [SerializeField, Tooltip("커맨드 버튼의 평소 모습 묶음(Normal). _commands와 같은 순서. 없는 칸은 비워 둔다.")]
        private GameObject[] _commandNormalStates = Array.Empty<GameObject>();
        [SerializeField, Tooltip("커맨드 버튼의 선택된 모습 묶음(Selected). 4칸을 채우면 스프라이트 교체 대신 묶음을 켜고 끈다.")]
        private GameObject[] _commandSelectedStates = Array.Empty<GameObject>();
        [SerializeField, Tooltip("스킬 버튼 표시(Normal/Selected 묶음). _skills와 같은 순서. 채우면 예전 버튼 표시 대신 이것을 쓴다.")]
        private BattleSkillButtonView[] _skillViews = Array.Empty<BattleSkillButtonView>();
        [SerializeField, Tooltip("현재 턴 번호만 쓰는 글자(예: 01). 비우면 건너뛴다.")]
        private TMP_Text _turnLabel;
        [SerializeField, Tooltip("플레이어 HP 채움(Filled) 이미지. 슬라이더(_playerHp) 대신 쓸 수 있다.")]
        private Image _playerHpFill;
        [SerializeField, Tooltip("플레이어 메모리 채움(Filled) 이미지. 슬라이더(_playerMemory) 대신 쓸 수 있다.")]
        private Image _playerMemoryFill;
        [SerializeField, Min(0), Tooltip("메모리 게이지의 칸 수. 메모리가 (최대 ÷ 칸 수)만큼 줄 때마다 위에서부터 한 칸씩 사라진다. 0이면 칸 없이 매끄럽게 줄어든다.")]
        private int _memoryCellCount = 20;
        [SerializeField, Range(0f, 1f), Tooltip("맨 아래 한 칸만 남았을 때의 채움 값(칸과 칸 사이 틈의 가운데). 게이지 그림에서 잰 값이다.")]
        private float _memoryFirstCellFill = 0.0583f;
        [SerializeField, Range(0f, 1f), Tooltip("칸 하나가 늘 때마다 더해지는 채움 값(칸 간격 ÷ 그림 높이).")]
        private float _memoryCellStep = 0.04887f;
        [SerializeField, Tooltip("스킬과 투자 단계를 고르는 동안, 이 행동에 쓰일 메모리 칸을 덮는 색(반투명 흰색).")]
        private Color _memoryPreviewColor = new Color(1f, 1f, 1f, 0.6f);
        private Image _memoryPreviewHighlight;
        private Image _memoryPreviewRemaining;
        [SerializeField, Tooltip("플레이어 폭주 에너지 채움(Filled) 이미지(0~100). 비우면 건너뛴다.")]
        private Image _playerRageFill;
        [SerializeField, Tooltip("적 이름 뒤에 [속성]을 붙일지. 새 배치본은 이름만 쓴다.")]
        private bool _enemyNameShowsElement = true;
        [SerializeField, Tooltip("플레이어가 행동을 고르는 동안에만 보일 오브젝트(예: 메모리 게이지). 공격 연출 중에는 숨긴다.")]
        private GameObject[] _playerTurnOnlyObjects = Array.Empty<GameObject>();
        [SerializeField] private TMP_Text _skillPower;
        [SerializeField, Tooltip("선택한 스킬의 메모리 사용량. 투자 비용을 포함하며 비어 있으면 건너뛴다.")]
        private TMP_Text _skillMemoryCost;
        [SerializeField, Tooltip("선택한 스킬의 폭주 에너지 증감. 비어 있으면 건너뛴다.")]
        private TMP_Text _skillRage;
        [SerializeField, Tooltip("선택한 스킬의 범위(단일/전체). 비어 있으면 건너뛴다.")]
        private TMP_Text _skillRange;
        [SerializeField] private TMP_Text _skillElement;
        [SerializeField] private TMP_Text _skillTarget;
        [SerializeField] private Button[] _skills;
        [SerializeField] private TMP_Text[] _skillNames;
        [SerializeField] private TMP_Text[] _skillCosts;
        [SerializeField, Tooltip("선택된 스킬의 비용 문구 색. 비용이 부족하면 빨강을 우선 적용한다.")]
        private Color _selectedSkillCostColor = new Color(.45f, .9f, 1f);
        [SerializeField] private Image[] _skillImages;
        [SerializeField, Tooltip("스킬 버튼 아이콘. 비어 있으면 각 버튼의 자식 Icon에서 찾는다.")]
        private UnityEngine.UI.Image[] _skillIcons = Array.Empty<UnityEngine.UI.Image>();
        [SerializeField, Tooltip("잔상 스킬 아이콘. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _afterimageSkillIcon;
        [SerializeField, Tooltip("각인 스킬 아이콘. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _imprintSkillIcon;
        [SerializeField, Tooltip("망각 스킬 아이콘. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _oblivionSkillIcon;
        [SerializeField, Tooltip("특수기 아이콘. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _specialSkillIcon;
        [SerializeField, Tooltip("궁극기 아이콘. 비어 있으면 기존 스프라이트를 유지한다.")]
        private Sprite _ultimateSkillIcon;
        [SerializeField, Tooltip("선택된 스킬 버튼의 켜진 별. 비어 있으면 기존 표시를 유지한다.")]
        private Sprite _selectedStarOn;
        [SerializeField, Tooltip("선택된 스킬 버튼의 꺼진 별. 비어 있으면 기존 표시를 유지한다.")]
        private Sprite _selectedStarOff;
        [SerializeField, Tooltip("나머지 스킬 버튼의 켜진 별. 비어 있으면 기존 표시를 유지한다.")]
        private Sprite _normalStarOn;
        [SerializeField, Tooltip("나머지 스킬 버튼의 꺼진 별. 비어 있으면 기존 표시를 유지한다.")]
        private Sprite _normalStarOff;
        [SerializeField] private Sprite _normalSkill;
        [SerializeField] private Sprite _selectedSkillSprite;
        [SerializeField] private Transform _player;
        [SerializeField] private GameObject _fieldRoot;
        [SerializeField] private RawImage _minimap;
        [SerializeField, Tooltip("미니맵 플레이어 방향 표시. 위쪽(+Y)이 앞인 아이콘을 연결한다.")]
        private RectTransform _minimapPlayerMarker;
        [SerializeField] private Button _execute;
        [SerializeField] private Button _investment;
        [SerializeField, Tooltip("메모리 투자 패널이 선택된 스킬 버튼을 따라간다.")]
        private bool _investmentFollowsSelectedSkill = true;
        [SerializeField] private Button _defend;
        [SerializeField] private Button[] _targets;
        [SerializeField] private TMP_Text[] _targetNames;
        [SerializeField] private GameObject[] _investmentGlow;
        [SerializeField] private GameObject[] _investmentLock;
        [SerializeField] private TurnSlot[] _turnSlots;
        [SerializeField, Tooltip("현재 행동할 유닛의 슬롯 번호 색.")]
        private Color _turnHighlightColor = new Color(102f / 255f, 251f / 255f, 1f);
        [SerializeField, Tooltip("나머지 슬롯 번호의 기본 색.")]
        private Color _turnNormalColor = new Color(231f / 255f, 1f, 1f);
        [SerializeField, Tooltip("현재 행동할 유닛의 슬롯 번호 크기.")]
        private float _turnHighlightFontSize = 21f;
        [SerializeField, Tooltip("나머지 슬롯 번호의 기본 크기.")]
        private float _turnNormalFontSize = 18f;
        [SerializeField, Tooltip("현재 행동할 유닛의 슬롯을 원래 위치에서 내미는 거리.")]
        private Vector2 _turnSlotActiveOffset = new Vector2(14f, 0f);
        [SerializeField, Min(0f), Tooltip("턴 슬롯 이동에 걸리는 초. 0이면 즉시 이동한다.")]
        private float _turnSlotMoveSeconds = 0.12f;
        [SerializeField, Range(0f, 1f), Tooltip("죽은 유닛 슬롯의 투명도. 루트에 CanvasGroup이 있을 때 적용한다.")]
        private float _deadTurnSlotAlpha = 0.4f;
        [SerializeField, Min(0f), Tooltip("전투가 시작될 때 턴 순서 칸이 위에서부터 하나씩 나타나는 간격(초). 0이면 한꺼번에 나타난다.")]
        private float _turnSlotIntroStep = 0.08f;
        [SerializeField, Min(0.01f), Tooltip("턴 순서 칸 하나가 나타나는 데 걸리는 초.")]
        private float _turnSlotIntroSeconds = 0.28f;
        [SerializeField, Tooltip("턴 순서 칸이 나타나기 시작하는 위치(px, 제자리 기준).")]
        private Vector2 _turnSlotIntroOffset = new Vector2(-60f, 0f);
        [SerializeField, Min(0f), Tooltip("차례가 넘어갈 때 턴 순서 칸들이 한 칸씩 밀려 올라오는 시간(초). 0이면 즉시 바뀐다.")]
        private float _turnSlotShiftSeconds = 0.32f;
        [SerializeField, Min(0f), Tooltip("차례가 넘어갈 때 위 칸부터 차례로 움직이기 시작하는 간격(초)")]
        private float _turnSlotShiftStep = 0.04f;
        private readonly List<string> _previousTurnOrder = new List<string>();
        [Header("Turn Order Portraits")]
        [SerializeField, Tooltip("플레이어(푸시아) 초상화")] private Sprite _playerTurnPortrait;
        [SerializeField, Tooltip("보스 초상화")] private Sprite _bossTurnPortrait;
        [SerializeField, Tooltip("각인 몬스터(빨강) 초상화")] private Sprite _imprintTurnPortrait;
        [SerializeField, Tooltip("잔상 몬스터(파랑) 초상화")] private Sprite _afterimageTurnPortrait;
        [SerializeField, Tooltip("망각 몬스터(보라) 초상화")] private Sprite _oblivionTurnPortrait;
        [SerializeField, Tooltip("켜면 첫 칸은 항상 플레이어, 다음 칸부터 적을 행동 순서대로 놓는다. 끄면 지금 행동하는 유닛이 첫 칸에 온다.")]
        private bool _turnSlotsPlayerFirst;
        [Header("Turn Order Portraits - 첫 칸(지금 행동하는 유닛) 전용. 비우면 위 초상화를 쓴다")]
        [SerializeField] private Sprite _playerTurnPortraitCurrent;
        [SerializeField] private Sprite _bossTurnPortraitCurrent;
        [SerializeField] private Sprite _imprintTurnPortraitCurrent;
        [SerializeField] private Sprite _afterimageTurnPortraitCurrent;
        [SerializeField] private Sprite _oblivionTurnPortraitCurrent;
        [SerializeField, Tooltip("첫 칸에 플레이어가 아닌 유닛이 올 때 쓰는 테두리만 있는 틀. 비우면 틀을 바꾸지 않는다.")]
        private Sprite _turnCurrentFramePlain;
        [SerializeField, Tooltip("턴 순서 칸의 플레이어 HP 바 그림. 비우면 칸에 놓인 그림을 그대로 둔다.")]
        private Sprite _turnHpPlayerBar;
        [SerializeField, Tooltip("턴 순서 칸의 적 HP 바 그림. 비우면 칸에 놓인 그림을 그대로 둔다.")]
        private Sprite _turnHpEnemyBar;
        [SerializeField, Tooltip("첫 칸(폭이 넓은 칸)에 적이 올 때의 HP 바 그림. 목록 칸용 적 바를 늘리면 오른쪽 그림자 때문에 깎여 보인다. 비우면 위 적 바를 쓴다.")]
        private Sprite _turnHpEnemyBarCurrent;
        [SerializeField, Tooltip("목록 칸(폭이 좁은 칸)에 플레이어가 올 때의 HP 바 그림. 비우면 위 플레이어 바를 쓴다.")]
        private Sprite _turnHpPlayerBarList;

        [SerializeField] private PlayerMovement _movement;
        [SerializeField] private Button _sprint;
        [SerializeField] private Button _fieldAttack;
        [SerializeField] private CanvasGroup _areaBanner;
        [SerializeField, Min(0f), Tooltip("시작 시 구역 배너를 유지하는 초.")]
        private float _bannerHoldSeconds = 2.5f;
        [SerializeField, Min(0.01f), Tooltip("구역 배너가 사라지는 데 걸리는 초.")]
        private float _bannerFadeSeconds = 1.2f;
        private float _bannerStartedAt;
        // 배너에 UI 애니메이션이 붙어 있으면 FieldHudPanels가 도착 시점에 띄우므로 여기서는 건드리지 않는다.
        private bool _isAreaBannerAnimated;

        private UnityAction[] _selectActions;
        private UnityAction[] _targetActions;
        private UnityAction[] _commandActions;
        private Button _backHintButton;
        private UnityEngine.UI.Image[][] _skillStars;
        private TMP_Text[] _skillLevels;
        private int _selectedCommand;
        private bool _isCommandPhase = true;
        private int _skillPhaseEnteredFrame = -1;
        private BattleSnapshot _previousSnapshot;
        private CombatantData _previousPlayerData;
        private int _selectedSkill;
        private bool _hasSkillSelection;
        private int _previousStage = -1;
        // 몬스터 공격이 닿는 순간 HP 표시가 바뀌므로, 스냅샷이 그대로여도 다시 그린다.
        private int _previousDisplayRevision = -1;
        private int _previousFloor = -1;
        private bool _couldChoose;
        private bool _canDefend;
        private bool _turnOrderShown;
        private string _previousTarget;
        private bool _previousTargetSelected;
        private Camera _mapCamera;
        private RenderTexture _mapTexture;
        private float _nextMapFrame;
        // 필드 선제공격 대상 머리 위 안내. 머리 위치는 적 HP 바와 같은 방식으로 잡는다.
        private TMP_Text _strikePrompt;
        private Canvas _strikePromptCanvas;
        private readonly EnemyHeadBar _strikePromptAnchor = new EnemyHeadBar();

        private bool _holdsMenus;

        /// <summary>
        /// 켜면 플레이어 차례여도 커맨드·메모리 게이지를 띄우지 않고 입력도 받지 않는다(뒤로 가기 안내만 보인다).
        /// 보스 설명처럼 화면을 덮는 안내가 떠 있는 동안 쓴다.
        /// </summary>
        public bool HoldsMenus
        {
            get => _holdsMenus;
            set
            {
                if (_holdsMenus == value)
                {
                    return;
                }
                _holdsMenus = value;
                if (_battle != null && _battle.Snapshot != null)
                {
                    RefreshBattle();
                }
            }
        }

        /// <summary>보이는 턴 순서 칸을 위에서부터 차례로 다시 등장시킨다. 전투 진입 패널이 켜지는 순간에 맞춰 부른다.</summary>
        public void PlayTurnOrderIntro()
        {
            if (!isActiveAndEnabled || _turnSlots == null)
            {
                return;
            }
            int order = 0;
            foreach (TurnSlot slot in _turnSlots)
            {
                if (slot != null && slot.Root != null && slot.Root.activeSelf)
                {
                    slot.BeginIntro(order++ * _turnSlotIntroStep);
                }
            }
        }

        public int SelectedSkill => _selectedSkill;
        public bool HasSkillSelection => _hasSkillSelection;
        public bool IsCommandPhase => HasCommandMenu && _isCommandPhase;
        public event Action<int> SkillSelected;
        public event Action InvestmentCycled;
        public event Action SkillUseRequested;

        // 연결하지 않은 기존 씬은 스킬 메뉴를 그대로 사용한다.
        private bool HasCommandMenu => _commandPanel != null && _skillPanel != null && _backHint != null
            && _commands != null && _commands.Length == 4 && _commands.All(button => button != null)
            && (UsesCommandStates
                || (_normalCommand != null && _selectedCommandSprite != null
                    && _commandImages != null && _commandImages.Length == 4 && _commandImages.All(image => image != null)
                    && _commandLabels != null && _commandLabels.Length == 4 && _commandLabels.All(label => label != null)));

        // 새 배치본: 커맨드/스킬 버튼이 Normal·Selected 묶음을 갖고 있어 켜고 끄기만 한다.
        private bool UsesCommandStates => _commandSelectedStates != null && _commandSelectedStates.Length == 4;
        private bool UsesSkillViews => _skillViews != null && _skillViews.Length > 0;

        private void Awake()
        {
            if (_skillDetailsPanel == null)
            {
                _skillDetailsPanel = _skillName.transform.parent.gameObject;
            }
            // 적 HP 바는 타격 순간 줄어든 만큼 잔상을 남긴다.
            HpBarDamageTrail.Attach(_enemyHp);
            HpBarDamageTrail.Attach(_enemyCardHp);
            foreach (EnemyHeadBar bar in _enemyHeadBars)
            {
                HpBarDamageTrail.Attach(bar != null ? bar.Hp : null);
            }
            HpBarDamageTrail.Attach(_bossHeadBar != null ? _bossHeadBar.Hp : null);
            // 플레이어 체력바도 맞는 순간 한 번에 줄고, 뒤의 하얀 바가 따라 줄어든다.
            EnemyHpFillTrail.Attach(_playerHpFill);
            _selectActions = new UnityAction[_skills.Length];
            CacheSkillButtonVisuals();
            for (int index = 0; index < _skills.Length; index++)
            {
                int skillIndex = index;
                _selectActions[index] = () => OnSkillButtonClicked(skillIndex);
                _skills[index].onClick.AddListener(_selectActions[index]);
                // 마우스를 올리면 키보드로 고른 것과 같이 선택되어 설명 패널이 뜬다.
                BattleSkillHoverRelay.Attach(_skills[index].gameObject, () => OnSkillButtonHovered(skillIndex));
            }
            _targetActions = new UnityAction[_targets == null ? 0 : _targets.Length];
            for (int index = 0; index < _targetActions.Length; index++)
            {
                int targetIndex = index;
                _targetActions[index] = () =>
                {
                    if (!BattleWaveControls.IsPaused)
                    {
                        _battle.SelectTarget(targetIndex);
                    }
                };
                if (_targets[index] != null)
                {
                    _targets[index].onClick.AddListener(_targetActions[index]);
                }
            }
            _commandActions = new UnityAction[_commands == null ? 0 : _commands.Length];
            for (int index = 0; index < _commandActions.Length; index++)
            {
                int commandIndex = index;
                _commandActions[index] = () => ExecuteCommand(commandIndex);
                if (_commands[index] != null)
                {
                    _commands[index].onClick.AddListener(_commandActions[index]);
                    // 마우스를 올리면 W/S로 고른 것과 같이 선택된다.
                    BattleSkillHoverRelay.Attach(_commands[index].gameObject, () => OnCommandHovered(commandIndex));
                }
            }
            if (_backHint != null)
            {
                _backHintButton = _backHint.GetComponent<Button>();
                if (_backHintButton != null)
                {
                    _backHintButton.onClick.AddListener(ReturnToCommands);
                }
            }
            _bannerStartedAt = Time.unscaledTime;
            _isAreaBannerAnimated = _areaBanner.GetComponent<UIAnimationPlayer>() != null;
            if (!_isAreaBannerAnimated)
            {
                _areaBanner.alpha = 1f;
            }
            _areaBanner.interactable = false;
            _areaBanner.blocksRaycasts = false;
            _sprint.onClick.AddListener(_movement.ToggleSprint);
            _fieldAttack.onClick.AddListener(InitiateFieldBattle);
            CreateStrikePrompt();
            if (_execute != null)
            {
                _execute.onClick.AddListener(ExecuteSelectedSkill);
            }
            if (_investment != null)
            {
                _investment.onClick.AddListener(CycleInvestment);
            }
            foreach (BattleSkillButtonView view in _skillViews)
            {
                if (view != null && view.InvestmentButton != null)
                {
                    view.InvestmentButton.onClick.AddListener(CycleInvestment);
                }
            }
            if (_defend != null)
            {
                _defend.onClick.AddListener(_battle.Defend);
            }
            // 청사진 미니맵(FieldMinimapBlueprint)이 붙어 있으면 그쪽이 지도를 그린다. 없는 씬만 위에서 찍는 카메라를 쓴다.
            if (_minimap.GetComponent<FieldMinimapBlueprint>() == null)
            {
                CreateMapCamera();
            }
        }

        private void CreateStrikePrompt()
        {
            var promptObject = new GameObject("Field Strike Prompt", typeof(RectTransform), typeof(TextMeshProUGUI));
            promptObject.transform.SetParent(_fieldRoot.transform, false);
            _strikePrompt = promptObject.GetComponent<TMP_Text>();
            _strikePrompt.font = _fieldName.font;
            _strikePrompt.fontSize = 24f;
            _strikePrompt.fontStyle = FontStyles.Bold;
            _strikePrompt.alignment = TextAlignmentOptions.Center;
            _strikePrompt.textWrappingMode = TextWrappingModes.NoWrap;
            _strikePrompt.color = new Color(1f, 0.9f, 0.4f);
            _strikePrompt.outlineWidth = 0.25f;
            _strikePrompt.outlineColor = new Color32(20, 16, 30, 255);
            _strikePrompt.raycastTarget = false;
            _strikePrompt.text = "좌클릭  선제공격";
            _strikePrompt.rectTransform.sizeDelta = new Vector2(260f, 40f);
            Canvas canvas = _fieldRoot.GetComponentInParent<Canvas>(true);
            _strikePromptCanvas = canvas != null ? canvas.rootCanvas : null;
            promptObject.SetActive(false);
        }

        // 카메라가 움직인 뒤(캔버스 그리기 직전)에 위치를 잡아야 머리 위에서 떨리지 않는다.
        private void UpdateStrikePrompt()
        {
            if (_strikePrompt == null)
            {
                return;
            }
            Transform target = _fieldRoot.activeInHierarchy ? _battle.NearbyStrikeTarget : null;
            Camera camera = Camera.main;
            RectTransform parent = _strikePrompt.rectTransform.parent as RectTransform;
            Vector2 local = default;
            bool isShown = target != null && camera != null && parent != null && _strikePromptCanvas != null;
            if (isShown)
            {
                Vector3 screen = camera.WorldToScreenPoint(_strikePromptAnchor.GetWorldPosition(target, _enemyHeadBarHeight));
                Camera uiCamera = _strikePromptCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _strikePromptCanvas.worldCamera;
                isShown = screen.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,
                    (Vector2)screen + _enemyHeadBarScreenOffset, uiCamera, out local);
            }
            _strikePrompt.gameObject.SetActive(isShown);
            if (isShown)
            {
                _strikePrompt.rectTransform.localPosition = new Vector3(local.x, local.y, 0f);
                _strikePrompt.rectTransform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f));
            }
        }

        private void CreateMapCamera()
        {
            _mapTexture = new RenderTexture(256, 256, 16);
            var mapCamera = new GameObject("Field Minimap Camera", typeof(Camera));
            _mapCamera = mapCamera.GetComponent<Camera>();
            _mapCamera.enabled = false;
            _mapCamera.allowHDR = false;
            _mapCamera.allowMSAA = false;
            _mapCamera.orthographic = true;
            _mapCamera.orthographicSize = 9f;
            _mapCamera.nearClipPlane = 0.1f;
            _mapCamera.farClipPlane = 25f;
            _mapCamera.clearFlags = CameraClearFlags.SolidColor;
            _mapCamera.backgroundColor = new Color(0.03f, 0.08f, 0.14f);
            _mapCamera.targetTexture = _mapTexture;
            _mapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _minimap.texture = _mapTexture;
        }

        private void CacheSkillButtonVisuals()
        {
            bool findIcons = _skillIcons == null || _skillIcons.Length == 0;
            if (findIcons)
            {
                _skillIcons = new UnityEngine.UI.Image[_skills.Length];
            }
            _skillStars = new UnityEngine.UI.Image[_skills.Length][];
            _skillLevels = new TMP_Text[_skills.Length];
            for (int index = 0; index < _skills.Length; index++)
            {
                Transform button = _skills[index].transform;
                if (findIcons)
                {
                    _skillIcons[index] = button.Find("Icon")?.GetComponent<UnityEngine.UI.Image>();
                }
                _skillStars[index] = new UnityEngine.UI.Image[3];
                for (int star = 0; star < 3; star++)
                {
                    _skillStars[index][star] = button.Find("Star_" + (star + 1))?.GetComponent<UnityEngine.UI.Image>();
                }
                _skillLevels[index] = button.Find("Level")?.GetComponent<TMP_Text>();
            }
        }

        private void OnEnable()
        {
            Canvas.willRenderCanvases += UpdateEnemyHeadBars;
            Canvas.willRenderCanvases += UpdateStrikePrompt;
            PlayerSessionState.Current.Changed += RefreshField;
            RefreshField();
        }

        private void Update()
        {
            RefreshBattleIfChanged();
            // 웨이브 패널의 일시정지 중에는 전투 입력을 받지 않는다.
            if (_holdsMenus || BattleWaveControls.IsPaused)
            {
                return;
            }
            Keyboard keyboard = Keyboard.current;
            if (!_battle.HasSelectedBattleTarget || !_battle.CanChooseAction || !GameInputFocus.HasFocus || keyboard == null)
            {
                return;
            }
            // 조작 안내(로딩 화면)와 같게: W/S 선택, ENTER 확인, A 메모리 투자, ESC 뒤로
            bool up = keyboard.wKey.wasPressedThisFrame;
            bool down = keyboard.sKey.wasPressedThisFrame;
            bool confirm = keyboard.enterKey.wasPressedThisFrame;
            if (up || down || confirm)
            {
                // UI Submit과 별도 전투 입력이 같은 Enter를 이중 소비하지 않게 한다.
                var events = UnityEngine.EventSystems.EventSystem.current;
                if (events != null && events.currentSelectedGameObject != null
                    && IsBattleMenuObject(events.currentSelectedGameObject.transform))
                {
                    events.SetSelectedGameObject(null);
                }
            }
            if (IsCommandPhase)
            {
                if (up != down)
                {
                    _selectedCommand = NextCommand(_selectedCommand, up ? -1 : 1);
                    RefreshBattle();
                }
                if (confirm)
                {
                    ExecuteCommand(_selectedCommand);
                }
                return;
            }
            // 마우스로 커맨드를 연 프레임도 스킬 입력을 넘겨받지 않는다.
            if (_skillPhaseEnteredFrame == Time.frameCount)
            {
                return;
            }
            // 뒤로 가기: 화면 안내의 R 키, 또는 Esc
            if (HasCommandMenu && (keyboard.escapeKey.wasPressedThisFrame || keyboard.rKey.wasPressedThisFrame))
            {
                ReturnToCommands();
                return;
            }
            if (up != down)
            {
                MoveSkillSelection(up ? -1 : 1);
            }
            if (keyboard.aKey.wasPressedThisFrame)
            {
                CycleInvestment();
            }
            if (confirm)
            {
                ExecuteSelectedSkill();
            }
        }

        private void LateUpdate()
        {
            if (!_isAreaBannerAnimated)
            {
                float fadeElapsed = Time.unscaledTime - _bannerStartedAt - _bannerHoldSeconds;
                _areaBanner.alpha = 1f - Mathf.Clamp01(fadeElapsed / _bannerFadeSeconds);
                if (_areaBanner.alpha <= 0f)
                {
                    _areaBanner.gameObject.SetActive(false);
                }
            }
            // 버튼 색(입력 중 파란색)은 InputKeyHighlight가 맡는다.
            _sprint.interactable = _movement.isActiveAndEnabled;
            _fieldAttack.interactable = _battle.CanInitiateNearbyBattle;
            if (_fieldRoot.activeInHierarchy && _minimapPlayerMarker != null && _player != null)
            {
                _minimapPlayerMarker.localRotation = Quaternion.Euler(0f, 0f, -_player.eulerAngles.y);
            }
            if (_mapCamera != null)
            {
                bool renderMap = _fieldRoot.activeInHierarchy && Time.unscaledTime >= _nextMapFrame;
                _mapCamera.enabled = renderMap;
                if (renderMap)
                {
                    _mapCamera.transform.position = _player.position + Vector3.up * 15f;
                    _nextMapFrame = Time.unscaledTime + 0.1f;
                }
            }
            int floor = _floorTravel == null ? 1 : _floorTravel.CurrentFloor;
            if (floor != _previousFloor || _fieldName.text.Length == 0)
            {
                _previousFloor = floor;
                RefreshField();
            }
            RefreshBattleIfChanged();
            UpdateTurnSlotPositions(_battle.Snapshot == null);
        }

        // 플레이어는 푸시아, 보스는 보스, 나머지는 속성(각인 빨강·잔상 파랑·망각 보라) 초상화.
        private Sprite GetTurnPortrait(CombatantState unit, bool isPlayer, bool isFirstSlot)
        {
            if (isPlayer)
            {
                return Pick(_playerTurnPortraitCurrent, _playerTurnPortrait, isFirstSlot);
            }
            if (unit.Data.BossProfile != null)
            {
                return Pick(_bossTurnPortraitCurrent, _bossTurnPortrait, isFirstSlot);
            }
            switch (unit.CurrentElement)
            {
                case BattleElement.Imprint: return Pick(_imprintTurnPortraitCurrent, _imprintTurnPortrait, isFirstSlot);
                case BattleElement.Afterimage: return Pick(_afterimageTurnPortraitCurrent, _afterimageTurnPortrait, isFirstSlot);
                case BattleElement.Oblivion: return Pick(_oblivionTurnPortraitCurrent, _oblivionTurnPortrait, isFirstSlot);
                default: return null;
            }
        }

        // 첫 칸은 틀 모양이 달라서 그 칸에 맞춘 그림이 있으면 그것을 쓴다.
        private static Sprite Pick(Sprite firstSlot, Sprite normal, bool isFirstSlot)
        {
            return isFirstSlot && firstSlot != null ? firstSlot : normal;
        }

        // 쓰러뜨린 공격이 화면에서 닿기 전까지는(표시 HP가 남아 있는 동안) 살아 있는 것으로 보여 준다.
        // 턴 순서 칸은 적이 실제로 쓰러지는 순간에 함께 사라진다.
        private bool IsShownAlive(CombatantState unit)
        {
            return !unit.IsDead || _battle.GetDisplayedHp(unit) > 0;
        }

        private void UpdateTurnSlotPositions(bool reset)
        {
            if (_turnSlots == null)
            {
                return;
            }
            foreach (TurnSlot slot in _turnSlots)
            {
                if (slot != null)
                {
                    slot.UpdatePosition(_turnSlotMoveSeconds, reset, _turnSlotIntroOffset, _turnSlotIntroSeconds);
                }
            }
        }

        private void UpdateEnemyHeadBars()
        {
            if (!isActiveAndEnabled || _enemyHeadBars == null || _enemyHeadBars.Length == 0)
            {
                return;
            }
            BattleSnapshot state = _battle == null ? null : _battle.Snapshot;
            if (state == null)
            {
                return;
            }
            Camera camera = Camera.main;
            int index = 0;
            bool hasBossBar = _bossHeadBar != null && _bossHeadBar.Root != null;
            bool isBossBarUsed = false;
            foreach (CombatantState unit in state.Combatants)
            {
                if (unit.Data.Team != BattleTeam.Monster)
                {
                    continue;
                }
                // 보스는 가로로 긴 전용 체력바를 쓴다.
                bool isBossBar = hasBossBar && !isBossBarUsed && unit.Data.BossProfile != null;
                if (!isBossBar && index >= _enemyHeadBars.Length)
                {
                    continue;
                }
                EnemyHeadBar bar = isBossBar ? _bossHeadBar : _enemyHeadBars[index++];
                if (bar == null || bar.Root == null)
                {
                    continue;
                }
                isBossBarUsed |= isBossBar;
                int displayedHp = _battle.GetDisplayedHp(unit);
                if (bar.Hp != null)
                {
                    SetBar(bar.Hp, displayedHp, unit.Data.MaxHp);
                }
                // 배치본의 적 체력바 프리팹(EnemyHpView)이면 속성 아이콘과 채움을 함께 맞춘다.
                CK.SemesterProject.UI.Battle.EnemyHpView headView = bar.Root.GetComponent<CK.SemesterProject.UI.Battle.EnemyHpView>();
                if (headView != null)
                {
                    headView.SetElement((int)unit.CurrentElement);
                    headView.SetHp(displayedHp, unit.Data.MaxHp);
                }
                HpBarDamageTrail trail = bar.Hp != null ? bar.Hp.GetComponent<HpBarDamageTrail>() : null;
                bool trailAnimating = trail != null && trail.IsAnimating;
                // 프리팹 체력바는 채움 이미지를 따라가는 잔상을 쓴다.
                EnemyHpFillTrail fillTrail = bar.Hp == null ? EnemyHpFillTrail.Attach(headView) : null;
                trailAnimating |= fillTrail != null && fillTrail.IsAnimating;
                // 쓰러뜨린 공격이 아직 닿지 않았거나 데미지 잔상 바가 내려가는 중이면 HP 바를 유지한다.
                bool isGone = unit.IsDead && displayedHp <= 0 && !trailAnimating;
                if (isBossBar && _bossHeadBarName != null)
                {
                    _bossHeadBarName.text = unit.Data.DisplayName;
                }
                if (isGone || camera == null || !_battle.TryGetMonsterTransform(unit.InstanceId, out Transform monster))
                {
                    bar.Root.gameObject.SetActive(false);
                    continue;
                }
                Sprite background = unit.CurrentElement == BattleElement.Afterimage ? _afterimageHeadBar
                    : unit.CurrentElement == BattleElement.Imprint ? _imprintHeadBar
                    : unit.CurrentElement == BattleElement.Oblivion ? _oblivionHeadBar : null;
                if (bar.Background != null && background != null)
                {
                    bar.Background.sprite = background;
                }
                Vector3 screen = camera.WorldToScreenPoint(bar.GetWorldPosition(monster, _enemyHeadBarHeight));
                RectTransform parent = bar.Root.parent as RectTransform;
                Canvas canvas = bar.Root.GetComponentInParent<Canvas>(true);
                canvas = canvas == null ? null : canvas.rootCanvas;
                if (screen.z <= 0f || parent == null || canvas == null)
                {
                    bar.Root.gameObject.SetActive(false);
                    continue;
                }
                Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,
                    (Vector2)screen + _enemyHeadBarScreenOffset + (isBossBar ? _bossHeadBarScreenOffset : Vector2.zero),
                    uiCamera, out Vector2 local))
                {
                    bar.Root.gameObject.SetActive(false);
                    continue;
                }
                // 부모 로컬 좌표를 써서 앵커 위치의 영향을 받지 않는다.
                bar.Root.localPosition = new Vector3(local.x, local.y, 0f);
                bool isSelectedTarget = _battle.HasSelectedBattleTarget && unit.InstanceId == _battle.TargetId;
                bar.Root.localScale = Vector3.one * (isSelectedTarget ? 1.12f : 1f);
                bar.Root.gameObject.SetActive(true);
                if (isBossBar)
                {
                    BossMechanicStrip.Attach(headView != null ? headView.HpFill : null)?.Apply(unit, _battle.ExperimentRules);
                }
            }
            for (; index < _enemyHeadBars.Length; index++)
            {
                EnemyHeadBar bar = _enemyHeadBars[index];
                if (bar != null && bar.Root != null)
                {
                    bar.Root.gameObject.SetActive(false);
                }
            }
            if (hasBossBar && !isBossBarUsed)
            {
                SetActiveIfNeeded(_bossHeadBar.Root.gameObject, false);
            }
        }

        private void HideEnemyHeadBars()
        {
            if (_enemyHeadBars == null)
            {
                return;
            }
            foreach (EnemyHeadBar bar in _enemyHeadBars)
            {
                if (bar != null && bar.Root != null)
                {
                    bar.Root.gameObject.SetActive(false);
                }
            }
            if (_bossHeadBar != null && _bossHeadBar.Root != null)
            {
                SetActiveIfNeeded(_bossHeadBar.Root.gameObject, false);
            }
        }

        /// <summary>
        /// 안내 팝업이 이 컴포넌트를 꺼 둔 동안에도 전투 상태가 바뀌면(대상 지정 등) 화면을 맞춘다.
        /// 조준 표시만 뜨고 커맨드·메모리 게이지가 안 나오는 일을 막는다. 입력은 받지 않는다.
        /// </summary>
        public void RefreshWhileBlocked()
        {
            if (!enabled && gameObject.activeInHierarchy && _battle != null)
            {
                RefreshBattleIfChanged();
            }
        }

        private void RefreshBattleIfChanged()
        {
            BattleSnapshot state = _battle.Snapshot;
            if (state == null)
            {
                HideEnemyHeadBars();
                _turnOrderShown = false;
                _previousSnapshot = null;
                _previousPlayerData = null;
                _hasSkillSelection = false;
                _selectedSkill = 0;
                _isCommandPhase = true;
                _selectedCommand = 0;
                _couldChoose = false;
                _previousTargetSelected = false;
                ResetBattlePanels();
                return;
            }
            if (state != _previousSnapshot || _couldChoose != _battle.CanChooseAction
                || _previousStage != _battle.InvestmentStage || _previousTarget != _battle.TargetId
                || _previousDisplayRevision != _battle.DisplayRevision
                || _previousTargetSelected != _battle.HasSelectedBattleTarget)
            {
                RefreshBattle();
            }
        }

        private void OnDisable()
        {
            Canvas.willRenderCanvases -= UpdateEnemyHeadBars;
            Canvas.willRenderCanvases -= UpdateStrikePrompt;
            HideEnemyHeadBars();
            PlayerSessionState.Current.Changed -= RefreshField;
            UpdateTurnSlotPositions(true);
        }

        private void OnDestroy()
        {
            for (int index = 0; index < _skills.Length; index++)
            {
                _skills[index].onClick.RemoveListener(_selectActions[index]);
            }
            for (int index = 0; _targets != null && index < _targets.Length; index++)
            {
                if (_targets[index] != null)
                {
                    _targets[index].onClick.RemoveListener(_targetActions[index]);
                }
            }
            for (int index = 0; index < _commandActions.Length; index++)
            {
                if (_commands[index] != null)
                {
                    _commands[index].onClick.RemoveListener(_commandActions[index]);
                }
            }
            if (_backHintButton != null)
            {
                _backHintButton.onClick.RemoveListener(ReturnToCommands);
            }
            _sprint.onClick.RemoveListener(_movement.ToggleSprint);
            _fieldAttack.onClick.RemoveListener(InitiateFieldBattle);
            if (_execute != null)
            {
                _execute.onClick.RemoveListener(ExecuteSelectedSkill);
            }
            if (_investment != null)
            {
                _investment.onClick.RemoveListener(CycleInvestment);
            }
            foreach (BattleSkillButtonView view in _skillViews)
            {
                if (view != null && view.InvestmentButton != null)
                {
                    view.InvestmentButton.onClick.RemoveListener(CycleInvestment);
                }
            }
            if (_defend != null)
            {
                _defend.onClick.RemoveListener(_battle.Defend);
            }
            if (_mapTexture != null)
            {
                _mapTexture.Release();
                Destroy(_mapTexture);
            }
            if (_mapCamera != null)
            {
                Destroy(_mapCamera.gameObject);
            }
        }

        private void InitiateFieldBattle()
        {
            _battle.TryInitiateNearbyBattle();
        }

        private bool IsBattleMenuObject(Transform target)
        {
            return target.IsChildOf(_playerTurn.transform)
                || (_commandPanel != null && target.IsChildOf(_commandPanel.transform))
                || (_skillPanel != null && target.IsChildOf(_skillPanel.transform));
        }

        // 꺼져 있는 커맨드 버튼(배치본에서 뺀 항목)은 건너뛴다.
        private int NextCommand(int from, int direction)
        {
            int count = _commands.Length;
            for (int step = 1; step <= count; step++)
            {
                int candidate = ((from + direction * step) % count + count) % count;
                if (_commands[candidate] != null && _commands[candidate].gameObject.activeSelf)
                {
                    return candidate;
                }
            }
            return from;
        }

        private void OnCommandHovered(int index)
        {
            if (_holdsMenus || BattleWaveControls.IsPaused || !IsCommandPhase || !GameInputFocus.HasFocus || index == _selectedCommand || !_battle.CanChooseAction
                || !_battle.HasSelectedBattleTarget || index < 0 || index >= _commands.Length
                || _commands[index] == null || !_commands[index].gameObject.activeSelf)
            {
                return;
            }
            _selectedCommand = index;
            RefreshBattle();
        }

        private void OnSkillButtonHovered(int index)
        {
            if (BattleWaveControls.IsPaused || IsCommandPhase || !GameInputFocus.HasFocus || (_hasSkillSelection && index == _selectedSkill))
            {
                return;
            }
            SelectSkill(index);
        }

        // 디자이너 UI 애니메이션(UIAnimationPlayer)이 붙은 패널은 열림·닫힘 연출을 거쳐 켜고 끈다.
        internal static void SetShown(GameObject target, bool shown)
        {
            if (target == null)
            {
                return;
            }
            UIAnimationPlayer player = target.GetComponent<UIAnimationPlayer>();
            if (player == null || !player.enabled)
            {
                if (target.activeSelf != shown)
                {
                    target.SetActive(shown);
                }
                return;
            }
            if (shown)
            {
                player.Open();
            }
            else if (target.activeInHierarchy)
            {
                player.Close();
            }
            else if (target.activeSelf)
            {
                target.SetActive(false);
            }
        }

        // 전투가 끝나 부모가 꺼지는 동안 닫히던 패널은 켜진 채 남는다. 다음 전투가 그 상태로 시작하지 않게 꺼 둔다.
        private void ResetBattlePanels()
        {
            SetActiveIfNeeded(_skillDetailsPanel, false);
            SetActiveIfNeeded(_commandPanel, false);
            SetActiveIfNeeded(_backHint, false);
            foreach (GameObject item in _playerTurnOnlyObjects)
            {
                SetActiveIfNeeded(item, false);
            }
        }

        internal static void SetActiveIfNeeded(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }

        // 실행 버튼이 따로 없는 배치본에서는 이미 고른 스킬을 한 번 더 누르면 사용한다.
        private void OnSkillButtonClicked(int index)
        {
            if (BattleWaveControls.IsPaused)
            {
                return;
            }
            if (_execute == null && UsesSkillViews && !IsCommandPhase && _hasSkillSelection && index == _selectedSkill)
            {
                ExecuteSelectedSkill();
                return;
            }
            SelectSkill(index);
        }

        public void SelectSkill(int index)
        {
            if (BattleWaveControls.IsPaused || !_battle.HasSelectedBattleTarget || !_battle.CanChooseAction
                || index < 0 || index >= Mathf.Min(_battle.Skills.Count, _skills.Length))
            {
                return;
            }
            RefreshBattle();
            _selectedSkill = index;
            EnterSkillPhase(true);
            SkillSelected?.Invoke(index);
        }

        private void CycleInvestment()
        {
            if (BattleWaveControls.IsPaused)
            {
                return;
            }
            int previous = _battle.InvestmentStage;
            _battle.CycleInvestment();
            if (_battle.InvestmentStage != previous)
            {
                InvestmentCycled?.Invoke();
            }
        }

        public void MoveSkillSelection(int direction)
        {
            int count = Mathf.Min(_battle.Skills.Count, _skills.Length);
            if (!_battle.HasSelectedBattleTarget || !_battle.CanChooseAction || count == 0 || direction == 0)
            {
                return;
            }
            SelectSkill((_selectedSkill + (direction > 0 ? 1 : -1) + count) % count);
        }

        public void ExecuteSelectedSkill()
        {
            if (!BattleWaveControls.IsPaused && _battle.HasSelectedBattleTarget && _battle.CanChooseAction)
            {
                RefreshBattle();
                if (IsCommandPhase)
                {
                    EnterSkillPhase(_hasSkillSelection);
                }
                SkillUseRequested?.Invoke();
                _battle.UseSkill(_selectedSkill);
            }
        }

        public void ExecuteCommand(int index)
        {
            RefreshBattle();
            if (_holdsMenus || BattleWaveControls.IsPaused || !IsCommandPhase || !_battle.HasSelectedBattleTarget || !_battle.CanChooseAction
                || index < 0 || index >= _commands.Length || !_commands[index].interactable)
            {
                return;
            }
            _selectedCommand = index;
            switch (index)
            {
                case 0:
                    EnterSkillPhase(false);
                    break;
                case 1:
                    _battle.Defend();
                    break;
                case 2:
                    CombatantState[] enemies = _battle.Snapshot.Combatants
                        .Where(unit => unit.Data.Team == BattleTeam.Monster).ToArray();
                    int current = Array.FindIndex(enemies, unit => unit.InstanceId == _battle.TargetId);
                    for (int offset = 1; offset <= enemies.Length; offset++)
                    {
                        int next = (current + offset) % enemies.Length;
                        if (!enemies[next].IsDead)
                        {
                            _battle.SelectTarget(next);
                            break;
                        }
                    }
                    break;
                case 3:
                    EnterSkillPhase(true);
                    break;
            }
            RefreshBattle();
        }

        public void ReturnToCommands()
        {
            RefreshBattle();
            if (!HasCommandMenu || BattleWaveControls.IsPaused)
            {
                return;
            }
            _isCommandPhase = true;
            _hasSkillSelection = false;
            RefreshBattle();
        }

        internal void OpenSkillMenuForTutorial()
        {
            if (IsCommandPhase)
            {
                EnterSkillPhase(false);
            }
        }

        private void EnterSkillPhase(bool showDetails)
        {
            if (IsCommandPhase)
            {
                _skillPhaseEnteredFrame = Time.frameCount;
            }
            _isCommandPhase = false;
            _hasSkillSelection = showDetails;
            RefreshBattle();
        }

        private void RefreshField()
        {
            PlayerRuntimeState state = PlayerSessionState.Current;
            if (state.MaxHp == 0)
            {
                return;
            }
            SetBar(_fieldHp, state.Hp, state.MaxHp);
            _fieldName.text = _battle.PlayerData == null ? state.CharacterId : _battle.PlayerData.DisplayName;
            // 캐릭터 카드 아래의 HP·메모리 글자는 배치에서 뺐다. 남아 있는 씬에서만 채운다.
            if (_fieldMemory != null)
            {
                _fieldMemory.text = "HP " + state.Hp + "/" + state.MaxHp + "   메모리 " + state.Memory + "/" + state.MaxMemory;
            }
            // 배너의 층 표기(4F, 1F)는 장소 이름과 함께 LevelProgress가 정한다. 여기서 쓰면 그 값을 덮어쓴다.
        }

        private void RefreshBattle()
        {
            BattleSnapshot state = _battle.Snapshot;
            if (state == null)
            {
                return;
            }
            // 전투 시작 때 재생성되는 데이터로 같은 프레임의 재시작도 구분한다.
            if (HasCommandMenu && (!_battle.CanChooseAction || !_battle.HasSelectedBattleTarget || !_couldChoose
                || !_previousTargetSelected || _previousSnapshot == null || state.TurnId != _previousSnapshot.TurnId
                || !ReferenceEquals(_previousPlayerData, _battle.PlayerData)))
            {
                _isCommandPhase = true;
                _selectedCommand = 0;
                _hasSkillSelection = false;
            }
            _previousSnapshot = state;
            _previousPlayerData = _battle.PlayerData;
            _previousStage = _battle.InvestmentStage;
            _previousDisplayRevision = _battle.DisplayRevision;
            _previousTarget = _battle.TargetId;
            _previousTargetSelected = _battle.HasSelectedBattleTarget;
            _couldChoose = _battle.CanChooseAction;
            if (!_couldChoose || !_battle.HasSelectedBattleTarget)
            {
                _hasSkillSelection = false;
            }
            SetShown(_skillDetailsPanel, !IsCommandPhase && _hasSkillSelection && _couldChoose && _battle.HasSelectedBattleTarget);
            CombatantState player = state.Combatants.First(unit => unit.Data.Team == BattleTeam.Player);
            CombatantState[] enemies = state.Combatants.Where(unit => unit.Data.Team == BattleTeam.Monster).ToArray();
            CombatantState target = enemies.FirstOrDefault(unit => unit.InstanceId == _battle.TargetId) ?? enemies[0];
            bool isPlayerTurnShown = _couldChoose && _battle.HasSelectedBattleTarget && !_holdsMenus;
            _playerTurn.SetActive(isPlayerTurnShown);
            foreach (GameObject item in _playerTurnOnlyObjects)
            {
                SetShown(item, isPlayerTurnShown);
            }
            // 몬스터 공격이 닿기 전에는 맞기 전 HP를 보여 준다.
            int playerHp = _battle.GetDisplayedHp(player);
            if (_playerHp != null)
            {
                SetBar(_playerHp, playerHp, player.Data.MaxHp);
            }
            if (_playerMemory != null)
            {
                SetBar(_playerMemory, player.Memory, player.Data.MaxMemory);
            }
            SetFill(_playerHpFill, playerHp, player.Data.MaxHp);
            SetMemoryFill(player.Memory, player.Data.MaxMemory);
            // 스킬을 고르고 메모리를 투자하는 동안에는 이 행동에 쓰일 칸을 지우지 않고 반투명 흰색으로 덮어 미리 보여 준다.
            int memoryAfterAction = player.Memory;
            if (_couldChoose && !IsCommandPhase && _hasSkillSelection && _selectedSkill >= 0 && _selectedSkill < _battle.Skills.Count)
            {
                memoryAfterAction = Mathf.Max(0, player.Memory - _battle.Skills[_selectedSkill].MemoryCost
                    - _battle.GetInvestmentCost(_battle.InvestmentStage));
            }
            SetMemoryPreview(player.Memory, memoryAfterAction, player.Data.MaxMemory);
            SetFill(_playerRageFill, player.RageEnergy, 100);
            if (_enemyHp != null)
            {
                SetBar(_enemyHp, _battle.GetDisplayedHp(target), target.Data.MaxHp);
            }
            if (_enemyCardHp != null)
            {
                SetBar(_enemyCardHp, _battle.GetDisplayedHp(target), target.Data.MaxHp);
            }
            if (_playerVitals != null)
            {
                _playerVitals.text = "HP " + playerHp + "/" + player.Data.MaxHp + "  메모리 " + player.Memory + "/" + player.Data.MaxMemory
                    + "  폭주 " + player.RageEnergy;
            }
            if (_memoryCurrent != null)
            {
                _memoryCurrent.text = player.Memory.ToString();
            }
            if (_memoryCapacity != null)
            {
                _memoryCapacity.text = player.Data.MaxMemory.ToString();
            }
            if (_skillMemory != null)
            {
                _skillMemory.text = player.Memory.ToString();
            }
            if (_investmentStageText != null)
            {
                _investmentStageText.text = _battle.InvestmentStage.ToString();
            }
            if (_investmentStageMaxText != null)
            {
                _investmentStageMaxText.text = _investmentGlow.Length.ToString();
            }
            string element = TutorialMonster.GetElementName(target.CurrentElement);
            _enemyName.text = _enemyNameShowsElement ? target.Data.DisplayName + " [" + element + "]" : target.Data.DisplayName;
            if (_enemyCardName != null)
            {
                _enemyCardName.text = target.Data.DisplayName;
            }
            if (_enemyDetails != null)
            {
                _enemyDetails.text = element + " · HP " + _battle.GetDisplayedHp(target) + "/" + target.Data.MaxHp + "\n메모리 " + target.Memory
                    + "\n약점: " + TutorialMonster.GetElementName(BattleMath.WeaknessOf(target.CurrentElement));
            }
            if (_round != null)
            {
                _round.text = "ROUND " + state.Round.ToString("00") + "   TURN " + state.TurnId.ToString("00");
            }
            if (_turnLabel != null)
            {
                _turnLabel.text = state.TurnId.ToString("00");
            }
            SkillData selected = _battle.Skills[_selectedSkill];
            int investmentCost = _battle.GetInvestmentCost(_battle.InvestmentStage);
            if (_investmentCost != null)
            {
                _investmentCost.text = "메모리 " + player.Memory + "/" + player.Data.MaxMemory + " 비용 " + investmentCost;
            }
            bool useSkillViews = UsesSkillViews;
            BattleElement targetWeakness = BattleMath.WeaknessOf(target.CurrentElement);
            for (int index = 0; index < _investmentGlow.Length; index++)
            {
                _investmentGlow[index].SetActive(index < _battle.InvestmentStage);
                _investmentLock[index].SetActive(_battle.GetInvestmentCost(index + 1) > player.Memory);
            }
            for (int index = 0; index < _skills.Length; index++)
            {
                SkillData skill = _battle.Skills[index];
                int cost = skill.MemoryCost + investmentCost;
                _skills[index].interactable = _couldChoose;
                if (useSkillViews)
                {
                    if (index < _skillViews.Length && _skillViews[index] != null)
                    {
                        bool isWeakness = skill.Target == SkillTarget.Enemy && (int)skill.Element != 0
                            && skill.Element == targetWeakness;
                        _skillViews[index].Apply(skill.DisplayName, cost, cost <= player.Memory, _battle.IsAwakened(skill),
                            index == _selectedSkill, _battle.InvestmentStage, isWeakness);
                        _skillViews[index].SetInvestmentInteractable(_couldChoose);
                    }
                    continue;
                }
                _skillNames[index].text = skill.DisplayName;
                _skillCosts[index].text = "MEM " + cost;
                _skillImages[index].sprite = index == _selectedSkill ? _selectedSkillSprite : _normalSkill;
                RefreshSkillButtonVisuals(index, skill);
                _skillNames[index].color = index == _selectedSkill ? new Color(.04f, .12f, .2f) : Color.white;
                _skillCosts[index].color = cost > player.Memory
                    ? new Color(1f, 0.4f, 0.4f)
                    : index == _selectedSkill ? _selectedSkillCostColor : Color.cyan;
            }
            FollowInvestmentToSelectedSkill();
            if (_execute != null)
            {
                _execute.interactable = _couldChoose && _hasSkillSelection && selected.MemoryCost + _battle.GetInvestmentCost(_battle.InvestmentStage) <= player.Memory;
            }
            _canDefend = _couldChoose && _battle.GetInvestmentCost(_battle.InvestmentStage) <= player.Memory;
            if (_defend != null)
            {
                _defend.interactable = _canDefend;
            }
            if (_investment != null)
            {
                _investment.interactable = _couldChoose;
            }
            RefreshCommandMenu();
            RefreshSkillDetails(selected);
            for (int index = 0; _targets != null && index < _targets.Length; index++)
            {
                if (_targets[index] == null)
                {
                    continue;
                }
                _targets[index].gameObject.SetActive(index < enemies.Length);
                if (index < enemies.Length)
                {
                    CombatantState enemy = enemies[index];
                    _targets[index].interactable = _couldChoose && !enemy.IsDead;
                    if (_targetNames != null && index < _targetNames.Length && _targetNames[index] != null)
                    {
                        _targetNames[index].text = (enemy.InstanceId == target.InstanceId ? "▶ " : "") + (index + 1) + " "
                            + TutorialMonster.GetElementName(enemy.CurrentElement) + " " + enemy.Hp;
                    }
                }
            }
            // 쓰러뜨린 공격이 아직 화면에서 닿지 않았으면 턴 순서를 그대로 둔다.
            // 적이 실제로 쓰러지는 순간(표시 HP가 0이 되는 순간)에 한꺼번에 갱신된다.
            if (_turnOrderShown && state.Combatants.Any(unit => unit.IsDead && _battle.GetDisplayedHp(unit) > 0))
            {
                return;
            }
            bool isTurnOrderIntro = !_turnOrderShown;
            _turnOrderShown = true;
            // 속도(Memory)와 행동 순서(TurnOrder)를 기반으로 다음 차례 큐를 구성한다.
            var turnOrderUnits = new List<CombatantState>();
            Dictionary<string, CombatantState> combatantMap = state.Combatants.ToDictionary(c => c.InstanceId);

            // 1) 현재 행동 중인 유닛 (가장 앞)
            CombatantState currentActor;
            if (!string.IsNullOrEmpty(state.CurrentActorId) && combatantMap.TryGetValue(state.CurrentActorId, out currentActor) && currentActor != null && IsShownAlive(currentActor))
            {
                turnOrderUnits.Add(currentActor);
            }

            // 2) 이번 라운드에 남은 턴 순서 (TurnOrder 중 아직 행동 안 한 유닛들)
            if (state.TurnOrder != null)
            {
                foreach (string id in state.TurnOrder)
                {
                    CombatantState nextUnit;
                    if (id != state.CurrentActorId && combatantMap.TryGetValue(id, out nextUnit) && nextUnit != null && IsShownAlive(nextUnit))
                    {
                        turnOrderUnits.Add(nextUnit);
                    }
                }
            }

            // 3) 슬롯이 남으면 다음 라운드 순서 (생존 유닛들을 속도(Memory) 내림차순 정렬)로 이어서 채운다.
            var roundOrder = state.Combatants.Where(IsShownAlive)
                .OrderByDescending(c => c.Memory)
                .ThenBy(c => c.Data.Team == BattleTeam.Player ? 0 : 1)
                .ToList();

            // 슬롯은 전투에 참가 중인(생존) 유닛 수만큼만 보여준다.
            int visibleSlotCount = Mathf.Min(_turnSlots.Length, roundOrder.Count);
            int nextRoundIndex = 0;
            while (turnOrderUnits.Count < visibleSlotCount)
            {
                // 칸 수는 살아 있는 유닛 수와 같으므로, 아직 목록에 없는 유닛부터 채워 같은 유닛이 두 번 보이지 않게 한다.
                CombatantState missing = roundOrder.FirstOrDefault(unit => !turnOrderUnits.Contains(unit));
                if (missing != null)
                {
                    turnOrderUnits.Add(missing);
                    continue;
                }
                turnOrderUnits.Add(roundOrder[nextRoundIndex % roundOrder.Count]);
                nextRoundIndex++;
            }
            if (turnOrderUnits.Count > visibleSlotCount)
            {
                turnOrderUnits.RemoveRange(visibleSlotCount, turnOrderUnits.Count - visibleSlotCount);
            }

            if (_turnSlotsPlayerFirst)
            {
                // 배치본의 턴 순서 패널은 첫 칸이 플레이어 카드, 나머지 칸이 적 카드로 그려져 있다.
                // 그 구성을 그대로 쓰고, 적은 먼저 행동할 순서대로 놓는다.
                var arranged = new List<CombatantState> { player };
                foreach (CombatantState unit in turnOrderUnits)
                {
                    if (unit.Data.Team == BattleTeam.Monster && !arranged.Contains(unit))
                    {
                        arranged.Add(unit);
                    }
                }
                foreach (CombatantState unit in enemies)
                {
                    if (IsShownAlive(unit) && !arranged.Contains(unit))
                    {
                        arranged.Add(unit);
                    }
                }
                if (arranged.Count > _turnSlots.Length)
                {
                    arranged.RemoveRange(_turnSlots.Length, arranged.Count - _turnSlots.Length);
                }
                turnOrderUnits = arranged;
            }

            // 차례가 넘어가 순서가 달라지면, 자리가 바뀐 칸만 예전 자리에서 새 자리로 미끄러진다.
            // 목록에 없던 유닛은 한 칸 아래에서 나타나며 들어온다. 자리가 그대로인 칸은 움직이지 않는다
            // (적이 쓰러져 맨 아래 칸만 사라질 때 전체가 다시 움직이지 않게).
            bool isTurnOrderShift = !isTurnOrderIntro && _turnSlotShiftSeconds > 0f && isActiveAndEnabled
                && !turnOrderUnits.Select(unit => unit.InstanceId).SequenceEqual(_previousTurnOrder);
            var previousTurnOrder = new List<string>(_previousTurnOrder);
            _previousTurnOrder.Clear();
            _previousTurnOrder.AddRange(turnOrderUnits.Select(unit => unit.InstanceId));
            int shiftOrder = 0;
            Vector2 shiftOffset = new Vector2(0f, -110f);
            if (_turnSlots.Length > 1 && _turnSlots[0] != null && _turnSlots[1] != null
                && _turnSlots[0].TryGetDesignPosition(out Vector2 firstSlot) && _turnSlots[1].TryGetDesignPosition(out Vector2 secondSlot))
            {
                shiftOffset = secondSlot - firstSlot;
            }

            for (int index = 0; index < _turnSlots.Length; index++)
            {
                TurnSlot slot = _turnSlots[index];
                if (slot == null)
                {
                    continue;
                }
                CombatantState unit = index < turnOrderUnits.Count ? turnOrderUnits[index] : null;
                bool highlighted = index == 0 && unit != null;
                if (slot.Root != null)
                {
                    slot.Root.SetActive(unit != null);
                }
                slot.SetPositionOffset(highlighted ? _turnSlotActiveOffset : Vector2.zero, _turnSlotMoveSeconds);
                if (unit == null || !isActiveAndEnabled)
                {
                    slot.UpdatePosition(_turnSlotMoveSeconds, true);
                }
                slot.SetBaseAlpha(unit != null && unit.IsDead ? _deadTurnSlotAlpha : 1f);
                if (isTurnOrderIntro && unit != null && isActiveAndEnabled)
                {
                    // 전투가 시작되면 위 칸부터 차례로 나타난다.
                    slot.BeginIntro(index * _turnSlotIntroStep);
                }
                else if (isTurnOrderShift && unit != null)
                {
                    int previousIndex = previousTurnOrder.IndexOf(unit.InstanceId);
                    if (previousIndex != index)
                    {
                        Vector2 from = shiftOffset;
                        // 행동을 마치고 뒤로 간 유닛은 위아래로 엇갈려 지나가지 않고, 새로 줄을 서듯 아래에서 나타난다.
                        bool isNew = previousIndex < index || previousIndex >= _turnSlots.Length || _turnSlots[previousIndex] == null;
                        if (!isNew && slot.TryGetDesignPosition(out Vector2 here)
                            && _turnSlots[previousIndex].TryGetDesignPosition(out Vector2 there))
                        {
                            from = there - here;
                        }
                        slot.BeginShift(from, _turnSlotShiftSeconds, shiftOrder++ * _turnSlotShiftStep, isNew);
                    }
                }
                if (slot.Highlight != null)
                {
                    slot.Highlight.SetActive(highlighted);
                }
                if (unit != null)
                {
                    if (slot.Name != null)
                    {
                        slot.Name.text = (index + 1).ToString("00");
                        slot.Name.color = highlighted ? _turnHighlightColor : _turnNormalColor;
                        slot.Name.fontSize = highlighted ? _turnHighlightFontSize : _turnNormalFontSize;
                    }
                    if (slot.Hp != null)
                    {
                        SetBar(slot.Hp, _battle.GetDisplayedHp(unit), unit.Data.MaxHp);
                    }
                    SetFill(slot.HpFill, _battle.GetDisplayedHp(unit), unit.Data.MaxHp);
                    bool isPlayerUnit = unit.Data.Team == BattleTeam.Player;
                    if (slot.HpFill != null)
                    {
                        // 플레이어는 파란 바, 적은 빨간 바(칸 위치와 상관없이 유닛을 따라간다).
                        // 첫 칸과 목록 칸은 바 폭이 달라서 칸에 맞게 그린 그림을 쓴다.
                        Sprite bar;
                        if (index == 0)
                        {
                            bar = isPlayerUnit ? _turnHpPlayerBar : (_turnHpEnemyBarCurrent != null ? _turnHpEnemyBarCurrent : _turnHpEnemyBar);
                        }
                        else
                        {
                            bar = isPlayerUnit ? (_turnHpPlayerBarList != null ? _turnHpPlayerBarList : _turnHpPlayerBar) : _turnHpEnemyBar;
                        }
                        if (bar != null)
                        {
                            slot.HpFill.sprite = bar;
                        }
                    }
                    slot.SetFrame(_turnCurrentFramePlain, index == 0 && !isPlayerUnit);
                    if (slot.Portrait != null)
                    {
                        Sprite portrait = GetTurnPortrait(unit, unit.Data.Team == BattleTeam.Player, index == 0);
                        slot.Portrait.sprite = portrait;
                        slot.Portrait.enabled = portrait != null;
                    }
                }
            }
        }

        private void FollowInvestmentToSelectedSkill()
        {
            if (!_investmentFollowsSelectedSkill || _investment == null || _skills == null
                || _selectedSkill < 0 || _selectedSkill >= _skills.Length || _skills[_selectedSkill] == null)
            {
                return;
            }
            RectTransform panel = _investment.transform as RectTransform;
            RectTransform target = _skills[_selectedSkill].transform as RectTransform;
            if (panel == null || target == null)
            {
                return;
            }
            // 같은 부모에서는 UI 기준점과 크기도 맞춘다.
            if (panel.parent == target.parent)
            {
                panel.anchorMin = target.anchorMin;
                panel.anchorMax = target.anchorMax;
                panel.pivot = target.pivot;
                panel.anchoredPosition = target.anchoredPosition;
                panel.sizeDelta = target.sizeDelta;
                panel.localRotation = target.localRotation;
            }
            else
            {
                panel.position = target.position;
                panel.rotation = target.rotation;
            }
            panel.localScale = target.localScale;
            if (panel.parent != null && panel.GetSiblingIndex() != panel.parent.childCount - 1)
            {
                panel.SetAsLastSibling();
            }
        }

        private void RefreshCommandMenu()
        {
            bool hasMenu = HasCommandMenu;
            if (_commandPanel != null)
            {
                // 배치본에서는 커맨드 묶음이 플레이어 턴 오브젝트의 자식이 아니라서 직접 숨긴다.
                SetShown(_commandPanel, IsCommandPhase && _couldChoose && _battle.HasSelectedBattleTarget && !_holdsMenus);
            }
            if (_skillPanel != null)
            {
                _skillPanel.SetActive(!IsCommandPhase);
            }
            if (_defend != null)
            {
                _defend.gameObject.SetActive(!hasMenu);
            }
            if (!hasMenu)
            {
                return;
            }
            if (!_holdsMenus)
            {
                SetShown(_backHint, !IsCommandPhase);
            }
            if (_skillNavigationHint != null)
            {
                _skillNavigationHint.text = IsCommandPhase
                    ? "W / S 행동 선택   ·   Enter 확인"
                    : "W / S 행동 선택   ·   Enter 확인   ·   A 메모리 투자   ·   Esc 뒤로";
            }
            for (int index = 0; index < _commands.Length; index++)
            {
                _commands[index].interactable = _couldChoose && _battle.HasSelectedBattleTarget
                    && (index != 1 || _canDefend);
                if (UsesCommandStates)
                {
                    bool isSelected = index == _selectedCommand;
                    if (index < _commandNormalStates.Length && _commandNormalStates[index] != null)
                    {
                        _commandNormalStates[index].SetActive(!isSelected);
                    }
                    if (_commandSelectedStates[index] != null)
                    {
                        _commandSelectedStates[index].SetActive(isSelected);
                    }
                    continue;
                }
                _commandImages[index].sprite = index == _selectedCommand ? _selectedCommandSprite : _normalCommand;
                _commandLabels[index].color = index == _selectedCommand ? new Color(.04f, .12f, .2f) : Color.white;
                float scale = index == _selectedCommand ? _selectedCommandScale : _normalCommandScale;
                _commands[index].transform.localScale = Vector3.one * scale;
            }
        }

        private void RefreshSkillDetails(SkillData skill)
        {
            RefreshSkillPanel(skill);
            _skillName.text = skill.DisplayName;
            if (_skillType != null)
            {
                _skillType.text = "속성 : " + TutorialMonster.GetElementName(skill.Element);
            }
            if (_skillDescription != null)
            {
                _skillDescription.text = (skill.Target == SkillTarget.Enemy
                    ? "적 1명에게 " + TutorialMonster.GetElementName(skill.Element) + " 속성으로 공격합니다."
                    : "대상: " + skill.Target)
                    + "\n기본 메모리 " + skill.MemoryCost + " · 투자 비용 " + _battle.GetInvestmentCost(_battle.InvestmentStage);
            }
            if (_skillPower != null)
            {
                _skillPower.text = skill.Power.ToString();
            }
            if (_skillMemoryCost != null)
            {
                _skillMemoryCost.text = (skill.MemoryCost + _battle.GetInvestmentCost(_battle.InvestmentStage)).ToString();
            }
            if (_skillRage != null)
            {
                _skillRage.text = skill.RageCost > 0 ? "-" + skill.RageCost : "+" + skill.RageGain;
            }
            if (_skillRange != null)
            {
                _skillRange.text = skill.IsAreaOfEffect ? "전체" : "단일";
            }
            if (_skillElement != null)
            {
                _skillElement.text = TutorialMonster.GetElementName(skill.Element);
            }
            if (_skillTarget != null)
            {
                _skillTarget.text = skill.Target == SkillTarget.Enemy ? "적 1명" : skill.Target.ToString();
            }
        }

        private void RefreshSkillButtonVisuals(int index, SkillData skill)
        {
            Sprite icon = GetSkillSprite(skill, null, _afterimageSkillIcon, _imprintSkillIcon,
                _oblivionSkillIcon, _specialSkillIcon, _ultimateSkillIcon);
            if (icon != null && index < _skillIcons.Length && _skillIcons[index] != null)
            {
                _skillIcons[index].sprite = icon;
            }
            // 별 1개는 각성 전, 별 3개는 각성 후. 특수·궁극기는 각성이 없어 1개.
            int starsOn = _battle.IsAwakened(skill) ? 3 : 1;
            bool selected = index == _selectedSkill;
            for (int star = 0; star < _skillStars[index].Length; star++)
            {
                UnityEngine.UI.Image image = _skillStars[index][star];
                Sprite sprite = selected
                    ? (star < starsOn ? _selectedStarOn : _selectedStarOff)
                    : (star < starsOn ? _normalStarOn : _normalStarOff);
                if (image != null && sprite != null)
                {
                    image.sprite = sprite;
                    image.SetNativeSize();
                }
            }
            if (_skillLevels[index] != null)
            {
                _skillLevels[index].text = _battle.IsAwakened(skill) ? "Lv.2" : "Lv.1";
            }
        }

        private void RefreshSkillPanel(SkillData skill)
        {
            UnityEngine.UI.Image image = _skillDetailsPanel != null
                ? _skillDetailsPanel.GetComponent<UnityEngine.UI.Image>() : null;
            if (image == null)
            {
                return;
            }
            Sprite sprite = GetSkillSprite(skill, _skillPanelDefault, _skillPanelAfterimage, _skillPanelImprint,
                _skillPanelOblivion, _skillPanelSpecial, _skillPanelUltimate);
            // 전용 배경이 없으면 기본형, 기본형도 없으면 현재 그림을 유지한다.
            if (sprite == null)
            {
                sprite = _skillPanelDefault;
            }
            if (sprite != null)
            {
                image.sprite = sprite;
            }
        }

        private Sprite GetSkillSprite(SkillData skill, Sprite defaultSprite, Sprite afterimage, Sprite imprint,
            Sprite oblivion, Sprite special, Sprite ultimate)
        {
            if (_ultimateSkillIds != null && _ultimateSkillIds.Contains(skill.Id))
            {
                return ultimate;
            }
            if (_specialSkillIds != null && _specialSkillIds.Contains(skill.Id))
            {
                return special;
            }
            switch (skill.Element)
            {
                case BattleElement.Afterimage:
                    return afterimage;
                case BattleElement.Imprint:
                    return imprint;
                case BattleElement.Oblivion:
                    return oblivion;
                default:
                    return defaultSprite;
            }
        }

        // 채움(Filled) 이미지로 만든 바. 배치본 구조를 건드리지 않고 값만 넣는다.
        private static void SetFill(Image fill, int value, int maximum)
        {
            if (fill != null)
            {
                fill.fillAmount = maximum > 0 ? Mathf.Clamp01((float)value / maximum) : 0f;
            }
        }

        // 메모리 게이지는 칸 단위로만 줄어든다. 쓰다 만 칸은 남겨 두고, 한 칸 분량을 다 쓰면 위에서부터 사라진다.
        private void SetMemoryFill(int value, int maximum)
        {
            if (_playerMemoryFill == null)
            {
                return;
            }
            _playerMemoryFill.fillAmount = GetMemoryFillAmount(value, maximum);
        }

        private float GetMemoryFillAmount(int value, int maximum)
        {
            if (maximum <= 0)
            {
                return 0f;
            }
            if (_memoryCellCount <= 0)
            {
                return Mathf.Clamp01((float)value / maximum);
            }
            int cells = Mathf.Clamp(Mathf.CeilToInt((float)value * _memoryCellCount / maximum), 0, _memoryCellCount);
            return cells <= 0 ? 0f
                : cells >= _memoryCellCount ? 1f
                : Mathf.Clamp01(_memoryFirstCellFill + (cells - 1) * _memoryCellStep);
        }

        // 쓰일 칸만 하얗게 보이도록 게이지 위에 두 장을 겹친다: 현재 메모리만큼의 흰 덮개, 그 위에 쓰고 남을 만큼의 원래 그림.
        private void SetMemoryPreview(int current, int afterAction, int maximum)
        {
            if (_playerMemoryFill == null)
            {
                return;
            }
            float currentFill = GetMemoryFillAmount(current, maximum);
            float afterFill = GetMemoryFillAmount(afterAction, maximum);
            bool isShown = afterAction < current && afterFill < currentFill;
            if (isShown && _memoryPreviewHighlight == null)
            {
                _memoryPreviewHighlight = CreateMemoryPreviewLayer("Memory Preview Highlight", 1);
                Material white = Resources.Load<Material>("UISolidColor");
                if (white != null)
                {
                    _memoryPreviewHighlight.material = white;
                }
                _memoryPreviewRemaining = CreateMemoryPreviewLayer("Memory Preview Remaining", 2);
            }
            if (_memoryPreviewHighlight == null)
            {
                return;
            }
            _memoryPreviewHighlight.enabled = isShown;
            _memoryPreviewRemaining.enabled = isShown;
            if (isShown)
            {
                _memoryPreviewHighlight.color = _memoryPreviewColor;
                _memoryPreviewHighlight.fillAmount = currentFill;
                _memoryPreviewRemaining.color = _playerMemoryFill.color;
                _memoryPreviewRemaining.fillAmount = afterFill;
            }
        }

        private Image CreateMemoryPreviewLayer(string layerName, int siblingOffset)
        {
            Image source = _playerMemoryFill;
            var layerObject = new GameObject(layerName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            layerObject.layer = source.gameObject.layer;
            RectTransform from = source.rectTransform;
            RectTransform rect = (RectTransform)layerObject.transform;
            rect.SetParent(from.parent, false);
            rect.SetSiblingIndex(from.GetSiblingIndex() + siblingOffset);
            rect.anchorMin = from.anchorMin;
            rect.anchorMax = from.anchorMax;
            rect.pivot = from.pivot;
            rect.anchoredPosition = from.anchoredPosition;
            rect.sizeDelta = from.sizeDelta;
            rect.localRotation = from.localRotation;
            rect.localScale = from.localScale;
            Image layer = layerObject.GetComponent<Image>();
            layer.raycastTarget = false;
            layer.sprite = source.sprite;
            layer.material = source.material;
            layer.type = source.type;
            layer.fillMethod = source.fillMethod;
            layer.fillOrigin = source.fillOrigin;
            layer.fillClockwise = source.fillClockwise;
            layer.preserveAspect = source.preserveAspect;
            layer.enabled = false;
            return layer;
        }

        private static void SetBar(Slider bar, int value, int maximum)
        {
            bar.minValue = 0;
            bar.maxValue = maximum;
            bar.SetValueWithoutNotify(value);
        }
    }
}
