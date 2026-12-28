# 네트워크 경계: 무엇을 서버가 계산하고 무엇을 동기화하나

- 티켓: #85
- 근거: `Planning/02-game-design.md`의 "멀티플레이 방식", `dev`의 `Client/` 코드(2026-12-10 기준)
- 목적: M2(3명이 한 판을 끝까지)를 시작하기 전에 클라와 서버가 같은 경계를 보고 작업하게 한다.

## 1. 전제

| 항목 | 정한 것 |
|---|---|
| 서버 | Mirror. 클라와 같은 Unity 프로젝트를 Dedicated Server로 빌드한 헤드리스 서버. 싱글도 1인 방으로 접속 |
| 프로젝트 | 클라 프로젝트와 서버 프로젝트를 나누지 않는다. 서버 전용 코드는 같은 프로젝트 안에서 어셈블리로 나눈다 |
| 정본 | 체력, 피해, 쓰러짐과 부활, 거점, 스킬 효과, 궁극기 게이지, 웨이브, 승패는 서버가 정본 |
| 클라가 확정하는 것 | 내 캐릭터의 위치(이동·충돌), 사격의 명중 대상과 부위 |

## 2. 전체 그림

```mermaid
flowchart LR
    subgraph OC["내 PC (조작하는 클라)"]
        In["입력"] --> Mot["UnitMotorDriver<br/>이동·충돌 확정"]
        In --> W["PlayerWeapon<br/>발사 간격·탄·퍼짐 (예측)<br/>레이캐스트로 대상·부위"]
        In --> SK["PlayerSkillInput"]
    end
    subgraph SV["서버"]
        M["Match / UnitRegistry / Gate"]
        H["Hero / EmberKit / Attack (정본)"]
        WV["WaveRunner / WaveSpawner"]
        EN["적 두뇌·길찾기·투척물"]
        D["Destructible"]
    end
    subgraph OT["다른 클라"]
        V["보간 표시, HUD, 효과"]
    end
    Mot -- "위치 (ClientToServer)" --> SV
    W -- "명중 보고 (대상, 부위, 거리)" --> H
    SK -- "스킬 사용 요청" --> H
    SV -- "체력·상태·배율 (SyncVar)" --> OC
    SV -- "적·다른 플레이어 위치, 상태, 이벤트" --> OT
    SV -- "적 위치, 이벤트" --> OC
```

원칙은 세 가지다.

1. **규칙 상태는 서버 한 곳에만 있다.** 코어의 `Match`, `UnitRegistry`, `Gate`, `Hero`, `EmberKit`, `UltimateGauge`, `WaveRunner`, `Destructible`은 서버에서만 만들고 `Tick`한다.
2. **클라는 결과를 받아 보여 주고, 내 몸과 내 총구만 먼저 움직인다.** 내 이동과 사격 간격은 반응이 늦으면 안 되므로 내 PC가 먼저 처리하고, 서버는 그것을 확인만 한다.
3. **피해는 서버만 준다.** 클라 코드에서 `TakeDamage`, `ApplyHit`, `AreaBlast.Apply`, `Break`를 부르는 경로는 모두 서버로 옮긴다.

## 3. #85의 여섯 가지 질문

### 3.1 코어의 판을 어디서 돌리나: 서버에서만

