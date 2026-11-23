"""식당 Lv1 전용 제작 레시피. 승인된 foundation_*.png를 읽고 새 벽·기둥·간판을 만든다."""

import argparse
import json
from pathlib import Path

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[3]
PIXEL = ROOT / "Assets/Resources/Pixel2D"
KIT = ROOT / "Temp/ArtFactory/manual/canteen_lv1"

FOUNDATION_SOURCE = ROOT / "docs/art/candidates/foundation_v1"
DARK = "#493026"
HEIGHT = 47
DROP = 5


def wall(direction, window, height=HEIGHT):
    slope = -1 if direction == "x" else 1
    anchor = (0, 64 if slope < 0 else 48)
    image = Image.new("RGBA", (32, 67))
    draw = ImageDraw.Draw(image)

    def point(x, h):
        return x, anchor[1] + (slope * x) // 2 - h

    colors = (
        ("#cfa985", "#d8b692", "#d3ad8b", "#bd9476", "#6c5041")
        if slope < 0
        else ("#be9777", "#c7a382", "#c09b79", "#ad8569", "#60463a")
    )
    plaster, light, shade, wear, mortar = colors
    for x in range(32):
        for h in range(height + 1):
            if h in (0, 8, 14, 43):
                color = DARK
            elif h < 8:
                course = (h - 1) // 4
                brick = (x + 4 * course) % 8
                color = mortar if not brick or h == 4 else (wear, shade, plaster)[(x // 8 + course) % 3]
            elif h < 14 or h > height - 4:
                color = ("#795137", "#a1744d", "#93613d", "#684831")[(h + x // 11) % 4]
            elif (x * 11 + h * 13 + x * h) % 29 < 3:
                color = shade if h % 2 else light
            else:
                color = plaster
            draw.point(point(x, h), fill=color)

    def polygon(points, color):
        draw.polygon([point(x, h) for x, h in points], fill=color)

    if window:
        polygon([(9, 19), (25, 19), (25, 38), (9, 38)], DARK)
        polygon([(10, 20), (24, 20), (24, 37), (10, 37)], "#906443")
        polygon([(12, 23), (22, 23), (22, 35), (12, 35)], "#555147")
        polygon([(13, 25), (21, 25), (21, 34), (13, 34)], "#88887a")
        draw.line([point(17, 23), point(17, 35)], fill=DARK, width=1)
        for x in range(12, 23):
            draw.point(point(x, 29), fill=DARK)
        for x in range(8, 27):
            draw.point(point(x, 20), fill="#ad8155")
    return image, anchor, ((32, slope * 16),)


def post(height, sign=False):
    anchor = (7, height + 8)
    image = Image.new("RGBA", (36 if sign else 15, height + 14))
    draw = ImageDraw.Draw(image)

    def polygon(points, color, outline=None):
        ox, oy = anchor
        draw.polygon([(ox + x, oy + y) for x, y in points], fill=color, outline=outline)

    polygon([(-5, -height), (0, 3 - height), (0, 2), (-5, -1)], "#9b6a48", DARK)
    polygon([(0, 3 - height), (5, -height), (5, -1), (0, 2)], "#6f4c38", DARK)
    polygon([(-5, -height), (0, -height - 3), (5, -height), (0, 3 - height)], "#bd8a5e", DARK)
    draw.line([(anchor[0] - 3, anchor[1] - height + 4), (anchor[0] - 3, anchor[1] - 8)], fill="#b18055")
    if sign:
        # 문 오른쪽 바깥으로 내민 나무판과 숟가락·그릇 표시.
        polygon([(3, -35), (23, -25), (23, -22), (3, -32)], "#79553b", DARK)
        polygon([(10, -27), (24, -20), (24, -4), (10, -11)], "#856142", DARK)
        polygon([(11, -24), (22, -19), (22, -7), (11, -12)], "#ad8759")
        polygon([(12, -17), (21, -13), (20, -10), (14, -13)], "#e3cf9d", "#624734")
        polygon([(16, -20), (20, -21), (20, -19), (17, -18)], "#e3cf9d")
    return image, anchor, ()


def doorway():
    image = Image.new("RGBA", (64, 68))
    draw = ImageDraw.Draw(image)
    anchor = (0, 65)

    def face(points, fill, outline=None):
        draw.polygon([(x, anchor[1] - x // 2 - h) for x, h in points], fill, outline)

    face([(0, 32), (64, 32), (64, HEIGHT), (0, HEIGHT)], "#b28b6d", DARK)
    face([(0, 31), (64, 31), (64, 36), (0, 36)], "#8f6244", DARK)
    for x in (0, 58):
        face([(x, 0), (x + 5, 0), (x + 5, 36), (x, 36)], "#ad7951", DARK)
    return image, anchor, ((64, -32),)


def roof(width, height, kitchen=False, chimney=True):
    # The ridge runs along map y, from the back to the entrance side.
    ridge_back, ridge_front = -0.25, height - 1 + 0.0625
    eave_west, eave_east = -0.25, width - 0.75
    middle = (width - 1) / 2
    entrance_edge = height - 1
    ridge = HEIGHT + (53 if kitchen else 86)

    def projected(x, y, z):
        sx, sy = project(x, y)
        return sx, sy - z

    vertices = [projected(x, y, z) for y in (ridge_back, ridge_front)
                for x, z in ((eave_west, HEIGHT - 6), (middle, ridge + 1), (eave_east, HEIGHT - 6))]
    left = min(x for x, _ in vertices) - 2
    top = min(y for _, y in vertices) - 2
    right = max(x for x, _ in vertices) + 2
    bottom = max((height - 1) * 16, max(y for _, y in vertices)) + 3
    image = Image.new("RGBA", (right - left, bottom - top))
    draw = ImageDraw.Draw(image)

    def point(x, y, z):
        sx, sy = projected(x, y, z)
        return sx - left, sy - top

    def face(points, color, outline=None):
        draw.polygon([point(*p) for p in points], color, outline)

    def line(points, color, width=1):
        draw.line([point(*p) for p in points], color, width)

    def slope(eave, palette, shade, glint):
        def at(y, row):
            return eave + (middle - eave) * row / 10, y, round(HEIGHT + (ridge - HEIGHT) * row / 10)

        face([at(ridge_back, 0), at(ridge_front, 0), at(ridge_front, 10), at(ridge_back, 10)],
             palette[0], DARK)
        for row in reversed(range(10)):
            start = ridge_back
            step = 0.5
            seam = ridge_back + (0.25 if row % 2 else step)
            while start < ridge_front:
                end = min(seam, ridge_front)
                index = round((start - ridge_back) * 4)
                face([at(start, row), at(end, row), at(end, row + 1), at(start, row + 1)],
                     palette[(index * 13 + row * 7 + index * row * 3) % len(palette)])
                line([at(start, row), at(start, row + 1)], shade)
                if end - start > 0.28 and (index + row) % 3 == 0:
                    line([at(start + 0.10, row + 1), at(end - 0.08, row + 1)], glint)
                start, seam = end, seam + step
            line([at(ridge_back, row), at(ridge_front, row)], shade)

    slope(eave_east, ("#965039", "#a96044", "#ab6548", "#a35b40"), "#784332", "#b67251")
    slope(eave_west, ("#b06b48", "#aa603f", "#bc7350", "#b6704b", "#a75e42"), "#864732", "#c98157")
    for x in (eave_west, eave_east):
        face([(x, ridge_back, HEIGHT + 1), (x, ridge_front, HEIGHT + 1),
              (x, ridge_front, HEIGHT - 5), (x, ridge_back, HEIGHT - 5)], "#784e37", DARK)
        line([(x, ridge_back, HEIGHT), (x, ridge_front, HEIGHT)], "#a4754f")

    # Fill only the triangular roof end above the existing entrance wall.
    face([(0, entrance_edge, HEIGHT - 1), (middle, entrance_edge, ridge),
          (width - 1, entrance_edge, HEIGHT - 1)], "#ae8b69", DARK)
    line([(middle, entrance_edge, HEIGHT), (middle, entrance_edge, ridge)], "#75513b", 4)
    for x in (middle - 1.5, middle + 1.5):
        line([(x, entrance_edge, HEIGHT), (x, entrance_edge, HEIGHT + 36)], "#866047", 3)
    for x in (eave_west, eave_east):
        line([(middle, ridge_front, ridge), (x, ridge_front, HEIGHT)], DARK, 3)
    line([(middle, ridge_back, ridge), (middle, ridge_front, ridge)], "#713d2c", 4)
    line([(middle, ridge_back, ridge + 1), (middle, ridge_front, ridge + 1)], "#c18055", 2)
    if kitchen and chimney:
        x, y = middle, 2.5
        base = ridge
        top_brick = base + 29
        face([(x - .25, y, base), (x, y + .25, base), (x, y + .25, top_brick),
              (x - .25, y, top_brick)], "#86655a", DARK)
        face([(x, y + .25, base), (x + .25, y, base), (x + .25, y, top_brick),
              (x, y + .25, top_brick)], "#6e5247", DARK)
        for z in (base + 7, base + 14, base + 21):
            line([(x - .25, y, z), (x, y + .25, z), (x + .25, y, z)], "#49382f")
        face([(x - .31, y, top_brick), (x, y - .31, top_brick), (x + .31, y, top_brick),
              (x, y + .31, top_brick)], "#a88975", DARK)
        face([(x - .14, y, top_brick), (x, y - .14, top_brick), (x + .14, y, top_brick),
              (x, y + .14, top_brick)], "#43342e")
    return image, (-left, -top), (
        project(width - 1, 0), project(width - 1, height - 1), project(0, height - 1),
    )


def project(x, y):
    return int(32 * (x + y)), int(16 * (y - x))


def paste(target, sprite, at):
    target.alpha_composite(sprite, at)


def preview(pieces, width, height, door, furniture, output, closed=False, annex=None, partition=None,
            extension_joint=None):
    # 원본 스프라이트와 게임의 피벗을 쓰는 정적 조립 확인용 장면.
    annex_headroom = 88 if annex else 0
    extension_space = 96 if extension_joint is not None else 0
    image = Image.new("RGBA", ((800 if annex else 640) + extension_space,
                               (388 if closed else 352) + annex_headroom + extension_space), "#78804d")
    offset = (72, (202 if closed else 166) + annex_headroom)

    def screen(x, y):
        px, py = project(x, y)
        return px + offset[0], py + offset[1]

    def at_tile(sprite, x, y, anchor):
        sx, sy = screen(x, y)
        paste(image, sprite, (sx - anchor[0], sy - anchor[1]))

    ground = Image.open(PIXEL / "Floors/grass.png").convert("RGBA")
    dirt = Image.open(PIXEL / "Floors/dirt.png").convert("RGBA")
    wood = Image.open(PIXEL / "Floors/wood.png").convert("RGBA")
    ground_limit = 24 if extension_joint is not None else 20
    for y in range(-12, ground_limit):
        for x in range(-12, ground_limit):
            at_tile(dirt if y == height else ground, x, y, (32, 16))
    floor = Image.new("RGBA", image.size)
    for y in range(height):
        for x in range(width):
            sx, sy = screen(x, y)
            paste(floor, wood, (sx - 32, sy - 16))
    mask = Image.new("L", image.size)
    ImageDraw.Draw(mask).polygon(
        [screen(0, 0), screen(width - 1, 0), screen(width - 1, height - 1), screen(0, height - 1)], fill=255
    )
    image.paste(floor, (0, 0), mask)

    east, south = width - 1, height - 1
    items = []

    def add(id_, x, y, dx=0, dy=0):
        sprite, (ax, ay), _ = pieces[id_]
        drop = DROP if id_.startswith("foundation_") else 0
        bias = 8.1 if id_ == "post" else 0
        items.append((project(x + dx / 2, y + dy / 2)[1] + bias, sprite, x, y, (ax, ay - drop)))

    for x in range(east):
        add("window_x" if x in (2, 4) or (annex and x == annex + 2) else "wall_x", x, 0, dx=1)
    for y in range(south):
        window = y in (2, 5) or (extension_joint is not None and y == south - 2)
        add("window_y" if window else "wall_y", east, y, dy=1)
    for x in range(1, east):
        add("foundation_threshold_south" if x in (door - 1, door) else "foundation_x", x, south, dx=1)
    for y in range(south - 1):
        add("foundation_y", 0, y, dy=1)
    add("foundation_corner_front", 0, south)
    for x, y in [(0, 0), (east, 0), (east, south), (2, 0), (5, 0), (east, 3), (east, 6)]:
        add("post", x, y)
    if extension_joint is not None:
        add("post", east, extension_joint)
    add("entry_post", door - 1, south)
    add("entry_sign", door + 1, south)

    if annex:
        add("post", annex, 0)
    if partition:
        start_y, end_y, passage_y = partition
        for y in range(start_y, end_y):
            if passage_y not in (y, y + 1):
                add("partition_y", annex, y, dy=1)

    def prop(name, x, y, seat=False):
        sprite = Image.open(PIXEL / f"Props/{name}.png").convert("RGBA")
        items.append((project(x, y)[1] - (1.6 if seat else 0), sprite, x, y, (sprite.width // 2, sprite.height - 8)))

    for id_, (x, y) in furniture:
        prop(id_, x, y)
        if id_ == "table":
            for dx, dy in [(-1, 0), (1, 0), (0, -1), (0, 1)]:
                prop("stool", x + dx, y + dy, seat=True)

    # 인물 위치는 시각 비교용 고정 견본이다.
    characters = ROOT / "Assets/Art/Characters"
    residents = [("mira", (5, 4)), ("garon", (3, south)), ("hanel", (10, 3) if annex else (6, 7))]
    for id_, at in residents:
        sheet = Image.open(characters / id_ / f"{id_}_sheet.png").convert("RGBA")
        items.append((project(*at)[1], sheet.crop((0, 0, 32, 48)), *at, (16, 47)))

    if closed:
        for y in range(south):
            window = y in (3, 5) or (extension_joint is not None and y == south - 2)
            add("window_y" if window else "wall_y", 0, y, dy=1)
        for x in range(east):
            if x == door:
                continue
            if x == door - 1:
                add("doorway", x, south, dx=2)
            else:
                add("window_x" if x in (1, east - 2) else "wall_x", x, south, dx=1)

    for _, sprite, x, y, anchor in sorted(items, key=lambda item: item[0]):
        at_tile(sprite, x, y, anchor)
    if closed:
        suffix = "_extended" if extension_joint is not None else ""
        if annex:
            sprite, anchor, _ = pieces["roof_annex" + suffix]
            at_tile(sprite, annex, 0, anchor)
        sprite, anchor, _ = pieces["roof" + suffix]
        at_tile(sprite, 0, 0, anchor)
    image.save(output)


def foundation_pieces():
    data = json.loads((FOUNDATION_SOURCE / "anchors.json").read_text(encoding="utf-8"))
    if data["projection"] != {"x": list(project(1, 0)), "y": list(project(0, 1))}:
        raise ValueError("Foundation projection differs from the building grid")
    for name, piece in data["assets"].items():
        x, y = piece["anchor"]
        ends = [[dx, dy] for dx, dy in piece["relative_endpoints"] if [dx, dy] != [0, 0]]
        if piece["endpoints"] != [[x + dx, y + dy] for dx, dy in piece["relative_endpoints"]]:
            raise ValueError(f"{name}: inconsistent foundation anchors")
        with Image.open(FOUNDATION_SOURCE / f"{name}.png") as source:
            if source.mode != "RGBA" or list(source.size) != piece["size"]:
                raise ValueError(f"{name}: invalid foundation PNG")
            yield name, (source.copy(), (x, y), ends)


def generate(kit_dir, preview_args=()):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview", type=Path)
    parser.add_argument("--closed-preview", type=Path)
    parser.add_argument("--lv2-preview", type=Path)
    parser.add_argument("--lv2-closed-preview", type=Path)
    parser.add_argument("--lv3-preview", type=Path)
    parser.add_argument("--lv3-closed-preview", type=Path)
    args = parser.parse_args(preview_args)
    pieces = dict(foundation_pieces())
    for direction in ("x", "y"):
        pieces[f"wall_{direction}"] = wall(direction, False)
        pieces[f"window_{direction}"] = wall(direction, True)
    pieces["post"] = post(HEIGHT)
    pieces["entry_post"] = post(33)
    pieces["entry_sign"] = post(39, sign=True)

    data = ROOT / "Assets/StreamingAssets/Data/facilities.json"
    facility = next(row for row in json.loads(data.read_text(encoding="utf-8"))["first_winter"] if row["id"] == "canteen")
    level = facility["levels"][0]
    x0, y0, width, height = level["building"]["rect"]
    door_x, door_y = level["building"]["doors"][0]
    assert door_y == y0 + height - 1
    pieces["roof"] = roof(width, height)
    pieces["doorway"] = doorway()
    expanded = facility["levels"][1]
    expanded_width = expanded["building"]["rect"][2]
    annex_width = expanded_width - width + 1
    pieces["roof_annex"] = roof(annex_width, height, kitchen=True)
    pieces["partition_y"] = wall("y", False, height=22)
    extended = facility["levels"][2]
    extended_height = extended["building"]["rect"][3]
    pieces["roof_extended"] = roof(width, extended_height)
    pieces["roof_annex_extended"] = roof(annex_width, extended_height, kitchen=True)

    kit_dir.mkdir(parents=True, exist_ok=True)
    manifest = []
    for id_, (image, (x, y), ends) in pieces.items():
        assert set(image.getchannel("A").tobytes()) == {0, 255}, id_
        assert 0 <= x < image.width and 0 <= y < image.height, id_
        assert all(0 <= x + dx <= image.width and 0 <= y + dy < image.height for dx, dy in ends), id_
        image.save(kit_dir / f"{id_}.png")
        manifest.append(dict(id=id_, anchorX=x, anchorY=y, size=list(image.size), ends=list(ends)))
    config = dict(width=width, height=height, foundationDrop=DROP, annexWidth=annex_width,
                  extendedHeight=extended_height, pieces=manifest)
    (kit_dir / "kit.json").write_bytes((json.dumps(config, indent=2) + "\n").encode())
    if args.preview or args.closed_preview:
        furniture = [
            ("hearth" if item["type"] == "stove" else item["type"], (x - x0, y - y0))
            for item in level["furniture"]
            for x, y in [item["pos"]]
        ]
        if args.preview:
            preview(pieces, width, height, door_x - x0, furniture, args.preview)
        if args.closed_preview:
            preview(pieces, width, height, door_x - x0, furniture, args.closed_preview, closed=True)

    for layout, open_path, closed_path, joint in (
        (expanded, args.lv2_preview, args.lv2_closed_preview, None),
        (extended, args.lv3_preview, args.lv3_closed_preview, height - 1),
    ):
        if not (open_path or closed_path):
            continue
        building = layout["building"]
        assert building["rect"][:2] == [x0, y0]
        _, _, layout_width, layout_height = building["rect"]
        entry = next(x for x, y in building["doors"] if y == y0 + layout_height - 1)
        annex = width - 1
        partition = None
        if building["partitions"]:
            seam, part_start, _, part_end = building["partitions"][0]
            assert seam == x0 + annex
            passage = next(y for x, y in building["doors"] if x == seam and part_start < y < part_end)
            partition = (part_start - y0, part_end - y0, passage - y0)
        furniture = [
            ("hearth" if item["type"] == "stove" else item["type"], (x - x0, y - y0))
            for item in layout["furniture"]
            for x, y in [item["pos"]]
        ]
        if open_path:
            preview(pieces, layout_width, layout_height, entry - x0, furniture, open_path,
                    annex=annex, partition=partition, extension_joint=joint)
        if closed_path:
            preview(pieces, layout_width, layout_height, entry - x0, furniture, closed_path,
                    closed=True, annex=annex, partition=partition, extension_joint=joint)


if __name__ == "__main__":
    import sys

    generate(KIT, sys.argv[1:])
