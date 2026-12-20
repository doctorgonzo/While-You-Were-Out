"""Shared helpers for While You Were Out sounds: load, find hits, filter, synth, loop, finish, check."""
import os, glob, json, numpy as np, soundfile as sf
from scipy.signal import butter, sosfilt, resample_poly
SR = 44100
SRC_ROOT = "/mnt/user-data/uploads/sounds"
SRC = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "src.json")))
_cache = {}
RNG = np.random.default_rng(7)

def load(key):
    """Mono float32 at 44.1 kHz for a source key in src.json."""
    if key in _cache: return _cache[key]
    path = os.path.join(SRC_ROOT, SRC[key])
    x, sr = sf.read(path, dtype="float32", always_2d=True)
    x = x.mean(1)
    if sr != SR:
        g = np.gcd(sr, SR); x = resample_poly(x, SR // g, sr // g).astype(np.float32)
    _cache[key] = x
    return x

def sec(x, a, b=None): return x[int(a * SR): None if b is None else int(b * SR)]

def env(x, win=0.005):
    n = max(1, int(win * SR)); m = len(x) // n
    return np.sqrt((x[:m * n].reshape(m, n) ** 2).mean(1) + 1e-12), n

def hits(x, count, dur, gap=0.15, pre=0.004):
    """The `count` strongest attacks in x, each cut to `dur` seconds."""
    e, n = env(x); de = np.diff(20 * np.log10(e), prepend=-120)
    score = np.where(de > 6, e, 0)
    out, used = [], np.zeros(len(e), bool)
    g = int(gap * SR / n)
    for i in np.argsort(score)[::-1]:
        if score[i] <= 0 or len(out) >= count: break
        if used[max(0, i - g): i + g].any(): continue
        used[i] = True
        s = max(0, i * n - int(pre * SR)); out.append(x[s: s + int(dur * SR)].copy())
    while len(out) < count: out.append(out[len(out) % max(1, len(out))].copy())
    return out

def steady(x, dur):
    """The most even-loudness stretch of x of length dur (for loops)."""
    e, n = env(x, 0.05); w = int(dur * SR / n) + 1
    best, bi = 1e9, 0
    for i in range(0, max(1, len(e) - w), 2):
        seg = 20 * np.log10(e[i:i + w]); v = seg.std() - 0.02 * seg.mean()
        if v < best: best, bi = v, i
    return x[bi * n: bi * n + int(dur * SR) + SR]

def filt(x, kind, f, order=4):
    sos = butter(order, f, btype=kind, fs=SR, output="sos"); return sosfilt(sos, x).astype(np.float32)
lp = lambda x, f: filt(x, "lowpass", f)
hp = lambda x, f: filt(x, "highpass", f)
bp = lambda x, a, b: filt(x, "bandpass", [a, b], 2)

def pitch(x, semis):
    r = 2 ** (semis / 12); up, down = int(round(1000 / r)), 1000
    return resample_poly(x, up, down).astype(np.float32)

def fade(x, fi=0.002, fo=0.05):
    x = x.copy(); a, b = int(fi * SR), int(fo * SR)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b) ** 2
    return x

def mix(*parts, length=None):
    """parts: (signal, start_seconds, gain_dB)."""
    L = length and int(length * SR) or max(int(t * SR) + len(s) for s, t, _ in parts)
    out = np.zeros(L, np.float32)
    for s, t, g in parts:
        i = int(t * SR); s = s[: max(0, L - i)]; out[i:i + len(s)] += s * 10 ** (g / 20)
    return out

def fit(x, dur):
    n = int(dur * SR); return np.pad(x, (0, max(0, n - len(x))))[:n]

def trim_start(x, db=-45):
    e, n = env(x, 0.001); thr = e.max() * 10 ** (db / 20)
    i = int(np.argmax(e > thr)) * n; return x[i:]

