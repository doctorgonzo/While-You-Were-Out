"""Sound briefs 2 to 10 for While You Were Out. Run: python3 make_briefs2to10.py <out_dir>
Prints one summary line, plus any file that fails the format checks."""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfx import *

OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
R = {}
def S(name, n, d, loop, srcs, fn): R[name] = (n, d, loop, srcs, fn)
H = {}
def hit(key, i, count, dur, **k):
    kk = (key, count, dur)
    if kk not in H: H[kk] = hits(load(key), count, dur, **k)
    return H[kk][i % count]
def rng(s): return np.random.default_rng(s)

# ---------- shared synth bits ----------
def click(d, f):
    return hp(noise(d), 2500) * decay(d, .0015) + .4 * modes([f, f * 1.6], d, [.006, .004])
def creak(d, f0, f1, seed, lo=700, hi=2600):
    r = rng(seed); tt = t(d)
    f = np.interp(tt, [0, d], [f0, f1]) * (1 + .08 * lp(r.standard_normal(len(tt)).astype(np.float32), 15) * 8)
    ph = np.cumsum(f / SR); pulses = (np.diff(np.floor(ph), prepend=0) > 0).astype(np.float32)
    return (bp(pulses, lo, hi) + .5 * bp(pulses, hi, hi * 2)) * np.sin(np.linspace(0, np.pi, len(tt))) ** .5
def clang(d, f0, seed):
    r = rng(seed)
    ring = modes([f0 * k * r.uniform(.97, 1.03) for k in (1, 1.53, 2.31, 3.17, 4.4)], d, [.12, .09, .07, .05, .03], [1, .7, .5, .35, .2])
    return hp(ring + .8 * bp(noise(d), 800, 6000) * decay(d, .015), 120)
def whoosh(d, lo=300, hi=2500):
    e = np.sin(np.linspace(0, np.pi, int(d * SR))) ** 2
    return bp(noise(d), lo, hi) * e
def grain(d, rate, lo, hi, seed=0):
    """Scrape/drag: band noise chopped into rough grains."""
    r = rng(seed); am = lp(np.abs(r.standard_normal(int(d * SR))).astype(np.float32), rate) * 6
    return bp(noise(d), lo, hi) * am
def hum(d, f=60, gains=(.3, 1, .35, .15)):
    return modes([f, 2 * f, 3 * f, 4 * f], d, [1e9] * 4, list(gains))
def glide(x, s0, s1):
    """Play x with pitch sliding from s0 to s1 semitones."""
    n = len(x); rate = 2 ** (np.linspace(s0, s1, n) / 12); pos = np.cumsum(rate); pos = pos[pos < n - 1]
    return np.interp(pos, np.arange(n), x).astype(np.float32)
def comp(x, drive=3.0):
    """Even out a sound with spiky clicks: scale by its typical level, then soft-limit the peaks."""
    e, n = env(x, .05); ref = np.median(e[e > e.max() * 1e-3]) + 1e-9
    return np.tanh(x / ref / drive).astype(np.float32)
def at(*events, length):   # events: (signal, time, dB)
    return mix(*events, length=length)

# ================= brief 2: saw and bricks =================
def saw_loop(v):
    d = 3.4; tt = t(d)
    stroke = np.abs(np.sin(2 * np.pi * 1.0 * tt)) ** .6            # two strokes a second
    teeth = .6 + .4 * (np.sin(2 * np.pi * 260 * tt * (1 + .1 * np.sin(2 * np.pi * 1.0 * tt))) > 0)
    rasp = bp(noise(d), 900, 6000) * stroke * teeth
    body = bp(noise(d), 150, 600) * stroke * .5
    return loopify(rasp + body, 3, .2)
S("saw_cutting", 1, 3, True, ["synth"], saw_loop)
S("saw_through", 2, 1, False, ["icecrack", "books"],
  lambda v: at((hit("icecrack", v, 2, .3), 0, -2), (lp(hit("books", v, 2, .8), 4000), .12, 0), (thump(.4, 70 + 10 * v, .06), .35, -2), length=1))
