namespace MagneticMultiGame.Game.Player
{
    /// <summary>현재 상태 하나를 들고 전환한다</summary>
    public sealed class PlayerStateMachine
    {
        public IPlayerState Current { get; private set; }

        public void ChangeState(IPlayerState next)
        {
            if (next == null || next == Current) return;
            Current?.Exit();
            Current = next;
            Current.Enter();
        }

        public void Tick() => Current?.Tick();
        public void FixedTick(float dt) => Current?.FixedTick(dt);
    }
}
