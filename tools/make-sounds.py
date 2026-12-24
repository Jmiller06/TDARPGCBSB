#!/usr/bin/env python3
"""Synthesizes Driftlanders' placeholder sound effects as 22050 Hz mono 16-bit WAVs.

Usage: python3 tools/make-sounds.py [out_dir] [--redo name,name|all]
Sounds go to src/Driftlanders.Client/sounds/ by default. Everything is made from
noise and oscillators with a fixed seed per sound. Files already there are kept
unless named in --redo, so approved sounds never change by accident. Replace any file with a recorded sound of the same name.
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

def save(path, x, peak=0.9, loop=False):
    x = norm(x, peak) if loop else fade_out(norm(x, peak))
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

def dig_v1(rng, gravel=False):
    """First shovel sound (too rough, replaced by dig); still the base of gravel_fall."""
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

def doom_whistle():
    """The Doom Dropper coming down: five seconds of whistle sliding down and swelling, like something heavy falling from very high."""
    d = 5.0; n = int(SR * d); t = t_of(d)
    f = 2300 * (420 / 2300) ** ((t / d) ** 1.25)
    vib = 1 + 0.006 * np.sin(2 * np.pi * 5 * t)
    tone = np.sin(2 * np.pi * np.cumsum(f * vib) / SR) + 0.25 * np.sin(2 * np.pi * np.cumsum(2 * f * vib) / SR)
    rng = np.random.default_rng(11)
    air = bandpass(noise(d, rng), 400, 3000) * (0.05 + 0.3 * (t / d) ** 2)
    swell = 0.25 + 0.75 * (t / d) ** 1.5
    e = np.minimum(1, t / 0.25) * np.minimum(1, (d - t) / 0.03)
    return (tone * 0.7 + air) * swell * e

def _formants(x, peaks):
    """Shapes a buzz into a vowel: a sum of resonant bumps (centre Hz, width Hz, gain) in the spectrum."""
    def g(f):
        out = np.zeros_like(f)
        for c, w, a in peaks: out += a * np.exp(-0.5 * ((f - c) / w) ** 2)
        return out
    return _shape(x, g)

def doom_scream(rng):
    """The Doom Dropper coming down (Miller, 0.3.3): a man's raw scream, far off and muffled at first, louder and
    brighter as it nears. Modelled on a clip Miller sent (11:31 PM): a steady belted "AAAH" near 350 Hz, harsh and
    breathy (about half noise), its energy spread flat from 600 to 3000 Hz, starting muffled under a low rush of air
    and rising about 13 dB, most of it in the last two seconds."""
    d = 5.0; n = int(SR * d); t = t_of(d); u = t / d
    drift = lowpass(rng.normal(0, 1, n), 2); drift /= np.max(np.abs(drift)) + 1e-9
    f = 345 + 8 * drift + 12 * np.sin(2 * np.pi * 0.4 * t)
    f *= 1 + 0.012 * np.sin(2 * np.pi * 6 * t)
    f *= 1 + 0.03 * lowpass(rng.normal(0, 1, n), 120) / 0.25   # strong jitter: a strained throat, not a singer
    ph = 2 * np.pi * np.cumsum(f) / SR
    # A buzzy glottal source: every harmonic, falling off only slowly (brassy, not flute-like).
    buzz = sum(np.sin(k * ph + rng.uniform(0, 6.28)) / k ** 0.6 for k in range(1, 30))
    shimmer = 1 + 0.35 * lowpass(rng.normal(0, 1, n), 40) / 0.2
    breath = noise(d, rng) * (0.6 + 0.4 * np.abs(np.sin(ph / 2)))   # aspiration, pulsing with the voice
    src = buzz / np.max(np.abs(buzz)) * shimmer + breath * 0.9
    voice = _formants(highpass(src, 450, order=2), [(720, 170, 0.75), (1150, 200, 0.9), (1450, 220, 1.0),
                            (1900, 300, 0.8), (2450, 350, 0.85), (3100, 300, 0.5)])
    voice = np.tanh(voice / (np.max(np.abs(voice)) + 1e-9) * 1.8)
    # Distance: far off it is muffled (only the low part carries), and it opens up as it comes.
    seg = SR // 10; out = np.zeros(n)
    win = np.hanning(2 * seg)
    for i in range(0, n, seg):
        lo = max(0, i - seg); chunk = voice[lo:lo + 2 * seg]
        if len(chunk) < 2 * seg: chunk = np.pad(chunk, (0, 2 * seg - len(chunk)))
        cut = 350 * (4200 / 350) ** min(1, (i / n) * 1.35)
        y = lowpass(chunk, cut, order=2) * win
        out[lo:lo + 2 * seg] += y[:len(out[lo:lo + 2 * seg])]
    gain = 0.25 + 0.75 * u ** 4
    rush = lowpass(noise(d, rng), 220) * (1.2 - 0.6 * u) * 0.5          # the air it falls through
    e = np.minimum(1, t / 0.4) * np.minimum(1, (d - t) / 0.03)
    return (out * gain + rush) * e

def doom_land(rng):
    """A great stone hitting the ground: a deep thump, a crack, and grit."""
    d = 0.7; n = int(SR * d)
    boom = sweep(95, 38, d) * env(n, 0.002, 0.16, curve=4) * 1.6
    body = lowpass(noise(d, rng), 220) * env(n, 0.002, 0.1, curve=5) * 2.2
    crack = bandpass(noise(d, rng), 900, 3500) * env(n, 0.001, 0.02, curve=6) * 0.7
    grit = np.zeros(n)
    for _ in range(9):
        g = rng.uniform(0.004, 0.015); grit += at(bandpass(noise(g, rng), 1200, 5000) * rng.uniform(0.1, 0.3), rng.uniform(0.05, 0.45), d)
    return mix(boom, body, crack, grit)

def doom_crack(rng):
    """A pickaxe biting into it: a dry stone crack with a few chips."""
    d = 0.3; n = int(SR * d)
    crack = bandpass(noise(d, rng), 600, 2600) * env(n, 0.001, 0.035, curve=5) * 1.2
    knock = sweep(260, 140, d) * env(n, 0.001, 0.04, curve=5) * 0.7
    chips = np.zeros(n)
    for _ in range(4):
        g = rng.uniform(0.003, 0.009); chips += at(highpass(noise(g, rng), 2200) * 0.3, rng.uniform(0.04, 0.2), d)
    return mix(crack, knock, chips)

def doom_break(rng):
    """It comes apart: a low crumble of stone, rubble settling, and a small bright shimmer as the core drops out."""
    d = 1.1; n = int(SR * d); t = t_of(d)
    rumble = lowpass(noise(d, rng), 300) * env(n, 0.004, 0.3, curve=3) * 2.0
    out = rumble
    for _ in range(22):
        g = rng.uniform(0.006, 0.03); out = mix(out, at(bandpass(noise(g, rng), 500, 3800) * rng.uniform(0.2, 0.6), rng.uniform(0.0, 0.7), d))
    chime = (np.sin(2 * np.pi * 1320 * t) + 0.5 * np.sin(2 * np.pi * 1980 * t)) * env(n, 0.002, 0.35, curve=3) * 0.18
    return mix(out, at(chime[: int(SR * 0.7)], 0.35, d))

def slash_v1(rng):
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

def meat_v1(rng):
    """First hit sound (too hard, replaced by meat); still the base of player_hurt."""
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

def eat_v1(rng):
    out = np.zeros(int(SR * 0.7))
    for s in (0.0, 0.22, 0.44):
        g = 0.12; c = bandpass(noise(g, rng), 300, 2500) * env(int(SR * g), 0.005, 0.04, curve=3)
        out = mix(out, at(c, s + rng.uniform(0, 0.02), 0.7))
    return out

def torch_place_v1(rng):
    whoosh = bandpass(noise(0.5, rng), 200, 1200) * env(int(SR * 0.5), 0.05, 0.2, curve=3)
    return mix(wood_thunk(rng) * 0.6, whoosh * 0.8, crackle_v1(rng, 0.5) * 0.5)

def crackle_v1(rng, d=2.0):
    out = bandpass(noise(d, rng), 150, 600) * 0.12
    for _ in range(int(d * 14)):
        g = rng.uniform(0.002, 0.006); c = highpass(noise(g, rng), 1500) * rng.uniform(0.2, 0.9)
        out = mix(out, at(c, rng.uniform(0, d - 0.01), d))
    return out

def tree_fall(rng):
    """Rustle, crash and leaves. (Miller, 2026-12-12: no creaking tone; the file was made by taking it out of the first version.)"""
    d = 1.5
    rustle = bandpass(noise(0.8, rng), 1500, 6000) * env(int(SR * 0.8), 0.3, 0.3, curve=2) * 0.5
    crash = lowpass(noise(1.0, rng), 250) * env(int(SR * 1.0), 0.005, 0.25, curve=4) * 2.5
    leaves = bandpass(noise(1.0, rng), 2000, 7000) * env(int(SR * 1.0), 0.005, 0.3, curve=3) * 0.5
    return mix(at(rustle, 0.1, d), at(crash, 0.5, d), at(leaves, 0.5, d))

def gravel_rumble(rng):
    d = 1.0
    rumble = lowpass(noise(d, rng), 120) * env(int(SR * d), 0.05, 0.4, curve=3) * 3
    return mix(rumble, dig_v1(rng, gravel=True) * 0.8, at(dig_v1(rng, True) * 0.6, 0.3, d))

def hurt(rng):
    d = 0.25; n = int(SR * d)
    grunt = sum(np.sin(k * 2 * np.pi * np.cumsum(np.linspace(180, 120, n)) / SR) / k for k in range(1, 7))
    return mix(lowpass(grunt, 1200) * env(n, 0.01, 0.08, curve=3), meat_v1(rng) * 0.6)

def ui_click():
    d = 0.04; n = int(SR * d)
    return np.sin(2 * np.pi * 1800 * t_of(d)) * env(n, 0.0005, 0.008, curve=6)

def inv_open(rng):
    d = 0.25; n = int(SR * d)
    rustle = bandpass(noise(d, rng), 1200, 5000) * env(n, 0.03, 0.08, curve=3) * 0.6
    return mix(rustle, at(ui_click() * 0.5, 0.0, d))

def plant_v1(rng):
    return mix(dig_v1(rng) * 0.5, at(lowpass(noise(0.15, rng), 300) * env(int(SR * 0.15), 0.01, 0.05), 0.25, 0.45))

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


# ---------- second versions (Miller, 2026-12-12) ----------

def crunch(rng, d, lo, hi, density, size=(0.002, 0.007)):
    """A crunch: many tiny grains (soil, gravel) packed into d seconds."""
    out = np.zeros(int(SR * d))
    for _ in range(int(density * d)):
        g = rng.uniform(*size)
        grain = noise(g, rng) * np.hanning(int(SR * g)) * rng.uniform(0.3, 1.0)
        out = mix(out, at(grain, rng.uniform(0, d - g), d))
    return bandpass(out, lo, hi)

def dig(rng, gravel=False):
    """The usual game dig: a short, soft, crunchy "chff" of the blade going into soil."""
    d = 0.24; n = int(SR * d)
    body = crunch(rng, d, 250, 2200 if not gravel else 3800, 1800 if not gravel else 1400,
                  (0.002, 0.006) if not gravel else (0.003, 0.010))
    body *= env(n, 0.012, 0.07, curve=3.5)
    thump = lowpass(noise(d, rng), 140) * env(n, 0.006, 0.04, curve=5) * 1.6
    out = mix(body, thump)
    if gravel:  # stones clicking against each other and one light tick from the blade
        out = mix(out, crunch(rng, d, 1500, 5000, 90, (0.001, 0.003)) * env(n, 0.002, 0.1, curve=3) * 0.9)
        f = rng.uniform(2600, 3400)
        tick = np.sin(2 * np.pi * f * t_of(0.06)) * env(int(SR * 0.06), 0.0005, 0.012, curve=5) * 0.12
        out = mix(out, at(tick, rng.uniform(0.0, 0.02), d))
    return out

def meat(rng):
    """Soft and cutting: a quick slice into something yielding, with a muffled, wet give."""
    d = 0.26; n = int(SR * d); t = t_of(d)
    # the blade: a very short downward hiss
    cut = bandpass(noise(0.05, rng), 2500, 6000) * np.linspace(1, 0, int(SR * 0.05)) ** 2 * 0.22
    # the give: muffled body with a slow-ish attack, so it doesn't knock
    give = lowpass(noise(d, rng), 500) * env(n, 0.008, 0.06, curve=4) * 1.4
    # wet squelch: a band of noise sliding down
    wet = noise(d, rng); centre = 1400 * (0.45 ** (t / 0.12))
    wet = bandpass(wet, 300, 1500) * (0.6 + 0.4 * np.sin(2 * np.pi * 35 * t)) * env(n, 0.01, 0.07, curve=3) * 0.7
    return mix(cut, at(give, 0.008, d), at(wet, 0.012, d))

def slash(rng):
    """A short, thin swish."""
    d = 0.13; t = t_of(d)
    x = highpass(noise(d, rng), 2200)
    x = lowpass(x, 7000)
    e = np.sin(np.pi * np.clip(t / d, 0, 1)) ** 2 * np.linspace(0.6, 1.0, len(t))
    return x * e

def eat(rng):
    """Three chewy bites: a soft crunch with a muffled mouth sound under it."""
    total = 0.8; out = np.zeros(int(SR * total))
    for i, s0 in enumerate((0.0, 0.26, 0.5)):
        d = 0.16; n = int(SR * d)
        bite = crunch(rng, d, 500, 3000, 900, (0.002, 0.005)) * env(n, 0.006, 0.05, curve=3)
        mouth = lowpass(noise(d, rng), 350) * env(n, 0.01, 0.06, curve=3) * 1.2
        out = mix(out, at(mix(bite, mouth) * (1 - 0.15 * i), s0 + rng.uniform(0, 0.02), total))
    return out

def fire_pops(rng, d, count):
    """Pops of a wood fire: short clicks with some body, of mixed sizes."""
    out = np.zeros(int(SR * d))
    for _ in range(count):
        size = rng.uniform(0.002, 0.012)
        p = noise(size, rng) * env(int(SR * size), 0.0003, size / 3, curve=4)
        p = bandpass(p, rng.uniform(400, 900), rng.uniform(2500, 5000)) * rng.uniform(0.2, 1.0)
        out = mix(out, at(p, rng.uniform(0, d - 0.02), d))
    return out

def torch_place(rng):
    """A light wooden tap, then the flame catching with a soft "fwoomp"."""
    d = 0.7; n = int(SR * d); t = t_of(d)
    tap = wood_thunk(rng)[:int(SR * 0.15)] * 0.35
    x = noise(d, rng)
    whoomp = mix(lowpass(x, 350) * 1.5, bandpass(x, 350, 1400) * 0.5) * env(n, 0.07, 0.25, curve=2.5)
    return mix(tap, at(whoomp, 0.04, d), at(fire_pops(rng, 0.6, 7) * 0.5, 0.12, d))

def seamless(y, d, over=1.0):
    """Loops cleanly: y runs over seconds past d, and that overflow is blended into the start."""
    m = int(SR * over); fade = np.linspace(0, 1, m)
    body = y[:int(SR * d)].copy()
    body[:m] = body[:m] * fade + y[int(SR * d):int(SR * d) + m] * (1 - fade)
    return body

def crackle(rng, d=4.0):
    """Torch fire, made to loop: a low breathy roar with pops scattered through it."""
    t = t_of(d + 1)
    roar = lowpass(noise(d + 1, rng), 400) * (0.7 + 0.3 * np.sin(2 * np.pi * t / d * 3 + 1.3)) * 0.5
    return seamless(mix(roar, fire_pops(rng, d + 1, int(d * 9))), d)

def plant(rng):
    """Two soft pats on soil, and a light crunch as the acorn is pressed in."""
    total = 0.45; out = np.zeros(int(SR * total))
    for s0, amp in ((0.0, 0.8), (0.18, 1.0)):
        d = 0.12; n = int(SR * d)
        pat = lowpass(noise(d, rng), 500) * env(n, 0.004, 0.03, curve=5) * 1.5
        grit = crunch(rng, d, 600, 2500, 500, (0.002, 0.004)) * env(n, 0.003, 0.03, curve=4) * 0.4
        out = mix(out, at(mix(pat, grit) * amp, s0, total))
    return out

def wind_loop(rng, d=12.0):
    """The sky wind as a seamless loop: swells whose period divides the length, end blended into the start."""
    over = 1.0; t = t_of(d + over)
    x = noise(d + over, rng)
    swell = 0.55 + 0.45 * np.sin(2 * np.pi * t / 4.0) ** 2
    y = bandpass(x, 200, 700) * swell + bandpass(x, 700, 1600) * 0.3 * swell ** 2
    return seamless(y, d, over)

def lullaby():
    """Waking at dawn after sleeping (0.2.4): a gentle music-box lullaby in 3/4, over a soft low hum, about five seconds."""
    def midi(n): return 440.0 * 2 ** ((n - 69) / 12)
    beat = 0.42
    # (start in beats, note, loudness): a rocking phrase that rises, sighs, and settles home.
    tune = [(0, 76, 1.0), (1, 72, 0.7), (2, 67, 0.6), (3, 77, 0.9), (4, 74, 0.7), (5, 71, 0.6),
            (6, 76, 0.9), (7, 72, 0.7), (8, 79, 0.8), (9, 77, 0.8), (9.5, 76, 0.6), (10, 74, 0.7), (11, 72, 1.0)]
    total = beat * 11 + 2.2
    out = np.zeros(int(SR * total))
    for b, n, amp in tune:
        d = 2.0 if n != 72 or b < 11 else 2.2
        t = t_of(d); f = midi(n)
        # A music-box tine: the note, a quiet octave, and a short bell-like partial that dies away fast.
        tone = (np.sin(2 * np.pi * f * t) + 0.18 * np.sin(2 * np.pi * 2 * f * t) * np.exp(-t * 3)
                + 0.12 * np.sin(2 * np.pi * 2.76 * f * t) * np.exp(-t * 9))
        out = mix(out, at(tone * env(len(t), 0.004, 0.55, curve=2.2) * amp * 0.5, b * beat, total))
    # A soft hum of the home chord underneath, swelling in and out.
    t = t_of(total)
    hum = sum(np.sin(2 * np.pi * midi(n) * t) for n in (48, 55, 60)) / 3
    swell = np.minimum(1, t / 1.2) * np.minimum(1, (total - t) / 1.6)
    out = mix(out, lowpass(hum, 600) * swell * 0.18)
    return out

def you_died(rng):
    """Dying (0.2.4): a body thump as you fall face down, then a slow, low falling sting under YOU DIED, about three seconds."""
    def midi(n): return 440.0 * 2 ** ((n - 69) / 12)
    total = 3.2
    out = np.zeros(int(SR * total))
    # The fall: a soft, dull thud.
    thud = lowpass(noise(0.25, rng), 260) * env(int(SR * 0.25), 0.003, 0.18) + 0.6 * np.sin(2 * np.pi * 70 * t_of(0.25)) * env(int(SR * 0.25), 0.002, 0.12)
    out = mix(out, at(thud * 0.9, 0.0, total))
    # The sting: three low notes stepping down a minor line, a hollow organ-ish tone with a slow swell.
    for start, n, d in ((0.35, 57, 1.0), (0.85, 53, 1.0), (1.35, 50, 1.85)):
        tt = t_of(d); f = midi(n)
        tone = np.sin(2 * np.pi * f * tt) + 0.35 * np.sin(2 * np.pi * 2 * f * tt) + 0.15 * np.sin(2 * np.pi * 3 * f * tt)
        e = np.minimum(1, tt / 0.08) * np.exp(-tt * (1.2 if d < 1.5 else 0.9))
        out = mix(out, at(lowpass(tone, 1400) * e * 0.35, start, total))
    return fade_out(out, 0.3)

# ---------- Night Grablins (Miller, 0.3.2) ----------

def _voice(f, d, lo, hi, harm=8, tilt=0.9):
    """A small throaty voice: harmonics of a pitch curve through a formant band."""
    ph = 2 * np.pi * np.cumsum(f) / SR
    return bandpass(sum(np.sin(k * ph) / k ** tilt for k in range(1, harm + 1)), lo, hi)

def cackle(rng, evil=False):
    """A run of quick high 'hee-hee-hee's; the sinister one is lower, slower, rasping, and ends in a falling 'heh'."""
    count = rng.integers(5, 8) if not evil else rng.integers(4, 6)
    syl = (0.055, 0.075) if not evil else (0.08, 0.11)
    gap = (0.025, 0.04) if not evil else (0.05, 0.075)
    f_top = rng.uniform(1350, 1650) if not evil else rng.uniform(620, 760)
    parts = []; t0 = 0.0
    for i in range(count):
        g = rng.uniform(*syl); tt = t_of(g)
        # each syllable a quick up-down chirp, the run sagging as it goes
        sag = 1 - 0.18 * i / count
        f = f_top * sag * (1 + 0.12 * np.sin(np.pi * tt / g)) * (1 + 0.03 * np.sin(2 * np.pi * 40 * tt))
        v = _voice(f, g, 900 if not evil else 450, 4200 if not evil else 2600)
        e = np.sin(np.pi * np.clip(tt / g, 0, 1)) ** 0.7
        breath = bandpass(noise(g, rng), 2500, 6000) * (0.25 if not evil else 0.15)
        x = (v + breath) * e
        if evil: x *= (1 + 0.7 * np.sign(np.sin(2 * np.pi * 55 * tt)))   # a rasp in the throat
        parts.append((t0, x)); t0 += g + rng.uniform(*gap)
    if evil:
        # the drawn-out falling 'hehhh' at the end, and a low growl under it
        g = 0.38; tt = t_of(g)
        f = np.linspace(f_top * 0.85, f_top * 0.45, len(tt))
        x = _voice(f, g, 300, 2200) * (1 + 0.8 * np.sign(np.sin(2 * np.pi * 48 * tt))) * env(len(tt), 0.02, 0.2, curve=2)
        growl = lowpass(sum(np.sin(k * 2 * np.pi * np.cumsum(np.full(len(tt), 85)) / SR) for k in range(1, 6)), 700) * env(len(tt), 0.05, 0.3, curve=1.5)
        parts.append((t0, x + growl * 0.5)); t0 += g
    total = t0 + 0.05
    return mix(*[at(x, s, total) for s, x in parts])

def delight(rng):
    """A squeal of delight: a quick rising squeak, a wobble at the top, a giggle after."""
    d = 0.42; tt = t_of(d)
    f0 = rng.uniform(1500, 1750)
    f = f0 * (0.7 + 0.6 * np.clip(tt / 0.2, 0, 1)) * (1 + 0.06 * np.sin(2 * np.pi * 22 * tt))
    v = _voice(f, d, 1200, 5500, harm=6)
    e = env(len(tt), 0.015, 0.3, curve=1.5) * np.minimum(1, (d - tt) / 0.05)
    giggle = cackle(rng) * 0.45
    return mix(v * e, at(giggle, d - 0.04, d + len(giggle) / SR))

def grablin_pain(rng):
    """A sharp shriek of pain: high, cracking, falling off."""
    d = rng.uniform(0.25, 0.35); tt = t_of(d)
    f0 = rng.uniform(1700, 2000)
    f = f0 * (1.1 - 0.45 * (tt / d)) * (1 + 0.08 * np.sin(2 * np.pi * 35 * tt))
    v = _voice(f, d, 1000, 6000, harm=7, tilt=0.7)
    crack = (1 + 0.5 * np.sign(np.sin(2 * np.pi * 70 * tt)))
    breath = bandpass(noise(d, rng), 3000, 7000) * 0.35
    return (v * crack + breath) * env(len(tt), 0.006, d * 0.6, curve=2) * np.minimum(1, (d - tt) / 0.04)

def poof(rng):
    """A soft puff of air and a tiny high sparkle: a ninja vanishing in dust."""
    d = 0.45; n = int(SR * d)
    puff = bandpass(noise(d, rng), 300, 2600) * env(n, 0.01, 0.12, curve=3)
    whoosh = bandpass(noise(d, rng), 1500, 6000) * env(n, 0.03, 0.2, curve=4) * 0.4
    spark = sweep(4200, 6000, 0.12) * env(int(SR * 0.12), 0.002, 0.05) * 0.15
    return mix(puff, whoosh, at(spark, 0.05, d))

def hermit_clack(rng):
    """A Stone Hermit's pincers: two hard hollow snaps, one just after the other."""
    d = 0.4; n = int(SR * d); out = np.zeros(n)
    for start, amp in ((0.0, 1.0), (rng.uniform(0.09, 0.13), 0.8)):
        g = 0.12; m = int(SR * g); f = rng.uniform(850, 1150)
        body = sum(np.sin(2 * np.pi * f * r * t_of(g)) * env(m, 0.0005, dec, curve=5) * a for r, a, dec in ((1, 1, 0.03), (1.83, 0.6, 0.02), (3.1, 0.35, 0.012)))
        snap = bandpass(noise(g, rng), 1500, 7000) * env(m, 0.0004, 0.008, curve=6)
        out = mix(out, at((body * 0.8 + snap) * amp, start, d))
    return out

