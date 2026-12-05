#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Talehold 규칙 검사기.

CLAUDE.md와 docs/process/의 규칙 가운데 기계가 잡을 수 있는 것만 검사한다.
Unity 없이 몇 초 안에 끝난다. 통과해도 EditMode 테스트를 대신하지 않는다.

쓰는 법 (저장소 루트에서):
    python Tools/agent/check_rules.py            # 브랜치에서 바꾼 파일 (main 대비 + 작업 중)
    python Tools/agent/check_rules.py --staged   # 스테이징한 파일 + 커밋 전 검사
    python Tools/agent/check_rules.py --all      # 저장소 전체
    python Tools/agent/check_rules.py 파일...     # 지정한 파일만

--all이거나 검사할 파일에 사건 묶음(docs/design/events/)·gen_ 파일이 있으면
docs/design/tools/build_events.py --check와 같은 검사(18.6)도 돌린다.

끝 코드: 0 = 오류 없음(경고는 있을 수 있음), 1 = 오류 있음.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

SIM_DIR = "Assets/Talehold/Sim/"
DATA_DIR = "Assets/Talehold/Data/"
JSON_DIR = "Assets/StreamingAssets/Data/"

# (정규식, 설명, 근거) — 주석과 문자열을 지운 코드에만 적용한다.
SIM_BANNED = [
    (r"\bUnityEngine\b", "Sim은 UnityEngine을 참조하지 않는다", "CLAUDE.md 불변 규칙 1"),
    (r"\bUnityEditor\b", "Sim은 UnityEditor를 참조하지 않는다", "CLAUDE.md 불변 규칙 1"),
    (r"\bNewtonsoft\b", "Sim은 Newtonsoft를 모른다. JSON은 Talehold.Data가 맡는다", "08 8.2"),
    (r"\bSystem\.Random\b|\bnew\s+Random\s*\(", "무작위는 Rng의 용도별 스트림만 쓴다", "08 8.5"),
    (r"\bDateTime\.(Now|UtcNow|Today)\b", "Sim에서 실제 시각을 읽지 않는다. SimClock을 쓴다", "08 8.5"),
    (r"\bGuid\.NewGuid\b", "Sim에서 Guid를 만들지 않는다. ID 타입을 쓴다", "08 8.5"),
    (r"\bSystem\.Threading\b|\bTask\.Run\b|\bParallel\.(For|ForEach|Invoke)\b",
     "Sim에서 스레드를 쓰지 않는다", "08 8.5"),
    (r"\bEnvironment\.TickCount\b|\bStopwatch\b", "Sim에서 실제 시간을 재지 않는다", "08 8.5"),
]
DATA_BANNED = [
    (r"\bUnityEngine\b", "Talehold.Data는 UnityEngine을 참조하지 않는다", "08 8.2"),
]

# 커밋하면 안 되는 경로 (docs/process/git-pr.md "커밋하지 않는 것").
NEVER_COMMIT = [
    (r"^ProjectSettings/(?!EditorBuildSettings\.asset$)", "ProjectSettings/는 커밋하지 않는다"),
    (r"^Packages/", "Packages/는 커밋하지 않는다 (패키지를 바꿀 때는 사용자 승인 뒤 따로)"),
    (r"^Assets/Settings/", "Assets/Settings/는 커밋하지 않는다"),
    (r"^\.codex/", ".codex/는 개인 설정이라 커밋하지 않는다"),
    (r"^\.claude/settings\.local\.json$", "settings.local.json은 개인 설정이라 커밋하지 않는다"),
    (r"^\.claude/worktrees/", "워크트리는 커밋하지 않는다"),
    (r"(^|/)_parked[^/]*/", "_parked*/는 커밋하지 않는다"),
    (r"(^|/)Temp[A-Za-z0-9_]*DiagTests\.cs(\.meta)?$", "임시 진단 테스트는 커밋하지 않고 지운다"),
    (r"(^|/)TestResults[^/]*\.xml$|(^|/)unity_test\.log$", "테스트 결과 파일은 커밋하지 않는다"),
]
# 에디터가 건드렸을 뿐일 수 있는 파일. 의도한 변경인지 확인만 요구한다.
COMMIT_WITH_CARE = [
    (r"^ProjectSettings/EditorBuildSettings\.asset$", "빌드 장면 목록을 바꿀 때만 커밋한다"),
    (r"^Assets/Scenes/Main3D\.unity$", "장면 파일: 의도한 변경인지 확인한다 (한 번에 한 사람만)"),
    (r"^Assets/Scenes/Main\.unity$", "장면 파일: 의도한 변경인지 확인한다 (한 번에 한 사람만)"),
    (r"Resident\.controller$", "에디터가 다시 쓴 것뿐인지 확인한다"),
    (r"Terrain_first_winter\.asset$", "에디터가 다시 쓴 것뿐인지 확인한다"),
]


