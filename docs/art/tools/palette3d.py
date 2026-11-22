"""3D 공통 색상표(09 9.0.3)와 아틀라스 재칠.

사용:
  python -I docs/art/tools/palette3d.py palette            # Assets/Art3D/Palette/talehold_palette.png 만들기
  python -I docs/art/tools/palette3d.py recolor 원본.png 출력.png [--cells 8x4] [--override "c,r=#rrggbb" ...]
  python -I docs/art/tools/palette3d.py check 텍스처.png   # 색상표 밖 색 비율(검수 가)

재칠 규칙: 픽셀마다 Lab 공간에서 가장 가까운 색상표 색을 고르고(밝기 가중 0.15: 같은 색의 그라디언트가 한 색으로 모이게),
색(a·b)은 색상표 색으로, 밝기(L)는 원본 0.7 + 색상표 0.3으로 둔다. 그래서 KayKit 그라디언트의 음영은 남고
색만 한 작품으로 모인다. --override는 아틀라스 칸(열,행) 하나를 지정 색으로 바꾼다(개인 색·종족 피부).
"""
import json
import sys
from pathlib import Path

from PIL import Image

PALETTE = [
    # 흙·나무 (짙은 갈색 → 크림)
    "#3b2a20", "#5e4232", "#8a6142", "#b98a5a", "#c9963f", "#e0a838", "#ead08a", "#f3e6c8",
    # 벽돌·호박·피부
    "#7a3b3b", "#9c4a32", "#b8643c", "#d9772e", "#cf8456", "#c7766a", "#e3a983", "#f0c09a",
    # 이끼·풀·오크 피부
    "#3f4a2a", "#5f6b35", "#7f8a45", "#9fa86a", "#8f9f4f", "#c2b45a", "#7f9a55", "#5a7040",
    # 돌·하늘·쇠 (그림자 쪽 푸른 기)
    "#2f343c", "#4a525c", "#6f7880", "#9aa3a8", "#b8b6ab", "#8fb3c8", "#4f6a86", "#e9ebe4",
]

ROOT = Path(__file__).resolve().parents[3]
PALETTE_PNG = ROOT / "Assets/Art3D/Palette/talehold_palette.png"


def hex_rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def srgb_to_lab(rgb):
    def lin(c):
        c /= 255.0
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    r, g, b = (lin(float(v)) for v in rgb)
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047
    y = 0.2126 * r + 0.7152 * g + 0.0722 * b
    z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883

    def f(t):
        return t ** (1 / 3) if t > 0.008856 else 7.787 * t + 16 / 116
    fx, fy, fz = f(x), f(y), f(z)
    return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz))


def lab_to_srgb(lab):
    L, a, b = lab
    fy = (L + 16) / 116
    fx = fy + a / 500
    fz = fy - b / 200

    def finv(t):
        return t ** 3 if t ** 3 > 0.008856 else (t - 16 / 116) / 7.787
    x, y, z = finv(fx) * 0.95047, finv(fy), finv(fz) * 1.08883
    r = 3.2406 * x - 1.5372 * y - 0.4986 * z
    g = -0.9689 * x + 1.8758 * y + 0.0415 * z
    bb = 0.0557 * x - 0.2040 * y + 1.0570 * z

    def gam(c):
        c = max(0.0, min(1.0, c))
        return 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055
    return tuple(int(round(gam(c) * 255)) for c in (r, g, bb))


PAL_LAB = [srgb_to_lab(hex_rgb(h)) for h in PALETTE]


def nearest(lab, pool=None):
    best, bi = 1e18, 0
    for i, p in enumerate(pool or PAL_LAB):
        d = 0.15 * (lab[0] - p[0]) ** 2 + (lab[1] - p[1]) ** 2 + (lab[2] - p[2]) ** 2
        if d < best:
            best, bi = d, i
    return bi, best


def make_palette():
    PALETTE_PNG.parent.mkdir(parents=True, exist_ok=True)
    cell = 16
    im = Image.new("RGBA", (8 * cell, 4 * cell))
    for i, h in enumerate(PALETTE):
        c, r = i % 8, i // 8
        im.paste(hex_rgb(h) + (255,), (c * cell, r * cell, (c + 1) * cell, (r + 1) * cell))
    im.save(PALETTE_PNG)
    (PALETTE_PNG.parent / "talehold_palette.json").write_text(json.dumps(PALETTE, indent=1), encoding="utf-8")
    print("palette", PALETTE_PNG)


def recolor(src, dst, overrides, cells):
    im = Image.open(src).convert("RGBA")
    w, h = im.size
    cw, ch = w // cells[0], h // cells[1]
    px = im.load()
    cache = {}
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            key = (r, g, b)
            ov = overrides.get((x // cw, y // ch))
            if ov is not None:
                # 칸 안 밝기 변화(그라디언트)는 유지하고 색만 지정 색으로
                lab = srgb_to_lab(key)
                base = srgb_to_lab(ov)
                out = lab_to_srgb((0.55 * base[0] + 0.45 * lab[0], base[1], base[2]))
                px[x, y] = out + (a,)
                continue
            out = cache.get(key)
            if out is None:
                lab = srgb_to_lab(key)
                i, _ = nearest(lab)
                p = PAL_LAB[i]
                out = lab_to_srgb((0.7 * lab[0] + 0.3 * p[0], p[1], p[2]))
                cache[key] = out
            px[x, y] = out + (a,)
    Path(dst).parent.mkdir(parents=True, exist_ok=True)
    im.save(dst)
    print("recolor", src, "->", dst, "overrides", len(overrides))


def check(path, limit=12.0):
    """색상표 밖 색 비율: 각 픽셀의 색(a·b)이 가장 가까운 색상표 색에서 limit 이상 떨어지면 밖으로 센다."""
    im = Image.open(path).convert("RGBA").resize((256, 256))
    n = out = 0
    for r, g, b, a in im.getdata():
        if a < 128:
            continue
        L, A, B = srgb_to_lab((r, g, b))
        best = min((A - p[1]) ** 2 + (B - p[2]) ** 2 for p in PAL_LAB) ** 0.5
        n += 1
        out += best > limit
    ratio = 100.0 * out / max(1, n)
    print(f"check {path}: 색상표 밖 {ratio:.1f}% ({out}/{n})")
    return ratio


def main(argv):
    if argv[0] == "palette":
        make_palette()
    elif argv[0] == "recolor":
        src, dst = argv[1], argv[2]
        overrides, cells = {}, (8, 4)
        i = 3
        while i < len(argv):
            if argv[i] == "--override":
                cell, col = argv[i + 1].split("=")
                c, r = (int(v) for v in cell.split(","))
                overrides[(c, r)] = hex_rgb(col)
                i += 2
            elif argv[i] == "--cells":
                cells = tuple(int(v) for v in argv[i + 1].split("x"))
                i += 2
            else:
                raise SystemExit("모르는 인자 " + argv[i])
        recolor(src, dst, overrides, cells)
    elif argv[0] == "check":
        for p in argv[1:]:
            check(p)


if __name__ == "__main__":
    main(sys.argv[1:])