- `MatchRunner`가 하던 일(판 만들기, `LateUpdate`에서 `Match.Tick`, 재시작, 새 판마다 `DestructibleLink.ResetNew`)은 서버에서만 한다.
- 클라는 `Match`를 만들지 않는다. 판 상태(`MatchState`, `MatchEndReason`)와 거점 체력은 서버에서 받는다.
- 지금 `MatchRunner.Start`는 판을 만들자마자 `Match.Start`를 부른다. 멀티에서는 순서가 바뀐다.
  1. 서버가 방을 열면 `Match`를 `Waiting`으로 만든다.
  2. 접속한 플레이어마다 `Match.AddPlayer`. 코어가 이미 `Waiting`에서만 추가를 허용하므로 **판이 시작된 뒤 들어오는 입장은 막힌다.**
  3. 방장이 시작하면 `Match.Start`.
  4. 시작 전에 나가면 `RemovePlayer`. **시작한 뒤에 끊기면 판에서 빼지 않는다.** 캐릭터는 아무 키도 누르지 않는 플레이어처럼 남는다(#297).
- 방장은 먼저 들어온 사람이다. 시작 전에 방장이 나가거나 끊기면 방이 바로 끝난다. 시작한 뒤에는 스스로 나가면 바로, 끊기면 60초 뒤에 끝난다(`RoomRoster`. 60초는 임시 값). 게임 창을 닫은 것은 끊긴 것으로 본다. 판이 이기거나 져도 방장이 남아 있으면 방은 끝나지 않는다.
- 구현(#189): 서버의 판 흐름은 `Game.Server`의 `RoomMatchServer`, 클라에 보내는 판 상태는 `Game.Net`의 `MatchSync`, 접속한 캐릭터는 `Prefabs/Net/NetEmberPlayer`(엠버 프리팹의 변형)의 `RoomPlayer`.
- 재시작(`MatchRestartInput`)은 서버에 요청하고 서버가 새 `Match`를 만든다. 3인 플레이에서 재시작은 방장만, 패배한 판에서만 할 수 있다(#207).

### 3.2 내 캐릭터의 이동: 내 PC가 확정하고 서버는 확인만

- 입력 → `UnitMotor` → `CharacterController`는 지금처럼 내 PC에서 돈다. 위치, 방향, 시선 각도, 앉기, 접지를 한 묶음으로 초당 30회(임시 값) 서버에 보낸다. 서버는 확인한 값을 같은 묶음으로 다른 PC에 보내고, 다른 PC는 보간해 그린다.
- 구현(#190): `Game.Net`의 `PlayerMoveSync`. Mirror의 `NetworkTransform`은 쓰지 않는다. 서버가 자리를 옮기기 전에 떠난 위치가 늦게 도착하면 캐릭터를 되돌리는데, 이것을 가려낼 번호가 없기 때문이다.
- 서버는 받은 위치로 그 플레이어 오브젝트를 옮기고, `UnitLink`가 지금처럼 오브젝트 위치를 `Unit.Position`에 쓴다. 서버의 판정(돌진 밀어내기, 거리, 폭발 범위)은 이 위치로 한다.
- 서버는 최고 속도만 확인한다. 이동 계산을 서버에서 다시 돌리지 않는다. 최고 속도는 고정값이 아니라 그때의 상태로 정한다.
  - 기본 이동 속도 × `Hero.MoveSpeedMultiplier`(방울 호령)
  - 돌진 중이면 돌진 속도
  - 넉백을 받는 중이면 그 변위
  - 넘으면 서버가 마지막으로 받아들인 위치로 되돌리라고 그 클라에 보낸다.
  - 순간 속도가 아니라 시간이 흐른 만큼 쌓이는 거리로 본다(`MoveBudget`, 최대 1초). 과속으로 되돌린 뒤에는 이 거리를 다시 채우지 않는다. 위치가 몰려 도착하거나 몇 개 빠져도 정상 이동은 걸리지 않는다. 떨어지는 속도는 보지 않는다.
  - 돌진을 서버에 알리는 #195 전까지는 서버가 돌진 중인지 몰라 늘 돌진 속도까지 받아들인다.
- **서버가 위치를 정하는 순간**에는 서버가 내 PC에 순간이동을 보낸다. 내 PC가 위치를 확정하므로, 이 경우가 아니면 서버의 위치가 다음 전송에 덮어써진다. 순간이동마다 자리 번호를 올리고, 옛 번호로 온 위치는 버린다.
  - 부활(`Unit.Revived`, 거점 앞 부활 지점)
  - 새 판 시작 위치
  - 속도 초과 보정
- 적과의 몸 충돌은 내 PC가 먼저 밀려나고, 서버는 너무 깊이 겹쳤을 때만 보정한다(기획서 결정). 내 PC는 보간된 적 위치의 콜라이더와 부딪히므로 조금 어긋날 수 있다.

### 3.3 사격 명중 판정: 쏜 PC가 대상과 부위를 정하고, 피해는 서버가 계산

지금 `PlayerWeapon.Shoot`은 레이캐스트 후 `attack.ApplyHit(damageable, distance, zone)`을 바로 부른다. 이것을 둘로 나눈다.

```mermaid
sequenceDiagram
    participant P as 쏜 PC
    participant S as 서버
    participant O as 다른 PC
    P->>P: Attack.TryFire (간격·탄·퍼짐 예측)
    P->>P: 퍼짐 적용 레이캐스트, ResolveZone(머리/몸)
    P->>P: 총구 화염·궤적 즉시 표시
    P->>S: 명중 보고 (대상(적은 적 번호), 부위, 거리, 레이 원점·방향)
    S->>S: 서버 Attack.TryFire로 간격·탄 확인
    S->>S: 대상 생존, 사거리(서버 위치 기준) 확인
    S->>S: Attack.ApplyHit → 피해, 게이지 충전
    S-->>O: 사격 표시 (원점·방향·맞은 지점)
    S-->>P: 결과 (피해량·처치, 거절이면 이유)
```

- 빗나간 사격도 보고한다. 서버의 `Attack`이 발사 간격, 탄, 퍼짐 회복을 같은 순서로 세려면 모든 발을 알아야 하기 때문이다.
- 서버의 발사 간격 확인에는 여유를 둔다. 보고는 네트워크 지연이 들쭉날쭉해서 몰려 도착하므로, 간격을 정확히 재면 정상 사격도 거절된다.
- 피해량(거리별 감소, 머리 배율, 피해 배율)은 서버 `Attack.ApplyHit`만 계산한다. 클라가 보낸 값으로 피해를 정하지 않는다.
- 거점(`GateLink`)과 파괴 가능한 물체(`DestructibleLink`)도 같은 보고 경로를 쓴다. 대상 식별자만 다르다.

### 3.4 적의 길찾기와 이동: 서버에서만

- 서버에서만 도는 것: `WaveSpawner`, `WaveRunner`, `WaveEnemyInitializer`, `EnemyContext`, `EnemyNavigator`, `GateAttackerDriver`, `RangedHarasserDriver`, `BlockAvoidance`, `EnemyProjectile`의 폭발 판정(`AreaBlast.Apply`, 넉백)
- 구현(#191): `Game.Net`의 `EnemySync`(`MatchSync` 프리팹에 함께 있음)가 모든 적을 보낸다. 적마다 네트워크 오브젝트(`NetworkIdentity`)를 두지 않는다. 동시에 최대 30마리라 한 묶음으로 충분하고, 적 프리팹을 혼자 하는 판과 그대로 함께 쓸 수 있기 때문이다.
- 적은 서버가 나온 순서대로 붙인 번호로 가리킨다. 한 방에서 번호를 다시 쓰지 않아, 재시작하거나 풀에서 같은 오브젝트가 다시 나와도 늦게 온 정보가 새 적에 섞이지 않는다. 사격 보고(#193)도 맞은 적을 이 번호로 가리킨다. 번호와 적은 `EnemySync.TryGetId`와 `TryGetEnemy`로 서버와 클라 양쪽에서 서로 찾는다.
- 나옴, 상태, 사라짐은 바뀔 때 빠짐없이 보낸다(Reliable). 위치와 방향은 초당 20회(임시 값) 한 묶음으로 보낸다(Unreliable).
- 클라는 `EnemyReplicas`가 같은 `PoolService`에서 적을 꺼내 복제 유닛에 잇고, 받은 위치를 보간해 옮긴다. 두뇌는 초기화하지 않아 생기지 않고, 이동 계산(`UnitMotorDriver`)은 끈다. `WaveSpawner`는 클라에 판이 없어 돌지 않는다.
- 쓰러진 적은 서버의 `WaveSpawner`가 남는 시간(#145의 약 5초) 뒤에 제거한다. 클라는 쓰러짐을 상태로 받고, 서버에서 제거되면 풀에 돌려놓는다.
- 키다리의 투척물은 서버가 던지고 폭발을 판정한다. 클라에는 "던짐(출발점, 목표, 비행 시간)"과 "폭발(지점)" 이벤트만 보내고, 날아가는 모습은 클라가 그 값으로 그린다.
- 플레이어에게 걸리는 넉백(폭발, 돌진에 밀림 등)은 서버가 정하고 그 플레이어의 PC에 보낸다. 플레이어 위치는 내 PC가 확정하므로, 실제로 미는 것은 내 PC의 `Knockback`이다.
- 서버의 `BlockAvoidance`가 플레이어를 피하려면 서버에도 플레이어의 몸 콜라이더가 있어야 한다. 서버의 플레이어 오브젝트는 받은 위치로 옮겨지므로 그대로 쓸 수 있다.
- 서버에도 NavMesh가 있어야 한다. 지금 `LevelNavMeshBaker`는 씬이 시작될 때(`Awake`) `NavMeshSurface.BuildNavMesh`로 굽는다(구운 데이터는 커밋하지 않음). 서버도 같은 씬을 쓰므로 같은 시점에 굽는다. 다만 Dedicated Server 빌드는 렌더링용 데이터를 덜어 내므로, 맵 메시를 모아 굽는 것이 서버 빌드에서도 되는지 확인한다.

### 3.5 동기화할 값과 방법

| 대상 | 값 | 정본 | 방법 |
|---|---|---|---|
| 판 | `MatchState`, `MatchEndReason`, 방장, 인원 | 서버 | 판 오브젝트의 SyncVar |
| 거점 | `CurrentDurability`, 파괴 | 서버 | SyncVar, 피격 이벤트는 ClientRpc |
| 웨이브 | 현재 웨이브, 생성 수·전체 수 | 서버 | SyncVar (HUD 웨이브 표시) |
| 플레이어 위치 | 위치, 몸 방향, 시선 상하 각도, 앉기, 접지 | 내 PC | `PlayerMoveSync`: Command → ClientRpc (Unreliable, 한 묶음) |
| 플레이어 상태 | `CurrentHealth`, `UnitLifeState`, `InvincibleRemaining`, 이름 | 서버 | SyncVar |
| 플레이어 부활·재시작 | 자리와 자리 번호 | 서버 | TargetRpc 순간이동 |
| 무기 | 남은 탄, 재장전 중 | 내 PC 예측, 서버 정본 | 내 PC가 먼저 세고, 서버 값이 다르면 TargetRpc로 맞춤 |
| 사격 표시 | 원점, 방향, 맞은 지점, 부위 | 쏜 PC | Command → ClientRpc (쏜 사람 제외) |
| 사격 결과 | 피해량, 머리, 처치 | 서버 | TargetRpc (쏜 사람에게, 조준점 표시용) |
| 궁극기 게이지 | `UltimateGauge.Current` | 서버 | SyncVar (주인만 보면 되므로 owner 전용) |
| 스킬 | 슬롯별 재사용 대기 남은 시간, 켜짐 여부 | 서버 | SyncVar (주인 전용) |
| 스킬 효과 | 이동 속도 배율, 재장전·연사 배율, 탄 소모 없음, 점프 막힘, 돌진 중·방향 | 서버 | SyncVar. 내 PC가 이 값을 `UnitMotorDriver`와 자기 `Attack`에 반영 |
| 스킬 표시 | 돌진 시작·끝, 호령 범위, 폭주 시작·끝 | 서버 | ClientRpc |
| 적 위치 | 위치, 방향 | 서버 | `EnemySync`: ClientRpc (Unreliable, 모든 적 한 묶음), 보간 |
| 적 상태 | 번호, 종류, 체력, 쓰러짐, 제거 | 서버 | `EnemySync`: ClientRpc (Reliable), 접속할 때 있던 적은 생성 데이터 |
| 적 공격 | 근접 타격, 투척(출발·목표·시간), 폭발 | 서버 | ClientRpc |
| 넉백 | 변위, 지속 시간 | 서버 | TargetRpc (밀리는 플레이어에게) |
| 파괴 가능한 물체 | 체력, 부서짐, 재생성 | 서버 | 씬 오브젝트(sceneId)의 SyncVar |

- 위치는 Unreliable 채널, 상태와 이벤트는 Reliable 채널을 쓴다.
- 이벤트성 표시(사격 궤적, 폭발, 피격 효과)는 늦게 들어온 사람에게 다시 보낼 필요가 없으므로 ClientRpc로 보낸다. 상태(체력, 부서짐)는 SyncVar나, 접속할 때의 값을 함께 보내는 방식(적: `EnemySync`)으로 보내 접속 시점과 상관없이 맞춘다.

### 3.6 클라 코드에서 바꿀 곳

| 파일 | 지금 | 바꿀 것 |
|---|---|---|
| `MatchFlow/MatchRunner.cs` | 씬 `Start`에서 판 생성·시작, `LateUpdate`에서 `Tick` | 서버에서만 실행. `Waiting`으로 만들고 접속마다 `AddPlayer`, 방장 시작에 `Start`, 시작 전 나감에 `RemovePlayer`. 클라에는 판 상태만 보냄 |
| `MatchFlow/EmberPlayer.cs` | `MatchCreated`마다 Unit에 잇고 `EmberKit`을 만들어 무기·스킬에 넘김 | 서버: 지금과 같음(플레이어 오브젝트마다). 내 PC: `EmberKit`을 만들지 않고, 서버가 보낸 배율·상태를 무기와 이동에 반영. 다른 PC: 표시만 |
| `MatchFlow/MatchRestartInput.cs` | `MatchRunner.Restart` 직접 호출 | 서버에 재시작 요청(Command) |
| `Runtime/PlayerWeapon.cs` | `TryFire` 후 레이캐스트, `ApplyHit` 직접 호출 | 내 PC: `TryFire`·레이캐스트·`ResolveZone`까지 하고 `ApplyHit` 대신 명중 보고. 서버: 보고를 받아 `TryFire`·`ApplyHit`. `Shot` 이벤트는 표시용으로 유지 |
| `Runtime/PlayerSkillInput.cs`, `Runtime/EmberKitDriver.cs` | 입력 → `EmberKit.TryUse` 바로 실행 | 입력 → 서버에 사용 요청. 서버가 `TryUse`하고 결과를 보냄. 돌진 이동은 내 PC가 받은 돌진 방향·속도로 직접 움직임 |
| `Runtime/ChargeSweep.cs` | 돌진 앞의 상자를 부수고, 벽에서 돌진을 끝냄 | 내 PC가 살피고 "부순 물체", "벽에 막힘"을 서버에 보고. 서버가 돌진 중인지·거리를 확인하고 `Breaker`·`TryStopAtWall` 실행 |
| `Runtime/UnitLink.cs` | 매 `LateUpdate` 오브젝트 → `Unit.Position`, 부활 때 반대로 | 서버에서만 Unit과 잇는다. 부활 순간이동은 TargetRpc로 내 PC에 전달 |
| `Runtime/Knockback.cs` | 누구든 `Apply` 호출 | 플레이어: 서버가 정해 TargetRpc로 내 PC에서 실행. 적: 서버에서 그대로 |
| `Runtime/DestructibleLink.cs` | `ResetNew`, 재생성 대기 직접 셈 | 서버에서만 체력·재생성을 셈. 클라는 부서짐 SyncVar로 콜라이더·렌더러를 켜고 끔 |
| `Runtime/GateLink.cs` | 새 판마다 `Bind(match.Base)` | 서버에서만 Bind. 클라는 체력 SyncVar로 표시 |
| `Runtime/Feedback/*` | 코어 이벤트(`Damaged`, `Downed` 등)를 직접 들음 | 서버가 보낸 SyncVar 훅과 ClientRpc를 듣게 바꿈. 클라에는 코어 객체가 없음 |
| `Enemies/*`, `Waves/*` | 씬에서 바로 동작 | 서버에서만 돎. 적 프리팹은 그대로 두고 `EnemySync`가 보냄. 클라는 같은 풀에서 꺼냄 |
| `MatchScene/LevelNavMeshBaker.cs` | 씬 시작(`Awake`) 때 NavMesh 굽기 | 서버 빌드에서도 맵 메시를 모아 구워지는지 확인. 클라에서는 적 길찾기를 하지 않으므로 굽지 않아도 됨 |

**피드백 코드의 영향이 가장 크다.** 지금 `UnitFeedback`, `GateFeedback`, `DestructibleFeedback`, `EmberKitFeedback`, `PlayerWeaponFeedback`과 HUD(#36)는 코어 객체의 이벤트를 직접 듣는다. 클라에는 코어 객체가 없어지므로 이 코드들이 볼 자리를 새로 정해야 한다. 아래 둘 중에서 고른다.

| 방법 | 내용 | 판단 |
|---|---|---|
| A. 읽기 전용 상태 인터페이스 | 표시 코드가 `IUnitView`(체력, 상태, 이벤트) 같은 인터페이스만 보게 바꾼다. 서버는 코어 객체로, 클라는 SyncVar로 이 인터페이스를 채운다 | **권장.** 표시 코드가 네트워크 여부를 모르고, 싱글 시험 씬도 그대로 돈다 |
| B. 표시 코드가 NetworkBehaviour를 직접 봄 | 표시 코드를 네트워크 컴포넌트에 맞게 고친다 | 고칠 곳이 많고 시험 씬이 네트워크 없이 돌지 않는다 |

## 4. 어셈블리 경계

```mermaid
flowchart BT
    Core["Game.Core<br/>규칙, 엔진 없음"]
    Data["Game.Data"]
    Rt["Game.Runtime<br/>이동·무기·피드백"]
    Net["Game.Net (새로)<br/>NetworkBehaviour, 메시지<br/>Mirror 참조"]
    Srv["Game.Server (새로)<br/>판 진행, 명중 확인, 적·웨이브 켜기"]
    Data --> Core
    Rt --> Data
    Net --> Rt
    Srv --> Net
```

- `Game.Core`는 바꾸지 않는다. 이미 엔진 없이 돌고 `Tick(dt)`로만 시간이 흐르므로 서버에서 그대로 쓴다.
- Mirror를 참조하는 코드는 새 어셈블리(`Game.Net`, `Game.Server`)에만 둔다. 지금 어셈블리에는 Mirror 참조를 넣지 않는다. 그래야 네트워크 없는 시험 씬(`Scenes/Dev/*`)과 EditMode 테스트가 그대로 돈다.
- 클라 전용 로비 요청 코드(`Game.Lobby`: `LobbyClient`, `RoomFinder`)는 `Game.Net`과 `Game.Server`가 참조하지 않는다. 둘이 함께 쓰는 형식(방 정보, API 경로, 로비 주소 형식)은 `Shared/`의 `Game.Shared`에 둔다. 로비에서 받은 방에 접속하는 연결(`RoomJoiner`)은 클라 화면 쪽에 둔다.
- `Game.Server`는 에디터와 서버 빌드에서만 컴파일한다(`defineConstraints: UNITY_SERVER || UNITY_EDITOR`). 일반 클라 빌드에는 들어가지 않으므로 클라 실행 파일이 방 서버로 동작하지 않는다. 에디터에서는 컴파일되므로 에디터에서 서버를 띄워 시험할 수 있다.
- 그래서 장면에 `Game.Server` 컴포넌트를 붙이면 클라 빌드에서 빠진 스크립트가 된다. 지금은 개발용 `Scenes/Dev/Lobby`에만 붙어 있다. 게임 장면에 서버를 붙일 때(7절 2번)는 장면에 두지 않고 `Game.Server`가 실행 시 스스로 만든다.

## 5. 시간과 실행 순서

지금은 시간이 흐르는 곳이 정해져 있다(`EmberPlayer` 주석). 멀티에서는 아래처럼 나뉜다.

| 시간 | 지금 | 멀티 |
|---|---|---|
| `Match.Tick` (부활, 무적, 승리 판정) | `MatchRunner.LateUpdate` | 서버만 |
| `EmberKit.Tick` (스킬 대기·지속, 돌진) | `EmberKitDriver.Update` | 서버만. 내 PC는 받은 돌진 상태로 이동만 |
| `Attack.Tick` (발사 간격, 재장전) | `PlayerWeapon.Update` | 서버(정본)와 내 PC(예측) 둘 다 |
| `UltimateGauge.Tick` (자동 충전) | 판 진행 | 서버만 |
| `WaveRunner.Tick` | `WaveSpawner` | 서버만 |
| 재생성 대기 | `DestructibleLink.Update` | 서버만 |

- 기본 원칙(패배는 이벤트에서 즉시, 승리는 `Tick`에서 확인 → 같은 순간이면 패배)은 서버 안에서 그대로 지켜진다. 서버가 명중 보고를 `Update` 단계에서 처리하고 `Match.Tick`은 `LateUpdate`에서 부르면 지금과 같은 순서가 된다.
- Mirror는 받은 메시지를 프레임의 `Update` 이전(`NetworkEarlyUpdate`)에 처리한다. 명중 보고의 피해는 그 시점에 들어가므로 `LateUpdate`의 `Match.Tick`보다 먼저다.

## 6. 반응 지연을 받아들이는 곳

| 동작 | 내 PC에서 바로 | 서버 응답 후 (RTT만큼 늦음) |
|---|---|---|
| 이동, 점프, 앉기 | O | |
| 발사, 총구 효과, 궤적 | O | |
| 피해 숫자, 처치 표시, 적 체력 감소 | | O |
| 스킬 사용(돌진 시작, 호령, 폭주) | | O |
| 내 체력 감소, 쓰러짐, 부활 | | O |

- 스킬은 M2에서는 서버 응답을 기다린다. 같은 공유기 안이면 지연이 거의 없고, 외부 터널로 플레이할 때 돌진 시작이 늦게 느껴지면 그때 내 PC에서 먼저 시작하는 예측을 넣는다.
- 예측을 넣게 되면 내 PC에도 `EmberKit`을 두어야 하고, 서버가 거절했을 때 되돌리는 처리가 필요하다. M2 범위에서는 하지 않는다.

## 7. M2 작업 나누기 (안)

티켓은 작업을 시작할 때 만든다. 아래는 나누는 기준이다.

| # | 작업 | 폴더 | 의존 |
|---|---|---|---|
| 1 | Mirror를 게임 프로젝트에 추가, `Game.Net`·`Game.Server` 어셈블리 생성, 서버 빌드 메뉴와 실행 인자(포트) | `Client/` | 없음 |
| 2 | 접속과 판 흐름: `Waiting` 판, 접속마다 `AddPlayer`, 방장 시작, 시작 전 나감 `RemovePlayer`, 판 상태 동기화 | `Client/` 서버 코드 | 1 |
| 3 | 플레이어 이동 동기화: 위치 전송, 서버 속도 확인, 부활·시작 위치 순간이동 | `Client/` | 2 |
| 4 | 표시 코드의 상태 인터페이스(3.6의 A안): `Feedback/*`와 HUD가 코어 객체 대신 인터페이스를 보게 | `Client/` (클라 담당) | 없음 (1과 병행) |
| 5 | 사격: 명중 보고, 서버 `Attack` 확인과 피해, 사격 표시·결과 전달, 탄 보정 | `Client/` | 3, 4 |
| 6 | 플레이어 상태 동기화: 체력, 쓰러짐, 무적, 게이지 | `Client/` | 4 |
| 7 | 스킬: 사용 요청, 배율·돌진 상태 동기화, 돌진 이동과 상자·벽 보고 | `Client/` | 5, 6 |
| 8 | 적과 웨이브를 서버에서만 실행, 적 생성·반환과 풀, 위치 보간, 적 공격·투척물·넉백 전달 | `Client/` | 2 |
| 9 | 거점과 파괴 가능한 물체 동기화 | `Client/` | 2 |
| 10 | 3명 통합 확인: 한 판 끝까지, 끊김, 재시작 | 전체 | 전부 |

- 4번은 네트워크와 무관하게 먼저 할 수 있고, 클라 담당 작업과 가장 많이 겹친다. 클라 담당과 먼저 맞춘다.
- 로비 서버(방 코드)는 이 문서의 범위 밖이다. 2번의 방 서버는 실행 인자로 포트를 받고, IP 직접 입력으로 접속해 시험한다.

## 8. 아직 정하지 않은 것

| 항목 | 누가 | 영향 |
|---|---|---|
| 끊긴 방장을 기다리는 시간(지금 60초), 재접속할 때 같은 사람인지 알아보는 방법. 재접속 자체는 허용으로 정해짐(#207) | 기획·서버 | 재접속 작업 |
| 표시 코드 인터페이스 방식(3.6의 A안 / B안) | 클라·서버 | 4번 |
| 서버 틱과 전송 주기(위치 전송 Hz) | 서버 | 3, 8번. 적 수가 정해지면 측정해 정함 |
