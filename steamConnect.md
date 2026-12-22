# Steam 로비 연결 (steamConnect)

Lobby 씬을 Steam Matchmaking 로비로 사용하기 위한 기반 구조와 디버깅 가이드.
향후 리슨 서버 멀티플레이(planning.md)로 확장하는 것을 전제로 설계했다.

---

## 1. 구성 요약

| 항목 | 내용 |
|---|---|
| SDK | **Steamworks.NET 2024.8.0** (`com.rlabrecque.steamworks.net`, Packages/manifest.json 에 git URL로 추가) |
| AppID | 개발용 **480 (Spacewar)**. `steam_appid.txt` (프로젝트 루트) + `SteamManager.appId` |
| 빌드 타겟 | Windows / Mac / Linux Standalone 만 지원 (그 외 플랫폼은 자동으로 오프라인 모드) |
| 입력 | 프로젝트가 New Input System 전용이므로 디버그 키 입력은 `Keyboard.current` 사용 |

### 추가/변경된 파일

| 파일 | 역할 |
|---|---|
| `Assets/Scripts/Steam/MagneticMultiGame.Steam.asmdef` | Steam 전용 어셈블리. 패키지가 있으면 `STEAMWORKS_NET` 심볼 자동 정의 (versionDefines) |
| `Assets/Scripts/Steam/SteamManager.cs` | Steam API 초기화 / `RunCallbacks()` 펌프 / 종료. DontDestroyOnLoad 싱글톤 |
| `Assets/Scripts/Steam/SteamLobbyService.cs` | 로비 생성·검색·참가·퇴장, 멤버/준비 상태, 채팅, 초대, 게임 시작 신호 |
| `Assets/Scripts/Steam/SteamLobbyTypes.cs` | `LobbySummary`, `LobbyMember`, `LobbyVisibility`, `LobbyKeys`, `SteamLog` (Steamworks 타입 비의존) |
| `Assets/Scripts/Steam/SteamDebugOverlay.cs` | F1 IMGUI 디버그 패널 (UI 없이 로비 전 기능 테스트 가능) |
| `Assets/Scripts/UI/LobbyController.cs` | Lobby 씬 uGUI 컨트롤러. 로비 목록·생성·ID 참가·멤버 슬롯·준비·채팅·시작 표시 (참조 null 허용) |
| `Assets/Scripts/Editor/LobbyUIBuilder.cs` | 메뉴 **Tools > Magnetic > Build Lobby UI**: Lobby UI 전체 생성 + 참조 자동 연결 + 씬 저장 |
| `Assets/Prefabs/UI/LobbyListItem.prefab`, `LobbyMemberItem.prefab` | 빌더가 생성하는 로비 목록 항목 / 멤버 슬롯 프리팹 |
| `Assets/Scenes/Lobby.unity` | `SteamServices`(Manager+LobbyService+Overlay), `LobbyController` 오브젝트 추가 |
| `ProjectSettings/EditorBuildSettings.asset` | Lobby 씬을 빌드 목록에 추가 (`SceneManager.LoadScene("Lobby")` 가능) |
| `steam_appid.txt` | `480`. 에디터/개발 빌드에서 Steam이 AppID를 인식하는 데 필요 |

### 의존 방향

```
LobbyController (Assembly-CSharp, UI)
        │  ulong / LobbySummary / LobbyMember 만 사용 (Steamworks 타입 X)
        ▼
SteamLobbyService ──► SteamManager ──► Steamworks.NET ──► steam_api64.dll ──► Steam 클라이언트
        (MagneticMultiGame.Steam.asmdef)
```

- Steamworks.NET 패키지가 없어도 전체 프로젝트는 컴파일된다(`#if STEAM_ENABLED` 가드). 이때 `SteamManager.LastInitError` 에 사유가 기록되고 로비 기능만 비활성화된다.

---

## 2. 동작 흐름

