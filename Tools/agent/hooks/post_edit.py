#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Claude Code PostToolUse(Edit|Write) 훅: 방금 고친 파일을 바로 검사한다.

- Assets/Talehold/Sim, Data 의 .cs → 금지 API (UnityEngine, System.Random, DateTime.Now 등)
- Assets/StreamingAssets/Data 의 .json → JSON 문법

오류가 있으면 끝 코드 2 + stderr로 에이전트에게 알린다(파일은 이미 바뀌었으니 바로 고치게 한다).
.meta 짝은 여기서 보지 않는다(새 파일은 Unity가 아직 .meta를 만들지 않았다). 커밋 전 검사가 본다.
"""
import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))  # 저장소 루트
CHECK = os.path.join(os.path.dirname(HERE), "check_rules.py")


def main() -> None:
    try:
        sys.stderr.reconfigure(encoding="utf-8")
    except (AttributeError, ValueError):
        pass
    try:
        data = json.loads(sys.stdin.buffer.read().decode("utf-8"))  # Windows 기본 인코딩을 피한다
    except (ValueError, OSError):
        return
    path = (data.get("tool_input") or {}).get("file_path") or ""
    if not path:
        return
    full = os.path.abspath(path)
    try:
        rel = os.path.relpath(full, ROOT).replace("\\", "/")
    except ValueError:  # 다른 드라이브
        return
    if rel.startswith(".."):
        return
    watched = (
        (rel.endswith(".cs") and rel.startswith(("Assets/Talehold/Sim/", "Assets/Talehold/Data/")))
        or (rel.endswith(".json") and rel.startswith("Assets/StreamingAssets/Data/"))
    )
    if not watched:
        return
    result = subprocess.run(
        [sys.executable, CHECK, "--no-meta", "--quiet", rel],
        capture_output=True, text=True, encoding="utf-8", errors="replace", cwd=ROOT,
    )
    if result.returncode == 1:
        sys.stderr.write("[Talehold 훅] 방금 고친 파일이 규칙을 어긴다. 지금 고친다.\n" + result.stderr)
        sys.exit(2)


if __name__ == "__main__":
    try:
        main()
    except SystemExit:
        raise
    except Exception as e:
        sys.stderr.write(f"[Talehold 훅] post_edit 오류(무시함): {e}\n")
        sys.exit(0)
