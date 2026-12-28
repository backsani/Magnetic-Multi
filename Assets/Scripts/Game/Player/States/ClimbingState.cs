namespace MagneticMultiGame.Game.Player
{
    /// <summary>반대 극에 붙어 있는 동안 그룹이 공통 이동을 계산하고, 각 캐릭터는 상호작용과 위험을 처리한다.</summary>
    public sealed class ClimbingState : IPlayerState
    {
        private readonly PlayerController owner;

        public ClimbingState(PlayerController owner)
        {
            this.owner = owner;
        }

        public string Name => "Bonded";
        public void Enter() { }
        public void Exit() { }
        public void Tick() => owner.HandleActionInput();

        public void FixedTick(float dt) => owner.AfterMove();
    }
}
