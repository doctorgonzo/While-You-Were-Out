"""While You Were Out - art brief 2, part 2: street corners and road pieces (props_outside).
Every curb shares the straight `curb` cross-section: 0.2 wide, 0.12 high, road side (-Y on the straight curb)
has the chamfer. Run: python3 road.py <out_dir>"""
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

CURB = [(-.1, 0), (.1, 0), (.1, .12), (-.07, .12), (-.1, .09)]          # (y, z), same as street.py curb; y=-.1 is road side

def sweep(bm, prof, stations, col="concrete", cap_col="concrete"):
    """Loft a closed (y, z) profile through stations: each station is a function (y, z) -> 3D point."""
    rings = [[bm.verts.new(f(y, z)) for y, z in prof] for f in stations]
    n = len(prof); faces = []
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    caps = [bm.faces.new(list(reversed(rings[0]))), bm.faces.new(rings[-1])]
    bmesh.ops.recalc_face_normals(bm, faces=faces + caps)
    paint(bm, faces, col); paint(bm, caps, cap_col)

def curb_arc(R, road_outside, seg):
    """Quarter circle from local +X (angle 0) to local +Y (angle 90 deg), pivot at the circle centre on the road."""
    s = -1 if road_outside else 1                       # road_outside: the chamfer (y=-.1) sits at radius R+.1
    def st(t):
        return lambda y, z: (math.cos(t)*(R + s*y), math.sin(t)*(R + s*y), z)
    def build(bm):
        sweep(bm, CURB, [st(pi/2*k/seg) for k in range(seg + 1)])
        n = max(1, round(pi/2*R))                       # joint lines about every metre, like the straight curb
        for k in range(1, n):
            t = pi/2*k/n
            m = Matrix.Translation((math.cos(t)*R, math.sin(t)*R, 0)) @ Matrix.Rotation(t, 4, "Z")
            B(bm, (-.1, -.0025, .0), (.1, .0025, .1205), "slab", mat=m)
    return build
item("curb_corner_tight", curb_arc(2.0, True, 16))
item("curb_corner_wide", curb_arc(10.0, False, 40))

# ---- curb_driveway 3 x 0.2: full curb at both ends, dips to 0.02 in the middle ----
def driveway(bm):
    def hgt(x):
        a = abs(x)
        if a >= 1.5 - 1e-6: return 1.0
        if a <= 1.0: return .02/.12
        t = (a - 1.0)/.5; t = t*t*(3 - 2*t)
        return .02/.12 + (1 - .02/.12)*t
    xs = [-1.5 + k*.1 for k in range(31)]
    sweep(bm, CURB, [(lambda x: (lambda y, z: (x, y, z*hgt(x))))(x) for x in xs])
    for x in (-1.0, 1.0): B(bm, (x - .0025, -.1, 0), (x + .0025, .1, .0205), "slab")
item("curb_driveway", driveway)

# ---- storm_drain 1 x 0.4 x 0.12: replaces one curb; dark slot in the curb face, grate in the road ----
def storm_drain(bm):
    # curb body with a slot cut in the road face: build as pieces
    sweep(bm, CURB, [(lambda x: (lambda y, z: (x, y, z)))(x) for x in (-.5, -.35)])
    sweep(bm, CURB, [(lambda x: (lambda y, z: (x, y, z)))(x) for x in (.35, .5)])
    top = [(-.1, .07), (.1, .07), (.1, .12), (-.07, .12), (-.1, .09)]
    sweep(bm, top, [(lambda x: (lambda y, z: (x, y, z)))(x) for x in (-.35, .35)])        # lintel over the slot
    B(bm, (-.35, -.06, 0), (.35, .1, .07), "black")                                       # dark opening
    B(bm, (-.35, -.1, 0), (.35, -.06, .01), "concrete")                                   # lip
    B(bm, (-.45, -.3, 0), (.45, -.1, .005), "metal")                                  # grate frame in the road
    for k in range(9): B(bm, (-.4 + k*.1 - .01, -.28, .005), (-.4 + k*.1 + .01, -.12, .009), "black")   # slots
    B(bm, (-.5, -.1, .0), (-.495, .1, .12), "slab")
item("storm_drain", storm_drain)

# ---- manhole 0.7 x 0.7 x 0.02 ----
def manhole(bm):
    cyl(bm, (0, 0, .006), .35, .012, "Z", "metal", 24)
    cyl(bm, (0, 0, .012), .32, .008, "Z", "metal", 24)
    for k in range(-3, 4):                                    # raised grip bars across the lid
        w = math.sqrt(max(0, .28**2 - (k*.08)**2))
        B(bm, (-w, k*.08 - .012, .016), (w, k*.08 + .012, .02), "metal_light")
    cyl(bm, (.2, 0, .017), .02, .006, "Z", "black", 8)                                    # pry hole
