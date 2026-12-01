namespace CK.SemesterProject.Battle
{
    public sealed class BattleHitResult
    {
        public bool IsCritical { get; }
        public int BaseDamage { get; }
        public int Damage { get; }
        public double ElementMultiplier { get; }
        // 기본 데미지에 더하는 폭주 비율. 0.2면 기본 데미지의 20%를 더한다.
        public double RageBonus { get; }
        public double CriticalMultiplier { get; }
        public double InvestmentMultiplier { get; }
        public double DefenseMultiplier { get; }
        public int ChainStepReached { get; }
        public bool GrantsExtraAction => ChainStepReached == 4;
        // 약점 배율로 대상을 쓰러뜨렸는지. 실험 규칙의 추가 행동 판정에 쓴다.
        public bool IsWeaknessKill { get; }
        // 실험 규칙: 잔상 태세 반격 피해(행동자가 받음), 각성 망각 추가 사출 대상·피해.
        public int CounterDamage { get; }
        public string ProjectileTargetId { get; }
        public int ProjectileDamage { get; }

        internal BattleHitResult(bool isCritical, int baseDamage, int damage, double elementMultiplier, double rageBonus,
            double criticalMultiplier, double investmentMultiplier, double defenseMultiplier, int chainStepReached,
            bool isWeaknessKill = false, int counterDamage = 0, string projectileTargetId = null, int projectileDamage = 0)
        {
            IsWeaknessKill = isWeaknessKill;
            CounterDamage = counterDamage;
            ProjectileTargetId = projectileTargetId;
            ProjectileDamage = projectileDamage;
            IsCritical = isCritical;
            BaseDamage = baseDamage;
            Damage = damage;
            ElementMultiplier = elementMultiplier;
            RageBonus = rageBonus;
            CriticalMultiplier = criticalMultiplier;
            InvestmentMultiplier = investmentMultiplier;
            DefenseMultiplier = defenseMultiplier;
            ChainStepReached = chainStepReached;
        }
    }
}
