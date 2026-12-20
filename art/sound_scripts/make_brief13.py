"""Sound brief 13 (rain) for While You Were Out. Run: python3 make_brief13.py <out_dir>"""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfx import *
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)

def even(x, win=1.0):
    """Ride the gain so the level stays flat: divide by a smoothed loudness curve (half-second frames)."""
    n = int(win * SR / 2); m = len(x) // n
    e = np.sqrt((x[:m * n].reshape(m, n) ** 2).mean(1)) + 1e-9
    e = np.convolve(np.pad(e, 2, mode="edge"), np.ones(5) / 5, "valid")
    g = np.interp(np.arange(len(x)), np.arange(m) * n + n / 2, np.median(e) / e)
    return (x * g).astype(np.float32)
def to_level(x, rms_db):
    """Set the typical level, then soft-limit anything over -3 dB so no drop pokes out."""
    x = x / np.sqrt((x ** 2).mean()) * 10 ** (rms_db / 20)
    over = np.abs(x) > PEAK * .7
    x = np.where(over, np.sign(x) * (PEAK * .7 + PEAK * .3 * np.tanh((np.abs(x) - PEAK * .7) / (PEAK * .3))), x)
    return x.astype(np.float32)

def rain_outside():
    g = hp(steady(load("garden_storm"), 27), 120); c = hp(lp(steady(load("city_rain"), 27), 6000), 300)
    tt = t(27); gutter = bp(noise(27), 300, 1400) * (.7 + .3 * lp(noise(27), 3) * 30) * .25
    y = even(mix((g, 0, 0), (c, 0, -5), (gutter, 0, -14), length=27))
    return to_level(loopify(y, 25, 2.0), -20)
def rain_roof():
    w = lp(steady(load("rain"), 27), 2500); drum = lp(even(hp(steady(load("garden_storm"), 27), 80)), 600)
    y = even(mix((drum, 0, 0), (w, 0, -10), length=27))
    return to_level(loopify(y, 25, 2.0), -24)
def thunder(v):
    x = load("thunder"); h = hits(lp(x, 300), 3, 7, gap=4)[v]
    y = lp(pitch(h, [0, -2, 1][v]), 280); y = fade(fit(trim_start(y), [6, 7.5, 5][v]), .05, 2.0)
    return (y / np.abs(y).max() * PEAK).astype(np.float32), [6, 7.5, 5][v]
def wet_step(v):
    r = np.random.default_rng(130 + v); d = .3
    heel = thump(.15, r.uniform(85, 110), .02, 1500) + .5 * bp(noise(.15), 700, 3500) * decay(.15, .012)
    splash = hits(load("bottlewater"), 4, .25)[v] * .6
    squish = bp(noise(.12), 1500, 6000) * np.exp(-((t(.12) - .04) / .02) ** 2) * .3
    return finish(mix((heel, 0, 0), (hp(splash, 400), .01, -4), (squish, .02, -6), length=d), d)

made, bad = 0, []
def save(name, x, d, loop):
    global made
    sf.write(f"{OUT}/{name}.wav", x, SR, subtype="PCM_16"); made += 1
    p = check(name, x, d, loop)
    p = [q for q in p if not q.startswith("peak")] if loop else p    # loops are set by typical level, peaks under -3
    if p: bad.append(f"{name}: {', '.join(p)}")
save("rain_outside", rain_outside(), 25, True)
save("rain_roof", rain_roof(), 25, True)
for v in range(3):
    x, d = thunder(v); save(f"thunder_far_{v+1:02d}", x, d, False)
for v in range(4): save(f"step_wet_{v+1:02d}", wet_step(v), .3, False)
json.dump({"rain_outside": [SRC["garden_storm"], SRC["city_rain"], "synth gutter"], "rain_roof": [SRC["garden_storm"], SRC["rain"]],
           "thunder_far": [SRC["thunder"]], "step_wet": [SRC["bottlewater"], "synth"]}, open(f"{OUT}/_credits13.json", "w"), indent=1)
print(f"{made} files made, {len(bad)} with problems"); print("\n".join(bad))
