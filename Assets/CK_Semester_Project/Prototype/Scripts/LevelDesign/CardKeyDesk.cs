using System.Collections;
using CK.SemesterProject.Audio;
using UnityEngine;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>콘솔 데스크의 카드 키(C01: 데스크 안 → 올라옴 → 보유). 올라온 뒤 F로 획득(I03).</summary>
    public sealed class CardKeyDesk : LevelInteractable
    {
        [SerializeField, Tooltip("데스크 안에 숨겨 둔 카드 키")]
        private Transform _cardKey;
        [SerializeField, Tooltip("카드 키가 올라왔을 때의 위치")]
        private Transform _raisedPoint;
        [SerializeField, Min(0.01f), Tooltip("카드 키 상승 시간(초). 끝에서 천천히 멈추며 스르륵 올라온다.")]
        private float _raiseSeconds = 1.2f;
        [SerializeField, Tooltip("카드 키를 얻은 뒤 미니맵이 길을 안내할 곳(열 문 등). 비우면 안내선을 숨깁니다.")]
        private Transform _objectiveTarget;
        [SerializeField, Tooltip("카드 키가 올라올 때 소리")]
        private AudioClip _raiseSound;
        [SerializeField, Tooltip("카드 키를 얻었을 때 소리")]
        private AudioClip _acquiredSound;

        public bool IsRaised { get; private set; }

        /// <summary>카드 키가 다 올라오기까지 걸리는 시간(초). 연출 카메라 길이를 맞출 때 쓴다.</summary>
        public float RaiseSeconds => _raiseSeconds;
        public override bool CanInteract => IsRaised && !Progress.HasCardKey;

        protected override void Awake()
        {
            base.Awake();
            if (_cardKey == null || _raisedPoint == null)
            {
                Debug.LogError(name + ": 카드 키 또는 상승 위치가 없습니다.", this);
                enabled = false;
            }
        }

        public IEnumerator Raise()
        {
            if (IsRaised)
            {
                yield break;
            }
            Vector3 start = _cardKey.position;
            _cardKey.gameObject.SetActive(true);
            GameSfx.Play(_raiseSound);
            for (float elapsed = 0f; elapsed < _raiseSeconds; elapsed += Time.deltaTime)
            {
                // 처음엔 조금 빠르게, 끝에서는 천천히 멈춘다(ease-out cubic).
                float t = 1f - Mathf.Pow(1f - elapsed / _raiseSeconds, 3f);
                _cardKey.position = Vector3.LerpUnclamped(start, _raisedPoint.position, t);
                yield return null;
            }
            _cardKey.position = _raisedPoint.position;
            IsRaised = true;
        }

        public override void Interact()
        {
            _cardKey.gameObject.SetActive(false);
            GameSfx.Play(_acquiredSound);
            Progress.GiveCardKey();
            Progress.SetObjective("카드 키로 문 열기", _objectiveTarget);
        }
    }
}
