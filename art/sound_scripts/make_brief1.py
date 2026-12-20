"""Sound brief 1 for While You Were Out. Run: python3 make_brief1.py <out_dir>
Prints one summary line, plus any file that fails the format checks."""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfx import *

OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
R = {}   # name -> (versions, seconds, loop, sources, builder(v))
def S(name, n, d, loop, srcs, fn): R[name] = (n, d, loop, srcs, fn)
H = {}
def hit(key, i, count, dur, **k):
    kk = (key, count, dur)
    if kk not in H: H[kk] = hits(load(key), count, dur, **k)
    return H[kk][i % count]

# ---------------- the van ----------------
def van_idle_src(): return pitch(hp(steady(load("diesel"), 4), 30), 3)
def starter(d):
    tt = t(d); crank = 0.5 + 0.5 * np.sign(np.sin(2 * np.pi * 9 * tt))
    whir = sum(np.sin(2 * np.pi * f * tt) for f in (180, 360, 545)).astype(np.float32)
    return lp(whir * crank + 0.3 * noise(d) * crank, 2500) * 0.5
def van_start(v):
    idle = van_idle_src()[: int(1.2 * SR)]
    rev = idle * np.interp(t(1.2), [0, .15, .45, 1.2], [.3, 1.4, 1, .9]).astype(np.float32)
    return mix((starter(0.55), 0, 0), (thump(0.3, 55), 0.5, -2), (rev, 0.45, 0))
S("van_start", 1, 1.5, False, ["diesel"], van_start)
S("van_idle", 1, 3, True, ["diesel"], lambda v: loopify(van_idle_src(), 3))
S("van_drive", 1, 3, True, ["drive"], lambda v: loopify(hp(steady(load("drive"), 4), 40), 3))
S("van_brake", 2, .6, False, ["squeal", "pedal"],
  lambda v: mix((bp(pitch(hit("squeal", v, 2, .6), [2, -1][v]), 600, 5000), 0, 0), (lp(hit("pedal", v, 2, .3), 3000), 0, -10)))
S("van_bump", 2, .4, False, ["tireiron"],
  lambda v: mix((thump(.4, [62, 70][v], .07), 0, 0), (lp(pitch(hit("tireiron", v, 2, .3), -7), 2500), .01, -8)))

# ---------------- outside ----------------
def mower(d):
    tt = t(d); f = 48 * (1 + .03 * np.sin(2 * np.pi * .13 * tt))
    ph = np.cumsum(f / SR); buzz = ((ph % 1) < .2).astype(np.float32) - .2
    return lp(hp(buzz + .1 * noise(d), 90), 900) * (0.7 + 0.3 * np.sin(2 * np.pi * .05 * tt + 1))
S("day_outside", 1, 20, True, ["birds", "pipits"],
  lambda v: loopify(mix((hp(sec(load("birds"), 5, 27), 150), 0, 0), (hp(sec(load("pipits"), 10, 32), 300), 0, -6)), 20, 1.0))
def creak(d, f0, f1, seed):
    """Hinge creak: stick-slip pulses whose rate glides f0->f1, through a woody resonance."""
    r = np.random.default_rng(seed); tt = t(d)
    f = np.interp(tt, [0, d], [f0, f1]) * (1 + .08 * lp(r.standard_normal(len(tt)).astype(np.float32), 15) * 8)
    ph = np.cumsum(f / SR); pulses = (np.diff(np.floor(ph), prepend=0) > 0).astype(np.float32)
    y = bp(pulses, 700, 2600) + .5 * bp(pulses, 2600, 5000)
    return y * np.sin(np.linspace(0, np.pi, len(y))) ** .5
S("gate_open", 1, .6, False, ["latch", "synth hinge"],
  lambda v: mix((hit("latch", 0, 2, .2), 0, 0), (creak(.48, 140, 260, 1), .1, -2)))
S("gate_close", 1, .6, False, ["latch", "synth hinge"],
  lambda v: mix((creak(.42, 240, 120, 2), 0, -2), (hit("latch", 1, 2, .2), .4, 0)))
S("dog_far", 2, 2, False, ["dog"],
  lambda v: lp(hp(hit("dog", v, 2, 2.2, gap=1.5), 350), 1300))

