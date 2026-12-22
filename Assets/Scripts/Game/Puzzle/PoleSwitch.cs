using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Player;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 극 전환 스위치(레버). 플레이어가 가까이에서 W 를 누르면 켜짐/꺼짐이 바뀌고 채널 신호를 보낸다.
    /// 같은 채널을 '극 채널'로 가진 자석 오브젝트는 극이 반대로 바뀐다 (문·발판도 연결 가능).
    /// </summary>
    public class PoleSwitch : NetworkBehaviour, IInteractable, IMapObjectProperties
    {
        [Min(0)] [SerializeField] private int channel = 1;
        [Tooltip("처음에 켜진 상태로 시작")]
        [SerializeField] private bool startOn;
        [Tooltip("조작할 수 있는 거리")]
        [SerializeField] private float interactRange = 1.4f;

        [Header("표시")]
        [SerializeField] private Transform handle;
        [SerializeField] private SpriteRenderer lamp;

        public readonly NetworkVariable<bool> On = new NetworkVariable<bool>();

        public override void OnNetworkSpawn()
        {
            On.OnValueChanged += OnChanged;
            if (IsServer) On.Value = startOn;
            ApplyVisual(On.Value);
        }

        public override void OnNetworkDespawn()
        {
            On.OnValueChanged -= OnChanged;
            if (IsServer) PuzzleChannels.SetSource(channel, GetInstanceID(), false);
        }

        private void OnChanged(bool _, bool value) => ApplyVisual(value);

        private void ApplyVisual(bool on)
        {
            if (handle) handle.localRotation = Quaternion.Euler(0f, 0f, on ? -35f : 35f);
            if (lamp) lamp.color = on ? new Color(0.45f, 0.9f, 0.45f) : new Color(0.5f, 0.5f, 0.5f);
        }

        private void FixedUpdate()
        {
            if (IsSpawned && IsServer) PuzzleChannels.SetSource(channel, GetInstanceID(), On.Value);
        }

        public bool CanInteract(PlayerController player) =>
            player != null && Vector2.Distance(player.transform.position, transform.position) <= interactRange;

        public void ServerInteract(PlayerController player)
        {
            On.Value = !On.Value;
        }

        public void WriteProperties(MapObjectData data)
        {
            data.SetFloat("switch.channel", channel);
            data.SetBool("switch.startOn", startOn);
        }

        public void ReadProperties(MapObjectData data)
        {
            channel = data.GetInt("switch.channel", channel);
            startOn = data.GetBool("switch.startOn", startOn);
        }
    }
}
