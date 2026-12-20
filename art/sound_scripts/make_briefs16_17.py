"""Sound briefs 16 (police radio, handcuffs, kids) and 17 (dogs). Run: python3 make_briefs16_17.py <out_dir>"""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfx import *
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
H = {}
def hit(key, i, count, dur, **k):
    kk = (key, count, dur)
    if kk not in H: H[kk] = hits(load(key), count, dur, **k)
    return H[kk][i % count]
def rng(s): return np.random.default_rng(s)
def click(d, f): return hp(noise(d), 2500) * decay(d, .0015) + .4 * modes([f, f * 1.6], d, [.006, .004])
def at(*ev, length): return mix(*ev, length=length)
def place(d, events):
    y = np.zeros(int(d * SR), np.float32)
    for s, tm, g in events:
        i = int(tm * SR); s = s[: len(y) - i]; y[i:i + len(s)] += s * g
    return y

# ================= brief 16 =================
def squelch(d): return bp(noise(d), 500, 3500) * .5
def police_radio(v):
    r = rng(160 + v); d = [1.0, 1.3, .9][v]; talk = d - .35
    voice = mumble(talk, [115, 100, 130][v], (1.05, .92), 7, .25, 200 + v)
    voice = np.tanh(3 * bp(voice, 450, 2800) / (np.abs(voice).max() + 1e-9))
    hiss = bp(noise(talk), 800, 4000) * .12
    return at((click(.02, 1800), 0, 0), (squelch(.07), .01, -6), (voice + hiss, .07, 0), (squelch(.12) * np.linspace(1, .7, int(.12 * SR)), .07 + talk, -2), (click(.02, 1500), .2 + talk, -4), length=d)
def cuff(seed):
    r = rng(seed); y = np.zeros(int(.35 * SR), np.float32)
    for k in range(7):
        c = click(.025, 2800 + r.uniform(-150, 150)); i = int(k * .028 * SR); y[i:i + len(c)] += c * (.5 + .06 * k)
    return at((y, 0, 0), (click(.05, 2100) * 1.6, .24, 0), (modes([1300, 3100], .2, [.05, .03]) * .3, .24, 0), length=.45)
def kid_laugh(v):
    x = hp(load("kids"), 250); return lp(hits(x, 6, [.9, 1.2, .7][v], gap=1.5)[[0, 2, 4][v]], 9000)

# ================= brief 17: dogs =================
def bark(v): return hp(hit("dog", v, 4, .55, gap=.4), 120)
def bark_small(v): return hp(pitch(hit("dog", v + 1, 4, .55, gap=.4), 6), 300)
def growl(v):
    g = lp(pitch(hit("werewolf", v, 2, 1.6, gap=1.0), 4), 3000); return g * np.linspace(.35, 1, len(g)) ** 1.3
def bite(v):
    snarl = lp(pitch(hit("werewolf", v + 1, 2, .35, gap=.5), 6), 3500)
    snap = at((click(.03, 1400) * 2, 0, 0), (thump(.08, 180, .015, 3000), 0, -4), length=.08)
    return at((snarl, 0, 0), (snap, .3, 0), (hit("velrip", v, 2, .35), .34, -2), length=[.7, .8][v])
def nasal(d, f0, f1, f2=None, seed=0):
    """A whine: a thin glide through a nasal formant, with a breathy edge."""
    tt = t(d); f = np.interp(tt, [0, d * .4, d], [f0, f1, f2 or f0]) * (1 + .015 * np.sin(2 * np.pi * 6 * tt))
    ph = np.cumsum(f / SR) * 2 * np.pi; src = np.sin(ph) + .3 * np.sin(2 * ph) + .1 * np.sin(3 * ph)
    y = bp(src.astype(np.float32), 600, 3500) + .15 * bp(noise(d), 1500, 4000)
    return y * np.sin(np.linspace(0, np.pi, len(tt))) ** .6
def whine(v):
    return at((nasal(.45, 850, 1150, 900, v), 0, 0), (nasal(.4, 900, 1250, 780, v + 5), .5 + .1 * v, -2), length=[.95, 1.05][v])
def pant_cycle(rate, seed, n):
    r = rng(seed); per = 1 / rate; y = np.zeros(int(n * per * SR), np.float32)
    for k in range(n):
        d = per * .45; b = bp(noise(d), 500 + 300 * (k % 2), 2600) * np.sin(np.linspace(0, np.pi, int(d * SR))) * (1 if k % 2 else .7)
        i = int(k * per * SR); y[i:i + len(b)] += b
    return y
def happy(v):
    return at((pant_cycle(6, 300 + v, 8), 0, 0), (nasal(.25, 1000, 1350, 1100, 20 + v), .35 + .2 * v, -6), length=[1.2, 1.4][v])
def pant_loop(v): return pant_cycle(9, 400, 18)          # 18 breaths at 9 a second = exactly 2 s
def sniff(v):
    r = rng(500 + v); ev = [(hp(bp(noise(.05), 1200, 6000), 900) * np.sin(np.linspace(0, np.pi, int(.05 * SR))), k * r.uniform(.08, .11), r.uniform(.6, 1)) for k in range(4 + v)]
    return place([.55, .7, .8][v], ev)
