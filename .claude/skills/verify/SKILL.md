---
name: verify
description: Talehold 변경을 검증한다. 바꾼 파일을 보고 필요한 검증(규칙 검사, EditMode 테스트, 골든 시드, 헤드리스 측정, 화면 확인)을 골라 돌리고 결과를 보고한다(파이프라인 4단계). 구현을 마쳤거나 PR을 열기 전에 쓴다.
argument-hint: "[quick | full | headless]"
---

# 검증 (파이프라인 4단계)

범위: $ARGUMENTS (비어 있으면 바꾼 것에 맞춰 고른다)

방법 전문은 `docs/process/testing.md`. 무엇을 돌릴지는 `docs/process/pipeline.md` 4단계 표.

## 1. 바꾼 것 파악

```bash
git diff --stat origin/main...HEAD
git status -sb
```

파일을 영역으로 나눈다: Sim·Data 코드 / 데이터 JSON / View / 테스트 / 에셋 / 문서.

## 2. 규칙 검사 (언제나)

```bash
python Tools/agent/check_rules.py
```

오류가 있으면 고치고 다시 돌린다.

## 3. EditMode (`.cs`나 데이터 JSON을 바꿨으면)

먼저 Unity 에디터가 이 폴더를 열고 있는지 본다(`Temp/UnityLockfile`). 열려 있으면 사용자에게 닫아 달라고 하거나 다른 워크트리에서 돌린다.

```bash
python Tools/agent/unity.py test
```

- 6~8분 걸린다. **백그라운드로 돌리고** 그동안 다른 확인을 한다.
- `quick`이면 관련 테스트만: `python Tools/agent/unity.py test --filter <이름>`. 다만 PR 전에는 전체를 한 번 돌린다.
- 실패가 있으면 이번 변경 때문인지 가른다. 골든 시드가 실패했으면 `testing.md` 3절대로 의도한 변화인지 먼저 판단한다. **통과시키려고 해시만 바꾸지 않는다.**

## 4. 헤드리스 (균형에 닿는 규칙·수치·봇을 바꿨으면, 또는 `headless`)

```bash
python Tools/agent/unity.py headless --seeds 4 --days 7                # 방향 확인
python Tools/agent/unity.py headless --seeds 20 --days 30 --bot basic  # 백그라운드
```

바꾸기 전 값이 필요하다. `docs/status/STATUS.md`나 명세 단계 표의 최근 측정을 쓰거나, 같은 조건으로 `origin/main`에서 한 번 잰다. 전·후를 표로 만든다.

## 5. 화면 (View·UI·3D·에셋을 바꿨으면)

에디터에서 직접 보거나 배치 캡처를 찍는다(`testing.md` 5절). **캡처 전에 세이브를 백업하고 끝나면 되돌린다.** 에디터를 열 수 없으면 "화면에서는 보지 못함"으로 적는다.

## 6. 보고

아래 형식으로, 숫자와 함께.

- **규칙 검사**: 오류 n, 경고 n
- **EditMode**: N/M 통과 (실패 x, 건너뜀 y) — 실패 목록과 원인
- **골든 해시**: 바뀌지 않음 / 시드별 옛 값 → 새 값, 이유
- **헤드리스**: 조건, 전·후 표, 목표 범위와 비교
- **화면**: 본 것
- **확인하지 못한 것**: 돌리지 못한 검증과 이유

돌리지 않은 것을 통과했다고 쓰지 않는다. 측정이 나빠졌으면 숨기지 않고 어떻게 할지 묻는다.
