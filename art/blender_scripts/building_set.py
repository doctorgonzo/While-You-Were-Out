"""While You Were Out - step 2 building set.  Run: python3 building_set.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
random.seed(4)
pieces = {}   # file name -> [objects]

# ---------- wall cap: 1 x 0.24 x 0.05, pivot bottom ----------
cap = obj("wall_cap", lambda bm: box(bm, (-.5,-.12,0), (.5,.12,.05), {}, "trim"), MP)
pieces["wall_cap"] = [cap]

# ---------- flat roof tile: like a floor tile, pivot on the top surface ----------
roof = obj("roof_flat", lambda bm: box(bm, (-.5,-.5,-.2), (.5,.5,0),
           {"+z":"roof", "-z":"ceiling"}, "slab"), MP)
pieces["roof_flat"] = [roof]

# ---------- window wall: opening 0.7 x 1.2, sill at 0.9 (a smashed one is climbable) ----------
WX, WZ0, WZ1 = 0.35, 0.9, 2.1
def window_wall(bm):
    wall_body(bm, -.5, .5, 0, BB)                      # baseboard band only
    slab_xz(bm, [(-.5,BB),(.5,BB),(.5,H),(-.5,H)],
            [[(-WX,WZ0),(-WX,WZ1),(WX,WZ1),(WX,WZ0)]], -T/2, T/2, "paint", "paint", "trim")
    for y in (-T/2 - .03, T/2):                        # sills inside the 0.2 depth? no: keep flush
        pass
def glass(bm):
    box(bm, (-WX, -.01, -(WZ1-WZ0)/2), (WX, .01, (WZ1-WZ0)/2), {}, "glass")
ww = obj("wall_window", window_wall, MP)
gl = obj("glass_window", glass, MG); gl.parent = ww; gl.location = (0, 0, (WZ0+WZ1)/2)
pieces["wall_window"] = [ww, gl]

# broken window: same wall, glass replaced by shards stuck in the frame
def shards(bm):
    hz = (WZ1-WZ0)/2
    def shard(base_a, base_b, tip):
        a, b, t = Vector(base_a), Vector(base_b), Vector(tip)
        vs = []
        for y in (-.01, .01):
            vs.append([bm.verts.new((p.x, y, p.y)) for p in (a, b, t)])
        f1 = bm.faces.new(vs[0]); f2 = bm.faces.new(vs[1][::-1])
        sides = [bm.faces.new((vs[0][i], vs[0][(i+1)%3], vs[1][(i+1)%3], vs[1][i])) for i in range(3)]
        paint(bm, [f1, f2] + sides, "glass")
    # (x, z) in glass-local coords: base on the frame edge, tip pointing inward
    shard((-WX, -hz+.05), (-WX, -hz+.40), (-WX+.22, -hz+.18))
    shard((-WX+.05, -hz), (-WX+.30, -hz), (-WX+.12, -hz+.28))
    shard((.10, -hz), (WX, -hz), (.25, -hz+.20))
    shard((WX, -.10), (WX, .30), (WX-.18, .05))
    shard((-.20, hz), (.15, hz), (-.05, hz-.32))
    shard((WX-.20, hz), (WX, hz), (WX, hz-.25))
    shard((-WX, .20), (-WX, hz), (-WX+.15, hz-.10))
wwb = obj("wall_window_broken", window_wall, MP)
gb = obj("glass_window_broken", shards, MG); gb.parent = wwb; gb.location = (0, 0, (WZ0+WZ1)/2)
pieces["wall_window_broken"] = [wwb, gb]

# ---------- broken plain wall: jagged hole >= 0.7 wide x 1.2 tall ----------
def jagged_rect(x0, x1, z0, z1, step=0.2, jit=0.08):
    pts = []
    def edge(a, b, outward):
        n = max(2, int((b - a).length / step))
        for i in range(n):
            p = a + (b - a) * (i / n)
            pts.append(p + outward * random.uniform(0.0, jit))
    c = [Vector((x0,z0)), Vector((x1,z0)), Vector((x1,z1)), Vector((x0,z1))]
    outs = [Vector((0,-1)), Vector((1,0)), Vector((0,1)), Vector((-1,0))]
    for k in range(4): edge(c[k], c[(k+1)%4], outs[k])
    return [(p.x, p.y) for p in pts][::-1]            # reverse so winding matches outer
HOLE = jagged_rect(-.37, .37, .22, 1.47)             # clear space >= 0.74 x 1.25
def wall_broken(bm):
    wall_body(bm, -.5, .5, 0, BB)
    slab_xz(bm, [(-.5,BB),(.5,BB),(.5,H),(-.5,H)], [HOLE], -T/2, T/2, "paint", "paint", "insulation")
    for x, z in ((-.30, .12), (.24, .13), (.05, .11)):  # rubble on the sill, inside wall depth
        box(bm, (x-.05, -.07, z-.02), (x+.05, .07, z+.05), {}, "paint")
wb = obj("wall_plain_broken", wall_broken, MP)
pieces["wall_plain_broken"] = [wb]

# ---------- forced doorway: door with splintered lock area, splinters on strike jamb ----------
OW, OH, DT = 0.7, 2.1, 0.05
def doorway_broken(bm):
    wall_body(bm, -.5, -OW/2, 0, OH); wall_body(bm, OW/2, .5, 0, OH)
    box(bm, (-.5,-T/2,OH), (.5,T/2,H), {"-z":"trim","-x":"paint","+x":"paint"}, "paint")
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(abs(c.x) - OW/2) < 1e-4 and c.z < OH: paint(bm, [f], "trim")
    for z, dz, dx in ((0.90, .14, .05), (1.02, .10, .07), (1.12, .16, .04)):   # splinters
        box(bm, (OW/2 - dx, -.06, z), (OW/2, .06, z + dz), {}, "splinter")
def door_broken(bm):
    notch = [(OW,0),(OW,.82),(.66,.86),(.61,.93),(.65,.99),(.60,1.06),(.64,1.13),(OW,1.18),(OW,OH)]
    outline = [(0,0)] + notch + [(0,OH)]
    outline = outline[::-1]
    slab_xz(bm, outline, [], -DT/2, DT/2, "door", "door", "door")
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:                                   # splintered edge faces in raw wood
        c = f.calc_center_median()
        if c.x > .58 and .8 < c.z < 1.2 and abs(f.normal.y) < .5: paint(bm, [f], "splinter")
    for y in (-DT/2 - .008, DT/2):                       # panels, kept clear of the notch
        for z0, z1 in ((0.2, 0.78), (1.24, 1.9)):
            box(bm, (0.12, y, z0), (OW-0.14, y+.008, z1), {}, "door_dark")
dwb = obj("doorway_plain_broken", doorway_broken, MP)
drb = obj("door_plain_broken", door_broken, MP); drb.parent = dwb; drb.location = (-OW/2, 0, 0)
pieces["doorway_plain_broken"] = [dwb, drb]

# ---------- straight stairs: 1 x 4 x 3, 15 risers of 0.2, climb toward +Y ----------
def stairs(bm):
    n, rise, run = 15, 0.2, 4/15
    prof = [(-2.0, 0.0)]
    for i in range(n):
        y = -2 + i*run; prof += [(y, (i+1)*rise), (y + run, (i+1)*rise)]
    prof += [(2.0, 0.0)]
    # side faces (x = +-0.5) via triangle fill, treads/risers as quads
    rings = {}
    for x in (-.5, .5):
        rings[x] = [bm.verts.new((x, y, z)) for y, z in prof]
    m = len(prof)
    for i in range(m):
        j = (i + 1) % m
        a, b = prof[i], prof[j]
        f = bm.faces.new((rings[-.5][i], rings[-.5][j], rings[.5][j], rings[.5][i]))
        if j == 0:            col = "slab"      # underside
        elif a[1] == b[1]:    col = "carpet" if i < m - 1 else "paint"
        elif a[0] == b[0]:    col = "trim" if b[1] > a[1] else "paint"
        else:                 col = "paint"
        paint(bm, [f], col)
    for x in (-.5, .5):
        vs = rings[x]
        edges = [bm.edges.get((vs[i], vs[(i+1) % m])) or bm.edges.new((vs[i], vs[(i+1) % m])) for i in range(m)]
        res = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges,
                                      normal=Vector((1, 0, 0)))
        paint(bm, [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)], "paint")
st = obj("stairs_straight", stairs, MP)
pieces["stairs_straight"] = [st]

# ---------- spiral stairs: 2 x 2 x 3, 15 wedge steps, one full turn, 1.1 m handrail ----------
def spiral(bm):
    n, rise, span = 15, 0.2, math.radians(24)
    r0, r1, th = 0.08, 0.95, 0.07
    for k in range(8):                                  # pole (octagonal)
        pass
    pole = bmesh.ops.create_cone(bm, cap_ends=True, segments=8, radius1=r0, radius2=r0, depth=H)
    for v in pole["verts"]: v.co.z += H/2
    paint(bm, [f for f in bm.faces], "metal")
    rail_pts = []
    for i in range(n):
        a_mid = -math.pi/2 + i*span                     # first step faces -Y (the front)
        angs = [a_mid - span/2, a_mid, a_mid + span/2]
        top = (i + 1)*rise; bot = top - th
        def P(a, r, z): return Vector((r*math.cos(a), r*math.sin(a), z))
        outline = [P(angs[0], r0, 0)] + [P(a, r1, 0) for a in angs] + [P(angs[2], r0, 0)]
        vt = [bm.verts.new(p + Vector((0, 0, top))) for p in outline]
        vb = [bm.verts.new(p + Vector((0, 0, bot))) for p in outline]
        fs = [bm.faces.new(vt), bm.faces.new(vb[::-1])]
        paint(bm, fs[:1], "carpet"); paint(bm, fs[1:], "metal")
        for k in range(len(vt)):
            j = (k + 1) % len(vt)
            paint(bm, [bm.faces.new((vt[k], vb[k], vb[j], vt[j]))], "metal")
        # baluster at the outer middle of each step
        if top + 1.1 > H: continue                     # keep the rail inside the 3 m story
        post_base = P(a_mid, r1 - .04, top)
        box(bm, (post_base.x-.015, post_base.y-.015, top), (post_base.x+.015, post_base.y+.015, top+1.1), {}, "metal")
        rail_pts.append(post_base + Vector((0, 0, 1.1)))
    for a, b in zip(rail_pts, rail_pts[1:]):
        seg_box(bm, a, b, .05, .04, "door")             # wooden handrail
sp = obj("stairs_spiral", spiral, MP)
pieces["stairs_spiral"] = [sp]

# ---------- report + export ----------
for name, objs in pieces.items():
    for o in objs: report(o)
    export(OUT, name, objs)

# ---------- preview: everything laid out on a floor ----------
def clone(o, loc, rz=0):
    c = o.copy(); bpy.context.collection.objects.link(c); c.location = loc; c.rotation_euler.z = rz
    for ch in o.children:
        cc = ch.copy(); bpy.context.collection.objects.link(cc); cc.parent = c
        if ch.name.startswith("door"): cc.rotation_euler.z = math.radians(-55)
    return c
for objs in pieces.values():
    for o in objs:
        if o.parent is None: o.location.x += 100   # move originals out of shot
row = [("wall_window", 0), ("wall_window_broken", 1.3), ("wall_plain_broken", 2.6), ("doorway_plain_broken", 3.9)]
for name, x in row: clone(pieces[name][0], (x, 0, 0))
plain = obj("plain_ref", lambda bm: wall_body(bm, -.5, .5, 0, H), MP)
plain.location = (5.2, 0, 0); clone(pieces["wall_cap"][0], (5.2, 0, H))
for x in (5.2,):
    for y in (1.2, 2.2): clone(pieces["roof_flat"][0], (x, y, H))
clone(pieces["stairs_straight"][0], (7.0, 1.2, 0))
clone(pieces["stairs_spiral"][0], (9.0, 0.8, 0))
bpy.ops.mesh.primitive_cylinder_add(radius=0.25, depth=1.8, location=(10.6, -0.6, 0.9))
bpy.ops.mesh.primitive_plane_add(size=40, location=(5, 0, 0))
bpy.ops.object.camera_add(location=(4.8, -9.5, 6.0)); cam = bpy.context.object
cam.rotation_euler = (Vector((5.0, 0.6, 1.2)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
cam.data.lens = 32
sc = bpy.context.scene; sc.camera = cam
bpy.ops.object.light_add(type='SUN', rotation=(0.75, 0.2, 0.5)); bpy.context.object.data.energy = 3
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.55, 0.62, 1)
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 24
sc.render.resolution_x, sc.render.resolution_y = 1600, 900
sc.render.filepath = f"{OUT}/preview.png"; bpy.ops.render.render(write_still=True)
