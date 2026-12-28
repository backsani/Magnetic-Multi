using System.IO;
using MagneticMultiGame.Game.Magnet;
using MagneticMultiGame.Game.Player;
using UnityEditor;
using UnityEngine;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>
    /// 플레이어를 픽셀아트 슬라임 모습으로 바꾼다 (SlimeDeform 쉐이더 + SlimeDeformer).
    /// - 32×32 임시 슬라임 텍스처와 머티리얼은 없을 때만 만든다 (직접 그린 이미지로 덮어쓴 파일은 건드리지 않음).
    /// - 메뉴: Tools > Magnetic Multi-Game > Apply Slime Visual (Player.prefab 수정).
    /// - GameSetupBuilder 가 플레이어 프리팹을 만들 때도 ApplyTo 를 호출한다.
    /// </summary>
    public static class SlimeVisualSetup
    {
        private const string Folder = "Assets/Art/Slime";
        public const string TexturePath = Folder + "/Slime32.png";
        public const string MaterialPath = Folder + "/SlimeDeform.mat";
        private const string ShaderName = "MagneticMultiGame/SlimeDeform";
        private const string PlayerPrefabPath = "Assets/Prefabs/Game/Player.prefab";

        private const int Size = 32;
        private const int PixelsPerUnit = 32;            // 23×29 px 몸 = 0.72×0.9 유닛 (플레이어 콜라이더)
        private static readonly Vector2 BodyRadius = new Vector2(11.5f, 14.5f); // 쉐이더 _BodyExtents

        [MenuItem("Tools/Magnetic Multi-Game/Apply Slime Visual")]
        public static void ApplyToPlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                if (!ApplyTo(root)) return;
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log("[슬라임] Player 프리팹에 슬라임 모습을 적용했습니다: " + PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>플레이어 루트에 슬라임 스프라이트·머티리얼·SlimeDeformer 연결. 실패하면 false</summary>
        public static bool ApplyTo(GameObject root)
        {
            Sprite sprite = EnsureSprite();
            Material material = EnsureMaterial();
            if (sprite == null || material == null) return false;

            Transform bodyT = root.transform.Find("Body");
            if (bodyT == null) { Debug.LogError("[슬라임] 플레이어에 'Body' 자식이 없습니다."); return false; }
            var body = bodyT.GetComponent<SpriteRenderer>();
            body.sprite = sprite;
            body.sharedMaterial = material;
            bodyT.localRotation = Quaternion.identity;
            bodyT.localScale = Vector3.one;
            bodyT.localPosition = Vector3.zero;

            SpriteRenderer outline = null;
            Transform outlineT = root.transform.Find("PoleOutline");
            if (outlineT != null)
            {
                outline = outlineT.GetComponent<SpriteRenderer>();
                outline.enabled = false; // 극은 코어로 표시
            }

            var deformer = root.GetComponent<SlimeDeformer>();
            if (deformer == null) deformer = root.AddComponent<SlimeDeformer>();
            var so = new SerializedObject(deformer);
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("poleOutline").objectReferenceValue = outline;
            so.FindProperty("magnet").objectReferenceValue = root.GetComponent<MagnetBody>();
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static Material EnsureMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat != null) return mat;
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) { Debug.LogError("[슬라임] 쉐이더를 찾을 수 없습니다: " + ShaderName); return null; }
            EnsureFolder(Folder);
            mat = new Material(shader);
            mat.SetVector("_BodyExtents", new Vector4(BodyRadius.x, BodyRadius.y, 0f, 0f));
            AssetDatabase.CreateAsset(mat, MaterialPath);
            return mat;
        }

        private static Sprite EnsureSprite()
        {
            if (!File.Exists(TexturePath))
            {
                EnsureFolder(Folder);
                File.WriteAllBytes(TexturePath, CreatePlaceholderTexture().EncodeToPNG());
                AssetDatabase.ImportAsset(TexturePath);

                var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = PixelsPerUnit;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect; // 쉐이더가 uv 0~1 사각형을 전제로 함
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturePath);
            if (sprite == null) Debug.LogError("[슬라임] 스프라이트를 불러오지 못했습니다: " + TexturePath);
            return sprite;
        }

        /// <summary>회색 계열 임시 슬라임 (SpriteRenderer.color = 플레이어 색이 곱해짐). 몸 중심 = 16번 텍셀</summary>
        private static Texture2D CreatePlaceholderTexture()
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var px = new Color32[Size * Size];
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 baseC = new Color32(222, 222, 222, 255);
            Color32 shade = new Color32(176, 176, 176, 255);
            Color32 rim = new Color32(140, 140, 140, 255);
            Color32 light = new Color32(255, 255, 255, 255);
            Color32 eye = new Color32(40, 40, 46, 255);

            bool Inside(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Size || y >= Size) return false;
                float dx = (x - 16) / BodyRadius.x, dy = (y - 16) / BodyRadius.y;
                return dx * dx + dy * dy <= 1f;
            }

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Color32 c = clear;
                    if (Inside(x, y))
                    {
                        float ny = (y - 16) / BodyRadius.y;
                        float nx = (x - 16) / BodyRadius.x;
                        bool edge = !Inside(x - 1, y) || !Inside(x + 1, y) || !Inside(x, y - 1) || !Inside(x, y + 1);
                        if (edge) c = rim;
                        else if (ny < -0.45f || nx > 0.6f) c = shade;
                        else c = baseC;
                    }
                    px[y * Size + x] = c;
                }
            }

            void Set(int x, int y, Color32 c) { if (Inside(x, y)) px[y * Size + x] = c; }
            // 하이라이트 (왼쪽 위)
            Set(9, 23, light); Set(10, 23, light); Set(9, 22, light); Set(10, 24, light); Set(11, 24, light);
            // 눈
            for (int y = 17; y <= 19; y++) { Set(12, y, eye); Set(13, y, eye); Set(19, y, eye); Set(20, y, eye); }

            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
