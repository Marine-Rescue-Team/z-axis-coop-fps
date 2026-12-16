# PlayMode 테스트 (#175)

에디터에서 플레이해 손으로 보던 동작을 자동으로 확인한다. 실제 프리팹, 실제 입력 경로, 실제 `Update`·`OnControllerColliderHit`이 돈다.

## 실행

```
unity test "<프로젝트>/Client" --editor-version 6000.3.29f1 --mode PlayMode --output <결과.xml>
unity test "<프로젝트>/Client" --editor-version 6000.3.29f1 --mode PlayMode --filter ChargePlayTests --output <결과.xml>
```

에디터의 Test Runner 창(PlayMode 탭)에서도 돈다. EditMode 실행에는 들어가지 않는다(어셈블리가 에디터 전용이 아니다).

잰 시간(#175, 11개: 10개 통과 + 1개 Ignore, 따뜻한 Library, 세 번 연속): 테스트 자체 0.44~0.55초,
`unity test` 명령 전체(에디터 켜고 끄기 포함) 17~21초. 세 번의 측정값(위치, 속도)은 모두 같았다.
프레임 시간을 고정하고 batchmode에서 렌더링 없이 돌아 게임 시간 1초가 실제로는 수십 ms다.

## 무엇을 PlayMode로, 무엇을 EditMode로

- **EditMode**: 규칙과 계산(코어, `UnitMotorDriver.Step`을 직접 부르는 물리 이동 등). 빠르고 많이 쓴다. 먼저 여기서 잡는다.
- **PlayMode**: EditMode에서 돌지 않는 것만.
  - `OnControllerColliderHit`, 트리거 같은 물리 콜백에 기대는 동작(앉아서 낮은 통로 들어가기 등)
  - 입력 → 컴포넌트 → 이동까지 이어지는 경로, 여러 컴포넌트의 `Update` 순서가 맞물리는 동작(돌진, 끌고 가기, 띄워 밀기)
  - 씬 단위 흐름(한 판 씬의 패배 → 재시작)
- 새 동작을 "플레이해서 확인"하려던 것이면 여기에 테스트로 남긴다.

## 쓰는 법

테스트 클래스는 `PlayTestFixture`를 물려받고 `[UnityTest]`(IEnumerator)로 쓴다.
`[SetUp]`/`[TearDown]`을 따로 달지 말고 필요하면 `Setup()`/`TearDown()`을 override한다(InputTestFixture 규칙).

```csharp
public class MyPlayTests : PlayTestFixture
{
    [UnityTest]
    public IEnumerator Something()
    {
        TestStage.Floor();                                        // 윗면 y=0인 바닥
        TestStage.Block("Ledge", -2f, 2f, 1.5f, 3f, 0.6f);         // x, z 범위와 높이로 놓는 상자
        yield return SpawnEmber(Vector3.zero);                    // MatchRunner + 실제 엠버 프리팹, 땅에 설 때까지 기다림

        HoldKeys(Key.W, Key.D);                                   // 누른 채로(다음 프레임부터 보인다)
        yield return WaitSeconds(1f);                             // 게임 시간 1초(60fps면 60프레임)
        ReleaseAllKeys();

        Assert.That(EmberMotor.IsGrounded, Is.True);
    }
}
```

### 장면 (`TestStage`, 정적 도우미)

- `Floor()`, `Box(name, center, size)`, `Block(name, minX, maxX, minZ, maxZ, height, bottom)`, `Stairs(frontZ, rise, run, count, width, topLength)`
- `Enemy(runner, position)`: 엠버와 같은 크기의 캡슐 적. 지금 판에 적 유닛으로 들어간다. 두뇌가 없어 `UnitMotorDriver.SetIntent`로 움직인다.
- 만든 것은 모두 활성 씬의 루트라 테스트가 끝나면 지워진다(효과 프리팹 인스턴스도 같이).
- 실제 씬이 필요하면(씬의 연결이 확인 대상일 때만) `yield return LoadScene("Assets/Game/Scenes/Match/Match.unity")`.

### 엠버 (`PlayTestFixture`)

- `SpawnEmber(position, yaw, runnerJson)`: `Runner`, `Ember`, `EmberMotor`가 채워진다. `yaw`는 도(+Z가 0).
- `runnerJson`으로 MatchRunner의 인스펙터 값을 바꾼다. 예: `"{\"playerReviveDelay\":2,\"playerRevivePoint\":{\"x\":-4,\"y\":0,\"z\":0}}"`.
- `Settle(transform, motor)`: 놓은 유닛이 땅에 서서 높이가 멈출 때까지 기다린다.

### 입력

- 테스트마다 입력 시스템이 따로 떨어져 있어 실제 키보드·마우스는 섞이지 않는다. 가상 키보드가 하나 있다.
- `HoldKeys(...)`, `ReleaseKeys(...)`, `ReleaseAllKeys()`: 지금 눌린 키 전체를 한 번에 보낸다. 다음 프레임부터 보인다.
- `yield return Tap(Key.Enter)`: 한 프레임만 누른다(`WasPressedThisFrame`이 한 번 true).
- **스킬·사격은 키로 못 쓴다**: 커서가 잠겨 있어야 받는데 batchmode에서는 커서가 잠기지 않는다.
  `EmberKitDriver.UseSkill1(방향)`처럼 입력 컴포넌트가 부르는 메서드를 직접 부른다(`ChargePlayTests` 참고).

### 시간

- 한 프레임 시간을 `Time.captureDeltaTime`으로 고정한다(기본 1/60초). 실제 시간과 상관없이 매번 같은 결과가 나온다.
- `SetFrameRate(15)`: 낮은 프레임 확인용. `WaitSeconds(s)`, `WaitFrames(n)`, `WaitUntil(조건, 최대 초, 설명)`(시간 안에 안 되면 실패).
- 프레임마다 값을 보려면 `for (...) { yield return null; ... }`로 직접 돈다.

### 정리 (자동)

테스트가 만든 오브젝트, 연 씬, `Time.captureDeltaTime`·`Time.timeScale`, `MatchViews`, 입력 장치를 되돌린다.
그 밖의 정적 상태를 바꾸는 테스트는 직접 되돌린다.

## 지금 있는 테스트

| 클래스 | 동작 | 티켓 |
|---|---|---|
| `MovementPlayTests` | 0.6m 턱을 정면·대각선으로 못 오름, 계단은 오름, 앉아서 낮은 통로에 들어갈 때 속도 유지 | #165, #98 |
| `ChargePlayTests` | 돌진이 벽에 막혀 끝남, 적을 끌고 가 띄워 밀고 착지 뒤 다시 걸음, 30fps 계단 오르기(15fps는 Ignore, 발견 사항) | #127, #159, #104 |
| `MatchFlowPlayTests` | Match 씬에서 거점 0 → 패배 → Enter 재시작, 쓰러짐 → 부활 지점에서 무적으로 부활 | #84 |
