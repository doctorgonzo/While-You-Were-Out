"""Print format + detected events for audio files.  Usage: python3 analyze.py file.wav [...]"""
import sys, numpy as np, soundfile as sf

def load_mono(p):
    x, sr = sf.read(p, always_2d=True, dtype='float32')
    return x.mean(1), sr, x.shape[1]

def events(x, sr, hop_ms=5, floor_db=-40, rel_db=-30, min_gap=.08):
    hop = int(sr*hop_ms/1000)
    n = len(x)//hop
    env = np.sqrt(np.mean(x[:n*hop].reshape(n, hop)**2, 1) + 1e-12)
    db = 20*np.log10(env + 1e-12)
    peak = db.max(); thr = max(floor_db, peak + rel_db)
    on = db > thr; ev = []; i = 0
    while i < n:
        if on[i]:
            j = i
            while j < n and (on[j:j+int(min_gap*1000/hop_ms)].any()): j += 1
            ev.append((i*hop/sr, j*hop/sr, db[i:j].max())); i = j
        else: i += 1
    return ev, peak

def centroid(x, sr):
    if len(x) < 64: return 0
    s = np.abs(np.fft.rfft(x*np.hanning(len(x)))); f = np.fft.rfftfreq(len(x), 1/sr)
    return float((s*f).sum()/(s.sum()+1e-9))

if __name__ == "__main__":
    for p in sys.argv[1:]:
        x, sr, ch = load_mono(p)
        ev, pk = events(x, sr)
        print(f"\n== {p.split('/')[-1][:90]}\n   sr={sr} ch={ch} dur={len(x)/sr:.2f}s peak={pk:.1f}dBrms events={len(ev)}")
        for a, b, d in ev[:40]:
            seg = x[int(a*sr):int(b*sr)]
            print(f"   {a:7.3f}-{b:7.3f} ({b-a:5.3f}s) {d:6.1f}dB  centroid {centroid(seg, sr):6.0f}Hz")
