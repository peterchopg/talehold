# -*- coding: utf-8 -*-
"""
이벤트·상태 사전 만들기 (명세 18.5).

게임 데이터(Assets/StreamingAssets/Data)를 읽어 설계 원본 엑셀 docs/design/talehold-events.xlsx에
네 시트(사전·상태, 사전·조건, 사전·사건, 사전·점검)를 다시 쓴다. 다른 시트는 건드리지 않는다.

- 데이터에 있는 사건(행동·상호작용·스토리렛·결정·동기·기분 요인·특성 변화·관계 라벨·문턱·명성)은 자동으로 읽는다.
- 데이터에 없는 코드 규칙은 CODE_RULES에 손으로 적는다. 수치는 balance.json·economy.json에서 읽는다.
  코드 규칙을 바꾸면 이 파일의 그 줄도 고친다.

실행: python docs/design/tools/build_event_dictionary.py [출력.xlsx] [--facts facts.jsonl]   (저장소 뿌리에서)
  --facts: 헤드리스 러너(-facts 1)가 쓴 사실 기록. 사건마다 실측을 요약해 docs/design/event-measure.json에 쓰고 시트에 넣는다.
           주지 않으면 그 요약 파일을 다시 읽는다(18.5 사건 보기와 실측).

고리 검사: python docs/design/tools/build_event_dictionary.py --check [--json 경로] [--measure docs/design/event-measure.json]
  엑셀을 열지도 쓰지도 않는다(17.7). 기준 목록 event-loop-baseline.json에 없는 문제나 낡은 줄이 있으면 끝 코드 1.
  --selftest: 작은 인라인 그래프로 검사 자체를 확인한다.
"""
import json
import re
import sys
from collections import Counter, OrderedDict, defaultdict
from pathlib import Path

import openpyxl
import openpyxl.worksheet.datavalidation
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter

ROOT = Path(__file__).resolve().parents[3]
DATA = ROOT / "Assets" / "StreamingAssets" / "Data"
XLSX = ROOT / "docs" / "design" / "talehold-events.xlsx"
SHEETS = ["사건 보기", "사전·사건", "사전·상태", "사전·조건", "사전·점검", "사전·한 줄", "사전·실측"]
MEASURE = ROOT / "docs" / "design" / "event-measure.json"


def load(name):
    with open(DATA / name, encoding="utf-8-sig") as f:
        return json.load(f)


def as_list(d, key=None):
    if isinstance(d, list):
        return d
    if key and key in d:
        return d[key]
    return list(d.values())[0]


ACTIONS = as_list(load("actions.json"), "actions")
INTERACTIONS = as_list(load("interactions.json"), "interactions")
STORYLETS = []
for p in sorted((DATA / "storylets").glob("*.json")):
    for s in load("storylets/" + p.name):
        s["_file"] = p.name
        STORYLETS.append(s)
MOTIVES = as_list(load("motives.json"), "motives")
MOODS = as_list(load("moodFactors.json"), "moodFactors")
TRAITS = as_list(load("traits.json"), "traits")
TRAIT_RULES = as_list(load("traitRules.json"), "rules")
MEMORIES = as_list(load("memories.json"), "memories")
SKILLS = as_list(load("skills.json"), "skills")
JOBS = as_list(load("jobs.json"), "jobs")
POLICIES = as_list(load("policies.json"), "policies")
B = load("balance.json")
ECON = load("economy.json")
def load_strings(lang):
    """strings/<언어>.json을 먼저, 그다음 strings/<언어>/*.json을 파일 이름 서수 순으로 합친다 (07 7.12).
    같은 키가 두 번 나오면 게임의 읽기 오류와 같게 멈춘다."""
    files = []
    if (DATA / "strings" / (lang + ".json")).is_file():
        files.append("strings/" + lang + ".json")
    folder = DATA / "strings" / lang
    if folder.is_dir():
        files += ["strings/" + lang + "/" + n for n in sorted(p.name for p in folder.glob("*.json") if p.is_file())]
    def no_duplicates(pairs, name=None):
        seen = set()
        for key, _ in pairs:
            if key in seen:
                sys.exit("문자열 키 '%s'가 %s 한 파일 안에서 두 번 이상 나옵니다" % (key, name))
            seen.add(key)
        return dict(pairs)

    table, origin = {}, {}
    for name in files:
        with open(DATA / name, encoding="utf-8-sig") as f:
            # 최상위 객체만 본다(값이 문자열이 아니면 아래에서 그대로 오류가 난다).
            strings = json.load(f, object_pairs_hook=lambda pairs, n=name: no_duplicates(pairs, n))
        for key, text in strings.items():
            if key in table:
                sys.exit("문자열 키 '%s'가 %s와 %s에 겹칩니다" % (key, origin[key], name))
            table[key], origin[key] = text, name
    return table


STR = load_strings("ko")

TRAIT = {t["id"]: t["name"] for t in TRAITS}
MEM = {m["id"]: m["name"] for m in MEMORIES}
MOT = {m["id"]: STR.get("motive." + m["id"], m["id"]) for m in MOTIVES}
MOOD = {m["id"]: m["name"] for m in MOODS}
SKILL = {s["id"]: s["name"] for s in SKILLS}
JOB = {j["id"]: j.get("name", j["id"]) for j in JOBS}
NEED = {n: STR.get("need." + n, n) for n in ["hunger", "sleep", "recreation", "social"]}
VALUE = {v: STR.get("value." + v, v) for v in ["honor", "survival", "bond", "order", "freedom"]}
STAT = {"str": "근력", "agi": "민첩", "dex": "손재주", "int": "지능", "wil": "의지", "cha": "매력"}
LABEL = {l["id"]: STR.get("relation.label." + l["id"], l["id"]) for l in B["relations"]["labels"]}
AXIS = {"affinity": "호감", "trust": "신뢰", "respect": "존경"}
OCC = {o["id"]: STR.get(o.get("labelKey", ""), o["id"]) for o in as_list(load("occasions.json"))}  # 성주의 자리 (24.4)
FAC = {"training_ground": "훈련장", "quarters": "숙소", "tavern": "선술집", "shrine": "사당", "infirmary": "의무실",
       "canteen": "식당", "farm": "밭", "smithy": "대장간", "market": "시장", "keep": "성채", "workplace": "작업장"}
ROLE = {"self": "나", "target": "상대", "host": "주인", "guest": "손님", "elder": "원로", "mourner": "애도하는 사람",
        "proposer": "제안한 사람", "hero": "영웅 후보", "sufferer": "꿈꾸는 사람", "troubled": "고민하는 사람",
        "listener": "들어주는 사람", "accuser": "따지는 사람", "accused": "지목된 사람", "worker": "일꾼",
        "worrier": "걱정하는 사람", "giver": "건네는 사람", "receiver": "받는 사람", "insulter": "모욕한 사람",
        "victim": "모욕당한 사람", "brawler": "싸운 사람", "ally": "동료", "speaker": "말하는 사람",
        "overlooked": "불리지 않은 사람", "aggrieved": "앙금 가진 쪽", "first": "먼저", "second": "상대",
        "apprentice": "배우는 사람", "mediator": "중재자", "left": "한쪽", "right": "다른 쪽", "companion": "곁에 앉은 사람",
        "hurt": "다친 사람", "owed": "품삯이 밀린 사람", "witness": "곁에 앉은 사람", "abstainer": "술을 멀리하는 사람", "friend": "친구"}
COUNT = {"talkable": "말 걸 수 있는 사람 수", "needsHelp": f"{B['ai']['targets']['helpRadius']}칸 안 도움이 필요한 사람 수",
         "patients": "치료받을 사람 수", "healers": "나 말고 치료할 수 있는 사람 수",
         "residentsNear": "가까이에 있는 사람 수", "enemiesInReach": "닿는 적 수",
         "injuredAllies": "다친 동료 수", "enemiesNearZone": "구역 가까이 적 수"}
PROP = {"stress": "스트레스", "mood": "기분", "loyalty": "충성", "fatigue": "피로", "burden": "마음의 짐",
        "grievance": "직무 불만", "arrears": "밀린 급여", "wallet": "지갑", "fear": "공포", "injury": "부상 정도",
        "injured": "다침", "treated": "치료받음", "job": "직무", "training": "훈련 방침", "hasPassion": "열정 있는 일",
        "fame": "명성", "hero": "영웅", "capable": "역량 조건", "momentDays": "영웅의 순간 뒤 일수", "field": "대표 분야",
        "zone": "배치 구역", "abilityReady": "능력 준비됨", "moveOrder": "이동 명령", "race": "종족", "age": "나이대",
        "cha": "매력", "danger": "위험", "inSight": "보임", "hpRatio": "체력 비율",
        "stallOwner": "오늘 좌판 주인(시장에 가장 많이 맡긴 생산자)", "needsInput": "가공 재료가 필요함",
        "recognition": "인정 욕구"}

# ---------------------------------------------------------------- 상태 목록

STATE = OrderedDict()


def st(key, layer, name, rng="", origin="변함", screen=""):
    STATE[key] = dict(layer=layer, name=name, rng=rng, origin=origin, screen=screen)


for n, nm in NEED.items():
    st("need." + n, "몸", f"{nm} 욕구", "0~100 (높을수록 참)", screen="정보창 욕구 막대")
st("fatigue", "몸", "피로", "0~100", screen="정보창")
st("injury", "몸", "부상", "없음·경상·중상·빈사", screen="정보창 부상 줄·카드")
st("mood", "마음", "기분", "−100~100 (기분 요인의 합)", screen="정보창 기분")
for m in MOODS:
    st("moodFactor." + m["id"], "기분 요인", m["name"], f"{m['value']:+g}" + (f", {m['durationHours']}시간" if m.get("durationHours") else ""), screen="정보창 기분 요인")
st("stress", "마음", "스트레스", "0~100", screen="정보창 막대·[왜?]")
st("burden", "마음", "마음의 짐", "가장 무거운 부정 기분 요인", screen="[왜?]")
st("loyalty", "마음", "충성", "0~100", screen="정보창 막대·[왜?]")
for m in MOTIVES:
    st("motive." + m["id"], "동기", MOT[m["id"]], f"강도 0~{B['motives']['maxIntensity']}, 하루 −{m['decayPerDay']}", screen="정보창 마음에 걸리는 것")
for k, nm in STAT.items():
    st("stat." + k, "능력", nm, "1~20", origin="런 시작", screen="정보창")
for s in SKILLS:
    st("skill." + s["id"], "능력", f"{s['name']} 기술", "레벨", origin="런 시작·성장", screen="정보창")
st("interest", "능력", "기술 관심도", "없음·관심·열정", origin="런 시작", screen="정보창")
for t in TRAITS:
    st("trait." + t["id"], "성격", t["name"], "있음/없음", origin="특성 변화" if t.get("generated") is False else "런 시작", screen="정보창")
for k, nm in VALUE.items():
    st("value." + k, "성격", f"가치관: {nm}", "0~3", origin="런 시작", screen="정보창")
st("race", "성격", "종족", "", origin="런 시작")
st("age", "성격", "나이대", "", origin="런 시작")
st("job", "일", "직무", "jobs.json", screen="직무 보드")
st("place", "일", "있는 곳·같은 곳", "시설·작업장", screen="화면")
st("workedNear", "일", "함께 일한 시간", "쌍마다 시간", screen="—")
st("grievance", "일", "직무 불만", "못하는 일·떼임·녹초 합", screen="정보창 마음에 걸리는 것")
st("training", "일", "훈련 방침", "기술 또는 없음", screen="—")
st("schedule", "시간", "일과 칸", "식사·근무·자유·수면", origin="시간")
st("wallet", "돈", "지갑", "은화", screen="정보창")
st("arrears", "돈", "밀린 급여", "일수·액수", screen="정보창")
for a, nm in AXIS.items():
    st("relation." + a, "관계", nm, "−100~100 (방향 있음)", origin="런 시작·변함", screen="관계 탭")
for l in B["relations"]["labels"]:
    st("label." + l["id"], "관계", f"라벨: {LABEL[l['id']]}", "축 범위로 판정", screen="관계 탭")
st("race.attitude", "관계", "종족 태도(편견)", "종족 기본값 × 특성 배수", origin="런 시작", screen="—")
for m in MEMORIES:
    st("memory." + m["id"], "기억", m["name"], f"감정 {m['emotion']:+d}, 강도 {m['strength']}", screen="정보창 기억")
st("fame", "명성", "명성", f"0~ (알려짐 {B['fame']['known']}·이름남 {B['fame']['renowned']})", screen="정보창")
st("hero", "명성", "영웅 칭호", "있음/없음", screen="정보창")
st("occasion.attended", "성주", "성주의 자리에 앉은 기록", "자리 기록(종류·날·명단, 24.4)", screen="손님 고르기")
st("occasion.now", "성주", "지금 자리의 값", "종류·갈래·앉은 사람 수·술 (24.11)", screen="—")
st("fortress.food", "요새", "요새 식량", "개", screen="상단 바")
st("fortress.material", "요새", "요새 자재", "개", screen="상단 바")
st("fortress.silver", "요새", "금고 은화", "은화", screen="상단 바")
for k, nm in {"cohesion": "결속", "mood": "요새 분위기", "support": "지지", "tension": "종족 긴장"}.items():
    st("fortress." + k, "요새", nm, "0~100", screen="—")
for f in ["canteen", "quarters", "tavern", "shrine", "infirmary", "training_ground", "market", "workplace"]:
    st("facility." + f, "요새", f"{FAC[f]} 있음", "있음/없음", screen="시설 판")
for p in POLICIES:
    st("policy." + p["id"], "요새", "정책: " + STR.get(p.get("labelKey", ""), p["id"]), "/".join(p["options"]), screen="정책 판")
st("policy.drinking", "요새", "정책: 음주", "명세만 (13.9)", origin="없음")
st("market.price", "요새", "시장 값", "economy.json", screen="—")
st("phase", "시간", "단계", "생활·경보·소집·전투·보고", origin="시간")
st("day", "시간", "날짜·계절", "1~90", origin="시간")
st("battle.zone", "전투", "배치 구역·분대", "", screen="배치 화면")
st("battle.fear", "전투", "공포", "0~100", screen="전투 화면")
st("battle.hp", "전투", "체력", "", screen="전투 화면")
st("battle.other", "전투", "전투 상황(적·위험·기세)", "", origin="전투")


FACT_NAMES = {"Shirked": "태업", "Broke": "빈털터리", "WageArrearsStarted": "급여 밀리기 시작", "InjuryLight": "경상",
              "InjurySevere": "중상", "InjuryDying": "빈사", "Death": "죽음", "DiedOfWounds": "상처로 죽음", "ScoutMissing": "정찰 실종",
              "WoundFestering": "상처가 덧남", "Recovered": "나음", "Treated": "치료받음", "WorkedTogetherTrust": "함께 일하며 믿게 됨",
              "SeatTaken": "단골 자리 빼앗김", "ObservedInjury": "부상을 알아챔", "HeroicMoment": "영웅의 순간",
              "Rescue": "구원", "WaveDefended": "웨이브 막음", "WaveFallen": "웨이브 함락", "FoughtTogether": "함께 싸움",
              "Backstory": "시작 사연", "Deserted": "탈영해 떠남", "PermanentInjury": "영구 부상", "SocialContext": "대화의 계기(앞선 대화·관계)", "Stress70": "스트레스 70", "Stress90": "스트레스 90", "insult": "모욕", "outburst": "폭발",
              "brawl": "주먹다짐", "argue": "언쟁", "HeroBorn": "영웅 탄생", "BrokeOngoing": "빈털터리 이어짐"}


def fact_key(fid):
    return "fact." + fid


def ensure_fact(fid, name=None):
    k = fact_key(fid)
    if k not in STATE:
        st(k, "최근 사건", name or FACT_NAMES.get(fid, fid), "사실 (원인 링크)", screen="소식·인생 기록")
    return k


def fact_name(fid):
    return STATE.get(fact_key(fid), {}).get("name") or FACT_NAMES.get(fid, fid)


def trigger_facts(t):
    """onFact 계기 사실: fact와 facts를 합친 것(적힌 차례, 겹치면 한 번). 그 가운데 하나면 깬다 (05 5.7)."""
    out = ([t["fact"]] if t.get("fact") else []) + list(t.get("facts") or [])
    return list(dict.fromkeys(out))


# ---------------------------------------------------------------- 조건 풀이·읽기

def R(x):
    return ROLE.get(x, x)


SUBS = [
    (r"relation\(\s*(\w+)\s*,\s*(\w+)\s*\)\.(\w+)", lambda m: f"{R(m[1])}→{R(m[2])} {AXIS.get(m[3], m[3])}"),
    (r"label\(\s*(\w+)\s*,\s*(\w+)\s*\)\s*==\s*'(\w+)'", lambda m: f"{'내가' if m[1] == 'self' else R(m[1]) + '이'} 보는 {R(m[2])} = {LABEL.get(m[3], m[3])}"),
    (r"memory\(\s*(\w+)\s*,\s*'(\w+)'\s*(?:,\s*([\w.]+)\s*)?\)",
     lambda m: f"{R(m[1])}에게 ‘{MEM.get(m[2], m[2])}’ 기억" + (f"({R(m[3])} 관련)" if m[3] else "") + " 있음"),
    (r"motive\(\s*(\w+)\s*,\s*'(\w+)'\s*(?:,\s*(\w+)\s*)?\)",
     lambda m: f"{R(m[1])}의 " + (f"{R(m[3])}에 대한 " if m[3] else "") + f"{MOT.get(m[2], m[2])} 강도"),
    (r"has\(\s*(\w+)\s*,\s*'(\w+)'\s*\)", lambda m: f"{R(m[1])}: {TRAIT.get(m[2], m[2])}"),
    (r"hoursWorkedNear\(\s*(\w+)\s*,\s*(\w+)\s*\)", lambda m: f"{R(m[1])}·{R(m[2])} 함께 일한 시간"),
    (r"valueGap\(\s*(\w+)\s*,\s*(\w+)\s*\)", lambda m: f"{R(m[1])}·{R(m[2])} 가치관 차이"),
    (r"resource\('(\w+)'\)", lambda m: {"food": "요새 식량", "material": "요새 자재", "silver": "금고 은화"}.get(m[1], m[1])),
    (r"facilityOpen\('(\w+)'\)", lambda m: f"{FAC.get(m[1], m[1])} 있음"),
    (r"workplaceOpen\(self\.job\)", lambda m: "내 작업장 열림"),
    (r"canEat\(\w+\)", lambda m: "먹을 방법 있음"),
    (r"price\('(\w+)'\)", lambda m: {"drink": "술값", "meal": "밥값"}.get(m[1], m[1] + " 값")),
    (r"count\('(\w+)'(?:\s*,\s*(\d+))?\)", lambda m: COUNT.get(m[1], m[1]).replace("가까이에", f"{m[2]}칸 안에" if m[2] else "가까이에")),
    (r"daysSinceBetween\(\s*(\w+)\s*,\s*(\w+)\s*,\s*'(\w+)'\s*\)", lambda m: f"{R(m[1])}·{R(m[2])}의 '{m[3]}' 뒤 일수"),
    (r"daysSince\('(\w+)'\)", lambda m: f"'{m[1]}' 뒤 일수"),
    (r"othersAttended\(\s*(\w+)\s*,\s*'(\w+)'\s*,\s*([\d.]+)\s*\)", lambda m: f"최근 {m[3]}일 {R(m[1])} 말고 {OCC.get(m[2], m[2])}에 앉은 사람 수"),
    (r"attended\(\s*(\w+)\s*,\s*'(\w+)'\s*,\s*([\d.]+)\s*(?:,\s*'(\w+)'\s*)?\)", lambda m: f"최근 {m[3]}일 {R(m[1])}이 {OCC.get(m[2], m[2])}" + (f"({m[4]})" if m[4] else "") + "에 앉은 횟수"),
    (r"\boccasion\.(kind|option|size|drink)\b", lambda m: {"kind": "자리 종류", "option": "자리 갈래", "size": "앉은 사람 수", "drink": "술을 올림"}[m[1]]),
    (r"\b(\w+)\.skill\.(\w+)\.interest\b", lambda m: f"{R(m[1])}의 {SKILL.get(m[2], '직무')} 관심"),
    (r"\b(\w+)\.skill\.(\w+)\b", lambda m: f"{R(m[1])}의 {SKILL.get(m[2], '직무')} 기술"),
    (r"\b(\w+)\.need\.(\w+)\b", lambda m: f"{R(m[1])}의 {NEED.get(m[2], m[2])} 욕구"),
    (r"\b(\w+)\.stat\.(\w+)\b", lambda m: f"{R(m[1])}의 {STAT.get(m[2], m[2])}"),
    (r"\bfortress\.(\w+)\b", lambda m: {"cohesion": "요새 결속", "mood": "요새 분위기", "support": "요새 지지", "tension": "종족 긴장", "food": "요새 식량"}.get(m[1], m[1])),
    (r"\bschedule\.slot\b", lambda m: "일과 칸"),
    (r"\bpolicy\.(\w+)\b", lambda m: f"정책 {m[1]}"),
    (r"\bfact\.actor\b", lambda m: "그 사건을 일으킨 사람"),
    (r"\b(\w+)\.(" + "|".join(PROP) + r")\b", lambda m: f"{R(m[1])}의 {PROP[m[2]]}"),
    (r"\bhoursToWave\b", lambda m: "웨이브까지 시간"),
    (r"\bhour\b", lambda m: "시각"),
    (r"\bphase\b", lambda m: "단계"),
    (r"'Battle'", lambda m: "전투"),
    (r"'none'", lambda m: "없음"),
    (r"'banned'", lambda m: "금지"),
    (r"'sleep'", lambda m: "수면"),
    (r"''", lambda m: "없음"),
    (r"'(\w+)'", lambda m: JOB.get(m[1], LABEL.get(m[1], m[1]))),
    (r"\btrue\b", lambda m: "언제나"),
]
OPS = [("&&", " 그리고 "), ("||", " 또는 "), (">=", "≥"), ("<=", "≤"), ("!=", "≠"), ("==", "="), ("-", "−")]


