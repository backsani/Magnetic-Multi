using MagneticMultiGame.Game.Magnet;
using UnityEngine;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 플레이어 이동 계산 (주인 PC 전용, 네트워크와 무관한 일반 클래스).
    /// 상태(Grounded/Airborne)가 같은 규칙으로 입력과 자력을 합칠 수 있도록 물리 처리를 모아 둔다.
    ///
    /// 입력 × 자력 규칙
    /// - 자기장이 셀수록 조작이 묵직해지고(가속 감소) 바닥 마찰이 약해져 자력에 끌려 흘러간다.
    /// - 자력을 거슬러 키를 누르고 있으면 버티는 힘이 점점 커진다 (escapeBoost 까지). 순간적으로는 밀려도 꾹 누르면 빠져나올 수 있다.
    /// - 입력 중인 가로축은 MagnetBody 흔들림 억제를 줄여, 끈적하지만 움직일 수 있게 한다.
    /// - 위쪽 자력이 중력을 받쳐 주면 '부양' 으로 보고 낙하 추가 중력을 끈다 (떠 있을 때 덜컹거림 방지).
    /// - 가로 속도는 moveSpeed × magnetSpeedMultiplier 로 제한 (자력에 튕겨 나가는 것 방지).
    /// - 서로 당기는 플레이어에게 옆으로 붙어 그쪽으로 누르면 밀지 않고 몸을 타고 올라간다 (ClimbingState).
    /// </summary>
    public sealed class PlayerMotor
    {
        public sealed class Settings
        {
            public float moveSpeed = 7f;
            public float groundAcceleration = 80f;
            public float groundDeceleration = 60f;
            public float airAcceleration = 45f;
            public float airDeceleration = 10f;

            public float jumpVelocity = 13.5f;
            public float gravityScale = 3.2f;
            public float fallGravityMultiplier = 1.4f;
            public float maxFallSpeed = 22f;
            public float coyoteTime = 0.1f;
            public float jumpBufferTime = 0.12f;
            public float jumpCutMultiplier = 0.5f;

            public float magnetGrip = 60f;
            public float minMagnetControl = 0.5f;
            public float escapeBoost = 2.2f;
            public float escapeRampTime = 1f;
            public float inputStabilizationX = 0.35f;
            public float magnetSpeedMultiplier = 1.5f;
            public float hoverSupportRatio = 0.6f;

            public float climbSpeed = 4f;
        }

        private const float GroundProbeDepth = 0.1f;
        private const float RideSkin = 0.01f;
        private const float ClimbContactDistance = 0.05f; // 이 거리 이내면 맞닿은 것으로 봄
        private const float ClimbTopMargin = 0.05f;       // 발바닥이 상대 머리 - 이 값보다 높으면 다 오른 것
        private const float ClimbMinAhead = 0.05f;        // 상대 중심이 입력 방향으로 이만큼은 앞에 있어야 함 (거의 위에 있으면 오르기 끝)
        private const float ClimbHugSpeed = 1.5f;         // 오르는 동안 상대 쪽으로 붙는 가로 속도 (밀지 않을 만큼 약하게)

        private readonly Rigidbody2D rb;
        private readonly Collider2D col;
        private readonly MagnetBody magnet;
        private readonly Settings s;

        private static readonly Collider2D[] overlapBuffer = new Collider2D[16];
        private static readonly RaycastHit2D[] castBuffer = new RaycastHit2D[8];
        private static readonly Collider2D[] climbBuffer = new Collider2D[8];

        private float jumpBufferTimer;
        private float coyoteTimer;
        private bool ascendingFromJump;
        private Transform groundTransform;
        private Vector2 groundLastPos;
        private RigidbodyConstraints2D savedConstraints;
        private bool frozen;

        public PlayerMotor(Rigidbody2D rb, Collider2D col, MagnetBody magnet, Settings settings)
        {
            this.rb = rb;
            this.col = col;
            this.magnet = magnet;
            s = settings;
        }

        /// <summary>좌우 입력 (-1 ~ 1)</summary>
        public float MoveInput { get; set; }
        /// <summary>점프 키를 누르고 있는지 (짧게 누르면 낮은 점프)</summary>
        public bool JumpHeld { get; set; }

        public bool Grounded { get; private set; }
        /// <summary>위쪽 자력이 중력을 받쳐 떠 있는 중</summary>
        public bool MagnetSupported { get; private set; }
        /// <summary>자기장 가속도 (힘 / 질량, 직전 물리 스텝 기준)</summary>
        public Vector2 MagnetAccel { get; private set; }
        /// <summary>자력을 거슬러 버틴 정도 (0 ~ 1)</summary>
        public float EscapeEffort { get; private set; }
        public bool AscendingFromJump => ascendingFromJump;

        public void BufferJump() => jumpBufferTimer = s.jumpBufferTime;

        /// <summary>물리 스텝 시작: 자기장 읽기, 발밑 확인, 밟은 물체 따라 이동, 타이머</summary>
        public void BeginStep(float dt)
        {
            Vector2 field = magnet != null && magnet.enabled ? magnet.FieldForce : Vector2.zero;
            MagnetAccel = rb.mass > 0f ? field / rb.mass : field;
            float gravity = Mathf.Abs(Physics2D.gravity.y) * s.gravityScale;
            MagnetSupported = MagnetAccel.y >= gravity * s.hoverSupportRatio;

            ProbeGround();
            if (Grounded) coyoteTimer = s.coyoteTime;
            else coyoteTimer -= dt;
            jumpBufferTimer -= dt;
            if (Grounded || rb.linearVelocity.y <= 0f) ascendingFromJump = false;
        }

        /// <summary>버퍼된 점프 + (발판 위 또는 코요테 시간) 이면 점프. 키를 이미 뗐으면 바로 낮은 점프</summary>
        public bool TryConsumeJump()
        {
            if (jumpBufferTimer <= 0f || coyoteTimer <= 0f) return false;
            Vector2 v = rb.linearVelocity;
            v.y = JumpHeld ? s.jumpVelocity : s.jumpVelocity * s.jumpCutMultiplier;
            rb.linearVelocity = v;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            Grounded = false;
            ascendingFromJump = JumpHeld;
            return true;
        }

        /// <summary>가로 이동: 입력 목표 속도로 가속하되 자기장 세기에 따라 조작력·마찰이 달라진다</summary>
        public void ApplyHorizontal(float dt, float acceleration, float deceleration)
        {
            Vector2 v = rb.linearVelocity;
            float fieldX = MagnetAccel.x;
            float strength = Mathf.Abs(fieldX);
            // 자기장이 셀수록 1 → 0 (조작이 묵직해지고 마찰이 약해짐)
            float grip = 1f / (1f + strength / Mathf.Max(0.01f, s.magnetGrip));

            if (Mathf.Abs(MoveInput) > 0.01f)
            {
                bool against = MoveInput * fieldX < 0f && strength > 1f;
                EscapeEffort = against ? Mathf.Min(1f, EscapeEffort + dt / Mathf.Max(0.01f, s.escapeRampTime)) : 0f;

                float baseAccel = acceleration * Mathf.Lerp(s.minMagnetControl, 1f, grip);
                float accel = Mathf.Lerp(baseAccel, acceleration * s.escapeBoost, EscapeEffort);
                v.x = Mathf.MoveTowards(v.x, MoveInput * s.moveSpeed, accel * dt);
                SetStabilization(s.inputStabilizationX);
            }
            else
            {
                EscapeEffort = 0f;
                v.x = Mathf.MoveTowards(v.x, 0f, deceleration * grip * dt);
                SetStabilization(1f);
            }

            // 이 스텝 물리에서 자력이 더할 속도까지 감안해 제한
            float cap = s.moveSpeed * s.magnetSpeedMultiplier;
            float magnetDelta = fieldX * dt;
            v.x = Mathf.Clamp(v.x, -cap - Mathf.Min(0f, magnetDelta), cap - Mathf.Max(0f, magnetDelta));
            rb.linearVelocity = v;
        }

        /// <summary>세로: 낮은 점프, 낙하 중력, 최대 낙하 속도. 자력 부양 중에는 낙하 추가 중력 없음</summary>
        public void ApplyVertical(bool airborne)
        {
            Vector2 v = rb.linearVelocity;
            if (ascendingFromJump && !JumpHeld && v.y > 0f)
            {
                v.y *= s.jumpCutMultiplier;
                ascendingFromJump = false;
            }

            bool extraFallGravity = airborne && v.y < 0f && !MagnetSupported;
            rb.gravityScale = extraFallGravity ? s.gravityScale * s.fallGravityMultiplier : s.gravityScale;
            if (v.y < -s.maxFallSpeed) v.y = -s.maxFallSpeed;
            rb.linearVelocity = v;
        }

        /// <summary>
        /// 오를 수 있는지: 입력 방향 옆에 맞닿은 다른 플레이어가 있고, 서로 당기는 중이며, 아직 그 머리보다 아래.
        /// 중립·같은 극이면 false (기존처럼 밀어냄)
        /// </summary>
        public bool CanClimb() => FindClimbTarget(out _);

        /// <summary>
        /// 오르기: 중력 없이 climbSpeed 로 올라가며 상대 쪽으로 약하게 붙는다 (밀어내지 않음).
        /// 정수리를 넘으면 타원 곡면을 따라 위로 넘어간다. 오를 대상이 없으면 false (아무것도 바꾸지 않음)
        /// </summary>
        public bool ApplyClimb()
        {
            if (!FindClimbTarget(out float dir)) return false;
            rb.gravityScale = 0f;
            rb.linearVelocity = new Vector2(dir * ClimbHugSpeed, s.climbSpeed);
            ascendingFromJump = false;
            EscapeEffort = 0f;
            SetStabilization(s.inputStabilizationX);
            return true;
        }

        /// <summary>오르기를 마칠 때 중력 복구</summary>
        public void EndClimb() => rb.gravityScale = s.gravityScale;

        private bool FindClimbTarget(out float dir)
        {
            dir = Mathf.Sign(MoveInput);
            if (Mathf.Abs(MoveInput) < 0.01f || magnet == null || !magnet.enabled || magnet.IsNeutral || !col.enabled) return false;

            Bounds b = col.bounds;
            // 입력 방향 반쪽 + 여유: 오르는 도중 상대가 대각선 아래로 내려가도 후보에 남도록
            var center = new Vector2(b.center.x + dir * b.extents.x, b.center.y);
            var size = new Vector2(b.size.x + ClimbContactDistance * 2f, b.size.y + ClimbContactDistance * 2f);
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.PlayerMask, useTriggers = false };
            int n = Physics2D.OverlapBox(center, size, 0f, filter, climbBuffer);

            for (int i = 0; i < n; i++)
            {
                Collider2D c = climbBuffer[i];
                if (c == col || c.attachedRigidbody == rb) continue;
                var other = c.GetComponentInParent<MagnetBody>();
                if (other == null || other == magnet) continue;

                Bounds ob = c.bounds;
                if (b.min.y >= ob.max.y - ClimbTopMargin) continue;              // 이미 다 오름
                Vector2 toOther = ob.center - b.center;
                if (toOther.x * dir < ClimbMinAhead) continue;                    // 입력 방향에 없음

                ColliderDistance2D d = Physics2D.Distance(col, c);
                if (!d.isValid || d.distance > ClimbContactDistance) continue;     // 맞닿지 않음

                if (!magnet.TryGetForceFrom(other, out Vector2 f, out _)) continue;
                if (Vector2.Dot(f, toOther) <= 0f) continue;                      // 당기는 중이 아님
                return true;
            }
            return false;
        }

        /// <summary>순간이동 직후 상태 초기화 (스폰·재시작)</summary>
        public void ResetMotion()
        {
            rb.linearVelocity = Vector2.zero;
            rb.gravityScale = s.gravityScale;
            groundTransform = null;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            ascendingFromJump = false;
            EscapeEffort = 0f;
            SetStabilization(1f);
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
            EscapeEffort = 0f;
            SetStabilization(1f);
        }

        private void SetStabilization(float x)
        {
            if (magnet != null) magnet.StabilizationScale = new Vector2(x, 1f);
        }

        /// <summary>발밑 확인 + 밟고 있는 물체가 움직인 만큼 함께 이동 (벽에 막히면 막힌 곳까지만)</summary>
        private void ProbeGround()
        {
            Bounds b = col.bounds;
            var center = new Vector2(b.center.x, b.min.y - GroundProbeDepth * 0.5f);
            var size = new Vector2(b.size.x * 0.9f, GroundProbeDepth);
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.StandableMask, useTriggers = false };
            int n = Physics2D.OverlapBox(center, size, 0f, filter, overlapBuffer);

            Transform ground = null;
            for (int i = 0; i < n; i++)
            {
                Collider2D c = overlapBuffer[i];
                if (c == col || c.attachedRigidbody == rb) continue;
                ground = c.attachedRigidbody != null ? c.attachedRigidbody.transform : c.transform;
                break;
            }
            Grounded = ground != null && rb.linearVelocity.y <= 0.5f;

            if (ground != null && ground == groundTransform)
            {
                Vector2 delta = (Vector2)ground.position - groundLastPos;
                if (delta.sqrMagnitude > 1e-8f && delta.sqrMagnitude < 1f) Ride(delta, ground);
            }
            groundTransform = ground;
            if (ground != null) groundLastPos = ground.position;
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
            if (allowed > 0f) rb.position += dir * allowed;
        }
    }
}
