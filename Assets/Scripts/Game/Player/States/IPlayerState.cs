namespace MagneticMultiGame.Game.Player
{
    /// <summary>플레이어 상태 (호스트 에서만 동작, 네트워크 동기화 없음)</summary>
    public interface IPlayerState
    {
        /// <summary>디버그 표시용 이름</summary>
        string Name { get; }
        void Enter();
        void Exit();
        /// <summary>물리 스텝 시작: 입력에 따른 즉시 동작 (상호작용 등)</summary>
        void Tick();
        /// <summary>FixedUpdate: 물리 이동과 상태 전환</summary>
        void FixedTick(float dt);
    }
}
