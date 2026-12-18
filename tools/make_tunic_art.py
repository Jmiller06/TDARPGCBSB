"""Leather Tunic gear art (0.3.3): one picture per direction on the standing body's canvas, made from the body's
own standing frames, for art/gear/leather_tunic/top_<dir>.png. Usage: make_tunic_art.py <body folder> <out folder>"""
import os, sys
from PIL import Image
BODY, OUT = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
F = 36
INK = (38, 24, 16, 255); DARK = (72, 44, 26, 255); MID = (98, 62, 36, 255); LIGHT = (124, 82, 48, 255); HI = (150, 104, 62, 255)
BELT = (48, 30, 20, 255); BUCKLE = (214, 196, 120, 255); LACE = (226, 210, 160, 255)

def noise(x, y):
    h = (x * 374761393 + y * 668265263) & 0xffffffff
    h = (h ^ (h >> 13)) * 1274126177 & 0xffffffff
    return (h ^ (h >> 16)) & 0xff

def white(c): return c[3] > 40 and min(c[:3]) > 150
def opaque(c): return c[3] > 40

for d in ('south', 'east', 'north', 'west'):
    body = Image.open(os.path.join(BODY, f'base_{d}.png')).convert('RGBA')
    px = lambda x, y: body.getpixel((x, y)) if 0 <= x < F and 0 <= y < F else (0, 0, 0, 0)
    rows = {y: [x for x in range(F) if opaque(px(x, y))] for y in range(F)}
    top = min(y for y in rows if rows[y])
    cand = [y for y in range(top + 6, top + 13) if rows[y]]
    neck = min(cand, key=lambda y: (max(rows[y]) - min(rows[y]), -y))
    y0 = neck + 1
    # Down over the top of the shorts, no further, and straight at the sides (Miller: less like a skirt).
    nwhite = lambda y: sum(1 for x in range(F) if white(px(x, y)))
    low = max(y for y in range(F - 4) if nwhite(y) >= 2)
    hip = low
    while nwhite(hip - 1) > 0: hip -= 1
    hem = hip + 1
    start = y0 + 1
    mask = set()
    for y in range(start, hem + 1):
        for x in rows[y]: mask.add((x, y))
    belt = start + round((hem - start) * 0.55)
    xs = [x for (x, y) in mask if y == start + 1]
    cx = (min(xs) + max(xs)) // 2 if xs else F // 2
    img = Image.new('RGBA', (F, F), (0, 0, 0, 0))
    for (x, y) in mask:
        edge = any((x + dx, y + dy) not in mask for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if not (dy == -1 and y == start))
        if edge: c = INK
        elif y == belt: c = BELT
        else:
            l, r = min(xx for (xx, yy) in mask if yy == y), max(xx for (xx, yy) in mask if yy == y)
            t = (x - l) / max(1, r - l)
            c = LIGHT if t < 0.3 else DARK if t > 0.75 else MID
            n = noise(x, y)
            if n < 30: c = HI if c == LIGHT else LIGHT
            elif n > 230: c = DARK
        img.putpixel((x, y), c)
    if d == 'south':
        # laced up the front, with a buckle on the belt
        for y in range(start + 1, belt):
            if (cx, y) in mask: img.putpixel((cx, y), LACE if (y - start) % 2 else DARK)
        if (cx, belt) in mask: img.putpixel((cx, belt), BUCKLE)
    if d == 'north':
        for y in range(start + 2, hem):
            if (cx, y) in mask and y != belt: img.putpixel((cx, y), DARK)
    img.save(os.path.join(OUT, f'top_{d}.png'))
print('ok')
