"""Draw the farm's 1x soil, wheat stages and work reactions."""

import json

from PIL import Image, ImageDraw


SOILS = {
    "fallow": ("#5e4734", "#735137", "#865e3e", "#a7784e"),
    "tilled": ("#503629", "#744a31", "#98613e", "#ba8352"),
    "wet": ("#3e3028", "#584032", "#764e38", "#936849"),
    "seeded": ("#503629", "#744a31", "#98613e", "#ba8352"),
}
CROPS = ("sprout", "leaf", "ripe", "stubble")
TURNIP = ("sprout", "leaf", "ripe")
REACTIONS = ("dirt", "water", "grain")
ASSETS = tuple(f"farm_{kind}" for kind in (*SOILS, *CROPS, *REACTIONS)) + tuple(f"farm_turnip_{kind}" for kind in TURNIP)
CAN_TOOLS = ("farm_can_upright", "farm_can_tipped")
CAN_GRIP = (5, 4)


def earth():
    """Bare field ground. Crop silhouettes are supplied by the working beds."""
    image = Image.new("RGBA", (64, 32))
    draw = ImageDraw.Draw(image)
    draw.polygon([(0, 15), (31, 0), (32, 0), (63, 15), (63, 16),
                  (32, 31), (31, 31), (0, 16)], fill="#825f44")
    for x, y in [(9, 15), (14, 19), (19, 12), (24, 16), (24, 23), (31, 8),
                 (32, 19), (36, 13), (39, 23), (43, 15), (47, 19), (52, 14)]:
        draw.line((x, y, x + 2, y - 1), fill="#967353")
        draw.point((x + 1, y + 1), fill="#6c513d")
    return image


def soil(kind, colors):
    image = Image.new("RGBA", (48, 24))
    draw = ImageDraw.Draw(image)
    dark, ground, ridge, light = colors
    draw.polygon([(1, 11), (7, 7), (23, 0), (34, 5), (46, 11), (44, 14),
                  (30, 21), (24, 23), (11, 18), (2, 14)], fill=dark)
    draw.polygon([(3, 11), (23, 1), (44, 11), (32, 18), (24, 21), (7, 15)], fill=ground)
    if kind != "fallow":
        for x, y in [(9, 10), (15, 13), (22, 16)]:
            draw.line((x, y + 2, x + 16, y - 6), fill=dark, width=2)
            draw.line((x, y, x + 16, y - 8), fill=ridge, width=2)
            draw.line((x + 2, y - 1, x + 6, y - 3), fill=light)
    for x, y in [(7, 12), (14, 15), (18, 9), (23, 19), (27, 7), (31, 12), (36, 10), (39, 13)]:
        draw.point((x, y), fill=light)
        draw.point((x + 1, y + 1), fill=dark)
    if kind == "wet":
        draw.line((17, 13, 20, 12), fill="#96816f")
        draw.point((29, 15), fill="#aa9279")
    if kind == "seeded":
        for x, y in [(12, 11), (17, 8), (20, 14), (26, 10), (26, 17), (33, 13)]:
            draw.point((x, y), fill="#e9be76")
    return image


