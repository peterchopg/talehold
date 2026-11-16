# ChatGPT 이미지(큰 가짜 도트)를 7x4, 32x48 칸 시트로 맞춘다: 알파 투영의 빈 틈으로 줄·인물을 나눈다.
from PIL import Image
im = Image.open('raw.png').convert('RGBA')
W, H = im.size
a = im.split()[3].point(lambda v: 255 if v > 128 else 0)
ap = a.load()

def spans(values, min_gap, min_len):
    out, start, gap = [], None, 0
    for i, v in enumerate(values + [0] * (min_gap + 1)):
        if v:
            if start is None: start = i
            gap = 0
        elif start is not None:
            gap += 1
            if gap > min_gap:
                end = i - gap
                if end - start + 1 >= min_len: out.append((start, end))
                start, gap = None, 0
    return out

rowsum = [sum(1 for x in range(W) if ap[x, y]) for y in range(H)]
rows = spans([1 if v else 0 for v in rowsum], 6, 40)
crops = []
for (y0, y1) in rows:
    colsum = [sum(1 for y in range(y0, y1 + 1) if ap[x, y]) for x in range(W)]
    cols = spans([1 if v else 0 for v in colsum], 6, 30)
    for (x0, x1) in cols:
        crops.append(im.crop((x0, y0, x1 + 1, y1 + 1)))
print('rows', len(rows), 'sprites', len(crops))
hmax = max(cr.height for cr in crops)
k = 44 / hmax
sheet = Image.new('RGBA', (32 * 7, 48 * 4), (0, 0, 0, 0))
for i, cr in enumerate(crops[:28]):
    w, h = max(1, round(cr.width * k)), max(1, round(cr.height * k))
    small = cr.resize((w, h), Image.BOX)
    small.putalpha(small.split()[3].point(lambda v: 255 if v > 110 else 0))
    if w > 32: small = small.crop(((w - 32) // 2, 0, (w - 32) // 2 + 32, h))
    r, c = divmod(i, 7)
    sheet.alpha_composite(small, (c * 32 + (32 - small.width) // 2, r * 48 + 47 - h))
sheet.save('tavern_keeper.png')
print('max sprite px', hmax, 'scale', round(k, 3))
