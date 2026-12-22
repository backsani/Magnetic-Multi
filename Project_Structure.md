# Project Structure

> Last updated: 2026-12-16
> 작업 전 1~5번은 항상 읽고, 6~9번은 작업 대상 시스템과 관련된 부분만 읽는다.

## 1. 프로젝트 개요
- 장르 / 핵심 게임 루프: 2D 자성(N/S) 협동 퍼즐 플랫포머. Steam 로비에서 모임 → 호스트가 시작 스테이지 선택 → 다 같이 극을 바꾸며(E) 스위치·압력판·열쇠로 길을 열고 → 전원이 목표 문에 들어가면 클리어 → 다음 스테이지(파일 이름 순) → 마지막이면 로비로. 한 명이 쓰러지면 전원 재시작.
- 대상 플랫폼: PC Standalone (Steam). Steam 리슨 서버 멀티플레이 (1~8인, `DefaultSessionPreset`)
- Unity 버전: 6000.3.24f1 (Unity 6.3 LTS)
- 렌더 파이프라인: URP 17.3.0 (2D Renderer, `Assets/Settings/Renderer2D.asset`)
- 주요 패키지:
  - `com.magnetic.steamlobby` 0.1.0 (로컬 `../MagneticSteamLobby`, 로비·세션·Steam 트랜스포트. 구조는 `../MagneticSteamLobby/ProjectStructure.md`)
  - `com.unity.netcode.gameobjects` 2.13.3 (steamlobby 의존성으로 설치)
  - `com.rlabrecque.steamworks.net` 2024.8.0
  - `com.unity.inputsystem` 1.20.0 (`Keyboard.current` 직접 폴링, 액션 에셋 미사용)
  - `com.unity.ugui` 2.0.0 (UGUI, 레거시 `Text`)
  - `com.unity.2d.tilemap` / `tilemap.extras` (맵 제작)
  - `com.coplaydev.unity-mcp` (에디터 자동화)
  - `com.unity.test-framework` 1.6.0 (설치만, 테스트 없음)

## 2. 폴더 구조
```
<프로젝트 루트>/
├── Project_Structure.md           # 이 문서
├── 자성 퍼즐 구조.md               # 게임 규칙·조작·스테이지 제작 안내 (플레이/기획 관점)
├── 코드 구조.md                    # [구버전] 2026-11-16 기준, Steam 패키지 분리 전 내용
├── steamConnect.md                # Steam 연결 디버깅 기록
├── steam_appid.txt
├── Prototype/                     # 기획 이미지 (빌드 무관)
├── _Backup_LegacySteam_20261118/  # 패키지 분리 전 Steam 코드 백업 (빌드 무관)
└── Assets/
    ├── Scripts/
    │   ├── Game/
    │   │   ├── GameLayers.cs, GameSessionKeys.cs   # 레이어 상수, 로비 데이터 키
    │   │   ├── Magnet/    # 자성 힘 계산·표시
    │   │   ├── Player/    # 플랫포머 조작(PlayerController), 이동 계산(PlayerMotor), 극 전환, 슬라임 변형 값(SlimeDeformer), 테스트 플레이어 마우스 조작
    │   │   │   └── States/  # 플레이어 상태 패턴 (Grounded/Airborne/Climbing/Dead/InGoal)
    │   │   ├── Puzzle/    # 채널 신호, 스위치·압력판·문·발판·열쇠·목표 문·가시·상자
    │   │   ├── Map/       # 맵 데이터·.map 직렬화·라이브러리·렌더러·제작 도구
    │   │   ├── InGame/    # 스테이지 진행 관리, 카메라, 인게임 UI, 플레이어 표시 정보, MapEditor Play 시험
    │   │   └── Lobby/     # 로비 화면의 맵 선택
    │   ├── Editor/        # GameSetupBuilder(씬·프리팹·샘플 스테이지 생성), MapAuthoringEditor, SlimeVisualSetup(슬라임 외형 적용)
    │   ├── Data/          # [미사용] 이전 기획(용병단)의 병사·지휘관 데이터
    │   └── UI/            # [미사용] DefaultFontApplier
    ├── Samples/Magnetic Steam Lobby/0.1.0/   # 패키지 샘플 (Lobby UI, Korean Log Console)
    ├── Shaders/
    │   └── SlimeDeform.shader         # 픽셀아트 슬라임 변형 (URP 2D Unlit, HLSL 역샘플링)
    ├── Art/Slime/                     # Slime32.png (32×32 임시 슬라임, Point·FullRect·PPU 32), SlimeDeform.mat
    ├── Prefabs/
    │   ├── Game/Player.prefab
    │   ├── MapObjects/    # 맵 오브젝트 10종 (NetworkObject)
    │   ├── SteamLobbyUI/  # 로비 UI 항목 (샘플용)
    │   └── UI/SoldierListItem.prefab   # [미사용]
    ├── Map/
    │   ├── Tiles/         # MapTile 에셋 (Floor, Wall, Spawn, TestPlayer, Decoration1~3), Tile Palette
    │   └── MapObjectRegistry.asset      # MapObjectType → 프리팹
    ├── StreamingAssets/Maps/   # Stage01~03.map (파일 이름 순 = 진행 순)
    ├── Scenes/            # Lobby, InGame, MapEditor, SampleScene([미사용])
    ├── Settings/          # URP, InputSystem_Actions(미사용), SteamLobby/DefaultSessionPreset.asset
    └── DefaultNetworkPrefabs.asset     # NGO 네트워크 프리팹 목록
```

## 3. 어셈블리·네임스페이스
게임 코드는 asmdef 없이 기본 어셈블리에 들어간다.

| Assembly (asmdef) | 경로 | 네임스페이스 | 참조하는 어셈블리 |
|---|---|---|---|
| Assembly-CSharp (asmdef 없음) | `Assets/Scripts/` (Editor 제외) | `MagneticMultiGame.Game`, `.Game.Magnet`, `.Game.Player`, `.Game.Puzzle`, `.Game.Map`, `.Game.InGame`, `.Game.Lobby`, `MagneticMultiGame.Data`, `MagneticMultiGame.UI` | 자동 참조 전체 (Magnetic.SteamLobby, Unity.Netcode.Runtime, Unity.InputSystem, UnityEngine.UI) |
| Assembly-CSharp-Editor (asmdef 없음) | `Assets/Scripts/Editor/` | `MagneticMultiGame.Game.Editor` 계열 | Assembly-CSharp + 위 전체 |
| Magnetic.SteamLobby | 패키지 `Runtime/` | `Magnetic.SteamLobby` | Unity.Netcode.Runtime, com.rlabrecque.steamworks.net |
| Magnetic.SteamLobby.Editor | 패키지 `Editor/` | `Magnetic.SteamLobby.Editor` | Magnetic.SteamLobby |
| Magnetic.SteamLobby.Samples.LobbyUI | `Assets/Samples/.../Lobby UI/` | `Magnetic.SteamLobby.Samples` | Magnetic.SteamLobby, UnityEngine.UI, Unity.InputSystem |
| Magnetic.SteamLobby.Samples.LobbyUI.Editor | `Assets/Samples/.../Lobby UI/Editor/` | `Magnetic.SteamLobby.Samples` | LobbyUI 샘플 |
| Magnetic.SteamLobby.Samples.KoreanLog | `Assets/Samples/.../Korean Log Console/` | `Magnetic.SteamLobby.Samples` | Magnetic.SteamLobby |

참고: 루트의 `MagneticMultiGame.Steam.csproj` 는 백업 폴더로 옮겨진 옛 asmdef 의 잔여 파일이다 (Unity 가 재생성하지 않으면 무시해도 됨).

