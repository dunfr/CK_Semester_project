using UnityEngine;
using UnityEngine.Events;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>플레이어 진입 시 안내 문구·목표·체크포인트·이벤트를 실행하는 범위(T 트리거, 구역 진입).</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class LevelTriggerZone : MonoBehaviour
    {
        [SerializeField] private LevelProgress _progress;
        [SerializeField, Tooltip("한 번만 발동합니다(기획서 횟수 1회).")]
        private bool _isOnce = true;
        [SerializeField, TextArea, Tooltip("진입 시 표시할 문구(대사 등). 비우면 표시하지 않습니다.")]
        private string _message;
        [SerializeField, Min(0.1f), Tooltip("문구 표시 시간(초)")]
        private float _messageSeconds = 3f;
        [SerializeField, Tooltip("진입 시 바꿀 현재 목표. 비우면 유지합니다.")]
        private string _objective;
        [SerializeField, Tooltip("바꾼 목표를 미니맵이 노란 선으로 안내할 곳. 비우면 안내선을 숨깁니다.")]
        private Transform _objectiveTarget;
        [SerializeField, Tooltip("진입 시 한글 위치. 비우면 유지합니다.")]
        private string _areaName;
        [SerializeField, Tooltip("진입 시 영문 위치. 비우면 유지합니다.")]
        private string _areaNameEnglish;
        [SerializeField, Tooltip("진입 시 층 표기(예: 1F). 비우면 유지합니다.")]
        private string _floor;
        [SerializeField, Tooltip("진입 시 스토리 번호. 비우면 유지합니다.")]
        private string _storyNumber;
        [SerializeField, Tooltip("진입 시 한글 스토리 제목. 비우면 유지합니다.")]
        private string _storyTitle;
        [SerializeField, Tooltip("진입 시 영문 스토리 제목. 비우면 유지합니다.")]
        private string _storyTitleEnglish;
        [SerializeField, Tooltip("전투 패배 시 이 위치(진입 시점의 플레이어 위치)에서 다시 시작합니다.")]
        private bool _isCheckpoint;
        [SerializeField, Tooltip("체크포인트의 부활 위치. 비우면 진입한 순간의 플레이어 위치를 씁니다.")]
        private Transform _respawnPoint;
        [SerializeField] private UnityEvent _entered;

        private bool _hasFired;

        /// <summary>전투 패배 시 다시 시작하는 체크포인트인지(치트 이동 목록에도 쓴다).</summary>
        public bool IsCheckpoint => _isCheckpoint;
        /// <summary>진입 시 표시하는 한글 위치 이름(없으면 빈 문자열).</summary>
        public string AreaName => _areaName ?? string.Empty;

        private void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            if (_progress == null)
            {
                Debug.LogError(name + ": LevelProgress 참조가 없습니다.", this);
                enabled = false;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!enabled || (_isOnce && _hasFired) || _progress.Player == null || other.transform != _progress.Player)
            {
                return;
            }
            _hasFired = true;
            _progress.ShowMessage(_message, _messageSeconds);
            // 층을 먼저 바꿔 두어야 장소가 바뀌며 뜨는 배너에 새 층이 함께 나온다.
            _progress.SetFloor(_floor);
            if (!string.IsNullOrEmpty(_areaName) || !string.IsNullOrEmpty(_areaNameEnglish))
            {
                _progress.SetArea(_areaName, _areaNameEnglish);
            }
            if (!string.IsNullOrEmpty(_storyNumber) || !string.IsNullOrEmpty(_storyTitle)
                || !string.IsNullOrEmpty(_storyTitleEnglish))
            {
                _progress.SetStory(_storyNumber, _storyTitle, _storyTitleEnglish);
            }
            if (!string.IsNullOrEmpty(_objective))
            {
                _progress.SetObjective(_objective, _objectiveTarget);
            }
            if (_isCheckpoint)
            {
                _progress.Battle.SetRespawnPoint(_respawnPoint != null ? _respawnPoint.position : _progress.Player.position);
            }
            _entered.Invoke();
        }
    }
}
