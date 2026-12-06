"""후처리 결과 확인판: 전신을 짙은 바탕 위에 키 그대로 나란히, 얼굴을 한 줄로. 사용: portrait_check.py <out> <sheet.jpg> [old_dir]"""
import sys, os
from PIL import Image, ImageDraw

OUT, SHEET = sys.argv[1], sys.argv[2]
OLD = sys.argv[3] if len(sys.argv) > 3 else None
ids = ['mira', 'oswald', 'garon', 'bron', 'riel', 'thor', 'hanel', 'albert', 'pia', 'cedric', 'gruk', 'ella', 'ian', 'naru']
fh = 600
fw = 400
rows = [('new', OUT)] + ([('old', OLD)] if OLD else [])
sheet = Image.new('RGB', (len(ids) // 2 * fw, len(rows) * 2 * (fh + 150)), (58, 66, 60))
d = ImageDraw.Draw(sheet)
for r, (tag, src) in enumerate(rows):
    for k, cid in enumerate(ids):
        col, half = k % 7, k // 7
        x = col * fw
        y = (half * len(rows) + r) * (fh + 150)
        full = Image.open(os.path.join(src, cid + '_full.png')).convert('RGBA')
        full = full.resize((round(full.width * fh / full.height), fh), Image.LANCZOS)
        sheet.paste(full, (x + (fw - full.width) // 2, y), full)
        face = Image.open(os.path.join(src, cid + '_calm.png')).convert('RGBA').resize((140, 140), Image.LANCZOS)
        sheet.paste(face, (x + 6, y + fh + 4), face)
        d.text((x + 156, y + fh + 60), '%s (%s)' % (cid, tag), fill='white')
sheet.save(SHEET, quality=88)
print(sheet.size)