## 4. 핵심 흐름
### 초기화 순서
1. **Lobby 씬** (빌드 0번): `SteamManager`(Steam 초기화) · `SteamLobbyService` · `ServerManager` · `NetworkManager` + `SteamNetworkingSocketsTransport` 가 씬에 있음. UI 는 샘플 `SessionLobbyController`, 로그는 `SteamLogConsole`/`SteamLogFileWriter`.
2. 호스트가 로비 생성 → `MapSelector` 가 `MapLibrary.ListMaps()` 로 드롭다운 구성, 선택 시 `ServerManager.SetSessionData(GameSessionKeys.Map/MapName)` 기록. `ServerManager.AdditionalStartCheck` 로 "맵 미선택/파일 없음" 이면 시작 차단.
3. 호스트 `ServerManager.StartGame()` → NGO `StartHost` → `NetworkManager.SceneManager.LoadScene("InGame")` (프리셋 `gameSceneName`). 참가자는 Steam P2P 로 `StartClient` 후 NGO 씬 동기화로 따라옴.
4. **InGame 씬** `InGameManager.Start()`
   - 네트워크 없음: `previewMapFile` 지형만 미리보기.
   - 호스트: 이름 있는 메시지 핸들러 등록(`MMG_Map`/`MMG_Ready`/`MMG_Event`) → 로비 데이터의 맵으로 `ServerLoadStage` (실패 시 첫 스테이지) → 자기 플레이어 스폰.
   - 참가자: `MMG_Ready` 전송 → 호스트가 `PrepareClient` 에서 플레이어 스폰 + 맵 바이너리 전송 → 참가자 `ApplyMap` (지형 렌더 + `MapContext.Set`).

### 게임 루프
- **스테이지 로드 (호스트, `ServerLoadStage`)**: 기존 맵 오브젝트 Despawn → `PuzzleChannels.Reset` → `serial++` → `.map` 파싱·지형 렌더 → `MapObjectRegistry` 프리팹 Instantiate + `MapObject.Apply(data)` + `Spawn` → 참가자에게 `MMG_Map` 전송 → 플레이어를 스폰 지점으로 (`ServerResetTo` → Owner RPC) → 배너.
- **맵 오브젝트 복원 (참가자)**: `MapObject` 가 `ObjectIndex`/`StageSerial` NetworkVariable 과 `MapContext.Map` 이 모두 준비되면 `Apply` → `IMapObjectProperties.ReadProperties` 로 인스펙터 값 복원.
- **조작 (주인 PC)**: `PlayerController.Update` 가 `Keyboard.current` 폴링 → `PlayerMotor` 입력 설정 → 현재 상태 `Tick`(W/S). `FixedUpdate` → 상태 `FixedTick` → `PlayerMotor` 가 입력 × 자력(`MagnetBody.FieldForce`)으로 Rigidbody2D 속도 계산. 상태: Grounded ↔ Airborne(점프·낙하·자력 부양), Grounded/Airborne → Climbing(서로 당기는 플레이어 옆에 맞닿아 그쪽으로 누르면 중력 없이 몸을 타고 오름, 정수리를 넘거나 조건이 끊기면 Airborne), 쓰러짐 감지 → Dead(위치 고정, ResetTo 또는 timeout 까지), `InGoal` → InGoal. 위치는 Owner 권한 NetworkTransform. E = `PlayerMagnet` 극 전환(Owner 쓰기 NetworkVariable). W/S/밀기/사망은 Server RPC.
- **자성**: 모든 `MagnetBody` 가 `FixedUpdate` 에서 `All` 목록의 다른 자성체로부터 힘을 계산해 자기 Rigidbody2D 에 더함. `ShouldSimulate()` = 이 PC 가 그 오브젝트의 권한자일 때만 (플레이어 = 주인 PC, 상자 등 = 호스트).
- **퍼즐 신호**: 스위치·압력판(호스트) → `PuzzleChannels.SetSource(channel, id, active)` → 문·발판(`ChannelMover`)·자석 극(`ObjectMagnetPole`)이 `IsActive(channel)` 을 읽음. 결과는 NetworkVariable/NetworkTransform 으로 동기화.
- **사망**: 가시(`Hazard`) 접촉 또는 맵 아래 낙하 → `ReportDeathRpc` → `InGameManager.ServerPlayerDied` → `resetDelay` 후 같은 스테이지 재로드.
- **테스트 플레이어 (에디터·Development Build, `InGameManager.spawnTestPlayer`)**: 스테이지 로드 시 맵에 TestPlayer 칸(`MapData.testSpawns`)이 있으면 그 칸마다 하나씩 (모든 스테이지), 없으면 첫 스테이지(인덱스 0)에만 하나 (접속자 수 다음 스폰 칸). 호스트가 `InGameManager.ServerCreateTestPlayer` 로 `Player` 프리팹을 호스트 소유로 생성 (`IsTestDummy = true`) + `TestPlayerMouseControl` 부착. 좌클릭 드래그 = 마우스 쪽 속도로 끌기(`Held` 동안 이동 계산 생략), 우클릭 = 극 N→S→중립. 키보드·Q/E 무시, 클리어 판정·접속자 목록·`Find` 제외, 쓰러지면 자기만 자기 칸으로(`ServerResetTestPlayer`). 필요 수보다 많으면 Despawn.
- **클리어**: 호스트 `Update` 에서 테스트 플레이어를 뺀 모든 `PlayerController.InGoal` 이 true → 배너 → `clearDelay` 후 `MapLibrary.GetNextStage` → 없으면 `ServerManager.EndGame()`.

### 씬 전환
- Lobby → InGame: `ServerManager.StartGame()` 이 NGO 씬 매니저로 전환 (Single). 게임 코드에서 `SceneManager.LoadScene` 직접 호출하지 않음.
- InGame → Lobby: 호스트 `ServerManager.EndGame()` (ESC 메뉴 또는 마지막 스테이지 클리어), 참가자 `LeaveSession()`. `NetworkManager.Shutdown()` 직접 호출 금지.
- 난입: 호스트 승인(`InGameUI` 난입 패널 → `ApproveJoin`) 후 접속 → `OnSynchronizeComplete`/`OnLoadComplete` → `PrepareClient` → 현재 스테이지 스폰 지점에 생성.
- MapEditor 씬: 빌드에 포함되지 않는 제작 전용 씬. Play 하면 `MapEditorPlaytest` 가 `MapAuthoring.ToMapData()` → 편집용 Grid 숨김 → 런타임 `NetworkManager` + `UnityTransport` 로컬 호스트 시작(씬 관리 끔, `DefaultNetworkPrefabs`) → `MapRenderer.Build` + `MapContext.Set` → 맵 오브젝트 스폰(`InGameManager.ServerSpawnMapObject`) → 내 플레이어(Spawn 0번) + TestPlayer 칸마다 테스트 플레이어. 카메라는 `SharedCamera`. 쓰러지면 그 플레이어만 자기 칸으로(`PlayerController.ReportDeathRpc` → `InGameManager` 가 없으면 `MapEditorPlaytest.ServerResetPlayer`).

## 5. 시스템 맵
경로는 `Assets/Scripts/` 기준.

