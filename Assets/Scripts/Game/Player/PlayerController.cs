using System.Collections.Generic;
using MagneticMultiGame.Game.InGame;
using MagneticMultiGame.Game.Magnet;
using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Puzzle;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 플랫포머 조작 (주인 PC 에서 계산, NetworkTransform 으로 동기화).
    /// A/D 이동, Space 점프 (코요테 타임·점프 버퍼·짧게 누르면 낮은 점프), W 문 입장·스위치, S 열쇠 내려놓기.
    /// Q/E 극 선택(N·S·중립)은 PlayerMagnet 이 담당. 자성 힘은 MagnetBody 가 Rigidbody 에 더한다.
    ///
    /// 상태 패턴 (주인 PC 전용, 동기화 없음): Grounded / Airborne / Dead / InGoal.
    /// 이동 계산은 PlayerMotor (입력 × 자력 규칙), 이 클래스는 입력 수집·상태 전환·네트워크 요청을 맡는다.
    ///
    /// - 다른 플레이어·상자·발판 위에 서면 그 물체가 움직인 만큼 함께 이동 (협동 탑 쌓기)
    /// - 상자 쪽으로 걸으면 호스트에 밀기 요청 (상자는 호스트가 계산)
    /// - 가시에 닿거나 맵 아래로 떨어지면 호스트에 알림 → 스테이지 전체 재시작
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerController : NetworkBehaviour
    {
        [Header("이동")]
        [Tooltip("좌우 최고 이동 속도 (유닛/초)")]
        [SerializeField] private float moveSpeed = 7f;
        [Tooltip("땅에서 키를 누를 때 최고 속도까지 붙는 가속도. 클수록 빠르게 출발")]
        [SerializeField] private float groundAcceleration = 80f;
        [Tooltip("땅에서 키를 뗐을 때 멈추는 감속도. 클수록 빨리 멈춤 (미끄러짐 감소)")]
        [SerializeField] private float groundDeceleration = 60f;
        [Tooltip("공중에서 키를 누를 때 가속도. 작을수록 공중 방향 전환이 둔함")]
        [SerializeField] private float airAcceleration = 45f;
        [Tooltip("공중에서 키를 뗐을 때 감속도. 작을수록 점프 관성이 오래 남음")]
        [SerializeField] private float airDeceleration = 10f;

        [Header("점프")]
        [Tooltip("점프 순간 위쪽 속도. 클수록 높이 뜀 (높이는 중력 배율과 함께 결정)")]
        [SerializeField] private float jumpVelocity = 13.5f;
        [Tooltip("기본 중력 배율 (Rigidbody2D.gravityScale). 클수록 묵직하고 빨리 떨어짐")]
        [SerializeField] private float gravityScale = 3.2f;
        [Tooltip("떨어질 때 중력 배율 (높을수록 빨리 떨어짐)")]
        [SerializeField] private float fallGravityMultiplier = 1.4f;
        [Tooltip("낙하 최고 속도 (유닛/초)")]
        [SerializeField] private float maxFallSpeed = 22f;
        [Tooltip("발판에서 떨어진 직후에도 점프할 수 있는 시간 (초)")]
        [SerializeField] private float coyoteTime = 0.1f;
        [Tooltip("착지 직전에 누른 점프를 기억하는 시간 (초)")]
        [SerializeField] private float jumpBufferTime = 0.12f;
        [Tooltip("점프 키를 일찍 떼면 상승 속도에 곱함 (낮은 점프)")]
        [Range(0f, 1f)] [SerializeField] private float jumpCutMultiplier = 0.5f;

        [Header("자성 상호작용")]
        [Tooltip("이 세기(가속도)의 자기장에서 조작력·마찰이 절반 정도로 줄어듦. 작을수록 자기장 안에서 더 끈적함")]
        [Min(0.01f)] [SerializeField] private float magnetGrip = 60f;
        [Tooltip("자기장이 아무리 세도 남는 조작력 비율")]
        [Range(0f, 1f)] [SerializeField] private float minMagnetControl = 0.5f;
        [Tooltip("자력을 거슬러 키를 계속 누르면 가속이 이 배율까지 커짐 (꾹 눌러 빠져나오기)")]
        [Min(1f)] [SerializeField] private float escapeBoost = 2.2f;
        [Tooltip("버티는 힘이 최대가 되기까지 걸리는 시간 (초)")]
        [Min(0.01f)] [SerializeField] private float escapeRampTime = 1f;
        [Tooltip("이동 키를 누르는 동안 가로 흔들림 억제 배율 (MagnetBody). 낮을수록 덜 끈적함")]
        [Range(0f, 1f)] [SerializeField] private float inputStabilizationX = 0.35f;
        [Tooltip("가로 최고 속도 = 이동 속도 × 이 값 (자력에 튕겨 나가는 것 방지)")]
        [Min(1f)] [SerializeField] private float magnetSpeedMultiplier = 1.5f;
        [Tooltip("위쪽 자력이 중력의 이 비율 이상이면 '부양' (낙하 추가 중력 없음)")]
        [Range(0f, 2f)] [SerializeField] private float hoverSupportRatio = 0.6f;
        [Tooltip("서로 당기는 플레이어에게 붙어 그쪽으로 누를 때 몸을 타고 오르는 속도 (유닛/초)")]
        [Min(0f)] [SerializeField] private float climbSpeed = 4f;

        [Header("상호작용")]
        [Tooltip("W(문·스위치)로 상호작용할 수 있는 거리")]
        [SerializeField] private float interactRadius = 1.3f;
        [Tooltip("상자 쪽으로 걸을 때 밀기 요청을 보내는 간격 (초)")]
        [SerializeField] private float pushInterval = 0.1f;
        [Tooltip("맵 아래로 이만큼 떨어지면 쓰러짐")]
        [SerializeField] private float deathFallDistance = 4f;
        [Tooltip("쓰러진 뒤 재시작 신호가 이 시간 안에 안 오면 다시 움직일 수 있음 (초)")]
        [Min(0.5f)] [SerializeField] private float deadTimeout = 3f;

        /// <summary>목표 문에 들어갔는지 (호스트가 기록). 들어가면 보이지 않고 충돌·자성도 꺼짐</summary>
        public readonly NetworkVariable<bool> InGoal = new NetworkVariable<bool>();
        /// <summary>테스트 플레이어 (호스트가 생성 전에 설정). 키보드 입력 무시, 클리어·재시작·접속자 목록에서 제외</summary>
        public readonly NetworkVariable<bool> IsTestDummy = new NetworkVariable<bool>();

        public static readonly List<PlayerController> All = new List<PlayerController>();

        public static PlayerController Find(ulong clientId)
        {
            foreach (var p in All) if (p != null && !p.IsTestDummy.Value && p.OwnerClientId == clientId) return p;
            return null;
        }

        public static bool IsCarryingKey(PlayerController player)
        {
            foreach (var k in KeyItem.All) if (k.IsCarriedBy(player)) return true;
            return false;
        }

        private Rigidbody2D rb;
        private Collider2D col;
        private MagnetBody magnet;
        private NetworkTransform netTransform;
        private Renderer[] renderers;
        private Canvas[] canvases;

        private readonly PlayerMotor.Settings motorSettings = new PlayerMotor.Settings();
        private PlayerMotor motor;
        private readonly PlayerStateMachine machine = new PlayerStateMachine();
        private GroundedState groundedState;
        private AirborneState airborneState;
        private ClimbingState climbingState;
        private DeadState deadState;
        private InGoalState inGoalState;

        private bool interactPressed;
        private bool dropPressed;
        private float nextPushTime;

        private static readonly Collider2D[] buffer = new Collider2D[16];

        public bool IsGrounded => motor != null && motor.Grounded;
        /// <summary>현재 상태 이름 (주인 PC, 디버그용)</summary>
        public string StateName => machine.Current != null ? machine.Current.Name : "-";
        /// <summary>쓰러져 재시작을 기다리는 중 (주인 PC 기준)</summary>
        public bool IsDead => machine.Current == deadState;
        /// <summary>마우스로 끌고 있는 중 (테스트 플레이어, 호스트). 이동 계산을 건너뜀</summary>
        internal bool Held { get; set; }

        internal IPlayerState Grounded => groundedState;
        internal IPlayerState Airborne => airborneState;
        internal IPlayerState Climbing => climbingState;
        internal float GroundAcceleration => groundAcceleration;
        internal float GroundDeceleration => groundDeceleration;
        internal float AirAcceleration => airAcceleration;
        internal float AirDeceleration => airDeceleration;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
            magnet = GetComponent<MagnetBody>();
            netTransform = GetComponent<NetworkTransform>();
            renderers = GetComponentsInChildren<Renderer>(true);
            canvases = GetComponentsInChildren<Canvas>(true);

            CopyMotorSettings();
            motor = new PlayerMotor(rb, col, magnet, motorSettings);
            groundedState = new GroundedState(this, motor);
            airborneState = new AirborneState(this, motor);
            climbingState = new ClimbingState(this, motor);
            deadState = new DeadState(this, motor, deadTimeout);
            inGoalState = new InGoalState(motor);
        }

        private void OnValidate() => CopyMotorSettings();

        private void CopyMotorSettings()
        {
            var s = motorSettings;
            s.moveSpeed = moveSpeed;
            s.groundAcceleration = groundAcceleration;
            s.groundDeceleration = groundDeceleration;
            s.airAcceleration = airAcceleration;
            s.airDeceleration = airDeceleration;
            s.jumpVelocity = jumpVelocity;
            s.gravityScale = gravityScale;
            s.fallGravityMultiplier = fallGravityMultiplier;
            s.maxFallSpeed = maxFallSpeed;
            s.coyoteTime = coyoteTime;
            s.jumpBufferTime = jumpBufferTime;
            s.jumpCutMultiplier = jumpCutMultiplier;
            s.magnetGrip = magnetGrip;
            s.minMagnetControl = minMagnetControl;
            s.escapeBoost = escapeBoost;
            s.escapeRampTime = escapeRampTime;
            s.inputStabilizationX = inputStabilizationX;
            s.magnetSpeedMultiplier = magnetSpeedMultiplier;
            s.hoverSupportRatio = hoverSupportRatio;
            s.climbSpeed = climbSpeed;
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            InGoal.OnValueChanged += OnInGoalChanged;
            rb.gravityScale = gravityScale;
            ApplyPresence(!InGoal.Value);
            if (IsOwner) ChangeState(InGoal.Value ? (IPlayerState)inGoalState : airborneState);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            InGoal.OnValueChanged -= OnInGoalChanged;
        }

        private void OnInGoalChanged(bool _, bool inGoal) => ApplyPresence(!inGoal);

        /// <summary>목표 문에 들어가면 숨김 (보이기, 충돌, 물리, 자성)</summary>
        private void ApplyPresence(bool present)
        {
            foreach (var r in renderers) if (r) r.enabled = present;
            foreach (var c in canvases) if (c) c.enabled = present;
            if (col) col.enabled = present;
            if (magnet) magnet.enabled = present;
            if (IsOwner && rb)
            {
                rb.simulated = present;
                rb.linearVelocity = Vector2.zero;
            }
        }

        internal void ChangeState(IPlayerState next) => machine.ChangeState(next);

        // =====================================================================
        // 입력 (주인)
        // =====================================================================

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            var kb = Keyboard.current;
            bool blocked = kb == null || PlayerAvatar.InputBlocked || InGoal.Value || IsTestDummy.Value;

            float move = 0f;
            interactPressed = false;
            dropPressed = false;
            if (!blocked)
            {
                if (kb.aKey.isPressed) move -= 1f;
                if (kb.dKey.isPressed) move += 1f;
                if (kb.spaceKey.wasPressedThisFrame) motor.BufferJump();
                interactPressed = kb.wKey.wasPressedThisFrame;
                dropPressed = kb.sKey.wasPressedThisFrame;
            }
            motor.MoveInput = move;
            motor.JumpHeld = !blocked && kb.spaceKey.isPressed;

            machine.Tick();
        }

        /// <summary>W 상호작용, S 열쇠 내려놓기 (조작 가능한 상태에서 호출)</summary>
        internal void HandleActionInput()
        {
            if (interactPressed) TryInteract();
            if (dropPressed && IsCarryingKey(this)) DropKeyRpc();
            interactPressed = false;
            dropPressed = false;
        }

        // =====================================================================
        // 물리 (주인)
        // =====================================================================

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner) return;
            if (InGoal.Value) { ChangeState(inGoalState); return; }
            if (machine.Current == inGoalState) ChangeState(airborneState);
            if (!rb.simulated || Held) return;
            machine.FixedTick(Time.fixedDeltaTime);
        }

        /// <summary>이동 직후 공통 처리: 상자 밀기, 쓰러짐 판정</summary>
        internal void AfterMove()
        {
            TryPush();
            if (CheckDeath()) ChangeState(deadState);
        }

        internal void ReportDeath() => ReportDeathRpc();

        private void TryPush()
        {
            float moveInput = motor.MoveInput;
            if (Mathf.Abs(moveInput) < 0.01f || Time.time < nextPushTime) return;
            float dir = Mathf.Sign(moveInput);
            Bounds b = col.bounds;
            var center = new Vector2(b.center.x + dir * (b.extents.x + 0.06f), b.center.y);
            var size = new Vector2(0.1f, b.size.y * 0.7f);
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.PropsMask, useTriggers = false };
            int n = Physics2D.OverlapBox(center, size, 0f, filter, buffer);
            for (int i = 0; i < n; i++)
            {
                var box = buffer[i].GetComponentInParent<PushableBox>();
                if (box == null || !box.IsSpawned) continue;
                nextPushTime = Time.time + pushInterval;
                if (IsServer) box.ServerPush(dir);
                else PushRpc(box.NetworkObject, (sbyte)dir);
                return;
            }
        }

        private bool CheckDeath()
        {
            float deathY = MapContext.Map != null ? MapContext.Map.WorldBounds.yMin - deathFallDistance : -200f;
            if (transform.position.y < deathY) return true;

            Bounds b = col.bounds;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.InteractableMask, useTriggers = true };
            int n = Physics2D.OverlapBox(b.center, b.size * 0.85f, 0f, filter, buffer);
            for (int i = 0; i < n; i++)
                if (buffer[i].GetComponentInParent<Hazard>() != null) return true;
            return false;
        }

        private void TryInteract()
        {
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.InteractableMask, useTriggers = true };
            int n = Physics2D.OverlapCircle(transform.position, interactRadius, filter, buffer);
            IInteractable best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var target = buffer[i].GetComponentInParent<IInteractable>();
                if (target == null || !target.CanInteract(this)) continue;
                float d = Vector2.Distance(buffer[i].transform.position, transform.position);
                if (d < bestDist) { bestDist = d; best = target; }
            }
            if (best == null || !(best is NetworkBehaviour nb) || !nb.IsSpawned) return;
            if (IsServer) best.ServerInteract(this);
            else InteractRpc(nb.NetworkObject);
        }

        // =====================================================================
        // 호스트 → 주인
        // =====================================================================

        /// <summary>호스트: 스폰 지점으로 되돌림 (스테이지 시작·재시작)</summary>
        public void ServerResetTo(Vector2 position)
        {
            if (!IsServer) return;
            foreach (var k in KeyItem.All) if (k.IsCarriedBy(this)) k.ServerDrop();
            InGoal.Value = false;
            ResetToRpc(position);
        }

        /// <summary>호스트: 목표 문에 들어감</summary>
        public void ServerEnterGoal()
        {
            if (!IsServer || InGoal.Value) return;
            foreach (var k in KeyItem.All) if (k.IsCarriedBy(this)) k.ServerDrop();
            InGoal.Value = true;
        }

        [Rpc(SendTo.Owner)]
        private void ResetToRpc(Vector2 position)
        {
            ChangeState(airborneState); // 쓰러짐 상태였다면 고정 해제
            rb.simulated = true;
            rb.position = position;
            transform.position = position;
            if (netTransform != null) netTransform.Teleport(position, transform.rotation, transform.localScale);
            motor.ResetMotion();
        }

        // =====================================================================
        // 주인 → 호스트 (보낸 사람이 이 캐릭터의 주인인지 확인)
        // =====================================================================

        [Rpc(SendTo.Server)]
        private void InteractRpc(NetworkObjectReference target, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || InGoal.Value) return;
            if (!target.TryGet(out NetworkObject obj)) return;
            var interactable = obj.GetComponentInChildren<IInteractable>();
            if (interactable != null && interactable.CanInteract(this)) interactable.ServerInteract(this);
        }

        [Rpc(SendTo.Server)]
        private void DropKeyRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            foreach (var k in KeyItem.All) if (k.IsCarriedBy(this)) { k.ServerDrop(); break; }
        }

        [Rpc(SendTo.Server)]
        private void PushRpc(NetworkObjectReference boxRef, sbyte dir, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            if (!boxRef.TryGet(out NetworkObject obj)) return;
            var box = obj.GetComponent<PushableBox>();
            if (box != null && Vector2.Distance(obj.transform.position, transform.position) < 3f) box.ServerPush(dir);
        }

        [Rpc(SendTo.Server)]
        private void ReportDeathRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            if (InGameManager.Instance != null)
            {
                if (IsTestDummy.Value) InGameManager.Instance.ServerResetTestPlayer(this);
                else InGameManager.Instance.ServerPlayerDied(OwnerClientId);
            }
            else if (MapEditorPlaytest.Instance != null) MapEditorPlaytest.Instance.ServerResetPlayer(this);
        }
    }
}
