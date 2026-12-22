namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 공중 (상승·낙하·자력 부양). 코요테 시간 안이면 점프 가능.
    /// 위쪽 자력이 몸을 받치면 낙하 추가 중력을 끄고, 낮은 점프 처리는 점프로 올라갈 때만 적용한다.
    /// </summary>
    public sealed class AirborneState : IPlayerState
    {
        private readonly PlayerController owner;
        private readonly PlayerMotor motor;

        public AirborneState(PlayerController owner, PlayerMotor motor)
        {
            this.owner = owner;
            this.motor = motor;
        }

        public string Name => motor.MagnetSupported ? "Airborne(Hover)" : "Airborne";
        public void Enter() { }
        public void Exit() { }
        public void Tick() => owner.HandleActionInput();

        public void FixedTick(float dt)
        {
            motor.BeginStep(dt);
            motor.TryConsumeJump();
            motor.ApplyHorizontal(dt, owner.AirAcceleration, owner.AirDeceleration);
            motor.ApplyVertical(airborne: true);
            owner.AfterMove();

            if (!motor.AscendingFromJump && motor.CanClimb()) owner.ChangeState(owner.Climbing);
            else if (motor.Grounded && !motor.AscendingFromJump) owner.ChangeState(owner.Grounded);
        }
    }
}
