# Ada's first-version art (M15), drawn in code. Usage: python3 ada_art.py <Art dir> <out dir> (the ball and the lick icon)
import sys, os
from PIL import Image
ART, OUT = sys.argv[1], sys.argv[2]
os.makedirs(f"{OUT}/../Icons", exist_ok=True)

# Ada herself, her dogs and the dog icons are drawn by ada_dogs.py.

def draw(rows, pal, size=16, top=0, left=0):
    im = Image.new("RGBA", (size, size), (0,0,0,0))
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch != '.': im.putpixel((left + x, top + y), pal[ch] + (255,))
    return im

# --- tennis ball (yellow-green with a white seam) and its red look before exploding ---
BALL = ["..oooo..",
        ".oyywyo.",
        "oyywyyyo",
        "oywyyyGo",
        "oyyyyyGo",
        "oywyyGGo",
        ".oywGGo.",
        "..oooo.."]
draw(BALL, {'o':(40,46,10),'y':(206,232,62),'G':(160,190,40),'w':(250,250,235)}, top=4, left=4).save(f"{OUT}/Ball.png")
draw(BALL, {'o':(60,10,10),'y':(240,72,56),'G':(190,40,36),'w':(255,220,210)}, top=4, left=4).save(f"{OUT}/Ball-Red.png")

# --- icons (24x24) ---
def up(im, k):  # nearest upscale of a 16x16 into the middle of a 24x24
    big = im.resize((im.width * k // 2, im.height * k // 2), Image.NEAREST)
    out = Image.new("RGBA", (24, 24), (0,0,0,0)); out.alpha_composite(big, ((24 - big.width)//2, (24 - big.height)//2)); return out
ball = Image.open(f"{OUT}/Ball.png")
up(ball, 3).save(f"{OUT}/../Icons/Ada-Primary.png")
# the big labrador's lick while she is inside it (a tongue)
TONGUE = ["..oooooooo..",
          ".otttTtttto.",
          ".otttotttto.",
          ".otttotttto.",
          ".otttotttto.",
          "..ottottto..",
          "...otttto...",
          "....oooo...."]
# (the lab's bite icon, Ada-Lick, is drawn by ada_dogs.py now)
print("ok")
