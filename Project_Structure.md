# Project Structure

> Last updated: 2026-12-28 (D-032)
> 작업 전 1~5번은 항상 읽고, 6~9번은 작업 대상 시스템과 관련된 부분만 읽는다.

## 1. 프로젝트 개요
- 장르 / 핵심 게임 루프: 2D 자성(N/S) 협동 퍼즐 플랫포머. Steam 로비에서 모임 → 호스트가 시작 스테이지 선택 → 다 같이 극을 바꾸며(Q/E) 서로 붙어 이동하고 스위치·압력판·열쇠로 길을 열고 → 전원이 목표 문에 들어가면 클리어 → 다음 스테이지(파일 이름 순) → 마지막이면 로비로. 한 명이 쓰러지면 전원 재시작.
- 환경 프로필: `unity` (전체)
- 대상 플랫폼: PC Standalone (Steam). Steam 리슨 서버 멀티플레이 (1~8인, `DefaultSessionPreset`)
- Unity 버전: 6000.3.24f1 (Unity 6.3 LTS)
- 렌더 파이프라인: URP 17.3.0 (2D Renderer, `Assets/Settings/Renderer2D.asset`)
- 주요 패키지:
  - `com.magnetic.steamlobby` 0.1.0 (로컬 패키지 경로는 Packages/manifest.json 참조. 로비·세션·Steam 트랜스포트)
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
    │   │   ├── Player/    # 플랫포머 조작(PlayerController), 이동 계산(PlayerMotor), 극 전환, 연결·그룹 물리(SlimeBond/SlimeGroup/SlimeOrbit/SlimeShape), 도트 외형과 지형 접촉(SlimeDeformer/SlimePixels/SlimeFrames/SlimeGroundSolver), 테스트 플레이어 마우스·방향키 조작
    │   │   │   └── States/  # 플레이어 상태 패턴 (Grounded/Airborne/Bonded/Dead/InGoal)
    │   │   ├── Puzzle/    # 채널 신호, 스위치·압력판·문·발판·열쇠·목표 문·가시·상자
    │   │   ├── Map/       # 맵 데이터·.map 직렬화·라이브러리·렌더러·제작 도구·인원별 배치
    │   │   ├── InGame/    # 스테이지 진행 관리, 카메라, 인게임 UI, 플레이어 표시 정보, MapEditor Play 시험
    │   │   └── Lobby/     # 로비 화면의 맵 선택
    │   ├── Editor/        # GameSetupBuilder(씬·프리팹·샘플 스테이지 생성), MapAuthoringEditor, PlayerCountLayoutEditor, SlimeVisualSetup(슬라임 외형 적용)
    │   ├── Data/          # [미사용] 이전 기획(용병단)의 병사·지휘관 데이터
    │   └── UI/            # [미사용] DefaultFontApplier
    ├── Samples/Magnetic Steam Lobby/0.1.0/   # 패키지 샘플 (Lobby UI, Korean Log Console)
    ├── Shaders/
    │   ├── SlimeDeform.shader         # URP 2D Unlit, 도트·광택·눈과 극 코어 합성
    │   ├── SlimeMotion.hlsl           # 50Hz 동작, 접촉면·발바닥과 얼굴 위치 계산
    │   └── SlimeTracks.hlsl           # 걷기·당김·분리의 압축된 원본 윤곽
    ├── Art/Slime/                     # Slime32.png (32×32 임시 슬라임, Point·FullRect·PPU 32), SlimeDeform.mat
    ├── Prefabs/
    │   ├── Game/Player.prefab
    │   ├── MapObjects/    # 맵 오브젝트 11종 (NetworkObject)
    │   ├── SteamLobbyUI/  # 로비 UI 항목 (샘플용)
    │   └── UI/SoldierListItem.prefab   # [미사용]
    ├── Map/
    │   ├── Tiles/         # MapTile 에셋 (Floor, Wall, Spawn, TestPlayer, Decoration1~3), Tile Palette
    │   └── MapObjectRegistry.asset      # MapObjectType → 프리팹
    ├── StreamingAssets/Maps/   # Stage01~04.map (파일 이름 순 = 진행 순)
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
- **스테이지 로드 (호스트, `ServerLoadStage`)**: 기존 맵 오브젝트 Despawn → `PuzzleChannels.Reset` → `serial++` → `.map` 파싱·지형 렌더 → `MapObjectRegistry` 프리팹 Instantiate + `MapObject.Apply(data)` + `Spawn` → 참가자에게 `MMG_Map` 전송 → 플레이어를 스폰 지점으로 (`ServerResetTo` → 호스트 Teleport) → 배너.
- **인원별 배치 확정 (호스트)**: `.map` 파싱 직후 `PlayerCountResolver.Resolve(map, 인원)` 으로 이번 인원의 배치만 남긴 맵을 만들고, 그 맵으로 지형·오브젝트 생성과 `MMG_Map` 전송을 한다 (`InGameManager.TryResolveForPlayers`, 인원별 값이 없는 맵은 원본 그대로. 참가자 코드·메시지 형식 그대로). 인원(`InGameManager.ServerStagePlayerCount`) = 첫 시작은 게임 시작 때의 로비 명단(`SessionKeys.Roster`, 없으면 `ServerManager.PlayerCount`), 재시작·다음 스테이지는 실제 접속 인원(승인 대기자·테스트 플레이어 제외). 스테이지 도중에는 바뀌지 않음.
- **맵 오브젝트 복원 (참가자)**: `MapObject` 가 `ObjectIndex`/`StageSerial` NetworkVariable 과 `MapContext.Map` 이 모두 준비되면 `Apply` → `IMapObjectProperties.ReadProperties` 로 인스펙터 값 복원.
- **조작**: 주인 PC가 A/D 이동, W/S 회전, Space 점프, F 문·스위치, G 열쇠 내려놓기를 읽는다. 키 변화와 단발 입력을 한 바이트로 묶어 호스트에 보낸다. Q=N, E=S, 같은 극 재선택=중립은 PlayerMagnet이 소유자 권한으로 쓴다.
- **물리**: 호스트의 PlayerController.FixedUpdate가 스폰 목록 순서로 한 번에 처리한다. SlimeGroup.Step → 접합부 정리와 반대 극 접촉 검사 → 그룹별 이동·점프·회전 → 각 상태의 상호작용과 사망 판정. 인원이 한 명이어도 같은 PlayerMotor 식을 쓴다. 스폰 중에는 고정 스텝을 1/90초로 설정하고 마지막 퇴장 시 복구한다. 짧은 방향 입력은 6틱 보존한다. 점프는 6번째 틱에 이륙하고 키를 놓아도 상승 속도를 줄이지 않는다. NetworkTransform 위치는 호스트 권한이다.
- **연결**: 반대 극이 닿으면 첫 접촉면을 정렬한다. W/S와 A/D의 상대 입력 중 접선 성분으로 회전하고 법선 성분으로 누르거나 늘인다. 정수리에서 S만 누르면 눌린다. 좌우로 서로 당기면 한 접합부만 늘어나고 0.8초에 갈라진다. 중간에 놓으면 시간이 초기화된다. 두 무리 사이의 재부착 유예는 0.55초다. 같은 극·중립 전환, 사망, 목표 진입, 리셋, 드래그, 퇴장 시 해당 연결을 해제한다.
- **자성**: 호스트가 플레이어와 상자의 힘을 처리한다. 다른 무리의 플레이어는 중심 거리로 계산한다. 반대 극은 60px, 같은 극은 52px에서 시작하며 이탈 여유는 5px이다. 지형·상자 자력은 기존 MagnetBody를 유지한다.
- **퍼즐 신호**: 스위치·압력판(호스트) → `PuzzleChannels.SetSource(channel, id, active)` → 문·발판(`ChannelMover`)·자석 극(`ObjectMagnetPole`)이 `IsActive(channel)` 을 읽음. 결과는 NetworkVariable/NetworkTransform 으로 동기화.
- **사망**: 가시(`Hazard`) 접촉 또는 맵 아래 낙하 → `ReportDeath` → `InGameManager.ServerPlayerDied` → `resetDelay` 후 같은 스테이지 재로드.
- **테스트 플레이어 (에디터·Development Build, `InGameManager.spawnTestPlayer`)**: 스테이지 로드 시 맵에 TestPlayer 칸(`MapData.testSpawns`)이 있으면 그 칸마다 하나씩 (모든 스테이지), 없으면 첫 스테이지(인덱스 0)에만 하나 (접속자 수 다음 스폰 칸). 호스트가 `InGameManager.ServerCreateTestPlayer` 로 `Player` 프리팹을 호스트 소유로 생성 (`IsTestDummy = true`) + `TestPlayerMouseControl` 부착. 좌클릭 드래그 = 마우스 쪽 속도로 끌기(`Held` 동안 이동 계산 생략), 우클릭 = 극 N→S→중립. 첫 번째 테스트 플레이어만 방향키와 오른쪽 Ctrl로 조작할 수 있다. ↑는 위 입력과 점프, 오른쪽 Ctrl은 점프만 담당한다. Q/E 무시, 클리어 판정·접속자 목록·`Find` 제외, 쓰러지면 자기만 자기 칸으로(`ServerResetTestPlayer`). 필요 수보다 많으면 Despawn.
- **클리어**: 호스트 `Update` 에서 테스트 플레이어를 뺀 모든 `PlayerController.InGoal` 이 true → 배너 → `clearDelay` 후 `MapLibrary.GetNextStage` → 없으면 `ServerManager.EndGame()`.

