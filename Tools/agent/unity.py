#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Unity 배치모드 실행 도우미 (EditMode 테스트, 헤드리스 측정, 빌드, 결과 요약).

긴 명령을 외우지 않게 하고, 자주 틀리는 것(에디터가 열려 있음, 옛 결과 파일,
결과 XML 읽기)을 대신 처리한다.

쓰는 법 (저장소 루트에서):
    python Tools/agent/unity.py test                       # EditMode 전체 (6~8분)
    python Tools/agent/unity.py test --filter GoldenSeed   # 이름으로 거르기
    python Tools/agent/unity.py headless --seeds 4 --days 7           # 짧은 진단
    python Tools/agent/unity.py headless --seeds 20 --days 30 --bot basic
    python Tools/agent/unity.py summary 경로/결과.xml       # 이미 있는 결과 요약
    python Tools/agent/unity.py build                      # Windows 실행 파일 (Builds/Talehold/Talehold.exe)

결과는 기본으로 저장소 밖 임시 폴더에 둔다(--out으로 바꾼다).
Unity 위치는 환경 변수 TALEHOLD_UNITY로 바꿀 수 있다.

끝 코드: 0 = 통과, 1 = 실패한 테스트 있음, 2 = 실행하지 못함.
"""
from __future__ import annotations

import argparse
import os
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def fail(msg: str) -> "NoReturn":  # type: ignore[name-defined]
    print(f"[실행 못 함] {msg}", file=sys.stderr)
    sys.exit(2)


def editor_version() -> str:
    path = os.path.join(ROOT, "ProjectSettings", "ProjectVersion.txt")
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            if line.startswith("m_EditorVersion:"):
                return line.split(":", 1)[1].strip()
    fail("ProjectVersion.txt에서 에디터 버전을 찾지 못했다")


def unity_exe() -> str:
    override = os.environ.get("TALEHOLD_UNITY")
    if override:
        if not os.path.isfile(override):
            fail(f"TALEHOLD_UNITY가 가리키는 파일이 없다: {override}")
        return override
    ver = editor_version()
    candidates = [
        rf"C:\Program Files\Unity\Hub\Editor\{ver}\Editor\Unity.exe",
        f"/Applications/Unity/Hub/Editor/{ver}/Unity.app/Contents/MacOS/Unity",
        os.path.expanduser(f"~/Unity/Hub/Editor/{ver}/Editor/Unity"),
    ]
    for c in candidates:
        if os.path.isfile(c):
            return c
    fail(f"Unity {ver}를 찾지 못했다. 환경 변수 TALEHOLD_UNITY에 Unity 실행 파일 경로를 넣는다")


def ensure_not_open() -> None:
    lock = os.path.join(ROOT, "Temp", "UnityLockfile")
    if os.path.exists(lock):
        fail(
            "이 폴더를 Unity 에디터가 열고 있다(Temp/UnityLockfile). 배치모드는 프로젝트 잠금 때문에 실패한다.\n"
            "  → 사용자에게 에디터를 닫아 달라고 하거나, 다른 워크트리에서 돌린다.\n"
            "  → 에디터가 비정상 종료해 잠금만 남았다면 사용자에게 확인한 뒤 지운다."
        )


def out_dir(arg: str | None, kind: str) -> str:
    if arg:
        path = os.path.abspath(arg)
    else:
        stamp = time.strftime("%Y%m%d-%H%M%S")
        path = os.path.join(tempfile.gettempdir(), "talehold", f"{kind}-{stamp}")
    os.makedirs(path, exist_ok=True)
    return path


def run_unity(args: list[str], log: str) -> int:
    cmd = [unity_exe(), "-batchmode", "-projectPath", ROOT, *args, "-logFile", log]
    print("실행:", " ".join(f'"{c}"' if " " in c else c for c in cmd), flush=True)
    start = time.time()
    code = subprocess.run(cmd).returncode
    print(f"Unity 끝 코드 {code}, {time.time() - start:.0f}초", flush=True)
    return code


def compile_errors(log: str, limit: int = 15) -> list[str]:
    found: list[str] = []
    try:
        with open(log, "r", encoding="utf-8", errors="replace") as f:
            for line in f:
                if "error CS" in line:
                    line = line.strip()
                    if line not in found:
                        found.append(line)
                        if len(found) >= limit:
                            break
    except OSError:
        pass
    return found


def summarize(xml_path: str) -> int:
    try:
        root = ET.parse(xml_path).getroot()
    except (OSError, ET.ParseError) as e:
        fail(f"결과 XML을 읽지 못했다: {xml_path} ({e})")
    total = int(root.get("total", "0"))
    passed = int(root.get("passed", "0"))
    failed = int(root.get("failed", "0"))
    skipped = int(root.get("skipped", "0"))
    duration = float(root.get("duration", "0") or 0)
    print(f"EditMode 테스트: {passed}/{total} 통과, 실패 {failed}, 건너뜀 {skipped} ({duration:.0f}초)")
    print(f"PR에 적을 줄: EditMode {passed}/{total} 통과 (실패 {failed}, 건너뜀 {skipped})")
    if failed:
        print("\n실패한 테스트:")
        for case in root.iter("test-case"):
            if case.get("result") != "Failed":
                continue
            print(f"- {case.get('fullname')}")
            msg = case.find("./failure/message")
            if msg is not None and msg.text:
                for line in msg.text.strip().splitlines()[:6]:
                    print(f"    {line.rstrip()}")
    return 1 if failed else 0


def cmd_test(args: argparse.Namespace) -> int:
    ensure_not_open()
    out = out_dir(args.out, "test")
    xml = os.path.join(out, "TestResults.xml")
    log = os.path.join(out, "unity.log")
    for old in (xml, log):
        if os.path.exists(old):
            os.remove(old)  # 옛 결과를 새 결과로 착각하지 않게 먼저 지운다
    unity_args = ["-runTests", "-testPlatform", "EditMode", "-testResults", xml]
    if args.filter:
        unity_args += ["-testFilter", args.filter]
    run_unity(unity_args, log)
    print(f"결과: {xml}\n로그: {log}")
    if not os.path.exists(xml):
        errors = compile_errors(log)
        if errors:
            print("\n컴파일 오류:", file=sys.stderr)
            for e in errors:
                print(f"  {e}", file=sys.stderr)
        fail("결과 XML이 생기지 않았다. 컴파일 오류나 라이선스 문제일 수 있다. 로그를 본다")
    return summarize(xml)


def cmd_headless(args: argparse.Namespace) -> int:
    ensure_not_open()
    out = out_dir(args.out, "headless")
    log = os.path.join(out, "unity.log")
    unity_args = [
        "-executeMethod", "Talehold.Tools.HeadlessRunner.Run",
        "-seeds", str(args.seeds), "-days", str(args.days), "-bot", args.bot,
        "-out", out, "-quit",
    ]
    if args.campaign:
        unity_args += ["-campaign", args.campaign]
    code = run_unity(unity_args, log)
    summary = os.path.join(out, "summary.md")
    print(f"결과 폴더: {out}\n로그: {log}")
    if not os.path.exists(summary):
        errors = compile_errors(log)
        for e in errors:
            print(f"  {e}", file=sys.stderr)
        fail("summary.md가 생기지 않았다. 로그를 본다")
    with open(summary, "r", encoding="utf-8", errors="replace") as f:
        print("\n" + f.read())
    return 0 if code == 0 else 2


def git_text(*git_args: str) -> str:
    try:
        res = subprocess.run(["git", "-C", ROOT, *git_args], capture_output=True, text=True, encoding="utf-8", errors="replace")
    except OSError:
        return ""
    return res.stdout.strip() if res.returncode == 0 else ""


def cmd_build(args: argparse.Namespace) -> int:
    """Windows 실행 파일을 만든다. 빌드 설정에 켜 둔 장면을 담는다(Talehold.Tools.BuildTools)."""
    ensure_not_open()
    out = os.path.abspath(args.out) if args.out else os.path.join(ROOT, "Builds", "Talehold")
    os.makedirs(out, exist_ok=True)
    exe = os.path.join(out, "Talehold.exe")
    report = os.path.join(out, "build-report.txt")
    log = os.path.join(out_dir(None, "build"), "unity.log")
    for old in (exe, report):
        if os.path.exists(old):
            os.remove(old)  # 옛 결과를 새 결과로 착각하지 않게 먼저 지운다
    unity_args = ["-executeMethod", "Talehold.Tools.BuildTools.BuildWindows", "-buildOut", out, "-quit"]
    if args.dev:
        unity_args += ["-buildDev", "1"]
    if args.scenes:
        unity_args += ["-buildScenes", args.scenes]
    code = run_unity(unity_args, log)
    print(f"로그: {log}")
    if code != 0 or not os.path.exists(exe) or not os.path.exists(report):
        for e in compile_errors(log):
            print(f"  {e}", file=sys.stderr)
        fail("빌드가 끝나지 않았다. 로그를 본다")
    # 무엇으로 만들었는지 보고서에 덧붙인다(Unity 쪽은 git을 모른다).
    dirty = [ln for ln in git_text("status", "--porcelain").splitlines() if ln.strip()]
    with open(report, "a", encoding="utf-8", newline="\n") as f:
        f.write(f"만든 때: {time.strftime('%Y-%m-%d %H:%M')}\n")
        f.write(f"커밋: {git_text('rev-parse', 'HEAD') or '알 수 없음'}\n")
        f.write(f"브랜치: {git_text('rev-parse', '--abbrev-ref', 'HEAD') or '알 수 없음'}\n")
        f.write(f"커밋하지 않은 변경: {len(dirty)}개 파일\n")
    with open(report, "r", encoding="utf-8", errors="replace") as f:
        print("\n" + f.read())
    print(f"실행 파일: {exe}")
    extra = sorted(n for n in os.listdir(out) if n.endswith("_DoNotShip"))
    if extra:
        print("제출물에 넣지 않는 폴더: " + ", ".join(extra))
    return 0


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass

    ap = argparse.ArgumentParser(description="Unity 배치모드 실행 도우미")
    sub = ap.add_subparsers(dest="cmd", required=True)

    t = sub.add_parser("test", help="EditMode 테스트")
    t.add_argument("--filter", help="테스트 이름 거르기 (-testFilter)")
    t.add_argument("--out", help="결과 폴더 (기본: 임시 폴더)")
    t.set_defaults(func=cmd_test)

    h = sub.add_parser("headless", help="헤드리스 측정 (08 8.9)")
    h.add_argument("--seeds", type=int, default=4)
    h.add_argument("--days", type=int, default=7)
    h.add_argument("--bot", default="basic", help="idle | basic | planner")
    h.add_argument("--campaign", help="캠페인 ID (기본: 러너 기본값)")
    h.add_argument("--out", help="결과 폴더 (기본: 임시 폴더)")
    h.set_defaults(func=cmd_headless)

    b = sub.add_parser("build", help="Windows 실행 파일을 만든다 (10.5)")
    b.add_argument("--out", help="결과 폴더 (기본: Builds/Talehold, git이 무시한다)")
    b.add_argument("--dev", action="store_true", help="개발 빌드 (화면에 Development Build 표시가 뜬다)")
    b.add_argument("--scenes", help="담을 장면 경로를 ;로 이어서 (기본: 빌드 설정에 켜 둔 장면)")
    b.set_defaults(func=cmd_build)

    s = sub.add_parser("summary", help="이미 있는 결과 XML 요약")
    s.add_argument("xml")
    s.set_defaults(func=lambda a: summarize(a.xml))

    args = ap.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
