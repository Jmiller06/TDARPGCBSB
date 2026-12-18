"""Survivor Boots art (0.3.3): feet move with the body, so this recolours the body's own frames, every move and
direction, into art/player/shoes/survivor_boots[_<move>]_<dir>.png: the bare feet and ankles become leather boots
with a cuff of green Grablin fur on top; the outline stays the body's.
Usage: make_boots_art.py <body folder> <out folder>"""
import os, sys
from PIL import Image
BODY, OUT = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
F = 36
DARK = (58, 36, 22, 255); MID = (84, 54, 32, 255); LIGHT = (110, 72, 42, 255)
FUR = (96, 128, 58, 255); FUR_LIGHT = (128, 160, 78, 255)
TALL = 4  # rows above the lowest pixel of each column: 3 of boot, then the fur cuff

def lum(c): return 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2]
def white(c): return c[3] > 40 and min(c[:3]) > 150
def skin(c): return c[3] > 40 and min(c[:3]) <= 150 and max(c[:3]) >= 70 and c[0] > c[2] + 20

for name in sorted(os.listdir(BODY)):
    if not name.startswith('base_') or not name.endswith('.png'): continue
    body = Image.open(os.path.join(BODY, name)).convert('RGBA')
    out = Image.new('RGBA', body.size, (0, 0, 0, 0))
    for f in range(body.width // F):
        px = lambda x, y: body.getpixel((f * F + x, y))
        rows = [y for y in range(F) if any(px(x, y)[3] > 40 for x in range(F))]
        if not rows: continue
        bottom = max(rows)
        nwhite = lambda y: sum(1 for x in range(F) if white(px(x, y)))
        low = max(y for y in range(bottom - 2) if nwhite(y) >= 2)  # lowest row of the shorts
        for x in range(F):
            col = [y for y in range(F) if px(x, y)[3] > 40]
            if not col: continue
            foot = max(col)
            if foot < bottom - 8: continue  # an arm or a hand, not a leg
            for y in range(max(low + 1, foot - TALL), foot):
                c = px(x, y)
                if not skin(c): continue
                if y == foot - TALL: n = FUR_LIGHT if lum(c) > 140 else FUR
                else: n = LIGHT if lum(c) > 150 else MID if lum(c) > 115 else DARK
                out.putpixel((f * F + x, y), n)
    out.save(os.path.join(OUT, name.replace('base', 'survivor_boots')))
print('ok')

# The icon: one boot side on, toe to the right, with the fur cuff.
ICON = [
    "...gGGGg........",
    "...gGgGg........",
    "...oLLLo........",
    "...oLMMo........",
    "...oLMMo........",
    "...oLMMo........",
    "...oLMMMoo......",
    "...oLMMMMMoo....",
    "...oLLMMMMMMo...",
    "...ooooooooooo..",
]
PAL = {'g': FUR[:3], 'G': FUR_LIGHT[:3], 'o': (40, 24, 14), 'L': LIGHT[:3], 'M': MID[:3]}
icon = Image.new('RGBA', (16, 16), (0, 0, 0, 0))
for r, line in enumerate(ICON):
    for c, ch in enumerate(line):
        if ch != '.': icon.putpixel((c + 1, r + 3), PAL[ch] + (255,))
icon.save(os.path.join(OUT, '..', '..', 'icon_survivor_boots.png'))
