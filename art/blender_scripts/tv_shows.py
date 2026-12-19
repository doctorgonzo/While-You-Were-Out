"""TV show sheets: 16 frames each, 4 x 4, 512 x 384 per frame (2048 x 1536), loop seamlessly at 6 fps.
Blocky flat style, no words, no real shows or people, colourful and never too white.
Run: python3 tv_shows.py <out_dir>"""
import sys, os, math, random
import numpy as np
import cairocffi as cairo
from PIL import Image
OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
FW, FH, N = 512, 384, 16
TAU = 2*math.pi

def hexc(h):
    h = h.lstrip('#'); h = ''.join(ch*2 for ch in h) if len(h) == 3 else h
    return tuple(int(h[i:i + 2], 16)/255 for i in (0, 2, 4))
def R(c, x, y, w, h, col, a=1): c.rectangle(x, y, w, h); c.set_source_rgba(*hexc(col), a); c.fill()
def P(c, pts, col, a=1):
    c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]; c.close_path(); c.set_source_rgba(*hexc(col), a); c.fill()
def C(c, x, y, r, col, a=1): c.arc(x, y, r, 0, TAU); c.set_source_rgba(*hexc(col), a); c.fill()
def LN(c, x0, y0, x1, y1, w, col, a=1):
    c.move_to(x0, y0); c.line_to(x1, y1); c.set_line_width(w); c.set_line_cap(cairo.LINE_CAP_SQUARE)
    c.set_source_rgba(*hexc(col), a); c.stroke()
def limb(c, x, y, ang, L, w, col):
    """A blocky limb: a rotated rectangle from (x, y)."""
    c.save(); c.translate(x, y); c.rotate(ang); c.rectangle(-w/2, 0, w, L); c.set_source_rgb(*hexc(col)); c.fill(); c.restore()
    return x - math.sin(ang)*L, y + math.cos(ang)*L