def eat(v):
    gulp = lambda: at((thump(.12, 130, .03, 800), 0, 0), (bp(noise(.08), 300, 1200) * decay(.08, .02), .02, -6), length=.14)
    lick = lambda: bp(noise(.12), 1500, 5000) * np.sin(np.linspace(0, np.pi, int(.12 * SR))) * .5
    chew = fit(lp(pitch(steady(load("dinoeat"), 2.6), 7), 6000), 1.6)
    return at((chew, 0, 0), (gulp(), 1.55, 0), (gulp(), 1.85, -2), (lick(), 2.15, -6), (lick(), 2.3, -8), length=2.5)
def snore(v):
    d = 4.0; tt = t(d); y = np.zeros(int(d * SR), np.float32)
    ins = lp(noise(1.5), 1200) * np.sin(np.linspace(0, np.pi, int(1.5 * SR))) ** 1.5
    buzz = (np.sin(2 * np.pi * 38 * t(1.5)) > .6).astype(np.float32) * lp(noise(1.5), 600) * np.sin(np.linspace(0, np.pi, int(1.5 * SR))) ** 2
    outb = lp(noise(1.8), 800) * np.sin(np.linspace(0, np.pi, int(1.8 * SR))) ** 2 * .6
    y += fit(ins * .5 + buzz * .8, d); y[int(1.8 * SR): int(1.8 * SR) + len(outb)] += outb
    return y                                                    # one full breath = 4 s, silent edges, so it loops cleanly
def paws(v):
    r = rng(600 + v); pad = lp(thump(.12, r.uniform(140, 180), .015, 1200), 1500) * .7
    return at((pad, 0, 0), (click(.02, r.uniform(3200, 4200)), .005, -6), (click(.02, r.uniform(3400, 4400)), .02 + .01 * v, -9), length=[.12, .14, .16, .15][v])
def collar(v): return hp(hit("keys", v, 2, [.45, .55][v], gap=.3), 1500)
def pet(v):
    return at((hp(hit("wipe", v, 2, .5), 1200) * .8, 0, 0), (hit("pats", v, 3, .2), .45, 0), (hit("pats", v + 1, 3, .2), .62, -3), length=[.85, .9][v])
def steak(v): return lp(hit("splat", 0, 1, .3), 6000)

SPEC = [  # name, versions, seconds (per version), loop, fn, sources
    ("police_radio", 3, [1.0, 1.3, .9], False, police_radio, ["synth voice and squelch"]),
    ("handcuffs", 1, [1.0], False, lambda v: place(1.0, [(cuff(1), 0, 1), (cuff(2), .5, .9)]), ["synth"]),
    ("kid_laugh", 3, [.9, 1.2, .7], False, kid_laugh, ["kids"]),
    ("dog_bark", 4, [.5, .55, .45, .6], False, bark, ["dog"]),
    ("dog_bark_small", 4, [.3, .35, .3, .4], False, bark_small, ["dog"]),
    ("dog_growl", 2, [1.5, 1.6], False, growl, ["werewolf"]),
    ("dog_bite", 2, [.7, .8], False, bite, ["werewolf", "velrip", "synth snap"]),
    ("dog_whine", 2, [.95, 1.05], False, whine, ["synth"]),
    ("dog_happy", 2, [1.2, 1.4], False, happy, ["synth"]),
    ("dog_pant", 1, [2.0], True, pant_loop, ["synth"]),
    ("dog_sniff", 3, [.55, .7, .8], False, sniff, ["synth"]),
    ("dog_eat", 1, [2.5], False, eat, ["dinoeat", "synth"]),
    ("dog_snore", 1, [4.0], True, snore, ["synth"]),
    ("dog_paws", 4, [.12, .14, .16, .15], False, paws, ["synth"]),
    ("dog_collar", 2, [.45, .55], False, collar, ["keys"]),
    ("dog_pet", 2, [.85, .9], False, pet, ["wipe", "pats"]),
    ("steak_land", 1, [.3], False, steak, ["splat"]),
]
made, bad, credits = 0, [], {}
for name, n, ds, loop, fn, srcs in SPEC:
    for v in range(n):
        d = ds[v]; x = fn(v)
        x = (x - x.mean()) / (np.abs(x).max() + 1e-9) * PEAK if loop else finish(x, d)
        x = fit(x, d).astype(np.float32)
        fn_ = f"{name}_{v+1:02d}" if n > 1 else name
        sf.write(f"{OUT}/{fn_}.wav", x, SR, subtype="PCM_16"); made += 1
        p = check(fn_, x, d, loop)
        if p: bad.append(f"{fn_}: {', '.join(p)}")
    credits[name] = [SRC.get(s, s) for s in srcs]
json.dump(credits, open(f"{OUT}/_credits1617.json", "w"), indent=1)
print(f"{made} files made, {len(bad)} with problems"); print("\n".join(bad))
