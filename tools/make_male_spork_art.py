"""Male Spork art (Miller, 0.3.3): the female sprites with thicker, darker fur along the back and longer tusks.

Reads src/Driftlanders.Client/art/mobs/spork_*.png and writes spork_male_*.png beside them. The game draws the
male a little bigger (WorldRenderer: MaleScale), so the pictures keep the same canvas. Run from the repo root.
"""
import glob, os
from PIL import Image

ART = "src/Driftlanders.Client/art/mobs"
OUTLINE_MAX = 40          # a pixel this dark (sum of channels / 3) is the black outline
FUR_DEPTH = 3             # rows of fur under the outline that go darker
FUR = (0.55, 0.5, 0.5)    # darkening of those rows (r, g, b)
TUSK = (250, 246, 232, 255)
TUSK_TIP = (226, 214, 190, 255)


def dark(p):
    return p[3] > 0 and sum(p[:3]) / 3 < OUTLINE_MAX


def white(p):
    return p[3] > 0 and min(p[:3]) > 235


def make(src, dst, side):
    im = Image.open(src).convert("RGBA")
    w, h = im.size
    out = im.copy()
    px, po = im.load(), out.load()
    for f in range(w // h):
        x0 = f * h
        cols = [x for x in range(x0, x0 + h) if any(px[x, y][3] for y in range(h))]
        if not cols:
            continue
        lo, hi = cols[0], cols[-1]
        span = hi - lo
        # The back: the middle of the body, away from the head, ears and tail at the ends.
        for x in range(lo + span * 22 // 100, hi - span * 22 // 100 + 1):
            top = next((y for y in range(h) if px[x, y][3]), None)
            if top is None or not dark(px[x, top]):
                continue
            # Darker, coarser fur for a few rows under the outline.
            for y in range(top + 1, min(h, top + 1 + (FUR_DEPTH if side else FUR_DEPTH * 2))):
                p = px[x, y]
                if p[3] == 0 or dark(p) or white(p):
                    break
                k = FUR if (y - top + x) % 3 else (0.42, 0.38, 0.38)
                po[x, y] = (int(p[0] * k[0]), int(p[1] * k[1]), int(p[2] * k[2]), 255)
            # Thicker: the outline moves up a row, the old outline row becomes fur, with a tuft every other column.
            if side and top >= 2:   # (seen from the front or back the back is a narrow strip: darker only)
                lift = 2 if (x - lo) % 2 == 0 else 1
                for y in range(top - lift + 1, top + 1):
                    po[x, y] = (40, 24, 20, 255)
                po[x, top - lift] = px[x, top]
    # Longer tusks: each tusk grows two pixels up from its top, the tip a little duller, outlined.
    whites = [(x, y) for x in range(w) for y in range(h) if white(px[x, y])]
    for x, y in whites:
        if (x, y - 1) in whites:
            continue
        for dy, colour in ((1, TUSK), (2, TUSK_TIP)):
            if y - dy >= 0:
                po[x, y - dy] = colour
        for nx, ny in ((x - 1, y - 2), (x + 1, y - 2), (x, y - 3)):
            if 0 <= nx < w and 0 <= ny < h and po[nx, ny] not in (TUSK, TUSK_TIP) and not white(po[nx, ny]) and po[nx, ny][3] == 0:
                po[nx, ny] = (3, 2, 2, 255)
    out.save(dst)


for src in sorted(glob.glob(os.path.join(ART, "spork_*.png"))):
    name = os.path.basename(src)
    if name.startswith("spork_male_"):
        continue
    dst = os.path.join(ART, "spork_male_" + name[len("spork_"):])
    make(src, dst, name.endswith("east.png"))
    print("wrote", dst)
