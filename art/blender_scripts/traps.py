"""While You Were Out - traps.  Run: python3 traps.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []

# ---- pressure plate: 0.7 x 0.7 x 0.02, pivot bottom center; the sinking top is separate ----
# Carpet-colored top with a thin dark seam: a careful burglar spots the seam, a hurried one doesn't.
def plate_base(bm):
    B(bm, (-.35,-.35,0), (.35,.35,.004), "metal")                   # floor plate under everything
    for lo, hi in (((-.35,-.35,.004),(.35,-.33,.02)), ((-.35,.33,.004),(.35,.35,.02)),
                   ((-.35,-.33,.004),(-.33,.33,.02)), ((.33,-.33,.004),(.35,.33,.02))):
        B(bm, lo, hi, "slab")                                       # low rim
def plate_top(bm):
    B(bm, (-.325,-.325,0), (.325,.325,.012), "carpet")
pb = obj("plate_pressure", plate_base, MP)
pt = obj("plate_pressure_top", plate_top, MP); pt.parent = pb; pt.location = (0, 0, .006)
ITEMS.append(("plate_pressure", pb))

# ---- electric floor: a floor tile (top at 0) with live strips as one separate object ----
def efloor(bm):
    box(bm, (-.5,-.5,-.2), (.5,.5,0), {"+z": "metal", "-z": "ceiling"}, "slab")
    for k in range(5):                                              # insulator channels under the strips
        x = -.4 + k*.2
        B(bm, (x-.035,-.47,0), (x+.035,.47,.002), "black")
    B(bm, (-.47,-.47,0), (-.39,-.41,.003), "hazard")                # small hazard corner tags
    B(bm, (.39,.41,0), (.47,.47,.003), "hazard")
def estrips(bm):
    for k in range(5):
        x = -.4 + k*.2
        B(bm, (x-.025,-.46,0), (x+.025,.46,.012), "copper")
    B(bm, (-.43,-.48,0), (.43,-.455,.012), "copper")                # bus bar joining them
ef = obj("floor_electric", efloor, MP)
es = obj("floor_electric_strips", estrips, MP); es.parent = ef; es.location = (0, 0, .002)
ITEMS.append(("floor_electric", ef))

# ---- pit side: 1 x 0.1 x 2.8; pivot top center of the visible face; visible face toward -Y (Unity +Z) ----
def pit_side(bm):
    B(bm, (-.5,0,-2.8), (.5,.1,0), "concrete")
    for z in (-.7, -1.4, -2.1):                                     # formwork seams
        B(bm, (-.5,-.004,z-.015), (.5,0,z+.015), "slab")
    B(bm, (-.5,-.004,-2.8), (.5,0,-2.45), "dirt")                   # grime near the bottom
    B(bm, (-.5,-.004,-.06), (.5,0,0), "slab")                       # lip
ps = obj("pit_side", pit_side, MP)
ITEMS.append(("pit_side", ps))

# ---- pit bottom: tile (top at 0) with spikes up to 0.5 ----
def pit_bottom(bm):
    box(bm, (-.5,-.5,-.2), (.5,.5,0), {"+z": "dirt"}, "concrete")
    import random; random.seed(3)
    for i in range(4):
        for j in range(4):
            x = -.375 + i*.25 + random.uniform(-.03,.03); y = -.375 + j*.25 + random.uniform(-.03,.03)
            h = random.uniform(.40, .50)
            cyl(bm, (x, y, .025), .05, .05, "Z", "concrete", 4)        # base block
            cyl(bm, (x, y, .05 + h/2 - .025), .022, h - .05, "Z", "metal", 4, r2=.002)
pbot = obj("pit_bottom", pit_bottom, MP)
ITEMS.append(("pit_bottom", pbot))

# ---- wires: a thin cable through the tile center, at most 0.02 high ----
R = .006
def staple(bm, p, along):
    a = math.atan2(along[1], along[0]) + pi/2
    m = Matrix.Translation(p) @ Matrix.Rotation(a, 4, "Z")
    B(bm, (-.012,-.003,0), (-.009,.003,.016), "silver", mat=m)
    B(bm, (.009,-.003,0), (.012,.003,.016), "silver", mat=m)
    B(bm, (-.012,-.003,.013), (.012,.003,.016), "silver", mat=m)
def cable(bm, pts):
    for a, b in zip(pts, pts[1:]):
        cyl_between(bm, Vector((a[0], a[1], R)), Vector((b[0], b[1], R)), R, "black", 6)
def wire_straight(bm):
    cable(bm, [(0, -.5), (0, .5)])
    for y in (-.33, 0, .33): staple(bm, (0, y, 0), (0, 1))
def wire_corner(bm):
    rad = .2; pts = [(0, -.5), (0, -rad)]                            # enters at -Y edge, leaves at +X edge
    for k in range(1, 7):
        t = k/6 * pi/2
        pts.append((rad - rad*math.cos(t), -rad + rad*math.sin(t)))
    pts.append((.5, 0))
    cable(bm, pts)
    staple(bm, (0, -.38, 0), (0, 1)); staple(bm, (.38, 0, 0), (1, 0))
ws = obj("wire_straight", wire_straight, MP); ITEMS.append(("wire_straight", ws))
wc = obj("wire_corner", wire_corner, MP); ITEMS.append(("wire_corner", wc))

# ---- export + report ----
bpy.context.view_layer.update()
d = f"{OUT}/props_traps"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:22s} tris={sum(tris(o) for o in objs):4d} min={lo} max={hi} parts={[o.name for o in objs]}")
    export(d, name, objs)
