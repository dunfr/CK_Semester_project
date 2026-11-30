using System;
using System.Collections.Generic;
using System.Linq;

namespace CK.SemesterProject.Battle
{
    public sealed class BattleSession
    {
        private readonly Dictionary<string, int> _actionsTaken = new Dictionary<string, int>();
        private readonly List<BattleHistoryEntry> _history = new List<BattleHistoryEntry>();
        private readonly HashSet<string> _damagedByPlayer = new HashSet<string>();
        private string _lastAfterimageHitId;
        private string _attackImprintId;

        public int GetActionCount(string actorId) => _actionsTaken.TryGetValue(actorId, out int count) ? count : 0;

        private readonly IBattleActionResolver _resolver;
        private readonly BattleRules _rules;
        private readonly Random _random;
        private readonly int _sessionSeed;
        private readonly List<int> _randomBounds = new List<int>();
        private readonly Dictionary<string, CombatantState> _combatants = new Dictionary<string, CombatantState>();
        private readonly List<string> _roster = new List<string>();
        private readonly HashSet<string> _remaining = new HashSet<string>();
        private readonly List<string> _turnOrder = new List<string>();
        private BattlePhase _phase;
        private BattleOutcome _outcome;
        private BattleEntryCondition _entryCondition;
        private string _currentActorId;
        private int _round;
        private long _turnId;
        private string _extraActorId;
        private string _openingActorId;
        private bool _isBonusAction;
        private bool _resumeActorAfterPresentation;

        private bool _playerHasUnlimitedResources;

        /// <summary>
        /// 켜면 플레이어 메모리는 늘 최대치, 폭주는 과열 직전(OverheatThreshold - 1)으로 유지되고
        /// 과열·메모리 고갈로 턴을 잃지 않는다. 켜는 즉시 현재 플레이어 상태에도 적용한다.
        /// </summary>
        public bool PlayerHasUnlimitedResources
        {
            get => _playerHasUnlimitedResources;
            set
            {
                _playerHasUnlimitedResources = value;
                foreach (string id in _combatants.Keys.ToList())
                {
                    _combatants[id] = ApplyUnlimitedResources(_combatants[id]);
                }
            }
        }

        public IReadOnlyList<BattleHistoryEntry> History { get; }
        public BattleActionResult PendingResult { get; private set; }
        public BattleRules Rules => _rules;
        public string EntryInitiatorId { get; private set; }

        // AI 선읽기는 불변 상태를 공유하고 별도 세션에만 쓴다. 실제 난수·이력은 소비하지 않는다.
        internal BattleSession PreviewAction(BattleActionRequest request)
        {
            var preview = new BattleSession(rules: _rules, randomSeed: _sessionSeed);
            foreach (int bound in _randomBounds)
            {
                preview.NextIndex(bound);
            }
            foreach (var pair in _combatants)
            {
                preview._combatants.Add(pair.Key, pair.Value);
            }
            foreach (var pair in _actionsTaken)
            {
                preview._actionsTaken.Add(pair.Key, pair.Value);
            }
            preview._roster.AddRange(_roster);
            preview._remaining.UnionWith(_remaining);
            preview._turnOrder.AddRange(_turnOrder);
            preview._damagedByPlayer.UnionWith(_damagedByPlayer);
            preview._lastAfterimageHitId = _lastAfterimageHitId;
            preview._attackImprintId = _attackImprintId;
            preview._phase = _phase;
            preview._outcome = _outcome;
            preview._entryCondition = _entryCondition;
            preview._currentActorId = _currentActorId;
            preview._round = _round;
            preview._turnId = _turnId;
            preview._extraActorId = _extraActorId;
            preview._openingActorId = _openingActorId;
            preview._isBonusAction = _isBonusAction;
            preview.EntryInitiatorId = EntryInitiatorId;
            preview._playerHasUnlimitedResources = _playerHasUnlimitedResources;
            if (!preview.TrySubmit(request, out BattleActionResult result, out _))
            {
                return null;
            }
            preview.CompletePresentation(result.ActionId);
            while (preview.PendingResult != null && preview.PendingResult.IsTurnStartEffect
                && !preview.PendingResult.WasSkipped)
            {
                preview.CompletePresentation(preview.PendingResult.ActionId);
            }
            return preview;
        }

