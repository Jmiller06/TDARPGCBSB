"""Generates the placeholder pixel art in game/art/.

Run from the repository root:  python tools/make_placeholder_art.py
Needs Pillow (pip install pillow). Replace these files with real art
(PixelLab or an asset pack) whenever you like; keep the same sizes and
tile order and nothing else needs to change.
"""
import math
import os
import random

from PIL import Image

OUT = os.path.join(os.path.dirname(__file__), "..", "game", "art")
T = 16

# A small palette built around the Drift's sky.
GRASS = [(92, 160, 88), (106, 176, 96), (80, 142, 80)]
GRASS_DARK = [(62, 122, 78), (70, 134, 84), (54, 108, 72)]
DIRT = [(150, 112, 78), (164, 124, 86), (136, 100, 70)]
STONE = [(132, 136, 148), (148, 152, 162), (116, 120, 134)]
EARTH = [(112, 80, 62), (98, 70, 56), (124, 90, 68)]
ROOT = (78, 56, 48)
FLOWER = [(236, 214, 120), (236, 150, 170), (210, 226, 250)]


def noise_tile(colors, rng, speckle=0.35):
    img = Image.new("RGBA", (T, T), colors[0] + (255,))
    px = img.load()
    for y in range(T):
        for x in range(T):
            if rng.random() < speckle:
                px[x, y] = rng.choice(colors[1:]) + (255,)
    return img


def tiles():
    rng = random.Random(7)
    sheet = Image.new("RGBA", (T * 8, T), (0, 0, 0, 0))

    grass = noise_tile(GRASS, rng)
    sheet.paste(grass, (0, 0))
    sheet.paste(noise_tile(GRASS_DARK, rng), (T, 0))

    flowers = noise_tile(GRASS, rng)
    fp = flowers.load()
    for _ in range(3):
        x, y = rng.randrange(2, T - 2), rng.randrange(2, T - 2)
        c = rng.choice(FLOWER) + (255,)
        for dx, dy in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
            fp[x + dx, y + dy] = c if (dx, dy) != (0, 0) else (250, 240, 200, 255)
    sheet.paste(flowers, (T * 2, 0))

    sheet.paste(noise_tile(DIRT, rng), (T * 3, 0))

    stone = noise_tile(STONE, rng, 0.25)
    sp = stone.load()
    for x in range(T):  # a couple of cracks
        sp[x, 5 + (x // 4) % 2] = (100, 104, 118, 255)
    sheet.paste(stone, (T * 4, 0))

    # Cliff face: the island's earthy underside, seen from above just
    # past its southern edge. Grass lip on top, then layered earth.
    cliff = Image.new("RGBA", (T, T), (0, 0, 0, 0))
    cp = cliff.load()
    for y in range(T):
        for x in range(T):
            if y < 2:
                cp[x, y] = GRASS[2] + (255,)
            else:
                band = EARTH[(y // 4) % 3]
                if rng.random() < 0.15:
                    band = EARTH[rng.randrange(3)]
                cp[x, y] = band + (255,)
    sheet.paste(cliff, (T * 5, 0))

    # Lower cliff: earth tapering into dangling roots and transparency.
    lower = Image.new("RGBA", (T, T), (0, 0, 0, 0))
    lp = lower.load()
    for x in range(T):
        depth = int(6 + 6 * (0.5 + 0.5 * math.sin(x * 1.3)) + rng.randrange(3))
        for y in range(min(depth, T)):
            lp[x, y] = EARTH[1] + (255,)
        if rng.random() < 0.3:
            for y in range(depth, min(depth + rng.randrange(2, 5), T)):
                lp[x, y] = ROOT + (255,)
    sheet.paste(lower, (T * 6, 0))

    sheet.save(os.path.join(OUT, "tiles.png"))


def player():
    # Greyscale so the game can tint each player a different colour.
    # Feet at the bottom centre; the game anchors the sprite there.
    rows = [
        "................",
        "......####......",
        ".....#oooo#.....",
        "....#oowwoo#....",
        "....#owkwko#....",
        "....#owwwwo#....",
        ".....#oooo#.....",
        "....##cccc##....",
        "...#cccccccc#...",
        "...#cccccccc#...",
        "...#ccbbbbcc#...",
        "....#cccccc#....",
        "....#cc##cc#....",
        "....#dd#.#dd#...",
        "....###..###....",
        "................",
    ]
    colors = {
        "#": (30, 30, 40, 255),
        "o": (200, 200, 205, 255),   # hood
        "w": (250, 228, 205, 255),   # face (not tinted much once modulated)
        "k": (30, 30, 40, 255),      # eyes
        "c": (235, 235, 240, 255),   # cloak, takes the tint
        "b": (150, 150, 160, 255),   # belt
        "d": (90, 90, 100, 255),     # boots
    }
    img = Image.new("RGBA", (T, T), (0, 0, 0, 0))
    px = img.load()
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch in colors:
                px[x, y] = colors[ch]
    img.save(os.path.join(OUT, "player.png"))


def clouds():
    # Soft, tileable cloud puffs drawn as stacked pixel ellipses.
    w, h = 320, 180
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    px = img.load()
    rng = random.Random(3)
    puffs = [(rng.uniform(0, w), rng.uniform(0, h), rng.uniform(14, 34)) for _ in range(26)]
    for y in range(h):
        for x in range(w):
            a = 0.0
            for cx, cy, r in puffs:
                # wrap distance so the texture tiles seamlessly
                dx = min(abs(x - cx), w - abs(x - cx))
                dy = min(abs(y - cy), h - abs(y - cy)) * 1.8
                d = math.hypot(dx, dy) / r
                if d < 1:
                    a = max(a, 1 - d)
            if a > 0:
                # posterise to keep the pixel-art look
                level = 0.75 if a > 0.45 else (0.45 if a > 0.2 else 0.2)
                shade = 255 if a > 0.45 else 236
                px[x, y] = (shade, shade, 255, int(255 * level))
    img.save(os.path.join(OUT, "clouds.png"))


def light():
    s = 128
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    px = img.load()
    for y in range(s):
        for x in range(s):
            d = math.hypot(x - s / 2 + 0.5, y - s / 2 + 0.5) / (s / 2)
            if d < 1:
                v = (1 - d) ** 1.5
                # banded falloff reads as pixel art
                v = round(v * 6) / 6
                px[x, y] = (255, 255, 255, int(255 * v))
    img.save(os.path.join(OUT, "light.png"))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    tiles()
    player()
    clouds()
    light()
    print("wrote art to", os.path.abspath(OUT))
