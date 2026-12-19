"""While You Were Out - more of the street (brief 3, part 3). Pivot bottom center, front toward -Y.
Run: python3 street2.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build): o = obj(name, build, MP); ITEMS.append((name, o)); return o
def child(parent, name, build, loc):
    o = obj(name, build, MP); o.parent = parent; o.location = loc; return o
def blob(bm, c, r, col, rnd, jit=.15, sub=1, scale=(1, 1, 1)):
    res = bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r, matrix=Matrix.Translation(c) @ Matrix.Diagonal((*scale, 1)))
    for v in res["verts"]: v.co = Vector(c) + (v.co - Vector(c))*rnd.uniform(1 - jit, 1 + jit)
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), col)

# ---- street_sign 2.6 high: pole, two blank green blades as a separate object ----
def sign_pole(bm):
    cyl(bm, (0, 0, 1.225), .03, 2.45, "Z", "metal_light", 8)
    cyl(bm, (0, 0, 2.465), .035, .03, "Z", "metal", 8)
def sign_blades(bm):                                        # crossed blades; local z 0 = bottom blade's centre
    B(bm, (-.45, -.012, -.08), (.45, .012, .08), "sign_green")
    for m in (Matrix.Identity(4), Matrix.Translation((0, 0, .19)) @ Matrix.Rotation(pi/2, 4, "Z")):   # two crossed blades
        if m is not None and m != Matrix.Identity(4): B(bm, (-.45, -.012, -.08), (.45, .012, .08), "sign_green", mat=m)
        for s in (-1, 1):                                                                       # white border on BOTH faces
            B(bm, (-.44, min(s*.012, s*.013), -.07), (.44, max(s*.012, s*.013), .07), "porcelain", mat=m)
            B(bm, (-.43, min(s*.013, s*.014), -.06), (.43, max(s*.013, s*.014), .06), "sign_green", mat=m)
    cyl(bm, (0, 0, .095), .04, .03, "Z", "metal", 8)
p = item("street_sign", sign_pole); child(p, "street_sign_blades", sign_blades, (0, 0, 2.33))

# ---- stop_sign 2.4 high ----
FONT = {"S": ["0111","1000","0110","0001","1110"], "T": ["1111","0110","0110","0110","0110"],
        "O": ["0110","1001","1001","1001","0110"], "P": ["1110","1001","1110","1000","1000"]}
def stop(bm):
    cyl(bm, (0, .02, 1.15), .03, 2.3, "Z", "metal_light", 8)
    rot = Matrix.Rotation(pi/2, 4, "X") @ Matrix.Rotation(pi/8, 4, "Z")      # octagon facing -Y
    cyl(bm, (0, 0, 2.05), .38, .02, "Z", "porcelain", 8, extra=rot)
    cyl(bm, (0, -.006, 2.05), .35, .02, "Z", "red", 8, extra=rot)
    cw, ch = .035, .04; x = -.3
    for L in "STOP":                                                          # white block letters
        for r, row in enumerate(FONT[L]):
            for c, bit in enumerate(row):
                if bit == "1":
                    z1 = 2.15 - r*ch
                    B(bm, (x + c*cw, -.018, z1 - ch), (x + (c + 1)*cw, -.016, z1), "porcelain")
        x += cw*4 + .025
item("stop_sign", stop)

# ---- trees ----
def tree_tall(bm):                                          # tall and thin, ~6.8 m: a poplar
    rnd = random.Random(31)
    cyl(bm, (0, 0, 1.5), .14, 3.0, "Z", "bark", 8, r2=.09)
    for k in range(7):
        z = 2.0 + k*.65; r = .9 - abs(k - 2.5)*.13
        blob(bm, (rnd.uniform(-.1, .1), rnd.uniform(-.1, .1), z), r, "leaf_dark" if k % 2 else "leaf", rnd, .12, 1, (1, 1, 1.25))
    blob(bm, (0, 0, 6.5), .35, "leaf", rnd)
def tree_wide(bm):                                          # wide and low, ~4.8 m: a spreading maple
    rnd = random.Random(44)
    cyl(bm, (0, 0, 1.0), .22, 2.0, "Z", "bark", 8, r2=.16)
    for a in (0.4, 2.2, 3.9, 5.3):
        cyl_between(bm, (0, 0, 1.7), (math.cos(a)*1.4, math.sin(a)*1.4, 2.8), .09, "bark", 6, r2=.05)
    for k in range(9):
        a = k*2*pi/9 + rnd.uniform(-.2, .2); r = rnd.uniform(1.5, 2.2)
        blob(bm, (math.cos(a)*r, math.sin(a)*r, rnd.uniform(3.0, 3.6)), rnd.uniform(1.0, 1.3), "leaf" if k % 2 else "leaf_dark", rnd, .12)
    blob(bm, (0, 0, 3.7), 1.5, "leaf", rnd, .1)
item("tree_02", tree_tall); item("tree_03", tree_wide)

# ---- lawn_flamingo ----
def flamingo(bm):
    rnd = random.Random(3)
    for x in (-.02, .02): cyl(bm, (x, 0, .3), .005, .6, "Z", "metal_light", 4)       # wire legs
    blob(bm, (0, .03, .68), .11, "flamingo", rnd, .02, 1, (1.0, 1.7, .8))             # body
    pts = [(0, -.08, .7), (0, -.12, .8), (0, -.1, .92), (0, -.13, 1.0)]               # S-neck
    for a, b in zip(pts, pts[1:]): cyl_between(bm, a, b, .022, "flamingo", 6)
    blob(bm, (0, -.14, 1.01), .04, "flamingo", rnd, .02)
    cyl_between(bm, (0, -.17, 1.01), (0, -.23, .97), .015, "black", 5, r2=.004)      # beak
    for x in (-.03, .03): B(bm, (x - .004, -.16, 1.02), (x + .004, -.155, 1.03), "black")
    blob(bm, (0, .17, .72), .05, "flamingo", rnd, .05, 1, (.6, 1.4, .6))              # tail
item("lawn_flamingo", flamingo)

# ---- lawn_gnome ----
def gnome(bm):
    rnd = random.Random(5)
    cyl(bm, (0, 0, .02), .11, .04, "Z", "concrete", 10)
    for x in (-.035, .035): B(bm, (x - .025, -.06, .04), (x + .025, .03, .08), "black")   # boots
    cyl(bm, (0, 0, .17), .085, .2, "Z", "blanket", 10, r2=.07)                            # coat
    B(bm, (-.09, -.01, .17), (.09, .01, .19), "black")                                    # belt
    B(bm, (-.015, -.087, .17), (.015, -.07, .19), "gold")
    blob(bm, (0, -.005, .31), .06, "skin", rnd, .03)                                      # face
    blob(bm, (0, -.04, .27), .05, "porcelain", rnd, .1, 1, (1, .7, 1.2))                  # beard
    blob(bm, (0, -.06, .31), .015, "flamingo", rnd, .02)                                  # nose
    cyl(bm, (0, 0, .43), .065, .2, "Z", "red", 10, r2=.0)                                 # pointed hat
    for s in (-1, 1): cyl_between(bm, (s*.07, 0, .25), (s*.09, -.04, .17), .022, "blanket", 6)  # arms
item("lawn_gnome", gnome)

# ---- basketball_hoop: pole, backboard, rim, net (top at 3.0) ----
def hoop(bm):
    B(bm, (-.25, -.25, 0), (.25, .25, .12), "concrete")
    cyl(bm, (0, .3, 1.5), .05, 3.0, "Z", "metal", 8)
    seg_box(bm, (0, .3, 2.6), (0, .02, 2.6), .06, .06, "metal")
    B(bm, (-.55, -.02, 2.2), (.55, .02, 3.0), "porcelain")                                # backboard
    for lo, hi in (((-.18, -.022, 2.35), (.18, -.02, 2.38)), ((-.18, -.022, 2.6), (.18, -.02, 2.63)),
                   ((-.18, -.022, 2.35), (-.15, -.02, 2.63)), ((.15, -.022, 2.35), (.18, -.02, 2.63))):
        B(bm, lo, hi, "red")                                                               # shooting square
    for k in range(12):                                                                    # rim as a ring of segments
        a0, a1 = 2*pi*k/12, 2*pi*(k + 1)/12
        p0 = Vector((math.cos(a0)*.23, -.27 + math.sin(a0)*.23, 2.4)); p1 = Vector((math.cos(a1)*.23, -.27 + math.sin(a1)*.23, 2.4))
        cyl_between(bm, p0, p1, .01, "sunburst", 4)
        q0 = Vector((math.cos(a0)*.15, -.27 + math.sin(a0)*.15, 2.05))
        cyl_between(bm, p0, q0, .004, "porcelain", 3)                                      # net
    seg_box(bm, (0, -.04, 2.4), (0, -.02, 2.4), .08, .03, "sunburst")
item("basketball_hoop", hoop)

# ---------------- export ----------------
bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:18s} tris={sum(tris(o) for o in objs):4d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} parts={[o.name for o in objs]}")
    export(d, name, objs)
