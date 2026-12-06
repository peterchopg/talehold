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
    python Tools/agent/unity.py smoke                      # 그 실행 파일을 띄워 시작 화면과 새 판을 찍는다
    python Tools/agent/unity.py smoke --size 1920x1080     # 발표 화면 크기로 찍는다

결과는 기본으로 저장소 밖 임시 폴더에 둔다(--out으로 바꾼다).
Unity 위치는 환경 변수 TALEHOLD_UNITY로 바꿀 수 있다.

끝 코드: 0 = 통과, 1 = 실패한 테스트 있음(smoke: 게임이 제대로 돌지 않음), 2 = 실행하지 못함.
"""
from __future__ import annotations

import argparse
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

# 빌드한 게임이 사용자 폴더에 두는 것. 실행 확인(smoke)이 읽고 쓰므로 떼어 두었다가 되돌린다.
PLAYER_COMPANY = "Talehold"  # PlayerSettings의 회사 이름·제품 이름
PLAYER_PRODUCT = "Talehold"
PLAYER_STATE = ("Saves", "profile.json", "settings.json", "chronicles")  # 저장(02 2.9)·프로필(22.10)·설정(07 7.14)·연대기 보관
PLAYER_PREFS = rf"Software\{PLAYER_COMPANY}\{PLAYER_PRODUCT}"  # 화면 크기 등 (HKCU 레지스트리)
ASIDE = ".before-smoke"  # 떼어 둔 것에 붙는 이름
# 자동 캡처(Main3DAutoShot) 묶음: 게임에 넘기는 인자와 꼭 나와야 하는 그림
SHOT_MODES = {
    "front": (["-main3dShotFront"], ["front_menu.png"]),
    "smoke": (["-main3dShotSmoke"], ["build_default.png", "smoke_village.png", "smoke_night.png"]),
    "full": ([], ["build_default.png", "build_night.png"]),
    # 성주의 하루 띠와 식탁 손님 고르기 (07 7.17)
    "lord": (["-main3dShotLord"], ["build_default.png", "lord_strip.png", "lord_picker.png", "lord_picker_reject.png",
                                   "lord_strip_booked.png", "lord_dinner_seated.png", "lord_dinner_info.png",
                                   "lord_picker_unavailable.png"]),
}
SMOKE_SIZE = "1280x720"  # 실행 확인 창의 기본 크기 (--size로 바꾼다)
PNG_MAGIC = b"\x89PNG\r\n\x1a\n"


def fail(msg: str) -> "NoReturn":  # type: ignore[name-defined]
    print(f"[실행 못 함] {msg}", file=sys.stderr)
    sys.exit(2)


def parse_size(text: str) -> tuple[int, int]:
    """'1920x1080' 꼴을 (가로, 세로)로 읽는다."""
    parts = text.strip().lower().split("x")
    if len(parts) != 2 or not all(p.isdigit() and 3 <= len(p) <= 5 for p in parts):
        fail(f"--size는 가로x세로로 적는다 (예: 1920x1080): {text}")
    return int(parts[0]), int(parts[1])


def png_size(path: str) -> "tuple[int, int] | None":
    """PNG 머리에서 (가로, 세로)를 읽는다. 읽지 못하면 None."""
    try:
        with open(path, "rb") as f:
            head = f.read(24)
    except OSError:
        return None
    if len(head) < 24 or head[:8] != PNG_MAGIC or head[12:16] != b"IHDR":
        return None
    return int.from_bytes(head[16:20], "big"), int.from_bytes(head[20:24], "big")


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


def player_data_dir() -> str:
    """빌드한 게임의 Application.persistentDataPath (Windows)."""
    return os.path.join(os.path.expanduser("~"), "AppData", "LocalLow", PLAYER_COMPANY, PLAYER_PRODUCT)


def file_hash(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def state_hashes(root: str) -> dict[str, str]:
    """root 아래 PLAYER_STATE의 파일별 해시. 키는 root 기준 상대 경로."""
    found: dict[str, str] = {}
    for name in PLAYER_STATE:
        top = os.path.join(root, name)
        if os.path.isfile(top):
            found[name] = file_hash(top)
        elif os.path.isdir(top):
            for folder, _, files in os.walk(top):
                for f in files:
                    full = os.path.join(folder, f)
                    found[os.path.relpath(full, root)] = file_hash(full)
    return found


def prefs_read() -> dict | None:
    """게임의 PlayerPrefs(레지스트리 값 이름 → (종류, 값)). 키가 없으면 None."""
    import winreg
    try:
        key = winreg.OpenKey(winreg.HKEY_CURRENT_USER, PLAYER_PREFS)
    except FileNotFoundError:
        return None
    values: dict = {}
    with key:
        i = 0
        while True:
            try:
                name, data, kind = winreg.EnumValue(key, i)
            except OSError:
                break
            values[name] = (kind, data)
            i += 1
    return values


def prefs_restore(before: dict | None) -> int:
    """PlayerPrefs를 실행 전으로 되돌린다. 손댄 값의 수를 돌려준다."""
    import winreg
    now = prefs_read()
    if now is None:
        return 0
    if before is None:  # 실행이 키를 새로 만들었다
        winreg.DeleteKey(winreg.HKEY_CURRENT_USER, PLAYER_PREFS)
        return len(now)
    touched = 0
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, PLAYER_PREFS, 0, winreg.KEY_SET_VALUE) as key:
        for name in now:
            if name not in before:
                winreg.DeleteValue(key, name)
                touched += 1
        for name, (kind, data) in before.items():
            if now.get(name) != (kind, data):
                winreg.SetValueEx(key, name, 0, kind, data)
                touched += 1
    return touched


def process_running(image: str) -> bool:
    try:
        res = subprocess.run(["tasklist", "/FI", f"IMAGENAME eq {image}", "/FO", "CSV", "/NH"],
                             capture_output=True, text=True, errors="replace")
    except OSError:
        return False
    return image.lower() in res.stdout.lower()


def log_exceptions(log: str, limit: int = 20) -> list[str]:
    found: list[str] = []
    try:
        with open(log, "r", encoding="utf-8", errors="replace") as f:
            for line in f:
                line = line.strip()
                if "Exception" in line and line not in found:
                    found.append(line)
                    if len(found) >= limit:
                        break
    except OSError:
        found.append("(로그 파일이 없다)")
    return found


def cmd_smoke(args: argparse.Namespace) -> int:
    """빌드한 게임을 띄워 자동 캡처(Main3DAutoShot)를 받는다.

    게임은 사용자 폴더의 저장·프로필·설정을 읽고 쓴다. 그래서 띄우기 전에 떼어 두고(이름만 바꾼다),
    끝나면 실행이 만든 것을 결과 폴더로 옮기고 되돌린 뒤 해시로 견준다. 처음 켠 컴퓨터와 같은 상태로 뜬다.
    """
    if os.name != "nt":
        fail("smoke는 Windows에서만 돈다")
    if args.fullscreen and args.size != SMOKE_SIZE:
        fail("--size와 --fullscreen은 함께 쓰지 않는다")
    want_size = None if args.fullscreen else parse_size(args.size)
    exe = os.path.abspath(args.exe) if args.exe else os.path.join(ROOT, "Builds", "Talehold", "Talehold.exe")
    if not os.path.isfile(exe):
        fail(f"실행 파일이 없다: {exe}\n  → 먼저 python Tools/agent/unity.py build")
    if process_running(os.path.basename(exe)):
        fail("게임이 이미 떠 있다. 사용자가 하는 중이면 같은 저장 폴더를 쓴다. 닫힌 뒤에 다시 돌린다")
    if process_running("Unity.exe") and not args.editor_ok:
        fail("Unity 에디터가 떠 있다. 에디터에서 게임을 돌리는 중이면 같은 저장 폴더를 쓴다.\n"
             "  → 플레이 중이 아닌 것을 확인했으면 --editor-ok를 붙인다")
    out = out_dir(args.out, "smoke")
    shots = os.path.join(out, "shots")
    backup = os.path.join(out, "user-state-backup")
    leftovers = os.path.join(out, "run-leftovers")
    for p in (shots, backup, leftovers):
        if os.path.exists(p):
            fail(f"결과 폴더에 지난 결과가 있다: {p}\n  → 빈 폴더를 --out으로 준다")
    data = player_data_dir()
    stale = [n + ASIDE for n in PLAYER_STATE if os.path.exists(os.path.join(data, n + ASIDE))]
    if stale:
        fail(f"지난 실행 확인이 되돌리지 못한 것이 남아 있다: {', '.join(stale)} ({data})\n"
             "  → 사용자의 원본일 수 있다. 지우지 말고 사용자와 함께 확인한다")

    # 1) 복사본을 먼저 만든다. 되돌리기가 잘못돼도 원본이 한 벌 더 남는다.
    before = state_hashes(data)
    prefs_before = prefs_read()
    for rel in before:
        dst = os.path.join(backup, rel)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(os.path.join(data, rel), dst)
    if state_hashes(backup) != before:
        fail("복사본이 원본과 다르다. 아무것도 건드리지 않았다")
    if prefs_before is not None:
        subprocess.run(["reg", "export", "HKCU\\" + PLAYER_PREFS, os.path.join(out, "player-prefs.reg"), "/y"],
                       capture_output=True)
    print(f"사용자 상태: 파일 {len(before)}개를 복사해 두었다 → {backup}", flush=True)

    modes = ["front", "smoke"] if args.mode == "both" else [args.mode]
    screen: list[str] = []
    if want_size:
        screen = ["-screen-fullscreen", "0", "-screen-width", str(want_size[0]), "-screen-height", str(want_size[1])]
        if args.size != SMOKE_SIZE:
            # 테두리 있는 창은 모니터의 작업 영역보다 커질 수 없어 그림이 작게 찍힌다. 테두리 없는 창으로 띄운다.
            screen.append("-popupwindow")
    runs: list[tuple[str, int | None, float, str]] = []
    set_aside: list[str] = []
    launch_error = ""
    problems: list[str] = []  # 되돌리지 못한 것
    try:
        # 2) 떼어 둔다: 같은 폴더 안에서 이름만 바꾼다.
        for name in PLAYER_STATE:
            src = os.path.join(data, name)
            if os.path.exists(src):
                os.rename(src, src + ASIDE)
                set_aside.append(name)
        # 3) 띄운다. 캡처가 끝나면 게임이 스스로 꺼진다.
        for mode in modes:
            log = os.path.join(out, f"player-{mode}.log")
            cmd = [exe, "-main3dShot", shots, *SHOT_MODES[mode][0], *screen, *args.flag, "-logFile", log]
            print("실행:", " ".join(f'"{c}"' if " " in c else c for c in cmd), flush=True)
            start = time.time()
            proc = subprocess.Popen(cmd)
            try:
                code: int | None = proc.wait(timeout=args.timeout)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()
                code = None
            runs.append((mode, code, time.time() - start, log))
    except OSError as e:
        launch_error = str(e)
    finally:
        # 4) 되돌린다: 실행이 만든 것은 결과 폴더로 옮기고, 떼어 둔 것의 이름을 되돌린다.
        for name in PLAYER_STATE:
            made = os.path.join(data, name)
            if os.path.exists(made):
                try:
                    os.makedirs(leftovers, exist_ok=True)
                    shutil.move(made, os.path.join(leftovers, name))
                except OSError as e:
                    problems.append(f"실행이 만든 {name}을(를) 옮기지 못했다: {e}")
        for name in set_aside:
            try:
                os.rename(os.path.join(data, name + ASIDE), os.path.join(data, name))
            except OSError as e:
                problems.append(f"{name + ASIDE}의 이름을 되돌리지 못했다: {e}")
        try:
            prefs_touched = prefs_restore(prefs_before)
        except OSError as e:
            prefs_touched = 0
            problems.append(f"레지스트리 값을 되돌리지 못했다: {e}")

    restored = not problems and state_hashes(data) == before and prefs_read() == prefs_before
    print()
    ok = not launch_error
    if launch_error:
        print(f"띄우지 못했다: {launch_error}")
    pngs = sorted(os.listdir(shots)) if os.path.isdir(shots) else []
    for mode, code, secs, log in runs:
        errors = log_exceptions(log)
        state = f"시간 초과({args.timeout}초)로 끝냄" if code is None else f"끝 코드 {code}"
        print(f"[{mode}] {state}, {secs:.0f}초, 로그의 예외 {len(errors)}줄 · {log}")
        for e in errors[:8]:
            print(f"    {e}")
        missing = [n for n in SHOT_MODES[mode][1] if n not in pngs]
        if missing:
            print(f"    나오지 않은 그림: {', '.join(missing)}")
        if code != 0 or errors or missing:
            ok = False
    print(f"그림 {len(pngs)}장 · {shots}")
    wrong_size: list[str] = []
    for n in pngs:
        path = os.path.join(shots, n)
        size = png_size(path)
        label = f"{size[0]}x{size[1]}" if size else "크기 모름"
        print(f"  {n} ({label}, {os.path.getsize(path) // 1024}KB)")
        if want_size and size != want_size:
            wrong_size.append(n)
    if wrong_size:
        print(f"    크기가 {want_size[0]}x{want_size[1]}이 아닌 그림: {', '.join(wrong_size)}")
        ok = False
    if os.path.isdir(leftovers):
        print(f"실행이 만든 저장·프로필: {leftovers}")
    if restored:
        print(f"사용자 상태: 되돌렸다. 파일 {len(before)}개의 해시가 실행 전과 같다. 레지스트리 값 {prefs_touched}개를 되돌렸다")
    else:
        print("\n[되돌리지 못함] 사용자의 저장·프로필·설정이 실행 전과 다르다.", file=sys.stderr)
        for p in problems:
            print(f"  {p}", file=sys.stderr)
        print(f"  게임 폴더: {data}\n  복사본: {backup}\n  레지스트리 복사본: {os.path.join(out, 'player-prefs.reg')}\n"
              "  → 지우지 말고 사용자에게 알린다", file=sys.stderr)
        return 2
    return 0 if ok and runs else 1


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
    h.add_argument("--bot", default="basic", help="idle | basic | builder | lever_all (basic + 날마다 성주의 식탁, 24.15). planner는 미구현")
    h.add_argument("--campaign", help="캠페인 ID (기본: 러너 기본값)")
    h.add_argument("--out", help="결과 폴더 (기본: 임시 폴더)")
    h.set_defaults(func=cmd_headless)

    b = sub.add_parser("build", help="Windows 실행 파일을 만든다 (10.5)")
    b.add_argument("--out", help="결과 폴더 (기본: Builds/Talehold, git이 무시한다)")
    b.add_argument("--dev", action="store_true", help="개발 빌드 (화면에 Development Build 표시가 뜬다)")
    b.add_argument("--scenes", help="담을 장면 경로를 ;로 이어서 (기본: 빌드 설정에 켜 둔 장면)")
    b.set_defaults(func=cmd_build)

    k = sub.add_parser("smoke", help="빌드한 게임을 띄워 자동 캡처를 받는다 (사용자의 저장은 떼어 두었다가 되돌린다)")
    k.add_argument("--exe", help="실행 파일 (기본: Builds/Talehold/Talehold.exe)")
    k.add_argument("--out", help="결과 폴더 (기본: 임시 폴더). 그림·로그·사용자 상태의 복사본이 놓인다")
    k.add_argument("--mode", choices=["both", "front", "smoke", "full", "lord"], default="both",
                   help="both = 시작 화면 + 새 판 짧게 (기본) · front · smoke · full = 긴 묶음 · lord = 성주의 띠와 식탁 고르기 (07 7.17)")
    k.add_argument("--flag", action="append", default=[], help="게임에 더 넘길 인자 (예: --mode full --flag=-main3dShotWhy)")
    k.add_argument("--size", default=SMOKE_SIZE,
                   help=f"창 크기 가로x세로 (기본 {SMOKE_SIZE}). 기본이 아니면 테두리 없는 창으로 띄우고, 그림 크기가 다르면 실패다")
    k.add_argument("--fullscreen", action="store_true", help="창 크기를 주지 않는다 (처음 켠 컴퓨터처럼 전체 화면)")
    k.add_argument("--timeout", type=int, default=240, help="한 번 띄울 때 기다리는 초 (기본 240)")
    k.add_argument("--editor-ok", action="store_true", help="Unity 에디터가 떠 있어도 돌린다 (플레이 중이 아닐 때만)")
    k.set_defaults(func=cmd_smoke)

    s = sub.add_parser("summary", help="이미 있는 결과 XML 요약")
    s.add_argument("xml")
    s.set_defaults(func=lambda a: summarize(a.xml))

    args = ap.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
