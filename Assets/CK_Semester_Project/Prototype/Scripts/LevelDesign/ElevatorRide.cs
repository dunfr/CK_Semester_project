using System.Collections;
using CK.SemesterProject.Audio;
using CK.SemesterProject.SkillSequence;
using TMPro;
using UnityEngine;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>02 구역 층수 조작 데스크(2-5). 탑승한 플레이어와 엘리베이터 카를 하층까지 옮기고 층수 패널(2-4)을 갱신한다.</summary>
    public sealed class ElevatorRide : LevelInteractable
    {
        private const float RumbleFrequency = 9f;

        [SerializeField, Tooltip("함께 이동할 카 구성 요소(더미 카 메시, 패널, 데스크, 이 트리거 등)")]
        private Transform[] _carParts;
        [SerializeField, Tooltip("플레이어가 이 범위 안에 있어야 운행합니다.")]
        private BoxCollider _boardingZone;
        [SerializeField, Tooltip("이동량(m). 음수면 아래로 내려갑니다.")]
        private float _travelHeight = -55f;
        [SerializeField, Min(0.1f), Tooltip("운행 시간(초)")]
        private float _travelSeconds = 7f;
        [SerializeField, Tooltip("출발하는 층. 시작 캡슐방이 있는 층이다. 0 이하는 지하(0 = B1).")]
        private int _departureFloor = 4;
        [SerializeField, Tooltip("도착하는 층. 0 이하는 지하(0 = B1). 운행 중 층 표시는 출발 층에서 도착 층까지 고르게 바뀐다.")]
        private int _arrivalFloor = 1;
        [SerializeField, Min(0f), Tooltip("출발·도착할 때 화면이 아래로 덜컹 꺼지는 깊이(m)")]
        private float _joltDepth = 0.12f;
        [SerializeField, Min(0.05f), Tooltip("덜컹 한 번이 끝나는 시간(초)")]
        private float _joltSeconds = 0.35f;
        [SerializeField, Min(0f), Tooltip("운행 중 가장 빠를 때 화면이 떨리는 세기(도)")]
        private float _rumbleDegrees = 0.25f;
        [SerializeField, Tooltip("출발 시 닫을 문(선택)")]
        private LevelDoor _departureDoor;
        [SerializeField, Tooltip("켜면 출발 시 닫은 문이 카와 함께 내려가고, 도착하면 도착 문과 같이 열린다.")]
        private bool _departureDoorRidesCar = true;
        [SerializeField, Tooltip("도착 후 열 문")]
        private LevelDoor _arrivalDoor;
        [SerializeField, Tooltip("도착 소리")]
        private AudioClip _arrivalSound;
        [SerializeField, Tooltip("층수 패널 표시")]
        private TMP_Text[] _floorDisplays;
        [SerializeField, Tooltip("도착 후 목표(복도 구역 통과)를 미니맵이 안내할 곳. 비우면 안내선을 숨깁니다.")]
        private Transform _objectiveTarget;

        private bool _hasArrived;
        private bool _isMoving;
        private Vector3 _doorOffset;

        private bool MovesDepartureDoor => _departureDoorRidesCar && _departureDoor != null;

        public override bool CanInteract => !_hasArrived && !_isMoving;

        protected override void Awake()
        {
            base.Awake();
            // 씬에서 삭제된 구성 요소가 목록에 남아 있어도 운행이 멈추지 않도록 빈 항목을 제외한다.
            _carParts = _carParts == null ? new Transform[0] : System.Array.FindAll(_carParts, part => part != null);
            _floorDisplays = _floorDisplays == null ? new TMP_Text[0] : System.Array.FindAll(_floorDisplays, display => display != null);
            if (_carParts == null || _carParts.Length == 0 || _boardingZone == null || _arrivalDoor == null)
            {
                Debug.LogError(name + ": 엘리베이터 참조가 누락되었습니다.", this);
                enabled = false;
                return;
            }
            SetFloorDisplays(0);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            // 운행 도중 꺼지면 코루틴이 멈춰 흔들림이 남으므로 지운다.
            if (_isMoving)
            {
                SkillCameraShake.Clear();
            }
        }

        public override void Interact()
        {
            if (!_boardingZone.bounds.Contains(Progress.Player.position + Vector3.up * 0.5f))
            {
                Progress.ShowMessage("엘리베이터 안에 탑승한 뒤 조작하세요.", 2f);
                return;
            }
            StartCoroutine(Ride());
        }

        private IEnumerator Ride()
        {
            _isMoving = true;
            Progress.LockControls(this);
            if (_departureDoor != null)
            {
                _departureDoor.CloseImmediately();
            }
            Transform player = Progress.Player;
            CharacterController controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            Vector3[] starts = new Vector3[_carParts.Length];
            for (int i = 0; i < _carParts.Length; i++)
            {
                starts[i] = _carParts[i].position;
            }
            Vector3 playerStart = player.position;
            Camera view = Camera.main;
            for (float elapsed = 0f; elapsed < _travelSeconds; elapsed += Time.deltaTime)
            {
                float progress = elapsed / _travelSeconds;
                MoveCar(starts, playerStart, Mathf.SmoothStep(0f, 1f, progress));
                // 4t(1-t)는 SmoothStep 속도를 0~1로 맞춘 값이라, 가장 빠른 중간에 가장 크게 떤다.
                ShakeCamera(view, elapsed, 4f * progress * (1f - progress));
                yield return null;
            }
            MoveCar(starts, playerStart, 1f);
            // 멈추는 순간 한 번 더 덜컹인 뒤 문을 연다.
            for (float elapsed = 0f; elapsed < _joltSeconds; elapsed += Time.deltaTime)
            {
                ShakeCamera(view, elapsed, 0f);
                yield return null;
            }
            SkillCameraShake.Clear();
            Physics.SyncTransforms();
            controller.enabled = true;
            _hasArrived = true;
            GameSfx.Play(_arrivalSound);
            _arrivalDoor.Open();
            if (MovesDepartureDoor)
            {
                _departureDoor.Open();
            }
            Progress.Battle.SetRespawnPoint(player.position);
            // 화면의 장소 배너에 붙는 층 표기도 도착 층으로 바꾼다.
            Progress.SetFloor(GetFloorLabel(_arrivalFloor));
            Progress.UnlockControls(this);
            Progress.SetObjective("복도 구역 통과", _objectiveTarget);
            _isMoving = false;
        }

        private void MoveCar(Vector3[] starts, Vector3 playerStart, float progress)
        {
            Vector3 offset = Vector3.up * (_travelHeight * progress);
            for (int i = 0; i < _carParts.Length; i++)
            {
                _carParts[i].position = starts[i] + offset;
            }
            Progress.Player.position = playerStart + offset;
            if (MovesDepartureDoor)
            {
                _departureDoor.Translate(offset - _doorOffset);
                _doorOffset = offset;
            }
            SetFloorDisplays(progress);
        }

        // 화면 흔들림은 렌더링 직전에만 더해져 카메라 추적·게임 로직에는 영향이 없다.
        private void ShakeCamera(Camera view, float sinceJolt, float speed)
        {
            float jolt = sinceJolt < _joltSeconds ? Mathf.Sin(Mathf.PI * sinceJolt / _joltSeconds) : 0f;
            float noiseTime = Time.time * RumbleFrequency;
            Vector3 rumble = new Vector3(Mathf.PerlinNoise(noiseTime, 0f) - 0.5f, Mathf.PerlinNoise(0f, noiseTime) - 0.5f, 0f)
                * (2f * _rumbleDegrees * speed);
            SkillCameraShake.SetOffset(view, Vector3.down * (_joltDepth * jolt), rumble);
        }

        private static string GetFloorLabel(int floor)
        {
            return floor >= 1 ? floor + "F" : "B" + (1 - floor);
        }

        // progress: 0(출발 층) ~ 1(도착 층). 한 층을 다 지난 뒤에 숫자가 바뀐다.
        private void SetFloorDisplays(float progress)
        {
            int passed = Mathf.FloorToInt(Mathf.Abs(_arrivalFloor - _departureFloor) * Mathf.Clamp01(progress) + 0.001f);
            string label = GetFloorLabel((int)Mathf.MoveTowards(_departureFloor, _arrivalFloor, passed));
            foreach (TMP_Text display in _floorDisplays)
            {
                if (display != null)
                {
                    display.text = label;
                }
            }
        }
    }
}
