using MagneticMultiGame.Game.Map;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 채널 신호에 따라 움직이는 단단한 오브젝트 (호스트가 움직이고 NetworkTransform 으로 동기화).
    /// - Gate(문): 신호가 켜지면 열림 위치(처음 위치 + 이동량)로, 꺼지면 원래 위치로
    /// - MovingPlatform(발판): 채널 0 이면 계속 왕복, 채널이 있으면 신호가 켜진 동안만 왕복
    /// 위에 탄 플레이어는 PlayerController 가 발판 이동량만큼 함께 옮긴다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class ChannelMover : NetworkBehaviour, IMapObjectProperties
    {
        public enum MoveMode : byte
        {
            /// <summary>신호에 따라 열림/닫힘</summary>
            Gate = 0,
            /// <summary>왕복 (채널 0 이면 항상)</summary>
            PingPong = 1,
        }

        [SerializeField] private MoveMode mode = MoveMode.Gate;
        [Tooltip("연결할 채널 (0 = 연결 안 함)")]
        [Min(0)] [SerializeField] private int channel = 1;
        [Tooltip("처음 위치에서 이동할 거리 (유닛)")]
        [SerializeField] private Vector2 offset = new Vector2(0f, 3f);
        [Tooltip("이동 속도 (유닛/초)")]
        [Min(0.1f)] [SerializeField] private float speed = 3f;
        [Tooltip("Gate: true 면 신호가 꺼졌을 때 열림")]
        [SerializeField] private bool invert;
        [Tooltip("PingPong: 끝에서 멈추는 시간 (초)")]
        [Min(0f)] [SerializeField] private float waitTime = 0.5f;

        private Rigidbody2D rb;
        private Vector2 origin;
        private bool hasOrigin;
        private bool goingOut = true;
        private float waitTimer;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.interpolation = RigidbodyInterpolation2D.None;
        }

        public override void OnNetworkSpawn()
        {
            // 호스트만 물리로 움직이고, 참가자는 NetworkTransform 이 위치를 맞춘다
            if (IsServer) rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            if (!hasOrigin) { origin = rb.position; hasOrigin = true; }

            Vector2 target;
            if (mode == MoveMode.Gate)
            {
                bool open = PuzzleChannels.IsActive(channel) != invert;
                target = open ? origin + offset : origin;
            }
            else
            {
                bool running = channel <= 0 || PuzzleChannels.IsActive(channel);
                if (!running) return;
                if (waitTimer > 0f) { waitTimer -= Time.fixedDeltaTime; return; }
                target = goingOut ? origin + offset : origin;
                if ((rb.position - target).sqrMagnitude < 0.0004f)
                {
                    goingOut = !goingOut;
                    waitTimer = waitTime;
                    return;
                }
            }
            rb.MovePosition(Vector2.MoveTowards(rb.position, target, speed * Time.fixedDeltaTime));
        }

        public void WriteProperties(MapObjectData data)
        {
            data.SetFloat("mover.mode", (float)mode);
            data.SetFloat("mover.channel", channel);
            data.SetFloat("mover.dx", offset.x);
            data.SetFloat("mover.dy", offset.y);
            data.SetFloat("mover.speed", speed);
            data.SetBool("mover.invert", invert);
            data.SetFloat("mover.wait", waitTime);
        }

        public void ReadProperties(MapObjectData data)
        {
            mode = (MoveMode)data.GetInt("mover.mode", (int)mode);
            channel = data.GetInt("mover.channel", channel);
            offset = new Vector2(data.GetFloat("mover.dx", offset.x), data.GetFloat("mover.dy", offset.y));
            speed = Mathf.Max(0.1f, data.GetFloat("mover.speed", speed));
            invert = data.GetBool("mover.invert", invert);
            waitTime = data.GetFloat("mover.wait", waitTime);
            origin = data.position;
            hasOrigin = true;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Vector3 a = Application.isPlaying && hasOrigin ? (Vector3)origin : transform.position;
            Vector3 b = a + (Vector3)offset;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(a, b);
            Gizmos.DrawWireCube(b, transform.lossyScale);
        }
#endif
    }
}
