using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Magnetic.SteamLobby;
using Magnetic.SteamLobby.Samples.EditorTools;
using MagneticMultiGame.Game.InGame;
using MagneticMultiGame.Game.Lobby;
using MagneticMultiGame.Game.Map;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>
    /// 게임 씬 일괄 구성. 메뉴 [Tools > Magnetic Multi-Game > Setup Game Scenes]
    ///
    /// 1. 물리 레이어(Ground/Player/Props/Interactable)와 충돌 규칙, 사각형 스프라이트, 맵 타일, 물리 재질
    /// 2. 플레이어 프리팹 (플랫포머 + 자성) 과 맵 오브젝트 프리팹 10종, 오브젝트 레지스트리, 네트워크 프리팹 목록
    /// 3. 샘플 스테이지 3개 (StreamingAssets/Maps/Stage01~03.map) — 이미 있으면 유지
    /// 4. MapEditor 씬 (Tilemap + 오브젝트 배치로 스테이지를 만들고 .map 으로 내보내기)
    /// 5. InGame 씬 (카메라, 조명, InGameManager, 맵, UI)
    /// 6. Lobby 씬 재구성 (로비 UI + 색 선택 + 맵 선택, NetworkManager 에 프리팹 등록)
    /// 7. 프리셋 게임 씬 = InGame, Build Profiles 씬 목록 = Lobby, InGame
    ///
    /// 배치 모드: -executeMethod MagneticMultiGame.EditorTools.GameSetupBuilder.SetupAllBatch
    /// </summary>
    public static partial class GameSetupBuilder
    {
        private const string LobbyScenePath = "Assets/Scenes/Lobby.unity";
        private const string InGameScenePath = "Assets/Scenes/InGame.unity";
        private const string MapEditorScenePath = "Assets/Scenes/MapEditor.unity";
        private const string SpritePath = "Assets/Art/Square.png";
        private const string CircleSpritePath = "Assets/Art/Circle.png";
        private const string TilesFolder = "Assets/Map/Tiles";
        private const string PlayerPrefabPath = "Assets/Prefabs/Game/Player.prefab";
        private const string PrefabListPath = "Assets/Settings/Network/GameNetworkPrefabs.asset";
        private const string GameId = "MagneticMultiGame";
        private const string GameVersion = "0.1.0";

        private static readonly Color BgColor = new Color(0.08f, 0.09f, 0.11f, 1f);
        private static readonly Color PanelColor = new Color(0.12f, 0.13f, 0.16f, 0.88f);
        private static readonly Color ItemColor = new Color(0.21f, 0.23f, 0.26f, 1f);
        private static readonly Color TextColor = new Color(0.9f, 0.88f, 0.82f, 1f);
        private static readonly Color SubTextColor = new Color(0.65f, 0.63f, 0.58f, 1f);
        private static readonly Color AccentColor = new Color(0.75f, 0.72f, 0.62f, 1f);
        private static readonly Color GreenColor = new Color(0.4f, 0.6f, 0.35f, 1f);
        private static readonly Color RedColor = new Color(0.68f, 0.36f, 0.32f, 1f);
        private static readonly Color KhakiColor = new Color(0.62f, 0.56f, 0.38f, 1f);

        private static Font font;
        private static Sprite uiSprite, bgSprite, dropdownSprite, checkSprite, maskSprite, inputSprite;

        [MenuItem("Tools/Magnetic Multi-Game/Setup Game Scenes", false, 0)]
        public static void SetupAllFromMenu()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Setup Game Scenes", "플레이 모드에서는 실행할 수 없습니다.", "확인"); return; }
            if (!EditorUtility.DisplayDialog("Setup Game Scenes",
                    "Lobby / InGame / MapEditor 씬과 플레이어 프리팹, 기본 맵을 구성합니다.\nLobby 씬의 로비 UI 는 새로 만들어집니다. 계속할까요?", "구성", "취소"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SetupAll();
        }

        public static void SetupAllBatch() => SetupAll();

        public static void SetupAll()
        {
            LoadUIResources();

            EnsureLayers();
            Sprite square = EnsureSquareSprite();
            var tiles = EnsureTiles(square);
            EnsurePhysicsMaterials();

            GameObject player = BuildPlayerPrefab(EnsureCircleSprite());
            MapObjectRegistry registry = BuildMapObjectPrefabs(square);
            var networkPrefabs = new List<GameObject> { player };
            foreach (var e in registry.entries) if (e.prefab != null) networkPrefabs.Add(e.prefab);
            NetworkPrefabsList prefabList = EnsurePrefabList(networkPrefabs);

            EnsureSampleStages();
            BuildMapEditorScene(tiles, registry, player, prefabList);
            BuildInGameScene(player, registry);
            BuildLobbyScene(prefabList);
            ConfigurePresetAndBuildSettings();

            AssetDatabase.SaveAssets();
            Debug.Log("[게임 구성] 완료: 레이어, 플레이어·맵 오브젝트 프리팹, 샘플 스테이지, Lobby / InGame / MapEditor 씬.");
        }

        // =====================================================================
        // 1. 스프라이트 / 타일
        // =====================================================================

        private static Sprite EnsureSquareSprite()
        {
            if (!File.Exists(SpritePath))
            {
                EnsureFolder(Path.GetDirectoryName(SpritePath));
                var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                var px = Enumerable.Repeat(new Color32(255, 255, 255, 255), 32 * 32).ToArray();
                tex.SetPixels32(px);
                File.WriteAllBytes(SpritePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(SpritePath);

                var importer = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 32;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
        }

        /// <summary>지름 1 유닛의 흰 원 (가장자리 안티에일리어싱). 비균등 스케일로 타원이 된다</summary>
        private static Sprite EnsureCircleSprite()
        {
            if (!File.Exists(CircleSpritePath))
            {
                EnsureFolder(Path.GetDirectoryName(CircleSpritePath));
                const int n = 128;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var px = new Color32[n * n];
                float r = n * 0.5f;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                tex.SetPixels32(px);
                File.WriteAllBytes(CircleSpritePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(CircleSpritePath);

                var importer = (TextureImporter)AssetImporter.GetAtPath(CircleSpritePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = n;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(CircleSpritePath);
        }

        private class TileSet
        {
            public MapTile floor, wall, spawn, testPlayer;
            public List<MapTile> decorations = new List<MapTile>();
        }

        private static TileSet EnsureTiles(Sprite square)
        {
            EnsureFolder(TilesFolder);
            var set = new TileSet
            {
                floor = EnsureTile("Floor", MapTileKind.Floor, new Color(0.20f, 0.22f, 0.25f), square),
                wall = EnsureTile("Wall", MapTileKind.Wall, new Color(0.47f, 0.44f, 0.38f), square),
                spawn = EnsureTile("Spawn", MapTileKind.Spawn, new Color(0.95f, 0.80f, 0.20f, 0.8f), square),
                testPlayer = EnsureTile("TestPlayer", MapTileKind.TestPlayer, new Color(0.55f, 0.55f, 0.55f, 0.8f), square),
            };
            set.decorations.Add(EnsureTile("Decoration1_Grass", MapTileKind.Decoration, new Color(0.30f, 0.45f, 0.30f), square, 1));
            set.decorations.Add(EnsureTile("Decoration2_Dirt", MapTileKind.Decoration, new Color(0.40f, 0.33f, 0.25f), square, 2));
            set.decorations.Add(EnsureTile("Decoration3_Water", MapTileKind.Decoration, new Color(0.30f, 0.38f, 0.50f), square, 3));
            return set;
        }

        private static MapTile EnsureTile(string name, MapTileKind kind, Color color, Sprite sprite, int decoId = 1)
        {
            string path = $"{TilesFolder}/{name}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<MapTile>(path);
            if (tile != null) return tile;
            tile = ScriptableObject.CreateInstance<MapTile>();
            tile.kind = kind;
            tile.decorationId = decoId;
            tile.sprite = sprite;
            tile.color = color;
            tile.flags = TileFlags.LockColor;
            tile.colliderType = Tile.ColliderType.None;
            AssetDatabase.CreateAsset(tile, path);
            return tile;
        }

        // =====================================================================
        // 3. MapEditor 씬
        // =====================================================================

        private static void BuildMapEditorScene(TileSet tiles, MapObjectRegistry registry, GameObject playerPrefab, NetworkPrefabsList prefabList)
        {
            string playerPath = AssetDatabase.GetAssetPath(playerPrefab);
            string prefabListPath = AssetDatabase.GetAssetPath(prefabList);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // 새 씬을 열면 쓰지 않는 에셋이 메모리에서 내려가 기존 참조가 끊기므로 경로로 다시 불러온다
            registry = AssetDatabase.LoadAssetAtPath<MapObjectRegistry>(RegistryPath);
            playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(playerPath);
            prefabList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(prefabListPath);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(SharedCamera)); // Play 시험 중 플레이어 따라가기
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 10;
            cam.transform.position = new Vector3(20, 8, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = BgColor;
            AddGlobalLight();

            var gridGo = new GameObject("MapAuthoring", typeof(Grid));
            var authoring = gridGo.AddComponent<MapAuthoring>();
            authoring.groundTilemap = CreateTilemap(gridGo.transform, "Ground", 0);
            authoring.decorationTilemap = CreateTilemap(gridGo.transform, "Decoration", 1);
            authoring.spawnTilemap = CreateTilemap(gridGo.transform, "Spawn", 2);
            authoring.floorTile = tiles.floor;
            authoring.wallTile = tiles.wall;
            authoring.spawnTile = tiles.spawn;
            authoring.testPlayerTile = tiles.testPlayer;
            authoring.decorationTiles = tiles.decorations;
            var objectsRoot = new GameObject("Objects");
            objectsRoot.transform.SetParent(gridGo.transform, false);
            authoring.objectsRoot = objectsRoot.transform;
            authoring.objectRegistry = registry;

            // Play 하면 지금 그린 맵을 로컬 호스트로 시험 (MapEditorPlaytest)
            var playtestGo = new GameObject("Playtest");
            var playtest = playtestGo.AddComponent<MapEditorPlaytest>();
            var playtestMap = new GameObject("Map");
            playtestMap.transform.SetParent(playtestGo.transform, false);
            var pso = new SerializedObject(playtest);
            pso.FindProperty("authoring").objectReferenceValue = authoring;
            pso.FindProperty("mapRenderer").objectReferenceValue = playtestMap.AddComponent<MapRenderer>();
            pso.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            pso.FindProperty("networkPrefabs").objectReferenceValue = prefabList;
            pso.ApplyModifiedPropertiesWithoutUndo();

            byte[] bytes = MapLibrary.LoadBytes("Stage01.map");
            if (bytes != null)
            {
                authoring.FromMapData(MapSerializer.Read(bytes));
                authoring.fileName = "Stage01";
            }

            EnsureFolder("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, MapEditorScenePath);
            Debug.Log("[게임 구성] MapEditor 씬을 만들었습니다: " + MapEditorScenePath);
        }

        private static Tilemap CreateTilemap(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<TilemapRenderer>().sortingOrder = order;
            return go.GetComponent<Tilemap>();
        }

        // =====================================================================
        // 4. 플레이어 프리팹 / 네트워크 프리팹 목록
        // =====================================================================

        /// <summary>NGO 가 프리팹을 식별하는 GlobalObjectIdHash 가 저장된 프리팹에 생성되도록 보장</summary>
        private static void EnsureNetworkObjectHash(GameObject prefab)
        {
            var no = prefab.GetComponent<NetworkObject>();
            var so = new SerializedObject(no);
            SerializedProperty hash = so.FindProperty("GlobalObjectIdHash");
            if (hash != null && hash.longValue == 0)
            {
                MethodInfo validate = typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                validate?.Invoke(no, null);
                EditorUtility.SetDirty(prefab);
                AssetDatabase.SaveAssets();
                so.Update();
                hash = so.FindProperty("GlobalObjectIdHash");
            }
            Debug.Log($"[게임 구성] 프리팹: {AssetDatabase.GetAssetPath(prefab)} (GlobalObjectIdHash={(hash != null ? hash.longValue.ToString() : "?")})");
        }

        /// <summary>
        /// NGO 는 NetworkObject 프리팹을 자동으로 모은 DefaultNetworkPrefabs 목록을 만든다.
        /// 그 목록에 플레이어가 들어 있으면 그대로 쓰고(중복 등록 방지), 없을 때만 전용 목록을 만든다.
        /// </summary>
        private static NetworkPrefabsList EnsurePrefabList(List<GameObject> prefabs)
        {
            AssetDatabase.Refresh();
            foreach (string guid in AssetDatabase.FindAssets("t:NetworkPrefabsList"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == PrefabListPath) continue;
                var existing = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(path);
                if (existing != null && existing.Contains(prefabs[0]))
                {
                    if (AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabListPath) != null)
                        AssetDatabase.DeleteAsset(PrefabListPath); // 예전에 만든 중복 목록 정리
                    foreach (var p in prefabs) if (!existing.Contains(p)) existing.Add(new NetworkPrefab { Prefab = p });
                    EditorUtility.SetDirty(existing);
                    Debug.Log($"[게임 구성] NGO 기본 프리팹 목록을 사용합니다: {path} (프리팹 {prefabs.Count}개 확인)");
                    return existing;
                }
            }

            EnsureFolder(Path.GetDirectoryName(PrefabListPath));
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabListPath);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(list, PrefabListPath);
            }
            foreach (var p in prefabs) if (!list.Contains(p)) list.Add(new NetworkPrefab { Prefab = p });
            EditorUtility.SetDirty(list);
            return list;
        }

        // =====================================================================
        // 5. InGame 씬
        // =====================================================================

        private static void BuildInGameScene(GameObject playerPrefab, MapObjectRegistry registry)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // 새 씬을 열면 쓰지 않는 에셋이 메모리에서 내려가 기존 참조가 끊기므로 경로로 다시 불러온다
            registry = AssetDatabase.LoadAssetAtPath<MapObjectRegistry>(RegistryPath);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(SharedCamera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.transform.position = new Vector3(0, 0, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = BgColor;
            AddGlobalLight();

            var managerGo = new GameObject("InGameManager");
            var manager = managerGo.AddComponent<InGameManager>();
            var mapGo = new GameObject("Map");
            mapGo.transform.SetParent(managerGo.transform, false);
            var mapRenderer = mapGo.AddComponent<MapRenderer>();
            var mso = new SerializedObject(manager);
            mso.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            mso.FindProperty("mapRenderer").objectReferenceValue = mapRenderer;
            mso.FindProperty("objectRegistry").objectReferenceValue = registry;
            mso.ApplyModifiedPropertiesWithoutUndo();

            BuildInGameUI();
            EnsureEventSystem();

            EditorSceneManager.SaveScene(scene, InGameScenePath);
            Debug.Log("[게임 구성] InGame 씬을 만들었습니다: " + InGameScenePath);
        }

        private static void BuildInGameUI()
        {
            GameObject canvasGo = CreateCanvas("InGameCanvas");
            Transform root = canvasGo.transform;
            var ui = canvasGo.AddComponent<InGameUI>();

            // 상단 맵 이름 / 하단 조작 안내
            Text mapName = Txt(root, "MapName", "", 30, AccentColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Rect(mapName.rectTransform, new Vector2(0.3f, 1), new Vector2(0.7f, 1), new Vector2(0, -70), new Vector2(0, -16));
            Text hint = Txt(root, "Hint", "", 24, SubTextColor, TextAnchor.MiddleCenter);
            Rect(hint.rectTransform, new Vector2(0.05f, 0), new Vector2(0.95f, 0), new Vector2(0, 16), new Vector2(0, 60));
            Text banner = Txt(root, "Banner", "", 64, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Rect(banner.rectTransform, new Vector2(0f, 0.55f), new Vector2(1f, 0.75f), Vector2.zero, Vector2.zero);
            var bannerOutline = banner.gameObject.AddComponent<Outline>();
            bannerOutline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            bannerOutline.effectDistance = new Vector2(3f, -3f);

            // 접속자 목록 (왼쪽 위)
            RectTransform list = Img(UI("PlayerList", root), PanelColor, uiSprite).rectTransform;
            list.anchorMin = list.anchorMax = new Vector2(0, 1);
            list.pivot = new Vector2(0, 1);
            list.anchoredPosition = new Vector2(20, -20);
            list.sizeDelta = new Vector2(440, 0);
            var vl = VLayout(list.gameObject, 16, 8);
            var fit = list.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Pref(Txt(list, "Heading", "플레이어", 28, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold).gameObject, 40);
            RectTransform content = UI("Content", list);
            var cvl = VLayout(content.gameObject, 0, 6);
            cvl.padding = new RectOffset(0, 0, 0, 0);
            GameObject row = BuildPlayerRow(content);

            // 난입 요청 (오른쪽 위, 호스트)
            RectTransform req = Img(UI("JoinRequests", root), new Color(0.18f, 0.17f, 0.13f, 0.95f), uiSprite).rectTransform;
            req.anchorMin = req.anchorMax = new Vector2(1, 1);
            req.pivot = new Vector2(1, 1);
            req.anchoredPosition = new Vector2(-20, -20);
            req.sizeDelta = new Vector2(640, 0);
            VLayout(req.gameObject, 16, 8);
            req.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Pref(Txt(req, "Heading", "참가 요청", 28, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold).gameObject, 40);
            RectTransform reqContent = UI("Content", req);
            VLayout(reqContent.gameObject, 0, 6).padding = new RectOffset(0, 0, 0, 0);
            GameObject reqRow = BuildRequestRow(reqContent);

            // ESC 메뉴
            RectTransform menu = Img(UI("Menu", root), new Color(0, 0, 0, 0.6f), null).rectTransform;
            Stretch(menu);
            RectTransform box = Img(UI("Box", menu), new Color(0.15f, 0.16f, 0.19f, 0.98f), uiSprite).rectTransform;
            Rect(box, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-280, -250), new Vector2(280, 250));
            VLayout(box.gameObject, 36, 20);
            Pref(Txt(box, "Heading", "메뉴", 40, AccentColor, TextAnchor.MiddleCenter, FontStyle.Bold).gameObject, 60);
            Button cont = Btn(box, "ContinueButton", "계속하기", ItemColor, 32);
            Pref(cont.gameObject, 80);
            Button restart = Btn(box, "RestartButton", "스테이지 다시 시작", ItemColor, 30);
            Pref(restart.gameObject, 80);
            Button end = Btn(box, "EndGameButton", "게임 종료 (모두 로비로)", KhakiColor, 30);
            Pref(end.gameObject, 80);
            Button leave = Btn(box, "LeaveButton", "게임 나가기", RedColor, 30);
            Pref(leave.gameObject, 80);

            var so = new SerializedObject(ui);
            so.FindProperty("mapNameText").objectReferenceValue = mapName;
            so.FindProperty("hintText").objectReferenceValue = hint;
            so.FindProperty("playerListContent").objectReferenceValue = content;
            so.FindProperty("playerRowTemplate").objectReferenceValue = row;
            so.FindProperty("menuPanel").objectReferenceValue = menu.gameObject;
            so.FindProperty("continueButton").objectReferenceValue = cont;
            so.FindProperty("restartButton").objectReferenceValue = restart;
            so.FindProperty("bannerText").objectReferenceValue = banner;
            so.FindProperty("endGameButton").objectReferenceValue = end;
            so.FindProperty("leaveButton").objectReferenceValue = leave;
            so.FindProperty("joinRequestPanel").objectReferenceValue = req.gameObject;
            so.FindProperty("joinRequestContent").objectReferenceValue = reqContent;
            so.FindProperty("joinRequestTemplate").objectReferenceValue = reqRow;
            so.ApplyModifiedPropertiesWithoutUndo();

            menu.gameObject.SetActive(false);
            req.gameObject.SetActive(false);
            row.SetActive(false);
            reqRow.SetActive(false);
        }

        private static GameObject BuildPlayerRow(Transform parent)
        {
            RectTransform rt = UI("PlayerRowTemplate", parent);
            Pref(rt.gameObject, 40);
            RectTransform chip = UI("Color", rt);
            Rect(chip, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, -14), new Vector2(28, 14));
            Img(chip, Color.white, uiSprite);
            Text name = Txt(rt, "Name", "플레이어", 24, TextColor, TextAnchor.MiddleLeft);
            Rect(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(40, 0), new Vector2(-100, 0));
            Text ping = Txt(rt, "Ping", "0 ms", 22, SubTextColor, TextAnchor.MiddleRight);
            Rect(ping.rectTransform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-100, 0), Vector2.zero);
            return rt.gameObject;
        }

        private static GameObject BuildRequestRow(Transform parent)
        {
            RectTransform rt = UI("RequestRowTemplate", parent);
            Pref(rt.gameObject, 56);
            Text name = Txt(rt, "Name", "플레이어 님이 참가를 요청했습니다", 24, TextColor, TextAnchor.MiddleLeft);
            Rect(name.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-260, 0));
            Button approve = Btn(rt, "Approve", "승인", GreenColor, 24);
            Rect(approve.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-250, -24), new Vector2(-130, 24));
            Button reject = Btn(rt, "Reject", "거절", RedColor, 24);
            Rect(reject.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-120, -24), new Vector2(0, 24));
            return rt.gameObject;
        }

        // =====================================================================
        // 6. Lobby 씬 (로비 UI 재생성 + 맵 선택 + 네트워크 프리팹 등록)
        // =====================================================================

        private static void BuildLobbyScene(NetworkPrefabsList prefabList)
        {
            Scene scene = EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Single);
            LobbySceneBuilder.Build(scene, backSceneName: "", gameId: GameId, gameVersion: GameVersion);
            LoadUIResources(); // LobbySceneBuilder 가 리소스를 바꿀 수 있으므로 다시 로드

            // 맵 선택: 로비 하단 액션 바의 친구 초대 버튼 뒤에 추가
            // RoomRoot 는 비활성 상태라 GameObject.Find 로는 못 찾으므로 활성 캔버스에서 경로로 찾는다
            GameObject lobbyCanvas = GameObject.Find("SteamLobbyCanvas");
            Transform actionBar = lobbyCanvas != null ? lobbyCanvas.transform.Find("RoomRoot/ActionBar") : null;
            if (actionBar != null)
            {
                RectTransform rootRt = UI("MapSelector", actionBar);
                rootRt.gameObject.AddComponent<LayoutElement>().preferredWidth = 360;
                Transform invite = actionBar.Find("InviteButton");
                if (invite) rootRt.SetSiblingIndex(invite.GetSiblingIndex() + 1);

                Dropdown dropdown = MakeDropdown(rootRt, "MapDropdown");
                Stretch(dropdown.GetComponent<RectTransform>());
                Text mapName = Txt(rootRt, "MapName", "맵:", 26, TextColor, TextAnchor.MiddleLeft);

                var selector = rootRt.gameObject.AddComponent<MapSelector>();
                var so = new SerializedObject(selector);
                so.FindProperty("root").objectReferenceValue = rootRt.gameObject;
                so.FindProperty("dropdown").objectReferenceValue = dropdown;
                so.FindProperty("mapNameText").objectReferenceValue = mapName;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else Debug.LogWarning("[게임 구성] Lobby 씬에서 ActionBar 를 찾지 못해 맵 선택을 추가하지 못했습니다.");

            // NetworkManager 에 플레이어 프리팹 목록 등록
            var nm = Object.FindAnyObjectByType<NetworkManager>(FindObjectsInactive.Include);
            if (nm != null)
            {
                var lists = nm.NetworkConfig.Prefabs.NetworkPrefabsLists;
                if (lists == null) nm.NetworkConfig.Prefabs.NetworkPrefabsLists = lists = new List<NetworkPrefabsList>();
                lists.RemoveAll(l => l == null); // 삭제된 목록 참조 정리
                if (!lists.Contains(prefabList)) lists.Add(prefabList);
                EditorUtility.SetDirty(nm);
            }
            else Debug.LogWarning("[게임 구성] Lobby 씬에 NetworkManager 가 없습니다.");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[게임 구성] Lobby 씬을 구성했습니다 (색 선택, 맵 선택, 네트워크 프리팹).");
        }

        // =====================================================================
        // 7. 프리셋 / Build Profiles
        // =====================================================================

        private static void ConfigurePresetAndBuildSettings()
        {
            var preset = AssetDatabase.LoadAssetAtPath<SessionPreset>(LobbySceneBuilder.DefaultPresetPath);
            if (preset != null)
            {
                preset.gameSceneName = Path.GetFileNameWithoutExtension(InGameScenePath);
                preset.usePlayerColors = true;
                EditorUtility.SetDirty(preset);
            }

            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(LobbyScenePath, true),
                new EditorBuildSettingsScene(InGameScenePath, true),
            };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != LobbyScenePath && s.path != InGameScenePath && s.path != MapEditorScenePath) scenes.Add(s);
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[게임 구성] 프리셋 게임 씬 = InGame, Build Profiles 씬 = " + string.Join(", ", scenes.Select(s => Path.GetFileNameWithoutExtension(s.path))));
        }

        // =====================================================================
        // 헬퍼
        // =====================================================================

        private static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void AddGlobalLight()
        {
            var go = new GameObject("Global Light 2D");
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        private static void LoadUIResources()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            bgSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
            inputSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd");
            checkSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd");
            dropdownSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd");
            maskSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd");
        }

        private static GameObject CreateCanvas(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.layer = LayerMask.NameToLayer("UI");
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            return go;
        }

        private static RectTransform UI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Rect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static void Stretch(RectTransform rt) => Rect(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        private static Image Img(RectTransform rt, Color color, Sprite sprite)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Sliced; }
            return img;
        }

        private static Text Txt(Transform parent, string name, string value, int size, Color color, TextAnchor align, FontStyle style = FontStyle.Normal)
        {
            RectTransform rt = UI(name, parent);
            Stretch(rt);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static void Pref(GameObject go, float height)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }

        private static VerticalLayoutGroup VLayout(GameObject go, int padding, float spacing)
        {
            var vl = go.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(padding, padding, padding, padding);
            vl.spacing = spacing;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            return vl;
        }

        private static Button Btn(Transform parent, string name, string label, Color color, int fontSize)
        {
            RectTransform rt = UI(name, parent);
            Image img = Img(rt, color, uiSprite);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock cb = btn.colors;
            cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            cb.colorMultiplier = 1.2f;
            btn.colors = cb;
            Txt(rt, "Label", label, fontSize, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            return btn;
        }

        private static Dropdown MakeDropdown(Transform parent, string name)
        {
            var res = new DefaultControls.Resources
            {
                standard = uiSprite, background = bgSprite, inputField = inputSprite,
                checkmark = checkSprite, dropdown = dropdownSprite, mask = maskSprite,
            };
            GameObject go = DefaultControls.CreateDropdown(res);
            go.name = name;
            go.transform.SetParent(parent, false);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = LayerMask.NameToLayer("UI");
            var dropdown = go.GetComponent<Dropdown>();
            go.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.12f, 1f);
            foreach (Text t in go.GetComponentsInChildren<Text>(true)) { t.font = font; t.fontSize = 26; t.color = TextColor; }
            foreach (Image img in dropdown.template.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject.name == "Item Background") img.color = ItemColor;
                else if (img.gameObject.name == "Template") img.color = new Color(0.15f, 0.16f, 0.19f, 1f);
            }
            // 드롭다운 목록이 아래 화면 밖으로 나가지 않게 위로 펼침
            RectTransform tpl = dropdown.template;
            tpl.pivot = new Vector2(0.5f, 0f);
            tpl.anchorMin = new Vector2(0f, 1f);
            tpl.anchorMax = new Vector2(1f, 1f);
            tpl.anchoredPosition = new Vector2(0f, 2f);
            tpl.sizeDelta = new Vector2(0, 300);
            var item = tpl.Find("Viewport/Content/Item") as RectTransform;
            if (item != null) item.sizeDelta = new Vector2(item.sizeDelta.x, 56);
            return dropdown;
        }
    }
}
