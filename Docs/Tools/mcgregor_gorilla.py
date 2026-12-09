# McGregor's gorilla form: sprite, animations, fists and icons, drawn in code.
# Usage: python3 mcgregor_gorilla.py <Art dir> [preview.png]
#   writes <Art dir>/McGregor/Idle/Gorilla-Idle-1..4.png, <Art dir>/McGregor/Running/Gorilla-Running-1..6.png,
#   <Art dir>/McGregor/Gorilla-Fist*.png and <Art dir>/Icons/McGregor-Gorilla-{Primary,Secondary,Special}.png
import sys, os
from PIL import Image

OUT = sys.argv[1]
PREVIEW = sys.argv[2] if len(sys.argv) > 2 else None

# palette: charcoal fur, a silver saddle, bare skin on the face and hands
OL = (14, 10, 16)                      # outline
FD, FM, FL, FH = (44, 42, 56), (62, 60, 78), (86, 84, 104), (112, 110, 132)   # fur: deep, mid, light, rim light
SV, SVD = (176, 176, 196), (140, 140, 162)                                    # the silverback's saddle
SK, SKL, SKD = (132, 112, 102), (158, 136, 122), (96, 80, 76)                 # skin: face, muzzle, shade
WH, EY, RD = (255, 255, 255), (18, 12, 14), (178, 70, 80)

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

def paint(im, cells, fill, outline=OL, keep_out=None):
    """Outline ring first, then the fill."""
    for (x, y) in cells:
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if (nx, ny) not in cells and not (keep_out and (nx, ny) in keep_out): put(im, nx, ny, outline)
    for (x, y) in cells: put(im, x, y, fill(x, y))

def furry(cells, base, light, deep, rim=FH, dither=True):
    """Fur shading for a blob: a rim light on the top-left, the body colour, a dithered shadow underneath."""
    top, bot, left = {}, {}, {}
    for (x, y) in cells:
        top[x] = min(top.get(x, 99), y); bot[x] = max(bot.get(x, -1), y); left[y] = min(left.get(y, 99), x)
    def f(x, y):
        dt, db = y - top[x], bot[x] - y
        if dt == 0 and (x - left[y]) < 6: return rim
        if dt <= 1: return light
        if db <= 1: return deep
        if db == 2 and dither and (x + y) % 2 == 0: return deep
        if dither and (x * 3 + y * 5) % 11 == 0: return light       # a few lighter hairs
        return base
    return f

C = 24          # canvas
GROUND = 22     # the feet end here (so the body sits where the scaled-up McGregor used to)

def arm(im, shoulder, swing, lift, far):
    """A long arm: shoulder, elbow, a big fist on the ground (knuckle-walking). swing: fist forward/back; lift: fist off the ground."""
    sx, sy = shoulder
    fx, fy = sx + 3 + swing, GROUND - 2.6 - lift
    elbow = (sx + 1.2 + swing * 0.55, (sy + fy) / 2 + 0.6)
    cells = seg((sx, sy), elbow, 3.1, 2.7) | seg(elbow, (fx, fy), 2.7, 2.9) | disc(fx, fy, 3.1)
    base, light, deep = ((40, 38, 52), (58, 56, 72), OL) if far else (FM, FL, FD)
    fill = furry(cells, base, light, deep)
    fist = disc(fx, fy, 3.1)
    def f(x, y):
        if (x, y) in fist and y >= fy - 0.5:
            return SKD if far else SK                                  # bare knuckles
        return fill(x, y)
    paint(im, cells, f)
    if not far:
        for kx in (-1.5, 0.5, 2.0): put(im, int(fx + kx), int(fy + 1), SKD)   # the knuckle creases

def leg(im, hip, step, lift, far):
    hx, hy = hip
    fx, fy = hx + step, GROUND - 1.2 - lift
    knee = (hx + step * 0.4 + 1, (hy + fy) / 2)
    cells = seg((hx, hy), knee, 3.3, 2.8) | seg(knee, (fx, fy), 2.8, 2.4) | ell_at(fx + 1.4, fy + 0.2, 3.4, 1.7)
    base, light, deep = ((40, 38, 52), (58, 56, 72), OL) if far else (FM, FL, FD)
    fill = furry(cells, base, light, deep)
    def f(x, y):
        return SKD if (y >= fy + 0.4 and not far) else fill(x, y)      # a bare foot sole
    paint(im, cells, f)