def brick_hit(v):
    r = rng(30 + v)
    return at((lp(pitch(hit("icecrush", v, 3, .3), -9), 3500), 0, 0), (thump(.3, 90 + 10 * v, .04, 2000), 0, -2),
              (thump(.15, 130, .02, 2500), .17 + .03 * v, -9), (thump(.12, 150, .015, 2500), .29 + .02 * v, -14), length=.5)
S("brick_hit", 3, .5, False, ["icecrush", "synth"], brick_hit)
S("brick_throw", 2, .3, False, ["pant", "synth"],
  lambda v: at((pitch(hit("pant", v, 2, .25), -3), 0, 0), (whoosh(.2, 200, 1500), .08, -4), length=.3))

# ================= brief 3: traps and tools =================
def twang(d, f):
    tt = t(d); return np.sin(2 * np.pi * f * tt * (1 + .02 * np.sin(2 * np.pi * 9 * tt))).astype(np.float32) * decay(d, .1)
S("tripwire_snap", 2, .4, False, ["whip", "synth twang"],
  lambda v: at((hp(hit("whip", v, 2, .15), 1000), 0, 0), (twang(.4, [190, 230][v]) + .4 * twang(.4, [380, 460][v]), .01, -4), length=.4))
S("trapdoor_open", 2, .8, False, ["latch", "woodhit"],
  lambda v: at((hit("latch", v, 2, .2), 0, 0), (lp(hit("woodhit", v, 3, .4), 4500), .3, 0), (lp(hit("woodhit", v + 1, 3, .4), 4500), .42 + .03 * v, -1), length=.8))
S("trapdoor_close", 1, .8, False, ["woodhit", "latch", "synth creak"],
  lambda v: at((creak(.45, 180, 120, 5), 0, -6), (lp(hit("woodhit", 2, 3, .3), 3500), .45, -3), (hit("latch", 1, 2, .2), .55, 0), length=.8))
S("steel_door_slam", 2, 1, False, ["bangs", "metalwhoosh"],
  lambda v: at((hp(hit("metalwhoosh", v, 2, .25), 300), 0, -6), (hit("bangs", v, 2, .8), .18, 0), (thump(.6, 55, .12), .18, 0), length=1))
def steel_up(v):
    d = 1.15; rattle = grain(d, 60, 1500, 6000, 7) * .6
    return at((fit(pitch(steady(load("metaldrag"), 1.6), 4), d) * np.linspace(.6, 1, int(d * SR)), 0, 0), (rattle, 0, -4), (clang(.3, 600, 3), 1.0, -4), length=1.2)
S("steel_door_up", 1, 1.2, False, ["metaldrag", "synth"], steel_up)
S("switch_flip", 2, .2, False, ["latch", "synth"],
  lambda v: at((pitch(hit("latch", v, 2, .2), -3 - 2 * v), 0, 0), (thump(.12, 140, .02, 2500), 0, -6), length=.2))
def power(down):
    d = 1.3; sl = np.linspace(1, .35, int(d * SR)) if down else np.linspace(.35, 1, int(d * SR))
    ph = np.cumsum(60 * sl / SR) * 2 * np.pi
    h = sum(g * np.sin(k * ph) for k, g in ((1, .4), (2, 1), (3, .4), (4, .2))).astype(np.float32)
    h *= np.linspace(1, 0, len(h)) ** 1.5 if down else np.linspace(0, 1, len(h)) ** .7
    clunk = at((pitch(hit("latch", 0, 2, .2), -8), 0, 0), (thump(.3, 70, .06), 0, 0), length=.3)
    return at((clunk, 0, 0), (h, .05, -4), length=1.5)
S("power_off", 1, 1.5, False, ["latch", "synth hum"], lambda v: power(True))
S("power_on", 1, 1.5, False, ["latch", "synth hum"], lambda v: power(False))
S("wire_cut", 2, .3, False, ["synth"],
  lambda v: at((click(.05, 3400 + 300 * v), 0, 0), (modes([2100 + 200 * v, 5300], .25, [.05, .02], [1, .4]), .005, -6), (click(.04, 1800), .12, -10), length=.3))