def wheat(kind):
    image = Image.new("RGBA", (44, 34))
    draw = ImageDraw.Draw(image)
    height = {"sprout": 4, "leaf": 11, "ripe": 20, "stubble": 3}[kind]
    for i, (x, y) in enumerate([(14, 22), (22, 18), (30, 14), (22, 27), (30, 23), (36, 20)]):
        h = min(y - 2, height + (i % 3 - 1))
        lean = -1 if i % 2 == 0 else 1
        draw.line((x - 2, y, x + 2, y), fill="#64452e")
        stem = "#9e7540" if kind in ("ripe", "stubble") else "#667a37"
        draw.line((x, y - 1, x + lean, y - h), fill=stem, width=2)
        if kind == "stubble":
            draw.point((x + lean, y - h), fill="#d7b16a")
            continue
        draw.line((x, y - 2, x - 3, y - max(3, h // 2)), fill="#3f592e", width=2)
        draw.line((x, y - 3, x + 3, y - max(4, h // 2 + 1)), fill="#8a9d48")
        if kind == "ripe":
            ear = max(0, y - h)
            draw.line((x + lean, ear, x + lean, ear + 7), fill="#694831", width=3)
            draw.line((x + lean, ear + 1, x + lean, ear + 6), fill="#e4b765")
            draw.point((x + lean + 1, ear + 2), fill="#f1d28c")
        else:
            draw.point((x + lean, y - h), fill="#b9bb61")
    return image


def turnips(kind):
    image = Image.new("RGBA", (44, 34))
    draw = ImageDraw.Draw(image)
    for x, y in [(14, 22), (22, 18), (30, 14), (22, 27), (30, 23), (36, 20)]:
        if kind == "ripe":
            draw.ellipse((x - 3, y - 4, x + 3, y + 1), fill="#c3aac2", outline="#725775")
            draw.line((x - 1, y - 3, x + 2, y - 3), fill="#f1d9cd")
        height = {"sprout": 4, "leaf": 8, "ripe": 10}[kind]
        base = y - (3 if kind == "ripe" else 0)
        draw.polygon([(x, base), (x - 4, base - height + 1), (x - 1, base - height),
                      (x + 1, base - 3), (x + 4, base - height), (x + 4, base - 4)],
                     fill="#719755", outline="#435e36")
        draw.point((x + 3, base - height + 1), fill="#a6bc6d")
    return image


def reaction(kind):
    image = Image.new("RGBA", (28, 17))
    draw = ImageDraw.Draw(image)
    colors = {"dirt": ("#bb8351", "#7e583a"), "water": ("#d6f1ed", "#719eab"),
              "grain": ("#efcf87", "#b5894c")}
    light, shade = colors[kind]
    for x, y, size in [(5, 10, 1), (9, 6, 2), (13, 12, 1), (16, 3, 2), (20, 9, 1), (23, 6, 1)]:
        draw.rectangle((x, y, x + size, y + size), fill=shade)
        draw.point((x, y), fill=light)
    return image


def watering_can(tipped):
    image = Image.new("RGBA", (24, 20))
    draw = ImageDraw.Draw(image)
    ink, body, lit = "#353e3d", "#587b81", "#a3c1bf"
    draw.line((2, 11, 2, 6, 5, 4, 9, 4, 12, 7), fill=ink, width=3)
    draw.line((3, 9, 3, 6, 6, 4, 9, 5), fill=lit)
    if tipped:
        spout = [(13, 10), (22, 13), (23, 15), (20, 16), (13, 14)]
        base = [(5, 6), (13, 8), (16, 11), (14, 16), (10, 17), (4, 14), (3, 9)]
    else:
        spout = [(13, 12), (19, 8), (20, 5), (23, 5), (23, 8), (17, 14), (13, 15)]
        base = [(4, 8), (11, 8), (15, 10), (15, 15), (12, 17), (5, 17), (3, 14)]
    draw.polygon(spout, fill=body, outline=ink)
    draw.line(spout[:2], fill=lit)
    draw.polygon(base, fill=body, outline=ink)
    draw.line(base[:3], fill=lit)
    draw.line((5, 10, 5, 13, 7, 14), fill="#7a9a96")
    draw.point((21, 14 if tipped else 6), fill="#e3d3a4")
    return image


def generate(resources):
    out = resources / "Props"
    out.mkdir(parents=True, exist_ok=True)
    (resources / "Floors").mkdir(parents=True, exist_ok=True)
    earth().save(resources / "Floors/soil.png")
    (resources / "Tools").mkdir(parents=True, exist_ok=True)
    for name, tipped in zip(CAN_TOOLS, (False, True)):
        watering_can(tipped).save(resources / "Tools" / f"{name}.png")
    for name, colors in SOILS.items():
        soil(name, colors).save(out / f"farm_{name}.png")
    for name in CROPS:
        wheat(name).save(out / f"farm_{name}.png")
    for name in TURNIP:
        turnips(name).save(out / f"farm_turnip_{name}.png")
    for name in REACTIONS:
        reaction(name).save(out / f"farm_{name}.png")


def preview(root, resources, output):
    """Assemble a 3x stage strip with the same bed proportions as the map."""
    with Image.open(resources / "Floors/soil.png") as source:
        floor = source.convert("RGBA")
    with Image.open(root / "Assets/Art/Characters/garon/garon_work.png") as source:
        residents = source.convert("RGBA")
    anchors = json.loads((root / "Assets/StreamingAssets/Data/anchors/garon.json").read_text(encoding="utf-8"))
    hands = {(row["row"], row["col"]): row["hand"] for row in anchors["sheets"]["work"]}
    board = Image.new("RGBA", (4 * 112, 102), "#302b2a")
    labels = [
        ("Tilled", "tilled", None, "dirt"), ("Watered", "wet", "sprout", "water"),
        ("Ripe", "tilled", "ripe", None), ("Harvested", "tilled", "stubble", "grain"),
    ]
    poses = [(0, 2), (2, 5), (2, 0), (2, 1)]
    for index, ((label, dirt, crop, effect), (row, col)) in enumerate(zip(labels, poses)):
        left = index * 112
        panel = Image.new("RGBA", (110, 83), "#39322b")
        for dx, dy in [(-42, 65), (-10, 49), (-10, 81), (22, 65), (54, 49), (54, 81), (86, 65)]:
            panel.alpha_composite(floor, (dx, dy - 16))
        for name, pos in [(dirt, (47, 48)), (crop, (49, 44)), (effect, (53, 42))]:
            if name:
                with Image.open(resources / "Props" / f"farm_{name}.png") as sprite:
                    panel.alpha_composite(sprite, pos)
        panel.alpha_composite(residents.crop((col * 32, row * 48, (col + 1) * 32, (row + 1) * 48)), (33, 3))
        if index < 2:
            tool = root / "Assets/Resources/Pixel2D/Tools/hoe_a2.png" if index == 0 else resources / "Tools/farm_can_tipped.png"
            gx, gy = (5, 4) if index == 0 else CAN_GRIP
            hx, hy = hands[row, col]
            with Image.open(tool) as source:
                panel.alpha_composite(source.convert("RGBA"), (33 + hx - gx, 3 + hy - gy))
        board.alpha_composite(panel, (left + 1, 1))
        ImageDraw.Draw(board).text((left + 8, 85), label, fill="#f1dcb1")
    board.resize((board.width * 3, board.height * 3), Image.Resampling.NEAREST).save(output)
