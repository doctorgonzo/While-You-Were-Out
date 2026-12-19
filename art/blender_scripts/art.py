"""Original 'cheap early-90s wall art' for the painting canvases.
Large: 1536x1024, small: 1024x768.  Run: python3 art.py <out_dir>"""
import sys, os, math, random
import numpy as np, cairocffi as cairo
from PIL import Image, ImageFilter

OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)

def hexc(h): h = h.lstrip('#'); return tuple(int(h[i:i+2], 16)/255 for i in (0, 2, 4))
def surf(w, h):
    s = cairo.ImageSurface(cairo.FORMAT_RGB24, w, h); return s, cairo.Context(s)
def vgrad(c, w, h, stops, y0=0, y1=None):
    g = cairo.LinearGradient(0, y0, 0, h if y1 is None else y1)
    for t, col in stops: g.add_color_stop_rgb(t, *hexc(col))
    c.set_source(g); c.rectangle(0, y0, w, (h if y1 is None else y1) - y0); c.fill()
def poly(c, pts, col, a=1):
    c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]; c.close_path(); c.set_source_rgba(*hexc(col), a); c.fill()
def circle(c, x, y, r, col, a=1):
    c.arc(x, y, r, 0, 2*math.pi); c.set_source_rgba(*hexc(col), a); c.fill()
def strokes(c, rnd, n, box, cols, wmin, wmax, lmin, lmax, ang=None, a=(.25, .6)):
    """Loose brush dabs give the cheap-print 'painted' look."""
    x0, y0, x1, y1 = box
    for _ in range(n):
        x = rnd.uniform(x0, x1); y = rnd.uniform(y0, y1); L = rnd.uniform(lmin, lmax)
        t = ang if ang is not None else rnd.uniform(0, math.pi)
        t += rnd.uniform(-.25, .25)
        c.set_line_width(rnd.uniform(wmin, wmax)); c.set_line_cap(cairo.LINE_CAP_ROUND)
        c.set_source_rgba(*hexc(rnd.choice(cols)), rnd.uniform(*a))
        c.move_to(x - math.cos(t)*L/2, y - math.sin(t)*L/2)
        c.curve_to(x - math.cos(t)*L/6, y - math.sin(t)*L/6 + rnd.uniform(-6, 6),
                   x + math.cos(t)*L/6, y + math.sin(t)*L/6 + rnd.uniform(-6, 6),
                   x + math.cos(t)*L/2, y + math.sin(t)*L/2)
        c.stroke()

