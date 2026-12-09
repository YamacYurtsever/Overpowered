# Ada's look (M15), drawn in code: Ada herself (idle, running, calling), the brown toy poodle and the white and
# yellow labrador (idle, walk and bite frames each), a music note, and the dog skill icons.
# Usage: python3 ada_dogs.py <Art/Ada dir> [preview.png]
# Dogs are 20x16, facing right, built from shapes (tail, legs, body, head) that each get their own outline, so the
# head stands apart from the body; the animations move the shapes.
import sys, os
from PIL import Image

OUT = sys.argv[1]
PREVIEW = sys.argv[2] if len(sys.argv) > 2 else None
W, H = 24, 16

def put(im, x, y, c):
    if 0 <= x < im.width and 0 <= y < im.height: im.putpixel((x, y), c + (255,))

def cells_of(rows):
    return {(x, y) for y, r in enumerate(rows) for x, ch in enumerate(r) if ch == '#'}

def ell(w, h, k=1.0):
    return {(x, y) for y in range(h) for x in range(w)
            if ((x + 0.5 - w / 2) / (w / 2)) ** 2 + ((y + 0.5 - h / 2) / (h / 2)) ** 2 <= k}

def shift(cells, dx, dy): return {(x + dx, y + dy) for x, y in cells}

def part(im, cells, fill, outline, x0=0, y0=0):
    """A shape: its outline ring first (over whatever is below), then its fill."""
    cells = shift(cells, x0, y0)
    for (x, y) in cells:
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if (nx, ny) not in cells: put(im, nx, ny, outline)
    for (x, y) in cells: put(im, x, y, fill(x - x0, y - y0))

def stamp(im, rows, pal, x0, y0):
    for y, r in enumerate(rows):
        for x, ch in enumerate(r):
            if ch not in '. ': put(im, x0 + x, y0 + y, pal[ch])

# ================= the poodle: a big round curly head, a little curly body, a pompom tail, fluffy cuffs =================
PO = (52, 28, 16)
PB, PL, PD, PM = (158, 98, 54), (206, 146, 90), (128, 76, 38), (190, 134, 86)
EYE, WHITE, NOSE, BLUSH, MOUTH, TONGUE = (20, 12, 10), (255, 255, 255), (24, 14, 12), (240, 146, 136), (110, 26, 34), (238, 110, 124)
CURL = ["BLLB",   # little rings: light on top-left, dark under-right, so the fur reads curly
        "LBBD",
        "LBBD",
        "BDDB"]
