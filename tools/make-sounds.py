#!/usr/bin/env python3
"""Synthesizes Driftlanders' placeholder sound effects as 22050 Hz mono 16-bit WAVs.

Usage: python3 tools/make-sounds.py [out_dir] [--samples samples_dir]
Game sounds go to src/Driftlanders.Client/sounds/ by default. With --samples,
the suggested extra sounds (not used by the game yet) are written there too.
Everything is made from noise and oscillators with fixed seeds, so the output
is the same every run. Replace any file with a recorded sound of the same name.
"""
import os, sys, wave
import numpy as np

SR = 22050

def t_of(d): return np.arange(int(SR * d)) / SR

def noise(d, rng): return rng.uniform(-1, 1, int(SR * d))

def env(n, a, d, sustain=0.0, curve=4.0):
    """Attack in seconds, then exponential-ish decay over d seconds."""
    e = np.zeros(n)
    na = max(1, int(SR * a))
    e[:na] = np.linspace(0, 1, na)
    rest = n - na
    if rest > 0:
        x = np.arange(rest) / (SR * d)
        e[na:] = sustain + (1 - sustain) * np.exp(-curve * x)
    return e

def _shape(x, gain_of):
    """Filters in the frequency domain (zero phase), with a Butterworth-like slope."""
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(spec * gain_of(f), len(x))

def lowpass(x, cut, order=4):
    return _shape(x, lambda f: 1 / np.sqrt(1 + (f / cut) ** (2 * order)))

def highpass(x, cut, order=4):
    return _shape(x, lambda f: 1 / np.sqrt(1 + (cut / np.maximum(f, 1e-3)) ** (2 * order)))

def bandpass(x, lo, hi): return lowpass(highpass(x, lo), hi)

def sweep(f0, f1, d, shape=1.0):
    t = t_of(d); k = (t / d) ** shape
    f = f0 + (f1 - f0) * k
    return np.sin(2 * np.pi * np.cumsum(f) / SR)

def pad(x, before=0.0, after=0.0):
    return np.concatenate([np.zeros(int(SR * before)), x, np.zeros(int(SR * after))])

def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out

def at(x, start, total):
    out = np.zeros(int(SR * total)); s = int(SR * start)
    m = min(len(x), len(out) - s); out[s:s + m] += x[:m]; return out

def norm(x, peak=0.9):
    m = np.max(np.abs(x)) or 1; return x / m * peak

def fade_out(x, d=0.01):
    n = min(len(x), int(SR * d)); x = x.copy(); x[-n:] *= np.linspace(1, 0, n); return x

def save(path, x, peak=0.9):
    x = fade_out(norm(x, peak))
    data = (np.clip(x, -1, 1) * 32767).astype('<i2').tobytes()
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data)

# ---------- game sounds ----------

def step(rng, bright=1.0):
    d = 0.13; n = int(SR * d)
    thud = lowpass(noise(d, rng), 260) * env(n, 0.003, 0.03, curve=5)
    grit = bandpass(noise(d, rng), 900, 2600 * bright) * env(n, 0.002, 0.04, curve=6) * 0.35
    body = np.sin(2 * np.pi * rng.uniform(70, 95) * t_of(d)) * env(n, 0.002, 0.03, curve=6) * 0.5
    return mix(thud * 2.2, grit, body)

def land(rng):
    a = step(rng, 1.2) * 1.0; b = step(rng, 1.1) * 0.85
    thump = lowpass(noise(0.25, rng), 160) * env(int(SR * 0.25), 0.004, 0.08, curve=5) * 3
    return mix(at(a, 0, 0.32), at(b, rng.uniform(0.07, 0.09), 0.32), at(thump, 0.0, 0.32))

