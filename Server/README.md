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
- Unity Hub에서 이 프로젝트의 Unity 버전에 **Windows Dedicated Server Build Support** 모듈 설치. 없으면 `build-room-server.bat`과 이를 부르는 `start-local.bat`이 `Dedicated Server support for Win is not installed`로 실패한다. 로비 서버만 띄우는 `start-local.bat lobby`는 모듈 없이 된다.
- 배포용 Linux 방 서버를 빌드할 때는 **Linux Dedicated Server Build Support** 모듈도 설치

## 실행과 확인

`Server/scripts/`의 bat을 탐색기에서 더블클릭하거나 명령 창에서 실행한다(어느 폴더에서 실행해도 된다).

| 할 일 | 실행 | 하는 일 |
|---|---|---|
| 로컬 서버 전체 | `start-local.bat` | 방 서버 빌드가 없으면 빌드 → 로비 서버 실행. 방을 만들면 로비 서버가 방 서버를 띄운다. Ctrl+C로 끝내면 띄운 방 서버도 끝난다 |
| └ 다시 빌드하고 실행 | `start-local.bat rebuild` | Client 코드를 바꿨을 때 |
| └ 로비 서버만 | `start-local.bat lobby` | 방 서버 없이 API만 볼 때(방 만들기는 `no_game_server`) |
| 방 서버만 | `start-room-server.bat [포트]` | 로비 없이 Mirror 방 서버만 연다(기본 UDP 7777). `Lobby.unity` 패널의 "방 서버 직접 접속"에 주소와 포트를 넣고 접속 |
| 여러 명 접속 시험 | Unity 메뉴 `Game/Build/Room Test Client (Windows)` | `Lobby.unity`로 시작하는 개발용 클라를 `Client/Builds/RoomTestClient-Windows`에 만든다. `RoomTestClient.exe -connect 127.0.0.1:7777`로 켜면 바로 접속한다. 방에 들어간 뒤 방장은 F1로 시작, 누구나 F2로 나가기 |
| 방 서버 빌드 | `build-room-server.bat` | Unity 배치 모드 빌드. 에디터가 열려 있으면 메뉴 **Game → Build → Room Server (Windows)**로 대신 빌드 |
| 정리 | `stop-local.bat` | 남은 `RoomServer.exe`, `LobbyServer.exe`를 끝낸다(창을 X로 닫았을 때) |
| 테스트 | `test.bat` | `dotnet test Server/LobbyServer.slnx` |
| 배포용 빌드 | `publish.bat [win-x64\|linux-x64]` | 결과 `Server/publish/<런타임>/`(커밋하지 않음). 배포 때만 `linux-x64` |

- 방 서버 빌드는 `Client/Builds/RoomServer-Windows/RoomServer.exe`, 로그는 `Client/Builds/logs/`(빌드 로그, 방마다 `room-<방 코드>.log`)에 남는다. 둘 다 커밋하지 않는다.
- Unity는 `Client/ProjectSettings/ProjectVersion.txt`의 버전을 Unity Hub 기본 경로에서 찾는다. 다른 곳에 설치했으면 `UNITY_EXE` 환경 변수에 `Unity.exe` 경로를 정한다.
- 방 서버를 인자 없이 직접 실행하면 사용법을 남기고 종료 코드 2로 끝난다.

### 방 서버까지 붙여서 확인

1. `start-local.bat`을 실행한다. "Now listening on: http://localhost:5270"이 나오면 준비된 것이다.
2. Unity에서 `Assets/Game/Scenes/Dev/Lobby/Lobby.unity`를 Play하고 방 만들기, 코드로 입장, 빠른 참가를 누른다. 로비 서버가 다른 PC에 있으면 패널의 로비 서버 주소를 바꾸고 적용을 누른다. "방 서버 접속: 연결됨"이 나오면 된다. 처음 방을 만들 때는 방 서버가 뜨느라 몇 초 걸린다.
3. 인원은 `curl "http://127.0.0.1:5270/rooms/<코드>?protocolVersion=1"`의 `PlayerCount`, 방 서버 기록은 `Client/Builds/logs/room-<코드>.log`로 확인한다.
4. 끝낼 때는 로비 서버 창에서 Ctrl+C를 누른다.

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
└── scripts/                             # 로컬 실행(로비·방 서버), 방 서버 빌드, 테스트, 배포용 빌드 (bat)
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
    G->>M: 방이 끝나면 status {State: Ended}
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
