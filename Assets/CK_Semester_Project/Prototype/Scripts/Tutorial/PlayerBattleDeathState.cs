namespace CK.SemesterProject.Tutorial
{
    // 사망. 쓰러지는 모션을 한 번 재생하고 마지막 자세를 유지한다.
    // 전투 대기로 돌아가지 않으며, 전투가 끝나 PlayerBattleAnimation.ExitBattle이 불리면 풀린다.
    internal sealed class PlayerBattleDeathState : PlayerBattleState
    {
        public PlayerBattleDeathState(string animatorState) : base(animatorState)
        {
        }

        public override string Name => AnimatorState;

        // 모션 길이(초). 전투 연출은 이 시간만큼 기다린다.
        public float Length { get; private set; }

        public override void Enter(PlayerBattleAnimation owner)
        {
            Length = owner.CrossFade(AnimatorState);
        }
    }
}
