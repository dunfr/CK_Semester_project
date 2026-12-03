using System;
using System.Collections.Generic;
using System.Linq;

namespace CK.SemesterProject.Battle
{
    // 실행과 예측은 같은 계산식을 사용하되 예측은 난수를 소비하지 않는다.
    public sealed class BattleActionResolver : IBattleActionResolver
    {
        private readonly BattleRules _rules;
        private readonly Random _random;
        public BattleRules Rules => _rules;
        public IReadOnlyDictionary<string, BattleHitResult> TargetHits { get; private set; }
            = new Dictionary<string, BattleHitResult>();

        public BattleActionResolver(BattleRules rules = null, int? randomSeed = null)
        {
            _rules = rules ?? new BattleRules();
            _random = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
        }

        public BattleActionError Resolve(BattleSnapshot snapshot, BattleActionRequest request,
            out IReadOnlyList<BattleEffect> effects)
        {
            return ResolveDetailed(snapshot, request, out effects, out _);
        }

        public BattleActionError ResolveDetailed(BattleSnapshot snapshot, BattleActionRequest request,
            out IReadOnlyList<BattleEffect> effects, out BattleHitResult hit)
        {
            if (request.Kind == BattleActionKind.Skill && snapshot.Combatants
                .First(state => state.InstanceId == request.ActorId).Data.Skills
                .First(skill => skill.Id == request.SkillId).IsAreaOfEffect)
            {
                return ResolveArea(snapshot, request, null, out effects, out hit);
            }
            bool isCritical = false;
            if (request.Kind == BattleActionKind.Skill)
            {
                CombatantState actor = snapshot.Combatants.First(state => state.InstanceId == request.ActorId);
                SkillData skill = actor.Data.Skills.First(data => data.Id == request.SkillId);
                isCritical = skill.Target == SkillTarget.Enemy && skill.Power > 0 && Roll(GetCriticalChance(actor, skill));
            }
            return ResolveOutcome(snapshot, request, isCritical, out effects, out hit);
        }

        public double GetCriticalChance(CombatantState actor, SkillData skill)
        {
            return skill.CriticalChance ?? Math.Min(1, (actor.Data.BaseCriticalChance
                ?? _rules.Mechanics.CriticalChance) + skill.BonusCriticalChance);
        }

        private bool Roll(double probability)
        {
            return probability >= 1 || (probability > 0 && _random.NextDouble() < probability);
        }

        // 회피가 없어 스킬은 항상 맞는다. AI와 예상 피해는 일반·치명타 결과를 확률 가중해 평가한다.
        public BattleActionError ResolveOutcome(BattleSnapshot snapshot, BattleActionRequest request,
            bool isCritical, out IReadOnlyList<BattleEffect> effects, out BattleHitResult hit)
        {
            TargetHits = new Dictionary<string, BattleHitResult>();
            if (request.Kind == BattleActionKind.Skill && snapshot.Combatants
                .First(state => state.InstanceId == request.ActorId).Data.Skills
                .First(skill => skill.Id == request.SkillId).IsAreaOfEffect)
            {
                return ResolveArea(snapshot, request, isCritical, out effects, out hit);
            }
            BattleActionError error = ResolveSingle(snapshot, request, isCritical, out effects, out hit);
            if (hit != null)
            {
                TargetHits = new Dictionary<string, BattleHitResult> { [request.TargetId] = hit };
            }
            return error;
        }