class Report:
    def __init__(self) -> None:
        self.errors: list[str] = []
        self.warnings: list[str] = []

    def error(self, where: str, msg: str) -> None:
        self.errors.append(f"[오류] {where}: {msg}")

    def warn(self, where: str, msg: str) -> None:
        self.warnings.append(f"[경고] {where}: {msg}")


def git(*args: str) -> str:
    out = subprocess.run(
        ["git", "-c", "core.quotepath=false", *args],
        cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace",
    )
    return out.stdout if out.returncode == 0 else ""


def norm(path: str) -> str:
    p = os.path.abspath(path if os.path.isabs(path) else os.path.join(ROOT, path))
    return os.path.relpath(p, ROOT).replace("\\", "/")


def strip_code(text: str) -> str:
    """주석과 문자열 내용을 지운다. 줄 수는 그대로 둔다."""
    def blank(m: re.Match) -> str:
        return re.sub(r"[^\n]", " ", m.group(0))

    pattern = re.compile(
        r"/\*.*?\*/"                      # 블록 주석
        r"|//[^\n]*"                      # 줄 주석
        r'|@"(?:[^"]|"")*"'               # 축자 문자열
        r'|\$?"(?:\\.|[^"\\\n])*"'        # 보통 문자열
        r"|'(?:\\.|[^'\\\n])'",           # 문자
        re.S,
    )
    return pattern.sub(blank, text)


def read_text(rel: str) -> str | None:
    try:
        with open(os.path.join(ROOT, rel), "r", encoding="utf-8-sig") as f:
            return f.read()
    except (OSError, UnicodeDecodeError):
        return None


def check_cs(rel: str, rep: Report) -> None:
    if rel.startswith(SIM_DIR):
        rules = SIM_BANNED
    elif rel.startswith(DATA_DIR):
        rules = DATA_BANNED
    else:
        return
    text = read_text(rel)
    if text is None:
        return
    code = strip_code(text)
    for lineno, line in enumerate(code.split("\n"), 1):
        for regex, msg, ref in rules:
            if re.search(regex, line):
                rep.error(f"{rel}:{lineno}", f"{msg} ({ref})")


def check_json(rel: str, rep: Report) -> None:
    text = read_text(rel)
    if text is None:
        rep.error(rel, "UTF-8로 읽을 수 없다")
        return
    try:
        json.loads(text)
    except json.JSONDecodeError as e:
        rep.error(f"{rel}:{e.lineno}", f"JSON 문법 오류: {e.msg}")


def check_meta(rel: str, rep: Report) -> None:
    """Assets/ 아래 파일은 .meta와 함께 있어야 한다."""
    if not rel.startswith("Assets/") or rel.endswith(".meta"):
        return
    if not os.path.exists(os.path.join(ROOT, rel)):
        return  # 지운 파일
    if not os.path.exists(os.path.join(ROOT, rel + ".meta")):
        rep.error(rel, ".meta가 없다. Unity가 만든 .meta를 함께 커밋한다 (에디터에서 한 번 열면 생긴다)")


def check_file(rel: str, rep: Report, meta: bool = True) -> None:
    if not os.path.isfile(os.path.join(ROOT, rel)):
        return
    if rel.endswith(".cs"):
        check_cs(rel, rep)
    elif rel.endswith(".json") and rel.startswith(JSON_DIR):
        check_json(rel, rep)
    if meta:
        check_meta(rel, rep)


def check_staged(rep: Report) -> list[str]:
    """커밋 직전 검사: 브랜치, 커밋 금지 경로, 짝 없는 .meta."""
    branch = git("rev-parse", "--abbrev-ref", "HEAD").strip()
    if not branch:
        rep.error("git", "git 상태를 읽지 못했다 (저장소 밖이거나 소유자 문제). 검사하지 못했으니 직접 확인한다")
    if branch == "main":
        rep.error("git", "main에 직접 커밋하지 않는다. feat/ fix/ docs/ art/ data/ 브랜치를 만든다")
    elif branch and branch != "HEAD" and not re.match(r"^(feat|fix|docs|art|data|codex)/", branch):
        rep.warn("git", f"브랜치 이름 '{branch}': 접두어는 feat/ fix/ docs/ art/ data/ 가운데 하나를 쓴다")

    staged = [p for p in git("diff", "--cached", "--name-only", "--diff-filter=ACMR").splitlines() if p]
    staged_set = set(staged)
    for rel in staged:
        for regex, msg in NEVER_COMMIT:
            if re.search(regex, rel):
                rep.error(rel, f"{msg} → `git restore --staged \"{rel}\"`")
        for regex, msg in COMMIT_WITH_CARE:
            if re.search(regex, rel):
                rep.warn(rel, msg)

    added = [p for p in git("diff", "--cached", "--name-only", "--diff-filter=A").splitlines() if p]
    tracked = set(git("ls-files").splitlines())
    for rel in added:
        if rel.startswith("Assets/") and not rel.endswith(".meta"):
            meta = rel + ".meta"
            if meta not in staged_set and meta not in tracked:
                rep.error(rel, "새 파일의 .meta가 스테이징되지 않았다")
    return staged


