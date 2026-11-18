"""Cut the approved tavern kit into transparent four-tile wall runs.

The source is the original ChatGPT art conversation. Its broad alpha fringe is
removed before nearest-neighbour reduction to the game's 32 px tile grid.
"""

from pathlib import Path

from PIL import Image


ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / "docs/art/gen/chatgpt/buildings/tavern_kit_raw.png"
DEST = ROOT / "Assets/Resources/Pixel2D/Blocks"

# Source slots are separated by transparent gutters. Each wall spans four tiles.
SLOTS = {
    "tavern_high_x": ((0, 0, 520, 560), 128, False),
    "tavern_high_y": ((520, 0, 1024, 560), 128, False),
    "tavern_low_x": ((1024, 0, 1535, 560), 128, False),
    "tavern_low_y": ((0, 560, 520, 1024), 128, True),
    "tavern_post": ((520, 560, 1024, 1024), 32, False),
    "tavern_door": ((1024, 560, 1535, 1024), 96, False),
}


def main() -> None:
    source = Image.open(SOURCE).convert("RGBA")
    for name, (slot, width, mirror) in SLOTS.items():
        piece = source.crop(slot)
        alpha = piece.getchannel("A")
        bounds = alpha.point(lambda value: 255 if value >= 128 else 0).getbbox()
        if bounds is None:
            raise ValueError(f"Empty source slot: {name}")
        piece = piece.crop(bounds)
        # The generated source has a faint halo. At game scale, a hard pixel
        # silhouette is more faithful to the existing pixel art than that haze.
        piece.putalpha(piece.getchannel("A").point(lambda value: 255 if value >= 128 else 0))
        if mirror:
            piece = piece.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        height = round(piece.height * width / piece.width)
        piece = piece.resize((width, height), Image.Resampling.NEAREST)
        output = DEST / f"{name}.png"
        piece.save(output)
        print(f"{output.relative_to(ROOT)} {piece.width}x{piece.height}")


if __name__ == "__main__":
    main()
