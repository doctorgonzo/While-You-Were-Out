"""Sound briefs 14 (music, composed here from scratch) and 15 (cash register drawer).
Run: python3 make_briefs14_15.py <out_dir>"""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfx import *
from scipy.signal import lfilter
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
MID = lambda n: 440 * 2 ** ((n - 69) / 12)

# ---------------- instruments ----------------
def adsr(d, a, r, sus=1.0):
    n = int(d * SR); e = np.full(n, sus, np.float32); A = min(n, int(a * SR)); R = min(n, int(r * SR))
    if A: e[:A] = np.linspace(0, sus, A)
    if R: e[-R:] *= np.linspace(1, 0, R)
    return e
def epiano(n, d, vel=1.0):
    f = MID(n); tt = t(d); idx = 1.8 * np.exp(-tt / .25)
    y = np.sin(2 * np.pi * f * tt + idx * np.sin(2 * np.pi * f * tt)) * np.exp(-tt / 1.2)
    y += .15 * np.sin(2 * np.pi * f * 14 * tt) * np.exp(-tt / .03)
    return (y * vel * adsr(d, .003, .08)).astype(np.float32)
def pad(notes, d):
    y = np.zeros(int(d * SR), np.float32); tt = t(d)
    for n in notes:
        for det in (-.12, 0, .11):
            ph = MID(n + det) * tt; y += (2 * (ph % 1) - 1).astype(np.float32)
    return lp(y / (3 * len(notes)), 1400) * adsr(d, 1.2, 1.5)
def bass(n, d, cut=900):
    tt = t(d); ph = MID(n) * tt; y = (2 * (ph % 1) - 1) * np.exp(-tt / .35)
    return lp(y.astype(np.float32), cut) * adsr(d, .004, .04)
def kick(): d = .3; ph = np.cumsum(55 + 90 * np.exp(-t(d) / .03)) / SR; return (np.sin(2 * np.pi * ph) * np.exp(-t(d) / .12)).astype(np.float32)
def snare(): d = .2; return (bp(noise(d), 1200, 6000) * np.exp(-t(d) / .05) + .4 * tone(190, d, .04)).astype(np.float32)
def hat(o=False): d = .15 if o else .05; return (hp(noise(d), 7000) * np.exp(-t(d) / (.05 if o else .012)) * .5).astype(np.float32)
def lead(n, d):
    tt = t(d); ph = MID(n) * tt * (1 + .004 * np.sin(2 * np.pi * 5.5 * tt))
    y = np.sign(np.sin(2 * np.pi * ph)) * .5 + np.sin(2 * np.pi * ph)
    return lp(y.astype(np.float32), 2600) * adsr(d, .01, .06, .8)

def reverb(x, wet=.25, size=1.0, seed=0):
    r = np.random.default_rng(seed); y = np.zeros_like(x)
    for dl in (1557, 1617, 1491, 1422):
        D = int(dl * size * r.uniform(.97, 1.03)); a = np.zeros(D + 1); a[0] = 1; a[D] = -.82
        y += lfilter([1], a, x).astype(np.float32)
    for dl in (225, 556):
        b = np.zeros(dl + 1); b[0] = -.5; b[dl] = 1; a = np.zeros(dl + 1); a[0] = 1; a[dl] = -.5
        y = lfilter(b, a, y).astype(np.float32)
    return x * (1 - wet) + lp(y, 5000) * wet * .25

class Track:
    def __init__(s, dur, tail): s.L = int(dur * SR); s.y = np.zeros(s.L + int(tail * SR), np.float32)
    def put(s, x, at, g=1.0):
        i = int(at * SR); x = x[: len(s.y) - i]; s.y[i:i + len(x)] += x * g
    def looped(s, y=None):
        """Fold what is still ringing past the end back onto the start: a seamless loop."""
        y = s.y if y is None else y; out = y[:s.L].copy(); T = len(y) - s.L; out[:T] += y[s.L:]; return out

def level(x, rms_db):
    x = x / np.sqrt((x ** 2).mean()) * 10 ** (rms_db / 20)
    k = PEAK * .7; a = np.abs(x)
    return np.where(a > k, np.sign(x) * (k + (PEAK - k) * np.tanh((a - k) / (PEAK - k))), x).astype(np.float32)

