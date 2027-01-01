"""NOTE (0.5.2): the stars in the game are now PixelLab art (8 frames of 32x32, made on Miller's PC, kept in
D:\\Code Projects\\DriftlandersArt\\quest-stars). Running this OVERWRITES them with the plain stand-ins.

Quest stars (Miller, 0.5.2): a faceted 3D star turning about its upright axis, as strips of square frames.

  python3 tools/make_quest_stars.py

writes src/Driftlanders.Client/art/ui/quest_star_{gold,silver,green}.png: FRAMES frames of SIZE x SIZE, side by side,
one half turn (the star looks the same from behind, so the strip loops). These are stand-ins drawn by this script;
a PixelLab strip of the same layout dropped over a file replaces it.
"""
import math, os
import numpy as np
from PIL import Image

SIZE, FRAMES, SS = 18, 16, 12          # frame size, frames in a half turn, supersampling
OUT = os.path.join(os.path.dirname(__file__), "..", "src", "Driftlanders.Client", "art", "ui")

# Shades from darkest to lightest, then the outline.
PALETTES = {
    "gold":   ([(122, 74, 18), (176, 116, 24), (226, 168, 40), (250, 214, 84), (255, 244, 170)], (58, 34, 10)),
    "silver": ([(84, 92, 110), (128, 138, 156), (176, 186, 202), (216, 224, 234), (250, 252, 255)], (38, 42, 56)),
    "green":  ([(20, 104, 44), (34, 156, 58), (72, 206, 76), (150, 240, 110), (226, 255, 190)], (10, 52, 30)),
}

def star_mesh():
    """A five-pointed star whose middle stands proud on both faces: 20 triangles."""
    outer, inner, depth = 1.0, 0.45, 0.34
    rim = []
    for i in range(10):
        a = math.pi / 2 + i * math.pi / 5
        r = outer if i % 2 == 0 else inner
        rim.append((r * math.cos(a), r * math.sin(a), 0.0))
    tris = []
    for z in (depth, -depth):
        for i in range(10):
            tris.append(((0.0, 0.0, z), rim[i], rim[(i + 1) % 10]))
    return np.array(tris)

def render(angle):
    n = SIZE * SS
    tris = star_mesh()
    c, s = math.cos(angle), math.sin(angle)
    rot = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    tilt = math.radians(12)                                   # seen from a little above
    ct, st = math.cos(tilt), math.sin(tilt)
    rot = np.array([[1, 0, 0], [0, ct, -st], [0, st, ct]]) @ rot
    tris = tris @ rot.T
    light = np.array([-0.45, 0.65, 0.62]); light /= np.linalg.norm(light)
    zbuf = np.full((n, n), -1e9); shade = np.full((n, n), -1, dtype=int)
    scale = n * 0.44
    ys, xs = np.mgrid[0:n, 0:n]
    px = (xs + 0.5 - n / 2) / scale; py = -(ys + 0.5 - n / 2 - n * 0.02) / scale
    for t in tris:
        a, b, cc = t
        nrm = np.cross(b - a, cc - a)
        ln = np.linalg.norm(nrm)
        if ln < 1e-9: continue
        nrm /= ln
        if nrm[2] < 0: nrm = -nrm                              # both sides of a facet are lit alike
        lit = float(nrm @ light)
        level = min(4, max(0, int((lit + 0.15) * 4.6)))
        d = (b[1] - cc[1]) * (a[0] - cc[0]) + (cc[0] - b[0]) * (a[1] - cc[1])
        if abs(d) < 1e-9: continue
        w0 = ((b[1] - cc[1]) * (px - cc[0]) + (cc[0] - b[0]) * (py - cc[1])) / d
        w1 = ((cc[1] - a[1]) * (px - cc[0]) + (a[0] - cc[0]) * (py - cc[1])) / d
        w2 = 1 - w0 - w1
        inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
        z = w0 * a[2] + w1 * b[2] + w2 * cc[2]
        hit = inside & (z > zbuf)
        zbuf[hit] = z[hit]; shade[hit] = level
    # Down to pixels: a pixel is the star where a third of it is covered, in the shade most of it has.
    small = np.full((SIZE, SIZE), -1, dtype=int)
    for y in range(SIZE):
        for x in range(SIZE):
            block = shade[y * SS:(y + 1) * SS, x * SS:(x + 1) * SS].ravel()
            got = block[block >= 0]
            if len(got) >= len(block) * 0.34: small[y, x] = np.bincount(got, minlength=5).argmax()
    if (small >= 0).sum() == 0 or (small >= 0).any(axis=0).sum() < 2:   # edge on: never thinner than a two pixel blade
        cols = np.where((shade >= 0).any(axis=0))[0]
        rows = np.where((shade >= 0).any(axis=1))[0]
        mid = SIZE // 2
        for y in range(rows[0] // SS, rows[-1] // SS + 1):
            small[y, mid - 1] = 3; small[y, mid] = 1
    return small

def strip(name):
    shades, outline = PALETTES[name]
    img = Image.new("RGBA", (SIZE * FRAMES, SIZE), (0, 0, 0, 0))
    for f in range(FRAMES):
        small = render(math.pi * f / FRAMES)
        for y in range(SIZE):
            for x in range(SIZE):
                if small[y, x] >= 0: img.putpixel((f * SIZE + x, y), shades[small[y, x]] + (255,))
                elif any(0 <= y + dy < SIZE and 0 <= x + dx < SIZE and small[y + dy, x + dx] >= 0 for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    img.putpixel((f * SIZE + x, y), outline + (255,))
    os.makedirs(OUT, exist_ok=True)
    img.save(os.path.join(OUT, f"quest_star_{name}.png"))

if __name__ == "__main__":
    for name in PALETTES: strip(name)