def curly(dark=False, light=False):
    pal = {'B': PB, 'L': PL, 'D': PD}
    if dark: pal = {'B': PD, 'L': PB, 'D': (100, 56, 26)}
    if light: pal = {'B': PL, 'L': (230, 176, 116), 'D': PB}  # the head and tail: lighter and fluffier than the body
    def f(x, y):
        o = 2 if (y // 4) % 2 else 0
        return pal[CURL[y % 4][(x + o) % 4]]
    return f

P_HEAD = ell(9, 8, 1.1) | {(2, -1), (3, -1), (5, -1), (6, -1)}   # round and puffy, with a topknot
P_EAR = ell(3, 5)
P_BODY = ell(9, 5, 1.1)
P_TAIL = ell(4, 4, 1.2)

def leg(lean, w=2, cuff=False):
    """A leg 3 rows tall; lean swings the foot that many pixels (the knee goes half as far, so it stays joined)."""
    mid = int(lean / 2) if abs(lean) > 1 else lean
    c = set()
    for dy, dx in ((0, 0), (1, mid), (2, lean)):
        for x in range(w): c.add((dx + x, dy))
    if cuff and w == 2: c |= {(lean - 1, 2), (lean + 2, 2)}
    return c

def poodle(tail=0, bob=0, hx=0, hy=0, back=0, front=0, mouth=0, bx=2, letter=None):
    """mouth: 0 closed, 1 open (bite). letter: the name tag on its collar (M, A, R or S)."""
    im = Image.new("RGBA", (W, PH), (0, 0, 0, 0))
    # tail pompom (up = wagged), legs, body
    part(im, P_TAIL, curly(light=True), PO, 1 + bx, 4 + bob - tail)
    for x0, lean in ((4 + bx, back), (9 + bx, front)):
        cells = leg(lean, cuff=True)
        part(im, cells, lambda x, y: PL if y == 2 else PD, PO, x0, 11)
    part(im, P_BODY, curly(), PO, 3 + bx, 7 + bob)
    # the head, with a short round snout as part of it (one outline): lighter tan, the nose on its tip
    hx0, hy0 = 7 + bx + hx, 2 + bob + hy
    snout = {(8, 4), (8, 5), (9, 4), (9, 5), (10, 4)}
    if mouth: snout = {(8, 3), (9, 3), (10, 3), (11, 3), (8, 4), (9, 4), (10, 4), (8, 7), (9, 7), (10, 7), (11, 7)}  # jaws wide apart
    curls = curly(light=True)
    part(im, P_HEAD | snout, lambda x, y: PM if (x, y) in snout or (x >= 7 and 3 <= y <= 6 and (x, y) in P_HEAD and x == 8) else curls(x, y), PO, hx0, hy0)
    if mouth:  # the open mouth between the jaws: dark red, teeth top and bottom, the tongue at the back
        for x in (8, 9, 10, 11):
            for y in (5, 6): put(im, hx0 + x, hy0 + y, MOUTH)
        for x in (9, 11): put(im, hx0 + x, hy0 + 5, WHITE)
        for x in (8, 10): put(im, hx0 + x, hy0 + 6, WHITE)
        put(im, hx0 + 9, hy0 + 6, TONGUE)
        put(im, hx0 + 11, hy0 + 3, NOSE); put(im, hx0 + 11, hy0 + 4, NOSE)
    else:
        put(im, hx0 + 10, hy0 + 4, NOSE)
    for (x, y) in P_EAR: put(im, hx0 + 1 + x, hy0 + 3 + y, curly()(x, y))  # the ear: body-brown curls, no outline
    # a big shiny eye and a blush
    put(im, hx0 + 5, hy0 + 2, WHITE); put(im, hx0 + 6, hy0 + 2, EYE)
    put(im, hx0 + 5, hy0 + 3, EYE); put(im, hx0 + 6, hy0 + 3, EYE)
    put(im, hx0 + 6, hy0 + 5, BLUSH)
    if letter:
        # a collar under its chin, in this poodle's own color, with a tag hanging from it
        part(im, {(x, 0) for x in range(6)}, lambda x, y: COLLARS[letter], PO, hx0 + 1, hy0 + 7)
        im.tag_at = (hx0 + 4.0, hy0 + 7.5)   # the middle of the collar: where the name tag (its own sprite) sits, in pixels
    return im

PH = 18  # poodle frames are two pixels taller, for the name tag
COLLARS = {'M': (236, 92, 150), 'A': (70, 150, 236), 'R': (80, 190, 96), 'S': (160, 100, 220)}
TAG = (255, 222, 96)
LETTERS = {'M': ["##.##", "#.#.#", "#...#"],
           'A': ["###", "#.#", "###", "#.#"],
           'R': ["###", "#.#", "##.", "#.#"],
           'S': ["###", "#..", "..#", "###"]}
NAMES = "MARS"

# ================= the labrador: cream and yellow, a big round head, floppy ears, tongue out, thick tail =================
LO = (70, 48, 28)
LY, LW, LS, LE = (240, 210, 140), (252, 242, 214), (214, 172, 104), (212, 156, 82)

L_HEAD = ell(8, 7, 1.05)
L_MUZZLE = {(x, y) for x in range(4) for y in range(3)} - {(3, 0)}
L_EAR = ell(3, 4)
L_BODY = ell(12, 5, 1.15)

def lab(tail=0, bob=0, hx=0, hy=0, back=0, front=0, mouth=0, pant=0, bx=2):
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    # a thick tail, raised when wagging
    tcells = {(0, 2), (1, 2), (1, 1), (2, 1), (2, 0)} if tail else {(0, 1), (1, 1), (1, 2), (2, 2), (2, 1)}
    part(im, tcells, lambda x, y: LY, LO, 0 + bx, 5 + bob)
    for x0, lean in ((3 + bx, back), (10 + bx, front)):
        part(im, leg(lean, w=3), lambda x, y: LW if y == 2 else LY, LO, x0, 11)
    part(im, L_BODY, lambda x, y: LS if y >= 4 else (LW if 2 <= x <= 7 and y >= 2 else LY), LO, 2 + bx, 7 + bob)
    hx0, hy0 = 10 + bx + hx, 1 + bob + hy
    mz = L_MUZZLE if not mouth else shift(L_MUZZLE, 0, -1)
    part(im, mz, lambda x, y: LW, LO, hx0 + 6, hy0 + 3)
    if mouth:
        part(im, {(0, 0), (1, 0), (2, 0)}, lambda x, y: LW, LO, hx0 + 6, hy0 + 6)
        for x in (6, 7, 8, 9): put(im, hx0 + x, hy0 + 5, MOUTH)
        put(im, hx0 + 7, hy0 + 5, TONGUE); put(im, hx0 + 8, hy0 + 5, TONGUE)
    put(im, hx0 + 10, hy0 + 3 - (1 if mouth else 0), NOSE); put(im, hx0 + 10, hy0 + 4 - (1 if mouth else 0), NOSE)
    if not mouth:  # the tongue out, hanging lower while panting
        for i in range(1 + pant): put(im, hx0 + 7, hy0 + 6 + i, TONGUE)
        put(im, hx0 + 7, hy0 + 7 + pant, LO)
    part(im, L_HEAD, lambda x, y: LY, LO, hx0, hy0)
    part(im, L_EAR, lambda x, y: LE, LO, hx0 + 0, hy0 + 3)
    put(im, hx0 + 5, hy0 + 2, WHITE); put(im, hx0 + 6, hy0 + 2, EYE)
    put(im, hx0 + 5, hy0 + 3, EYE); put(im, hx0 + 6, hy0 + 3, EYE)
    put(im, hx0 + 5, hy0 + 5, BLUSH)
    return im

# ================= the frames =================
def dog_frames(make, lunge=3, **pant):
    idle = [make(), make(tail=1), make(bob=1, **pant), make(tail=1, bob=1, **pant)]
    # a gallop: stretched out in the air, landing, legs gathered under it, pushing off
    walk = [make(tail=1, bob=-1, back=-2, front=2), make(tail=0, bob=0, back=-1, front=1),
            make(tail=1, bob=1, back=1, front=-1), make(tail=0, bob=0, back=0, front=0)]
    bite = [make(tail=1, hx=-1, hy=1, bob=1, back=-1, front=-1),   # crouch
            make(hx=1, mouth=1, back=-1, front=1, bx=lunge),       # lunge, mouth open
            make(tail=1, hx=1, **pant)]                            # snap shut
    return idle, walk, bite

poodles = {L: dog_frames(lambda L=L, **k: poodle(letter=L, **k), lunge=2) for L in NAMES}
pi, pw, pb = poodles['M']
li, lw, lb = dog_frames(lab, pant=1)

def save_all(folder, prefix, ims):
    os.makedirs(f"{OUT}/{folder}", exist_ok=True)
    for i, im in enumerate(ims): im.save(f"{OUT}/{folder}/{prefix}-{i + 1}.png")
for name, (a, b, c) in [(f"Poodle-{L}", poodles[L]) for L in NAMES] + [("Lab", (li, lw, lb))]:
    save_all("Dogs", f"{name}-Idle", a); save_all("Dogs", f"{name}-Walk", b); save_all("Dogs", f"{name}-Bite", c)

# ---- the poodles' name tags: separate sprites drawn at twice the pixel density (32 per unit), so the letters are small but detailed ----
TAG_FONT = {
    'M': ["#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#"],
    'A': [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
    'R': ["####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"],
    'S': [".####", "#....", "#....", ".###.", "....#", "....#", "####."],
}
def name_tag(letter):
    """A tiny gold plate with the letter on it, sitting on the collar: 9x11 pixels at 48 per unit (about 0.19 x 0.23 world units)."""
    im = Image.new("RGBA", (9, 11), (0, 0, 0, 0))
    edge, gold, shade = (150, 100, 24), TAG, (232, 188, 64)
    body = {(x, y) for y in range(11) for x in range(9)} - {(0, 0), (8, 0), (0, 10), (8, 10)}
    for (x, y) in body:
        is_edge = any((nx, ny) not in body for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)))
        put(im, x, y, edge if is_edge else (shade if y >= 9 else gold))
    for ry, row in enumerate(TAG_FONT[letter]):
        for rx, ch in enumerate(row):
            if ch == '#': put(im, 2 + rx, 2 + ry, PO)
    return im