def ko(expr):
    if expr is None:
        return ""
    s = str(expr)
    for pat, fn in SUBS:
        s = re.sub(pat, fn, s)
    s = re.sub(r"!\s*([^\s=][^\s]*(?: [^\s]+)?)", lambda m: m[1] + " 아님", s)
    s = re.sub(r"\b(self|target|ally)\b", lambda m: R(m[1]), s)
    for a, b in OPS:
        s = s.replace(a, b)
    return re.sub(r"\s+", " ", s).strip()


READ_RULES = [
    (r"relation\([^)]*\)\.(\w+)", lambda m: ["relation." + m[1]]),
    (r"label\([^)]*\)\s*==\s*'(\w+)'", lambda m: ["label." + m[1]]),
    (r"memory\(\s*\w+\s*,\s*'(\w+)'", lambda m: ["memory." + m[1]]),
    (r"motive\(\s*\w+\s*,\s*'(\w+)'", lambda m: ["motive." + m[1]]),
    (r"has\(\s*\w+\s*,\s*'(\w+)'", lambda m: ["trait." + m[1]]),
    (r"hoursWorkedNear", lambda m: ["workedNear"]),
    (r"daysSinceBetween\([^,]+,[^,]+,\s*'(\w+)'\s*\)", lambda m: ["fact." + m[1]]),
    (r"daysSince\('(\w+)'\)", lambda m: ["fact." + m[1]]),
    (r"\b(?:others)?[aA]ttended\(", lambda m: ["occasion.attended"]),
    (r"\boccasion\.(kind|option|size|drink)\b", lambda m: ["occasion.now"]),
    (r"\.recognition\b", lambda m: ["trait." + t["id"] for t in TRAITS if t.get("recognition")]),
    (r"valueGap", lambda m: ["value." + v for v in VALUE]),
    (r"resource\('(\w+)'\)", lambda m: ["fortress." + m[1]]),
    (r"facilityOpen\('(\w+)'\)", lambda m: ["facility." + m[1]]),
    (r"workplaceOpen", lambda m: ["facility.workplace", "job"]),
    (r"canEat", lambda m: ["wallet", "fortress.food", "policy.ration"]),
    (r"price\(", lambda m: ["market.price"]),
    (r"count\('(talkable|residentsNear)'", lambda m: ["place"]),
    (r"count\('(needsHelp|patients|injuredAllies)'", lambda m: ["injury", "place"]),
    (r"count\('healers'", lambda m: ["skill.healing"]),
    (r"count\('(enemiesInReach|enemiesNearZone)'", lambda m: ["battle.other"]),
    (r"\.skill\.\w+\.interest", lambda m: ["interest"]),
    (r"\.skill\.(\w+)\b(?!\.)", lambda m: (["job"] + ["skill." + s for s in SKILL]) if m[1] == "job" else ["skill." + m[1]]),
    (r"\.need\.(\w+)", lambda m: ["need." + m[1]]),
    (r"\.stat\.(\w+)", lambda m: ["stat." + m[1]]),
    (r"\bfortress\.(cohesion|mood|support|tension)", lambda m: ["fortress." + m[1]]),
    (r"\bschedule\.", lambda m: ["schedule"]),
    (r"\bpolicy\.(\w+)", lambda m: ["policy." + m[1]]),
    (r"\bphase\b", lambda m: ["phase"]),
    (r"\bday\b", lambda m: ["day"]),
    (r"\bhour\b", lambda m: ["day"]),
    (r"\bhoursToWave\b", lambda m: ["day", "phase"]),
    (r"\b(?!fortress)\w+\.(stress|mood|loyalty|fatigue|burden|grievance|arrears|wallet|job|training|fame|race|age)\b", lambda m: [m[1]]),
    (r"\.(injury|injured|treated)\b", lambda m: ["injury"]),
    (r"\.hasPassion", lambda m: ["interest"]),
    (r"\.(stallOwner|needsInput)\b", lambda m: ["job", "wallet"]),
    (r"\.cha\b", lambda m: ["stat.cha"]),
    (r"\.hero\b", lambda m: ["hero"]),
    (r"\.capable\b", lambda m: ["stat." + k for k in STAT] + ["skill." + k for k in SKILL]),
    (r"\.momentDays\b", lambda m: ["fact.HeroicMoment"]),
    (r"\.field\b", lambda m: ["skill." + k for k in SKILL]),
    (r"\.(zone|moveOrder)\b", lambda m: ["battle.zone"]),
    (r"\.fear\b", lambda m: ["battle.fear"]),
    (r"\.(abilityReady|danger|inSight)\b", lambda m: ["battle.other"]),
]


def reads(expr):
    out = set()
    if not expr:
        return out
    for pat, fn in READ_RULES:
        for m in re.finditer(pat, str(expr)):
            out.update(fn(m))
    return out


INPUT_KEYS = {"schedule": ["schedule"], "self.fatigue": ["fatigue"], "self.stress": ["stress"], "self.loyalty": ["loyalty"],
              "self.mood": ["mood"], "self.burden": ["burden"], "self.injury": ["injury"], "self.arrears": ["arrears"],
              "self.fear": ["battle.fear"], "self.hpRatio": ["battle.hp"], "zone.threat": ["battle.other"],
              "target.danger": ["battle.other"], "battle.momentum": ["battle.other"], "target.injury": ["injury"],
              "target.need": ["need.hunger", "need.sleep", "need.recreation", "need.social", "injury"], "target.affinity": ["relation.affinity"],
              "distance": ["place"], "self.interest": ["interest"]}
INPUT_KO = {"schedule.work": "근무 시간", "schedule.train": "훈련 시간", "schedule.meal": "식사 시간", "schedule.sleep": "수면 시간",
            "schedule.free": "자유 시간", "self.fatigue": "피로", "self.stress": "스트레스", "self.loyalty": "충성", "self.mood": "기분",
            "self.burden": "마음의 짐", "self.injury": "내 부상", "self.arrears": "밀린 급여", "self.fear": "공포",
            "self.hpRatio": "체력 비율", "zone.threat": "구역 위협", "target.danger": "동료 위험", "battle.momentum": "전투 기세",
            "target.injury": "대상 부상", "target.need": "대상의 어려움", "target.affinity": "대상에 대한 호감",
            "target.score": "대상 점수", "distance": "거리", "self.interest": "관심도", "self.skill": "기술", "self.motive": "동기"}
CURVE_KO = {"linear": "클수록↑", "inverse": "작을수록↑", "sqrt": "클수록↑(완만)", "logistic": "문턱 넘으면 급히↑", "range": "범위", "step": "문턱"}
SELECTOR_KO = {"social": f"말 걸 상대: 호감×{B['interactions']['targetAffinityWeight']}·같은 곳×{B['interactions']['targetSamePlaceWeight']}·가까움×{B['interactions']['targetDistanceWeight']}·말 걸 수 있음×{B['interactions']['targetTalkableWeight']} + 동기 대상",
               "help": f"{B['ai']['targets']['helpRadius']}칸 안 도움이 필요한 사람(호감 가중 {B['ai']['targets']['helpAffinityWeight']})",
               "patient": "부상이 무거운 사람 → 가까운 사람 → ID 순",
               "motive": "동기 대상(걱정·슬픔·앙금의 그 사람)",
               "outburst": f"{B['ai']['targets']['outburstRadius']}칸 안, 나→상대 호감 ≤ {B['ai']['targets']['outburstBasisAffinity']} 또는 상대에게 받은 '{'·'.join(MEM[m] for m in B['ai']['targets']['outburstBasisMemories'])}' 기억 (없으면 혼자 화풀이)"}
SELECTOR_READS = {"social": ["relation.affinity", "place", "motive.grudge", "motive.worry"], "help": ["injury", "need.hunger", "relation.affinity", "place"],
                  "patient": ["injury", "place"], "motive": ["motive.worry", "motive.grief", "motive.grudge"],
                  "outburst": ["relation.affinity", "memory.Insulted", "memory.Fought", "memory.Abandoned", "place"]}


def cons_text(c):
    nm = INPUT_KO.get(c["input"], c["input"])
    if c.get("arg"):
        nm += f"({SKILL.get(c['arg'], MOT.get(c['arg'], c['arg']))})"
    return f"{nm} {CURVE_KO.get(c.get('curve'), c.get('curve', ''))}"


def cons_reads(c, selector=None):
    i = c["input"]
    if i.startswith("schedule."):
        return ["schedule"]
    if i.startswith("self.need."):
        return ["need." + i.split(".")[2]]
    if i == "self.skill":
        return ["skill." + c.get("arg", "")]
    if i == "self.motive":
        return ["motive." + c.get("arg", "")]
    if i == "target.score":
        return SELECTOR_READS.get(selector, [])
    return INPUT_KEYS.get(i, [])


# ---------------------------------------------------------------- 사건

EVENTS = []


def make_event(id, name, kind, cat, trigger, roles, gate, prob, branches, reads_gate=(), reads_prob=(), source="", status="있음",
               flags=(), note=""):
    """사건 한 줄(그래프의 마디). EVENTS에 넣지 않는다 — 고리 검사의 인라인 시험도 이것으로 만든다."""
    return dict(id=id, name=name, kind=kind, cat=cat, trigger=trigger, roles=roles, gate=gate, prob=prob, branches=branches,
                reads_gate=set(reads_gate), reads_prob=set(reads_prob), source=source, status=status, flags=set(flags), note=note)


def ev(*args, **kw):
    e = make_event(*args, **kw)
    EVENTS.append(e)
    return e


def br(name, chance, effects, writes):
    return dict(name=name, chance=chance, effects=effects, writes=set(writes))


TRAIT_ACTION = defaultdict(dict)
for t in TRAITS:
    for a, m in (t.get("actionMultipliers") or {}).items():
        TRAIT_ACTION[a][t["id"]] = m
MOTIVE_ACTION = defaultdict(dict)
MOTIVE_INTER = defaultdict(dict)
for m in MOTIVES:
    for a, v in (m.get("actionBonus") or {}).items():
        MOTIVE_ACTION[a][m["id"]] = v
    for a, v in (m.get("interactionTendency") or {}).items():
        MOTIVE_INTER[a][m["id"]] = v


def mults(d, names):
    return " · ".join(f"{names.get(k, k)} ×{v:g}" for k, v in sorted(d.items(), key=lambda kv: -kv[1]))


def adds(d, names):
    return " · ".join(f"{names.get(k, k)} {v:+g}" for k, v in d.items())


CAT_OF_ACTION = {"life": "생활", "breakdown": "마음", "battle": "전투"}
ACT_NAME = {a["id"]: STR.get(a.get("labelKey", ""), a["id"]) for a in ACTIONS}
INTER_NAME = {x["id"]: x.get("name", x["id"]) for x in INTERACTIONS}
INTER_NAME.setdefault("passive_teach", "가르침(곁에서)")

ACTIVITY_EFFECT = {
    "Working": (f"피로 +{B['state']['fatigueWorkPerHour']}/시간, 생산·숙련 경험", ["fatigue", "skill.farming", "fortress.food", "fortress.material", "workedNear"]),
    "Training": (f"피로 +{B['state']['fatigueWorkPerHour']}/시간, 훈련 기술 경험", ["fatigue", "skill.melee"]),
    "Sleeping": (f"수면 +{B['state']['sleepRestorePerHour']}/시간, 피로 {B['state']['fatigueSleepPerHour']}/시간, 스트레스 회복 ×{B['state']['stressSleepRecoveryMultiplier']}", ["need.sleep", "fatigue", "stress"]),
    "Resting": (f"휴식 +{B['state']['recreationRestorePerHour']}/시간, 피로 {B['state']['fatigueRestPerHour']}/시간", ["need.recreation", "fatigue"]),
    "Eating": ("끼니 방법(식당·배급·자기 식량·날것·굶음)과 그 기분 요인", ["need.hunger", "wallet", "fortress.food", "moodFactor.good_meal", "moodFactor.rough_meal", "moodFactor.missed_meal"]),
    "Vending": ("좌판에 서서 맡긴 물건을 판다(손님과 곁에 있게 된다)", ["wallet", "need.social"]),
    "Shopping": ("가공 재료를 사 둔다", ["wallet", "fortress.food"]),
    "Socializing": ("", []),
    "Idle": ("", []),
}

for a in ACTIONS:
    aid = a["id"]
    gate = a.get("gate") or []
    cons = a.get("considerations") or []
    sel = a.get("targetSelector")
    tm = TRAIT_ACTION.get(aid, {})
    mm = MOTIVE_ACTION.get(aid, {})
    prob = [f"점수 = 기본 {a.get('base')}"]
    if cons:
        prob.append("× " + " × ".join(cons_text(c) for c in cons))
    if tm:
        prob.append("× 성격 " + mults(tm, TRAIT))
    if mm:
        prob.append("+ 동기 " + adds(mm, MOT))
    if a.get("relationBonus"):
        prob.append("+ 대상과의 관계 " + adds(a["relationBonus"], AXIS) + " (축/100 × 값)")
    if a.get("memoryBonus"):
        prob.append("+ 대상에 대한 기억 " + adds(a["memoryBonus"], MEM))
    if a.get("valueBonus"):
        prob.append("+ 가치관 " + adds(a["valueBonus"], VALUE))
    if a["category"] == "life" and not a.get("shirkExempt") and aid not in ("L1_Work",) and not aid.startswith("L1_"):
        pass
    if aid.startswith("L1_"):
        prob.append("+ 명령 압력 × 복종도 − 직무 불만 × 반발 계수")
    prob.append(f"→ 모든 후보 중 가장 높은 점수. 1·2위 차 {B['ai']['nearTieMargin']} 미만이면 점수 비례로 둘 중 하나 (노이즈 ±{B['ai']['noiseAmplitude']}, 관성 +{B['ai']['momentum']})")
    rg = set()
    for g in gate:
        rg |= reads(g)
    rp = set()
    for c in cons:
        rp |= set(cons_reads(c, sel))
    rp |= {"trait." + t for t in tm} | {"motive." + m for m in mm}
    if a.get("relationBonus"):
        rp |= {"relation." + k for k in a["relationBonus"]}
    if a.get("memoryBonus"):
        rp |= {"memory." + k for k in a["memoryBonus"]}
    if a.get("valueBonus"):
        rp |= {"value." + k for k in a["valueBonus"]}
    if aid.startswith("L1_"):
        rp |= {"grievance", "loyalty", "trait.rebel", "trait.loyal", "trait.cynic", "value.order"}
    if sel:
        rp |= set(SELECTOR_READS.get(sel, []))
    ex = a.get("exec")
    if ex and ex.get("place") in FAC:
        rg.add("facility." + ex["place"])
    flags = set()
    effects, writes = [], set()
    if ex:
        place = ex.get("place")
        if place and place not in ("here",):
            effects.append(f"{FAC.get(place, {'subjectWorkplace': '그 사람의 일터'}.get(place, place))}(으)로 가서")
        act = ex.get("activity")
        if act in ACTIVITY_EFFECT:
            t, w = ACTIVITY_EFFECT[act]
            if t:
                effects.append(t)
            writes |= set(w)
        for n, v in (ex.get("restore") or {}).items():
            effects.append(f"{NEED[n]} +{v}")
            writes.add("need." + n)
        if ex.get("consume"):
            effects.append({"meal": "끼니 하나 소비", "drink": "술 한 잔(지갑 −술값)"}.get(ex["consume"], ex["consume"]))
            writes |= {"wallet", "fortress.food"}
        if ex.get("stressRelief"):
            effects.append(f"스트레스 −{ex['stressRelief']}")
            writes.add("stress")
        for m, v in (ex.get("motiveRelief") or {}).items():
            effects.append(f"{MOT[m]} −{v}")
            writes.add("motive." + m)
        if ex.get("interaction"):
            effects.append(f"→ 상호작용 '{INTER_NAME.get(ex['interaction'])}'")
            writes.add("→" + ex["interaction"])
        if ex.get("kind") == "interact" and not ex.get("interaction"):
            effects.append("→ 상호작용 하나를 고른다(상호작용 줄의 시도 경향 비례)")
            writes |= {"→" + x["id"] for x in INTERACTIONS if x.get("selectable", True)}
        if ex.get("kind") == "treat":
            effects.append("→ 치료하기(코드 규칙 '치료 마침')")
            writes.add("→TREAT_DONE")
        if ex.get("finishInteraction"):
            effects.append(f"마치며 상호작용 '{INTER_NAME.get(ex['finishInteraction'])}'(조건·쿨다운이 맞을 때)")
            writes.add("→" + ex["finishInteraction"])
        if ex.get("kind") == "desert":
            effects.append("성문까지 걸어가 요새를 떠남(Deserted) → 코드 규칙 '탈영의 반응'")
            writes |= {"→C:desert"}
            rg.add("place")
        if ex.get("kind") == "haul":
            effects.append("짐을 날라 시설에 넣음")
            writes |= {"fortress.food", "fortress.material"}
        if ex.get("farmTask"):
            effects.append({"Till": "밭 갈기", "Plant": "씨 뿌리기", "Water": "물 주기", "Harvest": "거두기 → 식량"}[ex["farmTask"]])
    elif a.get("battleExec"):
        effects.append(f"전투 실행 '{a['battleExec']}' (전투 담당)")
        writes.add("battle.other")
    else:
        effects.append("실행 정의 없음 → 후보에서 빠져 절대 일어나지 않는다" + (" (전투 담당 몫)" if a["category"] == "battle" else ""))
        flags.add("실행 없음")
    if a.get("logImportance"):
        effects.append(f"사실을 남김(중요도 {a['logImportance']})")
        writes.add(ensure_fact(aid, ACT_NAME[aid]))
    trig = "결정 시점(행동 끝·30분 재평가·욕구가 위급으로 떨어짐)" if a["category"] != "battle" else "전투 스텝마다"
    roles = "나" + (f" → 대상: {SELECTOR_KO.get(sel, sel)}" if sel else "")
    ev(aid, ACT_NAME[aid], "행동", CAT_OF_ACTION.get(a["category"], a["category"]), trig, roles,
       [ko(g) for g in gate] or ["(없음)"], "\n".join(prob),
       [br("고름·실행", "점수 경쟁", effects, writes)], rg, rp, "actions.json", flags=flags)

# 상호작용 -----------------------------------------------------------------

WHO = {"both": "둘 다", "self": "나", "target": "상대", "selfToTarget": "나→상대", "targetToSelf": "상대→나"}
TRIG_INTER = {"brawl": "언쟁 실패·폭발에서 번짐", "help": "돕기 행동(L8)", "outburst": "폭발 행동(X3)",
              "passive_teach": "함께 일할 때(코드 규칙 '함께 일하며 생기는 일')", "friction": "함께 일할 때(코드 규칙 '함께 일하며 생기는 일')"}


EFFECT_TRAITS = set()


def inter_effects(effs):
    out, w = [], set()
    for e in effs or []:
        who = WHO.get(e.get("who"), e.get("who"))
        tm = f" (성격 {mults(e['traitMultipliers'], TRAIT)})" if e.get("traitMultipliers") else ""
        EFFECT_TRAITS.update("trait." + t for t in (e.get("traitMultipliers") or {}))
        if "axis" in e:
            out.append(f"{who} {AXIS[e['axis']]} {e['delta']:+g}{tm}")
            w.add("relation." + e["axis"])
        elif "moodFactor" in e:
            out.append(f"{who} 기분 '{MOOD.get(e['moodFactor'])}'")
            w.add("moodFactor." + e["moodFactor"])
        elif "memory" in e:
            out.append(f"{who} 기억 '{MEM.get(e['memory'])}'")
            w.add("memory." + e["memory"])
        elif "need" in e:
            out.append(f"{who} {NEED[e['need']]} {e['delta']:+g}")
            w.add("need." + e["need"])
        elif "stress" in e:
            out.append(f"{who} 스트레스 {e['stress']:+g}")
            w.add("stress")
        elif "injury" in e:
            out.append(f"{who} {e.get('chance', 1) * 100:g}%로 {'경상' if e['injury'] == 'Light' else e['injury']} (사람마다 따로, 고정)")
            w |= {"injury", ensure_fact("InjuryLight", "경상")}
    return out, w


