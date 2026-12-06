#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""빠른 고리: Unity 에디터 없이 Sim 테스트와 헤드리스를 돌리는 도우미.

Talehold.Data·Talehold.Sim은 순수 C#이라 dotnet SDK로 그대로 컴파일한다.
Talehold.View 가운데 Unity에 기대지 않는 파일(View 모델)도 규칙으로 골라 함께 컴파일한다.
EditMode 테스트 가운데 Unity에 기대지 않는 것만 골라 돌린다. 최종 판정은 Unity EditMode다.
실행은 Unity 에디터가 쓰는 64비트 Mono 런타임으로 한다(Tools/fastloop/unity_mono_host.py).
에디터와 실수 계산이 같아 골든 해시가 맞는다. 같이 깔리는 mono.exe는 32비트라 드물게 갈려서 쓰지 않는다.
런타임이 없거나 --runtime core면 dotnet(CoreCLR)으로 돈다(빠르지만 실수 끝자리가 달라 해시가 갈린다).

쓰는 법 (저장소 루트에서):
    python Tools/agent/fast.py test                        # 빌드 + 테스트 (약 2분)
    python Tools/agent/fast.py test --filter GoldenSeed    # 이름 거르기 (Mono: 전체 이름 정규식)
    python Tools/agent/fast.py excluded                    # Unity에서만 도는 테스트 파일과 이유 (--view: View 파일도)
    python Tools/agent/fast.py headless --seeds 4 --days 7
    python Tools/agent/fast.py headless --seeds 20 --days 30 --bot basic
    python Tools/agent/fast.py unity-types                 # Unity 형식 이름 목록 다시 만들기 (Unity 설치 필요, 드물게)

빌드 산출물은 저장소 밖 %TEMP%/talehold-fastloop/<워크트리 경로 해시>/ 에 둔다.
워크트리마다 폴더가 달라 여러 에이전트가 동시에 돌려도 섞이지 않는다.