def head(im, ox, oy, mouth=False):
    """The head, big and forward, with a crest, a heavy brow, a bare face and a muzzle."""
    skull = ell_at(ox, oy, 4.6, 4.5) | {(int(ox) - 1, int(oy) - 5), (int(ox), int(oy) - 5), (int(ox) + 1, int(oy) - 5), (int(ox) - 2, int(oy) - 4)}  # the crest
    face = ell_at(ox + 2.2, oy + 0.9, 3.3, 3.3)
    muzzle = ell_at(ox + 3.6, oy + 2.4, 2.9, 2.5)
    cells = skull | muzzle
    fill_fur = furry(skull, FM, FL, FD)
    def f(x, y):
        if (x, y) in muzzle: return SKL if y < oy + 3.6 else SK
        if (x, y) in face: return SK
        return fill_fur(x, y)
    paint(im, cells, f)
    ix, iy = int(ox), int(oy)
    for dx in range(1, 6): put(im, ix + dx, iy - 1, FD)                  # a heavy brow
    put(im, ix + 3, iy, WH); put(im, ix + 4, iy, EY); put(im, ix + 4, iy + 1, EY)   # the eye
    put(im, ix + 6, iy + 2, EY); put(im, ix + 7, iy + 2, SKD)            # a nostril
    if mouth:
        for dx in range(3, 8): put(im, ix + dx, iy + 4, OL)
        for dx in (4, 5, 6): put(im, ix + dx, iy + 5, RD)
        for dx in (3, 7): put(im, ix + dx, iy + 4, WH)
    else:
        for dx in range(4, 8): put(im, ix + dx, iy + 4, SKD)             # the mouth line

def arm_up(im, shoulder, spread, far):
    """An arm thrown up over the head (the leap): shoulder, elbow, a big fist high up."""
    sx, sy = shoulder
    elbow = (sx + 2.5 + spread * 0.5, sy - 3.2)
    fx, fy = sx + 4.2 + spread, sy - 7
    cells = seg((sx, sy), elbow, 3.1, 2.7) | seg(elbow, (fx, fy), 2.7, 2.8) | disc(fx, fy, 3.0)
    base, light, deep = ((40, 38, 52), (58, 56, 72), OL) if far else (FM, FL, FD)
    fill = furry(cells, base, light, deep)
    fist = disc(fx, fy, 3.0)
    paint(im, cells, lambda x, y: (SKD if far else SK) if ((x, y) in fist and y <= fy + 0.5) else fill(x, y))

def gorilla(bob=0, lean=0, near=(0, 0), farm=(0, 0), nleg=(0, 0), fleg=(0, 0), mouth=False, hy=0, up=False, arms=False):
    """near / far arm: (swing, lift); legs: (step, lift). bob: the torso rises (negative) or sinks; lean: the whole upper body leans forward."""
    im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    sh = (9 + lean, 11.5 + bob)                              # the near shoulder
    if arms:   # (the body has no arms: his hands are the separate fists held out in front)
        if up: arm_up(im, (sh[0] - 3, sh[1] + 0.5), -1.5, far=True)
        else: arm(im, (sh[0] - 3, sh[1] + 0.5), farm[0], farm[1], far=True)
    leg(im, (7, 17.5 + bob * 0.5), fleg[0], fleg[1], far=True)
    leg(im, (12, 17.5 + bob * 0.5), nleg[0], nleg[1], far=False)
    # the torso: a broad hunched back and a deep chest
    torso = ell_at(10 + lean, 12.2 + bob, 8.4, 7.0) | ell_at(8 + lean, 11 + bob, 6.5, 6.4)
    fill_t = furry(torso, (50, 48, 64), FM, (32, 30, 42))      # darker than the limbs, so the arms and legs stand out
    ty = {}
    for (x, y) in torso: ty[x] = min(ty.get(x, 99), y)
    def ft(x, y):
        dt = y - ty[x]
        if 1 <= dt <= 3 and 4 + lean <= x <= 12 + lean - dt: return SV if dt < 3 else SVD     # the silver saddle, a patch across the top of the back
        if (x - lean) >= 13 and 14 + bob <= y <= 19 + bob and ((x - 16 - lean) ** 2) / 12.0 + ((y - 16.5 - bob) ** 2) / 9.0 <= 1: return FL    # a lighter chest
        return fill_t(x, y)
    paint(im, torso, ft)
    head(im, 15.5 + lean, 8 + bob + hy, mouth)
    if arms:
        if up: arm_up(im, sh, 0.5, far=False)
        else: arm(im, sh, near[0], near[1], far=False)
    return im

def idle_frames():
    return [gorilla(),
            gorilla(bob=-1, hy=0, near=(0, 0), farm=(0, 0)),
            gorilla(bob=-1, hy=1),
            gorilla(bob=0, hy=1, near=(0.5, 0), farm=(-0.5, 0))]

