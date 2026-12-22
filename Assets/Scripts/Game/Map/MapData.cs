using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>바닥 레이어 칸 종류 (바이너리에 byte 로 저장)</summary>
    public enum MapGround : byte
    {
        Empty = 0,
        Floor = 1,
        Wall = 2,
    }

    /// <summary>
    /// 맵 한 장. 칸 좌표는 왼쪽 아래가 (0,0), 한 칸 = 월드 1 유닛.
    /// - ground: 바닥/벽 (MapGround)
    /// - decoration: 장식 종류 (0 = 없음, 1~255 = 장식 번호). 충돌 없음
    /// - spawns: 플레이어 시작 위치 (칸 좌표)
    /// - testSpawns: 테스트 플레이어 시작 위치 (칸 좌표)
    /// </summary>
    [Serializable]
    public class MapData
    {
        public const int MaxSize = 512;

        public string name = "새 맵";
        public int width;
        public int height;
        /// <summary>칸 (0,0) 의 월드 칸 좌표 (Tilemap 에서 그린 위치 유지용)</summary>
        public Vector2Int origin;
        public byte[] ground;
        public byte[] decoration;
        public List<Vector2Int> spawns = new List<Vector2Int>();
        /// <summary>테스트 플레이어 시작 위치 (칸 좌표, 버전 3 부터). 칸 하나에 테스트 플레이어 하나</summary>
        public List<Vector2Int> testSpawns = new List<Vector2Int>();
        /// <summary>자석·버튼·문 등 맵 오브젝트 (버전 2 부터)</summary>
        public List<MapObjectData> objects = new List<MapObjectData>();

        public MapData() { }

        public MapData(string name, int width, int height, Vector2Int origin = default)
        {
            if (width <= 0 || height <= 0 || width > MaxSize || height > MaxSize)
                throw new ArgumentException($"맵 크기는 1~{MaxSize} 이어야 합니다 ({width}x{height}).");
            this.name = name;
            this.width = width;
            this.height = height;
            this.origin = origin;
            ground = new byte[width * height];
            decoration = new byte[width * height];
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < width && y < height;
        private int Index(int x, int y) => y * width + x;

        public MapGround GetGround(int x, int y) => InBounds(x, y) ? (MapGround)ground[Index(x, y)] : MapGround.Empty;
        public void SetGround(int x, int y, MapGround value) { if (InBounds(x, y)) ground[Index(x, y)] = (byte)value; }

        public byte GetDecoration(int x, int y) => InBounds(x, y) ? decoration[Index(x, y)] : (byte)0;
        public void SetDecoration(int x, int y, byte id) { if (InBounds(x, y)) decoration[Index(x, y)] = id; }

        /// <summary>칸 중심의 월드 좌표</summary>
        public Vector3 CellToWorld(Vector2Int cell) => new Vector3(origin.x + cell.x + 0.5f, origin.y + cell.y + 0.5f, 0f);

        /// <summary>맵 전체의 월드 영역 (카메라 제한용)</summary>
        public Rect WorldBounds => new Rect(origin.x, origin.y, width, height);

        /// <summary>스폰 지점 (없으면 바닥 칸 중 하나, 그것도 없으면 맵 중앙)</summary>
        public Vector3 GetSpawnPosition(int playerIndex)
        {
            if (spawns.Count > 0) return CellToWorld(spawns[Mathf.Abs(playerIndex) % spawns.Count]);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (GetGround(x, y) == MapGround.Floor) return CellToWorld(new Vector2Int(x, y));
            return new Vector3(origin.x + width * 0.5f, origin.y + height * 0.5f, 0f);
        }
    }
}
