"""Grablin Fur Hat gear art (0.3.3): a Phrygian cap, hand-laid out per direction on the standing body's canvas,
for art/gear/grablin_hat/head_<dir>.png. Columns are x 10 to 25, rows from y 1. West is east turned round.
Usage: make_hat_art.py <out folder>"""
import os, sys
from PIL import Image
OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
PAL = {'o': (24, 36, 20), 'D': (44, 68, 36), 'M': (65, 98, 45), 'L': (91, 130, 54), 'H': (127, 163, 71),
       'B': (34, 52, 28), 's': (127, 163, 71)}
# Front and back: the soft crown with its tip folded forward over the top, a rounded lump to one side.
SOUTH = ["................",
         ".....oooo.......",
         "....oLHMMo......",
         "...oLHMMMMoo....",
         "...oLMMMMMMDo...",
         "...oLHMMMMMDo...",
         "...oLMMMMMMDo...",
         "...oBsBBsBBBo..."]
# Side on: the tip curls forward over the brow and droops down in front of it.
EAST = ["......ooo.......",
        ".....oLMMoo.....",
        "....oLHMMMMo....",
        "....oLMMMMMDo...",
        "...oLHMMMMMMDo..",
        "...oLMMMMMMoMDo.",
        "...oLMMMMMMooDDo",
        "..oBsBBsBBBo.oo."]
NORTH = ["................",
         ".......oooo.....",
         "......oMMHLo....",
         "....ooMMMMHLo...",
         "...oDMMMMMMLo...",
         "...oDMMMMMHLo...",
         "...oDMMMMMMLo...",
         "..oBBsBBsBBBBo.."]
NOISE = [(5, 4), (8, 5), (6, 6), (9, 3)]

def draw(rows, mirror=False):
    img = Image.new('RGBA', (36, 36), (0, 0, 0, 0))
    for r, line in enumerate(rows):
        for c, ch in enumerate(line):
            if ch == '.': continue
            if mirror: ch = {'L': 'D', 'D': 'L', 'H': 'M'}.get(ch, ch)
            x = 10 + (15 - c if mirror else c)
            img.putpixel((x, 1 + r), PAL[ch] + (255,))
    return img

draw(SOUTH).save(os.path.join(OUT, 'head_south.png'))
draw(EAST).save(os.path.join(OUT, 'head_east.png'))
draw(NORTH).save(os.path.join(OUT, 'head_north.png'))
draw(EAST, mirror=True).save(os.path.join(OUT, 'head_west.png'))
icon = Image.new('RGBA', (16, 16), (0, 0, 0, 0))
for r, line in enumerate(SOUTH):
    for c, ch in enumerate(line):
        if ch != '.': icon.putpixel((c + 1, r + 5), PAL[ch] + (255,))
icon.save(os.path.join(OUT, '..', '..', 'icon_grablin_fur_hat.png'))
print('ok')
