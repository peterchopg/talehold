"""2D 도트 화면과 3D 디오라마 시험 화면을 나란히 붙인다(09 9.0.11 합격 기준 가).
  python -I docs/art/tools/diorama_compare.py
입력: docs/art/pixel2d/*.png(지금 2D), docs/art/diorama-3d/*.png(DioramaTools.Snapshot)
출력: docs/art/diorama-3d/compare_*.png (각 1920×540, 왼쪽 2D · 오른쪽 3D)
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
P2 = ROOT / "docs/art/pixel2d"
P3 = ROOT / "docs/art/diorama-3d"
PAIRS = [
    ("default_day", "map_v3_plaza.png", "zoom_default_open_day.png", "기본 줌 · 낮"),
    ("default_night", "compare_2d_night.png", "zoom_default_night.png", "기본 줌 · 밤"),
    ("close_day", "canteen_lv3_open.png", "zoom_close_day.png", "가까이 · 식당 실내"),
    ("smithy_day", "facility_smithy_lv1.png", "scene_serve_default.png", "대장간·생활 장면"),
]


def fit(im, w, h):
    im = im.convert("RGB")
    s = max(w / im.width, h / im.height)
    im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    x, y = (im.width - w) // 2, (im.height - h) // 2
    return im.crop((x, y, x + w, y + h))


def font(size):
    for f in ("C:/Windows/Fonts/malgunbd.ttf", "C:/Windows/Fonts/malgun.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


for name, a, b, label in PAIRS:
    out = Image.new("RGB", (1920, 540), (243, 230, 200))
    out.paste(fit(Image.open(P2 / a), 956, 540), (0, 0))
    out.paste(fit(Image.open(P3 / b), 956, 540), (964, 0))
    d = ImageDraw.Draw(out)
    f = font(26)
    for x, t in ((16, "2D 도트 (지금)"), (980, "3D 디오라마 (시험)")):
        d.rounded_rectangle((x - 6, 10, x + 250, 50), 10, fill=(59, 42, 32))
        d.text((x + 6, 14), t, font=f, fill=(243, 230, 200))
    d.text((1920 - 16 - d.textlength(label, font=f), 14), label, font=f, fill=(59, 42, 32))
    out.save(P3 / f"compare_{name}.png")
    print("compare", name)
