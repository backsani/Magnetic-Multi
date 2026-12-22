using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using MagneticMultiGame.Steam;

namespace MagneticMultiGame.UI
{
    /// <summary>
    /// Lobby 씬의 uGUI 컨트롤러. SteamLobbyService 이벤트를 화면에 반영한다.
    /// UI 는 메뉴 [Tools > Magnetic > Build Lobby UI] 로 생성되며, 참조도 자동 연결된다.
    /// 모든 참조는 null 허용이므로 UI 를 직접 수정/삭제해도 동작은 유지된다.
    /// </summary>
    public class LobbyController : MonoBehaviour
    {
        [Header("Browser (로비 밖)")]
        [SerializeField] private GameObject browserRoot;
        [SerializeField] private InputField lobbyNameInput;
        [SerializeField] private Toggle friendsOnlyToggle;
        [SerializeField] private Button createButton;
        [SerializeField] private InputField lobbyIdInput;
        [SerializeField] private Button joinByIdButton;
        [SerializeField] private Button refreshButton;
        [SerializeField] private Text refreshButtonText;
        [SerializeField] private Transform lobbyListContent;
        [Tooltip("자식에 \"Name\", \"Info\" Text 가 있는 Button 프리팹")]
        [SerializeField] private Button lobbyListItemPrefab;
        [SerializeField] private Text emptyListText;
        [Tooltip("로비 목록 자동 새로고침 간격(초). 0 이면 끔")]
        [SerializeField] private float autoRefreshInterval = 10f;

        [Header("Room (로비 안)")]
        [SerializeField] private GameObject roomRoot;
        [SerializeField] private Text roomTitleText;
        [SerializeField] private Text lobbyIdText;
        [SerializeField] private Button copyIdButton;
        [SerializeField] private Transform memberListContent;
        [Tooltip("자식에 \"Name\", \"Status\" Text 가 있는 프리팹")]
        [SerializeField] private GameObject memberItemPrefab;
        [Tooltip("memberListContent 가 없을 때 사용하는 텍스트 표시")]
        [SerializeField] private Text membersText;
        [SerializeField] private Button readyButton;
        [SerializeField] private Text readyButtonText;
        [SerializeField] private Button startButton;
        [SerializeField] private Button inviteButton;
        [SerializeField] private Button leaveButton;
        [SerializeField] private InputField chatInput;
        [SerializeField] private Button chatSendButton;
        [SerializeField] private Text chatLogText;
        [SerializeField] private ScrollRect chatScroll;

        [Header("Common")]
        [SerializeField] private Text statusText;
        [SerializeField] private Text playerNameText;
        [SerializeField] private Button backButton;
        [SerializeField] private string backSceneName = "Hub";
        [Tooltip("게임 시작 시 이동할 씬. 비워두면 이동하지 않음(트랜스포트 미구현 단계).")]
        [SerializeField] private string gameSceneName = "";

        [Header("Colors")]
        [SerializeField] private Color readyColor = new Color(0.55f, 0.85f, 0.45f);
        [SerializeField] private Color waitingColor = new Color(0.75f, 0.72f, 0.62f);
        [SerializeField] private Color emptySlotColor = new Color(1f, 1f, 1f, 0.3f);
        [SerializeField] private Color statusNormalColor = new Color(0.85f, 0.83f, 0.78f);
        [SerializeField] private Color statusErrorColor = new Color(0.95f, 0.5f, 0.45f);

        private readonly List<GameObject> spawnedLobbyItems = new List<GameObject>();
        private readonly List<GameObject> spawnedMemberItems = new List<GameObject>();
        private readonly List<string> chatLines = new List<string>();
        private SteamLobbyService svc;
        private float nextAutoRefresh;

        private void Start()
        {
            svc = SteamLobbyService.Instance;

            if (createButton) createButton.onClick.AddListener(CreateLobby);
            if (joinByIdButton) joinByIdButton.onClick.AddListener(JoinById);
            if (refreshButton) refreshButton.onClick.AddListener(Refresh);
            if (readyButton) readyButton.onClick.AddListener(() => svc?.SetReady(!svc.IsLocalReady()));
            if (startButton) startButton.onClick.AddListener(() => svc?.StartGame());
            if (inviteButton) inviteButton.onClick.AddListener(() => svc?.OpenInviteDialog());
            if (leaveButton) leaveButton.onClick.AddListener(() => svc?.LeaveLobby());
            if (copyIdButton) copyIdButton.onClick.AddListener(CopyLobbyId);
            if (chatSendButton) chatSendButton.onClick.AddListener(SendChat);
            if (chatInput) chatInput.onEndEdit.AddListener(OnChatEndEdit);
            if (backButton) backButton.onClick.AddListener(GoBack);
            if (chatLogText) chatLogText.text = "";

            if (svc == null || !svc.IsAvailable)
            {
                if (playerNameText) playerNameText.text = "오프라인";
                SetStatus("Steam 연결 안 됨: " + SteamManager.LastInitError, true);
                SetInteractable(false);
                RefreshView();
                HandleLobbyList(new List<LobbySummary>());
                return;
            }

            svc.OnLobbyListUpdated += HandleLobbyList;
            svc.OnLobbyEntered += HandleEntered;
            svc.OnLobbyLeft += HandleLeft;
            svc.OnMembersChanged += HandleMembers;
            svc.OnLobbyDataChanged += RefreshView;
            svc.OnChatMessage += HandleChat;
            svc.OnGameStartRequested += HandleGameStart;
            svc.OnError += HandleError;

            if (playerNameText) playerNameText.text = "지휘관  " + SteamManager.Instance.LocalPersonaName;
            SetStatus("Steam 연결됨");
            RefreshView();
            HandleLobbyList(svc.LobbyList);
            if (!svc.InLobby) Refresh();
        }

