using System;
using System.Collections.Generic;
using MagneticMultiGame.Game.Map;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Magnet
{
    /// <summary>극 (바이너리·네트워크에 byte 로 저장, 값을 바꾸지 말 것)</summary>
    public enum MagnetPole : byte
    {
        N = 0,
        S = 1,
        /// <summary>중립: 자력을 주지도 받지도 않음</summary>
        Neutral = 2,
    }

    /// <summary>거리에 따라 자성이 약해지는 방식</summary>
    public enum MagnetFalloff : byte
    {
        /// <summary>곡선: 가로축 = 거리/범위(0~1), 세로축 = 세기 비율</summary>
        Curve = 0,
        /// <summary>지수: (최소 거리 / 거리)^지수. 2 면 실제 자석처럼 거리 제곱에 반비례</summary>
        InversePower = 1,
        /// <summary>선형: 범위 끝에서 0, 가장 가까울 때 1</summary>
        Linear = 2,
    }

    /// <summary>
    /// 자성 컴포넌트. 이 컴포넌트를 가진 오브젝트끼리 서로 당기거나(다른 극) 밀어낸다(같은 극).
    ///
    /// 힘 계산 (받는 쪽 B 가 내보내는 쪽 A 에게서 받는 힘)
    ///   거리 d = A, B 콜라이더의 가장 가까운 점 사이 거리
    ///   d &lt;= A.범위 이고, 두 점 사이에 A.차폐 레이어 물체가 없을 때만
    ///   크기 = A.자성 파워 × A.감쇠(d / A.범위) × B.반응도   (최대 B.최대 힘)
    ///   방향 = 다른 극이면 A 쪽으로, 같은 극이면 A 반대쪽으로
    ///
    /// 고정(isFixed) 이면 자성은 내보내지만 힘을 받지 않는다 (벽·천장 자석).
    /// 네트워크: 힘은 그 오브젝트의 권한자(플레이어·상자 = 호스트)만 적용한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagnetBody : MonoBehaviour, IMapObjectProperties
    {
        [Header("극")]
        [SerializeField] private MagnetPole pole = MagnetPole.N;

        [Header("세기")]
        [Tooltip("다른 자성체에 주는 힘의 크기")]
        [Min(0f)] [SerializeField] private float power = 30f;
        [Tooltip("다른 자성체에게서 받는 힘의 배율. 0 이면 힘을 받지 않음")]
        [Min(0f)] [SerializeField] private float receptiveness = 1f;
        [Tooltip("자성이 미치는 거리 (콜라이더 표면 기준, 유닛)")]
        [Min(0.1f)] [SerializeField] private float range = 4f;
        [Tooltip("한 번에 받을 수 있는 힘의 최대값 (너무 가까울 때 튀는 것 방지)")]
        [Min(0f)] [SerializeField] private float maxForce = 150f;
        [Tooltip("흔들림 억제: 자성 힘 방향으로 움직이는 속도를 줄여 용수철처럼 튕기지 않고 자리를 잡게 함 (0 = 끔)")]
        [Min(0f)] [SerializeField] private float stabilization = 6f;

        [Header("감쇠 (멀수록 약해짐)")]
        [SerializeField] private MagnetFalloff falloff = MagnetFalloff.Linear;
        [Tooltip("Curve 방식: 가로 = 거리/범위 (0~1), 세로 = 세기 비율 (0~1)")]
        [SerializeField] private AnimationCurve falloffCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
        [Tooltip("InversePower 방식의 지수")]
        [Min(0f)] [SerializeField] private float falloffExponent = 2f;
        [Tooltip("InversePower 방식에서 이 거리 이내는 최대 세기 (0 나누기 방지)")]
        [Min(0.01f)] [SerializeField] private float minDistance = 0.3f;

        [Header("고정")]
        [Tooltip("true 면 자성은 내보내지만 자신은 움직이지 않음")]
        [SerializeField] private bool isFixed;

        [Header("차폐")]
        [Tooltip("이 자성체의 자성을 막는 레이어. 두 자성체 사이에 이 레이어의 물체가 있으면 힘이 전달되지 않음")]
        [SerializeField] private LayerMask occluderMask = GameLayers.DefaultMagnetOccluders;

        [Header("표시")]
        [Tooltip("게임 중 희미한 범위 원 표시 (MagnetVisual)")]
        [SerializeField] private bool showRangeInGame = true;

        [Header("참조 (비우면 자동)")]
        [SerializeField] private Collider2D mainCollider;
        [SerializeField] private Rigidbody2D body;

        /// <summary>현재 활성화된 모든 자성체</summary>
        public static readonly List<MagnetBody> All = new List<MagnetBody>();
        // 플레이어 사이의 장은 SlimeGroup이 담당한다. 플레이어가 순회할 맵 자석만 따로 유지한다.
        internal static readonly List<MagnetBody> MapSources = new List<MagnetBody>();
        private bool playerLayer;

        public event Action<MagnetPole> PoleChanged;
        public event Action SettingsChanged;

        public MagnetPole Pole => pole;
        public float Power => power;
        public float Receptiveness => receptiveness;
        public float Range => range;
        public bool IsFixed => isFixed;
        public bool ShowRangeInGame => showRangeInGame;
        public LayerMask OccluderMask => occluderMask;
        public Collider2D MainCollider => mainCollider;
        public Rigidbody2D Body => body;

        /// <summary>마지막 FixedUpdate 에서 받은 자성 힘 (디버그·UI)</summary>
        public Vector2 LastForce { get; private set; }

        /// <summary>마지막 FixedUpdate 의 순수 자기장 힘 (흔들림 억제 적용 전, 최대 힘 제한 후). 플레이어 조작 계산용</summary>
        public Vector2 FieldForce { get; private set; }

        /// <summary>흔들림 억제의 축별 배율 (기본 1,1). 플레이어가 입력 중인 축의 억제를 줄일 때 사용</summary>
        public Vector2 StabilizationScale { get; set; } = Vector2.one;

        // 접합부에 이미 구속력이 작용하므로 그룹 내부 자력과 분리 직후의 재흡착을 막는다.
        internal object MotionGroup { get; set; }
        internal bool SharesGroup(MagnetBody other) =>
            MotionGroup != null && other != null && MotionGroup == other.MotionGroup;
        internal readonly Dictionary<MagnetBody, float> ReleasedUntil = new Dictionary<MagnetBody, float>();
        internal bool Cooling(MagnetBody other) =>
            ReleasedUntil.TryGetValue(other, out float until) && Time.fixedTime < until;

        private NetworkObject netObj;
        private static readonly RaycastHit2D[] hitBuffer = new RaycastHit2D[16];

        private void Awake() => ResolveReferences();

        private void OnValidate()
        {
            ResolveReferences();
            SettingsChanged?.Invoke();
        }

        private void ResolveReferences()
        {
            if (mainCollider == null)
            {
                foreach (var c in GetComponentsInChildren<Collider2D>())
                    if (!c.isTrigger) { mainCollider = c; break; }
            }
            if (body == null) body = GetComponent<Rigidbody2D>();
            if (netObj == null) netObj = GetComponentInParent<NetworkObject>();
        }

        private void OnEnable()
        {
            playerLayer = gameObject.layer == GameLayers.Player;
            if (!All.Contains(this)) All.Add(this);
            if (!playerLayer && !MapSources.Contains(this)) MapSources.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
            if (!playerLayer) MapSources.Remove(this);
            LastForce = FieldForce = Vector2.zero;
        }

        public void SetPole(MagnetPole value)
        {
            if (pole == value) return;
            pole = value;
            PoleChanged?.Invoke(pole);
        }

        /// <summary>반대 극 (중립은 중립 그대로)</summary>
        public static MagnetPole Opposite(MagnetPole p) =>
            p == MagnetPole.N ? MagnetPole.S : p == MagnetPole.S ? MagnetPole.N : MagnetPole.Neutral;

        public bool IsNeutral => pole == MagnetPole.Neutral;

        // =====================================================================
        // 힘 적용
        // =====================================================================

        private void FixedUpdate()
        {
            if (!ShouldSimulate()) { LastForce = Vector2.zero; FieldForce = Vector2.zero; return; }
            Vector2 total = Vector2.zero;
            foreach (var source in playerLayer ? MapSources : All)
            {
                if (source == this || SharesGroup(source) || Cooling(source)) continue;
                if (TryGetForceFrom(source, out Vector2 f, out _)) total += f;
            }
            if (maxForce > 0f && total.sqrMagnitude > maxForce * maxForce) total = total.normalized * maxForce;
            FieldForce = total;
            if (total != Vector2.zero && stabilization > 0f)
            {
                // 힘 방향 성분의 속도에만 감쇠 (힘과 수직인 이동은 그대로)
                Vector2 dir = total.normalized;
                float along = Vector2.Dot(body.linearVelocity, dir);
                Vector2 damping = dir * (along * stabilization * body.mass);
                total -= Vector2.Scale(damping, StabilizationScale);
            }
            LastForce = total;
            if (total != Vector2.zero) body.AddForce(total, ForceMode2D.Force);
        }

        /// <summary>이 PC 가 이 자성체에 힘을 적용해야 하는지 (고정·비활성·권한 없음이면 false)</summary>
        public bool ShouldSimulate()
        {
            if (isFixed || receptiveness <= 0f || body == null || mainCollider == null) return false;
            if (!body.simulated || body.bodyType != RigidbodyType2D.Dynamic) return false;
            if (netObj != null && netObj.IsSpawned) return netObj.IsPlayerObject ? netObj.NetworkManager.IsServer : netObj.IsOwner;
            // 네트워크 오브젝트인데 아직 스폰 전이면 대기, 네트워크가 없으면(에디터 테스트) 직접 계산
            return netObj == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
        }

        /// <summary>
        /// source 가 나에게 주는 힘. 범위 밖·완전 차폐·자성 없음이면 false.
        /// 일부만 가려지면 가려지지 않은 비율만큼 약해진다 (부분 차폐).
        /// occluded: 범위 안이지만 완전히 차폐되어 힘을 못 받은 경우 true (기즈모 표시용)
        /// </summary>
        public bool TryGetForceFrom(MagnetBody source, out Vector2 force, out bool occluded)
        {
            force = Vector2.zero;
            occluded = false;
            if (source == null || !source.isActiveAndEnabled || source.power <= 0f || source.mainCollider == null || mainCollider == null) return false;
            if (!source.mainCollider.enabled || !mainCollider.enabled) return false;
            if (source.IsNeutral || IsNeutral) return false; // 중립은 주지도 받지도 않음
            if (!BoundsWithinRange(mainCollider.bounds, source.mainCollider.bounds, source.range)) return false;

            ColliderDistance2D d = Physics2D.Distance(mainCollider, source.mainCollider);
            if (!d.isValid) return false;
            float dist = Mathf.Max(0f, d.distance);
            if (dist > source.range) return false;

            float visible = source.VisibleFraction(this, d);
            if (visible <= 0f) { occluded = true; return false; }

            // 맞닿거나 겹치면 가장 가까운 점 방향이 뒤집힐 수 있어(밀어내기가 당기기로 바뀜) 중심 방향을 쓴다
            Vector2 toSource = d.distance > 0.02f
                ? d.pointB - d.pointA
                : (Vector2)(source.mainCollider.bounds.center - mainCollider.bounds.center);
            if (toSource.sqrMagnitude < 1e-6f) return false;
            toSource.Normalize();

            float magnitude = source.power * source.Evaluate(dist) * receptiveness * visible;
            if (magnitude <= 0f) return false;
            force = (pole == source.pole ? -toSource : toSource) * magnitude;
            return true;
        }

        /// <summary>
        /// 사전 거리 검사: 두 AABB 사이 틈이 range 보다 멀면 false.
        /// AABB 는 콜라이더를 감싸므로 AABB 틈 ≤ 실제 표면 거리. 따라서 여기서 걸러지는 상대는 반드시 범위 밖이고,
        /// 범위 안의 상대를 잘못 거르는 일은 없다. Physics2D.Distance 보다 훨씬 싸다.
        /// </summary>
        private static bool BoundsWithinRange(Bounds a, Bounds b, float range)
        {
            float gapX = Mathf.Max(0f, Mathf.Abs(a.center.x - b.center.x) - (a.extents.x + b.extents.x));
            float gapY = Mathf.Max(0f, Mathf.Abs(a.center.y - b.center.y) - (a.extents.y + b.extents.y));
            return gapX * gapX + gapY * gapY <= range * range;
        }

        /// <summary>거리 → 세기 비율 (0~1)</summary>
        public float Evaluate(float distance)
        {
            float t = Mathf.Clamp01(distance / range);
            switch (falloff)
            {
                case MagnetFalloff.Curve:
                    return Mathf.Max(0f, falloffCurve != null ? falloffCurve.Evaluate(t) : 1f - t);
                case MagnetFalloff.InversePower:
                    return Mathf.Pow(minDistance / Mathf.Max(distance, minDistance), falloffExponent);
                default:
                    return 1f - t;
            }
        }

        private const int OcclusionSamples = 3;        // 한쪽 물체에서 뽑는 점 수 (판정선 = 3 × 3 = 9개)
        private const float OcclusionSampleInset = 0.7f; // 점을 물체 폭의 70% 안쪽에 둠 (모서리를 스치는 판정 방지)
        private const float OcclusionRayRadius = 0.04f;  // 판정선 두께 (이보다 좁은 틈으로는 자성이 새지 않음)
        private static readonly Vector2[] sourceSamples = new Vector2[OcclusionSamples];
        private static readonly Vector2[] receiverSamples = new Vector2[OcclusionSamples];

        /// <summary>
        /// 내(source) 자성이 receiver 에게 가려지지 않고 닿는 비율 (0 = 완전 차폐, 1 = 전혀 안 가려짐).
        /// 두 물체 안쪽에서 서로를 잇는 방향의 수직으로 3점씩 뽑아 9개 선으로 검사한다.
        /// 가장 가까운 점끼리 잇는 선 하나만 쓰면 모서리를 스치며 상자 옆 틈으로 새어 나가는 문제가 있었다.
        /// </summary>
        private float VisibleFraction(MagnetBody receiver, ColliderDistance2D d)
        {
            if (occluderMask.value == 0) return 1f;
            // 맞닿아 있으면 사이에 물체가 있을 수 없음 (붙어 있는 면이 옆 타일 경계를 스쳐 차폐로 오판되는 것 방지)
            if ((d.pointB - d.pointA).sqrMagnitude < 0.05f * 0.05f) return 1f;

            Bounds sb = mainCollider.bounds;
            Bounds rb = receiver.mainCollider.bounds;
            Vector2 axis = (Vector2)(rb.center - sb.center);
            if (axis.sqrMagnitude < 1e-6f) return 1f;
            Vector2 perp = new Vector2(-axis.y, axis.x).normalized;
            FillSamples(sb, perp, sourceSamples);
            FillSamples(rb, perp, receiverSamples);

            var filter = new ContactFilter2D { useLayerMask = true, layerMask = occluderMask, useTriggers = false };
            int open = 0;
            for (int i = 0; i < OcclusionSamples; i++)
                for (int j = 0; j < OcclusionSamples; j++)
                    if (!IsLineBlocked(receiver, sourceSamples[i], receiverSamples[j], filter)) open++;
            return open / (float)(OcclusionSamples * OcclusionSamples);
        }

        /// <summary>물체 중심과, 중심에서 perp 방향 ± (그 방향 반폭 × inset) 위치의 3점</summary>
        private static void FillSamples(Bounds b, Vector2 perp, Vector2[] samples)
        {
            float halfWidth = Mathf.Abs(perp.x) * b.extents.x + Mathf.Abs(perp.y) * b.extents.y;
            Vector2 offset = perp * (halfWidth * OcclusionSampleInset);
            Vector2 c = b.center;
            samples[0] = c;
            samples[1] = c + offset;
            samples[2] = c - offset;
        }

        /// <summary>두께 있는 선(작은 원 이동)으로 검사: 상자와 바닥 사이 같은 아주 좁은 틈은 막힌 것으로 본다</summary>
        private bool IsLineBlocked(MagnetBody receiver, Vector2 from, Vector2 to, ContactFilter2D filter)
        {
            Vector2 dir = to - from;
            float len = dir.magnitude;
            if (len < 1e-4f) return false;
            int count = Physics2D.CircleCast(from, OcclusionRayRadius, dir / len, filter, hitBuffer, len);
            for (int i = 0; i < count; i++)
            {
                Collider2D c = hitBuffer[i].collider;
                if (c == null) continue;
                if (BelongsTo(c, this) || BelongsTo(c, receiver)) continue;
                return true;
            }
            return false;
        }

        private static bool BelongsTo(Collider2D c, MagnetBody m) =>
            c.transform == m.transform || c.transform.IsChildOf(m.transform) || (m.body != null && c.attachedRigidbody == m.body);

        // =====================================================================
        // 맵 저장/불러오기
        // =====================================================================

        public void WriteProperties(MapObjectData data)
        {
            data.SetFloat("mag.pole", (float)pole);
            data.SetFloat("mag.power", power);
            data.SetFloat("mag.recept", receptiveness);
            data.SetFloat("mag.range", range);
            data.SetFloat("mag.maxForce", maxForce);
            data.SetFloat("mag.stabilize", stabilization);
            data.SetFloat("mag.falloff", (float)falloff);
            data.SetCurve("mag.curve", falloffCurve);
            data.SetFloat("mag.exp", falloffExponent);
            data.SetFloat("mag.minDist", minDistance);
            data.SetFloat("mag.fixed", isFixed ? 1f : 0f);
            data.SetFloat("mag.occluders", occluderMask.value);
            data.SetFloat("mag.showRange", showRangeInGame ? 1f : 0f);
        }

        public void ReadProperties(MapObjectData data)
        {
            pole = (MagnetPole)Mathf.RoundToInt(data.GetFloat("mag.pole", (float)pole));
            power = data.GetFloat("mag.power", power);
            receptiveness = data.GetFloat("mag.recept", receptiveness);
            range = Mathf.Max(0.1f, data.GetFloat("mag.range", range));
            maxForce = data.GetFloat("mag.maxForce", maxForce);
            stabilization = data.GetFloat("mag.stabilize", stabilization);
            falloff = (MagnetFalloff)Mathf.RoundToInt(data.GetFloat("mag.falloff", (float)falloff));
            falloffCurve = data.GetCurve("mag.curve", falloffCurve);
            falloffExponent = data.GetFloat("mag.exp", falloffExponent);
            minDistance = Mathf.Max(0.01f, data.GetFloat("mag.minDist", minDistance));
            isFixed = data.GetFloat("mag.fixed", isFixed ? 1f : 0f) > 0.5f;
            occluderMask = Mathf.RoundToInt(data.GetFloat("mag.occluders", occluderMask.value));
            showRangeInGame = data.GetFloat("mag.showRange", showRangeInGame ? 1f : 0f) > 0.5f;
            PoleChanged?.Invoke(pole);
            SettingsChanged?.Invoke();
        }

        // =====================================================================
        // 에디터 기즈모: 범위(극 색) + 플레이 중 다른 자성체와의 작용선 (초록 당김 / 빨강 밀어냄 / 회색 차폐)
        // =====================================================================
#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (mainCollider == null) ResolveReferences();
            Color poleColor = MagnetVisual.PoleColor(pole);
            Bounds b = mainCollider != null ? mainCollider.bounds : new Bounds(transform.position, Vector3.one);
            UnityEditor.Handles.color = new Color(poleColor.r, poleColor.g, poleColor.b, 0.6f);
            DrawRoundedRange(b, range);

            if (!Application.isPlaying || IsNeutral) return;
            foreach (var other in All)
            {
                if (other == this || mainCollider == null || other.mainCollider == null) continue;
                bool inRange = other.TryGetForceFrom(this, out Vector2 f, out bool occ);
                if (!inRange && !occ) continue;
                Vector3 a = mainCollider.bounds.center, c = other.mainCollider.bounds.center;
                Gizmos.color = occ ? Color.gray : (other.pole == pole ? new Color(1f, 0.3f, 0.3f) : new Color(0.3f, 1f, 0.4f));
                Gizmos.DrawLine(a, c);
            }
        }

        /// <summary>콜라이더 경계에서 range 만큼 떨어진 둥근 사각형</summary>
        private static void DrawRoundedRange(Bounds b, float r)
        {
            Vector3 min = b.min, max = b.max;
            UnityEditor.Handles.DrawLine(new Vector3(min.x, max.y + r), new Vector3(max.x, max.y + r));
            UnityEditor.Handles.DrawLine(new Vector3(min.x, min.y - r), new Vector3(max.x, min.y - r));
            UnityEditor.Handles.DrawLine(new Vector3(min.x - r, min.y), new Vector3(min.x - r, max.y));
            UnityEditor.Handles.DrawLine(new Vector3(max.x + r, min.y), new Vector3(max.x + r, max.y));
            UnityEditor.Handles.DrawWireArc(new Vector3(max.x, max.y), Vector3.forward, Vector3.up, -90f, r);
            UnityEditor.Handles.DrawWireArc(new Vector3(min.x, max.y), Vector3.forward, Vector3.left, -90f, r);
            UnityEditor.Handles.DrawWireArc(new Vector3(min.x, min.y), Vector3.forward, Vector3.down, -90f, r);
            UnityEditor.Handles.DrawWireArc(new Vector3(max.x, min.y), Vector3.forward, Vector3.right, -90f, r);
        }
#endif
    }
}