        private BattleActionError ResolveArea(BattleSnapshot snapshot, BattleActionRequest request,
            bool? fixedCritical, out IReadOnlyList<BattleEffect> effects, out BattleHitResult hit)
        {
            effects = Array.Empty<BattleEffect>();
            hit = null;
            var hits = new Dictionary<string, BattleHitResult>();
            TargetHits = hits;
            CombatantState actor = snapshot.Combatants.First(unit => unit.InstanceId == request.ActorId);
            SkillData skill = actor.Data.Skills.First(data => data.Id == request.SkillId);
            var changes = new List<BattleEffect>();
            int memoryDelta = 0;
            int rageDelta = 0;
            bool afterimage = false;
            bool first = true;
            foreach (CombatantState target in snapshot.Combatants.Where(unit => !unit.IsDead && unit.Data.Team != actor.Data.Team))
            {
                bool critical = fixedCritical ?? (skill.Power > 0 && Roll(GetCriticalChance(actor, skill)));
                var single = new BattleActionRequest(request.TurnId, request.ActorId, request.Kind, request.SkillId,
                    target.InstanceId, request.MemoryInvestment, request.InvestmentStage);
                BattleActionError error = ResolveSingle(snapshot, single, critical, out IReadOnlyList<BattleEffect> part,
                    out BattleHitResult targetHit);
                if (error != BattleActionError.None)
                {
                    return error;
                }
                hits.Add(target.InstanceId, targetHit);
                if (hit == null || targetHit.GrantsExtraAction)
                {
                    hit = targetHit;
                }
                BattleEffect actorEffect = part.FirstOrDefault(effect => effect.TargetId == actor.InstanceId);
                BattleEffect targetEffect = part.First(effect => effect.TargetId == target.InstanceId);
                _rules.TryGetInvestment(actor.Data, request, out int investmentCost, out _, out _, snapshot);
                int paid = skill.MemoryCost + investmentCost;
                int gain = (actorEffect?.MemoryDelta ?? 0) + paid;
                int capacity = Math.Max(0, actor.Data.MaxMemory - (actor.Memory + memoryDelta - (first ? paid : 0)));
                int recovered = Math.Min(gain + targetEffect.MemoryDelta, capacity);
                // 회복 상한은 공유한다. 플레이어 망각의 최소 회복분은 대상 소모와 분리해 합산한다.
                int stolen = Math.Min(-targetEffect.MemoryDelta, capacity - recovered);
                changes.Add(new BattleEffect(target.InstanceId, targetEffect.HpDelta, -stolen,
                    targetEffect.SkippedTurns, isDefending: targetEffect.IsDefending,
                    chainStep: targetEffect.ChainStep, imprintDamage: targetEffect.ImprintDamage,
                    imprintTurns: targetEffect.ImprintTurns));
                memoryDelta += recovered + stolen - (first ? paid : 0);
                if (first)
                {
                    rageDelta = actorEffect?.RageDelta ?? 0;
                }
                afterimage |= actorEffect?.HasAfterimageRecovery == true;
                first = false;
            }
            changes.Insert(0, new BattleEffect(actor.InstanceId, memoryDelta: memoryDelta, rageDelta: rageDelta,
                hasAfterimageRecovery: afterimage));
            effects = changes.AsReadOnly();
            return BattleActionError.None;
        }