### 2.1 초기화
1. `SteamManager.Awake` (ExecutionOrder -1000) → `Packsize.Test` → `DllCheck.Test` → (옵션) `RestartAppIfNecessary` → `SteamAPI.InitEx`
2. 성공 시 `SteamClient.SetWarningMessageHook` 등록, 로컬 SteamID/닉네임 캐시
3. 매 프레임 `SteamAPI.RunCallbacks()` — **이게 안 돌면 모든 콜백/CallResult 가 영원히 오지 않는다**
4. `SteamLobbyService.Start` → 콜백 등록 → 명령줄 `+connect_lobby <id>` 확인

### 2.2 로비 생성 (호스트)
```
CreateLobby() ─► SteamMatchmaking.CreateLobby
              ─► LobbyEnter_t        : CurrentLobbyId 설정, ready=0, RichPresence "connect"
              ─► LobbyCreated_t (CR) : 로비 데이터(mmg_game/name/version/host/state=waiting) 기록
```

### 2.3 로비 검색 / 참가 (클라이언트)
```
RequestLobbyList() ─► 필터: mmg_game=MagneticMultiGame, version=<gameVersion>, state=waiting, Worldwide
                   ─► LobbyMatchList_t (CR) ─► OnLobbyListUpdated
JoinLobby(id)      ─► LobbyEnter_t ─► 버전 확인(불일치 시 자동 퇴장) ─► OnLobbyEntered
```

### 2.4 초대
- 로비 안에서 `OpenInviteDialog()` → Steam 오버레이 초대창
- 게임 실행 중 수락: `GameLobbyJoinRequested_t` (또는 RichPresence 경유 시 `GameRichPresenceJoinRequested_t`) → 자동 `JoinLobby`
- 게임 미실행 중 수락: Steam이 `+connect_lobby <lobbyId>` 인자로 게임 실행 → `HandleCommandLineJoin`

### 2.5 게임 시작 (리슨 서버 준비 단계)
```
호스트 StartGame() ─► lobby data: game_server=<호스트 SteamID>, state=starting, joinable=false
모든 멤버         ─► LobbyDataUpdate_t ─► CheckGameStart ─► OnGameStartRequested(hostSteamId)
```
- 현재는 신호까지만 구현. `LobbyController.HandleGameStart` 의 TODO 위치에서 네트워크 트랜스포트를 시작해야 한다 (§8 참고).

### 2.6 로비 데이터 키 (`LobbyKeys`)

| 키 | 대상 | 값 | 용도 |
|---|---|---|---|
| `mmg_game` | lobby | `MagneticMultiGame` | **480은 전 세계 공용 AppID** → 우리 로비만 거르는 필터 |
| `name` | lobby | 로비 이름 | 표시용 |
| `version` | lobby | `SteamLobbyService.gameVersion` | 버전 불일치 매칭 방지 |
| `host` / `host_name` | lobby | 생성자 SteamID / 닉네임 | 표시·디버그 |
| `state` | lobby | `waiting` / `starting` | 검색 필터, 게임 시작 신호 |
| `game_server` | lobby | 호스트 SteamID | 리슨 서버 접속 대상 |
| `ready` | member | `0` / `1` | 준비 상태 |

---

## 3. Steam 계정 연결 방식과 AppID

### 3.1 계정 연결 원리 — ID/비밀번호를 받지 않는 이유

게임은 Steam 서버에 직접 로그인하지 않는다. **같은 PC 에서 실행 중인 Steam 클라이언트를 거쳐서** 동작한다.

```
게임 (Unity) ──► steam_api64.dll ──► Steam 클라이언트 (이미 로그인됨) ──► Steam 서버
                 (같은 PC 안에서 프로세스 간 통신)
```

1. `SteamAPI.InitEx()` 를 호출하면 `steam_api64.dll` 이 같은 PC 의 Steam 클라이언트를 찾아 연결한다.
2. 그 클라이언트에 로그인된 계정이 그대로 게임의 계정이 된다.
3. 그래서 `SteamUser.GetSteamID()` / `SteamFriends.GetPersonaName()` 이 별도 입력 없이 현재 계정의 SteamID·닉네임을 돌려준다.

