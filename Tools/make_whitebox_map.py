"""화이트박스 요새 맵(first_winter)을 만든다. 06 6.2.

에디터 내보내기 도구가 생기기 전까지 쓰는 임시 도구다. 실행하면
Assets/StreamingAssets/Data/maps/first_winter.json을 다시 쓴다.

    python Tools/make_whitebox_map.py

좌표는 [x, y], 원점 왼쪽 위, y는 아래로 증가(북쪽이 y = 0).
walkable은 행 우선 비트 배열(index = y * W + x, 바이트 안에서는 낮은 비트부터)의 base64.
"""

import base64
import json
from pathlib import Path

W, H = 48, 48

# 성벽 위치
NORTH_WALL, SOUTH_WALL = 4, 44
WEST_WALL, EAST_WALL = 4, 43
GATE_OPENING = range(23, 26)  # 성벽 바깥 면(y = 45)에서 뚫린 칸

# 막힌 건물 바닥 (x0, y0, x1, y1), 양 끝 포함
BUILDINGS = {
    # 광장(24,27)을 둘러싸게 모은다: 걷는 시간이 하루의 22%였다 (13.14 수치 조정 기록).
    "canteen": (27, 22, 30, 25),
    "tavern": (18, 22, 21, 25),
    "quarters": (18, 29, 21, 32),
    "infirmary": (27, 29, 30, 32),
    "smithy": (31, 15, 34, 18),
}


def walkable(x, y):
    # 성벽 바깥 면: 성 밖과 성 안은 성문으로만 이어진다.
    if y == NORTH_WALL - 1 and WEST_WALL - 1 <= x <= EAST_WALL + 1:
        return False
    if y == SOUTH_WALL + 1 and WEST_WALL - 1 <= x <= EAST_WALL + 1:
        return x in GATE_OPENING
    if x == WEST_WALL - 1 and NORTH_WALL - 1 <= y <= SOUTH_WALL + 1:
        return False
    if x == EAST_WALL + 1 and NORTH_WALL - 1 <= y <= SOUTH_WALL + 1:
        return False
    for x0, y0, x1, y1 in BUILDINGS.values():
        if x0 <= x <= x1 and y0 <= y <= y1:
            return False
    return True


def encode():
    bits = bytearray((W * H + 7) // 8)
    for y in range(H):
        for x in range(W):
            if walkable(x, y):
                i = y * W + x
                bits[i // 8] |= 1 << (i % 8)
    return base64.b64encode(bytes(bits)).decode("ascii")


MAP = {
    "id": "first_winter",
    "size": [W, H],
    "walkable": encode(),
    "zones": [
        {"id": "north_wall", "kind": "wall", "slots": [[16, 4], [20, 4], [28, 4], [32, 4]], "fallback": [24, 8]},
        {"id": "west_wall", "kind": "wall", "slots": [[4, 16], [4, 24], [4, 32]], "fallback": [7, 28]},
        {"id": "east_wall", "kind": "wall", "slots": [[43, 16], [43, 24], [43, 32]], "fallback": [40, 28]},
        {"id": "gate", "kind": "gate", "slots": [[22, 44], [23, 44], [25, 44], [26, 44]], "fallback": [18, 40], "gateHp": 400},
        {"id": "keep_front", "kind": "reserve", "slots": [[22, 36], [24, 36], [26, 36], [24, 35]]},
    ],
    "towers": [
        {"id": "tower_n", "pos": [24, 4], "slots": 2},
        {"id": "tower_w", "pos": [4, 20], "slots": 2},
        {"id": "tower_e", "pos": [43, 20], "slots": 2},
        {"id": "tower_s", "pos": [30, 44], "slots": 2},
    ],
    "ladderPoints": {
        "north_wall": [[18, 2], [24, 2], [30, 2]],
        "west_wall": [[2, 18], [2, 30]],
        "east_wall": [[45, 18], [45, 30]],
    },
    "approaches": {
        "north": [[24, -4], [24, 0], [24, 2]],
        "south": [[24, 52], [24, 47]],
        "west": [[-4, 24], [0, 24], [2, 24]],
        "east": [[51, 24], [47, 24]],
    },
    "workplaces": {
        "farm": [[20, 18], [18, 19]],
        "training_ground": [[24, 19]],
        "smithy": [[31, 19]],
        "quarters": [[21, 28]],
        "tavern": [[21, 26]],
        "canteen": [[27, 26]],
        "market": [[24, 27]],
        "infirmary": [[27, 28]],
        "keep": [[24, 40]],
        # 성 밖 작업장으로 나가는 출구(성문 안쪽). 닿으면 Away가 되는 처리는 단계 6에서.
        "gather_site": [[24, 43]],
    },
    "keep": {"area": [[21, 37], [27, 42]], "hp": 300},
    "spawn": [24, 30],
    "gatePassage": [[x, SOUTH_WALL + 1] for x in GATE_OPENING],
    "outside": {"gather": [-6, 20]},
}


def dumps(obj, indent=0):
    """좌표 배열은 한 줄로, 나머지는 들여쓴다."""
    pad = "  " * indent
    if isinstance(obj, dict):
        items = [f'{pad}  "{k}": {dumps(v, indent + 1)}' for k, v in obj.items()]
        return "{\n" + ",\n".join(items) + "\n" + pad + "}"
    if isinstance(obj, list) and obj and isinstance(obj[0], dict):
        items = [f"{pad}  {json.dumps(v, ensure_ascii=False)}" for v in obj]
        return "[\n" + ",\n".join(items) + "\n" + pad + "]"
    return json.dumps(obj, ensure_ascii=False)


if __name__ == "__main__":
    out = Path(__file__).resolve().parent.parent / "Assets" / "StreamingAssets" / "Data" / "maps" / "first_winter.json"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(dumps(MAP) + "\n", encoding="utf-8")
    print(f"wrote {out}")
