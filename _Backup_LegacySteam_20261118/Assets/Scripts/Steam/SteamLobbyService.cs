#if STEAMWORKS_NET && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX) && !DISABLESTEAMWORKS
#define STEAM_ENABLED
#endif

using System;
using System.Collections.Generic;
using UnityEngine;
#if STEAM_ENABLED
using System.Text;
using Steamworks;
#endif

namespace MagneticMultiGame.Steam
{
    /// <summary>
    /// Steam Matchmaking 로비 래퍼. 로비 생성/검색/참가/퇴장, 멤버 목록, 준비 상태, 채팅, 초대, 게임 시작 신호를 담당한다.
    /// 외부(UI)에는 Steamworks 타입을 노출하지 않고 ulong / LobbySummary / LobbyMember 만 노출한다.
    ///
    /// 실제 게임 데이터 전송(리슨 서버)은 이 클래스의 책임이 아니다.
    /// OnGameStartRequested(hostSteamId) 를 받은 쪽에서 네트워크 트랜스포트(예: Netcode + Steam transport)를 시작한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteamLobbyService : MonoBehaviour
    {
        [SerializeField] private int defaultMaxMembers = 4;
        [Tooltip("다른 버전 클라이언트끼리 매칭되지 않도록 로비 검색 필터에 사용")]
        [SerializeField] private string gameVersion = "0.1.0";
        [SerializeField] private int lobbyListMaxResults = 50;

        public static SteamLobbyService Instance { get; private set; }

        // ---- 상태 ----
        public bool IsAvailable => SteamManager.Initialized && callbacksRegistered;
        public bool InLobby => CurrentLobbyId != 0;
        public ulong CurrentLobbyId { get; private set; }
        public ulong OwnerSteamId { get; private set; }
        public bool IsHost => InLobby && SteamManager.Instance != null && OwnerSteamId == SteamManager.Instance.LocalSteamId;
        public bool IsBusy { get; private set; }
        public string GameVersion => gameVersion;

        /// <summary>현재 로비의 최대 인원 (로비 밖이면 0)</summary>
        public int MemberLimit
        {
            get
            {
#if STEAM_ENABLED
                if (InLobby && SteamManager.Initialized)
                    return SteamMatchmaking.GetLobbyMemberLimit(new CSteamID(CurrentLobbyId));
#endif
                return 0;
            }
        }

        private readonly List<LobbySummary> lobbyList = new List<LobbySummary>();
        private readonly List<LobbyMember> members = new List<LobbyMember>();
        public IReadOnlyList<LobbySummary> LobbyList => lobbyList;
        public IReadOnlyList<LobbyMember> Members => members;

        // ---- 이벤트 ----
        public event Action<ulong> OnLobbyEntered;
        public event Action OnLobbyLeft;
        public event Action<IReadOnlyList<LobbySummary>> OnLobbyListUpdated;
        public event Action<IReadOnlyList<LobbyMember>> OnMembersChanged;
        public event Action OnLobbyDataChanged;
        public event Action<LobbyMember, string> OnChatMessage;
        /// <summary>호스트가 게임 시작을 선언함. 인자: 리슨 서버 호스트 SteamID</summary>
        public event Action<ulong> OnGameStartRequested;
        public event Action<string> OnError;

        private bool callbacksRegistered;
        private bool gameStartRaised;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        private void Awake()
        {
            if (Instance != null && Instance != this) return; // 중복 오브젝트는 SteamManager 가 제거
            Instance = this;
        }

        private void Start()
        {
            if (Instance != this) return;

            if (!SteamManager.Initialized)
            {
                SteamLog.Warn("SteamLobbyService: Steam이 초기화되지 않아 로비 기능을 비활성화합니다. 원인: " + SteamManager.LastInitError);
                return;
            }
#if STEAM_ENABLED
            RegisterCallbacks();
            HandleCommandLineJoin();
#endif
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            if (InLobby) LeaveLobby();
            Instance = null;
#if STEAM_ENABLED
            UnregisterCallbacks();
#endif
        }

        /// <summary>SteamManager 가 SteamAPI.Shutdown() 직전에 호출. 로비 퇴장 + 콜백 해제.</summary>
        internal void HandleSteamShutdown()
        {
            if (InLobby) LeaveLobby();
#if STEAM_ENABLED
            UnregisterCallbacks();
#endif
        }

        private void RaiseError(string msg)
        {
            IsBusy = false;
            SteamLog.Error(msg);
            OnError?.Invoke(msg);
        }

#if STEAM_ENABLED
        // =====================================================================
        // Callbacks
        // =====================================================================
        private CallResult<LobbyCreated_t> lobbyCreatedResult;
        private CallResult<LobbyMatchList_t> lobbyMatchListResult;
        private Callback<LobbyEnter_t> lobbyEnterCb;
        private Callback<GameLobbyJoinRequested_t> joinRequestedCb;
        private Callback<GameRichPresenceJoinRequested_t> richPresenceJoinCb;
        private Callback<LobbyChatUpdate_t> chatUpdateCb;
        private Callback<LobbyDataUpdate_t> dataUpdateCb;
        private Callback<LobbyChatMsg_t> chatMsgCb;
        private Callback<PersonaStateChange_t> personaChangeCb;

        private readonly byte[] chatBuffer = new byte[4096];

        private void RegisterCallbacks()
        {
            lobbyCreatedResult = CallResult<LobbyCreated_t>.Create(OnLobbyCreatedResult);
            lobbyMatchListResult = CallResult<LobbyMatchList_t>.Create(OnLobbyMatchListResult);
            lobbyEnterCb = Callback<LobbyEnter_t>.Create(OnLobbyEnterCb);
            joinRequestedCb = Callback<GameLobbyJoinRequested_t>.Create(OnGameLobbyJoinRequested);
            richPresenceJoinCb = Callback<GameRichPresenceJoinRequested_t>.Create(OnRichPresenceJoinRequested);
            chatUpdateCb = Callback<LobbyChatUpdate_t>.Create(OnLobbyChatUpdate);
            dataUpdateCb = Callback<LobbyDataUpdate_t>.Create(OnLobbyDataUpdate);
            chatMsgCb = Callback<LobbyChatMsg_t>.Create(OnLobbyChatMsg);
            personaChangeCb = Callback<PersonaStateChange_t>.Create(OnPersonaStateChange);
            callbacksRegistered = true;
            SteamLog.Info("SteamLobbyService: callbacks registered.");
        }

        private void UnregisterCallbacks()
        {
            if (!callbacksRegistered) return;
            lobbyCreatedResult?.Dispose();
            lobbyMatchListResult?.Dispose();
            lobbyEnterCb?.Dispose();
            joinRequestedCb?.Dispose();
            richPresenceJoinCb?.Dispose();
            chatUpdateCb?.Dispose();
            dataUpdateCb?.Dispose();
            chatMsgCb?.Dispose();
            personaChangeCb?.Dispose();
            callbacksRegistered = false;
        }

        /// <summary>게임이 꺼진 상태에서 친구 초대를 수락하면 "+connect_lobby &lt;id&gt;" 인자로 실행된다.</summary>
        private void HandleCommandLineJoin()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id))
                {
                    SteamLog.Info($"Command line +connect_lobby {id}");
                    JoinLobby(id);
                    return;
                }
            }
        }
