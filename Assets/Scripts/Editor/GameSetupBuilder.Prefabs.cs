using System.IO;
using MagneticMultiGame.Game;
using MagneticMultiGame.Game.InGame;
using MagneticMultiGame.Game.Magnet;
using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Player;
using MagneticMultiGame.Game.Puzzle;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>게임 구성: 레이어 · 물리 재질 · 플레이어 · 맵 오브젝트 프리팹</summary>
    public static partial class GameSetupBuilder
    {
        private const string MapObjectPrefabFolder = "Assets/Prefabs/MapObjects";
        private const string RegistryPath = "Assets/Map/MapObjectRegistry.asset";
        private const string PhysicsFolder = "Assets/Physics";

        private static PhysicsMaterial2D frictionless, boxMaterial;

        // =====================================================================
        // 레이어 / 충돌 규칙
        // =====================================================================

        private static void EnsureLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            void SetLayer(int index, string name)
            {
                SerializedProperty p = layers.GetArrayElementAtIndex(index);
                if (p.stringValue != name) p.stringValue = name;
            }
            SetLayer(GameLayers.Ground, "Ground");
            SetLayer(GameLayers.Player, "Player");
            SetLayer(GameLayers.Props, "Props");
            SetLayer(GameLayers.Interactable, "Interactable");
            tagManager.ApplyModifiedPropertiesWithoutUndo();

            // Interactable(버튼·스위치·열쇠·문·가시) 은 지형하고만 부딪힘 (열쇠가 바닥에 놓이도록)
            for (int i = 0; i < 32; i++)
                Physics2D.IgnoreLayerCollision(GameLayers.Interactable, i, i != GameLayers.Ground);

            AssetDatabase.SaveAssets();
            Debug.Log("[게임 구성] 레이어: 6 Ground, 7 Player, 8 Props, 9 Interactable (Interactable 은 Ground 와만 충돌)");
        }

        private static void EnsurePhysicsMaterials()
        {
            EnsureFolder(PhysicsFolder);
            frictionless = LoadOrCreateMaterial($"{PhysicsFolder}/Frictionless.physicsMaterial2D", 0f);
            boxMaterial = LoadOrCreateMaterial($"{PhysicsFolder}/Box.physicsMaterial2D", 0.4f);
        }

        private static PhysicsMaterial2D LoadOrCreateMaterial(string path, float friction)
        {
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(path);
            if (mat != null) return mat;
            mat = new PhysicsMaterial2D(Path.GetFileNameWithoutExtension(path)) { friction = friction, bounciness = 0f };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // =====================================================================
        // 플레이어
        // =====================================================================

        private static readonly Vector2 PlayerColliderSize = new Vector2(0.72f, 0.9f);

        /// <summary>원점 중심, 지름 size 인 타원 둘레 점 (반시계)</summary>
        private static Vector2[] EllipsePoints(Vector2 size, int count)
        {
            var pts = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                pts[i] = new Vector2(Mathf.Cos(a) * size.x * 0.5f, Mathf.Sin(a) * size.y * 0.5f);
            }
            return pts;
        }

        private static GameObject BuildPlayerPrefab(Sprite ellipseSprite)
        {
            EnsureFolder(Path.GetDirectoryName(PlayerPrefabPath));

            var root = new GameObject("Player") { layer = GameLayers.Player };
            var rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 3.2f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            // 세로로 긴 타원 콜라이더 (가로 0.72 × 세로 0.9). freezeRotation 으로 굴러가지 않음
            var ellipse = root.AddComponent<PolygonCollider2D>();
            ellipse.points = EllipsePoints(PlayerColliderSize, 32);
            ellipse.sharedMaterial = frictionless;

            root.AddComponent<NetworkObject>();
            ConfigureTransformSync(root.AddComponent<NetworkTransform>(), NetworkTransform.AuthorityModes.Server);
            root.AddComponent<NetworkRigidbody2D>();
            var avatar = root.AddComponent<PlayerAvatar>();
            root.AddComponent<PlayerController>();
            var magnet = root.AddComponent<MagnetBody>();
            root.AddComponent<PlayerMagnet>();
            var visual = root.AddComponent<MagnetVisual>();

            SpriteRenderer outline = AddSprite(root.transform, "PoleOutline", ellipseSprite, MagnetVisual.NColor, new Vector2(0.82f, 1.0f), Vector2.zero, 9);
            SpriteRenderer body = AddSprite(root.transform, "Body", ellipseSprite, Color.white, new Vector2(0.7f, 0.88f), Vector2.zero, 10);

            // 이름표 (월드 공간 캔버스)
            var tagGo = new GameObject("NameTag", typeof(RectTransform), typeof(Canvas)) { layer = GameLayers.Player };
            tagGo.transform.SetParent(root.transform, false);
            var tagRt = tagGo.GetComponent<RectTransform>();
            tagRt.sizeDelta = new Vector2(400, 60);
            tagRt.localPosition = new Vector3(0f, 0.8f, 0f);
            tagRt.localScale = new Vector3(0.01f, 0.01f, 1f);
            var canvas = tagGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 20;
            var label = Txt(tagGo.transform, "Label", "플레이어", 30, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            var labelOutline = label.gameObject.AddComponent<Outline>();
            labelOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            labelOutline.effectDistance = new Vector2(2f, -2f);

            Wire(avatar, ("body", body), ("nameLabel", label));
            ConfigureMagnet(magnet, MagnetPole.N, power: 20f, receptiveness: 1f, range: 2.5f, isFixed: false);
            Wire(visual, ("magnet", magnet), ("outline", outline));
            SlimeVisualSetup.ApplyTo(root); // 픽셀아트 슬라임 모습 (SlimeDeform 쉐이더 + SlimeDeformer)

            return SaveNetworkPrefab(root, PlayerPrefabPath);
        }

        // =====================================================================
        // 맵 오브젝트 프리팹 11종 + 레지스트리
        // =====================================================================

        private static MapObjectRegistry BuildMapObjectPrefabs(Sprite sq)
        {
            EnsureFolder(MapObjectPrefabFolder);
            EnsureFolder(Path.GetDirectoryName(RegistryPath));
            var registry = AssetDatabase.LoadAssetAtPath<MapObjectRegistry>(RegistryPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<MapObjectRegistry>();
                AssetDatabase.CreateAsset(registry, RegistryPath);
            }

            registry.Set(MapObjectType.FixedMagnet, BuildFixedMagnet(sq));
            registry.Set(MapObjectType.MagnetBox, BuildBox(sq, magnetic: true));
            registry.Set(MapObjectType.PlainBox, BuildBox(sq, magnetic: false));
            registry.Set(MapObjectType.PoleSwitch, BuildPoleSwitch(sq));
            registry.Set(MapObjectType.PressurePlate, BuildPressurePlate(sq));
            registry.Set(MapObjectType.Gate, BuildMover(sq, "Gate", MapObjectType.Gate, ChannelMover.MoveMode.Gate, 1, new Vector2(0f, 3f), 4f, new Color(0.34f, 0.36f, 0.44f)));
            registry.Set(MapObjectType.MovingPlatform, BuildMover(sq, "MovingPlatform", MapObjectType.MovingPlatform, ChannelMover.MoveMode.PingPong, 0, new Vector2(4f, 0f), 2.5f, new Color(0.42f, 0.48f, 0.56f)));
            registry.Set(MapObjectType.Key, BuildKey(sq));
            registry.Set(MapObjectType.GoalDoor, BuildGoalDoor(sq));
            registry.Set(MapObjectType.Spike, BuildSpike(sq));
            registry.Set(MapObjectType.SolidBlock, BuildSolidBlock(sq));
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            Debug.Log($"[게임 구성] 맵 오브젝트 프리팹 {registry.entries.Count}종: {MapObjectPrefabFolder}");
            return registry;
        }

        private static GameObject NewMapObject(string name, MapObjectType type, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.AddComponent<NetworkObject>();
            var mo = go.AddComponent<MapObject>();
            var so = new SerializedObject(mo);
            so.FindProperty("type").intValue = (int)type;
            so.ApplyModifiedPropertiesWithoutUndo();
            return go;
        }

        private static GameObject BuildFixedMagnet(Sprite sq)
        {
            var go = NewMapObject("FixedMagnet", MapObjectType.FixedMagnet, GameLayers.Ground);
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
            var magnet = go.AddComponent<MagnetBody>();
            go.AddComponent<ObjectMagnetPole>();
            var visual = go.AddComponent<MagnetVisual>();
            SpriteRenderer outline = AddSprite(go.transform, "PoleOutline", sq, MagnetVisual.NColor, Vector2.one, Vector2.zero, 5);
            AddSprite(go.transform, "Body", sq, new Color(0.32f, 0.34f, 0.40f), new Vector2(0.8f, 0.8f), Vector2.zero, 6);
            ConfigureMagnet(magnet, MagnetPole.N, power: 60f, receptiveness: 0f, range: 4f, isFixed: true);
            Wire(visual, ("magnet", magnet), ("outline", outline));
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/FixedMagnet.prefab");
        }

        private static GameObject BuildBox(Sprite sq, bool magnetic)
        {
            string name = magnetic ? "MagnetBox" : "PlainBox";
            var go = NewMapObject(name, magnetic ? MapObjectType.MagnetBox : MapObjectType.PlainBox, GameLayers.Props);
            var rb = go.AddComponent<Rigidbody2D>();
            rb.mass = 2f;
            rb.gravityScale = 3f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.96f, 0.96f);
            col.sharedMaterial = boxMaterial;
            ConfigureTransformSync(go.AddComponent<NetworkTransform>(), NetworkTransform.AuthorityModes.Server);
            go.AddComponent<NetworkRigidbody2D>();

            if (magnetic)
            {
                var magnet = go.AddComponent<MagnetBody>();
                go.AddComponent<ObjectMagnetPole>();
                var visual = go.AddComponent<MagnetVisual>();
                SpriteRenderer outline = AddSprite(go.transform, "PoleOutline", sq, MagnetVisual.NColor, new Vector2(0.96f, 0.96f), Vector2.zero, 5);
                AddSprite(go.transform, "Body", sq, new Color(0.55f, 0.40f, 0.28f), new Vector2(0.78f, 0.78f), Vector2.zero, 6);
                ConfigureMagnet(magnet, MagnetPole.N, power: 25f, receptiveness: 1f, range: 3.5f, isFixed: false);
                Wire(visual, ("magnet", magnet), ("outline", outline));
            }
            else
            {
                AddSprite(go.transform, "Body", sq, new Color(0.62f, 0.50f, 0.34f), new Vector2(0.96f, 0.96f), Vector2.zero, 5);
                AddSprite(go.transform, "Inner", sq, new Color(0.50f, 0.40f, 0.27f), new Vector2(0.7f, 0.7f), Vector2.zero, 6);
            }
            go.AddComponent<PushableBox>();
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/{name}.prefab");
        }

        private static GameObject BuildPoleSwitch(Sprite sq)
        {
            var go = NewMapObject("PoleSwitch", MapObjectType.PoleSwitch, GameLayers.Interactable);
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(0.8f, 1f);
            var sw = go.AddComponent<PoleSwitch>();
            AddSprite(go.transform, "Base", sq, new Color(0.35f, 0.35f, 0.38f), new Vector2(0.6f, 0.22f), new Vector2(0f, -0.39f), 4);
            var handle = new GameObject("Handle").transform;
            handle.SetParent(go.transform, false);
            handle.localPosition = new Vector3(0f, -0.3f, 0f);
            AddSprite(handle, "Stick", sq, new Color(0.85f, 0.85f, 0.85f), new Vector2(0.1f, 0.6f), new Vector2(0f, 0.3f), 5);
            SpriteRenderer lamp = AddSprite(go.transform, "Lamp", sq, new Color(0.5f, 0.5f, 0.5f), new Vector2(0.18f, 0.12f), new Vector2(0f, -0.39f), 6);
            Wire(sw, ("handle", handle), ("lamp", lamp));
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/PoleSwitch.prefab");
        }

        private static GameObject BuildPressurePlate(Sprite sq)
        {
            var go = NewMapObject("PressurePlate", MapObjectType.PressurePlate, GameLayers.Ground);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1f, 0.25f);
            col.offset = new Vector2(0f, -0.375f);
            var plate = go.AddComponent<PressurePlate>();
            AddSprite(go.transform, "Base", sq, new Color(0.25f, 0.25f, 0.28f), new Vector2(1f, 0.14f), new Vector2(0f, -0.43f), 4);
            SpriteRenderer cap = AddSprite(go.transform, "Cap", sq, new Color(0.75f, 0.6f, 0.25f), new Vector2(0.8f, 0.12f), new Vector2(0f, -0.3f), 5);
            Wire(plate, ("cap", cap));
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/PressurePlate.prefab");
        }

        private static GameObject BuildMover(Sprite sq, string name, MapObjectType type, ChannelMover.MoveMode mode, int channel, Vector2 offset, float speed, Color color)
        {
            var go = NewMapObject(name, type, GameLayers.Ground);
            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
            ConfigureTransformSync(go.AddComponent<NetworkTransform>(), NetworkTransform.AuthorityModes.Server);
            var mover = go.AddComponent<ChannelMover>();
            // 문은 벽 타일(정렬 2) 뒤로 숨으며 열리도록 정렬 1
            AddSprite(go.transform, "Body", sq, color, Vector2.one, Vector2.zero, type == MapObjectType.Gate ? 1 : 3);
            var so = new SerializedObject(mover);
            so.FindProperty("mode").enumValueIndex = (int)mode;
            so.FindProperty("channel").intValue = channel;
            so.FindProperty("offset").vector2Value = offset;
            so.FindProperty("speed").floatValue = speed;
            so.ApplyModifiedPropertiesWithoutUndo();
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/{name}.prefab");
        }

        private static GameObject BuildKey(Sprite sq)
        {
            var go = NewMapObject("Key", MapObjectType.Key, GameLayers.Interactable);
            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 3f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            go.AddComponent<BoxCollider2D>().size = new Vector2(0.5f, 0.5f);
            ConfigureTransformSync(go.AddComponent<NetworkTransform>(), NetworkTransform.AuthorityModes.Server);
            go.AddComponent<NetworkRigidbody2D>();
            go.AddComponent<KeyItem>();
            SpriteRenderer gem = AddSprite(go.transform, "Body", sq, new Color(1f, 0.82f, 0.25f), new Vector2(0.38f, 0.38f), Vector2.zero, 12);
            gem.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            AddSprite(go.transform, "Shine", sq, new Color(1f, 0.95f, 0.7f), new Vector2(0.12f, 0.12f), new Vector2(0f, 0.04f), 13);
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/Key.prefab");
        }

        private static GameObject BuildGoalDoor(Sprite sq)
        {
            var go = NewMapObject("GoalDoor", MapObjectType.GoalDoor, GameLayers.Interactable);
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1f, 2f);
            col.offset = new Vector2(0f, 0.5f);
            var door = go.AddComponent<GoalDoor>();
            AddSprite(go.transform, "Frame", sq, new Color(0.30f, 0.22f, 0.15f), new Vector2(1.1f, 2.05f), new Vector2(0f, 0.52f), 3);
            SpriteRenderer panel = AddSprite(go.transform, "Panel", sq, new Color(0.95f, 0.85f, 0.45f), new Vector2(0.8f, 1.8f), new Vector2(0f, 0.45f), 4);
            Wire(door, ("panel", panel));
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/GoalDoor.prefab");
        }

        private static GameObject BuildSpike(Sprite sq)
        {
            var go = NewMapObject("Spike", MapObjectType.Spike, GameLayers.Interactable);
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(0.9f, 0.4f);
            col.offset = new Vector2(0f, -0.3f);
            go.AddComponent<Hazard>();
            for (int i = -1; i <= 1; i++)
            {
                SpriteRenderer s = AddSprite(go.transform, $"Spike{i + 1}", sq, new Color(0.88f, 0.25f, 0.25f), new Vector2(0.24f, 0.24f), new Vector2(i * 0.32f, -0.38f), 4);
                s.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            AddSprite(go.transform, "Base", sq, new Color(0.45f, 0.18f, 0.18f), new Vector2(1f, 0.1f), new Vector2(0f, -0.45f), 4);
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/Spike.prefab");
        }

        /// <summary>벽 타일과 같은 성질의 단단한 블록 (크기는 Scale). 인원별 턱 높이 등에 사용</summary>
        private static GameObject BuildSolidBlock(Sprite sq)
        {
            var go = NewMapObject("SolidBlock", MapObjectType.SolidBlock, GameLayers.Ground);
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
            AddSprite(go.transform, "Body", sq, new Color(0.45f, 0.42f, 0.36f), Vector2.one, Vector2.zero, 2); // MapRenderer 벽 색·정렬
            return SaveNetworkPrefab(go, $"{MapObjectPrefabFolder}/SolidBlock.prefab");
        }

        // =====================================================================
        // 헬퍼
        // =====================================================================

        private static SpriteRenderer AddSprite(Transform parent, string name, Sprite sprite, Color color, Vector2 size, Vector2 offset, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = offset;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }

        private static void ConfigureTransformSync(NetworkTransform nt, NetworkTransform.AuthorityModes authority)
        {
            nt.AuthorityMode = authority;
            nt.SyncPositionZ = false;
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleY = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = false;
            nt.SyncScaleY = false;
            nt.SyncScaleZ = false;
            nt.Interpolate = true;
        }

        private static void ConfigureMagnet(MagnetBody magnet, MagnetPole pole, float power, float receptiveness, float range, bool isFixed)
        {
            var so = new SerializedObject(magnet);
            so.FindProperty("pole").enumValueIndex = (int)pole;
            so.FindProperty("power").floatValue = power;
            so.FindProperty("receptiveness").floatValue = receptiveness;
            so.FindProperty("range").floatValue = range;
            so.FindProperty("isFixed").boolValue = isFixed;
            so.FindProperty("falloff").enumValueIndex = (int)MagnetFalloff.Linear;
            so.FindProperty("occluderMask").intValue = GameLayers.DefaultMagnetOccluders;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Wire(Object target, params (string prop, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (prop, value) in refs)
            {
                SerializedProperty p = so.FindProperty(prop);
                if (p == null) { Debug.LogWarning($"[게임 구성] {target.GetType().Name} 에 '{prop}' 필드가 없습니다."); continue; }
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject SaveNetworkPrefab(GameObject root, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            EnsureNetworkObjectHash(prefab);
            return prefab;
        }
    }
}
