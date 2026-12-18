import sys, os
from PIL import Image
BODY = sys.argv[1]; OUT = sys.argv[2]
F = 36
INK = (24,36,20,255); DARK=(44,68,36,255); MID=(65,98,45,255); LIGHT=(91,130,54,255); HI=(127,163,71,255)
CLASP=(214,196,120,255); CLASPD=(150,120,70,255)
MOVES = ['', 'walk', 'run', 'crouch', 'crouch_walk', 'swing']
DIRS = ['south','east','north','west']

def noise(x,y):
    h = (x*374761393 + y*668265263) & 0xffffffff
    h = (h ^ (h >> 13)) * 1274126177 & 0xffffffff
    return (h ^ (h>>16)) & 0xff

def analyse(img, f):
    rows = {}
    for y in range(F):
        xs = [x for x in range(F) if img.getpixel((f*F+x,y))[3] > 40]
        if xs: rows[y] = (min(xs), max(xs), len(xs))
    top = min(rows); bottom = max(rows)
    # neck: narrowest row between top+6 and top+12
    cand = [y for y in range(top+6, top+13) if y in rows]
    neck = min(cand, key=lambda y: (rows[y][1]-rows[y][0], -y))
    return rows, top, bottom, neck

def shade(mask, ax, ay, soft_bottom=False):
    """mask: set of (x,y). Returns dict pixel->colour, texture anchored at (ax, ay)."""
    out = {}
    for (x,y) in mask:
        side = any((x+dx,y) not in mask for dx in (1,-1)) or (x,y-1) not in mask
        below = (x,y+1) not in mask
        if side or (below and not soft_bottom): out[(x,y)] = INK; continue
        if below: out[(x,y)] = DARK; continue
        if (x,y-2) not in mask and soft_bottom: out[(x,y)] = HI if noise(x-ax,1) % 2 else LIGHT; continue
        n = noise(x-ax, (y-ay)//2)
        c = MID
        if n < 50: c = LIGHT
        elif n > 215: c = DARK
        out[(x,y)] = c
    return out

def put(img, f, px):
    for (x,y),c in px.items():
        if 0 <= x < F and 0 <= y < F: img.putpixel((f*F+x, y), c)

def make(d, move, body):
    n = body.width // F
    back = Image.new('RGBA', body.size, (0,0,0,0)); sh = Image.new('RGBA', body.size, (0,0,0,0))
    for f in range(n):
        rows, top, bottom, neck = analyse(body, f)
        y0 = neck + 1
        speed = {'walk':1, 'run':2, 'crouch_walk':1}.get(move, 0)
        phase = f / max(1, n)
        import math
        wave = math.sin(phase * math.tau)
        hem = min(y0 + 13, bottom - 2)
        if move.startswith('crouch'): hem = min(hem, bottom - 1)
        tl, tr, _ = rows[y0+1]
        cx = (tl + tr) / 2
        mask = set()
        if d in ('south','north'):
            for y in range(y0, hem + 1):
                t = (y - y0) / max(1, hem - y0)
                hw = 4.5 + t * 2.5 if d == 'north' else 5.5 + t * 2.5
                if speed and d=='south': hw += 0.5*abs(wave)
                l = int(round(cx - hw)); r = int(round(cx + hw))
                for x in range(l, r + 1): mask.add((x,y))
            # ragged hem: tufts
            for x in range(int(cx-9), int(cx+10)):
                if (x, hem) in mask and noise(x - int(cx), 7) % 3 == 0: mask.add((x, hem+1))
            # front view: only the parts behind the body peek out, so trim the top corners into the shoulders
            px = shade(mask, int(cx), y0)
            if d == 'north':
                # a seam down the middle and folds
                for y in range(y0+3, hem):
                    if (int(cx), y) in px and px[(int(cx),y)] != INK: px[(int(cx),y)] = DARK
            put(back, f, px)
        else:
            east = d == 'east'
            # back edge of the torso at shoulder height (east faces right: back is on the left)
            bl = rows[y0+2][0] if east else rows[y0+2][1]
            for y in range(y0, hem + 1):
                t = (y - y0) / max(1, hem - y0)
                ext = 1.5 + t * (2 + speed * 1.2 + (0.8*wave*t if speed else 0))
                lift = 0
                if east:
                    l = int(round(bl - ext)); r = bl + 3
                else:
                    l = bl - 3; r = int(round(bl + ext))
                for x in range(l, r + 1): mask.add((x, y))
            # a running cloak lifts at the back corner
            if speed == 2:
                corner = min(mask, key=lambda p: p[0]) if east else max(mask, key=lambda p: p[0])
            for x in range(F):
                if (x, hem) in mask and noise(x, 9) % 3 == 0: mask.add((x, hem+1))
            put(back, f, shade(mask, int(bl), y0))
        # shoulders: a fur ruff about the neck and over the shoulders
        ruff = set()
        sl, sr, _ = rows[y0+1]
        if d in ('south','north'):
            for x in range(sl - 1, sr + 2):
                ruff.add((x, y0)); ruff.add((x, y0+1))
                if sl <= x <= sr: ruff.add((x, y0+2))
            for x in range(sl+1, sr):
                if noise(x - sl, 3) % 2 == 0: ruff.add((x, y0-1))
            px = shade(ruff, sl, y0, soft_bottom=True)
            if d == 'south':
                m = int(round((sl+sr)/2))
                # the ruff is open at the front: a clasp of bone where it ties
                px[(m, y0+2)] = CLASP; px[(m-1, y0+2)] = CLASPD if (m-1,y0+2) in px else px.get((m-1,y0+2), CLASPD)
            put(sh, f, px)
        else:
            east = d == 'east'
            l, r, _ = rows[y0+1]
            for x in range(l - (1 if east else 0), r + (0 if east else 1) + 1):
                ruff.add((x, y0)); ruff.add((x, y0+1))
            for x in range(l, r+1):
                if noise(x - l, 5) % 2 == 0: ruff.add((x, y0-1))
            # the back of the ruff joins the cloak
            ruff.add(((l-1) if east else (r+1), y0+2))
            put(sh, f, shade(ruff, l, y0, soft_bottom=True))
    return back, sh

# One sprite set for the cloak, drawn on the standing body's canvas and pinned to the neck at draw time
# (PlayerDoll gear): a still picture per direction, and walk/run strips of its own flutter.
GEAR = os.path.join(OUT, 'grablin_cloak'); os.makedirs(GEAR, exist_ok=True)
for d in DIRS:
    stand = Image.open(os.path.join(BODY, f'base_{d}.png')).convert('RGBA')
    for m, frames in (('', 1), ('walk', 4), ('run', 4)):
        body = Image.new('RGBA', (F * frames, F))
        for f in range(frames): body.paste(stand, (f * F, 0))
        back, sh = make(d, m, body)
        back.save(os.path.join(GEAR, f'back_{m}_{d}.png' if m else f'back_{d}.png'))
        if not m: sh.save(os.path.join(GEAR, f'shoulders_{d}.png'))

def make_crouch_side(body):
    """Side-on crouch (Miller, 0.3.3): the cloak drawn frame by frame on the crouching body, draped over the hunched
    back from the back of the head down to the seat, east-facing (back on the left). Not pinned or squashed: drawn
    where the body frame is."""
    n = body.width // F
    out = Image.new('RGBA', body.size, (0,0,0,0))
    for f in range(n):
        rows, top, bottom, neck = analyse(body, f)
        # The back of the head: the left edge of the head rows; the cloak starts at the chin line under it.
        head_back = min(rows[y][0] for y in range(top, min(top + 5, bottom)))
        y0 = min(neck + 1, top + 6)
        hem = bottom - 2
        mask = set()
        for y in range(y0, hem + 1):
            if y not in rows: continue
            t = (y - y0) / max(1, hem - y0)
            l = rows[y][0] - (1 if t > 0.35 else 0)
            r = head_back + 2 - int(round(t * 3))
            if y == y0: l = max(l, head_back - 4)
            for x in range(l, max(l, r) + 1): mask.add((x, y))
        # The white shorts poke up over the back in some steps: the cloak covers them too.
        for y in range(top + 3, hem + 1):
            for x in range(0, head_back + 3):
                c = body.getpixel((f * F + x, y))
                if c[3] > 40 and min(c[:3]) > 190:
                    for dx in (-1, 0, 1):
                        for dy in (-1, 0, 1): mask.add((x + dx, y + dy))
        for x in range(F):
            if (x, hem) in mask and noise(x, 11) % 3 == 0: mask.add((x, hem + 1))
        put(out, f, shade(mask, head_back, y0))
    return out

def flip_frames(img):
    out = Image.new('RGBA', img.size, (0,0,0,0))
    for f in range(img.width // F):
        out.paste(img.crop((f*F, 0, f*F+F, F)).transpose(Image.FLIP_LEFT_RIGHT), (f*F, 0))
    return out

for m in ('crouch', 'crouch_walk'):
    for d in ('east', 'west'):
        body = Image.open(os.path.join(BODY, f'base_{m}_{d}.png')).convert('RGBA')
        art = make_crouch_side(body if d == 'east' else flip_frames(body))
        (art if d == 'east' else flip_frames(art)).save(os.path.join(GEAR, f'back_{m}_{d}.png'))
print('ok')
