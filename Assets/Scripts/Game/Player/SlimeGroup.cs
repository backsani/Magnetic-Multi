using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>호스트 전용. 각 연결망을 순환 없는 트리로 유지하고 물리 스텝마다 한 번만 조작을 합친다.</summary>
    internal sealed class SlimeGroup
    {
        private static readonly RaycastHit2D[] walls = new RaycastHit2D[8];
        private readonly List<PlayerController> members = new List<PlayerController>(8);

        private const float Pixels = PlayerMotor.Pixels;
        private PlayerController reference;
        private float walkTime, walkDir, settleSpeed;
        internal bool CoversAll => members.Count == PlayerController.All.Count;
        internal bool Resting { get; private set; }
        internal int MotionVersion { get; private set; }
        private int previousCount;
        // 같은 검사 단계에서 위치가 바뀌지 않으므로 각 플레이어의 Rigidbody를 한 번씩만 읽는다.
        private Vector2 fieldPosition;
        private bool floorBelow;
        // 물리와 같은 틱에 표시용 힘을 기록한다. 위치나 다른 플레이어의 조작에는 합산하지 않는다.
        internal bool UnderField;
        internal Vector2 CoreField;
        internal float Squeeze;
        internal float ReleasedAt;
        private readonly Dictionary<PlayerController, bool> nearby = new Dictionary<PlayerController, bool>();

        private static PlayerController Parent(PlayerController p) => p.Link?.Other(p);

        private static PlayerController Root(PlayerController p)
        {
            while (p.Link != null) p = Parent(p);
            return p;
        }

        // 두 무리의 중간을 붙일 때 새 연결점까지의 경로만 뒤집는다.
        private static void Reroot(PlayerController p)
        {
            SlimeBond previous = null;
            while (p != null)
            {
                SlimeBond link = p.Link;
                p.Link = previous;
                previous = link;
                p = link?.Other(p);
            }
        }

        private static void Cut(PlayerController child)
        {
            child.Link.Remove();
            child.Link = null;
        }

        internal static void Forget(PlayerController target)
        {
            if (target.Link != null) Cut(target);
            foreach (var p in PlayerController.All)
            {
                if (!p) continue;
                if (Parent(p) == target) Cut(p);
                p.Magnet.ReleasedUntil.Remove(target.Magnet);
                p.OwnGroup.nearby.Remove(target);
            }
            target.Magnet.ReleasedUntil.Clear();
            target.Magnet.MotionGroup = null;
            target.Group = null;
            target.OwnGroup.members.Clear();
            target.OwnGroup.nearby.Clear();
        }

        private static void TryJoin(PlayerController a, PlayerController b, ref bool checkField)
        {
            Vector2 d = (b.OwnGroup.fieldPosition - a.OwnGroup.fieldPosition) * Pixels;
            float squared = d.sqrMagnitude;
            if (squared > 65 * 65) return;
            checkField = true;
            if (squared > 46 * 46 || !SlimeBond.Opposite(a, b) ||
                a.Magnet.Cooling(b.Magnet) || Root(a) == Root(b)) return;
            d -= d.normalized * 1.5f;
            if (a.Shape.Contact(b.Shape, SlimeShape.Round(d.x), SlimeShape.Round(-d.y)) == 0 ||
                !a.Magnet.TryGetForceFrom(b.Magnet, out _, out _)) return;
            Reroot(b);
            b.Link = new SlimeBond(a, b);
            Vector2 velocity = a.Body.linearVelocity;
            velocity.x *= .25f;
            velocity.y = a.Motor.Phase.Takeoff > 0 || b.Motor.Phase.Takeoff > 0
                ? Mathf.Max(velocity.y, b.Body.linearVelocity.y) : velocity.y * .35f;
            a.Body.linearVelocity = b.Body.linearVelocity = velocity;
        }

        private static void Detach(PlayerController child)
        {
            var parent = Parent(child);
            if (parent && child.Available && parent.Available)
            {
                float kick = child.Magnet.IsNeutral || parent.Magnet.IsNeutral ? 10 : 72;
                Vector2 impulse = (child.Body.position - parent.Body.position).normalized * (kick / Pixels);
                child.Body.linearVelocity = parent.Body.linearVelocity + impulse + Vector2.up * (16 / Pixels);
                parent.Body.linearVelocity -= impulse * .35f;
                child.Magnet.ReleasedUntil[parent.Magnet] = parent.Magnet.ReleasedUntil[child.Magnet] = Time.fixedTime + .68f;
            }
            Cut(child);
        }

        // 플레이어끼리는 픽셀 중심 거리로, 맵 자석은 MagnetBody의 표면 거리로 계산한다.
        private static void Field(PlayerController a, PlayerController b)
        {
            var nearby = a.OwnGroup.nearby;
            Vector2 d = (b.OwnGroup.fieldPosition - a.OwnGroup.fieldPosition) * Pixels;
            // 최대 반경 60px에 이탈 여유 5px를 더한 바깥에서는 극·가림·접촉 검사를 생략한다.
            if (d.sqrMagnitude > 65 * 65 || a.Magnet.SharesGroup(b.Magnet) ||
                !a.Available || !b.Available || a.Magnet.IsNeutral || b.Magnet.IsNeutral)
            {
                if (nearby.Count != 0) nearby.Remove(b);
                return;
            }
            bool attract = a.Magnet.Pole != b.Magnet.Pole;
            bool continuing = nearby.TryGetValue(b, out bool old) && old == attract;
            float dist = Mathf.Max(1, d.magnitude), range = attract ? 60 : 52;
            if ((attract && a.Magnet.Cooling(b.Magnet)) ||
                dist > range + (continuing ? 5 : 0) || !a.Magnet.TryGetForceFrom(b.Magnet, out _, out _))
            {
                nearby.Remove(b);
                return;
            }
            nearby[b] = attract;
            a.OwnGroup.UnderField = b.OwnGroup.UnderField = true;

            float near = Mathf.Clamp01((range - dist) / (range - 27));
            float force = attract ? 245 + 790 * near : -260 - 1130 * near * near;
            Vector2 normal = d / dist;
            if (a.IsGrounded && b.IsGrounded && Mathf.Abs(d.y) < Mathf.Abs(d.x) * .2f && Mathf.Abs(d.y) < 5)
                normal = new Vector2(Mathf.Sign(d.x), 0);
            if (!attract && a.Group == null && b.Group == null)
            {
                if (!continuing)
                {
                    a.Motor.Repel(normal);
                    b.Motor.Repel(-normal);
                }
                force *= Mathf.Clamp01((range - dist) / 6);
                if (Mathf.Abs(normal.y) > .7f)
                    force = Mathf.Min(0, force + 10 * normal.y * (b.Body.linearVelocity.y - a.Body.linearVelocity.y) * Pixels);
            }
            a.Field += normal * force;
            b.Field -= normal * force;
        }

        // 같은 극을 서로 밀어도 타원 콜라이더까지 겹치지 않게 원본의 네 칸 여백에서 접근 속도를 제한한다.
        private static void KeepPoleGap(PlayerController a, PlayerController b, float dt)
        {
            Vector2 delta = (b.Body.position - a.Body.position) * Pixels;
            if (delta.x < 0) { (a, b) = (b, a); delta = -delta; }
            if (Mathf.Abs(delta.y) >= delta.x || delta.x > a.Shape.Right - b.Shape.Left + 9) return;
            int gap = a.Shape.Separation(b.Shape, SlimeShape.Round(-delta.y));
            Vector2 av = a.Body.linearVelocity, bv = b.Body.linearVelocity;
            // 한 틱 이동한 양쪽 중심을 각각 도트로 반올림한다. 연속 좌표의 간격을 강제로
            // 고정하면 가장자리에서 1도트씩 밀릴 때의 잔여 이동량과 관성이 사라진다.
            int leftX = SlimeShape.Round((a.Body.position.x + av.x * dt) * Pixels);
            int rightX = SlimeShape.Round((b.Body.position.x + bv.x * dt) * Pixels);
            int overlap = gap - (rightX - leftX);
            if (overlap <= 0) return;

            float correction = Mathf.Max(0, av.x - bv.x) * .5f;
            float move = overlap * .5f / Pixels - correction * dt;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.StandableMask };
            float distance = Mathf.Abs(move) * 2;
            Vector2 direction = move > 0 ? Vector2.right : Vector2.left;
            float left = WallSpeed(a, filter, -direction, distance, 1);
            float right = WallSpeed(b, filter, direction, distance, 1);
            float share = Mathf.Min(left, Mathf.Max(distance * .5f, distance - right));
            a.Body.position -= direction * share;
            b.Body.position += direction * Mathf.Min(right, distance - share);
            av.x -= correction;
            bv.x += correction;
            a.Body.linearVelocity = av;
            b.Body.linearVelocity = bv;
        }

        // 코어의 스프링에는 이번 틱의 이동이 끝난 시점의 방향과 거리를 넣는다.
        private static void CoreForce(PlayerController a, PlayerController b, bool attract, float dt)
        {
            Vector2 d = (b.Body.position - a.Body.position + (b.Body.linearVelocity - a.Body.linearVelocity) * dt) * Pixels;
            float distance = Mathf.Max(1, d.magnitude);
            float amount = (attract ? 1.7f : -1.7f) *
                Mathf.Clamp01(((attract ? 60 : 52) - distance) / 13);
            Vector2 force = new Vector2(d.x, -d.y) * (amount / distance);
            a.OwnGroup.CoreField += force;
            b.OwnGroup.CoreField -= force;
        }

        internal static void Step(List<PlayerController> players, float dt)
        {
            int roots = 0;
            bool checkField = false;
            foreach (var p in players)
            {
                p.SampleDirection();
                if (p.Link != null && !p.Link.Valid) Detach(p);
                if (p.Link == null) roots++;
                checkField |= p.OwnGroup.nearby.Count != 0;
                p.OwnGroup.members.Clear();
                p.Field = p.OwnGroup.CoreField = Vector2.zero;
                p.OwnGroup.UnderField = false;
                p.OwnGroup.Squeeze = 0;
            }
            // 트리 하나로 연결된 동안에는 새 접합부도 그룹 간 자기장도 없다.
            if (roots > 1)
            {
                foreach (var p in players) p.OwnGroup.fieldPosition = p.Body.position;
                for (int i = 0; i < players.Count; i++)
                    for (int j = i + 1; j < players.Count; j++)
                        TryJoin(players[i], players[j], ref checkField);
            }
            roots = 0;
            foreach (var p in players)
            {
                if (p.Link == null) roots++;
                p.Group = Root(p).OwnGroup;
                p.Group.members.Add(p);
            }
            foreach (var p in players)
            {
                if (p.Group.members.Count == 1) p.Group = null;
                p.Magnet.MotionGroup = p.Group;
                if (roots == 1 && p.OwnGroup.nearby.Count > 0) p.OwnGroup.nearby.Clear();
            }
            foreach (var p in players)
            {
                if (!p.Available) continue;
                p.PrepareMovement();
                p.Motor.BeginStep();
                if (p.Motor.RodePlatform)
                {
                    p.OwnGroup.fieldPosition = p.Body.position;
                    checkField = true;
                }
            }
            // 반경 안의 쌍, 이전 틱의 자력, 발판 이동이 모두 없으면 두 번째 전수 검사를 건너뛴다.
            if (roots > 1 && checkField)
            {
                for (int i = 0; i < players.Count; i++)
                    for (int j = i + 1; j < players.Count; j++)
                        Field(players[i], players[j]);
            }
            foreach (var p in players)
            {
                p.RecoilPose.Value = p.Motor.RecoilPose;
                if (p.Available && p.OwnGroup.members.Count != 0) p.OwnGroup.Drive(p, dt);
            }
            for (int i = 0; i < players.Count; i++)
            {
                var a = players[i];
                if (a.Link != null)
                {
                    a.Link.A.OwnGroup.CoreField += a.Link.CorePull;
                    a.Link.B.OwnGroup.CoreField -= a.Link.CorePull;
                }
                if (a.OwnGroup.nearby.Count == 0) continue;
                for (int j = i + 1; j < players.Count; j++)
                {
                    var b = players[j];
                    if (!a.OwnGroup.nearby.TryGetValue(b, out bool attract)) continue;
                    if (!attract && a.Group == null && b.Group == null) KeepPoleGap(a, b, dt);
                    CoreForce(a, b, attract, dt);
                }
            }

            foreach (var p in players)
            {
                // 연결이 없던 몸은 네트워크의 세 값도 이미 0이다. 분리된 틱에는 반드시 지운다.
                if (p.Link == null && p.BondParent.Value == 0) continue;
                p.BondParent.Value = p.Link == null ? 0 : Parent(p).NetworkObjectId + 1;
                p.PullFrame.Value = p.Link?.PullFrame ?? 0;
                p.JointPose.Value = p.Link?.Packed(p) ?? 0;
            }
        }

        // 이 접합부를 끊으면 어느 쪽으로 가는가? 멀리 있는 두 사람이 당겨도 중앙 한 곳만 끊는다.
        private static bool OnBranch(PlayerController player, PlayerController child)
        {
            for (var cur = player; cur != null; cur = Parent(cur))
                if (cur == child) return true;
            return false;
        }

        private PlayerController FindSeam()
        {
            PlayerController best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var child in members)
            {
                var parent = Parent(child);
                if (!parent) continue;
                Vector2 delta = child.Body.position - parent.Body.position;
                if (Mathf.Abs(delta.x) < Mathf.Max(0.12f, Mathf.Abs(delta.y))) continue;
                bool rightBranch = delta.x > 0;
                foreach (var l in members)
                {
                    if (l.Direction.x >= 0 || OnBranch(l, child) == rightBranch) continue;
                    foreach (var r in members)
                    {
                        if (r.Direction.x <= 0 || OnBranch(r, child) != rightBranch ||
                            r.Body.position.x <= l.Body.position.x) continue;
                        float score = Mathf.Abs(l.Body.position.x + r.Body.position.x -
                            child.Body.position.x - parent.Body.position.x);
                        if (l != child && l != parent) score += 1f;
                        if (r != child && r != parent) score += 1f;
                        if (score >= bestScore) continue;
                        bestScore = score;
                        best = child;
                    }
                }
            }
            return best;
        }

        // 벽이나 천장에 먼저 닿는 몸을 기준으로 해당 축의 공통 속도를 제한한다.
        private float LimitAtWall(float component, float dt, bool ceiling = false)
        {
            if (component == 0) return 0;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.GroundMask };
            Vector2 dir = ceiling ? Vector2.up : component > 0 ? Vector2.right : Vector2.left;
            float speed = Mathf.Abs(component) / Pixels;
            float allowed = speed;
            foreach (var p in members)
            {
                allowed = WallSpeed(p, filter, dir, allowed, dt);
                if (allowed <= 0) return 0;
            }
            return allowed < speed ? Mathf.Sign(component) * allowed * Pixels : component;
        }

        private static float WallSpeed(PlayerController p, ContactFilter2D filter, Vector2 dir, float speed, float dt)
        {
            int count = p.Body.Cast(dir, filter, walls, speed * dt + 0.01f);
            for (int i = 0; i < count; i++)
                if (Vector2.Dot(walls[i].normal, dir) < -0.92f)
                    speed = Mathf.Min(speed, Mathf.Max(0f, walls[i].distance - 0.01f) / dt);
            return speed;
        }

        private void Drive(PlayerController root, float dt)
        {
            bool group = members.Count > 1;
            bool still = group && members.Count == previousCount;
            previousCount = members.Count;
            int drivers = 0;
            float steer = 0;
            bool grounded = false, jump = false, down = false, up = false;
            Vector2 velocity = Vector2.zero, field = Vector2.zero;
            var phase = root.Motor.Phase;
            bool unchanged = Resting && still;
            foreach (var p in members)
            {
                grounded |= p.IsGrounded;
                if (unchanged && ((p.Body.position - p.Target).sqrMagnitude > 1e-9f || p.Field.sqrMagnitude > 0))
                    unchanged = false;
                if (still) still = p.IsGrounded && p.Direction == Vector2.zero && p.RecoilPose.Value == 0;
                jump |= p.Motor.JumpQueued;
                down |= p.Direction.y < 0;
                up |= p.Direction.y > 0;
                steer += p.Direction.x;
                if (p.Direction.x != 0) drivers++;
                velocity += p.Body.linearVelocity;
                field += p.Field;
                if (p.Motor.Phase.Priority > phase.Priority) phase = p.Motor.Phase;
            }
            velocity *= Pixels / members.Count;
            // 천장에 막힌 경우를 제외하고 이전 틱에 더한 이륙 오프셋을 속도에서 뺀다.
            if (phase.Launch && velocity.y > 0) velocity.y -= phase.Lift / dt;
            field /= members.Count;
            steer /= Mathf.Max(1, drivers);
            if (!group && steer == 0 && grounded && Mathf.Abs(field.x) < 125) field.x = 0;
            int oldRise = phase.Rise;
            phase.Step(grounded, velocity.y, jump);
            sbyte displayRise = phase.Rise;
            PlayerController seam = null;
            if (group)
            {
                still &= !jump && phase.Rise == 0 && oldRise == 0 && velocity.sqrMagnitude < 1;
                float strength = JointStrength(grounded, up || down || jump, steer, dt);
                if (drivers >= 2 && Mathf.Abs(steer) < 1) seam = FindSeam();
                PlayerController balance = null;
                foreach (var p in members)
                {
                    var link = p.Link;
                    if (link == null) continue;
                    Vector2 command = link.B.Direction - link.A.Direction;
                    command.x *= strength;
                    if (p == seam) command.x = Mathf.Sign(link.B.Body.position.x - link.A.Body.position.x) * 2;
                    link.Advance(dt, p == seam, command, grounded);
                    if (link.Orbit.Pressing && link.Orbit.SideBySide)
                    {
                        float load = Mathf.Min(1, link.Orbit.Load);
                        link.A.OwnGroup.Squeeze = Mathf.Max(load, link.A.OwnGroup.Squeeze);
                        link.B.OwnGroup.Squeeze = Mathf.Max(load, link.B.OwnGroup.Squeeze);
                    }
                    if (still && !link.Orbit.AtRest) still = false;
                    if (link.Orbit.Balance) balance = p;
                }
                bool settling = !still && grounded && !jump && phase.Rise == 0 && oldRise == 0 &&
                    Mathf.Abs(velocity.x) < 14 && Mathf.Abs(velocity.y) < 1 && SettleOnFloor(dt);
                if (!settling) settleSpeed = 0;
                // 모든 관절이 수평으로 정착했고 이전 목표 위치에 그대로 있을 때만 재배치를 생략한다.
                if (!(still && unchanged) && !Layout(root, balance, phase.Rise, oldRise != phase.Rise, false))
                {
                    still = false;
                    if (!Layout(root, balance, phase.Rise, oldRise != phase.Rise, true))
                    {
                        // 좁은 틈에서는 물리 위치보다 접합면만 더 늘어나지 않도록 함께 되돌린다.
                        displayRise = root.Rise.Value;
                        foreach (var p in members) p.Link?.RestoreFaces();
                        foreach (var p in members)
                        {
                            p.Shape.Add(p.Motor.RecoilPose);
                            p.Shape.Build(displayRise);
                            p.Target = p.Body.position;
                        }
                    }
                }
            }
            else
            {
                reference = null;
                settleSpeed = walkTime = 0;
                root.Shape.Add(root.Motor.RecoilPose);
                root.Shape.Build(phase.Rise);
            }
            velocity = PlayerMotor.Drive(velocity, steer, group, grounded, down && !up,
                phase.Launch, root.Motor.RecoilTicks > 0, field);
            phase.TrackHeight(grounded, down && !up, field.y, velocity.y);
            // 웹의 기준점은 가변 마스크 중심, 물리 콜라이더는 고정 높이이다. 발을 바닥에 맞춰 그린다.
            int shift = root.FootShift.Value;
            float landingSpeed = float.NegativeInfinity;
            if (grounded && !group)
            {
                // 혼자일 때는 발 높이를 맞출 다른 몸이 없다.
                shift = 15 - root.Shape.Bottom;
            }
            else if (grounded)
            {
                float foot = float.PositiveInfinity;
                foreach (var p in members)
                    foot = Mathf.Min(foot, p.Body.position.y);
                shift = 15;
                foreach (var p in members)
                    shift = Mathf.Min(shift, 15 - p.Shape.Bottom + SlimeShape.Round((p.Body.position.y - foot) * Pixels));
            }
            else if (shift > 0 && phase.Rise == 0 && velocity.y <= 0) shift = 0;
            else if (velocity.y < 0 && phase.Rise > 0)
            {
                // 지형에 착지하는 마지막 틱은 이륙 당시의 여유까지 이동한다. 접지는 다음 발밑 검사로 확정한다.
                foreach (var p in members)
                {
                    float gap = p.Motor.FloorGap + velocity.y * dt;
                    if (gap >= PlayerMotor.LandingThreshold) continue;
                    if (p.Motor.LandingOnTerrain)
                    {
                        shift = Mathf.Min(shift, 15 - p.Shape.Bottom);
                        landingSpeed = Mathf.Max(landingSpeed, -Mathf.Max(0, p.Motor.FloorGap) / dt);
                    }
                    else shift = Mathf.Min(shift, 15 - p.Shape.Bottom + Mathf.Max(0, SlimeShape.Round(gap)));
                }
            }
            phase.Touchdown = !float.IsNegativeInfinity(landingSpeed);
            if (phase.Touchdown) velocity.y = landingSpeed;
            // 렌더러가 동일한 접합 상태를 재사용해도 입력·지면·자력은 매 틱 검사한다.
            Resting = still && shift == 0 && Mathf.Abs(velocity.x) < 1;
            if (!Resting) MotionVersion++;
            // 타일 경계의 수평 잔차(틱당 0.000012도트 미만)는 속도를 보존하고 벽 검사만 생략한다.
            if (group && (!Resting || field.x != 0 || Mathf.Abs(velocity.x) >= .001f))
                velocity.x = LimitAtWall(velocity.x, dt);
            if (group && velocity.y > 0) velocity.y = LimitAtWall(velocity.y, dt, ceiling: true);
            foreach (var p in members)
            {
                p.FootShift.Value = (sbyte)shift;
                p.Rise.Value = displayRise;
                p.Motor.Commit(velocity, phase, steer);
            }
            if (seam && seam.Link.Pull >= .99999f) Release(seam);
        }

        // world.js의 sinkToSupport. 몸을 직접 옮기지 않고 관절을 조금씩 풀어 기존 충돌 검사를 거친다.
        private bool SettleOnFloor(float dt)
        {
            float tilt = 0;
            foreach (var p in members)
            {
                if (!Idle(p) || p.Motor.RecoilTicks > 0) return false;
                if (p.Link == null) continue;
                var orbit = p.Link.Orbit;
                if (!orbit.CanSettle(members.Count == 2) || p.Link.Pull > 0) return false;
                tilt = Mathf.Max(tilt, Mathf.Abs(orbit.Tilt));
            }
            if (tilt < .0001f) return false;

            float level = 0, lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
            int supported = 0;
            bool bearing = false;
            foreach (var p in members)
            {
                Vector2 center = p.Body.position;
                var hit = Physics2D.Raycast(center, Vector2.down, .48f + 8 / Pixels, GameLayers.GroundMask);
                p.OwnGroup.floorBelow = hit.collider != null;
                if (!p.OwnGroup.floorBelow) continue;
                if (hit.normal.y < .999f || (supported > 0 && Mathf.Abs(hit.point.y - level) * Pixels > .5f))
                    return false;
                level = hit.point.y;
                if (p.IsGrounded && p.Motor.GroundSurface == hit.collider) bearing = true;
                supported++;
                lowest = Mathf.Min(lowest, center.y);
                highest = Mathf.Max(highest, center.y);
            }
            if (!bearing || supported < 2 || (highest - lowest) * Pixels > 8.01f) return false;
            if (highest - lowest < .5f / Pixels && settleSpeed == 0) return false;
            // 매달린 가지는 현재 각도를 유지한다. 기준점이 발판 밖이어도 받쳐진 관절은 정착할 수 있다.
            tilt = 0;
            foreach (var p in members)
                if (p.Link != null && p.OwnGroup.floorBelow && Parent(p).OwnGroup.floorBelow)
                    tilt = Mathf.Max(tilt, Mathf.Abs(p.Link.Orbit.Tilt));
            if (tilt < .0001f) return false;
            settleSpeed = Mathf.Min(22, settleSpeed + 112 * dt);
            float fraction = Mathf.Min(1, settleSpeed * dt / (28 * tilt));
            foreach (var p in members)
                if (p.Link != null && p.OwnGroup.floorBelow && Parent(p).OwnGroup.floorBelow)
                    p.Link.Orbit.Settle(fraction);
            return true;
        }

        // 한 방향으로 걷는 동안에는 가로 이동과 볼을 누르는 입력을 분리한다.
        private float JointStrength(bool grounded, bool vertical, float steer, float dt)
        {
            if (vertical || Mathf.Abs(steer) != 1)
            {
                walkTime = walkDir = 0;
                return 1;
            }
            bool row = grounded, stacked = false;
            float bottom = float.PositiveInfinity, driver = float.PositiveInfinity;
            foreach (var p in members)
            {
                if (p.Link != null)
                {
                    var orbit = p.Link.Orbit;
                    row &= !orbit.Sliding && Mathf.Abs(Mathf.Sin(orbit.Angle)) < .055f;
                    stacked |= !orbit.Sliding && Mathf.Abs(Mathf.Cos(orbit.Angle)) < .41f;
                }
                float foot = p.Body.position.y * Pixels - p.Shape.Bottom;
                bottom = Mathf.Min(bottom, foot);
                if (p.Direction.x != 0) driver = Mathf.Min(driver, foot);
            }
            if (!row && !stacked && members.Count < 3)
            {
                walkTime = walkDir = 0;
                return 1;
            }
            walkTime = steer == walkDir ? walkTime + dt : dt;
            walkDir = steer;
            if (stacked && driver >= bottom - 4) return 0;
            return Mathf.Clamp01((walkTime - .115f) / .075f) * (row ? .12f : 1);
        }

        private static bool Idle(PlayerController p) => p.Direction == Vector2.zero && !p.Motor.JumpQueued;

        private void Place(PlayerController parent)
        {
            foreach (var p in members)
            {
                if (!ReferenceEquals(Parent(p), parent)) continue;
                p.Target = parent.Target + p.Link.Offset(p);
                Place(p);
            }
        }

        // 웹의 bounds처럼 양 끝 도트의 중점을 내린다. 방의 원점이 달라도 같은 델타를 써야 한다.
        private int CenterX(PlayerController root, bool placed)
        {
            float origin = root.Body.position.x;
            int left = int.MaxValue, right = int.MinValue;
            foreach (var p in members)
            {
                int x = SlimeShape.Round(((placed ? p.Target.x : p.Body.position.x) - origin) * Pixels);
                left = Mathf.Min(left, x + p.Shape.Left);
                right = Mathf.Max(right, x + p.Shape.Right);
            }
            return (left + right) >> 1;
        }

        // 물리 엔진이 관절마다 남기는 소수점 오차가 화면에서 한 칸의 침범으로 바뀌지 않게 한다.
        internal Vector2 DisplayDelta(PlayerController p)
        {
            if (members.Count == 0 || ReferenceEquals(p, members[0])) return Vector2.zero;
            var anchor = members[0];
            return (anchor.Body.position - anchor.Target) + (p.Target - p.Body.position);
        }

        private bool Layout(PlayerController root, PlayerController balance, int rise, bool changing, bool blocked)
        {
            if (!reference || reference.Group != this || !Idle(reference))
            {
                reference = root;
                if (!Idle(root))
                    foreach (var p in members)
                        if (Idle(p)) { reference = p; break; }
            }
            bool centering = changing || settleSpeed > 0;
            int oldCenter = centering ? CenterX(root, false) : 0;
            foreach (var p in members) p.Link?.AddFaces(rise, blocked);
            foreach (var p in members)
            {
                p.Shape.Add(p.Motor.RecoilPose);
                p.Shape.Build(rise);
            }
            root.Target = root.Body.position;
            Place(root);
            if (members.Count > 2 && FoldsOver()) return false;
            Vector2 shift = reference.Body.position - reference.Target;
            if (centering) shift.x = (oldCenter - CenterX(root, true)) / Pixels;
            else if (balance)
            {
                var other = Parent(balance);
                float origin = root.Body.position.x;
                int before = SlimeShape.Round((balance.Body.position.x - origin) * Pixels)
                    + SlimeShape.Round((other.Body.position.x - origin) * Pixels);
                int after = SlimeShape.Round((balance.Target.x - origin) * Pixels)
                    + SlimeShape.Round((other.Target.x - origin) * Pixels);
                shift.x = ((before >> 1) - (after >> 1)) / Pixels;
            }
            // 가로 회전 기준과 바닥 지지를 분리한다. 위쪽 기준점이 간격을 복원할 때
            // 아래 몸을 공중으로 들어 올리면 착지 변형이 다음 낙하를 반복해서 만든다.
            float support = float.NegativeInfinity;
            float level = float.PositiveInfinity;
            if (settleSpeed > 0)
                foreach (var p in members)
                    if (p.IsGrounded) level = Mathf.Min(level, p.Body.position.y);
            foreach (var p in members)
                if (p.IsGrounded)
                    support = Mathf.Max(support, (settleSpeed > 0 ? level : p.Body.position.y) - p.Target.y);
            if (!float.IsNegativeInfinity(support)) shift.y = support;
            int mask = CoversAll ? GameLayers.StandableMask & ~GameLayers.PlayerMask : GameLayers.StandableMask;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = mask };
            // 벽과 천장에 동시에 닿을 수 있다. 막힌 축만 고정하고 전체 경로를 다시 검사한다.
            bool fixedX = false, fixedY = false;
            while (!CanPlace(shift, filter, out var obstruction, out bool vertical))
            {
                if (vertical ? fixedY : fixedX) return false;
                Vector2 anchor = obstruction.Body.position - obstruction.Target;
                if (vertical) { fixedY = true; shift.y = anchor.y; }
                else { fixedX = true; shift.x = anchor.x; }
            }
            foreach (var p in members)
            {
                p.Target += shift;
                if ((p.Target - p.Body.position).sqrMagnitude > 1e-9f) p.Body.position = p.Target;
            }
            foreach (var p in members) p.Link?.Anchor();
            return true;
        }

        // 트리의 이웃끼리는 Offset에서 접촉이 보장된다. 서로 다른 가지가 접힐 때만 추가 검사한다.
        private bool FoldsOver()
        {
            for (int i = 0; i < members.Count; i++)
            {
                var a = members[i];
                for (int j = i + 1; j < members.Count; j++)
                {
                    var b = members[j];
                    Vector2 d = (b.Target - a.Target) * Pixels;
                    if (d.x > a.Shape.Right - b.Shape.Left + .5f || d.x < a.Shape.Left - b.Shape.Right - .5f ||
                        ReferenceEquals(Parent(b), a) || ReferenceEquals(Parent(a), b)) continue;
                    if (a.Shape.Contact(b.Shape, SlimeShape.Round(d.x), SlimeShape.Round(-d.y)) < 0) return true;
                }
            }
            return false;
        }

        private bool CanPlace(Vector2 shift, ContactFilter2D filter, out PlayerController obstruction,
            out bool vertical)
        {
            vertical = false;
            foreach (var p in members)
            {
                Vector2 travel = p.Target + shift - p.Body.position;
                float distance = travel.magnitude;
                if (distance < .0001f) continue;
                Vector2 dir = travel / distance;
                int count = p.Body.Cast(dir, filter, walls, distance);
                for (int i = 0; i < count; i++)
                {
                    var hit = walls[i];
                    if (hit.distance >= distance - .001f || Vector2.Dot(hit.normal, dir) >= -.05f) continue;
                    if (hit.rigidbody && hit.rigidbody.TryGetComponent<PlayerController>(out var q) && q.Group == this) continue;
                    vertical = Mathf.Abs(hit.normal.y) > Mathf.Abs(hit.normal.x);
                    obstruction = p;
                    return false;
                }
            }
            obstruction = null;
            return true;
        }

        private void Release(PlayerController child)
        {
            var parent = Parent(child);
            float dir = Mathf.Sign(child.Body.position.x - parent.Body.position.x);
            child.OwnGroup.ReleasedAt = parent.OwnGroup.ReleasedAt = Time.fixedTime;
            child.PlayReleaseRpc();
            child.Motor.Rebound(dir);
            parent.Motor.Rebound(-dir);
            Cut(child);
            int branchSize = 0;
            foreach (var p in members)
                if (Root(p) == child) branchSize++;
            // 양쪽 가지 사이에만 재부착 유예를 두고 기존 극과 수직 속도는 유지한다.
            foreach (var p in members)
            {
                bool branch = Root(p) == child;
                bool single = (branch ? branchSize : members.Count - branchSize) == 1;
                if (single)
                {
                    p.Group = null;
                    p.Magnet.MotionGroup = null;
                }
                Vector2 v = p.Body.linearVelocity;
                // 원본은 분리한 틱에 이미 각 가지의 입력으로 감속한다.
                float speed = v.x * Pixels * .2f + (branch ? dir : -dir) * 144f;
                if (single)
                    speed = PlayerMotor.Drive(new Vector2(speed, 0), p.Direction.x, false, p.IsGrounded,
                        false, false, true, Vector2.zero).x;
                v.x = speed / Pixels;
                p.Motor.RecoilTicks = 21;
                p.Body.linearVelocity = v;
                foreach (var q in members)
                    if (branch != (Root(q) == child))
                        p.Magnet.ReleasedUntil[q.Magnet] = Time.fixedTime + 0.55f;
            }
        }
    }
}
