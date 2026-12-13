# net-prototype

네트워크 방식 검증용 Unity 프로젝트입니다. 본 게임에 반영되지 않을 수 있습니다.

- 설계 초안과 검증 결과 문서는 방식 결정 티켓(#44)에서 추가합니다.

## 준비

1. Unity 6000.3.29f1 + **Windows Dedicated Server Build Support** 모듈 (배포용 Linux 빌드를 만들 때만 Linux Dedicated Server Build Support 추가)
2. Mirror는 커밋하지 않습니다. [GitHub Releases](https://github.com/MirrorNetworking/Mirror/releases)에서 `Mirror-96.11.6.unitypackage`를 받아 가져옵니다.
   ```
   unity run . -- -importPackage <경로>/Mirror-96.11.6.unitypackage
   ```
3. 씬과 프리팹 생성: 메뉴 `Proto/Setup All` 또는
   ```
   unity run . -- -executeMethod Proto.EditorTools.ProtoSetup.SetupAll
   ```

## 빌드

R&D·개발 중에는 서버도 Windows로 빌드합니다. Linux 서버는 배포할 때만 만듭니다.

| 메뉴 (`-executeMethod Proto.EditorTools.ProtoSetup.<메서드>`) | 결과 | 커밋 |
|---|---|---|
| `Proto/Build Server (Windows)` (`BuildServerWindows`) | `dist/server/proto-server.exe` | O |
| `Proto/Build Client (Windows)` (`BuildClientWindows`) | `dist/client/proto.exe` | O |
| `Proto/Build Server (Linux, 배포용)` (`BuildServerLinux`) | `dist/server-linux/proto-server.x86_64` | X |

## 시연 (빌드만으로 서로 접속)

`dist/`의 배치 파일을 더블클릭해 실행합니다. 서버 PC는 1대, 나머지는 클라이언트입니다.

```mermaid
flowchart LR
    subgraph SV["서버 PC"]
        S["start-server.bat<br/>IPv4 주소 표시"]
    end
    subgraph P1["플레이어 PC"]
        C1["start-client.bat<br/>서버 IP 입력"]
    end
    subgraph P2["빈자리 채우기"]
        B["start-bots.bat<br/>봇 N개"]
    end
    C1 -- "UDP 7777" --> S
    B -- "UDP 7777" --> S
```

| 상황 | 방법 |
|---|---|
| PC 1대로 시연 | `start-server.bat` → `start-client.bat` 접속 화면에서 [접속](기본 127.0.0.1) → `start-bots.bat`으로 빈자리 채우기 |
| 같은 공유기(LAN)의 여러 PC | 서버 PC에서 `start-server.bat`. 화면에 나온 IPv4(예: 192.168.0.x)를 다른 PC의 접속 화면 "서버 IP"에 입력 |
| 동시 접속 | `start-bots.bat`에 봇 수 입력 (20명까지 확인함). 클라 화면의 접속자 목록과 기록에 바로 나타남 |
| 지연 체감 | `start-client-latency.bat`에 지연 ms 입력 (기본 100) |
| 모두 끄기 | `stop-all.bat` |

클라이언트 화면

| 접속 전 | 접속 후 |
|---|---|
| 서버 IP, 포트, 이름 입력 → [접속] | 왼쪽 위: 연결 상태, 내 RTT, 접속자 목록(이름·핑·HP), 사격 집계, 적 공격 집계(명중·회피·서버 위치 보정), [연결 끊기]<br/>오른쪽 위: 액션·물리 테스트 (1~4 버튼, 성공/거절, 방송 수신, 왕복 시간, 발판 상태)<br/>왼쪽 아래: 접속·퇴장·이벤트 기록<br/>맵: 머리 위 이름표 (나는 초록색) |

조작

| 입력 | 동작 | 확인할 것 |
|---|---|---|
| WASD / 방향키 | 카메라 방향 기준 이동 | 다른 PC 화면에서 내 위치 |
| V | 시점 전환: 탑뷰 → 3인칭(오른쪽 버튼 드래그로 회전) → 1인칭(커서 잠금, Esc로 풀기) | — |
| 왼쪽 클릭 (누르면 연사) | 사격. 탄도선 표시, 맞으면 노란 점 + 적 위 흰 점 | 서버 인정·거절 수 |
| 1 | 이벤트 방송: 모든 PC에 보라색 표시 | 방송 수신 수 |
| 2 | 투사체: 서버 물리로 날아가 적·상자와 충돌 | 적 피해 |
| 3 | 폭발 (반경 5m): 적 피해·넉백, 상자 날아감 | 주황 원판 |
| 4 | 물리 상자 떨어뜨리기 (최대 20개) | 상자 위치가 모든 PC에서 같음 |
| 발판 위에 서기 (상자도 가능) | 문이 열려 적 경로가 바뀜 | 발판 상태 |
| 적에게 다가가기 | 적이 쫓아와 몸으로 막히고, 머리 위 주황 표시 0.4초 뒤 공격 | 빠져나가면 회피, 맞으면 넉백 |

- **처음 한 번:** 서버 PC에서 Windows 방화벽 허용 창이 뜨면 "허용"을 누릅니다. 창이 안 떴는데 접속이 안 되면 `allow-firewall.bat`을 관리자 권한으로 실행합니다(UDP 7777 수신 허용).
- **다른 공유기(인터넷 너머)의 PC:** 공유기에서 UDP 7777 포트 포워딩을 하거나, Tailscale 같은 가상 LAN으로 묶은 뒤 그 IP를 입력합니다.
- 배치 파일은 cmd의 UTF-8 처리 문제로 인자가 빠지지 않도록 영어로만 씁니다.

## 실행 (명령줄)

```
# 서버 (Windows 헤드리스, 콘솔에 로그 출력)
dist/server/proto-server.exe -logFile - -mode server -enemies 60

# 배포용 Linux 서버 확인 (Docker)
docker run -d --name proto-server -p 7777:7777/udp -v <dist/server-linux 절대경로>:/srv ubuntu:24.04 \
  bash -c "cd /srv && ./proto-server.x86_64 -batchmode -nographics -logFile - -mode server -enemies 60"

# 접속 화면이 나오는 클라이언트 (지연 시뮬레이션 100ms)
dist/client/proto.exe -latency 100

# 봇 클라이언트 (화면 없음)
dist/client/proto.exe -batchmode -nographics -mode client -bot -tag c1

# 접속 화면 없이 바로 접속
dist/client/proto.exe -mode client -address 192.168.0.10 -name 홍길동
```

| 인자 | 뜻 |
|---|---|
| `-mode server\|client` | 실행 방식. 클라이언트는 생략하면 접속 화면이 나옴. 서버는 전용 서버만 씀 (Host 모드 없음) |
| `-name 이름` | 접속할 때 쓸 이름 |
| `-address`, `-port` | 접속 주소, 포트 (기본 127.0.0.1:7777) |
| `-enemies N` | 유지할 적 수 (서버) |
| `-latency ms` | 왕복 지연 시뮬레이션 (클라이언트) |
| `-bot` | 자동 이동·사격·1~4 액션, 일부러 잘못된 요청 섞기 |
| `-duration 초` | 시간이 지나면 종료 |
| `-tag 이름` | 로그 구분 이름 |
| `-shot 초`, `-shotpath 경로` | 화면 캡처 |

측정값은 5초마다 `[PROTO]`로 시작하는 줄로 로그에 남습니다.

| 로그 줄 | 내용 |
|---|---|
| `SERVER` / `CLIENT` | 틱, 송수신량, RTT, 명중 요청 결과, 이동 위반 |
| `ACTIONS server` / `ACTIONS client` | 1~4 액션 성공·거절, 투사체 명중, 물리 충돌, 트리거, 폭발 대상, 상자 수, 문 상태 |
| `ENEMY server` / `ENEMY client` | 적 공격 예고·명중·회피, 몸 겹침 검사·겹침·서버 보정, 넉백 |
| `SUMMARY` | 종료 시 전체 요약 (서버) |

## 구조

| 폴더 | 내용 |
|---|---|
| `Assets/Proto/GameCore` | `Client/`의 `Game.Core` 복사본 (서버에서만 정본으로 실행) |
| `Assets/Proto/Scripts` | 네트워크 관리, 플레이어(몸 충돌 예측·서버 보정), 적(추적·공격), 고드름, 명중 확인(`HitValidator`), 액션(`ProtoPlayerActions`), 물리 개체(`ProtoProjectile`·`ProtoBox`·`ProtoPlate`), 카메라, 측정 |
| `Assets/Proto/Editor` | 씬과 프리팹 생성, 빌드 |
| `Assets/Proto/Tests` | `HitValidator` EditMode 테스트 |
