using System;
using System.Collections.Generic;
using System.Linq;

namespace CK.SemesterProject.Battle
{
    public sealed class BattleActionResult
    {
        public long ActionId { get; }
        public BattleActionRequest Request { get; }
        public bool WasSkipped { get; }
        public bool IsTurnStartEffect { get; }
        public BattleHitResult Hit { get; }
        public IReadOnlyDictionary<string, BattleHitResult> TargetHits { get; }
        // 연쇄 4단계 또는 실험 규칙의 약점 처치로 같은 행동자가 바로 한 번 더 행동한다.
        public bool GrantsExtraAction { get; }
        public BattleOutcome Outcome { get; }
        public IReadOnlyList<BattleStateChange> Changes { get; }

        internal BattleActionResult(long actionId, BattleActionRequest request, bool wasSkipped,
            BattleOutcome outcome, IEnumerable<BattleStateChange> changes, BattleHitResult hit = null, bool isTurnStartEffect = false,
            IReadOnlyDictionary<string, BattleHitResult> targetHits = null, bool grantsExtraAction = false)
        {
            GrantsExtraAction = grantsExtraAction;
            ActionId = actionId;
            Request = request;
            WasSkipped = wasSkipped;
            Hit = hit;
            TargetHits = new System.Collections.ObjectModel.ReadOnlyDictionary<string, BattleHitResult>(
                targetHits == null ? new Dictionary<string, BattleHitResult>() : targetHits.ToDictionary(pair => pair.Key, pair => pair.Value));
            IsTurnStartEffect = isTurnStartEffect;
            Outcome = outcome;
            Changes = Array.AsReadOnly(changes.ToArray());
        }
    }
}
