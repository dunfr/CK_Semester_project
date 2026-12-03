using System.Linq;
using NUnit.Framework;

namespace CK.SemesterProject.Battle.Tests
{
    // TODO: 테스트 버전 실험 규칙 검증. 실험 규칙을 정식으로 채택하거나 버리면 함께 정리한다.
    public sealed class BattleExperimentTests
    {
        private static BattleSession Start(SkillData playerSkill, BattleExperimentRules experiment, params (int hp, BattleElement element)[] monsters)
        {
            var player = new CombatantData("p", "P", BattleTeam.Player, 1000, 100, 100, new[] { playerSkill });
            var roster = new System.Collections.Generic.List<BattleParticipant> { new BattleParticipant("p", player) };
            for (int i = 0; i < monsters.Length; i++)
            {
                var monster = new CombatantData("monster" + i, "M" + i, BattleTeam.Monster, monsters[i].hp, 100, 10,
                    new[] { new SkillData("hit", "Hit", 10, criticalChance: 0) }, monsters[i].element);
                roster.Add(new BattleParticipant("m" + i, monster));
            }
            var session = new BattleSession(randomSeed: 3, rules: new BattleRules(experiment: experiment));
            session.Start(roster);
            return session;
        }

        private static BattleActionResult Use(BattleSession session, string actor, string skill, string target)
        {
            BattleSnapshot state = session.GetSnapshot();
            Assert.That(state.CurrentActorId, Is.EqualTo(actor));
            Assert.That(session.TrySubmit(new BattleActionRequest(state.TurnId, actor, BattleActionKind.Skill, skill, target),
                out BattleActionResult result, out BattleActionError error), Is.True, error.ToString());
            return result;
        }

        private static CombatantState Unit(BattleSession session, string id)
        {
            return session.GetSnapshot().Combatants.Single(unit => unit.InstanceId == id);
        }

        // 다음 플레이어 행동 기회까지 몬스터는 대기시키고 턴 시작 효과(각인)는 그대로 넘긴다.
        private static void ReturnToPlayer(BattleSession session)
        {
            for (int i = 0; i < 20; i++)
            {
                BattleSnapshot state = session.GetSnapshot();
                if (state.Phase == BattlePhase.AwaitingPresentation)
                {
                    session.CompletePresentation(session.PendingResult.ActionId);
                    continue;
                }
                if (state.CurrentActorId == "p")
                {
                    return;
                }
                session.TrySubmit(new BattleActionRequest(state.TurnId, state.CurrentActorId, BattleActionKind.Wait), out _, out _);
            }
            Assert.Fail("플레이어 행동 기회로 돌아오지 못했습니다.");
        }

        [Test]
        public void BossPhaseElementFollowsRemainingHpRatio()
        {
            var rules = new BattleExperimentRules();
            Assert.That(rules.GetBossPhaseElement(300, 300), Is.EqualTo(BattleElement.Oblivion));
            Assert.That(rules.GetBossPhaseElement(199, 300), Is.EqualTo(BattleElement.Oblivion));
            Assert.That(rules.GetBossPhaseElement(198, 300), Is.EqualTo(BattleElement.Afterimage));
            Assert.That(rules.GetBossPhaseElement(99, 300), Is.EqualTo(BattleElement.Imprint));
        }

        [TestCase(true, BattleElement.Afterimage)]
        [TestCase(false, BattleElement.Oblivion)]
        public void BossChangesElementOnlyWithExperiment(bool useExperiment, BattleElement expected)
        {
            var first = new SkillData("skill_1", "S1", 10, BattleElement.Oblivion, criticalChance: 0);
            var second = new SkillData("skill_2", "S2", 10, BattleElement.Oblivion, criticalChance: 0);
            var boss = new CombatantData("boss", "Boss", BattleTeam.Monster, 300, 100, 10, new[] { first, second },
                BattleElement.Oblivion, monsterProfile: MonsterBehaviorProfile.CreateDefault(BattleElement.Oblivion),
                bossProfile: new BossBehaviorProfile(first.Id, second.Id, null));
            var player = new CombatantData("p", "P", BattleTeam.Player, 1000, 100, 100,
                new[] { new SkillData("imprint", "각인", 100, BattleElement.Imprint, criticalChance: 0) });
            var session = new BattleSession(randomSeed: 3, rules: new BattleRules(
                experiment: useExperiment ? new BattleExperimentRules() : null));
            session.Start(new[] { new BattleParticipant("p", player), new BattleParticipant("b", boss) });
            BattleActionResult result = Use(session, "p", "imprint", "b");
            // 각인 → 망각 약점: 100 × 1.25 = 125, 남은 175/300은 66% 아래.
            Assert.That(Unit(session, "b").Hp, Is.EqualTo(175));
            Assert.That(Unit(session, "b").CurrentElement, Is.EqualTo(expected));
            Assert.That(result.Changes.Single(change => change.After.InstanceId == "b").After.CurrentElement, Is.EqualTo(expected));
        }

