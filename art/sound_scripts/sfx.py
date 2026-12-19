"""Small audio toolkit: everything ends as 44.1 kHz, 16-bit, mono WAV."""
import numpy as np, soundfile as sf
from fractions import Fraction
from scipy.signal import resample_poly, butter, sosfiltfilt
SR = 44100
ROOT = "/mnt/user-data/uploads/sounds/"
_cache = {}

def load(rel, a=None, b=None):
    """Mono float32 at 44.1 kHz from seconds a..b of a source file (path relative to ROOT)."""
    key = (rel, a, b)
    if key in _cache: return _cache[key].copy()
    info = sf.info(ROOT + rel); sr = info.samplerate
    start = int(a*sr) if a else 0; stop = int(b*sr) if b else None
    x, _ = sf.read(ROOT + rel, start=start, stop=stop, always_2d=True, dtype='float32')
    x = x.mean(1)
    if sr != SR:
        f = Fraction(SR, sr).limit_denominator(1000); x = resample_poly(x, f.numerator, f.denominator).astype(np.float32)
    _cache[key] = x; return x.copy()

def sec(x): return len(x)/SR
def _sos(kind, f, order=4): return butter(order, f, btype=kind, fs=SR, output='sos')
def lp(x, f, o=4): return sosfiltfilt(_sos('lowpass', f, o), x).astype(np.float32)
def hp(x, f, o=4): return sosfiltfilt(_sos('highpass', f, o), x).astype(np.float32)
def db(g): return 10**(g/20)
def gain(x, g): return (x*db(g)).astype(np.float32)

def pitch(x, ratio):
    """Varispeed: ratio < 1 = lower and longer (heavier), > 1 = higher and shorter."""
    f = Fraction(ratio).limit_denominator(200)
    return resample_poly(x, f.denominator, f.numerator).astype(np.float32)

def fade(x, fin=0.0, fout=0.0):
    x = x.copy(); n = len(x)
    i = int(fin*SR); o = int(fout*SR)
    if i: x[:i] *= np.sin(np.linspace(0, np.pi/2, i))**2
    if o: x[n-o:] *= np.cos(np.linspace(0, np.pi/2, o))**2
    return x

def fit(x, dur, fout=0.04):
    n = int(dur*SR)
    if len(x) < n: x = np.concatenate([x, np.zeros(n - len(x), np.float32)])
    return fade(x[:n], 0, min(fout, dur/2))

def mix(*layers):
    """layers: (signal, offset_seconds, gain_db)"""
    n = max(int(o*SR) + len(s) for s, o, g in layers)
    out = np.zeros(n, np.float32)
    for s, o, g in layers:
        i = int(o*SR); out[i:i+len(s)] += s*db(g)
    return out

def peak_time(x):
    return int(np.argmax(np.abs(x)))/SR

def from_peak(x, pre=0.004):
    """Start just before the loudest sample (onset of an impact)."""
    i = max(0, int((peak_time(x) - pre)*SR)); return x[i:]

def onset(x, thr_db=-40, pre=0.001):
    """Trim leading silence: start where the signal first comes within thr_db of its peak."""
    a = np.abs(x); pk = a.max() + 1e-12
    idx = np.argmax(a > pk*db(thr_db)); i = max(0, idx - int(pre*SR))
    out = x[i:].copy()
    k = int(.0015*SR); out[:k] *= np.linspace(0, 1, k)        # 1.5 ms de-click ramp
    return out

def normalize(x, peak_db=-3.0):
    return (x / (np.abs(x).max() + 1e-12) * db(peak_db)).astype(np.float32)

def make_loop(x, dur, xf=0.25):
    """Seamless loop of length dur: equal-power crossfade of the tail into the head."""
    n = int(dur*SR); m = int(xf*SR)
    assert len(x) >= n + m, "source too short for loop"
    body = x[:n].copy(); tail = x[n:n+m]
    t = np.linspace(0, np.pi/2, m)
    body[:m] = body[:m]*np.sin(t) + tail*np.cos(t)
    return body

def noise(dur, seed=0, color='pink'):
    rng = np.random.default_rng(seed); n = int(dur*SR)
    w = rng.standard_normal(n)
    if color == 'pink':
        f = np.fft.rfft(w); k = np.arange(len(f)); k[0] = 1; f /= np.sqrt(k); w = np.fft.irfft(f, n)
    return (w/np.abs(w).max()).astype(np.float32)

def write(path, x, loop=False):
    if not loop: x = onset(x)
    x = normalize(x)
    sf.write(path, x, SR, subtype='PCM_16')
    return x
