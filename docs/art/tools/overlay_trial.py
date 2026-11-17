"""도구 겹치기 시험 (09 9.18.10 방법 B): 빈손 동사 시트 + 도구 각도 그림 + 기준점 표 → 겹친 미리보기.

사용:
  python overlay_trial.py 기준점.json 출력폴더

기준점 JSON:
{
  "sheet": "빈손 시트(정리본, 칸 32x48, 한 줄)",
  "cell": [32, 48],
  "tools": { "hammer": {"angles": ["경로0.png", ...], "grip": [[x, y], ...]} },
  "skin": "9A8F4C", "skinTol": 45,                                    # 주먹을 손잡이 위로 다시 그릴 피부색 (없으면 안 그림)
  "frames": [ {"hand": [x, y], "angle": 0, "behind": false}, ... ],   # 칸마다 손(칸 안 좌표)과 도구 각도 번호
  "plays": { "swing": [0, 1, 2], "thrust": [3, 4, 5], "kneel": [6, 7] },
  "uses": [ ["swing", "hammer"], ["swing", "hoe"], ["thrust", "spear"] ]
}

- 도구 그림의 grip 칸(쥐는 점)이 칸의 hand에 오도록 놓는다. 칸 밖으로 나가도 되게 칸을 사방 24px 넓혀 그린다.
- behind가 참이면 도구를 몸 뒤에 그린다(몸 위에 몸을 다시 덮는다).
- 출력: uses마다 4배 줄 그림(png)과 움직이는 그림(gif), 전체를 모은 비교판.
"""
import json
import os
import sys
from PIL import Image

PAD = 24


def frame(sheet, i, cw, ch):
    return sheet.crop((i * cw, 0, (i + 1) * cw, ch))


def fist_mask(body, hand, skin, tol, radius=4):
    """쥔 주먹: 손 기준점 둘레 radius 안의 피부색 픽셀. 도구 위에 다시 그려 손이 손잡이를 감싸게 한다."""
    m = Image.new('L', body.size, 0)
    px, mp = body.load(), m.load()
    sr, sg, sb = skin
    for y in range(max(0, hand[1] - radius), min(body.height, hand[1] + radius + 1)):
        for x in range(max(0, hand[0] - radius), min(body.width, hand[0] + radius + 1)):
            r, g, b, a = px[x, y]
            if a and (r - sr) ** 2 + (g - sg) ** 2 + (b - sb) ** 2 <= tol * tol:
                mp[x, y] = 255
    return m


def compose(body, tool_img, grip, hand, behind, skin=None, tol=45):
    w, h = body.width + PAD * 2, body.height + PAD * 2
    out = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    at = (PAD + hand[0] - grip[0], PAD + hand[1] - grip[1])
    if behind:
        out.alpha_composite(tool_img, at)
        out.alpha_composite(body, (PAD, PAD))
    else:
        out.alpha_composite(body, (PAD, PAD))
        out.alpha_composite(tool_img, at)
        if skin:  # 주먹을 손잡이 위로
            fist = Image.new('RGBA', body.size, (0, 0, 0, 0))
            fist.paste(body, (0, 0), fist_mask(body, hand, skin, tol))
            out.alpha_composite(fist, (PAD, PAD))
    return out


def main():
    cfg_path, out_dir = sys.argv[1], sys.argv[2]
    base = os.path.dirname(cfg_path)
    cfg = json.load(open(cfg_path, encoding='utf-8'))
    os.makedirs(out_dir, exist_ok=True)
    cw, ch = cfg['cell']
    sheet = Image.open(os.path.join(base, cfg['sheet'])).convert('RGBA')
    tools = {}
    for name, t in cfg['tools'].items():
        tools[name] = ([Image.open(os.path.join(base, p)).convert('RGBA') for p in t['angles']], t['grip'])
    rows = []
    for play, tool in cfg['uses']:
        imgs, grips = tools[tool]
        cells = []
        for i in cfg['plays'][play]:
            f = cfg['frames'][i]
            a = f['angle']
            skin = tuple(int(cfg['skin'][k:k + 2], 16) for k in (0, 2, 4)) if cfg.get('skin') else None
            cells.append(compose(frame(sheet, i, cw, ch), imgs[a], grips[a], f['hand'], f.get('behind', False), skin, cfg.get('skinTol', 45)))
        strip = Image.new('RGBA', (sum(c.width for c in cells), cells[0].height), (70, 80, 60, 255))
        x = 0
        for c in cells:
            strip.alpha_composite(c, (x, 0))
            x += c.width
        big = strip.resize((strip.width * 4, strip.height * 4), Image.NEAREST)
        big.save(os.path.join(out_dir, f'{play}_{tool}.png'))
        frames = []
        for c in cells:
            bg = Image.new('RGBA', c.size, (70, 80, 60, 255))
            bg.alpha_composite(c)
            frames.append(bg.resize((c.width * 4, c.height * 4), Image.NEAREST).convert('P'))
        frames[0].save(os.path.join(out_dir, f'{play}_{tool}.gif'), save_all=True, append_images=frames[1:], duration=250, loop=0)
        rows.append(big)
    board = Image.new('RGBA', (max(r.width for r in rows), sum(r.height for r in rows)), (70, 80, 60, 255))
    y = 0
    for r in rows:
        board.alpha_composite(r, (0, y))
        y += r.height
    board.save(os.path.join(out_dir, 'board.png'))
    print('ok', [f'{p}_{t}' for p, t in cfg['uses']])


if __name__ == '__main__':
    main()
