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
    /// <summary>주인은 키 변화만 전송한다. 호스트가 단독 이동과 연결된 슬라임의 물리를 같은 스텝에서 처리한다.</summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerController : NetworkBehaviour
    {
        // 원본의 입력·점프·스프링은 90 Hz 물리 틱으로 정의되어 있다. 세션 종료 시 프로젝트 설정으로 복귀한다.
        private static float priorStep;
        [Header("상호작용")]
        [Tooltip("F(문·스위치)로 상호작용할 수 있는 거리")]
        [SerializeField] private float interactRadius = 1.3f;
        [Tooltip("상자 쪽으로 걸을 때 밀기 요청을 보내는 간격 (초)")]
        [SerializeField] private float pushInterval = 0.1f;
        [Tooltip("맵 아래로 이만큼 떨어지면 쓰러짐")]
        [SerializeField] private float deathFallDistance = 4f;
        [Tooltip("쓰러진 뒤 재시작 신호가 이 시간 안에 안 오면 다시 움직일 수 있음 (초)")]
        [Min(0.5f)] [SerializeField] private float deadTimeout = 3f;

        /// <summary>목표 문에 들어갔는지 (호스트가 기록). 들어가면 보이지 않고 충돌·자성도 꺼짐</summary>
        public readonly NetworkVariable<bool> InGoal = new NetworkVariable<bool>();
        /// <summary>테스트 플레이어 (호스트가 생성 전에 설정). 호스트의 보조 조작만 허용, 클리어·재시작·접속자 목록에서 제외</summary>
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

        private PlayerMotor motor;
        private readonly PlayerStateMachine machine = new PlayerStateMachine();
        private GroundedState groundedState;
        private AirborneState airborneState;
        private ClimbingState climbingState;
        private DeadState deadState;
        private InGoalState inGoalState;

        // 0은 연결 없음. NetworkObjectId는 0도 유효해서 +1로 저장한다.
        internal readonly NetworkVariable<ulong> BondParent = new NetworkVariable<ulong>();
        internal readonly NetworkVariable<byte> PullFrame = new NetworkVariable<byte>();
        internal readonly NetworkVariable<sbyte> FootShift = new NetworkVariable<sbyte>();
        internal readonly NetworkVariable<bool> Dead = new NetworkVariable<bool>();

        internal Rigidbody2D Body => rb;
        internal MagnetBody Magnet => magnet;
        internal PlayerMotor Motor => motor;
        internal readonly NetworkVariable<sbyte> Rise = new NetworkVariable<sbyte>();
        internal readonly NetworkVariable<uint> RecoilPose = new NetworkVariable<uint>();
        internal readonly NetworkVariable<ulong> JointPose = new NetworkVariable<ulong>();
        internal readonly SlimeShape Shape = new SlimeShape();
        internal Vector2 Field;
        internal Vector2 Target;
        // FixedUpdate(-50) 이후 같은 틱의 변형 검사들이 공유한다. 다음 물리 틱에는 다시 읽는다.
        private bool boundsReady;
        private Bounds contactBounds;
        internal Bounds ContactBounds
        {
            get
            {
                if (!boundsReady)
                {
                    var source = magnet != null ? magnet.MainCollider : col;
                    contactBounds = source != null && source.enabled ? source.bounds : default;
                    boundsReady = IsSpawned;
                }
                return contactBounds;
            }
        }
        private Vector2 raw, tap;
        private int tapX, tapY;
        internal Vector2 Direction { get; private set; }
        internal bool Available => IsSpawned && !Held && !InGoal.Value && !IsDead && rb.simulated;
        internal SlimeGroup Group { get; set; }
        internal readonly SlimeGroup OwnGroup = new SlimeGroup();
        internal SlimeBond Link { get; set; }

        [System.Flags]
        private enum Keys : byte { Left = 1, Right = 2, Up = 4, Down = 8, Jump = 16, Press = 32, Use = 64, Drop = 128 }
        private Keys lastHeld;
        private bool interactPressed;
        private bool dropPressed;
        private float nextPushTime;

        private static readonly Collider2D[] buffer = new Collider2D[16];

        public bool IsGrounded => motor != null && motor.Grounded;
        /// <summary>현재 상태 이름 (호스트, 디버그용)</summary>
        public string StateName => machine.Current != null ? machine.Current.Name : "-";
        /// <summary>쓰러져 재시작을 기다리는 중 (호스트 판정)</summary>
        public bool IsDead => Dead.Value;
        /// <summary>마우스로 끌고 있는 중 (테스트 플레이어, 호스트). 이동 계산을 건너뜀</summary>
        internal bool Held { get; set; }

        internal IPlayerState Grounded => groundedState;
        internal IPlayerState Airborne => airborneState;
        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
            magnet = GetComponent<MagnetBody>();
            netTransform = GetComponent<NetworkTransform>();
            // 기존 프리팹도 NetworkRigidbody2D.OnNetworkSpawn 전에 같은 권한을 사용한다.
            if (netTransform) netTransform.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            renderers = GetComponentsInChildren<Renderer>(true);
            canvases = GetComponentsInChildren<Canvas>(true);

            motor = new PlayerMotor(rb, col, magnet);
            groundedState = new GroundedState(this, motor);
            airborneState = new AirborneState(this, motor);
            climbingState = new ClimbingState(this);
            deadState = new DeadState(this, motor, deadTimeout);
            inGoalState = new InGoalState(motor);
        }

        public override void OnNetworkSpawn()
        {
            if (All.Count == 0)
            {
                priorStep = Time.fixedDeltaTime;
                Time.fixedDeltaTime = PlayerMotor.Tick;
            }
            boundsReady = false;
            All.Add(this);
            // 웹은 마지막 물리 틱의 위치에 그린다. 호스트에서 이전 틱의 보간 위치와 현재 윤곽을 섞지 않는다.
            if (IsServer) rb.interpolation = RigidbodyInterpolation2D.None;
            lastHeld = 0;
            InGoal.OnValueChanged += OnInGoalChanged;
            rb.gravityScale = 0f;
            ApplyPresence(!InGoal.Value);
            if (IsServer) ChangeState(InGoal.Value ? (IPlayerState)inGoalState : airborneState);
        }

        public override void OnNetworkDespawn()
        {
            boundsReady = false;
            SlimeGroup.Forget(this);
            if (All.Remove(this) && All.Count == 0 && priorStep > 0f)
            {
                Time.fixedDeltaTime = priorStep;
                Shader.SetGlobalFloat(SlimeTick, 0);
            }
            InGoal.OnValueChanged -= OnInGoalChanged;
        }

        private void OnInGoalChanged(bool _, bool inGoal) => ApplyPresence(!inGoal);

        /// <summary>목표 문에 들어가면 숨김 (보이기, 충돌, 물리, 자성)</summary>
        private void ApplyPresence(bool present)
        {
            foreach (var r in renderers) if (r) r.enabled = present && r.name != "PoleOutline";
            foreach (var c in canvases) if (c) c.enabled = present;
            if (col) col.enabled = present;
            if (magnet) magnet.enabled = present;
            if (IsServer && rb)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = present;
            }
        }

        internal void ChangeState(IPlayerState next)
        {
            Dead.Value = next == deadState;
            machine.ChangeState(next);
        }

        // =====================================================================
        // 입력 (주인)
        // =====================================================================

        private void Update()
        {
            if (!IsSpawned || !IsOwner || IsTestDummy.Value) return;
            var kb = Keyboard.current;
            Keys held = 0, action = 0;
            if (kb != null && !PlayerAvatar.InputBlocked && !InGoal.Value && !IsDead)
            {
                if (kb.aKey.isPressed) held |= Keys.Left;
                if (kb.dKey.isPressed) held |= Keys.Right;
                if (kb.wKey.isPressed) held |= Keys.Up;
                if (kb.sKey.isPressed) held |= Keys.Down;
                if (kb.spaceKey.isPressed) held |= Keys.Jump;
                if (kb.aKey.wasPressedThisFrame && !kb.dKey.isPressed) held |= Keys.Left;
                if (kb.dKey.wasPressedThisFrame && !kb.aKey.isPressed) held |= Keys.Right;
                if (kb.wKey.wasPressedThisFrame && !kb.sKey.isPressed) held |= Keys.Up;
                if (kb.sKey.wasPressedThisFrame && !kb.wKey.isPressed) held |= Keys.Down;
                if (kb.fKey.isPressed) held |= Keys.Use;
                if (kb.gKey.isPressed) held |= Keys.Drop;
                Keys pressed = held & ~lastHeld;
                if (kb.spaceKey.wasPressedThisFrame || (pressed & Keys.Jump) != 0) action |= Keys.Press;
                if (kb.fKey.wasPressedThisFrame || (pressed & Keys.Use) != 0) action |= Keys.Use;
                if (kb.gKey.wasPressedThisFrame || (pressed & Keys.Drop) != 0) action |= Keys.Drop;
            }
            if (held == lastHeld && action == 0) return;
            lastHeld = held;
            Keys input = (held & ~(Keys.Use | Keys.Drop)) | action;
            if (IsServer) ApplyInput(input);
            else InputRpc(input);
        }

        [Rpc(SendTo.Server)]
        private void InputRpc(Keys keys, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId && !IsTestDummy.Value) ApplyInput(keys);
        }

        internal void SampleTestKeys(Keyboard kb)
        {
            Keys keys = 0;
            if (kb != null && !Held && Available && !PlayerAvatar.InputBlocked)
            {
                if (kb.leftArrowKey.isPressed || kb.leftArrowKey.wasPressedThisFrame) keys |= Keys.Left;
                if (kb.rightArrowKey.isPressed || kb.rightArrowKey.wasPressedThisFrame) keys |= Keys.Right;
                if (kb.upArrowKey.isPressed || kb.upArrowKey.wasPressedThisFrame) keys |= Keys.Up;
                if (kb.downArrowKey.isPressed || kb.downArrowKey.wasPressedThisFrame) keys |= Keys.Down;
                if (kb.upArrowKey.isPressed || kb.rightCtrlKey.isPressed) keys |= Keys.Jump;
                if (kb.upArrowKey.wasPressedThisFrame || kb.rightCtrlKey.wasPressedThisFrame ||
                    (keys & ~lastHeld & Keys.Jump) != 0) keys |= Keys.Press;
            }
            lastHeld = keys;
            ApplyInput(keys);
        }

        // 웹 playPop의 100 ms 사인파와 음량 곡선. 실제로 끊긴 한 접합부만 재생한다.
        private static AudioClip releaseClip;
        private AudioSource releaseSource;

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        internal void PlayReleaseRpc()
        {
            if (!releaseClip)
            {
                const int rate = 48000;
                var samples = new float[rate / 10];
                double angle = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    float t = i / (float)rate;
                    float hz = t < .032f ? 395 * Mathf.Pow(870f / 395, t / .032f) :
                        870 * Mathf.Pow(620f / 870, Mathf.Clamp01((t - .032f) / .056f));
                    float gain = t < .005f ? .055f * t / .005f :
                        .055f * Mathf.Pow(.0001f / .055f, Mathf.Clamp01((t - .005f) / .09f));
                    samples[i] = (float)System.Math.Sin(angle) * gain;
                    angle += 2 * System.Math.PI * hz / rate;
                }
                releaseClip = AudioClip.Create("Slime release", samples.Length, 1, rate, false);
                releaseClip.SetData(samples, 0);
            }
            if (!releaseSource)
            {
                releaseSource = gameObject.AddComponent<AudioSource>();
                releaseSource.playOnAwake = false;
                releaseSource.spatialBlend = 0;
            }
            releaseSource.PlayOneShot(releaseClip);
        }

        private void ApplyInput(Keys keys)
        {
            Vector2 next = new Vector2(((keys & Keys.Right) != 0 ? 1 : 0) - ((keys & Keys.Left) != 0 ? 1 : 0),
                                    ((keys & Keys.Up) != 0 ? 1 : 0) - ((keys & Keys.Down) != 0 ? 1 : 0));
            // 웹의 62 ms 탭 보존. 키를 계속 눌러도 타이머를 다시 채우지 않는다.
            if (next.x != 0 && next.x != raw.x) { tapX = 6; tap.x = next.x; }
            if (next.y != 0 && next.y != raw.y) { tapY = 6; tap.y = next.y; }
            raw = next;
            if (InGoal.Value || IsDead) return;
            if ((keys & Keys.Press) != 0) motor.BufferJump();
            interactPressed |= (keys & Keys.Use) != 0;
            dropPressed |= (keys & Keys.Drop) != 0;
        }

        internal void SampleDirection()
        {
            Direction = new Vector2(tapX > 0 ? tap.x : raw.x, tapY > 0 ? tap.y : raw.y);
            if (tapX > 0) tapX--;
            if (tapY > 0) tapY--;
        }

        internal void HandleActionInput()
        {
            if (interactPressed) TryInteract();
            if (dropPressed) DropKey();
            interactPressed = dropPressed = false;
        }

        private static readonly int SlimeTick = Shader.PropertyToID("_SlimeTick");

        private void FixedUpdate()
        {
            if (!IsSpawned) return;
            // 한 화면에 물리 틱이 두 번 실행되어도 이동과 셰이더는 마지막 완료 시각을 공유한다.
            bool first = All.Count != 0 && ReferenceEquals(All[0], this);
            if (first) Shader.SetGlobalFloat(SlimeTick, Time.fixedTime);
            if (!IsServer)
            {
                // 참가자도 같은 트리의 자력은 외형에 중복 적용하지 않는다.
                boundsReady = false;
                magnet.MotionGroup = VisualRoot();
                return;
            }
            if (!first) return;
            // FixedUpdate 호출 순서와 스폰 순서가 달라도 전원이 같은 스텝의 연결 상태를 쓴다.
            SlimeGroup.Step(All, Time.fixedDeltaTime);
            foreach (var player in All)
            {
                player.boundsReady = false;
                player.ServerStep();
            }
        }

        private PlayerController VisualRoot()
        {
            var node = this;
            // 난입·분리 중 부모가 아직 수신되지 않았거나 이전 틱의 링크가 남은 경우를 제한한다.
            for (int i = 0; i < All.Count && node.BondParent.Value != 0; i++)
            {
                if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(node.BondParent.Value - 1, out var obj) ||
                    !obj.TryGetComponent<PlayerController>(out var parent)) break;
                node = parent;
            }
            return node;
        }

        private void ServerStep()
        {
            if (InGoal.Value) { ChangeState(inGoalState); return; }
            if (!rb.simulated || Held) return;
            machine.Tick();
            if (!InGoal.Value) machine.FixedTick(Time.fixedDeltaTime);
        }

        internal void PrepareMovement()
        {
            if (Group != null) ChangeState(climbingState);
            else if (machine.Current == climbingState || machine.Current == inGoalState) ChangeState(airborneState);
        }

        /// <summary>이동 직후 공통 처리: 상자 밀기, 쓰러짐 판정</summary>
        internal void AfterMove()
        {
            // 이동이 끝난 뒤의 같은 충돌 범위를 상자, 위험물, 외형 접촉 검사에 쓴다.
            Bounds bounds = col.bounds;
            if (!ReferenceEquals(magnet, null) && ReferenceEquals(col, magnet.MainCollider))
            {
                contactBounds = bounds;
                boundsReady = true;
            }
            float deathY = MapContext.Map != null ? MapContext.Map.WorldBounds.yMin - deathFallDistance : -200f;
            bool fell = transform.position.y < deathY;
            bool push = Mathf.Abs(motor.MoveInput) >= .01f && Time.time >= nextPushTime;
            // 상자와 위험물이 모두 멀면 두 검사 영역을 포함하는 조회 한 번으로 끝낸다.
            if (push)
            {
                var size = new Vector2(bounds.size.x + .24f, bounds.size.y * .85f);
                var filter = new ContactFilter2D { useLayerMask = true,
                    layerMask = GameLayers.PropsMask | GameLayers.InteractableMask, useTriggers = true };
                if (Physics2D.OverlapBox(bounds.center, size, 0f, filter, buffer) == 0)
                {
                    if (fell) ChangeState(deadState);
                    return;
                }
                TryPush(bounds);
            }
            if (fell || TouchesHazard(bounds)) ChangeState(deadState);
        }


        private void TryPush(Bounds b)
        {
            float moveInput = motor.MoveInput;
            float dir = Mathf.Sign(moveInput);
            var center = new Vector2(b.center.x + dir * (b.extents.x + 0.06f), b.center.y);
            var size = new Vector2(0.1f, b.size.y * 0.7f);
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.PropsMask, useTriggers = false };
            int n = Physics2D.OverlapBox(center, size, 0f, filter, buffer);
            for (int i = 0; i < n; i++)
            {
                var box = buffer[i].GetComponentInParent<PushableBox>();
                if (box == null || !box.IsSpawned) continue;
                nextPushTime = Time.time + pushInterval;
                box.ServerPush(dir);
                return;
            }
        }

        private static bool TouchesHazard(Bounds b)
        {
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
            if (best is NetworkBehaviour nb && nb.IsSpawned) best.ServerInteract(this);
        }

        private void DropKey()
        {
            foreach (var k in KeyItem.All)
                if (k.IsCarriedBy(this)) { k.ServerDrop(); break; }
        }

        private void LeaveGroup()
        {
            SlimeGroup.Forget(this);
            interactPressed = dropPressed = false;
            DropKey();
        }

        public void ServerEnterGoal()
        {
            if (!IsServer || InGoal.Value) return;
            LeaveGroup();
            InGoal.Value = true;
            ChangeState(inGoalState);
        }

        public void ServerResetTo(Vector2 position)
        {
            if (!IsServer) return;
            LeaveGroup();
            InGoal.Value = false;
            Held = false;
            tapX = tapY = 0;
            Rise.Value = FootShift.Value = 0;
            Shape.Build(0);
            ChangeState(airborneState);
            rb.simulated = true;
            boundsReady = false;
            rb.position = position;
            transform.position = position;
            if (netTransform != null) netTransform.Teleport(position, transform.rotation, transform.localScale);
            motor.ResetMotion();
        }

        internal void ReportDeath()
        {
            SlimeGroup.Forget(this);
            interactPressed = dropPressed = false;
            if (InGameManager.Instance != null)
            {
                if (IsTestDummy.Value) InGameManager.Instance.ServerResetTestPlayer(this);
                else InGameManager.Instance.ServerPlayerDied(OwnerClientId);
            }
            else if (MapEditorPlaytest.Instance != null) MapEditorPlaytest.Instance.ServerResetPlayer(this);
        }
    }
}
