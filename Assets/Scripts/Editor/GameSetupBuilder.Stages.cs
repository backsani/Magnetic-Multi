using System.IO;
using MagneticMultiGame.Game.Map;
using UnityEditor;
using UnityEngine;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>
    /// 게임 구성: 기능 테스트용 샘플 스테이지 4개 (혼자서도 클리어 가능).
    /// 이미 파일이 있으면 덮어쓰지 않는다 (MapEditor 에서 고친 내용 보존).
    /// 값은 시작점이므로 MapEditor 에서 불러와 인스펙터로 조절한 뒤 다시 내보내면 된다.
    /// </summary>
    public static partial class GameSetupBuilder
    {
        private const float PoleN = 0f, PoleS = 1f;
        private const float FalloffLinear = 2f;

        private static void EnsureSampleStages()
        {
            RemoveOldTopDownMaps();
            if (!MapLibrary.Exists("Stage01.map")) MapLibrary.Save("Stage01.map", CreateStage01());
            if (!MapLibrary.Exists("Stage02.map")) MapLibrary.Save("Stage02.map", CreateStage02());
            if (!MapLibrary.Exists("Stage03.map")) MapLibrary.Save("Stage03.map", CreateStage03());
            if (!MapLibrary.Exists("Stage04.map")) MapLibrary.Save("Stage04.map", CreateStage04());
            AssetDatabase.Refresh();
            Debug.Log("[게임 구성] 샘플 스테이지: Stage01 자석 입문 / Stage02 버튼과 열쇠 / Stage03 차폐와 발판 / Stage04 함께 오르기");
        }

        /// <summary>예전 탑다운 테스트 맵(버전 1, Default/Corridor) 정리</summary>
        private static void RemoveOldTopDownMaps()
        {
            foreach (string file in new[] { "Default.map", "Corridor.map" })
            {
                byte[] bytes = MapLibrary.LoadBytes(file);
                if (bytes == null || bytes.Length < 6 || bytes[4] != 1 || bytes[5] != 0) continue; // 버전 1 만
                string assetPath = "Assets/StreamingAssets/Maps/" + file;
                if (AssetDatabase.DeleteAsset(assetPath)) Debug.Log($"[게임 구성] 예전 탑다운 맵 삭제: {file}");
                else File.Delete(Path.Combine(MapLibrary.MapsFolder, file));
            }
        }

        // ---------------------------------------------------------------------
        // Stage01 자석 입문: 같은 극으로 바꿔 밀려 올라가기, 가시 점프, 목표 문
        // ---------------------------------------------------------------------
        private static MapData CreateStage01()
        {
            var s = new StageMap("자석 입문", 40, 16);
            s.Spawns(2, 2, 3);
            s.Hole(11, 1);                                   // 바닥에 박힌 자석 자리
            var magnet = s.Obj(MapObjectType.FixedMagnet, 11.5f, 1.5f);
            Magnet(magnet, PoleS, power: 250f, range: 5f);   // 플레이어(N)를 끌어당김 → E 로 S 가 되면 위로 밀어냄
            s.Solid(12, 2, 20, 5);                           // 점프로는 못 올라가는 높이(4칸)의 턱
            for (int x = 25; x <= 27; x++) s.Obj(MapObjectType.Spike, x + 0.5f, 2.5f);
            Door(s.Obj(MapObjectType.GoalDoor, 36.5f, 2.5f), needsKey: false);
            s.Decorate(1);
            return s.Map;
        }

        // ---------------------------------------------------------------------
        // Stage02 버튼과 열쇠: 스위치로 자석 극을 바꿔 상자를 떨어뜨리고, 상자로 압력판을 눌러 문 열기, 열쇠로 목표 문
        // ---------------------------------------------------------------------
        private static MapData CreateStage02()
        {
            var s = new StageMap("버튼과 열쇠", 36, 16);
            s.Spawns(2, 2, 3);
            s.Solid(13, 8, 18, 8);                                    // 높은 선반
            var magnet = s.Obj(MapObjectType.FixedMagnet, 13.5f, 9.5f);
            Magnet(magnet, PoleS, power: 150f, range: 6f);
            magnet.SetFloat("pole.channel", 2);                       // 스위치(채널 2)가 켜지면 N → 상자(N)를 밀어냄
            var box = s.Obj(MapObjectType.MagnetBox, 15.5f, 9.5f);
            box.SetFloat("mag.pole", PoleN);                          // 처음엔 자석(S)에 붙어 있음
            var lever = s.Obj(MapObjectType.PoleSwitch, 7.5f, 2.5f);
            lever.SetFloat("switch.channel", 2);
            s.Obj(MapObjectType.Key, 9.5f, 2.5f);
            var plate = s.Obj(MapObjectType.PressurePlate, 20.5f, 2.5f);   // 스위치로 밀려난 상자가 떨어지는 자리
            plate.SetFloat("plate.channel", 1);
            var gate = s.Obj(MapObjectType.Gate, 26.5f, 4f, 1f, 4f);  // 4칸 높이 문
            Mover(gate, mode: 0, channel: 1, dx: 0f, dy: 4.5f, speed: 4f);
            s.Solid(26, 6, 26, 14);                                   // 문 위는 벽
            Door(s.Obj(MapObjectType.GoalDoor, 32.5f, 2.5f), needsKey: true);
            s.Decorate(2);
            return s.Map;
        }

        // ---------------------------------------------------------------------
        // Stage03 차폐와 발판: 움직이는 발판으로 가시밭 건너기, 자석 위 상자(차폐물)를 치우고 올라가기, 스위치로 문 열기
        // ---------------------------------------------------------------------
        private static MapData CreateStage03()
        {
            var s = new StageMap("차폐와 발판", 44, 18);
            s.Spawns(2, 2, 3);
            for (int x = 10; x <= 24; x++) s.Obj(MapObjectType.Spike, x + 0.5f, 2.5f);
            var platform = s.Obj(MapObjectType.MovingPlatform, 11.5f, 4f, 3f, 0.5f);
            Mover(platform, mode: 1, channel: 0, dx: 12f, dy: 0f, speed: 2.5f, wait: 1f);

            s.Hole(28, 1);
            var magnet = s.Obj(MapObjectType.FixedMagnet, 28.5f, 1.5f);
            Magnet(magnet, PoleS, power: 250f, range: 5f);
            s.Obj(MapObjectType.PlainBox, 28.5f, 2.5f);               // 자석을 가리는 상자: 치워야 자성이 통함
            s.Solid(29, 2, 29, 5);                                    // 자석 옆 벽 (높이 4칸)

            var lever = s.Obj(MapObjectType.PoleSwitch, 33.5f, 2.5f);
            lever.SetFloat("switch.channel", 1);
            var gate = s.Obj(MapObjectType.Gate, 37.5f, 4f, 1f, 4f);
            Mover(gate, mode: 0, channel: 1, dx: 0f, dy: 4.5f, speed: 4f);
            s.Solid(37, 6, 37, 16);
            Door(s.Obj(MapObjectType.GoalDoor, 41.5f, 2.5f), needsKey: false);
            s.Decorate(3);
            return s.Map;
        }

        // ---------------------------------------------------------------------
        // Stage04 함께 오르기: 인원마다 높이가 다른 턱에 서로를 밟고 올라가 스위치로 문 열기
        // (도달 높이 약 0.9 × (인원 - 1) + 2.8, 턱은 그보다 약 0.7 낮음)
        // ---------------------------------------------------------------------
        private static MapData CreateStage04()
        {
            var s = new StageMap("함께 오르기", 32, 16);
            s.Spawns(8, 2, 3);
            const float ledge = 3f;                                   // 2인 기준 턱 높이
            var block = s.Obj(MapObjectType.SolidBlock, 3f, 2f + ledge * 0.5f, 4f, ledge);
            PerCount(block, new PlayerCountFormula());                // 1명마다 높이 +0.9, 바닥 고정
            var lever = s.Obj(MapObjectType.PoleSwitch, 2.5f, 2f + ledge + 0.5f);
            lever.SetFloat("switch.channel", 1);
            PerCount(lever, new PlayerCountFormula { sizeStep = Vector2.zero, positionStep = new Vector2(0f, 0.9f) });

            var gate = s.Obj(MapObjectType.Gate, 22.5f, 4f, 1f, 4f);
            Mover(gate, mode: 0, channel: 1, dx: 0f, dy: 4.5f, speed: 4f);
            s.Solid(22, 6, 22, 14);                                   // 문 위는 벽
            Door(s.Obj(MapObjectType.GoalDoor, 28.5f, 2.5f), needsKey: false);
            s.Decorate(4);
            return s.Map;
        }

        // ---------------------------------------------------------------------
        // 속성 헬퍼 (키는 각 컴포넌트의 WriteProperties 와 같아야 함)
        // ---------------------------------------------------------------------

        private static void Magnet(MapObjectData o, float pole, float power, float range)
        {
            o.SetFloat("mag.pole", pole);
            o.SetFloat("mag.power", power);
            o.SetFloat("mag.range", range);
            o.SetFloat("mag.falloff", FalloffLinear);
        }

        private static void Mover(MapObjectData o, int mode, int channel, float dx, float dy, float speed, float wait = 0.5f)
        {
            o.SetFloat("mover.mode", mode);
            o.SetFloat("mover.channel", channel);
            o.SetFloat("mover.dx", dx);
            o.SetFloat("mover.dy", dy);
            o.SetFloat("mover.speed", speed);
            o.SetFloat("mover.wait", wait);
        }

        /// <summary>현재 배치를 기본으로 1~8인 값을 공식으로 채움 (크기·위치만)</summary>
        private static void PerCount(MapObjectData o, PlayerCountFormula formula)
        {
            var source = new PlayerCountValues { position = o.position, scale = o.scale };
            for (int n = PlayerCountResolver.MinCount; n <= PlayerCountResolver.MaxCount; n++)
                PlayerCountResolver.Write(o, n, formula.Evaluate(source, n, false));
        }

        private static void Door(MapObjectData o, bool needsKey) => o.SetBool("door.key", needsKey);

        /// <summary>횡스크롤 스테이지: 바닥 2줄, 천장, 양옆 벽, 안쪽은 배경</summary>
        private class StageMap
        {
            public readonly MapData Map;

            public StageMap(string name, int width, int height)
            {
                Map = new MapData(name, width, height, Vector2Int.zero);
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        Map.SetGround(x, y, x == 0 || x == width - 1 || y <= 1 || y == height - 1 ? MapGround.Wall : MapGround.Floor);
            }

            public void Solid(int x0, int y0, int x1, int y1)
            {
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        Map.SetGround(x, y, MapGround.Wall);
            }

            /// <summary>바닥 한 칸을 비움 (바닥에 박힌 자석 자리)</summary>
            public void Hole(int x, int y) => Map.SetGround(x, y, MapGround.Floor);

            /// <summary>(x, y) 부터 오른쪽으로 count 칸 × 2번 반복해 스폰 8곳</summary>
            public void Spawns(int x, int y, int count)
            {
                for (int i = 0; i < 8; i++) Map.spawns.Add(new Vector2Int(x + i % (count + 1), y));
            }

            public MapObjectData Obj(MapObjectType type, float x, float y, float sx = 1f, float sy = 1f)
            {
                var o = new MapObjectData { type = type, position = new Vector2(x, y), scale = new Vector2(sx, sy) };
                Map.objects.Add(o);
                return o;
            }

            /// <summary>배경 칸에 장식 조금</summary>
            public void Decorate(int seed)
            {
                var rnd = new System.Random(seed);
                for (int y = 2; y < Map.height - 1; y++)
                    for (int x = 1; x < Map.width - 1; x++)
                        if (Map.GetGround(x, y) == MapGround.Floor && rnd.NextDouble() < 0.03)
                            Map.SetDecoration(x, y, (byte)rnd.Next(1, 4));
            }
        }
    }
}
