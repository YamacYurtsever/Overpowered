# McGregor's tiger form icons, drawn in code (24x24).
# Usage: python3 mcgregor_tiger.py <Art dir> [preview.png]
#   writes <Art dir>/Icons/McGregor-Special.png (the tiger's face), McGregor-Tiger-Primary.png (claws), McGregor-Tiger-Secondary.png (the pounce)
import sys, os, math
from PIL import Image

OUT = sys.argv[1]
PREVIEW = sys.argv[2] if len(sys.argv) > 2 else None

OL = (24, 14, 14)
OR, ORL, ORD = (240, 142, 40), (255, 182, 86), (196, 98, 22)       # orange: body, light, deep
ST = (58, 28, 18)                                                   # stripes
CR, CRD = (252, 244, 224), (222, 206, 178)                          # cream and its shade
PK, EG, EP = (236, 124, 146), (150, 214, 70), (20, 12, 12)          # nose, green eyes, pupils
YEL, YELD, WH = (255, 232, 140), (232, 164, 60), (255, 255, 255)

def put(im, x, y, c):
    if 0 <= x < im.width and 0 <= y < im.height: im.putpixel((x, y), c + (255,))

def ell_at(cx, cy, rx, ry):
    return {(x, y) for y in range(int(cy - ry) - 2, int(cy + ry) + 3) for x in range(int(cx - rx) - 2, int(cx + rx) + 3)
            if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1}

def disc(cx, cy, r): return ell_at(cx, cy, r, r)

def seg(p0, p1, r0, r1):
    n = max(1, int(max(abs(p1[0] - p0[0]), abs(p1[1] - p0[1])) * 2))
    cells = set()
    for i in range(n + 1):
        k = i / n
        cells |= disc(p0[0] + (p1[0] - p0[0]) * k, p0[1] + (p1[1] - p0[1]) * k, r0 + (r1 - r0) * k)
    return cells

def paint(im, cells, fill, outline=OL):
    for (x, y) in cells:
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if (nx, ny) not in cells: put(im, nx, ny, outline)
    for (x, y) in cells: put(im, x, y, fill(x, y))

def shaded(cells, base, light, deep):
    top, bot = {}, {}
    for (x, y) in cells:
        top[x] = min(top.get(x, 99), y); bot[x] = max(bot.get(x, -1), y)
    def f(x, y):
        if y - top[x] <= 1: return light
        if bot[x] - y <= 1: return deep
        return base
    return f

def burst(im, cx, cy, r0, r1):
    for i in range(8):
        a = i * math.pi / 4
        for rr in range(r0, r1):
            put(im, int(round(cx + math.cos(a) * rr)), int(round(cy + math.sin(a) * rr)), YEL if rr < r1 - 1 else YELD)

def icon_face():
    """The tiger's face, looking straight at us."""
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    for cx in (5.0, 19.0):                                                   # ears
        ear = ell_at(cx, 4.6, 3.0, 3.0)
        paint(im, ear, lambda x, y: OR)
        for (x, y) in ell_at(cx, 5.2, 1.4, 1.5): put(im, x, y, PK)
    head = ell_at(12, 12.4, 10.2, 8.8) | {(x, y) for x in (1, 2) for y in (14, 15, 16)} | {(x, y) for x in (21, 22) for y in (14, 15, 16)}   # cheek ruffs
    paint(im, head, shaded(head, OR, ORL, ORD))
    for (x, y) in ((11, 4), (12, 4), (11, 5), (12, 5), (12, 6), (8, 5), (8, 6), (7, 6), (15, 5), (16, 5), (16, 6)): put(im, x, y, ST)   # forehead stripes
    for y in (11, 14):                                                       # cheek stripes
        for x in (1, 2, 3): put(im, x, y, ST)
        for x in (20, 21, 22): put(im, x, y, ST)
    for (x, y) in ell_at(12, 16.8, 6.4, 4.2): put(im, x, y, CR)              # the cream muzzle
    for (x, y) in ell_at(12, 19.6, 4.0, 1.6): put(im, x, y, CRD)
    for ex in (6.8, 14.4):                                                   # green eyes with a slit pupil
        for (dx, dy) in ((0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1)): put(im, int(ex) + dx, 10 + dy, EG)
        put(im, int(ex) + 1, 10, EP); put(im, int(ex) + 1, 11, EP)
        put(im, int(ex), 9, ST); put(im, int(ex) + 1, 9, ST); put(im, int(ex) + 2, 9, ST)   # a brow
    for (x, y) in ((11, 14), (12, 14), (11, 15), (12, 15)): put(im, x, y, PK)  # the nose
    put(im, 11, 16, OL); put(im, 12, 16, OL)
    for x in (9, 10): put(im, x, 17, OL)                                      # the mouth, with two little fangs
    for x in (13, 14): put(im, x, 17, OL)
    put(im, 10, 18, WH); put(im, 13, 18, WH)
    for (x, y) in ((4, 15), (5, 16), (6, 16), (17, 16), (18, 16), (19, 15)): put(im, x, y, OL)   # whisker dots
    return im