SOC = B["interactions"]
# offenseRequiredHours가 찾는 잘못: 잘못으로 치는 표시가 있는 상호작용 (Sim/Social/Interactions.cs IsOffense)
OFFENSE_FACTS = tuple(x["id"] for x in INTERACTIONS
                      if x.get("offendsOnSuccess") or x.get("bothOffendOnSuccess") or x.get("bothOffendOnFailure"))
for x in INTERACTIONS:
    xid = x["id"]
    name = INTER_NAME[xid]
    tend = x.get("tendency")
    flags = set()
    rg = reads(x.get("condition"))
    rp = set()
    if tend:
        p = f"시도 경향 = {tend['base']}" + (f" + 사교 결핍 × {tend['socialDeficit']}" if tend.get("socialDeficit") else "")
        if tend.get("traitMultipliers"):
            p += " × 성격 " + mults(tend["traitMultipliers"], TRAIT)
            rp |= {"trait." + t for t in tend["traitMultipliers"]}
        if MOTIVE_INTER.get(xid):
            p += " × 동기 " + mults(MOTIVE_INTER[xid], MOT)
            rp |= {"motive." + m for m in MOTIVE_INTER[xid]}
        if tend.get("socialDeficit"):
            rp.add("need.social")
        p += " → 문을 통과한 상호작용끼리 경향 비례로 하나"
        if x.get("seekBias"):
            p += f"\n(찾아가기: 대상 점수에 경향 × {x['seekBias']} 가산)"
    else:
        p = f"계기에서 바로 ({TRIG_INTER.get(xid, '')})"
    sc = x.get("successChance")
    if sc is None:
        chance_s, chance_f = "판정 없음(늘 일어남)", None
    elif x.get("fixedChance"):
        chance_s, chance_f = f"{sc * 100:g}% 고정", f"{(1 - sc) * 100:g}% 고정"
        flags.add("고정 판정")
    else:
        tt = x.get("targetTraitChance") or {}
        mod = (f" + (나의 매력 − {SOC['charismaBase']}) × {SOC['successPerCharisma'] * 100:g}%p + 상대→나 호감 × {SOC['successPerAffinity'] * 100:g}%p"
               f" + 상대 기분 × {SOC['successPerMood'] * 100:g}%p")
        if tt:
            mod += " + 받는 쪽 성격 " + " · ".join(f"{TRAIT[k]} {v * 100:+g}%p" for k, v in tt.items())
            rp |= {"trait." + k for k in tt}
        chance_s = f"{sc * 100:g}%{mod} ({SOC['successMin'] * 100:g}~{SOC['successMax'] * 100:g}%)"
        chance_f = "나머지"
        rp |= {"stat.cha", "relation.affinity", "mood"}
    branches = []
    EFFECT_TRAITS.clear()
    fx, fw = inter_effects(x.get("success"))
    if x.get("restoresSocialOnSuccess", True):
        rp |= {"label." + k for k in SOC["socialRestoreByLabel"]}
        fx.append(f"둘 다 사교 +{SOC['socialRestore']} (관계별: " + " · ".join(f"{LABEL.get(k, k)} {v}" for k, v in SOC["socialRestoreByLabel"].items()) + ")")
        fw.add("need.social")
    fw.add(ensure_fact(xid, name))
    branches.append(br("성공" if chance_f else "일어남", chance_s, fx, fw))
    if chance_f:
        fx2, fw2 = inter_effects(x.get("failure"))
        fw2.add(ensure_fact(xid, name))
        branches.append(br("실패", chance_f, fx2, fw2))
    rp |= EFFECT_TRAITS
    esc = x.get("escalate")
    if esc:
        c = f"{'성공' if esc.get('onSuccess') else '실패'} 뒤 {esc['chance'] * 100:g}%"
        if esc.get("traitMultipliers"):
            c += " × 성격 " + mults(esc["traitMultipliers"], TRAIT) + "(양쪽)"
            rp |= {"trait." + t for t in esc["traitMultipliers"]}
        if esc.get("motiveMultipliers"):
            c += " × 앙금 " + " · ".join(f"(1 + {v:g} × {MOT[k]} 강도/100)" for k, v in esc["motiveMultipliers"].items()) + "(둘 중 큰 쪽)"
            rp |= {"motive." + k for k in esc["motiveMultipliers"]}
        cond = []
        if esc.get("previousFailureHours"):
            cond.append(f"같은 쌍이 {esc['previousFailureHours']}시간 안에 이미 실패")
            rp.add(ensure_fact(xid, name))
        if esc.get("condition"):
            cond.append(ko(esc["condition"]))
            rp |= reads(esc["condition"])
        if cond:
            c += "\n문: " + " 그리고 ".join(cond)
        branches.append(br(f"번짐 → {INTER_NAME.get(esc['to'])}", c, [f"→ 상호작용 '{INTER_NAME.get(esc['to'])}'"], {"→" + esc["to"]}))
        if not esc.get("motiveMultipliers"):
            flags.add("번짐 확률 고정(성격만)")
    gate = []
    if x.get("selectable", True):
        gate.append("사교 행동(L7) 중, 상대가 말 걸 수 있는 상태")
    if x.get("condition"):
        gate.append(ko(x["condition"]))
    if x.get("cooldownHours"):
        gate.append(f"같은 쌍 {x['cooldownHours']}시간에 한 번, 하루 쌍 상한 {SOC['dailyPairCap']}")
    if x.get("offenseRequiredHours"):
        gate.append(f"내가 상대에게 {x['offenseRequiredHours']}시간 안에 잘못한 사실(모욕·폭발·주먹다짐·언쟁 실패)")
        rg |= {ensure_fact(f, INTER_NAME[f]) for f in OFFENSE_FACTS}
    trig = "사교 행동(L7)에서 상대를 정할 때" if x.get("selectable", True) else TRIG_INTER.get(xid, "다른 사건에서")
    ev(xid, name, "상호작용", "관계", trig, "나 → 상대(대상 선택기)", gate or ["(계기만)"], p, branches, rg, rp,
       "interactions.json", flags=flags)

# 스토리렛·결정 -------------------------------------------------------------

ST_NAME = {"prewave_dread": "전날 밤의 불안", "victory_toast": "승리의 잔", "funeral": "장례", "thanks_gift": "은혜 갚기",
           "apprentice": "배움을 청함", "craft_pride": "솜씨 자랑", "craft_envy": "시샘", "bonfire": "모닥불 저녁", "whispers": "수군거림",
           "gossip": "뒷말", "gossip_defended": "편 들기", "work_accident": "작업 사고", "sneak_food": "몰래 먹기", "first_frost": "첫서리",
           "lord_arrival": "영주 부임", "friendship_toast": "우정 축배", "mourning": "애도", "feast_proposal": "잔치 제안",
           "hero_birth": "영웅 탄생", "nightmare": "악몽", "heart_to_heart": "속 얘기", "grudge_flare": "시비",
           "found_calling": "천직 발견", "pantry_worry": "곳간 걱정", "quiet_kindness": "조용한 친절",
           "insult_brooding": "모욕 곱씹음", "brawl_punishment": "주먹다짐 처벌", "rest_request": "휴식 요청",
           "dinner_overlooked": "나는 불리지 않는다", "dinner_overturned_table": "엎어진 식탁",
           "dinner_drink_peace": "술김의 화해", "dinner_drink_sharp_words": "술 오른 말",
           "dinner_first_call": "뒤늦게 불린 날", "dinner_shop_talk": "일터 이야기", "dinner_third_bridge": "셋째의 중재",
           "dinner_empty_chair": "빈자리 곁에 앉은 사람", "dinner_friend_remembered": "먼저 간 친구의 이야기",
           "dinner_hurt_guest": "다친 이의 접시", "dinner_unpaid_bowl": "밀린 품삯과 따뜻한 밥", "dinner_war_comrades": "함께 싸운 사람들",
           "dinner_kept_cup": "물로 바꿔 준 잔", "dinner_abstainer_unease": "잔을 비켜 앉은 사람",
           "audience_reward_envy": "맞수의 시샘", "audience_reprimand_mend": "꾸중을 새겨듣다",
           "audience_reprimand_sting": "꾸중이 가시가 되다", "audience_reprimand_shrink": "꾸중에 움츠러들다",
           "audience_listen_terse": "한마디만 꺼내다", "audience_listen_guarded": "겉도는 말"}
STY = B["storyteller"]
EFF_RULES = [
    (r"relation\(\s*(\w+)\s*,\s*(\w+)\s*\)\.(\w+)\s*([+-]=)\s*([\d.]+)", lambda m: (f"{R(m[1])}→{R(m[2])} {AXIS[m[3]]} {m[4][0]}{m[5]}", ["relation." + m[3]])),
    (r"(\w+)\.need\.(\w+)\s*([+-]=)\s*([\d.]+)", lambda m: (f"{R(m[1])} {NEED[m[2]]} {m[3][0]}{m[4]}", ["need." + m[2]])),
    (r"(\w+)\.skill\.(\w+)\.interest\s*=\s*'(\w+)'", lambda m: (f"{R(m[1])} {SKILL.get(m[2], '직무')} 관심 → {m[3]}", ["interest"])),
    (r"(\w+)\.(stress|loyalty|mood|fame)\s*([+-]=)\s*([\d.]+)(?:\s*\((\w+)\))?", lambda m: (f"{R(m[1])} {PROP.get(m[2], m[2])} {m[3][0]}{m[4]}" + (f" ({m[5]})" if m[5] else ""), ["moodFactor.(사건)" if m[2] == "mood" else m[2]] + (["mood"] if m[2] == "mood" else []))),
    (r"addMemory\(\s*(\w+)\s*,\s*'(\w+)'\s*(?:,\s*(\w+))?\)", lambda m: (f"{R(m[1])} 기억 '{MEM[m[2]]}'" + (f"({R(m[3])})" if m[3] else ""), ["memory." + m[2]])),
    (r"fortress\.(\w+)\s*([+-]=)\s*([\d.]+)", lambda m: (f"요새 {m[1]} {m[2][0]}{m[3]}", ["fortress." + m[1]])),
    # 칭호를 주면 코드가 'HeroBorn' 사실을 남긴다(Sim/Characters/Heroes.cs MakeHero).
    (r"makeHero\(\s*(\w+)\s*\)", lambda m: (f"{R(m[1])}에게 영웅 칭호, '영웅 탄생' 사실", ["hero", ensure_fact("HeroBorn")])),
    # 자리를 뜬다: 자리 행동을 끝내고 명단에는 남는다 (24.4 자리 사건 엔진의 규칙).
    (r"leaveOccasion\(\s*(\w+)\s*\)", lambda m: (f"{R(m[1])}이 자리를 뜸(먹지 못함)", ["place"])),
    (r"injure\(\s*(\w+)\s*,\s*'(\w+)'\s*\)", lambda m: (f"{R(m[1])} {'경상' if m[2] == 'Light' else '중상'} (원인 = 이 사건)", ["injury", "fact.Injury" + m[2]])),
    # 동기를 세운다 (05 5.7 addMotive, 24.6 꾸짖음 반응).
    (r"addMotive\(\s*(\w+)\s*,\s*'(\w+)'\s*,\s*([\d.]+)\s*(?:,\s*(\w+))?\)", lambda m: (f"{R(m[1])} 동기 '{MOT.get(m[2], m[2])}' +{m[3]}" + (f"({R(m[4])})" if m[4] else ""), ["motive." + m[2]])),
    # 근심 고르기: 근심마다 코드가 'ConcernHeard' 사실을 남긴다 (24.6, Sim/Lord/Occasions.cs Concerns.Reveal).
    (r"revealConcerns\(\s*(\w+)\s*,\s*(\d+)\s*\)", lambda m: (f"{R(m[1])}의 근심 {m[2]}개가 드러남", [ensure_fact("ConcernHeard")])),
]
st("moodFactor.(사건)", "기분 요인", "사건이 붙인 기분(이름 없음)", "값·기간", screen="정보창 기분 요인")


def story_effects(effs):
    out, w = [], set()
    for e in effs or []:
        done = False
        for pat, fn in EFF_RULES:
            m = re.search(pat, e)
            if m:
                t, ks = fn(m)
                out.append(t)
                w |= set(ks)
                done = True
                break
        if not done:
            out.append(e)
    return out, w


for s in STORYLETS:
    if s.get("tutorial"):
        continue
    sid = s["id"]
    name = ST_NAME.get(sid, sid)
    t = s["trigger"]
    rg, rp = set(), set()
    if t["type"] == "hourly":
        trig = "정시"
        p = (f"정시마다 {B['storylets']['hourlyChance'] * 100:g}% × 이야기꾼 배수(조용 {STY['quietDays']}일 ×{STY['quietMultiplier']}, 긴장 {STY['calmAbove']} 넘으면 ×{STY['tenseMultiplier']})로 한 번 뽑기 → "
             f"문을 통과한 후보끼리 weight {s.get('weight', 1)} 비례"
             + (f" (웨이브 전날 {STY['eveCategory']} ×{STY['eveMultiplier']})" if s.get("category") == STY["eveCategory"] else "")
             + (f" (결정 사건: 최근 {STY['decisionSoonDays']}일 안 결정 ×{STY['decisionSoonMultiplier']}, {STY['decisionLateDays']}일 없으면 ×{STY['decisionLateMultiplier']})" if s.get("decision") else ""))
        rp |= {"phase", "day"}
    elif t["type"] == "onOccasion":
        rg.add(ensure_fact("OccasionHeld", "성주의 자리가 차려짐"))
        rg.add("occasion.now")
        trig = f"성주의 {OCC.get(t['occasion'], t['occasion'])} 자리가 차려질 때" + (f" (갈래 {t['option']})" if t.get("option") else "")
        p = f"자리마다 맞는 자리 사건 가운데 weight {s.get('weight', 1)} 비례로 하나 (이야기꾼 조절 없음)" + (", 바탕 효과를 건너뜀" if s.get("replacesBase") else "")
    elif t["type"] == "onFact":
        fs = trigger_facts(t)
        for f in fs:
            rg.add(ensure_fact(f, INTER_NAME.get(f)))
        trig = "사실 " + "·".join(f"'{fact_name(f)}'" for f in fs) + (" 가운데 하나가" if len(fs) > 1 else "이") + " 생길 때"
        p = "계기가 오면 바로 (확률 없음)"
    else:
        trig = f"{t.get('day')}일 {t.get('hour')}시"
        rg.add("day")
        p = "정해진 시각에 한 번"
    roles, gate = [], []
    for r in s.get("roles", []):
        own = lambda e_: re.sub(r"\bself\b", r["name"], e_) if e_ else e_
        roles.append(f"{R(r['name'])}: {ko(own(r.get('filter')))}" + (f" (우선: {ko(own(r['priority']))})" if r.get("priority") else ""))
        rg |= reads(r.get("filter"))
        rp |= reads(r.get("priority"))
        gate.append(f"[{R(r['name'])}] {ko(own(r.get('filter')))}")
    for c in s.get("conditions", []):
        gate.append(ko(c))
        rg |= reads(c)
    if s.get("cooldownDays"):
        gate.append(f"쿨다운 {s['cooldownDays']}일" + (" (배역마다)" if s.get("cooldownScope") else ""))
    branches = []
    fk = ensure_fact(sid, name)
    if s.get("decision"):
        d = s["decision"]
        for ch in d["choices"]:
            fx, fw = story_effects(ch.get("effects"))
            vals = adds(ch.get("values", {}), VALUE)
            fx.append(f"주민마다 가치관 반응: {vals} → '성주의 결정이 마음에 듦/못마땅함' 기분·충성")
            fw |= {"moodFactor.decision_liked", "moodFactor.decision_disliked", "loyalty", fk}
            dflt = " (기본, " + str(d.get("expiresInHours")) + "시간 지나면)" if ch["id"] == d.get("defaultChoice") else ""
            branches.append(br(f"성주 선택: {ch['id']}{dflt}", "성주가 고름", fx, fw))
        rp |= {"value." + v for v in VALUE}
        kind = "결정"
    else:
        fx, fw = story_effects(s.get("effects"))
        fw.add(fk)
        branches.append(br("일어남", "판정 없음", fx, fw))
        kind = "스토리렛"
    flags = set()
    if re.search(r"self\.job\s*==\s*'", json.dumps(s)):
        flags.add("ID 분기")
    ev(sid, name, kind, {"relationship": "관계", "personal": "마음", "social": "요새", "campaign": "캠페인", "decision": "성주"}.get(s.get("category"), s.get("category")),
       trig, "\n".join(roles), gate or ["(없음)"], p, branches, rg, rp, "storylets/" + s["_file"], flags=flags)

# 동기 ---------------------------------------------------------------------

WHO_M = {"target": "당한 사람", "both": "두 사람 모두", "actor": "일으킨 사람", "friendsOfActor": "그 사람의 친구들",
         "coworkersOfActor": "그 사람과 같은 작업장 동료들"}
SUBJ_M = {"actor": "일으킨 사람", "other": "상대", "self": "자신"}
FMIN = B["motives"]["formedFactAt"]
for m in MOTIVES:
    mid = m["id"]
    mk = "motive." + mid
    for src in m.get("sources", []):
        if "fact" in src:
            f = src["fact"]
            fk = ensure_fact(f, INTER_NAME.get(f, ST_NAME.get(f)))
            trig = f"사실 '{fact_name(f)}'"
            who = WHO_M.get(src.get("who"), src.get("who"))
            rg = {fk}
            if src.get("who") == "friendsOfActor":
                rg |= {"label.friend", "label.best_friend"}
            if src.get("who") == "coworkersOfActor":
                rg |= {"job", "place"}
            roles = f"{who} → 대상: {SUBJ_M.get(src.get('subjectOf'), '없음') if m['subject'] == 'resident' else '없음'}"
        else:
            f = src["memory"]
            trig = f"기억 '{MEM[f]}'이 생길 때"
            rg = {"memory." + f}
            roles = "기억을 가진 사람 → 대상: 기억의 상대"
        ev(f"M:{mid}<{f}", f"{MOT[mid]} 생김 ← {MEM[f] if 'memory' in src else fact_name(f)}", "동기", "마음", trig, roles,
           ["(계기만)"], "판정 없음",
           [br("생김·커짐", "늘", [f"{MOT[mid]} +{src['intensity']} (같은 대상이면 더함, 최대 {B['motives']['maxIntensity']}, 사람당 {B['motives']['maxPerCharacter']}개)",
                                   f"강도가 {FMIN}을 처음 넘으면 '동기 생김' 사실"], {mk, ensure_fact("MotiveFormed", "동기 생김")})],
           rg, set(), "motives.json")
    res = m.get("resolve") or {}
    if res:
        cond, rg = [], set()
        if "affinityAtLeast" in res:
            cond.append(f"대상에 대한 호감 ≥ {res['affinityAtLeast']}")
            rg.add("relation.affinity")
        for mm in res.get("memories", []):
            cond.append(f"대상에게 '{MEM[mm]}' 기억")
            rg.add("memory." + mm)
        if res.get("subjectHealthy"):
            cond.append("대상이 다치지 않음")
            rg.add("injury")
        if "subjectStressBelow" in res:
            cond.append(f"대상 스트레스 < {res['subjectStressBelow']}")
            rg.add("stress")
        for f in res.get("facts", []):
            rg.add(ensure_fact(f))
            cond.append(f"사실 '{fact_name(f)}'")
        ev(f"M:{mid}:풀림", f"{MOT[mid]} 풀림", "동기", "마음", "정시·사실·기억이 생길 때", "동기를 가진 사람",
           [" 또는 ".join(cond)], "판정 없음",
           [br("풀림", "늘", [f"{MOT[mid]} 지움, '동기 풀림' 사실"], {mk, ensure_fact("MotiveResolved", "동기 풀림")})], rg, set(), "motives.json")
    by_next = {}  # 같은 동기로 바뀌는 줄은 한 사건으로 묶는다(계기 사실 가운데 하나, 죽음의 세 갈래 05 5.7)
    for esc in m.get("escalate", []):
        by_next.setdefault(esc["becomes"], []).append(esc["fact"])
    for nxt, fs in by_next.items():
        ev(f"M:{mid}>{nxt}", f"{MOT[mid]} → {MOT[nxt]}", "동기", "마음", "사실 " + "·".join(f"'{fact_name(f)}'" for f in fs),
           "대상이 죽은 사람", ["대상이 그 사실의 주인공"], "판정 없음",
           [br("바뀜", "늘", [f"{MOT[mid]}이 {MOT[nxt]}(으)로"], {mk, "motive." + nxt})],
           {ensure_fact(f) for f in fs}, set(), "motives.json")
    for r_, v in (m.get("relief") or {}).items():
        ev(f"M:{mid}:덜어짐<{r_}", f"{MOT[mid]} 덜어짐 ← {MEM[r_]}", "동기", "마음", f"기억 '{MEM[r_]}'", "동기를 가진 사람", ["(계기만)"], "판정 없음",
           [br("덜어짐", "늘", [f"{MOT[mid]} −{v}"], {mk})], {"memory." + r_}, set(), "motives.json")
    ev(f"M:{mid}:감쇠", f"{MOT[mid]} 줄어듦", "흐름", "마음", "매일 00:00", "동기를 가진 사람", ["(없음)"], "판정 없음",
       [br("줄어듦", "늘", [f"{MOT[mid]} −{m['decayPerDay']}/일, 0이면 사라짐"], {mk})], {mk}, set(), "motives.json")