def hermit_scuttle(rng):
    """Thin hard legs pattering over rock for a moment."""
    d = 0.42; out = np.zeros(int(SR * d)); t = 0.0
    while t < d - 0.06:
        g = 0.03; m = int(SR * g); f = rng.uniform(1900, 3000)
        tick = (np.sin(2 * np.pi * f * t_of(g)) * 0.5 + bandpass(noise(g, rng), 2000, 8000)) * env(m, 0.0004, 0.006, curve=6)
        out = mix(out, at(tick * rng.uniform(0.5, 1.0), t, d)); t += rng.uniform(0.028, 0.05)
    return out

def midi(n): return 440.0 * 2 ** ((n - 69) / 12)

def level_up(rng):
    """A bright rising arpeggio with a little shimmer: you went up a level."""
    total = 0.9; out = np.zeros(int(SR * total))
    for i, n in enumerate((72, 76, 79, 84)):
        d = 0.5 - i * 0.06; tt = t_of(d); f = midi(n)
        tone = np.sin(2 * np.pi * f * tt) + 0.3 * np.sin(2 * np.pi * 2 * f * tt) + 0.12 * np.sin(2 * np.pi * 3 * f * tt)
        out = mix(out, at(tone * env(len(tt), 0.005, 0.25, curve=3) * 0.35, i * 0.085, total))
    sh = bandpass(noise(0.5, rng), 5000, 9000) * env(int(SR * 0.5), 0.02, 0.3, curve=3) * 0.08
    return fade_out(mix(out, at(sh, 0.25, total)), 0.1)