S("lock_picking", 1, 4, True, ["lockt"], lambda v: comp(loopify(hp(steady(load("lockt"), 4.4), 800), 4, .3), 4))
S("lock_open", 1, .6, False, ["suitlock", "latch"],
  lambda v: at((hp(hit("suitlock", 0, 2, .15), 1500), 0, -4), (hit("latch", 0, 2, .3), .12, 0), (grain(.2, 80, 400, 3000), .15, -10), length=.6))
S("plank_down", 2, .6, False, ["woodhit", "synth"],
  lambda v: at((lp(pitch(hit("woodhit", v, 3, .35), 3), 5000), 0, 0), (lp(pitch(hit("woodhit", v + 1, 3, .25), 5), 5000), .14 + .04 * v, -7), length=.6))
S("plank_up", 1, .5, False, ["synth"], lambda v: at((grain(.45, 50, 300, 2500, 9) * np.linspace(.4, 1, int(.45 * SR)), 0, 0), (creak(.3, 160, 220, 11), .05, -10), length=.5))
S("doorstop_in", 1, .3, False, ["spear", "woodhit"],
  lambda v: at((hit("spear", 0, 3, .2), 0, 0), (pitch(hit("woodhit", 0, 3, .2), 7), .07, -4), (hit("spear", 1, 3, .15), .15, -8), length=.3))

# ================= brief 4: piano, cans, gas, sensor, mask =================
S("piano_creak", 2, .9, False, ["crane", "icecrack", "wind"],
  lambda v: at((hp(hit("crane", v, 2, .35), 300), 0, 0), (hit("icecrack", v, 2, .25), .32, 2), (whoosh(.55, 150, 1200), .35, -6), length=.9))
def strings(d, seed):
    r = rng(seed); notes = [55, 82.4, 98, 116.5, 146.8, 174.6, 207.7, 261.6, 311.1, 370, 440, 523, 622]
    y = np.zeros(int(d * SR), np.float32)
    for f in notes:
        for k in (1, 2, 3):
            ff = f * k * r.uniform(.985, 1.015); y += tone(ff, d, r.uniform(.6, 2.2)) * (r.uniform(.3, 1) / k)
    return y * (1 - np.exp(-t(d) / .004))
def key_scatter(d, seed):
    r = rng(seed); y = np.zeros(int(d * SR), np.float32)
    for _ in range(14):
        k = hit("key", r.integers(4), 4, .1) * r.uniform(.2, .7); i = int(r.uniform(.15, 1.6) * SR); y[i:i + len(k)] += k
    return y
S("piano_crash", 2, 3, False, ["woodhit", "icecrush", "books", "key", "synth strings"],
  lambda v: at((thump(.8, 45, .15), 0, 2), (lp(hit("woodhit", v, 3, .8), 5000), 0, 0), (lp(pitch(hit("icecrush", v, 3, .4), -5), 4000), .01, -3),
               (lp(hit("books", v, 2, 1.2), 5000), .05, -6), (strings(2.95, 50 + v), .01, -3), (key_scatter(2, 60 + v), .1, -2), length=3))
S("cans_swing", 2, 1.5, False, ["crane", "metalwhoosh", "synth"],
  lambda v: at((hp(hit("crane", v + 1, 2, .4), 300), 0, -4), (whoosh(1.1, 120, 900), .2, 0), (hp(hit("metalwhoosh", v, 2, .9), 600), .35, -8), length=1.5))
S("can_hit", 2, .6, False, ["punch", "gasp", "synth clang"],
  lambda v: at((clang(.4, 260 + 40 * v, 20 + v), 0, -2), (hit("punch", v, 4, .2), 0, -4), (pitch(hit("gasp", v, 2, .3), -4), .1, -6), length=.6))
def gas(v):
    d = 4; e = np.exp(-t(d) / 1.4) * (1 - np.exp(-t(d) / .02))
    return at((click(.05, 900) * 2, 0, 0), (hp(noise(d), 1800) * e + .3 * bp(noise(d), 400, 1800) * e, .02, 0), length=4)