# 기분 요인 (조건으로 켜지는 것) --------------------------------------------

for f in MOODS:
    if "need" in f:
        ev("MF:" + f["id"], f"기분 요인 켜짐: {f['name']}", "흐름", "몸", "매분", "나", [f"{NEED[f['need']]} < {f['below']} (더 낮은 단계가 있으면 그쪽)"],
           "판정 없음", [br("켜짐", "늘", [f"기분 {f['value']:+g} (종족 배수)", "조건을 벗어나면 꺼짐"], {"moodFactor." + f["id"]})],
           {"need." + f["need"]}, {"race"}, "moodFactors.json")
    elif f.get("workInterest"):
        ev("MF:" + f["id"], f"기분 요인 켜짐: {f['name']}", "흐름", "일", "매분", "나",
           [f"직무 행동(작업장·Working) 중, 직무 기술 관심도 ≥ {f['workInterest']}"], "판정 없음",
           [br("켜짐", "늘", [f"기분 {f['value']:+g}", "일을 멈추면 꺼짐"], {"moodFactor." + f["id"]})],
           {"job", "interest", "place"}, set(), "moodFactors.json workInterest")
    elif "relationLabels" in f:
        rng_ = []
        if f.get("countAtLeast") is not None:
            rng_.append(f"≥ {f['countAtLeast']}")
        if f.get("countAtMost") is not None:
            rng_.append(f"≤ {f['countAtMost']}")
        ev("MF:" + f["id"], f"기분 요인 켜짐: {f['name']}", "흐름", "관계", "매분", "나",
           [f"내가 {'·'.join(LABEL[l] for l in f['relationLabels'])}(으)로 여기는 사람 수 {' 그리고 '.join(rng_)}" + (f", {f['fromDay']}일부터" if f.get("fromDay") else "")],
           "판정 없음", [br("켜짐", "늘", [f"기분 {f['value']:+g}"], {"moodFactor." + f["id"]})],
           {"label." + l for l in f["relationLabels"]}, set(), "moodFactors.json")

# 특성 변화 ------------------------------------------------------------------

for r in TRAIT_RULES:
    cond, rg = [], set()
    for t in r.get("requires", []):
        cond.append(f"특성 {TRAIT[t]}")
        rg.add("trait." + t)
    if r.get("condition"):
        cond.append(ko(r["condition"]))
        rg |= reads(r["condition"])
    if r.get("streak"):
        cond.append(f"{ko(r['streak']['condition'])}가 {r['streak']['days']}일 이어짐")
        rg |= reads(r["streak"]["condition"])
    ev_ = []
    for e in r.get("evidence", []):
        parts = []
        for mm in e.get("memories", []):
            parts.append(f"'{MEM[mm]}' 기억")
            rg.add("memory." + mm)
        if e.get("ledger"):
            parts.append(f"{PROP.get(e['ledger'], e['ledger'])}을 {'내린' if e.get('sign', 1) < 0 else '올린'} {e.get('causeType', '')} 원인")
            rg |= {e["ledger"], "fact.(성주 명령)"}
        extra = []
        if e.get("causeFlag"):
            extra.append(f"영웅적({e['causeFlag']}) 표시")
        if e.get("withinDays"):
            extra.append(f"{e['withinDays']}일 안")
        if e.get("subjectAge"):
            extra.append(f"대상이 {e['subjectAge']}")
            rg.add("age")
        ev_.append(" ".join(parts) + f" {e.get('min', 1)}개 이상" + (f" ({', '.join(extra)})" if extra else ""))
    if ev_:
        cond.append("증거: " + " 또는 ".join(ev_))
    out = []
    w = {ensure_fact("TraitChanged", "특성 변화")}
    if r.get("remove"):
        out.append("빠짐: " + ", ".join(TRAIT[t] for t in r["remove"]))
        w |= {"trait." + t for t in r["remove"]}
    if r.get("add"):
        out.append("생김: " + TRAIT[r["add"]])
        w.add("trait." + r["add"])
    ev("TR:" + r["id"], "특성 변화: " + (TRAIT.get(r.get("add")) or "치유"), "특성 변화", "마음", "정시 검사", "나", cond, "판정 없음",
       [br("바뀜", "늘", out, w)], rg, set(), "traitRules.json")

# 관계 라벨·문턱·명성 (balance) ---------------------------------------------


def rng_text(v):
    lo, hi = v
    if lo is not None and hi is not None:
        return f"{lo}~{hi}"
    return f"≥ {lo}" if lo is not None else f"≤ {hi}"


for l in B["relations"]["labels"]:
    cond = [f"{AXIS[a]} {rng_text(l[a])}" for a in AXIS if a in l]
    rg = {"relation." + a for a in AXIS if a in l}
    if l.get("requiresCoreMemory"):
        cond.append("그 사람에 대한 핵심 기억(감정 |≥" + str(B["memory"]["coreEmotion"]) + "|)")
        rg |= {"memory.Abandoned", "memory.FriendDied", "memory.SavedBy", "memory.WitnessedDeath"}
    ev("LB:" + l["id"], f"관계 라벨: {LABEL[l['id']]}", "문턱", "관계", "상호작용 끝·매일 00:00", "나 → 그 사람",
       [" 그리고 ".join(cond) + f" (벗어날 때는 {B['relations']['exitMargin']} 여유)"], "판정 없음 (위에서부터 첫째)",
       [br("라벨 바뀜", "늘", [f"라벨 = {LABEL[l['id']]}", f"'라벨 바뀜' 사실(중요도 {l['importance']})"], {"label." + l["id"], ensure_fact("LabelChanged", "라벨 바뀜")})],
       rg, set(), "balance.json relations.labels")

TH = B["log"]["thresholds"]
for v in TH["stress"]:
    ev(f"TH:Stress{v}", f"스트레스 {v} 넘음", "문턱", "마음", "매 틱", "나", [f"스트레스가 {v} 이상으로 올라감 (나올 때 {TH['hysteresis']} 여유)"],
       "판정 없음", [br("사실", "늘", [f"'스트레스 {v}' 사실, 원인 = 스트레스 장부 상위 3"], {ensure_fact(f"Stress{v}", f"스트레스 {v}")})], {"stress"}, set(), "balance.json log.thresholds")
for v in TH["loyaltyBelow"]:
    ev(f"TH:Loyalty{v}", f"충성 {v} 밑", "문턱", "성주", "매 틱", "나", [f"충성이 {v} 밑으로 내려감"], "판정 없음",
       [br("사실", "늘", [f"'충성 {v} 밑' 사실, 원인 = 충성 장부 상위 3"], {ensure_fact(f"LoyaltyBelow{v}", f"충성 {v} 밑")})], {"loyalty"}, set(), "balance.json log.thresholds")
for s in B["fame"]["sources"]:
    ev("FM:" + s["fact"], f"명성 ← {fact_name(s['fact'])}", "흐름", "명성", f"사실 '{fact_name(s['fact'])}'", {"survivors": "살아남은 사람", "actors": "주인공", "first": "첫째 주인공"}.get(s["who"], s["who"]),
       ["(계기만)"], "판정 없음", [br("오름", "늘", [f"명성 +{s['amount']}"], {"fame"})], {ensure_fact(s["fact"])}, set(), "balance.json fame")

# ---------------------------------------------------------------- 코드 규칙 (손 작성, 수치는 데이터에서)

S_, G, TR, PS, E = B["state"], B["grievance"], B["treatment"], B["passive"], ECON
for f in ["Shirked", "Broke", "WageArrearsStarted", "InjuryLight", "InjurySevere", "InjuryDying", "Death", "DiedOfWounds",
          "WoundFestering", "Recovered", "Treated", "WorkedTogetherTrust", "SeatTaken", "ObservedInjury", "HeroicMoment",
          "Rescue", "WaveDefended", "WaveFallen", "FoughtTogether", "Backstory"]:
    ensure_fact(f, {"Shirked": "태업", "Broke": "빈털터리", "WageArrearsStarted": "급여 밀리기 시작", "InjuryLight": "경상",
                    "InjurySevere": "중상", "InjuryDying": "빈사", "Death": "죽음", "DiedOfWounds": "상처로 죽음",
                    "WoundFestering": "상처가 덧남", "Recovered": "나음", "Treated": "치료받음", "WorkedTogetherTrust": "함께 일하며 믿게 됨",
                    "SeatTaken": "단골 자리 빼앗김", "ObservedInjury": "부상을 알아챔", "HeroicMoment": "영웅의 순간",
                    "Rescue": "구원", "WaveDefended": "웨이브 막음", "WaveFallen": "웨이브 함락", "FoughtTogether": "함께 싸움",
                    "Backstory": "시작 사연"}[f])
ensure_fact("(성주 명령)", "성주 명령 사실")

