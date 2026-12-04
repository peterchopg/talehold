# 새 세션 시작 프롬프트

> Claude Code는 `CLAUDE.md`와 상태 문서를 자동으로 읽는다. 그래서 "이어서 하자"와 할 일만 말해도 된다.
> 아래는 자동으로 읽지 않는 도구(Codex 등)나 새 팀원의 에이전트에게 첫 메시지로 붙여 넣는 글이다.

```
Talehold 작업을 이어서 하자.

먼저 읽을 것 (이 순서로):
1. CLAUDE.md — 판단 기준, 불변 규칙, 무엇을 할 때 무엇을 읽는지
2. docs/status/STATUS.md — 지금 상태, 열린 PR, 다음 할 일
3. docs/process/pipeline.md — 작업 단계와 넘어가는 조건

그 다음:
- git status -sb, git log --oneline -3, gh pr list 로 상태를 직접 확인한다.
- STATUS의 "다음 할 일"을 짧게 되짚고, 무엇부터 할지 물어본다.

지킬 것:
- 모든 답변·메모·PR·주석은 한국어로.
- 명세(docs/spec)를 먼저 고치고 구현한다. 사건은 엑셀(docs/design/talehold-events.xlsx)이 먼저다.
- 큰 일은 단계로 쪼개 제안하고, 단계가 끝나면 측정이나 캡처를 보여 준다.
- 머지는 내가 "머지"라고 할 때만.
- 전투(06)와 캠페인(14)은 다른 팀원 몫이다. 직접 고치지 말고 docs/spec/11-open-questions.md에 제안만.
- 커밋 전에 python Tools/agent/check_rules.py --staged 를 돌린다.
```
