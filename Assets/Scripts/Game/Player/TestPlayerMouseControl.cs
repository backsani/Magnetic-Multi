using MagneticMultiGame.Game.InGame;
using MagneticMultiGame.Game.Magnet;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 테스트 플레이어 마우스 조작 (호스트 전용, InGameManager 가 생성 시 붙임).
    /// - 좌클릭 드래그: 마우스 쪽으로 속도를 줘서 끌고 감 (벽은 통과하지 않음). 놓으면 다시 물리 영향
    /// - 우클릭: 극 N → S → 중립 → N
    /// 테스트 플레이어는 호스트 소유라 Rigidbody·극을 여기서 바로 바꾸면 NetworkTransform·NetworkVariable 로 동기화된다.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class TestPlayerMouseControl : MonoBehaviour
    {
        [Tooltip("클릭 판정 여유 (월드 단위)")]
        [SerializeField] private float pickPadding = 0.2f;
        [Tooltip("마우스를 따라가는 세기 (1초에 남은 거리의 몇 배 속도)")]
        [SerializeField] private float followGain = 15f;
        [SerializeField] private float maxDragSpeed = 25f;
        [Tooltip("놓을 때 남기는 최대 속도")]
        [SerializeField] private float releaseSpeed = 8f;

        internal bool UseArrowKeys { get; set; }
        private PlayerController controller;
        private PlayerMagnet playerMagnet;
        private Rigidbody2D rb;
        private Collider2D col;
        private Vector2 target;

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            playerMagnet = GetComponent<PlayerMagnet>();
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
        }

        private void OnDisable()
        {
            Release();
            if (UseArrowKeys && controller) controller.SampleTestKeys(null);
        }

        public static MagnetPole NextPole(MagnetPole p) =>
            p == MagnetPole.N ? MagnetPole.S : p == MagnetPole.S ? MagnetPole.Neutral : MagnetPole.N;

        private void Update()
        {
            if (!controller.IsSpawned || !controller.IsOwner) return;
            if (UseArrowKeys) controller.SampleTestKeys(Keyboard.current);
            var mouse = Mouse.current;
            Camera cam = Camera.main;
            if (mouse == null || cam == null) return;

            Vector3 screen = mouse.position.ReadValue();
            screen.z = -cam.transform.position.z;
            Vector2 world = cam.ScreenToWorldPoint(screen);

            bool usable = !PlayerAvatar.InputBlocked && !controller.InGoal.Value && !controller.IsDead && rb.simulated;
            if (!usable) { Release(); return; }

            if (mouse.leftButton.wasPressedThisFrame && IsUnder(world)) controller.Held = true;
            if (controller.Held)
            {
                target = world;
                if (!mouse.leftButton.isPressed) Release();
            }

            if (mouse.rightButton.wasPressedThisFrame && playerMagnet != null && IsUnder(world))
                playerMagnet.Pole.Value = NextPole(playerMagnet.Pole.Value);
        }

        private void FixedUpdate()
        {
            if (!controller.Held) return;
            Vector2 v = (target - rb.position) * followGain;
            rb.linearVelocity = Vector2.ClampMagnitude(v, maxDragSpeed);
        }

        private bool IsUnder(Vector2 world)
        {
            if (col == null || !col.enabled) return false;
            Bounds b = col.bounds;
            b.Expand(pickPadding * 2f);
            return b.Contains(new Vector3(world.x, world.y, b.center.z));
        }

        private void Release()
        {
            if (controller == null || !controller.Held) return;
            controller.Held = false;
            if (rb != null) rb.linearVelocity = Vector2.ClampMagnitude(rb.linearVelocity, releaseSpeed);
        }
    }
}
