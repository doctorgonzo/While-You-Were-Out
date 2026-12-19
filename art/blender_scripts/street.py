"""While You Were Out - the rest of the street (only seen from your own lot, so kept simple).
Pivot bottom center, front toward -Y (= Unity +Z).  Run: python3 street.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []

# ================================ houses ================================
def gable(bm, x0, x1, y0, y1, z0, h, ov=.35, col="roof"):
    """Gable roof, ridge along X, with overhangs."""
    yc = (y0 + y1)/2
    prof = [(y0 - ov, z0 - .05), (yc, z0 + h), (y1 + ov, z0 - .05), (y1 + ov, z0 - .15), (yc, z0 + h - .12), (y0 - ov, z0 - .15)]
    extrude_profile(bm, prof, x0 - ov, x1 + ov, 'X', "trim", lambda i: col if i in (0, 1) else "trim")
    # gable end walls (triangles) are filled by the house walls below via 'gable_ends'
def gable_ends(bm, x0, x1, y0, y1, z0, h, col):
    yc = (y0 + y1)/2
    for x in (x0, x1):
        f = bm.faces.new([bm.verts.new((x, y0, z0)), bm.verts.new((x, y1, z0)), bm.verts.new((x, yc, z0 + h))]); paint(bm, [f], col)
    extrude_profile(bm, [(y0, z0), (y1, z0), (yc, z0 + h)], x0, x1, 'X', col, lambda i: col)

def window(hb, wb, x, y, z, w, h, side="-y"):
    """Trim frame on the house mesh, lit pane on the windows mesh. side: which wall it sits on."""
    d = .04
    if side in ("-y", "+y"):
        s = -1 if side == "-y" else 1
        B(hb, (x - w/2 - .06, y, z - h/2 - .06), (x + w/2 + .06, y + s*.02, z + h/2 + .06), "trim")
        B(wb, (x - w/2, y + s*.02, z - h/2), (x + w/2, y + s*d, z + h/2), "window_lit")
        B(hb, (x - .02, y + s*d, z - h/2), (x + .02, y + s*(d + .01), z + h/2), "trim")      # mullion
    else:
        s = -1 if side == "-x" else 1
        B(hb, (x, y - w/2 - .06, z - h/2 - .06), (x + s*.02, y + w/2 + .06, z + h/2 + .06), "trim")
        B(wb, (x + s*.02, y - w/2, z - h/2), (x + s*d, y + w/2, z + h/2), "window_lit")

def make_house(name, build):
    hb = bmesh.new(); wb = bmesh.new(); build(hb, wb)
    def finish(bm, nm):
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        me = bpy.data.meshes.new(nm); bm.to_mesh(me); bm.free(); me.materials.append(MP)
        o = bpy.data.objects.new(nm, me); bpy.context.collection.objects.link(o); return o
    h = finish(hb, name); w = finish(wb, name + "_windows"); w.parent = h
    ITEMS.append((name, h))

def house_01(hb, wb):       # two-story colonial, blue siding
    x0, x1, y0, y1 = -4.5, 4.5, -3.6, 3.6
    B(hb, (x0, y0, 0), (x1, y1, 4.6), "siding_blue")
    for z in (.6, 1.2, 1.8, 2.4, 3.0, 3.6, 4.2):                                             # siding lines
        B(hb, (x0 - .01, y0 - .01, z), (x1 + .01, y0, z + .02), "slab")
    gable_ends(hb, x0, x1, y0, y1, 4.6, 1.4, "siding_blue"); gable(hb, x0, x1, y0, y1, 4.6, 1.4)
    B(hb, (-.55, y0 - .03, 0), (.55, y0, 2.3), "trim"); B(hb, (-.45, y0 - .05, .02), (.45, y0 - .03, 2.15), "curtain")  # door
    B(hb, (-1.2, y0 - 1.4, 0), (1.2, y0, .2), "concrete")                                     # stoop
    for x in (-1.1, 1.1): B(hb, (x - .08, y0 - 1.35, .2), (x + .08, y0 - 1.2, 2.7), "trim")   # porch posts
    B(hb, (-1.3, y0 - 1.45, 2.7), (1.3, y0, 2.85), "trim")
    for x in (-3.4, -2.0, 2.0, 3.4):
        window(hb, wb, x, y0, 1.4, .9, 1.3); window(hb, wb, x, y0, 3.5, .9, 1.2)
    window(hb, wb, 0, y0, 3.5, .7, 1.0)
    for y in (-1.8, 1.8):
        for s, x in ((-1, x0), (1, x1)): window(hb, wb, x, y, 1.4, .9, 1.3, "-x" if s < 0 else "+x"); window(hb, wb, x, y, 3.5, .9, 1.2, "-x" if s < 0 else "+x")
    B(hb, (2.6, -.5, 4.0), (3.2, .5, 6.2), "brick")                                           # chimney
make_house("neighbor_house_01", house_01)

def house_02(hb, wb):       # ranch with attached garage, yellow siding
    x0, x1, y0, y1 = -5.0, 1.8, -3.0, 3.0
    B(hb, (x0, y0, 0), (x1, y1, 2.8), "siding_yellow")
    gable_ends(hb, x0, x1, y0, y1, 2.8, 1.7, "siding_yellow"); gable(hb, x0, x1, y0, y1, 2.8, 1.7)
    gx0, gx1 = 1.8, 4.3                                                                       # garage
    B(hb, (gx0, -3.2, 0), (gx1, 3.0, 2.6), "siding_yellow")
    gable_ends(hb, gx0, gx1, -3.2, 3.0, 2.6, 1.3, "siding_yellow"); gable(hb, gx0, gx1, -3.2, 3.0, 2.6, 1.3, .3)
    B(hb, (2.05, -3.23, 0), (4.05, -3.2, 2.2), "porcelain")                                   # garage door
    for z in (.55, 1.1, 1.65): B(hb, (2.05, -3.25, z), (4.05, -3.23, z + .03), "slab")
    B(hb, (-1.0, y0 - .03, 0), (-.1, y0, 2.15), "door")
    B(hb, (-1.3, y0 - .9, 0), (.2, y0, .15), "concrete")
    for x in (-4.1, -2.6): window(hb, wb, x, y0, 1.5, 1.2, 1.1)
    window(hb, wb, .9, y0, 1.5, .9, 1.1)
    for y in (-1.5, 1.5): window(hb, wb, x0, y, 1.5, 1.0, 1.1, "-x")
    window(hb, wb, gx1, 0, 1.6, .8, .7, "+x")
    B(hb, (2.0, -4.2, 0), (4.1, -3.2, .02), "concrete")                                       # driveway apron
make_house("neighbor_house_02", house_02)

def house_03(hb, wb):       # split-level, green siding
    B(hb, (-4.8, -3.0, 0), (-.3, 3.0, 2.7), "siding_green")                                   # low wing
    gable_ends(hb, -4.8, -.3, -3.0, 3.0, 2.7, 1.5, "siding_green"); gable(hb, -4.8, -.3, -3.0, 3.0, 2.7, 1.5)
    B(hb, (-.3, -3.4, 0), (4.8, 3.4, 4.3), "siding_green")                                    # tall wing
    B(hb, (-.31, -3.41, 0), (4.81, 3.41, 1.4), "brick")                                       # brick lower level
    gable_ends(hb, -.3, 4.8, -3.4, 3.4, 4.3, 1.6, "siding_green"); gable(hb, -.3, 4.8, -3.4, 3.4, 4.3, 1.6)
    B(hb, (-1.9, -3.03, 0), (-1.0, -3.0, 2.1), "rug_teal")                                    # door
    B(hb, (-2.2, -3.9, 0), (-.7, -3.0, .18), "concrete")
    for x in (-4.0, -2.9): window(hb, wb, x, -3.0, 1.5, 1.0, 1.1)
    for x in (.9, 2.4, 3.8): window(hb, wb, x, -3.4, .8, .9, .6); window(hb, wb, x, -3.4, 2.9, .9, 1.1)
    for y in (-1.7, 1.7): window(hb, wb, 4.8, y, 2.9, .9, 1.1, "+x"); window(hb, wb, -4.8, y, 1.5, .9, 1.1, "-x")
make_house("neighbor_house_03", house_03)

# ================================ car_parked 1.8 x 4.4 x 1.4 (early-'90s sedan) ================================
def car(bm):
    prof = [(-2.15, .34), (-2.15, .72), (-1.35, .82), (-.7, 1.36), (.75, 1.38), (1.45, .96), (2.15, .9), (2.15, .34)]
    cols = {0: "car_maroon", 1: "car_maroon", 2: "glass", 3: "car_maroon", 4: "glass", 5: "car_maroon", 6: "car_maroon", 7: "black"}
    extrude_profile(bm, prof, -.84, .84, 'X', "car_maroon", lambda i: cols[i])
    for s in (-1, 1):
        x = s*.845
        a, b = sorted((x, s*.84))
        B(bm, (a, -.62, .9), (b, .02, 1.3), "glass"); B(bm, (a, .1, .9), (b, .7, 1.3), "glass")  # side windows
        B(bm, (a, -2.15, .6), (b, 2.15, .66), "silver")                                         # trim strip
        for y in (-1.38, 1.4):
            cyl(bm, (s*.77, y, .31), .31, .2, "X", "tire", 10); cyl(bm, (s*.875, y, .31), .19, .01, "X", "silver", 8)
    for s in (-1, 1):
        B(bm, (s*.6 - .2, -2.16, .58), (s*.6 + .2, -2.15, .7), "lampshade")                     # headlights
        B(bm, (s*.62 - .18, 2.15, .66), (s*.62 + .18, 2.16, .82), "red")                        # tail lights
    B(bm, (-.4, -2.165, .55), (.4, -2.15, .72), "black")                                        # grille
    B(bm, (-.88, -2.2, .36), (.88, -2.15, .52), "silver"); B(bm, (-.88, 2.15, .36), (.88, 2.2, .52), "silver")  # bumpers
ITEMS.append(("car_parked", obj("car_parked", car, MP)))

# ================================ power_pole 8 high ================================
def pole(bm):
    cyl(bm, (0, 0, 4.0), .14, 8.0, "Z", "bark", 8, r2=.1)
    B(bm, (-1.1, -.06, 7.3), (1.1, .06, 7.45), "bark")                                       # crossbar
    for x in (-.95, -.45, .45, .95):
        cyl(bm, (x, 0, 7.53), .035, .16, "Z", "glass", 6)                                     # insulators
    cyl_between(bm, (-.6, 0, 6.9), (0, 0, 7.3), .03, "bark", 4); cyl_between(bm, (.6, 0, 6.9), (0, 0, 7.3), .03, "bark", 4)  # braces
    cyl(bm, (0, -.32, 6.2), .22, .7, "Z", "metal_light", 10)                                  # transformer can
    B(bm, (-.05, -.15, 6.4), (.05, -.08, 6.5), "metal")
    for z in (2.2, 2.6, 3.0): B(bm, (-.02, -.16, z), (.02, -.12, z + .04), "silver")          # climbing pegs
ITEMS.append(("power_pole", obj("power_pole", pole, MP)))

# ================================ fire_hydrant 0.75 high ================================
def hydrant(bm):
    cyl(bm, (0, 0, .03), .16, .06, "Z", "hazard", 10)
    cyl(bm, (0, 0, .34), .11, .56, "Z", "red", 10, r2=.1)
    cyl(bm, (0, 0, .64), .13, .04, "Z", "red", 10)
    cyl(bm, (0, 0, .69), .1, .07, "Z", "hazard", 10, r2=.06)                                  # bonnet
    cyl(bm, (0, 0, .735), .025, .03, "Z", "hazard", 5)                                        # top nut
    for ang in (0, pi, -pi/2):
        d = Vector((math.cos(ang), math.sin(ang), 0))
        cyl_between(bm, d*.08 + Vector((0, 0, .45)), d*.17 + Vector((0, 0, .45)), .05 if ang == -pi/2 else .035, "red", 8)
        cyl_between(bm, d*.17 + Vector((0, 0, .45)), d*.19 + Vector((0, 0, .45)), .03, "hazard", 5)
ITEMS.append(("fire_hydrant", obj("fire_hydrant", hydrant, MP)))

# ================================ curb 1 x 0.2 x 0.12, repeats ================================
def curb(bm):
    extrude_profile(bm, [(-.1, 0), (.1, 0), (.1, .12), (-.07, .12), (-.1, .09)], -.5, .5, 'X', "concrete", lambda i: "concrete")
    B(bm, (-.5, -.1, .0), (-.495, .1, .12), "slab")                                           # joint line
ITEMS.append(("curb", obj("curb", curb, MP)))

# ================================ export ================================
bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    if name != "curb":
        allv = [v.co for o in objs for v in o.data.vertices]
        cx = (min(v.x for v in allv) + max(v.x for v in allv))/2; cy = (min(v.y for v in allv) + max(v.y for v in allv))/2
        zmin = min(v.z for v in allv)
        for o in objs: o.data.transform(Matrix.Translation((-cx, -cy, -zmin)))
        bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    size = [round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:20s} tris={sum(tris(o) for o in objs):5d} size={size} parts={[o.name for o in objs]}")
    export(d, name, objs)