#endif

        // =====================================================================
        // Public API
        // =====================================================================
        public void CreateLobby(string lobbyName, LobbyVisibility visibility = LobbyVisibility.Public, int maxMembers = -1)
        {
            if (!CheckAvailable("CreateLobby")) return;
            if (InLobby) LeaveLobby();
#if STEAM_ENABLED
            pendingLobbyName = string.IsNullOrWhiteSpace(lobbyName) ? $"{SteamManager.Instance.LocalPersonaName}'s Lobby" : lobbyName;
            int max = maxMembers > 0 ? maxMembers : defaultMaxMembers;
            IsBusy = true;
            SteamLog.Info($"CreateLobby name='{pendingLobbyName}' visibility={visibility} max={max}");
            SteamAPICall_t call = SteamMatchmaking.CreateLobby(ToSteam(visibility), max);
            lobbyCreatedResult.Set(call);
#endif
        }

        public void RequestLobbyList()
        {
            if (!CheckAvailable("RequestLobbyList")) return;
#if STEAM_ENABLED
            IsBusy = true;
            // 필터는 RequestLobbyList 직전에 매번 추가해야 한다 (호출 후 초기화됨)
            SteamMatchmaking.AddRequestLobbyListStringFilter(LobbyKeys.Game, LobbyKeys.GameValue, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter(LobbyKeys.Version, gameVersion, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter(LobbyKeys.State, LobbyKeys.StateWaiting, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(lobbyListMaxResults);
            SteamLog.Info($"RequestLobbyList (game={LobbyKeys.GameValue}, version={gameVersion})");
            lobbyMatchListResult.Set(SteamMatchmaking.RequestLobbyList());
#endif
        }

        public void JoinLobby(ulong lobbyId)
        {
            if (!CheckAvailable("JoinLobby")) return;
            if (lobbyId == 0) { RaiseError("JoinLobby: 잘못된 로비 ID(0)"); return; }
            if (lobbyId == CurrentLobbyId) { SteamLog.Info("이미 해당 로비에 있습니다."); return; }
            if (InLobby) LeaveLobby();
#if STEAM_ENABLED
            IsBusy = true;
            SteamLog.Info($"JoinLobby {lobbyId}");
            SteamMatchmaking.JoinLobby(new CSteamID(lobbyId)); // 결과는 LobbyEnter_t 콜백으로 수신
#endif
        }

        public void LeaveLobby()
        {
            if (!InLobby) return;
#if STEAM_ENABLED
            if (SteamManager.Initialized)
            {
                SteamLog.Info($"LeaveLobby {CurrentLobbyId}");
                SteamMatchmaking.LeaveLobby(new CSteamID(CurrentLobbyId));
                SteamFriends.ClearRichPresence();
            }
#endif
            CurrentLobbyId = 0;
            OwnerSteamId = 0;
            gameStartRaised = false;
            members.Clear();
            OnLobbyLeft?.Invoke();
            OnMembersChanged?.Invoke(members);
        }

        public void SetReady(bool ready)
        {
            if (!InLobby || !SteamManager.Initialized) return;
#if STEAM_ENABLED
            SteamMatchmaking.SetLobbyMemberData(new CSteamID(CurrentLobbyId), LobbyKeys.Ready, ready ? "1" : "0");
            SteamLog.Info($"SetReady {ready}");
#endif
        }

        public bool IsLocalReady()
        {
            ulong me = SteamManager.Instance != null ? SteamManager.Instance.LocalSteamId : 0;
            foreach (var m in members) if (m.steamId == me) return m.isReady;
            return false;
        }

        public bool AreAllMembersReady()
        {
            if (members.Count == 0) return false;
            foreach (var m in members) if (!m.isReady) return false;
            return true;
        }

        public void SendChat(string message)
        {
            if (!InLobby || string.IsNullOrEmpty(message) || !SteamManager.Initialized) return;
#if STEAM_ENABLED
            byte[] bytes = Encoding.UTF8.GetBytes(message + "\0");
            if (!SteamMatchmaking.SendLobbyChatMsg(new CSteamID(CurrentLobbyId), bytes, bytes.Length))
                RaiseError("SendLobbyChatMsg 실패");
#endif
        }

        /// <summary>Steam 오버레이의 친구 초대 창을 연다. (오버레이가 꺼져 있으면 동작 안 함: 에디터 등)</summary>
        public void OpenInviteDialog()
        {
            if (!InLobby || !SteamManager.Initialized) return;
#if STEAM_ENABLED
            if (!SteamUtils.IsOverlayEnabled())
                SteamLog.Warn("Steam 오버레이가 비활성 상태입니다 (에디터 실행 시 일반적). 초대 창이 보이지 않을 수 있습니다.");
            SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(CurrentLobbyId));
#endif
        }

        /// <summary>호스트 전용. 모든 멤버에게 게임 시작을 알린다. 실제 접속은 OnGameStartRequested 구독자가 처리.</summary>
        public void StartGame(bool requireAllReady = true)
        {
            if (!InLobby) return;
            if (!IsHost) { RaiseError("StartGame: 호스트만 게임을 시작할 수 있습니다."); return; }
            if (requireAllReady && !AreAllMembersReady()) { RaiseError("StartGame: 모든 멤버가 준비되지 않았습니다."); return; }
#if STEAM_ENABLED
            var lobby = new CSteamID(CurrentLobbyId);
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.GameServer, SteamManager.Instance.LocalSteamId.ToString());
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.State, LobbyKeys.StateStarting);
            SteamMatchmaking.SetLobbyJoinable(lobby, false);
            SteamLog.Info("StartGame: lobby state -> starting");
            // 호스트 자신에게도 LobbyDataUpdate_t 가 오지만, 즉시 반영을 위해 직접 확인
            CheckGameStart();
#endif
        }

        /// <summary>디버그용: 현재 로비의 모든 키/값</summary>
        public Dictionary<string, string> GetAllLobbyData()
        {
            var dict = new Dictionary<string, string>();
#if STEAM_ENABLED
            if (!InLobby || !SteamManager.Initialized) return dict;
            var lobby = new CSteamID(CurrentLobbyId);
            int count = SteamMatchmaking.GetLobbyDataCount(lobby);
            for (int i = 0; i < count; i++)
            {
                if (SteamMatchmaking.GetLobbyDataByIndex(lobby, i, out string key, Constants.k_nMaxLobbyKeyLength,
                        out string value, Constants.k_cubChatMetadataMax))
                    dict[key] = value;
            }
#endif
            return dict;
        }

        public string GetLobbyData(string key)
        {
#if STEAM_ENABLED
            if (InLobby && SteamManager.Initialized)
                return SteamMatchmaking.GetLobbyData(new CSteamID(CurrentLobbyId), key);
#endif
            return string.Empty;
        }

        private bool CheckAvailable(string op)
        {
            if (IsAvailable) return true;
            RaiseError($"{op}: Steam 로비를 사용할 수 없습니다. ({SteamManager.LastInitError})");
            return false;
        }

