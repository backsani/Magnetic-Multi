using System.Collections.Generic;
using Magnetic.SteamLobby;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagneticMultiGame.Game.InGame
{
    /// <summary>
    /// InGame 화면 UI.
    /// - 접속자 목록 (색, 이름, 호스트 표시, 핑)
    /// - ESC 메뉴: 호스트 = 게임 종료(모두 로비로), 참가자 = 게임 나가기
    /// - 난입 승인 알림 (호스트): 승인 / 거절
    /// 참조는 모두 비워도 동작한다. UI 는 메뉴 [Tools > Magnetic Multi-Game > Setup Game Scenes] 로 생성.
    /// </summary>
    public class InGameUI : MonoBehaviour
    {
        [Header("상단")]
        [SerializeField] private Text mapNameText;
        [SerializeField] private Text hintText;

        [Header("알림")]
        [Tooltip("화면 가운데 큰 글씨 (스테이지 시작·클리어·재시작)")]
        [SerializeField] private Text bannerText;
        [SerializeField] private float bannerDuration = 2.2f;

        [Header("접속자 목록")]
        [SerializeField] private Transform playerListContent;
        [Tooltip("자식에 \"Color\" Image, \"Name\"·\"Ping\" Text")]
        [SerializeField] private GameObject playerRowTemplate;

        [Header("ESC 메뉴")]
        [SerializeField] private GameObject menuPanel;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button restartButton;
        [SerializeField] private Button endGameButton;
        [SerializeField] private Button leaveButton;

        [Header("난입 승인 (호스트)")]
        [SerializeField] private GameObject joinRequestPanel;
        [SerializeField] private Transform joinRequestContent;
        [Tooltip("자식에 \"Name\" Text, \"Approve\"·\"Reject\" Button")]
        [SerializeField] private GameObject joinRequestTemplate;

        private readonly List<GameObject> playerRows = new List<GameObject>();
        private readonly List<GameObject> requestRows = new List<GameObject>();
        private bool playerListDirty = true;
        private float nextPlayerListRefresh;
        private float bannerTimer;
        private ServerManager sm;

        private void Start()
        {
            sm = ServerManager.Instance;
            if (playerRowTemplate) playerRowTemplate.SetActive(false);
            if (joinRequestTemplate) joinRequestTemplate.SetActive(false);
            if (menuPanel) menuPanel.SetActive(false);
            if (joinRequestPanel) joinRequestPanel.SetActive(false);

            if (continueButton) continueButton.onClick.AddListener(() => SetMenu(false));
            if (restartButton) restartButton.onClick.AddListener(() => { SetMenu(false); InGameManager.Instance?.ServerRestartStage(); });
            if (endGameButton) endGameButton.onClick.AddListener(() => { SetMenu(false); sm?.EndGame(); });
            if (leaveButton) leaveButton.onClick.AddListener(() => { SetMenu(false); sm?.LeaveSession(); });

            bool isHost = sm != null && sm.IsHost;
            if (restartButton) restartButton.gameObject.SetActive(isHost);
            if (endGameButton) endGameButton.gameObject.SetActive(isHost);
            if (leaveButton) leaveButton.gameObject.SetActive(!isHost);
            if (hintText) hintText.text = "A/D 이동   Space 점프   Q N극 / E S극 (같은 키 = 중립)   W 문·스위치   S 열쇠 내려놓기   ESC 메뉴";
            if (bannerText) bannerText.gameObject.SetActive(false);

            InGameManager.OnBanner += ShowBanner;
            PlayerAvatar.ListChanged += MarkPlayerListDirty;
            if (sm != null)
            {
                sm.OnJoinRequestsChanged += HandleJoinRequests;
                HandleJoinRequests(sm.PendingJoinRequests);
            }
        }

        private void OnDestroy()
        {
            InGameManager.OnBanner -= ShowBanner;
            PlayerAvatar.ListChanged -= MarkPlayerListDirty;
            PlayerAvatar.InputBlocked = false;
            if (sm != null) sm.OnJoinRequestsChanged -= HandleJoinRequests;
        }

        private void MarkPlayerListDirty() => playerListDirty = true;

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) SetMenu(!(menuPanel && menuPanel.activeSelf));

            if (mapNameText) mapNameText.text = Map.MapContext.StageLabel;

            if (bannerText && bannerTimer > 0f)
            {
                bannerTimer -= Time.unscaledDeltaTime;
                Color c = bannerText.color;
                c.a = Mathf.Clamp01(bannerTimer / 0.4f);
                bannerText.color = c;
                if (bannerTimer <= 0f) bannerText.gameObject.SetActive(false);
            }

            // 핑은 1초마다 바뀌므로 목록을 주기적으로 다시 그림
            if (playerListDirty || Time.unscaledTime >= nextPlayerListRefresh) RefreshPlayerList();
        }

        private void ShowBanner(string text)
        {
            if (!bannerText || string.IsNullOrEmpty(text)) return;
            bannerText.text = text;
            bannerText.gameObject.SetActive(true);
            Color c = bannerText.color;
            c.a = 1f;
            bannerText.color = c;
            bannerTimer = bannerDuration;
        }

        private void SetMenu(bool open)
        {
            if (menuPanel) menuPanel.SetActive(open);
            PlayerAvatar.InputBlocked = open;
        }

        private void RefreshPlayerList()
        {
            playerListDirty = false;
            nextPlayerListRefresh = Time.unscaledTime + 1f;
            if (playerListContent == null || playerRowTemplate == null) return;

            foreach (var go in playerRows) Destroy(go);
            playerRows.Clear();

            var players = new List<PlayerAvatar>(PlayerAvatar.All);
            players.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
            foreach (var p in players)
            {
                var pc = p.GetComponent<Player.PlayerController>();
                if (pc != null && pc.IsTestDummy.Value) continue;
                GameObject row = Instantiate(playerRowTemplate, playerListContent);
                row.SetActive(true);
                Image chip = row.transform.Find("Color")?.GetComponent<Image>();
                if (chip) chip.color = p.BodyColor.Value;
                SetText(row.transform, "Name", p.DisplayName.Value + (p.IsHostPlayer ? "  (호스트)" : "") + (p.IsOwner ? "  (나)" : ""));
                SetText(row.transform, "Ping", p.IsHostPlayer ? "-" : $"{p.PingMs.Value} ms");
                playerRows.Add(row);
            }
        }

        private void HandleJoinRequests(IReadOnlyList<JoinRequest> requests)
        {
            foreach (var go in requestRows) Destroy(go);
            requestRows.Clear();

            bool show = sm != null && sm.IsHost && requests.Count > 0;
            if (joinRequestPanel) joinRequestPanel.SetActive(show);
            if (!show || joinRequestContent == null || joinRequestTemplate == null) return;

            foreach (var r in requests)
            {
                GameObject row = Instantiate(joinRequestTemplate, joinRequestContent);
                row.SetActive(true);
                SetText(row.transform, "Name", $"{r.personaName} 님이 참가를 요청했습니다");
                ulong id = r.steamId;
                Button approve = row.transform.Find("Approve")?.GetComponent<Button>();
                Button reject = row.transform.Find("Reject")?.GetComponent<Button>();
                if (approve) approve.onClick.AddListener(() => sm.ApproveJoin(id));
                if (reject) reject.onClick.AddListener(() => sm.RejectJoin(id));
                requestRows.Add(row);
            }
        }

        private static void SetText(Transform parent, string child, string value)
        {
            Text t = parent.Find(child)?.GetComponent<Text>();
            if (t) t.text = value;
        }
    }
}
