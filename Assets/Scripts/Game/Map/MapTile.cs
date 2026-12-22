using UnityEngine;
using UnityEngine.Tilemaps;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>맵 제작용 타일 종류</summary>
    public enum MapTileKind
    {
        Floor,
        Wall,
        Spawn,
        Decoration,
        /// <summary>테스트 플레이어 시작 위치 (에디터·Development Build 에서만 생성)</summary>
        TestPlayer,
    }

    /// <summary>
    /// 맵 제작(Tilemap)용 타일. 어떤 칸 종류인지 들고 있어서, 내보낼 때 스프라이트가 아니라 종류로 판단한다.
    /// Project 창 우클릭 > Create > Magnetic Multi-Game > Map Tile 로 만든다.
    /// </summary>
    [CreateAssetMenu(fileName = "MapTile", menuName = "Magnetic Multi-Game/Map Tile")]
    public class MapTile : Tile
    {
        public MapTileKind kind = MapTileKind.Floor;
        [Tooltip("장식 타일일 때 번호 (1~255)")]
        [Range(1, 255)] public int decorationId = 1;
    }
}