def sheet(name, draw):
    out = Image.new("RGB", (FW*4, FH*4))
    for k in range(N):
        s = cairo.ImageSurface(cairo.FORMAT_RGB24, FW, FH); c = cairo.Context(s)
        draw(c, k, k/N)
        a = np.frombuffer(s.get_data(), np.uint8).reshape(FH, s.get_stride()//4, 4)[:, :FW, :3][:, :, ::-1]
        img = Image.fromarray(a.copy())
        img = img.resize((FW//4, FH//4), Image.BILINEAR).resize((FW, FH), Image.NEAREST)   # chunky pixels, like the rest
        arr = np.asarray(img).astype(np.int16)
        arr = np.minimum(arr, 232)                                                         # never blown-out white
        arr[::4] = (arr[::4]*.86).astype(np.int16)                                         # faint scanlines
        out.paste(Image.fromarray(arr.astype(np.uint8)), ((k % 4)*FW, (k//4)*FH))
    out.save(f"{OUT}/{name}.png"); print(name)

def person(c, x, y, s, shirt, skin, hair, mouth_open=False, arm_r=None, arm_l=None, tie=None):
    """Blocky upper body, (x, y) = middle of the shoulders, s = scale."""
    R(c, x - 46*s, y, 92*s, 90*s, shirt)                                                   # torso
    if tie: P(c, [(x - 7*s, y), (x + 7*s, y), (x + 9*s, y + 60*s), (x, y + 70*s), (x - 9*s, y + 60*s)], tie)
    R(c, x - 10*s, y - 12*s, 20*s, 14*s, skin)                                             # neck
    R(c, x - 30*s, y - 70*s, 60*s, 60*s, skin)                                             # head
    R(c, x - 32*s, y - 80*s, 64*s, 20*s, hair); R(c, x - 32*s, y - 70*s, 10*s, 26*s, hair)
    R(c, x - 18*s, y - 50*s, 9*s, 9*s, '#1b1b24'); R(c, x + 9*s, y - 50*s, 9*s, 9*s, '#1b1b24')   # eyes
    if mouth_open: R(c, x - 10*s, y - 30*s, 20*s, 10*s, '#5a1820')
    else: R(c, x - 12*s, y - 26*s, 24*s, 4*s, '#5a1820')
    for side, ang in ((1, arm_r), (-1, arm_l)):
        if ang is not None:
            ex, ey = limb(c, x + side*44*s, y + 6*s, ang, 55*s, 20*s, shirt)
            limb(c, ex, ey, ang + side*.4, 45*s, 18*s, shirt); C(c, ex - math.sin(ang + side*.4)*48*s, ey + math.cos(ang + side*.4)*48*s, 11*s, skin)

# ---------------- news: anchor at a desk, burgled house over the shoulder ----------------
def news(c, k, t):
    R(c, 0, 0, FW, FH, '#1c3d7a')
    for i in range(8): R(c, i*70 - 20, 0, 30, FH, '#23488c')                               # studio panels
    R(c, 0, 250, FW, 20, '#c43b3b')
    # inset picture, top right: a house with a smashed window and an open door, police light flashing
    ix, iy, iw, ih = 290, 40, 190, 130
    R(c, ix - 6, iy - 6, iw + 12, ih + 12, '#d8d0b0'); R(c, ix, iy, iw, ih, '#253158')
    R(c, ix, iy + 100, iw, 30, '#2f5a2f')
    P(c, [(ix + 40, iy + 60), (ix + 95, iy + 22), (ix + 150, iy + 60)], '#5a2a2a')
    R(c, ix + 50, iy + 60, 90, 45, '#8fa0b8')
    R(c, ix + 85, iy + 72, 20, 33, '#ffd36b')                                                # open door, lit
    R(c, ix + 105, iy + 72, 6, 33, '#6b3a2a')
    R(c, ix + 58, iy + 70, 18, 14, '#1b1b24'); P(c, [(ix + 58, iy + 70), (ix + 66, iy + 76), (ix + 62, iy + 84), (ix + 58, iy + 84)], '#9fd0e8')  # broken window
    flash = (k // 2) % 2
    C(c, ix + 165, iy + 112, 9, '#ff3030' if flash else '#3050ff'); C(c, ix + 165, iy + 112, 18, '#ff3030' if flash else '#3050ff', .3)
    # desk and anchor
    person(c, 160, 200, 1.0, '#3a3f52', '#e0b090', '#4a2c1a', mouth_open=(k % 4 in (1, 2)), tie='#c43b3b')
    R(c, 20, 270, 330, 114, '#8a5a32'); R(c, 20, 270, 330, 12, '#b07a48')
    R(c, 210, 254, 60, 16, '#e8e0c8'); R(c, 214, 250, 52, 4, '#d0c8b0')                       # papers
    R(c, 300, 230, 6, 40, '#333'); C(c, 303, 228, 7, '#222')                                   # desk mic
    # ticker: blocky shapes scroll one full period per loop (no letters)
    R(c, 0, 330, FW, 54, '#f0c040'); R(c, 0, 330, 70, 54, '#c43b3b')
    rnd = random.Random(5); xs = []; x = 0
    while x < 1024: w = rnd.randint(10, 40); xs.append((x, w)); x += w + rnd.randint(8, 20)
    off = -t*512
    for x, w in xs:
        for rep in (0, 512):
            X = 80 + ((x + off + rep) % 1024) - 60
            if 70 < X < FW: R(c, X, 348, w, 18, '#3a2a10')
sheet("tv_news", news)

# ---------------- cartoon: a cat chasing a skunk (it will regret it) ----------------
def cartoon(c, k, t):
    R(c, 0, 0, FW, FH, '#6fc6e8'); R(c, 0, 280, FW, 104, '#5cb85c')
    for i in range(6):                                                                         # scrolling fence and bushes
        x = ((i*120 - t*720) % 720) - 120
        R(c, x, 210, 100, 70, '#e8a050')
        for j in range(5): R(c, x + j*20 + 4, 200, 12, 80, '#f0b868')
        C(c, x + 60, 300, 30, '#3f9a45')
    for i in range(3):
        x = ((i*260 - t*260) % 780) - 130
        C(c, x, 60 + i*14, 30, '#e8f4fa'); C(c, x + 30, 55 + i*14, 26, '#e8f4fa')
    run = math.sin(t*TAU*4)
    # skunk in front, tail up, looking back
    sx, sy = 360, 280
    R(c, sx - 40, sy - 50, 80, 40, '#22222e'); R(c, sx - 30, sy - 50, 60, 10, '#e8e8f0')
    R(c, sx + 30, sy - 70, 34, 30, '#22222e'); R(c, sx + 44, sy - 66, 6, 6, '#ffffff'); R(c, sx + 36, sy - 74, 4, 24, '#e8e8f0')
    c.save(); c.translate(sx - 40, sy - 40); c.rotate(-.9 + .15*math.sin(t*TAU*2)); R(c, -16, -80, 32, 80, '#22222e'); R(c, -6, -80, 12, 80, '#e8e8f0'); c.restore()
    for i, ph in enumerate((0, .5)):
        R(c, sx - 30 + i*40, sy - 12, 10, 12 + 6*math.sin(t*TAU*4 + ph*TAU), '#22222e')
    # green stink clouds pulse out of the tail (the regret)
    for j in range(3):
        p = (t*2 + j/3) % 1
        C(c, sx - 80 - p*60, sy - 110 - p*30, 10 + 24*p, '#9ad04a', .7*(1 - p))
    # cat chasing, stretched mid-leap
    cx, cy = 150, 270 - 14*abs(run)
    R(c, cx - 60, cy - 50, 110, 40, '#f08a30')
    for i in range(4): R(c, cx - 50 + i*26, cy - 50, 10, 40, '#d0701c')                       # stripes
    R(c, cx + 40, cy - 80, 50, 46, '#f08a30')
    P(c, [(cx + 42, cy - 80), (cx + 52, cy - 100), (cx + 60, cy - 80)], '#f08a30'); P(c, [(cx + 72, cy - 80), (cx + 82, cy - 100), (cx + 88, cy - 80)], '#f08a30')
    R(c, cx + 70, cy - 70, 8, 10, '#1b1b24'); R(c, cx + 82, cy - 52, 12, 6, '#5a1820')
    c.save(); c.translate(cx - 60, cy - 40); c.rotate(-1.2 + .3*run); R(c, -6, -60, 12, 60, '#f08a30'); c.restore()
    for i, ph in enumerate((0, .25, .5, .75)):
        a = .8*math.sin(t*TAU*4 + ph*TAU)
        limb(c, cx - 45 + i*28, cy - 14, a, 30, 12, '#f08a30')
sheet("tv_cartoon", cartoon)

# ---------------- shopping: hands turning a terrible ring under a light ----------------
def shopping(c, k, t):
    R(c, 0, 0, FW, FH, '#3a0f2e')
    g = cairo.RadialGradient(256, 170, 10, 256, 170, 230); g.add_color_stop_rgb(0, *hexc('#9a3a7a')); g.add_color_stop_rgb(1, *hexc('#2a0a20'))
    c.set_source(g); c.paint()
    P(c, [(200, 0), (312, 0), (380, 300), (132, 300)], '#ffe6a0', .12)                         # the light from above
    R(c, 0, 300, FW, 84, '#5a1040'); R(c, 0, 300, FW, 8, '#7a2060')                           # velvet cushion
    a = t*TAU                                                                                    # one full turn per loop
    # hands (left and right) holding the band
    for s in (-1, 1):
        R(c, 256 + s*120 - 45, 230, 90, 60, '#e0a880'); R(c, 256 + s*120 - 45 + (0 if s < 0 else 50), 200, 40, 40, '#e0a880')
        R(c, 256 + s*170 - 20, 240, 60 if s > 0 else 40, 80, '#2a2a6a')                        # suit cuffs
        R(c, 256 + s*95 - 10, 214, 20, 14, '#d08a70')                                           # fingertips
    # the ring: a fat gold band seen edge-on as it turns, with an enormous gem
    w = 90*abs(math.cos(a)) + 14
    c.save(); c.translate(256, 220); c.scale(1, 1)
    c.rectangle(-w/2, -10, w, 30); c.set_source_rgb(*hexc('#e0b030')); c.fill()
    c.rectangle(-w/2, -10, w, 8); c.set_source_rgb(*hexc('#f8d060')); c.fill(); c.restore()
    gx = 256 + 50*math.sin(a); front = math.cos(a) > -0.2
    if front:
        P(c, [(gx - 30, 196), (gx, 160), (gx + 30, 196), (gx, 226)], '#30e0a0')
        P(c, [(gx - 30, 196), (gx, 160), (gx, 196)], '#80ffd0'); P(c, [(gx, 196), (gx + 30, 196), (gx, 226)], '#108060')
        R(c, gx - 34, 192, 68, 8, '#e0b030')
    # sparkles that twinkle round the loop
    for j in range(4):
        p = (t*2 + j/4) % 1; sz = 14*math.sin(p*math.pi)
        x, y = 200 + j*40, 140 + (j % 2)*40
        P(c, [(x - sz, y), (x, y - 3), (x + sz, y), (x, y + 3)], '#ffe890'); P(c, [(x - 3, y), (x, y - sz), (x + 3, y), (x, y + sz)], '#ffe890')
    # price starburst, no words: a flashing yellow star with blocks in it
    C(c, 430, 80, 44 + 4*math.sin(t*TAU*4), '#ffd030')
    for j in range(12): P(c, [(430, 80), (430 + 60*math.cos(j*TAU/12), 80 + 60*math.sin(j*TAU/12)), (430 + 50*math.cos(j*TAU/12 + .26), 80 + 50*math.sin(j*TAU/12 + .26))], '#ffd030')
    R(c, 405, 70, 50, 10, '#c02040'); R(c, 412, 86, 36, 8, '#c02040')
sheet("tv_shopping", shopping)

# ---------------- wrestling: two big men, one ladder ----------------
def wrestling(c, k, t):
    R(c, 0, 0, FW, FH, '#120c24')
    for j in range(30):                                                                          # crowd with camera flashes
        x = (j*37) % FW; y = 40 + (j*13) % 60
        R(c, x, y, 26, 30, ['#3a2a5a', '#4a2a3a', '#2a3a5a'][j % 3]); R(c, x + 6, y - 14, 14, 14, '#7a5a4a')
    for j in range(5):
        if (k + j*3) % 7 == 0: C(c, 40 + j*100, 70, 16, '#fff0b0', .9)
    P(c, [(20, 380), (60, 200), (452, 200), (492, 380)], '#3a6ad0')                              # ring mat
    for i, y in enumerate((150, 175, 200)):                                                     # ropes
        LN(c, 40, y, 472, y, 5, ['#e03040', '#f0f0f0', '#3050e0'][i])
    for x in (40, 472): R(c, x - 8, 130, 16, 90, '#c0c0c8')
    # ladder in the middle, rocking
    rock = .12*math.sin(t*TAU*2)
    c.save(); c.translate(256, 330); c.rotate(rock)
    R(c, -50, -230, 12, 230, '#c0c0c8'); R(c, 38, -230, 12, 230, '#c0c0c8')
    for j in range(7): R(c, -40, -20 - j*32, 80, 8, '#a0a0a8')
    # climber on the ladder, bobbing up one rung and back
    up = 16*math.sin(t*TAU)
    yb = -170 - up
    R(c, -40, yb, 80, 70, '#d03030'); R(c, -26, yb - 44, 52, 46, '#d8a070'); R(c, -28, yb - 52, 56, 12, '#f0d040')   # blonde mullet
    R(c, -32, yb + 70, 26, 60, '#2a2a3a'); R(c, 6, yb + 70, 26, 60, '#2a2a3a')
    R(c, -64, yb + 4, 24, 40, '#d8a070'); R(c, 40, yb + 4, 24, 40, '#d8a070')
    c.restore()
    # the other big man shaking the ladder from below
    sh = 10*math.sin(t*TAU*4)
    bx, by = 380 + sh, 330
    R(c, bx - 55, by - 170, 110, 110, '#202020'); R(c, bx - 35, by - 220, 70, 56, '#a06a40'); R(c, bx - 37, by - 226, 74, 12, '#202020')
    R(c, bx - 45, by - 60, 40, 70, '#5a1a7a'); R(c, bx + 5, by - 60, 40, 70, '#5a1a7a')
    limb(c, bx - 50, by - 160, 1.2 + .2*math.sin(t*TAU*4), 80, 30, '#a06a40')
    R(c, bx - 30, by - 200, 60, 10, '#f0f0f0')                                                  # war paint band
sheet("tv_wrestling", wrestling)

# ---------------- weather: an arm sweeping across a map, rain everywhere ----------------
def weather(c, k, t):
    R(c, 0, 0, FW, FH, '#2a5aa0')
    R(c, 150, 40, 340, 270, '#1e4a8a')                                                           # map panel
    rnd = random.Random(8)
    P(c, [(170, 120), (260, 70), (350, 90), (450, 70), (470, 180), (420, 260), (300, 290), (230, 240), (175, 210)], '#5aa050')   # land
    P(c, [(300, 140), (360, 130), (380, 190), (320, 210)], '#7ab060')
    LN(c, 260, 150, 320, 240, 3, '#3a7a3a'); LN(c, 380, 100, 420, 220, 3, '#3a7a3a')             # state lines, no names
    c.save(); c.rectangle(150, 40, 340, 270); c.clip()
    for j in range(5):                                                                            # clouds drift one map-width per loop
        x = 150 + ((j*80 + t*340) % 340); y = 80 + (j*47) % 170
        for dx in (0, -340, 340): C(c, x + dx, y, 26, '#c8d0dc'); C(c, x + dx + 24, y + 4, 20, '#c8d0dc'); C(c, x + dx - 22, y + 6, 18, '#c8d0dc')
    c.restore()
    # rain over everything (map and studio): diagonal streaks falling one cycle per loop
    for j in range(140):
        x0 = rnd.uniform(0, FW + 60); y0 = rnd.uniform(0, FH)
        y = (y0 + t*FH*2) % FH; x = (x0 - t*FH*2*.3) % (FW + 60) - 30
        LN(c, x, y, x - 5, y + 16, 2, '#8ac0f0', .8)
    # the weatherman sweeping his arm back and forth across the map
    sw = math.sin(t*TAU)                                                                          # one full sweep and back per loop
    person(c, 90, 230, 1.0, '#6a3a8a', '#d0a080', '#704020', mouth_open=(k % 3 == 1), tie='#f0c030',
           arm_r=-1.9 - .7*sw, arm_l=.3)
    R(c, 0, 330, FW, 54, '#1a2a50');
    for j in range(5): C(c, 70 + j*95, 357, 15, '#f0c030' if j == 0 else '#c8d0dc'); [LN(c, 62 + j*95 + i*8, 372, 58 + j*95 + i*8, 382, 2, '#8ac0f0') for i in range(3) if j]   # 5-day strip, icons only
sheet("tv_weather", weather)