def chop(rng):
    d = 0.32; n = int(SR * d)
    crack = bandpass(noise(d, rng), 600, 3500) * env(n, 0.001, 0.025, curve=6) * 1.4
    knock = np.zeros(n)
    for f in (rng.uniform(180, 230), rng.uniform(380, 450), rng.uniform(700, 820)):
        knock += np.sin(2 * np.pi * f * t_of(d)) * env(n, 0.001, 0.08, curve=5) / (f / 200)
    splinter = highpass(noise(d, rng), 2500) * env(n, 0.01, 0.06, curve=4) * 0.25
    return mix(crack, knock * 1.2, splinter)

def dig(rng, gravel=False):
    d = 0.42; n = int(SR * d)
    # blade push: rising scrape, then the soil lifts and spills
    scrape = bandpass(noise(d, rng), 400, 2200 if not gravel else 4500) * env(n, 0.02, 0.12, curve=3)
    thud = lowpass(noise(d, rng), 200) * env(n, 0.005, 0.06, curve=5) * 2
    spill = np.zeros(n)
    count = 6 if not gravel else 14
    for _ in range(count):
        s = rng.uniform(0.08, 0.35); g = rng.uniform(0.004, 0.02)
        grain = bandpass(noise(g, rng), 800 if not gravel else 1500, 3000 if not gravel else 7000)
        grain *= env(len(grain), 0.0005, g / 2, curve=4) * rng.uniform(0.2, 0.6)
        spill += at(grain, s, d)
    out = mix(scrape * 0.7, thud, spill * (0.8 if not gravel else 1.3))
    if gravel:  # metal blade against stones: short ringing pings
        for _ in range(3):
            f = rng.uniform(2200, 3800); s = rng.uniform(0.0, 0.12)
            ring = np.sin(2 * np.pi * f * t_of(0.15)) * env(int(SR * 0.15), 0.0005, 0.03, curve=5) * 0.35
            out = mix(out, at(ring, s, d))
    return out

def tink(rng):
    d = 0.55; n = int(SR * d)
    base = rng.uniform(1700, 2100)
    ring = np.zeros(n)
    for ratio, amp, dec in ((1, 1, 0.12), (2.76, 0.5, 0.06), (5.4, 0.25, 0.03), (1.5, 0.3, 0.09)):
        ring += np.sin(2 * np.pi * base * ratio * t_of(d)) * env(n, 0.0005, dec, curve=4) * amp
    click = highpass(noise(d, rng), 3000) * env(n, 0.0005, 0.006, curve=6) * 0.8
    chips = np.zeros(n)
    for _ in range(4):
        g = rng.uniform(0.003, 0.008); c = highpass(noise(g, rng), 2000) * 0.25
        chips += at(c, rng.uniform(0.03, 0.15), d)
    return mix(ring, click, chips)

def whistle():
    # The fall plays for about a second (SimConfig.FallDuration) before you're back on the island.
    d = 1.3; n = int(SR * d); t = t_of(d)
    f = 1500 * (380 / 1500) ** (t / d)            # exponential slide down
    vib = 1 + 0.01 * np.sin(2 * np.pi * 6 * t)
    tone = np.sin(2 * np.pi * np.cumsum(f * vib) / SR)
    rng = np.random.default_rng(7)
    air = bandpass(noise(d, rng), 500, 2500) * 0.12
    e = np.minimum(1, t / 0.08) * np.minimum(1, (d - t) / 0.35)
    return (tone * 0.8 + air) * e

def slash(rng):
    d = 0.26; n = int(SR * d); t = t_of(d)
    x = noise(d, rng)
    # moving band: low to high to low gives the swoosh
    centre = 350 + 1800 * np.sin(np.pi * t / d) ** 2
    y = np.empty(n); lo = 0.0; hi = 0.0
    for i in range(n):
        a = np.exp(-2 * np.pi * centre[i] / SR)
        hi = (1 - a) * x[i] + a * hi
        lo = (1 - a * 0.95) * hi + a * 0.95 * lo
        y[i] = hi - lo
    e = np.sin(np.pi * np.clip(t / d, 0, 1)) ** 1.5
    return y * e

