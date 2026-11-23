"""Draw the tavern modules at the same 2:1 pixel scale as the canteen kit."""

import json

from PIL import Image, ImageColor, ImageDraw

from make_canteen_lv1 import DROP, HEIGHT, ROOT, doorway, foundation_pieces, post, project, roof, wall


OUT = ROOT / "Temp/ArtFactory/manual"
INK = "#3a2524"
WOOD = "#543830"
LIGHT_WOOD = "#966544"
GOLD = "#efba63"


def palette(piece, colors):
    image, anchor, ends = piece
    mapping = {ImageColor.getcolor(source, "RGBA"): ImageColor.getcolor(target, "RGBA")
               for source, target in colors.items()}
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            pixel = pixels[x, y]
            if pixel in mapping:
                pixels[x, y] = mapping[pixel]
    return image, anchor, ends


TIMBER = {
    "#493026": INK, "#795137": "#674436", "#a1744d": "#956543", "#93613d": "#805238",
    "#684831": WOOD, "#cfa985": "#d6b48e", "#d8b692": "#e2c09a", "#d3ad8b": "#cda581",
    "#bd9476": "#a98069", "#be9777": "#be987d", "#c7a382": "#c9a789", "#c09b79": "#ad866e",
    "#ad8569": "#98745d", "#555147": "#6d4937", "#88887a": "#e2a752", "#906443": "#6a4230",
    "#ad8155": "#b68353", "#9b6a48": "#805138", "#6f4c38": "#563831", "#bd8a5e": "#a4724c",
    "#b18055": "#9c6f45", "#b28b6d": "#cda581", "#8f6244": "#694231", "#ad7951": "#905c3e",
}

TILES = {
    "#493026": INK, "#965039": "#773537", "#a96044": "#8f3d3b", "#ab6548": "#a94943",
    "#a35b40": "#97453e", "#784332": "#602d31", "#b67251": "#b05646", "#b06b48": "#a24740",
    "#aa603f": "#923937", "#bc7350": "#b25345", "#b6704b": "#ac4a41", "#a75e42": "#9b433c",
    "#864732": "#713337", "#c98157": "#c0644d", "#784e37": "#52342d", "#a4754f": "#936245",
    "#ae8b69": "#d0a782", "#75513b": WOOD, "#866047": "#754a34", "#713d2c": "#642e31",
    "#c18055": "#bd624b",
}


def timber_panel(direction, opening=False, height=HEIGHT):
    image, anchor, ends = palette(wall(direction, opening, height), TIMBER)
    draw = ImageDraw.Draw(image)
    slope = -1 if direction == "x" else 1

    def point(x, z):
        return x, anchor[1] + slope * x // 2 - z

    if height == HEIGHT and not opening:
        # Alternate the light face of the brace with the wall direction.
        a, b = (4, 27) if direction == "x" else (27, 4)
        draw.line([point(a, 16), point(b, 41)], fill=INK, width=5)
        draw.line([point(a, 17), point(b, 42)], fill=LIGHT_WOOD, width=2)
    elif opening:
        for x, z in [(14, 32), (15, 33), (19, 32), (19, 26)]:
            draw.point(point(x, z), fill="#ffe29a")
    else:
        for x in (3, 27):
            draw.line([point(x, 8), point(x, height)], fill=WOOD, width=3)
            draw.point(point(x + 1, height - 4), fill=LIGHT_WOOD)
    return image, anchor, ends


def entrance(lantern=False):
    image, anchor, ends = palette(post(36 if lantern else 41), TIMBER)
    image = image.crop((0, 0, 36, image.height))
    draw = ImageDraw.Draw(image)
    x, y = anchor
    if lantern:
        draw.line((x + 3, y - 33, x + 15, y - 29, x + 15, y - 24), fill=INK, width=2)
        draw.polygon([(20, y - 25), (24, y - 22), (24, y - 14), (21, y - 12), (17, y - 15), (17, y - 22)],
                     fill=GOLD, outline=INK)
        draw.line((20, y - 23, 20, y - 15), fill="#fff0ad")
    else:
        draw.line((x + 3, y - 38, x + 27, y - 32), fill=INK, width=3)
        draw.polygon([(16, y - 32), (33, y - 27), (33, y - 9), (16, y - 14)], fill=WOOD, outline=INK)
        draw.line((18, y - 29, 30, y - 25, 30, y - 12), fill=LIGHT_WOOD)
        draw.rounded_rectangle((19, y - 23, 29, y - 15), radius=2, outline=GOLD)
        draw.polygon([(20, y - 24), (26, y - 22), (26, y - 15), (20, y - 17)], fill=GOLD, outline=INK)
        draw.line((20, y - 24, 26, y - 22), fill="#fff0ad", width=2)
    return image, anchor, ends


