# 맵 물체와 적에 달기 (#77, #97)

## 파괴 가능한 상자

1. 상자는 `Prefabs/Crates/`의 프리팹을 씬에 놓는다. 나무상자 `WoodenCrate`(1m)와 선물 상자 `GiftCrate`(0.8m, 리본 무늬) 두 종류다. 모양과 색은 임시다.
2. 종류별 수치는 `Data/Crates/`의 `WoodenCrate`, `GiftCrate` 에셋(`DestructibleDefinitionAsset`, 메뉴 Game/Destructible Definition)에서 고친다.
   - `Max Health`: 임시 값 나무상자 100, 선물 상자 50(#97. 기획서에는 "선물 상자가 더 쉽게 부서짐"만 있다).
   - `Respawn Delay`: 부서진 뒤 다시 생기기까지의 초. 기획서 v0.9.1의 5초.
3. 새 종류를 만들려면 에셋을 하나 더 만들고, 맨 위 오브젝트에 `DestructibleLink`를 달아 `Definition`에 넣는다. 콜라이더와 렌더러는 그 오브젝트나 자식에 둔다.
   `Definition`을 비우면 `DestructibleLink`의 `Max Health`와 재생성 5초를 쓴다.
4. 같은 오브젝트에 `DestructibleFeedback`을 달고 슬롯에 `Prefabs/Feedback/`의 `FB_Crate_Damaged`, `FB_Crate_Broken`을 넣는다(비워도 된다). 두 프리팹에는 이미 들어 있다.
5. 따로 등록하거나 Bind하지 않는다. 새 판마다 `MatchRunner`가 씬의 모든 `DestructibleLink`를 새 물체로 되살린다.
6. 부서지면 자기와 자식의 콜라이더·렌더러가 꺼져 사격과 돌진이 지나간다. 이 물체를 쏴서 부숴도 궁극기 게이지는 차지 않는다.
7. 재생성: 부서지고 `Respawn Delay`초 뒤 같은 자리에 체력이 가득 찬 상태로 다시 생긴다(새 Destructible을 Bind한다. 표시도 새 물체에 다시 붙는다).
   - 그때 상자 콜라이더 자리에 유닛(연결된 `UnitLink` 아래의 켜진 콜라이더, 트리거 제외)이 겹쳐 있으면 비켜날 때까지 기다린다(임시 규칙, #97).
   - 쓰러진 적·플레이어는 몸 콜라이더가 꺼져 있어 막지 않는다.
   - 판이 끝나도 시간은 흐른다. 새 판(`ResetNew`)은 기다리던 재생성을 취소하고 바로 되살린다.
8. 멀티플레이(#200): 상자와 거점에는 `NetworkIdentity`를 달지 않는다. `MatchSync` 프리팹의 `MapSync`가 씬에 있는 것을 모두 찾아 맞춘다.
   체력과 재생성은 서버만 세고 클라는 받은 값을 보인다. 서버와 클라가 같은 맵 씬을 열어야 하고, 실행 중에 새로 만든 상자는 맞추지 않는다.
9. 부술 수 없는 엄폐물(상자 더미 등)에는 아무것도 달지 않는다. 콜라이더만 두면 된다.

## 적

1. 맨 위 오브젝트에 `UnitLink`, `CharacterController`, `UnitMotorDriver`를 단다. 셋이 다 있어야 돌진에 밀린다(밀리는 방향은 돌진 방향). 쓰러진 적은 밀리지 않고 돌진이 그대로 지나간다.
2. 적의 `CharacterController`가 몸 콜라이더다. 높이·반경을 몸에 맞추고, 보이는 모델은 콜라이더 없는 자식으로 둔다.
3. 적 표시는 `UnitFeedback`을 단다(`Feedback/README_UnitFeedback.md`). 유닛을 잇는 일(`UnitLink.Bind`)은 스폰하는 쪽이 한다.
4. 머리 판정(머리 피해 배율)은 `README_HeadHitbox.md`대로 자식 `Head`에 `HeadHitbox`(콜라이더 없는 구 판정)를 단다.
