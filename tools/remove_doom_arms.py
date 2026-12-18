"""Doom Dropper without its arms (Miller, 0.3.3): the flexing biceps come off the skull in every picture.

The arms are thin limbs on a big round skull, so a morphological opening of each frame's shape (shrink by R pixels,
grow back) keeps the skull and drops the arms; the largest piece left is the skull. Where an arm was cut away the
skull's edge gets the black outline. Rewrites src/Driftlanders.Client/art/mobs/doom_dropper*.png in place; the
originals are in git history. Run from the repo root.
"""
import glob
from PIL import Image

R = 7
STUMP = 0.5
OUTLINE = (12, 12, 14, 255)


def frame(im, x0, size):
    w = h = size
    solid = [[im.getpixel((x0 + x, y))[3] > 0 for x in range(w)] for y in range(h)]

    def erode(m, r):
        return [[all(0 <= y + dy < h and 0 <= x + dx < w and m[y + dy][x + dx]
                     for dy in range(-r, r + 1) for dx in range(-r, r + 1) if dx * dx + dy * dy <= r * r + 1)
                 for x in range(w)] for y in range(h)]

    def dilate(m, r):
        return [[any(0 <= y + dy < h and 0 <= x + dx < w and m[y + dy][x + dx]
                     for dy in range(-r, r + 1) for dx in range(-r, r + 1) if dx * dx + dy * dy <= r * r + 1)
                 for x in range(w)] for y in range(h)]

    core = dilate(erode(solid, R), R)
    # The largest piece is the skull.
    seen, best = set(), []
    for y in range(h):
        for x in range(w):
            if core[y][x] and (x, y) not in seen:
                stack, comp = [(x, y)], []
                seen.add((x, y))
                while stack:
                    cx, cy = stack.pop()
                    comp.append((cx, cy))
                    for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                        if 0 <= nx < w and 0 <= ny < h and core[ny][nx] and (nx, ny) not in seen:
                            seen.add((nx, ny)); stack.append((nx, ny))
                if len(comp) > len(best):
                    best = comp
    keep = set(best)
    # The stumps of the shoulders stay as little knobs at the sides: columns at either edge much shorter than the
    # skull is tall go too.
    cols = {}
    for x, y in keep:
        cols.setdefault(x, []).append(y)
    tall = max(len(v) for v in cols.values())
    xs = sorted(cols)
    for edge in (xs, xs[::-1]):
        for x in edge:
            if len(cols[x]) >= STUMP * tall:
                break
            keep -= {(x, y) for y in cols[x]}
    best = list(keep)
    # Grow by one so the skull's own outline stays.
    keep |= {(x + dx, y + dy) for x, y in best for dx in (-1, 0, 1) for dy in (-1, 0, 1)
             if 0 <= x + dx < w and 0 <= y + dy < h and solid[y + dy][x + dx]}
    out = {}
    for y in range(h):
        for x in range(w):
            if (x, y) not in keep:
                out[(x, y)] = (0, 0, 0, 0)
            elif any((nx, ny) not in keep for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1))):
                out[(x, y)] = OUTLINE if im.getpixel((x0 + x, y))[3] > 0 else (0, 0, 0, 0)
    for (x, y), c in out.items():
        im.putpixel((x0 + x, y), c)


for path in sorted(glob.glob("src/Driftlanders.Client/art/mobs/doom_dropper*.png")):
    im = Image.open(path).convert("RGBA")
    size = im.height
    for f in range(im.width // size):
        frame(im, f * size, size)
    im.save(path)
    print("cleaned", path)
