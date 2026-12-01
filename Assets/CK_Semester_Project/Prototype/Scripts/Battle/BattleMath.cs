using System;

namespace CK.SemesterProject.Battle
{
    public static class BattleMath
    {
        public static bool IsWeakness(BattleElement attack, BattleElement target)
        {
            return (attack == BattleElement.Afterimage && target == BattleElement.Imprint)
                || (attack == BattleElement.Imprint && target == BattleElement.Oblivion)
                || (attack == BattleElement.Oblivion && target == BattleElement.Afterimage);
        }

        // 대상 속성에 약점 배율을 주는 공격 속성. 무속성 대상은 None.
        public static BattleElement WeaknessOf(BattleElement target)
        {
            return target == BattleElement.Imprint ? BattleElement.Afterimage
                : target == BattleElement.Oblivion ? BattleElement.Imprint
                : target == BattleElement.Afterimage ? BattleElement.Oblivion : BattleElement.None;
        }

        public static double ElementMultiplier(BattleElement attack, BattleElement target, BattleCombatRules rules)
        {
            if (attack == BattleElement.None || target == BattleElement.None || attack == target)
            {
                return 1;
            }
            return IsWeakness(attack, target) ? rules.WeaknessMultiplier : rules.ResistanceMultiplier;
        }

        // 폭주 단계별 추가 데미지 비율(기본 데미지 대비). 91 이상은 행동 불능이라 75 구간 값을 그대로 쓴다.
        public static double RageBonus(int energy)
        {
            return energy >= 75 ? 0.35 : energy >= 45 ? 0.2 : energy >= 20 ? 0.08 : 0;
        }

        public static int RoundDamage(double value)
        {
            return (int)Math.Max(0, Math.Min(int.MaxValue, Math.Round(value, MidpointRounding.AwayFromZero)));
        }
    }
}
