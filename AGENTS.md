# AGENTS.md

Codex 등 `AGENTS.md`를 읽는 도구를 위한 입구다. 규칙을 두 곳에 두면 어긋나므로 **여기에는 규칙을 적지 않는다.**

작업을 시작하기 전에 아래를 순서대로 읽는다.

1. [`CLAUDE.md`](CLAUDE.md) — 판단 기준, 불변 규칙, 무엇을 할 때 무엇을 읽는지. **이 문서의 규칙은 어떤 도구를 쓰든 그대로 적용된다.**
2. [`docs/status/STATUS.md`](docs/status/STATUS.md) — 지금 상태와 다음 할 일.
3. [`docs/process/pipeline.md`](docs/process/pipeline.md) — 작업 단계와 넘어가는 조건.

Claude Code가 자동으로 해 주는 것을 다른 도구에서는 손으로 한다.

| Claude Code에서 자동인 것 | 다른 도구에서 할 일 |
|---|---|
| 파일을 열 때 `.claude/rules/*.md`가 붙는다 | 고칠 영역의 규칙 파일을 직접 읽는다(Sim → `sim.md`, View → `view.md`, 데이터 → `data.md`, 테스트 → `tests.md`, 명세 → `spec.md`, 에셋 → `art.md`) |
| 편집 직후·커밋 직전에 훅이 규칙을 검사한다 | 커밋 전에 `python Tools/agent/check_rules.py --staged`를 직접 돌린다 |
| `/start-task` 등 스킬 | `.claude/skills/*/SKILL.md`를 절차서로 읽고 따른다 |
