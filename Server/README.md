# Server

로비 서버(방, 매치메이킹)와 서버 문서가 들어가는 폴더입니다.

- 게임플레이 서버(방 서버)는 여기 없습니다. 클라와 같은 Unity 프로젝트(`Client/`)를 Dedicated Server로 빌드합니다(`Planning/02-game-design.md`의 "멀티플레이 방식").
- 로비 서버는 Unity 없는 .NET 10 프로그램입니다. 방 코드 발급·조회, 빠른 참가 매칭, 방 서버 프로세스 실행·회수를 맡습니다.
- 클라·방 서버와 주고받는 형식은 루트 `Shared/`에 있고, 여기서는 `src/Game.Shared`가 그 소스를 링크해 씁니다.

```mermaid
flowchart LR
    C["클라 (Unity)"] -- "HTTP: 방 만들기, 코드 입장, 빠른 참가" --> M["로비 서버<br/>Server/src/LobbyServer"]
    M -- "프로세스 실행·회수" --> G["방 서버<br/>Client/ Dedicated Server 빌드"]
    G -- "HTTP: 준비됨, 인원, 판 종료" --> M
    C -- "Mirror UDP" --> G
    SH["Shared/Runtime<br/>요청·응답 형식, 방 코드, 프로토콜 버전"] -.-> C
    SH -.-> M
```

## 준비

- .NET SDK 10.0.201 이상 (`global.json`)

## 실행과 확인

| 할 일 | 명령 (리포지토리 루트에서) |
|---|---|
| 빌드 | `dotnet build Server/LobbyServer.slnx` |
| 테스트 | `dotnet test Server/LobbyServer.slnx` |
| 개발 실행 | `powershell -File Server/scripts/run-dev.ps1` → http://localhost:5270/health |
| 배포용 빌드 | `powershell -File Server/scripts/publish.ps1 -Runtime win-x64` (배포 때만 `linux-x64`). 결과 `Server/publish/`는 커밋하지 않음 |

### 방 서버까지 붙여서 확인

1. Unity 메뉴 **Game → Build → Room Server (Windows)**로 방 서버를 빌드한다. 결과는 `Client/Builds/RoomServer-Windows/RoomServer.exe`(커밋하지 않음).
2. 빌드 경로를 환경 변수로 넘겨 로비 서버를 실행한다(PowerShell, 리포지토리 루트).

   ```powershell
   $env:GameServer__ExecutablePath = "$PWD\Client\Builds\RoomServer-Windows\RoomServer.exe"
   # 방 서버 로그를 남기려면(선택)
   $env:GameServer__ExtraArguments__0 = "-logFile"
   $env:GameServer__ExtraArguments__1 = "$PWD\Client\Builds\roomserver.log"
   powershell -File Server/scripts/run-dev.ps1
   ```

3. Unity에서 `Assets/Game/Scenes/Dev/Lobby/Lobby.unity`를 Play하고 방 만들기, 코드로 입장, 빠른 참가를 누른다. "방 서버 접속: 연결됨"이 나오면 된다.
4. 인원은 `curl "http://127.0.0.1:5270/rooms/<코드>?protocolVersion=1"`의 `PlayerCount`로 확인한다.

## 구조

```
Server/
├── LobbyServer.slnx
├── global.json, Directory.Build.props   # SDK 고정, 공통 설정(경고를 오류로)
├── docs/                                # 서버 문서
├── src/
│   ├── Game.Shared/                     # ../../../Shared/Runtime 소스 링크 (netstandard2.1, C# 9)
│   └── LobbyServer/                      # ASP.NET Core Minimal API
├── tests/LobbyServer.Tests/              # xUnit
└── scripts/                             # 개발 실행, 배포용 빌드
```

`LobbyServer/` 안의 폴더:

