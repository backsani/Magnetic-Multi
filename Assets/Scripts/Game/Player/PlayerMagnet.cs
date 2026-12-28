using MagneticMultiGame.Game.InGame;
using MagneticMultiGame.Game.Magnet;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>
    /// 플레이어의 극 (N/S/중립). 주인이 Q = N극, E = S극으로 고르고 (이미 그 극이면 중립), 모든 PC 의 MagnetBody 에 반영한다.
    /// 다른 플레이어의 극을 알아야 그 플레이어가 나에게 주는 힘을 계산할 수 있으므로 NetworkVariable 로 동기화.
    /// </summary>
    [RequireComponent(typeof(MagnetBody))]
    public class PlayerMagnet : NetworkBehaviour
    {
        public readonly NetworkVariable<MagnetPole> Pole = new NetworkVariable<MagnetPole>(
            MagnetPole.N, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private MagnetBody magnet;
        private PlayerController controller;
        private bool qHeld, eHeld;

        private void Awake()
        {
            magnet = GetComponent<MagnetBody>();
            controller = GetComponent<PlayerController>();
        }

        public override void OnNetworkSpawn()
        {
            qHeld = eHeld = false;
            Pole.OnValueChanged += OnPoleChanged;
            magnet.SetPole(Pole.Value);
        }

        public override void OnNetworkDespawn() => Pole.OnValueChanged -= OnPoleChanged;

        private void OnPoleChanged(MagnetPole _, MagnetPole value) => magnet.SetPole(value);

        /// <summary>극 키를 눌렀을 때의 다음 극: 다른 극이면 그 극, 이미 그 극이면 중립</summary>
        public static MagnetPole Select(MagnetPole current, MagnetPole pressed) =>
            current == pressed ? MagnetPole.Neutral : pressed;

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            // 두 렌더 프레임 사이에 끝난 탭과 눌림이 이어지는 첫 프레임을 모두 받는다.
            bool q = !qHeld && (kb.qKey.isPressed || kb.qKey.wasPressedThisFrame);
            bool e = !eHeld && (kb.eKey.isPressed || kb.eKey.wasPressedThisFrame);
            qHeld = kb.qKey.isPressed;
            eHeld = kb.eKey.isPressed;
            MagnetPole pressed;
            if (q) pressed = MagnetPole.N;
            else if (e) pressed = MagnetPole.S;
            else return;

            if (PlayerAvatar.InputBlocked || (controller != null && (controller.InGoal.Value || controller.IsDead || controller.IsTestDummy.Value))) return;
            Pole.Value = Select(Pole.Value, pressed);
        }
    }
}
