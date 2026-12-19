"""More original 'cheap early-90s wall art': art_large_04-09 (1536x1024) and art_small_04-09 (1024x768).
Reuses the helpers and canvas finish from art.py.  Run: python3 art2.py <out_dir>"""
import sys, os, math, random
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "art.py")).read().split("# ---------------- large 01")[0]
exec(_src)                                    # hexc, surf, vgrad, poly, circle, strokes, finish, OUT

def ell(c, x, y, rx, ry, col, a=1, rot=0):
    c.save(); c.translate(x, y); c.rotate(rot); c.scale(rx, ry); c.arc(0, 0, 1, 0, 2*math.pi); c.restore()
    c.set_source_rgba(*hexc(col), a); c.fill()
def line(c, pts, col, wdt, a=1):
    c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]
    c.set_source_rgba(*hexc(col), a); c.set_line_width(wdt); c.set_line_cap(cairo.LINE_CAP_ROUND); c.stroke()

# ---- large 04: synthwave palm sunset ----
def palms(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h); hz = h*.62
    vgrad(c, w, h, [(0, '#2b1a4f'), (.5, '#a5307a'), (1, '#f6874f')], 0, hz)
    circle(c, w*.5, hz, h*.26, '#ffd36b')
    for k in range(7): c.set_source_rgb(*hexc('#e9566f')); c.rectangle(0, hz - k*h*.035 - h*.01, w, 3 + k*1.6); c.fill()
    vgrad(c, w, h, [(0, '#3a1752'), (1, '#120c26')], hz, h)
    for k in range(14):
        y = hz + (h - hz)*(k/14)**1.7; line(c, [(0, y), (w, y)], '#ff4fa3', 2, .7)
    for k in range(-12, 13): line(c, [(w/2 + k*30, hz), (w/2 + k*260, h)], '#ff4fa3', 2, .7)
    for px, ph, lean in ((w*.14, h*.62, .25), (w*.25, h*.48, .12), (w*.86, h*.58, -.22)):
        top = (px + lean*ph, hz - ph)
        c.move_to(px - 10, hz + 8); c.curve_to(px, hz - ph*.5, top[0] - 8, top[1] + 40, top[0], top[1])
        c.set_source_rgb(*hexc('#1a0d2b')); c.set_line_width(16); c.stroke()
        for a in range(9):
            t = a/9*2*math.pi; L = rnd.uniform(120, 190)
            line(c, [top, (top[0] + math.cos(t)*L*.5, top[1] + math.sin(t)*L*.3 - 25), (top[0] + math.cos(t)*L, top[1] + abs(math.sin(t))*L*.5 + 30)], '#1a0d2b', 14)
    return s

# ---- large 05: duck pond with cattails ----
def duck_pond(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h); hz = h*.45
    vgrad(c, w, h, [(0, '#bcd8e6'), (1, '#f1e6cf')], 0, hz)
    poly(c, [(0, hz), (w*.3, hz - 90), (w*.6, hz - 40), (w, hz - 110), (w, hz), (0, hz)], '#7a9b6c')
    vgrad(c, w, h, [(0, '#8fb3c2'), (1, '#4f7d8c')], hz, h)
    strokes(c, rnd, 700, (0, hz, w, h), ['#c6dde4', '#5d8a98', '#a0c4cd'], 2, 5, 40, 160, 0, (.2, .5))
    for dx, dy, sc, col in ((.45, .66, 1, '#7a5233'), (.58, .72, .8, '#3f6b3c')):
        x, y = w*dx, h*dy
        ell(c, x, y, 70*sc, 32*sc, '#6b4a2e'); ell(c, x + 55*sc, y - 40*sc, 24*sc, 22*sc, col)
        poly(c, [(x + 75*sc, y - 42*sc), (x + 105*sc, y - 36*sc), (x + 75*sc, y - 32*sc)], '#e7b13a')
        circle(c, x + 62*sc, y - 46*sc, 3.5*sc, '#111111')
    for _ in range(70):
        x = rnd.uniform(0, w*.22) if rnd.random() < .6 else rnd.uniform(w*.82, w); b = h - rnd.uniform(0, 60); t = b - rnd.uniform(220, 480)
        line(c, [(x, b), (x + rnd.uniform(-30, 30), t)], rnd.choice(['#5d7a3a', '#7d9a48', '#4a6230']), rnd.uniform(4, 8))
        if rnd.random() < .35: ell(c, x + rnd.uniform(-10, 10), t + 30, 9, 34, '#6b4226')
    return s