        public BattleSession(IBattleActionResolver resolver = null, int? randomSeed = null, BattleRules rules = null)
        {
            History = _history.AsReadOnly();
            _rules = (resolver as BattleActionResolver)?.Rules ?? rules ?? new BattleRules();
            _resolver = resolver ?? new BattleActionResolver(_rules, randomSeed);
            _sessionSeed = randomSeed ?? Guid.NewGuid().GetHashCode();
            _random = new Random(_sessionSeed);
        }

        public BattleSnapshot GetSnapshot()
        {
            return new BattleSnapshot(_phase, _outcome, _entryCondition, _round, _turnId,
                _currentActorId, _roster.Select(id => _combatants[id]), _turnOrder,
                _damagedByPlayer, _lastAfterimageHitId, _attackImprintId);
        }

        public BattleSnapshot Start(IEnumerable<BattleParticipant> participants,
            BattleEntryCondition entryCondition = BattleEntryCondition.Normal, string initiatorId = null)
        {
            if (_phase != BattlePhase.NotStarted)
            {
                throw new InvalidOperationException("시작한 전투는 재초기화할 수 없습니다. 새 세션을 생성하세요.");
            }
            BattleParticipant[] roster = (participants
                ?? throw new ArgumentNullException(nameof(participants))).ToArray();
            if (!Enum.IsDefined(typeof(BattleEntryCondition), entryCondition)
                || roster.Any(participant => participant == null)
                || roster.Select(participant => participant.InstanceId).Distinct(StringComparer.Ordinal).Count() != roster.Length
                || !roster.Any(participant => participant.Data.Team == BattleTeam.Player)
                || !roster.Any(participant => participant.Data.Team == BattleTeam.Monster))
            {
                throw new ArgumentException("양 팀의 개체, 고유한 개체 ID, 유효한 진입 조건이 필요합니다.", nameof(participants));
            }

            string openingActor = null;
            if (entryCondition != BattleEntryCondition.Normal)
            {
                BattleTeam initiatingTeam = entryCondition == BattleEntryCondition.PlayerInitiated
                    ? BattleTeam.Player : BattleTeam.Monster;
                BattleParticipant initiator = initiatorId == null
                    ? roster.FirstOrDefault(unit => unit.Data.Team == initiatingTeam && unit.InitialHp > 0)
                    : roster.FirstOrDefault(unit => unit.InstanceId == initiatorId);
                if (initiatorId != null && (initiator == null || initiator.Data.Team != initiatingTeam || initiator.InitialHp <= 0))
                {
                    throw new ArgumentException("선제 행동자는 진입한 팀의 살아 있는 개체여야 합니다.", nameof(initiatorId));
                }
                openingActor = initiator?.InstanceId;
            }
            else if (initiatorId != null)
            {
                throw new ArgumentException("일반 진입에는 선제 행동자를 지정할 수 없습니다.", nameof(initiatorId));
            }

            foreach (BattleParticipant participant in roster)
            {
                _roster.Add(participant.InstanceId);
                _combatants.Add(participant.InstanceId, new CombatantState(participant.InstanceId,
                    participant.Data, participant.InitialHp,
                    (int)Math.Min(int.MaxValue, (long)participant.InitialMemory +
                        (entryCondition == BattleEntryCondition.MonsterCollision && participant.Data.Team == BattleTeam.Monster
                            ? _rules.MonsterCollisionMemoryBonus : 0)), participant.SkippedTurns,
                    rageEnergy: participant.InitialRageEnergy, isOverheated: _rules.Mechanics.EnableRage
                        && participant.InitialRageEnergy >= BattleCombatRules.OverheatThreshold,
                    elementOverride: GetPhaseElement(participant.Data, participant.InitialHp, null)));
                _combatants[participant.InstanceId] = ApplyUnlimitedResources(_combatants[participant.InstanceId]);
            }
            _entryCondition = entryCondition;
            CombatantState[] monsters = _combatants.Values.Where(unit => unit.Data.Team == BattleTeam.Monster).ToArray();
            CombatantState[] imprints = monsters.Where(unit => unit.Data.Element == BattleElement.Imprint).ToArray();
            if (monsters.Length == 3 && imprints.Length == 2)
            {
                _attackImprintId = imprints[NextIndex(imprints.Length)].InstanceId;
            }
            _outcome = EvaluateOutcome();
            if (_outcome != BattleOutcome.None)
            {
                _phase = BattlePhase.Finished;
                return GetSnapshot();
            }

            _openingActorId = openingActor;
            EntryInitiatorId = openingActor;
            BeginRound();
            SelectNextActor();
            return GetSnapshot();
        }

