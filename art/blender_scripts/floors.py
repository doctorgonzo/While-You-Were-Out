"""Floor coverings 1900-1996, homes and businesses. Same rules as the wallpapers: only exact palette.png colours,
128 x 128 px seamless tiles, one tile = 1 m x 1 m of floor, point filtered.
Run: python3 floors.py <palette.png> <out_dir>"""
import sys, os, math, random, json
HERE = os.path.dirname(os.path.abspath(__file__))
src = open(f"{HERE}/wallpaper.py").read()
exec(src[:src.index("FAM = {}")].replace('D = f"{OUT}/art/wallpaper"', 'D = f"{OUT}/art/floors"'))
TYPES = []
def floor(name, years, where, ways):
    def deco(fn): TYPES.append((name, years, where, ways, fn)); return fn
    return deco
R = lambda s: random.Random(s)

# ---------------- wood ----------------
def boards(t, a, b, c, d, w, seed, lengths=(32, 48, 64, 96), knots=0):
    r = R(seed)
    for i, x in enumerate(range(0, N, w)):
        y = r.randrange(N)
        while y < r.randrange(N) + N*2:
            L = r.choice(lengths); col = r.choice((a, a, b))
            t.rect(x, y, x + w, y + L, col)
            for k in range(2): gx = x + r.randrange(1, w - 1); t.rect(gx, y + r.randrange(L), gx + 1, y + r.randrange(L), c)
            t.rect(x, y + L - 1, x + w, y + L, d)
            if knots and r.random() < knots: t.ell(x + w//2, y + L//2, 1, 2, d)
            y += L
        t.rect(x + w - 1, 0, x + w, N, d)
@floor("hardwood_strip", "1900-1996", "home, shop", [("oak", "fence_wood", "bark", "door_dark"), ("terracotta", "oak", "bark", "door_dark"), ("bark", "door_dark", "black", "black"), ("plastic_beige", "oak", "fence_wood", "bark")])
def _(t, a, b, c, d, s): boards(t, a, b, c, d, 8, s)
@floor("wide_plank_pine", "1900-1940, 1975-1996 farmhouse", "home", [("oak", "fence_wood", "bark", "door_dark"), ("fence_wood", "oak", "bark", "door_dark")])
def _(t, a, b, c, d, s): boards(t, a, b, c, d, 21, s, (64, 128), knots=.5)
@floor("painted_boards", "1900-1950", "home, porch", [("paint", "plastic_beige", "metal_light", "metal"), ("car_maroon", "terracotta", "bark", "door_dark"), ("siding_green", "sign_green", "leaf_dark", "door_dark")])
def _(t, a, b, c, d, s): boards(t, a, b, c, d, 12, s, (128,))
@floor("parquet_herringbone", "1900-1996", "home, bank, shop", [("oak", "fence_wood", "bark", "door_dark"), ("terracotta", "bark", "door_dark", "black")])
def _(t, a, b, c, d, s):
    for x in range(0, N, 16):
        for y in range(0, N, 8):
            col = (a, b)[((x//16) + (y//8)) % 2]
            if (x//16) % 2: t.poly([(x, y), (x + 16, y + 8), (x + 16, y + 12), (x, y + 4)], col)
            else: t.poly([(x, y + 8), (x + 16, y), (x + 16, y + 4), (x, y + 12)], col)
    for x in range(0, N, 16): t.rect(x, 0, x + 1, N, d)
@floor("parquet_block", "1920-1980", "home, school", [("oak", "fence_wood", "bark", "door_dark"), ("fence_wood", "bark", "door_dark", "black")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            for k in range(4):
                if (x + y)//32 % 2: t.rect(x, y + k*8, x + 32, y + k*8 + 7, (a, b)[k % 2]); t.rect(x, y + k*8 + 7, x + 32, y + k*8 + 8, c)
                else: t.rect(x + k*8, y, x + k*8 + 7, y + 32, (a, b)[k % 2]); t.rect(x + k*8 + 7, y, x + k*8 + 8, y + 32, c)
            t.rect(x, y, x + 32, y + 1, d); t.rect(x, y, x + 1, y + 32, d)
@floor("gym_maple", "1920-1996", "school, arcade, rec room", [("plastic_beige", "oak", "fence_wood", "red"), ("plastic_beige", "oak", "fence_wood", "blanket")])
def _(t, a, b, c, d, s):
    boards(t, a, b, c, c, 6, s, (64, 96))
    t.rect(0, 100, N, 103, d)                       # a court line runs through every tile
@floor("end_grain_block", "1900-1950", "factory, workshop, hardware store", [("bark", "terracotta", "door_dark", "black")])
def _(t, a, b, c, d, s):
    r = R(s)
    for y in range(0, N, 8):
        for x in range(0, N, 12):
            xo = x + (6 if (y//8) % 2 else 0); t.rect(xo, y, xo + 11, y + 7, r.choice((a, b))); t.rect(xo + 4, y + 3, xo + 5, y + 4, c)
    for y in range(0, N, 8): t.rect(0, y + 7, N, y + 8, d)
@floor("laminate_wood_look", "1990-1996", "home, shop", [("oak", "plastic_beige", "fence_wood", "bark"), ("terracotta", "oak", "bark", "door_dark")])
def _(t, a, b, c, d, s):
    for i, x in enumerate(range(0, N, 16)):
        y0 = (i*48) % N
        for y in (y0, y0 + 128): t.rect(x, y - 128, x + 16, y, (a, b)[i % 2]); t.rect(x, y - 1, x + 16, y, d)
        for k in range(3): t.rect(x + 3 + k*5, 0, x + 4 + k*5, N, c)
        t.rect(x + 15, 0, x + 16, N, d)

# ---------------- ceramic and stone ----------------
@floor("hex_mosaic", "1900-1940", "bathroom, barber, pharmacy, diner", [("porcelain", "metal_light", "black", "black"), ("porcelain", "metal_light", "sign_green", "sign_green")])
def _(t, a, b, c, d, s):
    for row, y in enumerate(range(0, N, 6)):
        for x in range(0, N, 8):
            xo = x + (4 if row % 2 else 0)
            t.poly([(xo + 2, y), (xo + 6, y), (xo + 8, y + 3), (xo + 6, y + 6), (xo + 2, y + 6), (xo, y + 3)], a)
            t.px(xo + 8, y + 3, b); t.px(xo + 7, y + 5, b)
    for cx, cy in ((32, 30), (96, 96)):                 # little black flowers every half metre
        for dx, dy in ((0, 0), (-8, 0), (8, 0), (-4, -6), (4, -6), (-4, 6), (4, 6)): t.poly([(cx + dx - 2, cy + dy - 3), (cx + dx + 2, cy + dy - 3), (cx + dx + 4, cy + dy), (cx + dx + 2, cy + dy + 3), (cx + dx - 2, cy + dy + 3), (cx + dx - 4, cy + dy)], c)
@floor("penny_tile", "1900-1960", "bathroom, diner, barber", [("porcelain", "metal_light", "", ""), ("siding_blue", "porcelain", "", ""), ("black", "metal", "", "")])
def _(t, a, b, c, d, s):
    t.rect(0, 0, N, N, b)
    for row, y in enumerate(range(2, N, 5)):
        for x in range(2, N, 5): t.ell(x + (2 if row % 2 else 0), y, 2, 2, a)
@floor("checkerboard_tile", "1920-1996", "kitchen, diner, bathroom, shop", [("porcelain", "black", "", ""), ("porcelain", "red", "", ""), ("siding_yellow", "black", "", ""), ("porcelain", "siding_blue", "", "")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            if (x + y)//32 % 2: t.rect(x, y, x + 32, y + 32, b)
@floor("subway_floor_tile", "1910-1950", "bathroom, shop", [("porcelain", "metal_light", "", "")])
def _(t, a, b, c, d, s):
    for row, y in enumerate(range(0, N, 8)):
        for x in range(0, N, 16): xo = x + (8 if row % 2 else 0); t.rect(xo, y, xo + 15, y + 7, a); t.rect(xo + 15, y, xo + 16, y + 8, b); t.rect(xo, y + 7, xo + 16, y + 8, b)
@floor("quarry_tile", "1920-1996", "kitchen, restaurant, pizza place, florist", [("terracotta", "brick", "concrete", "bark"), ("car_maroon", "brick", "concrete", "door_dark")])
def _(t, a, b, c, d, s):
    r = R(s)
    t.rect(0, 0, N, N, c)
    for y in range(0, N, 32):
        for x in range(0, N, 32): t.rect(x + 2, y + 2, x + 30, y + 30, r.choice((a, a, b)))
@floor("saltillo_tile", "1970-1996", "home, patio, restaurant", [("storage_orange", "terracotta", "plastic_beige", "brick")])
def _(t, a, b, c, d, s):
    r = R(s)
    t.rect(0, 0, N, N, c)
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.rect(x + 2, y + 2, x + 30, y + 30, r.choice((a, b)))
            for k in range(4): t.ell(x + r.randrange(6, 26), y + r.randrange(6, 26), r.randrange(1, 4), 1, (b, d)[k % 2])
@floor("encaustic_cement", "1900-1930", "hallway, shop entry, bank", [("porcelain", "black", "red", "siding_yellow"), ("plastic_beige", "blanket", "terracotta", "sign_green")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.rect(x, y, x + 32, y + 32, a); t.poly([(x + 16, y + 2), (x + 30, y + 16), (x + 16, y + 30), (x + 2, y + 16)], b)
            t.poly([(x + 16, y + 8), (x + 24, y + 16), (x + 16, y + 24), (x + 8, y + 16)], c); t.ell(x + 16, y + 16, 2, 2, d)
            for cx, cy in ((x, y), (x + 32, y), (x, y + 32), (x + 32, y + 32)): t.poly([(cx, cy - 6), (cx + 6, cy), (cx, cy + 6), (cx - 6, cy)], c)
@floor("marble_tile", "1900-1996", "bank, jeweler, lobby, fancy bathroom", [("porcelain", "metal_light", "metal", "black"), ("plastic_beige", "lampshade", "terracotta", "bark"), ("black", "door_dark", "metal_light", "metal")])
def _(t, a, b, c, d, s):
    r = R(s)
    for y in range(0, N, 64):
        for x in range(0, N, 64):
            t.rect(x, y, x + 64, y + 64, (a, b)[(x + y)//64 % 2])
            for k in range(3):
                px, py = x + r.randrange(64), y + r.randrange(64); pts = [(px, py)]
                for j in range(6): px += r.randrange(-3, 8); py += r.randrange(-2, 8); pts.append((px, py))
                t.line(pts, c)
            t.rect(x, y, x + 64, y + 1, d); t.rect(x, y, x + 1, y + 64, d)
@floor("terrazzo", "1920-1975", "bank, school, diner, pharmacy, lobby", [("metal_light", "black", "porcelain", "terracotta"), ("plastic_beige", "terracotta", "bark", "porcelain"), ("siding_green", "porcelain", "black", "leaf_dark"), ("lampshade", "flamingo", "metal", "porcelain")])
def _(t, a, b, c, d, s):
    r = R(s)
    for k in range(220): x, y = r.randrange(N), r.randrange(N); sz = r.choice((1, 1, 2, 2, 3)); t.rect(x, y, x + sz, y + r.choice((1, 2)), (b, c, d)[k % 3])
    t.rect(0, 0, N, 1, "brass")                    # brass divider strip every metre
@floor("slate_flagstone", "1950-1996", "entry, patio, rec room", [("metal", "black", "door_dark", "plastic_grey"), ("plastic_grey", "metal", "terracotta", "black")])
def _(t, a, b, c, d, s):
    t.rect(0, 0, N, N, d)
    for x0, y0, x1, y1 in ((2, 2, 50, 40), (54, 2, 126, 30), (2, 44, 34, 96), (38, 44, 90, 70), (94, 34, 126, 80), (38, 74, 90, 126), (2, 100, 34, 126), (94, 84, 126, 126)):
        t.rect(x0, y0, x1, y1, (a, b, c)[(x0 + y0) % 3])
@floor("brick_pavers", "1900-1996", "patio, kitchen, shop entry", [("brick", "terracotta", "concrete", "car_maroon")])
def _(t, a, b, c, d, s):
    r = R(s); t.rect(0, 0, N, N, c)
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            if (x + y)//32 % 2: t.rect(x + 1, y + 1, x + 31, y + 15, r.choice((a, b, d))); t.rect(x + 1, y + 17, x + 31, y + 31, r.choice((a, b)))
            else: t.rect(x + 1, y + 1, x + 15, y + 31, r.choice((a, b))); t.rect(x + 17, y + 1, x + 31, y + 31, r.choice((a, b, d)))

# ---------------- resilient (linoleum, vinyl, rubber, cork) ----------------
@floor("battleship_linoleum", "1910-1960", "office, school, shop, kitchen", [("bark", "terracotta", "", ""), ("sign_green", "leaf_dark", "", ""), ("metal", "plastic_grey", "", "")])
def _(t, a, b, c, d, s):
    r = R(s)
    for k in range(40): x, y = r.randrange(N), r.randrange(N); t.line([(x, y), (x + r.randrange(4, 12), y + r.randrange(-2, 3))], b)
@floor("marbled_linoleum", "1920-1965", "kitchen, hallway, shop", [("lampshade", "plastic_beige", "terracotta", "black"), ("siding_green", "porcelain", "sign_green", "black"), ("siding_blue", "porcelain", "blanket", "black")])
def _(t, a, b, c, d, s):
    r = R(s)
    for k in range(18):
        x, y = r.randrange(N), r.randrange(N); pts = [(x, y)]
        for j in range(8): x += r.randrange(2, 7); y += r.randrange(-3, 4); pts.append((x, y))
        t.line(pts, (b, c)[k % 2], 2)
@floor("inlaid_linoleum_pattern", "1925-1955", "kitchen, bathroom", [("porcelain", "red", "black", "siding_yellow"), ("plastic_beige", "sign_green", "black", "red"), ("siding_yellow", "blanket", "black", "porcelain")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.rect(x + 4, y + 4, x + 28, y + 28, b); t.rect(x + 10, y + 10, x + 22, y + 22, a); t.rect(x + 14, y + 14, x + 18, y + 18, d)
            t.rect(x, y, x + 32, y + 1, c); t.rect(x, y, x + 1, y + 32, c)
@floor("asbestos_era_9in_tile", "1920-1980", "basement, school, kitchen", [("plastic_beige", "terracotta", "black", "bark"), ("metal_light", "metal", "black", "sign_green"), ("siding_green", "sign_green", "black", "porcelain")])
def _(t, a, b, c, d, s):
    r = R(s)
    for y in range(0, N, 32):                      # 9" tiles shown at 32 px (close to 9")
        for x in range(0, N, 32):
            t.rect(x, y, x + 32, y + 32, (a, b)[(x + y)//32 % 2] if s % 2 else a)
            for k in range(18): t.px(x + r.randrange(32), y + r.randrange(32), (c, d)[k % 2])
            t.rect(x, y, x + 32, y + 1, c)
@floor("vct_commercial", "1950-1996", "grocery, gas station, pharmacy, school, hardware, video store", [("porcelain", "metal_light", "metal", "plastic_grey"), ("plastic_beige", "fence_wood", "bark", "terracotta"), ("metal_light", "metal", "black", "blanket"), ("porcelain", "metal_light", "red", "siding_blue")])
def _(t, a, b, c, d, s):
    r = R(s)
    for y in range(0, N, 32):                      # 12" tiles
        for x in range(0, N, 32):
            base = a if (x//32 + y//32) % 4 else b
            t.rect(x, y, x + 32, y + 32, base)
            for k in range(30): xx, yy = x + r.randrange(32), y + r.randrange(32); t.rect(xx, yy, xx + (2 if k % 5 == 0 else 1), yy + 1, (c, d)[k % 2])
            t.rect(x, y, x + 32, y + 1, c)
@floor("vct_accent_rows", "1960-1996", "grocery, gas station, diner, arcade", [("porcelain", "red", "metal_light", "metal"), ("porcelain", "blanket", "metal_light", "metal"), ("plastic_beige", "sign_green", "fence_wood", "bark")])
def _(t, a, b, c, d, s):
    r = R(s)
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.rect(x, y, x + 32, y + 32, b if y == 64 else a)
            for k in range(14): t.px(x + r.randrange(32), y + r.randrange(32), (c, d)[k % 2])
            t.rect(x, y, x + 32, y + 1, c)
@floor("sheet_vinyl_brick", "1965-1985", "kitchen, entry, laundromat", [("terracotta", "brick", "plastic_beige", "car_maroon"), ("plastic_beige", "fence_wood", "porcelain", "bark")])
def _(t, a, b, c, d, s):
    r = R(s); t.rect(0, 0, N, N, c)
    for row, y in enumerate(range(0, N, 12)):
        for x in range(0, N, 24): xo = x + (12 if row % 2 else 0); t.rect(xo + 1, y + 1, xo + 23, y + 11, r.choice((a, b, d)))
@floor("sheet_vinyl_70s_geo", "1968-1982", "kitchen, bathroom", [("siding_yellow", "storage_orange", "bark", "porcelain"), ("siding_green", "leaf", "leaf_dark", "porcelain"), ("plastic_beige", "terracotta", "bark", "siding_yellow")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.ell(x + 16, y + 16, 12, 12, b); t.ell(x + 16, y + 16, 7, 7, a); t.poly([(x + 16, y + 10), (x + 22, y + 16), (x + 16, y + 22), (x + 10, y + 16)], c)
            for cx, cy in ((x, y), (x + 32, y), (x, y + 32), (x + 32, y + 32)): t.ell(cx, cy, 3, 3, d)
@floor("sheet_vinyl_80s_tile_look", "1980-1996", "kitchen, bathroom, laundromat", [("porcelain", "metal_light", "plastic_grey", "siding_blue"), ("porcelain", "lampshade", "flamingo", "metal_light"), ("plastic_beige", "lampshade", "terracotta", "porcelain")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.rect(x, y, x + 32, y + 32, a); t.rect(x + 3, y + 3, x + 29, y + 29, b if (x + y)//32 % 2 else a)
            t.poly([(x, y), (x + 5, y), (x, y + 5)], c); t.ell(x + 16, y + 16, 2, 2, d)
            t.rect(x, y, x + 32, y + 1, c); t.rect(x, y, x + 1, y + 32, c)
@floor("rubber_stud", "1970-1996", "arcade, video store, hardware, stairs, gym", [("black", "door_dark", "", ""), ("metal", "plastic_grey", "", ""), ("blanket", "door_dark", "", "")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 8):
        for x in range(0, N, 8): t.ell(x + 4, y + 4, 2, 2, b); t.px(x + 3, y + 3, a)
@floor("cork_tile", "1920-1980", "den, office, library", [("fence_wood", "oak", "bark", "terracotta")])
def _(t, a, b, c, d, s):
    r = R(s)
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            for k in range(140): t.px(x + r.randrange(32), y + r.randrange(32), (b, c, d)[k % 3])
            t.rect(x, y, x + 32, y + 1, c)

# ---------------- carpet and rugs ----------------
def pile(t, cols, seed, n=900, size=1):
    r = R(seed)
    for k in range(n): x, y = r.randrange(N), r.randrange(N); t.rect(x, y, x + size, y + size + r.randrange(2), cols[k % len(cols)])
@floor("shag_carpet", "1965-1980", "home, rec room", [("leaf", "leaf_dark", "siding_green", "sign_green"), ("siding_yellow", "sunburst", "storage_orange", "bark"), ("storage_orange", "terracotta", "sunburst", "bark"), ("flamingo", "lampshade", "velvet", "fabric_mauve")])
def _(t, a, b, c, d, s):
    r = R(s)
    for k in range(700): x, y = r.randrange(N), r.randrange(N); t.line([(x, y), (x + r.randrange(-2, 3), y + r.randrange(2, 5))], (b, c, d)[k % 3])
@floor("plush_carpet", "1960-1996", "home, office, jeweler", [("carpet", "plastic_beige", "", ""), ("siding_blue", "blanket", "", ""), ("fabric_mauve", "mauve_dark", "", ""), ("sign_green", "leaf_dark", "", ""), ("car_maroon", "velvet", "", ""), ("metal", "plastic_grey", "", "")])
def _(t, a, b, c, d, s): pile(t, (b,), s, 500)
@floor("berber_loop", "1975-1996", "home, office", [("plastic_beige", "oak", "porcelain", "bark"), ("metal_light", "metal", "porcelain", "plastic_grey")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 4):
        for x in range(0, N, 4): t.ell(x + 2 + (2 if (y//4) % 2 else 0), y + 2, 1, 1, (b, c)[(x//4 + y//4) % 2])
    pile(t, (d,), s, 120)
@floor("commercial_carpet_confetti", "1985-1996", "office, arcade, video store, bank lobby, waiting room", [("door_dark", "fabric_teal", "flamingo", "siding_yellow"), ("velvet", "fabric_teal", "blanket", "porcelain"), ("blanket", "red", "siding_yellow", "fabric_teal")])
def _(t, a, b, c, d, s):
    r = R(s); pile(t, (door if False else a,), s, 1)
    for k in range(70):
        x, y = r.randrange(N), r.randrange(N); col = (b, c, d)[k % 3]
        if k % 3 == 0: t.line([(x, y), (x + 4, y - 3), (x + 8, y)], col)
        elif k % 3 == 1: t.rect(x, y, x + 2, y + 2, col)
        else: t.poly([(x, y), (x + 4, y), (x + 2, y - 3)], col)
@floor("arcade_blacklight_carpet", "1980-1996", "arcade, bowling, skating rink", [("black", "flamingo", "led_green", "siding_yellow"), ("door_dark", "fabric_teal", "flamingo", "siding_yellow")])
def _(t, a, b, c, d, s):
    r = R(s)
    for k in range(22):
        x, y = r.randrange(N), r.randrange(N); col = (b, c, d)[k % 3]
        if k % 4 == 0: t.ring(x, y, 5, col, 1)
        elif k % 4 == 1: t.line([(x + i*3, y + (2 if i % 2 else -2)) for i in range(6)], col)
        elif k % 4 == 2: t.poly([(x, y), (x + 7, y + 1), (x + 3, y - 6)], col)
        else: [t.px(x + i, y - i, col) for i in range(5)] + [t.px(x + 4 - i, y - i, col) for i in range(5)]
@floor("carpet_tile_office", "1980-1996", "office, bank, school, video store", [("metal", "plastic_grey", "door_dark", "blanket"), ("bark", "door_dark", "terracotta", "black"), ("blanket", "door_dark", "metal", "black")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 64):
        for x in range(0, N, 64):
            vertical = (x + y)//64 % 2
            for k in range(0, 64, 4):
                if vertical: t.rect(x + k, y, x + k + 2, y + 64, b)
                else: t.rect(x, y + k, x + 64, y + k + 2, b)
            t.rect(x, y, x + 64, y + 1, c); t.rect(x, y, x + 1, y + 64, c)
@floor("hotel_pattern_carpet", "1960-1996", "diner, jeweler, bank, lobby", [("car_maroon", "gold", "sign_green", "door_dark"), ("blanket", "gold", "car_maroon", "door_dark"), ("sign_green", "gold", "car_maroon", "door_dark")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 32):
        for x in range(0, N, 32):
            t.poly([(x + 16, y + 2), (x + 30, y + 16), (x + 16, y + 30), (x + 2, y + 16)], c); t.ring(x + 16, y + 16, 6, b, 2); t.ell(x + 16, y + 16, 2, 2, d)
            for cx, cy in ((x, y), (x + 32, y), (x, y + 32), (x + 32, y + 32)): t.ell(cx, cy, 3, 3, b)
@floor("outdoor_turf", "1965-1996", "patio, porch, mini golf", [("leaf", "sign_green", "leaf_dark", "siding_green")])
def _(t, a, b, c, d, s): pile(t, (b, c, d), s, 1400)

# ---------------- concrete and industrial ----------------
@floor("bare_concrete", "1900-1996", "garage, basement, warehouse, back room", [("concrete", "metal_light", "metal", "plastic_grey"), ("metal_light", "concrete", "metal", "plastic_grey")])
def _(t, a, b, c, d, s):
    r = R(s); pile(t, (b, c, d), s, 300)
    t.rect(0, 0, N, 1, c); t.rect(0, 0, 1, N, c)      # control joint every metre
    x, y = r.randrange(N), r.randrange(N); t.line([(x, y), (x + 9, y + 4), (x + 13, y + 12), (x + 22, y + 15)], c)
@floor("painted_concrete", "1930-1996", "garage, basement, porch, back room", [("siding_green", "sign_green", "leaf_dark", "metal"), ("metal_light", "metal", "plastic_grey", "concrete"), ("terracotta", "brick", "car_maroon", "concrete")])
def _(t, a, b, c, d, s):
    r = R(s); pile(t, (b,), s, 60, 2)
    for k in range(6): x, y = r.randrange(N), r.randrange(N); t.ell(x, y, r.randrange(3, 9), r.randrange(2, 5), d)   # worn patches
@floor("epoxy_flake", "1980-1996", "garage, shop back room, laundromat", [("metal", "porcelain", "black", "metal_light"), ("plastic_beige", "terracotta", "black", "porcelain")])
def _(t, a, b, c, d, s):
    r = R(s)
    for k in range(260): x, y = r.randrange(N), r.randrange(N); t.rect(x, y, x + r.choice((1, 2)), y + 1, (b, c, d)[k % 3])
@floor("diamond_plate", "1940-1996", "garage, loading dock, hardware, arcade stage", [("metal_light", "metal", "porcelain", "")])
def _(t, a, b, c, d, s):
    for row, y in enumerate(range(0, N, 8)):
        for x in range(0, N, 8):
            if row % 2: t.line([(x + 1, y + 1), (x + 5, y + 5)], b, 2); t.px(x + 2, y + 1, c)
            else: t.line([(x + 5, y + 1), (x + 1, y + 5)], b, 2); t.px(x + 4, y + 1, c)
@floor("anti_fatigue_mat", "1960-1996", "behind counters: shops, kitchens, register", [("black", "door_dark", "", "")])
def _(t, a, b, c, d, s):
    for y in range(0, N, 8):
        for x in range(0, N, 8): t.ell(x + 4, y + 4, 3, 3, b); t.ell(x + 4, y + 4, 1, 1, a)

n = 0; CAT = []
for name, years, where, ways, fn in TYPES:
    for i, way in enumerate(ways, 1):
        a, b, c, d = way; b = b or a; c = c or b; d = d or c
        t = Tile(a); fn(t, a, b, c, d, n + 1)
        fname = f"floor_{n + 1:03d}_{name}_{i}"; t.im.save(f"{D}/{fname}.png"); n += 1
        CAT.append({"file": f"art/floors/{fname}.png", "type": name, "years": years, "where": where, "colours": [a, b, c, d]})
json.dump(CAT, open(f"{D}/floors_catalog.json", "w"), indent=1)
pal = set(PAL.getdata()); bad = sum(1 for e in CAT for p in set(Image.open(f"{OUT}/{e['file']}").convert("RGB").getdata()) if p not in pal)
print("types", len(TYPES), "floors", n, "off-palette", bad)
