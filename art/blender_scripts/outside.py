"""While You Were Out - outside props.  Run: python3 outside.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
pi = math.pi; random.seed(21)
ITEMS = []
def child(parent, name, build, loc, mat=MP):
    o = obj(name, build, mat); o.parent = parent; o.location = loc; return o

def extrude_yz(bm, prof, x0, x1, side_col, rim_cols):
    """Prism from a (y, z) profile between x0 and x1. rim_cols(i) -> color of segment i."""
    m = len(prof)
    rings = {x: [bm.verts.new((x, y, z)) for y, z in prof] for x in (x0, x1)}
    for i in range(m):
        j = (i + 1) % m
        f = bm.faces.new((rings[x0][i], rings[x0][j], rings[x1][j], rings[x1][i])); paint(bm, [f], rim_cols(i))
    for x in (x0, x1):
        vs = rings[x]
        edges = [bm.edges.get((vs[i], vs[(i+1) % m])) for i in range(m)]
        res = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges, normal=Vector((1, 0, 0)))
        paint(bm, [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)], side_col)

# ================================ VAN 1.8 x 4 x 2.15, front toward -Y (Unity +Z) ================================
W, L = .88, 1.95
CAB_END = -.50                  # partition behind the front seats; the cargo bay runs from here to the back
FLOOR, ROOF, T = .50, 2.11, .04  # cargo floor height, ceiling height, wall thickness
PROF = [(-L, .42), (-L, 1.05), (-1.62, 1.13), (-1.20, 2.03), (-1.02, 2.15), (CAB_END, 2.15), (CAB_END, .42)]
CAB_FLOOR = .55
NOSE = [(-L, .42), (-L, 1.05), (-1.62, 1.13), (-1.62, .42)]
WS_A, WS_B = Vector((-1.62, 1.13)), Vector((-1.20, 2.03))                 # windshield line (y, z)
WS_N = Vector((.906, -.423))*.05                                            # inward normal of the windshield
DOOR_WIN = [(-1.15, 1.22), (-0.62, 1.22), (-0.62, 1.92), (-1.15, 1.92)]
VENT_WIN = [(-1.56, 1.22), (-1.22, 1.22), (-1.22, 1.82), (-1.50, 1.33)]
def yz_slab(bm, outer, holes, x0, x1, face, rim, hole_rim):
    """slab_xz built in (u = -y, z), then turned so it stands in the YZ plane between x0 and x1."""
    before = set(bm.verts)
    slab_xz(bm, [(-y, z) for y, z in outer], [[(-y, z) for y, z in h] for h in holes], x0, x1, face, rim, hole_rim)
    for v in bm.verts:
        if v not in before:
            u, w, z = v.co; v.co = Vector((w, -u, z))
def side_wall(bm, x0, x1):
    outer = [(-1.62, CAB_FLOOR), (CAB_END, CAB_FLOOR), (CAB_END, 2.11), (-1.03, 2.11), (-1.21, 1.99), (-1.62, 1.13)]
    yz_slab(bm, outer, [DOOR_WIN, VENT_WIN], x0, x1, "van_paint", "van_paint", "black")
def van(bm):
    # cab: hollow, so the see-through windshield and front windows show the van_cab interior
    extrude_yz(bm, NOSE, -W, W, "van_paint", lambda i: {0: "van_paint", 1: "van_paint", 2: "black", 3: "slab"}[i])  # engine nose; back = firewall
    box(bm, (-W, -1.62, .42), (W, CAB_END, CAB_FLOOR), {"+z": "black"}, "van_paint")                     # cab floor
    extrude_yz(bm, [(-1.20, 2.03), (-1.02, 2.15), (CAB_END, 2.15), (CAB_END, 2.11), (-1.03, 2.11), (-1.21, 1.99)],
               -W, W, "van_paint", lambda i: "plastic_beige" if i in (3, 4) else "van_paint")            # cab roof
    for s in (-1, 1):                                                                                    # A-pillars
        x0, x1 = sorted((s*W, s*(W - .07)))
        extrude_yz(bm, [WS_A, WS_B, WS_B + WS_N, WS_A + WS_N], x0, x1, "van_paint", lambda i: "van_paint")
        x0, x1 = sorted((s*W, s*(W - .04)))                                                              # side wall with two window openings
        side_wall(bm, x0, x1)
    B(bm, (-W + .04, CAB_END - .04, CAB_FLOOR), (W - .04, CAB_END, 2.11), "plastic_beige")                # partition behind the seats
    B(bm, (-W + .07, -1.62, 1.08), (W - .07, -1.50, 1.13), "black")                                       # cowl under the windshield
    # cargo bay: hollow shell open at the back
    box(bm, (-W, CAB_END, .42), (W, L, FLOOR), {"+z": "metal", "-z": "slab"}, "van_paint")           # floor
    box(bm, (-W, CAB_END, ROOF), (W, L, 2.15), {"-z": "plastic_beige", "+z": "van_paint"}, "van_paint")  # roof
    for s in (-1, 1):                                                                                 # side walls
        x0, x1 = sorted((s*W, s*(W - T)))
        box(bm, (x0, CAB_END, FLOOR), (x1, L, ROOF), {("-x" if s > 0 else "+x"): "plastic_beige"}, "van_paint")
        xi = s*(W - T)                                                                                # wheel-arch boxes inside
        for y in (1.35,):
            a, b = sorted((xi, xi - s*.22))
            box(bm, (a, y - .42, FLOOR), (b, y + .42, .78), {}, "plastic_beige")
        a, b = sorted((xi, xi - s*.02))                                                               # tie-down rail
        box(bm, (a, CAB_END + .1, 1.25), (b, L - .1, 1.29), {}, "metal")
    box(bm, (-W, L - .04, 2.03), (W, L, ROOF), {}, "van_paint")                                     # header over the doors
    for s in (-1, 1):
        x = s*(W + .004)
        B(bm, (min(x, s*.885), -L, .95), (max(x, s*.885), L, 1.10), "door")              # brown stripe
        B(bm, (min(x, s*.885), -L, .86), (max(x, s*.885), L, .90), "door_dark")
        for y in (-1.17, -.58):                                                          # door seams
            B(bm, (min(x, s*.885), y - .008, .45), (max(x, s*.885), y + .008, 2.05), "black")
        B(bm, (min(x, s*.89), -.9, 1.0), (max(x, s*.89), -.80, 1.03), "silver")         # door handle
        for y in (-1.35, 1.35):                                                          # wheel wells
            B(bm, (min(x, s*.885), y - .46, .42), (max(x, s*.885), y + .46, .80), "black")
    B(bm, (-.80, -L - .015, .60), (.80, -L, .95), "black")                               # grille
    for s in (-1, 1):
        B(bm, (s*.62 - .13, -L - .02, .68), (s*.62 + .13, -L - .005, .88), "lampshade")  # headlights
        B(bm, (s*.62 - .13, -L - .02, .62), (s*.62 + .13, -L - .005, .66), "brass")
    B(bm, (-.9, -2.0, .38), (.9, -L, .55), "silver")                                     # front bumper
    B(bm, (-.9, L, .38), (.9, 2.0, .50), "black")                                        # rear bumper (step)
    for s in (-1, 1):
        a, b = sorted((s*(W - .005), s*(W + .004)))
        B(bm, (a, L - .25, 1.30), (b, L - .02, 1.75), "red")                              # tail lights on the corners
        x0, x1 = sorted((s*.88, s*.90))
        B(bm, (x0, -1.64, 1.36), (x1, -1.52, 1.64), "black")                              # mirror, kept inside 1.8
def van_door(side):
    def f(bm):
        x0, x1 = (-.85, 0) if side > 0 else (0, .85)
        B(bm, (x0, 0, 0), (x1, .04, 1.58), "van_paint")
        B(bm, (min(x0, x1) + .08 if side > 0 else .08, .04, .95), (max(x0, x1) - .08 if side < 0 else -.08, .045, 1.45), "glass")
        B(bm, (x0, .04, .50), (x1, .045, .65), "door")
        hx = -.80 if side > 0 else .74
        B(bm, (hx, .04, .80), (hx + .06, .07, .84), "silver")                             # handle at the meeting edge
        for z in (.2, 1.35): B(bm, ((-.02 if side > 0 else -.0), -.01, z), ((.0 if side > 0 else .02), .05, z + .1), "black")
    return f
def wheel(bm):
    cyl(bm, (0, 0, 0), .36, .24, "X", "tire", 10)
    for s in (-1, 1): cyl(bm, (s*.122, 0, 0), .2, .01, "X", "silver", 8)
WZ = .36 * math.cos(pi/10)      # axle height so the tire's flat rests on the ground
v = obj("van", van, MP)
child(v, "van_door_left", van_door(1), (.86, L, .45))     # +X side, hinge on the outer edge
child(v, "van_door_right", van_door(-1), (-.86, L, .45))
for nm, x, y in (("van_wheel_fl", .76, -1.35), ("van_wheel_fr", -.76, -1.35), ("van_wheel_bl", .76, 1.35), ("van_wheel_br", -.76, 1.35)):
    child(v, nm, wheel, (x, y, WZ))
def van_glass(bm):                                                          # see-through windshield and front windows
    a, b = WS_A + WS_N*.5, WS_B + WS_N*.5; t = WS_N.normalized()*.01
    extrude_yz(bm, [a, b, b + t, a + t], -W + .07, W - .07, "glass", lambda i: "glass")
    for s in (-1, 1):
        x0, x1 = sorted((s*(W - .025), s*(W - .015)))
        yz_slab(bm, DOOR_WIN, [], x0, x1, "glass", "glass", "glass")
        yz_slab(bm, VENT_WIN, [], x0, x1, "glass", "glass", "glass")
child(v, "van_glass", van_glass, (0, 0, 0), MG)

# ---- van_cab: dashboard, two seats and the steering wheel. Same origin as the van, so it drops straight in ----
DRV = .42                                                                   # driver sits on the +X side (the van's left)
def van_cab(bm):
    B(bm, (-W + .05, -1.62, .86), (W - .05, -1.40, 1.12), "plastic_grey")                     # dashboard body (footwell below)
    B(bm, (-W + .05, -1.62, .55), (W - .05, -1.58, .86), "black")                             # firewall / kick panel
    for x, w in ((DRV + .08, .05), (DRV - .06, .07)):                                         # gas and brake pedals
        seg_box(bm, (x, -1.50, .60), (x, -1.44, .74), w, .015, "black")
    B(bm, (-W + .05, -1.62, 1.12), (W - .05, -1.32, 1.17), "black")                           # dash top
    B(bm, (DRV - .2, -1.322, 1.0), (DRV + .2, -1.30, 1.15), "black")                           # instrument hood
    for dx in (-.08, .08):
        cyl(bm, (DRV + dx, -1.40 + .085, 1.07), .055, .01, "Y", "porcelain", 12)              # speedo / gauges
        B(bm, (DRV + dx - .004, -1.30 - .006, 1.06), (DRV + dx + .004, -1.30, 1.11), "red")
    B(bm, (-.25, -1.401, .85), (-.02, -1.395, .95), "black")                                    # radio
    B(bm, (-.22, -1.403, .89), (-.05, -1.401, .91), "sodium")
    cyl_between(bm, (DRV, -1.40, 1.0), (DRV, -1.22, 1.17), .025, "black", 8)                  # steering column
    cyl_between(bm, (DRV - .06, -1.3, 1.1), (DRV - .17, -1.26, 1.05), .008, "silver", 4)      # column shifter
    for x in (DRV, -DRV):                                                                     # seats
        B(bm, (x - .23, -.98, .55), (x + .23, -.60, .62), "black")                            # seat base
        B(bm, (x - .22, -.98, .62), (x + .22, -.60, .78), "door")                             # cushion (brown vinyl)
        m = Matrix.Translation((x, -.62, .78)) @ Matrix.Rotation(math.radians(-12), 4, "X")
        B(bm, (-.22, -.09, 0), (.22, .02, .72), "door", mat=m)                                # backrest, leaning back
        B(bm, (-.13, -.07, .74), (.13, .02, .92), "door_dark", mat=m)                         # headrest
    B(bm, (-.14, -.98, .55), (.14, -.62, .75), "plastic_grey")                                # console between seats
    B(bm, (-.06, -1.98 + .6, 2.04), (.06, -1.36, 2.08), "black")                              # rear-view mirror mount
    B(bm, (-.12, -1.40, 1.96), (.12, -1.37, 2.02), "silver")
def steering_wheel(bm):                                                     # local origin = centre of the wheel
    u = Vector((0, -.42, .91)).normalized(); x = Vector((1, 0, 0)); R = .19
    ring = [x*math.cos(2*pi*k/14)*R + u*math.sin(2*pi*k/14)*R for k in range(14)]
    for a, b in zip(ring, ring[1:] + ring[:1]): cyl_between(bm, a, b, .016, "black", 5)
    cyl(bm, (0, 0, 0), .045, .03, "Z", "black", 8, extra=Matrix.Rotation(math.radians(-25), 4, "X"))   # hub
    for k in (0, 7, 10): cyl_between(bm, Vector((0, 0, 0)), ring[k]*.95, .012, "plastic_grey", 4)      # spokes
cab = obj("van_cab", van_cab, MP)
child(cab, "van_steering_wheel", steering_wheel, (DRV, -1.21, 1.18))
ITEMS.append(("van_cab", cab))
ITEMS.append(("van", v))

# ================================ FENCE ================================
def fence_panel(bm):
    n = 10; w = 1/n
    for i in range(n):
        x0 = -.5 + i*w + .004; x1 = x0 + w - .008; t = 1.25
        outline = [(x0, 0), (x1, 0), (x1, t - .03), (x1 - .025, t), (x0 + .025, t), (x0, t - .03)][::-1]
        slab_xz(bm, outline, [], -.01, .01, "fence_wood", "fence_wood", "fence_wood")
    B(bm, (-.5, -.01, 0), (.5, .01, .001), "fence_wood")
    for z in (.22, 1.0): B(bm, (-.5, .01, z), (.5, .045, z + .09), "bark")                # rails on the back
ITEMS.append(("fence_panel", obj("fence_panel", fence_panel, MP)))
def fence_post(bm):
    B(bm, (-.05, -.05, 0), (.05, .05, 1.2), "bark")
    cyl(bm, (0, 0, 1.225), .075, .05, "Z", "bark", 4, r2=.0, extra=Matrix.Rotation(pi/4, 4, "Z"))
ITEMS.append(("fence_post", obj("fence_post", fence_post, MP)))

# ================================ LIGHTS ================================
def streetlight(bm):
    cyl(bm, (0, 0, .15), .2, .3, "Z", "concrete", 8)
    cyl(bm, (0, 0, 2.2), .09, 4.1, "Z", "metal", 8, r2=.055)
    pts = [(0, 0, 4.12), (0, -.15, 4.37), (0, -.45, 4.43), (0, -1.1, 4.38)]
    for a, b in zip(pts, pts[1:]): cyl_between(bm, a, b, .045, "metal", 8)
    B(bm, (-.13, -1.55, 4.33), (.13, -1.05, 4.47), "metal")                               # cobra-head housing
def street_lamp(bm):
    B(bm, (-.11, -.22, -.03), (.11, .22, 0), "sodium")
sl = obj("streetlight", streetlight, MP); child(sl, "streetlight_lamp", street_lamp, (0, -1.30, 4.33))
ITEMS.append(("streetlight", sl))

def porch_light(bm):                                     # hangs on a wall: pivot = center of the back
    B(bm, (-.06, -.02, -.10), (.06, 0, .10), "black")
    B(bm, (-.015, -.09, -.02), (.015, -.02, .01), "black")
    B(bm, (-.07, -.17, .10), (.07, -.03, .12), "black")                                   # cap
    B(bm, (-.06, -.16, -.14), (.06, -.04, -.12), "black")                                 # base
    for x in (-.06, .06):
        for y in (-.16, -.04): B(bm, (x - .006, y - .006, -.12), (x + .006, y + .006, .10), "black")
def porch_lamp(bm):
    B(bm, (-.054, -.054, -.11), (.054, .054, .11), "lampshade")                          # frosted panes
pl = obj("porch_light", porch_light, MP); child(pl, "porch_light_lamp", porch_lamp, (0, -.10, -.01))
ITEMS.append(("porch_light", pl))

def ceiling_light(bm):                                   # pivot = center of the top
    cyl(bm, (0, 0, -.015), .14, .03, "Z", "brass", 16)
def ceiling_lamp(bm):
    cyl(bm, (0, 0, -.045), .12, .09, "Z", "lampshade", 16, r2=.07)
    cyl(bm, (0, 0, -.095), .012, .012, "Z", "brass", 6)
cl = obj("ceiling_light", ceiling_light, MP); child(cl, "ceiling_light_lamp", ceiling_lamp, (0, 0, -.03))
ITEMS.append(("ceiling_light", cl))

# ================================ YARD ================================
def mailbox(bm):
    B(bm, (-.045, -.045, 0), (.045, .045, 1.0), "fence_wood")
    B(bm, (-.12, -.18, 1.0), (.12, .14, 1.03), "fence_wood")
    B(bm, (-.1, -.25, 1.03), (.1, .25, 1.16), "black")
    cyl(bm, (0, 0, 1.16), .1, .5, "Y", "black", 10)
    B(bm, (-.1, -.255, 1.03), (.1, -.25, 1.2), "metal")                                  # door
    B(bm, (.1, .05, 1.12), (.11, .07, 1.32), "red"); B(bm, (.1, .07, 1.25), (.11, .17, 1.32), "red")  # flag
ITEMS.append(("mailbox", obj("mailbox", mailbox, MP)))

def trash_can(bm):
    cyl(bm, (0, 0, .34), .25, .68, "Z", "metal_light", 14, r2=.27)
    for z in (.12, .34, .56): cyl(bm, (0, 0, z), .262 + z*.03, .03, "Z", "metal", 14)
    cyl(bm, (0, 0, .70), .29, .04, "Z", "metal_light", 14)
    cyl(bm, (0, 0, .73), .2, .02, "Z", "metal_light", 14, r2=.12)
    B(bm, (-.08, -.015, .74), (.08, .015, .78), "metal")
    for s in (-1, 1): B(bm, (s*.30 - .015, -.05, .5), (s*.30 + .015, .05, .54), "metal")
ITEMS.append(("trash_can", obj("trash_can", trash_can, MP)))

def blob(bm, c, r, col, sub=1, jitter=.18):
    res = bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r, matrix=Matrix.Translation(c))
    for v in res["verts"]:
        v.co = Vector(c) + (v.co - Vector(c)) * random.uniform(1 - jitter, 1 + jitter)
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), col)
def bush(bm):
    for c, r, col in (((0, 0, .38), .42, "leaf"), ((.32, .05, .3), .3, "leaf_dark"), ((-.3, -.04, .32), .32, "leaf_dark"),
                      ((.05, .22, .5), .3, "leaf"), ((-.05, -.25, .42), .28, "leaf")):
        blob(bm, c, r, col)
    for v in bm.verts:
        if v.co.z < 0: v.co.z = 0
ITEMS.append(("bush", obj("bush", bush, MP)))

def tree(bm):
    cyl(bm, (0, 0, 1.4), .17, 2.8, "Z", "bark", 8, r2=.11)
    for a, l, h in ((0.3, 1.0, 2.3), (2.4, .9, 2.6), (4.2, 1.0, 2.1)):
        cyl_between(bm, (0, 0, h), (math.cos(a)*l, math.sin(a)*l, h + .8), .07, "bark", 6, r2=.04)
    for c, r, col in (((0, 0, 3.6), 1.35, "leaf"), ((.9, .3, 3.1), .95, "leaf_dark"), ((-.8, .5, 3.2), .95, "leaf"),
                      ((.2, -.9, 3.0), .9, "leaf_dark"), ((-.3, -.2, 4.4), .9, "leaf"), ((.5, .7, 4.0), .8, "leaf_dark")):
        blob(bm, c, r, col, 1, .12)
ITEMS.append(("tree", obj("tree", tree, MP)))

# ================================ export ================================
bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    size = [round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:14s} tris={sum(tris(o) for o in objs):4d} size(x,y,z)={size} min={lo} parts={[o.name for o in objs]}")
    export(d, name, objs)
