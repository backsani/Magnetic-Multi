using System;
using System.Collections.Generic;
using UnityEngine;

// NOTE: 이 파일은 Steamworks 타입을 사용하지 않는다.
// UI(Assembly-CSharp) 쪽은 이 타입들만 사용하므로, Steamworks.NET 패키지가 없어도 컴파일된다.
namespace MagneticMultiGame.Steam
{
    /// <summary>로비 공개 범위 (Steamworks ELobbyType 래핑)</summary>
    public enum LobbyVisibility
    {
        Private,
        FriendsOnly,
        Public,
        Invisible,
    }

    /// <summary>로비 목록에 표시할 요약 정보</summary>
    [Serializable]
    public struct LobbySummary
    {
        public ulong lobbyId;
        public string name;
        public string hostName;
        public string version;
        public string state;
        public int memberCount;
        public int maxMembers;

        public override string ToString() =>
            $"{name} ({memberCount}/{maxMembers}) host={hostName} v{version} [{state}] id={lobbyId}";
    }

    /// <summary>현재 로비에 있는 멤버 정보</summary>
    [Serializable]
    public struct LobbyMember
    {
        public ulong steamId;
        public string personaName;
        public bool isReady;
        public bool isOwner;
        public bool isLocal;
    }

    /// <summary>로비/멤버 메타데이터 키. Spacewar(480) 같은 공용 AppID에서 우리 로비만 거르기 위해 game 키를 둔다.</summary>
    public static class LobbyKeys
    {
        public const string Game = "mmg_game";
        public const string GameValue = "MagneticMultiGame";
        public const string Name = "name";
        public const string Version = "version";
        public const string HostSteamId = "host";
        public const string HostName = "host_name";
        public const string State = "state";
        public const string GameServer = "game_server"; // 리슨 서버 호스트 SteamID (게임 시작 시 기록)

        // member data
        public const string Ready = "ready";

        // state 값
        public const string StateWaiting = "waiting";
        public const string StateStarting = "starting";
    }

    /// <summary>
    /// Steam 관련 로그를 한 곳에 모은다. Console 출력 + 디버그 오버레이용 링버퍼.
    /// 콘솔에서 "[Steam]" 으로 필터링하면 Steam 관련 로그만 볼 수 있다.
    /// </summary>
    public static class SteamLog
    {
        public const string Prefix = "[Steam]";
        private const int Capacity = 64;
        private static readonly LinkedList<string> buffer = new LinkedList<string>();

        public static bool Verbose = true;
        public static IEnumerable<string> Recent => buffer;
        public static event Action<string> OnLogged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            buffer.Clear();
            OnLogged = null;
            Verbose = true;
        }

        public static void Info(string msg)
        {
            Push("I", msg);
            if (Verbose) Debug.Log($"{Prefix} {msg}");
        }

        public static void Warn(string msg)
        {
            Push("W", msg);
            Debug.LogWarning($"{Prefix} {msg}");
        }

        public static void Error(string msg)
        {
            Push("E", msg);
            Debug.LogError($"{Prefix} {msg}");
        }

        private static void Push(string level, string msg)
        {
            string line = $"{DateTime.Now:HH:mm:ss} {level} {msg}";
            buffer.AddLast(line);
            while (buffer.Count > Capacity) buffer.RemoveFirst();
            OnLogged?.Invoke(line);
        }
    }
}