- 게임 코드는 **비밀번호나 로그인 토큰을 전혀 다루지 않는다.**
- Steam 을 끄거나 로그아웃하면 초기화가 실패한다 (로그: `k_ESteamAPIInitResult_NoSteamClient`).
- 다른 사람 PC 에서 실행하면 **그 PC 에 로그인된 계정**으로 자동 연결된다.
- 에디터와 빌드 모두 같은 방식이다.

### 3.2 AppID 란

- Steam 에 등록된 게임마다 붙는 고유 번호. 게임이 "어떤 게임으로" Steam 에 접속하는지 알려준다.
- **로비는 AppID 별로 분리된다.** 같은 AppID 로 실행한 사람끼리만 서로의 로비를 검색·참가할 수 있다.
- 게임이 AppID 를 알리는 방법:
  - Steam 에서 직접 실행: Steam 이 자동으로 전달
  - 에디터 / exe 직접 실행: **`steam_appid.txt`** 파일 (에디터는 프로젝트 루트, 빌드는 exe 옆)
- 이 프로젝트의 설정 위치: `steam_appid.txt`, `SteamManager.appId` (Inspector). **두 값이 같아야 한다.**

### 3.3 현재 사용 중인 AppID 480 (Spacewar)

Valve 가 개발·테스트용으로 공개해 둔 AppID. 따로 발급받지 않아도 **Steam 계정만 있으면 누구나 사용 가능**하다.

- 다른 테스터도 **같은 480** 으로 실행하면 된다. 테스터가 따로 AppID 를 받을 필요는 없다.

| 한계 | 내용 / 대응 |
|---|---|
| 전 세계 개발자가 공유 | 다른 개발자의 로비가 섞인다 → 로비 데이터 `mmg_game=MagneticMultiGame` 로 검색 필터링 중 |
| Steam 표시 | 친구 목록·프로필에 "Spacewar 플레이 중" 으로 표시 |
| 사용 불가 기능 | 업적, Steam 클라우드, 스토어 페이지, Rich Presence 현지화 등 앱 전용 설정 |
| 출시 | 출시용으로는 **사용 불가**. 자기 AppID 필수 |

### 3.4 다른 Steam 유저와 테스트하는 방법 (AppID 480)

1. **Development Build** 생성 (File > Build Profiles > Development Build 체크). 디버그 패널은 Development Build 에서만 보인다.
2. 빌드 폴더의 **`.exe` 옆에 `steam_appid.txt`** (내용 `480`) 를 넣는다. 없으면 초기화 실패 (`FailedGeneric`).
3. 빌드 폴더를 통째로 압축해서 테스터에게 전달.
4. 테스터는 **Steam 실행·로그인 상태**에서 `.exe` 실행 → 디버그 패널에 본인 닉네임과 `Initialized` 표시 확인.
5. 한쪽이 *Create Public*, 다른 쪽이 *Refresh Lobby List* → *Join*.
   - 목록에 안 보이면 호스트의 Lobby ID 를 *Copy* 해서 전달 → *Join ID* 로 직접 참가.
6. 양쪽 빌드의 `gameVersion` 이 같아야 한다 (다르면 검색 안 되고, ID 로 참가해도 자동 퇴장).

### 3.5 자기 AppID 로 전환할 때

1. Steamworks 파트너 가입 → Steam Direct 등록비(앱당 $100) 지불 → AppID 발급.
2. `steam_appid.txt`, `SteamManager.appId` 를 새 번호로 교체. **코드 변경은 필요 없다.**
3. 이때부터 테스터는 **해당 앱을 Steam 라이브러리에 보유**해야 실행할 수 있다.
   - Steamworks 에서 테스트용 Steam 키 발급, 또는 개발자 그룹/플레이테스트에 계정 등록
   - 보유하지 않은 계정은 `SteamAPI.InitEx` 가 실패한다.