# ---------------- music_start: 96 s loop, 60 bpm ----------------
def music_start():
    r = np.random.default_rng(14); T = Track(96, 10)
    chords = [[53, 57, 60, 64], [52, 55, 59, 62], [50, 53, 57, 60], [48, 52, 55, 59], [46, 50, 53, 57], [45, 48, 52, 55], [50, 53, 57, 60], [52, 55, 59, 62]]
    scale = [60, 62, 64, 65, 67, 69, 71, 72, 74, 76]
    for k in range(12):                                  # 12 chords x 8 s
        c = chords[k % 8]; T.put(pad(c, 9.5), k * 8, .9); T.put(bass(c[0] - 12, 7.5, 400), k * 8, .5)
        for _ in range(r.integers(1, 4)):                # a few notes, lots of space
            at = k * 8 + r.choice([1, 2.5, 3, 4.5, 5, 6.5]); T.put(epiano(r.choice(scale), 3.5, r.uniform(.25, .45)), at)
    L = T.looped(reverb(T.y, .35, 1.0, 1)); R = T.looped(reverb(T.y, .35, 1.08, 2))
    st = np.stack([L, R], 1)
    st = st / np.sqrt((((L + R) / 2) ** 2).mean()) * 10 ** (-22 / 20)
    return np.clip(st, -PEAK, PEAK).astype(np.float32)

# ---------------- music_job: 7 s, sly tune and a held chord ----------------
def music_job():
    T = Track(7, 0); b = .25                                # 120 bpm eighths
    line = [(38, 0, 1), (41, 1, 1), (43, 2, 1), (44, 3, .5), (45, 4, 1), (48, 6, 1), (47, 7, 1), (45, 8, 2), (43, 10, 1), (41, 11, 1), (40, 12, 1), (38, 13, 1)]
    for n, s, l in line: T.put(bass(n, l * b + .1, 1200), s * b, 1.0); T.put(epiano(n + 24, l * b + .3, .35), s * b)
    for n in (50, 53, 57, 60, 64): T.put(epiano(n, 3.5, .5), 14 * b)
    T.put(pad([50, 57, 60, 64], 3.4) * np.exp(-t(3.4) / 1.2), 14 * b, .5)
    for k in range(14): T.put(hat(), k * b, .4 if k % 2 else .7)
    y = reverb(T.y, .3, 1.0, 3); y2 = reverb(T.y, .3, 1.07, 4)
    st = np.stack([y, y2], 1)
    st[-int(.4 * SR):] *= np.linspace(1, 0, int(.4 * SR))[:, None]
    st = st / np.sqrt((st ** 2).mean()) * 10 ** (-18 / 20)
    return np.clip(st, -PEAK, PEAK).astype(np.float32)

