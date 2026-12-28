using MagneticMultiGame.Game.Magnet;
using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>슬라임 궤도 world.js의 속도·점프 식. 픽셀 단위 계산을 끝낸 후 Rigidbody2D에 전달한다.</summary>
    public sealed class PlayerMotor
    {
        internal const int TicksPerSecond = 90;
        internal const float Tick = 1f / TicksPerSecond;
        internal const float LandingThreshold = 1.5f; // 늘어난 발끝 한 칸과 반올림 경계
        internal const float Pixels = 32f / 0.9f;
        private const float GroundProbeDepth = 0.035f;
        private const float RideSkin = 0.01f;
        private readonly Rigidbody2D rb;
        private readonly Collider2D col;
        private readonly MagnetBody magnet;
        private static readonly Collider2D[] overlapBuffer = new Collider2D[16];
        private static readonly RaycastHit2D[] castBuffer = new RaycastHit2D[8];
        private Transform groundTransform;
        internal Collider2D GroundSurface { get; private set; }
        private float takeoffGap;
        private Collider2D slopeSource;
        private float slopeX, slope;
        private bool uniformSlope, fixedGround;
        internal bool OnSlope => Grounded && slope != 0;
        private float supportSpeed = float.NegativeInfinity;
        private Vector2 groundLastPos;
        private RigidbodyConstraints2D savedConstraints;
        private bool frozen;
        private bool jumpPressed;
        internal bool JumpQueued => jumpPressed;
        public bool Grounded { get; private set; }
        internal bool LandingOnTerrain { get; private set; }
        internal float FloorGap { get; private set; } = float.PositiveInfinity;
        public float MoveInput { get; internal set; }
        internal JumpPhase Phase;
        internal int RecoilTicks;
        private float recoil, recoilSpeed, recoilAngle;
        internal uint RecoilPose => Mathf.Abs(recoil) > .015f
            ? SlimeShape.Pose(recoilAngle, 0, 0, Mathf.Clamp(recoil, -.28f, .56f)) : 0;

        internal void Rebound(float direction)
        {
            recoilAngle = direction > 0 ? Mathf.PI : 0;
            recoil = -.26f;
            recoilSpeed = 18;
        }

        internal void Repel(Vector2 direction)
        {
            recoilAngle = Mathf.Atan2(-direction.y, direction.x);
            recoilSpeed = 12;
        }

        public PlayerMotor(Rigidbody2D rb, Collider2D col, MagnetBody magnet)
        {
            this.rb = rb;
            this.col = col;
            this.magnet = magnet;
        }

        public void BufferJump() => jumpPressed = true;

        internal bool RodePlatform { get; private set; }

        internal void BeginStep()
        {
            RodePlatform = false;
            ProbeGround();
            recoilSpeed += (-205 * recoil - 9 * recoilSpeed) * Tick;
            recoil += recoilSpeed * Tick;
            if (Mathf.Abs(recoil) + Mathf.Abs(recoilSpeed) < .001f) recoilSpeed = recoil = 0;
            if (RecoilTicks > 0) RecoilTicks--;
        }

        internal void Commit(Vector2 velocity, JumpPhase phase, float input)
        {
            Phase = phase;
            jumpPressed = false;
            MoveInput = input;
            if (phase.Launch)
            {
                Grounded = false;
                GroundSurface = null;
                // 한 틱만 속도에 포함하면 발을 바닥 안으로 옮기지 않고도 같은 위치에서 이륙한다.
                velocity.y += phase.Lift / Tick;
            }
            if (Grounded)
            {
                // 평소 중력이 경사 아래쪽으로 변환되지 않도록 지면 접선을 따라 걷는다.
                // 이륙·추락과 외부 힘은 그대로 유지한다.
                if (slope != 0 && Mathf.Abs(velocity.y) < 80 && magnet.MotionGroup == null)
                    velocity.y = velocity.x * slope;
                velocity.y = Mathf.Max(velocity.y, supportSpeed);
            }
            rb.linearVelocity = velocity / Pixels;
        }

        // 같은 연결은 각자 가속하지 않고 운전 중인 사람들의 평균 방향에 한 번만 반응한다.
        internal static Vector2 Drive(Vector2 v, float steer, bool group, bool ground, bool down,
            bool launch, bool recoil, Vector2 field)
        {
            float response = steer == 0f ? (ground || recoil ? 12f : 1.1f) : group ? 8f : ground ? 19f : 9f;
            v.x += (steer * 91f - v.x) * (1f - Mathf.Exp(-response * Tick));
            if (launch) v.y = 197f;
            v.x = Mathf.Clamp(v.x + Mathf.Clamp(field.x, -1500, 1500) * Tick, -158, 158);
            v.y = Mathf.Clamp(v.y + VerticalStep(field.y, down), -205, 215);
            return v;
        }

        private static float VerticalStep(float field, bool down) =>
            (Mathf.Clamp(field, -1500, 1500) - (down ? 475f : 335f)) * Tick;

        internal struct JumpPhase
        {
            private int grace, queued, prep, air, landing;
            private bool ascending;
            private static readonly sbyte[] Windup = { 0, -2, -4, -4, -4, -2, 2 };
            internal int Priority => Takeoff * 100 + prep * 10 + queued;
            internal bool PreparingLift => prep == 6;
            internal bool InJumpPose => prep > 0 || landing > 0;
            internal bool Touchdown;
            internal bool Supported;
            internal float Residue;
            internal float Lift;
            internal bool Launch;
            internal int Takeoff;
            internal sbyte Rise;

            // 월드가 바닥에 닿을 때 정수 도트만 되돌리는 웹의 계산을 따른다.
            // 물리 엔진이 접촉 간격을 조정하는 동안에도 다음 이륙의 소수 부분을 보관한다.
            internal void TrackHeight(bool grounded, bool down, float field, float speed)
            {
                Lift = Residue;
                Residue += (grounded && !Launch ? VerticalStep(field, down) : speed) * Tick;
                Residue += SlimeShape.Round(-Residue);
            }

            internal void Step(bool ground, float vy, bool pressed)
            {
                Launch = false;
                Supported = ground;
                if (ground)
                {
                    if (air > 0 && !ascending && landing == 0) landing = 1;
                    air = 0;
                    ascending = false;
                }
                else if (vy > 25f) ascending = true;
                else if (vy < -45f) ascending = false;
                Takeoff = ground ? 0 : Mathf.Max(0, Takeoff - 1);
                grace = ground ? 6 : Mathf.Max(0, grace - 1);
                queued = pressed && prep == 0 ? 8 : Mathf.Max(0, queued - 1);
                if (grace > 0 && queued > 0 && prep == 0)
                {
                    prep = 1;
                    landing = queued = 0;
                }
                Rise = 0;
                if (prep > 0)
                {
                    Rise = Windup[prep++];
                    if (prep > 6)
                    {
                        Launch = true;
                        prep = air = grace = 0;
                        Takeoff = 16;
                    }
                }
                else if (!ground)
                {
                    air++;
                    landing = 0;
                    Rise = (sbyte)(vy > 145 ? (air < 3 ? 4 : 6) : vy > 100 ? 4 : vy > 50 ? 2 :
                        vy > 20 ? 0 : vy > -25 ? (ascending ? -2 : 0) : vy > -70 ? 0 : vy > -140 ? 2 : 4);
                }
                else if (landing > 0)
                {
                    int t = landing++;
                    Rise = (sbyte)(t <= 2 ? -2 : t <= 7 ? -6 : t <= 10 ? -4 : t <= 13 ? -2 : t <= 16 ? 0 : t <= 22 ? 2 : 0);
                    if (t > 22) landing = 0;
                }
            }
        }

        public void ResetMotion()
        {
            rb.linearVelocity = Vector2.zero;
            rb.gravityScale = 0f;
            jumpPressed = Grounded = false;
            supportSpeed = float.NegativeInfinity;
            groundTransform = null;
            GroundSurface = null;
            LandingOnTerrain = false;
            FloorGap = float.PositiveInfinity;
            takeoffGap = slope = 0;
            slopeSource = null;
            Phase = default;
            RecoilTicks = 0;
            recoilSpeed = recoil = 0;
        }

        /// <summary>쓰러짐: 위치 고정 (자력·중력 무시)</summary>
        public void SetFrozen(bool value)
        {
            if (frozen == value) return;
            frozen = value;
            if (value)
            {
                savedConstraints = rb.constraints;
                rb.linearVelocity = Vector2.zero;
                rb.constraints = RigidbodyConstraints2D.FreezeAll;
            }
            else
            {
                rb.constraints = savedConstraints;
            }
        }

        /// <summary>발밑 확인 + 밟고 있는 물체가 움직인 만큼 함께 이동 (벽에 막히면 막힌 곳까지만)</summary>
        private void ProbeGround()
        {
            float vy = rb.linearVelocity.y;
            GroundSurface = null;
            LandingOnTerrain = false;
            FloorGap = float.PositiveInfinity;
            supportSpeed = float.NegativeInfinity;
            if (vy > .5f && (!OnSlope || Mathf.Abs(vy - rb.linearVelocity.x * slope) > .05f))
            {
                Grounded = false;
                slopeSource = null;
                groundTransform = null;
                return;
            }
            Bounds b = col.bounds;
            // 마지막 도트의 중심이 지면에 닿았을 때만 접지한다. 낙하 중에는 한 틱 앞까지
            // 같은 폭으로 살펴보고 후보가 있을 때만 기존 깊이에서 실제 접지를 확인한다.
            bool falling = vy < 0 && Phase.Rise > 0;
            float depth = falling ? Mathf.Max(GroundProbeDepth, (Phase.Rise - 1) * .5f / Pixels) : GroundProbeDepth;
            // 모든 플레이어가 같은 연결이면 다른 몸을 발판 후보로 수집할 필요가 없다.
            bool noRiders = PlayerController.All.Count == 1 ||
                (magnet?.MotionGroup is SlimeGroup group && group.CoversAll);
            int mask = noRiders ? GameLayers.StandableMask & ~GameLayers.PlayerMask : GameLayers.StandableMask;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = mask, useTriggers = false };
            int n = FloorOverlaps(b, falling ? depth - vy * Tick + .01f : depth, filter);
            if (falling)
            {
                for (int i = 0; i < n; i++)
                {
                    var surface = overlapBuffer[i];
                    if (surface == col || surface.attachedRigidbody == rb) continue;
                    int layer = surface.gameObject.layer;
                    if (layer == GameLayers.Player && magnet &&
                        magnet.SharesGroup(surface.GetComponentInParent<MagnetBody>())) continue;
                    var foot = new Vector2(b.center.x, b.min.y);
                    bool terrain = layer == GameLayers.Ground && takeoffGap > 0;
                    float gap = (foot.y - surface.ClosestPoint(foot).y - (terrain ? takeoffGap : 0)) * Pixels;
                    if (gap >= FloorGap) continue;
                    FloorGap = gap;
                    LandingOnTerrain = terrain;
                }
                n = float.IsPositiveInfinity(FloorGap) || (LandingOnTerrain && FloorGap > LandingThreshold)
                    ? 0 : FloorOverlaps(b, depth, filter);
            }

            Transform ground = null;
            for (int i = 0; i < n; i++)
            {
                Collider2D c = overlapBuffer[i];
                if (ReferenceEquals(c, col)) continue;
                // 직전 틱과 같은 고정 지형인지 실제 발밑 검사로 확인한 뒤 참조를 다시 쓴다.
                if (fixedGround && ReferenceEquals(c, slopeSource) && !Phase.PreparingLift && groundTransform)
                {
                    GroundSurface = c;
                    ground = groundTransform;
                    break;
                }
                var supportBody = c.attachedRigidbody;
                if (supportBody == rb) continue;
                // 같은 연결 안의 머리를 발판으로 세면 공중에서 무한 점프하게 된다.
                if (c.gameObject.layer == GameLayers.Player && magnet)
                {
                    var lower = c.GetComponentInParent<MagnetBody>();
                    if (magnet.SharesGroup(lower)) continue;
                    if (lower && (lower.IsNeutral || magnet.IsNeutral))
                    {
                        // 중립 탑승은 두 몸의 평평한 발판이 겹칠 때만 낙하 속도를 제한한다.
                        // 탐색 범위에 들어온 즉시 멈추면 발이 공중에 남으므로 남은 거리까지 이동한다.
                        Bounds support = c.bounds;
                        Vector2 delta = (b.center - support.center) * Pixels;
                        if (Mathf.Abs(delta.x) <= 18 && delta.y >= 25)
                        {
                            float gap = b.min.y - support.max.y - Physics2D.defaultContactOffset;
                            supportSpeed = -Mathf.Max(0, gap) * Pixels / Tick;
                        }
                    }
                }
                // 같은 높이의 바닥으로 복귀할 때 물리 엔진의 접촉 여유가 매번 쌓이지 않게 한다.
                if (Phase.PreparingLift && c.gameObject.layer == GameLayers.Ground)
                {
                    Vector2 foot = new Vector2(b.center.x, b.min.y);
                    takeoffGap = Mathf.Clamp(foot.y - c.ClosestPoint(foot).y, 0, GroundProbeDepth);
                }
                GroundSurface = c;
                // 정적 상자의 기울기는 어디서나 같다. 복합 지형은 이동한 위치에서 다시 확인한다.
                if (!ReferenceEquals(c, slopeSource) || (!uniformSlope && Mathf.Abs(b.center.x - slopeX) * Pixels > .5f))
                {
                    slopeSource = c;
                    slopeX = b.center.x;
                    slope = 0;
                    bool tiles = c is CompositeCollider2D && c.TryGetComponent<UnityEngine.Tilemaps.Tilemap>(out _);
                    uniformSlope = c is BoxCollider2D || tiles;
                    fixedGround = uniformSlope && c.gameObject.layer == GameLayers.Ground &&
                        (!supportBody || supportBody.bodyType == RigidbodyType2D.Static);
                    if (!tiles && c.gameObject.layer == GameLayers.Ground &&
                        (!supportBody || supportBody.bodyType == RigidbodyType2D.Static))
                    {
                        var hit = Physics2D.Raycast(b.center, Vector2.down, b.extents.y + .4f, GameLayers.GroundMask);
                        if (hit.collider == c && hit.normal.y > .7f && Mathf.Abs(hit.normal.x) > .005f)
                        {
                            // 발 아래 사각형의 높은 쪽 모서리만 닿은 경우에는 타원 자체가 닿을 때까지 낙하한다.
                            if (col.Distance(c).distance > .002f)
                            {
                                GroundSurface = slopeSource = null;
                                continue;
                            }
                            slope = -hit.normal.x / hit.normal.y;
                        }
                    }
                }
                ground = supportBody != null ? supportBody.transform : c.transform;
                break;
            }
            Grounded = ground != null;
            if (Grounded && !Phase.PreparingLift) takeoffGap = 0;
            if (!Grounded) slopeSource = null;

            if (Grounded)
            {
                Vector2 position = ground.position;
                if (ground == groundTransform)
                {
                    Vector2 delta = position - groundLastPos;
                    if (delta.sqrMagnitude > 1e-8f && delta.sqrMagnitude < 1f) Ride(delta, ground);
                }
                groundLastPos = position;
            }
            groundTransform = ground;
        }

        private static int FloorOverlaps(Bounds b, float depth, ContactFilter2D filter)
        {
            var center = new Vector2(b.center.x, b.min.y - depth * .5f);
            return Physics2D.OverlapBox(center, new Vector2(b.size.x * .9f, depth), 0f, filter, overlapBuffer);
        }

        private void Ride(Vector2 delta, Transform ground)
        {
            float distance = delta.magnitude;
            Vector2 dir = delta / distance;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.StandableMask, useTriggers = false };
            int n = rb.Cast(dir, filter, castBuffer, distance + RideSkin);
            float allowed = distance;
            for (int i = 0; i < n; i++)
            {
                RaycastHit2D hit = castBuffer[i];
                Transform hitRoot = hit.rigidbody != null ? hit.rigidbody.transform : hit.collider.transform;
                if (hitRoot == ground) continue;                       // 밟고 있는 물체 자신
                if (Vector2.Dot(hit.normal, dir) > -0.01f) continue;   // 진행을 막지 않는 면
                allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - RideSkin));
            }
            if (allowed > 0f)
            {
                rb.position += dir * allowed;
                RodePlatform = true;
            }
        }
    }
}
