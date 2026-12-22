using MagneticMultiGame.Game.Magnet;
using MagneticMultiGame.Game.Map;
using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 맵 오브젝트(자석 블록·자석 상자)의 극을 네트워크로 동기화한다 (호스트가 결정).
    /// 극 채널을 지정하면, 채널 신호가 켜졌을 때 처음 극의 반대가 된다 (극 전환 스위치·버튼과 연결).
    /// </summary>
    [RequireComponent(typeof(MagnetBody))]
    public class ObjectMagnetPole : NetworkBehaviour, IMapObjectProperties
    {
        [Tooltip("이 채널 신호가 켜지면 극이 반대로 바뀜 (0 = 연결 안 함)")]
        [Min(0)] [SerializeField] private int poleChannel;

        public readonly NetworkVariable<MagnetPole> Pole = new NetworkVariable<MagnetPole>();

        private MagnetBody magnet;
        private MagnetPole basePole;

        private void Awake()
        {
            magnet = GetComponent<MagnetBody>();
            basePole = magnet.Pole;
        }

        public override void OnNetworkSpawn()
        {
            Pole.OnValueChanged += OnPoleChanged;
            if (IsServer) Pole.Value = basePole;
            magnet.SetPole(Pole.Value);
        }

        public override void OnNetworkDespawn() => Pole.OnValueChanged -= OnPoleChanged;

        private void OnPoleChanged(MagnetPole _, MagnetPole value) => magnet.SetPole(value);

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || poleChannel <= 0) return;
            MagnetPole desired = PuzzleChannels.IsActive(poleChannel) ? MagnetBody.Opposite(basePole) : basePole;
            if (Pole.Value != desired) Pole.Value = desired;
        }

        public void WriteProperties(MapObjectData data) => data.SetFloat("pole.channel", poleChannel);

        public void ReadProperties(MapObjectData data)
        {
            poleChannel = data.GetInt("pole.channel", poleChannel);
            if (magnet == null) magnet = GetComponent<MagnetBody>();
            basePole = magnet.Pole; // MagnetBody 가 먼저 맵 값을 읽은 뒤의 극 (프리팹에서 MagnetBody 가 이 컴포넌트보다 위에 있어야 함)
            // 참가자: 스폰 후에 맵 값이 적용되면 MagnetBody 의 극이 처음 극으로 덮이므로, 동기화된 현재 극으로 되돌린다
            if (IsSpawned) magnet.SetPole(Pole.Value);
        }
    }
}
