#!/usr/bin/env python3
"""Compares two folders of reference screenshots: tools/compare-shots.py before after
Prints how many pixels differ per scene and exits 1 if any do."""
import sys, os
from PIL import Image, ImageChops

a, b = sys.argv[1], sys.argv[2]
bad = 0
for name in sorted(os.listdir(a)):
    if not name.endswith(".png"): continue
    pb = os.path.join(b, name)
    if not os.path.exists(pb):
        print(f"{name}: MISSING"); bad += 1; continue
    ia, ib = Image.open(os.path.join(a, name)).convert("RGB"), Image.open(pb).convert("RGB")
    if ia.size != ib.size:
        print(f"{name}: size {ia.size} vs {ib.size}"); bad += 1; continue
    diff = ImageChops.difference(ia, ib)
    n = sum(diff.convert('L').point(lambda v: 255 if v else 0).histogram()[255:])
    print(f"{name}: {'same' if n == 0 else f'{n} pixels differ, box {diff.getbbox()}'}")
    bad += n > 0
sys.exit(1 if bad else 0)