def changed_files() -> list[str]:
    files: set[str] = set()
    base = git("merge-base", "HEAD", "origin/main").strip()
    if base:
        files.update(git("diff", "--name-only", "--diff-filter=ACMR", base, "HEAD").splitlines())
    files.update(git("diff", "--name-only", "--diff-filter=ACMR", "HEAD").splitlines())
    files.update(git("ls-files", "--others", "--exclude-standard").splitlines())
    return sorted(f for f in files if f)


def all_files() -> list[str]:
    out = [f for f in git("ls-files").splitlines() if f]
    return [f for f in out if f.endswith(".cs") or (f.endswith(".json") and f.startswith(JSON_DIR))]


EVENTS_TOOL = "docs/design/tools/build_events.py"
EVENTS_TRIGGER = re.compile(
    r"^docs/design/events/|^Assets/StreamingAssets/Data/(storylets|strings/ko)/gen_[^/]*$|^"
    + re.escape(EVENTS_TOOL) + r"$"
)


def check_event_bundles(rep: Report) -> None:
    """사건 묶음 파일 검사(18.6): build_events.py --check와 같은 검사를 돌려 보고에 합친다."""
    import importlib.util

    path = os.path.join(ROOT, EVENTS_TOOL)
    if not os.path.isfile(path):
        rep.error(EVENTS_TOOL, "사건 묶음 도구가 없어 묶음 검사를 하지 못했다")
        return
    spec = importlib.util.spec_from_file_location("talehold_build_events", path)
    mod = importlib.util.module_from_spec(spec)
    keep = sys.dont_write_bytecode
    sys.dont_write_bytecode = True  # docs/ 아래에 __pycache__를 남기지 않는다
    try:
        spec.loader.exec_module(mod)
        iss = mod.check(mod.Paths(ROOT))
    except Exception as e:  # 도구가 깨져도 다른 검사 결과는 낸다
        rep.error(EVENTS_TOOL, f"묶음 검사가 멈췄다 ({type(e).__name__}: {e})")
        return
    finally:
        sys.dont_write_bytecode = keep
    for msg in iss.errors:
        rep.error("사건 묶음", msg)
    for msg in iss.warnings:
        rep.warn("사건 묶음", msg)


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8")  # Windows 콘솔에서 한글이 깨지지 않게
        except (AttributeError, ValueError):
            pass

    ap = argparse.ArgumentParser(description="Talehold 규칙 검사기")
    ap.add_argument("paths", nargs="*", help="검사할 파일 (없으면 브랜치에서 바꾼 파일)")
    ap.add_argument("--all", action="store_true", help="저장소 전체")
    ap.add_argument("--staged", action="store_true", help="스테이징한 파일 + 커밋 전 검사")
    ap.add_argument("--no-meta", action="store_true", help=".meta 짝 검사를 건너뛴다 (편집 직후 훅용)")
    ap.add_argument("--quiet", action="store_true", help="문제가 없으면 아무것도 찍지 않는다")
    args = ap.parse_args()

    rep = Report()
    if args.staged:
        files = check_staged(rep)
    elif args.all:
        files = all_files()
    elif args.paths:
        files = [norm(p) for p in args.paths]
    else:
        files = changed_files()

    for rel in files:
        check_file(rel, rep, meta=not args.no_meta)
    if args.all or any(EVENTS_TRIGGER.search(rel) for rel in files):
        check_event_bundles(rep)

    out = sys.stderr if rep.errors else sys.stdout
    for line in rep.errors + rep.warnings:
        print(line, file=out)
    if not args.quiet or rep.errors or rep.warnings:
        print(f"규칙 검사: 파일 {len(files)}개, 오류 {len(rep.errors)}, 경고 {len(rep.warnings)}", file=out)
    return 1 if rep.errors else 0


if __name__ == "__main__":
    sys.exit(main())