os.makedirs(f"{OUT}/Tags", exist_ok=True)
for L in NAMES: name_tag(L).save(f"{OUT}/Tags/Tag-{L}.png")

# where each poodle frame's tag hangs (world units from the middle of the frame, facing right): the game reads this
anchors = {}
for L in NAMES:
    for kind, frames in zip(("Idle", "Walk", "Bite"), poodles[L]):
        for i, im in enumerate(frames):
            ax, ay = im.tag_at
            anchors[f"Poodle-{L}-{kind}-{i + 1}"] = ((ax - W / 2) / 16, (PH / 2 - ay) / 16)
code = ["// Generated by Docs/Tools/ada_dogs.py: do not edit. Where each poodle frame's name tag hangs (from the middle of the frame, facing right).",
        "using System.Collections.Generic;", "using UnityEngine;", "", "namespace Overpowered", "{", "    public static class AdaDogAnchors", "    {",
        "        private static readonly Dictionary<string, Vector2> Tags = new Dictionary<string, Vector2>", "        {"]
for k, (x, y) in anchors.items(): code.append(f'            {{ "{k}", new Vector2({x:.5f}f, {y:.5f}f) }},')
code += ["        };", "", "        public static bool TryGetTag(string frame, out Vector2 at) { return Tags.TryGetValue(frame, out at); }", "    }", "}", ""]
open(f"{OUT}/../../Scripts/Agents/Ada/AdaDogAnchors.cs", "w").write("\n".join(code))

