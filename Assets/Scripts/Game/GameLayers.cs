namespace MagneticMultiGame.Game
{
    /// <summary>
    /// 물리 레이어 (Tools > Magnetic Multi-Game > Setup Game Scenes 가 TagManager 에 등록).
    /// - Ground: 지형(벽·바닥 타일), 고정 자석 블록, 문, 발판
    /// - Player: 플레이어
    /// - Props: 밀 수 있는 상자 (자석 상자, 일반 상자)
    /// - Interactable: 버튼·스위치·열쇠·목표 문·가시 (Ground 와만 충돌, 겹침 검사로 상호작용)
    /// </summary>
    public static class GameLayers
    {
        public const int Ground = 6;
        public const int Player = 7;
        public const int Props = 8;
        public const int Interactable = 9;

        public const int GroundMask = 1 << Ground;
        public const int PlayerMask = 1 << Player;
        public const int PropsMask = 1 << Props;
        public const int InteractableMask = 1 << Interactable;

        /// <summary>자성을 막는 기본 레이어 (지형 + 상자)</summary>
        public const int DefaultMagnetOccluders = GroundMask | PropsMask;
        /// <summary>플레이어가 딛고 설 수 있는 레이어</summary>
        public const int StandableMask = GroundMask | PropsMask | PlayerMask;
    }
}
