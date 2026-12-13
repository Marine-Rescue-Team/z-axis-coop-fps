# 적 프리팹에 UnitFeedback 달기

1. 적 프리팹 맨 위 오브젝트(UnitLink가 있는 곳)에 `UnitFeedback` 컴포넌트를 추가한다.
2. `Anchor`는 비워 둔다(자기 오브젝트). `Offset`은 표시가 뜰 자리, 보통 머리 위(m, 스케일 영향 없음).
3. 슬롯에 `Prefabs/Feedback/`의 적용 임시 프리팹을 넣는다: Damaged `FB_Enemy_Damaged`, Downed `FB_Enemy_Downed`, Revived `FB_Enemy_Revived`, Invincible `FB_Enemy_Invincible`.
4. 필요 없는 슬롯은 비워도 된다. 비우면 그 표시만 뜨지 않는다.
5. 1회 표시 프리팹에는 `FeedbackLifetime`(초 > 0)을, 지속 표시(Downed, Invincible)는 0을 둔다. 콜라이더는 넣지 않는다.
6. 유닛을 잇는 일(`UnitLink.Bind`)은 그대로 스폰하는 쪽이 한다. UnitFeedback은 Bind를 듣고 스스로 붙고, 다시 Bind하면 남은 표시를 지운다.
7. 아트가 나오면 슬롯의 프리팹만 바꾼다. 소리는 프리팹에 AudioSource(Play On Awake)를 넣으면 같은 자리에서 난다.
