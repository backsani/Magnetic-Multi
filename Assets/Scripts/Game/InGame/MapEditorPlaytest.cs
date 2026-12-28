using System.Collections.Generic;
using MagneticMultiGame.Game.Map;
using MagneticMultiGame.Game.Player;
using MagneticMultiGame.Game.Puzzle;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace MagneticMultiGame.Game.InGame
{
    /// <summary>
    /// MapEditor 씬에서 Play 하면 지금 그린 맵을 바로 시험한다 (Steam·로비 없이 로컬 호스트 혼자).
    /// 1. MapAuthoring 의 Tilemap·오브젝트를 MapData 로 읽고, 편집용 Grid 는 숨긴다
    /// 2. NetworkManager + UnityTransport 를 런타임에 만들어 호스트로 시작 (씬 관리 끔)
    /// 3. 지형을 그리고 맵 오브젝트를 네트워크 스폰, 내 플레이어는 Spawn 칸 0번, TestPlayer 칸마다 테스트 플레이어
    /// 쓰러지면 그 플레이어만 자기 시작 칸으로 돌아간다 (맵 재로드 없음).
    /// </summary>
    public class MapEditorPlaytest : MonoBehaviour
    {
        [SerializeField] private MapAuthoring authoring;
        [SerializeField] private MapRenderer mapRenderer;
        [SerializeField] private GameObject playerPrefab;
        [Tooltip("플레이어·맵 오브젝트 프리팹이 들어 있는 네트워크 프리팹 목록")]
        [SerializeField] private NetworkPrefabsList networkPrefabs;
        [SerializeField] private Color playerColor = Color.white;
        [SerializeField] private Color testPlayerColor = new Color(0.55f, 0.55f, 0.55f);

        public static MapEditorPlaytest Instance { get; private set; }

        private MapData map;
        private PlayerController player;
        private readonly List<PlayerController> testPlayers = new List<PlayerController>();

        private void Awake()
        {
            Instance = this;
            if (mapRenderer == null) mapRenderer = GetComponentInChildren<MapRenderer>();
        }

        private void Start()
        {
            if (authoring == null) authoring = FindAnyObjectByType<MapAuthoring>();
            if (authoring == null || mapRenderer == null || playerPrefab == null)
            {
                Debug.LogError("[맵 시험] MapAuthoring·MapRenderer·플레이어 프리팹 참조가 필요합니다.");
                return;
            }

            int playerCount;
            try
            {
                map = authoring.ToMapData();
                // 인원을 고르지 않았으면 (기본) 나 + 테스트 플레이어 수
                playerCount = authoring.previewPlayerCount > 0 ? authoring.previewPlayerCount : 1 + map.testSpawns.Count;
                map = PlayerCountResolver.Resolve(map, playerCount);
            }
            catch (MapFormatException e)
            {
                Debug.LogError("[맵 시험] 맵을 읽지 못했습니다: " + e.Message);
                return;
            }

            // 편집용 타일·오브젝트를 숨긴다 (런타임 지형·오브젝트와 겹치고, 씬 오브젝트가 네트워크 스폰되지 않게)
            authoring.gameObject.SetActive(false);
            NetworkManager nm = StartLocalHost();
            if (nm == null) return;

            PuzzleChannels.Reset();
            mapRenderer.Build(map);
            MapContext.Set(map, 1, 0, 1);
            for (int i = 0; i < map.objects.Count; i++)
                InGameManager.ServerSpawnMapObject(authoring.objectRegistry, map.objects[i], i, 1);

            GameObject go = Instantiate(playerPrefab, map.GetSpawnPosition(0), Quaternion.identity);
            go.GetComponent<PlayerAvatar>().ServerInit(0, "플레이어", playerColor);
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(NetworkManager.ServerClientId, destroyWithScene: true);
            player = go.GetComponent<PlayerController>();

            for (int i = 0; i < map.testSpawns.Count; i++)
                testPlayers.Add(InGameManager.ServerCreateTestPlayer(playerPrefab, map.CellToWorld(map.testSpawns[i]), testPlayerColor, i));

            Debug.Log($"[맵 시험] '{map.name}' 시작 ({PlayerCountResolver.Clamp(playerCount)}인 배치). 오브젝트 {map.objects.Count}개, 테스트 플레이어 {testPlayers.Count}명.");
        }

        private NetworkManager StartLocalHost()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null)
            {
                // 비활성 상태에서 설정을 마친 뒤 켜야 NetworkManager.Awake 가 설정된 프리팹 목록을 읽는다
                var netGo = new GameObject("PlaytestNetwork");
                netGo.SetActive(false);
                var transport = netGo.AddComponent<UnityTransport>();
                nm = netGo.AddComponent<NetworkManager>();
                if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
                nm.NetworkConfig.NetworkTransport = transport;
                nm.NetworkConfig.EnableSceneManagement = false;
                if (networkPrefabs != null) nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(networkPrefabs);
                netGo.SetActive(true);
            }
            if (nm.IsListening) return nm;
            if (nm.StartHost()) return nm;
            Debug.LogError("[맵 시험] 로컬 호스트를 시작하지 못했습니다.");
            return null;
        }

        /// <summary>호스트: 쓰러진 플레이어를 자기 시작 칸으로 (PlayerController.ReportDeathRpc 가 호출)</summary>
        public void ServerResetPlayer(PlayerController target)
        {
            if (map == null || target == null) return;
            int slot = testPlayers.IndexOf(target);
            target.ServerResetTo(slot >= 0 ? map.CellToWorld(map.testSpawns[slot]) : map.GetSpawnPosition(0));
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            PuzzleChannels.Reset();
            MapContext.Clear();
        }
    }
}
