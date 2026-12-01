using System;
using System.Collections.Generic;
using System.Linq;

namespace CK.SemesterProject.Battle
{
    // TODO: 테스트 버전 규칙. 기획 확정 전이라 BattleRules.Experiment가 null이면 11-24 개편안 규칙만 쓴다.
    // 보스 페이즈 약점 변경, 약점 처치 추가 행동, 각성 잔상 반격·각인 도트·망각 추가 사출을 묶는다.
    public sealed class BattleExperimentRules
    {
        public bool WeaknessKillGrantsExtraAction { get; }
        // 남은 HP 비율이 이 값 이하가 되면 다음 페이즈. 내림차순.
        public IReadOnlyList<double> BossPhaseHpRatios { get; }
        // 페이즈별 보스 속성. 페이즈 수 = 비율 수 + 1.
        public IReadOnlyList<BattleElement> BossPhaseElements { get; }
        // 잔상 태세 중 피격 시 각성 잔상 위력 대비 반격 피해 비율.
        public double AfterimageCounterRatio { get; }
        // 각성 각인이 상대 행동마다 주는 스킬 데미지 대비 피해 비율과 횟수.
        public double ImprintTickRatio { get; }
        public int ImprintTicks { get; }
        // 각성 망각의 추가 사출 피해 비율((위력 + 폭주) 대비).
        public double OblivionProjectileRatio { get; }

        public BattleExperimentRules(bool weaknessKillGrantsExtraAction = true,
            IEnumerable<double> bossPhaseHpRatios = null, IEnumerable<BattleElement> bossPhaseElements = null,
            double afterimageCounterRatio = 0.4, double imprintTickRatio = 0.15, int imprintTicks = 3,
            double oblivionProjectileRatio = 0.5)
        {
            double[] ratios = (bossPhaseHpRatios ?? new[] { 0.66, 0.33 }).ToArray();
            BattleElement[] elements = (bossPhaseElements
                ?? new[] { BattleElement.Oblivion, BattleElement.Afterimage, BattleElement.Imprint }).ToArray();
            bool isDescending = ratios.Zip(ratios.Skip(1), (high, low) => high > low).All(value => value);
            if (elements.Length != ratios.Length + 1 || !isDescending
                || ratios.Any(value => double.IsNaN(value) || value <= 0 || value >= 1)
                || elements.Any(value => value == BattleElement.None || !Enum.IsDefined(typeof(BattleElement), value))
                || !IsRatio(afterimageCounterRatio) || !IsRatio(imprintTickRatio) || imprintTicks < 1
                || !IsRatio(oblivionProjectileRatio))
            {
                throw new ArgumentOutOfRangeException(nameof(bossPhaseHpRatios), "실험 규칙 값이 잘못되었습니다.");
            }
            WeaknessKillGrantsExtraAction = weaknessKillGrantsExtraAction;
            BossPhaseHpRatios = Array.AsReadOnly(ratios);
            BossPhaseElements = Array.AsReadOnly(elements);
            AfterimageCounterRatio = afterimageCounterRatio;
            ImprintTickRatio = imprintTickRatio;
            ImprintTicks = imprintTicks;
            OblivionProjectileRatio = oblivionProjectileRatio;
        }

        public int GetBossPhase(int hp, int maxHp)
        {
            int phase = 0;
            while (phase < BossPhaseHpRatios.Count && hp <= maxHp * BossPhaseHpRatios[phase])
            {
                phase++;
            }
            return phase;
        }

        public BattleElement GetBossPhaseElement(int hp, int maxHp)
        {
            return BossPhaseElements[GetBossPhase(hp, maxHp)];
        }

        private static bool IsRatio(double value)
        {
            return !double.IsNaN(value) && value >= 0 && value <= 1;
        }
    }
}
