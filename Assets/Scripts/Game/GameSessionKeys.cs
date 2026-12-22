namespace MagneticMultiGame.Game
{
    /// <summary>이 게임이 Steam 로비 데이터(ServerManager.SetSessionData)에 기록하는 키</summary>
    public static class GameSessionKeys
    {
        /// <summary>호스트가 고른 맵 파일 이름 (예: "Default.map")</summary>
        public const string Map = "mmg_map";
        /// <summary>맵 표시 이름 (참가자 화면 표시용)</summary>
        public const string MapName = "mmg_map_name";
    }
}
