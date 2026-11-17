"""Render the full cast's life motions in a single review animation."""
import json
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[3]
IDS = ['garon', 'bron', 'riel', 'thor', 'mira', 'hanel', 'albert', 'cedric', 'pia', 'oswald', 'gruk', 'ella']
DATA = json.loads((ROOT / 'Assets/StreamingAssets/Data/motions.json').read_text(encoding='utf-8'))
MOTIONS = [next(m for m in DATA['motions'] if m['id'] == name) for name in
           ['idle', 'strike', 'dig', 'stir', 'serve', 'tend', 'eat', 'drink', 'carry', 'limp']]
SHEETS = {}
for name in IDS:
    folder = ROOT / 'Assets/Art/Characters' / name
    SHEETS[name] = {
        'base': Image.open(folder / f'{name}_sheet.png').convert('RGBA'),
        'life': Image.open(folder / f'{name}_life.png').convert('RGBA'),
    }
frames = []
for tick in range(100):
    motion = MOTIONS[tick // 10]
    canvas = Image.new('RGBA', (4 * 150, 3 * 174), (38, 35, 32, 255))
    draw = ImageDraw.Draw(canvas)
    for i, name in enumerate(IDS):
        cell = motion['front']
        frame = int((tick % 10) * motion['fps'] / 10) % motion['frames']
        x, y = (cell['col'] + frame) * 32, cell['row'] * 48
        crop = SHEETS[name][motion['sheet']].crop((x, y, x + 32, y + 48))
        sprite = crop.resize((96, 144), Image.Resampling.NEAREST)
        ox, oy = (i % 4) * 150 + 27, (i // 4) * 174 + 24
        canvas.alpha_composite(sprite, (ox, oy))
        draw.text((i % 4 * 150 + 10, i // 4 * 174 + 5), f'{name}  {motion["id"]}', fill=(244, 230, 207, 255))
    frames.append(canvas.convert('P', palette=Image.Palette.ADAPTIVE))
out = ROOT / 'docs/art/cast/life_all12_preview.gif'
frames[0].save(out, save_all=True, append_images=frames[1:], duration=100, loop=0, optimize=False)
print(out)
