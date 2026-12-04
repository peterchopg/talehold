---
name: open-pr
description: Talehold 변경을 커밋하고 PR을 연다. 경로를 골라 스테이징하고, 커밋 전 검사를 돌리고, 저장소 PR 템플릿을 채운다(파이프라인 5단계). 사용자가 커밋·푸시·PR을 요청했을 때만 쓴다. 머지는 하지 않는다.
disable-model-invocation: true
argument-hint: "[PR 제목]"
---

# 커밋과 PR (파이프라인 5단계)

제목: $ARGUMENTS

규칙 전문은 `docs/process/git-pr.md`. **머지는 하지 않는다.** 사용자가 "머지"라고 할 때만 한다.

## 1. 준비

- 브랜치가 `main`이 아닌지 본다. `main`이면 브랜치를 먼저 만든다.
- `/verify`를 아직 돌리지 않았으면 먼저 돌린다. 돌릴 수 없었던 것은 PR에 적는다.
- 파이프라인 7단계 가운데 PR에 함께 넣을 것을 챙긴다: 명세 단계 표의 "구현 날짜·측정값", 11장 갱신, `docs/status/STATUS.md`.

## 2. 스테이징 — 경로를 골라서

```bash
git status --short
git diff --stat
```

- 내가 바꾼 파일만 고른다. **`git add -A`·`git add .`를 쓰지 않는다**(훅이 막는다).
- 새 `.cs`·에셋에는 `.meta`를 함께 넣는다.
- 에디터가 건드렸을 뿐인 `.meta`·재질·장면, `ProjectSettings/`, `Packages/`, `Assets/Settings/`는 넣지 않는다.
- 스테이징한 뒤 `git diff --cached --stat`으로 다시 본다.

## 3. 커밋 — add와 따로

```bash
python Tools/agent/check_rules.py --staged
git commit -m "<종류>: <무엇을 왜> (<명세 단계>)"
```

- `git add`와 `git commit`을 한 명령에 묶지 않는다(커밋 전 훅이 스테이징을 봐야 한다).
- 메시지는 한국어. 끝에 `Co-Authored-By:` 줄(도구가 알려 주는 모델 이름).

## 4. 푸시와 PR

```bash
git push -u origin <브랜치>
gh pr create --base main --title "<제목>" --body-file <본문 파일>
```

- 본문은 `.github/pull_request_template.md`의 칸을 모두 채운다. 임시 폴더에 파일로 써서 `--body-file`로 넘긴다(따옴표·한글 깨짐 방지).
- 다른 PR 위에 쌓았으면 `--base`를 그 브랜치로 하고 본문 첫 줄에 "#N 위에 쌓음"을 적는다.
- **"확인하지 못한 것" 칸을 비우지 않는다.** 없으면 "없음".
- 다른 담당 영역에 영향이 있으면 본문에 적고 그 팀원을 리뷰어로 건다.

## 5. 보고

사용자에게 PR 링크, 테스트 결과 한 줄, 화면·측정, 확인하지 못한 것을 보인다. 그리고 멈춘다.