### 씬 전환
- Lobby → InGame: `ServerManager.StartGame()` 이 NGO 씬 매니저로 전환 (Single). 게임 코드에서 `SceneManager.LoadScene` 직접 호출하지 않음.
- InGame → Lobby: 호스트 `ServerManager.EndGame()` (ESC 메뉴 또는 마지막 스테이지 클리어), 참가자 `LeaveSession()`. `NetworkManager.Shutdown()` 직접 호출 금지.
- 난입: 호스트 승인(`InGameUI` 난입 패널 → `ApproveJoin`) 후 접속 → `OnSynchronizeComplete`/`OnLoadComplete` → `PrepareClient` → 현재 스테이지 스폰 지점에 생성.
- MapEditor 씬: 빌드에 포함되지 않는 제작 전용 씬. Play 하면 `MapEditorPlaytest` 가 `MapAuthoring.ToMapData()` → 편집용 Grid 숨김 → 런타임 `NetworkManager` + `UnityTransport` 로컬 호스트 시작(씬 관리 끔, `DefaultNetworkPrefabs`) → `MapRenderer.Build` + `MapContext.Set` → 맵 오브젝트 스폰(`InGameManager.ServerSpawnMapObject`) → 내 플레이어(Spawn 0번) + TestPlayer 칸마다 테스트 플레이어. 카메라는 `SharedCamera`. 쓰러지면 그 플레이어만 자기 칸으로(`PlayerController.ReportDeath` → `InGameManager` 가 없으면 `MapEditorPlaytest.ServerResetPlayer`). `MapAuthoring.previewPlayerCount` 인원으로 확정한 맵을 시험, 0(기본)이면 1명 + TestPlayer 칸 수.

## 5. 시스템 맵
경로는 `Assets/Scripts/` 기준.