def finish(s, path, seed):
    """Canvas weave + slight softness + print-like grain."""
    w, h = s.get_width(), s.get_height()
    buf = np.frombuffer(s.get_data(), np.uint8).reshape(h, s.get_stride()//4, 4)[:, :w, :3][:, :, ::-1].astype(np.float32)
    img = Image.fromarray(buf.clip(0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(.8))
    a = np.asarray(img).astype(np.float32)
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:h, 0:w]
    weave = (np.sin(xx*1.9) * np.sin(yy*1.9)) * 4.0                      # canvas texture
    grain = rng.normal(0, 3.5, (h, w))
    a = a + (weave + grain)[..., None]
    a = (a - 128) * .94 + 128 + 4                                        # slightly faded print
    Image.fromarray(a.clip(0, 255).astype(np.uint8)).save(path)

# ---------------- large 01: pastel seascape with sailboat and gulls ----------------
def seascape(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    horizon = h*.55
    vgrad(c, w, h, [(0, '#f6c9a8'), (.35, '#f7a88f'), (.6, '#e98aa0'), (1, '#b48ab8')], 0, horizon)
    circle(c, w*.68, horizon - h*.04, h*.11, '#fff1c7', .95)
    for k in range(5):                                                   # sun stripes (very 80s/90s)
        c.set_source_rgba(*hexc('#f7a88f'), 1); c.rectangle(w*.55, horizon - h*.03 - k*h*.022, w*.3, h*.008 + k*.6); c.fill()
    vgrad(c, w, h, [(0, '#6f8fc2'), (1, '#3b5a8f')], horizon, h)
    strokes(c, rnd, 900, (0, horizon, w, h), ['#a3b8e0', '#f7c3a3', '#2e4a7a', '#8aa6d6'], 2, 6, 30, 140, 0, (.2, .55))
    for k in range(40):                                                  # sun reflection
        y = horizon + k*(h - horizon)/40; ww = w*.12*(1 - k/55)
        c.set_source_rgba(*hexc('#fff1c7'), .55*(1 - k/40)); c.rectangle(w*.68 - ww/2 + rnd.uniform(-20, 20), y, ww, 3); c.fill()
    bx, by = w*.3, horizon + h*.08                                       # sailboat
    poly(c, [(bx - 90, by), (bx + 110, by), (bx + 80, by + 30), (bx - 70, by + 30)], '#3a2c3f')
    poly(c, [(bx, by - 8), (bx, by - 270), (bx + 120, by - 12)], '#fff6ea')
    poly(c, [(bx - 6, by - 8), (bx - 6, by - 220), (bx - 105, by - 14)], '#f3d7c8')
    c.set_source_rgb(*hexc('#3a2c3f')); c.set_line_width(5); c.move_to(bx - 3, by); c.line_to(bx - 3, by - 280); c.stroke()
    for gx, gy, sz in ((w*.18, h*.2, 26), (w*.25, h*.15, 20), (w*.82, h*.12, 18)):   # gulls
        c.set_source_rgb(*hexc('#4a3b52')); c.set_line_width(4)
        c.move_to(gx - sz, gy); c.curve_to(gx - sz*.5, gy - sz*.6, gx - sz*.1, gy - sz*.4, gx, gy)
        c.curve_to(gx + sz*.1, gy - sz*.4, gx + sz*.5, gy - sz*.6, gx + sz, gy); c.stroke()
    return s

# ---------------- large 02: Memphis-style abstract ----------------
def memphis(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    c.set_source_rgb(*hexc('#f4ecdf')); c.paint()
    cols = ['#2bb3b1', '#f25c8a', '#fdd35b', '#6c5ce7', '#1d1d1f', '#ff8a5b']
    for _ in range(6):                                                   # big flat shapes
        kind = rnd.choice(['circle', 'tri', 'rect']); x, y = rnd.uniform(.1, .9)*w, rnd.uniform(.15, .85)*h
        r = rnd.uniform(.08, .18)*h; col = rnd.choice(cols[:4] + [cols[5]])
        if kind == 'circle': circle(c, x, y, r, col)
        elif kind == 'tri': poly(c, [(x, y - r), (x + r*1.1, y + r*.8), (x - r*1.1, y + r*.8)], col)
        else:
            c.save(); c.translate(x, y); c.rotate(rnd.uniform(-.6, .6)); c.rectangle(-r, -r*.45, 2*r, .9*r)
            c.set_source_rgb(*hexc(col)); c.fill(); c.restore()
    for _ in range(7):                                                   # squiggles
        x, y = rnd.uniform(.05, .8)*w, rnd.uniform(.1, .9)*h; c.set_line_width(rnd.uniform(9, 16))
        c.set_source_rgb(*hexc(rnd.choice(cols))); c.move_to(x, y)
        for k in range(6): c.rel_curve_to(25, -40, 45, 40, 70, 0)
        c.stroke()
    for _ in range(140):                                                 # confetti dashes
        x, y = rnd.uniform(0, w), rnd.uniform(0, h); a = rnd.uniform(0, math.pi)
        c.set_line_width(7); c.set_source_rgb(*hexc(rnd.choice(cols))); c.set_line_cap(cairo.LINE_CAP_ROUND)
        c.move_to(x, y); c.rel_line_to(math.cos(a)*24, math.sin(a)*24); c.stroke()
    for gx in range(int(w*.62), int(w*.92), 26):                         # dot grid
        for gy in range(int(h*.08), int(h*.34), 26): circle(c, gx, gy, 4.5, '#1d1d1f')
    return s

# ---------------- large 03: mountain lake with pines ----------------
def mountains(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#8fb4d9'), (.6, '#d6e4ee'), (1, '#f3e3cf')], 0, h*.6)
    for layer, (col, base, amp) in enumerate([('#9aa9c4', .42, .22), ('#7184a8', .5, .18), ('#55688d', .58, .12)]):
        pts = [(0, h*.62)]; x = 0
        while x <= w:
            pts.append((x, h*(base - amp*abs(math.sin(x/w*math.pi*rnd.uniform(1.5, 3)))*rnd.uniform(.6, 1))))
            x += w/14
        pts += [(w, h*.62)]; poly(c, pts, col)
        if layer == 0:                                                   # snow, clipped to the far range
            c.save(); c.move_to(*pts[0]); [c.line_to(*q) for q in pts[1:]]; c.close_path(); c.clip()
            snow = [(0, 0), (w, 0), (w, h*.27)]
            x = w
            while x > 0:
                x -= w/40; snow.append((x, h*(.26 + .03*math.sin(x*.05) + rnd.uniform(-.01, .01))))
            poly(c, snow, '#f4f6fa', .95); c.restore()
    vgrad(c, w, h, [(0, '#55688d'), (1, '#2f4566')], h*.62, h)
    strokes(c, rnd, 700, (0, h*.62, w, h), ['#7f96bb', '#9fb6d3', '#2a3c5a'], 2, 5, 40, 160, 0, (.2, .5))
    poly(c, [(0, h*.6), (w*.35, h*.6), (w*.3, h*.66), (0, h*.68)], '#3d5a3a')
    poly(c, [(w*.7, h*.6), (w, h*.58), (w, h*.67), (w*.75, h*.65)], '#3d5a3a')
    for x0, x1, n in ((0, w*.3, 9), (w*.72, w, 8)):                      # pines
        for _ in range(n):
            x = rnd.uniform(x0, x1); hh = rnd.uniform(.14, .3)*h; y = h*.65
            for k in range(4):
                ww = hh*.28*(1 - k*.2); yy = y - k*hh*.22
                poly(c, [(x, yy - hh*.4), (x + ww, yy), (x - ww, yy)], rnd.choice(['#1f3b2a', '#264a33', '#2d5238']))
    return s

# ---------------- small 01: flowers in a vase ----------------
def flowers(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#e9dccb'), (1, '#d3bfa7')])
    strokes(c, rnd, 400, (0, 0, w, h), ['#f1e6d6', '#cdb79c', '#e2d2bd'], 6, 14, 60, 200, None, (.15, .35))
    poly(c, [(0, h*.78), (w, h*.78), (w, h), (0, h)], '#b48a6a')
    vx, vy = w*.5, h*.78
    c.move_to(vx - 70, vy); c.curve_to(vx - 140, vy - 120, vx - 40, vy - 170, vx - 30, vy - 230)
    c.line_to(vx + 30, vy - 230); c.curve_to(vx + 40, vy - 170, vx + 140, vy - 120, vx + 70, vy); c.close_path()
    c.set_source_rgb(*hexc('#3f7f8c')); c.fill()
    c.set_source_rgba(1, 1, 1, .25); c.set_line_width(10); c.move_to(vx - 45, vy - 40); c.curve_to(vx - 85, vy - 110, vx - 35, vy - 150, vx - 25, vy - 200); c.stroke()
    heads = []
    for _ in range(9):
        a = rnd.uniform(-1.1, 1.1); L = rnd.uniform(200, 330)
        ex, ey = vx + math.sin(a)*L, vy - 225 - math.cos(a)*L*.8
        c.set_source_rgb(*hexc('#4e7a3e')); c.set_line_width(6); c.move_to(vx + rnd.uniform(-15, 15), vy - 225)
        c.curve_to(vx + math.sin(a)*L*.3, vy - 260, ex, ey + 40, ex, ey); c.stroke()
        heads.append((ex, ey))
    for (ex, ey) in heads:
        col = rnd.choice(['#e8647a', '#f2a541', '#f4d35e', '#c9729f', '#ffffff'])
        for k in range(6):
            t = k*math.pi/3 + rnd.uniform(0, .3); circle(c, ex + math.cos(t)*26, ey + math.sin(t)*26, 22, col)
        circle(c, ex, ey, 15, '#7a4e2d')
    return s

# ---------------- small 02: lighthouse on the rocks ----------------
def lighthouse(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#9cc4de'), (1, '#e7eef2')], 0, h*.6)
    for k in range(4):
        cx, cy = rnd.uniform(.1, .9)*w, rnd.uniform(.08, .3)*h
        for j in range(4): circle(c, cx + j*40 - 60, cy + rnd.uniform(-10, 10), rnd.uniform(30, 50), '#ffffff', .8)
    vgrad(c, w, h, [(0, '#4f86a8'), (1, '#2f5b78')], h*.6, h)
    strokes(c, rnd, 400, (0, h*.6, w, h), ['#8fbcd6', '#ffffff', '#24485f'], 2, 5, 30, 110, 0, (.25, .6))
    poly(c, [(w*.45, h*.7), (w*.55, h*.55), (w*.75, h*.52), (w*.9, h*.6), (w, h*.62), (w, h*.85), (w*.5, h*.82)], '#5b5149')
    poly(c, [(w*.55, h*.62), (w*.7, h*.56), (w*.85, h*.62), (w*.7, h*.7)], '#7b6f63')
    lx, ly = w*.7, h*.55
    poly(c, [(lx - 45, ly), (lx + 45, ly), (lx + 30, ly - 300), (lx - 30, ly - 300)], '#f8f4ee')
    for k in range(3):
        y0 = ly - 60 - k*90; poly(c, [(lx - 43 + k*5, y0), (lx + 43 - k*5, y0), (lx + 40 - k*5, y0 - 40), (lx - 40 + k*5, y0 - 40)], '#d64545')
    poly(c, [(lx - 36, ly - 300), (lx + 36, ly - 300), (lx + 36, ly - 312), (lx - 36, ly - 312)], '#2b2b2b')
    poly(c, [(lx - 25, ly - 312), (lx + 25, ly - 312), (lx + 25, ly - 360), (lx - 25, ly - 360)], '#fff3a6')
    poly(c, [(lx - 32, ly - 360), (lx + 32, ly - 360), (lx, ly - 395)], '#d64545')
    return s

# ---------------- small 03: pastel abstract brushwork ----------------
def pastel_abstract(w, h, seed):
    rnd = random.Random(seed); s, c = surf(w, h)
    vgrad(c, w, h, [(0, '#f3e9f1'), (1, '#e4eef0')])
    strokes(c, rnd, 60, (0, 0, w, h), ['#b8d8d8', '#f6c1cf', '#d7c4ec', '#f9e0b0'], 40, 90, 200, 520, None, (.45, .75))
    strokes(c, rnd, 25, (0, 0, w, h), ['#4f9da6', '#e27396', '#8c6bb1'], 8, 16, 150, 400, None, (.6, .9))
    for _ in range(30): circle(c, rnd.uniform(0, w), rnd.uniform(0, h), rnd.uniform(4, 10), rnd.choice(['#e8b04f', '#4f9da6', '#ffffff']), .9)
    c.set_source_rgba(*hexc('#2d2d2d'), .85); c.set_line_width(5); c.move_to(w*.15, h*.8)
    for k in range(5): c.rel_curve_to(40, -60, 90, 60, 140, -10)
    c.stroke()
    return s

ART = [("art_large_01", (1536, 1024), seascape), ("art_large_02", (1536, 1024), memphis),
       ("art_large_03", (1536, 1024), mountains), ("art_small_01", (1024, 768), flowers),
       ("art_small_02", (1024, 768), lighthouse), ("art_small_03", (1024, 768), pastel_abstract)]
for i, (name, (w, h), fn) in enumerate(ART):
    finish(fn(w, h, 100 + i), f"{OUT}/{name}.png", 100 + i); print(name, w, h)
