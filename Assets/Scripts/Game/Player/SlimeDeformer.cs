using System.Collections.Generic;
using MagneticMultiGame.Game.Magnet;
using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 슬라임 몸 변형 값 계산 → SlimeDeform 쉐이더에 전달 (보이는 모습만 바뀌고 콜라이더는 그대로).
    ///
    /// - 찌그러짐: 다른 플레이어와 맞닿으면 그 방향으로 납작해진다.
    ///   세기 = 기본값 + 다가오는 속도 × 배율 + 당기는 자력 × 배율
    /// - 늘어남: 맞닿지 않은 맵 자성체에게 당겨지면 그 방향으로 늘어난다. 세기 = 당기는 힘 / 최대 늘어남 힘
    /// - 상대마다 값을 용수철로 부드럽게 바꾸고, 각도·세기를 양자화해 픽셀이 떨리지 않게 한다.
    /// - 세기가 큰 순서로 최대 접촉 수만큼 MaterialPropertyBlock 으로 넘긴다.
    ///
    /// 연결된 면은 호스트의 부모 ID와 양쪽 접촉면을 사용하고 나머지 면은 각 PC에서 위치로 계산한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class SlimeDeformer : MonoBehaviour
    {
        /// <summary>쉐이더 MAX_CONTACTS 와 같아야 함</summary>
        public const int MaxContactsLimit = 8;

        [Header("참조 (비우면 자동)")]
        [Tooltip("SlimeDeform 머티리얼을 쓰는 몸 스프라이트")]
        [SerializeField] private SpriteRenderer body;
        [Tooltip("기존 극 테두리는 숨기고 몸 안에 코어를 그린다")]
        [SerializeField] private SpriteRenderer poleOutline;
        [SerializeField] private MagnetBody magnet;

        [Header("접촉")]
        [Tooltip("쉐이더에 넘기는 최대 접촉면 수 (세기가 큰 순서). 줄이면 GPU 계산도 줄어듦")]
        [Range(1, MaxContactsLimit)] [SerializeField] private int maxContacts = 4;
        [Tooltip("이 거리(표면 기준, 유닛) 이내면 맞닿은 것으로 봄")]
        [Min(0f)] [SerializeField] private float contactDistance = 0.05f;

        [Header("찌그러짐 (다른 플레이어에게 눌림)")]
        [Tooltip("맞닿아 있기만 해도 눌리는 정도 (0~1)")]
        [Range(0f, 1f)] [SerializeField] private float squashBase = 0.35f;
        [Tooltip("서로 다가오는 속도 1 유닛/초당 더해지는 눌림")]
        [Min(0f)] [SerializeField] private float squashPerSpeed = 0.08f;
        [Tooltip("상대가 당기는 자력 1당 더해지는 눌림")]
        [Min(0f)] [SerializeField] private float squashPerForce = 0.02f;

        [Header("늘어남 (자성체에게 당겨짐)")]
        [Tooltip("가장 많이 늘어났을 때의 세기 (0~1)")]
        [Range(0f, 1f)] [SerializeField] private float maxStretch = 0.8f;
        [Tooltip("이 크기의 당기는 힘에서 최대로 늘어남")]
        [Min(0.01f)] [SerializeField] private float stretchFullForce = 20f;

        [Header("움직임 (용수철)")]
        [Min(0f)] [SerializeField] private float spring = 300f;
        [Min(0f)] [SerializeField] private float damping = 24f;

        [Header("픽셀 고정 (양자화)")]
        [Tooltip("접촉 방향을 몇 단계로 나눌지")]
        [Min(4)] [SerializeField] private int angleSteps = 96;
        [Tooltip("세기를 몇 단계로 나눌지 (1 / 이 값 단위)")]
        [Min(2)] [SerializeField] private int loadSteps = 16;

        private const float SquashPressureScale = 0.96f; // 눌림 → 쉐이더 pressure
        private const float SquashLoadScale = 0.61f;     // 눌림 → 쉐이더 load

        private static readonly int ContactsId = Shader.PropertyToID("_Contacts");
        private static readonly int ContactCountId = Shader.PropertyToID("_ContactCount");
        private PlayerController player;
        private SlimePixels pixels;
        private readonly SlimeGroundSolver terrain = new SlimeGroundSolver();
        private Vector2 velocity;
        private static readonly int PlatformId = Shader.PropertyToID("_Platform");
        private SlimeDeformer passenger;
        private int footSupports;
        private Vector4 lastPlatform;

        private sealed class Face
        {
            public float angle;   // 라디안, 월드 기준
            public float load;    // + 찌그러짐 / - 늘어남
            public float rate;
            public float target;
            public bool seen;     // 이번 스텝에 접촉·당김이 있었음
            public Vector2 lastOther;
            public int lastStep = -2;
        }

        private readonly Dictionary<int, Face> faces = new Dictionary<int, Face>();
        private readonly List<int> removeBuffer = new List<int>();
        private readonly List<Face> sortBuffer = new List<Face>();
        private readonly Vector4[] contacts = new Vector4[MaxContactsLimit];
        private MaterialPropertyBlock mpb;
        private Vector2 myLast;
        private bool hasMyLast;
        private int step;
        private int lastContactCount;

        private static readonly System.Comparison<Face> ByStrength = (a, b) => Mathf.Abs(b.load).CompareTo(Mathf.Abs(a.load));

        private void Awake()
        {
            if (magnet == null) magnet = GetComponent<MagnetBody>();
            if (body == null)
            {
                Transform t = transform.Find("Body");
                if (t != null) body = t.GetComponent<SpriteRenderer>();
            }
            if (poleOutline == null)
            {
                Transform t = transform.Find("PoleOutline");
                if (t != null) poleOutline = t.GetComponent<SpriteRenderer>();
            }
            if (poleOutline != null) poleOutline.enabled = false;
            // 예전 타원 스프라이트에 남은 90도 회전을 제거해 월드 접촉면과 도트 축을 맞춘다.
            if (body) body.transform.localRotation = Quaternion.identity;
            player = GetComponent<PlayerController>();
            pixels = new SlimePixels(player);
            mpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            pixels.Invalidate();
            terrain.Reset();
            lastPlatform = Vector4.positiveInfinity;
            footSupports = 0;
            passenger = null;
            velocity = Vector2.zero;
            lastContactCount = -1;
            if (body) body.GetPropertyBlock(mpb);
        }

        private void OnDisable()
        {
            faces.Clear();
            hasMyLast = false;
            if (body != null && mpb != null)
            {
                body.GetPropertyBlock(mpb);
                mpb.SetFloat(ContactCountId, 0f);
                body.SetPropertyBlock(mpb);
            }
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            footSupports = 0;
            passenger = null;
            foreach (var f in faces.Values) { f.seen = false; f.target = 0f; }

            Collider2D col = magnet != null && magnet.isActiveAndEnabled ? magnet.MainCollider : null;
            if (col != null && col.enabled)
            {
                bool checkPlayers = PlayerController.All.Count > 1 && (player.Group == null || !player.Group.CoversAll);
                Bounds bounds = player.ContactBounds;
                Vector2 myPos = bounds.center;
                Vector2 myVel = hasMyLast ? (myPos - myLast) / dt : Vector2.zero;
                // 서버는 같은 틱의 조작 속도를 사용한다. 원격의 키네마틱 몸은 보간된 변위로 추정한다.
                velocity = player.IsServer ? player.Body.linearVelocity :
                    Vector2.Lerp(velocity, myVel.sqrMagnitude > 900f ? Vector2.zero : myVel, 0.64f);
                pixels.Step(velocity, dt);
                terrain.Step(player, myPos, myVel, dt);
                myLast = myPos;
                hasMyLast = true;

                // 모든 플레이어가 한 트리이면 서로 독립적인 접촉면이 없다.
                if (checkPlayers) CollectSquash(col, bounds, myVel, dt);
                if (MagnetBody.MapSources.Count > 0) CollectStretch(col);
            }
            else hasMyLast = false;

            if (faces.Count > 0) StepSprings(dt);
            step++;
        }

        /// <summary>찌그러짐: 맞닿은 다른 플레이어</summary>
        private void CollectSquash(Collider2D col, Bounds bounds, Vector2 myVel, float dt)
        {
            foreach (var pc in PlayerController.All)
            {
                if (ReferenceEquals(pc, player) || ReferenceEquals(pc, null)) continue;
                Bounds otherBounds = pc.ContactBounds;
                if (!BoundsNear(bounds, otherBounds, contactDistance) || !pc || magnet.SharesGroup(pc.Magnet)) continue;
                var other = pc.Magnet;
                Collider2D oc = other != null ? other.MainCollider : pc.GetComponent<Collider2D>();
                if (oc == null || !oc.enabled) continue;

                // 중립 탑승은 두 지지면에 걸칠 수 있다. 대각선 접촉 스프링이 눈과 발을 밀지 않게 한다.
                Vector2 offset = (otherBounds.center - bounds.center) * PlayerMotor.Pixels;
                if (Mathf.Abs(offset.x) <= 18 && Mathf.Abs(offset.y) >= 30 &&
                    (magnet.IsNeutral || other.IsNeutral) && player.Rise.Value == 0 && pc.Rise.Value == 0)
                {
                    if (offset.y < 0) footSupports++;
                    else passenger = pc.GetComponent<SlimeDeformer>();
                    continue;
                }
                ColliderDistance2D d = Physics2D.Distance(col, oc);
                if (!d.isValid || d.distance > contactDistance) continue;
                // 겹치면 가장 가까운 점 방향이 뒤집힐 수 있어 중심 방향을 쓴다 (MagnetBody 와 같은 규칙)
                Vector2 dir = d.distance > 0.02f ? d.pointB - d.pointA : (Vector2)(otherBounds.center - bounds.center);
                if (dir.sqrMagnitude < 1e-6f) continue;
                dir.Normalize();

                Face f = GetFace(oc.GetInstanceID());
                Vector2 otherPos = otherBounds.center;
                Vector2 otherVel = f.lastStep == step - 1 ? (otherPos - f.lastOther) / dt : Vector2.zero;
                f.lastOther = otherPos;
                f.lastStep = step;
                float closing = Mathf.Max(0f, Vector2.Dot(myVel - otherVel, dir));

                float pull = 0f;
                if (magnet != null && other != null && magnet.TryGetForceFrom(other, out Vector2 force, out _))
                    pull = Mathf.Max(0f, Vector2.Dot(force, dir));

                f.target = Mathf.Clamp01(squashBase + closing * squashPerSpeed + pull * squashPerForce);
                f.angle = Mathf.Atan2(dir.y, dir.x);
                f.seen = true;
            }
        }

        /// <summary>늘어남: 맞닿지 않은 맵 자성체</summary>
        private void CollectStretch(Collider2D col)
        {
            if (magnet == null || magnet.IsNeutral) return;
            foreach (var src in MagnetBody.MapSources)
            {
                if (src == magnet || src.MainCollider == null || magnet.Cooling(src)) continue;
                if (!magnet.TryGetForceFrom(src, out Vector2 force, out _)) continue;

                Collider2D sc = src.MainCollider;
                Vector2 toSource = sc.bounds.center - col.bounds.center;
                if (Vector2.Dot(force, toSource) <= 0f) continue; // 밀어내는 힘

                int id = sc.GetInstanceID();
                if (faces.TryGetValue(id, out Face existing) && existing.seen) continue; // 맞닿아 찌그러짐으로 처리됨
                ColliderDistance2D d = Physics2D.Distance(col, sc);
                if (d.isValid && d.distance <= contactDistance) continue;   // 맞닿은 자성체는 늘어나지 않음

                Face f = GetFace(id);
                f.target = -maxStretch * Mathf.Clamp01(force.magnitude / stretchFullForce);
                f.angle = Mathf.Atan2(force.y, force.x);
                f.seen = true;
            }
        }

        private void StepSprings(float dt)
        {
            removeBuffer.Clear();
            foreach (var kv in faces)
            {
                Face f = kv.Value;
                f.rate += (spring * (f.target - f.load) - damping * f.rate) * dt;
                f.load = Mathf.Clamp(f.load + f.rate * dt, -1f, 1f);
                if (!f.seen && Mathf.Abs(f.load) < 0.006f && Mathf.Abs(f.rate) < 0.14f) removeBuffer.Add(kv.Key);
            }
            foreach (int id in removeBuffer) faces.Remove(id);
        }

        private void LateUpdate()
        {
            if (body == null || mpb == null) return;

            if (faces.Count == 0 && lastContactCount == 0)
            {
                ApplyPixels(false);
                return;
            }
            sortBuffer.Clear();
            foreach (var f in faces.Values)
                if (Mathf.Abs(Quantize(f.load, loadSteps)) > 0f) sortBuffer.Add(f);
            if (sortBuffer.Count > 1) sortBuffer.Sort(ByStrength);

            int count = Mathf.Min(sortBuffer.Count, Mathf.Clamp(maxContacts, 1, MaxContactsLimit));
            float angleStep = Mathf.PI * 2f / angleSteps;
            bool changed = count != lastContactCount;
            for (int i = 0; i < count; i++)
            {
                Face f = sortBuffer[i];
                float a = Mathf.Round(f.angle / angleStep) * angleStep;
                float q = Quantize(f.load, loadSteps);
                var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var contact = q > 0f
                    ? new Vector4(n.x, n.y, q * SquashPressureScale, q * SquashLoadScale)
                    : new Vector4(n.x, n.y, 0f, q);
                changed |= !contacts[i].Equals(contact);
                contacts[i] = contact;
            }

            if (changed)
            {
                // 셰이더는 _ContactCount까지만 읽는다. 비어 있는 슬롯은 지울 필요가 없다.
                if (count > 0) mpb.SetVectorArray(ContactsId, contacts);
                mpb.SetFloat(ContactCountId, count);
                lastContactCount = count;
            }
            ApplyPixels(changed);
        }

        private void ApplyPixels(bool changed)
        {
            // 모든 몸의 FixedUpdate가 끝난 다음 받칠 하중을 나눈다. 자석으로 붙은 면은 물리 마스크를 유지한다.
            Vector4 platform = new Vector4(footSupports == 0 ? 0 : footSupports == 1 ? 2 : 1,
                ReferenceEquals(passenger, null) ? 0 : passenger.footSupports > 1 ? 1 : 2, 0, 0);
            if (lastPlatform != platform)
            {
                lastPlatform = platform;
                mpb.SetVector(PlatformId, platform);
                changed = true;
            }
            changed |= terrain.Apply(mpb);
            if (magnet) changed |= pixels.Draw(mpb, body.color, magnet.Pole);
            if (changed) body.SetPropertyBlock(mpb);
        }

        private Face GetFace(int id)
        {
            if (!faces.TryGetValue(id, out Face f))
            {
                f = new Face();
                faces.Add(id, f);
            }
            return f;
        }

        private static float Quantize(float value, int steps) => Mathf.Round(value * steps) / steps;

        /// <summary>두 AABB 사이 틈이 distance 이하인지 (Physics2D.Distance 전 사전 검사)</summary>
        private static bool BoundsNear(Bounds a, Bounds b, float distance)
        {
            float gapX = Mathf.Max(0f, Mathf.Abs(a.center.x - b.center.x) - (a.extents.x + b.extents.x));
            if (gapX > distance) return false;
            float gapY = Mathf.Max(0f, Mathf.Abs(a.center.y - b.center.y) - (a.extents.y + b.extents.y));
            return gapX * gapX + gapY * gapY <= distance * distance;
        }
    }
}
