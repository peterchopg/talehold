"""타일 격자 이미지 → 32×32 타일 텍스처 (09 9.16).

사용: python slice_tiles.py 원본.png 출력폴더 이름1 이름2 ... [--size 32] [--inset 6]

- 흰 띠(거의 흰 열·줄)로 칸을 나눈다. 이름은 왼쪽 위부터 줄 순서대로.
- 칸 가장자리를 --inset px 잘라 흰 띠가 섞이지 않게 한 뒤, 상자 평균으로 size×size로 줄인다.
- 확인용으로 각 타일을 3×3으로 이어 붙인 미리보기(_preview_tiled.png)를 만든다(이음매 확인).
"""
import argparse
import os
from PIL import Image


def runs(values):
    out, start, prev = [], None, None
    for v in values:
        if start is None:
            start = v
        elif v != prev + 1:
            out.append((start, prev))
            start = v
        prev = v
    if start is not None:
        out.append((start, prev))
    return out


def gaps_to_spans(white, length):
    spans, pos = [], 0
    for a, b in runs(white):
        if a > pos:
            spans.append((pos, a - 1))
        pos = b + 1
    if pos < length:
        spans.append((pos, length - 1))
    return [s for s in spans if s[1] - s[0] > 20]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("out")
    ap.add_argument("names", nargs="+")
    ap.add_argument("--size", type=int, default=32)
    ap.add_argument("--inset", type=int, default=6)
    a = ap.parse_args()

    im = Image.open(a.src).convert("RGB")
    w, h = im.size
    px = im.load()
    white = lambda c: c[0] > 235 and c[1] > 235 and c[2] > 235
    cols = [x for x in range(w) if sum(white(px[x, y]) for y in range(0, h, 4)) > (h / 4) * 0.9]
    rows = [y for y in range(h) if sum(white(px[x, y]) for x in range(0, w, 4)) > (w / 4) * 0.9]
    xs, ys = gaps_to_spans(cols, w), gaps_to_spans(rows, h)
    cells = [(x0, y0, x1, y1) for (y0, y1) in ys for (x0, x1) in xs]
    if len(cells) != len(a.names):
        raise SystemExit(f"칸 {len(cells)}개를 찾았습니다(이름 {len(a.names)}개).")

    os.makedirs(a.out, exist_ok=True)
    preview = Image.new("RGB", (len(cells) * (a.size * 3 * 3 + 8), a.size * 3 * 3), (255, 255, 255))
    for i, ((x0, y0, x1, y1), name) in enumerate(zip(cells, a.names)):
        k = a.inset
        tile = im.crop((x0 + k, y0 + k, x1 + 1 - k, y1 + 1 - k)).resize((a.size, a.size), Image.BOX)
        tile.save(os.path.join(a.out, name + ".png"))
        tiled = Image.new("RGB", (a.size * 3, a.size * 3))
        for ty in range(3):
            for tx in range(3):
                tiled.paste(tile, (tx * a.size, ty * a.size))
        preview.paste(tiled.resize((a.size * 9, a.size * 9), Image.NEAREST), (i * (a.size * 9 + 8), 0))
        print(f"{name}: ({x0},{y0})-({x1},{y1})")
    preview.save(os.path.join(a.out, "_preview_tiled.png"))


if __name__ == "__main__":
    main()