# ---- large 06: hot air balloons ----
def balloons(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#7fb6e8'), (1, '#e8f1f6')])
    for _ in range(9): ell(c, rnd.uniform(0, w), rnd.uniform(0, h*.6), rnd.uniform(90, 200), rnd.uniform(25, 45), '#ffffff', .55)
    poly(c, [(0, h), (0, h*.82), (w*.35, h*.76), (w*.7, h*.83), (w, h*.78), (w, h)], '#7da35a')
    for x, y, r in ((.3, .38, 150), (.62, .25, 95), (.8, .5, 70), (.15, .62, 50)):
        x, y = w*x, h*y; cols = rnd.sample(['#e63946', '#f4a261', '#2a9d8f', '#e9c46a', '#5e60ce', '#ffffff'], 3)
        for k in range(6):
            c.save(); c.move_to(x, y - r); c.curve_to(x + r*1.25, y - r, x + r*.9, y + r*.55, x, y + r*1.05)
            c.curve_to(x - r*.9, y + r*.55, x - r*1.25, y - r, x, y - r); c.clip()
            c.rectangle(x - r*1.3 + k*r*2.6/6, y - r*1.2, r*2.6/6 + 1, r*2.4); c.set_source_rgb(*hexc(cols[k % 3])); c.fill(); c.restore()
        line(c, [(x - r*.3, y + r*1.0), (x - r*.18, y + r*1.35)], '#5a3d2b', 2); line(c, [(x + r*.3, y + r*1.0), (x + r*.18, y + r*1.35)], '#5a3d2b', 2)
        c.rectangle(x - r*.2, y + r*1.35, r*.4, r*.28); c.set_source_rgb(*hexc('#8a5a32')); c.fill()
    return s

# ---- large 07: fruit bowl still life ----
def fruit_bowl(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#5a3a4f'), (1, '#2e1f2c')], 0, h*.62)
    vgrad(c, w, h, [(0, '#b07a4a'), (1, '#7a4f2e')], h*.62, h)
    strokes(c, rnd, 500, (0, 0, w, h*.62), ['#6e4a62', '#43293b'], 6, 14, 60, 200, None, (.2, .4))
    cx, cy = w*.5, h*.72
    for x, y, r, col in ((-.12, -.1, 95, '#d93b2b'), (.08, -.12, 90, '#f29b2e'), (-.02, -.2, 85, '#7bb43c'),
                         (.17, -.03, 70, '#d93b2b'), (-.22, -.02, 75, '#f2cf3a')):
        circle(c, cx + x*w, cy + y*h, r, col); circle(c, cx + x*w - r*.35, cy + y*h - r*.35, r*.25, '#ffffff', .35)
    for k in range(6): circle(c, cx + w*.04 + k*24, cy - h*.27 + (k % 2)*22, 22, '#5b2a6e')        # grapes
    c.save(); c.move_to(cx - w*.3, cy); c.curve_to(cx - w*.28, cy + h*.2, cx + w*.28, cy + h*.2, cx + w*.3, cy); c.close_path()
    c.set_source_rgb(*hexc('#3f6f9e')); c.fill(); c.restore()
    ell(c, cx, cy, w*.3, 22, '#5a8fc4'); line(c, [(cx - w*.25, cy + h*.08), (cx + w*.25, cy + h*.08)], '#e8d28a', 6)
    return s

# ---- large 08: dolphins jumping at dusk ----
def dolphins(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h); hz = h*.58
    vgrad(c, w, h, [(0, '#4b3f8f'), (.6, '#d46a9a'), (1, '#ffc58a')], 0, hz)
    circle(c, w*.3, hz - 40, 120, '#fff0c2', .9)
    vgrad(c, w, h, [(0, '#2a6f9e'), (1, '#0f2f55')], hz, h)
    strokes(c, rnd, 700, (0, hz, w, h), ['#5ea3c9', '#ffc58a', '#163f6b'], 2, 5, 40, 150, 0, (.2, .5))
    for x0, y0, sc, rot in ((.52, .42, 1, -.5), (.72, .5, .75, -.3)):
        c.save(); c.translate(w*x0, h*y0); c.rotate(rot); c.scale(sc, sc)
        c.move_to(-220, 30); c.curve_to(-120, -80, 120, -90, 230, -10); c.curve_to(150, 10, 60, 50, -100, 50); c.close_path()
        c.set_source_rgb(*hexc('#3c5f86')); c.fill()
        poly(c, [(-10, -62), (30, -120), (50, -58)], '#3c5f86'); poly(c, [(-215, 30), (-290, -20), (-270, 50), (-300, 90)], '#3c5f86')
        poly(c, [(40, 30), (10, 90), (90, 35)], '#2e4b6c'); circle(c, 175, -22, 6, '#111111')
        c.move_to(-160, 40); c.curve_to(-60, 60, 100, 40, 225, -5); c.set_source_rgba(*hexc('#a9c4dd'), .8); c.set_line_width(8); c.stroke()
        c.restore()
    for k in range(30): circle(c, w*.45 + rnd.uniform(-90, 90), hz + rnd.uniform(-10, 30), rnd.uniform(3, 9), '#e6f3fb', .8)
    return s

# ---- large 09: covered bridge in autumn ----
def covered_bridge(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#d9e4ec'), (1, '#f2e2c4')], 0, h*.5)
    vgrad(c, w, h, [(0, '#c98a3e'), (.5, '#8c5a2b'), (1, '#4f5a2e')], h*.3, h*.72)          # woods base, no gaps behind the trees
    strokes(c, rnd, 900, (0, h*.15, w, h*.6), ['#d2691e', '#e8a33d', '#b33a2b', '#8c6d2f', '#f1c757'], 14, 30, 20, 60, None, (.5, .85))
    vgrad(c, w, h, [(0, '#6d8f9c'), (1, '#33525e')], h*.6, h)                             # water reaches up under the bridge
    strokes(c, rnd, 300, (0, h*.7, w, h), ['#e8a33d', '#8fb0bd', '#b33a2b'], 3, 6, 30, 90, 0, (.2, .45))
    poly(c, [(0, h*.6), (w*.25, h*.58), (w*.3, h*.72), (0, h*.74)], '#6b6b3a'); poly(c, [(w, h*.6), (w*.75, h*.58), (w*.7, h*.72), (w, h*.74)], '#6b6b3a')
    bx0, bx1, by = w*.22, w*.78, h*.6
    c.rectangle(bx0, by - h*.2, bx1 - bx0, h*.2); c.set_source_rgb(*hexc('#a3302b')); c.fill()
    for k in range(40): line(c, [(bx0 + k*(bx1 - bx0)/40, by - h*.2), (bx0 + k*(bx1 - bx0)/40, by)], '#7d211e', 2)
    poly(c, [(bx0 - 30, by - h*.2), (w*.5, by - h*.33), (bx1 + 30, by - h*.2)], '#4a3b36')
    c.rectangle(bx0 - 6, by - h*.15, 120, h*.15); c.set_source_rgb(*hexc('#2a1a14')); c.fill()
    c.rectangle(bx1 - 114, by - h*.15, 120, h*.15); c.fill()
    for k in range(4): c.rectangle(w*.36 + k*w*.08, by - h*.14, 40, 34); c.set_source_rgb(*hexc('#2a1a14')); c.fill()
    return s

# ---- small 04: single rose in a vase ----
def rose(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#e9d7c8'), (1, '#c9a99a')])
    strokes(c, rnd, 300, (0, 0, w, h), ['#f2e4d8', '#b8958a'], 10, 20, 60, 160, None, (.15, .3))
    c.move_to(w*.44, h*.92); c.curve_to(w*.36, h*.75, w*.4, h*.6, w*.47, h*.55); c.line_to(w*.53, h*.55)
    c.curve_to(w*.6, h*.6, w*.64, h*.75, w*.56, h*.92); c.close_path(); c.set_source_rgba(*hexc('#9fd0d8'), .75); c.fill()
    line(c, [(w*.5, h*.85), (w*.5, h*.3)], '#3d6b35', 8)
    ell(c, w*.45, h*.48, 50, 18, '#4f8a3f', rot=.5); ell(c, w*.56, h*.4, 46, 16, '#4f8a3f', rot=-.5)
    for k, (r, col) in enumerate(((90, '#8e1730'), (70, '#b3203c'), (50, '#d63a55'), (28, '#8e1730'))):
        ell(c, w*.5 + rnd.uniform(-6, 6), h*.26 + k*4, r, r*.82, col)
    for k in range(5):
        c.arc(w*.5, h*.28, 18 + k*14, .4 + k, 2.4 + k); c.set_source_rgba(*hexc('#5e0f22'), .8); c.set_line_width(4); c.stroke()
    return s

# ---- small 05: red barn and wheat ----
def barn(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#8fc1e3'), (1, '#f3e6c6')], 0, h*.62)
    poly(c, [(0, h*.55), (w*.4, h*.48), (w, h*.56), (w, h*.6), (0, h*.6)], '#6f9a55')
    vgrad(c, w, h, [(0, '#e7c25a'), (1, '#b88a2e')], h*.58, h)
    strokes(c, rnd, 900, (0, h*.6, w, h), ['#f3d77a', '#a87a24', '#d9a944'], 2, 4, 30, 70, -math.pi/2.2, (.4, .8))
    bx, by = w*.55, h*.58
    c.rectangle(bx, by - 150, 230, 150); c.set_source_rgb(*hexc('#a8322a')); c.fill()
    poly(c, [(bx - 15, by - 150), (bx + 40, by - 230), (bx + 190, by - 230), (bx + 245, by - 150)], '#5a2a24')
    c.rectangle(bx + 80, by - 100, 70, 100); c.set_source_rgb(*hexc('#f2efe4')); c.fill()
    line(c, [(bx + 80, by - 100), (bx + 150, by)], '#a8322a', 8); line(c, [(bx + 150, by - 100), (bx + 80, by)], '#a8322a', 8)
    c.rectangle(bx + 245, by - 210, 60, 210); c.set_source_rgb(*hexc('#b7b7b0')); c.fill()
    ell(c, bx + 275, by - 210, 30, 26, '#8f8f8a')
    return s

# ---- small 06: koi pond ----
def koi(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#1f4d5a'), (1, '#0d2a33')])
    strokes(c, rnd, 400, (0, 0, w, h), ['#2f6a78', '#113844'], 4, 10, 60, 180, None, (.2, .4))
    for x, y, rot, col in ((.35, .4, .6, '#f26b1d'), (.65, .6, 2.6, '#f4f1e8'), (.55, .28, -1.0, '#f2a81d')):
        c.save(); c.translate(w*x, h*y); c.rotate(rot)
        ell(c, 0, 0, 120, 40, col); poly(c, [(-110, 0), (-180, -45), (-160, 0), (-180, 45)], col)
        ell(c, 20, -10, 30, 15, '#d92b1d' if col != '#f26b1d' else '#f4f1e8'); ell(c, -40, 12, 22, 12, '#111111', .7)
        c.restore()
    for x, y, r in ((.15, .2, 90), (.82, .25, 110), (.2, .8, 100), (.85, .85, 80)):
        circle(c, w*x, h*y, r, '#3f7a3a'); poly(c, [(w*x, h*y), (w*x + r, h*y - 20), (w*x + r, h*y + 20)], '#1f4d5a')
    return s

# ---- small 07: desert cactus at sunset ----
def cactus(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#f5a35c'), (.6, '#f7d08a'), (1, '#f7e2b0')], 0, h*.65)
    circle(c, w*.7, h*.45, 90, '#fff3d0')
    poly(c, [(w*.05, h*.65), (w*.1, h*.42), (w*.35, h*.42), (w*.4, h*.65)], '#b8573a')
    poly(c, [(w*.55, h*.65), (w*.62, h*.5), (w*.95, h*.5), (w, h*.65)], '#c96a45')
    vgrad(c, w, h, [(0, '#e0a66a'), (1, '#b97a42')], h*.65, h)
    cx = w*.42
    line(c, [(cx, h*.98), (cx, h*.38)], '#3f7a4a', 64); line(c, [(cx, h*.7), (cx - 100, h*.7), (cx - 100, h*.52)], '#3f7a4a', 44)
    line(c, [(cx, h*.62), (cx + 90, h*.62), (cx + 90, h*.46)], '#3f7a4a', 44)
    for k in range(10): line(c, [(cx - 14 + (k % 3)*14, h*.4 + k*h*.055), (cx - 14 + (k % 3)*14, h*.42 + k*h*.055)], '#2a5233', 4)
    return s

# ---- small 08: neon splash abstract ----
def neon_splash(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#111111'), (1, '#222222')])
    for col in ('#ff2e88', '#29e3ff', '#ffe23d', '#8b5cff'):
        for _ in range(4):
            pts = [(rnd.uniform(0, w), rnd.uniform(0, h)) for _ in range(4)]
            c.move_to(*pts[0]); c.curve_to(*pts[1], *pts[2], *pts[3]); c.set_source_rgba(*hexc(col), .9); c.set_line_width(rnd.uniform(10, 34)); c.stroke()
        for _ in range(40): circle(c, rnd.uniform(0, w), rnd.uniform(0, h), rnd.uniform(3, 12), col, .9)
    for _ in range(6):
        x, y, r = rnd.uniform(0, w), rnd.uniform(0, h), rnd.uniform(40, 90)
        poly(c, [(x, y - r), (x + r, y + r*.7), (x - r, y + r*.7)], rnd.choice(['#ff2e88', '#29e3ff']), .0)
        c.move_to(x, y - r); c.line_to(x + r, y + r*.7); c.line_to(x - r, y + r*.7); c.close_path(); c.set_source_rgb(*hexc('#ffffff')); c.set_line_width(5); c.stroke()
    return s

# ---- small 09: lake cabin under stars ----
def cabin(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#0e1a3a'), (1, '#3a4f7a')], 0, h*.6)
    for _ in range(140): circle(c, rnd.uniform(0, w), rnd.uniform(0, h*.5), rnd.uniform(.8, 2.4), '#ffffff', rnd.uniform(.4, 1))
    circle(c, w*.8, h*.15, 40, '#f3eccb')
    for k in range(22):
        x = k*w/21; t = h*.6 - rnd.uniform(90, 200)
        poly(c, [(x - 40, h*.62), (x, t), (x + 40, h*.62)], '#0f2a22')
    vgrad(c, w, h, [(0, '#25385e'), (1, '#0e1a3a')], h*.62, h)
    bx = w*.35
    c.rectangle(bx, h*.62 - 90, 160, 90); c.set_source_rgb(*hexc('#4a2e1e')); c.fill()
    poly(c, [(bx - 20, h*.62 - 90), (bx + 80, h*.62 - 160), (bx + 180, h*.62 - 90)], '#2a1a12')
    c.rectangle(bx + 30, h*.62 - 65, 36, 30); c.set_source_rgb(*hexc('#ffcf6a')); c.fill()
    for k in range(12): line(c, [(bx + 48 - 30 + k*3, h*.66 + k*14), (bx + 48 + 30 - k*3, h*.66 + k*14)], '#ffcf6a', 3, .6 - k*.04)
    for k in range(12): line(c, [(w*.8 - 50 + k*4, h*.66 + k*12), (w*.8 + 50 - k*4, h*.66 + k*12)], '#f3eccb', 3, .5 - k*.035)
    return s

LARGE = [palms, duck_pond, balloons, fruit_bowl, dolphins, covered_bridge]
SMALL = [rose, barn, koi, cactus, neon_splash, cabin]
for i, fn in enumerate(LARGE): finish(fn(1536, 1024, 40 + i), f"{OUT}/art_large_{i + 4:02d}.png", 40 + i); print("large", i + 4, fn.__name__)
for i, fn in enumerate(SMALL): finish(fn(1024, 768, 60 + i), f"{OUT}/art_small_{i + 4:02d}.png", 60 + i); print("small", i + 4, fn.__name__)