CODE_RULES = [
    dict(id="C:timberContract", name="목재 납품 의뢰", kind="사건", cat="경제", trigger="성주가 채집 구역에 수량과 보상을 게시",
         roles="성주·채집꾼", gate=["생활 단계", "총 보상을 예치할 수 있는 금고", "채집할 목재"], prob="근무·보상·경로에 따른 수락",
         branches=[br("납품", "창고 도착", ["실제 운반량만 입고하고 보상 지급"], set()),
                   br("취소·중단", "미납 수량이 남음", ["미정산 예치금 반환"], set())], source="OutdoorGathering"),
    dict(id="C:outdoorGather", name="성 밖 벌목·채석", kind="사건", cat="경제", trigger="성 밖 자원 카드에서 채집 주문",
         roles="채집꾼", gate=["성 밖 자원과 걸어갈 수 있는 작업 칸", "활동 가능한 채집꾼"], prob="판정 없음",
         branches=[br("수확", "늘", ["현장 작업 후 자원 제거", "창고나 성채에 도착하면 자재 입고"], set()),
                   br("중단", "줄", ["수확 전이면 자원 유지"], set())], source="OutdoorGathering"),
    dict(id="C:herbSearch", name="먼 약초숲 탐색", kind="사건", cat="경제", trigger="약초숲 탐색 주문 뒤 해당 칸의 근무",
         roles="채집꾼", gate=["가동 창고와 활동 가능한 채집꾼", "약초 저장 여유와 갈 수 있는 길"], prob="탐색 시간 충족 시 1회 판정",
         branches=[br("발견과 입고", "판정 성공", ["약초 1개를 창고에 운반"], set()),
                   br("실패·중단", "판정 실패 또는 운반 불가", ["재주문 가능"], set())], source="TimberSearch"),
    dict(id="C:herbTreatment", name="치유 약초 사용", kind="사건", cat="몸", trigger="의무실에서 기다리는 환자의 실제 치료 시작",
         roles="치유사와 환자", gate=["가동 의무실과 약초 재고"], prob="판정 없음",
         branches=[br("사용", "늘", ["약초 1개 소비", "이 치료의 소요 시간 단축"], set())], source="AI/Treatment"),
    dict(id="C:timberSearch", name="희귀 목재 탐색", kind="사건", cat="경제", trigger="탐색 주문 뒤 채집터 근무",
         roles="채집꾼", gate=["가동 창고와 활동 가능한 채집꾼", "탐색이 진행 중이지 않음"], prob="탐색 시간 충족 시 1회 판정",
         branches=[br("발견", "판정 성공", ["발견 주민이 목재를 창고로 운반", "입고하면 희귀 목재 1개"], set()),
                   br("실패·중단", "판정 실패 또는 운반 불가", ["탐색 종료, 재주문 가능"], set())], source="TimberSearch"),
    dict(id="C:haulTools", name="운반 도구 개선", kind="사건", cat="경제", trigger="개선 명령",
         roles="성주", gate=["가동 창고", "희귀 목재 보유", "런당 1회"], prob="판정 없음",
         branches=[br("개선", "늘", ["목재 1개 소비", "식량·공사 자재 운반 용량 증가"], set())], source="TimberSearch"),
    dict(id="C:needs", name="욕구가 줄어듦", kind="흐름", cat="몸", trigger="매분", roles="나", gate=["깨어 있음(잠든 동안 식사 ×" + str(S_["sleepNeedDecayMultiplier"]["hunger"]) + ")"],
         prob="판정 없음", branches=[br("줄어듦", "늘", ["시간당 " + " · ".join(f"{NEED[k]} −{v}" for k, v in S_["needDecayPerHour"].items()), "성격 배수: 냉담 사교 ×0.5 · 대식가 식사 ×1.3"],
                                       {"need.hunger", "need.sleep", "need.recreation", "need.social"})],
         reads_gate={"schedule"}, reads_prob={"trait.cold", "trait.glutton"}, source="CharacterStateSystem"),
    dict(id="C:mood", name="기분 = 기분 요인의 합", kind="흐름", cat="마음", trigger="매분", roles="나", gate=["(없음)"], prob="판정 없음",
         branches=[br("다시 셈", "늘", [f"기분 = 켜진 기분 요인 값의 합 ({S_['moodMin']}~{S_['moodMax']})"], {"mood"})],
         reads_gate={k for k in STATE if k.startswith("moodFactor.")}, source="CharacterStateSystem"),
    dict(id="C:stress", name="스트레스가 기분을 따라감", kind="흐름", cat="마음", trigger="매분", roles="나", gate=["(없음)"],
         prob=f"계수 = {S_['stressCoefficientBase']} − 의지 × {S_['stressCoefficientPerWill']}",
         branches=[br("기분 < 0", "늘", [f"스트레스 +(−기분) × {S_['stressNegativeMoodRate']} × 계수 /시간"], {"stress"}),
                   br("기분 ≥ 0", "늘", [f"스트레스 −({S_['stressRecoveryBase']} + 기분 × {S_['stressRecoveryMoodRate']}) /시간, 잠들면 ×{S_['stressSleepRecoveryMultiplier']}"], {"stress"})],
         reads_gate={"mood"}, reads_prob={"stat.wil", "schedule"}, source="CharacterStateSystem"),
    dict(id="C:burden", name="마음의 짐", kind="흐름", cat="마음", trigger="필요할 때 계산", roles="나", gate=["(없음)"], prob="판정 없음",
         branches=[br("셈", "늘", ["가장 무거운 부정 기분 요인의 크기 (붕괴 행동의 근거·[왜?])"], {"burden"})],
         reads_gate={k for k in STATE if k.startswith("moodFactor.")}, source="AI/Burden"),
    dict(id="C:fatigue", name="피로", kind="흐름", cat="몸", trigger="매분", roles="나", gate=["(활동에 따라)"], prob="판정 없음",
         branches=[br("변함", "늘", [f"근무·훈련 +{S_['fatigueWorkPerHour']} · 쉼 {S_['fatigueRestPerHour']} · 잠 {S_['fatigueSleepPerHour']} /시간"], {"fatigue"})],
         reads_gate={"schedule", "place"}, source="CharacterStateSystem"),
    dict(id="C:meal", name="끼니 방법", kind="코드 규칙", cat="몸", trigger="먹기(L3)", roles="나",
         gate=["먹을 방법: " + " → ".join(m["method"] for m in E["mealMethods"])], prob="정해진 순서로 첫째 방법 (배급 정책·지갑·시장 식량·자기 식량)",
         branches=[br(m["method"], "순서", [f"기분 '{MOOD[m['moodFactor']]}'" if m.get("moodFactor") else "배급(요새 식량)"],
                      {("moodFactor." + m["moodFactor"]) if m.get("moodFactor") else "fortress.food", "need.hunger"}) for m in E["mealMethods"]],
         reads_gate={"policy.ration", "wallet", "fortress.food", "market.price", "job"}, source="Economy/EconomyState, economy.json mealMethods"),
    dict(id="C:broke", name="빈털터리", kind="코드 규칙", cat="돈", trigger="정시", roles="나", gate=["배고픔 그리고 먹을 방법이 하나도 없음, 하루 한 번"],
         prob="판정 없음", branches=[br("사실", "늘", ["'빈털터리' 사실, 원인 = 밀린 급여 → 없으면 지금 직무 배치 명령",
                                                     "이어지면 며칠마다 '빈털터리 이어짐'(BrokeOngoing) 사실, 원인 = 시작 사실"], {"fact.Broke", "fact.BrokeOngoing"})],
         reads_gate={"need.hunger", "wallet", "fortress.food", "policy.ration", "arrears", "job"}, source="Economy/BrokeWatch"),
    dict(id="C:payroll", name="급여·체불", kind="코드 규칙", cat="돈", trigger=f"매일 {E['payHour']}시", roles="고용 직무 주민",
         gate=["금고 은화가 오늘 급여보다 모자람"], prob="판정 없음 (금고가 정함)",
         branches=[br("밀림", "금고 부족", ["'급여 밀리기 시작' 사실", "밀린 일수 단계: " + " · ".join(f"{s['fromDay']}일 '{MOOD[s['moodFactor']]}' 충성 {s['loyaltyPerDay']}/일" for s in E["arrears"])],
                      {"arrears", "fact.WageArrearsStarted", "loyalty"} | {"moodFactor." + s["moodFactor"] for s in E["arrears"]}),
                   br("갚음", "금고 회복", [f"기분 '{MOOD[E['arrearsPaidMoodFactor']]}'"], {"arrears", "moodFactor." + E["arrearsPaidMoodFactor"], "wallet"})],
         reads_gate={"fortress.silver", "job"}, source="Economy/Payroll, economy.json"),
    dict(id="C:tax", name="소득세·지갑", kind="흐름", cat="돈", trigger="매일", roles="모든 주민", gate=["(없음)"], prob="판정 없음",
         branches=[br("오감", "늘", ["생업 수입 → 지갑, 세금 → 금고, 생활비 지출"], {"wallet", "fortress.silver"})],
         reads_gate={"job"}, source="Economy/Market·Payroll"),
    dict(id="C:grievance", name="직무 불만이 쌓임", kind="흐름", cat="일", trigger="결정 시점마다 계산", roles="나",
         gate=["직무 있음"], prob="판정 없음",
         branches=[br("못하는 일", "늘", [f"직무 기술이 필요보다 {G['misfitGap']} 이상 낮음: 레벨당 {G['misfitPerLevel']} (최대 {G['misfitMax']}), 관심 없으면 +{G['noInterest']}, {G['adaptDays']}일 적응"], {"grievance"}),
                   br("떼임", "늘", [f"숙련({G['uprootSkill']}+) 직무에서 바뀐 뒤 {G['uprootDays']}일: {G['uprootBase']}"], {"grievance"}),
                   br("녹초", "늘", [f"피로 ≥ {G['overworkFrom']}: 최대 {G['overworkMax']}"], {"grievance"})],
         reads_gate={"job"}, reads_prob={"skill.farming", "interest", "fatigue"}, source="AI/Grievance, balance.grievance"),
    dict(id="C:shirk", name="태업", kind="코드 규칙", cat="일", trigger="근무 시간의 결정 시점", roles="나",
         gate=["근무 시간에 직무 대신 다른 행동을 고름 (직무 점수 − 불만 × 반발 계수가 밀림)"],
         prob="복종도 O = (기본 + 충성 비율) × 성격(반골 ×0.7·충직 ×1.3·냉소 ×0.8) × (1 + 질서 가치관 × k) × 스트레스 상태\n반발 계수 R = 1/O (" + f"{G['resistMin']}~{G['resistMax']})",
         branches=[br("태업", "점수가 정함", [f"하루 처음이면 '태업' 사실(원인 = 불만 출처), 충성 −{G['shirkLoyalty']} × R", f"불만 ≥ {G['dislikedFrom']}이면 기분 '{MOOD[G['dislikedMoodFactor']]}'", "같은 작업장 동료에게 앙금(동기 줄)"],
                      {"fact.Shirked", "loyalty", "moodFactor." + G["dislikedMoodFactor"]})],
         reads_gate={"grievance", "schedule"}, reads_prob={"loyalty", "trait.rebel", "trait.loyal", "trait.cynic", "value.order", "stress"}, source="AI/DecisionSystem·Grievance"),
    dict(id="C:passive", name="함께 일하며 생기는 일", kind="코드 규칙", cat="관계", trigger="정시", roles="같은 작업장에서 지금 함께 일하는 쌍(ID 순)",
         gate=["둘 다 일하는 중, 같은 작업장"], prob="Social 스트림 한 번으로 하나 (합이 1을 넘으면 비례로 줄임)",
         branches=[br("잡담", f"{PS['chatChance'] * 100:g}% × (1 + {PS.get('chatAffinityWeight', 0):g} × 두 방향 평균 호감/100)", ["상호작용 '잡담' 결과"], {"→chat"}),
                   br("가르침", f"같은 직무 기술 레벨 차 ≥ {PS['teachSkillGap']}일 때 {PS['teachChance'] * 100:g}% × (1 + {PS.get('teachRespectWeight', 0):g} × 배우는 쪽→가르치는 쪽 존경/100)", ["상호작용 '가르침(곁에서)' 결과"], {"→passive_teach"}),
                   br("마찰", f"한쪽→상대 호감 ≤ {PS['frictionAffinityAtMost']}일 때 {PS['frictionChance'] * 100:g}% × (1 + {PS.get('frictionGrudgeWeight', 0):g} × 앙금/100)", ["상호작용 '마찰' 결과"], {"→friction"}),
                   br("없음", "나머지", ["함께 일한 시간 +1"], {"workedNear"})],
         reads_gate={"job", "place"}, reads_prob={"skill.farming", "relation.affinity", "relation.respect", "motive.grudge"}, source="Social/PassiveInteractions"),
    dict(id="C:schedule", name="일과표", kind="흐름", cat="시간", trigger="매분", roles="나", gate=["(없음)"],
         prob="일과 칸 = 일과표(직무별 표) · 훈련 방침이면 마지막 근무 구간 끝이 훈련" + (f" · 특성 '{TRAIT.get(load('schedule.json').get('lateSleeperTrait'), '')}'이면 수면이 {load('schedule.json').get('lateSleeperShiftHours')}시간 늦춰지고 비워진 앞부분은 자유" if load("schedule.json").get("lateSleeperTrait") else ""),
         branches=[br("일과 칸", "늘", ["식사·근무·훈련·자유·수면 칸 → 행동의 고려 요소 schedule.*"], {"schedule"})],
         reads_gate=set(), reads_prob={"job", "training"} | ({"trait." + load("schedule.json")["lateSleeperTrait"]} if load("schedule.json").get("lateSleeperTrait") else set()), source="Characters/Schedule, schedule.json"),
    dict(id="C:worktrust", name="함께 일하며 믿게 됨", kind="코드 규칙", cat="관계", trigger=f"함께 일한 {PS['trustEveryHours']}시간마다", roles="같은 작업장의 쌍",
         gate=[f"나→상대 호감 ≥ {PS['trustMinAffinity']}"], prob="판정 없음",
         branches=[br("신뢰", "늘", [f"나→상대 신뢰 +{PS['trustDelta']} (성격 " + mults(PS["trustTraitMultipliers"], TRAIT) + ")", "'함께 일하며 믿게 됨' 사실"],
                      {"relation.trust", "fact.WorkedTogetherTrust"})],
         reads_gate={"workedNear", "relation.affinity"}, reads_prob={"trait." + t for t in PS["trustTraitMultipliers"]}, source="Social/PassiveInteractions"),
    dict(id="C:company", name="곁에 있기만 해도", kind="흐름", cat="관계", trigger="매분", roles="나",
         gate=[f"같은 곳에서 {'·'.join(PS['companyActivities'])} 중인 친구·아는 사이"], prob="판정 없음",
         branches=[br("사교 참", "늘", [f"친구 1명당 사교 +{PS['companySocialPerFriend']}, 아는 사이(호감 ≥ {PS['companyAcquaintanceMinAffinity']}) +{PS['companySocialPerAcquaintance']}, 최대 +{PS['companySocialMax']} /시간"], {"need.social"})],
         reads_gate={"place", "label.friend", "label.best_friend", "relation.affinity"}, source="Social/PassiveInteractions"),
    dict(id="C:collab", name="사이 나쁜 동료와 일함", kind="흐름", cat="일", trigger="생산할 때", roles="작업장",
         gate=[f"같은 작업장에 서로 호감 ≤ {PS['collaborationBadAffinityAtMost']}인 동료"], prob="판정 없음",
         branches=[br("느려짐", "늘", [f"동료 한 명당 협업 계수 −{PS['collaborationBadPenalty']}"], {"fortress.food", "fortress.material"})],
         reads_gate={"place", "relation.affinity"}, source="Social/PassiveInteractions"),
    dict(id="C:seat", name="단골 자리 빼앗김", kind="코드 규칙", cat="관계", trigger="자리를 고를 때", roles="나 → 내 단골 자리에 앉은 사람",
         gate=["내 단골 자리에 남이 앉아 있음, 그 사람이 친구가 아님"], prob="판정 없음",
         branches=[br("마찰", "늘", ["나→그 사람 호감 감소 (seats.frictionAffinity)", "'단골 자리 빼앗김' 사실"], {"relation.affinity", "fact.SeatTaken"})],
         reads_gate={"place", "label.friend", "label.best_friend"}, source="Fortress/Seats"),
    dict(id="C:decay", name="관계가 옅어짐", kind="흐름", cat="관계", trigger="매일 00:00", roles="모든 방향 쌍",
         gate=[f"{B['relations']['decayStartDays']}일 동안 상호작용 없음, |호감| < {B['relations']['decayExemptAbsAffinity']}"], prob="판정 없음",
         branches=[br("옅어짐", "늘", [f"호감이 0 쪽으로 {B['relations']['decayPerDay']}/일"], {"relation.affinity"})],
         reads_gate={"relation.affinity"}, source="Social/Relationships"),
    dict(id="C:impression", name="첫인상", kind="코드 규칙", cat="관계", trigger="런 시작", roles="모든 방향 쌍", gate=["(없음)"],
         prob=f"호감 = 종족 태도 × 성격 배수(개방적 ×0.5·편협 ×1.5) + 성격 궁합 + (상대 매력 − {B['relations']['firstImpression']['charismaBase']}) × {B['relations']['firstImpression']['charismaPerPoint']} ± 잡음 {B['relations']['firstImpression']['noise']}",
         branches=[br("정해짐", "늘", [f"호감(식대로), 신뢰 {B['relations']['firstImpression']['trust']}, 존경 {B['relations']['firstImpression']['respectBase']} + 기술 레벨 × {B['relations']['firstImpression']['respectPerSkillLevel']}"],
                      {"relation.affinity", "relation.trust", "relation.respect"})],
         reads_gate=set(), reads_prob={"race.attitude", "trait.open_minded", "trait.bigoted", "stat.cha", "trait.kind", "trait.coward", "trait.proud", "trait.sharp_tongue", "trait.drunkard"}, source="Social/Relationships"),
    dict(id="C:backstory", name="시작 사연", kind="코드 규칙", cat="관계", trigger="런 시작", roles=f"겹치지 않는 쌍 {B['relations']['startingTemplatePairs']}개(Generation 스트림)",
         gate=["(없음)"], prob="템플릿 중 무작위", branches=[br(t["id"], "무작위", [f"A→B {adds(t['aToB'], AXIS)} / B→A {adds(t['bToA'], AXIS)}"], {"relation.affinity", "relation.trust", "relation.respect", "fact.Backstory"}) for t in B["relations"]["templates"]],
         source="Social/Relationships"),
    dict(id="C:observe", name="부상을 알아챔", kind="코드 규칙", cat="관계", trigger="말을 걸 때·곁에 있을 때", roles="나 → 다친 사람",
         gate=["상대의 부상 단계가 내가 알던 것과 다름"], prob="판정 없음",
         branches=[br("알아챔", "늘", ["'부상을 알아챔' 사실 → 안부 대사가 달라짐"], {"fact.ObservedInjury"})], reads_gate={"injury", "place"}, source="Social/Interactions"),
    dict(id="C:injury", name="부상 경과", kind="코드 규칙", cat="몸", trigger="정시", roles="다친 사람 (Combat 스트림, ID 순)", gate=["부상 있음"],
         prob=f"빈사: 쓰러진 뒤 치료 시작까지 시한 / 중상 미치료: 매일 {TR['severeUntreatedDailyDeath'] * 100:g}% 사망 판정 / 치료된 중상: 고비 max({TR['severeTreatedDeathMin'] * 100:g}%, {TR['severeTreatedDeathBase'] * 100:g}% − 치유 기술 × {TR['severeTreatedDeathPerSkill'] * 100:g}%p)",
         # 사실 종류는 Sim/Combat/Aftermath.cs InjurySystem을 따른다: 빈사 시한 → "Death", 중상(미치료·고비) → "DiedOfWounds" 하나만.
         branches=[br("빈사 → 죽음", "치료 시작이 시한을 넘김", ["'죽음' 사실"], {"fact.Death", "injury"}),
                   br("중상 미치료 → 죽음", f"{TR['severeUntreatedDailyDeath'] * 100:g}%/일 고정", ["'상처로 죽음' 사실('죽음' 사실은 남지 않는다)"], {"fact.DiedOfWounds", "injury"}),
                   br("중상 미치료 → 덧남", "나머지", [f"'상처가 덧남' 사실, {TR['severeUntreatedDays']}일 버티면 경상"], {"fact.WoundFestering", "injury"}),
                   br("치료된 중상 → 고비 사망", "치유 기술이 정함", ["'상처로 죽음'"], {"fact.DiedOfWounds"}),
                   br("영구 부상", f"중상 24시간 미치료 {TR.get('permanentSevereUntreated', 0) * 100:g}% · 빈사에서 살아남 {TR.get('permanentDyingSurvived', 0) * 100:g}%",
                      ["특성 " + " 또는 ".join(f"'{t['name']}'({STAT[t['permanentInjury']['stat']]} −{TR.get('permanentStatDropMin', 1)}~{TR.get('permanentStatDropMax', 3)})" for t in TRAITS if t.get("permanentInjury")), "'영구 부상' 사실(원인 = 부상)"],
                      {"fact.PermanentInjury"} | {"trait." + t["id"] for t in TRAITS if t.get("permanentInjury")} | {"stat." + t["permanentInjury"]["stat"] for t in TRAITS if t.get("permanentInjury")}),
                   br("나음", "회복 시각", ["'나음' 사실"], {"fact.Recovered", "injury"})],
         reads_gate={"injury"}, reads_prob={"skill.healing"}, source="Combat/Aftermath InjurySystem, balance.treatment (중상 미치료 30%/일은 사용자 결정 2026-11-24, 점검에서 뺀다)"),
    dict(id="TREAT_DONE", name="치료 마침", kind="코드 규칙", cat="몸", trigger="치료하기(L10)를 마칠 때", roles="치유사 → 환자", gate=["치료 시간을 채움"],
         prob=f"치료 시간 = 기본 시간 × max({TR['timeMin']}, {TR['timeBase']} − 치유 기술 × {TR['timePerSkill']})",
         branches=[br("치료됨", "늘", [f"'치료받음' 사실, 경상은 {TR['lightTreatedDays']}일 뒤 나음, 중상은 {TR['complicationHours']}시간 뒤 고비 판정 한 번", "치유사 기술 경험"],
                      {"fact.Treated", "injury", "skill.healing"})], reads_gate={"injury"}, reads_prob={"skill.healing"}, source="AI/Treatment"),
    dict(id="C:scout", name="정찰 실종 (전투 담당)", kind="코드 규칙", cat="전투 여파", trigger="정찰병이 돌아올 때 (Combat/Waves)", roles="정찰병 (Combat 스트림)",
         gate=["정찰을 나갔음"], prob=f"실종 {B['battle']['aftermath']['scoutMissing'] * 100:g}% (보고 정확도가 높으면 절반, 전투 담당 몫)",
         branches=[br("돌아오지 않음", "판정", ["'정찰 실종' 사실(죽음의 한 갈래, Aftermath.Kill)"], {"fact.ScoutMissing"})],
         reads_gate={"battle.other"}, source="Combat/Waves (전투 담당, 읽기만)"),
    dict(id="C:death", name="죽음이 남기는 것", kind="코드 규칙", cat="마을의 때", trigger="사실 '죽음'·'상처로 죽음'·'정찰 실종' (Aftermath.Kill)",roles="죽은 사람의 친구들·본 사람들", gate=["친구(라벨) 또는 쓰러짐을 봄"],
         prob="판정 없음", branches=[br("기억·기분", "늘", ["친구들: 기억 '친구를 잃음'", f"친구들: 기분 '{MOOD.get(B['memory'].get('friendDiedMoodFactor'), '-')}' (죽은 사람마다 쌓임, 원인 = 죽음)",
                                                          "본 사람: 기억 '죽음을 목격함'(친구면 감정 더 큼)", "친구들의 걱정 → 슬픔(동기 줄)"],
                                         {"memory.FriendDied", "memory.WitnessedDeath"} | ({"moodFactor." + B["memory"]["friendDiedMoodFactor"]} if B["memory"].get("friendDiedMoodFactor") else set()))], reads_gate={"fact.Death", "fact.DiedOfWounds", "fact.ScoutMissing", "label.friend", "label.best_friend"}, source="Characters/Memories, Combat/Aftermath"),
    dict(id="C:battle_after", name="전투 여파 (전투 담당)", kind="코드 규칙", cat="전투 여파", trigger="웨이브가 끝날 때", roles="전투에 나선 주민",
         gate=["전투 결과"], prob="전투가 정함 (전투 담당 몫)",
         branches=[br("함께 싸움", "끝까지 선 사람들", ["'함께 싸움' 사실, 서로 기억 '함께 싸움'"], {"fact.FoughtTogether", "memory.FoughtTogether"}),
                   br("구원", "구한 사람·구해진 사람", ["'구원' 사실, 기억 '구원함'·'구원받음', 구해진 쪽 호감·신뢰↑, 영웅의 순간일 수 있음"], {"fact.Rescue", "memory.Saved", "memory.SavedBy", "relation.affinity", "relation.trust", "fact.HeroicMoment"}),
                   br("버려짐", "쓰러지는 걸 보고 도망친 사람이 있음", ["쓰러진 사람에게 기억 '버려짐'"], {"memory.Abandoned"}),
                   br("부상", "전투 피해", ["경상·중상·빈사 사실"], {"fact.InjuryLight", "fact.InjurySevere", "fact.InjuryDying", "injury"}),
                   br("웨이브 결과", "막음/함락", ["'웨이브 막음'·'웨이브 함락' 사실, 약탈·금고·스트레스"], {"fact.WaveDefended", "fact.WaveFallen", "fortress.silver", "stress"})],
         reads_gate={"battle.zone", "battle.other"}, source="Combat/Aftermath"),
    dict(id="C:memdecay", name="기억이 옅어짐", kind="흐름", cat="기억", trigger="매일", roles="나", gate=[f"핵심 기억(감정 |≥{B['memory']['coreEmotion']}|)이 아님"], prob="판정 없음",
         branches=[br("옅어짐", "늘", [f"강도 −{B['memory']['decayPerDay']}/일, 0이면 지움, 최대 {B['memory']['maxMemories']}개"], set())],
         reads_gate=set(), source="Characters/Memories"),
    dict(id="C:obedience", name="명령과 복종 (생활)", kind="코드 규칙", cat="성주", trigger="직무 행동 점수", roles="나", gate=["직무 배치 명령이 있음"],
         prob="명령 압력 × 복종도 O (태업 줄 참고)", branches=[br("따름/밀림", "점수가 정함", ["직무 행동 점수에 더하고 뺌"], {"→L1_Work"})],
         reads_gate={"job"}, reads_prob={"loyalty", "value.order", "trait.rebel", "trait.loyal", "trait.cynic", "stress"}, source="AI/Grievance"),
    dict(id="C:hero", name="영웅의 순간", kind="코드 규칙", cat="전투 여파", trigger="구원·혼자 남은 방어(전투)", roles="그 주민", gate=["전투가 정한 조건(전투 담당)"], prob="판정 없음",
         branches=[br("순간", "늘", ["'영웅의 순간' 사실 → 명성 +, 수치 풀림, 영웅 탄생 결정"], {"fact.HeroicMoment"})], reads_gate={"battle.other"}, source="Characters/Heroes"),
    dict(id="C:desert", name="탈영의 반응", kind="코드 규칙", cat="성주", trigger="탈영자가 성문에 닿을 때", roles="떠난 사람 → 남은 사람",
         gate=["성문 칸(또는 한 칸 안)에 닿음"], prob="판정 없음 (관계 라벨이 갈래를 정한다)",
         branches=[br("떠남", "늘", [f"상태 Deserted, '탈영' 사실(중요도 {B['desertion']['importance']}, 원인 = 탈영 결정)"], {"fact.Deserted"}),
                   br("친구의 반응", "떠난 사람을 " + "·".join(LABEL[l] for l in B["desertion"]["friendLabels"]) + "(으)로 여김",
                      [f"기분 '{MOOD[B['desertion']['friendMoodFactor']]}'(떠난 사람마다 쌓임)", "슬픔 동기(동기 줄)"], {"moodFactor." + B["desertion"]["friendMoodFactor"]}),
                   br("적의 반응", "떠난 사람을 " + "·".join(LABEL[l] for l in B["desertion"]["enemyLabels"]) + "(으)로 여김",
                      [f"기분 '{MOOD[B['desertion']['enemyMoodFactor']]}'"], {"moodFactor." + B["desertion"]["enemyMoodFactor"]})],
         reads_gate={"place"}, reads_prob={"label." + l for l in B["desertion"]["friendLabels"] + B["desertion"]["enemyLabels"]}, source="Sim/AI/Desertion"),
    dict(id="C:production", name="생산", kind="흐름", cat="일", trigger="근무 중 매분", roles="일하는 사람", gate=["직무 작업장에서 일하는 중"],
         prob=f"효율 = {E['production']['skillFactorBase']} + 직무 기술 × {E['production']['skillFactorPerLevel']} + 기분 ÷ {E['production']['moodDivisor']} ({E['production']['efficiencyMin']}~{E['production']['efficiencyMax']})"
              " × 능력치 계수(직무의 statFactor) × 계절(" + " · ".join(f"{x['fromDay']}~{x['toDay']}일 ×{x['factor']}" for x in E["production"]["seasons"]) + ") × 적응 × 사이 나쁜 동료",
         branches=[br("만듦", "늘", ["식량·자재·술·장비를 만들고 생업 수입·직무 기술 경험"], {"fortress.food", "fortress.material", "wallet", "skill.farming", "skill.cooking", "skill.craft"})],
         reads_gate={"job", "place"}, reads_prob={"skill.farming", "skill.cooking", "skill.craft", "mood", "stat.str", "day", "relation.affinity"}, source="Economy/ProductionSystem, economy.json production"),
    dict(id="C:market", name="시장 값", kind="흐름", cat="돈", trigger="매일", roles="시장", gate=["(없음)"], prob="기본가, 식량이 남으면 할인 (13.6)",
         branches=[br("값", "늘", ["끼니·술·식량 값"], {"market.price"})], reads_gate={"fortress.food"}, source="Economy/Market"),
    dict(id="C:build", name="공사", kind="코드 규칙", cat="요새", trigger="짓기 명령 뒤", roles="일꾼", gate=["자재가 있음 (없으면 기다림)"], prob="일한 시간",
         branches=[br("완공", "일 시간을 채움", ["시설이 생기거나 단계가 오름"], {"facility.canteen", "facility.quarters", "facility.tavern", "facility.shrine", "facility.infirmary", "facility.training_ground", "facility.market", "facility.workplace"})],
         reads_gate={"fortress.material", "fortress.silver"}, source="Fortress/ConstructionSite"),
    dict(id="C:move", name="걸음", kind="흐름", cat="몸", trigger="이동 중", roles="나", gate=["(없음)"], prob="속도 = 기본 + 민첩 × 계수, 짐을 들면 느림",
         branches=[br("옮김", "늘", ["있는 곳이 바뀜(오가는 시간이 욕구를 깎는다)"], {"place"})], reads_prob={"stat.agi"}, source="Fortress/Movement"),
    dict(id="C:fortress", name="요새 지표", kind="흐름", cat="요새", trigger="정시", roles="요새", gate=["(없음)"], prob="판정 없음",
         branches=[br("셈", "늘", ["결속(친구 쌍 비율)·분위기(평균 기분)·지지(평균 충성)·종족 긴장"], {"fortress.cohesion", "fortress.mood", "fortress.support", "fortress.tension"})],
         reads_gate={"label.friend", "label.best_friend", "mood", "loyalty", "relation.affinity", "race"}, source="Social/FortressMetrics"),
    dict(id="C:battle", name="전투 중 (전투 담당)", kind="코드 규칙", cat="전투", trigger="전투 스텝", roles="배치된 주민", gate=["전투 단계, 배치 구역"],
         prob="체력 = 기본 + 근력·의지 계수, 속도 = 민첩, 명중·피해 = 기술·능력치·무기, 공포 증가 × 성격(겁쟁이 ×1.5·용맹 ×0.6·극복한 자 ×0.7)",
         branches=[br("싸움", "전투가 정함", ["공포·체력이 바뀌고 쓰러짐·부상·처치"], {"battle.fear", "battle.hp", "battle.other", "injury"})],
         reads_gate={"phase", "battle.zone"}, reads_prob={"stat.str", "stat.wil", "stat.agi", "skill.melee", "skill.ranged", "skill.magic", "trait.coward", "trait.brave", "trait.overcomer"}, source="Combat/*"),
]
for r in CODE_RULES:
    ev(r["id"], r["name"], r["kind"], r["cat"], r["trigger"], r["roles"], r["gate"], r["prob"], r["branches"],
       r.get("reads_gate", ()), r.get("reads_prob", ()), r["source"], flags=r.get("flags", ()))