        private BattleActionError ResolveSingle(BattleSnapshot snapshot, BattleActionRequest request,
            bool isCritical, out IReadOnlyList<BattleEffect> effects, out BattleHitResult hit)
        {
            effects = Array.Empty<BattleEffect>();
            hit = null;
            CombatantState actor = snapshot.Combatants.First(state => state.InstanceId == request.ActorId);
            if (request.Kind == BattleActionKind.Wait)
            {
                if (actor.HasAfterimageRecovery)
                {
                    effects = new[] { new BattleEffect(actor.InstanceId, hasAfterimageRecovery: false) };
                }
                return BattleActionError.None;
            }
            if (!_rules.TryGetInvestment(actor.Data, request, out int investmentCost,
                out double investmentMultiplier, out int defenseReduction, snapshot))
            {
                return BattleActionError.InvalidMemoryInvestment;
            }
            if (investmentCost > actor.Memory)
            {
                return BattleActionError.InsufficientMemory;
            }
            if (request.Kind == BattleActionKind.Defend)
            {
                int reduction = Math.Min(actor.RageEnergy, defenseReduction);
                // 회복 예약은 bool이라, 행동자의 잔상 스킬이 각성 스킬이면 각성 회복량을 쓴다.
                bool isAwakenedAfterimage = actor.Data.Skills.Any(data => data.IsAwakened && data.Element == BattleElement.Afterimage);
                int afterimageRecovery = isAwakenedAfterimage
                    ? _rules.Mechanics.AwakenedAfterimageRecovery : _rules.Mechanics.AfterimageRecovery;
                int defenseRecovery = actor.HasAfterimageRecovery && _rules.Mechanics.EnableElementEffects
                    ? Math.Min(afterimageRecovery, Math.Max(0, actor.Data.MaxMemory - (actor.Memory - investmentCost))) : 0;
                effects = new[] { new BattleEffect(actor.InstanceId, memoryDelta: -investmentCost + defenseRecovery,
                    isDefending: true, rageDelta: -reduction,
                    defenseDamageMultiplier: actor.Data.MonsterProfile?.Element == BattleElement.Afterimage
                        ? Math.Max(0, _rules.DefenseDamageMultiplier - 2 * (investmentMultiplier - 1))
                        : _rules.DefenseDamageMultiplier, hasAfterimageRecovery: false) };
                return BattleActionError.None;
            }
            SkillData skill = actor.Data.Skills.First(data => data.Id == request.SkillId);
            if (skill.RageCost > actor.RageEnergy || (skill.RageCost > 0 && !_rules.Mechanics.EnableRage))
            {
                return BattleActionError.InsufficientRage;
            }
            long cost = (long)skill.MemoryCost + investmentCost;
            if (cost > actor.Memory)
            {
                return BattleActionError.InsufficientMemory;
            }
            CombatantState target = snapshot.Combatants.First(state => state.InstanceId == request.TargetId);
            BattleCombatRules mechanics = _rules.Mechanics;
            bool hostile = actor.Data.Team != target.Data.Team;
            bool elementEffects = hostile && mechanics.EnableElementEffects && skill.HasElementEffect;
            int oblivionSteal = skill.IsAwakened ? mechanics.AwakenedOblivionSteal : mechanics.OblivionSteal;
            double imprintRatio = skill.IsAwakened ? mechanics.AwakenedImprintRatio : mechanics.ImprintRatio;
            int chain = 0;
            bool hasChain = hostile && target.Data.Team == BattleTeam.Monster && target.Data.WeaknessChain.Count == 4;
            if (hasChain)
            {
                chain = skill.Element == target.Data.WeaknessChain[target.ChainStep]
                    ? target.ChainStep + 1 : skill.Element == target.Data.WeaknessChain[0] ? 1 : 0;
            }
            BattleExperimentRules experiment = _rules.Experiment;
            // 실험 규칙의 각성 추가 효과(망각 사출·잔상 반격·각인 다회 도트)는 플레이어 전용이다.
            bool hasAwakenedExtras = experiment != null && skill.IsAwakened && actor.Data.Team == BattleTeam.Player;
            double element = chain > 0 ? mechanics.WeaknessMultiplier
                : BattleMath.ElementMultiplier(skill.Element, target.CurrentElement, mechanics);
            double rageBonus = mechanics.EnableRage ? BattleMath.RageBonus(actor.RageEnergy) : 0;
            double critical = isCritical ? actor.Data.CriticalDamageMultiplier ?? mechanics.CriticalMultiplier : 1;
            double investment = investmentMultiplier;
            double defense = target.IsDefending ? target.DefenseDamageMultiplier ?? _rules.DefenseDamageMultiplier : 1;
            // 11-24 개편안: (기본 스킬 데미지 + 폭주) × 약점 여부 × 메모리 투자 × 치명타. 폭주는 기본 데미지의 %를 더한다.
            double damage = skill.Power + skill.Power * rageBonus;
            // 0 배율과 큰 수의 곱도 NaN이 되지 않게 0 피해를 먼저 확정한다.
            int roundedDamage = damage == 0 || element == 0 || defense == 0 ? 0
                : BattleMath.RoundDamage(damage * element * investment * critical * defense);
            bool isWeaknessKill = hostile && element > 1 && roundedDamage >= target.Hp;
            int counter = GetCounterDamage(experiment, actor, target, roundedDamage);
            CombatantState projectileTarget = hasAwakenedExtras ? GetProjectileTarget(experiment, snapshot, skill, target) : null;
            int projectile = projectileTarget == null ? 0 : BattleMath.RoundDamage(damage * experiment.OblivionProjectileRatio
                * BattleMath.ElementMultiplier(skill.Element, projectileTarget.CurrentElement, mechanics)
                * (projectileTarget.IsDefending ? projectileTarget.DefenseDamageMultiplier ?? _rules.DefenseDamageMultiplier : 1));
            hit = new BattleHitResult(isCritical, skill.Power, roundedDamage, element, rageBonus, critical,
                investment, defense, chain, isWeaknessKill, counter, projectileTarget?.InstanceId, projectile);

            int remaining = actor.Memory - (int)cost;
            long recovery = skill.MemoryRecovery;
            bool afterimage = elementEffects && skill.Element == BattleElement.Afterimage;
            int recovered = (int)Math.Min(recovery, Math.Max(0L, (long)actor.Data.MaxMemory - remaining));
            remaining += recovered;
            long steal = skill.MemorySteal;
            if (elementEffects && skill.Element == BattleElement.Oblivion)
            {
                steal += oblivionSteal;
            }
            int stolen = actor.InstanceId == target.InstanceId ? 0
                : (int)Math.Min(steal, Math.Min(target.Memory, Math.Max(0, actor.Data.MaxMemory - remaining)));
            int received = stolen;
            if (elementEffects && skill.Element == BattleElement.Oblivion
                && actor.Data.Team == BattleTeam.Player && target.Data.Team == BattleTeam.Monster)
            {
                // 10-23 확정: 적 메모리가 강탈량보다 적어도 강탈량만큼 회복. 최대 메모리는 넘지 않는다.
                received = Math.Max(stolen, Math.Min(oblivionSteal,
                    Math.Max(0, actor.Data.MaxMemory - remaining)));
            }
            int actorDelta = -(int)cost + recovered + received;
            int rageGain = mechanics.EnableRage && actor.Data.Team == BattleTeam.Player ? skill.RageGain - skill.RageCost : 0;
            int? imprint = elementEffects && skill.Element == BattleElement.Imprint
                ? BattleMath.RoundDamage(roundedDamage * imprintRatio) : (int?)null;
            int? imprintTurns = imprint.HasValue ? 1 : (int?)null;
            if (imprint.HasValue && hasAwakenedExtras)
            {
                // 실험 규칙: 각성 각인은 1회 대신 상대 행동마다 나눠서 여러 번 피해를 준다.
                imprint = BattleMath.RoundDamage(roundedDamage * experiment.ImprintTickRatio);
                imprintTurns = experiment.ImprintTicks;
            }
            bool counterStance = hasAwakenedExtras && hostile && skill.Element == BattleElement.Afterimage;
            int? skipped = skill.InflictedSkippedTurns > 0
                ? Math.Max(target.SkippedTurns, skill.InflictedSkippedTurns) : (int?)null;
            int? nextChain = hasChain ? (chain == 4 ? 0 : chain) : (int?)null;
            if (actor.InstanceId == target.InstanceId)
            {
                effects = new[] { new BattleEffect(actor.InstanceId, -roundedDamage, actorDelta,
                    skipped, rageDelta: rageGain, chainStep: nextChain, imprintDamage: imprint,
                    hasAfterimageRecovery: afterimage, imprintTurns: imprintTurns) };
            }
            else
            {
                var changes = new List<BattleEffect>();
                if (actorDelta != 0 || rageGain != 0 || afterimage || actor.HasAfterimageRecovery || counter > 0 || counterStance)
                {
                    changes.Add(new BattleEffect(actor.InstanceId, -counter, actorDelta, rageDelta: rageGain,
                        hasAfterimageRecovery: afterimage, hasCounterStance: counterStance ? true : (bool?)null));
                }
                bool projectileOnTarget = projectileTarget != null && projectileTarget.InstanceId == target.InstanceId;
                changes.Add(new BattleEffect(target.InstanceId, -roundedDamage - (projectileOnTarget ? projectile : 0), -stolen,
                    skipped, isDefending: hostile ? false : (bool?)null, chainStep: nextChain, imprintDamage: imprint,
                    imprintTurns: imprintTurns));
                if (projectileTarget != null && !projectileOnTarget)
                {
                    changes.Add(new BattleEffect(projectileTarget.InstanceId, -projectile));
                }
                effects = changes.AsReadOnly();
            }
            return BattleActionError.None;
        }

