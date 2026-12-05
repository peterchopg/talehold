# 문서 지도

문서는 **무엇을 답하는가**로 나눈다. 같은 내용을 두 곳에 적지 않는다. 겹치면 아래 표의 "원천"이 이긴다.

| 질문 | 원천 | 성격 |
|---|---|---|
| 이 게임은 무엇이고 어떻게 동작해야 하나 | [`spec/`](spec/README.md) | 진실의 원천. 구현보다 먼저 고친다 |
| 아직 정하지 않은 것, 다른 담당에게 하는 제안 | [`spec/11-open-questions.md`](spec/11-open-questions.md) | 결정되면 해당 장을 고치고 "결정됨"으로 옮긴다 |
| 사건·상태·성격 반응의 설계 원본 | [`design/talehold-events.xlsx`](design/) (읽는 법은 spec 18) | 사건을 바꾸면 코드보다 먼저 고친다 |
| 어떻게 일하나 (단계·검증·Git·분담) | [`process/`](process/) | 절차. 드물게 바뀐다 |
| 지금 어디까지 왔고 다음은 무엇인가 | [`status/STATUS.md`](status/STATUS.md) | 살아 있는 문서. 세션을 마칠 때 갱신한다 |
| 생활 v2에서 무엇이 구현되어 들어갔나 | [`status/v2-summary.md`](status/v2-summary.md) | 2026-12-06에 `v2`를 닫으며 쓴 정리. 들어간 것 · 반쯤 된 것 · 하지 않은 것 |
| 늘 지킬 규칙과 길잡이 | [`../CLAUDE.md`](../CLAUDE.md) | 모든 세션이 읽는다. 짧게 유지한다 |
| 파일 영역별 세부 규칙 | [`../.claude/rules/`](../.claude/rules/) | 해당 파일을 열 때 자동으로 붙는다 |
| 에셋을 어떻게 만들었고 무엇을 시험했나 | [`art/`](art/) | 기록과 시험 보고. 출처는 `art/asset-sources.csv` |
| 예전 인계 문서 | [`handoff/`](handoff/README.md) | 보관. 새 규칙을 여기에 적지 않는다 |

## process/ 목록

| 문서 | 내용 |
|---|---|
| [`pipeline.md`](process/pipeline.md) | 작업 단계 여덟 개와 넘어가는 조건, 작업 유형별 경로 |
| [`spec-guide.md`](process/spec-guide.md) | 명세를 쓰고 고치는 법, 장 틀 |
| [`testing.md`](process/testing.md) | 규칙 검사, EditMode, 골든 시드, 헤드리스 측정, 화면 캡처 |
| [`git-pr.md`](process/git-pr.md) | 브랜치, 커밋, PR, 머지, 커밋하지 않는 것 |
| [`ownership.md`](process/ownership.md) | 팀 분담과 영역 경계, 제안 경로 |
| [`agent-ops.md`](process/agent-ops.md) | 세션 시작·마무리, 서브에이전트, 워크트리, 작업 지시서 |
| [`art-pipeline.md`](process/art-pipeline.md) | 에셋 제작 절차, 비용·출처 규칙 |
| [`templates/`](process/templates/) | 명세 장 틀, 작업 지시서 틀 |

## 문서를 고칠 때

- 규칙을 더할 곳을 고른다: 늘 지킬 것 → `CLAUDE.md`(짧게), 특정 폴더에서만 → `.claude/rules/`, 절차 → `process/`, 게임 규칙 → `spec/`.
- **변하는 값**(테스트 수, 골든 해시, 측정값, 다음 할 일, 기준 커밋)은 `status/STATUS.md`에만 적는다. 규칙 문서에 적으면 금방 틀린 말이 된다.
- 기계가 잡을 수 있는 규칙은 문서보다 `Tools/agent/check_rules.py`에 넣는다.
