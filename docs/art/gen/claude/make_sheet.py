"""Tavern keeper sprite sheet: 7 cols x 4 rows of 32x48 cells.
Rows: front, back, left, right. Cols: idle1, idle2, walk1-4, sit.
Run: python make_sheet.py  ->  tavern_keeper.png (+ preview_6x.png)
"""
import os
from PIL import Image

CW, CH, COLS, ROWS = 32, 48, 7, 4
HERE = os.path.dirname(os.path.abspath(__file__))

def hexc(h):
    return (int(h[1:3], 16), int(h[3:5], 16), int(h[5:7], 16), 255)

# 15-colour palette (+ transparent = 16)
OUT = hexc("#2a1a16")
SKIN, SKIN_S = hexc("#f2c39b"), hexc("#c98868")
HAIR, HAIR_S = hexc("#8a5a30"), hexc("#5c381c")
SHIRT, SHIRT_S = hexc("#4f86c6"), hexc("#30598f")
APRON, APRON_S = hexc("#a0683a"), hexc("#704426")
PANTS, PANTS_S = hexc("#454257"), hexc("#2e2b3c")
BOOT = hexc("#5a3824")
BUCKLE = hexc("#e0b860")
BLUSH = hexc("#e8957e")
WHITE = hexc("#fff4e2")

# ---------------------------------------------------------------- masks
def rect(x0, y0, x1, y1):
    return {(x, y) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1)}

def ellipse(cx, cy, rx, ry):
    s = set()
    for y in range(int(cy - ry) - 1, int(cy + ry) + 2):
        for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
            if ((x + .5 - cx) / rx) ** 2 + ((y + .5 - cy) / ry) ** 2 <= 1:
                s.add((x, y))
    return s

def limb(x_top, y_top, x_bot, y_bot, w):
    """Slanted rectangle: rows from y_top to y_bot, left edge interpolated."""
    s = set()
    n = max(1, y_bot - y_top)
    for y in range(y_top, y_bot + 1):
        xl = round(x_top + (x_bot - x_top) * (y - y_top) / n)
        s |= {(x, y) for x in range(xl, xl + w)}
    return s

def shift(m, dx, dy):
    return {(x + dx, y + dy) for x, y in m}

def mirror(m, on):
    """Mirror around the cell centre line (x=16) when facing left."""
    return {(31 - x, y) for x, y in m} if on else m

# ---------------------------------------------------------------- canvas
class Cell:
    def __init__(self):
        self.px = {}

    def part(self, mask, base, shade, sx=2, sy=2, outline=True):
        """Draw outline ring (4-neighbour) then fill; shade bottom-right
        (light from top-left) where (x+sx, y+sy) leaves the mask."""
        if outline:
            for x, y in mask:
                for nx, ny in ((x+1, y), (x-1, y), (x, y+1), (x, y-1)):
                    if (nx, ny) not in mask:
                        self.px[(nx, ny)] = OUT
        for x, y in mask:
            sh = shade is not None and (
                (x + sx, y) not in mask or (x, y + sy) not in mask)
            self.px[(x, y)] = shade if sh else base

    def dot(self, pts, c):
        for p in pts:
            self.px[p] = c

    def blit(self, img, ox, oy):
        for (x, y), c in self.px.items():
            if 0 <= x < CW and 0 <= y < CH:
                img.putpixel((ox + x, oy + y), c)

# ---------------------------------------------------------------- head
HEAD_CY = 20.5
def head_mask(b):
    return ellipse(16, HEAD_CY + b, 10, 9)          # x 6..25, y 12..29

SPIKES = [(9, 12), (11, 11), (12, 11), (15, 11), (16, 10), (19, 11), (20, 11), (22, 12)]