# ---------------- build mode ----------------
S("build_place", 3, .3, False, ["casedown"], lambda v: pitch(hit("casedown", v, 3, .35), [2, 4, 6][v]))
S("build_remove", 3, .3, False, ["grab"], lambda v: hp(pitch(hit("grab", v, 3, .35), [3, 5, 7][v]), 200))
S("build_wall", 3, .4, False, ["spear"], lambda v: mix((hit("spear", v, 3, .4), 0, 0), (thump(.3, 110 + 15 * v, .04, 1500), 0, -6)))
S("build_wire", 1, .3, False, ["carab", "switch"], lambda v: mix((hp(hit("carab", 0, 2, .3), 400), 0, -2), (hit("switch", 0, 1, .2), .03, -3)))

# ---------------- menus ----------------
S("ui_hover", 1, .1, False, ["uiclick"], lambda v: hp(pitch(hit("uiclick", 0, 2, .1), 5), 300))
S("ui_click", 1, .1, False, ["power"], lambda v: mix((hit("power", 0, 2, .12), 0, 0), (thump(.08, 150, .02, 2000), 0, -8)))
S("ui_back", 1, .1, False, ["power"], lambda v: pitch(hit("power", 1, 2, .12), -4))
S("ui_denied", 1, .25, False, ["deny", "power"], lambda v: mix((hit("deny", 0, 1, .25), 0, 0), (pitch(hit("power", 0, 2, .1), -6), 0, -6)))
S("proved", 1, 1.5, False, ["success"], lambda v: hit("success", 0, 1, 1.6))

# ---------------- steps and the burglar ----------------
def wood_step(v, heavy):
    r = np.random.default_rng(10 + v + 20 * heavy); d = .2
    body = modes([r.uniform(95, 125) * (0.8 if heavy else 1), r.uniform(210, 260), r.uniform(430, 520)], d,
                 [.05 if heavy else .035, .03, .015], [1, .6, .35])
    scuff = bp(noise(d), 600, 4000) * decay(d, .012) * .5
    creak = (tone(r.uniform(700, 900), d) * np.exp(-((t(d) - .07) / .03) ** 2) * .15) if v % 2 else 0
    return mix((body * (1.4 if heavy else 1), 0, 0), (scuff, 0, -4), (creak if v % 2 else np.zeros(1), 0, -10))
S("step_stairs", 4, .2, False, ["synth"], lambda v: wood_step(v, False))
S("step_carry", 4, .2, False, ["synth", "tshirt"], lambda v: mix((wood_step(v + 4, True), 0, 0), (hit("tshirt", v, 4, .2), 0, -14)))
def click(d, f):
    return hp(noise(d), 2500) * decay(d, .0015) + .4 * modes([f, f * 1.6], d, [.006, .004])
S("flashlight", 1, .1, False, ["synth"], lambda v: mix((click(.03, 3200), 0, 0), (click(.03, 2600), .045, -4)))
S("breath_hurry", 1, 4, True, ["pant"], lambda v: loopify(lp(steady(load("pant"), 4.4), 5000), 4, .3))
S("drone_fly", 1, 3, True, ["quad"], lambda v: loopify(steady(load("quad"), 3.4), 3, .3))

# ---------------- storage ----------------
def roll(d, up):
    drag = steady(load("metaldrag"), d * 1.3)
    rattle = bp(noise(d), 1500, 6000) * (0.5 + 0.5 * (np.sin(2 * np.pi * 22 * t(d)) > .6))
    return fit(pitch(drag, 3 if up else 0), d) + 0.15 * rattle * decay(d, 2)
def clang(d, f0, seed):
    """A roll-up door hitting its stop: short inharmonic metal ring plus a noise crack, no low boom."""
    r = np.random.default_rng(seed)
    ring = modes([f0 * k * r.uniform(.97, 1.03) for k in (1, 1.53, 2.31, 3.17, 4.4)], d, [.12, .09, .07, .05, .03], [1, .7, .5, .35, .2])
    return hp(ring + .8 * bp(noise(d), 800, 6000) * decay(d, .015), 120)
