"""생성 이미지(큰 가짜 도트) → 도트 시트 규격(09 9.14)으로 정리한다.

사용: python normalize_sheet.py 원본.png 출력.png [--cols 8] [--rows 2] [--cell 32x48] [--height 44]

- 알파의 빈 줄·빈 열로 줄과 인물을 찾는다(생성 그림은 칸 간격이 고르지 않다).
- 서 있는 칸들의 가장 큰 키를 기준 키(--height)로 맞춰 모든 칸을 같은 배율로 줄인다(눕기 칸은 키 계산에서 뺀다).
- 줄인 그림은 알파를 0/255로 자르고, 칸 아래 가운데에 발을 맞춰 놓는다.
- 인물 수가 cols×rows와 다르면 멈추고 찾은 수를 알린다(다시 생성하거나 직접 고친다).
"""
import argparse
import sys
from PIL import Image


def spans(flags, min_gap, min_len):
    out, start, gap = [], None, 0
    for i, v in enumerate(flags + [False] * (min_gap + 1)):
        if v:
            if start is None:
                start = i
            gap = 0
        elif start is not None:
            gap += 1
            if gap > min_gap:
                end = i - gap
                if end - start + 1 >= min_len:
                    out.append((start, end))
                start, gap = None, 0
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--cols", type=int, default=8)
    ap.add_argument("--rows", type=int, default=2)
    ap.add_argument("--cell", default="32x48")
    ap.add_argument("--height", type=int, default=44, help="서 있는 인물의 목표 키(px)")
    ap.add_argument("--lying", type=int, default=1, help="줄 끝의 눕기 칸 수(키 계산에서 뺀다)")
    a = ap.parse_args()
    cw, ch = (int(v) for v in a.cell.split("x"))

    im = Image.open(a.src).convert("RGBA")
    W, H = im.size
    alpha = im.split()[3].point(lambda v: 255 if v > 128 else 0)
    px = alpha.load()

    rows = spans([any(px[x, y] for x in range(0, W, 2)) for y in range(H)], 6, 30)
    if len(rows) != a.rows:
        sys.exit(f"줄 {len(rows)}개를 찾았습니다(기대 {a.rows}).")
    grid = []
    for (y0, y1) in rows:
        cols = spans([any(px[x, y] for y in range(y0, y1 + 1, 2)) for x in range(W)], 4, 20)
        if len(cols) != a.cols:
            sys.exit(f"{len(grid) + 1}번째 줄에서 인물 {len(cols)}개를 찾았습니다(기대 {a.cols}).")
        row = []
        for (x0, x1) in cols:
            crop = im.crop((x0, y0, x1 + 1, y1 + 1))
            bb = crop.split()[3].point(lambda v: 255 if v > 128 else 0).getbbox()
            row.append(crop.crop(bb))
        grid.append(row)

    standing = [c for row in grid for c in row[: a.cols - a.lying]]
    k = a.height / max(c.height for c in standing)
    sheet = Image.new("RGBA", (cw * a.cols, ch * a.rows), (0, 0, 0, 0))
    for r, row in enumerate(grid):
        for c, crop in enumerate(row):
            w, h = max(1, round(crop.width * k)), max(1, round(crop.height * k))
            small = crop.resize((w, h), Image.BOX)
            small.putalpha(small.split()[3].point(lambda v: 255 if v > 110 else 0))
            if w > cw:
                small = small.crop(((w - cw) // 2, 0, (w - cw) // 2 + cw, h))
            if h > ch:
                small = small.crop((0, h - ch, small.width, h))
            sheet.alpha_composite(small, (c * cw + (cw - small.width) // 2, r * ch + ch - small.height))
    sheet.save(a.dst)
    print(f"{a.dst}: 배율 {k:.3f}, 기준 키 {max(c.height for c in standing)}px → {a.height}px")


if __name__ == "__main__":
    main()
