"""Render a reusable animated review grid for one character's life sheet."""
import argparse
import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("character")
    ap.add_argument("--output")
    args = ap.parse_args()
    root = Path(__file__).resolve().parents[3]
    directory = root / "Assets" / "Art" / "Characters" / args.character
    base = Image.open(directory / f"{args.character}_sheet.png").convert("RGBA")
    life = Image.open(directory / f"{args.character}_life.png").convert("RGBA")
    motions = json.loads((root / "Assets" / "StreamingAssets" / "Data" / "motions.json").read_text(encoding="utf-8"))
    entries = [m for m in motions["motions"] if m.get("sheet") == "life"]
    entries.insert(0, next(m for m in motions["motions"] if m["id"] == "idle"))
    out = Path(args.output) if args.output else root / "docs" / "art" / "cast" / f"{args.character}_life_preview.gif"
    scale, panel_w, panel_h = 4, 150, 220
    frames = []
    for tick in range(48):
        canvas = Image.new("RGBA", (panel_w * 5, panel_h * 2), (38, 35, 32, 255))
        draw = ImageDraw.Draw(canvas)
        for index, motion in enumerate(entries):
            source = life if motion["sheet"] == "life" else base
            fps = motion.get("fps", 1)
            frame = int(tick * fps / 12) % motion["frames"]
            cell = motion["front"]
            x0, y0 = (cell["col"] + frame) * 32, cell["row"] * 48
            sprite = source.crop((x0, y0, x0 + 32, y0 + 48)).resize((128, 192), Image.Resampling.NEAREST)
            px, py = (index % 5) * panel_w + 11, (index // 5) * panel_h + 20
            canvas.alpha_composite(sprite, (px, py))
            draw.text((px, py - 15), motion["id"], fill=(245, 231, 205, 255))
        frames.append(canvas.convert("P", palette=Image.Palette.ADAPTIVE))
    frames[0].save(out, save_all=True, append_images=frames[1:], duration=83, loop=0, optimize=False)
    print(out)


if __name__ == "__main__":
    main()