        private void OnDestroy()
        {
            if (svc == null) return;
            svc.OnLobbyListUpdated -= HandleLobbyList;
            svc.OnLobbyEntered -= HandleEntered;
            svc.OnLobbyLeft -= HandleLeft;
            svc.OnMembersChanged -= HandleMembers;
            svc.OnLobbyDataChanged -= RefreshView;
            svc.OnChatMessage -= HandleChat;
            svc.OnGameStartRequested -= HandleGameStart;
            svc.OnError -= HandleError;
        }

        private void Update()
        {
            if (svc == null || !svc.IsAvailable) return;

            bool busy = svc.IsBusy;
            if (refreshButton) refreshButton.interactable = !busy;
            if (refreshButtonText) refreshButtonText.text = busy ? "검색 중..." : "새로고침";
            if (createButton) createButton.interactable = !busy;
            if (joinByIdButton) joinByIdButton.interactable = !busy;

            if (!svc.InLobby && autoRefreshInterval > 0f && !busy && Time.unscaledTime >= nextAutoRefresh)
                Refresh();
        }

        // ---------------------------------------------------------------
        // Actions

        private void CreateLobby()
        {
            if (svc == null) return;
            var visibility = friendsOnlyToggle && friendsOnlyToggle.isOn ? LobbyVisibility.FriendsOnly : LobbyVisibility.Public;
            SetStatus("로비 생성 중...");
            svc.CreateLobby(lobbyNameInput ? lobbyNameInput.text.Trim() : "", visibility);
        }

        private void JoinById()
        {
            if (svc == null || lobbyIdInput == null) return;
            if (!ulong.TryParse(lobbyIdInput.text.Trim(), out ulong id))
            {
                SetStatus("로비 ID 는 숫자여야 합니다.", true);
                return;
            }
            SetStatus($"로비 {id} 참가 중...");
            svc.JoinLobby(id);
        }

        private void Refresh()
        {
            nextAutoRefresh = Time.unscaledTime + autoRefreshInterval;
            svc?.RequestLobbyList();
        }

        private void CopyLobbyId()
        {
            if (svc == null || !svc.InLobby) return;
            GUIUtility.systemCopyBuffer = svc.CurrentLobbyId.ToString();
            SetStatus("로비 ID 를 클립보드에 복사했습니다.");
        }

        private void OnChatEndEdit(string _)
        {
            // onEndEdit 는 포커스 해제 시에도 호출되므로 Enter 키일 때만 전송
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                SendChat();
        }

        private void SendChat()
        {
            if (svc == null || chatInput == null || string.IsNullOrWhiteSpace(chatInput.text)) return;
            svc.SendChat(chatInput.text);
            chatInput.text = "";
            chatInput.ActivateInputField();
        }

        private void GoBack()
        {
            svc?.LeaveLobby();
            if (!string.IsNullOrEmpty(backSceneName)) SceneManager.LoadScene(backSceneName);
        }

        // ---------------------------------------------------------------
        // Service events

        private void HandleLobbyList(IReadOnlyList<LobbySummary> list)
        {
            foreach (var go in spawnedLobbyItems) Destroy(go);
            spawnedLobbyItems.Clear();

            if (emptyListText)
            {
                emptyListText.gameObject.SetActive(list.Count == 0);
                emptyListText.text = svc != null && svc.IsAvailable
                    ? "열린 로비가 없습니다.\n왼쪽에서 새 로비를 만들어 보세요."
                    : "Steam 에 연결되지 않았습니다.";
            }

            if (lobbyListContent == null || lobbyListItemPrefab == null) return;

            foreach (var lobby in list)
            {
                Button item = Instantiate(lobbyListItemPrefab, lobbyListContent);
                item.gameObject.SetActive(true);
                SetChildText(item.transform, "Name", string.IsNullOrEmpty(lobby.name) ? "(이름 없음)" : lobby.name);
                SetChildText(item.transform, "Info", $"{lobby.memberCount} / {lobby.maxMembers}   호스트 {lobby.hostName}");
                bool full = lobby.maxMembers > 0 && lobby.memberCount >= lobby.maxMembers;
                item.interactable = !full;
                ulong id = lobby.lobbyId;
                item.onClick.AddListener(() =>
                {
                    SetStatus($"'{lobby.name}' 참가 중...");
                    svc.JoinLobby(id);
                });
                spawnedLobbyItems.Add(item.gameObject);
            }
        }

