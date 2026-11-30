using UnityEngine;
using UnityEngine.InputSystem;

namespace CK.SemesterProject.Effects
{
    [DisallowMultipleComponent]
    public sealed class EnemyTeleportReturnPreview : MonoBehaviour
    {
        [Header("Preview Scene")]
        [SerializeField] private Transform _actor;
        [SerializeField] private GameObject _model;
        [SerializeField] private Transform _attackPosition;
        [SerializeField] private Transform _homePosition;
        [SerializeField] private Camera _previewCamera;
        [SerializeField] private AnimationClip _attack;
        [SerializeField] private AnimationClip _idle;
        [SerializeField] private Material _bodyMaterial;
        [SerializeField] private Material _particleMaterial;

        [Header("Foreground Character")]
        [SerializeField] private GameObject _playerModel;
        [SerializeField] private AnimationClip _playerIdle;
        [SerializeField] private AnimationClip _playerHit;

        [Header("Timing (seconds)")]
        [SerializeField, Min(0)] private float _readyHold;
        [SerializeField, Min(0)] private float _approachSeconds;
        [SerializeField, Min(0)] private float _windupSeconds;
        [SerializeField, Min(0)] private float _attackLeadIn = 0.25f;
        [SerializeField, Min(0.01f)] private float _departureFlash = 0.133f;
        [SerializeField, Min(0)] private float _hiddenTime = 0.067f;
        [SerializeField, Min(0.01f)] private float _arrivalGlow = 0.43f;
        [SerializeField, Min(0.01f)] private float _particleFade = 0.53f;
        [SerializeField, Min(0)] private float _idleHold = 1.4f;
        [SerializeField, Range(0.1f, 3f)] private float _playbackSpeed = 1f;
        [SerializeField] private bool _loop = true;

        [Header("Pose and Effect Scale")]
        [SerializeField, Range(0, 1)] private float _attackPose = 0.56f;
        [SerializeField, Range(0, 1)] private float _arrivalPose = 0.79f;
        [SerializeField, Min(0)] private float _attackMotionSpeed = 0.24f;
        [SerializeField, Min(0.1f)] private float _bodyHeight = 1.65f;
        [SerializeField, Range(0, 1f)] private float _footRingOpacity = 0.62f;

        private EnemyTeleportVfx _vfx;
        private float _time;

        private float ApproachDuration => _approachSeconds > 0f
            ? Mathf.Max(_approachSeconds, _departureFlash + _hiddenTime)
            : 0f;

        public float SwingTime => _readyHold + ApproachDuration + _windupSeconds;
        public float DepartureTime => SwingTime + _attackLeadIn;
        public float HiddenTime => DepartureTime + _departureFlash;
        public float ArrivalTime => HiddenTime + _hiddenTime;
        public float SequenceEnd => ArrivalTime + Mathf.Max(_arrivalGlow, _particleFade);
        public float Duration => SequenceEnd + _idleHold;

        private void OnEnable()
        {
            if (Application.isPlaying)
                Replay();
        }

        private void LateUpdate()
        {
            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true)
            {
                Replay();
                return;
            }

            _time += Time.unscaledDeltaTime * _playbackSpeed;
            float cycle = Duration;
            if (_loop && _time >= cycle)
                _time %= cycle;
            Evaluate(_time);
        }

        [ContextMenu("Replay Return")]
        public void Replay()
        {
            _time = 0f;
            if (Application.isPlaying)
                Evaluate(0f);
        }

        public void Evaluate(float time)
        {
            if (!_actor || !_model || !_attackPosition || !_homePosition || !_previewCamera ||
                !_attack || !_idle || !_bodyMaterial || !_particleMaterial)
                return;

            time = Mathf.Max(0f, time);
            bool approaching = _approachSeconds > 0f && time < DepartureTime;
            Transform origin = approaching ? _homePosition : _attackPosition;
            Transform destination = approaching ? _attackPosition : _homePosition;
            float departure = approaching ? _readyHold + ApproachDuration - _departureFlash - _hiddenTime : DepartureTime;
            float arrival = departure + _departureFlash + _hiddenTime;
            var window = new EnemyTeleportVfx.Window(departure, arrival, _departureFlash, _hiddenTime);
            bool atDestination = time >= arrival;
            Transform marker = atDestination ? destination : origin;
            _actor.SetPositionAndRotation(marker.position, marker.rotation);

            float arrived = Mathf.InverseLerp(arrival, arrival + _arrivalGlow, time);
            SampleEnemy(time, approaching && !atDestination, !approaching && atDestination, arrived);
            SamplePlayer(time);

            _vfx ??= new EnemyTeleportVfx(transform, _model, _bodyMaterial, _particleMaterial, includeAttackArc: true);
            Transform lens = _previewCamera.transform;
            _vfx.Sample(lens, origin.position, destination.position, marker.position, time, window,
                _arrivalGlow, _particleFade, _bodyHeight, _footRingOpacity);
            _vfx.SampleAttackArc(lens, _attackPosition.position, time, SwingTime, DepartureTime, _bodyHeight);
        }

        private void SampleEnemy(float time, bool waitingAtHome, bool returned, float arrivalProgress)
        {
            if (returned && (_approachSeconds > 0f || arrivalProgress >= 1f))
            {
                _idle.SampleAnimation(_model, Mathf.Repeat(time - ArrivalTime, _idle.length));
                return;
            }

            if (waitingAtHome || time < _readyHold)
            {
                _idle.SampleAnimation(_model, Mathf.Repeat(time, _idle.length));
                return;
            }

            float pose = _attackPose + (time - SwingTime) * _attackMotionSpeed / _attack.length;
            if (returned)
                pose = Mathf.Lerp(_arrivalPose, 1f, arrivalProgress);
            _attack.SampleAnimation(_model, Mathf.Clamp01(pose) * _attack.length);
        }

        private void SamplePlayer(float time)
        {
            if (!_playerModel || !_playerIdle)
                return;

            float reactionTime = time - SwingTime;
            if (_playerHit && reactionTime >= 0f && reactionTime < _playerHit.length)
                _playerHit.SampleAnimation(_playerModel, reactionTime);
            else
                _playerIdle.SampleAnimation(_playerModel, Mathf.Repeat(time, _playerIdle.length));
        }

        private void OnDisable()
        {
            _vfx?.Dispose();
            _vfx = null;
        }
    }
}
