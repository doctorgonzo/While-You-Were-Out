"""Art brief 3, part 5: things worth stealing (Models/props_loot).
Pivot bottom centre, front -Y; family_photo hangs on a wall like painting_small (pivot at the centre of its back).
Run: python3 loot3.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build, mat=None): o = obj(name, build, mat or MP); ITEMS.append((name, o, "props_loot")); return o
def child(parent, name, build, loc, mat=None, uv01=False):
    o = obj(name, build, mat or MP); o.parent = parent; o.location = loc
    if uv01: planar_uv(o)
    return o
def sphere(bm, c, r, col, scale=(1, 1, 1), seg=10, rings=6):
    res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=r,
                                    matrix=Matrix.Translation(c) @ Matrix.Diagonal((*scale, 1)))
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), col)

# ---- family_photo 0.5 x 0.05 x 0.4: cheap gold frame, picture on `canvas` like painting_small ----
def frame(w, h, col):
    def f(bm):
        t = .045
        B(bm, (-w/2, -.05, h/2 - t), (w/2, 0, h/2), col); B(bm, (-w/2, -.05, -h/2), (w/2, 0, -h/2 + t), col)
        B(bm, (-w/2, -.05, -h/2 + t), (-w/2 + t, 0, h/2 - t), col); B(bm, (w/2 - t, -.05, -h/2 + t), (w/2, 0, h/2 - t), col)
        B(bm, (-w/2 + .01, -.052, h/2 - .012), (w/2 - .01, -.05, h/2 - .006), "brass")            # cheap moulding line
        B(bm, (-w/2 + t, -.01, -h/2 + t), (w/2 - t, 0, h/2 - t), "trim")                          # backing
    return f
fp = item("family_photo", frame(.5, .4, "gold"))
child(fp, "family_photo_canvas", lambda bm: B(bm, (-.205, -.005, -.155), (.205, 0, .155), "trim"), (0, -.03, 0), canvas_mat(), uv01=True)

# ---- cell_phone 0.08 x 0.06 x 0.3: the brick, standing in its charger ----
def cell_phone(bm):
    B(bm, (-.04, -.03, 0), (.04, .03, .04), "black")                                             # charger base
    B(bm, (.02, -.031, .02), (.03, -.03, .03), "red")                                            # charging light
    B(bm, (-.03, -.022, .03), (.03, .015, .24), "black")                                         # the phone
    B(bm, (-.024, -.023, .19), (.024, -.022, .225), "cash")                                      # tiny green LCD
    for r in range(4):
        for c in range(3): B(bm, (-.018 + c*.014 - .005, -.024, .07 + r*.025), (-.018 + c*.014 + .005, -.022, .08 + r*.025), "plastic_grey")
    cyl(bm, (.018, -.004, .27), .005, .06, "Z", "black", 6)                                     # antenna
    cyl(bm, (.018, -.004, .3), .007, .006, "Z", "black", 6)
item("cell_phone", cell_phone)

# ---- fur_coat 0.5 x 0.45 x 1.6: on a coat stand, all one object ----
def fur_coat(bm):
    cyl(bm, (0, 0, .015), .2, .03, "Z", "wood_tv", 12)                                           # stand base
    cyl(bm, (0, 0, .8), .018, 1.55, "Z", "wood_tv", 8)
    for a in (0, 2.1, 4.2): cyl_between(bm, (0, 0, 1.5), (.09*math.cos(a), .09*math.sin(a), 1.58), .01, "wood_tv", 5)
    cyl(bm, (0, 0, 1.585), .03, .03, "Z", "wood_tv", 8)
    rnd = random.Random(4)
    # coat: a flared, shaggy body hung from the hook, with sleeves and a big collar (fur = lumpy jittered surface)
    seg, rows = 16, 9
    rings = []
    for k in range(rows + 1):
        t = k/rows; z = 1.45 - 1.32*t
        rx = .13 + .1*t**.8; ry = .09 + .06*t**.8
        ring = []
        for j in range(seg):
            a = 2*pi*j/seg; j_ = 1 + rnd.uniform(-.1, .12)
            ring.append(bm.verts.new((rx*j_*math.cos(a), ry*j_*math.sin(a), z + rnd.uniform(-.015, .015))))
        rings.append(ring)
    fs = []
    for r0, r1 in zip(rings, rings[1:]):
        for j in range(seg): fs.append(bm.faces.new((r0[j], r0[(j + 1) % seg], r1[(j + 1) % seg], r1[j])))
    fs.append(bm.faces.new(list(reversed(rings[0])))); fs.append(bm.faces.new(rings[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=fs)
    for i, f in enumerate(fs): paint(bm, [f], "door" if (i // seg) % 3 else "door_dark")       # soft banding like pelts
    B(bm, (-.004, -.1, .35), (.004, -.08, 1.38), "door_dark")                                      # front opening line
    for s_ in (-1, 1):
        cyl_between(bm, (s_*.15, 0, 1.4), (s_*.2, -.02, .85), .065, "door", 8)                      # sleeves hanging down
        cyl(bm, (s_*.2, -.02, .83), .07, .05, "Z", "door_dark", 8)                                  # cuffs
    torus(bm, .12, .05, "door_dark", 14, 6, mat=Matrix.Translation((0, 0, 1.44)) @ Matrix.Diagonal((1, .8, 1, 1)))   # shawl collar
item("fur_coat", fur_coat)

# ---- golf_clubs 0.35 x 0.35 x 1.2: in a bag ----
def golf(bm):
    cyl(bm, (0, 0, .45), .13, .9, "Z", "red", 14)                                               # bag
    cyl(bm, (0, 0, .9), .135, .04, "Z", "porcelain", 14); cyl(bm, (0, 0, .03), .135, .06, "Z", "black", 14)
    B(bm, (-.07, -.16, .2), (.07, -.12, .6), "porcelain")                                        # side pocket
    for s in (-1, 1): cyl_between(bm, (s*.1, -.11, .85), (s*.1, -.11, .2), .012, "black", 5)   # strap
    cyl_between(bm, (.1, .08, .05), (.12, .1, .3), .01, "metal_light", 5)                    # stand leg
    rnd = random.Random(2)
    for k in range(9):                                                                           # clubs sticking out
        a = 2*pi*k/9; r = .07*(k % 3)/2 + .02
        x, y = r*math.cos(a), r*math.sin(a); top = rnd.uniform(1.0, 1.12)
        cyl(bm, (x, y, (0.9 + top)/2), .007, top - .9, "Z", "silver", 5)
        if k < 3: sphere(bm, (x, y, top + .03), .045, "oak", (1, 1, .8), 8, 5); cyl(bm, (x, y, top + .07), .03, .035, "Z", "red", 8)   # woods w/ head covers
        else: B(bm, (x - .01, y - .045, top - .02), (x + .012, y + .01, top + .025), "silver")   # irons
item("golf_clubs", golf)

# ---- tape_collection 0.4 x 0.2 x 0.3: a rack of movies, no readable titles ----
def tapes(bm):
    B(bm, (-.2, -.1, 0), (.2, .1, .015), "oak"); B(bm, (-.2, -.1, .285), (.2, .1, .3), "oak")
    for x in (-.2, .185): B(bm, (x, -.1, 0), (x + .015, .1, .3), "oak")
    B(bm, (-.2, .085, 0), (.2, .1, .3), "oak"); B(bm, (-.185, -.1, .145), (.185, .1, .158), "oak")
    rnd = random.Random(9); cols = ["black", "red", "blanket", "porcelain", "hazard", "sign_green", "velvet"]
    for z0 in (.015, .158):
        x = -.183
        while x < .17:
            w = .026; c = rnd.choice(cols); h = .125 if rnd.random() > .15 else .118
            B(bm, (x, -.095, z0), (x + w - .002, .08, z0 + h), c)                              # cassette sleeve spines
            B(bm, (x + .004, -.0955, z0 + .03), (x + w - .006, -.095, z0 + .095), rnd.choice(["porcelain", "black", "gold"]))  # blank label
            x += w
item("tape_collection", tapes)

# ---- baseball_cards 0.3 x 0.2 x 0.06: an open binder of cards ----
def cards(bm):
    for s in (-1, 1):
        B(bm, (min(0, s*.15), -.1, 0), (max(0, s*.15), .1, .008), "blanket")                     # covers
        for r in range(3):
            for c in range(3):
                x0 = s*.007 + (c*.046 if s > 0 else -(c + 1)*.046) + (.003 if s > 0 else -.003)
                x0 = x0 if s > 0 else x0
                xa, xb = (x0, x0 + .042) if s > 0 else (x0 + .0, x0 + .042)
                y0 = -.09 + r*.062
                B(bm, (xa, y0, .012), (xb, y0 + .058, .014), "porcelain")                            # card border
                B(bm, (xa + .004, y0 + .014, .014), (xb - .004, y0 + .054, .0145), random.Random(r*7 + c + s).choice(["blanket", "red", "sign_green", "hazard", "sky" if False else "fabric_teal"]))   # photo area
                B(bm, (xa + .01, y0 + .022, .0145), (xb - .01, y0 + .045, .015), "skin")            # a blocky player, no face
    B(bm, (-.008, -.1, 0), (.008, .1, .02), "black")                                                # spine
    for y in (-.06, 0, .06): cyl(bm, (0, y, .03), .012, .02, "Y", "metal_light", 8)                 # rings
    B(bm, (-.15, -.1, .008), (.15, .1, .012), "porcelain")                                           # sleeve pages
item("baseball_cards", cards)

# ---- wine_rack 0.6 x 0.3 x 0.6: full ----
def wine(bm):
    for x in (-.29, .29): B(bm, (x - .01, -.15, 0), (x + .01, .15, .6), "oak")
    for z in (0, .59): B(bm, (-.3, -.15, z), (.3, .15, z + .01), "oak")
    for k in range(5):
        x = -.24 + k*.12
        for j in range(4):
            z = .08 + j*.14
            cyl(bm, (x, .02, z), .036, .24, "Y", random.Random(k*4 + j).choice(["leaf_dark", "velvet", "car_maroon"]), 10)
            cyl(bm, (x, -.12, z), .013, .04, "Y", "leaf_dark", 8); cyl(bm, (x, -.143, z), .015, .01, "Y", "gold", 8)  # neck, foil
    for z in (.15, .29, .43): B(bm, (-.28, -.15, z - .005), (.28, -.13, z + .005), "oak")
item("wine_rack", wine)

# ---- telescope 0.6 x 0.6 x 1.4: on a tripod ----
def scope(bm):
    hub = (0, 0, .95)
    for k in range(3):
        a = 2*pi*k/3 - pi/2
        cyl_between(bm, (.28*math.cos(a), .28*math.sin(a), 0), hub, .015, "oak", 6)
    cyl(bm, (0, 0, .9), .08, .01, "Z", "oak", 8)                                                     # accessory tray
    cyl(bm, (0, 0, 1.0), .03, .1, "Z", "black", 8)
    m = Matrix.Translation((0, 0, 1.12)) @ Matrix.Rotation(math.radians(-55), 4, "X")
    cyl(bm, (0, 0, 0), .07, .5, "Y", "porcelain", 14, extra=m)                                      # tube pointing up and forward
    cyl(bm, (0, -.25, 0), .08, .06, "Y", "black", 14, extra=m)                                       # dew shield
    cyl(bm, (0, .25, 0), .03, .06, "Y", "black", 10, extra=m)                                       # focuser
item("telescope", scope)

# ---- accordion 0.45 x 0.25 x 0.4 ----
def accordion(bm):
    B(bm, (-.21, -.1, 0), (-.14, .1, .4), "red")                                                    # treble end
    B(bm, (.14, -.1, 0), (.21, .1, .4), "red")                                                      # bass end
    for k in range(10):                                                                                # bellows folds
        x = -.14 + k*.028
        B(bm, (x, -.11 if k % 2 else -.095, .01), (x + .028, .11 if k % 2 else .095, .39), "porcelain" if k % 2 else "black")
    for r in range(12):                                                                                # piano keys on the treble side
        z = .03 + r*.03; B(bm, (-.22, -.08, z), (-.21, .02, z + .026), "porcelain")
        if r % 7 not in (2, 6): B(bm, (-.225, -.08, z + .02), (-.22, -.02, z + .034), "black")
    for r in range(5):
        for c in range(3): cyl(bm, (.215, -.06 + c*.04, .08 + r*.06), .008, .012, "X", "porcelain", 6)   # bass buttons
    B(bm, (-.2, -.105, .3), (-.16, -.1, .36), "gold"); B(bm, (.16, -.105, .3), (.2, -.1, .36), "gold")   # grille badges
    cyl_between(bm, (.19, .1, .05), (.19, .12, .35), .01, "glove", 4)                               # strap
item("accordion", accordion)

# ---- porcelain_cat 0.2 x 0.2 x 0.35: ugly, worth a fortune ----
def cat(bm):
    cyl(bm, (0, 0, .015), .095, .03, "Z", "gold", 14)                                                # gilt plinth
    sphere(bm, (0, .01, .12), .085, "porcelain", (1, 1, 1.2), 12, 8)                                  # sitting body
    sphere(bm, (0, -.02, .25), .065, "porcelain", (1.1, 1, 1), 12, 8)                                # head
    for s in (-1, 1):
        cyl(bm, (s*.04, -.02, .315), .022, .05, "Z", "porcelain", 4, r2=.001)                         # ears
        sphere(bm, (s*.025, -.075, .26), .018, "sign_green", (1, .6, 1), 8, 5)                        # big green glass eyes
        sphere(bm, (s*.025, -.084, .26), .007, "black", (1, 1, 1.6), 6, 4)
        B(bm, (s*.03 - .002, -.078, .23), (s*.075, -.076, .233), "gold")                              # gold whiskers
    sphere(bm, (0, -.083, .238), .01, "insulation", seg=6, rings=4)                                    # pink nose
    for s in (-1, 1):                                                                                   # painted roses on the body
        sphere(bm, (s*.05, -.06, .12), .02, "flamingo", seg=6, rings=4); sphere(bm, (s*.06, -.05, .08), .016, "leaf", seg=6, rings=4)
    cyl_between(bm, (.07, .06, .04), (.0, .095, .06), .018, "porcelain", 6)                          # tail wrapped round
    B(bm, (-.05, -.085, .17), (.05, -.08, .19), "gold")                                               # gold collar
    sphere(bm, (0, -.088, .17), .012, "gold", seg=6, rings=4)
item("porcelain_cat", cat)

# ---- arcade_cabinet 0.7 x 0.8 x 1.75: made-up game; screen on `screen` ----
def arcade(bm):
    side = [(-.4, 0), (.4, 0), (.4, 1.75), (-.15, 1.75), (-.25, 1.45), (-.1, 1.25), (-.4, 1.0), (-.4, .95)]   # (y, z) side profile, front -Y
    for x0, x1 in ((-.35, -.33), (.33, .35)):
        extrude_profile(bm, side, x0, x1, 'X', "black", lambda i: "black")
        B(bm, (x0 - (.001 if x0 < 0 else -.0), -.3, .3), (x0 + .0 if x0 < 0 else x1 + .001, .2, .9), "blanket") if False else None
    for x0, x1 in ((-.351, -.35), (.35, .351)):                                                      # side art: bold stripes, no words
        B(bm, (x0, -.38, .2), (x1, .35, .35), "storage_orange"); B(bm, (x0, -.38, .38), (x1, .35, .45), "flamingo")
    B(bm, (-.33, -.4, 0), (.33, .4, .02), "black")
    B(bm, (-.33, -.4, .02), (.33, -.38, .95), "black")                                                 # lower front
    B(bm, (-.1, -.41, .55), (.1, -.4, .7), "metal"); B(bm, (-.04, -.415, .6), (-.02, -.41, .64), "hazard"); B(bm, (.02, -.415, .6), (.04, -.41, .64), "hazard")   # coin door
    m = Matrix.Translation((0, -.4, .95)) @ Matrix.Rotation(math.radians(-20), 4, "X")
    B(bm, (-.33, 0, 0), (.33, .3, .05), "blanket", mat=Matrix.Translation((0, -.4, .95)))              # control panel
    for x in (-.18, .12):
        cyl(bm, (x, -.25, 1.04), .008, .06, "Z", "black", 6); sphere(bm, (x, -.25, 1.08), .02, "red", seg=8, rings=5)   # joysticks
        for k in range(3): cyl(bm, (x + .05 + k*.03, -.22, 1.005), .011, .01, "Z", ["hazard", "led_green", "blanket"][k], 8)
    B(bm, (-.33, -.1, 1.25), (.33, .3, 1.45), "black")                                                  # monitor box (behind the screen)
    B(bm, (-.33, -.17, 1.45), (.33, .4, 1.75), "black")                                                 # top
    B(bm, (-.31, -.16, 1.5), (.31, -.15, 1.7), "window_lit")                                            # backlit marquee, picture only
    B(bm, (-.2, -.161, 1.56), (.2, -.16, 1.64), "storage_orange"); sphere(bm, (0, -.163, 1.6), .03, "hazard", (1, .2, 1), 8, 5)
ac = item("arcade_cabinet", arcade)
scr = child(ac, "arcade_cabinet_screen", lambda bm: B(bm, (-.25, -.004, -.17), (.25, 0, .17), "black"), (0, -.18, 1.27), screen_mat(), uv01=True)
scr.rotation_euler.x = math.radians(-28)                                                                # screen tipped back like the real thing

# ---- big_screen_tv 1.3 x 0.6 x 1.3: rear-projection, stands on the floor; screen is a child ----
def big_tv(bm):
    B(bm, (-.65, -.3, 0), (.65, .25, .35), "wood_tv")                                                   # base cabinet with speakers
    for x in (-.45, .45): B(bm, (x - .15, -.305, .05), (x + .15, -.3, .3), "black")                     # speaker grilles
    B(bm, (-.25, -.305, .12), (.25, -.3, .3), "plastic_grey")                                             # control door
    B(bm, (.12, -.31, .2), (.16, -.305, .22), "led_green")
    B(bm, (-.65, -.3, .35), (.65, .0, 1.3), "black")                                                    # screen frame
    poly = [(-.0, .35), (.3, .35), (.12, 1.25), (.0, 1.3)]                                               # sloped back (y, z)
    extrude_profile(bm, poly, -.6, .6, 'X', "black", lambda i: "black")
    B(bm, (-.62, -.305, .38), (.62, -.3, .43), "wood_tv")                                                 # trim strip
item_tv = item("big_screen_tv", big_tv)
child(item_tv, "big_screen_tv_screen", lambda bm: B(bm, (-.56, -.004, -.38), (.56, 0, .38), "black"), (0, -.3, .84), screen_mat(), uv01=True)

report_and_export(ITEMS, OUT)