# 성주 손잡이 ------------------------------------------------------------------
COMMANDS = [
    ("AssignJob", "직무 배치", "있음", ["직무가 바뀜, 작업장·같은 곳의 동료가 바뀜", "이전 직무가 숙련이면 '떼임' 불만", f"{E['jobChange']['churnDays']}일 안 다시 바꾸면 기분 '{MOOD[E['jobChange']['churnMoodFactor']]}'", f"적응 {E['jobChange']['adaptHours']}시간 생산 ×{E['jobChange']['adaptProductionFactor']}"],
     {"job", "place", "grievance", "moodFactor." + E["jobChange"]["churnMoodFactor"], "fact.(성주 명령)"}),
    ("SetPolicy", "정책 (배급)", "있음", ["배급: " + "/".join(POLICIES[0]["options"]) + " → 끼니 방법"], {"policy.ration", "fact.(성주 명령)"}),
    ("SetFarmPreference", "밭 방침", "있음", ["심을 작물"], {"fortress.food", "fact.(성주 명령)"}),
    ("OrderBuild", "짓기·강화·옮기기", "있음", ["시설이 생기고 자리·정원이 바뀜"], {"fortress.silver", "fortress.material", "fact.(성주 명령)", "→C:build"}),
    ("SaveDeployment", "배치 (전투 담당)", "있음", ["분대·구역"], {"battle.zone", "fact.(성주 명령)"}),
    ("ChooseDecision", "결정 고르기", "있음", ["결정 줄의 선택지 결과"], {"fact.(성주 명령)"}),
    ("AssignBed", "숙소 배정", "계획", ["같은 숙소 → 잠자리 이야기·마찰 (명세 07 7.11)"], {"place"}),
    ("SetTraining", "훈련 방침", "계획", ["훈련 기술"], {"training"}),
    ("SetTrainingPartner", "훈련 짝", "계획", ["함께 훈련 → 친해짐·동경·라이벌"], {"place"}),
    ("Exile", "추방", "계획", ["인구, 친구의 슬픔·불만"], set()),
    ("MerchantTrade", "상인 거래", "계획", ["식량·자재·은화"], {"fortress.food", "fortress.material", "fortress.silver"}),
    ("OrderCraft", "제작 주문", "계획", ["장비"], set()),
    ("HoldOccasion", "성주의 식탁 (손님 고르기·술)", "있음", ["손님 2~4명이 저녁에 성주의 식탁에 앉음 → 바탕 효과와 자리 사건(24.4·24.5)", "짬·식량(술 갈래면 술)을 냄"],
     {"occasion.attended", "occasion.now", "fortress.food", "fortress.silver", "fact.OccasionHeld", "fact.(성주 명령)"}),
]
for cid, nm, status, fx, w in COMMANDS:
    ev("CMD:" + cid, nm, "성주 손잡이", "성주", "성주가 언제든", "성주 → 주민·요새", ["단계: 생활(전투 명령은 전투)"], "성주의 선택",
       [br("명령", "성주", fx, w)], set(), set(), "Commands (07 7.11)", status=status)

# ---------------------------------------------------------------- 그래프

def build_graph(events):
    """상태 키 → 바꾸는 사건 · 문으로 읽는 사건 · 확률로만 읽는 사건. 엑셀 쓰기와 고리 검사(--check)가 함께 쓴다."""
    writers, gate_readers, prob_readers = defaultdict(list), defaultdict(list), defaultdict(list)
    for e in events:
        for b in e["branches"]:
            for k in b["writes"]:
                if k.startswith("→"):
                    continue
                if e not in writers[k]:
                    writers[k].append(e)
        for k in e["reads_gate"]:
            gate_readers[k].append(e)
        for k in e["reads_prob"] - e["reads_gate"]:
            prob_readers[k].append(e)
    return writers, gate_readers, prob_readers


event_by_id = {e["id"]: e for e in EVENTS}
writers, gate_readers, prob_readers = build_graph(EVENTS)
for k in list(writers) + list(gate_readers) + list(prob_readers):
    if k not in STATE:
        st(k, "기타", k, "")


def label(e):
    return f"{e['name']} ({e['id']})"


def next_events(e, b):
    out, seen = [], set()
    for k in sorted(b["writes"]):
        if k.startswith("→"):
            t = event_by_id.get(k[1:])
            if t and t["id"] not in seen:
                out.append("▶ " + t["name"])
                seen.add(t["id"])
    wide = []
    for k in sorted(b["writes"]):
        if k.startswith("→"):
            continue
        rs = [t for t in gate_readers.get(k, []) if t["id"] != e["id"] and t["kind"] not in ("흐름",)]
        if len(rs) > 6 or k.startswith("label."):
            wide.append(f"{STATE[k]['name']} {len(rs)}개" if rs else "")
            continue
        for t in rs:
            if t["id"] not in seen:
                out.append(t["name"])
                seen.add(t["id"])
    wide = [w for w in wide if w]
    if wide:
        out.append("[많이 읽힘: " + ", ".join(wide) + " — 사전·상태]")
    if any(k in ("stress", "mood") or k.startswith("moodFactor.") for k in b["writes"]):
        out.append("(기분·스트레스를 거쳐: 붕괴 행동·위로·속 얘기·악몽 등)")
    return out


# ---------------------------------------------------------------- 점검

def names(es):
    return ", ".join(sorted({e["name"] for e in es}))


ACCUM = {"stress", "mood", "fatigue", "loyalty", "need.hunger", "need.sleep", "need.recreation", "need.social", "fame", "day", "phase", "schedule"}
CHECKS = []
LIVE_KINDS = ("행동", "상호작용", "스토리렛", "결정", "동기", "특성 변화", "문턱", "코드 규칙")
for k, s_ in STATE.items():
    w, g, p = writers.get(k, []), gate_readers.get(k, []), prob_readers.get(k, [])
    if k.startswith("fact.") or k.startswith("moodFactor."):
        continue
    if s_["origin"] in ("런 시작", "시간", "전투", "런 시작·성장", "런 시작·변함", "특성 변화"):
        if not g and not p and not (s_["origin"] == "특성 변화" and not w):
            CHECKS.append(("효과 없는 상태", k, f"{s_['name']}: 있어도 어떤 사건·흐름도 읽지 않는다", "성격·능력 반응을 사건 갈래·배수로 넣는다"))
        if s_["origin"] == "특성 변화" and not w:
            CHECKS.append(("정의만 있음", k, f"{s_['name']}: 생기게 하는 규칙이 없다" + ("" if g or p else ", 읽는 사건도 없다"), "만드는 사건(영구 부상 03 3.9 등)을 붙인다"))
        continue
    if not w and (g or p):
        CHECKS.append(("죽은 조건", k, f"{s_['name']}: 읽는 사건 {len(g) + len(p)}개({names(g + p)[:120]}), 바꾸는 사건 없음", "만드는 사건을 설계하거나 조건을 고친다"))
    elif not w and not g and not p:
        CHECKS.append(("정의만 있음", k, f"{s_['name']}: 만드는 곳도 읽는 곳도 없다", "만드는 사건을 붙이거나 정의를 지운다"))
    elif w and not g and not p:
        CHECKS.append(("막다른 상태", k, f"{s_['name']}: 바뀌기만 하고 어떤 사건도 읽지 않는다 (만드는 사건: {names(w)[:120]})", "사건의 문·확률에 넣는다"))
    elif w and not g and s_["layer"] in ("관계", "기억", "동기"):
        CHECKS.append(("사건을 열지 못함", k, f"{s_['name']}: 확률의 크기만 바꾸고, 이것이 있어서 새로 일어나는 사건은 없다 (확률로 읽는 사건: {names(p)[:120]})", "이 상태를 근거로 하는 사건을 설계한다"))
for m in MOODS:
    k = "moodFactor." + m["id"]
    if not writers.get(k) and "need" not in m and "relationLabels" not in m and not m.get("workInterest"):
        CHECKS.append(("정의만 있음", k, f"기분 요인 '{m['name']}': 붙이는 코드·데이터가 없다", "붙이는 사건을 만든다"))
for e in EVENTS:
    if e["kind"] not in LIVE_KINDS:
        continue
    out = set()
    for b in e["branches"]:
        out |= {k for k in b["writes"] if not k.startswith("→")}
    goes = [k for k in out if any(t["id"] != e["id"] for t in gate_readers.get(k, []) + prob_readers.get(k, []))]
    leads = any(k.startswith("→") for b in e["branches"] for k in b["writes"])
    if not goes and not leads:
        CHECKS.append(("끝나는 사건", e["id"], f"{e['name']}: 결과({', '.join(sorted(out)) or '사실만'})를 다음 사건이 읽지 않는다", "결과를 동기 sources·onFact 스토리렛·조건으로 잇는다"))
TIP = {"고정 판정": "판정 확률에 관계·성격·상태·능력치 보정을 넣는다", "실행 없음": "실행(exec)을 정의한다",
       "번짐 확률 고정(성격만)": "스트레스·호감·앙금 강도로 번짐 확률을 흔든다", "ID 분기": "직무 ID 비교 대신 데이터 필드(관심·기술)로"}
for e in EVENTS:
    for f in sorted(e["flags"]):
        bs = [b for b in e["branches"] if ("번짐" in b["name"]) == (f == "번짐 확률 고정(성격만)")] or e["branches"]
        if f == "고정 판정":
            bs = [b for b in e["branches"] if "고정" in b["chance"]] or bs
        CHECKS.append((f, e["id"], f"{e['name']}: " + "; ".join(f"{b['name']} — {b['chance']}" for b in bs)[:300], TIP[f]))
    if e["trigger"][:1].isdigit():
        continue  # 정해진 시각의 캠페인 장면(영주 부임 등)은 근거 규칙 밖 (17.8, 2026-11-30)
    if e["kind"] in ("스토리렛", "결정") or (e["kind"] == "행동" and e["cat"] == "마음"):
        if e["reads_gate"] and e["reads_gate"] <= ACCUM | {k for k in STATE if k.startswith("fortress.") or k.startswith("facility.")} | {"wallet", "market.price", "place"}:
            CHECKS.append(("근거 약한 문", e["id"], f"{e['name']}: 문이 누적 수치·자원만 읽는다 ({', '.join(sorted(e['reads_gate']))})", "근거 사실(기억·관계·최근 사건·직무 상태)을 문에 넣는다 (17.2 N1)"))
VOCAB = OrderedDict([
    ("행동 문", {"need", "schedule", "job", "training", "interest", "wallet", "stress", "burden", "grievance", "arrears", "loyalty", "battle.fear", "injury", "skill", "battle", "policy", "phase", "facility", "motive", "place", "market.price"}),
    ("상호작용 조건", {"stress", "mood", "stat.cha", "value", "trait", "relation", "memory", "workedNear", "motive"}),
    ("스토리렛 조건", {"stat", "fame", "hero", "stress", "loyalty", "mood", "race", "job", "age", "skill", "interest", "need", "fatigue", "grievance", "injury", "day", "phase", "fortress", "relation", "label", "workedNear", "trait", "memory", "motive", "fact"}),
])
WANT = [("직무", "job"), ("일하는 장소·같은 곳", "place"), ("능력치", "stat"), ("성격 특성", "trait"), ("가치관", "value"), ("관계", "relation"),
        ("관계 라벨", "label"), ("기억", "memory"), ("최근 사건", "fact"), ("부상", "injury"), ("피로", "fatigue"), ("지갑·체불", "arrears"),
        ("전투·배치", "battle"), ("요새 자원", "fortress"), ("시간·날짜", "day")]
for ctx, have in VOCAB.items():
    missing = [nm for nm, k in WANT if not any(k == h or k.startswith(h) or h.startswith(k) for h in have)]
    if missing:
        CHECKS.append(("물을 수 없는 조건", ctx, f"{ctx}에서 물을 수 없다: {', '.join(missing)}", "조건 어휘(DslVocabulary)를 넓힌다"))
CHECKS.append(("물을 수 없는 조건", "친구·동료의 상태", "어느 맥락에서도 '내 친구가 지금 다쳤나/스트레스가 높나'를 직접 묻지 못한다. 걱정 동기를 거쳐서만 읽힌다",
               "friendsOf(self) 같은 집합 조건을 어휘에 더한다"))

# ---------------------------------------------------------------- 쓰기

HEAD_FILL = PatternFill("solid", fgColor="FF3B4A5A")
HEAD_FONT = Font(bold=True, color="FFFFFFFF")
WRAP = Alignment(wrap_text=True, vertical="top")
THIN = Border(bottom=Side(style="thin", color="FFD0D0D0"))
GROUP = Border(top=Side(style="medium", color="FF8090A0"))
FILLS = {"있음": "FFE8F5E9", "계획": "FFFFF8E1", "죽은 조건": "FFFFEBEE", "실행 없음": "FFFFEBEE", "막다른 상태": "FFFFF3E0", "끝나는 사건": "FFFFF3E0",
         "사건을 열지 못함": "FFFFFDE7",
         "정의만 있음": "FFFFEBEE", "고정 판정": "FFE3F2FD", "근거 약한 문": "FFF3E5F5",
         "물을 수 없는 조건": "FFFCE4EC", "실측 0": "FFFFEBEE", "효과 없는 상태": "FFF5F5F5", "번짐 확률 고정(성격만)": "FFE3F2FD", "ID 분기": "FFF3E5F5"}


def sheet(wb, title, headers, widths, rows, fill_col=None, group_col=None):
    if title in wb.sheetnames:
        del wb[title]
    ws = wb.create_sheet(title)
    ws.append(headers)
    for c in ws[1]:
        c.fill, c.font, c.alignment = HEAD_FILL, HEAD_FONT, Alignment(wrap_text=True, vertical="center")
    prev = None
    for r in rows:
        ws.append(["\n".join(v) if isinstance(v, (list, tuple)) else v for v in r])
        row = ws.max_row
        for c in ws[row]:
            c.alignment, c.border = WRAP, THIN
        if fill_col is not None:
            f = FILLS.get(r[fill_col])
            if f:
                ws.cell(row, fill_col + 1).fill = PatternFill("solid", fgColor=f)
        if group_col is not None and r[group_col] != prev:
            for c in ws[row]:
                c.border = GROUP
            prev = r[group_col]
    for i, w in enumerate(widths, 1):
        ws.column_dimensions[get_column_letter(i)].width = w
    ws.freeze_panes = "C2"
    ws.auto_filter.ref = ws.dimensions
    return ws


# ---------------------------------------------------------------- 실측 (18.5)

OWN_FACT_KINDS = ("행동", "상호작용", "스토리렛", "결정")


def obs_keys(e):
    """이 사건이 일어났다고 셀 사실 종류. 여러 사건이 함께 쓰는 사실(동기 생김·라벨 바뀜 등)은 빼고 이 사건만의 사실만 센다."""
    if e["kind"] == "행동":
        a = next((x for x in ACTIONS if x["id"] == e["id"]), {})
        # 중요도가 있는 행동만 결정 사실을 남긴다. 전투 행동은 전투 사실(구원 등)로 남아 코드 규칙 줄에서 센다.
        return {e["id"]} if a.get("logImportance") and a.get("category") != "battle" else set()
    if e["kind"] in OWN_FACT_KINDS:
        return {e["id"]}
    keys = set()
    for b in e["branches"]:
        for k in b["writes"]:
            if k.startswith("fact.") and len(writers.get(k, [])) == 1:
                keys.add(k[5:])
    return keys


def fact_label(st_):
    e = event_by_id.get(st_) or event_by_id.get("CMD:" + st_)
    if e:
        return e["name"]
    s = STATE.get("fact." + st_)
    return s["name"] if s else st_


def summarize_facts(path):
    meta, facts, by_st = None, {}, defaultdict(list)
    with open(path, encoding="utf-8") as f:
        for line in f:
            if not line.strip():
                continue
            j = json.loads(line)
            if "meta" in j:
                meta = j
                continue
            facts[(j["s"], j["id"])] = j
            by_st[j["st"]].append(j)
    seeds = (meta or {}).get("seeds") or max([j["s"] for j in facts.values()] or [1])
    depth_memo = {}

    def depth(j):
        key = (j["s"], j["id"])
        if key in depth_memo:
            return depth_memo[key]
        depth_memo[key] = 0
        best = 0
        for c in j["c"]:
            p = facts.get((j["s"], c[0]))
            if p:
                best = max(best, 1 + depth(p))
        depth_memo[key] = best
        return best

    def chain(j):
        out, cur, seen = [], j, set()
        while cur and len(out) < 6 and (cur["s"], cur["id"]) not in seen:
            seen.add((cur["s"], cur["id"]))
            day, hour = cur["t"] // 1440 + 1, cur["t"] % 1440 // 60
            out.append(f"[{day}일 {hour}시] " + (cur.get("tx") or fact_label(cur["st"])))
            nxt = None
            for c in cur["c"]:  # 가장 깊은 원인을 따라간다
                p = facts.get((cur["s"], c[0]))
                if p and (nxt is None or depth(p) > depth(nxt)):
                    nxt = p
            cur = nxt
        return out

    def motive_hits(e):
        # 동기 생김 줄 (M:종류<계기): 그 종류의 '동기 생김' 사실 가운데 이 계기 사실이 원인인 것 (18.5)
        mid, src = e["id"][2:].split("<", 1)
        formed = [j for j in by_st.get("MotiveFormed", []) if j.get("tk") == "log.motive.formed." + mid]
        fact_srcs = {s.get("fact") for m_ in MOTIVES if m_["id"] == mid for s in m_.get("sources", []) if s.get("fact")}
        def cause_sts(j):
            return {facts[(j["s"], c[0])]["st"] for c in j["c"] if (j["s"], c[0]) in facts}
        if src in fact_srcs:
            return [j for j in formed if src in cause_sts(j)]
        return [j for j in formed if not (cause_sts(j) & fact_srcs)]  # 기억 계기: 사실 계기가 원인이 아닌 것

    events = {}
    for e in EVENTS:
        if e["kind"] == "동기" and re.fullmatch(r"M:\w+<\w+", e["id"]):
            keys = {"MotiveFormed"}
            hits = motive_hits(e)
        else:
            keys = obs_keys(e)
            hits = [j for k in sorted(keys) for j in by_st.get(k, [])]
        top = Counter()
        for j in hits:
            for c in j["c"]:
                p = facts.get((j["s"], c[0]))
                top[(fact_label(p["st"]) if p else "(기록 밖)") + ("·성주" if c[1] == "Command" else "")] += 1
        example = max(hits, key=lambda j: (depth(j), -j["s"], -j["id"])) if hits else None
        events[e["id"]] = {
            "keys": sorted(keys), "n": len(hits), "perRun": round(len(hits) / seeds, 2),
            "noCause": round(sum(1 for j in hits if not j["c"]) / len(hits), 2) if hits else None,
            "top": [[k, v] for k, v in sorted(top.items(), key=lambda kv: (-kv[1], kv[0]))[:5]],
            "example": chain(example) if example else [],
        }
    return {"meta": meta, "events": dict(sorted(events.items()))}


def load_measure(facts_path=None):
    if facts_path:
        m = summarize_facts(facts_path)
        MEASURE.write_text(json.dumps(m, ensure_ascii=False, indent=1), encoding="utf-8")
        return m
    if MEASURE.exists():
        return json.loads(MEASURE.read_text(encoding="utf-8"))
    return None


def measure_text(m, eid):
    """사건 하나의 실측 세 칸: 요약, 흔한 직접 원인, 원인 사슬 예시."""
    if not m:
        return "실측 없음 (헤드리스 -facts 1 → 도구 --facts)", "", ""
    x = m["events"].get(eid)
    if not x:
        return "실측 없음 (이 사건은 측정 뒤에 생겼다)", "", ""
    if not x["keys"]:
        return "셀 수 없다 (이 사건만의 사실을 남기지 않는다: 중요도 없는 행동·전투 행동·다른 사건과 같은 사실)", "", ""
    head = f"런당 {x['perRun']}번 (모두 {x['n']}번)"
    if x["keys"] == ["MotiveFormed"]:
        head += f" · 강도가 {B['motives']['formedFactAt']}을 넘어 '동기 생김' 사실이 된 것만 센다"
    if x["noCause"] is not None:
        head += f" · 원인 없는 사실 {round(x['noCause'] * 100)}%"
    top = " · ".join(f"{k} {v}" for k, v in x["top"]) or "(직접 원인 없음)"
    return head, top, "\n  ← ".join(x["example"])