GAME = {
    # name: (function of rng, number of variants, peak). Files already on disk are kept unless named in --redo.
    'step': (step, 4, 0.9), 'land': (land, 2, 0.9), 'chop': (chop, 3, 0.9),
    'dig_dirt': (dig, 3, 0.9), 'dig_gravel': (lambda r: dig(r, gravel=True), 3, 0.9),
    'tink': (tink, 3, 0.7), 'fall_whistle': (lambda r: whistle(), 1, 0.6), 'slash': (slash, 3, 0.8),
    'hit_meat': (meat, 3, 0.9), 'spork_squeal': (squeal, 3, 0.7),
    'spork_angry': (lambda r: squeal(r, angry=True), 2, 0.75), 'place_wood': (wood_thunk, 3, 0.9),
    'pickup': (lambda r: pickup(), 1, 0.8), 'craft': (craft, 1, 0.8), 'eat': (eat, 1, 0.8),
    'torch_place': (torch_place, 1, 0.8), 'torch_crackle': (crackle, 1, 0.6),
    'tree_fall': (tree_fall, 1, 0.8), 'gravel_fall': (gravel_rumble, 1, 0.8),
    'player_hurt': (hurt, 1, 0.8), 'ui_click': (lambda r: ui_click(), 1, 0.5),
    'inventory_open': (inv_open, 1, 0.6), 'plant_sapling': (plant, 1, 0.8),
    'block_break': (block_break, 1, 0.8), 'respawn': (lambda r: respawn(), 1, 0.6),
    'ambient_wind': (wind_loop, 1, 0.5), 'ambient_night_crickets': (crickets, 1, 0.5),
    'doom_whistle': (lambda r: doom_whistle(), 1, 0.7), 'doom_scream': (doom_scream, 1, 0.75), 'doom_land': (doom_land, 2, 0.95),
    'doom_crack': (doom_crack, 2, 0.8), 'doom_break': (doom_break, 1, 0.85),
    'lullaby': (lambda r: lullaby(), 1, 0.6), 'you_died': (you_died, 1, 0.7),
    'ambient_day_birds': (birds, 1, 0.5), 'spork_grunt': (grunt, 1, 0.7), 'spork_rooting': (snuffle, 1, 0.7),
    'grablin_cackle': (cackle, 3, 0.6), 'grablin_cackle_evil': (lambda r: cackle(r, evil=True), 3, 0.7),
    'grablin_delight': (delight, 2, 0.7), 'grablin_pain': (grablin_pain, 3, 0.7), 'grablin_poof': (poof, 1, 0.7),
    'level_up': (level_up, 1, 0.7), 'hermit_clack': (hermit_clack, 2, 0.8), 'hermit_scuttle': (hermit_scuttle, 2, 0.6),
}

LOOPS = {'ambient_wind', 'torch_crackle'}

def main():
    """make-sounds.py [out_dir] [--redo name,name|all]

    Each sound has its own fixed seed. Files that already exist are left alone (they may be
    ones Miller approved, made by an earlier version of this script), unless named in --redo.
    """
    import zlib
    args = sys.argv[1:]
    redo = set()
    if '--redo' in args:
        i = args.index('--redo'); redo = set(args[i + 1].split(',')); del args[i:i + 2]
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out = args[0] if args else os.path.join(root, 'src', 'Driftlanders.Client', 'sounds')
    os.makedirs(out, exist_ok=True)
    for name, (make, count, peak) in GAME.items():
        rng = np.random.default_rng(zlib.crc32(name.encode()))
        for v in range(count):
            path = os.path.join(out, name + (f'_{v}' if count > 1 else '') + '.wav')
            x = make(rng)
            if os.path.exists(path) and 'all' not in redo and name not in redo: continue
            save(path, x, peak, loop=name in LOOPS)
            print('wrote', os.path.basename(path))

if __name__ == '__main__':
    main()
