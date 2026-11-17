"""도구 각도 시트 → 도구 그림 + 쥐는 점 (09 9.18.10 방법 B 시험).

사용: python slice_tools.py 원본.png 출력폴더 이름:길이px,... [--grip 0.2]
- 원본은 줄 = 도구, 칸 = 각도(0 위, 1 오른쪽, 2 오른쪽 아래 45도). 칸을 3×N으로 고르게 나눈다.
- 도구마다 각도 0의 세로 길이를 '길이px'로 맞추는 배율을 세 각도에 똑같이 쓴다. 알파는 0/255.
- 쥐는 점: 손잡이 끝에서 길이의 --grip 비율만큼 머리 쪽으로 들어간 점(각도 0은 아래 끝, 1은 왼쪽 끝, 2는 왼쪽 위 끝).
- 결과: 이름_a0.png … 와 grips.json {이름: [[x, y], …]}.
"""
import json, os, sys
from PIL import Image

src, out = sys.argv[1], sys.argv[2]
specs = [(s.split(':')[0], int(s.split(':')[1])) for s in sys.argv[3].split(',')]
grip_k = float(sys.argv[sys.argv.index('--grip') + 1]) if '--grip' in sys.argv else 0.2
os.makedirs(out, exist_ok=True)
im = Image.open(src).convert('RGBA')
W, H = im.size
rows, cols = len(specs), 3
grips = {}
for r, (name, length) in enumerate(specs):
    cells = []
    for c in range(cols):
        cell = im.crop((c * W // cols, r * H // rows, (c + 1) * W // cols, (r + 1) * H // rows))
        a = cell.split()[3].point(lambda v: 255 if v >= 200 else 0)
        cells.append(cell.crop(a.getbbox()))
    k = length / cells[0].height
    gl = []
    for c, cell in enumerate(cells):
        s = cell.resize((max(1, round(cell.width * k)), max(1, round(cell.height * k))), Image.BOX)
        s.putalpha(s.split()[3].point(lambda v: 255 if v > 110 else 0))
        s.save(os.path.join(out, f'{name}_a{c}.png'))
        px = s.load(); w, h = s.size
        opaque = [(x, y) for y in range(h) for x in range(w) if px[x, y][3]]
        L = length * grip_k
        if c == 0:
            ys = [y for x, y in opaque]; yb = max(ys); xs = [x for x, y in opaque if y >= yb - 1]
            g = (round(sum(xs) / len(xs)), round(yb - L))
        elif c == 1:
            xl = min(x for x, y in opaque); ys = [y for x, y in opaque if x <= xl + 1]
            g = (round(xl + L), round(sum(ys) / len(ys)))
        else:
            ex, ey = min(opaque, key=lambda p: p[0] + p[1])
            g = (round(ex + L * 0.707), round(ey + L * 0.707))
        gl.append(list(g))
        print(name, c, s.size, 'grip', g)
    grips[name] = gl
json.dump(grips, open(os.path.join(out, 'grips.json'), 'w'), indent=1)
