using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace MagneticMultiGame.Game.InGame
{
    /// <summary>
    /// 플레이어 표시 정보 (이름표, 몸 색, 핑). 서버(호스트)가 생성 시 정하고 NetworkVariable 로 동기화한다.
    /// 조작은 PlayerController, 극은 PlayerMagnet 이 담당.
    /// </summary>
    public class PlayerAvatar : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Text nameLabel;

        public readonly NetworkVariable<ulong> SteamId = new NetworkVariable<ulong>();
        public readonly NetworkVariable<FixedString64Bytes> DisplayName = new NetworkVariable<FixedString64Bytes>();
        public readonly NetworkVariable<Color32> BodyColor = new NetworkVariable<Color32>(new Color32(255, 255, 255, 255));
        /// <summary>호스트와의 왕복 지연(ms). 서버가 1초마다 갱신</summary>
        public readonly NetworkVariable<int> PingMs = new NetworkVariable<int>();

        /// <summary>현재 씬에 있는 모든 플레이어 (접속자 목록·공유 카메라)</summary>
        public static readonly List<PlayerAvatar> All = new List<PlayerAvatar>();
        public static event Action ListChanged;

        /// <summary>ESC 메뉴 등이 열려 있으면 true → 모든 조작 입력 무시</summary>
        public static bool InputBlocked;

        private float nextPingUpdate;
        private Player.PlayerController controller;

        public bool IsHostPlayer => OwnerClientId == NetworkManager.ServerClientId;

        /// <summary>서버: Spawn 전에 호출해 초기값을 정한다.</summary>
        public void ServerInit(ulong steamId, string displayName, Color color)
        {
            SteamId.Value = steamId;
            DisplayName.Value = new FixedString64Bytes(Truncate(displayName, 20));
            BodyColor.Value = Player.SlimeFrames.PlayerColor(color);
        }

        public override void OnNetworkSpawn()
        {
            controller = GetComponent<Player.PlayerController>();
            DisplayName.OnValueChanged += OnNameChanged;
            BodyColor.OnValueChanged += OnColorChanged;
            ApplyName();
            ApplyColor();
            All.Add(this);
            ListChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            DisplayName.OnValueChanged -= OnNameChanged;
            BodyColor.OnValueChanged -= OnColorChanged;
            All.Remove(this);
            ListChanged?.Invoke();
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || Time.unscaledTime < nextPingUpdate) return;
            nextPingUpdate = Time.unscaledTime + 1f;
            int ping = 0;
            if (!IsHostPlayer && NetworkManager.NetworkConfig.NetworkTransport != null)
                ping = (int)NetworkManager.NetworkConfig.NetworkTransport.GetCurrentRtt(OwnerClientId);
            if (PingMs.Value != ping) PingMs.Value = ping;
        }

        private void OnNameChanged(FixedString64Bytes _, FixedString64Bytes __) { ApplyName(); ListChanged?.Invoke(); }
        private void OnColorChanged(Color32 _, Color32 __) { ApplyColor(); ListChanged?.Invoke(); }

        private void ApplyName()
        {
            bool dummy = controller && controller.IsTestDummy.Value;
            if (nameLabel) nameLabel.text = DisplayName.Value.ToString() + (IsHostPlayer && !dummy ? " ★" : "");
        }

        // 다른 몸이나 긴 이름 위에 겹치는 이름표만 숨긴다. ESC 접속자 목록에는 항상 본명을 유지한다.
        private void LateUpdate()
        {
            if (!IsSpawned || !nameLabel || !controller) return;
            bool visible = !controller.InGoal.Value;
            foreach (var other in All)
            {
                if (!visible) break;
                if (other == this || !other || !other.controller || other.controller.InGoal.Value) continue;
                Vector2 delta = other.transform.position - transform.position;
                float dx = Mathf.Abs(delta.x);
                if (dx < 2.1f && Mathf.Abs(delta.y) < .4f ||
                    dx < 1.5f && delta.y >= .4f && delta.y < 1.4f) visible = false;
            }
            if (nameLabel.enabled != visible) nameLabel.enabled = visible;
        }

        private void ApplyColor()
        {
            if (body) body.color = BodyColor.Value;
        }

        private static string Truncate(string s, int max) =>
            string.IsNullOrEmpty(s) ? "플레이어" : (s.Length <= max ? s : s.Substring(0, max));
    }
}