def hall_roof(width, height):
    image, (ax, ay), ends = palette(roof(width, height), TILES)
    draw = ImageDraw.Draw(image)
    px, py = project((width - 1) / 2, height - 1)
    x, y = ax + px, ay + py - 79
    draw.polygon([(x - 13, y - 8), (x + 13, y - 21), (x + 13, y + 1), (x, y + 13), (x - 13, y + 14)],
                 fill="#793a36", outline=INK)
    draw.line((x - 11, y - 7, x + 11, y - 18), fill="#b9704e")
    draw.polygon([(x - 6, y - 5), (x + 3, y - 9), (x + 3, y + 3), (x - 6, y + 7)],
                 fill=GOLD, outline=INK)
    draw.line((x + 4, y - 7, x + 8, y - 8, x + 8, y - 3, x + 4, y), fill=GOLD, width=2)
    draw.line((x - 6, y - 5, x + 3, y - 9), fill="#fff0ad", width=2)
    return image, (ax, ay), ends


def porch_beam():
    image = Image.new("RGBA", (32, 67))
    draw = ImageDraw.Draw(image)
    for x in range(32):
        y = 64 - (x + 1) // 2 - HEIGHT
        draw.line((x, y, x, y + 8), fill=INK)
        draw.line((x, y + 1, x, y + 6), fill=WOOD if x % 5 else LIGHT_WOOD)
        draw.point((x, y + 1), fill=LIGHT_WOOD)
    return image, (0, 64), ((32, -16),)


def generate(kit_dir, blocks_dir):
    facilities = ROOT / "Assets/StreamingAssets/Data/facilities.json"
    tavern = next(f for f in json.loads(facilities.read_text(encoding="utf-8"))["first_winter"] if f["id"] == "tavern")
    hall, cellar, porch = [level["building"]["rect"] for level in tavern["levels"]]
    width, height = hall[2:]
    annex_width = cellar[2] - width + 1
    assert hall[0] - cellar[0] == annex_width - 1 and porch[3] > height

    pieces = {"post": palette(post(HEIGHT), TIMBER), "entry_post": entrance(lantern=True),
              "entry_sign": entrance(), "doorway": palette(doorway(), TIMBER),
              "partition_y": timber_panel("y", height=23), "roof": hall_roof(width, height),
              "roof_annex": palette(roof(annex_width, height, kitchen=True, chimney=False), TILES),
              "porch_beam_x": porch_beam()}
    for direction in ("x", "y"):
        pieces[f"wall_{direction}"] = timber_panel(direction)
        pieces[f"window_{direction}"] = timber_panel(direction, opening=True)
        pieces[f"rail_{direction}"] = timber_panel(direction, height=19)

    kit_dir.mkdir(parents=True, exist_ok=True)
    blocks_dir.mkdir(parents=True, exist_ok=True)
    manifest = []
    for name, (image, (x, y), ends) in foundation_pieces():
        image.save(blocks_dir / f"{name}.png")
        manifest.append(dict(id=name, sprite=f"Blocks/{name}", anchorX=x, anchorY=y, size=image.size, ends=ends))
    for name, (image, (x, y), ends) in pieces.items():
        assert set(image.getchannel("A").tobytes()) == {0, 255}, name
        assert 0 <= x < image.width and 0 <= y < image.height, name
        assert all(0 <= x + dx <= image.width and 0 <= y + dy < image.height for dx, dy in ends), name
        image.save(kit_dir / f"{name}.png")
        manifest.append(dict(id=name, anchorX=x, anchorY=y, size=image.size, ends=ends))
    kit = dict(width=width, height=height, foundationDrop=DROP, annexWidth=annex_width,
               extendedHeight=porch[3], annexWest=True, frontRails=True, porchFloor="flagstone", pieces=manifest)
    (kit_dir / "kit.json").write_bytes((json.dumps(kit, indent=2) + "\n").encode())


if __name__ == "__main__":
    generate(OUT / "tavern", OUT / "Blocks")