S("gas_hiss", 1, 4, False, ["synth"], gas)
COUGH = [.5, .65, .8, 1.0]
S("cough", 4, 1, False, ["cough"], None)  # built below with its own lengths
S("gassed", 1, 1.5, False, ["cough", "punch", "synth"],
  lambda v: at((pitch(hit("cough", 3, 4, .6), -1), 0, 0), (hit("punch", 2, 4, .3), .75, 0), (thump(.4, 65, .08), .75, 0), (thump(.2, 110, .03), .95, -8), length=1.5))
S("sensor_beep", 1, .3, False, ["synth"],
  lambda v: at((fade(tone(3600, .06) + .3 * tone(7200, .06), .002, .01), 0, 0), (fade(tone(3600, .06) + .3 * tone(7200, .06), .002, .01), .1, 0), length=.3))
S("mask_on", 1, .8, False, ["velcro", "tshirt2", "respirator", "synth"],
  lambda v: at((comp(hit("velcro", 0, 2, .3), 5), 0, 0), (comp(hit("tshirt2", 0, 2, .3), 2), .05, -4), (click(.05, 1500), .32, -10), (comp(lp(hit("respirator", 0, 2, .4), 3000), 5), .4, 0), length=.8))
S("mask_breathing", 1, 6, True, ["respirator", "synth valve click"],
  lambda v: loopify(at((comp(lp(steady(load("respirator"), 6.6), 3500), 8), 0, 0), (lp(click(.04, 1200), 3000), 1.6, -16), (lp(click(.04, 1200), 3000), 4.6, -16), length=6.6), 6, .4))

# ================= brief 5: alarm, police, photos =================
def sq(f, d):
    return np.sign(np.sin(2 * np.pi * f * t(d))).astype(np.float32)
S("alarm_beep", 1, .15, False, ["synth"], lambda v: fade(lp(sq(2900, .15) + .5 * sq(3100, .15), 9000), .001, .01))
S("alarm_called", 1, 1.5, False, ["synth"],
  lambda v: at((fade(lp(sq(1400, 1.2), 7000), .005, .05), 0, 0), (phone_click(), .05, -6), (phone_click(), .6, -10), (bp(noise(1.4), 300, 3400) * .03, 0, 0), length=1.5))
def phone_click(): return hp(click(.03, 1800), 400)
def siren(v):
    d = 6; tt = t(d); f = 1050 + 400 * np.sin(2 * np.pi * tt / 6 - np.pi / 2)   # one slow wail, up and down, in 6 s
    ph = np.cumsum(f / SR) * 2 * np.pi
    y = (np.sin(ph) + .35 * np.sin(2 * ph) + .2 * np.sin(3 * ph)).astype(np.float32)
    return y
S("siren", 1, 6, True, ["synth"], siren)
def footsteps(d, n, rate, seed):
    r = rng(seed); y = np.zeros(int(d * SR), np.float32)
    for k in range(n):
        s = thump(.12, r.uniform(90, 120), .025, 1800) + .4 * bp(noise(.12), 800, 4000) * decay(.12, .01)
        i = int((k / rate + r.uniform(0, .02)) * SR); y[i:i + len(s)] += s
    return y
def cuffs():
    y = np.zeros(int(.35 * SR), np.float32)
    for k in range(7):
        c = click(.03, 3000 + 80 * k); i = int(k * .03 * SR); y[i:i + len(c)] += c * (.6 + .05 * k)
    return at((y, 0, 0), (click(.05, 2200) * 1.5, .25, 0), length=.35)
S("busted", 1, 2, False, ["cardoor", "synth steps and cuffs"],
  lambda v: at((hit("cardoor", 0, 2, .4), 0, 0), (hit("cardoor", 1, 2, .4), .12, -3), (footsteps(1.1, 6, 6, 4), .4, -4), (cuffs(), 1.55, 0), length=2))
