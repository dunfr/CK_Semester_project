namespace CK.SemesterProject.Battle
{
    // 다음 기능 브랜치의 계산기가 반환할 상태 변화. 세션이 전부 검증한 후 일괄 적용한다.
    public sealed class BattleEffect
    {
        public string TargetId { get; }
        public double? DefenseDamageMultiplier { get; }
        public int HpDelta { get; }
        public int MemoryDelta { get; }
        public int? SkippedTurns { get; }
        public bool? IsDefending { get; }
        public int RageDelta { get; }
        public int? ChainStep { get; }
        public int? ImprintDamage { get; }
        public bool? HasAfterimageRecovery { get; }
        public int? ImprintTurns { get; }
        public bool? HasCounterStance { get; }

        public BattleEffect(string targetId, int hpDelta = 0, int memoryDelta = 0, int? skippedTurns = null,
            bool? isDefending = null, int rageDelta = 0, int? chainStep = null, int? imprintDamage = null,
            double? defenseDamageMultiplier = null, bool? hasAfterimageRecovery = null, int? imprintTurns = null,
            bool? hasCounterStance = null)
        {
            TargetId = targetId;
            DefenseDamageMultiplier = defenseDamageMultiplier;
            HpDelta = hpDelta;
            MemoryDelta = memoryDelta;
            SkippedTurns = skippedTurns;
            IsDefending = isDefending;
            RageDelta = rageDelta;
            ChainStep = chainStep;
            ImprintDamage = imprintDamage;
            HasAfterimageRecovery = hasAfterimageRecovery;
            ImprintTurns = imprintTurns;
            HasCounterStance = hasCounterStance;
        }
    }
}
