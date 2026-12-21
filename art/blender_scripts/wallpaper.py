"""100 interior wallpapers, 1960-1996, drawn only with colours already in palette.png (exact RGB, no blending).
Each is a seamless 128 x 128 tile = 1 m x 1 m of wall (same pixel density as the palette cells), point-filtered.
Run: python3 wallpaper.py <out_dir>"""
import sys, os, math, random, json
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from PIL import Image, ImageDraw
src = open(f"{HERE}/wywo.py").read()
G = {}; exec(src.split("def setup")[0], G)
PAL = Image.open(sys.argv[-2] if len(sys.argv) > 2 else "/tmp/b3/palette.png").convert("RGB")
NAMES, NN = G["NAMES"], G["N"]
def C(name):
    i = NAMES.index(name); r, c = divmod(i, NN); cell = 128//NN
    return PAL.getpixel((c*cell + cell//2, r*cell + cell//2))
N = 128
D = f"{OUT}/art/wallpaper"; os.makedirs(D, exist_ok=True)
CATALOG = []

class Tile:
    def __init__(s, bg): s.im = Image.new("RGB", (N, N), C(bg)); s.d = ImageDraw.Draw(s.im)
    def _w(s, fn):   # draw with wrap-around so every tile is seamless
        for ox in (-N, 0, N):
            for oy in (-N, 0, N): fn(ox, oy)
    def rect(s, x0, y0, x1, y1, col):
        x0, x1 = sorted((x0, x1)); y0, y1 = sorted((y0, y1)); x1 = max(x1, x0 + 1); y1 = max(y1, y0 + 1)
        s._w(lambda ox, oy: s.d.rectangle((x0 + ox, y0 + oy, x1 + ox - 1, y1 + oy - 1), fill=C(col)))
    def ell(s, cx, cy, rx, ry, col): s._w(lambda ox, oy: s.d.ellipse((cx - rx + ox, cy - ry + oy, cx + rx + ox, cy + ry + oy), fill=C(col)))
    def poly(s, pts, col): s._w(lambda ox, oy: s.d.polygon([(x + ox, y + oy) for x, y in pts], fill=C(col)))
    def line(s, pts, col, w=1): s._w(lambda ox, oy: s.d.line([(x + ox, y + oy) for x, y in pts], fill=C(col), width=w))
    def ring(s, cx, cy, r, col, w=2): s._w(lambda ox, oy: s.d.ellipse((cx - r + ox, cy - r + oy, cx + r + ox, cy + r + oy), outline=C(col), width=w))
    def px(s, x, y, col): s.im.putpixel((x % N, y % N), C(col))

FAM = {}
def fam(name, era):
    def deco(fn): FAM[name] = (fn, era); return fn
    return deco

@fam("stripe_wide", "1960s-90s")
def _(t, a, b, c, d): [t.rect(x, 0, x + 16, N, b) for x in range(0, N, 32)]
@fam("pinstripe", "1980s-90s")
def _(t, a, b, c, d): [t.rect(x, 0, x + 2, N, b) for x in range(0, N, 10)]
@fam("regency_stripe", "1960s-80s")
def _(t, a, b, c, d):
    for x in range(0, N, 32): t.rect(x, 0, x + 12, N, b); t.rect(x + 14, 0, x + 15, N, c); t.rect(x + 17, 0, x + 18, N, c)
@fam("polka_small", "1960s")
def _(t, a, b, c, d):
    for y in range(0, N, 16):
        for x in range(0, N, 16): t.ell(x + (8 if y % 32 else 0), y, 2, 2, b)
@fam("polka_big", "1960s-70s")
def _(t, a, b, c, d):
    for y in range(0, N, 32):
        for x in range(0, N, 32): t.ell(x + (16 if y % 64 else 0), y, 7, 7, b); t.ell(x + (16 if y % 64 else 0), y, 3, 3, c)
@fam("gingham", "1960s-70s")
def _(t, a, b, c, d):
    for k in range(0, N, 16): t.rect(k, 0, k + 8, N, b); t.rect(0, k, N, k + 8, b)
    for y in range(0, N, 16):
        for x in range(0, N, 16): t.rect(x, y, x + 8, y + 8, c)
@fam("plaid", "1970s-90s")
def _(t, a, b, c, d):
    for k in range(0, N, 32): t.rect(k, 0, k + 10, N, b); t.rect(0, k, N, k + 10, b)
    for k in range(0, N, 32): t.rect(k + 20, 0, k + 22, N, c); t.rect(0, k + 20, N, k + 22, c); t.rect(k + 4, 0, k + 5, N, d); t.rect(0, k + 4, N, k + 5, d)
@fam("harlequin", "1960s-80s")
def _(t, a, b, c, d):
    for y in range(0, N, 32):
        for x in range(0, N, 32): t.poly([(x + 16, y), (x + 32, y + 16), (x + 16, y + 32), (x, y + 16)], b)
@fam("argyle", "1960s-80s")
def _(t, a, b, c, d):
    for y in range(0, N, 64):
        for x in range(0, N, 32): t.poly([(x + 16, y), (x + 32, y + 32), (x + 16, y + 64), (x, y + 32)], b)
    for x in range(0, N, 32): t.line([(x, 0), (x + 64, N)], c); t.line([(x + 32, 0), (x - 32, N)], c)
@fam("chevron", "1970s")
def _(t, a, b, c, d):
    for y in range(-16, N + 16, 16):
        for x in range(0, N, 32): t.poly([(x, y), (x + 16, y + 8), (x + 32, y), (x + 32, y + 6), (x + 16, y + 14), (x, y + 6)], b if (y // 16) % 2 else c)
@fam("herringbone", "1960s-80s")
def _(t, a, b, c, d):
    for x in range(0, N, 16):
        for y in range(0, N, 8):
            if (x // 16) % 2: t.poly([(x, y), (x + 8, y + 4), (x + 8, y + 7), (x, y + 3)], b)
            else: t.poly([(x + 8, y + 4), (x + 16, y), (x + 16, y + 3), (x + 8, y + 7)], b)
@fam("ditsy_floral", "1970s-90s")
def _(t, a, b, c, d):
    rnd = random.Random(5)
    for k in range(20):
        x, y = rnd.randrange(N), rnd.randrange(N)
        for dx, dy in ((0, -2), (2, 0), (0, 2), (-2, 0)): t.ell(x + dx, y + dy, 1, 1, b)
        t.px(x, y, c); t.px(x + 3, y + 3, d); t.px(x + 4, y + 3, d)
@fam("daisy_70s", "1970s")
def _(t, a, b, c, d):
    for cx, cy, r in ((32, 32, 18), (96, 96, 18), (96, 24, 10), (24, 100, 10)):
        for k in range(8):
            ang = k*math.pi/4; t.ell(cx + r*.6*math.cos(ang), cy + r*.6*math.sin(ang), r*.45, r*.45, b)
        t.ell(cx, cy, r*.4, r*.4, c)
@fam("op_art_rings", "1960s-70s")
def _(t, a, b, c, d):
    for cx, cy in ((32, 32), (96, 96), (96, 32), (32, 96)):
        for r in (28, 20, 12, 4): t.ell(cx, cy, r, r, (b, c, b, d)[(28 - r)//8])
@fam("groovy_waves", "1970s")
def _(t, a, b, c, d):
    for band, col in ((0, b), (14, c), (28, d)):
        for y0 in range(band, N, 42):
            t.line([(x, y0 + 7*math.sin(2*math.pi*x/64)) for x in range(0, N + 1, 2)], col, 8)
@fam("atomic_starburst", "1960s")
def _(t, a, b, c, d):
    for cx, cy in ((32, 40), (96, 100), (100, 30), (30, 100)):
        for k in range(8): ang = k*math.pi/4; t.line([(cx, cy), (cx + 12*math.cos(ang), cy + 12*math.sin(ang))], b)
        t.ell(cx, cy, 2, 2, c)
        for k in range(8): ang = k*math.pi/4; t.ell(cx + 13*math.cos(ang), cy + 13*math.sin(ang), 1, 1, c)
    for x, y in ((64, 64), (10, 70), (70, 10)): t.ell(x, y, 3, 3, d)
@fam("boomerang", "1960s")
def _(t, a, b, c, d):
    for k, (x, y) in enumerate(((20, 20), (84, 30), (40, 84), (100, 96), (64, 56))):
        col = (b, c, d)[k % 3]
        t.poly([(x, y), (x + 18, y + 4), (x + 10, y + 10), (x + 12, y + 22), (x + 4, y + 10)], col)
@fam("trellis", "1960s-90s")
def _(t, a, b, c, d):
    for x in range(-N, N, 16): t.line([(x, 0), (x + N, N)], b, 2); t.line([(x + N, 0), (x, N)], b, 2)
    for y in range(0, N, 16):
        for x in range(0, N, 16): t.ell(x + 8, y, 1, 1, c)
@fam("checks", "1960s-90s")
def _(t, a, b, c, d):
    for y in range(0, N, 16):
        for x in range(0, N, 16):
            if (x + y)//16 % 2: t.rect(x, y, x + 16, y + 16, b)
@fam("wood_paneling", "1970s")
def _(t, a, b, c, d):
    rnd = random.Random(9)
    for x in range(0, N, 16):
        for y in range(0, N, 6): t.rect(x + rnd.randrange(2, 14), y + rnd.randrange(6), x + rnd.randrange(2, 14) + 3, y + rnd.randrange(6) + 1, b)
        t.rect(x, 0, x + 1, N, c); t.ell(x + 8, rnd.randrange(N), 2, 3, c) if rnd.random() < .4 else None
@fam("memphis_squiggle", "1980s")
def _(t, a, b, c, d):
    rnd = random.Random(3)
    for k in range(9):
        x, y = rnd.randrange(N), rnd.randrange(N); col = (b, c, d)[k % 3]
        if k % 3 == 0: t.line([(x + i*3, y + (3 if i % 2 else -3)) for i in range(7)], col, 2)
        elif k % 3 == 1: t.poly([(x, y), (x + 10, y), (x + 5, y - 9)], col)
        else: t.ell(x, y, 4, 4, col)
    for k in range(30): t.px(rnd.randrange(N), rnd.randrange(N), b)
@fam("confetti_90s", "1990s")
def _(t, a, b, c, d):
    rnd = random.Random(7)
    for k in range(45):
        x, y = rnd.randrange(N), rnd.randrange(N); col = (b, c, d)[k % 3]
        if k % 2: t.rect(x, y, x + 3, y + 1, col)
        else: t.rect(x, y, x + 1, y + 3, col)
@fam("damask", "1960s-90s")
def _(t, a, b, c, d):
    for cx, cy in ((32, 32), (96, 96)):
        t.poly([(cx, cy - 26), (cx + 10, cy - 8), (cx + 18, cy), (cx + 10, cy + 8), (cx, cy + 26), (cx - 10, cy + 8), (cx - 18, cy), (cx - 10, cy - 8)], b)
        t.ell(cx, cy, 5, 5, a); t.ell(cx, cy - 15, 2, 3, a); t.ell(cx, cy + 15, 2, 3, a)
        for s in (-1, 1): t.line([(cx + s*20, cy - 18), (cx + s*24, cy), (cx + s*20, cy + 18)], b, 2)
@fam("basketweave", "1960s-70s")
def _(t, a, b, c, d):
    for y in range(0, N, 16):
        for x in range(0, N, 16):
            if (x + y)//16 % 2: [t.rect(x, y + k*5 + 1, x + 16, y + k*5 + 4, b) for k in range(3)]
            else: [t.rect(x + k*5 + 1, y, x + k*5 + 4, y + 16, b) for k in range(3)]
@fam("scales", "1970s")
def _(t, a, b, c, d):
    for y in range(0, N + 16, 12):
        for x in range(0, N, 16): t.ring(x + (8 if (y//12) % 2 else 0), y, 8, b, 2)
@fam("honeycomb", "1970s-80s")
def _(t, a, b, c, d):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            for ox, oy in ((0, 0), (16, 16)):
                cx, cy = x + ox, y + oy
                t.line([(cx + 9*math.cos(k*math.pi/3), cy + 9*math.sin(k*math.pi/3)) for k in range(7)], b, 2)
@fam("nested_squares", "1970s")
def _(t, a, b, c, d):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            for k, col in enumerate((b, c, d, a)): t.rect(x + k*4, y + k*4, x + 32 - k*4, y + 32 - k*4, col)
@fam("floral_stripe", "1980s-90s")
def _(t, a, b, c, d):
    for x in range(0, N, 32):
        t.rect(x + 14, 0, x + 18, N, b)
        for y in range(0, N, 16): t.ell(x + 16, y + 8, 3, 3, c); t.px(x + 16, y + 8, d)
@fam("sponge_90s", "1990s")
def _(t, a, b, c, d):
    rnd = random.Random(11)
    for k in range(260): x, y = rnd.randrange(N), rnd.randrange(N); t.ell(x, y, rnd.choice((1, 2, 3)), rnd.choice((1, 2)), (b, c)[k % 2])
@fam("ivy", "1980s-90s")
def _(t, a, b, c, d):
    for x0 in (16, 80):
        t.line([(x0 + 6*math.sin(y/10), y) for y in range(0, N + 1, 2)], c, 1)
        for y in range(4, N, 14): s = 1 if (y//14) % 2 else -1; xx = x0 + 6*math.sin(y/10); t.poly([(xx, y), (xx + s*7, y - 3), (xx + s*9, y + 2), (xx + s*3, y + 4)], b)
@fam("bath_tile", "1960s")
def _(t, a, b, c, d):
    for k in range(0, N, 16): t.rect(k, 0, k + 2, N, b); t.rect(0, k, N, k + 2, b)
    t.rect(0, 112, N, 120, c)
@fam("paisley", "1960s-70s")
def _(t, a, b, c, d):
    for cx, cy, fl in ((36, 36, 1), (96, 92, -1), (100, 28, 1), (28, 100, -1)):
        t.ell(cx, cy, 10, 10, b); t.poly([(cx - 10*fl, cy), (cx, cy - 10), (cx + 14*fl, cy - 22)], b); t.ell(cx, cy, 5, 5, c); t.ell(cx, cy, 2, 2, d)
@fam("tiny_houndstooth", "1960s-80s")
def _(t, a, b, c, d):
    for y in range(0, N, 8):
        for x in range(0, N, 8): t.rect(x, y, x + 4, y + 4, b); t.poly([(x + 4, y), (x + 6, y), (x + 4, y + 2)], b); t.poly([(x, y + 4), (x, y + 6), (x + 2, y + 4)], b)
@fam("cabbage_rose", "1980s-90s")
def _(t, a, b, c, d):
    for cx, cy in ((32, 32), (96, 96)):
        for r, col in ((14, b), (10, c), (6, b), (3, c)): t.ell(cx, cy, r, r, col)
        for s in (-1, 1): t.poly([(cx + s*12, cy + 10), (cx + s*26, cy + 14), (cx + s*16, cy + 20)], d)
@fam("tartan_band", "1980s-90s")
def _(t, a, b, c, d):
    for k in range(0, N, 64): t.rect(k, 0, k + 24, N, b); t.rect(0, k, N, k + 24, b); t.rect(k + 30, 0, k + 33, N, c); t.rect(0, k + 30, N, k + 33, c)
    for y in range(0, N, 64):
        for x in range(0, N, 64): t.rect(x, y, x + 24, y + 24, d)

# 25 families x 4 colourways = 100. Colourways: (background, main, accent, extra), all palette colour names.
WAYS = {
 "stripe_wide": [("porcelain", "siding_yellow", "", ""), ("plastic_beige", "terracotta", "", ""), ("sweater", "car_maroon", "", ""), ("siding_blue", "porcelain", "", "")],
 "pinstripe": [("porcelain", "blanket", "", ""), ("plastic_beige", "bark", "", ""), ("siding_green", "sign_green", "", ""), ("flamingo", "porcelain", "", "")],
 "regency_stripe": [("plastic_beige", "car_maroon", "gold", ""), ("porcelain", "siding_green", "sign_green", ""), ("lampshade", "velvet", "gold", ""), ("siding_blue", "blanket", "porcelain", "")],
 "polka_small": [("siding_yellow", "porcelain", "", ""), ("flamingo", "porcelain", "", ""), ("siding_blue", "porcelain", "", ""), ("porcelain", "red", "", "")],
 "polka_big": [("storage_orange", "sunburst", "porcelain", ""), ("siding_green", "leaf", "porcelain", ""), ("porcelain", "fabric_teal", "siding_blue", ""), ("bark", "sunburst", "siding_yellow", "")],
 "gingham": [("porcelain", "siding_blue", "blanket", ""), ("porcelain", "flamingo", "red", ""), ("porcelain", "siding_yellow", "sunburst", ""), ("porcelain", "siding_green", "leaf", "")],
 "plaid": [("bark", "car_maroon", "sunburst", "siding_yellow"), ("sign_green", "leaf_dark", "red", "siding_yellow"), ("blanket", "door_dark", "porcelain", "red"), ("plastic_beige", "terracotta", "bark", "sign_green")],
 "harlequin": [("porcelain", "flamingo", "", ""), ("siding_yellow", "storage_orange", "", ""), ("black", "red", "", ""), ("siding_blue", "fabric_teal", "", "")],
 "argyle": [("plastic_beige", "siding_green", "car_maroon", ""), ("porcelain", "siding_blue", "red", ""), ("sweater", "bark", "siding_yellow", ""), ("siding_yellow", "storage_orange", "bark", "")],
 "chevron": [("siding_yellow", "storage_orange", "bark", ""), ("porcelain", "fabric_teal", "sunburst", ""), ("plastic_beige", "leaf", "terracotta", ""), ("flamingo", "velvet", "porcelain", "")],
 "herringbone": [("plastic_beige", "oak", "", ""), ("porcelain", "metal_light", "", ""), ("siding_green", "leaf_dark", "", ""), ("terracotta", "bark", "", "")],
 "ditsy_floral": [("porcelain", "flamingo", "siding_yellow", "leaf"), ("siding_blue", "porcelain", "siding_yellow", "leaf"), ("plastic_beige", "red", "porcelain", "leaf_dark"), ("lampshade", "fabric_mauve", "siding_yellow", "leaf")],
 "daisy_70s": [("storage_orange", "porcelain", "siding_yellow", ""), ("leaf", "siding_yellow", "storage_orange", ""), ("bark", "sunburst", "siding_yellow", ""), ("fabric_teal", "porcelain", "sunburst", "")],
 "op_art_rings": [("porcelain", "black", "porcelain", "red"), ("siding_yellow", "storage_orange", "siding_yellow", "bark"), ("flamingo", "velvet", "porcelain", "fabric_teal"), ("leaf", "sign_green", "siding_yellow", "storage_orange")],
 "groovy_waves": [("plastic_beige", "storage_orange", "sunburst", "bark"), ("siding_yellow", "leaf", "storage_orange", "bark"), ("porcelain", "fabric_teal", "siding_blue", "blanket"), ("lampshade", "flamingo", "velvet", "storage_orange")],
 "atomic_starburst": [("plastic_beige", "black", "storage_orange", "fabric_teal"), ("siding_blue", "porcelain", "red", "siding_yellow"), ("siding_yellow", "bark", "fabric_teal", "red"), ("porcelain", "door_dark", "flamingo", "fabric_teal")],
 "boomerang": [("porcelain", "flamingo", "fabric_teal", "siding_yellow"), ("plastic_beige", "storage_orange", "sign_green", "black"), ("siding_blue", "porcelain", "red", "black"), ("black", "siding_yellow", "flamingo", "fabric_teal")],
 "trellis": [("porcelain", "siding_green", "leaf", ""), ("plastic_beige", "porcelain", "terracotta", ""), ("siding_blue", "porcelain", "blanket", ""), ("lampshade", "oak", "leaf", "")],
 "checks": [("porcelain", "black", "", ""), ("siding_yellow", "porcelain", "", ""), ("flamingo", "porcelain", "", ""), ("siding_blue", "porcelain", "", "")],
 "wood_paneling": [("oak", "bark", "door_dark", ""), ("fence_wood", "oak", "bark", ""), ("bark", "door_dark", "black", ""), ("terracotta", "bark", "door_dark", "")],
 "memphis_squiggle": [("porcelain", "black", "flamingo", "fabric_teal"), ("siding_yellow", "black", "red", "blanket"), ("black", "siding_yellow", "flamingo", "fabric_teal"), ("lampshade", "velvet", "fabric_teal", "storage_orange")],
 "confetti_90s": [("porcelain", "fabric_teal", "velvet", "siding_yellow"), ("black", "flamingo", "fabric_teal", "siding_yellow"), ("plastic_beige", "sign_green", "car_maroon", "blanket"), ("siding_blue", "porcelain", "red", "siding_yellow")],
 "damask": [("car_maroon", "terracotta", "", ""), ("plastic_beige", "lampshade", "", ""), ("sign_green", "leaf_dark", "", ""), ("blanket", "door_dark", "", "")],
 "basketweave": [("plastic_beige", "oak", "", ""), ("siding_green", "porcelain", "", ""), ("terracotta", "lampshade", "", ""), ("porcelain", "siding_blue", "", "")],
 "scales": [("fabric_teal", "porcelain", "", ""), ("siding_yellow", "storage_orange", "", ""), ("plastic_beige", "terracotta", "", ""), ("siding_green", "sign_green", "", "")],
}
# five more families to reach 30 x ... keep 100: swap in the extra families for a few colourways
EXTRA = {"honeycomb": [("siding_yellow", "storage_orange", "", ""), ("porcelain", "metal", "", "")],
         "nested_squares": [("bark", "storage_orange", "sunburst", "siding_yellow"), ("blanket", "fabric_teal", "siding_blue", "porcelain")],
         "floral_stripe": [("porcelain", "siding_green", "flamingo", "siding_yellow"), ("plastic_beige", "leaf_dark", "red", "siding_yellow")],
         "sponge_90s": [("lampshade", "flamingo", "siding_yellow", ""), ("siding_blue", "porcelain", "fabric_teal", "")],
         "ivy": [("porcelain", "leaf", "leaf_dark", ""), ("plastic_beige", "sign_green", "bark", "")],
         "bath_tile": [("siding_blue", "porcelain", "blanket", ""), ("flamingo", "porcelain", "black", "")],
         "paisley": [("velvet", "flamingo", "siding_yellow", "fabric_teal"), ("storage_orange", "bark", "siding_yellow", "leaf")],
         "tiny_houndstooth": [("porcelain", "black", "", ""), ("plastic_beige", "bark", "", "")],
         "cabbage_rose": [("porcelain", "flamingo", "red", "leaf"), ("plastic_beige", "fabric_mauve", "velvet", "leaf_dark")],
         "tartan_band": [("car_maroon", "sign_green", "siding_yellow", "door_dark"), ("blanket", "sign_green", "red", "door_dark")]}
# trim four colourways off the main set (keep 3 for those) so the total stays 100
KEEP4 = ("stripe_wide", "polka_big", "daisy_70s", "op_art_rings", "groovy_waves")
for k in list(WAYS):
    if k not in KEEP4: WAYS[k] = WAYS[k][:3]
WAYS.update(EXTRA)
n = 0
for famname, ways in WAYS.items():
    fn, era = FAM[famname]
    for i, (a, b, c, d) in enumerate(ways, 1):
        b = b or a; c = c or b; d = d or c
        t = Tile(a); fn(t, a, b, c, d)
        name = f"wallpaper_{n + 1:03d}_{famname}_{i}"
        t.im.save(f"{D}/{name}.png"); n += 1
        CATALOG.append({"file": f"art/wallpaper/{name}.png", "pattern": famname, "era": era, "colours": [x for x in (a, b, c, d)]})
json.dump(CATALOG, open(f"{D}/wallpaper_catalog.json", "w"), indent=1)
print("made", n)
# check: every pixel is a palette colour
pal = set(PAL.getdata()); bad = 0
for e in CATALOG:
    im = Image.open(f"{OUT}/{e['file']}").convert("RGB"); bad += sum(1 for p in set(im.getdata()) if p not in pal)
print("off-palette colours:", bad)