4. 릴리즈 빌드에서는 `restartIfNotLaunchedBySteam = true`, 빌드 폴더의 `steam_appid.txt` 는 제거 (§8 참고).

---

## 4. 최초 세팅 체크리스트

1. Unity 에디터로 포커스를 돌려 패키지 임포트 완료 대기 (Package Manager 에 *Steamworks.NET* 표시 확인)
   - git 이 PATH 에 있어야 git URL 패키지가 설치된다. 실패 시 Console 의 `Cannot perform upm operation` 확인
2. Console 에 컴파일 에러가 없는지 확인
3. **Steam 클라이언트 실행 + 로그인** (오프라인 모드 X)
4. 프로젝트 루트에 `steam_appid.txt` (내용 `480`) 존재 확인
5. File > Build Profiles 에서 플랫폼이 **Windows/Mac/Linux** 인지 확인
6. Lobby 씬 Play → Console 에 `[Steam] Steam initialized. user=...` 출력, 좌상단 디버그 패널 `Initialized` 확인

---

## 5. 테스트 방법

### 5.1 혼자 확인 가능한 항목
- 초기화, 로비 생성, 로비 데이터 기록(디버그 패널 *Lobby Data*), 준비 토글, Force Start 신호, 로비 목록 검색(내 로비 포함 여부)

### 5.2 2인 이상 테스트 (필수 조건)
- **Steam 계정 2개 + Steam 클라이언트 2개**가 필요하다. 한 PC 에서 Steam 클라이언트는 하나의 계정만 로그인 가능
  - 방법 A: PC 2대 (가장 확실)
  - 방법 B: PC 1대 + 가상머신/샌드박스(별도 Steam 설치)
  - 같은 계정으로 두 개를 띄우면 같은 SteamID 라서 로비 테스트가 성립하지 않는다
- 한쪽은 에디터, 다른 쪽은 **Development Build** 권장 (디버그 패널은 Development Build 에서만 표시)
- 빌드 실행 시 `steam_appid.txt` 를 **실행 파일(.exe) 옆에 복사**해야 한다 (Steam 을 통하지 않고 실행하는 경우)
- 빌드 배포·테스터 실행 절차는 §3.4 참고
- 테스트 계정이 **제한된 계정(Limited user, Steam 에 $5 미만 결제)** 이면 친구 추가·초대·일부 매치메이킹이 제한될 수 있다

### 5.3 시나리오
| # | 절차 | 기대 결과 |
|---|---|---|
| 1 | A: Create Public | A 패널에 Lobby ID / `[H] (me)` 표시, Lobby Data 6개 키 |
| 2 | B: Refresh Lobby List | A 의 로비가 목록에 표시 |
| 3 | B: Join | 양쪽 Members 에 2명, A 로그에 `LobbyChatUpdate ... Entered` |
| 4 | 양쪽 Ready | 양쪽 READY 표시 |
| 5 | Chat 송신 | 상대 패널에 메시지 표시 |
| 6 | A: Start | 양쪽 로그 `Game start requested. listen server host=<A SteamID>` |
| 7 | A: Leave | B 로그에 `로비 소유자 변경` (Steam 이 자동으로 B 에게 소유권 이전) |
| 8 | Lobby ID 직접 입력 Join | ID 로 참가 (목록 필터 우회 테스트) |
| 9 | (빌드) Invite → 친구 수락 | 상대가 자동 참가 |

---

## 6. 디버깅 정보

### 6.1 로그 위치

| 로그 | 위치 | 비고 |
|---|---|---|
| Unity Console | 에디터 | 검색창에 **`[Steam]`** 입력 시 Steam 로그만 필터 |
| 디버그 패널 Log | 게임 화면 F1 | 최근 64줄, 최신이 위 |
| Editor.log | `%LOCALAPPDATA%\Unity\Editor\Editor.log` | 에디터 크래시/네이티브 DLL 로드 실패 확인 |
| Player.log | `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Magnetic Multi-Game\Player.log` | 빌드 실행 로그 (companyName 이 DefaultCompany 인 상태 기준) |
| Steam 클라이언트 로그 | `C:\Program Files (x86)\Steam\logs\` | `connection_log.txt`(로그인/연결), `stderr.txt` |
| Steam 콘솔 | 브라우저/실행창에 `steam://open/console` | 클라이언트 내부 로그 확인 |