| 시스템 | 책임 | 주요 파일 | 의존하는 시스템 | 이 시스템을 쓰는 곳 |
|---|---|---|---|---|
| Common | 물리 레이어 상수, 로비 데이터 키 | `Game/GameLayers.cs`, `Game/GameSessionKeys.cs` | - | Magnet, Player, Puzzle, Lobby, InGame, Editor |
| Session (패키지) | Steam 로비, NGO 호스트/클라이언트 시작·종료, 난입, 플레이어 색 | 패키지 `ServerManager`, `SteamLobbyService`, `SessionPreset` | Steamworks.NET, NGO | Lobby, InGame, 샘플 Lobby UI |
| Lobby | 호스트의 시작 스테이지 선택·시작 조건 | `Game/Lobby/MapSelector.cs` | Session, Map(`MapLibrary`), Common | Lobby 씬 |
| Map | 맵 데이터 모델, `.map` v2 직렬화, 파일 목록, 지형 렌더, 오브젝트 데이터 복원, 현재 맵 공유 | `Game/Map/MapData.cs`, `MapObjectData.cs`, `MapSerializer.cs`, `MapLibrary.cs`, `MapRenderer.cs`, `MapObject.cs`, `MapObjectRegistry.cs`, `MapContext.cs`, `MapTile.cs`, `MapAuthoring.cs` | NGO(`MapObject`) | InGame, Lobby, Magnet, Puzzle, Player, SharedCamera, Editor |
| Magnet | 자성 힘 계산(감쇠·차폐·최대 힘·흔들림 억제), 범위/테두리 표시 | `Game/Magnet/MagnetBody.cs`, `MagnetVisual.cs` | Map(`IMapObjectProperties`), Common, NGO(권한 판정) | Player(`PlayerMagnet`), Puzzle(`ObjectMagnetPole`), 프리팹 |
| Player | 플랫포머 이동·점프, 입력 × 자력 합성, 상태 전환, 상호작용(W/S), 상자 밀기 요청, 사망 판정, 탑승 이동, 극 전환(E), 슬라임 변형 값 계산(보이는 모습만) | `Game/Player/PlayerController.cs`, `PlayerMotor.cs`, `PlayerMagnet.cs`, `SlimeDeformer.cs`(+`Shaders/SlimeDeform.shader`), `TestPlayerMouseControl.cs`, `States/*.cs` | Magnet(`FieldForce`, `StabilizationScale`, `TryGetForceFrom`, `All`), Puzzle(`IInteractable`, `KeyItem`, `PushableBox`, `Hazard`), Map(`MapContext`), InGame(`InGameManager`, `PlayerAvatar.InputBlocked`), Input System | InGame, Puzzle(`GoalDoor`, `KeyItem`, `PoleSwitch`), SharedCamera |
| Puzzle | 채널 신호, 스위치·압력판·문/발판·열쇠·목표 문·가시·상자·오브젝트 극 | `Game/Puzzle/PuzzleChannels.cs`(+`IInteractable`), `PoleSwitch.cs`, `PressurePlate.cs`, `ChannelMover.cs`, `KeyItem.cs`, `GoalDoor.cs`, `Hazard.cs`, `PushableBox.cs`, `ObjectMagnetPole.cs` | Map(`IMapObjectProperties`), Player, Magnet, Common | Player, InGame(`PuzzleChannels.Reset`) |
| InGame | 스테이지 로드·재시작·클리어·다음 스테이지, 맵 전송, 플레이어 스폰, 공유 카메라, 인게임 UI, 플레이어 표시 정보, MapEditor Play 시험(로컬 호스트) | `Game/InGame/InGameManager.cs`, `InGameUI.cs`, `SharedCamera.cs`, `PlayerAvatar.cs`, `MapEditorPlaytest.cs` | Session, Map, Player, Puzzle, Input System, NGO UnityTransport | InGame 씬, MapEditor 씬, Player |
| Editor Tools | 레이어·물리 재질·프리팹·레지스트리·샘플 스테이지·씬 일괄 생성, 맵 내보내기/불러오기, 슬라임 외형 적용 | `Editor/GameSetupBuilder.cs`(+`.Prefabs.cs`, `.Stages.cs`), `Editor/MapAuthoringEditor.cs`, `Editor/SlimeVisualSetup.cs` | 전 시스템 | 메뉴 `Tools > Magnetic Multi-Game > Setup Game Scenes` / `Apply Slime Visual`, `MapAuthoring` 인스펙터 |
| Legacy Data (미사용) | 이전 기획의 병사·지휘관 데이터 | `Data/Soldier.cs`, `PlayerProfile.cs`, `SoldierDatabase.cs`, `UI/DefaultFontApplier.cs` | - | 없음 |

## 6. 인터페이스·클래스 구조
### Common
```csharp
namespace MagneticMultiGame.Game
{
    public static class GameLayers
    {
        public const int Ground = 6, Player = 7, Props = 8, Interactable = 9;
        public const int GroundMask, PlayerMask, PropsMask, InteractableMask;
        public const int DefaultMagnetOccluders; // Ground | Props
        public const int StandableMask;          // Ground | Props | Player
    }

    public static class GameSessionKeys
    {
        public const string Map = "mmg_map";          // 시작 스테이지 파일 이름
        public const string MapName = "mmg_map_name"; // 표시용 맵 이름
    }
}
```

### Map
```csharp
namespace MagneticMultiGame.Game.Map
{
    public enum MapGround : byte { Empty = 0, Floor = 1, Wall = 2 }
    public enum MapObjectType : byte { None = 0, FixedMagnet = 1, MagnetBox = 2, PlainBox = 3, PoleSwitch = 4,
        PressurePlate = 5, Gate = 6, MovingPlatform = 7, Key = 8, GoalDoor = 9, Spike = 10 } // 값 변경 금지 (바이너리)
    public enum MapTileKind { Floor, Wall, Spawn, Decoration, TestPlayer }

    public interface IMapObjectProperties
    {
        void WriteProperties(MapObjectData data);
        void ReadProperties(MapObjectData data);
    }

    [Serializable] public class MapData
    {
        public const int MaxSize = 512;
        public string name; public int width, height; public Vector2Int origin;
        public byte[] ground, decoration;
        public List<Vector2Int> spawns, testSpawns; public List<MapObjectData> objects; // testSpawns: v3~
        public MapData(string name, int width, int height, Vector2Int origin = default);
        public bool InBounds(int x, int y);
        public MapGround GetGround(int x, int y); public void SetGround(int x, int y, MapGround value);
        public byte GetDecoration(int x, int y); public void SetDecoration(int x, int y, byte id);
        public Vector3 CellToWorld(Vector2Int cell);
        public Rect WorldBounds { get; }
        public Vector3 GetSpawnPosition(int playerIndex);
    }

    [Serializable] public class MapObjectData
    {
        public MapObjectType type; public Vector2 position; public Vector2 scale;
        public readonly Dictionary<string, float> floats;
        public readonly Dictionary<string, Keyframe[]> curves;
        public void SetFloat(string key, float value); public float GetFloat(string key, float fallback);
        public int GetInt(string key, int fallback);
        public void SetBool(string key, bool value); public bool GetBool(string key, bool fallback);
        public void SetCurve(string key, AnimationCurve curve); public AnimationCurve GetCurve(string key, AnimationCurve fallback);
    }

    public class MapFormatException : Exception { }
    public static class MapSerializer
    {
        public const string FileExtension = ".map";
        public const ushort CurrentVersion = 3;            // 1~3 읽기
        public static byte[] Write(MapData map);
        public static MapData Read(byte[] data);        // 실패 시 MapFormatException
        public static string TryReadName(byte[] data);
    }

    public struct MapFileInfo { public string fileName; public string displayName; }
    public static class MapLibrary
    {
        public static string MapsFolder { get; }       // StreamingAssets/Maps
        public static List<MapFileInfo> ListMaps();
        public static List<string> ListStageFiles();   // 파일 이름 순
        public static string GetNextStage(string current);
        public static bool Exists(string fileName);
        public static byte[] LoadBytes(string fileName);
        public static void Save(string fileName, MapData map);
    }

    public static class MapContext                     // 현재 스테이지 공유 (모든 PC)
    {
        public static MapData Map { get; } public static int Serial { get; }
        public static int StageIndex { get; } public static int StageCount { get; }
        public static event Action Changed;
        public static void Set(MapData map, int serial, int stageIndex, int stageCount);
        public static void Clear();
        public static string StageLabel { get; }
    }

    public class MapRenderer : MonoBehaviour
    {
        public MapData Current { get; }
        public static Sprite SquareSprite { get; }
        public void Build(MapData map); public void Clear();
    }

    public class MapObject : NetworkBehaviour          // 모든 맵 오브젝트 프리팹 루트
    {
        public readonly NetworkVariable<int> ObjectIndex, StageSerial;
        public MapObjectType Type { get; } public bool Applied { get; } public MapObjectData Data { get; }
        public event Action OnApplied;
        public void Apply(MapObjectData data);         // 위치·크기 + IMapObjectProperties.ReadProperties
        public MapObjectData Capture();                // 제작 도구용
    }

    [CreateAssetMenu] public class MapObjectRegistry : ScriptableObject
    {
        [Serializable] public struct Entry { public MapObjectType type; public GameObject prefab; }
        public List<Entry> entries;
        public GameObject GetPrefab(MapObjectType type); public void Set(MapObjectType type, GameObject prefab);
    }

    [CreateAssetMenu] public class MapTile : Tile { public MapTileKind kind; }

    public class MapAuthoring : MonoBehaviour          // MapEditor 씬 전용
    {
        public string mapName, fileName; public Tilemap groundTilemap, decorationTilemap, spawnTilemap;
        public Transform objectsRoot; public MapObjectRegistry objectRegistry;
        public MapTile floorTile, wallTile, spawnTile, testPlayerTile; public List<MapTile> decorationTiles; // TestPlayer 타일은 Spawn 레이어에
        public string FileNameWithExtension { get; }
        public MapData ToMapData(); public void FromMapData(MapData map);
    }
}
```