        [Test]
        public void WeaknessKillGrantsOneExtraActionWithoutChaining()
        {
            var skill = new SkillData("afterimage", "잔상", 100, BattleElement.Afterimage, criticalChance: 0);
            BattleSession session = Start(skill, new BattleExperimentRules(),
                (100, BattleElement.Imprint), (100, BattleElement.Imprint), (100, BattleElement.Imprint));
            BattleActionResult first = Use(session, "p", "afterimage", "m0");
            Assert.That(first.Hit.IsWeaknessKill, Is.True);
            Assert.That(first.GrantsExtraAction, Is.True);
            session.CompletePresentation(first.ActionId);
            BattleActionResult bonus = Use(session, "p", "afterimage", "m1");
            Assert.That(bonus.Hit.IsWeaknessKill, Is.True);
            Assert.That(bonus.GrantsExtraAction, Is.False);
            session.CompletePresentation(bonus.ActionId);
            Assert.That(session.GetSnapshot().CurrentActorId, Is.EqualTo("m2"));
        }

        [Test]
        public void WeaknessKillWithoutExperimentDoesNotGrantExtraAction()
        {
            var skill = new SkillData("afterimage", "잔상", 100, BattleElement.Afterimage, criticalChance: 0);
            BattleSession session = Start(skill, null, (100, BattleElement.Imprint), (100, BattleElement.Imprint));
            BattleActionResult result = Use(session, "p", "afterimage", "m0");
            Assert.That(result.GrantsExtraAction, Is.False);
            session.CompletePresentation(result.ActionId);
            Assert.That(session.GetSnapshot().CurrentActorId, Is.EqualTo("m1"));
        }

        [Test]
        public void AwakenedImprintTicksThreeTimesAfterTargetActsWithExperiment()
        {
            var skill = new SkillData("imprint", "각인", 100, BattleElement.Imprint, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, new BattleExperimentRules(), (1000, BattleElement.None));
            Use(session, "p", "imprint", "m0");
            Assert.That(Unit(session, "m0").ImprintDamage, Is.EqualTo(15));
            Assert.That(Unit(session, "m0").ImprintTurns, Is.EqualTo(3));
            session.CompletePresentation(session.PendingResult.ActionId);
            int[] expectedHp = { 885, 870, 855 };
            for (int tick = 0; tick < 3; tick++)
            {
                // 차례가 와도 행동을 마치기 전에는 도트가 들어가지 않는다.
                Assert.That(session.GetSnapshot().CurrentActorId, Is.EqualTo("m0"));
                Assert.That(Unit(session, "m0").Hp, Is.EqualTo(tick == 0 ? 900 : expectedHp[tick - 1]));
                BattleActionResult action = Use(session, "m0", "hit", "p");
                session.CompletePresentation(action.ActionId);
                BattleActionResult dot = session.PendingResult;
                Assert.That(dot.IsTurnStartEffect, Is.True);
                Assert.That(dot.ActionId, Is.Not.EqualTo(action.ActionId));
                Assert.That(Unit(session, "m0").Hp, Is.EqualTo(expectedHp[tick]));
                ReturnToPlayer(session);
                BattleSnapshot state = session.GetSnapshot();
                Assert.That(session.TrySubmit(new BattleActionRequest(state.TurnId, "p", BattleActionKind.Wait), out _, out _), Is.True);
                session.CompletePresentation(session.PendingResult.ActionId);
            }
            Assert.That(Unit(session, "m0").ImprintDamage, Is.Zero);
            Assert.That(session.GetSnapshot().CurrentActorId, Is.EqualTo("m0"));
            BattleActionResult last = Use(session, "m0", "hit", "p");
            session.CompletePresentation(last.ActionId);
            Assert.That(Unit(session, "m0").Hp, Is.EqualTo(855));
        }

        [Test]
        public void AwakenedImprintWithoutExperimentKeepsSingleThirtyPercent()
        {
            var skill = new SkillData("imprint", "각인", 100, BattleElement.Imprint, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, null, (1000, BattleElement.None));
            Use(session, "p", "imprint", "m0");
            Assert.That(Unit(session, "m0").ImprintDamage, Is.EqualTo(30));
            Assert.That(Unit(session, "m0").ImprintTurns, Is.EqualTo(1));
        }

        [Test]
        public void AwakenedAfterimageStanceCountersUntilNextOwnTurn()
        {
            var skill = new SkillData("afterimage", "잔상", 150, BattleElement.Afterimage, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, new BattleExperimentRules(), (1000, BattleElement.None));
            BattleActionResult attack = Use(session, "p", "afterimage", "m0");
            Assert.That(Unit(session, "p").HasCounterStance, Is.True);
            session.CompletePresentation(attack.ActionId);
            BattleActionResult monsterHit = Use(session, "m0", "hit", "p");
            // 반격 = 각성 잔상 위력 150 × 40% = 60.
            Assert.That(monsterHit.Hit.CounterDamage, Is.EqualTo(60));
            Assert.That(Unit(session, "m0").Hp, Is.EqualTo(1000 - 150 - 60));
            ReturnToPlayer(session);
            Assert.That(Unit(session, "p").HasCounterStance, Is.False);
        }