def build(path=XLSX, measure=None):
    wb = openpyxl.load_workbook(path)
    for s in SHEETS:
        if s in wb.sheetnames:
            del wb[s]

    order = ["몸", "마음", "기분 요인", "동기", "능력", "성격", "일", "돈", "관계", "기억", "명성", "최근 사건", "요새", "시간", "전투", "기타"]
    srows = []
    for k, s in sorted(STATE.items(), key=lambda kv: (order.index(kv[1]["layer"]) if kv[1]["layer"] in order else 99)):
        w, g, p = writers.get(k, []), gate_readers.get(k, []), prob_readers.get(k, [])
        verdict = ""
        for c in CHECKS:
            if c[1] == k:
                verdict = c[0]
                break
        srows.append([s["layer"], k, s["name"], s["rng"], s["origin"], names(w), names(g), names(p), s["screen"], verdict])
    sheet(wb, "사전·상태", ["층", "상태 키", "이름", "범위·값", "처음 정해지는 곳", "바꾸는 사건", "문으로 읽는 사건(이게 없으면 안 일어남)", "확률로 읽는 사건(크기·가중치)", "화면", "판정"],
          [9, 24, 20, 22, 12, 48, 48, 48, 18, 14], srows, fill_col=9, group_col=0)

    vocab_rows = []
    terms = defaultdict(set)
    TERM_PAT = r"relation\([^)]*\)\.\w+|label\([^)]*\)\s*==\s*'\w+'|memory\([^)]*\)|motive\([^)]*\)|has\([^)]*\)|hoursWorkedNear\([^)]*\)|valueGap\([^)]*\)|resource\([^)]*\)|facilityOpen\([^)]*\)|workplaceOpen\([^)]*\)|canEat\([^)]*\)|price\([^)]*\)|count\([^)]*\)|\b\w+\.(?:skill\.\w+\.interest|skill\.\w+|need\.\w+|stat\.\w+|\w+)\b|\bphase\b"

    def collect(expr, who, ctx):
        if not expr:
            return
        for m in re.finditer(TERM_PAT, str(expr)):
            order_ = []

            def norm(mm):
                if mm[1] not in order_:
                    order_.append(mm[1])
                return ["X", "Y", "Z"][min(order_.index(mm[1]), 2)]

            t = re.sub(r"\b(self|target|host|guest|elder|mourner|proposer|hero|sufferer|troubled|listener|accuser|accused|worker|worrier|giver|receiver|insulter|victim|brawler|ally)\b", norm, m[0])
            t = re.sub(r"'\w+'", "'…'", t) if not t.startswith(("has", "memory", "motive", "label", "facilityOpen", "resource", "count")) else t
            if re.fullmatch(r"X\.\w+|\w+\.\w+", t) and t.split(".")[-1] not in PROP and not t.startswith(("schedule", "policy", "fortress", "fact")):
                continue
            terms[(ctx, t)].add(who)
    for a in ACTIONS:
        for g in a.get("gate") or []:
            collect(g, ACT_NAME[a["id"]], "행동 문")
        for c in a.get("considerations") or []:
            terms[("행동 고려 요소", c["input"] + (f"({c['arg']})" if c.get("arg") else ""))].add(ACT_NAME[a["id"]])
    for x in INTERACTIONS:
        collect(x.get("condition"), INTER_NAME[x["id"]], "상호작용 조건")
        if x.get("escalate", {}).get("condition"):
            collect(x["escalate"]["condition"], INTER_NAME[x["id"]] + " 번짐", "상호작용 조건")
    for s in STORYLETS:
        if s.get("tutorial"):
            continue
        for r in s.get("roles", []):
            collect(r.get("filter"), ST_NAME.get(s["id"], s["id"]), "스토리렛 조건")
            collect(r.get("priority"), ST_NAME.get(s["id"], s["id"]), "스토리렛 조건")
        for c in s.get("conditions", []):
            collect(c, ST_NAME.get(s["id"], s["id"]), "스토리렛 조건")
    for (ctx, t), whos in sorted(terms.items()):
        rk = sorted(reads(t.replace("X", "self").replace("Y", "target"))) or sorted(set(cons_reads({"input": t.split("(")[0], "arg": t[t.find("(") + 1:-1] if "(" in t else None})))
        vocab_rows.append([ctx, t, ko(t.replace("X", "self").replace("Y", "target").replace("Z", "ally")) if ctx != "행동 고려 요소" else INPUT_KO.get(t.split("(")[0], t), ", ".join(rk), len(whos), ", ".join(sorted(whos))])
    for ctx, have in VOCAB.items():
        vocab_rows.append([ctx, "(물을 수 있는 것 전체)", "", ", ".join(sorted(have)), "", "어휘: Assets/Talehold/Data/Dsl/DslVocabulary.cs"])
    sheet(wb, "사전·조건", ["맥락", "조건(원문)", "풀이", "읽는 상태 키", "쓰는 사건 수", "쓰는 사건"], [14, 40, 40, 30, 8, 60], vocab_rows, group_col=0)

    erows = []
    kind_order = ["성주 손잡이", "행동", "상호작용", "스토리렛", "결정", "동기", "특성 변화", "문턱", "코드 규칙", "흐름"]
    for e in sorted(EVENTS, key=lambda e: (kind_order.index(e["kind"]) if e["kind"] in kind_order else 99)):
        for i, b in enumerate(e["branches"]):
            first = i == 0
            erows.append([e["id"], e["name"], e["kind"] if first else "", e["cat"] if first else "", e["trigger"] if first else "",
                          e["roles"] if first else "", e["gate"] if first else "", e["prob"] if first else "",
                          b["name"], b["chance"], b["effects"], ", ".join(sorted(k for k in b["writes"] if not k.startswith("→"))),
                          ", ".join(next_events(e, b)), e["status"] if first else "", ", ".join(sorted(e["flags"])) if first else "", e["source"] if first else ""])
    ws = sheet(wb, "사전·사건", ["ID", "이름", "종류", "범주", "계기(언제 검사)", "배역(누가 → 누구에게)", "문(하나라도 거짓이면 안 일어남)", "확률 식(문을 통과한 뒤)",
                                  "판정 갈래", "갈래 확률", "결과", "바뀌는 상태 키", "다음 사건(이 결과를 문으로 읽음)", "상태", "점검", "출처"],
               [16, 20, 10, 8, 18, 28, 40, 48, 16, 30, 44, 30, 40, 7, 14, 20], erows, fill_col=13, group_col=0)

    checks = list(CHECKS)
    if measure:
        mm = measure.get("meta") or {}
        cond = f"봇 {mm.get('bot')} · 시드 {mm.get('seeds')} · {mm.get('days')}일"
        for e in EVENTS:
            x = measure["events"].get(e["id"])
            if x and x["keys"] and x["n"] == 0 and e["kind"] not in ("흐름", "성주 손잡이", "동기") and e["status"] == "있음":
                checks.append(("실측 0", e["id"], f"{e['name']}: 측정({cond})에서 한 번도 일어나지 않았다", "문이 너무 좁은지, 계기가 오는지 본다(사건 보기의 앞 사건)"))
    crow = [[c[0], c[1], c[2], c[3]] for c in sorted(checks, key=lambda c: list(FILLS).index(c[0]) if c[0] in FILLS else 99)]
    sheet(wb, "사전·점검", ["종류", "대상", "내용", "고칠 방향"], [16, 26, 80, 50], crow, fill_col=0, group_col=0)

    # ---- 사전·실측
    mrows = []
    mm = (measure or {}).get("meta") or {}
    cond = f"봇 {mm.get('bot')} · 시드 {mm.get('seeds')} · {mm.get('days')}일 · {mm.get('campaign')}" if measure else ""
    for e in sorted(EVENTS, key=lambda e: e["id"]):
        head, top, ex = measure_text(measure, e["id"])
        x = (measure or {}).get("events", {}).get(e["id"]) or {}
        mrows.append([e["id"], e["name"], e["kind"], ", ".join(x.get("keys", [])), x.get("perRun"), head, top, ex.replace("\\n", "\n"), cond])
    sheet(wb, "사전·실측", ["ID", "이름", "종류", "센 사실", "런당 횟수", "요약", "흔한 직접 원인(원인 사실 · 개수)", "원인 사슬 예시(가장 긴 실제 사슬)", "측정 조건"],
          [16, 22, 10, 18, 9, 30, 44, 80, 26], mrows, group_col=2)

    # ---- 사전·한 줄: 사건 보기가 읽는 표
    check_of = defaultdict(list)
    for c in checks:
        check_of[c[1]].append(c[0])

    def before(e):
        lines = []
        for tag, keys in (("문", sorted(e["reads_gate"])), ("확률", sorted(e["reads_prob"] - e["reads_gate"]))):
            for k in keys:
                ws_ = [w for w in writers.get(k, []) if w["id"] != e["id"]]
                main = [w for w in ws_ if w["kind"] != "흐름"] or ws_
                nm = STATE.get(k, {}).get("name", k)
                origin = STATE.get(k, {}).get("origin", "")
                src = ", ".join(sorted({w["name"] + ("(계획)" if w["status"] != "있음" else "") for w in main})[:6]) + (f" 외 {len(main) - 6}" if len(main) > 6 else "")
                lines.append(f"[{tag}] {nm} ← " + (src or f"({origin}에 정해짐)" if origin != "변함" else src or "(바꾸는 사건 없음 — 죽은 조건)"))
        return "\n".join(lines)

    orow = []
    labels = []
    for e in sorted(EVENTS, key=lambda e: (e["kind"], e["name"])):
        lab = f"{e['name']} ({e['id']})"
        labels.append(lab)
        branches = "\n".join(f"▸ {b['name']} — {b['chance']}\n    " + "; ".join(b["effects"]) for b in e["branches"])
        nexts = sorted({n for b in e["branches"] for n in next_events(e, b)})
        head, top, ex = measure_text(measure, e["id"])
        orow.append([lab, e["id"], e["name"], f"{e['kind']} · {e['cat']} · {e['status']}", e["trigger"], e["roles"],
                     "\n".join(e["gate"]) if isinstance(e["gate"], list) else e["gate"], e["prob"], branches, before(e), ", ".join(nexts),
                     ", ".join(sorted(set(check_of.get(e["id"], [])))) or "—", head, top, ex.replace("\\n", "\n"), e["source"]])
    sheet(wb, "사전·한 줄", ["고르기", "ID", "이름", "종류 · 범주 · 상태", "계기", "배역", "문", "확률 식", "판정 갈래와 결과", "앞 사건(이 사건이 읽는 상태 ← 그 상태를 바꾸는 사건)",
                            "다음 사건", "점검", "실측", "흔한 직접 원인", "원인 사슬 예시", "출처"],
          [30, 16, 20, 20, 18, 28, 40, 44, 50, 60, 40, 16, 26, 36, 60, 20], orow)

    # ---- 사건 보기
    if "사건 보기" in wb.sheetnames:
        del wb["사건 보기"]
    v = wb.create_sheet("사건 보기")
    v["A1"] = "사건 보기 — B3에서 사건을 고르면 아래가 바뀐다 (18.5)"
    v["A1"].font = Font(bold=True, size=13)
    v["A3"], v["B3"] = "사건", next((l for l in labels if "(X4_Desert)" in l), labels[0])
    v["A3"].font = Font(bold=True)
    v["B3"].fill = PatternFill("solid", fgColor="FFFFF8E1")
    v["B3"].font = Font(bold=True, size=12)
    n = len(labels) + 1
    dv = openpyxl.worksheet.datavalidation.DataValidation(type="list", formula1=f"='사전·한 줄'!$A$2:$A${n}", allow_blank=False)
    dv.error, dv.errorTitle = "목록에서 사건을 고르세요", "사건 보기"
    v.add_data_validation(dv)
    dv.add("B3")
    fields = [("종류 · 범주 · 상태", "D"), ("계기 (언제 검사하나)", "E"), ("배역 (누가 → 누구에게)", "F"), ("문 (하나라도 거짓이면 안 일어남)", "G"),
              ("확률 식 (문을 통과한 뒤)", "H"), ("판정 갈래와 결과", "I"), ("앞 사건 (이 사건을 부를 수 있는 것)", "J"), ("다음 사건 (결과를 문으로 읽음)", "K"),
              ("점검", "L"), ("실측", "M"), ("흔한 직접 원인", "N"), ("실제 원인 사슬 예시", "O"), ("출처", "P")]
    heights = {"G": 90, "H": 110, "I": 150, "J": 200, "K": 60, "N": 45, "O": 120, "F": 45}
    for i, (title, col) in enumerate(fields):
        r = 5 + i
        v.cell(r, 1, title).font = Font(bold=True)
        v.cell(r, 1).alignment = WRAP
        c = v.cell(r, 2, f"=IFERROR(INDEX('사전·한 줄'!${col}:${col},MATCH($B$3,'사전·한 줄'!$A:$A,0))&\"\",\"\")")
        c.alignment = WRAP
        v.row_dimensions[r].height = heights.get(col, 30)
    v.cell(5 + len(fields) + 1, 1, "읽는 법").font = Font(bold=True)
    v.cell(5 + len(fields) + 1, 2, "앞 사건의 [문] 줄이 이 사건의 근거다. 그 상태를 바꾸는 사건이 먼저 일어나야 이 사건이 열린다. "
                                    "실측은 헤드리스로 실제로 일어난 기록이고, 원인 사슬은 게임의 [왜?]가 따라가는 것과 같은 원인 링크다. "
                                    "실측이 0이면 문이 너무 좁거나 계기가 오지 않는다.").alignment = WRAP
    v.row_dimensions[5 + len(fields) + 1].height = 60
    v.column_dimensions["A"].width = 26
    v.column_dimensions["B"].width = 120
    v.freeze_panes = "A4"

    # 시트 순서: 기존 시트 뒤에 사건 보기, 사전·*
    for name in SHEETS:
        if name in wb.sheetnames:
            wb.move_sheet(name, offset=len(wb.sheetnames) - 1 - wb.sheetnames.index(name))

    how = wb["읽는 법"]
    for row in how.iter_rows(min_row=1):
        if row[0].value == "사전":
            how.delete_rows(row[0].row)
            break
    how.append(["사전", "사건 보기와 사전·* 시트는 게임 데이터(와 헤드리스 실측 요약 docs/design/event-measure.json)에서 자동으로 만든다(docs/design/tools/build_event_dictionary.py, 명세 18.5). 손으로 고치지 말고 데이터나 도구를 고친 뒤 다시 돌린다. "
                        "사건 보기 B3에서 사건을 고르면 조건·확률·결과·앞뒤 사건·실측이 나온다. "
                        "사건 한 줄 = 계기 → 배역 → 문(근거, 하나라도 거짓이면 안 일어남) → 확률 식 → 판정 갈래 → 결과(상태 키) → 다음 사건. 사전·점검이 막다른 상태·죽은 조건·고정 판정·물을 수 없는 조건을 모은다."])
    how.cell(how.max_row, 2).alignment = WRAP
    wb.calculation.fullCalcOnLoad = True
    wb.save(path)
    return len(srows), len(vocab_rows), len(erows), len(crow)


# ---------------------------------------------------------------- 고리 검사 --check (17.7)
#
# 엑셀을 열지도 쓰지도 않는다. 위의 사건 그래프(build_graph)를 그대로 쓴다.
# 열쇠 = 사실 종류·기억·동기·라벨. 다른 상태(수치·특성·시설 등)는 런 안에서 늘 있을 수 있다고 본다(1판의 한계, 17.7).

BASELINE = Path(__file__).resolve().parent / "event-loop-baseline.json"
CAMPAIGNS = {c["id"]: c.get("days") for c in (load("campaigns/" + p.name) for p in sorted((DATA / "campaigns").glob("*.json")))}
KEY_PREFIXES = ("fact.", "memory.", "motive.", "label.")
LOOP_KINDS = OrderedDict([
    ("일어날 수 없는 사건", "문(계기·배역 필터·조건)이 반드시 요구하는 열쇠를 만드는 곳이 없다"),
    ("런 안에 오지 않는 예약", "예약 날짜가 캠페인 길이보다 늦다"),
    ("쿨다운 없는 고리", "열쇠로 이어지는 순환 안의 사건이 모두 쿨다운 0이고 once가 아니다"),
    ("뒤가 없는 사건", "남기는 열쇠를 아무 사건도 읽지 않는다"),
    ("수치만 바꾸는 사건", "남기는 것이 수치(관계·스트레스 등)와 자기 사실뿐이고, 그 사실을 읽는 사건이 없다"),
    ("막다른 열쇠", "만들지만 아무 사건도 읽지 않는다"),
    ("죽은 조건", "읽지만 아무 사건도 만들지 않는다"),
])
DATA_KINDS = ("스토리렛", "결정", "상호작용")  # 뒤가 없는 사건을 따지는 사건 (데이터로 정의된 것)


def is_key(k):
    return k.startswith(KEY_PREFIXES)


# ---- 조건 식 → 요구하는 열쇠 (DNF: 대안들의 목록, 대안 하나 = 모두 있어야 하는 열쇠 집합)

_TOK = re.compile(r"\s*(&&|\|\||!=|==|>=|<=|[!()<>]|'[^']*'|[^\s()!<>=&|']+)")


def _tokens(expr):
    """(낱말, 시작, 끝) 목록. 원자의 글은 원문을 잘라 쓴다."""
    out, i, s = [], 0, str(expr)
    while i < len(s):
        m = _TOK.match(s, i)
        if not m:
            break
        if m.group(1):
            out.append((m.group(1), m.start(1), m.end(1)))
        i = m.end()
    return out


def _atom_req(text):
    """비교 하나(또는 함수 하나)가 참이려면 반드시 있어야 하는 열쇠."""
    t = text.strip()
    m = re.fullmatch(r"memory\(\s*\w+\s*,\s*'(\w+)'\s*(?:,\s*[\w.]+\s*)?\)", t)
    if m:
        return {"memory." + m[1]}
    m = re.fullmatch(r"label\([^)]*\)\s*==\s*'(\w+)'", t)
    if m:
        return {"label." + m[1]}
    m = re.fullmatch(r"motive\(\s*\w+\s*,\s*'(\w+)'\s*(?:,\s*\w+\s*)?\)\s*(>=|>)\s*(-?[\d.]+)", t)
    if m and (float(m[3]) > 0 or m[2] == ">" and float(m[3]) >= 0):
        return {"motive." + m[1]}
    m = re.fullmatch(r"daysSince\('(\w+)'\)\s*(<=|<)\s*[\d.]+", t)
    if m:  # 없으면 9999일 (StoryletContext daysSince) — 작다는 비교만 요구다
        return {"fact." + m[1]}
    m = re.fullmatch(r"\w+\.momentDays\s*(<=|<)\s*[\d.]+", t)
    if m:
        return {"fact.HeroicMoment"}
    return set()


def requirement(expr):
    """조건 식 → DNF. !(…)와 비교 안의 괄호는 요구로 치지 않는다(보수적으로 '요구 없음')."""
    if not expr:
        return [frozenset()]
    src = str(expr)
    toks, pos = _tokens(src), [0]

    def peek():
        return toks[pos[0]][0] if pos[0] < len(toks) else None

    def atom_text():
        depth, first, last = 0, None, None
        while peek() is not None:
            t = peek()
            if depth == 0 and t in ("&&", "||", ")"):
                break
            depth += t == "("
            depth -= t == ")"
            first = toks[pos[0]][1] if first is None else first
            last = toks[pos[0]][2]
            pos[0] += 1
        return src[first:last] if first is not None else ""

    def unary():
        if peek() == "!":
            pos[0] += 1
            unary()
            return [frozenset()]
        if peek() == "(":
            save = pos[0]
            pos[0] += 1
            inner = or_expr()
            if peek() == ")":
                pos[0] += 1
                if peek() is None or peek() in ("&&", "||", ")"):
                    return inner
            pos[0] = save  # (a + b) >= 3 같은 비교: 원자로 읽는다
        return [frozenset(_atom_req(atom_text()))]

    def and_expr():
        alts = unary()
        while peek() == "&&":
            pos[0] += 1
            right = unary()
            alts = [a | b for a in alts for b in right]
        return alts

    def or_expr():
        alts = and_expr()
        while peek() == "||":
            pos[0] += 1
            alts = alts + and_expr()
        return alts

    out = or_expr()
    return list(dict.fromkeys(out)) or [frozenset()]


def req_all(*dnfs):
    alts = [frozenset()]
    for d in dnfs:
        alts = [a | b for a in alts for b in d]
    return list(dict.fromkeys(alts))


def storylet_requirement(s):
    """스토리렛 하나의 요구(DNF): 계기 사실(fact·facts 가운데 하나) × 배역 필터 × 조건."""
    t = s["trigger"]
    parts = [[frozenset({"fact." + f}) for f in trigger_facts(t)]] if t["type"] == "onFact" else []
    if t["type"] == "onOccasion":  # 자리 사실이 계기 (24.4)
        parts = [[frozenset({"fact.OccasionHeld"})]]
    parts += [requirement(r.get("filter")) for r in s.get("roles", [])]
    parts += [requirement(c) for c in s.get("conditions", [])]
    return req_all(*parts)


def data_requirements():
    """게임 데이터 → 사건 ID별 요구(DNF)와 쿨다운·once·예약·담당 묶음. 손 목록 사건(코드 규칙 등)은 요구가 없다고 본다."""
    req, meta = {}, {}
    for s in STORYLETS:
        t = s["trigger"]
        req[s["id"]] = storylet_requirement(s)
        meta[s["id"]] = dict(cooldown=s.get("cooldownDays") or 0, once=bool(s.get("once")) or t["type"] == "scheduled",
                             day=t.get("day") if t["type"] == "scheduled" else None,
                             group="캠페인" if s.get("tutorial") or s.get("category") == "campaign" else "생활",
                             file=s["_file"])
    for x in INTERACTIONS:
        parts = [requirement(x.get("condition"))]
        if x.get("offenseRequiredHours"):
            parts.append([frozenset({"fact." + f}) for f in OFFENSE_FACTS])
        req[x["id"]] = req_all(*parts)
        meta[x["id"]] = dict(cooldown=x.get("cooldownHours") or 0, once=False, day=None, group="생활", file="interactions.json")
    for m in MOTIVES:
        mid = m["id"]
        for src in m.get("sources", []):
            k = "fact." + src["fact"] if "fact" in src else "memory." + src["memory"]
            req[f"M:{mid}<{src.get('fact') or src.get('memory')}"] = [frozenset({k})]
        for esc in m.get("escalate", []):  # 같은 동기로 바뀌는 줄이 여럿이면 그 가운데 하나 (죽음의 세 갈래, 05 5.7)
            req.setdefault(f"M:{mid}>{esc['becomes']}", []).append(frozenset({"fact." + esc["fact"]}))
        for r_ in (m.get("relief") or {}):
            req[f"M:{mid}:덜어짐<{r_}"] = [frozenset({"memory." + r_})]
    return req, meta


