# 적에 머리 판정 달기 (#99)

머리를 맞히면 무기 데이터의 `Headshot Multiplier`(엠버 돌격소총 임시 값 1.5)만큼 피해가 커진다.

1. 적 프리팹 맨 위 오브젝트(`UnitLink`, `CharacterController`가 있는 곳) 아래에 빈 자식 `Head`를 만든다. 맨 위 오브젝트에 직접 달지 않는다.
2. `Head`에 콜라이더(`SphereCollider` 권장)를 달고 `Is Trigger`는 끈다. 사격은 트리거를 보지 않고, 쓰러진 적의 몸을 빼는 규칙도 트리거가 아닌 콜라이더만 끈다.
3. 같은 오브젝트에 `HeadHitbox`를 단다. 설정할 값은 없다.
4. 머리 콜라이더는 몸 콜라이더(`CharacterController` 캡슐) 안, 머리 높이에 넣는다. 예: 높이 2, 반경 0.4 캡슐이면 위치 (0, 1.65, 0), 반경 0.3.
   - 몸 안에 있으면 이동과 돌진 충돌이 바뀌지 않는다. 사격 레이가 몸에 먼저 닿아도, 같은 레이가 그 적의 머리 판정을 지나면 머리로 친다.
   - 몸 밖으로 크게 나오게 두지 않는다. 몸 아래쪽을 맞고 비스듬히 올라가 머리를 지나는 레이도 머리로 칠 수 있다.
   - 레이어는 몸과 같게 둔다(무기의 `Hit Layers`에 들어 있어야 한다). 자기 `CharacterController`와는 `HeadHitbox`가 알아서 부딪히지 않게 한다.
5. 쓰러진 적의 머리는 몸과 함께 판정에서 빠진다(`DownedBodyColliders`). 따로 할 일은 없다.
6. 예시: `Scenes/Dev/EmberMatch/EmberMatch.unity`의 `Enemy1`~`Enemy4_Front` 아래 `Head`.

## 범위 공격

범위 공격(폭발 등)은 부위가 없으므로 머리 배율을 받지 않는다. `Attack.ApplyHit(target, distance)`를 그대로 쓰면 몸으로 친다.
머리 배율은 판정이 부위를 가렸을 때만 `Attack.ApplyHit(target, distance, HitZone.Head)`로 넘긴다.

## 무기 데이터 (`AttackDefinitionAsset`)

- `Headshot Multiplier`: 머리 배율. 1이면 몸과 같다.
- 탄 퍼짐(`Spread Per Shot`, `Max Spread`, `Spread Recovery Delay`, `Spread Recovery Rate`): 한 발 각도나 최대 각도가 0이면 퍼짐 없음.
- 거리별 피해 감소(`Use Distance Falloff`, 시작·끝 거리, 최소 배율): 끄면 사거리 안에서 거리와 상관없이 같은 피해.
- 여러 배율(폭주 등 스킬 배율, 머리, 거리)은 모두 곱한 뒤 한 번만 반올림한다(.5는 올림, 최소 1).
