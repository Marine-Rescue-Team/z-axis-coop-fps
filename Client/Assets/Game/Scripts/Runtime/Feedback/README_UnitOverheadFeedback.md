# 머리 위 체력바와 상태 표시 (UnitOverheadFeedback)

플레이어 캐릭터와 적 유닛(보스 포함)의 머리 위에 체력바, 기절, 붙잡힘(끌려가는 중)을 보인다. 외관은 모두 임시다(#156).
상자, 거점 문, 설치물처럼 유닛이 아닌 것에는 붙이지 않는다(`UnitLink`가 있는 유닛 프리팹에만 붙는다).

## 구조

- 로직(코드): `UnitOverheadFeedback`(언제 띄우고 지울지), `UnitHealthBar`(체력 비율, 눈금), `DamageTrail`(지연 막대 값), `UnitStunTimer`(기절 남은 비율), `FeedbackBillboard`(화면을 향함, 거리 보정), `FeedbackKeepInView`(가까이에서 화면 안에 두기), `FeedbackSpin`.
- 외관(에셋): `Prefabs/Feedback/FB_Unit_*.prefab`과 `Prefabs/Feedback/Materials/FB_Bar_*.mat`. 아트가 나오면 이것만 바꾼다.

## 붙이는 법

1. 유닛 프리팹 맨 위(`UnitLink`가 있는 곳)에 `UnitOverheadFeedback`을 추가한다.
2. `Offset`은 머리 꼭대기 조금 위(지금은 몸 높이 + 0.3m).
3. 슬롯: Alive에 체력바, Stunned에 `FB_Unit_Stunned`, Held에 `FB_Unit_Held`. 비운 슬롯은 뜨지 않는다.
   - 적: `FB_Unit_HealthBar_Enemy`(빨강). 적 프리팹은 `EnemyWaveSceneBuilder`가 붙인다.
   - 플레이어 캐릭터: `FB_Unit_HealthBar_Ally`(초록). `EmberPlayer` 프리팹에 붙어 있다.
   - 보스: `FB_Unit_HealthBar_Boss`(크고 금색 테, 눈금 100마다). 보스 유닛은 아직 없다. 보스 프리팹이 생기면 Alive 슬롯에 이것을 넣는다.
4. 내 캐릭터(1인칭)는 `Local Player`를 켠다. 켜면 아무것도 뜨지 않는다(내 체력은 HUD). 지금 `EmberPlayer` 프리팹은 켜져 있다.
   멀티플레이에서는 캐릭터를 만드는 쪽이 남의 캐릭터에만 `IsLocalPlayer = false`로 바꾼다.

## 외관 바꾸기

- 색: `FB_Bar_*.mat`의 색을 바꾸거나 프리팹 안 막대의 머티리얼을 바꾼다. 아군·보스 체력바는 적 체력바의 프리팹 변형이라 바꾼 것만 들고 있다.
- 크기와 높이: 프리팹 안 `Billboard` 아래 오브젝트의 위치와 스케일(`Bar`의 스케일 x가 너비, y가 두께).
- 통째로 바꾸기: 새 프리팹을 만들어 슬롯에 넣는다. 지금 프리팹을 복제해 그림만 바꾸는 쪽이 쉽다. 체력바 프리팹이 지킬 것은 다섯 가지다.
  - 맨 위에 `FeedbackKeepInView`(가까이에서 화면 안에 두기), 그 자식 하나에 `FeedbackBillboard`(화면을 향하게 돌림). 그림은 모두 `FeedbackBillboard`가 붙은 자식 아래에 둔다. 없으면 화면을 향하지 않는다. 기절·붙잡힘 프리팹도 같다.
  - 맨 위에 `UnitHealthBar`. `Fill`·`Lag`는 왼쪽 끝에 둔 빈 오브젝트로, 가로 스케일이 0~1로 바뀐다(그 자식에 그림을 둔다). 스프라이트든 메시든 상관없다.
  - `Tick Template`은 눈금 하나(부모의 로컬 x 0~1에 복제된다). 비우면 눈금이 없다.
  - `Visual`은 감출 때 끄는 오브젝트. 콜라이더는 넣지 않는다(사격을 막는다).
- 값(인스펙터): `UnitHealthBar`의 `Health Per Tick`(눈금 간격), `Lag Hold Time`·`Lag Shrink Speed`(지연 막대), `Show When Full`(끄면 깎인 뒤부터 보임). `FeedbackBillboard`의 `Scale With Distance`·`Full Size Distance`·`Max Scale`(멀리서 키우기). 세 프리팹(체력바, 기절, 붙잡힘)의 `FeedbackBillboard` 값은 같게 둔다(다르면 멀리서 서로 어긋난다).

- 가까이에서(인스펙터, 프리팹 맨 위의 `FeedbackKeepInView`): 표시는 머리 위 고정 자리에 둔다. 그래서 세 프리팹(체력바, 기절, 붙잡힘) 모두 `Keep In View`를 꺼 두었다. `Keep In View`를 켜면 표시가 화면 위로 나갈 때 화면 높이의 `Max Viewport Y`(기본 0.92)까지 내린다(`Max Drop` 1m까지만, 유닛 머리 근처가 화면에 없으면 따라오지 않는다). `Limit Near Size`를 켜면 `Near Full Size Distance`(기본 4m)보다 가까울 때 화면에서 더 커지지 않는다. 새 표시 프리팹에도 같은 값으로 붙인다.

## 상태 표시 늘리기

새 상태(둔화 등)는 `UnitOverheadFeedback`에 슬롯 하나와 `UpdatePersistent`의 한 줄(`instances.Toggle(...)`)을 더하고 프리팹을 만든다. 남은 시간 같은 값이 필요하면 프리팹의 컴포넌트가 `IFeedbackUnit`으로 유닛을 받아 읽는다(`UnitStunTimer` 참고).

## 한꺼번에 감추기

`UnitHealthBar.HideAll = true`면 모든 체력바가 보이지 않는다. 기획서의 "별 장식"(적 체력바가 가려짐)이 쓸 자리이고, 그 효과는 아직 없다.
