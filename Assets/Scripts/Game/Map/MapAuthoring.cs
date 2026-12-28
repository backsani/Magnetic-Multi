using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// Tilemap 으로 맵을 그리고 .map 바이너리로 내보내거나, .map 을 Tilemap 으로 불러온다.
    /// MapEditor 씬의 "MapAuthoring" 오브젝트에 붙어 있다. 인스펙터의 버튼으로 내보내기/불러오기.
    ///
    /// 레이어
    /// - groundTilemap: 바닥(Floor)·벽(Wall) 타일
    /// - decorationTilemap: 장식(Decoration) 타일 (바닥 위에 겹쳐 그림)
    /// - spawnTilemap: 스폰(Spawn) 타일 (플레이어 시작 위치), 테스트 플레이어(TestPlayer) 타일
    /// - objectsRoot: 맵 오브젝트 프리팹 (Assets/Prefabs/MapObjects) 을 끌어다 놓고 인스펙터에서 값 조절
    /// </summary>
    public class MapAuthoring : MonoBehaviour
    {
        [Header("맵 정보")]
        public string mapName = "새 맵";
        [Tooltip("StreamingAssets/Maps 에 저장할 파일 이름 (확장자 .map 자동)")]
        public string fileName = "NewMap";

        [Header("레이어")]
        public Tilemap groundTilemap;
        public Tilemap decorationTilemap;
        public Tilemap spawnTilemap;

        [Header("오브젝트")]
        [Tooltip("자석·상자·버튼·문 등 맵 오브젝트 프리팹을 이 아래에 배치 (인스펙터 값까지 함께 저장)")]
        public Transform objectsRoot;
        [Tooltip("불러올 때 오브젝트 종류 → 프리팹")]
        public MapObjectRegistry objectRegistry;

        /// <summary>씬에서 보고 편집하는 인원 (0 = 기본, 1~8). Play 시험도 이 인원으로 시작</summary>
        [HideInInspector] public int previewPlayerCount;

        [Header("불러오기에 쓸 타일")]
        public MapTile floorTile;
        public MapTile wallTile;
        public MapTile spawnTile;
        public MapTile testPlayerTile;
        [Tooltip("장식 번호 순서대로 (decorationId 로 매칭)")]
        public List<MapTile> decorationTiles = new List<MapTile>();

        public string FileNameWithExtension =>
            (string.IsNullOrWhiteSpace(fileName) ? "NewMap" : fileName.Trim()) +
            (fileName != null && fileName.EndsWith(MapSerializer.FileExtension) ? "" : MapSerializer.FileExtension);

        /// <summary>현재 Tilemap 내용을 MapData 로 변환</summary>
        public MapData ToMapData()
        {
            var bounds = new BoundsInt();
            bool any = false;
            foreach (var tm in new[] { groundTilemap, decorationTilemap, spawnTilemap })
            {
                if (tm == null) continue;
                tm.CompressBounds();
                if (tm.GetUsedTilesCount() == 0) continue;
                BoundsInt b = tm.cellBounds;
                if (!any) { bounds = b; any = true; }
                else
                {
                    var min = Vector3Int.Min(bounds.min, b.min);
                    var max = Vector3Int.Max(bounds.max, b.max);
                    bounds.SetMinMax(min, max);
                }
            }
            if (!any) throw new MapFormatException("그려진 타일이 없습니다.");

            var map = new MapData(mapName, bounds.size.x, bounds.size.y, new Vector2Int(bounds.xMin, bounds.yMin));
            int ignored = 0;
            foreach (var pos in bounds.allPositionsWithin)
            {
                int x = pos.x - bounds.xMin, y = pos.y - bounds.yMin;

                if (groundTilemap && groundTilemap.GetTile(pos) is MapTile g)
                {
                    if (g.kind == MapTileKind.Floor) map.SetGround(x, y, MapGround.Floor);
                    else if (g.kind == MapTileKind.Wall) map.SetGround(x, y, MapGround.Wall);
                    else ignored++;
                }
                else if (groundTilemap && groundTilemap.HasTile(pos)) ignored++;

                if (decorationTilemap && decorationTilemap.GetTile(pos) is MapTile d && d.kind == MapTileKind.Decoration)
                    map.SetDecoration(x, y, (byte)Mathf.Clamp(d.decorationId, 1, 255));

                if (spawnTilemap && spawnTilemap.GetTile(pos) is MapTile s &&
                    (s.kind == MapTileKind.Spawn || s.kind == MapTileKind.TestPlayer))
                {
                    (s.kind == MapTileKind.Spawn ? map.spawns : map.testSpawns).Add(new Vector2Int(x, y));
                    if (map.GetGround(x, y) == MapGround.Empty) map.SetGround(x, y, MapGround.Floor);
                }
            }
            if (ignored > 0) Debug.LogWarning($"[맵] 바닥 레이어에서 바닥/벽이 아닌 타일 {ignored}개를 무시했습니다.");

            if (objectsRoot != null)
            {
                foreach (var mo in objectsRoot.GetComponentsInChildren<MapObject>(true))
                {
                    if (!mo.gameObject.activeInHierarchy) continue;
                    if (mo.Type == MapObjectType.None) { Debug.LogWarning($"[맵] '{mo.name}' 의 오브젝트 종류가 None 이라 제외했습니다."); continue; }
                    MapObjectData data = mo.Capture();
                    if (mo.TryGetComponent(out PlayerCountLayout layout))
                    {
                        layout.CaptureView(previewPlayerCount);
                        layout.WriteTo(data);
                    }
                    map.objects.Add(data);
                }
            }
            return map;
        }

        /// <summary>MapData 를 Tilemap 에 그린다 (기존 내용 삭제)</summary>
        public void FromMapData(MapData map)
        {
            mapName = map.name;
            previewPlayerCount = 0; // 불러온 직후에는 기본 배치를 보여준다
            foreach (var tm in new[] { groundTilemap, decorationTilemap, spawnTilemap })
                if (tm) tm.ClearAllTiles();

            for (int y = 0; y < map.height; y++)
            {
                for (int x = 0; x < map.width; x++)
                {
                    var pos = new Vector3Int(map.origin.x + x, map.origin.y + y, 0);
                    MapGround g = map.GetGround(x, y);
                    if (groundTilemap && g == MapGround.Floor) groundTilemap.SetTile(pos, floorTile);
                    if (groundTilemap && g == MapGround.Wall) groundTilemap.SetTile(pos, wallTile);

                    byte deco = map.GetDecoration(x, y);
                    if (decorationTilemap && deco != 0) decorationTilemap.SetTile(pos, FindDecorationTile(deco));
                }
            }
            if (spawnTilemap)
            {
                foreach (var s in map.spawns)
                    spawnTilemap.SetTile(new Vector3Int(map.origin.x + s.x, map.origin.y + s.y, 0), spawnTile);
                foreach (var s in map.testSpawns)
                    spawnTilemap.SetTile(new Vector3Int(map.origin.x + s.x, map.origin.y + s.y, 0), testPlayerTile);
            }

            if (objectsRoot != null)
            {
                for (int i = objectsRoot.childCount - 1; i >= 0; i--)
                {
                    GameObject child = objectsRoot.GetChild(i).gameObject;
                    if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
                }
                foreach (var data in map.objects)
                {
                    GameObject prefab = objectRegistry != null ? objectRegistry.GetPrefab(data.type) : null;
                    if (prefab == null) { Debug.LogWarning($"[맵] 오브젝트 종류 {data.type} 의 프리팹이 등록되어 있지 않습니다."); continue; }
#if UNITY_EDITOR
                    var go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, objectsRoot);
#else
                    var go = Instantiate(prefab, objectsRoot);
#endif
                    go.GetComponent<MapObject>().Apply(data);
                    if (PlayerCountResolver.HasValues(data)) go.AddComponent<PlayerCountLayout>().ReadFrom(data);
                }
            }
        }

        /// <summary>보고 편집할 인원을 바꾸고 모든 PlayerCountLayout 에 적용 (0 = 기본)</summary>
        public void SetPreviewPlayerCount(int playerCount)
        {
            int next = Mathf.Clamp(playerCount, 0, PlayerCountResolver.MaxCount);
            PlayerCountLayout[] layouts = GetLayouts();
            foreach (var layout in layouts) layout.CaptureView(previewPlayerCount);
            previewPlayerCount = next;
            foreach (var layout in layouts) layout.ApplyView(next);
        }

        public PlayerCountLayout[] GetLayouts() =>
            objectsRoot != null ? objectsRoot.GetComponentsInChildren<PlayerCountLayout>(true) : new PlayerCountLayout[0];

        private MapTile FindDecorationTile(byte id)
        {
            foreach (var t in decorationTiles) if (t && t.decorationId == id) return t;
            return decorationTiles.Count > 0 ? decorationTiles[0] : null;
        }
    }
}