def run_frames():
    # a knuckle-walk: the arms reach and push, the legs follow; the body rises and falls and leans into it, the head low
    return [gorilla(bob=-2, lean=2, hy=1, near=(5, 2.5), farm=(-4, 0), nleg=(-3, 0), fleg=(4, 1.5)),
            gorilla(bob=0, lean=2, hy=1, near=(4, 0), farm=(-2, 0), nleg=(-1, 0), fleg=(2, 0)),
            gorilla(bob=1, lean=2, hy=2, near=(1, 0), farm=(1, 0), nleg=(2, 0), fleg=(-1, 0)),
            gorilla(bob=-2, lean=2, hy=1, near=(-4, 0), farm=(5, 2.5), nleg=(4, 1.5), fleg=(-3, 0)),
            gorilla(bob=0, lean=2, hy=1, near=(-2, 0), farm=(4, 0), nleg=(2, 0), fleg=(-1, 0)),
            gorilla(bob=1, lean=2, hy=2, near=(1, 0), farm=(1, 0), nleg=(-1, 0), fleg=(2, 0))]

idle, run = idle_frames(), run_frames()
os.makedirs(f"{OUT}/McGregor/Idle", exist_ok=True); os.makedirs(f"{OUT}/McGregor/Running", exist_ok=True)
for i, im in enumerate(idle): im.save(f"{OUT}/McGregor/Idle/Gorilla-Idle-{i + 1}.png")
for i, im in enumerate(run): im.save(f"{OUT}/McGregor/Running/Gorilla-Running-{i + 1}.png")

# ---- the fists (16x16, pointing right: the wrist on the left, the knuckles on the right) ----
GOLD, GOLDL, GOLDD = (236, 188, 52), (255, 228, 120), (170, 118, 22)

def fist(gold=False, shine=False):
    """A small clenched fist from the side (about 7 x 5 pixels, so it stays clear of his face): a cuff of fur, the back of the hand, curled fingers, a thumb.
    `shine` is kept for the glint frame, but it is the same as the plain fist now (the glint sparkles were removed)."""
    im = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    skin, skinl, skind = (GOLD, GOLDL, GOLDD) if gold else (SK, SKL, SKD)
    wrist = {(x, y) for x in range(4, 6) for y in range(6, 10)}
    paint(im, wrist, lambda x, y: FM if y < 8 else FD)
    back = {(x, y) for x in range(6, 8) for y in range(5, 10)}
    paint(im, back, lambda x, y: skinl if y <= 6 else skin, keep_out=wrist)
    fingers = {(x, y) for x in range(8, 10) for y in range(5, 9)} - {(9, 5)}
    paint(im, fingers, lambda x, y: skinl if y in (5, 7) else skin, keep_out=back)
    for y in (6, 8): put(im, 9, y, skind)                      # the creases between the knuckles
    thumb = {(x, y) for x in range(6, 9) for y in (9,)}
    paint(im, thumb, lambda x, y: skind, keep_out=back | fingers)
    return im

RUBY, RUBYL = (206, 44, 52), (255, 140, 150)

def gauntlet(shine=False):
    """The gold gloves: a small, puffy, rounded gold boxing glove over the whole hand, pointing right: a cuff band, a padded fist,
    finger creases, a shaded thumb and a ruby on the back of the hand. `shine` is a brighter, polished version (no sparkles)."""
    im = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    g, gl, gd = (GOLD, GOLDL, GOLDD)
    if shine: g, gl = GOLDL, (255, 246, 190)
    cuff = {(x, y) for x in range(4, 6) for y in range(6, 10)}
    paint(im, cuff, lambda x, y: gd if x == 4 else g)                   # a band round the wrist
    rows = {5: (7, 10), 6: (6, 11), 7: (6, 11), 8: (6, 11), 9: (6, 10), 10: (7, 9)}      # a rounded blob, 6 x 6
    glove = {(x, y) for y, (x0, x1) in rows.items() for x in range(x0, x1 + 1)}
    paint(im, glove, lambda x, y: gl if y == 5 else (gd if y >= 9 else g), keep_out=cuff)
    put(im, 10, 6, gd); put(im, 10, 8, gd)                              # the finger creases
    for x in (7, 8): put(im, x, 9, gd)                                  # the thumb, shaded
    put(im, 7, 6, RUBYL); put(im, 7, 7, RUBY); put(im, 8, 7, RUBY)      # a ruby on the back of the hand
    if shine:
        put(im, 8, 5, (255, 255, 255)); put(im, 9, 5, (255, 255, 255))   # a polished streak, not a sparkle
    return im

fist().save(f"{OUT}/McGregor/Gorilla-Fist.png")
gauntlet().save(f"{OUT}/McGregor/Gorilla-Fist-Gold.png")
gauntlet(shine=True).save(f"{OUT}/McGregor/Gorilla-Fist-Gold-Shine.png")

# ---- the icons (24x24) ----
YEL, YELD = (255, 232, 140), (232, 164, 60)

