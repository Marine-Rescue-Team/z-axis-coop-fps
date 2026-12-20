# 작업 규칙 (AI 에이전트용)

이 리포지토리에서 일하는 모든 AI 에이전트(Claude, Codex)가 따르는 규칙입니다.
사람이 읽는 설명은 `Planning/workflow/index.html`에 있습니다. 두 문서의 내용은 같아야 합니다.

## 0. 작업 전에 읽을 것

- 관련 티켓과 PR: `gh issue list --state all --search "<키워드>"`, `gh pr list --state all --search "<키워드>"`
- 기획: `Planning/02-game-design.md`
- 지금 마일스톤과 통과 기준: `gh api repos/{owner}/{repo}/milestones` 또는 `Planning/milestones.yml`
- 다른 사람의 티켓과 PR은 내 작업의 참고 자료입니다. 겹치는 작업이 있으면 새로 만들지 말고 그 티켓에 댓글을 답니다.

## 1. 티켓 없이는 작업하지 않는다

- 코드를 고치기 전에 티켓(GitHub 이슈)을 만듭니다. 한 줄짜리 수정도 같습니다.
- 마일스톤의 **필수 작업 티켓**은 마일스톤을 시작할 때 만들어 둡니다. 필수 작업은 통과 기준을 채우려면 반드시 끝나야 하는 작업입니다. `필수` 라벨과 담당자를 붙입니다.
- 그 밖의 작업 티켓은 작업자가 직접 만듭니다. `필수` 라벨은 붙이지 않습니다.
- `Planning/03-wbs-draft.md`는 아직 시작하지 않은 마일스톤의 참고용 밑그림입니다.
- 티켓에는 마일스톤을 붙이고, 본문에 네 가지를 적습니다.
  - 만들 것
  - 완료 조건
  - 고치는 폴더
  - 관련 티켓 번호
- 필수 작업 티켓은 네 가지에 더해 채우는 통과 기준을 적습니다. `milestones.yml`의 마일스톤 id와 기준 순서로 적습니다. 예: `M1-2`

```
gh issue create --title "<제목>" --milestone "<마일스톤 제목>" --body "만들 것: ...
완료 조건: ...
폴더: Client/
관련 티켓: 없음"
```

필수 작업 티켓:

```
gh issue create --title "<제목>" --milestone "<마일스톤 제목>" --label 필수 --assignee <아이디> --body "만들 것: ...
완료 조건: ...
폴더: Client/
관련 티켓: 없음
채우는 통과 기준: M1-2"
```

- 내 필수 작업 보기: `gh issue list --milestone "<마일스톤 제목>" --label 필수 --assignee @me`

- `[M0] 마일스톤 종료` 같은 종료 티켓은 자동으로 만들어집니다. 직접 만들지 않습니다.

## 2. 브랜치

- `main`: 마일스톤을 통과한 버전만. 직접 커밋 금지.
- `dev`: 모든 작업이 모이는 기본 브랜치. 직접 커밋 금지, PR로만 합칩니다.
- 작업 브랜치: 티켓 1개 = 브랜치 1개 = PR 1개. 이름은 `feature/<티켓번호>-<영문-설명>`.

```
git fetch origin
git switch -c feature/12-player-move origin/dev
```

## 3. 커밋과 PR

- 커밋 메시지는 `[#<티켓번호>] <한 일>` 형식으로 씁니다. 예: `[#12] 플레이어 이동 추가`
- PR은 `dev`를 대상으로 올립니다. 제목은 `[#<티켓번호>] <제목>`, 본문에는 `Refs #<티켓번호>`를 적습니다.
- `Closes`, `Fixes`, `Resolves`는 쓰지 않습니다. 합쳐지는 순간 티켓이 자동으로 닫혀서, 확인 내용을 남기는 댓글 없이 닫히기 때문입니다.
- PR을 올리기 전에 작업 브랜치에서 실행해 티켓의 완료 조건을 확인하고, 확인한 내용을 PR 본문에 적습니다.

```
git add <고친 폴더>
git commit -m "[#12] 플레이어 이동 추가"
git push -u origin feature/12-player-move
gh pr create --base dev --title "[#12] 플레이어 이동" --body "Refs #12
확인: 에디터에서 실행해 빈 맵에서 걷고 둘러봄"
```

- PR 규칙 검사(`.github/workflows/pr-rules.yml`)가 브랜치 이름, 제목, 본문, 승인을 확인합니다. 실패하면 메시지를 읽고 고칩니다.

## 4. 폴더 담당

| 폴더 | 담당 |
|---|---|
| `Client/` | 클라 1, 클라 2 |
| `Server/` | 서버 |
| `Shared/` | 클라 1, 클라 2, 서버 |
| `Planning/` | 기획 |

- 예외: `Planning/milestones.yml`과 `Planning/workflow/`는 일정과 작업 규칙이라 클라 1과 기획이 함께 담당합니다. `Planning/`의 나머지는 기획만 담당합니다.
- `Shared/`에는 클라와 서버가 함께 쓰는 형식(요청·응답 형식, 방 코드 규칙, 프로토콜 버전)이 들어 있습니다. 고치면 클라와 서버가 함께 바뀌므로, 고친 PR에서는 다른 쪽 담당을 `@아이디`로 불러 알립니다.
- 실제 아이디는 `.github/CODEOWNERS`에 있습니다. 요청 티켓의 담당자 지정과 `@` 호출에 이 아이디를 씁니다.
- 내 담당 폴더를 고친 PR은 승인 없이 합칩니다.
- 남의 폴더를 고친 PR은 그 폴더 담당의 승인이 있어야 합쳐집니다.
- 남의 폴더를 고친 PR을 올리면 GitHub이 `.github/CODEOWNERS`를 보고 그 폴더 담당을 리뷰어로 자동 지정해 승인을 요청합니다. 리뷰어를 따로 지정하지 않습니다.
- 남의 폴더에서 필요한 일은 직접 고치지 말고 요청 티켓을 만듭니다. 요청받는 사람을 담당자로 지정하고 본문에서 `@아이디`로 부릅니다. 그래야 알림이 갑니다.

