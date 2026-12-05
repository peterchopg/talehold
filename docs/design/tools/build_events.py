# -*- coding: utf-8 -*-
"""
사건 묶음 파일 도구 (명세 18.6).

묶음 파일 docs/design/events/{묶음}.json이 스토리렛 사건의 설계 원본이다. 이 도구가 거기서
게임이 읽는 파일(storylets/gen_{묶음}.json, strings/ko/gen_{묶음}.json)과 엑셀 "사건 목록" 줄을 만든다.

실행 (저장소 뿌리에서, python -B -X utf8):
  build_events.py --write            묶음마다 gen_ 파일 둘을 다시 쓴다. 새 파일이면 .meta도 만든다.
  build_events.py --check            아무것도 쓰지 않고 검사만 한다. 어긋나면 끝 코드 1.
  build_events.py --xlsx [경로]      엑셀 "사건 목록"의 그 ID 줄을 묶음 값으로 덮어쓰고 없는 ID는 끝에 더한다.
  build_events.py --selftest         임시 폴더의 가짜 저장소로 도구 자체를 시험한다.
  build_events.py --import-storylets <스토리렛 파일> --strings <문자열 파일> --bundle <이름>
                  [--ids-prefix dinner_] [--out 경로] [--title 글] [--spec 절] [--force]
                                     옛 스토리렛 파일의 사건을 묶음 파일로 옮긴다(옮기기 도우미). 옛 파일은 지우지 않는다.
  --root 경로                        저장소 뿌리를 바꾼다(시험용).

표준 라이브러리만 쓴다. openpyxl은 --xlsx와 옮기기 도우미(엑셀 글 읽기)에서만 불러온다.
"""
import argparse
import hashlib
import json
import re
import shutil
import sys
import tempfile
from copy import copy
from pathlib import Path

DEFAULT_ROOT = Path(__file__).resolve().parents[3]

STATUSES = ("있음", "고침", "계획", "제안")
EXPORTED = ("있음", "고침")
DESIGN_KEYS = ("group", "kind", "ladder", "trigger", "basis", "weight", "actorTraits", "targetTraits",
               "stress", "results", "next", "lever", "spec", "terrain")
BUNDLE_KEYS = ("bundle", "title", "spec", "strings", "events")
EVENT_KEYS = ("id", "name", "status", "design", "storylet", "strings", "bubble")
NAME_RE = re.compile(r"^[a-z0-9_]+$")
GEN_PREFIX = "gen_"
SHEET = "사건 목록"
# 엑셀 "사건 목록" 머리글 → 묶음 칸 (18.2, 18.6)
COLUMNS = (("ID", "id"), ("이름", "name"), ("범주", "group"), ("종류", "kind"), ("사다리(17.3)", "ladder"),
           ("계기", "trigger"), ("조건·근거 (N1·N2)", "basis"), ("기본 가중치·확률", "weight"),
           ("시도 쪽 성격 배수", "actorTraits"), ("받는 쪽 성격·성공률", "targetTraits"), ("스트레스 영향", "stress"),
           ("그 밖의 결과", "results"), ("고리 (다음 사건)", "next"), ("손잡이", "lever"), ("상태", "status"),
           ("명세", "spec"), ("지형 조건", "terrain"))
DEFAULT_META = ("fileFormatVersion: 2\nguid: {guid}\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n"
                "  assetBundleName: \n  assetBundleVariant: \n")

FIX_WRITE = "build_events.py --write를 돌린다"


class Paths:
    def __init__(self, root):
        self.root = Path(root).resolve()
        self.events = self.root / "docs" / "design" / "events"
        self.data = self.root / "Assets" / "StreamingAssets" / "Data"
        self.storylets = self.data / "storylets"
        self.strings_file = self.data / "strings" / "ko.json"
        self.strings_dir = self.data / "strings" / "ko"
        self.balance = self.data / "balance.json"
        self.xlsx = self.root / "docs" / "design" / "talehold-events.xlsx"

    def rel(self, p):
        try:
            return Path(p).resolve().relative_to(self.root).as_posix()
        except ValueError:
            return Path(p).as_posix()

    def gen_storylets(self, name):
        return self.storylets / (GEN_PREFIX + name + ".json")

    def gen_strings(self, name):
        return self.strings_dir / (GEN_PREFIX + name + ".json")


class Issues:
    def __init__(self):
        self.errors = []
        self.warnings = []

    @staticmethod
    def fmt(bundle, file, eid, msg, fix):
        text = "[%s] %s: %s: %s" % (bundle or "-", file or "-", eid or "-", msg)
        return text + (" → " + fix if fix else "")

    def error(self, bundle, file, eid, msg, fix=None):
        self.errors.append(self.fmt(bundle, file, eid, msg, fix))

    def warn(self, bundle, file, eid, msg, fix=None):
        self.warnings.append(self.fmt(bundle, file, eid, msg, fix))


# ---------------------------------------------------------------- 읽기·쓰기

def read_json(path, dups=None):
    """JSON을 읽는다. dups 목록을 주면 한 객체 안에서 겹친 키를 거기에 모은다."""
    def hook(pairs):
        seen = {}
        for k, v in pairs:
            if k in seen and dups is not None:
                dups.append(k)
            seen[k] = v
        return seen
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f, object_pairs_hook=hook)


