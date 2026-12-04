#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Claude Code PreToolUse(Bash) 훅: 위험한 git 명령을 실행 전에 막는다.

막는 것 (근거: docs/process/git-pr.md):
  - git add -A / --all / .      → 경로를 골라서 스테이징한다
  - git commit -a / -am         → 같은 이유
  - --no-verify                 → 검사를 건너뛰지 않는다
  - main으로 push, main에서 push
  - git add와 git commit을 한 명령에 묶기 → 커밋 전 검사가 스테이징을 볼 수 없다
  - git commit: 스테이징한 파일이 규칙 검사(check_rules.py --staged)를 통과해야 한다

끝 코드 2 + stderr = 막고 이유를 에이전트에게 알린다. 그 밖에는 0.
훅이 고장 나도 작업을 막지 않도록, 예상 못 한 오류는 0으로 끝낸다.
"""
import json
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
CHECK = os.path.join(os.path.dirname(HERE), "check_rules.py")


def block(msg: str) -> None:
    sys.stderr.write("[Talehold 훅] " + msg + "\n")
    sys.exit(2)


def main() -> None:
    try:
        sys.stderr.reconfigure(encoding="utf-8")
    except (AttributeError, ValueError):
        pass
    try:
        data = json.loads(sys.stdin.buffer.read().decode("utf-8"))  # Windows 기본 인코딩을 피한다
    except (ValueError, OSError):
        return
    cmd = (data.get("tool_input") or {}).get("command") or ""
    if "git" not in cmd:
        return

    # 따옴표 안(커밋 메시지 등)은 검사하지 않는다.
    bare = re.sub(r"'[^']*'|\"(?:\\.|[^\"\\])*\"", '""', cmd)

    if re.search(r"\bgit\b[^|;&]*\badd\b[^|;&]*(\s-A\b|\s--all\b|\s\.(\s|$))", bare):
        block("`git add -A` / `git add .`는 쓰지 않는다. 에디터가 바꾼 파일이 섞인다. 경로를 골라 스테이징한다.")
    if re.search(r"\bgit\b[^|;&]*\bcommit\b[^|;&]*\s-[a-zA-Z]*a[a-zA-Z]*\b", bare):
        block("`git commit -a`는 쓰지 않는다. 경로를 골라 `git add` 한 뒤 커밋한다.")
    if re.search(r"--no-verify\b", bare):
        block("`--no-verify`로 검사를 건너뛰지 않는다. 검사가 틀렸다면 사용자에게 알린다.")

    is_push = re.search(r"\bgit\b[^|;&]*\bpush\b", bare)
    if is_push:
        if re.search(r"\bpush\b[^|;&]*\s(\S+:)?main(\s|$)", bare):
            block("main으로 직접 push하지 않는다. 작업 브랜치를 올리고 PR을 연다.")
        branch = subprocess.run(
            ["git", "rev-parse", "--abbrev-ref", "HEAD"],
            capture_output=True, text=True, cwd=data.get("cwd") or None,
        ).stdout.strip()
        if branch == "main":
            block("지금 브랜치가 main이다. main에서 push하지 않는다.")

    if re.search(r"\bgit\b[^|;&]*\bcommit\b", bare):
        if re.search(r"\bgit\b[^|;&]*\badd\b", bare):
            block("`git add`와 `git commit`을 한 명령에 묶지 않는다. 먼저 add만 실행하고, 다음 명령으로 commit한다(커밋 전 검사가 스테이징을 봐야 한다).")
        result = subprocess.run(
            [sys.executable, CHECK, "--staged", "--quiet"],
            capture_output=True, text=True, encoding="utf-8", errors="replace",
            cwd=data.get("cwd") or None,
        )
        if result.returncode == 1:
            block("커밋 전 규칙 검사에서 오류가 나왔다. 고친 뒤 다시 커밋한다.\n" + result.stderr.strip())
        if result.stdout.strip():
            sys.stderr.write(result.stdout)  # 경고는 보여 주기만 한다


if __name__ == "__main__":
    try:
        main()
    except SystemExit:
        raise
    except Exception as e:  # 훅 고장으로 작업을 막지 않는다
        sys.stderr.write(f"[Talehold 훅] pre_bash 오류(무시함): {e}\n")
        sys.exit(0)