S("storage_door_up", 1, 2, False, ["metaldrag", "synth clang"], lambda v: mix((roll(1.6, True) / (np.abs(roll(1.6, True)).max() + 1e-9), 0, 0), (clang(.45, 520, 1) / (np.abs(clang(.45, 520, 1)).max()), 1.5, -2)))
S("storage_door_down", 1, 2, False, ["metaldrag", "synth clang"], lambda v: mix((roll(1.55, False) / (np.abs(roll(1.55, False)).max() + 1e-9), 0, 0), (clang(.5, 330, 2) / np.abs(clang(.5, 330, 2)).max(), 1.48, -1), (thump(.3, 95, .04, 1500), 1.48, -8)))
def ticks(d, n):
    r = np.random.default_rng(3); y = np.zeros(int(d * SR), np.float32)
    for _ in range(n):
        i = int(r.uniform(.3, d - .3) * SR); k = hp(noise(.03), 2000) * decay(.03, .004); y[i:i + len(k)] += k * .3
    return y
def soft_hum(d):
    return lp(modes([60, 120, 180, 240], d, [1e9] * 4, [.3, 1, .35, .15]), 400)
S("storage_inside", 1, 15, True, ["traffic", "synth hum and ticks"],
  lambda v: loopify(mix((lp(hp(sec(load("traffic"), 20, 37), 60), 900), 0, 0), (soft_hum(16), 0, -22), (ticks(16, 4), 0, -14)), 15, 1.0))
S("storage_drop", 3, .4, False, ["casedown"], lambda v: mix((lp(pitch(hit("casedown", v, 3, .5), -[3, 5, 4][v]), 3000), 0, 0), (thump(.3, 70 + 8 * v, .05), 0, -4)))

# ---------------- the phone ----------------
S("phone_pickup", 1, .4, False, ["phone"], lambda v: hit("phone", 0, 2, .45))
S("phone_hangup", 1, .4, False, ["phone"], lambda v: hit("phone", 1, 2, .45))
DT = {d: f for d, f in zip("1234567890", [(697, 1209), (697, 1336), (697, 1477), (770, 1209), (770, 1336), (770, 1477), (852, 1209), (852, 1336), (852, 1477), (941, 1336)])}
def phone_line(x): return bp(x, 300, 3400)
def dial(v):
    y = np.zeros(int(1.2 * SR), np.float32)
    for k, dgt in enumerate("5550192"):
        a, b = DT[dgt]; s = fade(tone(a, .1) + tone(b, .1), .003, .005); i = int((k * .165) * SR); y[i:i + len(s)] += s
    return phone_line(y)
S("phone_dial", 1, 1.2, False, ["synth DTMF"], dial)
def ringback(v):
    y = np.zeros(int(4 * SR), np.float32); s = fade((tone(440, 1.2) + tone(480, 1.2)) * .5, .01, .02)
    for st in (0, 2.0): y[int(st * SR): int(st * SR) + len(s)] += s
    return phone_line(y + .01 * noise(4))
S("phone_ringing", 1, 4, False, ["synth ringback"], ringback)
FENCE = [((1, 1.15), 1.6, 1), ((1.05, 1.2), 1.4, 2), ((1, .9), 1.1, 3), ((.95, .85), 1.3, 4), ((1.2, 1.5), 1.8, 5), ((1.1, .8), 1.0, 6)]
S("fence_mumble", 6, 2, False, ["synth voice"], None)  # lengths vary, built below
S("boss_grumble", 4, 1, False, ["synth voice"],
  lambda v: lp(mumble(1, [105, 98, 112, 92][v], (1.05, .8), 5, .35, 40 + v), 3500))

# ---------------- money and work ----------------
def register(v):
    bell = modes([2093, 2637, 4186, 5274], .8, [.35, .25, .15, .1], [1, .5, .3, .15])
    drawer = bp(noise(.25), 300, 3000) * np.linspace(1, .2, int(.25 * SR)) * .4
    return mix((hit("power", 0, 2, .1), 0, -4), (drawer, .05, -6), (bell, .08, -2), (thump(.2, 90, .04), .28, -6), (hit("coins", 0, 2, .4), .3, -10))