def meat(rng):
    d = 0.3; n = int(SR * d)
    thud = lowpass(noise(d, rng), 180) * env(n, 0.002, 0.05, curve=5) * 2.5
    body = sweep(150, 60, d) * env(n, 0.002, 0.06, curve=5)
    squelch = bandpass(noise(d, rng), 400, 1500) * env(n, 0.01, 0.05, curve=4) * 0.6
    return mix(thud, body, squelch)

def squeal(rng, angry=False, d=None):
    d = d or (rng.uniform(0.35, 0.5) if not angry else rng.uniform(0.45, 0.6))
    n = int(SR * d); t = t_of(d)
    f0 = rng.uniform(900, 1150) if not angry else rng.uniform(650, 800)
    shape = np.sin(np.pi * np.clip(t / d, 0, 1) * 0.9 + 0.2)   # rise and fall
    f = f0 * (0.75 + 0.45 * shape) * (1 + 0.04 * np.sin(2 * np.pi * (28 if angry else 18) * t))
    ph = 2 * np.pi * np.cumsum(f) / SR
    # nasal pig-like voice: harmonics through a formant, with some breath
    v = sum(np.sin(k * ph) / k ** 0.8 for k in range(1, 9))
    v = bandpass(v, 700, 3500)
    rough = (1 + (0.6 if angry else 0.25) * np.sign(np.sin(ph * 0.5)))  # growl in the angry one
    breath = bandpass(noise(d, rng), 1500, 5000) * 0.25
    e = env(n, 0.02, d * 0.5, sustain=0.0, curve=2.0) * np.minimum(1, (d - t) / 0.06)
    out = (v * rough + breath) * e
    if angry:  # a short low grunt before the squeal
        g = lowpass(sum(np.sin(k * 2 * np.pi * np.cumsum(np.full(int(SR * 0.12), 110)) / SR) for k in range(1, 6)), 900)
        g *= env(len(g), 0.005, 0.05, curve=3)
        out = mix(g * 0.8, at(out, 0.08, d + 0.08))
    return out

def wood_thunk(rng):
    d = 0.3; n = int(SR * d)
    out = np.zeros(n)
    base = rng.uniform(140, 170)
    for ratio, amp, dec in ((1, 1, 0.07), (2.3, 0.5, 0.04), (4.1, 0.25, 0.02)):
        out += np.sin(2 * np.pi * base * ratio * t_of(d)) * env(n, 0.001, dec, curve=5) * amp
    knock = bandpass(noise(d, rng), 300, 1800) * env(n, 0.001, 0.015, curve=6) * 0.9
    return mix(out, knock)

# ---------- suggested extras (samples) ----------

def pickup():
    d = 0.14; n = int(SR * d)
    return sweep(500, 1300, d, 0.6) * env(n, 0.002, 0.05, curve=4)

def craft(rng):
    out = np.zeros(int(SR * 0.6))
    for i, s in enumerate((0.0, 0.16, 0.32)):
        out = mix(out, at(wood_thunk(rng) * 0.6, s, 0.6))
    return mix(out, at(pickup() * 0.5, 0.45, 0.6))

def eat(rng):
    out = np.zeros(int(SR * 0.7))
    for s in (0.0, 0.22, 0.44):
        g = 0.12; c = bandpass(noise(g, rng), 300, 2500) * env(int(SR * g), 0.005, 0.04, curve=3)
        out = mix(out, at(c, s + rng.uniform(0, 0.02), 0.7))
    return out

def torch_place(rng):
    whoosh = bandpass(noise(0.5, rng), 200, 1200) * env(int(SR * 0.5), 0.05, 0.2, curve=3)
    return mix(wood_thunk(rng) * 0.6, whoosh * 0.8, crackle(rng, 0.5) * 0.5)

def crackle(rng, d=2.0):
    out = bandpass(noise(d, rng), 150, 600) * 0.12
    for _ in range(int(d * 14)):
        g = rng.uniform(0.002, 0.006); c = highpass(noise(g, rng), 1500) * rng.uniform(0.2, 0.9)
        out = mix(out, at(c, rng.uniform(0, d - 0.01), d))
    return out