S("camera_shutter", 2, .8, False, ["counter", "synth"],
  lambda v: at((click(.04, 2400 + 300 * v) * 1.5, 0, 0), (click(.03, 1500), .03, -4),
               (bp(fit(pitch(steady(load("servo"), .7), 8 + v), .45), 800, 6000), .15, -4), (hit("counter", v, 2, .15), .6, -6), length=.8))
S("photo_flip", 3, .2, False, ["cards", "page"],
  lambda v: pitch(hp(hit(["cards", "page", "cards"][v], v, 3, .2), 800), [0, 1, 2][v]))

# ================= brief 6: drone takeoff =================
def drone_up(v):
    g = glide(steady(load("quad"), 1.6), -14, 0); return fit(g * np.linspace(.3, 1, len(g)), 1)
S("drone_up", 1, 1, False, ["quad"], drone_up)

# ================= brief 7: sprinklers, blinds, water =================
def sprinkler(v):
    d = 2.4; y = np.zeros(int(d * SR), np.float32); r = rng(70)
    for k in range(int(d / .12)):
        s = hp(noise(.03), 2500) * decay(.03, .006) * r.uniform(.7, 1); i = int(k * .12 * SR); y[i:i + len(s)] += s
    spray = hp(lp(noise(d), 9000), 3000) * .08
    return y + spray     # exactly one turn; tick spacing divides it evenly
S("sprinkler", 1, 2.4, True, ["synth"], sprinkler)
def clatter(d, n, seed):
    r = rng(seed); y = np.zeros(int(d * SR), np.float32)
    for _ in range(n):
        c = click(.03, r.uniform(1800, 3500)) * r.uniform(.3, 1); i = int(r.uniform(0, d - .05) * SR); y[i:i + len(c)] += c
    return y
S("blinds_shut", 1, .6, False, ["synth"],
  lambda v: at((bp(noise(.3), 1500, 5000) * np.linspace(.3, 1, int(.3 * SR)), 0, -4), (clatter(.35, 30, 80), .18, 0), length=.6))
S("blinds_open", 1, .6, False, ["synth"],
  lambda v: at((clatter(.25, 18, 81), 0, 0), (bp(noise(.35), 1200, 4500) * np.linspace(1, .3, int(.35 * SR)), .05, -4), (clatter(.15, 8, 82), .4, -4), length=.6))
S("someone_outside", 1, 1, False, ["dog"],
  lambda v: at((lp(hp(hit("dog", 0, 3, .35, gap=.3), 300), 1800), 0, 0), (lp(hp(hit("dog", 1, 3, .35, gap=.3), 300), 1800), .38, -1), length=1))
S("lens_wet", 2, .4, False, ["bottlewater", "spraybottle"],
  lambda v: at((hit("bottlewater", v, 2, .4), 0, 0), (hit("spraybottle", v, 2, .2), 0, -6), length=.4))
def soaked(v):
    q = steady(load("quad"), 1.4); m = glide(q, 0, -9)[: int(.9 * SR)]
    stut = (np.sin(2 * np.pi * 11 * t(len(m) / SR)) > -.3).astype(np.float32)
    return at((hit("submerge", 0, 1, .4), 0, 0), (clatter(.25, 25, 90) * .5, .1, -6), (m * stut, .05, -3), length=1)
S("drone_soaked", 1, 1, False, ["submerge", "quad", "synth"], soaked)

# ================= brief 8: owner vs burglar =================
S("grab", 2, .4, False, ["crgrab", "tshirt2", "gasp"],
  lambda v: at((hit("tshirt2", v, 2, .3), 0, 0), (hit("crgrab", v, 2, .2), 0, -4), (pitch(hit("gasp", 0, 2, .3), [-2, 0][v]), .08, -4), length=.4))
S("struggle", 1, 2, True, ["choke", "tshirt"],
  lambda v: loopify(at((lp(steady(load("choke"), 2.5), 6000), 0, 0), (footsteps(2.5, 5, 2.2, 12) * .6, .1, -8), length=2.5), 2, .3))