### Magnet
```csharp
namespace MagneticMultiGame.Game.Magnet
{
    public enum MagnetPole : byte { N = 0, S = 1, Neutral = 2 } // 값 변경 금지. 중립 = 자력을 주지도 받지도 않음
    public enum MagnetFalloff : byte { Curve = 0, InversePower = 1, Linear = 2 }

    public class MagnetBody : MonoBehaviour, IMapObjectProperties
    {
        public static readonly List<MagnetBody> All;
        public event Action<MagnetPole> PoleChanged; public event Action SettingsChanged;
        public MagnetPole Pole { get; } public float Power, Receptiveness, Range { get; }
        public bool IsFixed, ShowRangeInGame, IsNeutral { get; } public LayerMask OccluderMask { get; }
        public Collider2D MainCollider { get; } public Rigidbody2D Body { get; } public Vector2 LastForce { get; }
        public Vector2 FieldForce { get; }             // 흔들림 억제 전 자기장 힘 (플레이어 조작 계산용)
        public Vector2 StabilizationScale { get; set; } // 흔들림 억제 축별 배율 (기본 1,1)
        public void SetPole(MagnetPole value);
        public static MagnetPole Opposite(MagnetPole p); // 중립 → 중립
        public bool ShouldSimulate();                  // 이 PC 가 권한자인지
        public bool TryGetForceFrom(MagnetBody source, out Vector2 force, out bool occluded);  // 부분 차폐: 힘 × 가려지지 않은 비율 (9개 판정선, 두께 0.04), occluded = 완전 차폐
        public float Evaluate(float distance);         // 감쇠 곡선
    }

    public class MagnetVisual : MonoBehaviour
    {
        public static readonly Color NColor, SColor, NeutralColor;
        public static Color PoleColor(MagnetPole p);
    }
}
```

### Player
```csharp
namespace MagneticMultiGame.Game.Player
{
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerController : NetworkBehaviour
    {
        public readonly NetworkVariable<bool> InGoal;
        public readonly NetworkVariable<bool> IsTestDummy; // 호스트가 생성 전 설정. 입력 무시, 클리어·목록·재시작 제외
        public static readonly List<PlayerController> All;
        public static PlayerController Find(ulong clientId); // 테스트 플레이어 제외
        public static bool IsCarryingKey(PlayerController player);
        public bool IsGrounded { get; }
        public string StateName { get; }               // 주인 PC 현재 상태 (디버그)
        public bool IsDead { get; }                    // 주인 PC: Dead 상태 (PlayerMagnet 이 극 입력 차단에 사용)
        public void ServerResetTo(Vector2 position);
        public void ServerEnterGoal();
        // 상태가 쓰는 내부 API (같은 어셈블리)
        internal IPlayerState Grounded { get; } internal IPlayerState Airborne { get; } internal IPlayerState Climbing { get; }
        internal float GroundAcceleration, GroundDeceleration, AirAcceleration, AirDeceleration { get; }
        internal void ChangeState(IPlayerState next);
        internal void HandleActionInput();             // W 상호작용, S 열쇠 내려놓기
        internal void AfterMove();                     // 상자 밀기 + 쓰러짐 판정 → Dead
        internal void ReportDeath();                   // 테스트 플레이어면 ServerResetTestPlayer
        internal bool Held { get; set; }               // 마우스로 끄는 중 → FixedTick 생략
        [Rpc(SendTo.Owner)]  private void ResetToRpc(Vector2 position);
        [Rpc(SendTo.Server)] private void InteractRpc(NetworkObjectReference target, RpcParams rpcParams = default);
        [Rpc(SendTo.Server)] private void DropKeyRpc(RpcParams rpcParams = default);
        [Rpc(SendTo.Server)] private void PushRpc(NetworkObjectReference boxRef, sbyte dir, RpcParams rpcParams = default);
        [Rpc(SendTo.Server)] private void ReportDeathRpc(RpcParams rpcParams = default);
    }

    [RequireComponent(typeof(MagnetBody))]
    public class PlayerMagnet : NetworkBehaviour
    {
        public readonly NetworkVariable<MagnetPole> Pole; // Owner 쓰기, 시작 N
        public static MagnetPole Select(MagnetPole current, MagnetPole pressed); // Q=N, E=S, 같은 극이면 중립
    }

    public class SlimeDeformer : MonoBehaviour         // 모든 PC 에서 모든 슬라임을 로컬 계산 (동기화 없음)
    {
        public const int MaxContactsLimit = 8;          // 쉐이더 MAX_CONTACTS 와 같아야 함
        // 인스펙터: body, poleOutline(색 전달용, 꺼 둠), magnet, maxContacts(1~8), contactDistance,
        //           squashBase/PerSpeed/PerForce, maxStretch, stretchFullForce, spring, damping, angleSteps, loadSteps
        // FixedUpdate: 맞닿은 플레이어 → 찌그러짐(+), 맞닿지 않고 당기는 모든 MagnetBody → 늘어남(-), 상대별 용수철
        // LateUpdate: 양자화 → 세기 큰 순서로 maxContacts 개 → MaterialPropertyBlock(_Contacts[8], _ContactCount, _OutlineColor)
    }

    [RequireComponent(typeof(PlayerController))]
    public class TestPlayerMouseControl : MonoBehaviour // 호스트 전용, 테스트 플레이어에 런타임 부착
    {
        public static MagnetPole NextPole(MagnetPole p); // N → S → 중립 → N
    }

    public sealed class PlayerMotor                    // 이동 계산 (네트워크 무관, 시뮬레이션 테스트 가능)
    {
        public sealed class Settings { /* 이동·점프 값 + magnetGrip, minMagnetControl, escapeBoost, escapeRampTime,
                                          inputStabilizationX, magnetSpeedMultiplier, hoverSupportRatio, climbSpeed */ }
        public PlayerMotor(Rigidbody2D rb, Collider2D col, MagnetBody magnet, Settings settings);
        public float MoveInput { get; set; } public bool JumpHeld { get; set; }
        public bool Grounded { get; } public bool MagnetSupported { get; } public Vector2 MagnetAccel { get; }
        public float EscapeEffort { get; } public bool AscendingFromJump { get; }
        public void BufferJump();
        public void BeginStep(float dt);               // 자기장 읽기, 발밑 확인, 탑승 이동(Cast 로 벽 확인), 타이머
        public bool TryConsumeJump();
        public void ApplyHorizontal(float dt, float acceleration, float deceleration);
        public void ApplyVertical(bool airborne);
        public bool CanClimb();                        // 입력 방향에 맞닿은 플레이어 + 서로 당김 + 아직 그 머리 아래
        public bool ApplyClimb();                      // 중력 0, 위로 climbSpeed + 상대 쪽 약한 가로 속도. 대상 없으면 false
        public void EndClimb();                        // 중력 복구 (ClimbingState.Exit)
        public void ResetMotion();
        public void SetFrozen(bool value);
    }

    public interface IPlayerState
    {
        string Name { get; }
        void Enter(); void Exit();
        void Tick();                                   // Update
        void FixedTick(float dt);                      // FixedUpdate
    }
    public sealed class PlayerStateMachine { public IPlayerState Current { get; } public void ChangeState(IPlayerState next); public void Tick(); public void FixedTick(float dt); }
    public sealed class GroundedState : IPlayerState { public GroundedState(PlayerController owner, PlayerMotor motor); }
    public sealed class AirborneState : IPlayerState { public AirborneState(PlayerController owner, PlayerMotor motor); }
    public sealed class ClimbingState : IPlayerState { public ClimbingState(PlayerController owner, PlayerMotor motor); }
    public sealed class DeadState : IPlayerState { public DeadState(PlayerController owner, PlayerMotor motor, float timeout); }
    public sealed class InGoalState : IPlayerState { public InGoalState(PlayerMotor motor); }
}
```