def tree_fall(rng):
    d = 2.0; n = int(SR * d)
    creak = sweep(140, 90, 0.9) * env(int(SR * 0.9), 0.3, 0.5, curve=1) * 0.4
    creak = bandpass(creak + 0.3 * np.sign(creak), 200, 1500)
    rustle = bandpass(noise(0.8, rng), 1500, 6000) * env(int(SR * 0.8), 0.3, 0.3, curve=2) * 0.5
    crash = lowpass(noise(1.0, rng), 250) * env(int(SR * 1.0), 0.005, 0.25, curve=4) * 2.5
    leaves = bandpass(noise(1.0, rng), 2000, 7000) * env(int(SR * 1.0), 0.005, 0.3, curve=3) * 0.5
    return mix(at(creak, 0, d), at(rustle, 0.6, d), at(crash, 1.0, d), at(leaves, 1.0, d))

def gravel_rumble(rng):
    d = 1.0
    rumble = lowpass(noise(d, rng), 120) * env(int(SR * d), 0.05, 0.4, curve=3) * 3
    return mix(rumble, dig(rng, gravel=True) * 0.8, at(dig(rng, True) * 0.6, 0.3, d))

def hurt(rng):
    d = 0.25; n = int(SR * d)
    grunt = sum(np.sin(k * 2 * np.pi * np.cumsum(np.linspace(180, 120, n)) / SR) / k for k in range(1, 7))
    return mix(lowpass(grunt, 1200) * env(n, 0.01, 0.08, curve=3), meat(rng) * 0.6)

def ui_click():
    d = 0.04; n = int(SR * d)
    return np.sin(2 * np.pi * 1800 * t_of(d)) * env(n, 0.0005, 0.008, curve=6)

def inv_open(rng):
    d = 0.25; n = int(SR * d)
    rustle = bandpass(noise(d, rng), 1200, 5000) * env(n, 0.03, 0.08, curve=3) * 0.6
    return mix(rustle, at(ui_click() * 0.5, 0.0, d))

def plant(rng):
    return mix(dig(rng) * 0.5, at(lowpass(noise(0.15, rng), 300) * env(int(SR * 0.15), 0.01, 0.05), 0.25, 0.45))

def block_break(rng):
    d = 0.5
    out = lowpass(noise(d, rng), 400) * env(int(SR * d), 0.002, 0.08, curve=4) * 2
    for _ in range(10):
        g = rng.uniform(0.005, 0.02); c = bandpass(noise(g, rng), 800, 4000) * rng.uniform(0.2, 0.6)
        out = mix(out, at(c, rng.uniform(0.02, 0.4), d))
    return out

def respawn():
    d = 1.2; t = t_of(d); n = len(t)
    out = np.zeros(n)
    for i, f in enumerate((392, 494, 587, 784)):
        s = i * 0.12; tone = np.sin(2 * np.pi * f * t_of(d - s)) * env(int(SR * (d - s)), 0.01, 0.4, curve=3)
        out = mix(out, at(tone * 0.5, s, d))
    return out

def wind(rng):
    d = 6.0; t = t_of(d)
    x = noise(d, rng); swell = 0.5 + 0.5 * np.sin(2 * np.pi * t / 3.0) ** 2
    y = bandpass(x, 200, 700) * swell + bandpass(x, 700, 1600) * 0.3 * swell ** 2
    return y * np.minimum(1, np.minimum(t, d - t) / 0.5)

def crickets(rng):
    d = 4.0; out = np.zeros(int(SR * d))
    for voice in range(3):
        f = rng.uniform(4200, 5200); off = rng.uniform(0, 0.5)
        s = off
        while s < d - 0.2:
            for p in range(3):
                g = 0.025; c = np.sin(2 * np.pi * f * t_of(g)) * np.sin(np.pi * t_of(g) / g)
                out = mix(out, at(c * (0.3 - 0.07 * voice), s + p * 0.035, d))
            s += rng.uniform(0.5, 0.9)
    return out