#if STEAM_ENABLED
        // =====================================================================
        // Handlers
        // =====================================================================
        private string pendingLobbyName;

        private static ELobbyType ToSteam(LobbyVisibility v)
        {
            switch (v)
            {
                case LobbyVisibility.Private: return ELobbyType.k_ELobbyTypePrivate;
                case LobbyVisibility.FriendsOnly: return ELobbyType.k_ELobbyTypeFriendsOnly;
                case LobbyVisibility.Invisible: return ELobbyType.k_ELobbyTypeInvisible;
                default: return ELobbyType.k_ELobbyTypePublic;
            }
        }

        private void OnLobbyCreatedResult(LobbyCreated_t data, bool ioFailure)
        {
            if (ioFailure || data.m_eResult != EResult.k_EResultOK)
            {
                RaiseError($"CreateLobby 실패: result={data.m_eResult}, ioFailure={ioFailure}");
                return;
            }

            var lobby = new CSteamID(data.m_ulSteamIDLobby);
            var sm = SteamManager.Instance;
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.Game, LobbyKeys.GameValue);
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.Name, pendingLobbyName);
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.Version, gameVersion);
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.HostSteamId, sm.LocalSteamId.ToString());
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.HostName, sm.LocalPersonaName);
            SteamMatchmaking.SetLobbyData(lobby, LobbyKeys.State, LobbyKeys.StateWaiting);
            SteamLog.Info($"Lobby created: {data.m_ulSteamIDLobby}");
            // 입장 처리(CurrentLobbyId 설정 등)는 LobbyEnter_t 에서 공통으로 처리
        }

        private void OnLobbyMatchListResult(LobbyMatchList_t data, bool ioFailure)
        {
            IsBusy = false;
            lobbyList.Clear();
            if (ioFailure)
            {
                RaiseError("RequestLobbyList IO 실패");
                OnLobbyListUpdated?.Invoke(lobbyList);
                return;
            }

            for (int i = 0; i < data.m_nLobbiesMatching; i++)
            {
                CSteamID id = SteamMatchmaking.GetLobbyByIndex(i);
                lobbyList.Add(new LobbySummary
                {
                    lobbyId = id.m_SteamID,
                    name = SteamMatchmaking.GetLobbyData(id, LobbyKeys.Name),
                    hostName = SteamMatchmaking.GetLobbyData(id, LobbyKeys.HostName),
                    version = SteamMatchmaking.GetLobbyData(id, LobbyKeys.Version),
                    state = SteamMatchmaking.GetLobbyData(id, LobbyKeys.State),
                    memberCount = SteamMatchmaking.GetNumLobbyMembers(id),
                    maxMembers = SteamMatchmaking.GetLobbyMemberLimit(id),
                });
            }

            SteamLog.Info($"Lobby list received: {lobbyList.Count}");
            OnLobbyListUpdated?.Invoke(lobbyList);
        }

        private void OnLobbyEnterCb(LobbyEnter_t data)
        {
            IsBusy = false;
            var response = (EChatRoomEnterResponse)data.m_EChatRoomEnterResponse;
            if (response != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                RaiseError($"로비 입장 실패: {response} (lobby={data.m_ulSteamIDLobby})");
                return;
            }

            var lobby = new CSteamID(data.m_ulSteamIDLobby);
            CurrentLobbyId = data.m_ulSteamIDLobby;
            OwnerSteamId = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
            gameStartRaised = false;

            // 호스트가 아니면 버전 확인 (초대로 들어온 경우 검색 필터를 거치지 않음)
            if (!IsHost)
            {
                string lobbyVersion = SteamMatchmaking.GetLobbyData(lobby, LobbyKeys.Version);
                if (!string.IsNullOrEmpty(lobbyVersion) && lobbyVersion != gameVersion)
                {
                    RaiseError($"버전 불일치: lobby={lobbyVersion}, local={gameVersion}. 로비에서 나갑니다.");
                    LeaveLobby();
                    return;
                }
            }

            SteamMatchmaking.SetLobbyMemberData(lobby, LobbyKeys.Ready, "0");
            // 친구 목록의 "게임 참가" / 게임 미실행 상태에서 초대 수락 시 사용
            SteamFriends.SetRichPresence("connect", $"+connect_lobby {CurrentLobbyId}");

            SteamLog.Info($"Entered lobby {CurrentLobbyId}. owner={OwnerSteamId}, isHost={IsHost}, locked={data.m_bLocked}");
            RefreshMembers();
            OnLobbyEntered?.Invoke(CurrentLobbyId);
            CheckGameStart();
        }

        private void OnGameLobbyJoinRequested(GameLobbyJoinRequested_t data)
        {
            SteamLog.Info($"GameLobbyJoinRequested: lobby={data.m_steamIDLobby.m_SteamID}, friend={data.m_steamIDFriend.m_SteamID}");
            JoinLobby(data.m_steamIDLobby.m_SteamID);
        }

        private void OnRichPresenceJoinRequested(GameRichPresenceJoinRequested_t data)
        {
            SteamLog.Info($"GameRichPresenceJoinRequested: connect='{data.m_rgchConnect}'");
            string[] parts = (data.m_rgchConnect ?? string.Empty).Split(' ');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (parts[i] == "+connect_lobby" && ulong.TryParse(parts[i + 1], out ulong id))
                {
                    JoinLobby(id);
                    return;
                }
            }
        }

        private void OnLobbyChatUpdate(LobbyChatUpdate_t data)
        {
            if (data.m_ulSteamIDLobby != CurrentLobbyId) return;
            var change = (EChatMemberStateChange)data.m_rgfChatMemberStateChange;
            SteamLog.Info($"LobbyChatUpdate: user={data.m_ulSteamIDUserChanged} change={change}");

            ulong prevOwner = OwnerSteamId;
            OwnerSteamId = SteamMatchmaking.GetLobbyOwner(new CSteamID(CurrentLobbyId)).m_SteamID;
            if (prevOwner != OwnerSteamId)
                SteamLog.Warn($"로비 소유자 변경: {prevOwner} -> {OwnerSteamId} (isHost={IsHost})");

            RefreshMembers();
        }

        private void OnLobbyDataUpdate(LobbyDataUpdate_t data)
        {
            if (data.m_ulSteamIDLobby != CurrentLobbyId) return; // 목록용 데이터 요청 결과 등은 무시
            if (data.m_bSuccess == 0)
            {
                SteamLog.Warn($"LobbyDataUpdate 실패 (member={data.m_ulSteamIDMember})");
                return;
            }

            if (data.m_ulSteamIDMember == data.m_ulSteamIDLobby)
            {
                OnLobbyDataChanged?.Invoke();
                CheckGameStart();
            }
            else
            {
                RefreshMembers();
            }
        }

        private void OnLobbyChatMsg(LobbyChatMsg_t data)
        {
            if (data.m_ulSteamIDLobby != CurrentLobbyId) return;
            int len = SteamMatchmaking.GetLobbyChatEntry(new CSteamID(CurrentLobbyId), (int)data.m_iChatID,
                out CSteamID sender, chatBuffer, chatBuffer.Length, out EChatEntryType type);
            if (len <= 0 || type != EChatEntryType.k_EChatEntryTypeChatMsg) return;

            string text = Encoding.UTF8.GetString(chatBuffer, 0, len).TrimEnd('\0');
            LobbyMember who = FindMember(sender.m_SteamID);
            OnChatMessage?.Invoke(who, text);
        }

        private void OnPersonaStateChange(PersonaStateChange_t data)
        {
            // 멤버 닉네임이 늦게 도착하는 경우("[unknown]") 갱신
            if (!InLobby) return;
            foreach (var m in members)
            {
                if (m.steamId == data.m_ulSteamID) { RefreshMembers(); return; }
            }
        }

        private void RefreshMembers()
        {
            members.Clear();
            if (!InLobby) { OnMembersChanged?.Invoke(members); return; }

            var lobby = new CSteamID(CurrentLobbyId);
            ulong me = SteamManager.Instance.LocalSteamId;
            int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
            for (int i = 0; i < count; i++)
            {
                CSteamID id = SteamMatchmaking.GetLobbyMemberByIndex(lobby, i);
                members.Add(new LobbyMember
                {
                    steamId = id.m_SteamID,
                    personaName = SteamFriends.GetFriendPersonaName(id),
                    isReady = SteamMatchmaking.GetLobbyMemberData(lobby, id, LobbyKeys.Ready) == "1",
                    isOwner = id.m_SteamID == OwnerSteamId,
                    isLocal = id.m_SteamID == me,
                });
            }
            OnMembersChanged?.Invoke(members);
        }

        private LobbyMember FindMember(ulong steamId)
        {
            foreach (var m in members) if (m.steamId == steamId) return m;
            return new LobbyMember { steamId = steamId, personaName = SteamFriends.GetFriendPersonaName(new CSteamID(steamId)) };
        }

        private void CheckGameStart()
        {
            if (gameStartRaised || !InLobby) return;
            var lobby = new CSteamID(CurrentLobbyId);
            if (SteamMatchmaking.GetLobbyData(lobby, LobbyKeys.State) != LobbyKeys.StateStarting) return;
            if (!ulong.TryParse(SteamMatchmaking.GetLobbyData(lobby, LobbyKeys.GameServer), out ulong hostId) || hostId == 0) return;

            gameStartRaised = true;
            SteamLog.Info($"Game start requested. listen server host={hostId}");
            OnGameStartRequested?.Invoke(hostId);
        }
#endif
    }
}
