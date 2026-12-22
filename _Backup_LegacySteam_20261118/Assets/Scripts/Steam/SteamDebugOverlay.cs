using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagneticMultiGame.Steam
{
    /// <summary>
    /// IMGUI 기반 Steam 디버그 패널. F1 로 토글.
    /// 로비 UI가 완성되기 전에도 로비 생성/검색/참가/준비/시작/초대를 테스트할 수 있다.
    /// 릴리즈 빌드에서는 enableInReleaseBuild 가 false 면 자동으로 비활성화된다.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteamDebugOverlay : MonoBehaviour
    {
        [SerializeField] private bool visibleOnStart = true;
        [SerializeField] private bool enableInReleaseBuild = false;

        [Header("Size")]
        [Tooltip("화면 높이가 이 값일 때 배율 1. 1080p 에서는 자동으로 2배가 된다.")]
        [SerializeField] private float referenceHeight = 540f;
        [Tooltip("추가 배율. 실행 중 F2(축소) / F3(확대) 로 조절")]
        [SerializeField, Range(0.5f, 4f)] private float uiScale = 1f;
        [Tooltip("패널 폭 (배율 적용 전 기준)")]
        [SerializeField] private float panelWidth = 600f;

        private static SteamDebugOverlay instance;
        private bool visible;
        private Vector2 scroll;
        private string lobbyName = "";
        private string joinIdText = "";
        private string chatText = "";
        private readonly List<string> chatLog = new List<string>();
        private SteamLobbyService subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        private void Awake()
        {
            if (instance != null && instance != this) { enabled = false; return; }
            instance = this;
            if (!Debug.isDebugBuild && !enableInReleaseBuild) { enabled = false; return; }
            visible = visibleOnStart;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (subscribed != null) subscribed.OnChatMessage -= HandleChat;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f1Key.wasPressedThisFrame) visible = !visible;
                if (kb.f2Key.wasPressedThisFrame) uiScale = Mathf.Max(0.5f, uiScale - 0.1f);
                if (kb.f3Key.wasPressedThisFrame) uiScale = Mathf.Min(4f, uiScale + 0.1f);
            }

            var svc = SteamLobbyService.Instance;
            if (svc != null && subscribed != svc)
            {
                if (subscribed != null) subscribed.OnChatMessage -= HandleChat;
                subscribed = svc;
                subscribed.OnChatMessage += HandleChat;
            }
        }

        private void HandleChat(LobbyMember who, string text)
        {
            chatLog.Add($"{who.personaName}: {text}");
            if (chatLog.Count > 20) chatLog.RemoveAt(0);
        }

        private void OnGUI()
        {
            if (!visible) return;

            // 해상도에 비례해 GUI 전체(글자·버튼·여백)를 확대. 마우스 입력도 함께 변환된다.
            float scale = Mathf.Max(0.5f, Screen.height / Mathf.Max(1f, referenceHeight) * uiScale);
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float virtualW = Screen.width / scale;
            float virtualH = Screen.height / scale;

            float w = Mathf.Min(panelWidth, virtualW - 20);
            GUILayout.BeginArea(new Rect(10, 10, w, virtualH - 20), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label($"<b>Steam Debug</b>  (F1 토글 / F2·F3 크기 x{scale:0.0})", Rich());
            DrawStatus();
            GUILayout.Space(6);

            var svc = SteamLobbyService.Instance;
            if (svc == null)
            {
                GUILayout.Label("SteamLobbyService 없음");
            }
            else if (!svc.IsAvailable)
            {
                GUILayout.Label("로비 기능 비활성 (Steam 미초기화)");
            }
            else if (!svc.InLobby)
            {
                DrawLobbyBrowser(svc);
            }
            else
            {
                DrawCurrentLobby(svc);
            }

            GUILayout.Space(6);
            GUILayout.Label("<b>Log</b>", Rich());
            var sb = new StringBuilder();
            foreach (var line in SteamLog.Recent) sb.Insert(0, line + "\n"); // 최신이 위
            GUILayout.TextArea(sb.ToString(), GUILayout.Height(160));

            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.matrix = prevMatrix;
        }

        private void DrawStatus()
        {
            var sm = SteamManager.Instance;
            if (sm == null) { GUILayout.Label("SteamManager 없음"); return; }

            if (SteamManager.Initialized)
            {
                GUILayout.Label($"Status: <color=lime>Initialized</color>  AppID {sm.AppId}", Rich());
                GUILayout.Label($"User: {sm.LocalPersonaName} ({sm.LocalSteamId})");
            }
            else
            {
                GUILayout.Label("Status: <color=red>Not initialized</color>", Rich());
                GUILayout.Label(SteamManager.LastInitError, Wrap());
            }
        }

        private void DrawLobbyBrowser(SteamLobbyService svc)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(45));
            lobbyName = GUILayout.TextField(lobbyName);
            GUI.enabled = !svc.IsBusy;
            if (GUILayout.Button("Create Public", GUILayout.Width(110))) svc.CreateLobby(lobbyName, LobbyVisibility.Public);
            if (GUILayout.Button("Friends", GUILayout.Width(70))) svc.CreateLobby(lobbyName, LobbyVisibility.FriendsOnly);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Lobby ID", GUILayout.Width(60));
            joinIdText = GUILayout.TextField(joinIdText);
            if (GUILayout.Button("Join ID", GUILayout.Width(70)) && ulong.TryParse(joinIdText.Trim(), out ulong id)) svc.JoinLobby(id);
            GUILayout.EndHorizontal();

            GUI.enabled = !svc.IsBusy;
            if (GUILayout.Button(svc.IsBusy ? "Working..." : "Refresh Lobby List")) svc.RequestLobbyList();
            GUI.enabled = true;

            foreach (var l in svc.LobbyList)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{l.name}  {l.memberCount}/{l.maxMembers}  ({l.hostName})");
                if (GUILayout.Button("Join", GUILayout.Width(50))) svc.JoinLobby(l.lobbyId);
                GUILayout.EndHorizontal();
            }
        }

        private void DrawCurrentLobby(SteamLobbyService svc)
        {
            GUILayout.Label($"<b>Lobby</b> {svc.GetLobbyData(LobbyKeys.Name)}", Rich());
            GUILayout.BeginHorizontal();
            GUILayout.Label($"ID: {svc.CurrentLobbyId}");
            if (GUILayout.Button("Copy", GUILayout.Width(50))) GUIUtility.systemCopyBuffer = svc.CurrentLobbyId.ToString();
            GUILayout.EndHorizontal();
            GUILayout.Label($"Owner: {svc.OwnerSteamId}  IsHost: {svc.IsHost}");

            GUILayout.Label("<b>Members</b>", Rich());
            foreach (var m in svc.Members)
            {
                string tag = (m.isOwner ? "[H] " : "") + (m.isLocal ? "(me) " : "");
                string ready = m.isReady ? "<color=lime>READY</color>" : "<color=orange>waiting</color>";
                GUILayout.Label($"  {tag}{m.personaName} ({m.steamId}) {ready}", Rich());
            }

            GUILayout.BeginHorizontal();
            bool localReady = svc.IsLocalReady();
            if (GUILayout.Button(localReady ? "Unready" : "Ready")) svc.SetReady(!localReady);
            if (GUILayout.Button("Invite (Overlay)")) svc.OpenInviteDialog();
            GUI.enabled = svc.IsHost;
            if (GUILayout.Button("Start")) svc.StartGame();
            if (GUILayout.Button("Force Start")) svc.StartGame(false);
            GUI.enabled = true;
            if (GUILayout.Button("Leave")) svc.LeaveLobby();
            GUILayout.EndHorizontal();

            GUILayout.Label("<b>Lobby Data</b>", Rich());
            foreach (var kv in svc.GetAllLobbyData()) GUILayout.Label($"  {kv.Key} = {kv.Value}");

            GUILayout.Label("<b>Chat</b>", Rich());
            foreach (var c in chatLog) GUILayout.Label("  " + c);
            GUILayout.BeginHorizontal();
            chatText = GUILayout.TextField(chatText);
            if (GUILayout.Button("Send", GUILayout.Width(60)) && chatText.Length > 0)
            {
                svc.SendChat(chatText);
                chatText = "";
            }
            GUILayout.EndHorizontal();
        }

        private static GUIStyle richStyle, wrapStyle;
        private static GUIStyle Rich() => richStyle ??= new GUIStyle(GUI.skin.label) { richText = true };
        private static GUIStyle Wrap() => wrapStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
    }
}