```
gh issue create --title "<요청 제목>" --assignee <아이디> --body "@<아이디> 요청: ...
완료 조건: ...
폴더: Server/
관련 티켓: #12"
```

## 5. 티켓 상태와 완료

보드는 조직의 GitHub Projects 1번입니다: https://github.com/orgs/Marine-Rescue-Team/projects/1
칸(Status)은 `Todo` → `In Progress` → `Done`입니다. 보드에 `Verify on dev` 칸이 남아 있어도 쓰지 않습니다.

1. 티켓을 만들면 자동으로 보드에 들어와 `Todo`
2. 작업을 시작하면 `In Progress`
3. PR을 올리기 전에 작업 브랜치에서 실행해 완료 조건을 확인합니다. 확인한 내용은 PR 본문에 적습니다.
4. PR이 dev에 합쳐지면 PR을 올린 사람이 티켓을 닫습니다. 닫을 때 무엇을 어떻게 확인했는지 댓글로 남깁니다. 닫으면 보드에서 `Done`이 됩니다.

```
gh issue close 12 --comment "확인: 에디터에서 실행해 빈 맵에서 걷고 둘러봄 (PR #13)"
```

- 확인에서 문제가 나오면 PR을 올리지 않고 작업 브랜치에서 고칩니다.
- 합친 뒤 dev에서 문제가 나오면 티켓을 다시 열고 `In Progress`로 되돌려 고칩니다.
- 다른 사람의 작업과 dev에서 합쳐져서 생기는 문제는 마일스톤을 끝낼 때 통과 기준을 확인하며 봅니다(6절).
- 사람의 확인 없이 티켓을 닫지 않습니다.
- 카드를 `Done` 칸으로 옮기면 티켓이 닫힙니다. dev에 합쳐지지 않았거나 확인 내용을 댓글로 남기지 않은 티켓은 `Done`으로 옮기지 않습니다. 잘못 닫았다면 다시 열고 칸을 되돌립니다.

칸을 옮기는 명령 (`gh auth refresh -s project`로 권한을 한 번 추가해야 합니다):

```
gh project field-list 1 --owner Marine-Rescue-Team --format json   # Status 필드 id와 칸별 option id
gh project item-list 1 --owner Marine-Rescue-Team --format json    # 티켓의 item id
gh project item-edit --project-id <프로젝트 id> --id <item id> \
  --field-id <Status 필드 id> --single-select-option-id <칸 option id>
```

프로젝트 id는 `gh project view 1 --owner Marine-Rescue-Team --format json`에서 얻습니다.

## 6. 마일스톤

- 일정과 통과 기준의 정본은 `Planning/milestones.yml`입니다. GitHub 마일스톤 화면은 여기서 자동으로 만들어지므로 직접 고치지 않습니다.
- 통과 기준에는 그 마일스톤에서 하는 작업을 모두 적습니다. 작업 묶음 단위로 큼직하게 적고, 세세하게 적지 않으면 확인할 수 없는 것만 세세하게 적습니다.
- 마일스톤을 끝낼 때: 통과 기준 확인(여러 작업이 합쳐진 dev에서) → 남은 티켓 정리 → `dev` → `main` PR(각 폴더 담당 승인) → `main`에 태그(`m0`, `m1`…) → 종료 티켓과 마일스톤 닫기.

## 7. 외부 에셋

- 이 리포지토리는 공개입니다.
- 외부에서 가져온 에셋(모델, 텍스처, 소리, 글꼴, 코드)은 출처와 라이선스를 확인해 `Planning/asset-sources.md`에 기록한 뒤에만 커밋합니다.
- 재배포를 금지하는 라이선스의 에셋은 무료든 유료든 커밋하지 않습니다.
- 다른 게임의 캐릭터, 이름, 로고, 외형은 쓰지 않습니다. 대회 규정상 실격 사유입니다.
- `Client/` 아래의 큰 바이너리 에셋(모델, 텍스처, 소리, 글꼴, 영상)은 Git LFS로 관리합니다. 대상 확장자는 `.gitattributes`에 있습니다.
  - 리포지토리를 받은 PC마다 한 번 `git lfs install`을 실행합니다. 실행하지 않으면 에셋이 작은 포인터 파일로만 받아져 Unity에서 깨져 보입니다. 이미 받은 뒤라면 `git lfs install` 다음에 `git lfs pull`을 실행합니다.
  - 새 확장자의 큰 파일을 올릴 때는 `.gitattributes`에 먼저 등록합니다.
  - LFS 무료 한도는 저장 10GB, 전송 월 10GB입니다. 에셋은 게임에 쓰는 크기로 줄여서 올리고(텍스처는 임포트 최대 크기 이하, 모델은 필요한 폴리곤 수), 원본과 작업 파일은 리포지토리 밖에 보관합니다.

## 8. 규칙을 바꿀 때

이 파일과 `Planning/workflow/index.html`을 함께 고치는 PR을 올립니다. 대화로만 규칙을 바꾸지 않습니다.