        public IReadOnlyList<string> GetSelectableTargets(string skillId)
        {
            if (_phase != BattlePhase.AwaitingAction)
            {
                return Array.Empty<string>();
            }
            CombatantState actor = _combatants[_currentActorId];
            SkillData skill = actor.Data.Skills.FirstOrDefault(data => data.Id == skillId);
            if (skill == null)
            {
                return Array.Empty<string>();
            }
            return Array.AsReadOnly(_roster.Where(id => IsValidTarget(actor, _combatants[id], skill)).ToArray());
        }

        public bool TrySubmit(BattleActionRequest request, out BattleActionResult result,
            out BattleActionError error)
        {
            result = null;
            error = ValidateRequest(request);
            if (error != BattleActionError.None)
            {
                return false;
            }

            BattleHitResult hit = null;
            IReadOnlyList<BattleEffect> effects;
            error = _resolver is BattleActionResolver common
                ? common.ResolveDetailed(GetSnapshot(), request, out effects, out hit)
                : _resolver.Resolve(GetSnapshot(), request, out effects);
            if (error != BattleActionError.None)
            {
                return false;
            }
            // 잘못된 계산 결과가 일부만 적용되지 않도록 모든 효과를 먼저 검증한다.
            List<BattleStateChange> changes = BuildChanges(effects);
            foreach (BattleStateChange change in changes)
            {
                _combatants[change.After.InstanceId] = change.After;
                if (_combatants[request.ActorId].Data.Team == BattleTeam.Player
                    && change.After.Data.Team == BattleTeam.Monster && change.After.Hp < change.Before.Hp)
                {
                    _damagedByPlayer.Add(change.After.InstanceId);
                    if (change.After.Data.Element == BattleElement.Afterimage)
                    {
                        _lastAfterimageHitId = change.After.InstanceId;
                    }
                    if (change.After.Data.Element == BattleElement.Imprint
                        && (_attackImprintId == null || _combatants[_attackImprintId].IsDead))
                    {
                        _attackImprintId = change.After.InstanceId;
                    }
                }
            }
            CompleteAction(request, false, changes, hit);
            result = PendingResult;
            return true;
        }

        public bool CompletePresentation(long actionId)
        {
            if (_phase != BattlePhase.AwaitingPresentation || PendingResult == null
                || PendingResult.ActionId != actionId)
            {
                return false;
            }
            BattleActionResult presented = PendingResult;
            PendingResult = null;
            if (_outcome != BattleOutcome.None)
            {
                _phase = BattlePhase.Finished;
                _currentActorId = null;
                _resumeActorAfterPresentation = false;
                _turnOrder.Clear();
                return true;
            }

            if (_resumeActorAfterPresentation)
            {
                _resumeActorAfterPresentation = false;
                _turnId++;
                _phase = BattlePhase.AwaitingAction;
                return true;
            }
            if (TryApplyImprintAfterAction(presented))
            {
                return true;
            }
            _currentActorId = null;
            if (_remaining.Count == 0 && _extraActorId == null)
            {
                BeginRound();
            }
            SelectNextActor();
            return true;
        }

