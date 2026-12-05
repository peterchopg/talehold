"""초상 v2 후처리: 배경 지우기 → 종족 키에 맞춰 720x1536에 놓기 → 얼굴 512x512 원형 자르기.
사용: portrait_process.py <raw> <out> [id ...]
"""
import sys, os
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

RAW, OUT = sys.argv[1], sys.argv[2]
ONLY = set(sys.argv[3:])
W, H = 720, 1536  # 폭을 좁혀 정보창에서 인물이 크게 보인다(가장 넓은 브론이 707px)
BASE = 1490          # 발이 닿는 줄
FULL = 1420          # scale 1.0인 인물의 키(px)

# id: (원본, 머리 수, 키 배율, 얼굴 덮어쓰기(cx, cy, side) 또는 None) — 얼굴 좌표는 원본 그림 기준
CFG = {
    # 키 배율은 완만하게: 정보창에 한 사람씩 뜨므로 작은 종족도 읽을 크기를 지킨다
    'mira':   ('mira', 7.2, 0.93, None),
    'oswald': ('oswald', 4.3, 0.80, None),
    'garon':  ('garon', 6.0, 1.00, None),
    'bron':   ('bron', 4.3, 0.81, None),
    'riel':   ('riel', 7.5, 0.97, None),
    'thor':   ('thor', 7.5, 0.98, None),
    'hanel':  ('hanel', 7.2, 0.93, None),
    'albert': ('albert', 7.5, 0.97, None),
    'pia':    ('pia', 5.0, 0.74, None),
    'cedric': ('cedric', 7.5, 0.97, None),
    'gruk':   ('gruk', 7.0, 0.99, None),
    'ella':   ('ella', 7.5, 0.95, None),
    'ian':    ('ian', 7.0, 0.92, None),
    'naru':   ('naru', 7.0, 1.00, None),
}
OVERRIDE = {}
ov = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'portrait_faces.txt')
if os.path.exists(ov):
    for line in open(ov, encoding='utf-8'):
        p = line.split()
        if len(p) == 4:
            OVERRIDE[p[0]] = tuple(int(x) for x in p[1:])


def cutout(im):
    a = np.asarray(im.convert('RGB')).astype(np.int16)
    h, w, _ = a.shape
    left = np.median(a[:, 2:14, :], axis=1)
    right = np.median(a[:, w - 14:w - 2, :], axis=1)
    t = np.linspace(0, 1, w)[None, :, None]
    bg = left[:, None, :] * (1 - t) + right[:, None, :] * t
    diff = np.abs(a - bg).max(axis=2)
    sat = a.max(axis=2) - a.min(axis=2)
    loose = (diff < 20) & (sat < 26)
    # 가장자리에서 이어진 배경
    m = Image.fromarray(np.where(loose, 255, 0).astype(np.uint8))
    pad = Image.new('L', (w + 2, h + 2), 255)
    pad.paste(m, (1, 1))
    ImageDraw.floodfill(pad, (0, 0), 128)
    outer = np.asarray(pad)[1:-1, 1:-1] == 128
    # 팔과 몸 사이처럼 갇힌 배경: 엄격한 기준 + 일정 크기 이상
    strict = (diff < 16) & (sat < 20) & ~outer
    sm = Image.fromarray(np.where(strict, 255, 0).astype(np.uint8)).filter(ImageFilter.MinFilter(5))
    seeds = np.argwhere(np.asarray(sm) == 255)
    work = Image.fromarray(np.where(loose & ~outer, 255, 0).astype(np.uint8))
    fresh = Image.new('L', work.size, 0)
    fresh.paste(work, (0, 0))
    work = fresh  # fromarray 그림은 채우기가 먹지 않는다
    inner = np.zeros((h, w), bool)
    tries = 0
    for y, x in seeds[::23]:
        if work.getpixel((int(x), int(y))) != 255:
            continue
        before = np.array(work) == 64
        ImageDraw.floodfill(work, (int(x), int(y)), 64)
        comp = (np.array(work) == 64) & ~before
        if comp.sum() >= 250:
            inner |= comp
        tries += 1
        if tries > 200:
            break
    bgmask = outer | inner
    alpha = Image.fromarray(np.where(bgmask, 0, 255).astype(np.uint8))
    # 가장자리를 한 픽셀 안으로 당기고 부드럽게
    alpha = alpha.filter(ImageFilter.MinFilter(3)).filter(ImageFilter.GaussianBlur(0.8))
    out = im.convert('RGBA')
    out.putalpha(alpha)
    return out, int(inner.sum())


def bbox(im):
    a = np.asarray(im)[:, :, 3] > 40
    ys = np.where(a.any(axis=1))[0]
    xs = np.where(a.any(axis=0))[0]
    return xs[0], ys[0], xs[-1] + 1, ys[-1] + 1


os.makedirs(OUT, exist_ok=True)
for cid, (src, heads, scale, _) in CFG.items():
    if ONLY and cid not in ONLY:
        continue
    im = Image.open(os.path.join(RAW, src + '.png'))
    cut, inner = cutout(im)
    x0, y0, x1, y1 = bbox(cut)
    fig_h = y1 - y0
    # 얼굴: 원본 좌표에서
    head = fig_h / heads
    if cid in OVERRIDE:
        cx, cy, side = OVERRIDE[cid]
    else:
        band = np.asarray(cut)[y0:int(y0 + head), :, 3] > 40
        cols = np.where(band.any(axis=0))[0]
        cx = int((cols[0] + cols[-1]) / 2)
        cy = int(y0 + head * 0.55)
        side = int(head * 1.55)
    # 얼굴은 배경 지운 그림에서 자르고, 원 안은 옅은 바탕색을 깐다
    half = side // 2
    box = (cx - half, cy - half, cx - half + side, cy - half + side)
    face = Image.new('RGBA', (side, side), (0, 0, 0, 0))
    face.paste(cut.crop(box), (0, 0))
    face = face.resize((512, 512), Image.LANCZOS)
    plate = face  # 바탕은 투명 (옛 얼굴 그림과 같은 규격)
    mask = Image.new('L', (512 * 4, 512 * 4), 0)
    ImageDraw.Draw(mask).ellipse((8, 8, 512 * 4 - 8, 512 * 4 - 8), fill=255)
    plate.putalpha(ImageChops.multiply(plate.getchannel('A'), mask.resize((512, 512), Image.LANCZOS)))
    plate.save(os.path.join(OUT, cid + '_calm.png'))
    # 전신: 키 배율에 맞춰 줄이고 발을 같은 줄에
    fig = cut.crop((x0, y0, x1, y1))
    k = FULL * scale / fig_h
    fig = fig.resize((max(1, round(fig.width * k)), max(1, round(fig.height * k))), Image.LANCZOS)
    canvas = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    canvas.alpha_composite(fig, ((W - fig.width) // 2, BASE - fig.height))
    canvas.save(os.path.join(OUT, cid + '_full.png'))
    print('%-7s src=%s fig=%dx%d inner=%d face=(%d,%d,%d) k=%.3f' % (cid, src, x1 - x0, fig_h, inner, cx, cy, side, k))
