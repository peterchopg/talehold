"""Build, validate, preview and register Talehold Pixel2D assets."""

import argparse
import hashlib
import json
import math
import os
import re
import sys
from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path
from tempfile import NamedTemporaryFile, TemporaryDirectory
from uuid import uuid4

from PIL import Image, ImageDraw

import make_canteen_lv1 as canteen
import make_farm_props as farm
import make_rock_props as rocks
import make_tavern_kit as tavern


ROOT = canteen.ROOT
PIXEL = canteen.PIXEL
BALANCE = ROOT / "Assets/StreamingAssets/Data/balance.json"
WORK = ROOT / "Temp/ArtFactory"
X, Y = (32, -16), (32, 16)
ROCKS = ("rock_round", "rock_ridge")  # MapView2D.RockSprite and WhiteboxMapView
GRID_PARTS = {
    "foundation_x": [X], "foundation_y": [Y],
    "foundation_corner_front": [(-32, -16), X],
    "foundation_threshold_south": [X], "doorway": [(64, -32)],
    "partition_y": [Y], "porch_beam_x": [X],
    **{f"{role}_{axis}": [step] for role in ("wall", "window", "rail")
       for axis, step in (("x", X), ("y", Y))},
}
BUILDING_PARTS = {
    "foundation_x", "foundation_y", "foundation_corner_front", "foundation_threshold_south",
    "wall_x", "wall_y", "window_x", "window_y", "partition_y", "doorway",
    "post", "entry_post", "entry_sign", "roof",
}


@dataclass(frozen=True)
class BuildingRecipe:
    folder: str
    source: str
    generator: Callable[[Path], None]

    def generate(self, resources):
        self.generator(resources / "Buildings" / self.folder)


def generate_tavern(kit):
    tavern.generate(kit, kit.parents[1] / "Blocks")