def loopify(x, dur, xf=0.25):
    """dur seconds that repeat seamlessly: the tail past dur is crossfaded into the head."""
    L, X = int(dur * SR), int(xf * SR)
    while len(x) < L + X:   # short source: chain copies with a crossfade at each join
        c = min(X, len(x) // 3); w = np.linspace(0, np.pi / 2, c)
        x = np.concatenate([x[:-c], x[-c:] * np.cos(w) + x[:c] * np.sin(w), x[c:]]).astype(np.float32)
    x = x[: L + X]; out = x[:L].copy(); t = np.linspace(0, np.pi / 2, X)
    out[:X] = x[:X] * np.sin(t) + x[L:L + X] * np.cos(t)
    return out

# ---------- synthesis ----------
def t(d): return np.arange(int(d * SR)) / SR
def noise(d): return RNG.standard_normal(int(d * SR)).astype(np.float32)
def decay(d, tau): return np.exp(-t(d) / tau).astype(np.float32)
def tone(f, d, tau=None):
    y = np.sin(2 * np.pi * f * t(d)).astype(np.float32)
    return y * decay(d, tau) if tau else y

def modes(freqs, d, taus, gains=None):
    gains = gains or [1] * len(freqs)
    return sum(g * tone(f, d, ta) for f, ta, g in zip(freqs, taus, gains))

def thump(d, f0=80, tau=0.06, noise_lp=800):
    return modes([f0, f0 * 1.7, f0 * 2.9], d, [tau, tau * .6, tau * .4], [1, .5, .25]) + \
        0.6 * lp(noise(d), noise_lp) * decay(d, tau * .4)

VOWELS = [(730, 1090, 2440), (530, 1840, 2480), (300, 870, 2240), (570, 840, 2410), (440, 1020, 2240), (660, 1720, 2410)]
def mumble(d, f0, contour, rate=6.5, rough=0.3, seed=0):
    """Wordless voice: a glottal buzz through shifting vowel formants, chopped into syllables.
    contour: pitch multiplier at start and end."""
    r = np.random.default_rng(seed); n = int(d * SR); tt = t(d)
    f = f0 * np.interp(tt, [0, d], contour) * (1 + 0.04 * np.sin(2 * np.pi * 3 * tt + r.uniform(0, 6)))
    f *= 1 + rough * 0.03 * lp(r.standard_normal(n).astype(np.float32), 30) * 20
    ph = np.cumsum(f / SR); src = (2 * (ph % 1) - 1).astype(np.float32)
    src = src + rough * 0.5 * r.standard_normal(n).astype(np.float32)
    out = np.zeros(n, np.float32); seg = int(SR / rate); i = 0; amp = np.zeros(n, np.float32)
    while i < n:
        L = int(seg * r.uniform(.6, 1.4)); v = VOWELS[r.integers(len(VOWELS))]
        chunk = src[i:i + L]
        y = sum(bp(chunk, fo * .9, fo * 1.1) * g for fo, g in zip(v, (1, .6, .25)))
        out[i:i + len(y)] += y
        a = np.sin(np.linspace(0, np.pi, len(y))) ** 0.7 * r.uniform(.5, 1) if r.random() > .12 else np.zeros(len(y))
        amp[i:i + len(y)] = a; i += L
    return out * amp

# ---------- finishing and checks ----------
PEAK = 10 ** (-3 / 20)
def finish(x, dur, loop=False):
    if loop:
        x = x - x.mean()
    else:
        x = fade(fit(trim_start(x), dur), 0.0, min(0.08, dur * 0.25))
    return (x / (np.abs(x).max() + 1e-9) * PEAK).astype(np.float32)

def check(name, x, dur, loop):
    probs = []
    if abs(len(x) / SR - dur) > 0.02: probs.append(f"length {len(x)/SR:.2f}")
    pk = 20 * np.log10(np.abs(x).max())
    if abs(pk + 3) > 0.1: probs.append(f"peak {pk:.1f}")
    if not loop and np.abs(x[:int(.005 * SR)]).max() < 0.005: probs.append("silent start")
    if loop:
        jump = abs(float(x[-1]) - float(x[0])); typ = np.abs(np.diff(x)).mean() * 6 + 1e-4
        if jump > max(typ, 0.02): probs.append(f"loop seam {jump:.3f}")
    return probs