        // 실험 규칙: 잔상 태세인 대상이 맞고도 살아 있으면 각성 잔상 위력의 일부로 공격자에게 반격한다.
        private int GetCounterDamage(BattleExperimentRules experiment, CombatantState actor, CombatantState target, int damage)
        {
            if (experiment == null || !target.HasCounterStance || actor.Data.Team == target.Data.Team
                || damage <= 0 || damage >= target.Hp)
            {
                return 0;
            }
            SkillData afterimage = target.Data.Skills.FirstOrDefault(data => data.IsAwakened && data.Element == BattleElement.Afterimage);
            return afterimage == null ? 0 : BattleMath.RoundDamage(afterimage.Power * experiment.AfterimageCounterRatio
                * BattleMath.ElementMultiplier(BattleElement.Afterimage, actor.CurrentElement, _rules.Mechanics));
        }

        // 실험 규칙: 각성 망각은 주 대상 말고 HP가 가장 낮은 다른 적에게 한 번 더 사출한다. 적이 하나면 주 대상.
        private static CombatantState GetProjectileTarget(BattleExperimentRules experiment, BattleSnapshot snapshot,
            SkillData skill, CombatantState target)
        {
            if (experiment == null || !skill.IsAwakened || skill.Element != BattleElement.Oblivion || skill.IsAreaOfEffect)
            {
                return null;
            }
            return snapshot.Combatants
                .Where(unit => !unit.IsDead && unit.Data.Team == target.Data.Team && unit.InstanceId != target.InstanceId)
                .OrderBy(unit => unit.Hp).FirstOrDefault() ?? target;
        }
    }
}