BUILDINGS = {
    "canteen": BuildingRecipe("canteen_lv1", "make_canteen_lv1.py", canteen.generate),
    "tavern": BuildingRecipe("tavern", "make_tavern_kit.py", generate_tavern),
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def json_bytes(data):
    return (json.dumps(data, indent=2, ensure_ascii=False) + "\n").encode("utf-8")


def resource_path(name):
    require(isinstance(name, str) and re.fullmatch(r"[a-zA-Z0-9_]+(?:/[a-zA-Z0-9_]+)*", name),
            f"Invalid resource path: {name!r}")
    return Path(name + ".png")


def read_sprite(path):
    with Image.open(path) as image:
        require(image.format == "PNG" and image.mode == "RGBA", f"{path.name}: expected RGBA PNG")
        return image.copy()


def expected_ends(part, kit):
    if part in GRID_PARTS:
        return GRID_PARTS[part]
    if part.startswith("roof"):
        width = kit["annexWidth"] if "annex" in part else kit["width"]
        height = kit["extendedHeight"] if part.endswith("_extended") else kit["height"]
        dx, dy = width - 1, height - 1
        return [(32 * dx, -16 * dx), (32 * (dx + dy), 16 * (dy - dx)), (32 * dy, 16 * dy)]
    return []


def sprite_record(image, resource, anchor, ends, *, bottom_edge=False):
    label = resource.as_posix()
    width, height = image.size
    require(width <= 2048 and height <= 2048, f"{label}: would exceed Unity's texture limit")
    alpha = image.getchannel("A")
    require(not any(alpha.histogram()[1:255]), f"{label}: partial alpha")
    require(alpha.getextrema() == (0, 255),
            f"{label}: expected opaque pixels on a transparent canvas")
    x, y = anchor
    require(type(x) is int and type(y) is int and 0 <= x < width
            and (y == height if bottom_edge else 0 <= y < height), f"{label}: invalid anchor {anchor}")
    absolute = [(x + dx, y + dy) for dx, dy in ends]
    # Shared seams can sit on the right edge of a half-open sprite.
    require(all(0 <= px <= width and 0 <= py < height for px, py in absolute),
            f"{label}: join outside sprite")
    return dict(resource=label, size=list(image.size), anchor=list(anchor),
                endpoints=absolute, relative_endpoints=ends,
                rgba_sha256=hashlib.sha256(image.tobytes()).hexdigest())


def validate_layout(stage, place, kit):
    facilities = read_json(ROOT / "Assets/StreamingAssets/Data/facilities.json")
    levels = next(row["levels"] for row in facilities["first_winter"] if row["id"] == place)
    require(len(levels) == 3, f"{place}: expected three building levels")
    width, height = kit["width"], kit["height"]
    annex, extended = kit["annexWidth"], kit["extendedHeight"]
    require(all(type(n) is int for n in (width, height, annex, extended, kit["foundationDrop"]))
            and width >= 6 and height >= 8 and annex >= 2 and extended > height
            and kit["foundationDrop"] >= 0, f"{place}: invalid kit dimensions")
    for level, dimensions in zip(levels, [(width, height), (width + annex - 1, height),
                                          (width + annex - 1, extended)]):
        building = level["building"]
        west, north, actual_width, actual_height = building["rect"]
        require((actual_width, actual_height) == dimensions, f"{place}: kit and facility dimensions differ")
        hall = west + (annex - 1 if dimensions[0] != width and kit.get("annexWest") else 0)
        doors = [x for x, y in building["doors"] if y == north + actual_height - 1]
        require(len(doors) == 1 and hall + 2 <= doors[0] <= hall + width - 3,
                f"{place}: missing or incompatible south entrance")
        partitions = building.get("partitions", [])
        if dimensions[0] == width or (dimensions[1] == extended and not partitions):
            require(not partitions and len(building["doors"]) == 1, f"{place}: unexpected interior wall or door")
        else:
            seam = hall if kit.get("annexWest") else west + width - 1
            end = north + height - 2
            require(partitions == [[seam, north + 1, seam, end]] and len(building["doors"]) == 2
                    and any(x == seam and north + 1 < y < end for x, y in building["doors"]),
                    f"{place}: invalid annex partition or passage")
    if kit.get("porchFloor"):
        floor = resource_path("Floors/" + kit["porchFloor"])
        require((stage / floor).is_file() or (PIXEL / floor).is_file(), f"{place}: missing porch floor")


def validate_kit(stage, place, folder):
    base = Path("Buildings") / folder
    kit = read_json(stage / base / "kit.json")
    validate_layout(stage, place, kit)
    required = set(BUILDING_PARTS)
    if kit["annexWidth"]:
        required.add("roof_annex")
    if kit.get("frontRails") or kit.get("porchFloor"):
        required.update(("rail_x", "rail_y"))
    if kit.get("porchFloor"):
        required.add("porch_beam_x")
    else:
        required.update(("roof_extended", "roof_annex_extended"))

    assets = {}
    for piece in kit["pieces"]:
        part = piece["id"]
        require(part in required and part not in assets, f"{folder}: unknown or duplicate part {part}")
        path = resource_path(piece.get("sprite") or f"{base.as_posix()}/{part}")
        image = read_sprite(stage / path)
        require(list(image.size) == piece["size"], f"{path}: size differs from kit.json")
        ends = expected_ends(part, kit)
        require(piece["ends"] == [list(end) for end in ends], f"{path}: expected exact grid joins {ends}")
        assets[part] = sprite_record(image, path, (piece["anchorX"], piece["anchorY"]), ends)
    require(assets.keys() == required, f"{folder}: missing parts {sorted(required - assets.keys())}")
    return assets


def preview(stage, assets, output):
    """Transparent contact sheet with a 1x joint fixture for building kits."""
    sprites = {name: read_sprite(stage / record["resource"]) for name, record in assets.items()}
    cell_width = max(image.width for image in sprites.values()) + 12
    cell_height = max(image.height for image in sprites.values()) + 20
    cols = min(3, len(sprites))
    height = math.ceil(len(sprites) / cols) * cell_height
    fixture = []
    if "foundation_corner_front" in assets:
        fixture = [
            ("foundation_y", -96, -48), ("foundation_y", -64, -32),
            ("foundation_corner_front", 0, 0), ("foundation_x", 32, -16),
            ("foundation_threshold_south", 64, -32), ("foundation_threshold_south", 96, -48),
            ("foundation_x", 128, -64),
            ("doorway", 64, -32),
        ]
    offset = 140 if fixture else 0
    result = Image.new("RGBA", (max(cols * cell_width, 310 if fixture else 1), height + offset))
    draw = ImageDraw.Draw(result)
    for name, x, y in fixture:
        ax, ay = assets[name]["anchor"]
        result.alpha_composite(sprites[name], (120 + x - ax, 106 + y - ay))
    if fixture:
        draw.text((6, 121), "1x corner / repeated edges / doorway", fill="#fff0ad")
    for index, (name, image) in enumerate(sprites.items()):
        x, y = (index % cols) * cell_width + 6, (index // cols) * cell_height + offset
        result.alpha_composite(image, (x, y))
        draw.text((x, y + cell_height - 17), name, fill="#fff0ad")
    result.save(output)


def build(stage, recipe):
    resources = stage / recipe
    if recipe in BUILDINGS:
        building = BUILDINGS[recipe]
        building.generate(resources)
        generator = building.source
        assets = validate_kit(resources, recipe, building.folder)
    else:
        if recipe == "farm":
            farm.generate(resources)
            generator, names = "make_farm_props.py", farm.ASSETS
        else:
            rocks.generate(resources / "Props")
            generator, names = "make_rock_props.py", ROCKS
        assets = {}
        for name in names:
            path = resource_path(f"Props/{name}")
            image = read_sprite(resources / path)
            require(image.width % 2 == 0, f"{path}: bottom center requires even width")
            assets[name] = sprite_record(image, path, (image.width // 2, image.height), [], bottom_edge=True)
        if recipe == "farm":
            path = resource_path("Floors/soil")
            image = read_sprite(resources / path)
            require(image.size == (64, 32), f"{path}: field tiles must be 64x32")
            assets["soil"] = sprite_record(image, path, (32, 16), [])
            for name in farm.CAN_TOOLS:
                path = resource_path(f"Tools/{name}")
                assets[name] = sprite_record(read_sprite(resources / path), path, farm.CAN_GRIP, [])

    report = dict(schema_version=1, recipe=recipe, generator=f"docs/art/tools/{generator}",
                  source="docs/art/candidates/foundation_v1/anchors.json" if recipe in BUILDINGS else None,
                  projection=dict(x=X, y=Y, pixels_per_unit=32), coordinates="image top-left, y down",
                  assets=assets)
    preview(resources, assets, stage / f"{recipe}_preview.png")
    if recipe == "farm":
        farm.preview(ROOT, resources, stage / "farm_cycle_preview.png")
    (stage / f"{recipe}_anchors.json").write_bytes(json_bytes(report))
    paths = {Path(asset["resource"]) for asset in assets.values()}
    if recipe in BUILDINGS:
        paths.add(Path("Buildings") / BUILDINGS[recipe].folder / "kit.json")
    actual = {path.relative_to(resources) for path in resources.rglob("*") if path.is_file()}
    require(actual == paths, f"{recipe}: generated unexpected files {actual - paths}")
    return {PIXEL / path: resources / path for path in paths}


def bindings_update(recipes):
    original = BALANCE.read_bytes()
    source = original.decode("utf-8")
    bindings = json.loads(source)["world3d"]["pixel2d"]["buildingKits"]
    expected = dict(bindings)
    for recipe in recipes:
        if recipe in BUILDINGS:
            folder = BUILDINGS[recipe].folder
            require(bindings.get(recipe, folder) == folder,
                    f"{recipe}: existing Unity binding points to {bindings[recipe] if recipe in bindings else folder}")
            expected[recipe] = folder
    if expected == bindings:
        return original
    pattern = r'("buildingKits"\s*:\s*)\{[^{}]*\}'
    updated, count = re.subn(pattern, lambda match: match[1] + json.dumps(expected), source)
    require(count == 1 and json.loads(updated)["world3d"]["pixel2d"]["buildingKits"] == expected,
            "Cannot update the buildingKits section safely")
    return updated.encode("utf-8")


def texture_alignment(asset):
    return {"Floors": 0, "Tools": 1}.get(asset.parent.name, 7)


def meta_bytes(asset):
    header = f"fileFormatVersion: 2\nguid: {uuid4().hex}\n"
    if asset.is_dir() or not asset.suffix:
        return (header + "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n").encode()
    if asset.suffix == ".json":
        return (header + "TextScriptImporter:\n  externalObjects: {}\n").encode()
    alignment = texture_alignment(asset)
    return (header + f"""TextureImporter:
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    enableMipMap: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 0
    wrapU: 1
    wrapV: 1
  nPOTScale: 0
  spriteMode: 1
  spriteMeshType: 0
  alignment: {alignment}
  spritePixelsToUnits: 32
  alphaIsTransparency: 1
  textureType: 8
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureFormat: -1
    textureCompression: 0
    overridden: 0
""").encode()


def validate_meta(asset, content):
    source = content.decode("utf-8")
    require(re.search(r"(?m)^guid: [0-9a-f]{32}\s*$", source), f"{asset.name}: invalid Unity GUID")
    if asset.suffix != ".png":
        return
    settings = {"filterMode": 0, "enableMipMap": 0, "spritePixelsToUnits": 32, "spriteMode": 1,
                "textureType": 8, "nPOTScale": 0, "spriteMeshType": 0,
                "alignment": texture_alignment(asset)}
    for key, value in settings.items():
        require(re.search(rf"(?m)^\s+{key}: {value}\s*$", source), f"{asset.name}: .meta expects {key}: {value}")
    platforms = re.split(r"(?m)^\s+buildTarget: ", source)[1:]
    require(any(platform.startswith("DefaultTexturePlatform") for platform in platforms),
            f"{asset.name}: missing default texture settings")
    for platform in platforms:
        if platform.startswith("DefaultTexturePlatform") or re.search(r"(?m)^\s+overridden: 1\s*$", platform):
            require(re.search(r"(?m)^\s+textureCompression: 0\s*$", platform),
                    f"{asset.name}: .meta enables texture compression")


def same_asset(target, staged):
    if not target.is_file():
        return False
    if target.suffix != ".png":
        return target.read_text(encoding="utf-8") == staged.read_text(encoding="utf-8")
    try:
        current, generated = read_sprite(target), read_sprite(staged)
    except (OSError, ValueError):
        return False
    return current.size == generated.size and current.tobytes() == generated.tobytes()


def registration_plan(outputs, recipes):
    changes = {}
    for target, staged in sorted(outputs.items(), key=lambda item: (item[0].suffix == ".json", item[0])):
        items = [*reversed([parent for parent in target.parents if PIXEL in parent.parents]), target]
        for asset in items:
            meta = asset.with_name(asset.name + ".meta")
            if meta in changes:
                continue
            if meta.exists():
                validate_meta(asset, meta.read_bytes())
            else:
                content = meta_bytes(asset)
                validate_meta(asset, content)
                changes[meta] = content
        if not same_asset(target, staged):
            changes[target] = staged.read_bytes()

    balance = bindings_update(recipes)
    if balance != BALANCE.read_bytes():
        changes[BALANCE] = balance
    return changes


def atomic_write(path, content):
    path.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(dir=path.parent, suffix=".tmp", delete=False) as output:
        temp = Path(output.name)
    try:
        temp.write_bytes(content)
        os.replace(temp, path)
    finally:
        temp.unlink(missing_ok=True)


def register(changes):
    previous = {path: path.read_bytes() if path.exists() else None for path in changes}
    applied = []
    try:
        for path, content in changes.items():
            atomic_write(path, content)
            applied.append(path)
    except (OSError, KeyboardInterrupt):
        for path in reversed(applied):
            if previous[path] is None:
                path.unlink()
            else:
                atomic_write(path, previous[path])
        raise


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("preview", "check", "register"))
    choices = (*BUILDINGS, "rocks", "farm")
    parser.add_argument("recipes", nargs="*", help=f"{', '.join(choices)} (default: all)")
    args = parser.parse_args()
    recipes = tuple(dict.fromkeys(args.recipes)) or choices
    if any(recipe not in choices for recipe in recipes):
        parser.error(f"recipes must be one of: {', '.join(choices)}")
    WORK.mkdir(parents=True, exist_ok=True)
    try:
        with TemporaryDirectory(dir=WORK) as staging:
            stage = Path(staging)
            outputs = {}
            for recipe in recipes:
                paths = build(stage, recipe)
                require(not outputs.keys() & paths.keys(), f"{recipe}: duplicate Unity output")
                outputs.update(paths)
            changes = registration_plan(outputs, recipes) if args.mode != "preview" else {}
            for artifact in sorted(path for path in stage.rglob("*") if path.is_file()):
                atomic_write(WORK / artifact.relative_to(stage), artifact.read_bytes())
            if args.mode == "check" and changes:
                for path in changes:
                    print(f"Out of date: {path.relative_to(ROOT)}", file=sys.stderr)
                return 1
            if args.mode == "register":
                register(changes)
                for path in changes:
                    print(f"Registered: {path.relative_to(ROOT)}")
            print(f"{args.mode}: {', '.join(recipes)} ({len(outputs)} Unity resources). Reports: {WORK.relative_to(ROOT)}")
    except (AssertionError, KeyError, OSError, ValueError) as error:
        print(f"Art Factory: {error or type(error).__name__}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