def birds(rng):
    d = 4.0; out = np.zeros(int(SR * d))
    for _ in range(7):
        g = rng.uniform(0.06, 0.15); f0 = rng.uniform(2500, 3500); f1 = f0 * rng.uniform(0.7, 1.5)
        c = sweep(f0, f1, g) * np.sin(np.pi * t_of(g) / g)
        s = rng.uniform(0, d - 0.3)
        out = mix(out, at(c * 0.5, s, d), at(c * 0.4, s + g + 0.03, d))
    return out

def grunt(rng):
    d = 0.3; n = int(SR * d)
    f = np.linspace(120, 95, n) * (1 + 0.05 * np.sin(2 * np.pi * 25 * t_of(d)))
    ph = 2 * np.pi * np.cumsum(f) / SR
    v = lowpass(sum(np.sin(k * ph) / k for k in range(1, 10)), 1100)
    return v * env(n, 0.02, 0.12, curve=2)

def snuffle(rng):
    d = 1.0; out = np.zeros(int(SR * d))
    for i in range(5):
        g = rng.uniform(0.05, 0.09)
        c = bandpass(noise(g, rng), 600, 2500) * np.sin(np.pi * t_of(g) / g)
        out = mix(out, at(c, i * 0.17 + rng.uniform(0, 0.03), d))
    return mix(out, at(grunt(rng) * 0.4, 0.75, d))

def main():
    args = sys.argv[1:]
    samples = None
    if '--samples' in args:
        i = args.index('--samples'); samples = args[i + 1]; del args[i:i + 2]
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out = args[0] if args else os.path.join(root, 'src', 'Driftlanders.Client', 'sounds')
    os.makedirs(out, exist_ok=True)
    rng = np.random.default_rng(2026)
    def w(name, x, peak=0.9): save(os.path.join(out, name + '.wav'), x, peak)
    for i in range(4): w(f'step_{i}', step(rng))
    for i in range(2): w(f'land_{i}', land(rng))
    for i in range(3): w(f'chop_{i}', chop(rng))
    for i in range(3): w(f'dig_dirt_{i}', dig(rng))
    for i in range(3): w(f'dig_gravel_{i}', dig(rng, gravel=True))
    for i in range(3): w(f'tink_{i}', tink(rng), 0.7)
    w('fall_whistle', whistle(), 0.6)
    for i in range(3): w(f'slash_{i}', slash(rng))
    for i in range(3): w(f'hit_meat_{i}', meat(rng))
    for i in range(3): w(f'spork_squeal_{i}', squeal(rng), 0.7)
    for i in range(2): w(f'spork_angry_{i}', squeal(rng, angry=True), 0.75)
    for i in range(3): w(f'place_wood_{i}', wood_thunk(rng))
    if samples:
        os.makedirs(samples, exist_ok=True)
        def s(name, x, peak=0.8): save(os.path.join(samples, name + '.wav'), x, peak)
        s('pickup', pickup()); s('craft', craft(rng)); s('eat', eat(rng))
        s('torch_place', torch_place(rng)); s('torch_crackle', crackle(rng), 0.5)
        s('tree_fall', tree_fall(rng)); s('gravel_fall', gravel_rumble(rng))
        s('player_hurt', hurt(rng)); s('ui_click', ui_click(), 0.5); s('inventory_open', inv_open(rng), 0.6)
        s('plant_sapling', plant(rng)); s('block_break', block_break(rng)); s('respawn', respawn(), 0.6)
        s('ambient_wind', wind(rng), 0.5); s('ambient_night_crickets', crickets(rng), 0.5)
        s('ambient_day_birds', birds(rng), 0.5); s('spork_grunt', grunt(rng), 0.7)
        s('spork_rooting', snuffle(rng), 0.7)

if __name__ == '__main__':
    main()
