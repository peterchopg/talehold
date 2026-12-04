# Git과 PR

## 브랜치

- `main`에 직접 커밋하지 않는다. `main`은 늘 EditMode 전체 통과 + 골든 해시가 의도대로인 상태다.
- 접두어 + 짧은 영어 이름: `feat/` 기능 · `fix/` 버그 · `docs/` 문서 · `art/` 에셋 · `data/` 데이터·콘텐츠.
- 최신 `origin/main`에서 딴다: `git fetch origin && git switch -c feat/이름 origin/main`.
- 한 브랜치 = 한 PR = 한 단계. 이어지는 단계는 앞 브랜치 위에 쌓아도 된다(아래 "겹쳐 쌓은 PR").

## 커밋

- **경로를 골라서 스테이징한다.** `git add -A`·`git add .`·`git commit -a`를 쓰지 않는다. Unity 에디터가 건드린 파일이 섞인다.
- `git add`와 `git commit`은 따로 실행한다. 커밋 전 검사가 스테이징을 봐야 한다.
- 새 `.cs`·`.asmdef`·에셋의 `.meta`를 함께 커밋한다. 바이너리(PNG·FBX·오디오 등)는 Git LFS가 맡는다(`.gitattributes`).
- 메시지: `종류: 무엇을 왜` 한 줄(한국어), 필요하면 빈 줄 뒤 본문. 명세 단계가 있으면 괄호로 적는다.
  ```
  feat: 시설 열림 판정 — 마을 안의 근거로 잠긴 시설이 열린다 (23.10 단계 3)
  ```
- AI가 쓴 커밋은 끝에 `Co-Authored-By:` 줄을 붙인다(쓰는 도구가 알려 주는 모델 이름 그대로).

### 커밋하지 않는 것

커밋 전 검사(`check_rules.py --staged`)가 막거나 경고한다.

| 경로 | 이유 |
|---|---|
| `ProjectSettings/*` | 에디터가 사람마다 다르게 쓴다. **예외**: 빌드 장면 목록을 바꿀 때 `EditorBuildSettings.asset`만 |
| `Packages/*` | 패키지 변경은 사용자 승인 뒤 따로 한다 |
| `Assets/Settings/*` | 렌더 설정. 에디터가 다시 쓴다 |
| `.codex/`, `.claude/settings.local.json`, `.claude/worktrees/` | 개인 설정·작업 폴더 |
| `_parked*/` | 치워 둔 작업 |
| `TestResults*.xml`, `unity_test.log`, `Temp*DiagTests.cs` | 결과물·임시 진단 |
| 에디터가 다시 썼을 뿐인 `.meta`·재질·`Main3D.unity`·`Resident.controller`·`Terrain_first_winter.asset` | 줄바꿈·직렬화 차이뿐인 변경. `git diff`로 의도한 변경인지 본 뒤에만 |

작업본에 "수정됨"으로 떠 있는 `.meta`가 많아도 놀라지 않는다. 에디터가 건드린 것이다. 내가 바꾼 파일만 고른다.

## PR

- 제목은 커밋 첫 줄과 같은 형식.
- 본문은 `.github/pull_request_template.md`를 채운다(GitHub이 자동으로 넣는다). 비울 칸은 지우지 말고 "해당 없음"이라고 적는다.
- **확인하지 못한 것**을 반드시 적는다(예: "밭 옮기기는 테스트로만 확인했고 화면에서는 보지 않았다").
- AI가 연 PR은 끝에 생성 도구 표시 줄을 둔다.
- 리뷰는 선택이다. **테스트 통과는 필수다.**
- 다른 담당 영역을 건드렸다면 그 팀원을 리뷰어로 건다(`ownership.md`).

### 겹쳐 쌓은 PR

앞 PR 위에 다음 PR을 쌓았을 때(#249 ← #250 ← #251처럼):
1. 앞 PR을 머지하기 **전에** 다음 PR의 base를 `main`으로 바꾼다: `gh pr edit <다음> --base main`.
2. 그 다음 앞 PR을 머지한다. 순서를 바꾸면 앞 브랜치가 지워질 때 뒤 PR이 닫힌다.
3. 뒤 PR에서 `main`을 받아 충돌을 푼다.

## 머지

- **사용자가 "머지"라고 할 때만** 한다. 테스트가 통과했다는 이유로 스스로 머지하지 않는다.
- 방식은 지금까지처럼 머지 커밋(`gh pr merge <번호> --merge`)을 기본으로 한다.
- 머지 뒤: `git switch main && git pull`. 사용자가 에디터에서 `Main3D`로 바로 확인할 수 있어야 한다. 로컬 반영과 GitHub 반영 여부를 함께 보고한다.
- 작업본에 커밋하지 않은 변경이 있으면 `pull` 전에 사용자에게 알린다. 마음대로 버리거나 stash하지 않는다.

## 충돌 줄이기 (08 8.13)

- 장면(`Main3D.unity`)과 큰 프리팹은 한 번에 한 사람만 고친다. 기능은 되도록 별도 프리팹·코드로 만들고 장면에는 끼우기만 한다.
- 데이터 JSON은 기능별 파일로 나눠 같은 파일을 동시에 고치지 않게 한다. `strings/ko.json`처럼 모두가 고치는 파일은 끝에 덧붙이기보다 관련 키 옆에 넣어 충돌 범위를 줄인다.
- 오래 가는 브랜치는 자주 `main`을 받는다.

## 되돌리기 어려운 일

아래는 사용자가 분명히 시킨 경우에만 한다.
- `git push --force`, `git reset --hard`, 브랜치·워크트리 삭제, 커밋하지 않은 변경 버리기.
- `git stash`는 워크트리끼리 공유된다. 그냥 `git stash`/`pop`을 쓰지 않는다. 치워 둘 일이 있으면 임시 커밋을 쓴다.
