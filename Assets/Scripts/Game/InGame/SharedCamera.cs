using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Player;
using UnityEngine;

namespace MagneticMultiGame.Game.InGame
{
    /// <summary>
    /// 모든 플레이어가 화면 안에 들어오도록 위치·줌을 자동 조절하는 공유 카메라.
    /// 목표 문에 들어간 플레이어는 제외하고, 줌은 최소~최대 크기 사이, 맵 밖은 가능한 한 보이지 않게 제한한다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class SharedCamera : MonoBehaviour
    {
        [Tooltip("가장 가까이 당겼을 때 화면 세로 절반 (유닛)")]
        [SerializeField] private float minSize = 6f;
        [Tooltip("가장 멀리 뺐을 때 화면 세로 절반 (유닛)")]
        [SerializeField] private float maxSize = 12f;
        [Tooltip("플레이어 주변 여백 (유닛)")]
        [SerializeField] private float padding = 3f;
        [SerializeField] private float moveSmoothTime = 0.2f;
        [SerializeField] private float zoomSmoothTime = 0.3f;

        // 원본 기본 스테이지 높이는 244픽셀이다. 스테이지가 길어도 한 번의 점프에 카메라가 따라 튀지 않는다.
        [SerializeField] private bool useSlimeFraming = true;
        private const float StageHalf = 122f / PlayerMotor.Pixels;
        private const float BodyMargin = 48f / PlayerMotor.Pixels;
        private bool framed;
        private Camera cam;
        private Vector3 moveVelocity;
        private float zoomVelocity;
        private static readonly int ClockOffset = Shader.PropertyToID("_SlimeClockOffset");

        private void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            if (!FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            cam.orthographicSize = useSlimeFraming ? StageHalf : minSize;
        }

        private void OnDisable() => Shader.SetGlobalFloat(ClockOffset, 0);

        private void LateUpdate()
        {
            var network = Unity.Netcode.NetworkManager.Singleton;
            Shader.SetGlobalFloat(ClockOffset, network && network.IsListening
                ? (float)(network.ServerTime.Time - Time.timeAsDouble) : 0f);
            bool any = false;
            Bounds b = default;
            foreach (var p in PlayerController.All)
            {
                if (p == null || p.InGoal.Value) continue;
                if (!any) { b = new Bounds(p.transform.position, Vector3.zero); any = true; }
                else b.Encapsulate(p.transform.position);
            }

            Rect map = MapContext.Map != null ? MapContext.Map.WorldBounds : default;
            if (!any)
            {
                framed = false;
                if (map.width <= 0) return;
                b = new Bounds(map.center, Vector3.zero);
            }

            float aspect = Mathf.Max(0.1f, cam.aspect);
            bool close = useSlimeFraming && any;
            // 기본 구도에서는 가장 가까운 정수 배율로 표시한다. 멀어지는 동료는 부드럽게 따라간다.
            float minimum = close ? StageHalf : minSize;
            if (close && cam.pixelHeight >= 244)
            {
                int scale = Mathf.Max(1, Mathf.RoundToInt(cam.pixelHeight / 244f));
                minimum = cam.pixelHeight / (2f * PlayerMotor.Pixels * scale);
            }
            float margin = close ? BodyMargin : padding;
            float needH = b.extents.y + margin;
            float needW = (b.extents.x + margin) / aspect;
            float targetSize = Mathf.Clamp(Mathf.Max(needH, needW), minimum, maxSize);
            if (map.width > 0)
                targetSize = Mathf.Min(targetSize, Mathf.Max(minimum, Mathf.Max(map.height * .5f, map.width * .5f / aspect)));
            bool initial = close && !framed;
            cam.orthographicSize = initial ? targetSize :
                Mathf.SmoothDamp(cam.orthographicSize, targetSize, ref zoomVelocity, zoomSmoothTime);
            Vector3 goal = b.center;
            if (close && framed)
            {
                float half = cam.orthographicSize;
                float bound = half * aspect;
                float safe = Mathf.Max(0, bound - needW);
                float pad = Mathf.Min(bound * .36f, safe);
                float vertical = Mathf.Max(0, half - needH);
                goal.x += Mathf.Clamp(transform.position.x - goal.x, pad - safe, safe - pad);
                goal.y += Mathf.Clamp(transform.position.y - goal.y, -vertical, vertical);
            }
            framed = any;
            if (map.width > 0)
            {
                float halfH = cam.orthographicSize, halfW = halfH * aspect;
                goal.x = map.width <= halfW * 2 ? map.center.x : Mathf.Clamp(goal.x, map.xMin + halfW, map.xMax - halfW);
                goal.y = map.height <= halfH * 2 ? map.center.y : Mathf.Clamp(goal.y, map.yMin + halfH, map.yMax - halfH);
            }
            goal.z = transform.position.z;
            if (initial)
            {
                zoomVelocity = 0;
                moveVelocity = Vector3.zero;
                transform.position = goal;
            }
            else transform.position = Vector3.SmoothDamp(transform.position, goal, ref moveVelocity, moveSmoothTime);
        }
    }
}
