using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 플레이어가 갈 수 없거나 한참 걸리는 곳의 배경·조명·몹을 꺼 둔다. 플레이/빌드에서만 동작하고 씬 파일은 바꾸지 않는다.
    ///
    /// 구역(맵 구조 기준)
    ///   위층   : 시작 방 ~ 엘리베이터 위 (높이 90 이상)
    ///   아래층 : 엘리베이터 아래 ~ 복도 ~ 거실 ~ 보스방
    ///   전투장 : 전투가 시작되면 순간이동하는 별도 공간 (x -120 보다 오른쪽)
    /// 플레이어나 카메라가 있는 구역만 쓴다. 엘리베이터를 타고 내려가는 동안은 위층과 아래층을 둘 다 쓴다.
    ///
    /// 구역 안에서도 한꺼번에 켜지 않는다. 배경을 16m 칸으로 나눠서, 플레이어 바로 주변 칸과 "실제로 보이는" 칸만 켠다.
    /// 보이는지는 카메라에서 칸으로 광선을 쏴서 판단한다. 벽에 막히면 안 보이는 것이고(옆방은 꺼진다),
    /// 긴 복도 끝처럼 막힌 것이 없으면 멀어도 보이는 것이다(켜 둔다).
    /// 플레이어가 앞으로 가면 앞 칸이 켜지고 뒤 칸이 꺼지며, 되돌아오면 반대로 된다.
    ///   조명 : 빛이 닿는 범위가 "주변 칸 또는 보이는 칸"에 걸칠 때만 켠다.
    ///   배경 : 주변 칸 / 보이는 칸 / 켜진 조명과 그 빛을 받는 칸 "사이"에 있는 칸(그림자가 달라지지 않게)만 켠다.
    /// 배경 메쉬와 조명 기구 메쉬, 조명을 다룬다. 실제로 움직인 메쉬(문, 엘리베이터)는 자동으로 빼고,
    /// 충돌체·스크립트·햇빛 가리개는 건드리지 않는다.
    ///
    /// 되돌아갈 수 없는 지점(보스존 입구 체크포인트)을 지나면, 그 뒤쪽은 화면에 실제로 보이는 것만 남기고 전부 끈다.
    /// 몹은 걸어가는 길 길이로 판단해 "모습과 애니메이션"만 끈다. 게임 로직이 몹의 활성 상태를
    /// "처치됨"으로 읽기 때문에 게임오브젝트 자체는 끄지 않는다.
    ///
    /// 끄려면 AutoCreate 를 false 로 바꾸거나, 플레이 중에 FarAreaCuller.Instance.enabled = false.
    /// </summary>
    [DefaultExecutionOrder(9000)]
    public sealed class FarAreaCuller : MonoBehaviour
    {
        public const bool AutoCreate = true;

        public static FarAreaCuller Instance { get; private set; }

        [Header("구역 경계")]
        public float upperMinY = 90f;
        public float battleMinX = -120f;
        [Tooltip("플레이어가 이 높이보다 위에 있으면 위층을 켜 둔다(엘리베이터로 내려가는 동안 포함).")]
        public float upperKeepAbovePlayerY = 45f;
        [Tooltip("플레이어가 이 높이보다 아래로 내려오면 아래층을 켠다(엘리베이터가 출발한 직후).")]
        public float lowerShowBelowPlayerY = 103f;

        [Header("칸(배경·조명)")]
        [Tooltip("배경을 나누는 칸의 크기(m).")]
        public float cellSize = 10f;
        [Tooltip("플레이어에서 이 거리 안의 칸과 조명은 화면 밖이어도 켜 둔다.")]
        public float nearRadius = 12f;
        [Tooltip("화면 안에 있어도 카메라에서 이보다 먼 칸은 끈다.")]
        public float viewDistance = 150f;
        [Tooltip("필요 없어진 뒤 이 시간(초)이 지나면 끈다. 경계에서 깜빡거리지 않게 한다.")]
        public float offDelay = 0.5f;
        [Tooltip("칸 하나에 프레임마다 쏘는 광선 수. 많을수록 좁은 틈으로 보이는 곳을 빨리 찾는다.")]
        public int raysPerCell = 4;
        [Tooltip("한 번 보인 칸은 이 시간(초) 동안 보이는 것으로 친다.")]
        public float visibleHold = 2.5f;
        [Tooltip("카메라에서 이 거리 안은 카메라가 어느 쪽을 보든 가려졌는지만 따진다. 제자리에서 카메라만 돌릴 때 조명·배경·몹이 뒤늦게 켜지지 않는다(화면 밖의 것은 Unity가 어차피 안 그린다).")]
        public float omniRadius = 45f;
        [Tooltip("한 프레임에 새로 켜는 배경 메쉬 수의 한도. 한꺼번에 켜면 프레임이 끊긴다. 보이는 칸은 한도와 상관없이 바로 켠다.")]
        public int renderersOnPerFrame = 60; // (지금은 쓰지 않는다. cellsOnPerFrame 을 쓴다.)
        [Tooltip("한 프레임에 새로 켜는 칸 수. 가까운 칸, 보이는 칸, 미리 켜 두는 칸 순서로 하나씩 켠다.")]
        public int cellsOnPerFrame = 8;
        [Tooltip("화면 가장자리 바깥으로 이만큼(도) 더 넓게 보고 미리 켜 둔다. 카메라를 돌릴 때 벽이 늦게 나타나 검게 뚫려 보이는 것을 막는다.")]
        public float viewMarginDegrees = 25f;
        [Tooltip("한 프레임에 끄는 칸 수.")]
        public int cellsOffPerFrame = 100000; // 끄는 것은 한 번에 끈다(끄는 것은 프레임이 끊기지 않는다).
        [Tooltip("몹은 한 번에 한 마리씩, 이 시간(초) 간격으로 나타난다.")]
        public float mobShowInterval = 0.15f;
        [Tooltip("한 프레임에 새로 켜는 조명 수의 한도(켜질 때 그림자를 새로 그리므로). 보이는 곳에 닿는 조명은 바로 켠다.")]
        public int lightsOnPerFrame = 6;
        [Tooltip("플레이어에서 이 거리 안의 칸과 조명은 보이기 전에 미리, 조금씩 켜 둔다.")]
        public float warmRadius = 22f;

        [Header("되돌아갈 수 없는 지점")]
        [Tooltip("이 이름의 오브젝트에 플레이어가 닿으면 지나온 쪽을 끈다.")]
        public string gateObjectName = "Zone06_Entry_Checkpoint";
        [Tooltip("지점에서 이 거리(m)보다 더 뒤쪽(-X 방향)을 끈다.")]
        public float gateBehindMargin = 20f;
        public bool passedGate;

        [Header("몹")]
        [Tooltip("걸어가는 길이 이보다 짧으면 몹을 보인다.")]
        public float mobShowPath = 25f;
        [Tooltip("걸어가는 길이 이보다 길면 몹을 숨긴다.")]
        public float mobHidePath = 32f;
        [Tooltip("직선거리가 이보다 가까우면 길과 상관없이 보인다.")]
        public float mobAlwaysNear = 15f;
        [Tooltip("화면 안에 있고, 벽에 가리지 않고, 직선거리가 이보다 가까우면 보인다.")]
        public float mobVisibleFar = 150f;
        public int mobsPerTick = 8;

        [Header("상태(읽기 전용)")]
        public bool upperOn = true;
        public bool lowerOn = true;
        public bool battleOn = true;
        public int mobCount;
        public int hiddenMobs;
        public int cellCount;
        public int cellsOn;
        public int lightCount;
        public int lightsOn;
        public int raysLastFrame;

        private const int RegionUpper = 0;
        private const int RegionLower = 1;
        private const int RegionBattle = 2;
        private const float TickSeconds = 0.1f;
        private const uint SunCoverLayer = 128;     // 햇빛 가리개가 쓰는 렌더링 레이어. 끄면 캐릭터에 햇빛이 샌다.

        private sealed class Cell
        {
            public int region;
            public bool on = true;
            public bool near;
            public bool warm;
            public float offSince;
            public bool seen;
            public bool want;
            public int priority;
            public float visibleUntil;
            public int firstRay = -1;   // 이번 프레임에 이 칸으로 쏜 광선이 _cellRays 의 몇 번부터인가. 안 쐈으면 -1.
            public Vector3 seenPoint;   // 지난번에 보였던 점. 아무 점이나 찍기 전에 먼저 다시 확인한다.
            public bool hasSeenPoint;
            public float lastWanted;
            public bool shadow;         // 켜진 조명과 그 빛을 받는 곳 사이에 있다(이번 프레임).
            public Bounds bounds;
            public Vector3 min;         // bounds.min, bounds.max. 매 프레임 많이 비교하므로 따로 둔다.
            public Vector3 max;
            public readonly List<Renderer> renderers = new List<Renderer>();
            public readonly List<Vector3> positions = new List<Vector3>();
            public readonly List<Renderer> offRenderers = new List<Renderer>();
        }

        private sealed class Lamp
        {
            public Light light;
            public int region;
            public bool on = true;
            public bool offByMe;
            public float lastWanted;
            public float visibleUntil;
            // 카메라에서 보이는 것으로 확인된, 이 조명이 비추는 점들(최근 것 몇 개).
            public readonly Vector3[] points = new Vector3[8];
            public readonly float[] pointTimes = { -100f, -100f, -100f, -100f, -100f, -100f, -100f, -100f };
            public int pointCursor;
            public int recheck = -1;    // 이번 프레임에 다시 확인하는 점(points 의 번호). 없으면 -1.
            public int recheckFrom;     // 다시 확인할 점을 찾기 시작하는 번호. 안 보이게 되면 다음 점으로 넘어간다.
            // 빛 범위에 걸치는 칸. 조명도 칸도 거의 움직이지 않으므로, 위치나 범위가 바뀐 조명만 다시 만든다.
            public readonly List<Cell> reach = new List<Cell>();
            public Vector3 reachPosition;
            public float reachRange = -1f;
            public int rayFrame = -1;   // 마지막으로 광선이 필요했던 프레임. 바로 다음 프레임에도 필요할 것으로 보고 묶음에 미리 넣는다.
            public int firstProbe = -1; // 이번 프레임에 미리 쏜 것이 _lampProbes 의 몇 번부터인가. 안 쐈으면 -1.
        }

        // 조명이 비추는 점 하나가 카메라에서 보이는지 묶음으로 확인하는 광선 두 개.
        private struct LampProbe
        {
            public Vector3 target;
            public int cameraRay;       // 카메라 → 점
            public int lampRay;         // 조명 → 점
        }

        // 닫혀 있는 동안 시야를 막는 문.
        private sealed class Door
        {
            public Component component;
            public System.Reflection.PropertyInfo isOpen;
            public Transform transform;
            public Vector3 centerOffset;
            public Vector3 size;
        }

        private sealed class Mob
        {
            public Transform transform;
            public Renderer[] renderers;
            public Animator[] animators;
            public AnimatorCullingMode[] cullingModes;
            public readonly List<Renderer> offRenderers = new List<Renderer>();
            public bool hidden;
            public float visibleUntil;
            public int firstRay = -1;   // 이번 프레임에 이 몹으로 쏜 광선이 _mobRays 의 몇 번부터인가. 안 쐈으면 -1.
            public float walk = -2f;
        }

        private readonly bool[] _regionOn = { true, true, true };
        private readonly List<Cell> _cells = new List<Cell>();
        private readonly Dictionary<long, Cell> _cellByKey = new Dictionary<long, Cell>();
        private readonly List<Lamp> _lamps = new List<Lamp>();
        private Transform _gate;
        private Bounds _gateBounds;
        private float _gateLimitX = float.NegativeInfinity;
        private float _nextMobShow;
        private Transform _backgroundRoot;
        // 씬의 LightDistanceCuller 는 카메라 거리만 보고 조명을 켜고 꺼서 이 컬러와 싸운다. 이 컬러가 도는 동안 꺼 둔다.
        private readonly List<Behaviour> _pausedLightCullers = new List<Behaviour>();
        private int _rayMask = ~0;
        private readonly List<Door> _doors = new List<Door>();
        private readonly List<Bounds> _closedDoors = new List<Bounds>();
        [Tooltip("조명 하나가 실제로 보이는지 확인할 때 한 프레임에 쏘는 선의 수.")]
        public int raysPerLamp = 3;
        [Tooltip("조명이 비추는 곳 중 보이는 부분이 지금 화면 방향에 있을 때만 켠다. 끄면 카메라 방향과 상관없이 켠다.")]
        public bool viewDependentLamps = false; // 이 맵에서는 이득이 없고 카메라를 돌릴 때 조명이 바뀌어 보여서 꺼 둔다.
        [Tooltip("닫힌 문 너머는 안 보이는 것으로 친다.")]
        public bool closedDoorsBlockView = true;
        public int closedDoorCount;
        [Tooltip("아래층: 플레이어가 있는 구역마다 꺼 둘 조명 구역을 고정 표로 정한다(보이는지 계산과 상관없이 끈다).")]
        public bool fixedZoneRules = true;
        [Tooltip("푸시바 문([3-2c]) 앞 이 거리 안에 오면 문이 닫혀 있어도 홀 조명을 미리 켜 둔다. 문을 여는 순간 홀이 이미 밝아야 한다.")]
        public float hallDoorWarmDistance = 12f;
        [Tooltip("캡슐방(엘리베이터 아래 복도 ~ 푸시바 문 앞)에서만 조명 그림자를 저장해 두고 쓴다. 다른 곳은 실시간 그림자.")]
        public bool cacheInCapsuleRoom = false;
        public bool cacheActive;
        [Tooltip("씬의 ===구역=== 아래 지점을 기준으로 조명을 켜고 끈다. 켜면 아래층·위층 조명은 이 표만 따른다.")]
        public bool markerRules = true;
        [Tooltip("지점에 이 거리(수평) 안으로 들어오면 그 지점에 도착한 것으로 본다.")]
        public float markerRadius = 6f;
        [Tooltip("한 프레임에 새로 켜는 조명 수(순차 점등).")]
        public int stageLightsOnPerFrame = 2;
        public string stageName = "";
        [Tooltip("지점 표에서 꺼진 조명도 그 빛이 카메라에 닿으면 켠다.")]
        public bool stageVisibleLamps = true;
        public int stageVisibleOn;
        [Tooltip("엘리베이터 안에서 이 높이 아래로 내려가면 출발한 것으로 보고 위층 조명을 끈다.")]
        public float elevatorLeaveY = 103.5f;
        [Tooltip("모퉁이 너머로 미리 켜 두는 거리.")]
        public float pathAheadPastCorner = 32f;
        [Tooltip("모퉁이 이 거리 앞부터 다음 직선 구간을 통째로 켠다.")]
        public float pathCornerLead = 14f;
        public string playerZone = "";
        public int zoneForcedOff;
        private Door _hallDoor;
        public int lampRaysLastFrame;
        private System.Random _random = new System.Random(1234);

        // 보이는지 판단하는 광선은 프레임마다 수백 개다. 하나씩 쏘면 메인 스레드가 오래 걸리므로, 이번 프레임에 필요한 것을
        // 모아 작업 스레드에서 한꺼번에 쏘고 같은 프레임 안에서 결과를 쓴다(판단이 늦어지지 않는다).
        private sealed class RayBatch
        {
            private NativeArray<RaycastCommand> _commands;
            private NativeArray<RaycastHit> _hits;
            private JobHandle _job;
            private int _count;

            public void Clear()
            {
                _count = 0;
            }

            public int Add(Vector3 origin, Vector3 direction, float distance, int mask)
            {
                if (_count == _commands.Length)
                {
                    int size = Mathf.Max(512, _count * 2);
                    var commands = new NativeArray<RaycastCommand>(size, Allocator.Persistent);
                    if (_commands.IsCreated)
                    {
                        NativeArray<RaycastCommand>.Copy(_commands, commands, _count);
                    }
                    Release();
                    _commands = commands;
                    _hits = new NativeArray<RaycastHit>(size, Allocator.Persistent);
                }
                _commands[_count] = new RaycastCommand(origin, direction,
                    new QueryParameters(mask, false, QueryTriggerInteraction.Ignore, Physics.queriesHitBackfaces), distance);
                return _count++;
            }

            public void Cast()
            {
                if (_count > 0)
                {
                    _job = RaycastCommand.ScheduleBatch(_commands.GetSubArray(0, _count), _hits.GetSubArray(0, _count), 16);
                    JobHandle.ScheduleBatchedJobs();
                }
            }

            public void Wait()
            {
                _job.Complete();
            }

            public RaycastHit Hit(int index)
            {
                return _hits[index];
            }

            public RaycastCommand Command(int index)
            {
                return _commands[index];
            }

            public void Release()
            {
                _job.Complete();
                if (_commands.IsCreated)
                {
                    _commands.Dispose();
                    _hits.Dispose();
                    // 해제해도 길이는 그대로 남으므로 비워 둔다(다시 켰을 때 해제된 배열에 쓰지 않게).
                    _commands = default;
                    _hits = default;
                }
            }
        }

        private const int RayClear = -1;    // 쏘지 않아도 안 막힌 것이 확실한 광선
        private const int RayBlocked = -2;  // 쏘지 않아도 막힌 것이 확실한 광선(닫힌 문)
        private const int RayPair = 1 << 30; // 플레이어를 지나느라 둘로 나눠 쏜 광선. 바로 다음 번호가 나머지 절반이다.
        private const int MobRays = 3;
        private readonly RayBatch _cellBatch = new RayBatch();
        private readonly RayBatch _lampBatch = new RayBatch();  // 조명과 몹
        private readonly List<int> _cellRays = new List<int>();
        private readonly List<Vector3> _cellTargets = new List<Vector3>();
        private readonly List<int> _mobRays = new List<int>();
        private readonly List<LampProbe> _lampProbes = new List<LampProbe>();
        private Collider _playerCollider;
        private Bounds _playerBounds;
        // 맞은 콜라이더가 배경인지는 부모를 거슬러 올라가야 알 수 있어서 기억해 둔다. 부모가 바뀔 수 있으므로 1초마다 비운다.
        private readonly Dictionary<EntityId, bool> _isBackground = new Dictionary<EntityId, bool>();
        private float _nextBackgroundClear;

        private readonly List<Mob> _mobs = new List<Mob>();
        private readonly Plane[] _planes = new Plane[6];
        private NavMeshPath _path;
        private Transform _player;
        private float _nextTick;
        private float _buildAt = -1f;
        private bool _built;
        private int _mobCursor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!AutoCreate || Instance != null)
            {
                return;
            }
            var go = new GameObject("FarAreaCuller");
            DontDestroyOnLoad(go);
            go.AddComponent<FarAreaCuller>();
        }

        private void OnEnable()
        {
            Instance = this;
            _path = new NavMeshPath();
            SceneManager.sceneLoaded += OnSceneLoaded;
            // 정적 배칭과 각 오브젝트의 Awake/Start 가 끝난 뒤에 목록을 만든다.
            _buildAt = Time.unscaledTime + 1f;
        }

        // 캡슐방 구간에서만 그림자 캐시를 켠다. 구역 사이 빈 곳에서는 직전 상태를 유지한다.
        private void UpdateZoneCache(Vector3 playerPosition)
        {
            if (!cacheInCapsuleRoom)
            {
                LampShadowCache.SetZoneActive(false);
                cacheActive = false;
                return;
            }
            int zone = PlayerZone(playerPosition);
            if (zone == ZoneElv || zone == ZoneN || zone == ZoneW || zone == ZoneS)
            {
                LampShadowCache.SetZoneActive(true);
            }
            else if (zone == ZoneHall || zone == ZoneEast || zone == ZoneFar
                || playerPosition.y >= upperMinY || playerPosition.x > battleMinX)
            {
                LampShadowCache.SetZoneActive(false);
            }
            cacheActive = LampShadowCache.ZoneActive;
        }

        private void OnDisable()
        {
            LampShadowCache.SetZoneActive(false);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreAll();
            _cellBatch.Release();
            _lampBatch.Release();
            ResumeOtherLightCullers();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RestoreAll();
            _buildAt = Time.unscaledTime + 1f;
        }

        // ---------------------------------------------------------------- 목록 만들기

        private int Classify(Vector3 position)
        {
            if (position.y >= upperMinY)
            {
                return RegionUpper;
            }
            return position.x > battleMinX ? RegionBattle : RegionLower;
        }

        private void Build()
        {
            RestoreAll();
            _built = true;
            _buildAt = -1f;

            PauseOtherLightCullers();

            // 배경: 정적 배칭된 메쉬만. 문·엘리베이터처럼 움직이는 것은 배칭되지 않으므로 자동으로 빠진다.
            GameObject background = GameObject.Find("Background_Layout_New");
            _backgroundRoot = background != null ? background.transform : null;
            int glass = LayerMask.NameToLayer("LevelGlass");
            _rayMask = glass >= 0 ? ~(1 << glass) : ~0;
            BuildDoors();
            BuildMarkers();
            float size = Mathf.Max(cellSize, 4f);
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                // 정적 배칭된 메쉬는 전부. 그 밖에는 배경과 조명 기구의 메쉬만(움직인 것은 끌 때 걸러 낸다).
                if (!renderer.isPartOfStaticBatch)
                {
                    if (!(renderer is MeshRenderer || renderer is ParticleSystemRenderer)
                        || (renderer.renderingLayerMask & SunCoverLayer) != 0)
                    {
                        continue;
                    }
                    // 연출 때만 Play 하는 파티클(바람길 바람, 먼지 등)은 위치를 옮겨 가며 쓰므로 칸에 묶지 않는다.
                    // 묶이면 시작 위치 칸이 꺼진 동안 렌더러가 꺼진 채로 남아 연출이 안 보인다.
                    if (renderer is ParticleSystemRenderer
                        && renderer.TryGetComponent(out ParticleSystem particles)
                        && !particles.main.playOnAwake)
                    {
                        continue;
                    }
                    Transform root = renderer.transform.root;
                    if (root != _backgroundRoot && !IsFixtureOrProp(renderer.transform))
                    {
                        continue;
                    }
                }
                Bounds bounds = renderer.bounds;
                Vector3 center = bounds.center;
                int region = Classify(center);
                long ix = Mathf.FloorToInt(center.x / size) + 100000;
                long iz = Mathf.FloorToInt(center.z / size) + 100000;
                long key = (region * 1000000L + ix) * 1000000L + iz;
                if (!_cellByKey.TryGetValue(key, out Cell cell))
                {
                    cell = new Cell { region = region, bounds = bounds };
                    _cellByKey.Add(key, cell);
                    _cells.Add(cell);
                }
                cell.bounds.Encapsulate(bounds);
                cell.renderers.Add(renderer);
                cell.positions.Add(renderer.transform.position);
            }
            foreach (Cell cell in _cells)
            {
                cell.min = cell.bounds.min;
                cell.max = cell.bounds.max;
            }
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (light.type == LightType.Directional || !light.enabled)
                {
                    continue;
                }
                _lamps.Add(new Lamp { light = light, region = Classify(light.transform.position) });
            }
            cellCount = _cells.Count;
            lightCount = _lamps.Count;

            passedGate = false;
            _gateLimitX = float.NegativeInfinity;
            GameObject gate = string.IsNullOrEmpty(gateObjectName) ? null : GameObject.Find(gateObjectName);
            _gate = gate != null ? gate.transform : null;
            if (gate != null)
            {
                Collider gateCollider = gate.GetComponent<Collider>();
                _gateBounds = gateCollider != null ? gateCollider.bounds : new Bounds(gate.transform.position, Vector3.one * 6f);
                _gateBounds.Expand(1f);
            }

            // 몹: EnemyStateMachine 이 붙은 오브젝트(다른 어셈블리라 이름으로 찾는다).
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour == null || behaviour.GetType().Name != "EnemyStateMachine")
                {
                    continue;
                }
                Animator[] animators = behaviour.GetComponentsInChildren<Animator>(true);
                var modes = new AnimatorCullingMode[animators.Length];
                for (int i = 0; i < animators.Length; i++)
                {
                    modes[i] = animators[i].cullingMode;
                }
                _mobs.Add(new Mob
                {
                    transform = behaviour.transform,
                    renderers = behaviour.GetComponentsInChildren<Renderer>(true),
                    animators = animators,
                    cullingModes = modes,
                });
            }
            mobCount = _mobs.Count;
            _mobCursor = 0;
        }

        // 조명 기구·홀로그램(이름에 '광원'이 든 묶음 아래, 루트가 아니어도)과 LevelDesign_Gameplay 의 Props 아래 소품.
        private static bool IsFixtureOrProp(Transform t)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (p.name.Contains("광원"))
                {
                    return true;
                }
                if (p.name == "Props" && p.parent != null && p.parent.parent != null
                    && p.parent.parent.name == "LevelDesign_Gameplay" && p.parent.parent.parent == null)
                {
                    return true;
                }
            }
            return false;
        }

        private void PauseOtherLightCullers()
        {
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (behaviour != null && behaviour.enabled && behaviour.GetType().Name == "LightDistanceCuller")
                {
                    // 꺼질 때 자기가 끈 조명을 처음 상태로 되돌린다.
                    behaviour.enabled = false;
                    _pausedLightCullers.Add(behaviour);
                }
            }
        }

        private void ResumeOtherLightCullers()
        {
            foreach (Behaviour behaviour in _pausedLightCullers)
            {
                if (behaviour != null)
                {
                    behaviour.enabled = true;
                }
            }
            _pausedLightCullers.Clear();
        }

        private void RestoreAll()
        {
            foreach (Cell cell in _cells)
            {
                SetCell(cell, true);
            }
            foreach (Lamp lamp in _lamps)
            {
                SetLamp(lamp, true);
            }
            _cells.Clear();
            _cellByKey.Clear();
            _lamps.Clear();
            _regionOn[0] = _regionOn[1] = _regionOn[2] = true;
            foreach (Mob mob in _mobs)
            {
                SetMobHidden(mob, false);
            }
            _mobs.Clear();
            hiddenMobs = 0;
            upperOn = lowerOn = battleOn = true;
            _built = false;
        }

        // ---------------------------------------------------------------- 매 틱

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (_buildAt >= 0f && now >= _buildAt)
            {
                Build();
            }
            if (!_built)
            {
                return;
            }

            if (_player == null)
            {
                GameObject playerObject = GameObject.FindWithTag("Player");
                _player = playerObject != null ? playerObject.transform : null;
            }
            Camera camera = Camera.main;
            if (_player == null && camera == null)
            {
                return;
            }
            Vector3 cameraPosition = camera != null ? camera.transform.position : _player.position;
            Vector3 playerPosition = _player != null ? _player.position : cameraPosition;
            int playerRegion = Classify(playerPosition);
            int cameraRegion = Classify(cameraPosition);

            bool inBattle = playerRegion == RegionBattle || cameraRegion == RegionBattle;
            bool wantUpper = playerRegion == RegionUpper || cameraRegion == RegionUpper
                || (playerPosition.x <= battleMinX && playerPosition.y > upperKeepAbovePlayerY);
            bool wantLower = playerRegion == RegionLower || cameraRegion == RegionLower
                || (playerPosition.x <= battleMinX && playerPosition.y < lowerShowBelowPlayerY);
            _regionOn[RegionUpper] = upperOn = wantUpper;
            _regionOn[RegionLower] = lowerOn = wantLower;
            _regionOn[RegionBattle] = battleOn = inBattle;

            // 조명과 배경 칸은 매 프레임 판단한다(카메라를 휙 돌려도 늦게 켜지지 않게). 계산은 가볍다.
            if (camera != null)
            {
                // 화면보다 넓게 본다. 화면 바로 바깥의 칸과 조명은 미리 켜 둬야 카메라를 돌릴 때 빈 곳이 안 보인다.
                float wideFov = Mathf.Min(camera.fieldOfView + viewMarginDegrees * 2f, 160f);
                Matrix4x4 wide = Matrix4x4.Perspective(wideFov, camera.aspect, camera.nearClipPlane, camera.farClipPlane) * camera.worldToCameraMatrix;
                GeometryUtility.CalculateFrustumPlanes(wide, _planes);
            }
            bool hasCamera = camera != null;
            float view = hasCamera ? Mathf.Min(viewDistance, camera.farClipPlane) : viewDistance;
            // 0) 되돌아갈 수 없는 지점을 지났는가.
            // 체크포인트 상자에 닿았거나, 이미 그 너머(+X 쪽, 같은 층)에 서 있으면 지난 것이다.
            if (!passedGate && _gate != null && playerRegion == RegionLower
                && (_gateBounds.Contains(playerPosition + Vector3.up)
                    || (playerPosition.x > _gateBounds.min.x
                        && Mathf.Abs(playerPosition.z - _gate.position.z) < 40f
                        && Mathf.Abs(playerPosition.y - _gate.position.y) < 10f)))
            {
                passedGate = true;
                _gateLimitX = _gate.position.x - gateBehindMargin;
            }

            // 리스폰이나 치트로 지나온 쪽에 다시 서 있으면 원래대로 되돌린다.
            if (passedGate && playerRegion == RegionLower && playerPosition.x < _gateLimitX)
            {
                passedGate = false;
            }

            // 닫힌 문은 시야를 막는다. 문이 열리면 그 너머가 보이기 시작한다.
            _closedDoors.Clear();
            if (closedDoorsBlockView)
            {
                foreach (Door door in _doors)
                {
                    if (door.component == null || !door.component.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    if (!(bool)door.isOpen.GetValue(door.component, null))
                    {
                        _closedDoors.Add(new Bounds(door.transform.position + door.centerOffset, door.size));
                    }
                }
            }
            closedDoorCount = _closedDoors.Count;

            // 1) 칸마다: 플레이어 주변인가, 실제로 보이는가.
            float nearSqr = nearRadius * nearRadius;
            float warmSqr = warmRadius * warmRadius;
            float viewSqr = view * view;
            float omniSqr = omniRadius * omniRadius;
            _cellBatch.Clear();
            _lampBatch.Clear();
            _cellRays.Clear();
            _cellTargets.Clear();
            if (_playerCollider == null && _player != null)
            {
                _playerCollider = _player.GetComponent<Collider>();
            }
            if (_playerCollider != null)
            {
                _playerBounds = _playerCollider.bounds;
            }
            if (now >= _nextBackgroundClear)
            {
                _nextBackgroundClear = now + 1f;
                _isBackground.Clear();
            }
            foreach (Cell cell in _cells)
            {
                cell.near = false;
                cell.warm = false;
                cell.seen = false;
                cell.shadow = false;
                cell.firstRay = -1;
                if (!_regionOn[cell.region])
                {
                    continue;
                }
                // 지나온 쪽은 "실제로 보일 때"만 남긴다.
                bool behind = passedGate && cell.bounds.max.x < _gateLimitX;
                float toPlayerSqr = behind ? float.MaxValue : cell.bounds.SqrDistance(playerPosition);
                cell.near = toPlayerSqr <= nearSqr || cell.bounds.SqrDistance(cameraPosition) <= 4f;
                cell.warm = toPlayerSqr <= warmSqr;
                float toCameraSqr = cell.bounds.SqrDistance(cameraPosition);
                if (!cell.near && hasCamera && now >= cell.visibleUntil - visibleHold * 0.5f
                    && (toCameraSqr <= omniSqr || (toCameraSqr <= viewSqr && GeometryUtility.TestPlanesAABB(_planes, cell.bounds))))
                {
                    cell.firstRay = _cellRays.Count;
                    for (int r = 0; r < raysPerCell; r++)
                    {
                        Vector3 target = r == 0 && cell.hasSeenPoint ? cell.seenPoint : CellTarget(cell.bounds);
                        _cellTargets.Add(target);
                        _cellRays.Add(AddCellRay(cameraPosition, cell.bounds, target));
                    }
                }
            }
            raysLastFrame = _cellRays.Count;
            // 칸으로 쏜 광선이 도는 동안 조명과 몹으로 쏠 광선을 준비한다.
            _cellBatch.Cast();
            AddLampProbes(cameraPosition, hasCamera, now);
            bool mobTick = now >= _nextTick; // 몹은 길 계산이 들어가므로 매 프레임 하지 않는다.
            if (mobTick)
            {
                AddMobRays(cameraPosition, hasCamera);
            }
            _lampBatch.Cast();
            _cellBatch.Wait();
            foreach (Cell cell in _cells)
            {
                if (!_regionOn[cell.region])
                {
                    continue;
                }
                for (int r = 0; cell.firstRay >= 0 && r < raysPerCell; r++)
                {
                    if (!IsRayBlocked(_cellBatch, _cellRays[cell.firstRay + r]))
                    {
                        cell.visibleUntil = now + visibleHold;
                        cell.seenPoint = _cellTargets[cell.firstRay + r];
                        cell.hasSeenPoint = true;
                        break;
                    }
                }
                cell.seen = now < cell.visibleUntil;
            }

            // 2) 조명: 빛이 닿는 범위가 주변 칸이나 (화면에 걸치면서) 보이는 칸에 닿을 때만 켠다.
            int lit = 0;
            int lightBudget = Mathf.Max(lightsOnPerFrame, 1);
            int zone = fixedZoneRules ? PlayerZone(playerPosition) : ZoneNone;
            playerZone = ZoneNames[zone];
            UpdateZoneCache(playerPosition);
            bool hallDoorOpen = _hallDoor == null || _hallDoor.component == null || (bool)_hallDoor.isOpen.GetValue(_hallDoor.component, null);
            int forcedOff = 0;
            // 홀에 들어가기 직전(문 바로 앞, 또는 문을 연 뒤 남쪽 통로에 있는 동안)에는 홀 조명을 미리 켜 둔다.
            bool hallWarm = false;
            if (zone == ZoneS && _hallDoor != null && _hallDoor.transform != null)
            {
                float toDoorSqr = (playerPosition - _hallDoor.transform.position).sqrMagnitude;
                hallWarm = toDoorSqr <= hallDoorWarmDistance * hallDoorWarmDistance
                    || (hallDoorOpen && toDoorSqr <= 4f * hallDoorWarmDistance * hallDoorWarmDistance);
            }
            int lampRays = 0;
            bool useStages = markerRules && _markers.Count > 0;
            int stage = useStages ? UpdateStage(playerPosition) : 0;
            int stageBudget = Mathf.Max(stageLightsOnPerFrame, 1);
            int visibleOn = 0;
            if (useStages)
            {
                PreparePath(playerPosition);
                UpdateUpperCorridor();
                if (_doorLamp == null)
                {
                    FindDoorLamp();
                }
            }
            _lampBatch.Wait();
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.light == null)
                {
                    continue;
                }
                Vector3 position = lamp.light.transform.position;
                float range = lamp.light.range;
                float rangeSqr = range * range;
                // 엘리베이터 조명처럼 움직이는 조명이 있으므로 구역은 지금 위치로 다시 정한다.
                lamp.region = Classify(position);
                UpdateReach(lamp, position, range);
                // 조명과, 그 빛을 받는 칸들을 감싸는 상자. 그림자를 만들 수 있는 벽은 전부 이 안에 있다.
                Vector3 hullMin = position;
                Vector3 hullMax = position;
                // 지점 표: 지정된 지점에 도착한 순서대로 묶음 단위로 켜고 끈다(전투 구역 조명은 제외).
                // 지점 표에서 꺼진 조명이라도, 그 빛이 카메라에 닿으면 켠다(아래의 가시 판별로 넘긴다).
                bool useStage = useStages && position.x <= battleMinX;
                bool stageWant = useStage && StageWants(stage, position, range, playerPosition, lamp == _doorLamp);
                bool stageFall = useStage && !stageWant && stageVisibleLamps && StageAllowsVisible(stage, position, range, playerPosition);
                if (useStage && !stageFall)
                {
                    if (stageWant && !lamp.on && (position - playerPosition).sqrMagnitude > rangeSqr)
                    {
                        if (stageBudget > 0)
                        {
                            stageBudget--;
                        }
                        else
                        {
                            stageWant = false;
                        }
                    }
                    SetLamp(lamp, stageWant);
                    if (lamp.on && lamp.light.isActiveAndEnabled)
                    {
                        hullMin = position - Vector3.one * (range * 0.5f);
                        hullMax = position + Vector3.one * (range * 0.5f);
                        if ((position - playerPosition).sqrMagnitude <= 4f * rangeSqr)
                        {
                            hullMin = Vector3.Min(hullMin, playerPosition);
                            hullMax = Vector3.Max(hullMax, playerPosition);
                        }
                        MarkShadowCells(lamp, hullMin, hullMax);
                        lit++;
                    }
                    continue;
                }
                bool want = false;
                bool urgent = false;
                // 플레이어가 빛 범위 안에 서 있으면 칸 판정과 상관없이 켠다(지나온 쪽 조명은 제외).
                bool behind = passedGate && position.x + range < _gateLimitX;
                if (!stageFall && !behind && (position - playerPosition).sqrMagnitude <= rangeSqr)
                {
                    want = true;
                    urgent = true;
                    hullMin = Vector3.Min(hullMin, playerPosition);
                    hullMax = Vector3.Max(hullMax, playerPosition);
                }
                if (!stageFall && hallWarm && position.y < upperMinY && LampZone(position) == ZoneHall)
                {
                    want = true;
                    urgent = true;
                }
                // 고정 표: 이 구역에 서 있을 때는 저 구역 조명을 무조건 끈다. 플레이어가 빛 안에 서 있는 조명만 예외.
                if (!stageFall && !urgent && zone != ZoneNone && position.y < upperMinY && ZoneForbids(zone, position, hallDoorOpen))
                {
                    forcedOff++;
                    SetLamp(lamp, false);
                    continue;
                }
                if (_regionOn[lamp.region])
                {
                    bool inView = hasCamera && SphereInFrustum(position, range);
                    bool closeToCamera = hasCamera && (position - cameraPosition).magnitude - range <= omniRadius;
                    if (closeToCamera)
                    {
                        // 가까운 조명은 기다리지 않고 켠다(카메라를 돌릴 때 하나씩 켜지는 것이 보이지 않게).
                        urgent = true;
                    }
                    bool candidate = false;
                    foreach (Cell cell in lamp.reach)
                    {
                        if (cell.near || (cell.seen && (inView || closeToCamera)))
                        {
                            candidate = true;
                            hullMin = Vector3.Min(hullMin, cell.min);
                            hullMax = Vector3.Max(hullMax, cell.max);
                        }
                    }
                    // 칸은 10 m 단위라 거칠다. 이 조명이 비추는 공간이 카메라에서 실제로 보일 때만 켠다
                    // (벽 뒤, 닫힌 문 뒤, 모퉁이 너머의 조명은 화면에 아무 영향이 없다).
                    if (!want && candidate)
                    {
                        if (!hasCamera)
                        {
                            want = true;
                        }
                        else
                        {
                            // 매 프레임 몇 개씩 확인해서 "보이는 점"을 모아 둔다. 카메라를 돌리면 모아 둔 점으로 바로 판단한다.
                            lamp.rayFrame = Time.frameCount;
                            for (int r = 0; r < raysPerLamp; r++)
                            {
                                lampRays++;
                                bool visible = CanSeeLamp(lamp, r, cameraPosition, position, range, out Vector3 seenPoint);
                                if (r == 1 && lamp.recheck >= 0)
                                {
                                    lamp.recheckFrom = visible ? lamp.recheck : lamp.recheck + 1;
                                    if (visible)
                                    {
                                        lamp.pointTimes[lamp.recheck] = now;
                                    }
                                }
                                else if (visible)
                                {
                                    lamp.points[lamp.pointCursor] = seenPoint;
                                    lamp.pointTimes[lamp.pointCursor] = now;
                                    lamp.pointCursor = (lamp.pointCursor + 1) % lamp.points.Length;
                                }
                            }
                            // 보이는 점이 화면(가장자리 여유 포함) 안에 하나라도 있을 때만 켠다.
                            // 화면에 걸쳐 있어도 그 방향으로는 벽에 가려진 조명은 그림자를 그릴 필요가 없다.
                            for (int i = 0; i < lamp.points.Length && !want; i++)
                            {
                                want = now - lamp.pointTimes[i] < visibleHold
                                    && (!viewDependentLamps || SphereInFrustum(lamp.points[i], 4f));
                            }
                        }
                    }
                }
                if (want)
                {
                    lamp.lastWanted = now;
                }
                else if (lamp.on && _regionOn[lamp.region] && now - lamp.lastWanted < offDelay)
                {
                    want = true;
                }
                // 한 프레임에 몇 개씩만 켠다. 한꺼번에 켜면 프레임이 끊긴다.
                if (want && !lamp.on && !urgent)
                {
                    if (lightBudget > 0)
                    {
                        lightBudget--;
                    }
                    else
                    {
                        want = false;
                    }
                }
                SetLamp(lamp, want);
                if (lamp.on && lamp.light.isActiveAndEnabled)
                {
                    MarkShadowCells(lamp, hullMin, hullMax);
                    lit++;
                    if (stageFall)
                    {
                        visibleOn++;
                    }
                }
            }
            lightsOn = lit;
            stageVisibleOn = visibleOn;

            lampRaysLastFrame = lampRays;
            zoneForcedOff = forcedOff;

            // 3) 배경: 주변 칸 / 보이는 칸 / 켜진 조명과 그 빛을 받는 칸 사이에 있는 칸.
            int offBudget = Mathf.Max(cellsOffPerFrame, 1);
            foreach (Cell cell in _cells)
            {
                bool want = false;
                cell.priority = 3;
                if (_regionOn[cell.region])
                {
                    want = cell.warm || cell.near || cell.seen;
                    cell.priority = cell.near ? 0 : cell.seen ? 1 : 2;
                    // 조명과 빛을 받는 곳 사이의 벽은 안 보여도 켠다. 꺼 버리면 그 벽이 만들던 그림자가 사라진다.
                    if (!want)
                    {
                        want = cell.shadow;
                        cell.priority = 3;
                    }
                    if (want)
                    {
                        cell.lastWanted = now;
                    }
                    else if (cell.on && now - cell.lastWanted < offDelay)
                    {
                        want = true;
                    }
                }
                cell.want = want;
                if (!want && cell.on && offBudget > 0)
                {
                    offBudget--;
                    SetCell(cell, false);
                }
            }
            // 켜는 것은 한 프레임에 몇 칸씩만: 가까운 칸 → 보이는 칸 → 미리 켜 두는 칸 → 그림자용 칸 순서.
            int onBudget = Mathf.Max(cellsOnPerFrame, 1);
            for (int priority = 0; priority <= 3 && onBudget > 0; priority++)
            {
                foreach (Cell cell in _cells)
                {
                    if (!cell.want || cell.on || cell.priority != priority)
                    {
                        continue;
                    }
                    SetCell(cell, true);
                    if (LampShadowCache.Instance != null)
                    {
                        // 이 칸이 꺼져 있는 동안 그려 둔 그림자 저장본에는 이 칸의 벽이 빠져 있을 수 있다.
                        LampShadowCache.Instance.InvalidateArea(cell.bounds, cell.offSince);
                    }
                    // 플레이어 바로 주변 칸은 기다리지 않고 켠다(안 켜면 발밑이 뚫려 보인다).
                    if (priority > 0 && --onBudget <= 0)
                    {
                        break;
                    }
                }
            }
            int on = 0;
            foreach (Cell cell in _cells)
            {
                if (cell.on)
                {
                    on++;
                }
            }
            cellsOn = on;

            if (!mobTick)
            {
                return;
            }
            _nextTick = now + TickSeconds;
            if (_mobs.Count == 0)
            {
                return;
            }
            // 길 계산(무겁다)은 몇 마리씩 돌아가며 갱신하고, 보이는지 판단(가볍다)은 매번 전부 한다.
            int steps = Mathf.Min(mobsPerTick, _mobs.Count);
            for (int i = 0; i < steps; i++)
            {
                _mobCursor = (_mobCursor + 1) % _mobs.Count;
                Mob mob = _mobs[_mobCursor];
                if (mob.transform != null && mob.transform.gameObject.activeInHierarchy)
                {
                    mob.walk = WalkDistance(playerPosition, mob.transform.position);
                }
            }
            foreach (Mob mob in _mobs)
            {
                UpdateMob(mob, playerPosition);
            }
        }

        private void UpdateReach(Lamp lamp, Vector3 position, float range)
        {
            if (lamp.reachRange == range && lamp.reachPosition.Equals(position))
            {
                return;
            }
            lamp.reachRange = range;
            lamp.reachPosition = position;
            lamp.reach.Clear();
            foreach (Cell cell in _cells)
            {
                if (cell.bounds.SqrDistance(position) <= range * range)
                {
                    lamp.reach.Add(cell);
                }
            }
        }

        // 켜진 조명과 그 빛을 받는 곳을 감싸는 상자에 걸치는 칸을 표시한다.
        private static void MarkShadowCells(Lamp lamp, Vector3 hullMin, Vector3 hullMax)
        {
            foreach (Cell cell in lamp.reach)
            {
                if (cell.min.x <= hullMax.x && cell.max.x >= hullMin.x
                    && cell.min.y <= hullMax.y && cell.max.y >= hullMin.y
                    && cell.min.z <= hullMax.z && cell.max.z >= hullMin.z)
                {
                    cell.shadow = true;
                }
            }
        }

        // ---------------------------------------------------------------- 보이는지 판단하는 광선

        // 상자 안의 아무 점.
        private Vector3 CellTarget(Bounds bounds)
        {
            Vector3 size = bounds.size * 0.9f;
            return bounds.center + new Vector3(
                ((float)_random.NextDouble() - 0.5f) * size.x,
                ((float)_random.NextDouble() - 0.5f) * size.y,
                ((float)_random.NextDouble() - 0.5f) * size.z);
        }

        // 카메라에서 이 점까지, 상자에 들어서기 전에 배경(벽)에 막히는지 보는 광선을 묶음에 넣는다.
        private int AddCellRay(Vector3 from, Bounds bounds, Vector3 target)
        {
            Vector3 offset = target - from;
            float distance = offset.magnitude;
            if (distance < 0.01f)
            {
                return RayClear;
            }
            var ray = new Ray(from, offset / distance);
            if (!bounds.IntersectRay(ray, out float enter) || enter <= 0.05f)
            {
                return RayClear;
            }
            return AddRay(_cellBatch, ray, enter);
        }

        // 지난 프레임에 광선이 필요했던 조명은 이번에도 필요할 것으로 보고 묶음에 미리 넣는다.
        // 빠진 조명은 그 자리에서 바로 쏘고(CanSeeLamp), 필요 없어진 결과는 버린다.
        private void AddLampProbes(Vector3 from, bool hasCamera, float now)
        {
            _lampProbes.Clear();
            foreach (Lamp lamp in _lamps)
            {
                lamp.firstProbe = -1;
                lamp.recheck = -1;
                if (!hasCamera || lamp.light == null || lamp.rayFrame != Time.frameCount - 1)
                {
                    continue;
                }
                lamp.firstProbe = _lampProbes.Count;
                Vector3 position = lamp.light.transform.position;
                float range = lamp.light.range;
                lamp.recheck = PointToRecheck(lamp, now);
                for (int r = 0; r < raysPerLamp; r++)
                {
                    Vector3 target = r == 1 && lamp.recheck >= 0 ? lamp.points[lamp.recheck] : LampTarget(position, range, r == 0);
                    var probe = new LampProbe { target = target, cameraRay = RayClear, lampRay = RayClear };
                    Vector3 offset = probe.target - from;
                    float distance = offset.magnitude;
                    if (distance >= 0.2f)
                    {
                        probe.cameraRay = AddRay(_lampBatch, new Ray(from, offset / distance), distance - 0.1f);
                        Vector3 fromLamp = probe.target - position;
                        float lampDistance = fromLamp.magnitude;
                        if (r > 0 && lampDistance >= 0.2f && probe.cameraRay != RayBlocked)
                        {
                            probe.lampRay = AddRay(_lampBatch, new Ray(position, fromLamp / lampDistance), lampDistance - 0.1f);
                        }
                    }
                    _lampProbes.Add(probe);
                }
            }
        }

        // 최근에 보였던 점 하나를 매 프레임 다시 확인한다. 아무 점이나 찍기만 하면 아주 조금 보이는 조명은 한동안 못 찾을 때가 있어서,
        // 가만히 서 있어도 가끔 꺼졌다 켜진다.
        private int PointToRecheck(Lamp lamp, float now)
        {
            for (int i = 0; i < lamp.points.Length; i++)
            {
                int index = (lamp.recheckFrom + i) % lamp.points.Length;
                if (now - lamp.pointTimes[index] < visibleHold)
                {
                    return index;
                }
            }
            return -1;
        }

        private void AddMobRays(Vector3 from, bool hasCamera)
        {
            _mobRays.Clear();
            foreach (Mob mob in _mobs)
            {
                mob.firstRay = -1;
                if (!hasCamera || mob.transform == null || !mob.transform.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Vector3 position = mob.transform.position;
                if (!_regionOn[Classify(position)] || Vector3.Distance(position, from) > mobVisibleFar)
                {
                    continue;
                }
                mob.firstRay = _mobRays.Count;
                for (int i = 0; i < MobRays; i++)
                {
                    Vector3 point = position + Vector3.up * (i == 0 ? 1.2f : i == 1 ? 1.75f : 0.25f);
                    float toCamera = Vector3.Distance(point, from);
                    _mobRays.Add(toCamera < 0.5f ? RayClear : AddRay(_lampBatch, new Ray(from, (point - from) / toCamera), toCamera - 0.3f));
                }
            }
        }

        // 조명이 비추는 공간의 한 점: 조명 자신(center), 아니면 그 아래나 범위 안의 아무 점.
        private Vector3 LampTarget(Vector3 lampPosition, float range, bool center)
        {
            if (center)
            {
                return lampPosition;
            }
            float angle = (float)_random.NextDouble() * Mathf.PI * 2f;
            float radius = Mathf.Sqrt((float)_random.NextDouble()) * range * 0.85f;
            float down = (float)_random.NextDouble() * Mathf.Min(range * 0.5f, 7f);
            if (_random.Next(3) == 0)
            {
                down = -down;
            }
            return lampPosition + new Vector3(Mathf.Cos(angle) * radius, -down, Mathf.Sin(angle) * radius);
        }

        // 조명이 비추는 공간(조명 자신, 그 아래, 범위 안의 아무 점) 중 카메라에서 보이는 점이 있는가.
        private bool CanSeeLamp(Lamp lamp, int index, Vector3 from, Vector3 lampPosition, float range, out Vector3 target)
        {
            if (lamp.firstProbe >= 0)
            {
                LampProbe probe = _lampProbes[lamp.firstProbe + index];
                target = probe.target;
                return !IsRayBlocked(_lampBatch, probe.cameraRay) && !IsRayBlocked(_lampBatch, probe.lampRay);
            }
            bool center = index == 0;
            target = LampTarget(lampPosition, range, center);
            Vector3 offset = target - from;
            float distance = offset.magnitude;
            if (distance < 0.2f)
            {
                return true;
            }
            if (Blocked(new Ray(from, offset / distance), distance - 0.1f))
            {
                return false;
            }
            if (center)
            {
                return true;
            }
            // 카메라에서 보이는 그 점에 이 조명의 빛이 실제로 닿는가(벽 너머 조명이면 닿지 않는다).
            Vector3 fromLamp = target - lampPosition;
            float lampDistance = fromLamp.magnitude;
            return lampDistance < 0.2f || !Blocked(new Ray(lampPosition, fromLamp / lampDistance), lampDistance - 0.1f);
        }

        // 광선을 묶음에 넣고 번호를 돌려준다. 닫힌 문에 막히는 것은 쏘지 않는다.
        private int AddRay(RayBatch batch, Ray ray, float distance)
        {
            if (BlockedByDoor(ray, distance))
            {
                return RayBlocked;
            }
            // 카메라 바로 앞에는 늘 플레이어가 있고, 플레이어는 가린 것으로 치지 않는다. 맞은 뒤에 다시 쏘지 않도록
            // 플레이어에 닿기 전과 그 뒤로 나눠서 같이 쏜다.
            if (_playerCollider != null && _playerBounds.IntersectRay(ray) && _playerCollider.Raycast(ray, out RaycastHit hit, distance))
            {
                int first = batch.Add(ray.origin, ray.direction, hit.distance, _rayMask);
                float advance = hit.distance + 0.05f;
                if (distance <= advance)
                {
                    return first;
                }
                batch.Add(ray.origin + ray.direction * advance, ray.direction, distance - advance, _rayMask);
                return first | RayPair;
            }
            return batch.Add(ray.origin, ray.direction, distance, _rayMask);
        }

        // AddRay 가 돌려준 번호의 광선이 배경에 막혔는가.
        private bool IsRayBlocked(RayBatch batch, int index)
        {
            if (index < 0)
            {
                return index == RayBlocked;
            }
            if ((index & RayPair) != 0)
            {
                index &= ~RayPair;
                return IsRayBlocked(batch, index) || IsRayBlocked(batch, index + 1);
            }
            RaycastHit hit = batch.Hit(index);
            if (hit.colliderEntityId == EntityId.None)
            {
                return false;
            }
            if (IsBackground(hit))
            {
                return true;
            }
            // 소품에 맞았으면 그 뒤는 하나씩 이어서 본다.
            RaycastCommand command = batch.Command(index);
            float advance = hit.distance + 0.05f;
            return command.distance > advance
                && BlockedByBackground(new Ray(command.from + command.direction * advance, command.direction), command.distance - advance, 1);
        }

        private bool Blocked(Ray ray, float distance)
        {
            return BlockedByDoor(ray, distance) || BlockedByBackground(ray, distance, 0);
        }

        private bool BlockedByDoor(Ray ray, float distance)
        {
            for (int i = 0; i < _closedDoors.Count; i++)
            {
                if (_closedDoors[i].IntersectRay(ray, out float doorDistance) && doorDistance > 0.05f && doorDistance < distance)
                {
                    return true;
                }
            }
            return false;
        }

        // 플레이어·몹·소품에 맞은 것은 가린 것으로 치지 않는다. 배경(벽, 바닥, 문)만 가린다.
        // 소품에 맞았으면 거기서 끝내지 않고 그 뒤로 계속 본다(안 그러면 소품 뒤의 벽을 못 보고 "보인다"고 판단한다).
        private bool BlockedByBackground(Ray ray, float distance, int firstStep)
        {
            for (int step = firstStep; step < 8; step++)
            {
                if (!Physics.Raycast(ray, out RaycastHit hit, distance, _rayMask, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }
                if (IsBackground(hit))
                {
                    return true;
                }
                float advance = hit.distance + 0.05f;
                distance -= advance;
                if (distance <= 0f)
                {
                    return false;
                }
                ray.origin += ray.direction * advance;
            }
            // 소품이 너무 많이 겹쳐 있으면 안 보이는 것으로 친다.
            return true;
        }

        private bool IsBackground(RaycastHit hit)
        {
            EntityId id = hit.colliderEntityId;
            if (!_isBackground.TryGetValue(id, out bool background))
            {
                background = _backgroundRoot == null || hit.collider.transform.IsChildOf(_backgroundRoot);
                _isBackground.Add(id, background);
            }
            return background;
        }

        // ---------------------------------------------------------------- 아래층 고정 구역 표
        // 엘리베이터 복도(ELV) → 캡슐방 북쪽 줄(N) / 서쪽 줄(W) / 남쪽 통로(S) → [3-2c] 문 → 홀(HALL) → 동쪽 복도(EAST) → 그 뒤(COR3, 보스)
        private const int ZoneNone = 0, ZoneElv = 1, ZoneN = 2, ZoneW = 3, ZoneS = 4, ZoneHall = 5, ZoneEast = 6, ZoneFar = 7;
        private static readonly string[] ZoneNames = { "-", "ELV", "N", "W", "S", "HALL", "EAST", "FAR" };

        private int PlayerZone(Vector3 p)
        {
            if (p.y >= upperMinY || p.x > battleMinX)
            {
                return ZoneNone;
            }
            if (p.x > -277f) return ZoneFar;
            if (p.x >= -315f && p.z > -84f) return ZoneEast;
            if (p.x >= -335f && p.x < -315f && p.z > -84f && p.z < -66f) return ZoneHall;
            if (p.z <= -84f && p.x < -312f) return ZoneS;
            if (p.x >= -334f && p.x <= -324f && p.z > -51f) return ZoneElv;
            if (p.z <= -51f && p.z >= -63f && p.x < -324f) return ZoneN;
            if (p.x < -349f && p.z < -63f) return ZoneW;
            return ZoneNone;
        }

        private static int LampZone(Vector3 p)
        {
            if (p.x > -277f) return ZoneFar;
            if (p.x > -312f) return ZoneEast;
            if (p.x >= -334f && p.x <= -316f && p.z >= -84f && p.z <= -69f) return ZoneHall;
            if (p.z < -86f) return ZoneS;
            if (p.z > -51.5f) return ZoneElv;
            if (p.z >= -62f) return ZoneN;
            return ZoneW;
        }

        private static bool ZoneForbids(int player, Vector3 lamp, bool hallDoorOpen)
        {
            int zone = LampZone(lamp);
            switch (player)
            {
                case ZoneElv:
                    return zone == ZoneS || zone == ZoneEast || zone == ZoneFar || (zone == ZoneW && lamp.z < -65f);
                case ZoneN:
                    return zone == ZoneEast || zone == ZoneFar || (zone == ZoneS && lamp.x > -345f);
                case ZoneW:
                    return zone == ZoneHall || zone == ZoneEast || zone == ZoneFar || (zone == ZoneElv && lamp.z > -40f);
                case ZoneS:
                    return zone == ZoneFar || zone == ZoneElv || (zone == ZoneN && lamp.x > -352f)
                        || (!hallDoorOpen && (zone == ZoneHall || zone == ZoneEast));
                case ZoneHall:
                    return zone == ZoneW || (zone == ZoneFar && lamp.x > -250f);
                case ZoneEast:
                    return zone == ZoneElv || zone == ZoneN || zone == ZoneW || (zone == ZoneS && lamp.x < -335f) || (zone == ZoneFar && lamp.x > -200f);
                case ZoneFar:
                    return zone != ZoneFar && lamp.x < -312f;
                default:
                    return false;
            }
        }

        // LevelDoor 를 찾아 닫힌 상태의 크기를 기억한다. 난간처럼 건너편이 보이는 것은 뺀다.
        // ───────── 지점 표 ─────────
        private struct Marker
        {
            public int stage;
            public Vector3 position;
            public string name;
        }

        private readonly List<Marker> _markers = new List<Marker>();
        private int _stage = -1;
        // 위층 복도(캡슐방 문 밖 ~ 엘리베이터): 카드키를 얻거나 캡슐방 문이 열려 있을 때만 켠다.
        private Door _capsuleDoor;
        private MonoBehaviour _progress;
        private System.Reflection.PropertyInfo _hasCardKey;
        private bool _upperCorridorLit = true;
        private const float UpperCorridorMinZ = -48.5f;

        private void UpdateUpperCorridor()
        {
            bool doorOpen = _capsuleDoor != null && _capsuleDoor.component != null
                && (bool)_capsuleDoor.isOpen.GetValue(_capsuleDoor.component, null);
            bool hasKey = _progress != null && _hasCardKey != null && (bool)_hasCardKey.GetValue(_progress, null);
            // 문이나 진행 정보를 못 찾으면 끄지 않는다.
            _upperCorridorLit = doorOpen || hasKey || _capsuleDoor == null || _progress == null || _hasCardKey == null;
        }
        private Lamp _doorLamp;
        private float _playerS;
        private float _pathFrom;
        private float _pathTo;

        // 단계 번호: 0 위층, 1 엘리베이터로 내려온 직후, 2~14 지점 번호(3.1은 31).
        private const int StageUpper = 0, StageArrive = 1, Stage31 = 31;
        // 조명 묶음.
        private const int GUpper = 0, GElv = 1, GHallCor = 2, GHallCorEnd = 3, GFake = 4, GFakeCor = 5, GHall = 6, GExit = 7,
            GOuter = 8, GVent = 9, GBossCor = 10, GBossCor2 = 11, GBossCor3 = 12, GBossRoom = 13;

        private void BuildMarkers()
        {
            _markers.Clear();
            _stage = -1;
            _doorLamp = null;
            foreach (Transform root in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (root.parent != null || !root.name.Contains("구역"))
                {
                    continue;
                }
                foreach (Transform child in root)
                {
                    string[] parts = child.name.Trim().Split(' ');
                    float number;
                    if (parts.Length == 0 || !float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out number))
                    {
                        continue;
                    }
                    int stage = Mathf.Abs(number - Mathf.Round(number)) > 0.01f ? Mathf.RoundToInt(number * 10f) : Mathf.RoundToInt(number);
                    _markers.Add(new Marker { stage = stage, position = child.position, name = child.name });
                }
            }
        }

        private static bool InCabin(Vector3 p)
        {
            return Mathf.Abs(p.x + 329f) < 3.5f && p.z > -25.5f && p.z < -12f;
        }

        // 가장 최근에 도착한 지점을 단계로 삼는다. 되돌아가서 앞 지점을 다시 밟으면 그 단계로 돌아간다.
        private int UpdateStage(Vector3 player)
        {
            if (player.y >= upperMinY)
            {
                _stage = StageUpper;
            }
            else if (player.x <= battleMinX)
            {
                if (_stage <= StageUpper)
                {
                    _stage = InCabin(player) || _stage == StageUpper ? StageArrive : NearestMarker(player, float.MaxValue, 100f);
                }
                int reached = NearestMarker(player, markerRadius, 5f);
                if (reached >= 0)
                {
                    _stage = reached;
                }
            }
            stageName = _stage.ToString();
            return _stage;
        }

        private int NearestMarker(Vector3 player, float radius, float maxHeight)
        {
            int best = -1;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < _markers.Count; i++)
            {
                Vector3 d = _markers[i].position - player;
                if (Mathf.Abs(d.y) > maxHeight)
                {
                    continue;
                }
                float flat = d.x * d.x + d.z * d.z;
                if (radius < float.MaxValue && flat > radius * radius)
                {
                    continue;
                }
                // 환풍구(위)와 보스방 복도(아래)처럼 위아래로 겹친 지점은 높이까지 가까운 쪽을 고른다.
                float sqr = flat + d.y * d.y;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = _markers[i].stage;
                }
            }
            return best;
        }

        private static int LampGroup(Vector3 p, float range)
        {
            if (p.y >= 90f) return GUpper;
            if (p.x > -193f) return GBossRoom;
            if (range > 60f) return p.y > 50f ? GOuter : GVent;
            if (p.x > -208f) return GBossCor3;
            if (p.x > -216f && p.x < -210f && p.y >= 33f) return GBossCor2;
            if (p.z < -77f && p.x > -266f) return GBossCor;
            if (p.x > -250f) return GExit;
            if (p.x > -276f) return GHall;
            if (p.x > -313f && p.z > -86f) return GFakeCor;
            if (p.x >= -334f && p.x <= -316f && p.z >= -84f && p.z <= -69f) return GFake;
            if (Mathf.Abs(p.x + 329f) < 2.5f && p.z > -53f) return GElv;
            if (p.z < -86f && p.x >= -334.5f) return GHallCorEnd;
            return GHallCor;
        }

        // 엘리베이터 복도 → 북쪽 줄 → 서쪽 줄 → 남쪽 줄로 이어지는 길(ㄷ자) 위의 거리. 북쪽 줄 시작이 0.
        private static readonly Vector2[] PathPoints =
        {
            new Vector2(-329f, -25f), new Vector2(-329f, -55f), new Vector2(-358f, -55f), new Vector2(-358f, -89f), new Vector2(-312f, -89f),
        };
        private static readonly float[] PathStart = { -30f, 0f, 29f, 63f, 109f };

        private static float PathS(Vector3 p, out int segment)
        {
            var q = new Vector2(p.x, p.z);
            float best = float.MaxValue;
            float s = 0f;
            segment = 0;
            for (int i = 0; i < PathPoints.Length - 1; i++)
            {
                Vector2 a = PathPoints[i];
                Vector2 ab = PathPoints[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
                float d = (a + ab * t - q).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    segment = i;
                    s = PathStart[i] + t * (PathStart[i + 1] - PathStart[i]);
                }
            }
            return s;
        }

        // 지금 서 있는 직선 구간 전부 + 다음 모퉁이 너머 20 m(빛이 모퉁이까지 닿는 범위)만 켠다.
        // 모퉁이 8 m 앞부터는 다음 구간을 통째로 켜 둔다(돌았을 때 켜지는 것이 보이지 않게).
        private void PreparePath(Vector3 player)
        {
            int segment;
            _playerS = PathS(player, out segment);
            float segmentEnd = PathStart[segment + 1];
            _pathFrom = _playerS - 18f;
            _pathTo = segmentEnd + pathAheadPastCorner;
            if (segmentEnd - _playerS < pathCornerLead && segment + 2 < PathStart.Length)
            {
                // 다음 구간은 끝까지만(그 너머 모퉁이 뒤는 그 구간에 들어선 뒤에 켠다).
                _pathTo = PathStart[segment + 2] + 6f;
            }
        }

        private bool OnPathWindow(Vector3 lamp)
        {
            int segment;
            float s = PathS(lamp, out segment);
            return s >= _pathFrom && s <= _pathTo;
        }

        private void FindDoorLamp()
        {
            Vector3 door = _hallDoor != null && _hallDoor.transform != null ? _hallDoor.transform.position : new Vector3(-322f, 36f, -86f);
            float best = float.MaxValue;
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.light == null)
                {
                    continue;
                }
                Vector3 p = lamp.light.transform.position;
                if (LampGroup(p, lamp.light.range) != GHallCorEnd)
                {
                    continue;
                }
                float sqr = (p - door).sqrMagnitude;
                if (sqr < best)
                {
                    best = sqr;
                    _doorLamp = lamp;
                }
            }
        }

        // 표에서 꺼진 조명을 "보이면 켠다"로 되살려도 되는가. 명시적으로 꺼 두라고 한 것은 제외한다.
        private bool StageAllowsVisible(int stage, Vector3 lamp, float range, Vector3 player)
        {
            if (player.x > battleMinX)
            {
                return false;
            }
            int g = LampGroup(lamp, range);
            bool playerUpper = player.y >= upperMinY;
            // 위층과 아래층은 서로 켜지 않는다. 엘리베이터가 출발한 뒤의 위층도 마찬가지.
            if ((g == GUpper) != playerUpper || (g == GUpper && InCabin(player) && player.y < elevatorLeaveY))
            {
                return false;
            }
            // 카드키를 얻기 전(문이 닫힌) 위층 복도.
            if (g == GUpper && lamp.z > UpperCorridorMinZ && !_upperCorridorLit)
            {
                return false;
            }
            // 보스방은 보스방 복도2에 올 때까지 꺼 둔다.
            if (g == GBossRoom && stage < 13)
            {
                return false;
            }
            return true;
        }

        private bool StageWants(int stage, Vector3 lamp, float range, Vector3 player, bool isDoorLamp)
        {
            if (player.x > battleMinX)
            {
                return false;
            }
            int g = LampGroup(lamp, range);
            // 엘리베이터 칸 안의 조명은 타고 있는 동안 항상 켠다.
            if (InCabin(lamp) && InCabin(player))
            {
                return true;
            }
            if (g == GUpper && lamp.z > UpperCorridorMinZ && !_upperCorridorLit)
            {
                return false;
            }
            switch (stage)
            {
                case StageUpper:
                    // 엘리베이터가 내려가기 시작하면(문이 닫힌 뒤) 위층은 끄고, 아래에서 문이 열렸을 때 보일 범위를 미리 켠다.
                    if (InCabin(player) && player.y < elevatorLeaveY)
                    {
                        return (g == GElv || g == GHallCor || g == GHallCorEnd) && OnPathWindow(lamp);
                    }
                    return g == GUpper || (g == GElv && InCabin(player));
                case StageArrive:
                    return (g == GElv || g == GHallCor || g == GHallCorEnd) && OnPathWindow(lamp);
                case 2:
                case 3:
                    return (g == GElv || g == GHallCor || g == GHallCorEnd) && OnPathWindow(lamp);
                case Stage31:
                    return g == GHallCorEnd || g == GFake;
                case 4:
                case 5:
                    return isDoorLamp || g == GFake || g == GFakeCor;
                case 6:
                    return g == GFake || g == GFakeCor || g == GHall || g == GVent;
                case 7:
                    return g == GFake || g == GFakeCor || g == GHall || g == GVent || g == GExit;
                case 8:
                    return g == GFakeCor || g == GHall || g == GVent || g == GExit || g == GOuter;
                case 9:
                case 10:
                    return (g == GFakeCor && lamp.x > -293f) || g == GHall || g == GVent || g == GExit || g == GOuter || g == GBossCor;
                case 11:
                    return g == GHall || g == GVent || g == GExit || g == GOuter || g == GBossCor || g == GBossCor2;
                case 12:
                    return g == GVent || g == GBossCor || g == GBossCor2;
                case 13:
                    return g == GBossCor || g == GBossCor2 || g == GBossCor3 || g == GBossRoom;
                case 14:
                    return g == GBossCor2 || g == GBossCor3 || g == GBossRoom;
            }
            return true;
        }

        private void BuildDoors()
        {
            _doors.Clear();
            _hallDoor = null;
            _capsuleDoor = null;
            _progress = null;
            _hasCardKey = null;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour != null && behaviour.GetType().Name == "LevelProgress")
                {
                    _progress = behaviour;
                    _hasCardKey = behaviour.GetType().GetProperty("HasCardKey", flags);
                }
                if (behaviour == null || behaviour.GetType().Name != "LevelDoor" || behaviour.name.ToUpperInvariant().Contains("RAILING"))
                {
                    continue;
                }
                System.Type type = behaviour.GetType();
                System.Reflection.PropertyInfo isOpen = type.GetProperty("IsOpen", flags);
                if (isOpen == null)
                {
                    continue;
                }
                if (behaviour.name.Contains("[1-1]"))
                {
                    _capsuleDoor = new Door { component = behaviour, isOpen = isOpen, transform = behaviour.transform };
                }
                if (behaviour.name.Contains("3-2c"))
                {
                    _hallDoor = new Door { component = behaviour, isOpen = isOpen, transform = behaviour.transform };
                }
                var parts = new List<Transform> { behaviour.transform };
                if (type.GetField("_panel", flags)?.GetValue(behaviour) is Transform panel && panel != null)
                {
                    parts.Add(panel);
                }
                if (type.GetField("_sinkingParts", flags)?.GetValue(behaviour) is Transform[] sinking)
                {
                    foreach (Transform part in sinking)
                    {
                        if (part != null)
                        {
                            parts.Add(part);
                        }
                    }
                }
                bool any = false;
                var bounds = new Bounds();
                foreach (Transform part in parts)
                {
                    foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer is ParticleSystemRenderer)
                        {
                            continue;
                        }
                        if (!any)
                        {
                            bounds = renderer.bounds;
                            any = true;
                        }
                        else
                        {
                            bounds.Encapsulate(renderer.bounds);
                        }
                    }
                }
                // 너무 작으면(카드 리더만 잡힌 경우 등) 문으로 치지 않는다.
                if (!any || bounds.size.y < 1.5f || Mathf.Max(bounds.size.x, bounds.size.z) < 1.2f)
                {
                    continue;
                }
                _doors.Add(new Door
                {
                    component = behaviour,
                    isOpen = isOpen,
                    transform = behaviour.transform,
                    centerOffset = bounds.center - behaviour.transform.position,
                    size = bounds.size,
                });
            }
        }

        private bool SphereInFrustum(Vector3 center, float radius)
        {
            for (int i = 0; i < 6; i++)
            {
                if (_planes[i].GetDistanceToPoint(center) < -radius)
                {
                    return false;
                }
            }
            return true;
        }

        private static void SetCell(Cell cell, bool on)
        {
            if (cell.on == on)
            {
                return;
            }
            cell.on = on;
            if (!on)
            {
                cell.offSince = Time.unscaledTime;
                for (int i = 0; i < cell.renderers.Count; i++)
                {
                    Renderer renderer = cell.renderers[i];
                    if (renderer == null || !renderer.enabled)
                    {
                        continue;
                    }
                    // 처음 자리에서 움직인 메쉬(문, 엘리베이터 카)는 배경이 아니다. 다시는 건드리지 않는다.
                    if ((renderer.transform.position - cell.positions[i]).sqrMagnitude > 0.0001f)
                    {
                        cell.renderers[i] = null;
                        continue;
                    }
                    renderer.enabled = false;
                    cell.offRenderers.Add(renderer);
                }
                return;
            }
            foreach (Renderer renderer in cell.offRenderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }
            cell.offRenderers.Clear();
        }

        private static void SetLamp(Lamp lamp, bool on)
        {
            if (lamp.on == on || lamp.light == null)
            {
                return;
            }
            lamp.on = on;
            if (!on)
            {
                // 게임이나 다른 스크립트가 이미 꺼 둔 조명은 내 것이 아니다.
                lamp.offByMe = lamp.light.enabled;
                lamp.light.enabled = false;
                return;
            }
            if (lamp.offByMe)
            {
                lamp.light.enabled = true;
            }
            lamp.offByMe = false;
        }

        private void UpdateMob(Mob mob, Vector3 playerPosition)
        {
            if (mob.transform == null)
            {
                return;
            }
            // 게임이 직접 끈 몹(처치됨, 전투 중 숨김)은 건드리지 않는다.
            if (!mob.transform.gameObject.activeInHierarchy)
            {
                return;
            }
            Vector3 position = mob.transform.position;
            bool show;
            bool mustShowNow = false;
            bool behindGate = passedGate && position.x < _gateLimitX;
            if (!_regionOn[Classify(position)])
            {
                show = false;
            }
            else
            {
                float straight = Vector3.Distance(position, playerPosition);
                bool near = straight <= mobAlwaysNear;
                // 카메라 방향과 상관없이, 가려지지 않았으면 보이는 것이다(머리·가슴·발 중 하나라도).
                float now = Time.unscaledTime;
                for (int i = 0; mob.firstRay >= 0 && i < MobRays; i++)
                {
                    if (!IsRayBlocked(_lampBatch, _mobRays[mob.firstRay + i]))
                    {
                        mob.visibleUntil = now + 2f;
                        break;
                    }
                }
                bool visible = now < mob.visibleUntil;
                mustShowNow = visible || near;
                if (behindGate)
                {
                    // 되돌아갈 수 없는 쪽의 몹은 실제로 보일 때만 남긴다.
                    show = visible;
                }
                else if (near || visible)
                {
                    show = true;
                }
                else
                {
                    float walk = mob.walk;
                    if (walk < -1.5f)
                    {
                        mob.walk = walk = WalkDistance(playerPosition, position);
                    }
                    if (walk >= 0f)
                    {
                        show = walk <= (mob.hidden ? mobShowPath : mobHidePath);
                    }
                    else
                    {
                        // 길을 못 찾으면(플레이어가 엘리베이터 위 등) 직선거리로 넉넉히 판단한다.
                        show = straight <= (mob.hidden ? mobShowPath : mobHidePath) * 0.8f;
                    }
                }
            }
            // 나타나는 것은 한 번에 한 마리씩(스킨 메쉬가 한꺼번에 켜지면 프레임이 끊긴다). 숨기는 것은 바로.
            if (show && mob.hidden && !mustShowNow)
            {
                if (Time.unscaledTime < _nextMobShow)
                {
                    return;
                }
                _nextMobShow = Time.unscaledTime + mobShowInterval;
            }
            SetMobHidden(mob, !show);
        }

        // 걸어서 가는 길의 길이. 길이 없으면 -1.
        private float WalkDistance(Vector3 from, Vector3 to)
        {
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, 3f, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(to, out NavMeshHit b, 3f, NavMesh.AllAreas))
            {
                return -1f;
            }
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete)
            {
                return -1f;
            }
            Vector3[] corners = _path.corners;
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
            {
                length += Vector3.Distance(corners[i - 1], corners[i]);
            }
            return length;
        }

        private void SetMobHidden(Mob mob, bool hidden)
        {
            if (mob.hidden == hidden)
            {
                return;
            }
            mob.hidden = hidden;
            hiddenMobs += hidden ? 1 : -1;
            if (hidden)
            {
                foreach (Renderer renderer in mob.renderers)
                {
                    if (renderer != null && renderer.enabled)
                    {
                        renderer.enabled = false;
                        mob.offRenderers.Add(renderer);
                    }
                }
                foreach (Animator animator in mob.animators)
                {
                    if (animator != null)
                    {
                        // 렌더러가 꺼져 있으면 애니메이션 계산도 멈춘다. 컴포넌트는 켜 둬서 게임 코드가 경고 없이 쓸 수 있다.
                        animator.cullingMode = AnimatorCullingMode.CullCompletely;
                    }
                }
                return;
            }
            foreach (Renderer renderer in mob.offRenderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }
            mob.offRenderers.Clear();
            for (int i = 0; i < mob.animators.Length; i++)
            {
                if (mob.animators[i] != null)
                {
                    mob.animators[i].cullingMode = mob.cullingModes[i];
                }
            }
        }
    }
}