### 6.2 정상 실행 로그 (에디터, 2026-11-11 확인)
```
Entering Playmode with Reload Domain disabled.          ← Enter Play Mode Options 사용 중 (static 초기화 처리됨)
[Steam] Initializing Steam API. appId=480, platform=WindowsEditor, editor=True
Setting breakpad minidump AppID = 480                   ← Steam 내부 메시지, 정상
SteamInternal_SetMinidumpSteamID: ... [API loaded no]   ← Steam 내부 메시지, 정상
[Steam] Steam initialized. user=..., runningAppId=480, loggedOn=True, country=KR, overlay=False
[Steam] SteamLobbyService: callbacks registered.
[Steam] RequestLobbyList (game=MagneticMultiGame, version=0.1.0)
[Steam] Lobby list received: 0                          ← 아무도 로비를 만들지 않았으면 0 이 정상
[Steam] SteamAPI.Shutdown()                             ← Play 종료
```
- `overlay=False` 는 에디터에서 항상 정상 (오버레이는 빌드에서만 동작)
- 디버그 패널 크기: 해상도에 비례해 자동 확대(1080p = 2배). 실행 중 **F2 축소 / F3 확대**, Inspector `SteamDebugOverlay.uiScale` 로 기본값 조정

### 6.3 로그 메시지 → 의미

| 로그 | 의미 |
|---|---|
| `Initializing Steam API. appId=480 ...` | 초기화 시작 |
| `Steam initialized. user=... runningAppId=...` | 성공. `runningAppId` 가 480 인지 확인 |
| `설정된 appId(...)와 실제 실행 AppID(...)가 다릅니다` | steam_appid.txt 와 Inspector 값 불일치 |
| `SteamLobbyService: callbacks registered.` | 로비 콜백 준비 완료 |
| `Lobby created: <id>` / `Entered lobby <id> ...` | 생성/입장 성공 |
| `Lobby list received: N` | 검색 결과 수 |
| `LobbyChatUpdate: user=... change=k_EChatMemberStateChange...` | 멤버 입장/퇴장/연결 끊김 |
| `로비 소유자 변경` | 호스트 이탈 → 소유권 이전 (리슨 서버라면 게임 중 호스트 이탈 처리 필요) |
| `SteamAPI hook (severity N): ...` | Steamworks 내부 경고 (`-debug_steamapi` 실행 인자 시 더 많이 출력) |

### 6.4 증상별 원인 / 해결

#### 초기화
| 증상 | 원인 | 해결 |
|---|---|---|
| `Steamworks.NET 패키지가 설치되지 않았습니다` | 패키지 미설치 / 임포트 실패 | Package Manager 확인, git 설치 여부, manifest.json 의 URL 확인 |
| `현재 플랫폼(...)은 Steamworks를 지원하지 않습니다` | 빌드 타겟이 Android/WebGL 등 | Standalone 으로 전환 |
| `InitEx 실패: k_ESteamAPIInitResult_NoSteamClient` | Steam 미실행 / 미로그인 / 권한 차이 | Steam 실행·로그인. Unity 와 Steam 을 **같은 권한**(둘 다 일반 or 둘 다 관리자)으로 실행 |
| `InitEx 실패: k_ESteamAPIInitResult_VersionMismatch` | Steam 클라이언트가 SDK 보다 구버전 | Steam 클라이언트 업데이트 후 재시작 |
| `InitEx 실패: k_ESteamAPIInitResult_FailedGeneric` | steam_appid.txt 없음/잘못됨, 계정이 해당 AppID 미보유 | 루트(에디터) 또는 exe 옆(빌드)에 `480` 파일 확인. 실제 AppID 사용 시 해당 계정에 앱 키 필요 |
| `Packsize.Test() 실패` | 다른 플랫폼용 Steamworks.NET 바이너리 | 패키지 재설치, 플랫폼 확인 |
| `steam_api DLL을 찾을 수 없습니다` / `DllNotFoundException` | 플러그인 Import Settings 의 플랫폼 체크 누락, 빌드에 DLL 미포함 | 패키지 내 `steam_api64.dll` Inspector 에서 Editor/Standalone x64 체크. 빌드 폴더 `*_Data/Plugins/x86_64/` 확인 |
| 에디터에서 두 번째 Play 부터 실패 | 이전 세션 Shutdown 누락 | 정상적으로 Play 종료 시 `SteamAPI.Shutdown()` 로그 확인. 계속되면 에디터 재시작 |
| Steam 에 "Spacewar 플레이 중" 표시 | 정상 (AppID 480) | 출시 AppID 로 교체 시 해결 |