        private void HandleEntered(ulong lobbyId)
        {
            chatLines.Clear();
            if (chatLogText) chatLogText.text = "";
            SetStatus(svc.IsHost ? "로비를 만들었습니다. 친구를 초대하거나 참가자를 기다리세요." : "로비에 참가했습니다.");
            RefreshView();
        }

        private void HandleLeft()
        {
            SetStatus("로비에서 나왔습니다.");
            RefreshView();
            Refresh();
        }

        private void HandleMembers(IReadOnlyList<LobbyMember> _) => RefreshView();

        private void HandleChat(LobbyMember who, string text)
        {
            chatLines.Add($"<color=#C9B98A>{who.personaName}</color>  {text}");
            if (chatLines.Count > 100) chatLines.RemoveAt(0);
            if (chatLogText) chatLogText.text = string.Join("\n", chatLines);
            if (chatScroll)
            {
                Canvas.ForceUpdateCanvases();
                chatScroll.verticalNormalizedPosition = 0f;
            }
        }

        private void HandleGameStart(ulong hostSteamId)
        {
            SetStatus(hostSteamId == SteamManager.Instance.LocalSteamId
                ? "게임 시작: 리슨 서버 호스트로 시작합니다."
                : $"게임 시작: 호스트({hostSteamId})에 접속합니다.");

            // TODO(멀티플레이): 여기서 네트워크 트랜스포트 시작
            //   - 호스트: StartHost()
            //   - 클라이언트: hostSteamId 로 Steam P2P 접속 후 StartClient()
            if (!string.IsNullOrEmpty(gameSceneName)) SceneManager.LoadScene(gameSceneName);
        }

        private void HandleError(string msg) => SetStatus(msg, true);

        // ---------------------------------------------------------------
        // View

        private void RefreshView()
        {
            bool inLobby = svc != null && svc.InLobby;
            if (browserRoot) browserRoot.SetActive(!inLobby);
            if (roomRoot) roomRoot.SetActive(inLobby);
            if (!inLobby) return;

            if (roomTitleText) roomTitleText.text = svc.GetLobbyData(LobbyKeys.Name);
            if (lobbyIdText) lobbyIdText.text = $"로비 ID  {svc.CurrentLobbyId}";

            RefreshMembers();

            bool localReady = svc.IsLocalReady();
            if (readyButtonText) readyButtonText.text = localReady ? "준비 취소" : "준비 완료";
            if (startButton)
            {
                startButton.gameObject.SetActive(svc.IsHost);
                startButton.interactable = svc.AreAllMembersReady();
            }
        }

        private void RefreshMembers()
        {
            if (memberListContent != null && memberItemPrefab != null)
            {
                foreach (var go in spawnedMemberItems) Destroy(go);
                spawnedMemberItems.Clear();

                foreach (var m in svc.Members)
                {
                    GameObject row = Instantiate(memberItemPrefab, memberListContent);
                    row.SetActive(true);
                    string name = (m.isOwner ? "★ " : "") + m.personaName + (m.isLocal ? "  (나)" : "");
                    SetChildText(row.transform, "Name", name);
                    Text status = SetChildText(row.transform, "Status", m.isReady ? "준비 완료" : "대기 중");
                    if (status) status.color = m.isReady ? readyColor : waitingColor;
                    spawnedMemberItems.Add(row);
                }

                int limit = svc.MemberLimit;
                for (int i = svc.Members.Count; i < limit; i++)
                {
                    GameObject row = Instantiate(memberItemPrefab, memberListContent);
                    row.SetActive(true);
                    Text name = SetChildText(row.transform, "Name", "빈 자리");
                    if (name) name.color = emptySlotColor;
                    SetChildText(row.transform, "Status", "");
                    spawnedMemberItems.Add(row);
                }
            }
            else if (membersText)
            {
                var sb = new StringBuilder();
                foreach (var m in svc.Members)
                {
                    sb.Append(m.isOwner ? "[호스트] " : "");
                    sb.Append(m.personaName);
                    sb.Append(m.isLocal ? " (나)" : "");
                    sb.Append(m.isReady ? "  - 준비 완료" : "  - 대기 중");
                    sb.Append('\n');
                }
                membersText.text = sb.ToString();
            }
        }

        private static Text SetChildText(Transform parent, string childName, string value)
        {
            Transform t = parent.Find(childName);
            Text text = t ? t.GetComponent<Text>() : null;
            if (text) text.text = value;
            return text;
        }

        private void SetInteractable(bool value)
        {
            foreach (var b in new[] { createButton, joinByIdButton, refreshButton, readyButton, startButton, inviteButton, leaveButton, chatSendButton, copyIdButton })
                if (b) b.interactable = value;
        }

        private void SetStatus(string msg, bool isError = false)
        {
            if (!statusText) return;
            statusText.text = msg;
            statusText.color = isError ? statusErrorColor : statusNormalColor;
        }
    }
}
