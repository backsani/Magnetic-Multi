namespace MagneticMultiGame.Game.Player
{
    /// <summary>발판 위 (서 있기·걷기). 자기장 안에서는 마찰이 약해져 자력에 끌려 미끄러진다</summary>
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
            motor.BeginStep(dt);
            bool jumped = motor.TryConsumeJump();
            motor.ApplyHorizontal(dt, owner.GroundAcceleration, owner.GroundDeceleration);
            motor.ApplyVertical(airborne: false);
            owner.AfterMove();

            if (!jumped && motor.CanClimb()) owner.ChangeState(owner.Climbing);
            else if (jumped || !motor.Grounded) owner.ChangeState(owner.Airborne);
        }
    }
}
