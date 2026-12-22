using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// MapData 를 런타임 Tilemap 으로 그린다. 타일 에셋 없이 코드로 만든 사각형 스프라이트를 색칠해 쓴다.
    /// - Ground: 배경 (충돌 없음). 횡스크롤에서는 뒷벽처럼 보임
    /// - Walls: 단단한 지형 (TilemapCollider2D, Ground 레이어. 딛고 서고, 자성을 막음)
    /// - Decoration: 장식 (충돌 없음, 바닥 위)
    /// </summary>
    public class MapRenderer : MonoBehaviour
    {
        [SerializeField] private Color floorColor = new Color(0.14f, 0.15f, 0.18f);
        [SerializeField] private Color wallColor = new Color(0.45f, 0.42f, 0.36f);
        [Tooltip("장식 번호 1, 2, 3 ... 의 색. 번호가 더 크면 반복")]
        [SerializeField] private Color[] decorationColors =
        {
            new Color(0.30f, 0.45f, 0.30f), // 1: 풀
            new Color(0.40f, 0.33f, 0.25f), // 2: 흙
            new Color(0.30f, 0.38f, 0.50f), // 3: 물웅덩이
        };
        [Tooltip("장식 타일 크기 (칸 대비 비율)")]
        [SerializeField] private float decorationScale = 0.6f;

        public MapData Current { get; private set; }

        private Grid grid;
        private Tilemap groundMap, wallMap, decorationMap;
        private Tile floorTile, wallTile;
        private readonly Dictionary<byte, Tile> decorationTiles = new Dictionary<byte, Tile>();
        private static Sprite squareSprite;

        /// <summary>1 유닛 크기의 흰 사각형 스프라이트 (코드 생성, 공용)</summary>
        public static Sprite SquareSprite
        {
            get
            {
                if (squareSprite != null) return squareSprite;
                var tex = new Texture2D(8, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = "MapSquare" };
                var pixels = new Color32[64];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(pixels);
                tex.Apply();
                squareSprite = Sprite.Create(tex, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f), 8f);
                squareSprite.name = "MapSquare";
                return squareSprite;
            }
        }

        public void Build(MapData map)
        {
            Clear();
            Current = map;
            EnsureTilemaps();

            for (int y = 0; y < map.height; y++)
            {
                for (int x = 0; x < map.width; x++)
                {
                    var cell = new Vector3Int(map.origin.x + x, map.origin.y + y, 0);
                    switch (map.GetGround(x, y))
                    {
                        case MapGround.Floor: groundMap.SetTile(cell, floorTile); break;
                        case MapGround.Wall: wallMap.SetTile(cell, wallTile); break;
                    }
                    byte deco = map.GetDecoration(x, y);
                    if (deco != 0) decorationMap.SetTile(cell, GetDecorationTile(deco));
                }
            }

            Debug.Log($"[맵] '{map.name}' ({map.width}x{map.height}, 스폰 {map.spawns.Count}곳) 을 만들었습니다.");
        }

        public void Clear()
        {
            Current = null;
            if (groundMap) groundMap.ClearAllTiles();
            if (wallMap) wallMap.ClearAllTiles();
            if (decorationMap) decorationMap.ClearAllTiles();
        }

        private void EnsureTilemaps()
        {
            if (grid != null) return;

            var gridGo = new GameObject("MapGrid");
            gridGo.transform.SetParent(transform, false);
            grid = gridGo.AddComponent<Grid>();

            groundMap = CreateLayer("Ground", 0);
            decorationMap = CreateLayer("Decoration", 1);
            wallMap = CreateLayer("Walls", 2);
            wallMap.gameObject.layer = GameLayers.Ground; // 딛고 서기·자성 차폐 대상
            // 타일마다 따로 생기는 충돌 상자를 하나로 합친다 (타일 이음새에 플레이어가 걸려 멈추는 문제 방지)
            var wallBody = wallMap.gameObject.AddComponent<Rigidbody2D>();
            wallBody.bodyType = RigidbodyType2D.Static;
            var collider = wallMap.gameObject.AddComponent<TilemapCollider2D>();
            collider.usedByEffector = false;
            collider.compositeOperation = Collider2D.CompositeOperation.Merge;
            var composite = wallMap.gameObject.AddComponent<CompositeCollider2D>();
            composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

            floorTile = CreateTile(floorColor, Tile.ColliderType.None, 1f);
            wallTile = CreateTile(wallColor, Tile.ColliderType.Grid, 1f);
        }

        private Tilemap CreateLayer(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(grid.transform, false);
            var map = go.AddComponent<Tilemap>();
            var renderer = go.AddComponent<TilemapRenderer>();
            renderer.sortingOrder = sortingOrder;
            return map;
        }

        private Tile GetDecorationTile(byte id)
        {
            if (decorationTiles.TryGetValue(id, out Tile t)) return t;
            Color c = decorationColors.Length > 0 ? decorationColors[(id - 1) % decorationColors.Length] : Color.gray;
            t = CreateTile(c, Tile.ColliderType.None, decorationScale);
            decorationTiles[id] = t;
            return t;
        }

        private static Tile CreateTile(Color color, Tile.ColliderType collider, float scale)
        {
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = SquareSprite;
            tile.color = color;
            tile.colliderType = collider;
            tile.flags = TileFlags.LockAll;
            tile.transform = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            return tile;
        }
    }
}