def draw_head(c, view, b, d=1):
    head = head_mask(b)
    spikes = {(x, y + b) for x, y in SPIKES}
    if view == "back":
        hair = head | spikes
        c.part(hair, HAIR, HAIR_S, 3, 2)
        # a few strands of shade so the back reads as hair, not a ball
        c.dot([(11, 15 + b), (12, 16 + b), (16, 14 + b), (17, 15 + b),
               (20, 16 + b), (13, 21 + b), (18, 22 + b)], HAIR_S)
        return
    if view == "front":
        c.part(head, SKIN, SKIN_S, 3, 2)
        fringe = [1, 2, 0, 1, 3, 1, 0, 2, 1, 0, 2, 1, 3, 0, 1, 2, 0, 1, 2, 1]
        hair = set()
        for (x, y) in head:
            j = fringe[(x - 6) % len(fringe)]
            side = x <= 7 or x >= 24
            if y <= 16 + b + j or (side and y <= 23 + b):
                hair.add((x, y))
        hair |= spikes
        c.part(hair, HAIR, HAIR_S, 3, 2)
        # eyes (2 px tall, with a tiny catch-light) / blush / mouth
        ey = 21 + b
        for ex in (11, 19):
            c.dot([(ex, ey), (ex, ey + 1), (ex + 1, ey + 1)], OUT)
            c.dot([(ex + 1, ey)], WHITE)
        c.dot([(9, ey + 3), (22, ey + 3)], BLUSH)
        c.dot([(15, ey + 4), (16, ey + 4)], SKIN_S)
        return
    # ---- side profile, built facing right then mirrored for left
    face = set(head)
    face |= {(26, 23 + b)}                           # nose bump
    c.part(mirror(face, d < 0), SKIN, SKIN_S, 3, 2)
    fr = [2, 3, 1, 2, 0]
    hair = set()
    for (x, y) in head:
        if x <= 13:                                   # back of the skull
            if y <= 27 + b - max(0, x - 10):
                hair.add((x, y))
        elif x <= 15 and y <= 20 + b:
            hair.add((x, y))
        elif y <= 16 + b + fr[(x - 16) % len(fr)] - (1 if x >= 24 else 0):
            hair.add((x, y))
    hair |= spikes | {(5, 18 + b), (5, 21 + b), (6, 26 + b)}  # messy tufts
    c.part(mirror(hair, d < 0), HAIR, HAIR_S, 3, 2)
    # ear sits on the face just in front of the hairline; outline only
    # toward the hair, the face side blends back into skin
    ear = rect(14, 22 + b, 15, 24 + b)
    c.part(mirror(ear, d < 0), SKIN, None)
    c.dot(mirror({(16, 22 + b), (16, 23 + b), (16, 24 + b)}, d < 0), SKIN)
    c.dot(mirror({(14, 25 + b), (15, 25 + b), (15, 23 + b)}, d < 0), SKIN_S)
    ey = 21 + b
    c.dot(mirror({(21, ey), (21, ey + 1), (22, ey + 1)}, d < 0), OUT)
    c.dot(mirror({(22, ey)}, d < 0), WHITE)
    c.dot(mirror({(19, ey + 3)}, d < 0), BLUSH)
    c.dot(mirror({(24, ey + 5)}, d < 0), SKIN_S)

# ---------------------------------------------------------------- bodies
def front_back(view, b, lift=(0, 0), arm=(0, 0), sit=False):
    """Front or back view. lift: foot raise per leg, arm: hand dy per arm."""
    c = Cell()
    # legs
    for i, lx in enumerate((11, 17)):
        if sit:
            lx += -1 if i == 0 else 1
        fy = 46 - lift[i]
        if view == "back" and sit:
            # legs point away; only the boots peek out below the seat
            c.part(rect(lx - (1 if i == 0 else 0), 43, lx + 3 + (0 if i == 0 else 1), 46), BOOT, None)
            continue
        c.part(rect(lx, 37 + b, lx + 3, fy - 2), PANTS, PANTS_S, 2, 9)
        if sit and view == "front":   # knees come toward the viewer
            c.part(rect(lx, 38 + b, lx + 3, 40 + b), PANTS, PANTS_S, 2, 2)
        bx0, bx1 = (lx - 1, lx + 3) if i == 0 else (lx, lx + 4)
        c.part(rect(bx0, fy - 2, bx1, fy), BOOT, None)
    # torso
    torso = rect(10, 29 + b, 21, 38 + b) - {(10, 29 + b), (21, 29 + b)}
    c.part(torso, SHIRT, SHIRT_S, 3, 2)
    if view == "front":
        apron = rect(12, 31 + b, 19, 33 + b) | rect(11, 34 + b, 20, 41 + b)
        apron -= {(11, 41 + b), (20, 41 + b)}
        c.part(apron, APRON, APRON_S, 2, 2)
        c.dot([(x, 34 + b) for x in range(11, 21)], APRON_S)        # waist tie
        c.dot([(12, 31 + b), (19, 31 + b)], BUCKLE)                 # strap studs
        c.dot([(x, 37 + b) for x in range(13, 17)], APRON_S)        # pocket
        c.dot([(12, 30 + b), (19, 30 + b)], APRON)                  # straps
    else:
        straps = {(11 + i, 30 + b + i) for i in range(5)} | {(20 - i, 30 + b + i) for i in range(5)}
        c.dot(straps, APRON)
        c.dot([(x, 35 + b) for x in range(10, 22)], APRON)
        c.part(rect(14, 35 + b, 17, 36 + b), APRON, APRON_S, 1, 9)  # bow knot
        c.dot([(15, 37 + b), (16, 38 + b), (14, 38 + b)], APRON_S)  # tie tails
    # arms: rolled sleeve then bare forearm
    for i, ax in enumerate((7, 22)):
        t = 29 + b + arm[i]
        if sit:
            t += 1
        sleeve = rect(ax, t, ax + 2, t + 3)
        c.part(sleeve, SHIRT, SHIRT_S, 2, 9)
        cuff = rect(ax - (1 if i == 0 else 0), t + 4, ax + 2 + (1 if i == 1 else 0), t + 4)
        c.part(cuff, SHIRT, None)
        fore = rect(ax, t + 5, ax + 2, t + 8 - (1 if sit else 0))
        c.part(fore, SKIN, SKIN_S, 2, 9)
    draw_head(c, view, b)
    return c

