using System.Collections.Generic;
using MagneticMultiGame.Game.Map;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 압력판. 위에 플레이어·상자가 지정한 수 이상 올라가면 채널 신호를 켠다 (호스트 판정).
    /// 유지(기본): 내려오면 꺼짐 / 래치: 한 번 눌리면 계속 켜짐.
    /// </summary>
    public class PressurePlate : NetworkBehaviour, IMapObjectProperties
    {
        [Min(0)] [SerializeField] private int channel = 1;
        [Tooltip("눌리는 데 필요한 물체 수 (플레이어·상자)")]
        [Min(1)] [SerializeField] private int requiredCount = 1;
        [Tooltip("true 면 한 번 눌리면 계속 켜져 있음")]
        [SerializeField] private bool latch;

        [Header("표시")]
        [SerializeField] private SpriteRenderer cap;
        [SerializeField] private Color idleColor = new Color(0.75f, 0.6f, 0.25f);
        [SerializeField] private Color pressedColor = new Color(0.45f, 0.85f, 0.4f);

        public readonly NetworkVariable<bool> Pressed = new NetworkVariable<bool>();

        private static readonly Collider2D[] results = new Collider2D[16];
        private readonly HashSet<Rigidbody2D> bodies = new HashSet<Rigidbody2D>();
        private Collider2D plateCollider;
        private Vector3 capRestPos;

        private void Awake()
        {
            plateCollider = GetComponent<Collider2D>();
            if (cap) capRestPos = cap.transform.localPosition;
        }

        public override void OnNetworkSpawn()
        {
            Pressed.OnValueChanged += OnPressedChanged;
            ApplyVisual(Pressed.Value);
        }

        public override void OnNetworkDespawn()
        {
            Pressed.OnValueChanged -= OnPressedChanged;
            if (IsServer) PuzzleChannels.SetSource(channel, GetInstanceID(), false);
        }

        private void OnPressedChanged(bool _, bool value) => ApplyVisual(value);

        private void ApplyVisual(bool pressed)
        {
            if (!cap) return;
            cap.color = pressed ? pressedColor : idleColor;
            cap.transform.localPosition = capRestPos + (pressed ? new Vector3(0f, -0.12f, 0f) : Vector3.zero);
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || plateCollider == null) return;

            Bounds b = plateCollider.bounds;
            var center = new Vector2(b.center.x, b.max.y + 0.15f);
            var size = new Vector2(b.size.x * 0.9f, 0.3f);
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.PlayerMask | GameLayers.PropsMask, useTriggers = false };
            int n = Physics2D.OverlapBox(center, size, 0f, filter, results);

            bodies.Clear();
            for (int i = 0; i < n; i++)
                if (results[i].attachedRigidbody != null) bodies.Add(results[i].attachedRigidbody);

            bool pressed = bodies.Count >= requiredCount || (latch && Pressed.Value);
            if (Pressed.Value != pressed) Pressed.Value = pressed;
            PuzzleChannels.SetSource(channel, GetInstanceID(), pressed);
        }

        public void WriteProperties(MapObjectData data)
        {
            data.SetFloat("plate.channel", channel);
            data.SetFloat("plate.required", requiredCount);
            data.SetBool("plate.latch", latch);
        }

        public void ReadProperties(MapObjectData data)
        {
            channel = data.GetInt("plate.channel", channel);
            requiredCount = Mathf.Max(1, data.GetInt("plate.required", requiredCount));
            latch = data.GetBool("plate.latch", latch);
        }
    }
}