# ---------------- music_radio: 128 s loop, 120 bpm, small speaker ----------------
def music_radio():
    r = np.random.default_rng(15); T = Track(128, 4); bar = 2.0; b = .5
    prog = [(46, [58, 62, 65]), (43, [58, 62, 67]), (39, [58, 63, 67]), (41, [57, 60, 65])]
    scale = [65, 67, 69, 70, 72, 74, 77]
    def phrase(seed):
        q = np.random.default_rng(seed); out, s = [], 0.0
        while s < 8:
            l = q.choice([.5, .5, 1, 1, 1.5]); out.append((q.choice(scale), s, l)); s += l
        return out
    A, B = phrase(1), phrase(2)
    for bar_i in range(64):
        t0 = bar_i * bar; root, ch = prog[bar_i % 4]; sec_ = (bar_i // 8) % 4
        for k in range(4):
            if k in (0, 2): T.put(kick(), t0 + k * b)
            if k in (1, 3): T.put(snare(), t0 + k * b, .7)
        for k in range(8): T.put(hat(k == 7), t0 + k * b / 2, .5)
        for k, n in enumerate([root, root, root + 7, root, root + 12, root, root + 7, root + 5]): T.put(bass(n, .24), t0 + k * b / 2, .8)
        T.put(sum(epiano(n, 1.9, .3) for n in ch), t0)
        if sec_ in (1, 2, 3) and bar_i % 4 == 0:            # tune comes in after 16 s
            for n, s, l in (A if sec_ != 2 else B): T.put(lead(n, l * b * .95), t0 + s * b, .45)
    y = T.looped(reverb(T.y, .15, .6, 5))
    y = hp(lp(y, 5000), 250); y = hp(lp(y, 5000), 250)
    y = np.tanh(2.5 * y / np.abs(y).max()) + .003 * noise(len(y) / SR)
    y = hp(lp(y, 5000), 250); y = hp(lp(y, 5000), 250)
    e, n = env(y, .5); g = np.interp(np.arange(len(y)), np.arange(len(e)) * n + n / 2, np.median(e) / e)  # even level
    return level((y * g).astype(np.float32), -18)

# ---------------- brief 15: register drawer ----------------
def runners(d, seed):
    return grain(d, 120, 300, 3000, seed) if 'grain' in globals() else bp(noise(d), 300, 3000) * (.6 + .4 * lp(noise(d), 60) * 8)
def coins_jump(seed, g=1.0):
    r = np.random.default_rng(seed); y = np.zeros(int(.3 * SR), np.float32)
    for _ in range(9):
        c = modes([r.uniform(3000, 6000), r.uniform(7000, 9000)], .08, [.02, .01]) * r.uniform(.2, .6); i = int(r.uniform(0, .18) * SR); y[i:i + len(c)] += c
    return y * g
def reg_open(v):
    d = [.7, .75][v]; tt = t(.32)
    roll = bp(noise(.32), 200, 2500) * (.6 + .4 * np.sin(2 * np.pi * 38 * tt) ** 2) * np.linspace(.6, 1, len(tt))
    bell = modes([2794, 2794 * 2.7], .25, [.08, .04], [1, .3]) * .12 if v == 0 else np.zeros(1)
    return mix((hits(load("latch"), 2, .2)[v] * 1.0, 0, 0), (thump(.15, 120, .02, 2000), 0, -6), (bell, .01, 0),
               (roll, .08, -6), (thump(.2, 90 + 10 * v, .03, 2500), .4, -1), (coins_jump(20 + v), .41, -4), length=d)
def reg_shut(v):
    tt = t(.25); roll = bp(noise(.25), 200, 2500) * (.6 + .4 * np.sin(2 * np.pi * 45 * tt) ** 2)
    slide = hp(noise(.2), 2500) * np.linspace(.4, 0, int(.2 * SR)) * .3
    return mix((roll, 0, -6), (slide, .02, -8), (thump(.15, 110, .02, 2500), .25, -2), (hits(load("latch"), 2, .2)[1], .26, 0), length=.45)

# ---------------- build ----------------
made, notes = 0, []
def save(name, x, d, loop=False):
    global made
    sf.write(f"{OUT}/{name}.wav", x, SR, subtype="PCM_16"); made += 1
    m = x.mean(1) if x.ndim > 1 else x
    rms = 20 * np.log10(np.sqrt((m ** 2).mean())); pk = 20 * np.log10(np.abs(x).max())
    seam = abs(float(m[-1] - m[0])) if loop else 0
    notes.append(f"{name}: {len(x)/SR:.1f}s rms {rms:.1f} peak {pk:.1f}" + (f" seam {seam:.3f}" if loop else ""))
save("music_start", music_start(), 96, True)
save("music_job", music_job(), 7)
save("music_radio", music_radio(), 128, True)
for v in range(2): save(f"cash_register_open_{v+1:02d}", finish(reg_open(v), [.7, .75][v]), .7)
save("cash_register_shut", finish(reg_shut(0), .45), .45)
json.dump({"music_start": ["composed and synthesized from scratch for this game"], "music_job": ["composed and synthesized from scratch for this game"],
           "music_radio": ["composed and synthesized from scratch for this game"], "cash_register_open": [SRC["latch"], "synth"],
           "cash_register_shut": [SRC["latch"], "synth"]}, open(f"{OUT}/_credits1415.json", "w"), indent=1)
print(f"{made} files made"); print("\n".join(notes))
