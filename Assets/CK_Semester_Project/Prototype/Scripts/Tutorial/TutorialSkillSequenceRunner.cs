using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Battle;
using CK.SemesterProject.SkillSequence;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 스킬 연출 스튜디오에서 만든 스킬 시퀀스(SkillSequenceAsset)를 실제 전투에서 재생한다.
    /// 전투 컨트롤러(TutorialBattleController)와 같은 오브젝트에 두고, 스킬 ID·몬스터별로 시퀀스를 연결한다.
    /// 연결된 스킬은 기존 임시 연출(접근·기본 이펙트) 대신 시퀀스의 애니메이션·이동·이펙트·카메라 흔들림이 재생된다.
    /// </summary>
    public sealed class TutorialSkillSequenceRunner : MonoBehaviour
    {
        [Serializable]
        public sealed class PlayerSkillBinding
        {
            [Tooltip("Skill_DT 스킬 ID (예: SK00). 강화 단계 ID(SK03 등)도 따로 연결할 수 있습니다.")]
            public string SkillId;
            public SkillSequenceAsset Sequence;
            [Tooltip("이 스킬이 쓸 베기 타임라인(Slash Follow 프리팹). 비우면 아래 기본 베기 타임라인을 씁니다.")]
            public PlayableDirector SlashCutscene;
        }

        [Serializable]
        public sealed class MonsterSkillBinding
        {
            [Tooltip("이 몬스터 정의에만 쓰려면 지정합니다. 비우면 아래 속성의 몬스터 전체에 씁니다.")]
            public MonsterBattleDefinition Definition;
            [Tooltip("몬스터 정의를 비웠을 때 적용할 속성")]
            public BattleElement Element;
            [Tooltip("적 스킬 시퀀스(스튜디오에서 '적 스킬'을 켠 것)")]
            public SkillSequenceAsset Sequence;
        }

        [SerializeField, Tooltip("플레이어 스킬 ID별 시퀀스")]
        private List<PlayerSkillBinding> _playerSkills = new List<PlayerSkillBinding>();
        [SerializeField, Tooltip("몬스터 공격 시퀀스. 몬스터 정의가 맞는 줄을 먼저, 없으면 속성이 맞는 줄을 씁니다.")]
        private List<MonsterSkillBinding> _monsterSkills = new List<MonsterSkillBinding>();
        [SerializeField] private MonsterBattleDefinition _sonaDefinition;
        [SerializeField] private SonaAttackVfx _sonaAttackVfxPrefab;
        [Header("In-game Slash Cutscene")]
        [SerializeField, Tooltip("기본 베기 타임라인. 스킬 줄에 따로 지정한 타임라인이 없으면 이것을 씁니다.")]
        private PlayableDirector _slashCutscenePrefab;

        private SkillSequencePlayback _playback;
        private SkillSequenceAsset _currentSequence;

        private int _hitCount;

        private TutorialSlashCameraTimeline _slashCamera;
        private readonly Dictionary<PlayableDirector, TutorialSlashCutscenePool> _slashPools =
            new Dictionary<PlayableDirector, TutorialSlashCutscenePool>();
        private float _elapsed;
        private float _duration;
        private LevelDesign.MonsterAnimationDriver _teleportAnimationDriver;
        private bool _wasAnimationControlled;
        private SonaAttackVfx _sonaAttackVfx;

        public bool IsPlaying => _playback != null;
        public bool IsSonaAttackVfxPlaying => _sonaAttackVfx != null && _sonaAttackVfx.IsPlaying;
        public SkillSequenceAsset CurrentSequence => _playback != null ? _currentSequence : null;
        public float CurrentTime => _playback != null ? _playback.Time : 0f;
        public bool UsesEnemyTeleport => _playback?.UsesEnemyTeleport == true;
        public bool HasTeleportVfxFor(Transform actor) => _playback?.HasTeleportVfxFor(actor) == true;

        /// <summary>재생 중인 시퀀스의 타격 지점에 닿았을 때(타격 번호, 전체 타격 수). 피해 표시를 타격에 맞추는 데 쓴다.</summary>
        public event Action<int, int> HitReached;
        public bool IsSlashCameraActive => _slashCamera != null && _slashCamera.IsActive;
        /// <summary>지금 재생 중인 공격을 베기 타임라인이 연출하는지. 카메라를 넘겨받기 전·돌려준 뒤에도 참이다.</summary>
        public bool IsSlashTimelineAttack => _slashCamera != null;

        public static double GetSlashCameraEnd(TimelineAsset timeline)
        {
            return timeline.GetOutputTracks().OfType<CinemachineTrack>().Select(track => track.end).DefaultIfEmpty().Max();
        }

        public SkillSequenceAsset FindPlayerSequence(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return null;
            }
            foreach (PlayerSkillBinding binding in _playerSkills)
            {
                if (binding != null && binding.Sequence != null && string.Equals(binding.SkillId, skillId, StringComparison.OrdinalIgnoreCase))
                {
                    return binding.Sequence;
                }
            }
            return null;
        }

        public SkillSequenceAsset FindMonsterSequence(MonsterBattleDefinition definition)
        {
            if (definition != null)
            {
                foreach (MonsterSkillBinding binding in _monsterSkills)
                {
                    if (binding != null && binding.Sequence != null && binding.Definition == definition)
                    {
                        return binding.Sequence;
                    }
                }
                BattleElement element = definition.Element;
                foreach (MonsterSkillBinding binding in _monsterSkills)
                {
                    if (binding != null && binding.Sequence != null && binding.Definition == null && binding.Element == element)
                    {
                        return binding.Sequence;
                    }
                }
            }
            foreach (MonsterSkillBinding binding in _monsterSkills)
            {
                if (binding != null && binding.Sequence != null)
                {
                    return binding.Sequence;
                }
            }
            return FindPlayerSequence("SK00") ?? FindPlayerSequence("SK02") ?? FindPlayerSequence("SK01");
        }

        /// <summary>
        /// 시퀀스를 재생하고 길이(초)를 돌려준다. 이미 재생 중이면 끊고 새로 시작한다.
        /// 몬스터가 '적 스킬'이 아닌(플레이어용) 시퀀스를 쓰면 시전자 클립(푸시아 모션)을 덮어쓰지 않고
        /// 이동·이펙트만 재생해, 몬스터 자신의 공격 모션(MonsterAnimationDriver의 Attack)이 보이게 한다.
        /// startTime을 주면 시퀀스 그 시점(예: 돌진 시작)부터 재생하고, 돌려주는 길이도 그만큼 짧다.
        /// </summary>
        public float Play(SkillSequenceAsset sequence, Transform caster, IList<Transform> targets, int selectedTargetIndex,
            bool casterIsMonster = false, Camera battleCamera = null, bool usesOwnAttackMotion = false, float startTime = 0f)
        {
            Abort();
            if (sequence == null || caster == null)
            {
                return 0f;
            }
            var context = new SkillSequenceContext(caster, targets, null, selectedTargetIndex);
            if (usesOwnAttackMotion && _sonaAttackVfxPrefab != null && _sonaDefinition != null
                && caster.TryGetComponent(out TutorialMonster monster) && monster.Definition == _sonaDefinition)
            {
                _sonaAttackVfx = Instantiate(_sonaAttackVfxPrefab, transform);
                if (!_sonaAttackVfx.Bind(caster.GetComponentInChildren<LevelDesign.MonsterAnimationDriver>(), caster, context.SelectedTarget))
                {
                    Destroy(_sonaAttackVfx.gameObject);
                    _sonaAttackVfx = null;
                }
            }
            _duration = sequence.Duration;
            PlayableDirector slashPrefab = casterIsMonster ? null : FindSlashCutscene(sequence);
            if (!casterIsMonster && sequence.UseMovement && sequence.Cutscene == null
                && slashPrefab != null && slashPrefab.playableAsset is TimelineAsset timeline
                && context.SelectedTarget != null
                && TryGetComponent(out TutorialBattleController controller))
            {
                double cameraEnd = GetSlashCameraEnd(timeline);
                if (cameraEnd > 0d && sequence.ReturnEnd > sequence.ApproachStart)
                {
                    if (!_slashPools.TryGetValue(slashPrefab, out TutorialSlashCutscenePool pool))
                    {
                        pool = new TutorialSlashCutscenePool(slashPrefab, transform);
                        _slashPools.Add(slashPrefab, pool);
                    }
                    _slashCamera = new TutorialSlashCameraTimeline(pool, timeline, (float)cameraEnd, sequence,
                        controller.BattleCamera, controller.BattleBrain, context);
                    // 히트스톱 동안 시퀀스 시간이 거의 멈추므로 그만큼 실시간 길이가 늘어난다.
                    _duration = Mathf.Max(_duration + _slashCamera.ExtraRealSeconds, _slashCamera.Duration);
                }
            }
            _currentSequence = sequence;
            _playback = new SkillSequencePlayback(sequence, context,
                // usesOwnAttackMotion: 자기 공격 모션을 쓰는 몬스터(보스)는 시전 클립을 덮어쓰지 않고, 순간이동도 하지 않는다.
                // 순간이동 공격은 몬스터 자체 공격 모션(MonsterAnimationDriver)을 끄기 때문이다.
                playCasterClip: !casterIsMonster || (sequence.IsEnemySkill && !usesOwnAttackMotion),
                slashTimelineControlsVfx: _slashCamera != null,
                enemyTeleportCamera: casterIsMonster && !usesOwnAttackMotion ? battleCamera : null,
                // 보스(소나)의 낫 공격에는 일반 몬스터용 베기 이펙트를 넣지 않는다(베는 방향이 맞지 않아 이번 빌드에서 뺌).
                // 공격하러 움직이기 전에 나오는 차징 이펙트는 그대로 둔다.
                vfxEndTime: casterIsMonster && usesOwnAttackMotion ? sequence.ApproachStart : float.PositiveInfinity,
                startTime: startTime);
            _duration = Mathf.Max(_duration, _playback.Duration);
            if (_playback.UsesEnemyTeleport)
            {
                _teleportAnimationDriver = caster.GetComponentInChildren<LevelDesign.MonsterAnimationDriver>();
                if (_teleportAnimationDriver)
                {
                    _wasAnimationControlled = _teleportAnimationDriver.IsCutsceneControlled;
                    _teleportAnimationDriver.IsCutsceneControlled = true;
                }
            }
            // 베기 카메라도 같은 실제 시간 축을 쓰므로 시작 시점부터 함께 진행한다.
            _elapsed = _playback.Time;
            _hitCount = sequence.HitTimes.Count;
            _playback.HitReached += OnHitReached;
            return _duration - _elapsed;
        }

        // 강화 스킬처럼 시퀀스를 따로 둔 스킬은 그 시퀀스를 쓰는 줄에 지정한 베기 타임라인을 쓴다.
        private PlayableDirector FindSlashCutscene(SkillSequenceAsset sequence)
        {
            foreach (PlayerSkillBinding binding in _playerSkills)
            {
                if (binding != null && binding.Sequence == sequence && binding.SlashCutscene != null)
                {
                    return binding.SlashCutscene;
                }
            }
            return _slashCutscenePrefab;
        }

        /// <summary>재생 중인 시퀀스를 멈추고 시전자를 제자리로 돌린다.</summary>
        public void Abort()
        {
            if (_sonaAttackVfx != null)
            {
                _sonaAttackVfx.Stop();
                Destroy(_sonaAttackVfx.gameObject);
                _sonaAttackVfx = null;
            }
            _slashCamera?.Dispose();
            _slashCamera = null;
            if (_playback == null)
            {
                _currentSequence = null;
                return;
            }
            _playback.HitReached -= OnHitReached;
            _playback.Dispose();
            _playback = null;
            if (_teleportAnimationDriver)
                _teleportAnimationDriver.IsCutsceneControlled = _wasAnimationControlled;
            _teleportAnimationDriver = null;
            _currentSequence = null;
        }

        private void OnHitReached(int index)
        {
            HitReached?.Invoke(index, _hitCount);
        }

        // Animator가 이번 프레임 포즈를 계산한 뒤에 시퀀스 포즈를 덮어써야 보이므로 LateUpdate에서 진행한다.
        private void LateUpdate()
        {
            if (_playback == null)
            {
                return;
            }
            float previousElapsed = _elapsed;
            _elapsed += Time.deltaTime;
            // 히트스톱 구간에서는 시퀀스(플레이어 이동·애니메이션·이펙트) 시계가 거의 멈춘다.
            float sequenceDelta = _slashCamera != null
                ? _slashCamera.ToSequenceTime(_elapsed) - _slashCamera.ToSequenceTime(previousElapsed)
                : Time.deltaTime;
            _playback.Advance(sequenceDelta);
            _slashCamera?.Sample(_elapsed);
            if (_sonaAttackVfx != null)
                _sonaAttackVfx.Sample();
            if (_elapsed >= _duration && _playback.IsFinished && !IsSonaAttackVfxPlaying)
            {
                Abort();
            }
        }

        private void OnDisable()
        {
            Abort();
        }

        private void OnDestroy()
        {
            foreach (TutorialSlashCutscenePool pool in _slashPools.Values)
            {
                pool.Dispose();
            }
            _slashPools.Clear();
        }
    }
}
