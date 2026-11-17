"""손 기준점 후보 찾기 (09 9.18.10 방법 B 시험): 빈손 시트 칸마다 피부색 덩어리를 찾아 얼굴을 뺀 나머지를 손 후보로 낸다.

사용: python find_hands.py 시트.png 피부색hex [--cell 32x48] [--tol 40]
- 피부색에 가까운(RGB 거리 tol 안) 픽셀의 4방향 덩어리를 찾는다.
- 칸 기준 가장 큰 덩어리 중 위쪽(얼굴)을 빼고, 나머지 덩어리의 가운데를 손 후보로 낸다(오른쪽 = 카메라 쪽 손이 먼저).
- 결과는 사람이 미리보기에서 고친다.
"""
import argparse
from collections import deque
from PIL import Image

ap = argparse.ArgumentParser()
ap.add_argument('sheet'); ap.add_argument('skin'); ap.add_argument('--cell', default='32x48'); ap.add_argument('--tol', type=int, default=40)
a = ap.parse_args()
cw, ch = map(int, a.cell.split('x'))
sr, sg, sb = (int(a.skin[i:i + 2], 16) for i in (0, 2, 4))
im = Image.open(a.sheet).convert('RGBA')
for f in range(im.width // cw):
    cell = im.crop((f * cw, 0, (f + 1) * cw, ch)); px = cell.load()
    ok = [[False] * cw for _ in range(ch)]
    for y in range(ch):
        for x in range(cw):
            r, g, b, al = px[x, y]
            ok[y][x] = al > 0 and (r - sr) ** 2 + (g - sg) ** 2 + (b - sb) ** 2 <= a.tol ** 2
    seen = [[False] * cw for _ in range(ch)]; blobs = []
    for y in range(ch):
        for x in range(cw):
            if not ok[y][x] or seen[y][x]: continue
            q = deque([(x, y)]); seen[y][x] = True; pts = []
            while q:
                cx, cy = q.popleft(); pts.append((cx, cy))
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < cw and 0 <= ny < ch and ok[ny][nx] and not seen[ny][nx]:
                        seen[ny][nx] = True; q.append((nx, ny))
            if len(pts) >= 4: blobs.append(pts)
    blobs.sort(key=len, reverse=True)
    out = []
    for pts in blobs:
        mx = sum(p[0] for p in pts) / len(pts); my = sum(p[1] for p in pts) / len(pts)
        out.append((round(mx), round(my), len(pts)))
    print(f, out)
