using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CK.SemesterProject.Tutorial
{
    // 플레이어 이동 FSM의 주인. 입력을 모아 현재 상태에 넘기고, 상태가 고른 다음 상태로 바꾼다.
    // 상태(Idle / Walk / Run / Jump)는 PlayerMovementState를 상속한 클래스이며, 들어올 때 Animator Controller의 같은 이름 상태 모션을 재생한다.
    // Controller에 그 상태들이 없으면(다른 씬의 UnityChan 등) 기존처럼 Speed / Direction 파라미터만 넘긴다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMovement : MonoBehaviour
    {
        [SerializeField] private Transform _cameraTransform;
        [SerializeField, Min(0f)] private float _moveSpeed = 4.5f;
        // 이동 방향으로 몸을 돌릴 때 빠르게 출발해 끝에서 부드럽게 멈춘다(일정 속도로 돌다 뚝 멈추면 딱딱해 보인다).
        // 값이 클수록 느긋하게 돈다. 0.07이면 반대 방향(180도)의 절반을 약 0.06초, 90%를 약 0.14초에 돈다. 0이면 즉시 돈다.
        [SerializeField, Range(0f, 0.3f), Tooltip("몸을 돌리는 부드러움(초). 클수록 느긋하게 돌고 0이면 즉시 돕니다.")]
        private float _turnSmoothTime = 0.07f;
        [SerializeField, Min(0f)] private float _gravity = 20f;
        [SerializeField] private Animator _animator;
        [SerializeField, Tooltip("Speed 파라미터 방식 Controller에서 실제 이동 속도를 Idle 0, Walk 0.5, Run 1로 전달합니다.")]
        private bool _normalizeAnimationSpeed;

        [SerializeField, Min(1f), Tooltip("달리기 시 기본 이동 속도 배율.")]
        private float _sprintMultiplier = 1.8f;
        [SerializeField, Min(0f), Tooltip("Space 점프로 오르는 높이(m). 점프 모션에서 몸이 떠오르는 높이(약 0.5m)에 맞춘다.")]
        private float _jumpHeight = .5f;
        [SerializeField, Min(0f), Tooltip("Space를 누른 뒤 발이 땅을 떠날 때까지의 시간(초). 점프 모션 앞부분의 웅크림 길이에 맞춘다.")]
        private float _jumpTakeoffDelay = .1f;
        private bool _isSprintToggled;

        public bool IsSprinting { get; private set; }
        public bool IsSprintToggled => _isSprintToggled;
        public float CurrentMoveSpeed => IsSprinting ? _moveSpeed * _sprintMultiplier : _moveSpeed;
        public string CurrentMovementStateName => _currentState?.Name ?? "Idle";

        internal PlayerMovementState IdleState { get; } = new PlayerIdleState();
        internal PlayerMovementState WalkState { get; } = new PlayerWalkState();
        internal PlayerMovementState RunState { get; } = new PlayerRunState();
        internal PlayerMovementState JumpState { get; } = new PlayerJumpState();
        internal float WalkSpeed => _moveSpeed;
        internal float RunSpeed => _moveSpeed * _sprintMultiplier;
        internal float JumpTakeoffDelay => _jumpTakeoffDelay;
        // 마지막 이동에서 발밑이 땅에 닿았다.
        internal bool IsGrounded => _controller.isGrounded;

        public void ToggleSprint()
        {
            if (isActiveAndEnabled)
            {
                _isSprintToggled = !_isSprintToggled;
            }
        }

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int DirectionId = Animator.StringToHash("Direction");
        // 걷기·달리기 중 벽에 막혔다고 보는 실제 속도(GetNormalizedAnimationSpeed 값). 경계에서 모션이 깜빡이지 않도록 들어갈 때와 나올 때를 나눈다.
        private const float BlockedEnterSpeed = .05f;
        private const float BlockedExitSpeed = .15f;
        private CharacterController _controller;
        private bool _hasSpeedParameter;
        private bool _hasDirectionParameter;
        private bool _usesStateAnimations;
        private int _playingAnimationHash;
        private bool _showsBlockedPose;
        private readonly HashSet<int> _reportedMissingAnimations = new HashSet<int>();
        private float _verticalSpeed;
        private float _turnVelocity;
        private bool _isInputLocked;
        private PlayerMovementState _currentState;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (_animator == null)
            {
                foreach (Animator candidate in GetComponentsInChildren<Animator>())
                {
                    if (candidate.enabled && candidate.runtimeAnimatorController != null)
                    {
                        _animator = candidate;
                        break;
                    }
                }
            }
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                if (_animator.runtimeAnimatorController != null)
                {
                    foreach (AnimatorControllerParameter parameter in _animator.parameters)
                    {
                        if (parameter.type != AnimatorControllerParameterType.Float)
                        {
                            continue;
                        }
                        _hasSpeedParameter |= parameter.nameHash == SpeedId;
                        _hasDirectionParameter |= parameter.nameHash == DirectionId;
                    }
                }
            }
            if (_cameraTransform == null && Camera.main != null)
            {
                _cameraTransform = Camera.main.transform;
            }
            ChangeState(IdleState);
        }

        // 자식 Animator가 초기화된 뒤에 Controller 구성을 확인하고 현재 상태의 모션을 바로 재생한다.
        private void Start()
        {
            _usesStateAnimations = _animator != null && _animator.runtimeAnimatorController != null
                && HasAnimation(IdleState) && HasAnimation(WalkState) && HasAnimation(RunState);
            if (_usesStateAnimations)
            {
                _animator.Play(_currentState.AnimatorStateHash, 0, 0f);
                _playingAnimationHash = _currentState.AnimatorStateHash;
            }
        }

        // 꺼져 있는 동안 다른 모션(전투 대기 등)으로 바뀌었을 수 있으므로, 다시 켜지면 현재 상태의 모션으로 돌아간다.
        private void OnEnable()
        {
            if (_usesStateAnimations && _currentState != null)
            {
                _playingAnimationHash = 0;
                PlayStateAnimation(_currentState);
            }
        }

        private void Update()
        {
            if (_isInputLocked)
            {
                // 상태도 바꾸지 않아야 다른 동작(필드 공격) 모션을 이동 모션이 덮지 않는다. 중력만 받는다.
                MoveCharacter(Vector2.zero, 0f);
                return;
            }
            bool isShiftHeld = Keyboard.current != null
                && Keyboard.current.leftShiftKey.isPressed;
            Move(ReadMovement(), isShiftHeld, ReadJumpPressed());
        }

        private void Move(Vector2 input, bool isShiftHeld, bool isJumpPressed)
        {
            var movementInput = new PlayerMovementInput(input, _isSprintToggled || isShiftHeld, isJumpPressed);
            ChangeState(_currentState.GetNextState(this, movementInput));
            _currentState.Tick(this, movementInput);
            if (!_usesStateAnimations)
            {
                UpdateAnimation(input);
            }
        }

        private void ChangeState(PlayerMovementState nextState)
        {
            if (nextState == _currentState)
            {
                return;
            }

            _currentState?.Exit(this);
            _currentState = nextState;
            // Enter에서 직전 상태의 달리기 여부를 볼 수 있도록(점프는 뛰기 직전 속도를 유지한다) 들어간 뒤에 바꾼다.
            nextState.Enter(this);
            IsSprinting = nextState.IsSprinting;
        }

        // States choose horizontal movement; grounding and gravity apply in every state.
        internal void MoveCharacter(Vector2 input, float moveSpeed)
        {
            Vector3 forward = _cameraTransform != null ? _cameraTransform.forward : Vector3.forward;
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = Vector3.forward;
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 direction = forward * input.y + right * input.x;
            if (direction.sqrMagnitude > 0.001f)
            {
                float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                float yaw = _turnSmoothTime > 0f
                    ? Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref _turnVelocity, _turnSmoothTime)
                    : targetYaw;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            else
            {
                _turnVelocity = 0f;
            }

            if (_controller.isGrounded && _verticalSpeed < 0f)
            {
                _verticalSpeed = -2f;
            }

            _verticalSpeed -= _gravity * Time.deltaTime;
            CollisionFlags collisions = _controller.Move(
                (direction * moveSpeed + Vector3.up * _verticalSpeed) * Time.deltaTime);
            if ((collisions & CollisionFlags.Below) != 0 && _verticalSpeed < 0f)
            {
                _verticalSpeed = -2f;
            }
            // 점프 중 머리가 천장에 닿으면 더 오르지 않고 떨어진다.
            if ((collisions & CollisionFlags.Above) != 0 && _verticalSpeed > 0f)
            {
                _verticalSpeed = 0f;
            }
        }

        /// <summary>순간이동(체크포인트 복귀 등) 직후 떨어지던 속도를 지워 곧바로 다시 낙하하지 않게 한다.</summary>
        public void ResetFall()
        {
            _verticalSpeed = 0f;
        }

        // 점프 상태가 발을 뗄 때 부른다. _jumpHeight까지 오르는 위쪽 속도를 주고, 내려오는 것은 MoveCharacter의 중력에 맡긴다.
        internal void TakeOff()
        {
            _verticalSpeed = Mathf.Sqrt(2f * _gravity * _jumpHeight);
        }

        // 상태가 들어올 때 그 상태의 모션으로 넘어간다.
        internal void PlayStateAnimation(PlayerMovementState state)
        {
            _showsBlockedPose = false;
            CrossFadeTo(state, state.AnimatorStateHash);
        }

        // 같은 상태를 처음부터 다시 할 때(착지 동작 중 다시 점프) 그 모션도 처음부터 재생한다.
        internal void RestartStateAnimation(PlayerMovementState state)
        {
            _playingAnimationHash = 0;
            PlayStateAnimation(state);
        }

        /// <summary>필드 공격처럼 다른 동작을 하는 동안 이동·점프 입력과 이동 모션 전환을 막는다. 중력은 계속 받는다.</summary>
        public void SetInputLocked(bool isLocked)
        {
            _isInputLocked = isLocked;
        }

        /// <summary>다른 모션(필드 선제공격 등)을 잠깐 재생한 뒤 현재 이동 상태의 모션으로 되돌린다.</summary>
        public void ReplayStateAnimation()
        {
            if (_usesStateAnimations && _currentState != null)
            {
                RestartStateAnimation(_currentState);
            }
        }

        // 반복하지 않는 상태 모션(점프)을 끝까지 재생했는지. 그 모션을 재생하지 못하는 Controller라면 기다릴 것이 없으므로 끝난 것으로 본다.
        internal bool HasFinishedStateAnimation(PlayerMovementState state)
        {
            if (!_usesStateAnimations || _playingAnimationHash != state.AnimatorStateHash
                || _animator == null || !_animator.isActiveAndEnabled)
            {
                return true;
            }

            AnimatorStateInfo info = _animator.IsInTransition(0)
                ? _animator.GetNextAnimatorStateInfo(0)
                : _animator.GetCurrentAnimatorStateInfo(0);
            return info.shortNameHash == state.AnimatorStateHash && info.normalizedTime >= 1f;
        }

        // 걷기·달리기 중 벽에 막혀 실제로 거의 움직이지 못하면 Idle 모션을 보여 준다(제자리 걸음 방지).
        // 상태는 그대로 두므로 다시 움직이면 곧바로 그 상태의 모션으로 돌아간다.
        internal void UpdateBlockedPose(PlayerMovementState state)
        {
            float speed = GetNormalizedAnimationSpeed();
            bool blocked = _showsBlockedPose ? speed < BlockedExitSpeed : speed < BlockedEnterSpeed;
            if (blocked == _showsBlockedPose)
            {
                return;
            }

            _showsBlockedPose = blocked;
            CrossFadeTo(state, blocked ? IdleState.AnimatorStateHash : state.AnimatorStateHash);
        }

        // Controller에 없는 상태(모션이 아직 없는 상태)로는 넘어가지 않고 지금 모션을 유지한다.
        private void CrossFadeTo(PlayerMovementState state, int animationHash)
        {
            if (!_usesStateAnimations || animationHash == _playingAnimationHash
                || _animator == null || !_animator.isActiveAndEnabled)
            {
                return;
            }
            if (!_animator.HasState(0, animationHash))
            {
                if (_reportedMissingAnimations.Add(animationHash))
                {
                    Debug.LogWarning($"Animator Controller에 '{state.AnimatorStateName}' 상태가 없어 이전 모션을 유지합니다.", _animator);
                }
                return;
            }

            _animator.CrossFadeInFixedTime(animationHash, state.AnimationFadeDuration, 0);
            _playingAnimationHash = animationHash;
        }

        private bool HasAnimation(PlayerMovementState state) => _animator.HasState(0, state.AnimatorStateHash);

        private void UpdateAnimation(Vector2 input)
        {
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                if (_hasSpeedParameter)
                {
                    float speed = _normalizeAnimationSpeed
                        ? GetNormalizedAnimationSpeed()
                        : input.magnitude * (IsSprinting ? _sprintMultiplier : 1f);
                    _animator.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
                }
                if (_hasDirectionParameter)
                {
                    _animator.SetFloat(DirectionId, 0f);
                }
            }
        }

        private float GetNormalizedAnimationSpeed()
        {
            if (_moveSpeed <= 0f)
            {
                return 0f;
            }

            float horizontalSpeed = Vector3.ProjectOnPlane(_controller.velocity, Vector3.up).magnitude;
            if (_sprintMultiplier <= 1f)
            {
                return Mathf.Clamp01(horizontalSpeed / _moveSpeed) * (IsSprinting ? 1f : 0.5f);
            }
            if (horizontalSpeed <= _moveSpeed)
            {
                return Mathf.Clamp01(horizontalSpeed / _moveSpeed) * 0.5f;
            }

            return Mathf.Lerp(0.5f, 1f,
                Mathf.InverseLerp(_moveSpeed, _moveSpeed * _sprintMultiplier, horizontalSpeed));
        }

        private static Vector2 ReadMovement()
        {
            Keyboard keyboard = Keyboard.current;
            if (!GameInputFocus.HasFocus || !GameInputFocus.IsCursorLocked || keyboard == null)
            {
                return Vector2.zero;
            }

            return Vector2.ClampMagnitude(new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f)), 1f);
        }

        // 이동 키처럼 게임 화면에 마우스가 잠겨 있을 때만 Space를 점프로 읽는다.
        private static bool ReadJumpPressed()
        {
            Keyboard keyboard = Keyboard.current;
            return GameInputFocus.HasFocus && GameInputFocus.IsCursorLocked
                && keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
        }

        public void Teleport(Vector3 position)
        {
            bool wasEnabled = _controller.enabled;
            _controller.enabled = false;
            Vector3 delta = position - transform.position;
            transform.position = position;
            _verticalSpeed = 0;
            _controller.enabled = wasEnabled;
            var follow = GetComponentInChildren<Unity.Cinemachine.CinemachineCamera>();
            if (follow != null)
            {
                follow.PreviousStateIsValid = false;
            }
            if (Camera.main != null)
            {
                Camera.main.transform.position += delta;
            }
            Physics.SyncTransforms();
        }

        // 이동을 끄면(전투 진입 등) Idle로 돌아가 대기 모션을 재생한다.
        private void OnDisable()
        {
            _verticalSpeed = 0f;
            ChangeState(IdleState);
            _isSprintToggled = false;
            if (!_usesStateAnimations && _hasSpeedParameter && _animator != null
                && _animator.runtimeAnimatorController != null)
            {
                _animator.SetFloat(SpeedId, 0f);
            }
        }
    }
}
