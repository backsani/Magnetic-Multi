namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 서로 당기는 플레이어의 몸을 타고 오르는 중. 옆에 맞닿아 그쪽으로 누르는 동안 중력 없이 올라가고,
    /// 정수리를 넘거나 키를 떼거나 당김이 끊기면 Airborne 으로 (위에 올라서면 이어서 Grounded). 오르는 중에는 점프 없음
    /// </summary>
    public sealed class ClimbingState : IPlayerState
    {
        private readonly PlayerController owner;
        private readonly PlayerMotor motor;

        public ClimbingState(PlayerController owner, PlayerMotor motor)
        {
            this.owner = owner;
            this.motor = motor;
        }

        public string Name => "Climbing";
        public void Enter() { }
        public void Exit() => motor.EndClimb();
        public void Tick() => owner.HandleActionInput();

        public void FixedTick(float dt)
        {
            motor.BeginStep(dt);
            bool climbing = motor.ApplyClimb();
            if (!climbing)
            {
                motor.ApplyHorizontal(dt, owner.AirAcceleration, owner.AirDeceleration);
                motor.ApplyVertical(airborne: true);
            }
            owner.AfterMove();

            if (!climbing && !owner.IsDead) owner.ChangeState(owner.Airborne); // AfterMove 에서 쓰러졌으면 덮어쓰지 않음
        }
    }
}
