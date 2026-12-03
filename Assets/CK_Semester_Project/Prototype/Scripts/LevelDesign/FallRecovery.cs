using UnityEngine;
using UnityEngine.AI;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>
    /// 플레이어가 구멍이나 맵 밖으로 떨어지면 떨어지기 조금 전 서 있던 근처 안전 지점(NavMesh 바닥)으로 되돌린다.
    /// 안전 지점이 없거나, 되돌린 직후 또 떨어지면 마지막 체크포인트(체크포인트 트리거 영역의 부활 위치)로 보낸다.
    /// 씬에 따로 놓지 않아도 LevelProgress가 시작할 때 자동으로 붙는다. 값을 바꾸려면 LevelProgress 오브젝트에 직접 추가한다.
    /// 전투·컷신·연출 잠금(엘리베이터 등) 동안에는 판단하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FallRecovery : MonoBehaviour
    {
        [SerializeField, Min(1f), Tooltip("마지막으로 서 있던 높이보다 이만큼(m) 아래로 떨어지면 되돌립니다. 덕트 붕괴처럼 일부러 떨어뜨리는 높이(약 5m)보다 크게 둡니다.")]
        private float _maxFallHeight = 10f;
        [SerializeField, Min(0f), Tooltip("가장 낮은 NavMesh 바닥보다 이만큼(m) 더 내려가면 높이와 상관없이 바로 되돌립니다.")]
        private float _belowLowestFloor = 4f;
        [SerializeField, TextArea, Tooltip("체크포인트로 되돌린 뒤 보여 줄 문구. 비우면 표시하지 않습니다.")]
        private string _message = "떨어져서 마지막 체크포인트로 돌아왔습니다.";
        [SerializeField, TextArea, Tooltip("근처 안전 지점으로 되돌린 뒤 보여 줄 문구. 비우면 표시하지 않습니다.")]
        private string _nearbyMessage = "떨어져서 근처 안전한 곳으로 돌아왔습니다.";
        [SerializeField, Min(0.05f), Tooltip("안전 지점(NavMesh 바닥에 서 있던 자리)을 기록하는 간격(초)")]
        private float _safeSampleSeconds = 0.25f;
        [SerializeField, Min(0f), Tooltip("떨어지기 직전 자리가 아니라 적어도 이만큼(초) 앞서 서 있던 자리로 되돌립니다(가장자리에서 바로 다시 떨어지지 않게).")]
        private float _safeLeadSeconds = 0.75f;
        [SerializeField, Min(0f), Tooltip("근처로 되돌린 뒤 이 시간(초) 안에 또 떨어지면 마지막 체크포인트로 보냅니다.")]
        private float _repeatFallSeconds = 4f;
        [SerializeField, Min(0.1f), Tooltip("문구 표시 시간(초)")]
        private float _messageSeconds = 2.5f;

        private LevelProgress _progress;
        private CharacterController _controller;
        private float _lastGroundY;
        private float _killHeight = float.NegativeInfinity;
        private Vector3 _safePosition;
        private bool _hasSafePosition;
        private Vector3 _candidate;
        private float _candidateTime;
        private bool _hasCandidate;
        private float _nextSampleTime;
        private Vector3 _lastPlayerPosition;
        private float _lastNearbyRecoverTime = float.NegativeInfinity;
        // 한 프레임에 이보다 멀리 움직이면 코드가 옮긴 것(엘리베이터·컷신·치트 이동)으로 보고 안전 지점을 새로 모은다.
        private const float TeleportDistance = 3f;

        private void Awake()
        {
            _progress = GetComponent<LevelProgress>();
            if (_progress == null)
            {
                _progress = FindFirstObjectByType<LevelProgress>();
            }
        }

        private void Start()
        {
            // 맵 맨 아래층을 NavMesh에서 찾아, 그보다 아래는 "맵 밖"으로 본다(씬마다 따로 높이를 적지 않아도 된다).
            Vector3[] vertices = NavMesh.CalculateTriangulation().vertices;
            if (vertices.Length > 0)
            {
                float lowest = float.PositiveInfinity;
                foreach (Vector3 vertex in vertices)
                {
                    lowest = Mathf.Min(lowest, vertex.y);
                }
                _killHeight = lowest - _belowLowestFloor;
            }
            ResetTracking();
        }

        private void Update()
        {
            Transform player = _progress != null ? _progress.Player : null;
            if (player == null || _progress.Battle == null)
            {
                return;
            }
            if (_controller == null || _controller.transform != player)
            {
                _controller = player.GetComponent<CharacterController>();
            }
            // 전투 배치·컷신·엘리베이터처럼 코드가 플레이어를 옮기는 동안에는 낙하로 보지 않는다.
            bool isTeleported = (player.position - _lastPlayerPosition).sqrMagnitude > TeleportDistance * TeleportDistance;
            _lastPlayerPosition = player.position;
            if (_controller == null || !_controller.enabled || _progress.Battle.IsInBattle || _progress.Battle.IsFieldEventPlaying()
                || isTeleported)
            {
                ResetTracking();
                return;
            }
            float y = player.position.y;
            if (_controller.isGrounded)
            {
                _lastGroundY = y;
                RecordSafePosition(player.position);
                return;
            }
            if (_lastGroundY - y < _maxFallHeight && y > _killHeight)
            {
                return;
            }
            bool isNearby = _hasSafePosition && Time.time - _lastNearbyRecoverTime > _repeatFallSeconds && HasGroundBelow(_safePosition);
            bool isRecovered = isNearby ? _progress.Battle.RecoverToPosition(_safePosition) : _progress.Battle.RecoverToRespawnPoint();
            if (isRecovered)
            {
                _lastNearbyRecoverTime = isNearby ? Time.time : float.NegativeInfinity;
                _progress.ShowMessage(isNearby ? _nearbyMessage : _message, _messageSeconds);
                ResetTracking();
            }
        }

        // NavMesh 바닥(걸어서 다니는 곳)에 서 있던 자리만 기록한다. 후보를 _safeLeadSeconds 동안 묵힌 뒤 안전 지점으로 올려,
        // 가장자리에서 미끄러져 떨어진 경우에도 몇 걸음 안쪽 자리로 돌아오게 한다.
        private void RecordSafePosition(Vector3 position)
        {
            if (Time.time < _nextSampleTime)
            {
                return;
            }
            _nextSampleTime = Time.time + _safeSampleSeconds;
            if (!NavMesh.SamplePosition(position, out NavMeshHit hit, 0.6f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - position.y) > 0.6f)
            {
                return;
            }
            if (_hasCandidate && Time.time - _candidateTime >= _safeLeadSeconds)
            {
                _safePosition = _candidate;
                _hasSafePosition = true;
                _hasCandidate = false;
            }
            if (!_hasCandidate)
            {
                _candidate = hit.position;
                _candidateTime = Time.time;
                _hasCandidate = true;
            }
        }

        // 기록한 뒤 바닥이 사라졌을 수 있으므로(덕트 붕괴 등) 되돌리기 전에 발밑을 확인한다.
        private static bool HasGroundBelow(Vector3 position)
        {
            return Physics.Raycast(position + Vector3.up, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore);
        }

        private void ResetTracking()
        {
            Transform player = _progress != null ? _progress.Player : null;
            _lastGroundY = player != null ? player.position.y : 0f;
            _lastPlayerPosition = player != null ? player.position : Vector3.zero;
            _hasSafePosition = false;
            _hasCandidate = false;
        }
    }
}
