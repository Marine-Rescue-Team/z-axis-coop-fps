# 맵 물체와 적에 달기 (#77)

1. 부술 수 있는 맵 물체(상자 등): 맨 위 오브젝트에 `DestructibleLink`를 달고 `Max Health`를 정한다. 콜라이더와 렌더러는 그 오브젝트나 자식에 둔다.
2. 같은 오브젝트에 `DestructibleFeedback`을 달고 슬롯에 `Prefabs/Feedback/`의 `FB_Crate_Damaged`, `FB_Crate_Broken`을 넣는다(비워도 된다).
3. 따로 등록하거나 Bind하지 않는다. 새 판마다 `MatchRunner`가 씬의 모든 `DestructibleLink`를 새 물체로 되살린다.
4. 부서지면 자기와 자식의 콜라이더·렌더러가 꺼져 사격과 돌진이 지나간다. 이 물체를 쏴서 부숴도 궁극기 게이지는 차지 않는다.
5. 부술 수 없는 엄폐물(상자 더미 등)에는 아무것도 달지 않는다. 콜라이더만 두면 된다.
6. 적: 맨 위 오브젝트에 `UnitLink`, `CharacterController`, `UnitMotorDriver`를 단다. 셋이 다 있어야 돌진에 밀린다(밀리는 방향은 돌진 방향). 쓰러진 적은 밀리지 않고 돌진이 그대로 지나간다.
7. 적의 `CharacterController`가 몸 콜라이더다. 높이·반경을 몸에 맞추고, 보이는 모델은 콜라이더 없는 자식으로 둔다.
8. 적 표시는 `UnitFeedback`을 단다(`Feedback/README_UnitFeedback.md`). 유닛을 잇는 일(`UnitLink.Bind`)은 스폰하는 쪽이 한다.