item("manhole", manhole)

# ---- crosswalk_stripe 0.45 x 2.5 x 0.01: one worn white stripe ----
def stripe(bm):
    """Top faces only for the worn cells (holes show the road); straight walls round the outside edge."""
    rnd = random.Random(7); cw, ch = .05, .05; nx, ny = 9, 50; H = .01
    tops = []
    for i in range(nx):
        for j in range(ny):
            edge = i in (0, nx - 1) or j in (0, ny - 1)
            wheel = 12 <= j <= 18 or 31 <= j <= 37                 # tyre tracks wear it more
            p = .28 if (edge and wheel) else (.16 if wheel else (.07 if edge else .015))
            if (i, j) in ((0, 0), (nx - 1, ny - 1)) or rnd.random() >= p:
                x0 = -.225 + i*cw; y0 = -1.25 + j*ch
                v = [bm.verts.new(c) for c in ((x0, y0, H), (x0 + cw, y0, H), (x0 + cw, y0 + ch, H), (x0, y0 + ch, H))]
                tops.append(bm.faces.new(v))
    sides = []
    for (x0, y0), (x1, y1) in (((-.225, -1.25), (.225, -1.25)), ((.225, -1.25), (.225, 1.25)), ((.225, 1.25), (-.225, 1.25)), ((-.225, 1.25), (-.225, -1.25))):
        sides.append(bm.faces.new([bm.verts.new(c) for c in ((x0, y0, 0), (x1, y1, 0), (x1, y1, H), (x0, y0, H))]))
    paint(bm, tops + sides, "porcelain")
item("crosswalk_stripe", stripe)

# ---- guard_rail 2 x 0.2 x 0.75: repeats end to end with no gaps ----
def guard_rail(bm):
    for x in (-.5, .5):
        B(bm, (x - .05, .0, 0), (x + .05, .1, .75), "fence_wood")                        # wooden posts
        B(bm, (x - .04, -.05, .45), (x + .04, .0, .65), "fence_wood")                    # block-outs
    prof = [(-.1, .45), (-.07, .5), (-.1, .55), (-.07, .6), (-.1, .65), (-.05, .65), (-.05, .45)]   # W-beam
    sweep(bm, [(y, z) for y, z in prof], [(lambda x: (lambda y, z: (x, y, z)))(x) for x in (-1.0, 1.0)], "metal_light", "metal")
    for x in (-.5, .5):
        for z in (.5, .6): cyl(bm, (x, -.097, z), .012, .006, "Y", "metal", 6)               # bolts
item("guard_rail", guard_rail)

# ---- road_closed 1.8 x 0.6 x 1.3: striped sawhorse barricade, no words ----
def road_closed(bm):
    for sx in (-.75, .75):
        for sy in (-1, 1): cyl_between(bm, (sx, sy*.27, 0), (sx, sy*.04, 1.25), .03, "porcelain", 6)   # A-frame legs
        B(bm, (sx - .03, -.2, .35), (sx + .03, .2, .4), "porcelain")                                 # cross brace
    for zc in (1.15, .75):
        for side in (-1, 1):
            y0 = side*.06
            n = 12; L = 1.8/n
            for k in range(n):                                                         # diagonal stripes as slanted segments
                x0 = -.9 + k*L
                col = "red" if k % 2 == 0 else "porcelain"
                pts = [(x0, zc - .1), (x0 + L, zc - .1), (x0 + L + .06, zc + .1), (x0 + .06, zc + .1)]
                pts = [(min(max(x, -.9), .9), z) for x, z in pts]
                vs = [bm.verts.new((x, y0 + (side*.015 if i else 0), z)) for x, z in pts for i in (0, 1)]
                a = [vs[0], vs[2], vs[4], vs[6]]; b = [vs[1], vs[3], vs[5], vs[7]]
                fs = [bm.faces.new(a), bm.faces.new(list(reversed(b)))]
                for i in range(4):
                    j = (i + 1) % 4; fs.append(bm.faces.new((a[i], b[i], b[j], a[j])))
                bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, col)
    cyl(bm, (.0, -.075, 1.3 - .03), .03, .03, "Y", "sodium", 8)                         # little warning lamp on top
    B(bm, (-.02, -.075, 1.2), (.02, -.06, 1.27), "black")
item("road_closed", road_closed)

bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:18s} tris={sum(tris(o) for o in objs):5d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} max={hi}")
    export(d, name, objs)
