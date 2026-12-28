namespace MagneticMultiGame.Game.Player
{
    public sealed class GroundedState : IPlayerState
    {
        private readonly PlayerController owner;
        private readonly PlayerMotor motor;

        public GroundedState(PlayerController owner, PlayerMotor motor)
        {
            this.owner = owner;
            this.motor = motor;
        }

        public string Name => "Grounded";
        public void Enter() { }
        public void Exit() { }
        public void Tick() => owner.HandleActionInput();
        public void FixedTick(float dt)
        {
            if (!motor.Grounded) owner.ChangeState(owner.Airborne);
            owner.AfterMove();
        }
    }
}
