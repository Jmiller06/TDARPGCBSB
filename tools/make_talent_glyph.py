"""Talent panel background (Miller, 0.4.1): a stone tablet with a blank Drifter carved into it, holding a hatchet in
one hand and a torch in the other, after Miller's sketch. The lines are cut into the stone: dark grooves, shadowed
along their top left inside edge and catching light along the bottom right. Coordinates are in the sketch's
447 x 489 pixels and mapped onto the tablet with G(); TalentPanel.cs uses the same mapping for the buttons.
Usage: make_talent_glyph.py <out png>"""
import random, sys
from PIL import Image, ImageDraw

W, H = 176, 176
S = 0.40

def G(x, y):
    return ((x - 223) * S + 88, (y - 25) * S + 10)

def poly(pts):
    return [G(x, y) for x, y in pts]

random.seed(7)
mask = Image.new('L', (W, H), 0)
d = ImageDraw.Draw(mask)
LW = 3
# Head, torso, legs.
cx, cy = G(229, 75)
r = 50 * S
d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=255, width=LW)
d.rectangle([*G(185, 130), *G(277, 270)], outline=255, width=LW)
d.rectangle([*G(186, 272), *G(222, 402)], outline=255, width=LW)
d.rectangle([*G(246, 272), *G(278, 405)], outline=255, width=LW)
# Left arm (as seen) up to the hatchet; the hatchet's handle and blade.
d.polygon(poly([(180, 138), (182, 174), (103, 232), (96, 205)]), outline=255, width=LW)
d.polygon(poly([(80, 116), (88, 118), (108, 258), (96, 260)]), outline=255, width=LW)
d.polygon(poly([(36, 113), (80, 118), (78, 138), (42, 158)]), outline=255, width=LW)
# Right arm down to the torch, the torch, and its flame: a four-pointed star.
d.polygon(poly([(277, 140), (350, 196), (338, 222), (273, 176)]), outline=255, width=LW)
d.polygon(poly([(358, 150), (386, 162), (360, 266), (332, 246)]), outline=255, width=LW)
fx, fy = G(375, 122)
a, b = 13, 4
d.polygon([(fx, fy - a), (fx + b, fy - b), (fx + a, fy), (fx + b, fy + b), (fx, fy + a), (fx - b, fy + b), (fx - a, fy), (fx - b, fy - b)], outline=255, width=2)

m = mask.load()
def cut(x, y):
    return 0 <= x < W and 0 <= y < H and m[x, y] > 127

img = Image.new('RGBA', (W, H))
p = img.load()
for y in range(H):
    for x in range(W):
        # Stone: grey with a faint blue cast, speckled, a little lighter toward the top.
        n = random.randint(-7, 7) + (4 if random.random() < 0.04 else 0) - (6 if random.random() < 0.05 else 0)
        base = 100 - y * 14 // H + n
        col = (base, base + 3, base + 10)
        if cut(x, y):
            col = (40, 42, 50)
            if not cut(x - 1, y - 1): col = (26, 27, 34)          # shadow under the upper lip
            elif not cut(x + 1, y + 1): col = (118, 122, 132)     # lit lower lip
        elif cut(x + 1, y + 1) and not cut(x, y):
            col = tuple(c - 14 for c in col)                     # the cut's top edge darkens the stone above it
        p[x, y] = (*[max(0, min(255, c)) for c in col], 255)

# Worn edges: chip the tablet's corners and darken a rim.
for y in range(H):
    for x in range(W):
        edge = min(x, y, W - 1 - x, H - 1 - y)
        if edge == 0: p[x, y] = (30, 32, 40, 255)
        elif edge == 1: p[x, y] = tuple(max(0, c - 22) for c in p[x, y][:3]) + (255,)
for (x0, y0) in [(0, 0), (W - 1, 0), (0, H - 1), (W - 1, H - 1)]:
    for k in range(3):
        for j in range(3 - k):
            x = abs(x0 - k); y = abs(y0 - j)
            p[x, y] = (0, 0, 0, 0)
img.save(sys.argv[1])
print('wrote', sys.argv[1])