        // 테스트용 치트: 플레이어의 폭주 에너지를 바로 설정한다. 폭주(과열) 임계값 바로 아래까지만 채워 행동 불능이 되지 않게 한다.
        public bool DebugSetRageEnergy(string instanceId, int rageEnergy)
        {
            if (instanceId == null || !_combatants.TryGetValue(instanceId, out CombatantState before)
                || before.Data.Team != BattleTeam.Player || before.IsDead)
            {
                return false;
            }
            int value = Math.Max(0, Math.Min(rageEnergy, BattleCombatRules.OverheatThreshold - 1));
            _combatants[instanceId] = new CombatantState(before.InstanceId, before.Data, before.Hp, before.Memory,
                before.SkippedTurns, before.IsDefending, value, before.ChainStep, before.ImprintDamage,
                before.IsOverheated, before.HasMemoryLoss, before.DefenseDamageMultiplier, before.HasAfterimageRecovery,
                before.ImprintTurns, before.HasCounterStance, before.ElementOverride);
            return true;
        }

        // 테스트용 치트: 살아 있는 몬스터를 모두 쓰러뜨려 즉시 승리로 끝낸다. 행동 입력을 기다리는 중에만 쓸 수 있다.
        public bool DebugWinBattle()
        {
            if (_phase != BattlePhase.AwaitingAction)
            {
                return false;
            }
            foreach (string id in _combatants.Keys.ToList())
            {
                CombatantState before = _combatants[id];
                if (before.Data.Team != BattleTeam.Monster || before.IsDead)
                {
                    continue;
                }
                _combatants[id] = new CombatantState(before.InstanceId, before.Data, 0, before.Memory,
                    before.SkippedTurns, before.IsDefending, before.RageEnergy, before.ChainStep, before.ImprintDamage,
                    before.IsOverheated, before.HasMemoryLoss, before.DefenseDamageMultiplier, before.HasAfterimageRecovery,
                before.ImprintTurns, before.HasCounterStance, before.ElementOverride);
            }
            _outcome = EvaluateOutcome();
            _phase = BattlePhase.Finished;
            _currentActorId = null;
            _extraActorId = null;
            _resumeActorAfterPresentation = false;
            _remaining.Clear();
            _turnOrder.Clear();
            return true;
        }

        // 테스트용 치트: 지정한 참가자의 HP·메모리를 최대로 채운다.
        public bool DebugRestore(string instanceId)
        {
            if (instanceId == null || !_combatants.TryGetValue(instanceId, out CombatantState before) || before.IsDead)
            {
                return false;
            }
            _combatants[instanceId] = new CombatantState(before.InstanceId, before.Data, before.Data.MaxHp, before.Data.MaxMemory,
                before.SkippedTurns, before.IsDefending, before.RageEnergy, before.ChainStep, before.ImprintDamage,
                before.IsOverheated, before.HasMemoryLoss, before.DefenseDamageMultiplier, before.HasAfterimageRecovery,
                before.ImprintTurns, before.HasCounterStance, before.ElementOverride);
            return true;
        }