### Puzzle
```csharp
namespace MagneticMultiGame.Game.Puzzle
{
    public interface IInteractable                     // W 로 조작 (스위치, 목표 문)
    {
        bool CanInteract(PlayerController player);     // 양쪽 PC
        void ServerInteract(PlayerController player);  // 호스트
    }

    public static class PuzzleChannels                 // 호스트 전용 신호 상태
    {
        public static void SetSource(int channel, int sourceId, bool active);
        public static bool IsActive(int channel);      // 신호원 하나라도 켜지면 true
        public static void Reset();
    }

    public class PoleSwitch : NetworkBehaviour, IInteractable, IMapObjectProperties { public readonly NetworkVariable<bool> On; }
    public class PressurePlate : NetworkBehaviour, IMapObjectProperties { public readonly NetworkVariable<bool> Pressed; }
    [RequireComponent(typeof(Rigidbody2D))]
    public class ChannelMover : NetworkBehaviour, IMapObjectProperties { public enum MoveMode : byte { Gate = 0, PingPong = 1 } }
    public class GoalDoor : NetworkBehaviour, IInteractable, IMapObjectProperties { public readonly NetworkVariable<bool> Unlocked; }
    [RequireComponent(typeof(Rigidbody2D))]
    public class KeyItem : NetworkBehaviour
    {
        public const ulong NoCarrier = ulong.MaxValue;
        public readonly NetworkVariable<ulong> CarrierId;
        public static readonly List<KeyItem> All;
        public bool IsCarried { get; } public bool IsCarriedBy(PlayerController player);
        public void ServerDrop(); public void ServerConsume();
    }
    public class Hazard : MonoBehaviour { }            // 표식 컴포넌트 (가시)
    [RequireComponent(typeof(Rigidbody2D))]
    public class PushableBox : NetworkBehaviour { public void ServerPush(float dir); }
    [RequireComponent(typeof(MagnetBody))]
    public class ObjectMagnetPole : NetworkBehaviour, IMapObjectProperties { public readonly NetworkVariable<MagnetPole> Pole; }
}
```

### InGame
```csharp
namespace MagneticMultiGame.Game.InGame
{
    public class InGameManager : MonoBehaviour         // 네트워크 오브젝트 아님
    {
        public const string MapMessage = "MMG_Map", ReadyMessage = "MMG_Ready", EventMessage = "MMG_Event";
        public static InGameManager Instance { get; }
        public static event Action<string> OnBanner;
        public MapData CurrentMap { get; } public string CurrentMapName { get; }
        public bool ServerLoadStage(string fileName);
        public void ServerRestartStage();
        public void ServerPlayerDied(ulong clientId);
        public void ServerResetTestPlayer(PlayerController player); // 테스트 플레이어만 자기 칸으로
        public static NetworkObject ServerSpawnMapObject(MapObjectRegistry registry, MapObjectData data, int index, int stageSerial);
        public static PlayerController ServerCreateTestPlayer(GameObject prefab, Vector3 position, Color color, int slot);
    }

    public class MapEditorPlaytest : MonoBehaviour     // MapEditor 씬 전용, Play 시 로컬 호스트로 맵 시험
    {
        public static MapEditorPlaytest Instance { get; }
        public void ServerResetPlayer(PlayerController target); // 쓰러진 플레이어 → 자기 시작 칸
    }

    public class PlayerAvatar : NetworkBehaviour       // 이름·색·핑 표시
    {
        public readonly NetworkVariable<ulong> SteamId;
        public readonly NetworkVariable<FixedString64Bytes> DisplayName;
        public readonly NetworkVariable<Color32> BodyColor;
        public readonly NetworkVariable<int> PingMs;
        public static readonly List<PlayerAvatar> All; public static event Action ListChanged;
        public static bool InputBlocked;               // ESC 메뉴 열림 등
        public bool IsHostPlayer { get; }
        public void ServerInit(ulong steamId, string displayName, Color color);
    }

    [RequireComponent(typeof(Camera))] public class SharedCamera : MonoBehaviour { }
    public class InGameUI : MonoBehaviour { }          // 접속자 목록, 배너, ESC 메뉴, 난입 승인
}
```

### Lobby
```csharp
namespace MagneticMultiGame.Game.Lobby
{
    public class MapSelector : MonoBehaviour { }       // ServerManager.AdditionalStartCheck 등록
}
```

## 7. 데이터 구조
- ScriptableObject:
  - `MapObjectRegistry` (`Assets/Map/MapObjectRegistry.asset`): `MapObjectType` → 프리팹. `InGameManager`, `MapAuthoring` 이 참조.
  - `MapTile : Tile` (`Assets/Map/Tiles/*.asset`): `kind` 로 지형 종류 지정. MapEditor 의 Tile Palette 에서 사용.
  - `SessionPreset` (패키지 타입, `Assets/Settings/SteamLobby/DefaultSessionPreset.asset`): 최소 1 / 최대 8명, `gameSceneName = InGame`.
  - `NetworkPrefabsList` (`Assets/DefaultNetworkPrefabs.asset`): Player + 맵 오브젝트 10종.
- 맵 파일: `.map` 바이너리 v3 (`MapSerializer`, v1~2 읽기 유지). 지형(ground/decoration byte 배열) + 스폰 셀 목록 + 오브젝트(종류, 위치, 크기, 키→float, 키→곡선) + 테스트 플레이어 셀 목록(v3). 끝 4바이트 CRC32. 저장 위치 `Assets/StreamingAssets/Maps/`. 키 기반이라 새 인스펙터 값은 예전 파일에서 기본값으로 읽힘.
- 맵 오브젝트 속성 키 예: `door.key`, `pole.channel`, 그 밖은 각 `WriteProperties` 참고.
- 런타임 공유 상태: `MapContext`(정적, 현재 맵), `PuzzleChannels`(정적, 호스트 신호), `*.All` 정적 목록(`MagnetBody`, `PlayerController`, `KeyItem`, `PlayerAvatar`).
- 로비 데이터: `mmg_map`, `mmg_map_name` (`GameSessionKeys`). 패키지 자체 키는 패키지 문서 9장.
- 네트워크 메시지: `MMG_Map`(serial, stageIndex, stageCount, length, bytes / ReliableFragmentedSequenced, 최대 4MB), `MMG_Ready`(빈 메시지), `MMG_Event`(배너 문자열).
- 물리 레이어: 6 Ground (지형·고정 자석·문·발판), 7 Player, 8 Props (상자), 9 Interactable (버튼·스위치·열쇠·문·가시, Ground 와만 충돌).
- 저장 데이터: 없음.
- 미사용 데이터: `Soldier`, `SoldierStats`, `SoldierStatus`, `PlayerProfile`, `SoldierDatabase` (이전 기획).

