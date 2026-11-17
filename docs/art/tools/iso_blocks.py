"""평면 도트 질감 → 등각 2:1 블록 스프라이트 (09 9.19).

사용:
  python iso_blocks.py 옆면.png 윗면.png 출력.png --height 48 [--size 64] [--outline 3B2418]

- 윗면은 64×32 마름모, 왼쪽·오른쪽 옆면은 질감을 1:1로 기울여(2:1 계단) 붙인다. 픽셀을 늘이지 않아 도트가 깨지지 않는다.
- 옆면 질감은 가로 32 px에 1:1로 대고 세로로 반복한다. 윗면은 마름모 안쪽 칸을 질감 칸으로 되돌려 찍는다.
- 빛은 왼쪽 위: 윗면 밝게, 왼쪽 면 보통, 오른쪽 면 어둡게. 실루엣과 모서리에 1 px 짙은 갈색 외곽선.
- 결과 크기: size × (size/2 + height). 기준점은 바닥 마름모의 아래 꼭짓점(가로 가운데, 맨 아래).
"""
import argparse
from PIL import Image


def shade(c, k):
    return (min(255, int(c[0] * k)), min(255, int(c[1] * k)), min(255, int(c[2] * k)), 255)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('side')
    ap.add_argument('top')
    ap.add_argument('out')
    ap.add_argument('--height', type=int, default=48)
    ap.add_argument('--size', type=int, default=64)
    ap.add_argument('--outline', default='3B2418')
    a = ap.parse_args()

    S, H = a.size, a.height
    half, q = S // 2, S // 4  # 32, 16
    side = Image.open(a.side).convert('RGBA')
    top = Image.open(a.top).convert('RGBA')
    sw, sh = side.size
    tw, th = top.size
    sp, tp = side.load(), top.load()
    out = Image.new('RGBA', (S, half + H), (0, 0, 0, 0))
    o = out.load()

    # 윗면: (a, b) ∈ [0,1)² → 화면 (half + (a−b)·half, (a+b)·q)
    for y in range(half):
        for x in range(S):
            fa = ((x + 0.5 - half) / half + (y + 0.5) / q) / 2
            fb = ((y + 0.5) / q - (x + 0.5 - half) / half) / 2
            if 0 <= fa < 1 and 0 <= fb < 1:
                o[x, y] = shade(tp[int(fa * tw) % tw, int(fb * th) % th], 1.05)
    # 왼쪽 면: 가장자리 b=1, 화면 x = a·half, 위 경계 y0 = q + a·q
    for x in range(half):
        y0 = q + (x * q) // half
        for dy in range(H):
            o[x, y0 + dy] = shade(sp[x * sw // half % sw, dy % sh], 0.92)
    # 오른쪽 면: 가장자리 a=1, 화면 x = half + i, 위 경계 y0 = half − i·q/half
    for i in range(half):
        x = half + i
        y0 = half - ((i + 1) * q) // half
        for dy in range(H):
            o[x, y0 + dy] = shade(sp[i * sw // half % sw, dy % sh], 0.72)

    # 외곽선: 투명과 맞닿은 칸, 그리고 면 사이 모서리(윗면 아래 가장자리, 가운데 세로선)
    ol = tuple(int(a.outline[i:i + 2], 16) for i in (0, 2, 4)) + (255,)
    W, Ht = out.size
    alpha = [[o[x, y][3] > 0 for x in range(W)] for y in range(Ht)]
    edge = []
    for y in range(Ht):
        for x in range(W):
            if not alpha[y][x]:
                continue
            if x in (0, W - 1) or y in (0, Ht - 1) or not (alpha[y][x - 1] and alpha[y][x + 1] and alpha[y - 1][x] and alpha[y + 1][x]):
                edge.append((x, y))
    for x, y in edge:
        o[x, y] = ol
    for x in range(half):  # 윗면과 옆면 사이
        o[x, q + (x * q) // half] = ol
        o[half + x, half - ((x + 1) * q) // half] = ol
    for y in range(half, half + H):  # 앞 세로 모서리
        o[half - 1, y] = ol
    out.save(a.out)
    print(f'{a.out}: {out.size}')


if __name__ == '__main__':
    main()
