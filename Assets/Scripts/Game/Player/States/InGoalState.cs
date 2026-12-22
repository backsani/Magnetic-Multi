namespace MagneticMultiGame.Game.Player
{
    /// <summary>목표 문 안: 입력·이동 없음. 숨김/충돌 끄기는 PlayerController.ApplyPresence 가 모든 PC 에서 처리</summary>
    public sealed class InGoalState : IPlayerState
    {
        private readonly PlayerMotor motor;

        public InGoalState(PlayerMotor motor) => this.motor = motor;

        public string Name => "InGoal";
        public void Enter() => motor.ResetMotion();
        public void Exit() => motor.ResetMotion();
        public void Tick() { }
        public void FixedTick(float dt) { }
    }
}
