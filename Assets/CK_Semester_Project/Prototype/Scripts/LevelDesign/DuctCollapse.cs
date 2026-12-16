using System.Collections;
using CK.SemesterProject.Audio;
using Semester.Enemies;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>
    /// 03 구역 T03 덕트 b 붕괴. 플레이어가 덕트 위에 올라서면 덕트가 0.8초간 내려앉아 플레이어가 떨어지고,
    /// 소리 범위를 표시하며 지정된 적이 낙하 지점으로 이동한다. C02 덕트 b 상태: 정상 → 붕괴.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class DuctCollapse : MonoBehaviour
    {
        [SerializeField] private LevelProgress _progress;
        [SerializeField, Tooltip("함께 내려앉을 덕트 b 메시(더미 덕트 포함)")]
        private Transform[] _ductParts;
        [SerializeField, Min(0f), Tooltip("내려앉는 거리(m)")]
        private float _dropDistance = 5f;
        [SerializeField, Min(0.01f), Tooltip("하강 시간(초). 아래 '덕트 낙하 중력'이 0일 때만 쓴다. 3-5-A01 0.8초")]
        private float _dropSeconds = 0.8f;
        [SerializeField, Min(0f), Tooltip("덕트가 떨어지는 중력(m/s²). 플레이어 중력(PlayerMovement Gravity 20)과 같게 두면 같은 속도로 떨어진다. 0이면 위 하강 시간을 쓴다.")]
        private float _dropGravity = 20f;
        [SerializeField, Min(0f), Tooltip("밟던 덕트가 먼저 떨어지고, 플레이어는 이 시간(초)만큼 늦게 떨어진다(관성).")]
        private float _playerFallDelay = 0.15f;
        [SerializeField, Tooltip("소리 위치이자 적이 모일 낙하 지점")]
        private Transform _landingPoint;
        [SerializeField, Min(0f), Tooltip("소리 범위 표시 반경(m)")]
        private float _pulseRadius = 14f;
        [SerializeField, Tooltip("낙하 지점으로 모일 적(C3~C6)")]
        private EnemyStateMachine[] _investigators;
        [SerializeField] private NoisePulse _pulse;
        [SerializeField, Tooltip("덕트가 내려앉기 시작할 때 삐걱이는 소리")]
        private AudioClip _creakSound;
        [SerializeField, Tooltip("덕트가 바닥까지 떨어졌을 때 붕괴 소리")]
        private AudioClip _collapseSound;
        [SerializeField, Tooltip("붕괴 소리가 났을 때. 적 이동 프리셋의 React()를 연결하면 낙하 지점 확인 반응을 프리셋으로 정할 수 있습니다.")]
        private UnityEvent _collapsed = new UnityEvent();
        [SerializeField, Tooltip("붕괴 후 목표(출구로 이동)를 미니맵이 안내할 곳. 비우면 안내선을 숨깁니다.")]
        private Transform _objectiveTarget;

        private bool _hasCollapsed;

        public bool HasCollapsed => _hasCollapsed;

        private void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            // 씬에서 덕트 메시가 지워지면 빈 칸이 남으므로 빼고 쓴다.
            _ductParts = _ductParts == null ? null : System.Array.FindAll(_ductParts, part => part != null);
            if (_progress == null || _landingPoint == null || _ductParts == null || _ductParts.Length == 0)
            {
                Debug.LogError("DuctCollapse: 덕트 b 참조가 누락되었습니다.", this);
                enabled = false;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!enabled || _hasCollapsed || _progress.Player == null || other.transform != _progress.Player)
            {
                return;
            }
            _hasCollapsed = true;
            StartCoroutine(Collapse());
        }

        private IEnumerator Collapse()
        {
            GameSfx.Play(_creakSound);
            // 떨어지는 동안에는 덕트 충돌체를 끈다(플레이어가 덕트에 끌려 내려가거나 끼지 않게).
            // 대신 플레이어 발밑에 잠깐 보이지 않는 발판을 둬서, 덕트가 먼저 떨어지고 플레이어가 조금 늦게 떨어지게 한다.
            var partColliders = new System.Collections.Generic.List<Collider>();
            foreach (Transform part in _ductParts)
            {
                foreach (Collider partCollider in part.GetComponentsInChildren<Collider>())
                {
                    if (partCollider.enabled)
                    {
                        partCollider.enabled = false;
                        partColliders.Add(partCollider);
                    }
                }
            }
            GameObject support = CreatePlayerSupport();
            Vector3[] starts = new Vector3[_ductParts.Length];
            for (int i = 0; i < _ductParts.Length; i++)
            {
                starts[i] = _ductParts[i].position;
            }
            // 중력으로 떨어지는 시간: d = g t² / 2.
            float duration = _dropGravity > 0f ? Mathf.Sqrt(2f * _dropDistance / _dropGravity) : _dropSeconds;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                if (support != null && elapsed >= _playerFallDelay)
                {
                    Destroy(support);
                    support = null;
                }
                float progress = elapsed / duration;
                SetDrop(starts, progress * progress);
                yield return null;
            }
            SetDrop(starts, 1f);
            if (support != null)
            {
                Destroy(support);
            }
            // 바닥에 닿은 덕트는 다시 단단하게: 늦게 떨어진 플레이어가 덕트 위에 내려서고, 뒤에도 통과하지 않는다.
            foreach (Collider partCollider in partColliders)
            {
                if (partCollider != null)
                {
                    partCollider.enabled = true;
                }
            }
            GameSfx.Play(_collapseSound);
            Vector3 point = _landingPoint.position;
            if (_pulse != null)
            {
                _pulse.Play(point, _pulseRadius);
            }
            Vector3 floorPoint = NavMesh.SamplePosition(point, out NavMeshHit hit, 4f, NavMesh.AllAreas) ? hit.position : point;
            foreach (EnemyStateMachine investigator in _investigators)
            {
                if (investigator != null && investigator.isActiveAndEnabled)
                {
                    investigator.InvestigatePosition(floorPoint);
                }
            }
            _collapsed.Invoke();
            _progress.SetObjective("적을 피하거나 처치하고 출구로 이동", _objectiveTarget);
        }

        private GameObject CreatePlayerSupport()
        {
            if (_playerFallDelay <= 0f || _progress.Player == null)
            {
                return null;
            }
            Vector3 feet = _progress.Player.position;
            CharacterController controller = _progress.Player.GetComponent<CharacterController>();
            if (controller != null)
            {
                feet = _progress.Player.TransformPoint(controller.center) + Vector3.down * (controller.height * 0.5f);
            }
            var support = new GameObject("DuctCollapse_PlayerSupport");
            support.layer = 0; // Default: 플레이어 CharacterController가 부딪히는 층
            support.transform.position = feet + Vector3.down * 0.1f;
            BoxCollider box = support.AddComponent<BoxCollider>();
            box.size = new Vector3(1.5f, 0.2f, 1.5f);
            return support;
        }

        private void SetDrop(Vector3[] starts, float progress)
        {
            for (int i = 0; i < _ductParts.Length; i++)
            {
                _ductParts[i].position = starts[i] + Vector3.down * (_dropDistance * progress);
            }
        }
    }
}