        public BattleActionError ValidateRequest(BattleActionRequest request)
        {
            if (_phase != BattlePhase.AwaitingAction)
            {
                return BattleActionError.InvalidPhase;
            }
            if (request == null)
            {
                return BattleActionError.InvalidAction;
            }
            if (request.TurnId != _turnId)
            {
                return BattleActionError.StaleTurn;
            }
            if (request.ActorId != _currentActorId || !_combatants[_currentActorId].CanAct)
            {
                return BattleActionError.InvalidActor;
            }
            CombatantState actor = _combatants[_currentActorId];
            if (actor.Data.Team == BattleTeam.Monster && request.Kind == BattleActionKind.Defend
                && !_rules.CanMonsterDefend(actor, _combatants.Values))
            {
                return BattleActionError.InvalidAction;
            }
            if (actor.Data.MonsterProfile?.Element == BattleElement.Afterimage && request.InvestmentStage == 5)
            {
                CombatantState[] allies = _combatants.Values.Where(unit => !unit.IsDead && unit.Data.Team == BattleTeam.Monster).ToArray();
                if (allies.Length == 2 && allies.Any(unit => unit.InstanceId != actor.InstanceId && unit.Data.Element == BattleElement.Imprint))
                {
                    return BattleActionError.InvalidMemoryInvestment;
                }
            }
            int investment = request.MemoryInvestment;
            if (_resolver is BattleActionResolver && !_rules.TryGetInvestment(actor.Data, request, out investment, out _, out _, GetSnapshot()))
            {
                return BattleActionError.InvalidMemoryInvestment;
            }
            if (investment < 0 || investment > actor.Memory)
            {
                return BattleActionError.InvalidMemoryInvestment;
            }
            if (!Enum.IsDefined(typeof(BattleActionKind), request.Kind))
            {
                return BattleActionError.InvalidAction;
            }
            if (request.Kind != BattleActionKind.Skill)
            {
                if (request.SkillId != null || request.TargetId != null
                    || (request.Kind == BattleActionKind.Wait && (investment != 0 || (request.InvestmentStage ?? 0) != 0)))
                {
                    return BattleActionError.InvalidAction;
                }
                return BattleActionError.None;
            }

            SkillData skill = actor.Data.Skills.FirstOrDefault(data => data.Id == request.SkillId);
            if (skill == null)
            {
                return BattleActionError.UnknownSkill;
            }
            if (request.TargetId == null || !_combatants.TryGetValue(request.TargetId, out CombatantState target)
                || !IsValidTarget(actor, target, skill))
            {
                return BattleActionError.InvalidTarget;
            }
            if ((long)skill.MemoryCost + investment > actor.Memory)
            {
                return BattleActionError.InsufficientMemory;
            }
            if (skill.RageCost > actor.RageEnergy || (skill.RageCost > 0 && !_rules.Mechanics.EnableRage))
            {
                return BattleActionError.InsufficientRage;
            }
            return BattleActionError.None;
        }

        private static bool IsValidTarget(CombatantState actor, CombatantState target, SkillData skill)
        {
            if (target.IsDead)
            {
                return false;
            }
            switch (skill.Target)
            {
                case SkillTarget.Enemy:
                    return actor.Data.Team != target.Data.Team;
                case SkillTarget.Ally:
                    return actor.Data.Team == target.Data.Team;
                case SkillTarget.Self:
                    return actor.InstanceId == target.InstanceId;
                default:
                    return false;
            }
        }

        private List<BattleStateChange> BuildChanges(IReadOnlyList<BattleEffect> effects)
        {
            if (effects == null)
            {
                throw new InvalidOperationException("행동 실행기가 효과 목록을 반환하지 않았습니다.");
            }
            var seen = new HashSet<string>();
            var changes = new List<BattleStateChange>();
            foreach (BattleEffect effect in effects)
            {
                if (effect == null || effect.TargetId == null || !seen.Add(effect.TargetId)
                    || !_combatants.TryGetValue(effect.TargetId, out CombatantState before)
                    || before.IsDead || effect.SkippedTurns < 0
                    || effect.ChainStep < 0 || effect.ChainStep > 3 || effect.ImprintDamage < 0 || effect.ImprintTurns < 0
                    || (effect.DefenseDamageMultiplier.HasValue && (double.IsNaN(effect.DefenseDamageMultiplier.Value)
                        || effect.DefenseDamageMultiplier < 0 || effect.DefenseDamageMultiplier > 1)))
                {
                    throw new InvalidOperationException("행동 실행기의 효과 대상 또는 상태가 잘못되었습니다.");
                }
                // long으로 합산해 큰 피해·회복 값이 int 오버플로로 반전되는 것을 방지한다.
                int hp = Clamp((long)before.Hp + effect.HpDelta, before.Data.MaxHp);
                int memory = Clamp((long)before.Memory + effect.MemoryDelta, Math.Max(before.Memory, before.Data.MaxMemory));
                int skippedTurns = hp == 0 ? 0 : effect.SkippedTurns ?? before.SkippedTurns;
                var after = new CombatantState(before.InstanceId, before.Data, hp, memory, skippedTurns,
                    effect.IsDefending ?? before.IsDefending, Clamp((long)before.RageEnergy + effect.RageDelta, 100),
                    effect.ChainStep ?? before.ChainStep, effect.ImprintDamage ?? before.ImprintDamage,
                    _rules.Mechanics.EnableRage && (long)before.RageEnergy + effect.RageDelta >= BattleCombatRules.OverheatThreshold, before.HasMemoryLoss,
                    effect.DefenseDamageMultiplier ?? before.DefenseDamageMultiplier,
                    effect.HasAfterimageRecovery ?? before.HasAfterimageRecovery,
                    effect.ImprintTurns ?? (effect.ImprintDamage.HasValue ? 1 : before.ImprintTurns),
                    effect.HasCounterStance ?? before.HasCounterStance,
                    GetPhaseElement(before.Data, hp, before.ElementOverride));
                changes.Add(new BattleStateChange(before, ApplyUnlimitedResources(after)));
            }
            return changes;
        }