## 8. 코딩 규칙
- 이름 규칙: 클래스·public 멤버 PascalCase, private 필드 camelCase (접두사 없음), 인스펙터 노출은 `[SerializeField] private`. 호스트에서만 호출하는 메서드는 `Server` 접두사 (`ServerLoadStage`, `ServerInteract`), RPC 는 `Rpc` 접미사 + NGO 2.x `[Rpc(SendTo.X)]`.
- 주석 언어: 한국어 (`<summary>`, `[Tooltip]`, 로그 메시지 포함). 로그는 `[게임]` 같은 대괄호 접두사.
- 비동기 처리 방식: 코루틴 (`WaitForSeconds`). UniTask/async 미사용.
- 의존성 주입/참조 방식: 인스펙터 직렬화 참조 + `Instance` 정적 싱글턴(`InGameManager`, 패키지 `ServerManager`) + 정적 `All` 목록. DI 컨테이너 없음.
- 네트워크 권한: 플레이어 위치·극 = 주인 PC, 그 외 오브젝트 = 호스트. 상태는 NetworkVariable, 요청은 Server RPC, 대용량은 이름 있는 메시지.
- 입력: `Keyboard.current` 직접 폴링. `PlayerAvatar.InputBlocked` 가 true 면 입력 무시.
- 플레이어 동작 추가: 이동 규칙은 `PlayerMotor`, 상태별 분기는 `States/` 의 `IPlayerState` 구현으로. `PlayerController` 에 상태 분기(bool 플래그)를 다시 늘리지 않는다.
- 타일 충돌: 런타임 지형(`MapRenderer`)은 `CompositeCollider2D` 로 병합. 플레이어 콜라이더는 세로 타원 `PolygonCollider2D`(0.72 × 0.9, 32점, `GameSetupBuilder.EllipsePoints`) + `freezeRotation` (구르지 않음).
- 시각 효과(슬라임 변형 등)는 보이는 모습만 바꾸고 콜라이더·물리는 건드리지 않는다. 슬라임 스프라이트는 Single·피벗 중앙·Full Rect·Point 필터여야 `SlimeDeform` 쉐이더가 맞게 그린다. 몸 크기를 바꾸면 머티리얼 `_BodyExtents`(텍셀 반지름)도 맞춘다.
- 맵 오브젝트 추가 절차: `MapObjectType` 에 새 값 추가(기존 값 변경 금지) → 프리팹(`MapObject` + `NetworkObject`, 저장할 값은 `IMapObjectProperties`) → `MapObjectRegistry`·`DefaultNetworkPrefabs` 등록 (보통 `GameSetupBuilder` 로).
- 금지 사항:
  - `NetworkManager.Shutdown()` 직접 호출 금지 → `ServerManager.EndGame()` / `LeaveSession()`.
  - 게임 씬 전환에 `SceneManager.LoadScene` 직접 사용 금지 (NGO 씬 매니저 경유).
  - `MapObjectType` 기존 값 변경 금지, `.map` 형식 변경 시 `CurrentVersion` 증가 + 이전 버전 읽기 유지.

## 9. 설계 결정 기록
### D-001: Steam 로비·세션을 별도 패키지로 분리 (2026-11-18)
- 결정: Steam 연결·로비·NGO 시작을 `com.magnetic.steamlobby` 로컬 패키지로 옮기고, 게임은 `ServerManager.Instance` 만 사용.
- 이유: 게임 규칙과 무관한 세션 코드를 재사용·독립 관리하기 위해.
- 검토한 대안: 프로젝트 안 `MagneticMultiGame.Steam` asmdef 유지 (기존 구조, `_Backup_LegacySteam_20261118` 에 보관).
- 결정 과정: 코드에서 역추적 (백업 폴더 날짜, `코드 구조.md` 와 현재 코드 비교).
- 다시 검토할 조건: 패키지를 다른 게임에서 쓰지 않게 되면.

### D-002: 리슨 서버 + 권한 분할 (2026-11-18)
- 결정: 호스트 PC 가 NGO 리슨 서버. 플레이어 이동·극은 주인 PC 권한, 퍼즐 오브젝트·상자는 호스트 권한.
- 이유: 플랫포머 조작감(입력 지연 없음)과 퍼즐 상태 일관성을 동시에 확보.
- 검토한 대안: 전부 서버 권한 (조작 지연), 전부 클라이언트 권한 (오브젝트 충돌·치트).
- 결정 과정: 코드에서 역추적 (`MagnetBody.ShouldSimulate`, NetworkTransform 권한 설정, `자성 퍼즐 구조.md` 2장).
- 다시 검토할 조건: 플레이어 간 자성 상호작용이 지연으로 어긋나는 문제가 커지면.

### D-003: 맵을 바이너리 `.map` 으로 StreamingAssets 에 두고 런타임 전송 (2026-11-18)
- 결정: 스테이지는 씬이 아니라 `.map` 파일. 호스트가 읽어 지형은 바이트로 전송, 오브젝트는 네트워크 스폰 후 같은 데이터로 속성 복원.
- 이유: 씬 하나(InGame)로 모든 스테이지 처리, 빌드 없이 스테이지 추가, 호스트만 파일이 있어도 진행 가능.
- 검토한 대안: 스테이지별 씬 (씬 수 증가, NGO 씬 전환 반복), JSON (크기·곡선 저장).
- 결정 과정: 코드에서 역추적 (`MapSerializer` v2 주석, `RemoveOldTopDownMaps` 로 이전 탑다운 맵 정리 흔적).
- 다시 검토할 조건: 맵에 들어갈 데이터가 크게 늘거나 Workshop 등 외부 배포가 필요해지면.

### D-004: 퍼즐 신호를 정수 채널로 연결 (2026-11-18)
- 결정: 스위치·압력판은 채널 번호로 신호를 내고, 문·발판·자석 극이 같은 번호를 듣는다 (OR 결합).
- 이유: 맵 파일에 오브젝트 참조 대신 숫자만 저장하면 되어 직렬화가 단순.
- 검토한 대안: 오브젝트 간 직접 참조 (인덱스 저장·재연결 필요).
- 결정 과정: 코드에서 역추적 (`PuzzleChannels`).
- 다시 검토할 조건: AND 조건, 타이머 등 복합 논리가 필요해지면.

### D-005: 에디터 코드 생성으로 씬·프리팹 구성 (2026-11-18)
- 결정: 레이어·프리팹·레지스트리·샘플 스테이지·씬 UI 를 `GameSetupBuilder` 메뉴로 생성.
- 이유: 반복 가능한 구성, 프리팹 수작업 실수 방지.
- 검토한 대안: 수작업 씬 편집.
- 결정 과정: 코드에서 역추적.
- 다시 검토할 조건: 아트·레벨 디자인이 수작업 편집 위주가 되어 재생성이 수작업을 덮어쓰게 되면.

### D-006: 플레이어 상태 패턴 (2026-11-23)
- 결정: `IPlayerState`(Enter/Exit/Tick/FixedTick) 일반 C# 클래스 4개(Grounded/Airborne/Dead/InGoal) + `PlayerStateMachine`. 주인 PC 전용, 동기화 없음. 파일은 `Game/Player/States/`.
- 이유: `grounded`·`deathReported`·`InGoal` 분기가 한 메서드에 섞여 조작감 수정이 어려웠음. 상태별로 나누면 자력과의 상호작용을 상태마다 다르게 줄 수 있음.
- 검토한 대안: 상태별 MonoBehaviour (프리팹·네트워크 컴포넌트 순서 관리 부담), enum + switch (분기가 다시 한 곳에 몰림).
- 결정 과정: 사용자 요청(State 패턴) → Q4(4개 상태), Q5(Dead 에서 입력 정지), Q6(일반 클래스), Q7(동기화 없음) 승인.
- 다시 검토할 조건: 상태별 애니메이션이 생기면 상태를 NetworkVariable 로 동기화.