def burst(im, cx, cy, r0, r1):
    """Short rays out from a point."""
    import math
    for i in range(8):
        a = i * math.pi / 4
        for rr in range(r0, r1):
            put(im, int(round(cx + math.cos(a) * rr)), int(round(cy + math.sin(a) * rr)), YEL if rr < r1 - 1 else YELD)

def icon_primary():
    """The punch: a big fist seen from the front, knuckles toward us, with an impact burst behind it."""
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    burst(im, 4, 4, 1, 4); burst(im, 20, 4, 1, 4)
    cuff = {(x, y) for x in range(7, 18) for y in range(18, 23)} - {(7, 22), (17, 22)}
    paint(im, cuff, furry(cuff, FM, FL, FD))
    knuckles = set()
    for cx, cy in ((7.6, 9.4), (11.2, 8.6), (14.8, 8.6), (18.4, 9.4)): knuckles |= disc(cx, cy, 2.5)
    palm = ell_at(13, 13.6, 7.8, 5.2)
    hand = knuckles | palm
    paint(im, hand, lambda x, y: SKL if y <= 8 else (SKD if y >= 17 else SK))
    for y in range(11, 16):                                   # the creases between the curled fingers
        for x in (9, 13, 16): put(im, x, y, SKD)
    for (x, y) in ((7, 8), (11, 7), (14, 7), (18, 8)): put(im, x, y, WH)       # a glint on each knuckle
    thumb = ell_at(8.6, 16.2, 3.4, 2.2)
    paint(im, thumb, lambda x, y: SKL if y <= 15 else SK)
    return im

def icon_secondary():
    """The leap: the gorilla lifted off the ground over a shockwave."""
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    for (x, y) in ell_at(12, 21, 10.8, 2.7): put(im, x, y, YELD)                 # the shockwave on the ground
    for (x, y) in ell_at(12, 20.6, 9.2, 1.7): put(im, x, y, YEL)
    g = gorilla(bob=-2, lean=1, near=(3, 1), farm=(-2, 1), nleg=(-3, 2), fleg=(3, 2))
    im.alpha_composite(g, (0, -3))
    for x in (4, 12, 20): put(im, x, 23, YELD)
    return im

def icon_special():
    """A gorilla's face, looking straight at us."""
    im = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    shoulders = ell_at(12, 24, 11.5, 4.2)
    paint(im, shoulders, furry(shoulders, FM, FL, FD))
    for cx in (3.0, 21.0):                                   # ears
        ear = ell_at(cx, 11.5, 2.1, 2.8); paint(im, ear, lambda x, y: SKD if x in (2, 3, 20, 21) else SK)
    skull = ell_at(12, 10.8, 8.8, 8.4) | ell_at(12, 3.2, 3.6, 1.8)      # round, with a crest mound on top
    paint(im, skull, furry(skull, FM, FL, FD))
    for x in range(10, 14): put(im, x, 2, SV); put(im, x, 3, SV)         # a silver streak on the crown
    face = ell_at(12, 13.4, 6.8, 5.6)
    for (x, y) in face: put(im, x, y, SK)
    for x in range(5, 19): put(im, x, 9, FD); put(im, x, 10, FD)         # a heavy brow
    for x in (5, 18): put(im, x, 9, OL)
    for ex in (7, 14):                                                   # eyes
        for (dx, dy) in ((0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1)): put(im, ex + dx, 11 + dy, EY)
        put(im, ex, 11, WH)
    muzzle = ell_at(12, 16.8, 5.2, 3.8)
    for (x, y) in muzzle: put(im, x, y, SKL)
    for (x, y) in ((10, 14), (13, 14)): put(im, x, y, SKD)                           # nostrils
    for x in range(8, 16): put(im, x, 17, SKD)                                       # a wide mouth line
    for x in range(9, 15): put(im, x, 18, RD)
    for x in (9, 14): put(im, x, 18, WH)                                             # fangs
    for x in range(9, 15): put(im, x, 19, SKD)
    return im

icon_primary().save(f"{OUT}/Icons/McGregor-Gorilla-Primary.png")
icon_secondary().save(f"{OUT}/Icons/McGregor-Gorilla-Secondary.png")
icon_special().save(f"{OUT}/Icons/McGregor-Gorilla-Special.png")

if PREVIEW:
    k = 8
    sheet = Image.new("RGBA", (6 * (C + 2) * k, 2 * (C + 2) * k), (196, 178, 146, 255))
    for r, ims in enumerate((idle, run)):
        for c, im in enumerate(ims):
            sheet.alpha_composite(im.resize((C * k, C * k), Image.NEAREST), (c * (C + 2) * k, r * (C + 2) * k))
    sheet.save(PREVIEW)
