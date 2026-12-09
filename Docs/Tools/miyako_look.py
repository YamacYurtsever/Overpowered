"""Miyako (from Powerpuff Girls Z): recolors the old pink Miley sprites to her blue, blue eyes, red bows and a twin tail.
Usage: python3 Docs/Tools/miyako_look.py <Art folder> [out folder]  (reads the Miyako sprites in place unless an out folder is given)"""
import sys, os, glob
from PIL import Image
ART = sys.argv[1]; OUT = sys.argv[2] if len(sys.argv) > 2 else None
BLUE = {(232, 92, 160): (66, 150, 232), (255, 160, 205): (156, 210, 255), (176, 56, 118): (36, 90, 170)}   # dress: base, light, dark
EYE = (52, 120, 226)
HAIR, HAIRD = (252, 206, 74), (214, 160, 40)
RED, REDL, REDD = (224, 38, 52), (255, 122, 122), (140, 16, 34)
BLK = (0, 0, 0, 255)

def look(im):
    im = im.convert("RGBA"); px = im.load()
    for y in range(16):
        for x in range(16):
            p = px[x, y]
            if p[3] and p[:3] in BLUE: px[x, y] = BLUE[p[:3]] + (255,)
            elif p[3] and p[:3] == (30, 30, 40): px[x, y] = EYE + (255,)       # blue eyes
            elif p[3] and p[:3] == (250, 212, 90): px[x, y] = HAIR + (255,)
            elif p[3] and p[:3] == (212, 160, 52): px[x, y] = HAIRD + (255,)
    def put(x, y, c):
        if 0 <= x < 16 and 0 <= y < 16: px[x, y] = c + (255,) if len(c) == 3 else c
    # the twin tail hangs behind her (left), with an outline
    for y in range(6, 13): put(0, y, (0, 0, 0)); put(1, y, HAIR if y < 11 else HAIRD)
    put(0, 5, (0, 0, 0)); put(1, 13, (0, 0, 0)); put(0, 13, (0, 0, 0)); put(1, 12, HAIRD)
    # red bow at the root of the tail
    for (x, y) in ((0, 3), (1, 3), (0, 4), (1, 4), (2, 4), (1, 5), (2, 5), (3, 3)): put(x, y, RED)
    put(1, 4, REDD); put(0, 3, REDL)
    for (x, y) in ((0, 2), (1, 2), (2, 2), (3, 2), (4, 3), (3, 4), (3, 5), (0, 5), (2, 3)): 
        if px[x, y][3] == 0: put(x, y, (0, 0, 0))
    # a second, small bow on the front of the head
    for (x, y) in ((10, 2), (11, 2), (11, 3)): put(x, y, RED)
    put(10, 2, REDL)
    return im

for sub in ("Miyako/Idle/Miyako-Idle-*.png", "Miyako/Running/Miyako-Running-*.png"):
    for f in sorted(glob.glob(os.path.join(ART, sub))):
        out = look(Image.open(f))
        dst = os.path.join(OUT, os.path.relpath(f, ART)) if OUT else f
        os.makedirs(os.path.dirname(dst), exist_ok=True); out.save(dst)
