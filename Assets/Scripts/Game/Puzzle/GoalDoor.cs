using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Player;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 목표 문. 열린 문 앞에서 W 를 누르면 들어가 사라지고, 모든 플레이어가 들어가면 스테이지 클리어.
    /// 열쇠가 필요한 문은 열쇠를 든 플레이어가 닿으면 열린다.
    /// </summary>
    public class GoalDoor : NetworkBehaviour, IInteractable, IMapObjectProperties
    {
        [Tooltip("true 면 열쇠를 가져와야 열림")]
        [SerializeField] private bool requiresKey;
        [SerializeField] private float interactRange = 1.2f;

        [Header("표시")]
        [SerializeField] private SpriteRenderer panel;
        [SerializeField] private Color lockedColor = new Color(0.35f, 0.3f, 0.25f);
        [SerializeField] private Color openColor = new Color(0.95f, 0.85f, 0.45f);

        public readonly NetworkVariable<bool> Unlocked = new NetworkVariable<bool>();

        public override void OnNetworkSpawn()
        {
            Unlocked.OnValueChanged += OnUnlockedChanged;
            if (IsServer) Unlocked.Value = !requiresKey;
            ApplyVisual(Unlocked.Value);
        }

        public override void OnNetworkDespawn() => Unlocked.OnValueChanged -= OnUnlockedChanged;

        private void OnUnlockedChanged(bool _, bool value) => ApplyVisual(value);

        private void ApplyVisual(bool open)
        {
            if (panel) panel.color = open ? openColor : lockedColor;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || Unlocked.Value) return;
            // 열쇠를 든 사람이 문에 닿으면 열림
            foreach (var key in KeyItem.All)
            {
                if (!key.IsCarried) continue;
                PlayerController carrier = PlayerController.Find(key.CarrierId.Value);
                if (carrier == null || !InRange(carrier)) continue;
                Unlocked.Value = true;
                key.ServerConsume();
                break;
            }
        }

        private bool InRange(PlayerController player) =>
            Vector2.Distance(player.transform.position, transform.position) <= interactRange;

        public bool CanInteract(PlayerController player) => player != null && Unlocked.Value && InRange(player);

        public void ServerInteract(PlayerController player)
        {
            if (Unlocked.Value) player.ServerEnterGoal();
        }

        public void WriteProperties(MapObjectData data) => data.SetBool("door.key", requiresKey);
        public void ReadProperties(MapObjectData data) => requiresKey = data.GetBool("door.key", requiresKey);
    }
}