        private CombatantState ApplyUnlimitedResources(CombatantState state)
        {
            if (!_playerHasUnlimitedResources || state == null || state.Data.Team != BattleTeam.Player || state.IsDead)
            {
                return state;
            }
            return new CombatantState(state.InstanceId, state.Data, state.Hp, state.Data.MaxMemory, state.SkippedTurns,
                state.IsDefending, BattleCombatRules.OverheatThreshold - 1, state.ChainStep, state.ImprintDamage,
                isOverheated: false, hasMemoryLoss: false, defenseDamageMultiplier: state.DefenseDamageMultiplier,
                hasAfterimageRecovery: state.HasAfterimageRecovery, imprintTurns: state.ImprintTurns,
                hasCounterStance: state.HasCounterStance, elementOverride: state.ElementOverride);
        }

        // 실험 규칙: 보스는 남은 HP 비율에 따라 속성이 바뀐다. 실험 규칙이 없으면 현재 값을 유지한다.
        private BattleElement? GetPhaseElement(CombatantData data, int hp, BattleElement? current)
        {
            if (_rules.Experiment == null || data.BossProfile == null || hp == 0)
            {
                return current;
            }
            BattleElement element = _rules.Experiment.GetBossPhaseElement(hp, data.MaxHp);
            return element == data.Element ? (BattleElement?)null : element;
        }

        private static int Clamp(long value, int maximum)
        {
            return (int)Math.Max(0L, Math.Min(maximum, value));
        }

        private int NextIndex(int maximum)
        {
            _randomBounds.Add(maximum);
            return _random.Next(maximum);
        }

        private void BeginRound()
        {
            _round++;
            _remaining.Clear();
            foreach (string id in _roster)
            {
                if (!_combatants[id].IsDead)
                {
                    CombatantState unit = _combatants[id];
                    if (_round > 1 && _rules.EnableMemoryLoss && unit.Memory == 0 && unit.Data.InitialMemory > 0)
                    {
                        _combatants[id] = new CombatantState(id, unit.Data, unit.Hp, unit.Memory,
                            unit.SkippedTurns, unit.IsDefending, unit.RageEnergy, unit.ChainStep,
                            unit.ImprintDamage, unit.IsOverheated, hasMemoryLoss: true, defenseDamageMultiplier: unit.DefenseDamageMultiplier,
                            hasAfterimageRecovery: unit.HasAfterimageRecovery, imprintTurns: unit.ImprintTurns,
                            hasCounterStance: unit.HasCounterStance, elementOverride: unit.ElementOverride);
                    }
                    _remaining.Add(id);
                }
            }
            RebuildOrder();
        }

        private void RebuildOrder()
        {
            _remaining.RemoveWhere(id => _combatants[id].IsDead);
            List<string> candidates = _roster.Where(id => _remaining.Contains(id)).ToList();
            // 비교 함수에서 난수를 뽑으면 정렬 규칙이 깨지므로 미리 섞고 안정 정렬한다.
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int other = NextIndex(i + 1);
                string previous = candidates[i];
                candidates[i] = candidates[other];
                candidates[other] = previous;
            }
            _turnOrder.Clear();
            _turnOrder.AddRange(candidates.OrderByDescending(id => _combatants[id].Memory)
                .ThenBy(id => _combatants[id].Data.Team == BattleTeam.Player ? 0 : 1));
            if (_extraActorId != null && !_combatants[_extraActorId].IsDead)
            {
                _turnOrder.Insert(0, _extraActorId);
            }
            if (_openingActorId != null && !_combatants[_openingActorId].IsDead)
            {
                _turnOrder.Insert(0, _openingActorId);
            }
        }