| 폴더 | 맡는 일 |
|---|---|
| `Endpoints/` | HTTP 경로 등록 |
| `Rooms/` | 방 표(메모리), 코드 발급·회수, 방 상태, 자리 예약 (`RoomService`가 잠금 하나로 지킴) |
| `Matchmaking/` | 빠른 참가가 넣을 방을 고르는 규칙 |
| `GameServers/` | 방 서버 프로세스 실행·종료 감지, 포트 풀, 설정 |
| `Hosting/` | 응답 없는 방·오래 빈 방·준비 시간 초과 방 정리 |

## API

경로와 형식의 정본은 `Shared/Runtime`(`LobbyApiPaths`, 요청·응답 클래스)입니다. JSON은 필드 이름 그대로(`"Code"`), 열거형은 숫자입니다.

| 경로 | 누가 | 내용 |
|---|---|---|
| `POST /rooms` | 클라 | 친구용(비공개) 방을 만들고 방 서버가 준비되면 `RoomInfo`. 싱글도 이 경로 |
| `GET /rooms/{code}?protocolVersion=N` | 클라 | 코드로 방 찾기. 들어갈 수 있으면 `RoomInfo` |
| `POST /matchmaking/quick` | 클라 | 빠른 참가. 자리가 남은 공개 방에 넣고, 없으면 새 공개 방 |
| `POST /gameserver/rooms/{code}/status` | 방 서버 | 상태 보고. 헤더 `X-GameServer-Key`에 실행 인자로 받은 키 |
| `GET /health` | 운영 | 실행 확인 |

실패하면 `ErrorResponse`(`Error`는 `LobbyErrors`의 값)와 HTTP 상태 코드를 돌려줍니다.

### 빠른 참가 규칙

- 넣는 방: 공개 방(빠른 참가가 연 방)이고, 대기 중이거나 준비 중이며, 인원 + 예약이 최대 인원보다 적은 방. 사람이 많은 방부터, 같으면 먼저 열린 방
- 자리 예약: 방 서버의 인원 보고가 늦게 오므로 배정할 때 15초(`JoinReservationSeconds`) 동안 자리를 잡아 둔다. 보고에서 인원이 늘면 그만큼 예약을 지운다. 준비 중에 받은 예약은 준비된 순간부터 다시 센다
- 동시에 들어온 요청은 준비 중인 공개 방 하나에 모여 함께 준비를 기다린다
- 친구용 방(`POST /rooms`)에는 넣지 않는다

### 방 서버가 지킬 것

```mermaid
sequenceDiagram
    participant M as 로비 서버
    participant G as 방 서버
    M->>G: 실행 -port 7781 -room ABCDE -lobbyUrl http://... -lobbyKey ...
    G->>M: 준비되면 status {State: Waiting, PlayerCount: 0}
    loop 상태·인원이 바뀔 때, 그리고 15초보다 짧은 간격
        G->>M: status {State, PlayerCount}
    end
    G->>M: 판이 끝나면 status {State: Ended}
    G->>G: 프로세스 종료 → 로비가 코드·포트 회수
```

| 설정 (`appsettings.json`의 `GameServer`) | 기본 | 내용 |
|---|---|---|
| `ExecutablePath` | 비어 있음 | 방 서버 빌드 경로. 비어 있으면 방을 만들 수 없음(`no_game_server`) |
| `PublicHost` | 127.0.0.1 | 클라에 알려 줄 방 서버 주소 |
| `PortRangeStart`~`End` | 7781~7790 | 방 서버 포트. 범위 크기가 동시 방 수 |
| `StartTimeoutSeconds` | 30 | 실행 후 첫 보고까지 |
| `HeartbeatTimeoutSeconds` | 15 | 보고가 끊기면 종료 |
| `EmptyRoomTimeoutSeconds` | 120 | 대기 중 0명이면 종료 |

## 문서

- [네트워크 경계](docs/network-boundary.md): 방 서버가 계산하는 것과 동기화하는 것 (#85)