def icon_primary():
    """The claws: three slashes with a glint, and a burst."""
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    burst(im, 20, 4, 1, 4)
    for ox in (0, 6, 12):
        n = 40
        outer, inner = set(), set()
        for i in range(n + 1):
            t = i / n
            x, y = 3 + ox + 9 * t * 0.9, 2 + 19 * t
            r = 0.7 + 1.9 * math.sin(math.pi * t)
            outer |= disc(x, y, r); inner |= disc(x, y, r * 0.45)
        paint(im, outer, lambda x, y: OR)
        for (x, y) in inner: put(im, x, y, CR)
    for (x, y) in ((7, 6), (13, 6), (19, 6)): put(im, x, y, WH)
    return im

def icon_secondary():
    """The pounce: the tiger stretched out in the air over a shockwave."""
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    for (x, y) in ell_at(12, 21, 10.8, 2.7): put(im, x, y, YELD)
    for (x, y) in ell_at(12, 20.6, 9.2, 1.7): put(im, x, y, YEL)
    tail = seg((5.5, 9.5), (2.5, 4.5), 1.3, 0.8) | disc(2.5, 4, 1.1)
    paint(im, tail, lambda x, y: ST if (x + y) % 3 == 0 else OR)
    far_legs = seg((7, 12), (2.5, 15), 1.5, 1.1) | seg((14, 12.5), (20, 15.5), 1.4, 1.1)
    paint(im, far_legs, lambda x, y: ORD)
    body = ell_at(11, 11, 7.6, 3.8)
    paint(im, body, shaded(body, OR, ORL, ORD))
    for (x, y) in ell_at(11.5, 13.2, 4.8, 1.4): put(im, x, y, CR)               # the pale belly
    for bx in (6, 9, 12, 15):
        for y in range(8, 11): put(im, bx, y, ST)                                 # stripes across the back
    near = seg((8, 13), (4, 16.5), 1.7, 1.2) | seg((14.5, 13), (20.5, 16.5), 1.6, 1.2)
    paint(im, near, lambda x, y: OR if y < 15 else ORL)
    head = ell_at(18.6, 8.6, 3.9, 3.5)
    paint(im, head, shaded(head, OR, ORL, ORD))
    for (cx, cy) in ((16.8, 5.2), (20.4, 5.4)): paint(im, disc(cx, cy, 1.4), lambda x, y: OR)       # ears
    for (x, y) in ell_at(21.4, 10.0, 2.2, 1.7): put(im, x, y, CR)               # the muzzle
    put(im, 22, 9, PK); put(im, 22, 10, PK)
    put(im, 19, 8, WH); put(im, 20, 8, EP)                                        # the eye
    for (x, y) in ((17, 6), (18, 6)): put(im, x, y, ST)
    return im

icons = {"McGregor-Special": icon_face(), "McGregor-Tiger-Primary": icon_primary(), "McGregor-Tiger-Secondary": icon_secondary()}
os.makedirs(f"{OUT}/Icons", exist_ok=True)
for name, im in icons.items(): im.save(f"{OUT}/Icons/{name}.png")

if PREVIEW:
    k = 12
    sheet = Image.new("RGBA", (3 * 26 * k, 26 * k), (60, 50, 70, 255))
    for i, im in enumerate(icons.values()): sheet.alpha_composite(im.resize((24 * k, 24 * k), Image.NEAREST), (i * 26 * k + k, k))
    sheet.save(PREVIEW)