### D-007: 입력 × 자력 합성 규칙과 타일 충돌 병합 (2026-11-23)
- 결정: 이동 계산을 `PlayerMotor` 로 분리. 자기장이 셀수록 조작력·마찰 감소(묵직·끈적), 자력을 거스르면 버티는 힘이 1초에 걸쳐 2.2배까지 증가(꾹 눌러 탈출), 입력 축 흔들림 억제 0.35배, 가로 속도 상한 이동 속도 × 1.5, 위쪽 자력이 중력의 0.6배 이상이면 부양(낙하 추가 중력 끔). 지형은 `CompositeCollider2D` 병합 + 플레이어 콜라이더 둥근 모서리.
- 이유: 재현 결과 ① 타일마다 따로 있는 충돌 상자의 이음새에서 방향 전환 시 속도 0 정지(약 1,100회 전환 중 122회), ② 입력 가속(80) < 자력 최대 힘(150) 이라 같은 극 자석 쪽으로 못 가고 다른 극 자석에서 못 빠져나옴.
- 검토한 대안: 흔들림 억제를 플레이어에서 끄기 (사용자: 끈적함은 유지하되 자연스럽게), 입력이 자력을 항상 이기게 하기 (자성 퍼즐 의미가 사라짐).
- 결정 과정: 재현 시뮬레이션 → Q2 "끈적하되 입력과 상호작용" → 수정 후 같은 시뮬레이션으로 확인 (정지 0회, 밀어내는 자석 쪽 1.92초에 도달, 당기는 자석에서 1.16초 만에 탈출).
- 다시 검토할 조건: 실제 플레이에서 자석 근처 조작이 너무 무겁거나 가벼우면 `PlayerController` 의 자성 상호작용 값 조정.

### D-008: 자성 부분 차폐 (2026-11-23)
- 결정: 차폐 판정을 "가장 가까운 점끼리 잇는 선 1개" 에서 "두 물체 안쪽 3점 × 3점 = 9개 판정선(두께 0.04 원 이동)" 으로 바꾸고, 힘에 가려지지 않은 비율을 곱한다. 9개 모두 막히면 완전 차폐.
- 이유: 가장 가까운 점이 자석 모서리라 판정선이 바닥 윗면과 상자 옆면(0.96 크기, 0.02 틈)을 스치며 새어, Stage03 에서 상자로 가린 자석이 상자 왼쪽 플레이어에게 최대 229 의 힘을 줬음.
- 검토한 대안: 켜짐/꺼짐 차폐 (중심선·최근접선 중 하나라도 막히면 0) — 단순하지만 가장자리를 지날 때 힘이 갑자기 끊겨 덜컹거림.
- 결정 과정: Stage03 배치 재현(9개 위치 중 4곳 누설) → 사용자 부분 차폐 승인 → 수정 후 9곳 모두 완전 차폐, 선 판정의 0.02 틈 누설(11%)은 두께 0.04 로 해결.
- 함께 바뀐 동작: 바닥 홈에 박힌 자석은 옆 바닥에서 일부만 보여 힘이 약해짐 (Stage01 자석 옆 약 100% → 33%). 자석 바로 위 부양·Stage02 선반 자석 → 상자 힘은 그대로.
- 다시 검토할 조건: 자성체가 많아져 판정선 비용(쌍마다 9회)이 문제가 되거나, 옆에서 끌어당기는 퍼즐이 필요해지면.

### D-009: 중립 극 (2026-11-23)
- 결정: `MagnetPole.Neutral = 2` 추가. 플레이어는 Q = N극, E = S극, 이미 그 극이면 중립 (쿨다운 0.25초 공통, 시작 N). 중립은 자력을 주지도 받지도 않고, 테두리 회색·게임 중 범위 표시 숨김. 맵 오브젝트도 중립 선택 가능, 극 전환 스위치는 중립을 바꾸지 않음(`Opposite(Neutral) = Neutral`).
- 이유: 플레이어가 자성을 끌 수 있어야 자석 근처에서 벗어나거나 다른 플레이어에게 영향을 주지 않을 수 있음. 기존 enum 에 값을 더하면 네트워크 동기화·색 표시·맵 저장을 그대로 쓰고 기존 맵 파일(N=0, S=1)과 호환.
- 검토한 대안: `MagnetBody` 에 별도 켜짐/꺼짐 값 (동기화 값이 하나 더 늘어남).
- 결정 과정: 사용자 요청(Q/E/중립) → Q1~Q6 모두 권장안 승인.
- 다시 검토할 조건: 극 외에 세기 단계 조절 등 플레이어 자성 조작이 더 늘어나면 별도 상태로 분리.

### D-010: 호스트 소유 테스트 플레이어 (2026-11-23)
- 결정: 같은 `Player` 프리팹을 호스트 소유로 생성하고 `PlayerController.IsTestDummy`(NetworkVariable) 로 구분. 첫 스테이지·에디터/Development Build·`spawnTestPlayer` 일 때만. 마우스 조작은 별도 컴포넌트 `TestPlayerMouseControl` (드래그 이동, 우클릭 극 순환).
- 이유: 자성·이동·충돌이 실제 플레이어와 같아 혼자서도 플레이어 간 자성을 시험할 수 있음.
- 검토한 대안: 자성만 가진 별도 더미 프리팹 (실제 플레이어 동작과 달라짐), 키보드 조작 전환 (정확한 위치 배치가 어려움).
- 결정 과정: Q1~Q5 모두 권장안 승인 (드래그, 우클릭 극, 생성 조건, 규칙 제외, 같은 프리팹).
- 다시 검토할 조건: 테스트 기능이 늘어나면 디버그 전용 모듈로 분리하거나 정식 빌드에서 코드 제외(`#if`).

### D-011: MapEditor Play 시험을 런타임 로컬 호스트로 (2026-12-06)
- 결정: MapEditor 씬의 `MapEditorPlaytest` 가 Play 시 `NetworkManager` + `UnityTransport` 를 런타임에 만들어 혼자 호스트로 시작하고, InGame 과 같은 방식(맵 오브젝트 네트워크 스폰, 플레이어 `SpawnAsPlayerObject`)으로 맵을 띄운다. 스폰 코드는 `InGameManager` 의 정적 메서드로 공유.
- 이유: 플레이어·퍼즐 코드가 모두 `IsSpawned`/`IsOwner`/`IsServer` 를 전제로 해서, 네트워크 없이 돌리려면 그 분기를 전부 고쳐야 함. 로컬 호스트면 코드 변경 없이 실제 게임과 같은 동작.
- 검토한 대안: 네트워크 없는 오프라인 모드 (전 시스템 분기 추가), MapEditor 에서 InGameManager 재사용 (파일 기반 스테이지 진행·전원 재시작 규칙이 편집 중 시험과 맞지 않음).
- 결정 과정: 계획 승인 + Q2(쓰러지면 그 플레이어만 복귀), Q3(SharedCamera) 승인.
- 다시 검토할 조건: MapEditor 에서 여러 명 접속 시험이 필요해지면 (지금은 혼자 + 테스트 플레이어).
- 참고: `NetworkManager.Shutdown()` 은 호출하지 않음 (Play 종료 시 오브젝트와 함께 정리).

### D-012: 테스트 플레이어 위치를 맵 파일에 저장 (.map v3) (2026-12-06)
- 결정: `MapTileKind.TestPlayer` 타일(Spawn 레이어)을 `MapData.testSpawns` 로 내보내고 `.map` 끝(오브젝트 뒤)에 셀 목록 추가, `CurrentVersion = 3`. InGame 에서 맵에 TestPlayer 칸이 있으면 그 칸마다 테스트 플레이어 생성 (에디터·Development Build + `spawnTestPlayer` 일 때만), 없으면 기존처럼 첫 스테이지에 하나.
- 이유: 사용자 요청(Q1: 실제 InGame 에서도 TestPlayer 칸이 있으면 생성).
- 검토한 대안: MapEditor 시험 전용으로만 쓰고 저장 안 함 (형식 변경 없음, 권장안이었으나 거절).
- 결정 과정: Q1 사용자 답변.
- 다시 검토할 조건: 정식 빌드에서도 테스트 플레이어가 필요해지면 `Debug.isDebugBuild` 조건 재검토.

