using System;

namespace CK.SemesterProject.Battle
{
    // UI와 실행기에 전달되는 불변 상태. 변경은 BattleSession에서만 반영한다.
    public sealed class CombatantState
    {
        public string InstanceId { get; }
        public CombatantData Data { get; }
        public int Hp { get; }
        public int Memory { get; }
        public int SkippedTurns { get; }
        public bool IsDefending { get; }
        public double? DefenseDamageMultiplier { get; }
        public int RageEnergy { get; }
        public int ChainStep { get; }
        public int ImprintDamage { get; }
        // 각인이 남은 발동 횟수. 기본 각인은 1, 실험 규칙의 각성 각인은 여러 번 발동한다.
        public int ImprintTurns { get; }
        // 실험 규칙: 각성 잔상을 쓴 뒤 다음 자기 행동 기회까지 피격 시 반격한다.
        public bool HasCounterStance { get; }
        // 실험 규칙: 보스 페이즈로 바뀐 현재 속성. null이면 정의 속성.
        public BattleElement? ElementOverride { get; }
        public BattleElement CurrentElement => ElementOverride ?? Data.Element;
        public bool IsOverheated { get; }
        public bool HasMemoryLoss { get; }
        public bool HasAfterimageRecovery { get; }
        public bool IsDead => Hp == 0;
        public bool CanAct => !IsDead && SkippedTurns == 0 && !IsOverheated && !HasMemoryLoss;

        internal CombatantState(string instanceId, CombatantData data, int hp, int memory, int skippedTurns,
            bool isDefending = false, int rageEnergy = 0, int chainStep = 0, int imprintDamage = 0,
            bool isOverheated = false, bool hasMemoryLoss = false, double? defenseDamageMultiplier = null,
            bool hasAfterimageRecovery = false, int imprintTurns = 1, bool hasCounterStance = false,
            BattleElement? elementOverride = null)
        {
            InstanceId = instanceId;
            Data = data;
            Hp = hp;
            Memory = memory;
            SkippedTurns = skippedTurns;
            IsDefending = !IsDead && isDefending;
            DefenseDamageMultiplier = IsDefending ? defenseDamageMultiplier : null;
            RageEnergy = data.Team == BattleTeam.Player ? rageEnergy : 0;
            ChainStep = IsDead ? 0 : chainStep;
            ImprintDamage = IsDead ? 0 : imprintDamage;
            IsOverheated = data.Team == BattleTeam.Player && !IsDead && isOverheated;
            HasMemoryLoss = !IsDead && hasMemoryLoss;
            HasAfterimageRecovery = !IsDead && hasAfterimageRecovery;
            ImprintTurns = ImprintDamage == 0 ? 0 : Math.Max(1, imprintTurns);
            HasCounterStance = !IsDead && hasCounterStance;
            ElementOverride = elementOverride;
        }
    }
}
