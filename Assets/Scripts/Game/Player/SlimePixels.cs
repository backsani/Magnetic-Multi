using MagneticMultiGame.Game.Magnet;
using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>셰이더에 동작의 물리 입력과 기준 시각만 보낸다. 도트 프레임은 GPU에서 진행된다.</summary>
    internal sealed class SlimePixels
    {
        private const float Pixels = PlayerMotor.Pixels;
        private const int Rest = 1, Contact = 2, Airborne = 3, Planted = 4, Loaded = 7;
        private readonly PlayerController player;
        private PlayerController pullPeer;
        private readonly Vector4[] mask = new Vector4[16];
        private readonly Vector4[] colors = new Vector4[4];
        private int palette = -1, maskVersion = -1;
        private Color lastColor;
        private Vector4 body, state, travel, bond, support;
        private float compression, weight, weightSpeed;
        private Vector2 attraction;
        private Vector4 clock;
        private bool raised;
        private bool grounded, wasLinked, coreReady;
        private MagnetPole corePole;
        private SlimeGroup restingGroup;
        private int restingVersion;
        private bool coreSettled;
        private Vector2 core, coreVelocity, previous;
        private Vector2Int coreCell;
        private MagnetPole lastPole;
        private bool valid;
        private static readonly int Body = Shader.PropertyToID("_Body");
        private static readonly int Grid = Shader.PropertyToID("_SlimeGrid");
        private Vector4 grid;
        private static int remoteFrame = -1;
        private static readonly int State = Shader.PropertyToID("_PoseState");
        private static readonly int Travel = Shader.PropertyToID("_Travel");
        private static readonly int Bond = Shader.PropertyToID("_Bond");
        private static readonly int Support = Shader.PropertyToID("_Support");
        private static readonly int Mask = Shader.PropertyToID("_Mask");
        private static readonly int Colors = Shader.PropertyToID("_Inks");
        private static readonly int Pole = Shader.PropertyToID("_Pole");

        internal SlimePixels(PlayerController owner) => player = owner;

        internal static bool Linked(PlayerController a, PlayerController b) =>
            a && b && a.IsSpawned && b.IsSpawned &&
            (a.BondParent.Value == b.NetworkObjectId + 1 || b.BondParent.Value == a.NetworkObjectId + 1);

        private void Palette(Color color)
        {
            if (palette >= 0 && color.Equals(lastColor)) return;
            lastColor = color;
            float best = float.MaxValue;
            int index = 0;
            for (int i = 0; i < SlimeFrames.Palette.Length; i++)
            {
                Color diff = color - Ink(SlimeFrames.Palette[i][1]);
                float d = diff.r * diff.r + diff.g * diff.g + diff.b * diff.b;
                if (d >= best) continue;
                best = d;
                index = i;
            }
            if (palette == index) return;
            palette = index;
            for (int i = 0; i < 4; i++)
            {
                Color ink = Ink(SlimeFrames.Palette[index][i]);
                colors[i] = QualitySettings.activeColorSpace == ColorSpace.Linear ? ink.linear : ink;
            }
        }

        private static Color Ink(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        internal void Invalidate()
        {
            pullPeer = null;
            valid = coreSettled = false;
            restingGroup = null;
            maskVersion = -1;
            travel = bond = clock = Vector4.zero;
            raised = grounded = wasLinked = coreReady = false;
            core = coreVelocity = previous = Vector2.zero;
            coreCell = Vector2Int.zero;
            attraction = Vector2.zero;
            weight = compression = weightSpeed = 0;
        }

        private bool SameGroupAtRest()
        {
            return restingGroup != null && player.Group == restingGroup && restingGroup.Resting &&
                restingVersion == restingGroup.MotionVersion;
        }

        // 웹과 같이 관성은 물리 틱에서 적분한다. 도트 경계에서 떨리지 않게 0.57칸의 여유를 둔다.
        internal void Step(Vector2 velocity, float dt)
        {
            if (coreSettled && SameGroupAtRest()) return;
            bool host = player.IsServer;
            if (host && player.Group != null && compression >= 0)
                compression = player.OwnGroup.Squeeze;
            if (compression < 0 || (compression == 0 && weight == 0 && weightSpeed == 0)) weight = weightSpeed = 0;
            else
            {
                weightSpeed += (195 * (2 * compression - weight) - 22 * weightSpeed) * dt;
                weight += weightSpeed * dt;
            }
            var v = new Vector2(velocity.x, -velocity.y) * Pixels;
            // 속도가 달라지는 물리 틱에서만 보행 위상을 보정한다. 프레임 속도와 무관하게 이어진다.
            bool floor = player.Rise.Value == 0 && (Mathf.Abs(v.y) < 14 || player.Motor.OnSlope) &&
                (!host || (!player.Motor.Phase.InJumpPose && player.Motor.Phase.Supported));
            float speed = v.x;
            float rate = floor && Mathf.Abs(speed) > 14 ? Mathf.Clamp(speed / 91, -1.3f, 1.3f) : 0;
            if (Mathf.Abs(rate - clock.y) > .001f || floor != grounded)
            {
                float start = Time.fixedTime - dt;
                float elapsed = Mathf.Max(0, start - clock.z);
                float phase = rate == 0 ? 0 : (clock.x + Mathf.Abs(clock.y) * elapsed * 50) % 18;
                clock = new Vector4(phase, rate, start, rate == 0 ? start : 0);
            }
            grounded = floor;
            // 낮은 화면 주사율에서도 발이 돌아온 물리 틱부터 아이들 진입 시간을 센다.
            bool gap = host && floor && player.Group != null &&
                player.Shape.Bottom + player.FootShift.Value < 15;
            if (raised && !gap && floor && rate == 0) clock.w = Time.fixedTime - dt;
            raised = gap;
            // 이륙 직후의 위치 보정 속도와 착지 중의 수직 중력을 코어 관성에서 제외한다.
            // 회전 중 떠 있는 멤버도 지지된 무리의 공통 속도를 따른다.
            if (host)
            {
                if (player.Motor.Phase.Launch) v.y += player.Motor.Phase.Lift / dt;
                else if (player.Motor.Phase.Touchdown || (player.Motor.Phase.Supported && v.y > 0 && !player.Motor.OnSlope)) v.y = 0;
            }
            var force = host ? player.OwnGroup.CoreField : attraction;
            bool linked = host ? player.Group != null : bond.x != 0;
            var pole = player.Magnet.Pole;
            if (coreReady && (linked != wasLinked || pole != corePole))
            {
                float kick = (linked != wasLinked ? .65f : 0) + (pole != corePole ? 1 : 0);
                coreVelocity.x += force.x * kick * 12;
                coreVelocity.y -= kick * 29;
            }
            coreReady = true;
            corePole = pole;
            wasLinked = linked;
            var diff = v - previous;
            previous = v;
            coreVelocity.x -= Mathf.Clamp(diff.x / 100, -1, 1) * 36;
            coreVelocity.y -= Mathf.Clamp(diff.y / 190, -1, 1) * 31;
            coreVelocity.x += (225 * (force.x - v.x * .012f - core.x) - 15 * coreVelocity.x) * dt;
            coreVelocity.y += (245 * (force.y - v.y * .006f - core.y) - 15 * coreVelocity.y) * dt;
            core += coreVelocity * dt;
            coreSettled = player.Group != null && player.Group.Resting && coreVelocity.sqrMagnitude < .000001f &&
                diff.sqrMagnitude < .000001f && weight < .001f && Mathf.Abs(weightSpeed) < .001f &&
                (core - force + new Vector2(v.x * .012f, v.y * .006f)).sqrMagnitude < .000001f;
            if (Mathf.Abs(core.x - coreCell.x) >= .57f) coreCell.x = Mathf.Clamp(SlimeShape.Round(core.x), -3, 3);
            if (Mathf.Abs(core.y - coreCell.y) >= .57f) coreCell.y = Mathf.Clamp(SlimeShape.Round(core.y), -2, 2);
        }

        private void SendMask(MaterialPropertyBlock block, SlimeShape shape)
        {
            // 61×61 충돌 마스크를 16개 벡터로 압축한다. 각 끝점은 부호 없는 6비트다.
            int start = shape.Top + SlimeShape.Radius;
            for (int j = 0; j <= shape.Bottom - shape.Top; j++)
            {
                int row = start + j;
                mask[j >> 2][j & 3] = (shape.Lo[row] + 31) | ((shape.Hi[row] + 31) << 6);
            }
            block.SetVectorArray(Mask, mask);
            maskVersion = shape.Version;
        }

        private static PlayerController RemoteParent(PlayerController child)
        {
            ulong parent = child.BondParent.Value;
            if (parent == 0) return null;
            foreach (var p in PlayerController.All)
                if (p && p.IsSpawned && p.NetworkObjectId + 1 == parent) return p;
            return null;
        }

        // 두 마스크 모두 같은 프레임의 접합 데이터로 만들어야 그리는 순서에 영향을 받지 않는다.
        private static void PrepareRemoteMasks()
        {
            if (remoteFrame == Time.frameCount) return;
            remoteFrame = Time.frameCount;
            foreach (var child in PlayerController.All)
            {
                if (!child || !child.IsSpawned) continue;
                var parent = RemoteParent(child);
                if (!parent) continue;
                ulong pair = child.JointPose.Value;
                child.Shape.Add((uint)pair);
                parent.Shape.Add((uint)(pair >> 32));
            }
            foreach (var p in PlayerController.All)
            {
                if (!p || !p.IsSpawned) continue;
                p.Shape.Add(p.RecoilPose.Value);
                p.Shape.Build(p.Rise.Value);
            }
        }

        private static Vector2Int Cell(Vector3 position) => new Vector2Int(
            SlimeShape.Round(position.x * Pixels), SlimeShape.Round(position.y * Pixels));

        // 보간 중인 위치에서 접촉이 깨진 관절만 현재 방향의 마스크로 맞춘다. 물리와 네트워크 위치는 유지한다.
        private Vector2Int RemoteDelta()
        {
            var delta = Vector2Int.zero;
            var child = player;
            for (int i = 0; i < PlayerController.All.Count; i++)
            {
                var parent = RemoteParent(child);
                if (!parent) break;
                Vector2Int d = Cell(child.transform.position) - Cell(parent.transform.position);
                uint pose = (uint)child.JointPose.Value;
                bool horizontal = d.y == 0 && (child.PullFrame.Value != 0 || pose != 0 && (pose & 127) % 48 == 0);
                if (!horizontal && parent.Shape.Contact(child.Shape, d.x, -d.y) <= 0)
                {
                    int angle = SlimeShape.Round(Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg);
                    delta += Cell(parent.Shape.Offset(child.Shape, angle)) - d;
                }
                child = parent;
            }
            return delta;
        }

        internal bool Draw(MaterialPropertyBlock block, Color color, MagnetPole pole)
        {
            if (valid && coreSettled && color.Equals(lastColor) && lastPole == pole && SameGroupAtRest()) return false;
            restingGroup = player.Group != null && player.Group.Resting ? player.Group : null;
            if (restingGroup != null) restingVersion = restingGroup.MotionVersion;
            int oldPalette = palette;
            Palette(color);
            var shape = player.Shape;
            int rise = player.Rise.Value;
            int links = 0, pull = 0;
            bool flat = true, settled = true, level = true;
            float bounce = 0, load = 0, squeeze = 0, seat = 1;
            attraction = Vector2.zero;
            bool host = player.IsServer;
            if (!host) PrepareRemoteMasks();
            Vector3 origin = default;
            int leftReach = 0, rightReach = 0;
            var parent = host ? player.Link?.Other(player) : null;
            // 호스트의 단독 플레이어에게는 부모도 자식도 없다. 원격은 수신한 링크를 검사한다.
            int candidates = host && player.Group == null ? 0 : PlayerController.All.Count;
            for (int i = 0; i < candidates; i++)
            {
                var other = PlayerController.All[i];
                if (ReferenceEquals(other, player) || ReferenceEquals(other, null)) continue;
                bool child;
                if (host)
                {
                    // 호스트는 이미 구성한 트리를 사용한다. 모든 조합에서 네트워크 ID를 읽지 않는다.
                    child = ReferenceEquals(parent, other);
                    var candidate = other.Link;
                    if (!child && (candidate == null || (!ReferenceEquals(candidate.A, player) &&
                        !ReferenceEquals(candidate.B, player)))) continue;
                    if (!other) continue;
                }
                else
                {
                    if (!Linked(player, other)) continue;
                    child = player.BondParent.Value == other.NetworkObjectId + 1;
                }
                var link = child ? player : other;
                var joint = link.Link;
                if (host)
                {
                    var orbit = joint.Orbit;
                    settled &= orbit.Settled;
                    seat = Mathf.Min(seat, orbit.Seat);
                    level &= orbit.SideBySide;
                    bounce = Mathf.Max(bounce, orbit.Bounce);
                    load = Mathf.Max(load, ReferenceEquals(joint.B, player) ? orbit.Load : orbit.BaseLoad);
                    squeeze = Mathf.Max(squeeze, orbit.Load);
                }
                else
                {
                    // 원격에서는 기존 패킷의 양쪽 하중과 각도를 복원한다. 새 동기화 필드는 필요 없다.
                    uint a = (uint)link.JointPose.Value, b = (uint)(link.JointPose.Value >> 32);
                    uint pose = child ? a : b;
                    float own = ((int)(pose >> 18) - 64) / 24f;
                    float otherLoad = ((int)((child ? b : a) >> 18) - 64) / 24f;
                    load = Mathf.Max(load, own);
                    squeeze = Mathf.Max(squeeze, Mathf.Max(own, otherLoad));
                    settled &= Mathf.Abs(own) < .10f && Mathf.Abs(otherLoad) < .10f;
                    level &= pose != 0 && (pose & 127) % 48 == 0;
                }
                if (links == 0) origin = player.transform.position;
                Vector3 position = other.transform.position;
                Vector2 d = (position - origin) * Pixels;
                if (!host) attraction += new Vector2(d.x, -d.y) * (.83f / Mathf.Max(1, d.magnitude));
                // 당기는 목은 수평일 때만 쓴다. 높이가 다르면 접촉을 계산한 행별 마스크를 유지한다.
                flat &= Mathf.Abs(d.y) < .5f;
                level &= Mathf.Abs(d.y) <= 2 || Mathf.Abs(d.y - other.Shape.Bottom + shape.Bottom) < 1;
                links |= d.x < 0 ? 1 : 2;
                if (!host)
                {
                    // 원격에서는 위치가 접합 데이터보다 늦게 도착한다. 양쪽이 같은 도트 경계를 공유한다.
                    int dx = SlimeShape.Round(position.x * Pixels) - SlimeShape.Round(origin.x * Pixels);
                    if (dx > 0) rightReach = dx / 2;
                    else leftReach = (1 - dx) / 2;
                }
                if (link.PullFrame.Value > 0)
                {
                    pullPeer = other;
                    pull = (d.x < 0 ? -1 : 1) * link.PullFrame.Value;
                }
            }

            bool floor = grounded && rise == 0;
            int shift = Mathf.Clamp(player.FootShift.Value, -30 - shape.Top, 29 - shape.Bottom);
            int gap = Mathf.Clamp(15 - shape.Bottom - shift, 0, 8);
            bool planted = level && floor && links != 0 && pull == 0;
            compression = planted ? (squeeze > .5f ? Mathf.Min(1, squeeze) : 0) : -1;
            bool free = settled && shape.Bottom - shape.Top == 31;
            int kind;
            if (links == 0 && player.RecoilPose.Value == 0)
                kind = floor && !player.OwnGroup.UnderField ? Rest : Airborne;
            else if (planted) kind = free ? Planted : Loaded;
            // 회전 시작 시 두 중심이 아직 같은 행에 있는 동안만 기존 아이들 높이를 유지한다.
            else if (flat && floor && free && pull == 0 && links != 0 && player.RecoilPose.Value == 0) kind = Rest;
            else kind = Contact;
            // 하중이 가라앉은 뒤 남는 미세 진동으로 렌더러를 다시 갱신하지 않는다.
            var nextSupport = planted ? new Vector4(bounce < .001f ? 0 : bounce, load < .001f ? 0 : load,
                Mathf.Clamp(SlimeShape.Round(weight), 0, 2), gap) : Vector4.zero;

            // 회전 중이거나 당기기를 중간에 취소하면 분리 반동을 재생하지 않는다.
            if (!floor || !flat || shape.Right - shape.Left < 21) pull = 0;
            var nextBond = new Vector4(links, pull, bond.z, bond.w);
            float side = bond.y != 0 ? bond.y : bond.w;
            if (pull != 0 || !floor || (links & (side < 0 ? 1 : 2)) != 0)
                nextBond.w = 0;
            else if (bond.y != 0)
            {
                float released = player.OwnGroup.ReleasedAt;
                bool timed = host && released > 0 && player.Motor.RecoilTicks > 0;
                nextBond.z = timed ? released : Time.fixedTime;
                nextBond.w = Mathf.Sign(bond.y) * SlimeShape.Radius;
            }

            if (nextBond.w != 0 && Time.fixedTime - nextBond.z >= 78 * PlayerMotor.Tick)
                nextBond.w = 0;
            if (nextBond.w != 0 && pullPeer)
            {
                // 분리 반동이 끝나기 전에 다시 벽에 막히면 상대 쪽으로만 폭을 제한한다.
                int dx = SlimeShape.Round(pullPeer.transform.position.x * Pixels) -
                    SlimeShape.Round(player.transform.position.x * Pixels);
                int reach = (Mathf.Abs(dx) + (dx < 0 ? 1 : 0)) / 2;
                nextBond.w = Mathf.Sign(nextBond.w) * Mathf.Clamp(reach, 10, SlimeShape.Radius);
            }
            if (nextBond.w == 0 && pull == 0) pullPeer = null;
            if (!host && support.w > 0 && nextSupport.w == 0) clock.w = Time.fixedTime - PlayerMotor.Tick;
            var nextBody = new Vector4(shape.Left, shape.Right, shape.Top + shift, shape.Bottom + shift);
            if (!host && (planted || pull != 0))
            {
                if (leftReach >= 10) nextBody.x = -Mathf.Min(leftReach, SlimeShape.Radius);
                if (rightReach >= 10) nextBody.y = Mathf.Min(rightReach, SlimeShape.Radius) - 1;
            }
            bool inertial = kind == Contact || kind == Airborne || kind == Loaded || links == 3 || nextBond.w != 0;
            var nextState = new Vector4(kind, planted ? seat : shape.Shift, inertial ? Mathf.Clamp(coreCell.x, -2, 2) : 0,
                inertial ? Mathf.Clamp(coreCell.y, -1, 1) : 0);
            bool sendMask = kind == Contact && pull == 0 && maskVersion != shape.Version;
            Vector4 nextGrid = Vector4.zero;
            if (host && links != 0 && player.Group != null)
            {
                Vector2 delta = player.Group.DisplayDelta(player);
                if (delta.sqrMagnitude > 1e-10f) nextGrid = new Vector4(delta.x, delta.y, 0, 0);
            }
            else if (!host && (links != 0 || nextBond.w != 0))
            {
                var delta = RemoteDelta();
                nextGrid = new Vector4(delta.x, delta.y, 1, 0);
            }
            return Apply(block, shape, sendMask, nextBody, nextState, nextBond, nextSupport, nextGrid, oldPalette, pole);
        }

        private bool Apply(MaterialPropertyBlock block, SlimeShape shape, bool sendMask, Vector4 nextBody,
            Vector4 nextState, Vector4 nextBond, Vector4 nextSupport, Vector4 nextGrid, int oldPalette, MagnetPole pole)
        {
            if (valid && !sendMask && body.Equals(nextBody) && state.Equals(nextState) && travel.Equals(clock) &&
                bond.Equals(nextBond) && support.Equals(nextSupport) && grid == nextGrid &&
                oldPalette == palette && lastPole == pole) return false;

            if (!valid || grid != nextGrid)
            {
                grid = nextGrid;
                block.SetVector(Grid, grid);
            }
            if (sendMask) SendMask(block, shape);
            if (!valid || !body.Equals(nextBody)) block.SetVector(Body, nextBody);
            if (!valid || !state.Equals(nextState)) block.SetVector(State, nextState);
            if (!valid || !travel.Equals(clock)) block.SetVector(Travel, clock);
            if (!valid || !bond.Equals(nextBond)) block.SetVector(Bond, nextBond);
            if (!valid || !support.Equals(nextSupport)) block.SetVector(Support, nextSupport);
            if (!valid || oldPalette != palette) block.SetVectorArray(Colors, colors);
            if (!valid || lastPole != pole) block.SetFloat(Pole, (int)pole);
            body = nextBody;
            state = nextState;
            travel = clock;
            bond = nextBond;
            support = nextSupport;
            lastPole = pole;
            valid = true;
            return true;
        }
    }
}