### D-013: 서로 당기는 플레이어의 몸을 타고 오르기 (2026-12-12)
- 결정: 입력 방향 옆에 맞닿은(0.05 이내) 다른 플레이어가 있고 그 플레이어에게서 받는 자력이 그쪽을 향하면(다른 극) `ClimbingState` 로 전환. 중력 0, 위로 `climbSpeed`(4), 상대 쪽 가로 1.5 로 붙어 오르다 발바닥이 상대 머리를 넘으면 종료 → 타원 곡면을 따라 위로 넘어감. 판정·이동은 `PlayerMotor`(`CanClimb`/`ApplyClimb`/`EndClimb`). 오르는 중 점프 없음, 대상은 플레이어만, 중립·같은 극은 기존대로 밀어냄.
- 이유: 사용자 요청 (당기는 상태에서 몸을 비비면 밀지 않고 타고 지나가기). 상태로 분리한 것은 8번 규칙(상태별 분기는 `States/`).
- 검토한 대안: `PlayerMotor.ApplyHorizontal` 안에서 조건부로 세로 속도만 덧붙이기 (상태 분기가 Motor 에 섞이고 중력 복구 시점이 흩어짐).
- 결정 과정: 계획 승인.
- 다시 검토할 조건: 자석 상자·고정 자석에도 오르기를 허용하거나, 오르는 중 점프(벽 차기)가 필요해지면.

### D-014: 슬라임 변형을 HLSL 쉐이더 역샘플링으로 (2026-12-16)
- 결정: `Assets/Shaders/SlimeDeform.shader`(URP 2D Unlit, 손으로 작성한 HLSL). 출력 픽셀마다 원본 32×32 텍셀을 역으로 계산(텍셀 격자 스냅 + 점 샘플링). 접촉면마다 볼 변형, 반대쪽 두 면 눌림 시 수직 부풀기(pinch), 늘어남. 정점 단계에서 사각형을 `_Expand`(2)배 키워 늘어날 공간 확보.
- 이유: 참고 프로토타입(JS 캔버스, CPU 픽셀 루프)의 역샘플링 구조가 프래그먼트 쉐이더와 같아 그대로 옮길 수 있음. 접촉면 반복문과 배열 전달은 Shader Graph 로 다루기 어려움.
- 검토한 대안: Shader Graph + Custom Function (배열 속성 미지원, 결국 HLSL 필요), CPU 에서 텍스처 재생성 (참고 사이트 방식, 슬라임마다 매 프레임 텍스처 업로드), Sprite-Lit (현재 Global Light 하나라 불필요).
- 결정 과정: Q1~Q5 질의 (Q5 는 HLSL 설명 후 승인) → 계획 승인.
- 다시 검토할 조건: 2D 점광원 연출이 생기면 Lit 버전, 대각선 늘어남에서 빈 픽셀이 눈에 띄면 행 채우기 패스 추가.

### D-015: 변형 값을 MaterialPropertyBlock 배열로 슬라임마다 전달 (2026-12-16)
- 결정: `SlimeDeformer` 가 `_Contacts[8]`(방향 xy, 누름 z, 하중 w) + `_ContactCount` 를 렌더러별 `MaterialPropertyBlock` 으로 넘김. 쉐이더 상한 8 고정, 인스펙터 `maxContacts`(1~8)로 실제 수 조절. 값은 네트워크로 보내지 않고 각 PC 가 동기화된 위치·극으로 계산.
- 이유: 머티리얼 복제 없이 슬라임마다 다른 값. HLSL 배열 크기는 컴파일 시 고정이라 상한을 두고 개수만 조절.
- 검토한 대안: 슬라임마다 머티리얼 인스턴스 (에셋·메모리 증가), 변형 값 동기화 (트래픽 증가, 위치가 이미 동기화되므로 불필요).
- 결정 과정: Q4 (최대 접촉 수 인스펙터 조절) 승인.
- 다시 검토할 조건: 슬라임이 수십 개로 늘어 SRP Batcher 배칭 제외가 성능 문제가 되면.

### D-016: 극 테두리를 쉐이더가 그림 (2026-12-16)
- 결정: `PoleOutline` 스프라이트 렌더러는 꺼 두고, `MagnetVisual` 이 바꾸는 그 색을 `SlimeDeformer` 가 `_OutlineColor` 로 복사. 쉐이더가 변형된 외곽선 바로 바깥 1텍셀에 테두리를 그림.
- 이유: 별도 타원 스프라이트는 변형된 몸 모양을 따라가지 못함. 색만 가져오면 `MagnetVisual`(극 색, 전환 깜빡임)을 수정하지 않아도 됨.
- 검토한 대안: 테두리 스프라이트에도 같은 변형 적용 (모양이 몸과 어긋남), `MagnetVisual` 이 쉐이더에 직접 쓰기 (자성 표시 코드가 슬라임 렌더링에 의존).
- 결정 과정: 계획 승인.
- 다시 검토할 조건: 테두리 두께를 2텍셀 이상으로 키우거나 상자·자석에도 같은 쉐이더를 쓰게 되면.

### 미결 사항 (provisional)
- `Data/`, `UI/DefaultFontApplier.cs`, `Prefabs/UI/SoldierListItem.prefab`, `Scenes/SampleScene.unity`, `Settings/InputSystem_Actions.inputactions`: 이전 기획 잔여물. 기본안 = 삭제 (사용자 확인 필요).
- `코드 구조.md`: 패키지 분리 전 내용. 기본안 = 이 문서로 대체하고 삭제 또는 보관 표시.
- 루트 `MagneticMultiGame.Steam.csproj`: 잔여 파일. 기본안 = 삭제.
- 게임 코드 asmdef 미사용: 기본안 = 현재 유지 (규모가 커지면 `MagneticMultiGame.Game` asmdef 분리 검토).
- 조작감 수치(점프·이동 속도): 실제 플레이로 조정 필요.

## 10. 변경 이력
- 2026-11-23: 기존 코드 분석으로 최초 작성
- 2026-11-23: 플레이어 상태 패턴(States/, PlayerMotor) 도입, 입력 × 자력 합성 규칙, 지형 충돌 병합(CompositeCollider2D)·플레이어 둥근 모서리, 낮은 점프·발판 탑승 버그 수정 (D-006, D-007)
- 2026-11-23: 자성 차폐를 부분 차폐(9개 판정선, 가려진 비율만큼 약해짐)로 변경 (D-008)
- 2026-11-23: 중립 극 추가, 극 조작을 Q(N)/E(S)/같은 키 중립으로 변경 (D-009)
- 2026-11-23: 쓰러진 상태에서 Q/E 극 전환 차단 (PlayerController.IsDead)
- 2026-11-23: 첫 스테이지 테스트 플레이어 (호스트 마우스 드래그·우클릭 극 전환) (D-010)
- 2026-12-06: MapEditor Play 시험(로컬 호스트, MapEditorPlaytest), TestPlayer 타일·.map v3 테스트 플레이어 칸, InGame 테스트 플레이어 여러 명 (D-011, D-012)
- 2026-12-12: 플레이어 외형·콜라이더를 세로 타원(PolygonCollider2D, 회전 고정)으로 변경, 서로 당기는 플레이어 타고 오르기 ClimbingState (D-013)
- 2026-12-16: `MagnetBody.TryGetForceFrom` 에 AABB 사전 거리 검사 추가. 픽셀아트 슬라임 변형 쉐이더(SlimeDeform) + SlimeDeformer + 임시 슬라임 텍스처, Player 프리팹 적용 (D-014, D-015, D-016)