        private void SelectNextActor()
        {
            _isBonusAction = _openingActorId != null || _extraActorId != null;
            _currentActorId = _openingActorId ?? _extraActorId ?? _turnOrder[0];
            _openingActorId = null;
            _extraActorId = null;
            _turnId++;
            _phase = BattlePhase.AwaitingAction;
            CombatantState actor = _combatants[_currentActorId];
            bool overheated = _rules.Mechanics.EnableRage && actor.RageEnergy >= BattleCombatRules.OverheatThreshold;
            // 같은 라운드의 강탈이나 추가 행동도 다음 자기 행동 전에 고갈을 확인한다.
            bool memoryDepleted = actor.HasMemoryLoss
                || (_rules.EnableMemoryLoss && actor.Memory == 0 && actor.Data.InitialMemory > 0);
            bool skipped = actor.SkippedTurns > 0 || overheated || memoryDepleted;
            // 실험 규칙에서는 각인 도트가 행동이 끝난 뒤 들어가므로(TryApplyImprintAfterAction) 여기서는 각인을 그대로 둔다.
            bool ticksAfterAction = _rules.Experiment != null;
            int startImprint = ticksAfterAction ? 0 : actor.ImprintDamage;
            int hp = Math.Max(0, actor.Hp - startImprint);
            // 잔상 태세는 다음 자기 행동 기회에서 끝나지만, 약점 처치 등 추가 행동에서는 유지한다.
            bool clearsStance = actor.HasCounterStance && !_isBonusAction;
            var after = new CombatantState(actor.InstanceId, actor.Data, hp,
                memoryDepleted && hp > 0 ? Clamp((long)actor.Memory + actor.Data.InitialMemory, actor.Data.MaxMemory) : actor.Memory,
                hp == 0 ? 0 : Math.Max(0, actor.SkippedTurns - 1), false,
                overheated ? 0 : actor.RageEnergy, actor.ChainStep, ticksAfterAction ? actor.ImprintDamage : 0,
                hasAfterimageRecovery: !skipped && actor.HasAfterimageRecovery,
                imprintTurns: ticksAfterAction ? actor.ImprintTurns : 0,
                hasCounterStance: actor.HasCounterStance && !clearsStance,
                elementOverride: GetPhaseElement(actor.Data, hp, actor.ElementOverride));
            if (!actor.IsDefending && startImprint == 0 && !skipped && !clearsStance)
            {
                return;
            }
            _combatants[actor.InstanceId] = after;
            if (startImprint == 0 && !skipped)
            {
                return;
            }
            // 각인은 선택 전에 별도 결과로 전달한다. 살아 있고 행동 가능하면 연출 후 같은 행동 기회를 이어간다.
            bool consumesTurn = skipped || after.IsDead;
            _resumeActorAfterPresentation = !consumesTurn;
            var request = new BattleActionRequest(_turnId, actor.InstanceId, BattleActionKind.Wait);
            CompleteAction(request, consumesTurn, new[] { new BattleStateChange(actor, after) },
                isTurnStartEffect: true, consumesTurn: consumesTurn);
        }

        // 실험 규칙: 각인 도트는 대상의 행동(행동 불능 포함) 연출이 끝난 뒤 별도 결과로 들어간다.
        private bool TryApplyImprintAfterAction(BattleActionResult presented)
        {
            bool isOwnAction = presented.Request.ActorId == _currentActorId
                && (!presented.IsTurnStartEffect || presented.WasSkipped);
            if (_rules.Experiment == null || !isOwnAction)
            {
                return false;
            }
            CombatantState actor = _combatants[_currentActorId];
            if (actor.IsDead || actor.ImprintDamage == 0)
            {
                return false;
            }
            int hp = Math.Max(0, actor.Hp - actor.ImprintDamage);
            bool keepsImprint = actor.ImprintTurns > 1;
            var after = new CombatantState(actor.InstanceId, actor.Data, hp, actor.Memory, actor.SkippedTurns,
                actor.IsDefending, actor.RageEnergy, actor.ChainStep, keepsImprint ? actor.ImprintDamage : 0,
                actor.IsOverheated, actor.HasMemoryLoss, actor.DefenseDamageMultiplier, actor.HasAfterimageRecovery,
                keepsImprint ? actor.ImprintTurns - 1 : 0, actor.HasCounterStance,
                GetPhaseElement(actor.Data, hp, actor.ElementOverride));
            _combatants[actor.InstanceId] = after;
            // 연출이 새 결과로 알아보도록 행동 번호를 새로 받는다.
            _turnId++;
            var request = new BattleActionRequest(_turnId, actor.InstanceId, BattleActionKind.Wait);
            CompleteAction(request, false, new[] { new BattleStateChange(actor, after) },
                isTurnStartEffect: true, consumesTurn: after.IsDead);
            return true;
        }

