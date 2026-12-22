using System;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// 현재 불러온 스테이지 (모든 PC 공통). 호스트는 파일에서, 참가자는 호스트가 보낸 바이너리에서 채운다.
    /// 스테이지를 다시 시작하거나 다음 스테이지로 넘어갈 때마다 Serial 이 1씩 늘어난다.
    /// 맵 오브젝트는 자기 Serial 과 같은 맵이 도착해야 속성을 적용한다 (이전 스테이지 데이터와 섞이지 않게).
    /// </summary>
    public static class MapContext
    {
        public static MapData Map { get; private set; }
        public static int Serial { get; private set; }
        public static int StageIndex { get; private set; }
        public static int StageCount { get; private set; }

        public static event Action Changed;

        public static void Set(MapData map, int serial, int stageIndex, int stageCount)
        {
            Map = map;
            Serial = serial;
            StageIndex = stageIndex;
            StageCount = stageCount;
            Changed?.Invoke();
        }

        public static void Clear()
        {
            Map = null;
            Serial = 0;
            Changed?.Invoke();
        }

        /// <summary>"스테이지 2 / 3 · 이름"</summary>
        public static string StageLabel =>
            Map == null ? "" : StageCount > 0 ? $"스테이지 {StageIndex + 1} / {StageCount}   {Map.name}" : Map.name;
    }
}
