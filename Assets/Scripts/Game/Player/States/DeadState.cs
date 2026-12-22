using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 쓰러짐: 호스트에 알린 뒤 재시작(ResetTo)까지 제자리에 멈춘다.
    /// 호스트가 재시작하지 않으면(스테이지 시작 직후 보호 시간 등) timeout 뒤 공중 상태로 돌아가 다시 판정한다.
    /// </summary>
    public sealed class DeadState : IPlayerState
    {
        private readonly PlayerController owner;
        private readonly PlayerMotor motor;
        private readonly float timeout;
        private float elapsed;

        public DeadState(PlayerController owner, PlayerMotor motor, float timeout)
        {
            this.owner = owner;
            this.motor = motor;
            this.timeout = timeout;
        }

        public string Name => "Dead";

        public void Enter()
        {
            elapsed = 0f;
            motor.SetFrozen(true);
            owner.ReportDeath();
        }

        public void Exit() => motor.SetFrozen(false);
        public void Tick() { }

        public void FixedTick(float dt)
        {
            elapsed += dt;
            if (elapsed < timeout) return;
            Debug.LogWarning("[플레이어] 재시작 신호가 오지 않아 다시 움직일 수 있게 합니다.");
            owner.ChangeState(owner.Airborne);
        }
    }
}