def dumps(obj):
    return (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


def read_norm(path):
    """만든 파일을 비교할 때 쓴다. 체크아웃이 줄 끝을 CRLF로 바꿔도 같게 본다."""
    return path.read_bytes().replace(b"\r\n", b"\n")


def meta_guid(paths, target):
    return hashlib.md5(paths.rel(target).encode("utf-8")).hexdigest()


def write_meta(paths, target):
    """새 파일의 .meta를 같은 폴더의 기존 .json.meta를 본떠 만든다. 이미 있으면 건드리지 않는다."""
    meta = target.with_name(target.name + ".meta")
    if meta.exists():
        return False
    guid = meta_guid(paths, target)
    templates = sorted(p for p in target.parent.glob("*.json.meta") if not p.name.startswith(GEN_PREFIX))
    if templates:
        text = templates[0].read_bytes().decode("utf-8").replace("\r\n", "\n")
        text, n = re.subn(r"(?m)^guid: .*$", "guid: " + guid, text)
        if n != 1:
            text = DEFAULT_META.format(guid=guid)
    else:
        text = DEFAULT_META.format(guid=guid)
    meta.write_bytes(text.encode("utf-8"))
    return True


# ---------------------------------------------------------------- 묶음 읽기와 구조 검사

def bundle_files(paths):
    if not paths.events.is_dir():
        return []
    return sorted(p for p in paths.events.glob("*.json") if p.is_file())


def is_text_map(v):
    return isinstance(v, dict) and all(isinstance(k, str) and isinstance(x, str) for k, x in v.items())


def load_bundle(paths, path, iss):
    """묶음 하나를 읽고 구조를 본다. 쓰기를 막는 문제가 있으면 None."""
    stem = path.stem
    rel = paths.rel(path)
    before = len(iss.errors)
    dups = []
    try:
        b = read_json(path, dups)
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as e:
        iss.error(stem, rel, None, "JSON으로 읽지 못했다 (%s)" % e, "문법을 고친다")
        return None
    for k in sorted(set(dups)):
        iss.error(stem, rel, None, "키 '%s'가 한 객체 안에 두 번 나온다" % k, "하나만 남긴다")
    if not isinstance(b, dict):
        iss.error(stem, rel, None, "묶음 파일의 맨 위는 객체여야 한다", "18.6의 꼴을 따른다")
        return None
    for k in b:
        if k not in BUNDLE_KEYS:
            iss.error(stem, rel, None, "모르는 칸 '%s'" % k, "쓸 수 있는 칸: " + ", ".join(BUNDLE_KEYS))
    name = b.get("bundle")
    if not isinstance(name, str) or not NAME_RE.match(name):
        iss.error(stem, rel, None, "bundle 이름 %r은 [a-z0-9_]+ 꼴이어야 한다" % (name,), "소문자·숫자·밑줄만 쓴다")
    elif name != stem:
        iss.error(stem, rel, None, "bundle 이름 '%s'가 파일 이름 '%s'와 다르다" % (name, stem), "둘을 같게 맞춘다")
    if not NAME_RE.match(stem):
        iss.error(stem, rel, None, "파일 이름 '%s'는 [a-z0-9_]+ 꼴이어야 한다" % stem, "파일 이름을 바꾼다")
    for k in ("title", "spec"):
        if k in b and not isinstance(b[k], str):
            iss.error(stem, rel, None, "%s는 글이어야 한다" % k)
    if "strings" in b and not is_text_map(b["strings"]):
        iss.error(stem, rel, None, "묶음 머리의 strings는 키 → 문장(글) 객체여야 한다")
    events = b.get("events")
    if not isinstance(events, list):
        iss.error(stem, rel, None, "events 목록이 없다", "\"events\": [...]를 넣는다")
        events = []
    seen_keys = {k: "묶음 머리" for k in (b.get("strings") or {})} if is_text_map(b.get("strings")) else {}
    for i, ev in enumerate(events):
        if not isinstance(ev, dict):
            iss.error(stem, rel, "#%d" % (i + 1), "사건은 객체여야 한다")
            continue
        eid = ev.get("id")
        tag = eid if isinstance(eid, str) and eid else "#%d" % (i + 1)
        if not isinstance(eid, str) or not eid:
            iss.error(stem, rel, tag, "id가 없다", "스토리렛 ID를 id에 적는다")
        for k in ev:
            if k not in EVENT_KEYS:
                iss.error(stem, rel, tag, "모르는 칸 '%s'" % k, "쓸 수 있는 칸: " + ", ".join(EVENT_KEYS))
        if not isinstance(ev.get("name"), str):
            iss.error(stem, rel, tag, "name(이름, 글)이 없다", "엑셀 '이름' 열의 글을 적는다")
        status = ev.get("status")
        if status not in STATUSES:
            iss.error(stem, rel, tag, "status %r는 %s 가운데 하나여야 한다" % (status, "·".join(STATUSES)))
        design = ev.get("design")
        if not isinstance(design, dict):
            iss.error(stem, rel, tag, "design 객체가 없다", "18.6의 열네 칸을 넣는다(모르면 빈 글)")
        else:
            missing = [k for k in DESIGN_KEYS if k not in design]
            unknown = [k for k in design if k not in DESIGN_KEYS]
            if missing:
                iss.error(stem, rel, tag, "design에 빠진 칸: " + ", ".join(missing), "빈 글(\"\")이라도 넣는다")
            if unknown:
                iss.error(stem, rel, tag, "design에 모르는 칸: " + ", ".join(unknown),
                          "칸 이름은 18.6 표: " + ", ".join(DESIGN_KEYS))
            bad = [k for k in DESIGN_KEYS if k in design and not isinstance(design[k], str)]
            if bad:
                iss.error(stem, rel, tag, "design 칸은 글이어야 한다: " + ", ".join(bad))
        st = ev.get("storylet")
        if st is not None and not isinstance(st, dict):
            iss.error(stem, rel, tag, "storylet은 객체여야 한다")
        elif isinstance(st, dict) and "id" in st:
            iss.error(stem, rel, tag, "storylet 안에 id를 쓰지 않는다. 도구가 사건 id를 넣는다", "storylet의 id 칸을 지운다")
        if status in EXPORTED and not isinstance(st, dict):
            iss.error(stem, rel, tag, "상태가 '%s'인데 storylet이 없다" % status,
                      "storylet을 넣거나 상태를 '계획'으로 둔다")
        strs = ev.get("strings", {})
        if not is_text_map(strs):
            iss.error(stem, rel, tag, "strings는 키 → 문장(글) 객체여야 한다")
        else:
            for k in strs:
                if k in seen_keys:
                    iss.error(stem, rel, tag, "문자열 키 '%s'가 이 묶음의 %s에도 있다" % (k, seen_keys[k]), "한 곳에만 둔다")
                else:
                    seen_keys[k] = "사건 " + tag
        bub = ev.get("bubble")
        if bub is not None and not (isinstance(bub, dict) and isinstance(bub.get("lineKey"), str)):
            iss.error(stem, rel, tag, "bubble은 lineKey(글)가 있는 객체여야 한다")
    if len(iss.errors) > before:
        return None
    return b


def render(bundle):
    """묶음 → (스토리렛 목록, 문자열 객체). 계획·제안 사건은 빠진다."""
    storylets = []
    strings = dict(bundle.get("strings") or {})
    for ev in bundle["events"]:
        if ev["status"] not in EXPORTED:
            continue
        item = {"id": ev["id"]}
        item.update(ev["storylet"])
        storylets.append(item)
        strings.update(ev.get("strings") or {})
    return storylets, strings


def expected_outputs(paths, bundle):
    """{경로: 바이트}. 내보낼 것이 없는 파일은 넣지 않는다."""
    storylets, strings = render(bundle)
    out = {}
    if storylets:
        out[paths.gen_storylets(bundle["bundle"])] = dumps(storylets)
    if strings:
        out[paths.gen_strings(bundle["bundle"])] = dumps(strings)
    return out


# ---------------------------------------------------------------- --check

def hand_storylet_ids(paths, iss):
    ids = {}
    if not paths.storylets.is_dir():
        return ids
    for p in sorted(paths.storylets.glob("*.json")):
        if p.name.startswith(GEN_PREFIX):
            continue
        try:
            data = read_json(p)
        except (OSError, UnicodeDecodeError, json.JSONDecodeError) as e:
            iss.error(None, paths.rel(p), None, "스토리렛 파일을 읽지 못했다 (%s)" % e)
            continue
        for s in data if isinstance(data, list) else []:
            if isinstance(s, dict) and isinstance(s.get("id"), str):
                ids.setdefault(s["id"], p.name)
    return ids


def hand_string_keys(paths, iss):
    keys = {}
    files = []
    if paths.strings_file.is_file():
        files.append(paths.strings_file)
    if paths.strings_dir.is_dir():
        files += sorted(p for p in paths.strings_dir.glob("*.json") if not p.name.startswith(GEN_PREFIX))
    for p in files:
        try:
            data = read_json(p)
        except (OSError, UnicodeDecodeError, json.JSONDecodeError) as e:
            iss.error(None, paths.rel(p), None, "문자열 파일을 읽지 못했다 (%s)" % e)
            continue
        for k in data if isinstance(data, dict) else {}:
            keys.setdefault(k, paths.rel(p))
    return keys


def balance_facts(paths, iss):
    try:
        b = read_json(paths.balance)
        return b.get("bubbles", {}).get("facts", {}) or {}
    except (OSError, UnicodeDecodeError, json.JSONDecodeError, AttributeError) as e:
        iss.error(None, paths.rel(paths.balance), None, "balance.json을 읽지 못했다 (%s)" % e)
        return {}


def check(paths):
    """검사만 한다. Issues를 돌려준다."""
    iss = Issues()
    files = bundle_files(paths)
    bundles = []
    for p in files:
        b = load_bundle(paths, p, iss)
        if b is not None:
            bundles.append((p, b))

    stems = {p.stem for p in files}
    # 남은 gen_ 파일: 묶음이 없거나, 묶음이 그 파일로 내보낼 것이 없는데 남아 있다.
    expected_all = {}
    for p, b in bundles:
        expected_all.update(expected_outputs(paths, b))
    for folder in (paths.storylets, paths.strings_dir):
        if not folder.is_dir():
            continue
        for g in sorted(folder.glob(GEN_PREFIX + "*.json")):
            name = g.stem[len(GEN_PREFIX):]
            if g not in expected_all and (name not in stems or name in {p.stem for p, _ in bundles}):
                why = "묶음 파일이 없다" if name not in stems else "묶음에 이 파일로 내보낼 것이 없다"
                iss.error(name, paths.rel(g), None, "남은 파일: %s" % why, "이 파일과 .meta를 지운다")
        for m in sorted(folder.glob(GEN_PREFIX + "*.json.meta")):
            if not m.with_name(m.name[:-5]).exists():
                iss.error(m.name[len(GEN_PREFIX):-10], paths.rel(m), None, "짝 없는 .meta가 남았다", "이 .meta를 지운다")

    # 만든 파일이 묶음과 같은가
    for path, data in sorted(expected_all.items()):
        name = path.stem[len(GEN_PREFIX):]
        rel = paths.rel(path)
        if not path.exists():
            iss.error(name, rel, None, "만든 파일이 없다", FIX_WRITE)
            continue
        if read_norm(path) != data:
            iss.error(name, rel, None, "만든 파일이 묶음과 다르다 (손으로 고쳤거나 만들기를 잊었다)",
                      "고칠 것은 묶음 파일이다. " + FIX_WRITE)
        if not path.with_name(path.name + ".meta").exists():
            iss.error(name, rel, None, ".meta가 없다", FIX_WRITE)

    hand_ids = hand_storylet_ids(paths, iss)
    hand_keys = hand_string_keys(paths, iss)
    facts = balance_facts(paths, iss)
    id_owner, key_owner = {}, {}
    for p, b in bundles:
        name, rel = b["bundle"], paths.rel(p)
        for k in b.get("strings") or {}:
            if k in hand_keys:
                iss.error(name, rel, None, "문자열 키 '%s'가 %s에도 있다" % (k, hand_keys[k]), "한 곳에서 지운다")
            elif k in key_owner and key_owner[k] != name:
                iss.error(name, rel, None, "문자열 키 '%s'가 묶음 '%s'에도 있다" % (k, key_owner[k]), "한 묶음에만 둔다")
            key_owner.setdefault(k, name)
        for ev in b["events"]:
            eid, status = ev["id"], ev["status"]
            if eid in id_owner:
                iss.error(name, rel, eid, "사건 ID가 묶음 '%s'에도 있다" % id_owner[eid], "한 묶음에만 둔다")
            else:
                id_owner[eid] = name
            if eid in hand_ids:
                iss.error(name, rel, eid, "사건 ID가 손으로 쓴 스토리렛 파일 storylets/%s에도 있다" % hand_ids[eid],
                          "한 사건 ID는 한 곳에만 둔다. 옮겼으면 옛 파일의 그 줄을 지운다")
            strs = ev.get("strings") or {}
            for k in strs:
                if k in hand_keys:
                    iss.error(name, rel, eid, "문자열 키 '%s'가 %s에도 있다" % (k, hand_keys[k]),
                              "한 곳에서 지운다. 옮겼으면 옛 파일의 그 줄을 지운다")
                elif k in key_owner and key_owner[k] != name:
                    iss.error(name, rel, eid, "문자열 키 '%s'가 묶음 '%s'에도 있다" % (k, key_owner[k]), "한 묶음에만 둔다")
                key_owner.setdefault(k, name)
            if status in EXPORTED and ("story." + eid) not in strs:
                iss.error(name, rel, eid, "상태가 '%s'인데 문장 story.%s가 strings에 없다" % (status, eid),
                          "사건의 strings에 넣는다")
            bub = ev.get("bubble")
            if bub is not None and bub["lineKey"] not in strs:
                iss.error(name, rel, eid, "bubble.lineKey '%s'가 이 사건의 strings에 없다" % bub["lineKey"],
                          "strings에 그 키를 넣거나 lineKey를 고친다")
            if status in EXPORTED:
                fact = facts.get("story." + eid)
                if bub is not None and fact != bub:
                    iss.error(name, rel, eid, "bubble이 balance.json bubbles.facts의 story.%s와 다르다 (%s)"
                              % (eid, "balance.json에 없다" if fact is None else json.dumps(fact, ensure_ascii=False)),
                              "balance.json은 도구가 고치지 않는다. 둘을 손으로 맞춘다")
                elif bub is None and fact is not None:
                    iss.error(name, rel, eid, "balance.json에 말풍선 story.%s가 있는데 묶음에 bubble이 없다" % eid,
                              "묶음에 bubble을 옮겨 적는다")
    return iss


# ---------------------------------------------------------------- --write

def write(paths):
    iss = Issues()
    bundles = []
    for p in bundle_files(paths):
        b = load_bundle(paths, p, iss)
        if b is not None:
            bundles.append(b)
    if iss.errors:
        return iss, [], True
    written = []
    for b in bundles:
        for path, data in expected_outputs(paths, b).items():
            path.parent.mkdir(parents=True, exist_ok=True)
            if not path.exists() or path.read_bytes() != data:
                path.write_bytes(data)
                written.append(paths.rel(path))
            if write_meta(paths, path):
                written.append(paths.rel(path) + ".meta")
    return iss, written, False


# ---------------------------------------------------------------- --xlsx

def cell_text(v):
    return "" if v is None else str(v)


def load_valid_bundles(paths):
    iss = Issues()
    bundles = [b for b in (load_bundle(paths, p, iss) for p in bundle_files(paths)) if b is not None]
    return iss, bundles


def update_xlsx(paths, xlsx_path):
    import openpyxl
    iss, bundles = load_valid_bundles(paths)
    if iss.errors:
        return iss, 0, 0
    wb = openpyxl.load_workbook(xlsx_path)
    if SHEET not in wb.sheetnames:
        iss.error(None, str(xlsx_path), None, "시트 '%s'가 없다" % SHEET)
        return iss, 0, 0
    ws = wb[SHEET]
    header = {}
    for c in ws[1]:
        if c.value is not None:
            header[str(c.value).strip()] = c.column
    missing = [h for h, _ in COLUMNS if h not in header]
    if missing:
        iss.error(None, str(xlsx_path), None, "머리글이 없다: " + ", ".join(missing), "18.2의 열 이름을 확인한다")
        return iss, 0, 0
    id_col = header["ID"]
    rows, last = {}, 1
    for r in range(2, ws.max_row + 1):
        v = cell_text(ws.cell(r, id_col).value).strip()
        if v:
            last = r
            if v in rows:
                iss.warn(None, SHEET, v, "ID가 %d행과 %d행에 겹친다. 앞 줄만 고친다" % (rows[v], r))
            else:
                rows[v] = r
    changed = added = 0
    for b in bundles:
        for ev in b["events"]:
            values = {"id": ev["id"], "name": ev["name"], "status": ev["status"]}
            values.update(ev["design"])
            r = rows.get(ev["id"])
            if r is None:
                last += 1
                r = last
                rows[ev["id"]] = r
                for h, _ in COLUMNS:
                    col = header[h]
                    src, dst = ws.cell(r - 1, col), ws.cell(r, col)
                    if src.has_style:
                        dst.font, dst.fill, dst.alignment = copy(src.font), copy(src.fill), copy(src.alignment)
                        dst.border, dst.number_format = copy(src.border), src.number_format
                        dst.protection = copy(src.protection)
                if ws.row_dimensions[r - 1].height is not None:
                    ws.row_dimensions[r].height = ws.row_dimensions[r - 1].height
                added += 1
                new_row = True
            else:
                new_row = False
            diff = False
            for h, key in COLUMNS:
                cell = ws.cell(r, header[h])
                if cell_text(cell.value) != values[key]:
                    cell.value = values[key] if values[key] != "" else None
                    diff = True
            if diff and not new_row:
                changed += 1
    if changed or added:
        wb.save(xlsx_path)
    return iss, changed, added


# ---------------------------------------------------------------- 옮기기 도우미

def read_sheet_rows(xlsx_path, iss):
    """엑셀 "사건 목록" → {ID: {칸: 글}}, ID 차례. 엑셀이나 openpyxl이 없으면 빈 값."""
    try:
        import openpyxl
    except ImportError:
        iss.warn(None, str(xlsx_path), None, "openpyxl이 없어 엑셀 글을 읽지 못했다. design은 빈 글로 둔다")
        return {}, []
    if not Path(xlsx_path).is_file():
        iss.warn(None, str(xlsx_path), None, "엑셀 파일이 없다. design은 빈 글로 둔다")
        return {}, []
    wb = openpyxl.load_workbook(xlsx_path, read_only=True, data_only=True)
    ws = wb[SHEET]
    it = ws.iter_rows(values_only=True)
    head = [cell_text(v).strip() for v in next(it)]
    index = {h: i for i, h in enumerate(head)}
    rows, order = {}, []
    for vals in it:
        row = {}
        for h, key in COLUMNS:
            i = index.get(h)
            row[key] = cell_text(vals[i]).strip() if i is not None and i < len(vals) else ""
        if row["id"] and row["id"] not in rows:
            rows[row["id"]] = row
            order.append(row["id"])
    wb.close()
    return rows, order


def import_storylets(paths, storylets_path, strings_path, bundle, prefix="", out=None, title="", spec="",
                     force=False, xlsx_path=None):
    iss = Issues()
    if not NAME_RE.match(bundle):
        iss.error(bundle, None, None, "묶음 이름은 [a-z0-9_]+ 꼴이어야 한다")
        return iss, None
    out = Path(out) if out else paths.events / (bundle + ".json")
    if out.exists() and not force:
        iss.error(bundle, str(out), None, "이미 있다", "다른 --out을 주거나 --force")
        return iss, None
    src = read_json(storylets_path)
    strings = read_json(strings_path)
    facts = balance_facts(paths, iss)
    rows, order = read_sheet_rows(xlsx_path or paths.xlsx, iss)

    all_ids = [s["id"] for s in src]
    chosen = [s for s in src if s["id"].startswith(prefix)]
    skipped = [i for i in all_ids if not i.startswith(prefix)]
    events = []

    def design_of(eid):
        row = rows.get(eid)
        if row is None:
            iss.warn(bundle, None, eid, "엑셀 '%s'에 줄이 없다. design은 빈 글로 둔다" % SHEET)
            return "", None, {k: "" for k in DESIGN_KEYS}
        return row["name"], row["status"], {k: row[k] for k in DESIGN_KEYS}

    for s in chosen:
        eid = s["id"]
        name, status, design = design_of(eid)
        if status not in EXPORTED:
            if status:
                iss.warn(bundle, None, eid, "엑셀 상태는 '%s'인데 게임 파일에 정의가 있다. '있음'으로 옮긴다" % status)
            status = "있음"
        st = {k: v for k, v in s.items() if k != "id"}
        events.append({"id": eid, "name": name, "status": status, "design": design, "storylet": st, "strings": {}})
    # 엑셀에만 있는(설계만 먼저 적은) 같은 머리 ID
    if prefix:
        for eid in order:
            if eid.startswith(prefix) and eid not in all_ids:
                row = rows[eid]
                if row["status"] in EXPORTED:
                    iss.warn(bundle, None, eid, "엑셀 상태는 '%s'인데 스토리렛 정의가 없다. 사람이 상태나 정의를 맞춘다"
                             % row["status"])
                events.append({"id": eid, "name": row["name"], "status": row["status"] or "계획",
                               "design": {k: row[k] for k in DESIGN_KEYS}, "strings": {}})

    by_id = {e["id"]: e for e in events}
    head = {}
    for k, v in strings.items():
        owner = next((i for i in by_id if k.endswith("." + i)), None)
        other = next((i for i in skipped if k.endswith("." + i)), None)
        if owner:
            by_id[owner]["strings"][k] = v
        elif other:
            iss.warn(bundle, None, other, "문자열 '%s'는 고르지 않은 사건의 것이라 옮기지 않는다" % k)
        else:
            head[k] = v
    for e in events:
        fact = facts.get("story." + e["id"])
        if fact is not None:
            e["bubble"] = fact
        if not e["strings"]:
            del e["strings"]
    doc = {"bundle": bundle, "title": title, "spec": spec}
    if head:
        doc["strings"] = head
    doc["events"] = events
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(dumps(doc))
    return iss, out


# ---------------------------------------------------------------- --selftest

SELF_META = DEFAULT_META.format(guid="0123456789abcdef0123456789abcdef")


def blank_design(**kw):
    d = {k: "" for k in DESIGN_KEYS}
    d.update(kw)
    return d


def make_fake(root):
    """작은 가짜 저장소: 묶음 1개, balance.json, 손으로 쓴 스토리렛·문자열 파일."""
    p = Paths(root)
    for d in (p.events, p.storylets, p.strings_dir):
        d.mkdir(parents=True, exist_ok=True)
    (p.data / "balance.json").write_bytes(dumps({"bubbles": {"facts": {
        "story.demo_a": {"icon": "talk_dots", "tint": "8C7A62", "lineKey": "bubble.story.demo_a"}}}}))
    (p.storylets / "hand.json").write_bytes(dumps([{"id": "hand_one", "category": "personal", "weight": 1}]))
    (p.storylets / "hand.json.meta").write_bytes(SELF_META.encode())
    p.strings_file.write_bytes(dumps({"ui.hello": "안녕"}))
    (p.strings_dir / "hand.json").write_bytes(dumps({"story.hand_one": "손으로 쓴 사건"}))
    (p.strings_dir / "hand.json.meta").write_bytes(SELF_META.encode())
    bundle = {
        "bundle": "demo", "title": "시험 묶음", "spec": "18.6",
        "strings": {"memory.DemoMemory": "시험 기억"},
        "events": [
            {"id": "demo_a", "name": "가", "status": "있음", "design": blank_design(group="관계", kind="스토리렛"),
             "storylet": {"category": "personal", "trigger": {"type": "onOccasion", "occasion": "dinner"},
                          "roles": [], "weight": 5, "effects": ["self.mood += 1 (1d)"]},
             "strings": {"story.demo_a": "{0}의 이야기", "bubble.story.demo_a": "좋군."},
             "bubble": {"icon": "talk_dots", "tint": "8C7A62", "lineKey": "bubble.story.demo_a"}},
            {"id": "demo_b", "name": "나", "status": "고침", "design": blank_design(),
             "storylet": {"category": "relationship", "weight": 2},
             "strings": {"story.demo_b": "두 번째", "mood.event.demo_b": "두 번째 기분"}},
            {"id": "demo_c", "name": "다", "status": "계획", "design": blank_design(),
             "strings": {"story.demo_c": "아직 계획"}},
        ],
    }
    (p.events / "demo.json").write_bytes(dumps(bundle))
    return p, bundle


def selftest():
    failures = []

    def expect(label, iss, needle=None):
        errs = iss.errors
        if needle is None:
            if errs:
                failures.append("%s: 오류가 없어야 하는데 %d개: %s" % (label, len(errs), errs[0]))
            else:
                print("  통과: " + label)
        else:
            if any(needle in e for e in errs):
                print("  통과: " + label)
            else:
                failures.append("%s: '%s'를 담은 오류가 나와야 하는데 %s" % (label, needle, errs or "오류 없음"))

    def fresh(tmp, name):
        root = Path(tmp) / name
        p, bundle = make_fake(root)
        return p, bundle

    def rewrite(p, bundle):
        (p.events / "demo.json").write_bytes(dumps(bundle))

    with tempfile.TemporaryDirectory() as tmp:
        # 묶음이 없을 때
        empty = Paths(Path(tmp) / "empty")
        (empty.data).mkdir(parents=True)
        empty.balance.write_bytes(dumps({}))
        expect("묶음 폴더가 없으면 통과", check(empty))
        empty.events.mkdir(parents=True)
        expect("묶음 폴더가 비어 있으면 통과", check(empty))

        # write → check
        p, bundle = fresh(tmp, "base")
        expect("만들기 전에는 만든 파일이 없다", check(p), "만든 파일이 없다")
        iss, written, blocked = write(p)
        expect("write", iss)
        expect("write 뒤 check 통과", check(p))
        gs, gt = p.gen_storylets("demo"), p.gen_strings("demo")
        sl = json.loads(gs.read_text(encoding="utf-8"))
        st = json.loads(gt.read_text(encoding="utf-8"))
        if [s["id"] for s in sl] != ["demo_a", "demo_b"] or list(sl[0])[0] != "id":
            failures.append("스토리렛 차례·id 위치가 틀렸다: %s" % [list(s) for s in sl])
        else:
            print("  통과: 스토리렛은 묶음 차례, id가 맨 앞")
        if list(st) != ["memory.DemoMemory", "story.demo_a", "bubble.story.demo_a", "story.demo_b", "mood.event.demo_b"]:
            failures.append("문자열 차례가 틀렸다: %s" % list(st))
        else:
            print("  통과: 문자열은 머리 → 사건 차례")
        if "demo_c" in gs.read_text(encoding="utf-8") or "story.demo_c" in st:
            failures.append("계획 사건이 게임 파일로 나갔다")
        else:
            print("  통과: 계획 사건은 나가지 않는다")
        raw = gs.read_bytes()
        if b"\r" in raw or not raw.endswith(b"\n") or raw.startswith(b"\xef\xbb\xbf") or b'\n  {\n    "id"' not in raw:
            failures.append("출력 꼴(LF·끝 줄바꿈·BOM 없음·들여쓰기 2칸)이 틀렸다")
        else:
            print("  통과: 출력 꼴")
        meta = gs.with_name(gs.name + ".meta").read_text(encoding="utf-8")
        guid = hashlib.md5("Assets/StreamingAssets/Data/storylets/gen_demo.json".encode()).hexdigest()
        if ("guid: " + guid) not in meta or "DefaultImporter" not in meta:
            failures.append(".meta guid가 경로에서 정해진 값이 아니다: %s" % meta)
        else:
            print("  통과: .meta guid는 경로의 md5")
        before = {q: q.read_bytes() for q in (gs, gt, gs.with_name(gs.name + ".meta"))}
        gs.with_name(gs.name + ".meta").write_bytes(before[gs.with_name(gs.name + ".meta")] + b"# keep\n")
        _, written2, _ = write(p)
        if gs.read_bytes() != before[gs] or gt.read_bytes() != before[gt] or written2:
            failures.append("두 번 write의 출력이 다르다: %s" % written2)
        elif not gs.with_name(gs.name + ".meta").read_bytes().endswith(b"# keep\n"):
            failures.append("있는 .meta를 다시 썼다")
        else:
            print("  통과: 두 번 write는 바이트까지 같고 .meta를 건드리지 않는다")
        gs.write_bytes(gs.read_bytes().replace(b"\n", b"\r\n"))
        expect("CRLF로 체크아웃돼도 같게 본다", check(p))
        gs.write_bytes(before[gs].replace(b'"weight": 5', b'"weight": 6'))
        expect("만든 파일을 손으로 고침", check(p), "만든 파일이 묶음과 다르다")

        # ID 겹침: 손으로 쓴 파일
        p, bundle = fresh(tmp, "dup_hand")
        bundle["events"][1]["id"] = "hand_one"
        bundle["events"][1]["strings"] = {"story.hand_one_x": "x"}
        bundle["events"][1]["status"] = "계획"
        rewrite(p, bundle)
        write(p)
        expect("손으로 쓴 스토리렛과 ID 겹침", check(p), "손으로 쓴 스토리렛 파일 storylets/hand.json에도 있다")

        # ID 겹침: 묶음끼리
        p, bundle = fresh(tmp, "dup_bundle")
        other = {"bundle": "other", "title": "", "spec": "", "events": [dict(bundle["events"][2])]}
        other["events"][0]["strings"] = {}
        (p.events / "other.json").write_bytes(dumps(other))
        write(p)
        expect("묶음끼리 ID 겹침", check(p), "사건 ID가 묶음 'demo'에도 있다")

        # bubble 불일치
        p, bundle = fresh(tmp, "bubble")
        bundle["events"][0]["bubble"]["tint"] = "000000"
        rewrite(p, bundle)
        write(p)
        expect("bubble이 balance.json과 다름", check(p), "balance.json bubbles.facts의 story.demo_a와 다르다")
        bundle["events"][0]["bubble"] = {"icon": "talk_dots", "tint": "8C7A62", "lineKey": "bubble.story.nope"}
        rewrite(p, bundle)
        write(p)
        expect("bubble.lineKey가 strings에 없음", check(p), "bubble.lineKey 'bubble.story.nope'")
        del bundle["events"][0]["bubble"]
        rewrite(p, bundle)
        write(p)
        expect("balance.json에 있는 말풍선이 묶음에 없음", check(p), "묶음에 bubble이 없다")

        # 문자열 키 겹침
        p, bundle = fresh(tmp, "keys")
        bundle["events"][1]["strings"]["ui.hello"] = "겹침"
        rewrite(p, bundle)
        write(p)
        expect("문자열 키가 손으로 쓴 문자열 파일과 겹침", check(p), "문자열 키 'ui.hello'가 Assets/StreamingAssets/Data/strings/ko.json")
        bundle["events"][1]["strings"] = {"story.demo_b": "두 번째", "memory.DemoMemory": "겹침"}
        rewrite(p, bundle)
        expect("묶음 안에서 문자열 키 겹침", check(p), "문자열 키 'memory.DemoMemory'가 이 묶음의 묶음 머리")

        # 있음인데 storylet 없음 → write도 막힌다
        p, bundle = fresh(tmp, "nostorylet")
        del bundle["events"][0]["storylet"]
        rewrite(p, bundle)
        iss, written, blocked = write(p)
        if not blocked or written:
            failures.append("구조 오류가 있는데 write가 썼다")
        else:
            print("  통과: 구조 오류가 있으면 write가 쓰지 않는다")
        expect("있음인데 storylet 없음", check(p), "상태가 '있음'인데 storylet이 없다")

        # 있음인데 story 문장 없음
        p, bundle = fresh(tmp, "nostory")
        del bundle["events"][1]["strings"]["story.demo_b"]
        rewrite(p, bundle)
        write(p)
        expect("있음인데 story.{id} 문장 없음", check(p), "문장 story.demo_b가 strings에 없다")

        # 구조: storylet 안 id, design 칸, status, 이름
        p, bundle = fresh(tmp, "shape")
        bundle["events"][0]["storylet"]["id"] = "demo_a"
        rewrite(p, bundle)
        expect("storylet 안에 id", check(p), "storylet 안에 id를 쓰지 않는다")
        p, bundle = fresh(tmp, "design")
        del bundle["events"][0]["design"]["terrain"]
        bundle["events"][0]["design"]["terain"] = ""
        rewrite(p, bundle)
        iss = check(p)
        expect("design에 빠진 칸", iss, "design에 빠진 칸: terrain")
        expect("design에 모르는 칸", iss, "design에 모르는 칸: terain")
        p, bundle = fresh(tmp, "status")
        bundle["events"][0]["status"] = "완료"
        rewrite(p, bundle)
        expect("모르는 status", check(p), "status '완료'")
        p, bundle = fresh(tmp, "name")
        bundle["bundle"] = "Demo"
        rewrite(p, bundle)
        expect("bundle 이름 꼴", check(p), "[a-z0-9_]+ 꼴이어야 한다")
        bundle["bundle"] = "demo2"
        rewrite(p, bundle)
        expect("bundle 이름과 파일 이름", check(p), "파일 이름 'demo'와 다르다")

        # 남은 gen 파일
        p, bundle = fresh(tmp, "leftover")
        write(p)
        (p.storylets / "gen_gone.json").write_bytes(dumps([]))
        expect("묶음 없는 gen 파일", check(p), "남은 파일: 묶음 파일이 없다")
        (p.storylets / "gen_gone.json").unlink()
        for ev in bundle["events"]:
            ev["status"] = "계획"
        bundle["strings"] = {}
        rewrite(p, bundle)
        iss, written, _ = write(p)
        expect("내보낼 것이 없는 묶음의 옛 gen 파일", check(p), "남은 파일: 묶음에 이 파일로 내보낼 것이 없다")

        # 내보낼 것이 없으면 파일을 만들지 않는다
        p, bundle = fresh(tmp, "planned")
        for ev in bundle["events"]:
            ev["status"] = "제안"
            ev.pop("bubble", None)
        del bundle["strings"]
        rewrite(p, bundle)
        write(p)
        if p.gen_storylets("demo").exists() or p.gen_strings("demo").exists():
            failures.append("내보낼 것이 없는데 gen 파일을 만들었다")
        else:
            print("  통과: 내보낼 것이 없으면 파일을 만들지 않는다")
        expect("계획·제안만 있는 묶음은 통과", check(p))

        # 옮기기 도우미: 옛 파일 → 묶음 → write → 값이 같다
        p, _ = fresh(tmp, "import")
        (p.events / "demo.json").unlink()
        old = [{"id": "hand_two", "category": "personal", "trigger": {"type": "onOccasion", "occasion": "dinner"},
                "weight": 3, "effects": []},
               {"id": "other_one", "category": "personal", "weight": 1}]
        olds = {"memory.HandMemory": "기억", "story.hand_two": "둘", "bubble.story.hand_two": "말",
                "story.other_one": "남"}
        sp, tp = Path(tmp) / "old_storylets.json", Path(tmp) / "old_strings.json"
        sp.write_bytes(dumps(old))
        tp.write_bytes(dumps(olds))
        iss, out = import_storylets(p, sp, tp, "moved", prefix="hand_", xlsx_path=Path(tmp) / "none.xlsx")
        iss2, _, _ = write(p)
        got = json.loads(p.gen_storylets("moved").read_text(encoding="utf-8"))
        gots = json.loads(p.gen_strings("moved").read_text(encoding="utf-8"))
        if got != old[:1] or gots != {k: v for k, v in olds.items() if k != "story.other_one"}:
            failures.append("옮긴 뒤 만든 값이 옛 파일과 다르다: %s / %s" % (got, gots))
        elif not any("엑셀" in w for w in iss.warnings):
            failures.append("엑셀 줄이 없을 때 경고가 없다")
        else:
            print("  통과: 옮기기 도우미 → write 값이 옛 파일과 같다")

        # --xlsx (openpyxl이 있을 때)
        try:
            import openpyxl
            from openpyxl.styles import Font
        except ImportError:
            print("  건너뜀: openpyxl이 없어 --xlsx 시험을 하지 않는다")
        else:
            p, bundle = fresh(tmp, "xlsx")
            wb = openpyxl.Workbook()
            ws = wb.active
            ws.title = SHEET
            ws.append([h for h, _ in COLUMNS])
            ws.append(["keep_me"] + ["x"] * 16)
            ws.append(["demo_a", "옛 이름"] + [""] * 15)
            for c in ws[3]:
                c.font = Font(bold=True)
            other = wb.create_sheet("다른 시트")
            other["A1"] = "그대로"
            xp = Path(tmp) / "t.xlsx"
            wb.save(xp)
            iss, changed, added = update_xlsx(p, xp)
            wb = openpyxl.load_workbook(xp)
            ws = wb[SHEET]
            ids = [ws.cell(r, 1).value for r in range(2, ws.max_row + 1)]
            ok = (changed == 1 and added == 2 and ids == ["keep_me", "demo_a", "demo_b", "demo_c"]
                  and ws.cell(3, 2).value == "가" and ws.cell(2, 2).value == "x"
                  and ws.cell(4, 15).value == "고침" and ws.cell(4, 1).font.bold
                  and wb["다른 시트"]["A1"].value == "그대로")
            if not ok:
                failures.append("--xlsx 결과가 틀렸다: 바꿈 %d, 더함 %d, ID %s" % (changed, added, ids))
            else:
                print("  통과: --xlsx는 그 ID 줄만 덮어쓰고 없는 ID를 끝에 더한다(서식은 윗줄)")
            iss, changed, added = update_xlsx(p, xp)
            if changed or added:
                failures.append("--xlsx 두 번째에 바뀐 줄이 있다: %d, %d" % (changed, added))
            else:
                print("  통과: --xlsx 두 번째는 바뀌는 줄이 없다")

    if failures:
        print("자체 시험 실패 %d건:" % len(failures))
        for f in failures:
            print("  - " + f)
        return 1
    print("자체 시험 통과")
    return 0


# ---------------------------------------------------------------- 진입점

def print_issues(iss):
    for e in iss.errors:
        print("[오류] " + e)
    for w in iss.warnings:
        print("[경고] " + w)


def main(argv=None):
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    ap = argparse.ArgumentParser(description="사건 묶음 파일 도구 (명세 18.6)")
    ap.add_argument("--root", default=str(DEFAULT_ROOT), help="저장소 뿌리 (기본: 이 파일에서 셋 위)")
    ap.add_argument("--write", action="store_true", help="묶음마다 gen_ 파일 둘을 다시 쓴다")
    ap.add_argument("--check", action="store_true", help="검사만 한다. 어긋나면 끝 코드 1")
    ap.add_argument("--xlsx", nargs="?", const="", default=None, metavar="경로",
                    help="엑셀 '사건 목록'을 묶음 값으로 덮어쓴다 (기본: docs/design/talehold-events.xlsx)")
    ap.add_argument("--selftest", action="store_true", help="가짜 저장소로 도구 자체를 시험한다")
    ap.add_argument("--import-storylets", metavar="파일", help="옛 스토리렛 파일을 묶음으로 옮긴다")
    ap.add_argument("--strings", metavar="파일", help="옮길 문자열 파일 (--import-storylets와 함께)")
    ap.add_argument("--bundle", metavar="이름", help="만들 묶음 이름 (--import-storylets와 함께)")
    ap.add_argument("--ids-prefix", default="", metavar="머리", help="이 머리로 시작하는 ID만 옮긴다")
    ap.add_argument("--out", metavar="경로", help="묶음 파일을 쓸 곳 (기본: docs/design/events/{이름}.json)")
    ap.add_argument("--title", default="", help="묶음 title")
    ap.add_argument("--spec", default="", help="묶음 spec (명세 절)")
    ap.add_argument("--force", action="store_true", help="--out이 이미 있어도 덮어쓴다")
    args = ap.parse_args(argv)
    paths = Paths(args.root)

    if args.selftest:
        return selftest()
    if args.import_storylets:
        if not (args.strings and args.bundle):
            ap.error("--import-storylets에는 --strings와 --bundle이 필요하다")
        iss, out = import_storylets(paths, Path(args.import_storylets), Path(args.strings), args.bundle,
                                    args.ids_prefix, args.out, args.title, args.spec, args.force)
        print_issues(iss)
        if out is None:
            return 1
        b = read_json(out)
        print("옮김: %s (사건 %d개, 머리 문자열 %d개). 옛 파일은 지우지 않았다" %
              (out, len(b["events"]), len(b.get("strings", {}))))
        return 0
    if args.write:
        iss, written, blocked = write(paths)
        print_issues(iss)
        if blocked:
            print("묶음에 구조 오류가 있어 아무것도 쓰지 않았다.")
            return 1
        for w in written:
            print("썼다: " + w)
        res = check(paths)
        print_issues(res)
        print("만들기: 파일 %d개 씀, 검사 오류 %d" % (len(written), len(res.errors)))
        return 1 if res.errors else 0
    if args.xlsx is not None:
        xp = Path(args.xlsx) if args.xlsx else paths.xlsx
        iss, changed, added = update_xlsx(paths, xp)
        print_issues(iss)
        if iss.errors:
            return 1
        print("엑셀 %s: 바꾼 줄 %d, 더한 줄 %d" % (xp, changed, added))
        return 0
    if args.check:
        iss = check(paths)
        print_issues(iss)
        print("사건 묶음 검사: 묶음 %d개, 오류 %d, 경고 %d" % (len(bundle_files(paths)), len(iss.errors), len(iss.warnings)))
        return 1 if iss.errors else 0
    ap.print_help()
    return 2


if __name__ == "__main__":
    sys.exit(main())
