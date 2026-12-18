"""Leather Trousers art (0.3.3): legs have to move with the body, so this recolours the body's own frames, every
move and direction, into art/player/bottoms/leather_trousers[_<move>]_<dir>.png: the white shorts and the bare legs
under them become leather, down to the ankles; the outline and feet stay the body's.
Usage: make_trousers_art.py <body folder> <out folder>"""
import os, sys
from PIL import Image
BODY, OUT = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
F = 36
DARK = (72, 44, 26, 255); MID = (98, 62, 36, 255); LIGHT = (124, 82, 48, 255); HI = (150, 104, 62, 255)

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
        # The shorts: the lowest rows with white in them, clear of the feet (light soles are not shorts),
        # up to the dark waistband over them.
        nwhite = lambda y: sum(1 for x in range(F) if white(px(x, y)))
        low = max(y for y in range(bottom - 2) if nwhite(y) >= 2)
        hip = low
        while hip - 1 >= 0 and nwhite(hip - 1) > 0: hip -= 1
        for y in range(hip, bottom - 1):
            for x in range(F):
                c = px(x, y)
                if y <= low and white(c):
                    n = HI if lum(c) > 240 else LIGHT if lum(c) > 200 else MID
                elif y > low and skin(c):
                    n = LIGHT if lum(c) > 150 else MID if lum(c) > 115 else DARK
                else: continue
                out.putpixel((f * F + x, y), n)
    out.save(os.path.join(OUT, name.replace('base', 'leather_trousers')))
print('ok')
