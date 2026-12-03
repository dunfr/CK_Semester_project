using CK.SemesterProject.Audio;
using UnityEngine;
using UnityEngine.Events;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>카드 리더 상호작용(I01). 카드 키가 있으면 문을 열고, 없으면 안내 후 지정 지점을 잠시 비춘다.</summary>
    public sealed class CardKeyDoor : LevelInteractable
    {
        [SerializeField] private LevelDoor _door;
        [SerializeField, Tooltip("끄면 카드 키 없이 열리는 문(푸시 바 도어 등)")]
        private bool _requiresCardKey = true;
        [SerializeField, Tooltip("지정하면 튜토리얼 카드 키 대신 이 디스펜서에서 받은 카드가 있어야 열립니다(05 구역 5-1).")]
        private CardKeyDispenser _requiredCard;
        [SerializeField, Tooltip("카드 키가 없을 때 안내 문구")]
        private string _lockedMessage = "카드 키가 필요합니다.";
        [SerializeField, Tooltip("카드 키가 없을 때 카메라 위치(선택)")]
        private Transform _lockedFocusView;
        [SerializeField, Tooltip("카드 키가 없을 때 카메라가 바라볼 지점(선택)")]
        private Transform _lockedFocusTarget;
        [SerializeField, Min(0f), Tooltip("카드 키가 없을 때 카메라 고정 시간(초)")]
        private float _lockedFocusSeconds = 0.5f;
        [SerializeField, Tooltip("문을 연 직후 실행(덕트 파손음 T01 등)")]
        private UnityEvent _opened;
        [SerializeField, Tooltip("문을 연 뒤 바꿀 현재 목표. 비우면 유지합니다(열린 문을 계속 가리키지 않게 다음 목표를 넣습니다).")]
        private string _nextObjective;
        [SerializeField, Tooltip("다음 목표를 미니맵과 화면 길 안내가 가리킬 곳")]
        private Transform _nextObjectiveTarget;
        [SerializeField, Tooltip("카드 인증 성공 소리(카드 키가 필요한 문만)")]
        private AudioClip _acceptedSound;
        [SerializeField, Tooltip("카드 키가 없을 때 인증 실패 소리")]
        private AudioClip _deniedSound;

        public override bool CanInteract => _door != null && !_door.IsOpen;
        public override string Prompt => _requiresCardKey && !HasRequiredCard ? "카드 리더 확인" : base.Prompt;

        private bool HasRequiredCard => _requiredCard != null ? _requiredCard.HasCard : Progress.HasCardKey;

        protected override void Awake()
        {
            base.Awake();
            if (_door == null)
            {
                Debug.LogError(name + ": 연결된 문이 없습니다.", this);
                enabled = false;
            }
        }

        public override void Interact()
        {
            if (_requiresCardKey && !HasRequiredCard)
            {
                GameSfx.Play(_deniedSound);
                Progress.ShowMessage(_lockedMessage, 2.5f);
                Progress.FocusCamera(_lockedFocusView, _lockedFocusTarget, _lockedFocusSeconds);
                return;
            }
            if (_requiresCardKey)
            {
                GameSfx.Play(_acceptedSound);
            }
            _door.Open();
            _opened.Invoke();
            if (!string.IsNullOrEmpty(_nextObjective))
            {
                Progress.SetObjective(_nextObjective, _nextObjectiveTarget);
            }
        }
    }
}