S("shove", 2, .4, False, ["punch", "pant"],
  lambda v: at((hit("punch", v, 4, .2), 0, 0), (hit("tshirt", v, 4, .2), 0, -6), (pitch(hit("pant", v, 2, .3), -2), .05, -4), length=.4))
S("body_fall", 2, .7, False, ["punch", "synth"],
  lambda v: at((thump(.5, 60 + 8 * v, .09), 0, 0), (hit("punch", v + 2, 4, .3), 0, -4), (thump(.2, 130, .03, 2500), .2 + .05 * v, -6), length=.7))
def spill(v):
    r = rng(5); roll = modes([3100, 5200], .6, [.3, .2]) * (.5 + .5 * np.sin(2 * np.pi * np.linspace(18, 5, int(.6 * SR)) * t(.6))) * np.linspace(1, 0, int(.6 * SR))
    return at((hit("coins", 0, 3, .4), 0, 0), (click(.05, 2200), .1, -2), (hit("coinflip", 1, 3, .3), .2, -4), (clatter(.3, 8, 6), .15, -6), (roll * .3, .35, -6), length=1)
S("spill", 1, 1, False, ["coins", "coinflip", "synth"], spill)
S("gasp", 3, .5, False, ["gasp"], lambda v: lp(pitch(hit("gasp", v, 2, .5), [0, -2, 1][v]), 6000))

# ================= brief 9: house running =================
S("shower_running", 1, 6, True, ["rain"], lambda v: loopify(lp(hp(steady(load("rain"), 7), 250), 8000), 6, 1.0))
S("tap_running", 1, 4, True, ["bottlewater", "rain"],
  lambda v: loopify(at((bp(steady(load("rain"), 5), 600, 5000), 0, -2), (bp(noise(5), 300, 1200) * (.6 + .4 * lp(noise(5), 8) * 10), 0, -16), length=5), 4, .6))
S("toilet_flush", 1, 6, False, ["flush"], lambda v: sec(load("flush"), 0, 6.5))
S("microwave_hum", 1, 3, True, ["fridgehum", "synth plate"],
  lambda v: loopify(at((lp(steady(load("fridgehum"), 3.6), 2500), 0, 0), (bp(noise(3.6), 80, 300) * .2, 0, -8), length=3.6), 3, .4))
S("stove_on", 1, 4, True, ["synth"], lambda v: loopify(at((lp(hum(4.6, 120, (1, .4, .2, .1)) + .2 * bp(noise(4.6), 2000, 6000), 6000), 0, 0), (click(.03, 2500), 1.3, -10), (click(.03, 2700), 3.4, -12), length=4.6), 4, .4))
S("tap_turn", 2, .3, False, ["synth"], lambda v: at((creak(.18, 900 + 200 * v, 600, 100 + v, 1500, 4500), 0, 0), (click(.03, 2000), .17, -6), length=.3))
S("microwave_ding", 1, 1, False, ["synth"], lambda v: modes([2637, 2637 * 2.76, 2637 * 5.4], 1, [.4, .2, .1], [1, .35, .15]) * (1 - np.exp(-t(1) / .002)))
def bottles(seed):
    r = rng(seed); y = np.zeros(int(.4 * SR), np.float32)
    for _ in range(4):
        b = modes([r.uniform(900, 1500), r.uniform(2400, 3600)], .2, [.04, .02]); i = int(r.uniform(0, .2) * SR); y[i:i + len(b)] += b * r.uniform(.3, .8)
    return y
S("fridge_open", 1, .5, False, ["suitopen", "synth seal and bottles"],
  lambda v: at((bp(noise(.08), 200, 1500) * decay(.08, .02), 0, 0), (hit("suitopen", 0, 2, .3), .02, -8), (bottles(1), .06, -4), length=.5))