        [Test]
        public void CounterStanceSurvivesWeaknessKillBonusAction()
        {
            var skill = new SkillData("afterimage", "잔상", 150, BattleElement.Afterimage, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, new BattleExperimentRules(), (100, BattleElement.Imprint), (1000, BattleElement.None));
            BattleActionResult kill = Use(session, "p", "afterimage", "m0");
            Assert.That(kill.GrantsExtraAction, Is.True);
            session.CompletePresentation(kill.ActionId);
            Assert.That(session.GetSnapshot().CurrentActorId, Is.EqualTo("p"));
            Assert.That(Unit(session, "p").HasCounterStance, Is.True);
        }

        [Test]
        public void AfterimageWithoutExperimentDoesNotCounter()
        {
            var skill = new SkillData("afterimage", "잔상", 150, BattleElement.Afterimage, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, null, (1000, BattleElement.None));
            BattleActionResult attack = Use(session, "p", "afterimage", "m0");
            Assert.That(Unit(session, "p").HasCounterStance, Is.False);
            session.CompletePresentation(attack.ActionId);
            Assert.That(Use(session, "m0", "hit", "p").Hit.CounterDamage, Is.Zero);
            Assert.That(Unit(session, "m0").Hp, Is.EqualTo(850));
        }

        [Test]
        public void AwakenedOblivionProjectileHitsLowestHpOtherEnemy()
        {
            var skill = new SkillData("oblivion", "망각", 100, BattleElement.Oblivion, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, new BattleExperimentRules(),
                (1000, BattleElement.None), (500, BattleElement.None), (800, BattleElement.None));
            BattleActionResult result = Use(session, "p", "oblivion", "m0");
            Assert.That(result.Hit.ProjectileTargetId, Is.EqualTo("m1"));
            Assert.That(result.Hit.ProjectileDamage, Is.EqualTo(50));
            Assert.That(Unit(session, "m0").Hp, Is.EqualTo(900));
            Assert.That(Unit(session, "m1").Hp, Is.EqualTo(450));
            Assert.That(Unit(session, "m2").Hp, Is.EqualTo(800));
        }

        [Test]
        public void AwakenedOblivionProjectileHitsSameTargetWhenAlone()
        {
            var skill = new SkillData("oblivion", "망각", 100, BattleElement.Oblivion, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, new BattleExperimentRules(), (1000, BattleElement.None));
            BattleActionResult result = Use(session, "p", "oblivion", "m0");
            Assert.That(result.Hit.ProjectileTargetId, Is.EqualTo("m0"));
            Assert.That(Unit(session, "m0").Hp, Is.EqualTo(850));
        }

        [Test]
        public void AwakenedOblivionWithoutExperimentHasNoProjectile()
        {
            var skill = new SkillData("oblivion", "망각", 100, BattleElement.Oblivion, criticalChance: 0, isAwakened: true);
            BattleSession session = Start(skill, null, (1000, BattleElement.None), (500, BattleElement.None));
            BattleActionResult result = Use(session, "p", "oblivion", "m0");
            Assert.That(result.Hit.ProjectileTargetId, Is.Null);
            Assert.That(Unit(session, "m1").Hp, Is.EqualTo(500));
        }

        [TestCase(BattleElement.Oblivion)]
        [TestCase(BattleElement.Afterimage)]
        [TestCase(BattleElement.Imprint)]
        public void MonsterAwakenedSkillGetsNoExperimentExtras(BattleElement element)
        {
            var player = new CombatantData("p", "P", BattleTeam.Player, 1000, 100, 100,
                new[] { new SkillData("hit", "Hit", 10, criticalChance: 0) });
            var monster = new CombatantData("monster", "M", BattleTeam.Monster, 1000, 100, 10,
                new[] { new SkillData("awakened", "각성", 10, element, criticalChance: 0, isAwakened: true) }, element);
            var session = new BattleSession(randomSeed: 3, rules: new BattleRules(experiment: new BattleExperimentRules()));
            session.Start(new[] { new BattleParticipant("p", player), new BattleParticipant("m0", monster) });
            for (int i = 0; i < 20 && session.GetSnapshot().CurrentActorId != "m0"; i++)
            {
                BattleSnapshot state = session.GetSnapshot();
                if (state.Phase == BattlePhase.AwaitingPresentation)
                {
                    session.CompletePresentation(session.PendingResult.ActionId);
                    continue;
                }
                session.TrySubmit(new BattleActionRequest(state.TurnId, state.CurrentActorId, BattleActionKind.Wait), out _, out _);
            }
            BattleActionResult result = Use(session, "m0", "awakened", "p");
            Assert.That(result.Hit.ProjectileTargetId, Is.Null);
            Assert.That(Unit(session, "m0").HasCounterStance, Is.False);
            // 각인은 기본 규칙의 1회 각인만 남고 각성 다회 도트는 붙지 않는다.
            Assert.That(Unit(session, "p").ImprintTurns, Is.EqualTo(element == BattleElement.Imprint ? 1 : 0));
        }
    }
}