#### 로비
| 증상 | 원인 | 해결 |
|---|---|---|
| 아무 콜백도 오지 않음 (Create 후 무반응, `Working...` 고정) | `RunCallbacks` 미호출 — SteamManager 비활성/파괴, timeScale 무관 | 씬에 `SteamServices` 활성 확인, Initialized 확인 |
| `CreateLobby 실패: result=k_EResultLimitExceeded` 등 | 짧은 시간 과다 생성 / 제한 계정 | 잠시 후 재시도, 계정 상태 확인 |
| 로비 목록이 비어 있음 | ① 호스트가 Friends/Private 로 만듦 ② `version` 불일치 ③ 이미 `state=starting` ④ 생성 직후 데이터 전파 지연 ⑤ 지역 필터 | ① Public 으로 생성 ② 양쪽 `gameVersion` 일치 ③ 새 로비 ④ 1~2초 후 Refresh ⑤ 코드에서 Worldwide 사용 중. Lobby ID 직접 Join 으로 필터 문제인지 구분 |
| 목록에 낯선 로비가 보임 | 480 공용 AppID 의 타 개발자 로비 | `mmg_game` 필터가 빠졌는지 확인 |
| `로비 입장 실패: k_EChatRoomEnterResponseDoesntExist` (2) | 로비 소멸 (모든 멤버 퇴장) | 목록 갱신 |
| `... NotAllowed` (3) | Private/FriendsOnly 이거나 `joinable=false` (게임 시작됨) | 초대로 참가 / 새 로비 |
| `... Full` (4) | 인원 초과 | `defaultMaxMembers` 조정 |
| `... Limited` (7) | 제한된 Steam 계정 | 계정 제한 해제 |
| `... Banned` (6) / `MemberBlockedYou` (10) / `YouBlockedMember` (11) | 차단 관계 | 계정 확인 |
| `버전 불일치 ... 로비에서 나갑니다` | 초대/ID 참가 시 버전 다름 | 양쪽 빌드 버전 통일 |
| 멤버 이름이 `[unknown]` | 닉네임 정보 미수신 | `PersonaStateChange_t` 수신 시 자동 갱신됨. 계속되면 친구 아님 + 프로필 비공개 |
| Ready 가 상대에게 반영 안 됨 | member data 는 본인만 쓸 수 있음, 전파 지연 | `LobbyDataUpdate_t` 로그 확인 |
| 초대 창이 안 뜸 | **에디터에서는 Steam 오버레이가 동작하지 않음**, 또는 Steam 설정에서 오버레이 꺼짐 | Development Build 로 테스트. 로그 `Steam 오버레이가 비활성 상태` 확인. DX12/Vulkan 환경에서 오버레이 문제 시 DX11 로 테스트 |
| 초대 수락했는데 참가 안 됨 | 게임 미실행 + 명령줄 인자 미처리, 또는 다른 AppID | Player.log 에서 `Command line +connect_lobby` 확인 |
| 씬 재진입 시 오브젝트 중복 | DontDestroyOnLoad | 의도된 동작: 새 `SteamServices` 는 즉시 Destroy 된다 |