| 시스템 | 책임 | 주요 파일 | 의존하는 시스템 | 이 시스템을 쓰는 곳 |
|---|---|---|---|---|
| Common | 물리 레이어 상수, 로비 데이터 키 | `Game/GameLayers.cs`, `Game/GameSessionKeys.cs` | - | Magnet, Player, Puzzle, Lobby, InGame, Editor |
| Session (패키지) | Steam 로비, NGO 호스트/클라이언트 시작·종료, 난입, 플레이어 색 | 패키지 `ServerManager`, `SteamLobbyService`, `SessionPreset` | Steamworks.NET, NGO | Lobby, InGame, 샘플 Lobby UI |
| Lobby | 호스트의 시작 스테이지 선택·시작 조건 | `Game/Lobby/MapSelector.cs` | Session, Map(`MapLibrary`), Common | Lobby 씬 |
| Map | 맵 데이터 모델, `.map` v3 직렬화, 파일 목록, 지형 렌더, 오브젝트 데이터 복원, 현재 맵 공유, 인원별 배치 | `Game/Map/MapData.cs`, `MapObjectData.cs`, `MapSerializer.cs`, `MapLibrary.cs`, `MapRenderer.cs`, `MapObject.cs`, `MapObjectRegistry.cs`, `MapContext.cs`, `MapTile.cs`, `MapAuthoring.cs`, `PlayerCountValues.cs`, `PlayerCountResolver.cs`, `PlayerCountLayout.cs` | NGO(`MapObject`) | InGame, Lobby, Magnet, Puzzle, Player, SharedCamera, Editor |
| Magnet | 자성 힘 계산(감쇠·차폐·최대 힘·흔들림 억제), 범위/테두리 표시 | `Game/Magnet/MagnetBody.cs`, `MagnetVisual.cs` | Map(`IMapObjectProperties`), Common, NGO(권한 판정) | Player(`PlayerMagnet`), Puzzle(`ObjectMagnetPole`), 프리팹 |
| Player | 플랫포머 이동·점프, 입력 × 자력 합성, 상태 전환, 연결·회전(W/S), 상호작용(F/G), 상자 밀기, 사망 판정, 탑승 이동, 극 전환(Q/E), 슬라임 접합·표시용 픽셀 윤곽 계산 | `Game/Player/PlayerController.cs`, `PlayerMotor.cs`, `PlayerMagnet.cs`, SlimeBond.cs, SlimeGroup.cs, SlimeOrbit.cs, SlimeShape.cs, SlimeFrames.cs, SlimePixels.cs, `SlimeGroundSolver.cs`, `SlimeDeformer.cs`(+`Shaders/SlimeDeform.shader`, `SlimeMotion.hlsl`, `SlimeTracks.hlsl`), `TestPlayerMouseControl.cs`, `States/*.cs` | Magnet(`TryGetForceFrom`, `All`), Puzzle(`IInteractable`, `KeyItem`, `PushableBox`, `Hazard`), Map(`MapContext`), InGame(`InGameManager`, `PlayerAvatar.InputBlocked`), Input System | InGame, Puzzle(`GoalDoor`, `KeyItem`, `PoleSwitch`), SharedCamera |
| Puzzle | 채널 신호, 스위치·압력판·문/발판·열쇠·목표 문·가시·상자·오브젝트 극 | `Game/Puzzle/PuzzleChannels.cs`(+`IInteractable`), `PoleSwitch.cs`, `PressurePlate.cs`, `ChannelMover.cs`, `KeyItem.cs`, `GoalDoor.cs`, `Hazard.cs`, `PushableBox.cs`, `ObjectMagnetPole.cs` | Map(`IMapObjectProperties`), Player, Magnet, Common | Player, InGame(`PuzzleChannels.Reset`) |
| InGame | 스테이지 로드·재시작·클리어·다음 스테이지, 맵 전송, 플레이어 스폰, 공유 카메라, 인게임 UI, 플레이어 표시 정보, MapEditor Play 시험(로컬 호스트) | `Game/InGame/InGameManager.cs`, `InGameUI.cs`, `SharedCamera.cs`, `PlayerAvatar.cs`, `MapEditorPlaytest.cs` | Session, Map, Player, Puzzle, Input System, NGO UnityTransport | InGame 씬, MapEditor 씬, Player |
| Editor Tools | 레이어·물리 재질·프리팹·레지스트리·샘플 스테이지·씬 일괄 생성, 맵 내보내기/불러오기, 인원별 배치 편집(자동 저장·자동 채우기), 슬라임 외형 적용 | `Editor/GameSetupBuilder.cs`(+`.Prefabs.cs`, `.Stages.cs`), `Editor/MapAuthoringEditor.cs`, `Editor/PlayerCountLayoutEditor.cs`, `Editor/SlimeVisualSetup.cs` | 전 시스템 | 메뉴 `Tools > Magnetic Multi-Game > Setup Game Scenes` / `Apply Slime Visual`, `MapAuthoring` 인스펙터 |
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
        PressurePlate = 5, Gate = 6, MovingPlatform = 7, Key = 8, GoalDoor = 9, Spike = 10, SolidBlock = 11 } // 값 변경 금지 (바이너리)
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
        public int previewPlayerCount;                 // 보고 편집하는 인원 (0 = 기본, 1~8)
        public MapData ToMapData(); public void FromMapData(MapData map);
        public void SetPreviewPlayerCount(int playerCount); // 이전 인원 기록 → 새 인원 적용
        public PlayerCountLayout[] GetLayouts();
    }

    // ---- 인원별 배치 ----
    [Serializable] public class PlayerCountValues
    { public int playerCount; public bool visible; public Vector2 position, scale, moveOffset; public int requiredCount;
      public PlayerCountValues Clone(); public bool SameLayout(PlayerCountValues other); }
    public enum PlayerCountAnchor : byte { Bottom = 0, Center = 1, Top = 2 }
    [Serializable] public class PlayerCountFormula     // 기본 배치 + 증가량 × (인원 - baseCount)
    { public int baseCount; public Vector2 sizeStep, positionStep; public PlayerCountAnchor anchor;
      public PlayerCountValues Evaluate(PlayerCountValues source, int playerCount, bool extendMoveOffset); }

    public static class PlayerCountResolver
    {
        public const int MinCount = 1, MaxCount = 8;
        public static string Key(int playerCount, string name);      // "count.8.sy"
        public static int Clamp(int playerCount);
        public static bool HasValues(MapObjectData data); public static bool HasCount(MapObjectData data, int playerCount);
        public static void Write(MapObjectData data, int playerCount, PlayerCountValues v);
        public static PlayerCountValues Read(MapObjectData data, int playerCount);
        public static MapData Resolve(MapData source, int playerCount); // 원본 유지, 나오지 않는 오브젝트·인원별 키 제거. 인원별 값이 없으면 원본 반환
    }

    [ExecuteAlways] [RequireComponent(typeof(MapObject))]
    public class PlayerCountLayout : MonoBehaviour     // 제작용. 필요한 오브젝트 인스턴스에만, 프리팹에는 넣지 않음
    {
        public PlayerCountValues BaseValues { get; } public IReadOnlyList<PlayerCountValues> Values { get; }
        public PlayerCountFormula Formula { get; } public int ViewCount { get; }
        public PlayerCountValues Find(int playerCount); public PlayerCountValues GetOrCreate(int playerCount);
        public PlayerCountValues GetEffective(int playerCount);      // 0 = 기본. 없으면 바로 아래 인원 → 기본
        public void CaptureView(int playerCount); public void ApplyView(int playerCount);
        public void Remove(int playerCount); public void AutoFill(); public void RefreshVisibility();
        public void WriteTo(MapObjectData data); public void ReadFrom(MapObjectData data); // MapAuthoring 이 Capture/Apply 뒤에 호출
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
        internal static readonly List<MagnetBody> MapSources; // OnEnable 시 Player 레이어 제외, OnDisable 시 해제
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
        public readonly NetworkVariable<bool> IsTestDummy; // 호스트가 생성 전 설정. 주 조작키 무시, 클리어·목록·재시작 제외
        public static readonly List<PlayerController> All;
        public static PlayerController Find(ulong clientId); // 테스트 플레이어 제외
        public static bool IsCarryingKey(PlayerController player);
        public bool IsGrounded { get; }
        public string StateName { get; }               // 호스트 현재 상태 (디버그)
        public bool IsDead { get; }                    // 동기화한 Dead 상태 (PlayerMagnet 이 극 입력 차단에 사용)
        public void ServerResetTo(Vector2 position);
        public void ServerEnterGoal();
        // 상태가 쓰는 내부 API (같은 어셈블리)
        internal IPlayerState Grounded { get; } internal IPlayerState Airborne { get; }
        internal Bounds ContactBounds { get; }          // 한 물리 틱의 외형 접촉 검사에서만 공유
        internal void SampleTestKeys(Keyboard kb);
        internal void ChangeState(IPlayerState next);
        internal void HandleActionInput();             // F 상호작용, G 열쇠 내려놓기
        internal void AfterMove();                     // 상자 밀기 + 쓰러짐 판정 → Dead
        internal void ReportDeath();                   // 테스트 플레이어면 ServerResetTestPlayer
        internal bool Held { get; set; }               // 마우스로 끄는 중 → FixedTick 생략
        [Rpc(SendTo.Server)] private void InputRpc(Keys keys, RpcParams rpcParams = default);
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        internal void PlayReleaseRpc();                // 실제로 당겨 끊어진 접합부 한 곳에서 0.1초간 재생
        internal readonly NetworkVariable<ulong> BondParent;  // 0 또는 부모 NetworkObjectId + 1
        internal readonly NetworkVariable<ulong> JointPose;    // 부모·자식의 양자화된 접촉면
        internal readonly NetworkVariable<byte> PullFrame;
        internal readonly NetworkVariable<sbyte> Rise, FootShift;
        internal readonly NetworkVariable<uint> RecoilPose;
        internal readonly NetworkVariable<bool> Dead;
    }

    internal sealed class SlimeGroup
    {
        internal static void Step(List<PlayerController> players, float dt);
        internal static void Forget(PlayerController target);
        internal Vector2 DisplayDelta(PlayerController p); // 그룹 기준점과의 상대 배치를 지키는 호스트 표시 보정
        internal bool CoversAll { get; } // 플레이어가 모두 한 그룹이면 내부 충돌·발판 검사를 생략
        internal bool Resting { get; }   // 수평 접합과 하중이 안정된 상태
        internal int MotionVersion { get; } // 정지 조건이 깨지면 표시 캐시를 무효화
        internal Vector2 CoreField;         // 멤버별 코어에 작용하는 표시용 자력
        internal bool UnderField;
        internal float Squeeze, ReleasedAt;
    }
    internal sealed class SlimeBond
    {
        internal void Advance(float dt, bool pulling, Vector2 command, bool grounded);
        internal void RestoreFaces(); // 양쪽이 막히면 마지막으로 배치한 두 접촉면을 복원
        internal byte PullFrame { get; }  // 0이면 당기지 않음, 1~40은 표시 단계
        internal Vector2 CorePull { get; }
    }
    internal struct SlimeOrbit
    {
        internal void Step(Vector2 input, float pull, float dt, float fieldTurn, float fieldLoad);
        internal float Seat { get; }
        internal bool Pressing { get; }
        internal bool CanSettle(bool pair);
        internal void Settle(float fraction);
    }
    internal sealed class SlimeGroundSolver
    {
        internal void Step(PlayerController player, Vector2 center, Vector2 movement, float dt);
        internal bool Apply(MaterialPropertyBlock block);
        internal void Reset();
    }
    internal sealed class SlimeShape { internal void Build(int rise); internal Vector2 Offset(SlimeShape b, int degrees); }

    [RequireComponent(typeof(MagnetBody))]
    public class PlayerMagnet : NetworkBehaviour
    {
        public readonly NetworkVariable<MagnetPole> Pole; // Owner 쓰기, 시작 N
        public static MagnetPole Select(MagnetPole current, MagnetPole pressed); // Q=N, E=S, 같은 극이면 중립
    }

    public class SlimeDeformer : MonoBehaviour         // 각 PC가 동기화된 위치·극·접합부를 바탕으로 로컬 렌더링
    {
        public const int MaxContactsLimit = 8;          // 쉐이더 MAX_CONTACTS 와 같아야 함
        // 인스펙터: body, poleOutline(기존 테두리 숨김), magnet, maxContacts(1~8), contactDistance,
        //           squashBase/PerSpeed/PerForce, maxStretch, stretchFullForce, spring, damping, angleSteps, loadSteps
        // FixedUpdate: 맞닿은 플레이어 → 찌그러짐(+), 맞닿지 않고 당기는 맵 MagnetBody → 늘어남(-), 상대별 용수철
        // 고정 틱에서 보행 속도가 달라질 때 시각과 위상을 기록하고 코어 관성을 적분한다.
        // 수평 그룹과 코어가 모두 정지하면 표시 상태를 재사용한다. 숨쉬기는 셰이더 시계를 따른다.
        // LateUpdate에서 상태가 바뀌면 MaterialPropertyBlock을 갱신한다. 프레임 선택은 HLSL 정점 단계에서 처리한다.
        // _Body, _PoseState, _Travel, _Bond, _Support, _Mask[16], _Inks[4], _Pole, _Contacts[8], _ContactCount
        // _Platform, _Terrain, _TerrainSole[5] 및 공유 시계 보정값 _SlimeClockOffset
    }

    [RequireComponent(typeof(PlayerController))]
    public class TestPlayerMouseControl : MonoBehaviour // 호스트 전용, 테스트 플레이어에 런타임 부착
    {
        public static MagnetPole NextPole(MagnetPole p); // N → S → 중립 → N
    }

    public sealed class PlayerMotor                    // 이동 계산 (네트워크 무관, 시뮬레이션 테스트 가능)
    {
        internal const int TicksPerSecond = 90;
        internal const float Tick = 1f / TicksPerSecond, Pixels = 32f / 0.9f;
        public PlayerMotor(Rigidbody2D rb, Collider2D col, MagnetBody magnet);
        public float MoveInput { get; internal set; }
        public bool Grounded { get; }
        internal Collider2D GroundSurface { get; } // 탑승 또는 지면 검사에서 선택한 충돌체
        internal bool OnSlope { get; }
        internal float FloorGap { get; } // 낙하 중 지면까지 거리(도트)
        internal bool LandingOnTerrain { get; } // 이륙 여유를 적용하는 지형
        internal void Rebound(float direction); // 분리 시 양쪽 몸의 반동
        public void BufferJump();
        internal void BeginStep();
        internal bool RodePlatform { get; }
        internal struct JumpPhase
        {
            internal bool InJumpPose { get; }
            internal bool Touchdown, Supported;
            internal void Step(bool ground, float vy, bool pressed);
            internal void TrackHeight(bool grounded, bool down, float field, float speed);
        }
        internal static Vector2 Drive(Vector2 v, float steer, bool group, bool ground, bool down, bool launch, bool recoil, Vector2 field);
        internal void Commit(Vector2 velocity, JumpPhase phase, float input);
        public void ResetMotion();
        public void SetFrozen(bool value);
    }

    public interface IPlayerState
    {
        string Name { get; }
        void Enter(); void Exit();
        void Tick();                                   // 호스트 물리 스텝 시작
        void FixedTick(float dt);                      // FixedUpdate
    }
    public sealed class PlayerStateMachine { public IPlayerState Current { get; } public void ChangeState(IPlayerState next); public void Tick(); public void FixedTick(float dt); }
    public sealed class GroundedState : IPlayerState { public GroundedState(PlayerController owner, PlayerMotor motor); }
    public sealed class AirborneState : IPlayerState { public AirborneState(PlayerController owner, PlayerMotor motor); }
    public sealed class ClimbingState : IPlayerState { public ClimbingState(PlayerController owner); } // 상태 이름 Bonded
    public sealed class DeadState : IPlayerState { public DeadState(PlayerController owner, PlayerMotor motor, float timeout); }
    public sealed class InGoalState : IPlayerState { public InGoalState(PlayerMotor motor); }
}
```

### Puzzle
```csharp
namespace MagneticMultiGame.Game.Puzzle
{
    public interface IInteractable                     // F 로 조작 (스위치, 목표 문)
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
  - `NetworkPrefabsList` (`Assets/DefaultNetworkPrefabs.asset`): Player + 맵 오브젝트 11종.
- 맵 파일: `.map` 바이너리 v3 (`MapSerializer`, v1~2 읽기 유지). 지형(ground/decoration byte 배열) + 스폰 셀 목록 + 오브젝트(종류, 위치, 크기, 키→float, 키→곡선) + 테스트 플레이어 셀 목록(v3). 끝 4바이트 CRC32. 저장 위치 `Assets/StreamingAssets/Maps/`. 키 기반이라 새 인스펙터 값은 예전 파일에서 기본값으로 읽힘.
- 맵 오브젝트 속성 키 예: `door.key`, `pole.channel`, 그 밖은 각 `WriteProperties` 참고.
- 인원별 값: 오브젝트 `floats` 의 `count.<인원>.<이름>` 키. 예약 이름 `visible`, `x`, `y`, `sx`, `sy`. 그 밖은 같은 이름의 속성을 덮어씀 (`mover.dx`, `mover.dy`, `plate.required`). 인원 0 = 기본 (`count.0.visible` 만, 나오지 않을 때). 자동 채우기 공식은 저장되지 않음. 없는 인원은 바로 아래 인원 → 기본 값.
- 런타임 공유 상태: `MapContext`(정적, 현재 맵), `PuzzleChannels`(정적, 호스트 신호), `*.All` 정적 목록(`MagnetBody`, `PlayerController`, `KeyItem`, `PlayerAvatar`).
- 로비 데이터: `mmg_map`, `mmg_map_name` (`GameSessionKeys`). 패키지 자체 키는 패키지 문서 9장.
- 플레이어 데이터: 소유자는 극을 동기화하고 이동·행동 입력은 InputRpc로 보낸다. 호스트는 위치, 사망, 목표 진입, 연결 부모와 하중을 동기화한다.
- 네트워크 메시지: `MMG_Map`(serial, stageIndex, stageCount, length, bytes / ReliableFragmentedSequenced, 최대 4MB), `MMG_Ready`(빈 메시지), `MMG_Event`(배너 문자열).
- 물리 레이어: 6 Ground (지형·고정 자석·문·발판), 7 Player, 8 Props (상자), 9 Interactable (버튼·스위치·열쇠·문·가시, Ground 와만 충돌).
- 저장 데이터: 없음.
- 미사용 데이터: `Soldier`, `SoldierStats`, `SoldierStatus`, `PlayerProfile`, `SoldierDatabase` (이전 기획).

## 8. 코딩 규칙
- 이름 규칙: 클래스·public 멤버 PascalCase, private 필드 camelCase (접두사 없음), 인스펙터 노출은 `[SerializeField] private`. 호스트에서만 호출하는 메서드는 `Server` 접두사 (`ServerLoadStage`, `ServerInteract`), RPC 는 `Rpc` 접미사 + NGO 2.x `[Rpc(SendTo.X)]`.
- 주석 언어: 한국어 (`<summary>`, `[Tooltip]`, 로그 메시지 포함). 로그는 `[게임]` 같은 대괄호 접두사.
- 비동기 처리 방식: 코루틴 (`WaitForSeconds`). UniTask/async 미사용.
- 의존성 주입/참조 방식: 인스펙터 직렬화 참조 + `Instance` 정적 싱글턴(`InGameManager`, 패키지 `ServerManager`) + 정적 `All` 목록. DI 컨테이너 없음.
- 네트워크 권한: 플레이어 입력·극 = 주인 PC, 위치·물리·접합부·퍼즐 = 호스트. 상태는 NetworkVariable, 요청은 Server RPC, 대용량은 이름 있는 메시지.
- 입력: `Keyboard.current` 직접 폴링. `PlayerAvatar.InputBlocked` 가 true 면 입력 무시.
- 플레이어 동작 추가: 이동 규칙은 `PlayerMotor`, 상태별 분기는 `States/` 의 `IPlayerState` 구현으로. `PlayerController` 에 상태 분기(bool 플래그)를 다시 늘리지 않는다.
- 자석은 활성화 시점의 레이어로 맵 자석과 플레이어를 구분한다. 런타임에 분류를 바꿀 경우 MagnetBody를 비활성화한 뒤 레이어를 바꾸고 다시 활성화한다.
- 타일 충돌: 런타임 지형(`MapRenderer`)은 `CompositeCollider2D` 로 병합. 플레이어 콜라이더는 세로 타원 `PolygonCollider2D`(0.72 × 0.9, 32점, `GameSetupBuilder.EllipsePoints`) + `freezeRotation` (구르지 않음).
- SlimeShape의 행별 경계는 접합 위치와 표시가 공유한다. 맵 충돌체는 고정하고 발의 표시 높이는 FootShift로 보정한다. 슬라임 스프라이트는 Single·피벗 중앙·Full Rect·Point 필터여야 `SlimeDeform` 쉐이더가 맞게 그린다. 원본 격자는 0.9 유닛당 32픽셀이며 SlimePixels와 셰이더 양쪽의 비율을 맞춘다.
- 맵 오브젝트 추가 절차: `MapObjectType` 에 새 값 추가(기존 값 변경 금지) → 프리팹(`MapObject` + `NetworkObject`, 저장할 값은 `IMapObjectProperties`) → `MapObjectRegistry`·`DefaultNetworkPrefabs` 등록 (보통 `GameSetupBuilder` 로).
- 인원별 배치: 게임 코드는 인원별 키를 직접 읽지 않고 `PlayerCountResolver.Resolve` 로 확정된 맵만 쓴다. 새 속성을 인원별로 바꾸려면 같은 이름의 `count.<인원>.` 키를 추가한다.
- 프리팹 우선: 오브젝트 수정은 `Assets/Prefabs/MapObjects` 프리팹에서 한다. `PlayerCountLayout` 은 맵마다 다른 값이라 예외로 씬 인스턴스에 붙인다.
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

### D-017: 호스트에서 연결과 플레이어 물리 계산 (2026-12-23)
- 결정: D-002의 이동 권한과 D-013의 자동 등반을 대체한다. 호스트가 기존 2D 물리와 HingeJoint2D로 연결 트리를 계산하고 주인은 입력과 극을 전송한다. W/S는 회전, F/G는 상호작용과 내려놓기로 사용한다.
- 이유: PC별로 연결된 몸의 위치를 결정하면 서로 다른 접촉·점프·분리 결과가 생긴다.
- 검토한 대안: 소유자별 물리 유지, 연결 시에만 권한 전환. 접합 프레임에 두 시뮬레이션의 상태를 교정해야 한다.
- 결정 과정: 슬라임 궤도 물리·외형과 추천 키 배치 승인. 기존 맵과 스테이지 규칙은 유지했다.
- 다시 검토할 조건: 고지연 환경에서 입력 지연이 크면 로컬 예측을 검토한다.

### D-018: 슬라임 궤도 도트와 코어 (2026-12-23)
- 결정: 원본의 걷기 18프레임, 늘어남·반동 윤곽과 팔레트를 SlimeFrames에 보관한다. SlimePixels가 행 경계를 넘기고 기존 셰이더가 반사광·눈·코어를 그린다. D-016의 극 테두리를 N 파랑, S 빨강, 중립 흰색 다이아몬드(보라색 윤곽) 코어로 대체한다.
- 이유: 눈과 코어의 도트가 몸을 따라 찌그러지지 않도록 분리한다. 플레이어 범위는 극 변경 때만 표시해 여러 명의 얼굴이 겹쳐 가려지지 않게 한다.
- 검토한 대안: 매 프레임 CPU 텍스처 재생성. 행 단위로 경계와 색을 전달하던 구현은 D-021에서 교체했다.
- 결정 과정: 원본 sprite.js와 motion.js의 데이터를 기존 MaterialPropertyBlock 방식으로 이식했다.
- 다시 검토할 조건: 몸의 기본 해상도나 충돌체 크기가 바뀌면 도트와 월드 단위 환산을 함께 조정한다.

### D-019. 웹 캐릭터의 운동·접촉 기준 (2026-12-23)
- 결정은 [슬라임 궤도](https://mochi-orbit-pixel-room.tmdgu.chatgpt.site/)의 90Hz 입력, 점프, 회전, 변형을 기준으로 한다. D-017의 호스트 권한과 Q/E 키는 유지하되 극 전환은 누르는 즉시 처리한다. D-018의 셰이더에 손으로 그린 걷기 프레임과 접촉 마스크를 함께 사용한다.
- 기존 50Hz에서 속도 상수만 조절하는 방법은 6틱 예비 동작, 키를 놓은 뒤의 관성, 접촉 폭을 동시에 맞추기 어렵다.
- 같은 입력을 원본 JS와 Unity Play Mode에서 재생해 거리와 타이밍을 비교했다. 바닥·벽·장치와의 충돌은 기존 Rigidbody2D와 맵 레이어를 유지한다.
- SharedCamera는 useSlimeFraming이 켜지면 화면 높이 244px과 수평 여유 구간을 사용한다. 플레이어들이 흩어지면 공유 화면을 넓힌다. 이름표가 캐릭터를 가리는 거리에서는 가린다.
- 물리 주기를 변경하거나 실제 맵의 점프 거리를 조정할 때 동일 입력을 다시 비교한다. 원격 지연, 기존 스테이지 완주와 저사양 장치 부하는 별도 확인이 필요하다.

### D-020. 슬라임의 반복 계산과 렌더러 갱신 비용 (2026-12-23)
- 90Hz와 원본 픽셀 격자를 유지한다. SlimeShape는 높이와 순서가 같은 양자화된 접촉면을 키로 윤곽 512개를 저장한다. 두 윤곽의 고유 번호와 각도를 키로 접합 위치 1,024개를 저장한다. 두 저장소는 용량을 넘으면 오래된 항목부터 교체한다.
- 점프 중 여러 캐릭터가 같은 윤곽을 반복 계산할 때 처리 시간이 길어졌다. 새 윤곽은 각 행의 양 끝에서 첫 픽셀까지만 찾는다. 접합 위치 탐색 중에는 겹침만 검사하고, 최종 후보에서 접촉 변 개수를 센다.
- SlimeGroup은 연결 트리가 하나면 새 접합과 외부 자기장 검사를 건너뛴다. 자석 검사마다 위치를 한 번씩 읽으며 움직이는 발판 처리 후 갱신한다. 이동 속도는 그룹이 공유하므로 벽 검사도 공통 속도에 적용한다.
- SlimePixels와 SlimeDeformer는 접촉면이나 표시할 프레임이 달라진 경우만 렌더러를 갱신한다. 셰이더에서 그리기 영역을 줄이는 실험은 일부 경계 픽셀이 달라져 제외했다.
- 1명·2명·8명으로 동일한 입력을 재생하고, 임의 접촉면과 표시 프레임을 이전 코드와 대조했다. 접촉면 수, 격자 크기, 양자화 방식 또는 색상 팔레트가 바뀌면 캐시 키와 표시 결과를 다시 검증한다.

### D-021. HLSL 슬라임 애니메이션 (2026-12-23)

- [슬라임 궤도 웹 원본](https://mochi-orbit-pixel-room.tmdgu.chatgpt.site/)의 32도트 격자와 시간 단위를 따른다. `SlimeTracks.hlsl`은 보행 18프레임, 당김 40단계, 반동 36프레임의 윤곽과 분리 스프링의 폭을 저장한다. `SlimeFrames`에는 물리용 모서리와 팔레트가 남는다.
- `SlimePixels`는 90Hz 물리에서 이동 속도와 코어 관성을 읽고 속도가 달라진 시점을 기록한다. 호스트는 접합부의 하중을 읽는다. 참가자는 기존 `JointPose`로 하중과 방향을 추정한다. 추가 네트워크 필드는 없다.
- `SlimeMotion.hlsl`은 정점에서 시간에 맞춰 눈과 코어의 위치를 정한다. 픽셀 단계에서 윤곽·반사광·그림자를 그린다. 비스듬하거나 복잡한 접합부에서만 물리 마스크의 양 끝을 각 6비트로 묶어 전달한다. 마스크가 바뀌면 다시 전송한다.
- 캐릭터의 1유닛 스프라이트에서 0.9유닛이 몸 32도트에 해당한다. 격자나 동작을 변경하면 발바닥 위치를 맞추고 투명한 64×64 영역에서 웹의 `SlimeArt.compose`와 Unity의 RGBA 출력을 대조한다. 조작과 네트워크는 Play Mode에서 따로 검증한다.

### D-022. 탑승 지지점과 접합부의 정지 처리 (2026-12-23)

- 세로 위치는 바닥을 딛고 있는 몸을 기준으로 결정한다. 회전의 가로 기준은 기존 입력 규칙을 따른다. 상단 몸을 세로 기준으로 쓰면 하단키를 놓고 접합 간격이 줄어들 때 아래 몸이 들리며 낙하와 착지 변형이 반복됐다. 기울어진 연결, 3단 탑승과 순서 반전도 함께 점검한다.
- 중립 탑승은 발판과 겹치는 구간에서 남은 거리만큼 하강을 허용한다. 리스폰 시 이전 발판 참조를 비운다. 점프 상승 중에는 지면 탐색을 쉬고, 하강 중에는 발끝 표시를 위해 다음 틱의 지면을 예측한다. 실제 접지는 원래 탐색 깊이로 확정한다. 지형 착지의 이동 거리 보정은 D-023을 따른다.
- 점프와 당김 중에는 그룹 외곽 또는 당기는 두 몸의 중점을 웹의 정수 격자에 맞춘다. 부착 직후의 스프링과 분리 시 감속 순서를 웹에 맞춘다. 기존 렌더러의 한 틱 예측 보정은 제거했다.
- 모든 플레이어가 하나의 연결이면 플레이어끼리 독립된 접촉 검사를 생략한다. 호스트는 수평 접합이 안정되고 각 몸이 목표 위치에 있을 때만 재배치를 건너뛴다. 입력, 접지, 자력 및 관절 변화는 계속 검사한다. 움직임을 멈춘 뒤 코어가 안정되면 SlimePixels가 기존 표시 상태를 재사용한다.
- 그룹 전체의 물리 시뮬레이션을 중지하면 외부 힘과 이동 발판에 늦게 반응할 수 있다. 충돌 레이어나 접합 규칙이 바뀌면 중립 탑승, 극 전환, 8명 정지 후 재입력 검사를 다시 실행한다.

### D-023. 개별 이동의 접촉 검사와 도트 좌표 (2026-12-23)

- PlayerController가 물리 틱마다 ContactBounds를 무효화한다. 이동 계산이 끝나면 SlimeDeformer가 최초 접근 때 얻은 범위를 같은 틱의 다른 캐릭터와 공유한다. 후보가 가까울 때만 Physics2D.Distance로 실제 접촉을 판정한다. 단독 캐릭터는 자기 윤곽만으로 발 높이를 계산한다. 호스트는 연결이 없을 때 표시용 링크 순회를 건너뛴다.
- 8명이 흩어져 있으면 서로의 범위를 최대 56번 중복 조회했다. 매번 OverlapBox로 후보를 찾는 방법도 시험했지만 2명씩 서로 미는 상황에서 쿼리 비용이 늘었다. 틱 안에서만 범위를 공유하는 방법은 두 경우 모두 처리 시간을 줄였다. 실행 순서나 콜라이더가 바뀌면 스폰, 분리 후 재접촉, 중립 탑승을 재검증한다.
- 같은 극의 가로 간격은 다음 틱 양쪽 중심을 각각 반올림한 뒤 계산한다. 분리 시 양쪽 접합부의 반동을 실제 윤곽에 반영하고 HLSL에서 단독 분리 프레임을 유지한다.
- 웹은 접지 중에도 중심의 소수 부분을 유지한다. 지면에서 몸을 매번 옮기면 떨리므로 JumpPhase에 잔여값을 누적해 이륙 한 틱에 반영한다. 지형에 착지할 때는 이륙 시의 발밑 여유를 고려해 마지막 이동 거리를 정한다. 실제 접지는 다음 지면 검사에서 확인하고 다른 플레이어나 상자 위의 탑승 규칙은 유지한다.
- 90 Hz, 중력, 콜라이더 크기나 접촉 여유가 바뀌면 연속 점프, 빠른 낙하, 낮은 천장과 같은 극의 밀기를 비교한다. 웹은 시작점과 현재 중심을 각각 반올림한다. Unity는 같은 시작 도트에 대한 상대 변위와 FootShift를 사용한다. 이 검사는 카메라 보간과 화면 전체의 픽셀 비교를 포함하지 않는다.

### D-024. 지형 접촉과 중립 탑승, 웹 원본 검증 (2026-12-23)

- 키 배치는 기존 Unity 설정을 유지한다. 1P는 WASD, Space, Q/E와 F/G를 사용한다. 첫 테스트 플레이어의 방향키, 오른쪽 Ctrl과 마우스 조작도 유지한다. 웹의 로컬 8인 키와 숫자 전환은 사용하지 않는다. 맵과의 호환을 위해 기존 0.9유닛을 몸 32도트로 환산한다.
- 큰 무리에서 입력을 놓은 뒤 얕은 기울기가 남았다. SlimeGroup은 직접 바닥을 딛는 몸을 찾고 같은 높이의 지면에 있는 몸들의 높이 차이가 8도트 이내일 때만 관절을 푼다. 중력 보정은 112도트/s², 최대 속도는 22도트/s다. 다른 높이의 발판, 큰 회전과 두 명의 수동 회전은 보존한다.
- PlayerMotor는 단독으로 정적 경사면을 걸을 때 지면 접선을 따른다. SlimeGroundSolver는 바닥 18열의 높이와 벽에 눌린 폭을 전달한다. 지지대 밖에서는 최대 3도트까지 처진다. 평지의 상자 내부와 MapRenderer의 사각형 타일 안에서는 높이 검사를 재사용한다. 수평 접합이 정지한 상태에서 외부 수평 힘이 없고 속도가 0.001도트/s 미만이면 속도는 보존하고 벽 검사만 건너뛴다. 타일 모양이 바뀌면 셀 경계와 경사 판정을 다시 검증한다.
- D-023의 충돌 범위는 이동 후 상자, 위험물과 몸의 접촉 검사에서 함께 사용한다. 슬라임 사이의 중립 탑승은 받치는 수에 따라 눌림을 배분한다. 관절로 붙은 수직 접촉은 물리 마스크를 유지한다. 중립으로 올라탄 몸은 발을 고정하고 30~28도트로 움직인다. 기본 구도는 정수 배율을 우선하며 멀리 흩어지면 부드럽게 줌을 조절한다.
- SharedCamera가 서버와 로컬의 시간 차이를 셰이더에 전달한다. 50Hz 공통 주기와 원본의 0.05초 진입 완화를 적용한다. PlayerAvatar는 로비 선택색과 가까운 미사용 팔레트를 동기화한다. 72틱 당기기로 분리될 때 서버가 양쪽 화면에 소리를 한 번 요청한다. 같은 극 또는 중립으로 바꾼 경우에는 재생하지 않는다.
- 웹 대조는 같은 입력을 재생한 상대 위치와 표시 보정을 사용한다. 캐릭터 색과 윤곽은 D3D11에서 투명 배경에 그린 몸의 범위를 기준으로 SlimeArt.compose와 비교한다. 화면 전체와 인터넷 지연은 별도 검증 대상이다.

### D-025. 개별 이동의 반복 검사와 캐릭터 표시 시점 (2026-12-23)
- 같은 평지를 나란히 지나면 발바닥 재검사가 같은 틱에 몰렸다. SlimeGroundSolver는 1칸짜리 사각 타일이 연속되는 경우에만 왼쪽과 오른쪽을 최대 세 칸씩 더 확인한다. 구멍과 단차 앞에서 범위를 끝내고 주기적인 재검사를 네트워크 오브젝트 ID로 분산한다. 실제 발밑 충돌은 매 틱 검사한다.
- PlayerMotor는 같은 정적 지면 위에서만 Transform 참조를 재사용한다. SlimeGroup은 이전 틱의 자력, 65도트 이내의 후보, 발판에 의한 이동이 모두 없을 때 두 번째 쌍 검사를 생략한다. 상자 밀기와 위험물은 후보가 있으면 기존 영역과 레이어로 각각 판정한다.
- 호스트는 Rigidbody2D의 이전 위치 보간을 끄고 마지막 물리 틱의 위치와 윤곽을 함께 그린다. 참가자의 네트워크 보간은 유지한다. PlayerController가 공통 시각을 _SlimeTick으로 전달한다. SlimePixels는 착지와 분리의 물리 시각, 접합면 안착률과 코어에 작용하는 힘을 반영한다. 표시용 힘은 물리 속도 계산에 더하지 않는다.
- SlimeBond는 웹과 같이 배정밀도로 당긴 시간을 누적한다. 분리 기준은 72틱이며 기존 PullFrame 패킷으로 40단계 윤곽을 전달한다. 기존 Unity 조작과 팔레트를 유지한다.
- 발밑 판정 자체를 생략하는 방식은 사라지는 발판을 놓칠 수 있어 제외했다. 타일 규격이 바뀌면 평지 범위를 다시 검증한다. 호스트에서 보간을 유지했을 때 윤곽과 위치가 한 틱씩 어긋나서 위치와 애니메이션 시각을 함께 맞췄다. 네트워크 권한이나 물리 주기가 바뀌면 여러 화면 주사율에서 다시 비교한다.
- 비교 시 동일한 입력과 시뮬레이션 시각을 사용한다. 8인 CPU는 연결 정지, 연결 이동, 개별 동시 전환과 개별 분산 전환을 구분한다. 전체 표본의 P95와 여러 회차 P95의 중앙값도 구분한다.

### D-026. 벽에 닿은 채 서로 당기는 접합부 (2026-12-28)
- 두 몸의 중점을 고정하면 벽 쪽 이동이 막혔을 때 양쪽 이동이 함께 취소되지만 접합면은 계속 늘어났다. SlimeGroup은 원래 배치를 우선하고, 실패하면 막힌 몸의 가로 위치를 유지한 채 전체 이동 경로를 다시 검사한다. 두 방향 모두 막히면 SlimeBond가 마지막으로 배치한 접촉면을 복원한다. 외곽선을 단순히 가리는 방식은 잘린 눈과 물리 위치 차이를 남겨 제외했다.
- SlimeGroundSolver는 두 입력의 합이 0이어도 벽 쪽 면을 확인한다. SlimePixels는 분리 반동 동안 두 몸 사이의 공간을 계산하고 SlimeMotion.hlsl은 그 안에서 목과 반동 폭을 제한한다. _Bond.w는 방향 부호와 접촉 경계까지 남은 거리를 함께 보관한다.
- 참가자 화면에서는 접합 정보와 보간된 위치의 표시 시점이 다를 수 있다. 수평 접합면과 렌더링 중심이 같은 월드 도트 기준을 사용한다. 호스트 물리, 참가자 위치 보간과 네트워크 전송 형식은 분리해 유지한다.
- 타일이나 콜라이더 폭, 위치 보간과 화면 배율을 바꾸면 좌우 벽과 좁은 틈에서 두 몸을 따로 그려 같은 위치에 불투명 픽셀이 있는지 확인한다. 당기기 취소와 72틱 분리 뒤 반동도 확인한다.

### D-027. 벽 앞 회전과 여러 명의 접촉면 유지 (2026-12-28)
- 벽에서 W/S로 돌 때 높이 차이가 2도트를 넘으면 기존 재배치가 생략됐다. SlimeGroup은 벽과 천장에 막힌 축마다 한 번씩 위치를 고정하고 전체 이동 경로를 다시 검사한다. 상승 속도는 가장 먼저 천장에 닿는 멤버에 맞춘다. 배치가 불가능하면 직전의 접촉면과 높이를 유지한다.
- 세 명 이상일 때는 직접 연결되지 않은 가지도 후보 위치에서 픽셀 마스크가 겹치는지 확인한다. 같은 무리의 물리 충돌을 다시 켜면 안정된 접합면까지 밀려나므로 배치 전에 검사한다.
- SlimePixels는 기울어진 접합면에 물리 마스크를 쓴다. 호스트의 관절별 소수점 오차는 무리 기준으로 보정한다. 참가자는 한 프레임의 마스크를 먼저 만들고 보간 중 접촉을 잃은 관절의 표시 위치만 다시 계산한다. SlimeDeform.shader의 _SlimeGrid는 호스트 월드 보정량 또는 참가자 도트 보정량을 담는다. 접착 중에는 셰이더에서 외부 접촉 변형을 중복 적용하지 않는다.
- 물리 틱, 카메라 배율이나 보간 방식을 변경하면 MapEditor의 좌우 벽에서 W/S, 직후 당기기와 점프, 낮은 천장, 8인 중앙 회전 및 참가자 화면에서 두 몸을 따로 렌더링해 검증한다.

### D-028: 인원별 배치를 모든 맵 오브젝트의 공통 기능으로 (2026-12-28)
- 결정: 인원(1~8)마다 위치·크기·등장 여부, 문·발판 이동량, 압력판 필요 수를 다르게 할 수 있다. 제작용 컴포넌트 `PlayerCountLayout` 을 필요한 오브젝트에만 붙인다. 값이 없는 인원은 바로 아래 인원 → 기본 배치. 단단한 블록 `SolidBlock`(11)을 추가.
- 이유: 사용자 요청 (2인은 1명, 8인은 7명을 밟을 수 있으므로 턱 높이가 달라야 함). 턱 위의 문·열쇠도 함께 움직여야 하고, 문은 크기만 키우면 이동량이 모자라 덜 열린다. 지형 타일은 크기를 바꿀 수 없어 블록이 필요.
- 검토한 대안: 새 블록에만 적용 (턱 위 오브젝트가 따라가지 못함), 모든 인스펙터 값 (편집 화면이 복잡), 모든 프리팹에 컴포넌트 포함 (인원별 오브젝트를 구분하기 어렵고 기존 10종 수정 필요).
- 결정 과정: Q2, Q5, Q7, Q8, Q14, Q16 권장안 승인.
- 다시 검토할 조건: 자석 세기 등 다른 값도 인원별로 필요해지면.

### D-029: 호스트가 인원에 맞는 맵으로 확정한 뒤 전송 (2026-12-28)
- 결정: 스테이지를 불러올 때 호스트가 `PlayerCountResolver.Resolve` 를 한 번 실행한다. 첫 시작은 로비 인원, 이후는 실제 접속 인원 기준이고 도중에는 바꾸지 않는다.
- 이유: 참가자 코드·전송 형식을 바꾸지 않아도 되고 PC 마다 배치가 달라질 수 없다. 첫 스테이지는 참가자 접속 전에 만들어질 수 있어 접속자 수로는 셀 수 없다. 도중에 바꾸면 밟고 있던 블록이 움직인다.
- 검토한 대안: 인원수를 보내 각 PC 가 계산 (메시지 형식 변경), 인원 변화에 즉시 반응 (끼임·낙하).
- 결정 과정: Q4, Q11, Q12 권장안 승인.
- 다시 검토할 조건: 도중 퇴장으로 깰 수 없는 상황이 잦으면 (지금은 호스트가 ESC 메뉴로 재시작).

### D-030: 인원별 값을 기존 속성 키로 저장 (2026-12-28)
- 결정: `.map` 버전 3을 유지하고 `count.<인원>.<이름>` 키를 추가.
- 이유: 속성이 이미 키 기반이라 형식을 바꾸지 않고, 기존 맵도 그대로 열린다.
- 검토한 대안: 버전 4 전용 영역 (직렬화 코드와 버전 분기 증가).
- 결정 과정: Q13 권장안 승인.
- 다시 검토할 조건: 오브젝트가 많아 파일 크기가 문제가 되면.

### D-031: MapEditor 에서 인원을 골라 편집·시험 (2026-12-28)
- 결정: `MapAuthoring` 에서 기본 또는 1~8인을 골라 그 배치를 보고 편집하며, 변경은 고른 인원의 값으로 자동 저장한다. 나오지 않는 오브젝트는 반투명 표시, 공식 자동 채우기(처음 값: 2인 기준, 1명당 높이 +0.9, 바닥 고정), Play 는 고른 인원으로 시작, 내보내기는 모든 인원을 저장하고 목표 문이 없는 인원이 있으면 경고.
- 이유: 숫자만으로는 높이를 가늠하기 어렵고, 혼자서 여러 인원 배치를 확인할 수 있어야 한다. 0.9 는 플레이어 키 (이론상 도달 높이 약 0.9 × (인원 - 1) + 2.9, 자력 제외).
- 검토한 대안: 인원마다 직접 입력만 (느림), 공식만 (개별 조정 불가), 저장 버튼 (편집 내용을 잃기 쉬움).
- 결정 과정: Q3, Q6, Q9, Q10, Q17~Q20 권장안 승인.
- 다시 검토할 조건: 실제 플레이에서 자동 채우기 값이 맞지 않으면.

### D-032: 씬 편집을 Undo 콜백으로 자동 저장 (2026-12-28)
- 결정: `PlayerCountLayoutEditor` 가 `Undo.postprocessModifications` 에서 바뀐 Transform·속성을 감지해, 보고 있는 인원의 값으로 같은 Undo 단계에 기록한다. 나오지 않는 오브젝트는 `Renderer.forceRenderingOff`(저장되지 않음) + 기즈모로 반투명 표시.
- 이유: 되돌리기 한 번에 씬과 인원별 값이 함께 돌아가고, 표시용 변경이 씬에 저장되지 않는다.
- 검토한 대안: 주기적으로 비교해 저장 (되돌리기가 어긋남), 스프라이트 색 투명도 변경 (씬에 저장됨).
- 결정 과정: Q17, Q18 구현 중 결정.
- 다시 검토할 조건: Undo 를 거치지 않는 편집 도구를 추가하면 (인원 전환·내보내기 때만 기록됨).

### 미결 사항 (provisional)
- 인원별 배치: 1명당 높이 증가량 0.9 는 플레이 후 조정. 도달 높이 안내선은 제외 (필요하면 추가). `SolidBlock` 그림은 단색 사각형.
- 인원별 배치 검증: 자동 테스트 없이 Unity 컴파일 + MapEditor 1·2·8인 Play (Q15). 게임 코드 asmdef 를 나누면 `PlayerCountResolver` 테스트 추가 검토.
- 인원별 배치의 실제 Steam 다인 세션(첫 시작 명단, 재시작 때 접속 인원) 확인 필요. MapEditor Play 는 1·2·8인 확인함 (단독 점프 2.77 측정).
- `Data/`, `UI/DefaultFontApplier.cs`, `Prefabs/UI/SoldierListItem.prefab`, `Scenes/SampleScene.unity`, `Settings/InputSystem_Actions.inputactions`: 이전 기획 잔여물. 기본안 = 삭제 (사용자 확인 필요).
- `코드 구조.md`: 패키지 분리 전 내용. 기본안 = 이 문서로 대체하고 삭제 또는 보관 표시.
- 루트 `MagneticMultiGame.Steam.csproj`: 잔여 파일. 기본안 = 삭제.
- 게임 코드 asmdef 미사용: 기본안 = 현재 유지 (규모가 커지면 `MagneticMultiGame.Game` asmdef 분리 검토).
- Stage01~03의 발판과 가시 간격을 원본의 점프 궤적으로 완주할 수 있는지 검증 필요.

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
- 2026-12-23: 슬라임 궤도의 부착, 회전, 동시 점프, 당겨 분리, 도트 외형과 코어 적용. 호스트 물리와 W/S·F/G 키 배치 반영 (D-017, D-018).
- 2026-12-23: 웹과 조작감 대조 후 90Hz 이동, 점프, 접촉 윤곽, 기동 중 카메라, 첫 테스트 플레이어의 보조 조작을 반영했다 (D-019).
- 2026-12-23: 슬라임 윤곽·접합 위치 재사용, 그룹별 자력·벽 검사 및 렌더러 갱신 최적화 (D-020).
- 2026-12-23: HLSL 애니메이션, 하단키 탑승·중립 지지, 웹 좌표 보정과 정지 그룹의 CPU 최적화를 반영했다 (D-021, D-022).
- 2026-12-23: 개별 이동 시 접촉 범위를 공유하고 같은 극의 밀기, 분리 반동, 이륙과 지형 착지를 웹의 도트 좌표에 맞췄다 (D-023).
- 2026-12-23 지형과 벽 접촉, 중립 탑승, 공통 아이들 시계, 분리음과 접촉 검사 최적화를 반영했다 (D-024).
- 2026-12-23 개별 이동에서 평지와 자력의 반복 검사를 줄이고, 위치와 HLSL 애니메이션을 물리 틱에 맞췄다 (D-025).
- 2026-12-28 벽 앞에서 서로 당길 때의 배치와 분리 반동, 원격 접촉면의 도트 정렬을 수정했다 (D-026).
- 2026-12-28 벽과 천장 근처의 회전, 연결된 무리의 접힘, 참가자 화면의 접촉면 겹침을 수정했다 (D-027).
- 2026-12-28: 인원별 배치 설계와 뼈대(PlayerCountLayout, PlayerCountResolver), SolidBlock 프리팹 추가 (D-028~D-031)
- 2026-12-28: 인원별 배치 구현 (맵 확정, MapEditor 인원 선택·자동 저장·자동 채우기, 내보내기 경고, InGame·Play 적용), Stage04 "함께 오르기" 추가 (D-032)

## 11. UI 스타일
(planned)