끝 코드: 0 = 통과, 1 = 실패한 테스트 있음, 2 = 실행하지 못함(컴파일 오류 등).
"""
from __future__ import annotations

import argparse
import glob
import hashlib
import os
import re
import struct
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LOOP = os.path.join(ROOT, "Tools", "fastloop")
TESTS_DIR = os.path.join(ROOT, "Assets", "Talehold", "Tests", "EditMode")
SHIM_FILE = os.path.join(LOOP, "UnityShim", "UnityEngineShim.cs")
UNITY_TYPES_FILE = os.path.join(LOOP, "unity-engine-types.txt")
GAME_SOURCES = [os.path.join(ROOT, "Assets", "Talehold", d) for d in ("Data", "Sim")]
# View 가운데 Unity에 기대지 않는 파일(View 모델)만 따로 컴파일한다(Tools/fastloop/Talehold.View).
VIEW_DIR = os.path.join(ROOT, "Assets", "Talehold", "View")
TEST_PROJ = os.path.join(LOOP, "Talehold.Tests.EditMode", "Talehold.Tests.EditMode.csproj")
HEADLESS_PROJ = os.path.join(LOOP, "Headless", "Talehold.Fastloop.Headless.csproj")
RUNNER_PROJ = os.path.join(LOOP, "MonoRunner", "Talehold.Fastloop.MonoRunner.csproj")
# 테스트와 헤드리스가 같은 Release 빌드를 나눠 쓴다(Sim을 두 번 컴파일하지 않게, 실행도 빠르다).
CONFIG = "Release"
# Unity의 64비트 Mono 런타임을 불러 어셈블리를 돌리는 도우미.
MONO_HOST = os.path.join(LOOP, "unity_mono_host.py")
# 에디터와 같은 실수 계산을 내는 JIT 옵션. 64비트 Mono의 기본값(float32 켬)으로는 첫 한 시간 안에 해시가 갈리고,
# 끄면 Unity EditMode의 골든 해시와 같았다(2026-12-05에 잰 값: Tools/fastloop/README.md '런타임').
UNITY_JIT_OPTIONS = ["--optimize=-float32"]

# 테스트 파일에 이것이 보이면 Unity에서만 돈다.
# Talehold.View는 여기 없다. View 모델(Unity에 기대지 않는 View 파일)만 쓰는 테스트는 빠른 고리에 든다(classify_view).
FORBIDDEN_NAMESPACES = [
    ("Talehold.Tools", "Talehold.Tools 참조"),
    ("Talehold.Proto", "Talehold.Proto 참조"),
    ("UnityEditor", "UnityEditor 참조"),
]


def fail(msg: str) -> "NoReturn":  # type: ignore[name-defined]
    print(f"[실행 못 함] {msg}", file=sys.stderr)
    sys.exit(2)


def work_dir() -> str:
    """이 워크트리 전용 산출물 폴더 (저장소 밖)."""
    key = hashlib.sha1(os.path.normcase(os.path.abspath(ROOT)).encode("utf-8")).hexdigest()[:12]
    path = os.path.join(tempfile.gettempdir(), "talehold-fastloop", key)
    os.makedirs(path, exist_ok=True)
    return path


def rel(path: str) -> str:
    return os.path.relpath(path, ROOT).replace("\\", "/")


# ---------------------------------------------------------------- 포함·제외 판정

def strip_code(text: str) -> str:
    """주석과 문자열·문자 리터럴을 빈칸으로 바꾼다. 보간 문자열의 {식}은 남긴다."""
    out: list[str] = []
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            j = text.find("\n", i)
            i = n if j < 0 else j
            continue
        if c == "/" and nxt == "*":
            j = text.find("*/", i + 2)
            i = n if j < 0 else j + 2
            out.append(" ")
            continue
        if c == "'":
            j = i + 1
            while j < n and text[j] != "'":
                j += 2 if text[j] == "\\" else 1
            i = j + 1
            out.append("' '")
            continue
        if c in "$@" or c == '"':
            m = re.match(r'(\$@|@\$|\$|@)?"', text[i:])
            if m:
                prefix = m.group(1) or ""
                interp = "$" in prefix
                verbatim = "@" in prefix
                j = i + len(m.group(0))
                depth = 0
                buf: list[str] = []
                while j < n:
                    ch = text[j]
                    if depth == 0:
                        if verbatim and ch == '"' and j + 1 < n and text[j + 1] == '"':
                            j += 2
                            continue
                        if not verbatim and ch == "\\":
                            j += 2
                            continue
                        if ch == '"':
                            break
                        if interp and ch == "{":
                            if j + 1 < n and text[j + 1] == "{":
                                j += 2
                                continue
                            depth = 1
                            buf.append(" ")
                            j += 1
                            continue
                        j += 1
                    else:
                        if ch == "{":
                            depth += 1
                        elif ch == "}":
                            depth -= 1
                            if depth == 0:
                                buf.append(" ")
                                j += 1
                                continue
                        buf.append(ch)
                        j += 1
                out.append('"' + "".join(buf) + '"')
                i = j + 1
                continue
        out.append(c)
        i += 1
    return "".join(out)


def shim_members() -> dict[str, set[str]]:
    """대역 파일에서 '형식 → public static 멤버' 를 읽는다."""
    with open(SHIM_FILE, "r", encoding="utf-8") as f:
        text = strip_code(f.read())
    members: dict[str, set[str]] = {}
    current = None
    for line in text.splitlines():
        m = re.search(r"public static class (\w+)", line)
        if m:
            current = m.group(1)
            members[current] = set()
            continue
        m = re.search(r"public static [\w<>\[\],. ]+?\s(\w+)\s*(\(|=>|\{)", line)
        if m and current:
            members[current].add(m.group(1))
    return members


def unity_type_names() -> set[str]:
    if not os.path.exists(UNITY_TYPES_FILE):
        fail(f"{rel(UNITY_TYPES_FILE)}가 없다. python Tools/agent/fast.py unity-types 로 만든다")
    with open(UNITY_TYPES_FILE, "r", encoding="utf-8") as f:
        return {line.strip() for line in f if line.strip() and not line.startswith("#")}


def project_type_names() -> set[str]:
    """게임(Data·Sim·View)과 테스트 소스에서 선언한 형식 이름. 같은 이름의 Unity 형식으로 오인하지 않게 뺀다."""
    names: set[str] = set()
    pat = re.compile(r"\b(?:class|struct|enum|interface|record|delegate\s+[\w<>\[\],.]+)\s+(\w+)")
    for base in GAME_SOURCES + [VIEW_DIR, TESTS_DIR]:
        for path in glob.glob(os.path.join(base, "**", "*.cs"), recursive=True):
            with open(path, "r", encoding="utf-8-sig", errors="replace") as f:
                names.update(pat.findall(strip_code(f.read())))
    return names


NOT_A_TYPE_BEFORE = {"new", "return", "await", "throw", "typeof", "is", "as", "in", "out", "ref",
                     "else", "case", "using", "nameof", "default", "sizeof", "yield", "goto"}


def local_member_names(code: str) -> set[str]:
    """파일 안에서 선언한 메서드·필드·속성 이름 (예: static WalkableGrid Grid(...)). Unity 형식과 이름이 같아도 형식이 아니다."""
    names: set[str] = set()
    for m in re.finditer(r"(\w+|>|\]|\?)\s+([A-Z]\w*)\s*(\(|=>|\{|;|=(?!=))", code):
        if m.group(1) not in NOT_A_TYPE_BEFORE:
            names.add(m.group(2))
    return names


DECL_PAT = re.compile(r"\b(?:class|struct|enum|interface|record|delegate\s+[\w<>\[\],.]+)\s+(\w+)")
IDENT_PAT = re.compile(r"\b[A-Za-z_]\w*\b")
NAMESPACE_PAT = re.compile(r"\bnamespace\s+([\w.]+)")
VIEW_USING_PAT = re.compile(r"\busing\s+(?:static\s+)?(Talehold\.View(?:\.\w+)*)\s*;")
# View 파일이 Unity(또는 Newtonsoft)에 직접 기대는 표시. 하나라도 보이면 View 모델이 아니다.
VIEW_UNITY_PAT = re.compile(
    r"\busing\s+(?:static\s+)?(?:\w+\s*=\s*)?(UnityEngine|UnityEditor|TMPro|Unity\s*\.\s*\w+|Newtonsoft)\b"
    r"|(?<![\w.])(UnityEngine|UnityEditor|TMPro|Newtonsoft)\s*\."
    r"|(?<![\w.])(Unity)\s*\.\s*[A-Z]"
    r"|^\s*#\s*(?:el)?if\b.*\b(UNITY_\w+)", re.M)


def top_level_types(code: str) -> set[str]:
    """namespace 바로 아래에 선언한 형식 이름. 중첩 형식은 밖에서 '바깥.안'으로 부르니 바깥 이름만 보면 된다."""
    names: set[str] = set()
    marks = [(m.start(), "{") for m in re.finditer(r"\{", code)] + [(m.start(), "}") for m in re.finditer(r"\}", code)]
    marks += [(m.start(), m.group(1)) for m in DECL_PAT.finditer(code)]
    stack: list[bool] = []  # True = namespace 블록
    for pos, what in sorted(marks, key=lambda x: x[0]):
        if what == "{":
            head = code[max(code.rfind(";", 0, pos), code.rfind("}", 0, pos), code.rfind("{", 0, pos), 0):pos]
            stack.append(bool(re.search(r"\bnamespace\s+[\w.]+\s*$", head)))
        elif what == "}":
            if stack:
                stack.pop()
        elif all(stack):
            names.add(what)
    return names


def view_files() -> list[str]:
    return sorted(glob.glob(os.path.join(VIEW_DIR, "**", "*.cs"), recursive=True))


def classify_view() -> tuple[list[str], list[tuple[str, list[str]]], set[str], set[str]]:
    """View 파일을 View 모델(Unity 없이 컴파일되는 것)과 Unity 전용으로 가른다.

    1. Unity·TMPro·Newtonsoft를 쓰거나 UNITY_ 전처리 기호를 보면 Unity 전용이다.
    2. Unity 전용 파일이 namespace 바로 아래 선언한 형식 이름을 쓰면 Unity 전용이다(이름으로 본다. 같은 이름이면 보수적으로 뺀다).
    3. using 한 Talehold.View 이름공간에 View 모델 파일이 하나도 없으면 Unity 전용이다.
    2·3을 더 바뀌지 않을 때까지 되풀이한다.
    반환: (View 모델 파일, [(Unity 전용 파일, 이유들)], Unity 전용 형식 이름, View 모델 이름공간).
    """
    files = view_files()
    code: dict[str, str] = {}
    for p in files:
        with open(p, "r", encoding="utf-8-sig", errors="replace") as f:
            code[p] = strip_code(f.read())
    tops = {p: top_level_types(code[p]) for p in files}
    own = {p: set(DECL_PAT.findall(code[p])) for p in files}
    idents = {p: set(IDENT_PAT.findall(code[p])) for p in files}
    reasons: dict[str, list[str]] = {}
    for p in files:
        found = []
        for m in VIEW_UNITY_PAT.finditer(code[p]):
            name = next(g for g in m.groups() if g)
            name = re.sub(r"\s+", "", name)
            if name not in found:
                found.append(name)
        if found:
            reasons[p] = [f"{n} 사용" for n in found]
    while True:
        unity_types: set[str] = set()
        for p in reasons:
            unity_types |= tops[p]
        namespaces = view_namespaces([p for p in files if p not in reasons], code)
        changed = False
        for p in files:
            if p in reasons:
                continue
            why = [f"Unity 전용 View 형식 {n}" for n in sorted(((idents[p] - own[p]) | tops[p]) & unity_types)]
            why += [f"이름공간 {ns}에 View 모델이 없다" for ns in VIEW_USING_PAT.findall(code[p]) if ns not in namespaces]
            if why:
                reasons[p] = why
                changed = True
        if not changed:
            break
    models = [p for p in files if p not in reasons]
    return models, [(p, reasons[p]) for p in files if p in reasons], unity_types, namespaces


def view_namespaces(paths: list[str], code: dict[str, str]) -> set[str]:
    """파일들이 선언한 이름공간과 그 윗 이름공간."""
    out: set[str] = set()
    for p in paths:
        for ns in NAMESPACE_PAT.findall(code[p]):
            parts = ns.split(".")
            for i in range(1, len(parts) + 1):
                out.add(".".join(parts[:i]))
    return out


def classify(view: tuple | None = None) -> tuple[list[str], list[tuple[str, list[str]]]]:
    """(포함 파일, [(제외 파일, 이유들)])."""
    shim = shim_members()
    unity = unity_type_names() - project_type_names()
    _, _, view_unity_types, view_ns = view if view is not None else classify_view()
    included: list[str] = []
    excluded: list[tuple[str, list[str]]] = []
    for path in sorted(glob.glob(os.path.join(TESTS_DIR, "**", "*.cs"), recursive=True)):
        with open(path, "r", encoding="utf-8-sig", errors="replace") as f:
            code = strip_code(f.read())
        reasons: list[str] = []
        for ns, why in FORBIDDEN_NAMESPACES:
            if re.search(r"\b" + re.escape(ns) + r"\b", code):
                reasons.append(why)
        # View는 Unity 전용 형식을 쓰거나, View 모델이 없는 이름공간을 쓰면 뺀다.
        if re.search(r"\bTalehold\s*\.\s*View\b", code):
            own = set(DECL_PAT.findall(code))
            for n in sorted((set(IDENT_PAT.findall(code)) - own) & view_unity_types):
                reasons.append(f"Unity 전용 View 형식 {n}")
            for ns in VIEW_USING_PAT.findall(code):
                if ns not in view_ns:
                    reasons.append(f"이름공간 {ns}에 View 모델이 없다")
        # UnityEngine.하위이름 (UnityEngine.UI, UnityEngine.TestTools, UnityEngine.Vector3 …)
        for sub in sorted(set(re.findall(r"\bUnityEngine\s*\.\s*(\w+)", code))):
            if sub not in shim:
                reasons.append(f"UnityEngine.{sub}")
        # using UnityEngine; 아래에서 쓰는 Unity 형식 이름
        if re.search(r"\busing\s+UnityEngine\s*;", code):
            local = local_member_names(code)
            for m in re.finditer(r"(?<![\w.])([A-Z]\w*)\b(?!\s*=(?!=))(?!\s*:(?!:))", code):
                name = m.group(1)
                if name not in unity:
                    continue
                if name in shim or name in local:
                    continue
                why = f"Unity 형식 {name} (대역 없음)"
                if why not in reasons:
                    reasons.append(why)
            # 대역 형식이라도 대역에 없는 멤버를 쓰면 뺀다.
            for t, ms in shim.items():
                for m in re.finditer(r"(?<![\w.])" + t + r"\s*\.\s*(\w+)", code):
                    if m.group(1) not in ms:
                        why = f"대역에 없는 {t}.{m.group(1)}"
                        if why not in reasons:
                            reasons.append(why)
        if reasons:
            excluded.append((path, reasons))
        else:
            included.append(path)
    return included, excluded


def msbuild_escape(path: str) -> str:
    """MSBuild 항목 경로의 특수 문자를 %XX로 바꾼다."""
    for ch, code in (("%", "%25"), ("$", "%24"), ("@", "%40"), ("'", "%27"), (";", "%3B"), ("?", "%3F"), ("*", "%2A")):
        path = path.replace(ch, code)
    return path


def write_exclusions(wd: str, excluded: list[tuple[str, list[str]]]) -> str:
    return write_items(wd, "excluded.props", "FastloopExcluded", excluded)


def write_view_models(wd: str, models: list[str]) -> str:
    return write_items(wd, "view-models.props", "FastloopViewModel", [(p, []) for p in models])


def write_items(wd: str, name: str, item: str, entries: list[tuple[str, list[str]]]) -> str:
    path = os.path.join(wd, name)
    lines = [
        "<Project>",
        "  <!-- fast.py가 만든다. 손으로 고치지 않는다. -->",
        "  <ItemGroup>",
    ]
    for p, reasons in entries:
        esc = msbuild_escape(p).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace('"', "&quot;")
        why = "; ".join(reasons).replace("--", "- -")
        lines.append(f'    <{item} Include="{esc}" />' + (f" <!-- {why} -->" if why else ""))
    lines += ["  </ItemGroup>", "</Project>", ""]
    text = "\n".join(lines)
    # 내용이 같으면 다시 쓰지 않는다(증분 빌드가 깨지지 않게).
    if os.path.exists(path):
        with open(path, "r", encoding="utf-8") as f:
            if f.read() == text:
                return path
    with open(path, "w", encoding="utf-8") as f:
        f.write(text)
    return path


def cmd_excluded(args: argparse.Namespace) -> int:
    view = classify_view()
    models, view_unity = view[0], view[1]
    included, excluded = classify(view)
    print(f"빠른 고리에 드는 테스트 파일 {len(included)}개, Unity에서만 도는 파일 {len(excluded)}개")
    print(f"View 파일 {len(models) + len(view_unity)}개 가운데 View 모델 {len(models)}개, Unity 전용 {len(view_unity)}개\n")
    for p, reasons in excluded:
        print(f"- {rel(p)}: {', '.join(reasons)}")
    if args.view:
        print("\nUnity 전용 View 파일:")
        for p, reasons in view_unity:
            print(f"- {rel(p)}: {', '.join(reasons[:4])}{' …' if len(reasons) > 4 else ''}")
    if args.included:
        print("\n포함한 테스트:")
        for p in included:
            print(f"- {rel(p)}")
        print("\nView 모델:")
        for p in models:
            print(f"- {rel(p)}")
    return 0


# ---------------------------------------------------------------- 빌드·런타임

def editor_version() -> str:
    with open(os.path.join(ROOT, "ProjectSettings", "ProjectVersion.txt"), "r", encoding="utf-8") as f:
        for line in f:
            if line.startswith("m_EditorVersion:"):
                return line.split(":", 1)[1].strip()
    fail("ProjectVersion.txt에서 에디터 버전을 찾지 못했다")


def unity_editor_dir() -> str:
    """Unity 설치의 Editor 폴더. TALEHOLD_UNITY(Unity.exe 경로)가 있으면 그 옆을 본다."""
    override = os.environ.get("TALEHOLD_UNITY")
    if override:
        return os.path.dirname(override)
    return rf"C:\Program Files\Unity\Hub\Editor\{editor_version()}\Editor"


def unity_mono_problem() -> str | None:
    """Unity의 64비트 Mono 런타임을 쓸 수 없으면 그 까닭, 쓸 수 있으면 None."""
    if struct.calcsize("P") * 8 != 64:
        return "파이썬이 64비트가 아니다 (Unity의 Mono 런타임은 64비트다)"
    runtime = os.path.join(unity_editor_dir(), "Data", "MonoBleedingEdge", "EmbedRuntime", "mono-2.0-bdwgc.dll")
    if not os.path.isfile(runtime):
        return f"Unity의 Mono 런타임을 찾지 못했다 ({runtime}). 위치가 다르면 TALEHOLD_UNITY에 Unity.exe 경로를 넣는다"
    return None


def pick_runtime(arg: str) -> tuple[str, str | None]:
    """('mono', Unity Editor 폴더) 또는 ('core', None)."""
    if arg == "core":
        return "core", None
    problem = unity_mono_problem()
    if problem is None:
        return "mono", unity_editor_dir()
    if arg == "mono":
        fail(problem)
    print(f"[주의] {problem}. dotnet(CoreCLR)으로 돈다. 실수 끝자리가 Unity와 달라 "
          "골든 해시·헤드리스 지표가 Unity와 갈린다 (Tools/fastloop/README.md '런타임').", file=sys.stderr)
    return "core", None


def mono_cmd(editor_dir: str, dll: str, *args: str) -> list[str]:
    """Unity의 64비트 Mono로 dll을 돌리는 명령줄."""
    return [sys.executable, MONO_HOST, editor_dir, *UNITY_JIT_OPTIONS, dll, *args]


def dotnet_env() -> dict[str, str]:
    env = dict(os.environ)
    env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    env["DOTNET_NOLOGO"] = "1"
    env["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1"
    env["TALEHOLD_ROOT"] = ROOT
    return env


def build(proj: str, wd: str, framework: str | None = None, extra: list[str] | None = None) -> None:
    cmd = ["dotnet", "build", proj, "-c", CONFIG, "-nologo", "-v", "q", "-clp:NoSummary",
           f"-p:FastloopOut={wd}{os.sep}", *(["-f", framework] if framework else []), *(extra or [])]
    res = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=dotnet_env())
    if res.returncode == 0:
        return
    output = res.stdout + res.stderr
    errors: list[str] = []
    for line in output.splitlines():
        if re.search(r"error (CS|MSB|NU|NETSDK)\d+", line):
            line = line.strip().replace(ROOT + os.sep, "")
            line = re.sub(r"\s*\[[^\]]*\.csproj(::TargetFramework=[^\]]*)?\]$", "", line)
            if line not in errors:
                errors.append(line)
    print("\n컴파일 오류:", file=sys.stderr)
    for e in (errors or output.strip().splitlines()[-20:])[:20]:
        print(f"  {e}", file=sys.stderr)
    if len(errors) > 20:
        print(f"  … 외 {len(errors) - 20}줄", file=sys.stderr)
    fail("컴파일하지 못했다. 위 오류를 본다")


def bin_dir(wd: str, project: str, framework: str) -> str:
    return os.path.join(wd, "bin", project, CONFIG, framework)


# ---------------------------------------------------------------- test

def report(results: list[tuple[str, str, str]], seconds: float, runtime: str) -> int:
    """results: (상태, 이름, 메시지). 상태는 Passed·Failed·Skipped·Inconclusive·Warning."""
    passed = [r for r in results if r[0] == "Passed"]
    failed = [r for r in results if r[0] == "Failed"]
    skipped = [r for r in results if r[0] not in ("Passed", "Failed")]
    print(f"Fast {len(passed)}/{len(results)} 통과 (실패 {len(failed)}, 건너뜀 {len(skipped)}) · {seconds:.0f}초 · {runtime}")
    if failed:
        print("\n실패한 테스트:")
        for _, name, msg in failed:
            print(f"- {name}")
            for line in msg.strip().splitlines()[:6]:
                print(f"    {line.rstrip()}")
    return 1 if failed else 0


def run_tests_mono(wd: str, mono: str, filt: str | None) -> list[tuple[str, str, str]]:
    runner_dir = bin_dir(wd, "Talehold.Fastloop.MonoRunner", "netstandard2.1")
    out = os.path.join(wd, "TestResults", "mono-results.tsv")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    if os.path.exists(out):
        os.remove(out)  # 옛 결과를 새 결과로 착각하지 않게 먼저 지운다
    cmd = mono_cmd(mono, os.path.join(runner_dir, "Talehold.Fastloop.MonoRunner.dll"),
                   os.path.join(runner_dir, "Talehold.Tests.EditMode.dll"), out)
    if filt:
        cmd += ["--filter", filt]
    res = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=dotnet_env())
    if res.returncode != 0 or not os.path.exists(out):
        print((res.stdout + res.stderr).strip()[-3000:], file=sys.stderr)
        fail("Mono 실행기가 결과를 내지 못했다")
    print(f"결과: {out}")
    results = []
    with open(out, "r", encoding="utf-8") as f:
        for line in f:
            parts = line.rstrip("\n").split("\t")
            if len(parts) >= 2:
                results.append((parts[0], parts[1], (parts[2] if len(parts) > 2 else "").replace("\\n", "\n")))
    return results


def run_tests_core(wd: str, filt: str | None) -> list[tuple[str, str, str]]:
    results_dir = os.path.join(wd, "TestResults")
    trx = os.path.join(results_dir, "fast.trx")
    if os.path.exists(trx):
        os.remove(trx)
    cmd = ["dotnet", "test", TEST_PROJ, "--no-build", "-c", CONFIG, "-f", "net10.0", "-nologo", "-v", "q",
           f"-p:FastloopOut={wd}{os.sep}", "--results-directory", results_dir, "--logger", "trx;LogFileName=fast.trx"]
    if filt:
        # 식 기호가 없으면 '전체 이름에 들어 있음'으로 거른다(Mono 쪽은 정규식).
        cmd += ["--filter", filt if re.search(r"[=~!&|]", filt) else f"FullyQualifiedName~{filt}"]
    res = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=dotnet_env())
    if not os.path.exists(trx):
        print((res.stdout + res.stderr).strip()[-3000:], file=sys.stderr)
        fail("결과 파일(trx)이 생기지 않았다")
    print(f"결과: {trx}")
    root = ET.parse(trx).getroot()
    ns = {"t": root.tag.split("}")[0].strip("{")}
    results = []
    for r in root.findall(".//t:UnitTestResult", ns):
        outcome = r.get("outcome", "")
        status = "Passed" if outcome == "Passed" else "Failed" if outcome in ("Failed", "Error", "Timeout", "Aborted") else "Skipped"
        msg = r.find("./t:Output/t:ErrorInfo/t:Message", ns)
        results.append((status, r.get("testName", ""), msg.text if msg is not None and msg.text else ""))
    return results


def cmd_test(args: argparse.Namespace) -> int:
    start = time.time()
    wd = work_dir()
    runtime, mono = pick_runtime(args.runtime)
    view = classify_view()
    included, excluded = classify(view)
    write_view_models(wd, view[0])
    write_exclusions(wd, excluded)
    print(f"테스트 파일 {len(included)}개 포함, {len(excluded)}개 제외(Unity 전용, 목록: fast.py excluded) · "
          f"View 모델 {len(view[0])}개 포함, {len(view[1])}개 제외", flush=True)
    extra = [f"-p:FASTLOOP_SERIAL={'1' if args.serial else '0'}"]
    if runtime == "mono":
        build(RUNNER_PROJ, wd, None, extra)
    else:
        build(TEST_PROJ, wd, "net10.0", extra)
    print(f"빌드 {time.time() - start:.0f}초", flush=True)
    results = run_tests_mono(wd, mono, args.filter) if runtime == "mono" else run_tests_core(wd, args.filter)
    if not results:
        print("거른 결과 테스트가 하나도 없다.", file=sys.stderr)
        return 2
    return report(results, time.time() - start, "Mono 64비트" if runtime == "mono" else "CoreCLR")


# ---------------------------------------------------------------- headless

def cmd_headless(args: argparse.Namespace) -> int:
    start = time.time()
    wd = work_dir()
    runtime, mono = pick_runtime(args.runtime)
    framework = "netstandard2.1" if runtime == "mono" else "net10.0"
    build(HEADLESS_PROJ, wd, framework)
    dll = os.path.join(bin_dir(wd, "Talehold.Fastloop.Headless", framework), "Talehold.Fastloop.Headless.dll")
    if not os.path.exists(dll):
        fail(f"빌드 결과가 없다: {dll}")
    if args.out:
        out = os.path.abspath(args.out)
    else:
        out = os.path.join(tempfile.gettempdir(), "talehold", f"fast-headless-{time.strftime('%Y%m%d-%H%M%S')}")
    os.makedirs(out, exist_ok=True)
    run_args = ["-data", os.path.join(ROOT, "Assets", "StreamingAssets", "Data"),
                "-seeds", str(args.seeds), "-days", str(args.days), "-bot", args.bot, "-out", out]
    cmd = mono_cmd(mono, dll, *run_args) if runtime == "mono" else ["dotnet", dll, *run_args]
    if args.campaign:
        cmd += ["-campaign", args.campaign]
    if args.facts:
        cmd += ["-facts", "1"]  # 사실 파일은 차례로 써야 해서 나란히 돌리지 않는다
    else:
        cmd += ["-jobs", str(args.jobs)]
    label = "Mono 64비트" if runtime == "mono" else "CoreCLR"
    print(f"빌드 {time.time() - start:.0f}초. 실행({label}): {args.seeds}시드 × {args.days}일, 봇 {args.bot}", flush=True)
    proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=dotnet_env())
    assert proc.stdout is not None
    for raw in proc.stdout:
        print(raw.decode("utf-8", errors="replace").rstrip(), flush=True)
    code = proc.wait()
    summary = os.path.join(out, "summary.md")
    print(f"끝 코드 {code}, 모두 {time.time() - start:.0f}초\n결과 폴더: {out}")
    if not os.path.exists(summary):
        fail("summary.md가 생기지 않았다")
    with open(summary, "r", encoding="utf-8", errors="replace") as f:
        print("\n" + f.read())
    return 0 if code == 0 else 2


# ---------------------------------------------------------------- unity-types

def cmd_unity_types(args: argparse.Namespace) -> int:
    """Unity 설치 폴더의 UnityEngine.*.xml 문서에서 UnityEngine 바로 아래 형식 이름을 뽑는다."""
    managed = args.managed
    if not managed:
        managed = os.path.join(unity_editor_dir(), "Data", "Managed", "UnityEngine")
    files = glob.glob(os.path.join(managed, "UnityEngine*.xml"))
    if not files:
        fail(f"Unity 문서 XML을 찾지 못했다: {managed} (--managed로 폴더를 준다)")
    names: set[str] = set()
    for p in files:
        with open(p, "r", encoding="utf-8", errors="replace") as f:
            for m in re.finditer(r'name="T:UnityEngine\.([A-Za-z_]\w*)(?:`\d+)?"', f.read()):
                names.add(m.group(1))
    with open(UNITY_TYPES_FILE, "w", encoding="utf-8", newline="\n") as f:
        f.write("# UnityEngine 네임스페이스 바로 아래 public 형식 이름. fast.py가 테스트 포함·제외를 판정할 때 쓴다.\n")
        f.write("# 만든 법: python Tools/agent/fast.py unity-types (Unity 설치의 Managed/UnityEngine/UnityEngine*.xml)\n")
        for n in sorted(names):
            f.write(n + "\n")
    print(f"{len(names)}개 이름 → {rel(UNITY_TYPES_FILE)}")
    return 0


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass

    ap = argparse.ArgumentParser(description="빠른 고리 (dotnet, Unity 없이)")
    sub = ap.add_subparsers(dest="cmd", required=True)

    t = sub.add_parser("test", help="빌드하고 테스트를 돌린다")
    t.add_argument("--filter", help="이름 일부(FullyQualifiedName~이름). '='·'~'가 있으면 dotnet test --filter 식 그대로")
    t.add_argument("--serial", action="store_true", help="테스트 클래스를 나란히 돌리지 않는다 (Unity처럼 차례로)")
    t.add_argument("--runtime", choices=["auto", "mono", "core"], default="auto",
                   help="auto(기본): Unity의 64비트 Mono 런타임이 있으면 그것으로. mono: 없으면 멈춘다. "
                        "core: dotnet test(CoreCLR), 빠르지만 실수 끝자리가 Unity와 다르다")
    t.set_defaults(func=cmd_test)

    e = sub.add_parser("excluded", help="Unity에서만 도는 테스트 파일과 이유")
    e.add_argument("--included", action="store_true", help="포함한 테스트 파일과 View 모델 파일도 보인다")
    e.add_argument("--view", action="store_true", help="Unity 전용 View 파일과 이유도 보인다")
    e.set_defaults(func=cmd_excluded)

    h = sub.add_parser("headless", help="헤드리스 측정 (08 8.9), Unity HeadlessRunner와 같은 지표")
    h.add_argument("--seeds", type=int, default=4)
    h.add_argument("--days", type=int, default=7)
    h.add_argument("--bot", default="basic", help="idle | basic | builder | lever_all (basic + 날마다 성주의 식탁, 24.15)")
    h.add_argument("--campaign", help="캠페인 ID 또는 none (기본: 러너 기본값 first_winter)")
    h.add_argument("--facts", action="store_true", help="facts.jsonl도 쓴다 (18.5)")
    h.add_argument("--out", help="결과 폴더 (기본: 임시 폴더)")
    h.add_argument("--runtime", choices=["auto", "mono", "core"], default="auto", help="test와 같다")
    h.add_argument("--jobs", type=int, default=os.cpu_count() or 1, help="시드를 몇 개씩 나란히 돌릴지 (기본: 코어 수, 1 = Unity처럼 차례로)")
    h.set_defaults(func=cmd_headless)

    u = sub.add_parser("unity-types", help="Unity 형식 이름 목록을 다시 만든다 (Unity 설치 필요)")
    u.add_argument("--managed", help="Unity의 Editor/Data/Managed/UnityEngine 폴더")
    u.set_defaults(func=cmd_unity_types)

    args = ap.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
