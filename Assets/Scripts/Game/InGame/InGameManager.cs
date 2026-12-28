using System;
using System.Collections;
using System.Collections.Generic;
using Magnetic.SteamLobby;
using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Player;
using MagneticMultiGame.Game.Puzzle;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MagneticMultiGame.Game.InGame
{
    /// <summary>
    /// InGame 씬의 스테이지 관리자 (네트워크 오브젝트가 아닌 일반 컴포넌트).
    ///
    /// 호스트(리슨 서버)
    /// - 로비에서 고른 스테이지(.map)부터 시작. 지형을 그리고, 오브젝트 레이어의 프리팹을 네트워크 생성,
    ///   맵 바이너리를 참가자에게 보내고, 플레이어를 스폰 지점에 놓는다.
    /// - 누군가 쓰러지면 스테이지 전체를 다시 불러온다 (오브젝트 재생성 + 모두 스폰 지점으로).
    /// - 모두 목표 문에 들어가면 클리어 → 파일 이름 순서상 다음 스테이지 → 마지막이면 로비로.
    ///
    /// 참가자
    /// - 씬을 다 불러오면 "준비됨" 을 보내고, 호스트가 보낸 맵 바이너리로 지형을 그린다.
    /// - 맵 오브젝트는 같은 맵 바이너리의 데이터로 인스펙터 값을 복원한다 (MapObject).
    /// </summary>
    public class InGameManager : MonoBehaviour
    {
        public const string MapMessage = "MMG_Map";
        public const string ReadyMessage = "MMG_Ready";
        public const string EventMessage = "MMG_Event";

        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private MapObjectRegistry objectRegistry;
        [SerializeField] private MapRenderer mapRenderer;
        [Tooltip("클리어 후 다음 스테이지까지 기다리는 시간 (초)")]
        [SerializeField] private float clearDelay = 2.5f;
        [Tooltip("쓰러진 뒤 재시작까지 기다리는 시간 (초)")]
        [SerializeField] private float resetDelay = 0.8f;
        [Tooltip("네트워크 없이 씬을 직접 열었을 때 미리보기로 그릴 맵")]
        [SerializeField] private string previewMapFile = "Stage01.map";

        [Header("테스트 (에디터·Development Build 전용)")]
        [Tooltip("호스트가 마우스로 조작하는 테스트 플레이어를 놓는다 (좌클릭 드래그 이동, 우클릭 극 전환). 맵에 TestPlayer 칸이 있으면 그 칸마다, 없으면 첫 번째 스테이지에 하나")]
        [SerializeField] private bool spawnTestPlayer = true;
        [SerializeField] private Color testPlayerColor = new Color(0.55f, 0.55f, 0.55f);

        public static InGameManager Instance { get; private set; }
        /// <summary>화면 중앙 알림 (스테이지 시작·클리어·재시작)</summary>
        public static event Action<string> OnBanner;

        public MapData CurrentMap => MapContext.Map;
        public string CurrentMapName => MapContext.Map != null ? MapContext.Map.name : "";

        private NetworkManager nm;
        private bool handlersRegistered;

        // 호스트 상태
        private byte[] mapBytes;
        private string currentStageFile;
        private int serial;
        private bool firstStageLoaded; // 첫 스테이지는 참가자 접속 전이라 시작 명단으로 인원을 센다
        private readonly List<NetworkObject> spawnedObjects = new List<NetworkObject>();
        private readonly HashSet<ulong> spawnedClients = new HashSet<ulong>();
        private bool busy;           // 재시작·클리어 진행 중
        private float deathGuardUntil;
        private readonly List<PlayerController> testPlayers = new List<PlayerController>();

        private void Awake()
        {
            Instance = this;
            if (mapRenderer == null) mapRenderer = GetComponentInChildren<MapRenderer>();
        }

        private void Start()
        {
            PuzzleChannels.Reset();
            nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening)
            {
                Debug.LogWarning("[게임] 네트워크 세션 없이 InGame 씬을 열었습니다. 지형 미리보기만 표시합니다. 로비에서 게임을 시작하세요.");
                byte[] preview = MapLibrary.LoadBytes(previewMapFile);
                if (preview != null) ApplyMap(preview, 1, 0, 0);
                return;
            }

            nm.CustomMessagingManager.RegisterNamedMessageHandler(MapMessage, OnMapMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(ReadyMessage, OnReadyMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(EventMessage, OnEventMessage);
            handlersRegistered = true;

            if (nm.IsServer)
            {
                nm.SceneManager.OnLoadComplete += OnClientLoadComplete;
                nm.SceneManager.OnSynchronizeComplete += OnClientSynchronized;
                nm.OnClientDisconnectCallback += OnClientDisconnected;

                string file = ServerManager.Instance != null ? ServerManager.Instance.GetSessionData(GameSessionKeys.Map) : null;
                if (!ServerLoadStage(file))
                {
                    var stages = MapLibrary.ListStageFiles();
                    if (stages.Count == 0 || !ServerLoadStage(stages[0]))
                        Debug.LogError("[게임] 사용할 수 있는 스테이지가 없습니다. StreamingAssets/Maps 에 .map 파일을 넣으세요.");
                }
                SpawnPlayerFor(NetworkManager.ServerClientId);
            }
            else
            {
                using (var writer = new FastBufferWriter(1, Allocator.Temp))
                    nm.CustomMessagingManager.SendNamedMessage(ReadyMessage, NetworkManager.ServerClientId, writer);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            PlayerAvatar.InputBlocked = false;
            PuzzleChannels.Reset();
            MapContext.Clear();
            if (nm == null) return;
            if (handlersRegistered && nm.CustomMessagingManager != null)
            {
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(MapMessage);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(ReadyMessage);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(EventMessage);
            }
            if (nm.SceneManager != null)
            {
                nm.SceneManager.OnLoadComplete -= OnClientLoadComplete;
                nm.SceneManager.OnSynchronizeComplete -= OnClientSynchronized;
            }
            nm.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        // =====================================================================
        // 맵 적용 (모든 PC)
        // =====================================================================

        private bool ApplyMap(byte[] bytes, int mapSerial, int stageIndex, int stageCount)
        {
            try
            {
                MapData map = MapSerializer.Read(bytes);
                mapBytes = bytes;
                mapRenderer.Build(map);
                MapContext.Set(map, mapSerial, stageIndex, stageCount);
                return true;
            }
            catch (MapFormatException e)
            {
                Debug.LogError("[게임] 맵을 읽지 못했습니다: " + e.Message);
                return false;
            }
        }

        // =====================================================================
        // 스테이지 관리 (호스트)
        // =====================================================================

        /// <summary>호스트: 스테이지를 (다시) 불러온다. 오브젝트 재생성 + 맵 전송 + 플레이어 스폰 지점 이동</summary>
        public bool ServerLoadStage(string fileName)
        {
            if (nm == null || !nm.IsServer) return false;
            byte[] bytes = MapLibrary.LoadBytes(fileName);
            if (bytes == null)
            {
                if (!string.IsNullOrEmpty(fileName)) Debug.LogError($"[게임] 스테이지 파일 '{fileName}' 을 찾을 수 없습니다 ({MapLibrary.MapsFolder}).");
                return false;
            }

            var stages = MapLibrary.ListStageFiles();
            int index = stages.FindIndex(f => string.Equals(f, fileName, StringComparison.OrdinalIgnoreCase));

            int playerCount = ServerStagePlayerCount();
            if (!TryResolveForPlayers(ref bytes, playerCount)) return false;

            DespawnMapObjects();
            PuzzleChannels.Reset();
            serial++;
            if (!ApplyMap(bytes, serial, Mathf.Max(0, index), stages.Count)) return false;
            currentStageFile = fileName;
            firstStageLoaded = true;

            SpawnMapObjects();
            foreach (ulong id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId && spawnedClients.Contains(id)) SendMap(id);

            ResetPlayersToSpawns();
            UpdateTestPlayer();
            busy = false;
            deathGuardUntil = Time.time + 1f;
            Debug.Log($"[게임] 스테이지 '{CurrentMapName}' ({fileName}) 시작 ({playerCount}인 배치). 오브젝트 {spawnedObjects.Count}개.");
            Broadcast(MapContext.StageLabel);
            return true;
        }

        /// <summary>
        /// 호스트: 이번 스테이지 배치에 쓸 인원. 첫 스테이지는 게임을 시작할 때의 로비 명단,
        /// 이후(재시작·다음 스테이지)는 실제 접속 인원. 승인 대기자와 테스트 플레이어는 세지 않는다.
        /// </summary>
        private int ServerStagePlayerCount()
        {
            int count = nm.ConnectedClientsIds.Count;
            if (!firstStageLoaded && ServerManager.Instance != null)
            {
                string roster = ServerManager.Instance.GetSessionData(SessionKeys.Roster);
                count = string.IsNullOrEmpty(roster)
                    ? ServerManager.Instance.PlayerCount
                    : roster.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Length;
            }
            return PlayerCountResolver.Clamp(count);
        }

        /// <summary>호스트: 인원별 값이 있는 맵이면 이번 인원의 배치로 확정한 바이너리로 바꾼다 (참가자에게도 이것을 보냄)</summary>
        private static bool TryResolveForPlayers(ref byte[] bytes, int playerCount)
        {
            try
            {
                MapData source = MapSerializer.Read(bytes);
                MapData resolved = PlayerCountResolver.Resolve(source, playerCount);
                if (!ReferenceEquals(source, resolved)) bytes = MapSerializer.Write(resolved);
                return true;
            }
            catch (MapFormatException e)
            {
                Debug.LogError("[게임] 맵을 읽지 못했습니다: " + e.Message);
                return false;
            }
        }

        /// <summary>호스트: 현재 스테이지 다시 시작 (ESC 메뉴)</summary>
        public void ServerRestartStage()
        {
            if (nm != null && nm.IsServer && !string.IsNullOrEmpty(currentStageFile)) ServerLoadStage(currentStageFile);
        }

        private void SpawnMapObjects()
        {
            MapData map = MapContext.Map;
            for (int i = 0; i < map.objects.Count; i++)
            {
                NetworkObject no = ServerSpawnMapObject(objectRegistry, map.objects[i], i, serial);
                if (no != null) spawnedObjects.Add(no);
            }
        }

        /// <summary>호스트: 맵 오브젝트 하나를 생성·값 적용·네트워크 스폰 (MapEditorPlaytest 도 사용)</summary>
        public static NetworkObject ServerSpawnMapObject(MapObjectRegistry registry, MapObjectData data, int index, int stageSerial)
        {
            GameObject prefab = registry != null ? registry.GetPrefab(data.type) : null;
            if (prefab == null)
            {
                Debug.LogWarning($"[게임] 오브젝트 종류 {data.type} 의 프리팹이 등록되어 있지 않습니다.");
                return null;
            }
            GameObject go = Instantiate(prefab, new Vector3(data.position.x, data.position.y, 0f), Quaternion.identity);
            var mo = go.GetComponent<MapObject>();
            mo.ObjectIndex.Value = index;
            mo.StageSerial.Value = stageSerial;
            mo.Apply(data);
            var no = go.GetComponent<NetworkObject>();
            no.Spawn(destroyWithScene: true);
            return no;
        }

        private void DespawnMapObjects()
        {
            foreach (var no in spawnedObjects)
                if (no != null && no.IsSpawned) no.Despawn(true);
            spawnedObjects.Clear();
            // 맵에서 나온 것이 아닌데 남은 열쇠 등은 없음 (열쇠도 맵 오브젝트)
        }

        private void ResetPlayersToSpawns()
        {
            var players = new List<PlayerController>();
            foreach (var p in PlayerController.All) if (p != null && !p.IsTestDummy.Value) players.Add(p);
            players.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
            for (int i = 0; i < players.Count; i++)
                players[i].ServerResetTo(MapContext.Map.GetSpawnPosition(i));
        }

        /// <summary>호스트: 플레이어가 쓰러짐 → 모두 스테이지 처음부터</summary>
        public void ServerPlayerDied(ulong clientId)
        {
            if (busy || Time.time < deathGuardUntil) return;
            busy = true;
            string name = PlayerName(clientId);
            Broadcast($"{name} 님이 쓰러졌습니다! 다시 시작합니다.");
            StartCoroutine(RestartAfter(resetDelay));
        }

        private IEnumerator RestartAfter(float delay)
        {
            yield return new WaitForSeconds(delay);
            ServerLoadStage(currentStageFile);
        }

        private void Update()
        {
            if (nm == null || !nm.IsServer || busy || MapContext.Map == null) return;
            int real = 0;
            foreach (var p in PlayerController.All)
            {
                if (p == null || p.IsTestDummy.Value) continue;
                if (!p.InGoal.Value) return;
                real++;
            }
            if (real == 0) return;

            busy = true;
            StartCoroutine(ClearRoutine());
        }

        private IEnumerator ClearRoutine()
        {
            Broadcast("스테이지 클리어!");
            yield return new WaitForSeconds(clearDelay);

            string next = MapLibrary.GetNextStage(currentStageFile);
            if (next != null && ServerLoadStage(next)) yield break;

            Broadcast("모든 스테이지를 클리어했습니다!");
            yield return new WaitForSeconds(3f);
            if (ServerManager.Instance != null && ServerManager.Instance.IsHost) ServerManager.Instance.EndGame();
        }

        // =====================================================================
        // 네트워크 메시지
        // =====================================================================

        private void SendMap(ulong clientId)
        {
            if (mapBytes == null || clientId == NetworkManager.ServerClientId) return;
            int size = mapBytes.Length + sizeof(int) * 4;
            using (var writer = new FastBufferWriter(size, Allocator.Temp, size))
            {
                writer.WriteValueSafe(serial);
                writer.WriteValueSafe(MapContext.StageIndex);
                writer.WriteValueSafe(MapContext.StageCount);
                writer.WriteValueSafe(mapBytes.Length);
                writer.WriteBytesSafe(mapBytes, mapBytes.Length);
                nm.CustomMessagingManager.SendNamedMessage(MapMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private void OnMapMessage(ulong senderId, FastBufferReader reader)
        {
            if (nm.IsServer) return;
            reader.ReadValueSafe(out int mapSerial);
            reader.ReadValueSafe(out int stageIndex);
            reader.ReadValueSafe(out int stageCount);
            reader.ReadValueSafe(out int length);
            if (length <= 0 || length > 4 * 1024 * 1024) { Debug.LogError($"[게임] 잘못된 맵 데이터 크기: {length}"); return; }
            var bytes = new byte[length];
            reader.ReadBytesSafe(ref bytes, length);
            if (ApplyMap(bytes, mapSerial, stageIndex, stageCount))
                Debug.Log($"[게임] 호스트에게서 스테이지 '{CurrentMapName}' 을 받았습니다.");
        }

        private void Broadcast(string text)
        {
            OnBanner?.Invoke(text);
            if (nm == null || !nm.IsServer) return;
            using (var writer = new FastBufferWriter(512, Allocator.Temp, 4096))
            {
                writer.WriteValueSafe(text);
                foreach (ulong id in nm.ConnectedClientsIds)
                    if (id != NetworkManager.ServerClientId)
                        nm.CustomMessagingManager.SendNamedMessage(EventMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void OnEventMessage(ulong senderId, FastBufferReader reader)
        {
            if (nm.IsServer) return;
            reader.ReadValueSafe(out string text);
            OnBanner?.Invoke(text);
        }

        // =====================================================================
        // 플레이어 생성 (호스트)
        // =====================================================================

        private void OnReadyMessage(ulong senderId, FastBufferReader reader)
        {
            if (nm.IsServer) PrepareClient(senderId);
        }

        private void OnClientLoadComplete(ulong clientId, string sceneName, LoadSceneMode mode)
        {
            if (sceneName == gameObject.scene.name) PrepareClient(clientId);
        }

        private void OnClientSynchronized(ulong clientId) => PrepareClient(clientId);

        private void PrepareClient(ulong clientId)
        {
            if (!nm.IsServer || clientId == NetworkManager.ServerClientId || spawnedClients.Contains(clientId)) return;
            if (MapContext.Map == null) return;
            SpawnPlayerFor(clientId);
            SendMap(clientId);
        }

        private void SpawnPlayerFor(ulong clientId)
        {
            if (spawnedClients.Contains(clientId) || playerPrefab == null || MapContext.Map == null) return;
            if (!nm.ConnectedClients.ContainsKey(clientId)) return;
            spawnedClients.Add(clientId);

            var sm = ServerManager.Instance;
            ulong steamId = 0;
            string displayName = $"플레이어 {clientId}";
            Color color = Color.white;
            if (sm != null && sm.TryGetSteamId(clientId, out steamId))
            {
                displayName = sm.Lobby.GetPersonaName(steamId);
                color = sm.GetPlayerColor(steamId);
            }

            Vector3 pos = MapContext.Map.GetSpawnPosition(RealPlayerCount());
            GameObject go = Instantiate(playerPrefab, pos, Quaternion.identity);
            go.GetComponent<PlayerAvatar>().ServerInit(steamId, displayName, color);
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, destroyWithScene: true);
            Debug.Log($"[게임] {displayName} 의 캐릭터를 생성했습니다 (clientId={clientId}).");
        }

        private void OnClientDisconnected(ulong clientId) => spawnedClients.Remove(clientId);

        private static int RealPlayerCount()
        {
            int n = 0;
            foreach (var p in PlayerController.All) if (p != null && !p.IsTestDummy.Value) n++;
            return n;
        }

        // =====================================================================
        // 테스트 플레이어 (호스트, 에디터·Development Build)
        // =====================================================================

        /// <summary>
        /// 테스트 플레이어 위치. 맵에 TestPlayer 칸이 있으면 slot 번째 칸, 없으면 접속자 다음 스폰 칸
        /// </summary>
        private Vector3 TestPlayerSpawn(int slot)
        {
            MapData map = MapContext.Map;
            if (map.testSpawns.Count > 0) return map.CellToWorld(map.testSpawns[Mathf.Clamp(slot, 0, map.testSpawns.Count - 1)]);
            return map.GetSpawnPosition(nm.ConnectedClientsIds.Count);
        }

        /// <summary>이번 스테이지에 둘 테스트 플레이어 수</summary>
        private int WantedTestPlayers()
        {
            if (!spawnTestPlayer || !Debug.isDebugBuild || playerPrefab == null) return 0;
            if (MapContext.Map.testSpawns.Count > 0) return MapContext.Map.testSpawns.Count;
            return MapContext.StageIndex == 0 ? 1 : 0;
        }

        /// <summary>스테이지 로드 후: 필요한 수만큼 테스트 플레이어를 놓거나 위치로 되돌리고, 남는 것은 제거</summary>
        private void UpdateTestPlayer()
        {
            testPlayers.RemoveAll(p => p == null || !p.IsSpawned);
            int want = WantedTestPlayers();
            while (testPlayers.Count > want)
            {
                PlayerController last = testPlayers[testPlayers.Count - 1];
                testPlayers.RemoveAt(testPlayers.Count - 1);
                last.NetworkObject.Despawn(true);
            }

            for (int i = 0; i < want; i++)
            {
                if (i < testPlayers.Count) testPlayers[i].ServerResetTo(TestPlayerSpawn(i));
                else testPlayers.Add(ServerCreateTestPlayer(playerPrefab, TestPlayerSpawn(i), testPlayerColor, i));
            }
        }

        /// <summary>
        /// 호스트: 테스트 플레이어 생성 (호스트 소유, IsTestDummy, 마우스 조작 부착). MapEditorPlaytest 도 사용
        /// </summary>
        public static PlayerController ServerCreateTestPlayer(GameObject prefab, Vector3 position, Color color, int slot)
        {
            GameObject go = Instantiate(prefab, position, Quaternion.identity);
            go.name = slot == 0 ? "TestPlayer" : $"TestPlayer {slot + 1}";
            var player = go.GetComponent<PlayerController>();
            player.IsTestDummy.Value = true;
            go.GetComponent<PlayerAvatar>().ServerInit(0, slot == 0 ? "테스트 플레이어" : $"테스트 플레이어 {slot + 1}", color);
            go.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            go.AddComponent<TestPlayerMouseControl>().UseArrowKeys = slot == 0;
            Debug.Log($"[게임] {go.name} 를 생성했습니다 (좌클릭 드래그 이동, 우클릭 극 전환).");
            return player;
        }

        /// <summary>호스트: 테스트 플레이어가 쓰러짐 → 그 플레이어만 자기 위치로 (스테이지 재시작 없음)</summary>
        public void ServerResetTestPlayer(PlayerController player)
        {
            if (nm == null || !nm.IsServer || player == null || !player.IsTestDummy.Value || MapContext.Map == null) return;
            player.ServerResetTo(TestPlayerSpawn(Mathf.Max(0, testPlayers.IndexOf(player))));
        }

        private static string PlayerName(ulong clientId)
        {
            foreach (var a in PlayerAvatar.All)
                if (a != null && a.OwnerClientId == clientId) return a.DisplayName.Value.ToString();
            return "플레이어";
        }
    }
}