### 6.5 상태 확인용 코드 스니펫
```csharp
Debug.Log($"init={SteamManager.Initialized} err={SteamManager.LastInitError}");
var s = SteamLobbyService.Instance;
Debug.Log($"inLobby={s.InLobby} id={s.CurrentLobbyId} host={s.IsHost} owner={s.OwnerSteamId} members={s.Members.Count}");
foreach (var kv in s.GetAllLobbyData()) Debug.Log($"{kv.Key}={kv.Value}");
```

### 6.6 유용한 실행 인자 (빌드)
| 인자 | 효과 |
|---|---|
| `-debug_steamapi` | Steam API 경고 훅에 상세 메시지 출력 |
| `+connect_lobby <lobbyId>` | 시작 시 해당 로비 자동 참가 (초대 흐름 수동 재현) |
| `-logFile <path>` | Player.log 위치 지정 |

---

## 7. 주의 사항 / 알려진 제약

- **Domain Reload 끔(Enter Play Mode Options)** 사용 시를 위해 모든 static 은 `SubsystemRegistration` 에서 초기화한다.
- `SteamManager` 는 현재 Lobby 씬에 있다. 지금은 Lobby 가 유일한 빌드 씬(시작 씬)이라 문제없지만, Title 등 다른 씬이 앞에 생기면 `SteamServices` 오브젝트를 **최초 로드 씬** 으로 옮길 것 (DontDestroyOnLoad 이므로 이후 씬에서 유지).
- Lobby 화면의 "← 기지로" 버튼은 `backSceneName`(기본 `Hub`) 씬을 불러온다. Hub 씬이 삭제되어 현재는 누르면 씬 로드 에러가 난다.
- 에디터에서 Lobby 씬이 열린 상태로 `Lobby.unity` 가 외부 수정되었으므로, Unity 가 씬 리로드를 묻는다면 **Reload** 를 선택해야 한다 (기존 씬을 저장하면 추가된 오브젝트가 사라짐).
- `SteamDebugOverlay` 는 Development Build / 에디터에서만 표시된다 (`enableInReleaseBuild` 로 강제 가능).
- 로비 데이터 한계: 키 255자, 값 8KB. 채팅 버퍼는 4KB 로 잡혀 있음.
- 로비는 **신호 채널**일 뿐 게임 동기화용이 아니다. 실시간 데이터는 반드시 별도 트랜스포트로.

---

## 8. 다음 단계

1. ~~Lobby UI 제작~~ → 완료 (§9). 디자인 확정 시 빌더의 레이아웃/색상 수정 또는 씬에서 직접 편집
2. **리슨 서버 트랜스포트 선택** — `OnGameStartRequested(hostSteamId)` 에서 시작
   - Netcode for GameObjects + Steam 트랜스포트 (커뮤니티 Steam Networking Sockets 트랜스포트)
   - Mirror + FizzySteamworks / FishNet + FishySteamworks (Steamworks.NET 기반, 사례 많음)
   - 호스트: `StartHost()`, 클라이언트: `hostSteamId` 로 P2P 접속 후 `StartClient()` → Mission 씬 로드
3. **호스트 이탈 처리** — 게임 중 `로비 소유자 변경` 시 세션 종료 or 호스트 마이그레이션 정책 결정
4. **출시 준비**
   - Steamworks 파트너에서 AppID 발급 → `steam_appid.txt`, `SteamManager.appId` 교체
   - 릴리즈 빌드에서 `restartIfNotLaunchedBySteam = true`, 빌드 폴더의 `steam_appid.txt` 제거
   - 앱 설정에서 Rich Presence / 오버레이 / 로비 관련 옵션 확인

---

## 9. Lobby UI