def side(d, b, near=0, far=0, near_lift=0, far_lift=0, swing=0, sit=False):
    """Profile facing right (d=1) or left (d=-1). near/far: foot x offsets."""
    c = Cell()
    M = lambda m: mirror(m, d < 0)
    hip = 37 + b
    def leg(off, lift, shade_all):
        base, shd = (PANTS_S, PANTS_S) if shade_all else (PANTS, PANTS_S)
        if sit:
            thigh = rect(14, hip, 21, hip + 3)
            shin = rect(19, hip + 3, 22, 43)
            c.part(M(thigh | shin), base, shd, 9, 2)
            c.part(M(rect(19, 44, 24, 46)), BOOT, None)
            return
        fx = 14 + off
        c.part(M(limb(14, hip, fx, 44 - lift, 4)), base, shd, 2, 9)
        c.part(M(rect(fx, 44 - lift, fx + 5, 46 - lift)), BOOT, None)
    leg(far, far_lift, True)
    # far arm (behind torso, only shows when swung)
    t = 30 + b
    c.part(M(limb(15, t, 15 - swing, t + 7, 3)), SHIRT_S, None)
    leg(near, near_lift, False)
    torso = rect(12, 29 + b, 20, 38 + b) - {(12, 29 + b), (20, 29 + b)}
    c.part(M(torso), SHIRT, SHIRT_S, 3, 2)
    apron = rect(18, 31 + b, 21, 41 + b) - {(21, 41 + b)}
    if sit:
        apron = rect(18, 31 + b, 21, 37 + b) | rect(18, 38 + b, 24, 39 + b)
    c.part(M(apron), APRON, APRON_S, 2, 2)
    c.dot(M({(x, 34 + b) for x in range(12, 18)}), APRON)           # waist string
    c.part(M(rect(10, 34 + b, 11, 35 + b)), APRON, APRON_S, 9, 1)   # bow at back
    c.dot(M({(17, 30 + b), (17, 31 + b), (18, 32 + b)}), APRON)     # strap
    # near arm: sleeve + cuff + forearm, swinging
    hx = 15 + (3 if sit else swing)
    sleeve = limb(15, t - 1, 15 + (hx - 15) // 2, t + 2, 3)
    c.part(M(sleeve), SHIRT, SHIRT_S, 2, 9)
    mx = 15 + (hx - 15) // 2
    c.part(M(rect(mx - (1 if d > 0 else 0), t + 3, mx + 2 + (0 if d > 0 else 1), t + 3)), SHIRT, None)
    c.part(M(limb(mx, t + 4, hx, t + 7, 3)), SKIN, SKIN_S, 2, 9)
    draw_head(c, "side", b, d)
    return c

# ---------------------------------------------------------------- frames
def row_front(view):
    return [
        front_back(view, 0),
        front_back(view, 1),
        front_back(view, 0, lift=(2, 0), arm=(1, -1)),
        front_back(view, -1, lift=(0, 0)),
        front_back(view, 0, lift=(0, 2), arm=(-1, 1)),
        front_back(view, -1, lift=(0, 0)),
        front_back(view, 2, sit=True),
    ]

def row_side(d):
    return [
        side(d, 0),
        side(d, 1),
        side(d, 0, near=4, far=-4, swing=-3),
        side(d, -1, near=0, far=1, far_lift=2, swing=0),
        side(d, 0, near=-4, far=4, swing=3),
        side(d, -1, near=1, far=0, near_lift=2, swing=0),
        side(d, 2, sit=True),
    ]

def main():
    img = Image.new("RGBA", (CW * COLS, CH * ROWS), (0, 0, 0, 0))
    rows = [row_front("front"), row_front("back"), row_side(-1), row_side(1)]
    for r, cells in enumerate(rows):
        for col, cell in enumerate(cells):
            cell.blit(img, col * CW, r * CH)
    out = os.path.join(HERE, "tavern_keeper.png")
    img.save(out)
    prev = Image.new("RGBA", img.size, (200, 190, 170, 255))
    prev.alpha_composite(img)
    prev.resize((img.width * 6, img.height * 6), Image.NEAREST).save(
        os.path.join(HERE, "preview_6x.png"))
    print("saved", out, img.size, "colours:", len(set(img.getdata())))

if __name__ == "__main__":
    main()
