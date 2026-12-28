using UnityEngine;

namespace MagneticMultiGame.Game.Magnet
{
    /// <summary>
    /// 자성 표시.
    /// - 테두리: 극 색 (N = 파랑, S = 빨강). 극이 바뀌면 잠깐 밝게 깜빡임
    /// - 범위: 콜라이더 경계에서 범위만큼 떨어진 둥근 사각형을 희미하게 표시 (MagnetBody.showRangeInGame)
    /// </summary>
    [DisallowMultipleComponent]
    public class MagnetVisual : MonoBehaviour
    {
        public static readonly Color NColor = new Color(0.28f, 0.52f, 1f);
        public static readonly Color SColor = new Color(0.95f, 0.28f, 0.28f);

        public static readonly Color NeutralColor = new Color(0.6f, 0.6f, 0.62f);

        public static Color PoleColor(MagnetPole p) =>
            p == MagnetPole.N ? NColor : p == MagnetPole.S ? SColor : NeutralColor;

        [SerializeField] private MagnetBody magnet;
        [Tooltip("몸 뒤에 깔리는 조금 더 큰 사각형 (테두리)")]
        [SerializeField] private SpriteRenderer outline;
        [Tooltip("범위 표시 투명도")]
        [Range(0f, 1f)] [SerializeField] private float rangeAlpha = 0.5f;
        [SerializeField] private int rangeSortingOrder = -5;

        private bool playerBody;
        private SpriteRenderer rangeRenderer;
        private float flashTimer;
        private float spriteRange = -1f;
        private static Texture2D rangeTexture;

        private void Awake()
        {
            if (magnet == null) magnet = GetComponent<MagnetBody>();
            playerBody = gameObject.layer == GameLayers.Player;
        }

        private void OnEnable()
        {
            if (magnet == null) return;
            magnet.PoleChanged += OnPoleChanged;
            magnet.SettingsChanged += ApplyColors;
            ApplyColors();
        }

        private void OnDisable()
        {
            if (magnet != null)
            {
                magnet.PoleChanged -= OnPoleChanged;
                magnet.SettingsChanged -= ApplyColors;
            }
            if (rangeRenderer) rangeRenderer.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (rangeRenderer) Destroy(rangeRenderer.gameObject);
        }

        private void OnPoleChanged(MagnetPole _)
        {
            flashTimer = 0.2f;
            ApplyColors();
        }

        private void ApplyColors()
        {
            if (magnet == null) return;
            if (outline) outline.color = PoleColor(magnet.Pole);
        }

        private void LateUpdate()
        {
            if (magnet == null) return;

            if (flashTimer > 0f && outline)
            {
                flashTimer -= Time.deltaTime;
                outline.color = Color.Lerp(PoleColor(magnet.Pole), Color.white, Mathf.Clamp01(flashTimer / 0.2f) * 0.7f);
            }

            UpdateRange();
        }

        private void UpdateRange()
        {
            // 여러 슬라임의 범위가 겹쳐 얼굴을 가리지 않게 극을 바꿀 때만 잠깐 표시한다.
            bool show = (!playerBody || flashTimer > 0f) && Application.isPlaying && magnet.ShowRangeInGame && magnet.MainCollider != null && magnet.MainCollider.enabled && magnet.Power > 0f && !magnet.IsNeutral;
            if (!show)
            {
                if (rangeRenderer) rangeRenderer.gameObject.SetActive(false);
                return;
            }

            if (rangeRenderer == null)
            {
                // 부모 스케일 영향을 받지 않도록 독립 오브젝트로 만든다
                var go = new GameObject(name + "_MagnetRange");
                rangeRenderer = go.AddComponent<SpriteRenderer>();
                rangeRenderer.drawMode = SpriteDrawMode.Sliced;
                rangeRenderer.sortingOrder = rangeSortingOrder;
                var src = outline != null ? outline : GetComponentInChildren<SpriteRenderer>();
                if (src != null) rangeRenderer.sharedMaterial = src.sharedMaterial;
            }
            rangeRenderer.gameObject.SetActive(true);

            float r = magnet.Range;
            if (!Mathf.Approximately(spriteRange, r))
            {
                // 9분할 모서리 반지름(32px) 이 월드에서 range 가 되도록 픽셀당 유닛을 맞춘다
                spriteRange = r;
                Texture2D tex = RangeTexture;
                rangeRenderer.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                    32f / r, 0, SpriteMeshType.FullRect, new Vector4(32, 32, 32, 32));
            }

            Bounds b = magnet.MainCollider.bounds;
            rangeRenderer.transform.position = new Vector3(b.center.x, b.center.y, 0f);
            rangeRenderer.size = new Vector2(b.size.x + r * 2f, b.size.y + r * 2f);
            Color c = PoleColor(magnet.Pole);
            c.a = rangeAlpha;
            rangeRenderer.color = c;
        }

        /// <summary>둥근 사각형 범위 텍스처 (안쪽은 아주 옅게, 가장자리는 선)</summary>
        private static Texture2D RangeTexture
        {
            get
            {
                if (rangeTexture != null) return rangeTexture;
                // 모서리 32px + 가운데 2px (9분할 시 가운데가 늘어남)
                const int size = 66, radius = 32;
                rangeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "MagnetRange" };
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        // 가장 가까운 모서리 원 중심까지 거리 (가운데 2px 띠는 직선 구간)
                        float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                        float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                        float edge = radius - d; // 경계까지 남은 픽셀
                        byte a = edge < 0 ? (byte)0 : edge < 1.5f ? (byte)200 : (byte)25;
                        px[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }
                rangeTexture.SetPixels32(px);
                rangeTexture.Apply();
                return rangeTexture;
            }
        }
    }
}