### 9.1 생성 방법
1. Unity 메뉴 **Tools > Magnetic > Build Lobby UI** 클릭
2. Lobby 씬이 열려 있지 않으면 자동으로 연 뒤, `LobbyCanvas` / `EventSystem` / 프리팹 2개를 만들고 `LobbyController` 참조를 모두 연결한 다음 **씬을 저장**한다
3. 다시 실행하면 기존 `LobbyCanvas` 를 삭제하고 새로 만든다 (확인 창 표시). **씬에서 직접 수정한 UI 는 사라지므로**, 수작업 편집을 시작한 뒤에는 재실행하지 말 것
4. 정식 UI 와 겹치지 않도록 디버그 패널은 기본 숨김으로 바뀐다 → **F1** 로 표시

### 9.2 화면 구성 (1920x1080 기준, CanvasScaler Scale With Screen Size)

**로비 밖 (BrowserRoot)**
```
┌ 작전 로비 ─────────────────────────── 지휘관 <닉네임>  [← 기지로] ┐
│ ┌ 새 작전 개설 ──────┐ ┌ 공개 로비 목록 ─────────── [새로고침] ┐ │
│ │ 로비 이름 [______] │ │ ┌ 로비 이름          2 / 4  호스트 xx ┐ │ │
│ │ □ 친구만 참가 가능 │ │ └─────────────────────────────────────┘ │ │
│ │ [  로비 만들기   ] │ │  (없으면 "열린 로비가 없습니다")         │ │
│ │ 로비 ID 로 참가    │ │                                          │ │
│ │ [ID______] [참가]  │ │                                          │ │
│ └────────────────────┘ └──────────────────────────────────────────┘ │
└ 상태 메시지 (오류는 빨간색) ────────────────────────────────────────┘
```
- 로비 밖에 있는 동안 목록을 **10초마다 자동 새로고침** (`autoRefreshInterval`, 0 이면 끔)
- 정원이 찬 로비는 버튼 비활성

**로비 안 (RoomRoot)**
```
┌ <로비 이름>                          로비 ID 1234...  [ID 복사] ┐
│ ┌ 분대원 ───────────────────┐ ┌ 통신 ───────────────────────┐ │
│ │ ★ 호스트닉네임 (나) 준비완료│ │ 닉네임  메시지               │ │
│ │ 참가자          대기 중    │ │                              │ │
│ │ 빈 자리                    │ │ [메시지 입력 후 Enter] [전송]│ │
│ └────────────────────────────┘ └──────────────────────────────┘ │
│ [준비 완료] [친구 초대] [작전 개시(호스트만)]        [로비 나가기] │
└──────────────────────────────────────────────────────────────────┘
```
- `작전 개시` 는 호스트에게만 보이고, 전원 준비 시에만 활성
- 빈 자리는 로비 최대 인원(`SteamLobbyService.MemberLimit`)만큼 표시

### 9.3 UI 관련 문제 해결
| 증상 | 원인 / 해결 |
|---|---|
| 메뉴에 Tools > Magnetic 이 없음 | 컴파일 에러로 에디터 스크립트 미로드 → Console 에러 확인 |
| 버튼 클릭이 안 됨 | 씬에 `EventSystem` + `InputSystemUIInputModule` 확인 (빌더가 없을 때만 생성) |
| 클릭은 되는데 반응 없음 | `LobbyController` Inspector 에서 참조가 비어 있는지 확인 → 빌더 재실행 |
| 화면이 계속 "Steam 연결 안 됨" | 상태바 메시지 = `SteamManager.LastInitError`. §6.4 참고 |
| 디버그 패널이 UI 를 가림 | F1 로 숨김. 기본값은 `SteamDebugOverlay.visibleOnStart` |
| 채팅 Enter 가 전송되지 않음 | 입력창 포커스 상태에서 Enter/Numpad Enter. 전송 버튼으로도 가능 |
| 빌드 실행 시 화면에 아무것도 없음 | ① `LobbyCanvas` 를 생성하지 않고 빌드 → 빌더 실행 후 재빌드 (이제 빌드 전 검사가 막아 줌) ② 일반(비 Development) 빌드에서는 디버그 패널이 꺼짐 — 정상 동작 |