S("fridge_shut", 1, .5, False, ["synth"], lambda v: at((thump(.25, 85, .04, 1200), 0, 0), (bottles(2), .01, -8), (bp(noise(.06), 200, 900) * decay(.06, .015), 0, -6), length=.5))
S("stove_open", 1, .7, False, ["stairdoor", "synth springs"], lambda v: at((creak(.5, 120, 260, 120), 0, 0), (hit("stairdoor", 0, 2, .3), .45, -4), length=.7))
S("stove_shut", 1, .7, False, ["stairdoor", "synth springs"], lambda v: at((creak(.35, 260, 150, 121), 0, -2), (hit("stairdoor", 1, 2, .35), .33, 0), length=.7))
def china(f, d=.3): return modes([f, f * 2.3, f * 4.1], d, [.08, .05, .03], [1, .5, .3]) + .4 * hp(noise(d), 2000) * decay(d, .005)
S("toilet_open", 1, .6, False, ["synth"], lambda v: at((grain(.35, 70, 800, 4000, 130) * .8, 0, 0), (china(900), .38, 0), length=.6))
S("toilet_shut", 1, .6, False, ["synth"], lambda v: at((grain(.2, 70, 800, 4000, 131) * .6, 0, -4), (china(820), .2, 0), (china(1100, .2), .3, -12), length=.6))
S("microwave_open", 1, .3, False, ["power", "latch"], lambda v: at((hit("power", 0, 2, .1), 0, 0), (hit("latch", 0, 2, .2), .06, -2), length=.3))
S("microwave_shut", 1, .3, False, ["latch"], lambda v: at((hit("latch", 1, 2, .2), 0, 0), (thump(.15, 160, .02, 2500), 0, -6), length=.3))

# ================= brief 10: tapes =================
S("vcr_insert", 1, 1.5, False, ["servo", "latch", "synth"],
  lambda v: at((click(.04, 1600), 0, 0), (bp(noise(.25), 400, 3000) * np.linspace(1, .3, int(.25 * SR)), .05, -8),
               (fit(bp(steady(load("servo"), 1.2), 150, 4000), .8), .3, -4), (pitch(hit("latch", 0, 2, .25), -6), 1.12, 0), (thump(.3, 75, .05), 1.12, -2), length=1.5))
S("tape_take", 2, .4, False, ["cards", "synth"], lambda v: at((grain(.28, 90, 1000, 5000, 140 + v) * np.linspace(.5, 1, int(.28 * SR)), 0, 0), (click(.03, 1900), .27, -6), length=.4))
S("tape_put_back", 2, .4, False, ["synth"], lambda v: at((grain(.25, 90, 1000, 5000, 150 + v), 0, -2), (thump(.12, 210, .02, 3000), .26, 0), (click(.03, 1400), .26, -6), length=.4))
def pen(v):
    r = rng(160 + v); d = .8; y = np.zeros(int(d * SR), np.float32)
    for k in range(5):
        L = r.uniform(.07, .14); s = bp(noise(L), 2500, 8000) * np.sin(np.linspace(0, np.pi, int(L * SR))) ** .5
        s += .3 * creak(L, r.uniform(500, 900), r.uniform(400, 1100), k + 10 * v, 1800, 5000)
        i = int((.02 + k * .15) * SR); y[i:i + len(s)] += s
    return y
S("pen_write", 2, .8, False, ["synth"], pen)

# ---------------- build ----------------
credits, made, bad = {}, 0, []
for name, (n, d, loop, srcs, fn) in R.items():
    for v in range(n):
        if name == "cough":
            d = COUGH[v]; x = pitch(hit("cough", v, 4, d + .1), [0, -1, 1, -2][v])
        else:
            x = fn(v)
        x = finish(x, d, loop)
        fn_ = f"{name}_{v+1:02d}" if n > 1 else name
        sf.write(f"{OUT}/{fn_}.wav", x, SR, subtype="PCM_16"); made += 1
        p = check(fn_, x, d, loop)
        if p: bad.append(f"{fn_}: {', '.join(p)}")
    credits[name] = [SRC.get(s, s) for s in srcs]
json.dump(credits, open(f"{OUT}/_credits2.json", "w"), indent=1)
print(f"{made} files made, {len(bad)} with problems"); print("\n".join(bad))
