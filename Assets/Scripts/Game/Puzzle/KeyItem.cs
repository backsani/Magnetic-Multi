using System.Collections.Generic;
using MagneticMultiGame.Game.Player;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 열쇠. 플레이어가 닿으면 주워서 머리 위에 들고 다니고, S 키로 내려놓는다.
    /// 들고 있는 사람이 잠긴 목표 문에 닿으면 문이 열리고 열쇠는 사라진다.
    /// 판정과 위치는 모두 호스트가 정하고 NetworkTransform 으로 동기화한다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class KeyItem : NetworkBehaviour
    {
        public const ulong NoCarrier = ulong.MaxValue;

        [Tooltip("내려놓은 직전 사람이 다시 줍기까지 기다리는 시간 (초)")]
        [SerializeField] private float regrabCooldown = 0.8f;
        [Tooltip("들고 있을 때 머리 위 높이")]
        [SerializeField] private float carryHeight = 0.85f;

        /// <summary>들고 있는 플레이어의 clientId (없으면 NoCarrier)</summary>
        public readonly NetworkVariable<ulong> CarrierId = new NetworkVariable<ulong>(NoCarrier);

        public static readonly List<KeyItem> All = new List<KeyItem>();

        private Rigidbody2D rb;
        private Collider2D col;
        private ulong lastDropper = NoCarrier;
        private float regrabBlockedUntil;
        private static readonly Collider2D[] results = new Collider2D[8];

        public bool IsCarried => CarrierId.Value != NoCarrier;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
        }

        public override void OnNetworkSpawn() => All.Add(this);
        public override void OnNetworkDespawn() => All.Remove(this);

        public bool IsCarriedBy(PlayerController player) => player != null && CarrierId.Value == player.OwnerClientId;

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;

            if (IsCarried)
            {
                PlayerController carrier = PlayerController.Find(CarrierId.Value);
                if (carrier == null || carrier.InGoal.Value) { ServerDrop(); return; }
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.linearVelocity = Vector2.zero;
                rb.MovePosition((Vector2)carrier.transform.position + new Vector2(0f, carryHeight));
                return;
            }

            rb.bodyType = RigidbodyType2D.Dynamic;

            // 줍기: 열쇠에 닿은 플레이어
            Bounds b = col.bounds;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = GameLayers.PlayerMask, useTriggers = false };
            int n = Physics2D.OverlapBox(b.center, b.size + new Vector3(0.2f, 0.2f, 0f), 0f, filter, results);
            for (int i = 0; i < n; i++)
            {
                var player = results[i].GetComponentInParent<PlayerController>();
                if (player == null || player.InGoal.Value || PlayerController.IsCarryingKey(player)) continue;
                if (player.OwnerClientId == lastDropper && Time.time < regrabBlockedUntil) continue;
                CarrierId.Value = player.OwnerClientId;
                break;
            }
        }

        /// <summary>호스트: 내려놓기 (들고 있던 사람 발밑에 떨어짐)</summary>
        public void ServerDrop()
        {
            if (!IsCarried) return;
            lastDropper = CarrierId.Value;
            regrabBlockedUntil = Time.time + regrabCooldown;
            CarrierId.Value = NoCarrier;
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.linearVelocity = new Vector2(0f, 2f);
        }

        /// <summary>호스트: 문을 열고 사라짐</summary>
        public void ServerConsume()
        {
            if (IsSpawned) NetworkObject.Despawn(true);
        }
    }
}