        private void CompleteAction(BattleActionRequest request, bool wasSkipped,
            IEnumerable<BattleStateChange> changes, BattleHitResult hit = null,
            bool isTurnStartEffect = false, bool consumesTurn = true)
        {
            if (!isTurnStartEffect && !wasSkipped)
            {
                _actionsTaken[request.ActorId] = GetActionCount(request.ActorId) + 1;
            }
            // 선제/연쇄 추가 행동은 이번 라운드의 기본 행동권을 소모하지 않는다.
            if (consumesTurn && !_isBonusAction)
            {
                _remaining.Remove(_currentActorId);
            }
            _outcome = EvaluateOutcome();
            bool grantsExtraAction = (hit != null && hit.GrantsExtraAction) || IsWeaknessKillBonus(request, wasSkipped, isTurnStartEffect, hit);
            if (grantsExtraAction && !_combatants[_currentActorId].IsDead && _outcome == BattleOutcome.None)
            {
                _extraActorId = _currentActorId;
            }
            _phase = BattlePhase.AwaitingPresentation;
            if (consumesTurn)
            {
                RebuildOrder();
            }
            if (_outcome != BattleOutcome.None)
            {
                _turnOrder.Clear();
                _extraActorId = null;
            }
            PendingResult = new BattleActionResult(_turnId, request, wasSkipped, _outcome, changes,
                hit, isTurnStartEffect, !wasSkipped && !isTurnStartEffect && request.Kind == BattleActionKind.Skill
                    ? (_resolver as BattleActionResolver)?.TargetHits : null, _extraActorId != null);
            _history.Add(new BattleHistoryEntry(PendingResult, _combatants[request.ActorId], _rules, GetSnapshot()));
        }

        // 실험 규칙: 플레이어가 자기 기본 행동에서 약점으로 적을 쓰러뜨리면 한 번 더 행동한다. 추가 행동에서는 다시 주지 않는다.
        private bool IsWeaknessKillBonus(BattleActionRequest request, bool wasSkipped, bool isTurnStartEffect, BattleHitResult hit)
        {
            if (_rules.Experiment == null || !_rules.Experiment.WeaknessKillGrantsExtraAction || _isBonusAction
                || wasSkipped || isTurnStartEffect || request.Kind != BattleActionKind.Skill
                || _combatants[request.ActorId].Data.Team != BattleTeam.Player)
            {
                return false;
            }
            IReadOnlyDictionary<string, BattleHitResult> hits = (_resolver as BattleActionResolver)?.TargetHits;
            return (hit != null && hit.IsWeaknessKill) || (hits != null && hits.Values.Any(value => value.IsWeaknessKill));
        }

        private BattleOutcome EvaluateOutcome()
        {
            bool hasPlayer = _combatants.Values.Any(state => !state.IsDead && state.Data.Team == BattleTeam.Player);
            bool hasMonster = _combatants.Values.Any(state => !state.IsDead && state.Data.Team == BattleTeam.Monster);
            if (!hasPlayer && !hasMonster)
            {
                return BattleOutcome.Draw;
            }
            if (!hasPlayer)
            {
                return BattleOutcome.Defeat;
            }
            return hasMonster ? BattleOutcome.None : BattleOutcome.Victory;
        }
    }
}
