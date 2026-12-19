"""While You Were Out - fences (brief 3, part 1). Each panel 1 wide, pivot bottom center, repeats with no gaps.
Front toward -Y (= Unity +Z).  Run: python3 fences.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def child(parent, name, build, loc):
    o = obj(name, build, MP); o.parent = parent; o.location = loc; return o

def board(bm, x0, x1, top, y0=-.01, y1=.01, col="fence_wood"):
    """Dog-eared fence board, like fence_panel."""
    outline = [(x0, 0), (x1, 0), (x1, top - .03), (x1 - .025, top), (x0 + .025, top), (x0, top - .03)][::-1]
    slab_xz(bm, outline, [], y0, y1, col, col, col)

# ---- fence_gate 1 x 0.1 x 1.25: matches fence_panel; the gate is fence_gate_door, pivot on the hinge side ----
def gate_frame(bm):
    for x in (-.5, .45): B(bm, (x, -.05, 0), (x + .05, .05, 1.25), "bark")              # gate posts, inside the tile
    B(bm, (.435, -.03, .85), (.45, -.01, .95), "metal")                                   # latch keeper
def gate_door(bm):                                                                         # local x 0 = hinge line
    n = 8; w = .89/n
    for i in range(n):
        x0 = .005 + i*w + .003; board(bm, x0, x0 + w - .006, 1.2)
    for z in (.2, .95): B(bm, (.01, .01, z), (.885, .045, z + .09), "bark")               # rails on the back
    seg_box(bm, (.06, .028, .29), (.83, .028, .95), .07, .034, "bark")                    # Z brace
    for z in (.22, .97): B(bm, (-.01, .045, z), (.12, .05, z + .05), "metal")             # strap hinges
    B(bm, (.83, -.035, .88), (.87, -.01, .92), "metal")                                   # latch
g = obj("fence_gate", gate_frame, MP)
child(g, "fence_gate_door", gate_door, (-.445, 0, .03))
ITEMS.append(("fence_gate", g))

# ---- chain link 1 x 0.05 x 1.4: real gaps (diamond wire mesh) ----
def chain_panel(bm):
    H = 1.4
    cyl(bm, (0, 0, H - .02), .02, 1.0, "X", "metal_light", 8)                             # top rail
    cyl(bm, (0, 0, .05), .005, 1.0, "X", "metal_light", 4)                                # bottom tension wire
    s = .1                                                                                 # diamond mesh, clipped to the tile
    for k in range(-20, 22):
        for sign in (1, -1):
            # line x = x0 + sign*(z - .05), between z .05 and H - .04, clipped to |x| <= .5
            pts = []
            for z in (.05, H - .04):
                x = k*s + sign*(z - .05)
                pts.append((x, z))
            (xa, za), (xb, zb) = pts
            def clip(xa, za, xb, zb):
                for lim in (-.5, .5):
                    for (px, pz), (qx, qz) in (((xa, za), (xb, zb)),):
                        pass
                ta, tb = 0.0, 1.0; dx, dz = xb - xa, zb - za
                for p, q in ((-dx, xa + .5), (dx, .5 - xa)):
                    if p == 0:
                        if q < 0: return None
                        continue
                    r = q/p
                    if p < 0: ta = max(ta, r)
                    else: tb = min(tb, r)
                if ta >= tb: return None
                return (xa + dx*ta, za + dz*ta), (xa + dx*tb, za + dz*tb)
            c = clip(xa, za, xb, zb)
            if c and (Vector(c[1]) - Vector(c[0])).length > .02:
                (x0, z0), (x1, z1) = c
                seg_box(bm, (x0, 0, z0), (x1, 0, z1), .004, .004, "metal_light")
def chain_post(bm):
    cyl(bm, (0, 0, .7), .025, 1.4, "Z", "metal_light", 8)
    cyl(bm, (0, 0, 1.41), .03, .03, "Z", "metal", 8)                                      # cap
ITEMS.append(("fence_chain_panel", obj("fence_chain_panel", chain_panel, MP)))
ITEMS.append(("fence_chain_post", obj("fence_chain_post", chain_post, MP)))

# ---- white picket 1 x 0.06 x 0.9 ----
def picket_panel(bm):
    n = 9; w = 1/n
    for i in range(n):
        x0 = -.5 + i*w + .022; x1 = x0 + w - .044; xm = (x0 + x1)/2
        outline = [(x0, 0.03), (x1, 0.03), (x1, .8), (xm, .9), (x0, .8)][::-1]
        slab_xz(bm, outline, [], -.03, -.01, "porcelain", "porcelain", "porcelain")
    for z in (.2, .62): B(bm, (-.5, -.01, z), (.5, .03, z + .07), "porcelain")            # rails behind
def picket_post(bm):
    B(bm, (-.04, -.04, 0), (.04, .04, .85), "porcelain")
    cyl(bm, (0, 0, .875), .055, .05, "Z", "porcelain", 4, r2=.0, extra=Matrix.Rotation(pi/4, 4, "Z"))
ITEMS.append(("fence_picket_panel", obj("fence_picket_panel", picket_panel, MP)))
ITEMS.append(("fence_picket_post", obj("fence_picket_post", picket_post, MP)))

# ---- hedge 1 x 0.6 x 1.5: blocks the view, flat ends so neighbours join without a seam ----
def hedge(bm):
    """A lumpy leaf mass. The bumps are periodic in x (period 1), so the two ends of a tile match exactly
    and hedges laid side by side join with no seam."""
    rnd = random.Random(6)
    res = bmesh.ops.create_cube(bm, size=1.0)
    cube = res["verts"]
    for v in cube: v.co = Vector((v.co.x*1.0, v.co.y*.5, v.co.z*1.36 + .68))            # 1 x 0.5 x 1.36 core
    bmesh.ops.subdivide_edges(bm, edges=list({e for v in cube for e in v.link_edges}), cuts=7, use_grid_fill=True)
    tau = 2*pi
    def bump(x, z, ph):
        return 1.6*(.035*math.sin(tau*2*x + ph) * math.cos(z*9 + ph*.7) + .03*math.sin(tau*3*x + 1.3 + ph)*math.sin(z*14 + ph)
                + .02*math.cos(tau*5*x + ph*2)*math.cos(z*21))
    for v in bm.verts:
        x, y, z = v.co
        if abs(y) > .249:                                             # front / back faces bulge out
            v.co.y = math.copysign(.25 + .05 + bump(x, z, 0 if y < 0 else 2.1), y)
        if z > 1.359:                                                 # top: rounded and lumpy
            v.co.z = 1.36 + .06 + bump(x, y*3, 4.2)*1.4 - .1*(abs(y)/.25)**2
        if abs(y) > .249 and z > 1.3:
            v.co.y *= .93
        if z < .001: v.co.z = 0
    for f in bm.faces:                                                 # one green for the sides, a lighter one on top
        c = f.calc_center_median()
        paint(bm, [f], "leaf" if c.z > 1.36 else "leaf_dark")
    for v in bm.verts:                                                 # keep inside the 1 x 0.6 x 1.5 tile
        v.co.x = max(-.5, min(.5, v.co.x)); v.co.y = max(-.3, min(.3, v.co.y)); v.co.z = max(0, min(1.5, v.co.z))
ITEMS.append(("hedge", obj("hedge", hedge, MP)))

# ---------------- export ----------------
bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:20s} tris={sum(tris(o) for o in objs):4d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} max={hi} parts={[o.name for o in objs]}")
    export(d, name, objs)
