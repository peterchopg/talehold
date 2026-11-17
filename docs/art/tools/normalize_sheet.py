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


def extract(src, row_count, col_count, column_gap=4):
    im = Image.open(src).convert("RGBA")
    W, H = im.size
    alpha = im.split()[3].point(lambda v: 255 if v > 128 else 0)
    px = alpha.load()

    rows = spans([any(px[x, y] for x in range(0, W, 2)) for y in range(H)], 6, 30)
    if len(rows) != row_count:
        sys.exit(f"줄 {len(rows)}개를 찾았습니다(기대 {row_count}).")
    grid = []
    for (y0, y1) in rows:
        cols = spans([any(px[x, y] for y in range(y0, y1 + 1, 2)) for x in range(W)], column_gap, 20)
        if len(cols) != col_count:
            sys.exit(f"{len(grid) + 1}번째 줄에서 인물 {len(cols)}개를 찾았습니다(기대 {col_count}).")
        row = []
        for (x0, x1) in cols:
            crop = im.crop((x0, y0, x1 + 1, y1 + 1))
            bb = crop.split()[3].point(lambda v: 255 if v > 128 else 0).getbbox()
            row.append(crop.crop(bb))
        grid.append(row)

    return grid


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--cols", type=int, default=8)
    ap.add_argument("--rows", type=int, default=2)
    ap.add_argument("--cell", default="32x48")
    ap.add_argument("--height", type=int, default=44, help="서 있는 인물의 목표 키(px)")
    ap.add_argument("--lying", type=int, default=1, help="줄 끝의 눕기 칸 수(키 계산에서 뺀다)")
    ap.add_argument("--column-gap", type=int, default=4, help="이웃 칸 사이에서 허용하는 빈 픽셀 수")
    ap.add_argument("--patch-sheet", help="특정 칸만 가져올 같은 배치의 수정 원본")
    ap.add_argument("--patch-cell", help="수정할 줄,칸(0부터), --patch-sheet와 함께")
    ap.add_argument("--reference-row", type=int, help="몸 키를 잴 서 있는 줄. 도구를 든 줄과 앉은 줄을 제외한다")
    ap.add_argument("--fit", action="store_true", help="어느 칸도 자르지 않도록 전체 배율을 제한한다")
    a = ap.parse_args()
    if bool(a.patch_sheet) != bool(a.patch_cell):
        ap.error("--patch-sheet와 --patch-cell은 함께 쓴다")
    cw, ch = (int(v) for v in a.cell.split("x"))

    if a.rows <= 0 or a.cols <= 0 or cw <= 0 or ch <= 0 or a.height <= 0:
        ap.error("줄·칸·크기·키는 양수여야 한다")
    if not 0 <= a.lying < a.cols:
        ap.error("--lying은 0 이상 칸 수 미만이어야 한다")
    if a.reference_row is not None and not 0 <= a.reference_row < a.rows:
        ap.error("기준 줄이 범위를 벗어났다")
    if a.column_gap < 0:
        ap.error("--column-gap은 음수일 수 없다")
    grid = extract(a.src, a.rows, a.cols, a.column_gap)
    if a.patch_sheet:
        pr, pc = (int(v) for v in a.patch_cell.split(","))
        if not (0 <= pr < a.rows and 0 <= pc < a.cols):
            ap.error("수정 칸이 범위를 벗어났다")
        patch = extract(a.patch_sheet, a.rows, a.cols, a.column_gap)
        grid[pr][pc] = patch[pr][pc]
    refs = grid if a.reference_row is None else [grid[a.reference_row]]
    standing = [c for row in refs for c in row[: a.cols - a.lying]]
    k = a.height / max(c.height for c in standing)
    if a.fit:
        k = min(k, min(cw / c.width for row in grid for c in row), min(ch / c.height for row in grid for c in row))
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
    print(f"{a.dst}: 배율 {k:.3f}, 기준 키 {max(c.height for c in standing)}px → {max(c.height for c in standing) * k:.1f}px (목표 {a.height}px)")


if __name__ == "__main__":
    main()
