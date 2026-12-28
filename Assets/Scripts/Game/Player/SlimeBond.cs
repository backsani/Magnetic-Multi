using MagneticMultiGame.Game.Magnet;
using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>회전을 고정한 두 Rigidbody의 연결점. 트리의 방향이 바뀌어도 실제 조인트는 유지한다.</summary>
    internal sealed class SlimeBond
    {
        internal readonly PlayerController A, B;
        private readonly HingeJoint2D joint;
        internal SlimeOrbit Orbit;
        private float oldAngle;
        private uint poseA, poseB, placedA, placedB;
        private int versionA, versionB, degrees;
        private Vector2 offset;
        internal Vector2 CorePull { get; private set; }
        // 웹과 같이 배정밀도로 진행률을 누적한 뒤 표시할 때만 40프레임으로 내린다.
        private double pull;
        internal float Pull => (float)pull;
        internal byte PullFrame => pull == 0 ? (byte)0 : (byte)(1 + Mathf.Min(39, (int)(pull * 40)));

        internal SlimeBond(PlayerController a, PlayerController b)
        {
            A = a;
            B = b;
            Vector2 delta = b.Body.position - a.Body.position;
            Orbit = new SlimeOrbit(delta);
            joint = b.gameObject.AddComponent<HingeJoint2D>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = a.Body;
            joint.enableCollision = false;
            joint.anchor = Vector2.zero;
            joint.connectedAnchor = delta;
        }

        internal PlayerController Other(PlayerController p) => ReferenceEquals(p, A) ? B : A;

        internal static bool Opposite(PlayerController a, PlayerController b) =>
            a.Available && b.Available && !a.Magnet.IsNeutral &&
            a.Magnet.Pole == MagnetBody.Opposite(b.Magnet.Pole);

        internal bool Valid => joint && Opposite(A, B);

        internal void Remove()
        {
            if (!joint) return;
            joint.enabled = false;
            Object.Destroy(joint);
        }

        internal void Advance(float dt, bool pulling, Vector2 command, bool grounded)
        {
            pull = pulling ? System.Math.Min(1, pull + (1d / PlayerMotor.TicksPerSecond) / .8) : 0;
            oldAngle = Orbit.Angle;
            if (B.Field.sqrMagnitude == 0)
            {
                Orbit.Step(command, Pull, dt, 0, 0);
                return;
            }
            Vector2 r = (B.Body.position - A.Body.position) * PlayerMotor.Pixels;
            float torque = r.y * B.Field.x - r.x * B.Field.y;
            bool planted = grounded && Mathf.Abs(r.y) < 11 && command.y == 0;
            float turn = planted || Mathf.Abs(torque) < 720 ? 0 : Mathf.Clamp(torque / 13200, -1.65f, 1.65f);
            float normal = Mathf.Cos(oldAngle) * B.Field.x - Mathf.Sin(oldAngle) * B.Field.y;
            Orbit.Step(command, Pull, dt, command == Vector2.zero ? turn : turn * .16f,
                Mathf.Clamp(-normal / 3200, -.24f, .18f));
        }

        internal void AddFaces(int rise, bool blocked)
        {
            if (blocked) Orbit.Stop(oldAngle);
            Orbit.Poses(rise, out poseA, out poseB);
            A.Shape.Add(poseA);
            B.Shape.Add(poseB);
        }

        internal ulong Packed(PlayerController child) => child == A
            ? (ulong)poseB << 32 | poseA : (ulong)poseA << 32 | poseB;

        internal Vector2 Offset(PlayerController child)
        {
            int d = SlimeShape.Round(Orbit.Angle * Mathf.Rad2Deg);
            if (versionA != A.Shape.Version || versionB != B.Shape.Version || degrees != d)
            {
                versionA = A.Shape.Version;
                versionB = B.Shape.Version;
                degrees = d;
                offset = A.Shape.Offset(B.Shape, d);
                // 연결된 두 몸은 속도가 같으므로 중심 방향은 접합 위치가 바뀔 때만 달라진다.
                CorePull = new Vector2(offset.x, -offset.y).normalized * .83f;
            }
            return child == B ? offset : -offset;
        }

        // 두 방향이 모두 막히면 직전에 실제로 배치한 접촉면을 다시 사용한다.
        internal void RestoreFaces()
        {
            poseA = placedA;
            poseB = placedB;
            A.Shape.Add(poseA);
            B.Shape.Add(poseB);
        }

        internal void Anchor()
        {
            placedA = poseA;
            placedB = poseB;
            Vector2 delta = B.Body.position - A.Body.position;
            if ((delta - joint.connectedAnchor).sqrMagnitude > 1e-8f) joint.connectedAnchor = delta;
        }
    }
}
