namespace MagneticMultiGame.Game.Player
{
    public sealed class AirborneState : IPlayerState
    {
        private readonly PlayerController owner;
        private readonly PlayerMotor motor;

        public AirborneState(PlayerController owner, PlayerMotor motor)
        {
            this.owner = owner;
            this.motor = motor;
        }

        public string Name => "Airborne";
        public void Enter() { }
        public void Exit() { }
        public void Tick() => owner.HandleActionInput();
        public void FixedTick(float dt)
        {
            if (motor.Grounded) owner.ChangeState(owner.Grounded);
            owner.AfterMove();
        }
    }
}
