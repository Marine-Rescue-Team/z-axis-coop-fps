# Client

Unity 프로젝트입니다. 이 폴더(`Client/`)가 프로젝트 루트입니다.

- Unity 버전: **6000.3.29f1 (Unity 6.3 LTS)**. 팀 전원이 같은 버전을 씁니다.
- 렌더 파이프라인: URP (Universal 3D 템플릿)
- 입력: Input System 전용 (예전 Input Manager는 꺼져 있습니다)

## 여는 방법

1. Unity Hub에서 6000.3.29f1을 설치합니다.
2. Unity Hub의 `Add` → `Add project from disk`에서 이 `Client/` 폴더를 고릅니다.
3. 처음 열 때는 `Library/`를 새로 만드느라 몇 분 걸립니다.

Unity CLI를 쓴다면 `unity install 6000.3.29f1` 뒤에 이 폴더에서 `unity open .`으로 엽니다.

## 들어 있는 패키지

템플릿 기본 패키지 외에 눈여겨볼 것만 적습니다. 전체 목록은 `Packages/manifest.json`에 있습니다.

| 패키지 | 용도 |
|---|---|
| Input System | 입력 처리 |
| AI Navigation | 길찾기 (NavMesh) |
| Cinemachine | 카메라 |
| Pipeline (`com.unity.pipeline`) | Unity CLI로 열려 있는 에디터를 다루기 위한 패키지 |

패키지를 추가하거나 뺄 때는 `manifest.json`을 직접 고치지 말고 Package Manager를 씁니다.

## 지킬 것

- `.meta` 파일은 반드시 함께 커밋합니다.
- `Library/`, `Temp/`, `Logs/`, `UserSettings/`는 `.gitignore`로 제외되어 있습니다. 올리지 않습니다.
- 에디터 설정은 Asset Serialization이 Force Text, Meta 파일이 Visible 상태여야 합니다. 바꾸지 않습니다.

## 폴더 규칙

`Assets/Game/` 아래에 무엇을 어디에 두는지의 규칙입니다. 새로 만드는 것은 이 규칙을 따릅니다.

### `Assets/` 바로 아래

- `Game/`: 우리가 만든 것은 모두 여기에 둡니다.
- `Settings/`: URP 설정 에셋 (템플릿이 만든 자리 그대로).
- 외부 패키지가 스스로 만드는 폴더 (예: `Mirror/`, Mirror가 넣는 `ScriptTemplates/`).
- 그 밖의 것은 두지 않습니다.

### `Assets/Game/` 아래

| 폴더 | 두는 것 |
|---|---|
| `Scripts/` | 코드 전부. 다른 폴더에는 코드를 두지 않습니다 |
| `Tests/` | 테스트 전부 (`EditMode/`, `PlayMode/`) |
| `Scenes/` | 씬과, 그 씬에서만 쓰는 에셋 |
| `Prefabs/` | 게임에 들어가는 프리팹. 종류별 폴더 (`Heroes`, `Enemies`, `Weapons`, `Crates`, `Maps`, `Feedback`, `UI`, `Net`) |
| `Data/` | 게임에 들어가는 데이터 에셋. 종류별 폴더 (`Heroes`, `Enemies`, `Attacks`, `Waves`, `Crates`, `Maps`) |
| `Art/` | 밖에서 가져온 원본: 모델, 텍스처, 애니메이션, 셰이더. 대상별 폴더 (`Characters/<이름>`, `Weapons/<이름>`, `Props/<맵 이름>`, `Shaders`) |
| `Input/` | 입력 액션 에셋 |

- 플레이어 캐릭터의 프리팹과 데이터 폴더 이름은 `Heroes`입니다. `Art/Characters`는 플레이어와 적을 가리지 않고 캐릭터 모델을 두는 자리입니다.

### 코드 (`Scripts/`)

- `Scripts/` 바로 아래 폴더 하나가 어셈블리 하나입니다. 폴더 이름은 어셈블리 이름에서 `Game.`을 뗀 것입니다. 예: `Game.Hud` → `Scripts/Hud/`.
- 어셈블리는 한쪽으로만 참조합니다. 뒤의 것이 앞의 것을 참조하고, 거꾸로는 참조하지 않습니다.

  `Core`(Unity 엔진을 쓰지 않음) ← `Data` ← `Runtime` ← 기능 어셈블리(`Enemies`, `Hud`, `MatchFlow`, `Waves`, `MatchScene` 등) ← `Dev` ← `Editor`

- 어셈블리 안에서는 역할별 하위 폴더를 둘 수 있습니다. 예: `Runtime/Views/`, `Runtime/Feedback/`.
- 에디터 도구는 `Scripts/Editor/<도구>/`에 도구마다 어셈블리 하나로 둡니다. 예외로 서버 빌드 도구는 서버 코드와 함께 `Scripts/Server/Editor/`에 둡니다.
- 개발 씬 전용 코드는 `Scripts/Dev/<씬 이름>/`에 씬마다 어셈블리 하나(`Game.Dev.<씬 이름>`)로 둡니다. 씬 폴더에는 코드를 두지 않습니다.

### 테스트 (`Tests/`)

- `Tests/EditMode/<어셈블리>/`에 둡니다. 폴더 이름은 `Scripts/`의 폴더 이름과 같습니다. 예: `Scripts/Hud/`의 테스트는 `Tests/EditMode/Hud/`.
- PlayMode 테스트는 `Tests/PlayMode/`에 둡니다.

### 씬 (`Scenes/`)

- 게임에 들어가는 씬은 `Scenes/<씬 이름>/`에 둡니다. 예: `Scenes/Match/`.
- 개발 씬은 모두 `Scenes/Dev/<씬 이름>/`에 자기 폴더를 가집니다.
- 그 씬에서만 쓰는 에셋(재질, 시험용 라운드 데이터)은 그 씬 폴더에 둡니다. 두 곳 이상에서 쓰거나 게임에 들어가면 `Prefabs/`, `Data/`, `Art/`로 옮깁니다.

### 재질

재질은 그것을 입는 것 옆의 `Materials/` 폴더에 둡니다.

- 가져온 모델의 재질: `Art/<대상>/Materials/`
- 도형으로 만든 프리팹의 재질: `Prefabs/<종류>/Materials/`
- 씬에서만 쓰는 재질: 그 씬 폴더
