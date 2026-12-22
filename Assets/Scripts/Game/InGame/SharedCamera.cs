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

        private Camera cam;
        private Vector3 moveVelocity;
        private float zoomVelocity;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = minSize;
        }

        private void LateUpdate()
        {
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
                if (map.width <= 0) return;
                b = new Bounds(map.center, Vector3.zero);
            }

            float aspect = Mathf.Max(0.1f, cam.aspect);
            float needH = b.extents.y + padding;
            float needW = (b.extents.x + padding) / aspect;
            float targetSize = Mathf.Clamp(Mathf.Max(needH, needW), minSize, maxSize);
            if (map.width > 0) targetSize = Mathf.Min(targetSize, Mathf.Max(minSize, Mathf.Max(map.height * 0.5f, map.width * 0.5f / aspect)));
            cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, targetSize, ref zoomVelocity, zoomSmoothTime);

            Vector3 goal = b.center;
            if (map.width > 0)
            {
                float halfH = cam.orthographicSize, halfW = halfH * aspect;
                goal.x = map.width <= halfW * 2 ? map.center.x : Mathf.Clamp(goal.x, map.xMin + halfW, map.xMax - halfW);
                goal.y = map.height <= halfH * 2 ? map.center.y : Mathf.Clamp(goal.y, map.yMin + halfH, map.yMax - halfH);
            }
            goal.z = transform.position.z;
            transform.position = Vector3.SmoothDamp(transform.position, goal, ref moveVelocity, moveSmoothTime);
        }
    }
}