# ================= the big labrador (her Special): drawn with more pixels, shown at full size =================
BW, BH = 44, 30
LH, LD = (255, 251, 236), (190, 146, 80)          # highlight, deep shade
LEAR, LEARD = (206, 150, 78), (168, 116, 54)      # the ear
RED, GOLD = (206, 44, 52), (255, 222, 96)         # collar and tag
NOSE_HI = (130, 108, 100)

def disc(cx, cy, r):
    return {(x, y) for y in range(int(cy - r) - 1, int(cy + r) + 2) for x in range(int(cx - r) - 1, int(cx + r) + 2)
            if (x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2 <= r * r}

def seg(p0, p1, r0, r1):
    """A thick line from p0 to p1 whose radius goes from r0 to r1."""
    n = max(1, int(max(abs(p1[0] - p0[0]), abs(p1[1] - p0[1])) * 2))
    cells = set()
    for i in range(n + 1):
        k = i / n
        cells |= disc(p0[0] + (p1[0] - p0[0]) * k, p0[1] + (p1[1] - p0[1]) * k, r0 + (r1 - r0) * k)
    return cells

def ell_at(cx, cy, rx, ry):
    return {(x, y) for y in range(int(cy - ry) - 1, int(cy + ry) + 2) for x in range(int(cx - rx) - 1, int(cx + rx) + 2)
            if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1}

def part2(im, cells, fill, outline, skip=None):
    """Outline, then fill, in absolute pixels. skip(x, y) leaves an outline pixel out (where a leg joins the body)."""
    for (x, y) in cells:
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if (nx, ny) not in cells and not (skip and skip(nx, ny)): put(im, nx, ny, outline)
    for (x, y) in cells: put(im, x, y, fill(x, y))

GROUND = 28

def lab_leg(im, hip, swing, lift, hind, far):
    """A leg from the hip down to a paw `swing` pixels forward (negative: back), the paw `lift` pixels off the ground."""
    hx, hy = hip
    py = GROUND - lift
    knee = (hx + swing * 0.45 + (-1.6 if hind else 1.2), hy + (py - hy) * 0.5)
    leg = seg((hx, hy), knee, 2.8, 2.2) | seg(knee, (hx + swing, py - 1), 2.2, 1.9)
    paw = ell_at(hx + swing + 1.3, py, 3.3, 1.8)
    rowmin = {}
    for (x, y) in leg | paw: rowmin[y] = min(rowmin.get(y, 99), x)
    base, shade, light = (LD, (160, 116, 56), LS) if far else (LY, LS, LW)
    def fill(x, y):
        if (x, y) in paw and y >= py - 1: return light
        return shade if x <= rowmin[y] else base
    part2(im, leg | paw, fill, LO, skip=None if far else (lambda x, y: y < hy + 1))

def lab_tail(im, up, dy, bx):
    if up: cells = seg((6 + bx, 12 + dy), (2 + bx, 7 + dy), 2.3, 1.5) | disc(2 + bx, 7 + dy, 1.9)
    else: cells = seg((6 + bx, 13 + dy), (1 + bx, 18 + dy), 2.3, 1.5) | disc(1 + bx, 18 + dy, 1.8)
    part2(im, cells, lambda x, y: LY, LO)

def lab_body(im, dy, bx):
    cells = ell_at(11 + bx, 15 + dy, 8, 6.5) | ell_at(23 + bx, 15 + dy, 9, 7.5) | {(x + bx, y) for x in range(11, 24) for y in range(9 + dy, 21 + dy)}
    top, bot = {}, {}
    for (x, y) in cells:
        top[x] = min(top.get(x, 99), y); bot[x] = max(bot.get(x, -1), y)
    def fill(x, y):
        dt, db = y - top[x], bot[x] - y
        if dt <= 1 and 5 + bx <= x <= 29 + bx: return LH if dt == 1 or x % 2 == 0 else LY   # sunlit back
        if db <= 2: return LS                                                                  # shaded underside
        if db == 3 and (x + y) % 2 == 0: return LS                                            # a dithered edge
        return LY
    part2(im, cells, fill, LO)

def lab_head(im, ox, oy, open_=0, pant=0, collar_on=True):
    """The head with its snout in one outline, a floppy ear, a shiny eye, a collar with a gold tag."""
    skull = ell_at(7, 6.5, 6.7, 6.2)
    if open_:
        # jaws wide apart: the upper jaw lifted, the lower dropped, red between them
        upper = skull | {(x, y) for x in range(9, 18) for y in range(3, 8)} - {(17, 3), (17, 7), (9, 7)}
        lower = {(x, y) for x in range(9, 17) for y in range(11, 14)} - {(16, 13), (9, 13)}
        cells = upper | lower | {(x, y) for x in range(10, 16) for y in (8, 9, 10)}
    else:
        cells = skull | {(x, y) for x in range(9, 18) for y in range(6, 12)} - {(17, 6), (17, 11), (9, 11)}
    cells = {(x + ox, y + oy) for (x, y) in cells}
    def fill(x, y):
        lx, ly = x - ox, y - oy
        if lx >= 10 and ly >= (5 if open_ else 6): return LW                     # the cream muzzle
        if ly <= 1 and 3 <= lx <= 9: return LH
        if ly >= 11: return LS
        return LY
    part2(im, cells, fill, LO)
    def P(lx, ly, c): put(im, ox + lx, oy + ly, c)
    ny = 3 if open_ else 6
    for (lx, ly) in ((15, ny), (16, ny), (15, ny + 1), (16, ny + 1), (17, ny + 1), (16, ny + 2)): P(lx, ly, NOSE)
    P(15, ny, NOSE_HI)
    if open_:
        for lx in range(10, 17):
            for ly in (8, 9, 10): P(lx, ly, MOUTH)
        for lx in (11, 12, 13): P(lx, 10, TONGUE)                       # the tongue at the back
        for lx in (11, 13, 15, 17): P(lx, 8, WHITE); P(lx, 9, WHITE) if lx == 17 else None   # teeth, top
        for lx in (12, 14, 16): P(lx, 10, WHITE)                          # teeth, bottom
    else:
        for i in range(2 + pant):   # the tongue hangs out of the side of the mouth
            P(12, 11 + i, TONGUE); P(13, 11 + i, TONGUE)
        P(12, 11, (205, 80, 98)); P(12, 13 + pant, LO); P(13, 13 + pant, LO)
    # the ear: a floppy flap, darker underneath
    ear = {(x + ox, y + oy) for (x, y) in ell_at(3.6, 8, 2.9, 4.9)}
    part2(im, ear, lambda x, y: LEARD if y - oy >= 9 or x - ox <= 1 else LEAR, LO)
    for (lx, ly) in ((8, 4), (9, 4), (8, 5), (9, 5), (8, 6), (9, 6)): P(lx, ly, EYE)
    P(8, 4, WHITE); P(9, 6, (60, 40, 40))
    for lx in (8, 9, 10): P(lx, 2, LS)                                     # a brow
    P(11, 8, BLUSH); P(12, 8, BLUSH)
    # a red collar with a gold tag
    if not collar_on: return
    collar = {(ox + x, oy + y) for x in range(1, 9) for y in range(12, 14)}
    part2(im, collar, lambda x, y: RED, LO)
    tag = {(ox + 6, oy + 14), (ox + 7, oy + 14), (ox + 6, oy + 15), (ox + 7, oy + 15)}
    part2(im, tag, lambda x, y: GOLD, LO)

STAND = ((0, 0), (0, 0), (0, 0), (0, 0))

def biglab(legs=STAND, tail=0, bob=0, hx=0, hy=0, open_=0, pant=0, bx=0, collar_on=True):
    """legs: (swing, lift) for the near front, near hind, far front and far hind legs."""
    im = Image.new("RGBA", (BW, BH), (0, 0, 0, 0))
    lab_leg(im, (28 + bx, 19 + bob), *legs[2], hind=False, far=True)
    lab_leg(im, (14 + bx, 19 + bob), *legs[3], hind=True, far=True)
    lab_tail(im, tail, bob, bx)
    lab_body(im, bob, bx)
    lab_leg(im, (24 + bx, 19 + bob), *legs[0], hind=False, far=False)
    lab_leg(im, (10 + bx, 19 + bob), *legs[1], hind=True, far=False)
    lab_head(im, 25 + bx + hx, 2 + bob + hy, open_, pant, collar_on)
    return im

def trot(a, b):
    """The near front and far hind legs move together (a); the near hind and far front the other way (b)."""
    return (a, b, b, a)

def big_frames():
    idle = [biglab(), biglab(tail=1), biglab(hy=1, pant=1), biglab(tail=1, hy=1, pant=1)]
    # a trot: contact, passing (the swinging pair lifted), contact the other way, passing
    walk = [biglab(trot((5, 0), (-5, 0)), tail=1, bob=0),
            biglab(trot((2, 0), (-1, 3)), tail=0, bob=-1),
            biglab(trot((-5, 0), (5, 0)), tail=1, bob=0),
            biglab(trot((-1, 3), (2, 0)), tail=0, bob=-1)]
    bite = [biglab(((-2, 0), (-2, 0), (-2, 0), (-2, 0)), tail=1, bob=1, hx=-2, hy=1),      # crouch, head back
            biglab(((3, 0), (-3, 0), (3, 0), (-3, 0)), bx=1, hx=0, open_=1),               # the lunge, jaws wide
            biglab(((3, 0), (-3, 0), (3, 0), (-3, 0)), bx=1, hx=0, tail=1, hy=1)]          # snapped shut
    return idle, walk, bite
bi, bw, bb = big_frames()
save_all("Dogs", "BigLab-Idle", bi); save_all("Dogs", "BigLab-Walk", bw); save_all("Dogs", "BigLab-Bite", bb)

# ================= Ada: black bob with bangs and a shine, a red bow, a red dress with a white collar and frills =================
AP = {'a': (26, 16, 24), 'H': (44, 38, 56), 'h': (28, 22, 36), 's': (112, 108, 150), 'R': (232, 56, 68), 'r': (164, 28, 44),
      'd': (248, 212, 178), 'k': (232, 182, 146), 'e': (24, 16, 28), 'w': (255, 255, 255), 'p': (244, 150, 150),
      'm': (176, 70, 80), 'D': (216, 42, 56), 'q': (160, 24, 42), 'l': (250, 120, 120), 'c': (252, 248, 240),
      'S': (60, 32, 40), 'g': (248, 212, 178)}
ADA_HEAD = ["................",
            ".....aaaaa.aaa..",
            "....aHHHHHaRRRa.",
            "...aHsHHHHHarRa.",
            "..aHsHHHHHHHaRa.",
            "..aHHHHHHHHHHa..",
            ".aHHHaHHHHaHHHa.",
            ".aHHadHHddddHHa.",
            ".aHadwedddwedHa.",
            ".aHadeeddeedkHa.",
            ".ahHdpddmddpdha.",
            ".ahHaaccccccaha."]
ADA_BODY = ["..ahaDDcDDDDaa..",
            "...aDDDDDDDDa...",
            "..aDlDlDlDlDDa.."]
ADA_FEET = {'stand': "...aSSa..aSSa...", 'apart': "..aSSa....aSSa..", 'together': "....aSSaaSSa....",
            'cross': ".....aSSSSa....."}
def ada(feet='stand', drop=0, skirt=0, mouth=None, arm=None):
    im = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    stamp(im, [ADA_FEET[feet]], AP, 0, 15)
    body = list(ADA_BODY)
    if skirt: body[2] = "..aDDlDlDlDlDa.."
    stamp(im, body, AP, 0, 12 + drop)
    stamp(im, ADA_HEAD, AP, 0, drop)
    if mouth: put(im, 8, 10 + drop, AP[mouth])
    if arm is not None:  # one arm up, waving her poodles over
        rows = [".aa", "adda", "adda", ".aDa", ".aDa", ".aa"] if arm else ["..aa", ".adda", "adda", "aDa", "aa"]
        stamp(im, rows, AP, 12, 4 + drop if arm else 6 + drop)
    return im

ada_idle = [ada(), ada(drop=1)]
ada_run = [ada('apart'), ada('together', drop=1, skirt=1), ada('cross')]
ada_call = [ada(mouth='e', arm=1), ada(mouth='e', arm=0, drop=1), ada(mouth='e', arm=1, skirt=1), ada(mouth='e', arm=0, drop=1, skirt=1)]
for i, im in enumerate(ada_idle): os.makedirs(f"{OUT}/Idle", exist_ok=True); im.save(f"{OUT}/Idle/Ada-Idle-{i + 1}.png")
for i, im in enumerate(ada_run): os.makedirs(f"{OUT}/Running", exist_ok=True); im.save(f"{OUT}/Running/Ada-Running-{i + 1}.png")
save_all("Call", "Ada-Call", ada_call)

# a music note that floats up while she calls
note = Image.new("RGBA", (8, 8), (0, 0, 0, 0))
stamp(note, ["....aa", "....aw", "....a.", "..aaa.", ".awwa.", "..aa.."], {'a': (30, 20, 30), 'w': WHITE}, 1, 1)
note.save(f"{OUT}/Note.png")

# ================= the dog skill icons =================
def icon(im, k=3):
    c = im.crop(im.getbbox())
    big = c.resize((c.width * k // 2, c.height * k // 2), Image.NEAREST)
    out = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    out.alpha_composite(big, ((24 - big.width) // 2, (24 - big.height) // 2))
    return out
os.makedirs(f"{OUT}/../Icons", exist_ok=True)
# ---- the icons: the dog sitting, looking straight at us (drawn fresh, 24x24) ----
def front_lab():
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    part2(im, ell_at(12, 19.5, 7, 4.5), lambda x, y: LW if abs(x - 12) < 3 and y > 17 else LY, LO)
    for px in (8.5, 15.5): part2(im, ell_at(px, 22.5, 2.6, 1.5), lambda x, y: LW, LO)
    part2(im, {(x, y) for x in range(7, 17) for y in range(16, 18)}, lambda x, y: RED, LO)
    part2(im, {(11, 18), (12, 18), (11, 19), (12, 19)}, lambda x, y: GOLD, LO)
    for cx in (4.8, 19.2):   # the floppy ears hang down the sides
        part2(im, ell_at(cx, 9.5, 2.8, 5.8), lambda x, y: LEARD if y > 11 else LEAR, LO)
    part2(im, ell_at(12, 8.5, 7.4, 6.9), lambda x, y: LH if y <= 2 and 9 <= x <= 14 else LY, LO)
    for (x, y) in ell_at(12, 12.8, 4.6, 3.0): put(im, x, y, LW)
    for (x, y) in ((10, 10), (11, 10), (12, 10), (13, 10), (11, 11), (12, 11)): put(im, x, y, NOSE)
    put(im, 11, 10, NOSE_HI)
    for ex in (7, 15):
        for (dx, dy) in ((0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (1, 2)): put(im, ex + dx, 7 + dy, EYE)
        put(im, ex, 7, WHITE)
        for dx in (-1, 0, 1, 2): put(im, ex + dx, 5, LS)
    for (x, y) in ((5, 11), (6, 11), (17, 11), (18, 11)): put(im, x, y, BLUSH)
    # an open smile: a thin upper lip, a red mouth with two small fangs and a pink tongue, a lower lip
    for x in range(10, 14): put(im, x, 12, LO)
    for x in range(9, 15):
        for y in (13, 14): put(im, x, y, MOUTH)
    for x in (10, 13): put(im, x, 13, WHITE)
    for x in (11, 12): put(im, x, 14, TONGUE)
    for x in range(10, 14): put(im, x, 15, LO)
    return im

def front_poodle():
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    part2(im, ell_at(12, 19.5, 6.2, 4.4), curly(), PO)
    for px in (8.8, 15.2): part2(im, ell_at(px, 22.5, 2.6, 1.5), curly(light=True), PO)
    part2(im, {(x, y) for x in range(8, 16) for y in range(16, 18)}, lambda x, y: COLLARS['M'], PO)
    part2(im, {(11, 18), (12, 18)}, lambda x, y: TAG, PO)
    for cx in (3.6, 20.4):          # big fluffy ears
        part2(im, ell_at(cx, 11, 3.2, 5.4), curly(dark=True), PO)
    part2(im, ell_at(12, 2.6, 2.8, 2.4), curly(light=True), PO)                   # the topknot
    part2(im, ell_at(12, 9.5, 8.2, 7.2), curly(light=True), PO)                   # a big round curly head
    for (x, y) in ell_at(12, 12.6, 3.6, 2.8): put(im, x, y, (240, 196, 140))     # a lighter muzzle
    for (x, y) in ((11, 11), (12, 11), (13, 11), (11, 12), (12, 12), (13, 12)): put(im, x, y, NOSE)
    put(im, 11, 11, NOSE_HI)
    for ex in (7, 15):
        for (dx, dy) in ((0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (1, 2)): put(im, ex + dx, 8 + dy, EYE)
        put(im, ex, 8, WHITE)
    for (x, y) in ((5, 12), (6, 12), (17, 12), (18, 12)): put(im, x, y, BLUSH)
    for (x, y) in ((11, 14), (12, 14), (11, 15), (12, 15)): put(im, x, y, TONGUE)   # tongue out
    put(im, 10, 14, PO); put(im, 13, 14, PO)
    return im

def bite_icon():
    """LMB inside the labrador: its head in profile with the jaws wide open, and chomp marks in front (24x24)."""
    head = biglab(open_=1, bx=1, collar_on=False)
    c = head.crop((26, 0, BW, 17))
    c = c.crop(c.getbbox())
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    im.alpha_composite(c, (0, (24 - c.height) // 2 + 1))
    for (x0, y0, dx, dy) in ((20, 6, 1, -1), (21, 11, 1, 0), (20, 16, 1, 1)):    # chomp marks
        for i in range(3): put(im, x0 + dx * i // 1 if dx else x0, y0 + dy * i, (255, 236, 150))
    return im

def shrink2(img):
    """Half size, pixel by pixel: each 2x2 block becomes its most common color (an outline wins when two or more of the four are outline)."""
    w, h = img.width // 2, img.height // 2
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for y in range(h):
        for x in range(w):
            px = [img.getpixel((2 * x + i, 2 * y + j)) for i in (0, 1) for j in (0, 1)]
            solid = [q for q in px if q[3] > 0]
            if len(solid) < 2: continue
            dark = [q for q in solid if q[:3] == LO]
            if len(dark) >= 2: out.putpixel((x, y), dark[0]); continue
            rest = [q for q in solid if q[:3] != LO] or solid
            out.putpixel((x, y), max(set(rest), key=rest.count))
    return out

def leap_icon():
    """RMB inside the labrador: the big lab stretched out in mid-leap (24x24), from its own leap frame."""
    big = bw[0].crop(bw[0].getbbox())
    half = shrink2(big)
    out = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    out.alpha_composite(half, ((24 - half.width) // 2, (24 - half.height) // 2 + 1))
    return out.rotate(18, resample=Image.NEAREST)

bite_icon().save(f"{OUT}/../Icons/Ada-Lick.png")
leap_icon().save(f"{OUT}/../Icons/Ada-Leap.png")
front_poodle().save(f"{OUT}/../Icons/Ada-Secondary.png")
front_lab().save(f"{OUT}/../Icons/Ada-Special.png")

if PREVIEW:
    rows = [pi + pw + pb, [poodles[L][0][0] for L in NAMES] + li + lw, ada_idle + ada_run + ada_call]
    s = 8
    sheet = Image.new("RGBA", (11 * (W + 2) * s, 3 * (PH + 2) * s), (196, 178, 146, 255))
    for r, ims in enumerate(rows):
        for c, im in enumerate(ims):
            sheet.alpha_composite(im.resize((im.width * s, im.height * s), Image.NEAREST), (c * (W + 2) * s, r * (PH + 2) * s))
    sheet.save(PREVIEW)
    big = Image.new("RGBA", (3 * 26 * 16, 18 * 16), (196, 178, 146, 255))
    for c, im in enumerate((pi[0], li[0], ada_idle[0])):
        big.alpha_composite(im.resize((im.width * 16, im.height * 16), Image.NEAREST), (c * 26 * 16, 16))
    big.save(PREVIEW.replace(".png", "-big.png"))
print("ok")