def tutorial_events():
    """tutorial.json(캠페인 담당)은 사전에 넣지 않는다. 검사에서만 마디로 만든다."""
    out = []
    for s in STORYLETS:
        if not s.get("tutorial"):
            continue
        t = s["trigger"]
        rg = {"fact." + f for f in trigger_facts(t)} if t["type"] == "onFact" else {"day"}
        out.append(make_event(s["id"], s["id"], "스토리렛", "캠페인", t["type"], "", [], "",
                              [br("일어남", "판정 없음", [], {"fact." + s["id"]})], rg, set(), "storylets/" + s["_file"]))
    return out


def _tarjan(nodes, edges):
    index, low, stack, on, out, n = {}, {}, [], set(), [], [0]

    def visit(v):  # 사건 수가 수백이라 재귀로 충분하다
        index[v] = low[v] = n[0]
        n[0] += 1
        stack.append(v)
        on.add(v)
        for w in sorted(edges.get(v, ())):
            if w not in index:
                visit(w)
                low[v] = min(low[v], low[w])
            elif w in on:
                low[v] = min(low[v], index[w])
        if low[v] == index[v]:
            comp = []
            while True:
                w = stack.pop()
                on.discard(w)
                comp.append(w)
                if w == v:
                    break
            out.append(sorted(comp))

    for v in sorted(nodes):
        if v not in index:
            visit(v)
    return out


def loop_check(events, req, meta, campaigns):
    """사건 그래프 → 문제 목록. 문제 = dict(kind, target, reason, group). 인라인 시험도 이 함수를 부른다."""
    writers, gate_readers, prob_readers = build_graph(events)
    by_id = {e["id"]: e for e in events}
    group = {e["id"]: meta.get(e["id"], {}).get("group", "생활") for e in events}

    def writes(e):
        return {k for b in e["branches"] for k in b["writes"] if not k.startswith("→")}

    # 1. 일어날 수 없는 사건: 가장 작은 고정점 — 요구 없는 사건의 열쇠에서 시작해, 요구가 채워진 사건의 열쇠를 더해 간다.
    avail, possible = set(), set()
    changed = True
    while changed:
        changed = False
        for e in events:
            if e["id"] in possible:
                continue
            alts = req.get(e["id"], [frozenset()])
            if any(all(not is_key(k) or k in avail for k in a) for a in alts):
                possible.add(e["id"])
                avail |= {k for k in writes(e) if is_key(k)}
                changed = True
    problems = []
    for e in events:
        if e["id"] in possible:
            continue
        alts = req.get(e["id"], [frozenset()])
        best = min(alts, key=lambda a: (len([k for k in a if is_key(k) and k not in avail]), sorted(a)))
        miss = sorted(k for k in best if is_key(k) and k not in avail)
        why = ", ".join(f"{k}(" + ("만드는 사건이 일어날 수 없음" if writers.get(k) else "만드는 곳 없음") + ")" for k in miss)
        problems.append(dict(kind="일어날 수 없는 사건", target=e["id"], reason=f"{e['name']}: 없는 열쇠 {why}", group=group[e["id"]]))

    # 2. 런 안에 오지 않는 예약 (캠페인마다)
    for e in events:
        day = meta.get(e["id"], {}).get("day")
        if day is None:
            continue
        for cid, days in sorted(campaigns.items()):
            if days is not None and day > days:
                problems.append(dict(kind="런 안에 오지 않는 예약", target=f"{e['id']}@{cid}",
                                     reason=f"{e['name']}: {day}일 예약, 캠페인 '{cid}'는 {days}일", group=group[e["id"]]))

    # 3. 쿨다운 없는 고리: 간선 a → b = a가 만드는 열쇠를 b가 요구한다(요구가 없는 손 목록 사건은 문으로 읽는 열쇠).
    nodes = {e["id"] for e in events if e["kind"] not in ("흐름", "성주 손잡이")}
    need = {}
    for e in events:
        if e["id"] not in nodes:
            continue
        if e["id"] in req:
            need[e["id"]] = {k for a in req[e["id"]] for k in a if is_key(k)}
        else:
            need[e["id"]] = {k for k in e["reads_gate"] if is_key(k)}
    edges = defaultdict(set)
    for e in events:
        if e["id"] not in nodes:
            continue
        for k in writes(e):
            if not is_key(k):
                continue
            for t in gate_readers.get(k, []):
                if t["id"] in nodes and k in need.get(t["id"], ()):
                    edges[e["id"]].add(t["id"])
    for comp in _tarjan(nodes, edges):
        if len(comp) == 1 and comp[0] not in edges.get(comp[0], ()):
            continue
        if all(not meta.get(i, {}).get("cooldown") and not meta.get(i, {}).get("once") for i in comp):
            g = "캠페인" if all(group[i] == "캠페인" for i in comp) else "생활"
            problems.append(dict(kind="쿨다운 없는 고리", target=" → ".join(comp),
                                 reason="순환: " + ", ".join(by_id[i]["name"] for i in comp) + " — 모두 쿨다운 0, once 아님", group=g))

    # 4. 뒤가 없는 사건 · 수치만 바꾸는 사건
    def read_by_other(k, eid):
        return any(t["id"] != eid for t in gate_readers.get(k, []) + prob_readers.get(k, []))

    for e in events:
        if e["kind"] not in DATA_KINDS:
            continue
        out = writes(e)
        keys = {k for k in out if is_key(k)}
        if any(read_by_other(k, e["id"]) for k in keys) or any(k.startswith("→") for b in e["branches"] for k in b["writes"]):
            continue
        own = "fact." + e["id"]
        if keys - {own}:
            problems.append(dict(kind="뒤가 없는 사건", target=e["id"],
                                 reason=f"{e['name']}: 남기는 열쇠({', '.join(sorted(keys - {own}))})를 읽는 사건이 없다", group=group[e["id"]]))
        else:
            nums = sorted(out - keys)
            problems.append(dict(kind="수치만 바꾸는 사건", target=e["id"],
                                 reason=f"{e['name']}: " + (", ".join(nums) if nums else "결과 없음"), group=group[e["id"]]))

    # 5. 막다른 열쇠 · 죽은 조건
    own_facts = {"fact." + e["id"] for e in events}
    for k in sorted(set(writers) | set(gate_readers) | set(prob_readers)):
        if not is_key(k):
            continue
        w, r = writers.get(k, []), gate_readers.get(k, []) + prob_readers.get(k, [])
        if w and not r and k not in own_facts:
            g = "캠페인" if all(group[x["id"]] == "캠페인" for x in w) else "생활"
            problems.append(dict(kind="막다른 열쇠", target=k, reason=f"만드는 사건: {names(w)[:160]}", group=g))
        elif r and not w:
            g = "캠페인" if all(group[x["id"]] == "캠페인" for x in r) else "생활"
            problems.append(dict(kind="죽은 조건", target=k, reason=f"읽는 사건: {names(r)[:160]}", group=g))
    order = list(LOOP_KINDS)
    problems.sort(key=lambda p: (order.index(p["kind"]), p["target"]))
    return problems, possible


def measure_verdicts(events, measure, problems, meta):
    """실측 0번 사건마다 정적 판정. 예약은 측정 일수와 견준다."""
    days = (measure.get("meta") or {}).get("days")
    impossible = {p["target"] for p in problems if p["kind"] == "일어날 수 없는 사건"}
    out = []
    for e in events:
        x = measure["events"].get(e["id"])
        if not x or not x["keys"] or x["n"] != 0 or e["kind"] in ("흐름", "성주 손잡이"):
            continue
        day = meta.get(e["id"], {}).get("day")
        if e["id"] in impossible:
            v = "일어날 수 없음"
        elif day is not None and days is not None and day > days:
            v = f"예약이 런 밖 ({day}일 > 측정 {days}일)"
        else:
            v = "조건은 닿지만 드묾"
        out.append(dict(id=e["id"], name=e["name"], kind=e["kind"], verdict=v))
    return out


def load_baseline(path=BASELINE):
    if not Path(path).exists():
        return []
    # utf-8-sig: 윈도우 도구가 붙인 BOM이 있어도 읽는다.
    return json.loads(Path(path).read_text(encoding="utf-8-sig")).get("items", [])


def compare_baseline(problems, baseline):
    """생활 묶음만 끝 코드에 넣는다. 돌려주는 것: (새 문제, 낡은 기준 줄)."""
    known = {(b["kind"], b["target"]) for b in baseline}
    now = {(p["kind"], p["target"]) for p in problems if p["group"] == "생활"}
    new = [p for p in problems if p["group"] == "생활" and (p["kind"], p["target"]) not in known]
    stale = [b for b in baseline if (b["kind"], b["target"]) not in now]
    return new, stale


def run_check(json_path=None, measure_path=None, baseline_path=BASELINE):
    req, meta = data_requirements()
    events = EVENTS + tutorial_events()
    problems, _ = loop_check(events, req, meta, CAMPAIGNS)
    baseline = load_baseline(baseline_path)
    new, stale = compare_baseline(problems, baseline)
    new_keys = {(p["kind"], p["target"]) for p in new}
    life = [p for p in problems if p["group"] == "생활"]
    camp = [p for p in problems if p["group"] == "캠페인"]
    print(f"사건 고리 검사 (17.7) — 사건 {len(events)}개, 캠페인 {', '.join(f'{c} {d}일' for c, d in sorted(CAMPAIGNS.items()))}")
    print(f"기준 목록 {Path(baseline_path).name}: {len(baseline)}줄")
    for kind, desc in LOOP_KINDS.items():
        ps = [p for p in life if p["kind"] == kind]
        print(f"\n## {kind} {len(ps)}개 — {desc}")
        for p in ps:
            print(f"  {'[새] ' if (p['kind'], p['target']) in new_keys else ''}{p['target']} — {p['reason']}")
    print(f"\n## 캠페인 담당(tutorial.json·캠페인 장면) {len(camp)}개 — 끝 코드에 넣지 않는다, 고치자고 하지 않는다")
    for p in camp:
        print(f"  [{p['kind']}] {p['target']} — {p['reason']}")
    verdicts = []
    if measure_path:
        m = json.loads(Path(measure_path).read_text(encoding="utf-8"))
        verdicts = measure_verdicts(events, m, problems, meta)
        mm = m.get("meta") or {}
        print(f"\n## 실측 0번 {len(verdicts)}개 (봇 {mm.get('bot')} · 시드 {mm.get('seeds')} · {mm.get('days')}일 · {mm.get('campaign')})")
        for v in verdicts:
            print(f"  {v['id']} ({v['name']}, {v['kind']}) — {v['verdict']}")
    print(f"\n새 문제 {len(new)}개 · 더는 문제가 아닌 기준 줄 {len(stale)}개")
    for b in stale:
        print(f"  [낡음] [{b['kind']}] {b['target']} — 기준 목록에서 지운다")
    if json_path:
        Path(json_path).write_text(json.dumps(dict(
            counts={k: sum(1 for p in life if p["kind"] == k) for k in LOOP_KINDS},
            problems=[dict(p, known=(p["kind"], p["target"]) not in new_keys) for p in problems],
            stale=stale, measure=verdicts, campaigns=CAMPAIGNS), ensure_ascii=False, indent=1), encoding="utf-8")
    return 1 if new or stale else 0


def selftest():
    """작은 인라인 그래프로 갈래를 확인한다. 데이터 파일에 기대지 않는다."""
    def E(id, writes, kind="스토리렛", reads=()):
        return make_event(id, id, kind, "시험", "", "", [], "", [br("일어남", "", [], set(writes) | {"fact." + id})], set(reads), set())

    fails = []

    def check(name, cond):
        print(f"  {'통과' if cond else '실패'}: {name}")
        if not cond:
            fails.append(name)

    # 일어날 수 없는 사건: b는 아무도 만들지 않는 기억을 요구한다. c는 b의 사실을 요구한다(만드는 사건이 일어날 수 없음).
    # d는 '!memory'만 읽으니 요구가 아니다. e는 둘 중 하나만 있으면 된다.
    evs = [E("a", {"memory.Kept"}), E("b", set(), reads={"memory.Lost"}), E("c", set(), reads={"fact.b"}),
           E("d", set(), reads={"memory.Lost"}), E("e", set(), reads={"memory.Lost", "memory.Kept"})]
    req = {"b": requirement("memory(self, 'Lost')"), "c": req_all([frozenset({"fact.b"})]),
           "d": requirement("!memory(self, 'Lost') && daysSince('b') >= 2"),
           "e": requirement("self.mood >= 0 && (memory(self, 'Lost') || memory(self, 'Kept'))")}
    meta = {i: dict(cooldown=1, once=False, day=None, group="생활") for i in "abcde"}
    ps, _ = loop_check(evs, req, meta, {})
    bad = {p["target"] for p in ps if p["kind"] == "일어날 수 없는 사건"}
    check("요구 열쇠를 만드는 곳이 없으면 일어날 수 없다 (b)", "b" in bad)
    check("만드는 사건이 일어날 수 없으면 그 열쇠도 없다 (c)", "c" in bad)
    check("!memory·daysSince >= n은 요구가 아니다 (d)", "d" not in bad)
    check("또는의 한쪽이 닿으면 일어날 수 있다 (e)", "e" not in bad)
    check("motive > 0은 요구, motive < 30은 아니다",
          requirement("motive(self, 'grudge') > 0") == [frozenset({"motive.grudge"})] and requirement("motive(self, 'grudge') < 30") == [frozenset()])
    check("괄호 안 비교와 !(…)", requirement("(memory(self, 'X') || label(self, t) == 'friend') && !(memory(self, 'Y'))")
          == [frozenset({"memory.X"}), frozenset({"label.friend"})])

    # 계기 사실 목록(trigger.facts, 05 5.7): fact·facts 가운데 하나만 만들어지면 일어날 수 있다.
    evs = [E("maker", {"fact.Made"}), E("f", set(), reads={"fact.Made", "fact.Never"}), E("g", set(), reads={"fact.Never"}),
           E("h", set(), reads={"fact.Never", "fact.Made"})]
    req = {"f": storylet_requirement(dict(trigger=dict(type="onFact", facts=["Never", "Made"]), roles=[dict(name="a", filter="true")])),
           "g": storylet_requirement(dict(trigger=dict(type="onFact", facts=["Never"]))),
           "h": storylet_requirement(dict(trigger=dict(type="onFact", fact="Never", facts=["Made"])))}
    meta = {i: dict(cooldown=1, once=False, day=None, group="생활") for i in ("maker", "f", "g", "h")}
    ps, _ = loop_check(evs, req, meta, {})
    bad = {p["target"] for p in ps if p["kind"] == "일어날 수 없는 사건"}
    check("facts 가운데 하나가 만들어지면 일어날 수 있다 (f)", "f" not in bad)
    check("facts가 하나도 만들어지지 않으면 일어날 수 없다 (g)", "g" in bad)
    check("fact와 facts를 합쳐 본다 (h)", "h" not in bad)

    # 쿨다운 없는 고리: p ↔ q는 둘 다 쿨다운 0. r ↔ s는 s에 쿨다운이 있다. t는 자기 열쇠를 다시 요구한다(자기 고리).
    evs = [E("p", {"memory.P"}, reads={"memory.Q"}), E("q", {"memory.Q"}, reads={"memory.P"}),
           E("r", {"memory.R"}, reads={"memory.S"}), E("s", {"memory.S"}, reads={"memory.R"}),
           E("t", {"memory.T"}, reads={"memory.T"}), E("seed", {"memory.P", "memory.R", "memory.T"})]
    req = {"p": requirement("memory(self, 'Q')"), "q": requirement("memory(self, 'P')"),
           "r": requirement("memory(self, 'S')"), "s": requirement("memory(self, 'R')"), "t": requirement("memory(self, 'T')")}
    meta = {i: dict(cooldown=0, once=False, day=None, group="생활") for i in ("p", "q", "r", "s", "t", "seed")}
    meta["s"]["cooldown"] = 3
    ps, _ = loop_check(evs, req, meta, {})
    loops = {p["target"] for p in ps if p["kind"] == "쿨다운 없는 고리"}
    check("쿨다운 0인 두 사건의 순환을 찾는다 (p → q)", "p → q" in loops)
    check("쿨다운이 하나라도 있으면 고리가 아니다 (r, s)", not any("r" in l.split(" → ") for l in loops))
    check("자기 고리도 찾는다 (t)", "t" in loops)

    # 뒤가 없는 사건 · 수치만 · 막다른 열쇠 · 죽은 조건 · 예약
    evs = [E("u", {"memory.U"}), E("v", {"stress"}), E("w", {"memory.W"}), E("x", set(), reads={"memory.W", "memory.Z"}),
           E("y", set())]
    req = {"x": requirement("memory(self, 'W') || memory(self, 'Z')")}
    meta = {i: dict(cooldown=1, once=False, day=None, group="생활") for i in "uvwxy"}
    meta["y"].update(day=61, once=True)
    ps, _ = loop_check(evs, req, meta, {"short": 20, "long": 90})
    got = {(p["kind"], p["target"]) for p in ps}
    check("남긴 기억을 아무도 읽지 않으면 뒤가 없는 사건 (u)", ("뒤가 없는 사건", "u") in got)
    check("수치만 바꾸면 따로 센다 (v)", ("수치만 바꾸는 사건", "v") in got and ("뒤가 없는 사건", "v") not in got)
    check("읽히는 기억을 남기면 뒤가 있다 (w)", not any(t == "w" for _, t in got))
    check("만들지만 아무도 읽지 않는 기억은 막다른 열쇠 (memory.U)", ("막다른 열쇠", "memory.U") in got)
    check("읽지만 아무도 만들지 않는 기억은 죽은 조건 (memory.Z)", ("죽은 조건", "memory.Z") in got)
    check("예약이 짧은 캠페인 밖이면 알린다 (y@short)", ("런 안에 오지 않는 예약", "y@short") in got and ("런 안에 오지 않는 예약", "y@long") not in got)

    # 기준 목록: 새 문제와 낡은 줄
    new, stale = compare_baseline([dict(kind="죽은 조건", target="memory.Z", reason="", group="생활"),
                                   dict(kind="죽은 조건", target="memory.Q", reason="", group="캠페인")],
                                  [dict(kind="죽은 조건", target="memory.Old", reason="")])
    check("기준 목록에 없는 생활 문제는 새 문제, 캠페인 묶음은 넣지 않는다", [p["target"] for p in new] == ["memory.Z"])
    check("더는 문제가 아닌 기준 줄을 알린다", [b["target"] for b in stale] == ["memory.Old"])
    import tempfile
    with tempfile.TemporaryDirectory() as d:
        p = Path(d) / "bom.json"
        p.write_bytes(b"\xef\xbb\xbf" + json.dumps(dict(items=[dict(kind="죽은 조건", target="memory.Z", reason="")]),
                                                   ensure_ascii=False).encode("utf-8"))
        check("BOM이 붙은 기준 목록도 읽는다", [b["target"] for b in load_baseline(p)] == ["memory.Z"])
    print(f"자기 시험 {'통과' if not fails else '실패 ' + str(len(fails)) + '개'}")
    return 1 if fails else 0


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    import argparse
    ap = argparse.ArgumentParser()
    ap.add_argument("out", nargs="?", default=str(XLSX))
    ap.add_argument("--facts", default=None)
    ap.add_argument("--check", action="store_true", help="사건 고리 검사(17.7). 엑셀을 열지도 쓰지도 않는다")
    ap.add_argument("--json", default=None, help="--check 결과를 JSON으로 쓸 경로")
    ap.add_argument("--measure", default=None, help="--check에 실측 요약(event-measure.json)을 잇는다")
    ap.add_argument("--baseline", default=str(BASELINE), help="--check 기준 목록 (기본 event-loop-baseline.json)")
    ap.add_argument("--selftest", action="store_true", help="고리 검사를 작은 인라인 그래프로 확인한다")
    args = ap.parse_args()
    if args.selftest:
        sys.exit(selftest())
    if args.check:
        sys.exit(run_check(args.json, args.measure, args.baseline))
    out = Path(args.out)
    if out != XLSX:
        import shutil
        shutil.copy(XLSX, out)
    measure = load_measure(args.facts)
    n = build(out, measure)
    print(f"상태 {n[0]} · 조건 {n[1]} · 사건 줄 {n[2]} (사건 {len(EVENTS)}) · 점검 {n[3]} · 실측 {'있음' if measure else '없음'} → {out}")
