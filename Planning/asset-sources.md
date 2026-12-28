# 외부 에셋 목록

이 리포지토리는 공개입니다. 외부에서 가져온 에셋은 **커밋하기 전에** 아래 표에 적습니다. 표에 없는 외부 에셋은 커밋하지 않습니다.

- 재배포를 금지하는 라이선스의 에셋은 무료든 유료든 올리지 않습니다.
- AI 도구로 만든 에셋도 적습니다. 대회 제출 때 사용 도구 신고와 증빙에 그대로 씁니다.
- 직접 만든 에셋은 적지 않아도 됩니다.

| 에셋 (경로) | 종류 | 출처 (주소) | 라이선스 | 재배포 가능 | 만든 도구 | 추가한 사람 | 날짜 |
|---|---|---|---|---|---|---|---|
| `Planning/intro-page/images/*.png` 12장, `Planning/design-doc/`의 같은 그림 | 기획서 도면과 도해 | 기획서 v0.9.5, v0.14 | 팀 제작 | 가능 | Figma | pyc6269 | 2026-12-08 |
| `Planning/intro-page/images/map-concept-*.jpg` 2장, `Planning/design-doc/`의 같은 그림 | 맵 컨셉 일러스트 (임시) | 기획서 v0.9.5 | 팀 제작 (AI 생성) | 가능 | ChatGPT | pyc6269 | 2026-12-08 |
| `Planning/models/ember-rig.fbx` | 엠버 3D 모델과 리깅 (임시, 텍스처와 애니메이션 없음) | Meshy로 생성, Blender에서 리깅 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy, Blender | pyc6269 | 2026-12-09 |
| `Planning/models/ember-mesh.fbx` | 엠버 3D 모델 원본 (리깅 없음, 텍스처 4장 포함) | Meshy로 생성 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-13 |
| `Planning/models/kidari-rig.fbx` | 키다리(일반 적) 3D 모델과 리깅 (임시, T자 자세, 텍스처 없음) | Meshy로 생성, Mixamo 자동 리깅 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0), Adobe Mixamo 이용약관 | 가능 | Meshy, Mixamo | pyc6269 | 2026-12-20 |
| `Planning/models/kidari-mesh.glb` | 키다리(일반 적) 3D 모델 원본 (리깅 없음, 텍스처 3장 포함) | Meshy로 생성 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-20 |
| `Planning/models/toy-soldier-mesh.fbx` | 보스 장난감 병정 3D 모델 원본 (리깅 없음, 텍스처 4장 포함) | Meshy로 생성 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-20 |
| `Planning/models/textures/ember/*.png` 4장 | 엠버 텍스처 (색, 노멀, 거칠기, 금속). ember-rig.fbx에 입히는 용도 | `ember-mesh.fbx`에서 꺼냄 (Meshy로 생성) | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-20 |
| `Planning/models/textures/kidari/*.png` 3장 | 키다리 텍스처 (색, 노멀, 금속·거칠기). kidari-rig.fbx에 입히는 용도 | `kidari-mesh.glb`에서 꺼냄 (Meshy로 생성) | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-20 |
| `Planning/models/toy-soldier-rig.fbx` | 보스 장난감 병정 3D 모델과 리깅 (T자 자세, 뼈 21개, 텍스처 2장 포함: 색, 노멀) | Meshy로 생성과 리깅 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-24 |
| `Planning/models/textures/toy-soldier/*.png` 4장 | 장난감 병정 텍스처 (색, 노멀, 거칠기, 금속). toy-soldier-rig.fbx에 입히는 용도 | `toy-soldier-mesh.fbx`에서 꺼냄 (Meshy로 생성) | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-24 |
| `Planning/models/props/*.fbx` 7개 (crane-platform, wood-box, present-red-box, present-green-box, xmas-tree, ice-pillar, gantry-crane) | 맵 프랍 3D 모델 (크레인 발판, 나무 상자, 빨강·초록 선물 상자, 크리스마스 트리, 얼음 기둥, 갠트리 크레인). 각각 색 텍스처 1장 포함 | Meshy로 생성 (무료 요금제) | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy | pyc6269 | 2026-12-24 |
| `Client/Assets/Game/Art/Characters/Ember/Model/` (모델 1개, 텍스처 2장), `Client/Assets/Game/Art/Characters/Ember/Animations/*.fbx` 17개 | 엠버 3D 모델, 리깅, 애니메이션 (대기, 4방향 이동, 사격, 돌진, 방울 호령, 점프, 낙하, 착지, 앉아서 대기, 앉아서 4방향 이동). 애니메이션 17개를 고친 원본으로 교체(2026-12-20)하고, 왼쪽 이동 2개(서서, 앉아서)는 따로 만든 왼쪽 원본으로 다시 교체(2026-12-23) | Meshy로 모델 생성, Codex와 Blender로 리깅과 애니메이션 제작 | Meshy 이용약관 3.2 (유료 요금제 생성물은 생성한 사람이 소유). 리깅과 애니메이션은 팀 제작 | 가능 | Meshy, Codex, Blender | AnsirH | 2026-12-23 |
| `Client/Assets/Game/Art/Characters/Ember/Animations/Ember_Reload.fbx` | 엠버 3인칭 재장전 애니메이션 (전신 원본에서 상체 층으로 씀). 왼쪽 어깨를 고친 원본으로 교체(2026-12-23). 버린 탄창은 새 모델 없이 무기 모델(`Ember_Rifle.fbx`)의 탄창 부품과 재질을 다시 씀 | Meshy로 모델 생성, Codex와 Blender로 애니메이션 제작 | Meshy 이용약관 3.2 (유료 요금제 생성물은 생성한 사람이 소유). 애니메이션은 팀 제작 | 가능 | Meshy, Codex, Blender | AnsirH | 2026-12-23 |
| `Client/Assets/Game/Art/Weapons/Ember/Model/` (모델 1개, 텍스처 3장) | 엠버 무기 3D 모델 (방울 개조 돌격소총). 게임에 쓰는 크기로 줄이고 원점과 방향을 맞춤, 금속도와 거칠기 텍스처는 한 장으로 합침 | Meshy로 모델 생성, Blender로 크기와 방향 조정 | Meshy 이용약관 3.2 (유료 요금제 생성물은 생성한 사람이 소유) | 가능 | Meshy, Blender | AnsirH | 2026-12-17 |
| `Client/Assets/Mirror/` (Examples, Hosting, Transports/Encryption 제외), `Client/Assets/ScriptTemplates/` (Mirror 스크립트 템플릿) | 네트워크 라이브러리 (코드) | https://github.com/MirrorNetworking/Mirror v96.11.6 | MIT (포함된 kcp2k, Telepathy, SimpleWeb, Mono.Cecil도 MIT 계열) | 가능 | - | tnsgud9 | 2026-12-17 |
| `Client/Assets/Game/Art/Characters/Lanky/Model/` (모델 1개, 텍스처 3장) | 키다리(일반 적) 3D 모델, 리깅, 텍스처. `Planning/models/kidari-rig.fbx`와 `textures/kidari/`에서 가져옴. 텍스처는 게임에 쓰는 크기로 줄이고 금속과 거칠기는 URP 형식 한 장으로 바꿈 | Meshy로 생성, Mixamo 자동 리깅 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0), Adobe Mixamo 이용약관 | 가능 | Meshy, Mixamo, Blender | lhwsam | 2026-12-23 |
| `Client/Assets/Game/Art/Characters/ToySoldier/Model/` (모델 1개, 텍스처 3장) | 장난감 병정(보스 1) 3D 모델, 리깅, 텍스처. `Planning/models/toy-soldier-rig.fbx`와 `textures/toy-soldier/`에서 가져옴. FBX 안에 든 텍스처는 빼고, 금속과 거칠기는 URP 형식 한 장(1024)으로 합침 | Meshy로 생성과 리깅 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy, Blender | lhwsam | 2026-12-24 |
| `Client/Assets/Game/Art/Weapons/Ember/Model/Ember_Rifle.fbx` (#245에서 교체), `Ember_Rifle_Parts_*.png` 2장 | 엠버 무기 수정본: 본체는 그대로, 분리된 탄창·탄창 자리·노리쇠 부품 추가. 부품 색은 16×16 색표 텍스처 두 장으로 옮김 | Meshy로 본체 생성, Codex와 Blender로 부품 추가, Blender로 크기와 방향 조정 | Meshy 이용약관 3.2 (유료 요금제 생성물은 생성한 사람이 소유). 부품은 팀 제작 | 가능 | Meshy, Codex, Blender | AnsirH | 2026-12-18 |
| `Client/Assets/Game/Art/Characters/Ember/FirstPerson/*.fbx` 6개 (모델 1개, 애니메이션 5개) | 엠버 1인칭 팔과 무기 모델, 애니메이션 (대기, 이동, 사격, 재장전, 방울 호령). 팔 아래쪽이 잘려 보이지 않게 고친 모델과 애니메이션으로 교체하고 방울 호령 추가(2026-12-20). 팔 폴리곤을 줄이고 텍스처는 3인칭 몸의 것을 함께 씀 | Meshy로 모델 생성, Codex와 Blender로 리깅과 애니메이션 제작 | Meshy 이용약관 3.2 (유료 요금제 생성물은 생성한 사람이 소유). 리깅과 애니메이션은 팀 제작 | 가능 | Meshy, Codex, Blender | AnsirH | 2026-12-20 |
| `Client/Assets/Game/Art/Shaders/LitDitherFade.shader`, `LitDitherFade.hlsl` | 화면 점으로 서서히 나타나고 사라지는 셰이더. URP 17.3의 `Lit.shader`에서 패스 네 개를 옮기고 사라지는 처리만 바꿈 | Unity Universal RP 패키지 (`com.unity.render-pipelines.universal` 17.3) | Unity Companion License | 가능 (Unity에서 쓰는 용도) | 직접 수정 | AnsirH | 2026-12-18 |
| `Client/Assets/Game/Art/Props/LoadingDock/` (모델 8개, 색 텍스처 7장) | 하역장 맵 프랍 (나무 상자, 선물 상자 2종, 얼음 기둥, 갠트리 크레인의 기둥과 보, 크레인 발판, 크리스마스 트리). `Planning/models/props/`의 7개를 게임에 쓰는 크기로 맞추고 갠트리를 둘로 나눔, 텍스처는 1024로 줄임 | Meshy로 생성 (무료 요금제), Blender로 크기 조정 | Meshy 이용약관 (무료 요금제 생성물은 CC BY 4.0) | 가능 | Meshy, Blender | lhwsam | 2026-12-25 |
