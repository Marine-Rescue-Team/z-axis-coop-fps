# 적에 머리 판정 달기 (#99)

머리를 맞히면 무기 데이터의 `Headshot Multiplier`(엠버 돌격소총 임시 값 1.5)만큼 피해가 커진다.
머리 판정은 콜라이더가 아니라 구(중심, 반경) 계산이다. 이동, 돌진, 다른 물리에는 아무 영향이 없다.

1. 적 프리팹 맨 위 오브젝트(`UnitLink`, `CharacterController`가 있는 곳) 아래에 빈 자식 `Head`를 만들고 `HeadHitbox`를 단다. 콜라이더는 달지 않는다.
2. `Head`의 위치(또는 `HeadHitbox`의 `Center`)와 `Radius`로 머리 구를 맞춘다. 오브젝트를 고르면 씬 뷰에 빨간 선 구로 보인다.
3. 머리 구는 반드시 몸 콜라이더(`CharacterController` 캡슐) 안에 넣는다. 예: 높이 2, 반경 0.4 캡슐이면 `Head` 위치 (0, 1.65, 0), `Radius` 0.3.
   - 사격은 먼저 몸 콜라이더를 맞히고, 그 레이가 같은 적의 머리 구를 지나면 머리로 친다. 머리가 몸 밖으로 나온 부분은 맞혀도 판정되지 않는다.
   - 사격의 몸 판정은 `CharacterController`에 적힌 캡슐(`Center`, `Height`, `Radius`) 그대로다(#237, `BodyHitShape`). PhysX가 만드는 물리 모양은 약 0.8배로 작아 사격에는 쓰지 않는다. 그래서 머리 구는 적힌 캡슐 안이면 꼭대기 가까이 올려도 된다.
4. 쓰러진 적은 몸 콜라이더가 꺼져 레이가 지나가므로 머리도 맞지 않는다. 따로 할 일은 없다.
5. 예시: `Scenes/Dev/CharacterTest/CharacterTest.unity`의 `Enemy1`~`Enemy4_Front` 아래 `Head`.

## 범위 공격

범위 공격(폭발 등)은 부위가 없으므로 머리 배율을 받지 않는다. `Attack.ApplyHit(target, distance)`를 그대로 쓰면 몸으로 친다.
머리 배율은 판정이 부위를 가렸을 때만 `Attack.ApplyHit(target, distance, HitZone.Head)`로 넘긴다.

## 무기 데이터 (`AttackDefinitionAsset`)

- `Headshot Multiplier`: 머리 배율. 1이면 몸과 같다.
- 탄 퍼짐(`Spread Per Shot`, `Max Spread`, `Spread Recovery Delay`, `Spread Recovery Rate`): 한 발 각도나 최대 각도가 0이면 퍼짐 없음.
- 거리별 피해 감소(`Use Distance Falloff`, 시작·끝 거리, 최소 배율): 끄면 사거리 안에서 거리와 상관없이 같은 피해.
- 여러 배율(폭주 등 스킬 배율, 머리, 거리)은 모두 곱한 뒤 한 번만 반올림한다(.5는 올림, 최소 1).
