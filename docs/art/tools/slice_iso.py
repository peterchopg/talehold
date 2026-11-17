"""생성 그림(투명 배경, 떨어진 덩어리들) → 등각 도트 스프라이트 (09 9.19).

사용:
  python slice_iso.py 원본.png 출력폴더 이름1 이름2 ... [--mode tile|sprite] [--width 64] [--height 32] [--sheet 미리보기.png]

- 알파 덩어리(4방향 연결, 작은 티끌 제외)를 찾아 왼쪽 위부터 줄 순서(위→아래, 줄 안에서 왼→오른쪽)로 이름을 붙인다.
- tile: 덩어리 경계를 width×height로 줄이고(상자 평균) 2:1 마름모 밖을 투명으로 자른다. 알파는 0/255.
- sprite: 경계를 잘라 가로를 width에 맞춰 같은 비율로 줄인다(--width 0이면 크기 그대로). 바닥 가운데가 기준점.
- 덩어리 수가 이름 수와 다르면 멈추고 찾은 수를 알린다.
- --inset: tile 모드에서 테두리 외곽선을 빼려고 경계를 비율만큼 줄인다(이어 붙일 때 격자무늬 방지).
- --sheet: 타일을 등각 격자로 3×3 이어 붙인 미리보기(이음매 확인).
"""
import argparse
import os
import sys
from collections import deque
from PIL import Image


def blobs(im, min_pixels=200):
    w, h = im.size
    a = im.split()[3].load()
    seen = bytearray(w * h)
    out = []
    for y in range(h):
        for x in range(w):
            if seen[y * w + x] or a[x, y] < 128:
                continue
            q = deque([(x, y)])
            seen[y * w + x] = 1
            x0 = x1 = x
            y0 = y1 = y
            n = 0
            while q:
                cx, cy = q.popleft()
                n += 1
                x0, x1, y0, y1 = min(x0, cx), max(x1, cx), min(y0, cy), max(y1, cy)
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < w and 0 <= ny < h and not seen[ny * w + nx] and a[nx, ny] >= 128:
                        seen[ny * w + nx] = 1
                        q.append((nx, ny))
            if n >= min_pixels:
                out.append((x0, y0, x1, y1))
    # 줄로 묶기: 세로 가운데가 비슷한 것끼리
    out.sort(key=lambda b: (b[1] + b[3]) / 2)
    rows, cur = [], []
    for b in out:
        if cur and (b[1] + b[3]) / 2 - (cur[-1][1] + cur[-1][3]) / 2 > (b[3] - b[1]) * 0.5:
            rows.append(cur)
            cur = []
        cur.append(b)
    if cur:
        rows.append(cur)
    return [b for r in rows for b in sorted(r, key=lambda b: b[0])]


def diamond_mask(w, h):
    m = Image.new('L', (w, h), 0)
    px = m.load()
    for y in range(h):
        for x in range(w):
            # 마름모: |x - cx|/(w/2) + |y - cy|/(h/2) <= 1 (픽셀 가운데 기준)
            if abs(x + 0.5 - w / 2) / (w / 2) + abs(y + 0.5 - h / 2) / (h / 2) <= 1.0:
                px[x, y] = 255
    return m


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('src')
    ap.add_argument('out')
    ap.add_argument('names', nargs='+')
    ap.add_argument('--mode', default='tile', choices=['tile', 'sprite'])
    ap.add_argument('--width', type=int, default=64)
    ap.add_argument('--height', type=int, default=32)
    ap.add_argument('--min', type=int, default=200)
    ap.add_argument('--inset', type=float, default=0.0, help='tile: 가운데 기준으로 경계를 이 비율만큼 줄여 테두리 외곽선을 뺀다')
    ap.add_argument('--sheet')
    a = ap.parse_args()

    im = Image.open(a.src).convert('RGBA')
    bs = blobs(im, a.min)
    if len(bs) != len(a.names):
        sys.exit(f'덩어리 {len(bs)}개를 찾았습니다(이름 {len(a.names)}개): {bs}')
    os.makedirs(a.out, exist_ok=True)
    made = []
    for (x0, y0, x1, y1), name in zip(bs, a.names):
        if a.mode == 'tile' and a.inset > 0:
            dx, dy = (x1 - x0) * a.inset, (y1 - y0) * a.inset
            x0, x1, y0, y1 = round(x0 + dx), round(x1 - dx), round(y0 + dy), round(y1 - dy)
        crop = im.crop((x0, y0, x1 + 1, y1 + 1))
        if a.mode == 'tile':
            small = crop.convert('RGB').resize((a.width, a.height), Image.BOX).convert('RGBA')
            small.putalpha(diamond_mask(a.width, a.height))
        else:
            if a.width > 0:
                k = a.width / crop.width
                small = crop.resize((a.width, max(1, round(crop.height * k))), Image.BOX)
            else:
                small = crop
            small.putalpha(small.split()[3].point(lambda v: 255 if v > 110 else 0))
        small.save(os.path.join(a.out, name + '.png'))
        made.append((name, small))
        print(f'{name}: ({x0},{y0})-({x1},{y1}) → {small.size}')

    if a.sheet and a.mode == 'tile':
        w, h = a.width, a.height
        sheet = Image.new('RGBA', ((w * 4 + 16) * len(made), h * 4), (40, 40, 40, 255))
        for i, (_, t) in enumerate(made):
            ox = i * (w * 4 + 16)
            for gy in range(3):
                for gx in range(3):
                    px = ox + w + (gx - gy) * w // 2
                    py = h // 2 + (gx + gy) * h // 2
                    sheet.alpha_composite(t, (px, py))
        sheet.resize((sheet.width * 2, sheet.height * 2), Image.NEAREST).save(a.sheet)


if __name__ == '__main__':
    main()
