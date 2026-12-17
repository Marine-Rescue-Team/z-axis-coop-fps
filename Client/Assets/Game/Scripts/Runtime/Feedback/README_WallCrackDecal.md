# 벽 균열 데칼 (뿔 들이받기)

뿔 들이받기로 엠버나 적의 몸이 벽에 부딪히면 그 자리의 벽 표면에 균열을 잠깐 덮어 보였다가 서서히 지운다. 외관은 임시다(#170).

## 구조

- 알림(코드): `EmberKitDriver.ChargeWallHit(유닛, 지점, 면 법선)`. 실제로 벽에 닿은 몸마다 한 번이다. 엠버가 정면 벽에 막혀 돌진이 끝날 때(`ChargeSweep`), 끌려가던 적이 벽에 막힐 때(`ChargeCarry`), 돌진 끝에 밀려 날아가던 적이 벽에 막힐 때(`Knockback`의 막힘 알림). 상자나 다른 유닛에 막힌 것은 알리지 않는다. 지점은 막힘 판정의 캐스트가 닿은 자리를 그 몸의 머리 높이로 맞춘 것이다(`ChargeWallContact`, 아래 `Wall Hit Height`).
- 표시(코드): `EmberKitFeedback`의 `Wall Crack Prefab` 슬롯이 알림마다 그 지점에 프리팹을 띄운다(+Z가 벽 안쪽). `FeedbackDecalFade`가 유지 → 서서히 사라짐 → 꺼짐을 맡는다. 다 사라져 꺼진 것은 다시 쓰고, 동시에 `Wall Crack Max Count`(12)개까지만 둔다(넘으면 가장 오래된 것을 옮긴다).
- 외관(에셋): `Prefabs/Feedback/FB_Charge_WallCrack.prefab`(URP Decal Projector + `FeedbackDecalFade`), `Prefabs/Feedback/Materials/FB_WallCrack_Decal.mat`(셰이더 `Shader Graphs/Decal`), `Prefabs/Feedback/Textures/FB_WallCrack.png`(직접 그린 방사형 균열, 알파 포함. 외부 그림이 아니다).
- 렌더러: `Assets/Settings/PC_Renderer.asset`과 `Mobile_Renderer.asset`에 Decal Renderer Feature가 있어야 보인다(기법 Automatic). 이 기능을 빼면 데칼이 보이지 않는다.

## 외관 바꾸기

- 그림만: `FB_WallCrack_Decal.mat`의 `Base Map`을 새 텍스처(알파가 모양)로 바꾼다. 노멀 맵이 있으면 `Normal Map`에 넣고 `Normal Blend`를 올린다.
- 값(인스펙터, 프리팹 맨 위의 `FeedbackDecalFade`): `Hold Time`(유지, 2초), `Fade Time`(사라지는 시간, 1.5초), `Diameter`(가로·세로, 1.5m), `Opacity`, `Random Roll`(띄울 때마다 무작위로 돌림).
- 높이(인스펙터, `EmberPlayer` 프리팹의 `EmberKitDriver` → `Wall Hit Height`): 부딪힌 몸(엠버든 적이든)의 발에서 그 캡슐 높이의 몇 배 자리에 띄울지, 0(발)~1(머리 꼭대기). 기본 0.89는 머리·뿔 높이다(캡슐 바닥은 발에서 접촉 여유 0.08 위라 엠버 1.8m → 약 1.61m, 배불뚝이 1.6m → 약 1.43m, 키다리 2.0m → 약 1.79m). 앉아 있으면 낮아진 캡슐 기준이다. 그 높이에 벽면이 없으면(낮은 담) 실제로 닿은 자리에 띄운다.
- 번짐(Decal Projector): 투영 상자의 깊이는 `Projection Depth` 0.15m, `Pivot` Z 0.045로 벽 면 앞 3cm부터 면 안쪽 12cm까지만 덮는다. 벽 앞에 붙어 선 유닛의 몸이나 벽 뒤쪽 면에 묻으면 이 두 값을 줄인다. 굽은 면에서 끊기면 늘린다.
- 통째로: 새 프리팹을 만들어 `EmberPlayer` 프리팹의 `EmberKitFeedback` → `Wall Crack Prefab`에 넣는다. 프리팹의 +Z가 벽 안쪽을 본다. 데칼이 아닌 표시(파티클, 메시)여도 된다. 그때는 `FeedbackDecalFade` 대신 `FeedbackLifetime`으로 스스로 사라지게 한다(다시 쓰지 않고 매번 새로 띄운다). 콜라이더는 넣지 않는다.