S("cash_register", 1, .8, False, ["synth bell", "power", "coins"], register)
S("coins", 3, .4, False, ["coins", "coinflip"], lambda v: mix((pitch(hit("coins", v, 3, .4), [0, 2, -2][v]), 0, 0), (hit("coinflip", v, 3, .3), .05, -6)))
S("typing", 4, .1, False, ["key", "synth"], lambda v: mix((lp(pitch(hit("key", v, 4, .1), -3 + v), 6000), 0, 0), (thump(.08, 200 + 20 * v, .015, 3000), 0, -6)))
S("tv_static", 1, 4, True, ["synth"], lambda v: loopify(lp(hp(noise(4.5), 500), 9000) * (1 + .15 * lp(noise(4.5), 40) * 10), 4, .3))
def murmur(v):
    w = sec(load("walla"), 30 + 40 * v, 48 + 40 * v); c = sec(load("cheer"), 5 + 9 * v, 9 + 9 * v)
    y = lp(hp(mix((w, 0, 0), (fade(c, .5, 1.5), 6 + 2 * v, -10)), 180), 1600)
    y = np.tanh(3 * y / (np.sqrt((y ** 2).mean()) * 10))
    return loopify(y, 15, 1.0)
S("tv_murmur", 2, 15, True, ["walla", "cheer"], murmur)
S("tool_switch", 3, .25, False, ["tshirt", "basket", "carab"],
  lambda v: mix((hit("tshirt", v + 1, 4, .25), 0, 0), (lp(hit("basket", v, 3, .2), 2500), .02, -8), (hp(hit("carab", 1, 2, .15), 1500), .08, -14)))

# ---------------- brief 11: arcade ----------------
def arcade(v):
    r = np.random.default_rng(11); y = np.zeros(int(13 * SR), np.float32)
    def sqw(f, d): return np.sign(np.sin(2 * np.pi * f * t(d))).astype(np.float32) * .5
    def put(x, at): i = int(at * SR); y[i:i + len(x)] += x[: len(y) - i]
    tune = [523, 659, 784, 659, 698, 880, 784, 0, 523, 494, 440, 494, 523]
    for k, f in enumerate(tune):
        if f: put(fade(sqw(f, .14), .002, .02), k * .16)
        put(fade(sqw([131, 98][k % 2], .14), .002, .03) * .6, k * .16)
    tt = 2.3
    for k in range(22):                       # attract-mode bleeps
        f = r.choice([880, 1175, 1568, 2093]); put(fade(sqw(f, .05), .001, .01) * .5, tt + k * .13)
        if k % 6 == 5:                        # made-up explosion
            d = .45; bang = np.sign(noise(d)) * np.exp(-t(d) / .12) * .7
            put(lp(bang, 3000) + fade(sqw(200, d), .001, .3) * np.linspace(1, 0, int(d * SR)) * .3, tt + k * .13)
    zap = np.sign(np.sin(2 * np.pi * np.cumsum(np.linspace(1800, 200, int(.6 * SR))) / SR)).astype(np.float32) * .4
    put(fade(zap, .001, .1), 5.6)
    return loopify(lp(y, 7000), 12, .5)          # 6.2 s onward stays quiet: the pause
S("arcade_game", 1, 12, True, ["synth"], arcade)

# ---------------- build ----------------
credits, made, bad = {}, 0, []
for name, (n, d, loop, srcs, fn) in R.items():
    for v in range(n):
        if name == "fence_mumble":
            ct, d, s = FENCE[v]
            x = phone_line(mumble(d, 88, ct, [6, 6.5, 4.5, 4, 8, 5][v], .45, s))
        else:
            x = fn(v)
        x = finish(x, d, loop)
        fn_ = f"{name}_{v+1:02d}" if n > 1 else name
        sf.write(f"{OUT}/{fn_}.wav", x, SR, subtype="PCM_16"); made += 1
        p = check(fn_, x, d, loop)
        if p: bad.append(f"{fn_}: {', '.join(p)}")
    credits[name] = [SRC.get(s, s) for s in srcs]
json.dump(credits, open(f"{OUT}/_credits.json", "w"), indent=1)
print(f"{made} files made, {len(bad)} with problems"); print("\n".join(bad))
