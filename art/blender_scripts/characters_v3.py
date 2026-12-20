"""Characters v3: back to the smooth, grown-from-a-skeleton body the team liked (Skin modifier + subdivision, smooth
weights), pushed into a caricature, with modelled faces, and coloured from the character palette so every skin is a
palette PNG. Exactly the same rig/joints as burglar.fbx (node positions are untouched; only thickness changes),
so all 19 takes and the `tool` empty carry over.
Run: python3 characters_v3.py <dir with current burglar.fbx> <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
SRC, OUT = sys.argv[-2], sys.argv[-1]; OUT_REAL = OUT
HERE = os.path.dirname(os.path.abspath(__file__))
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix
from mathutils.geometry import intersect_point_line
from PIL import Image

# ---- the original node skeleton (positions identical to the rig) and its feet offset ----
src = open(f"{HERE}/characters.py").read()
sys.argv = [sys.argv[0], "/tmp/_v3_scratch"]
exec(src[:src.index("# ============================ FIRST-PERSON HANDS")])          # builds N, E, SC, skin_mesh, zmin
N0, E0, ZMIN = [tuple(n) for n in N], list(E), zmin
sys.argv = [sys.argv[0], SRC, OUT]; OUT = OUT_REAL
P = lambda i: Vector(N0[i][0]) - Vector((0, 0, ZMIN))                        # node -> rig space
IDX = dict(pelvis=0, spine=1, chest=2, neck=3, headb=4, headc=5, headt=6)
for side, base in (("R", 7), ("L", 18)):
    for k, nm in enumerate(["clav", "sh", "el", "wr", "pa", "tip", "th", "hip", "kn", "an", "toe"]): IDX[f"{nm}_{side}"] = base + k

# ---- character palette: the 20 cells from the blocky set + 3 new ones for faces ----
D = f"{OUT}/characters"; SK = f"{D}/skins"; os.makedirs(SK, exist_ok=True)
CELLS = ["head", "face", "eyes", "mouth", "hair", "neck", "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat", "eye_white", "brow", "ear"]
def cell_uv(c): i = CELLS.index(c); r, q = divmod(i, 8); return ((q + .5)/8, 1 - (r + .5)/8)
bsrc = open(f"{HERE}/blocky2.py").read()
exec(bsrc[bsrc.index("def skin(skin_c"):bsrc.index("def write_palette")])          # MALE / FEMALE dicts (20 skins each)
def write_palette(path, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(cols[c][k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(path)
def dk(h, f=.75): return "".join(f"{int(int(h[i:i + 2], 16)*f):02x}" for i in (0, 2, 4))
for g, table in (("male", MALE), ("female", FEMALE)):
    for n, c in table.items():
        c = dict(c); masked = c["head"] != c["neck"] or c["head"] == c["hair"] and n.startswith("burglar")
        c["eye_white"] = "ece6d6"; c["brow"] = dk(c["hair"], .7) if not n.startswith("burglar") else c["head"]
        c["ear"] = c["head"]
        if not any(k in n for k in ("police", "sergeant", "detective", "mail")): c["badge"] = c["top"]
        write_palette(f"{SK}/{g}_{n}.png", c)

# ---- shapes: same node positions, new thickness (+ a few extra nodes appended at the end) ----
def style(female):
    nodes = [list(n) for n in N0]; edges = list(E0)
    def r(name, rx, ry=None): nodes[IDX[name]][1] = (rx, rx if ry is None else ry)
    def add(co, rad, lab, parent):
        nodes.append([tuple(co), rad if isinstance(rad, tuple) else (rad, rad), lab]); edges.append((parent, len(nodes) - 1)); return len(nodes) - 1
    def split(a, b, t, rad, lab):                                                     # put a node between two (re-route the edge)
        edges.remove((a, b)); c = Vector(nodes[a][0]).lerp(Vector(nodes[b][0]), t)
        nodes.append([tuple(c), rad, lab]); m = len(nodes) - 1; edges.append((a, m)); edges.append((m, b)); return m
    if not female:   # the lanky Frenchman / Russian bodybuilder, pushed
        r("pelvis", .165, .12); r("spine", .175, .13); r("chest", .262, .17); r("neck", .07, .068)
        r("headb", .066, .074); r("headc", .087, .097); r("headt", .066, .074)
        for s in "RL":
            r(f"clav_{s}", .095, .085); r(f"sh_{s}", .086, .08); r(f"el_{s}", .048); r(f"wr_{s}", .05, .047)
            r(f"pa_{s}", .062, .034); r(f"tip_{s}", .052, .028); r(f"th_{s}", .024)
            r(f"hip_{s}", .088); r(f"kn_{s}", .05); r(f"an_{s}", .047); r(f"toe_{s}", .07, .052)
            split(IDX[f"el_{s}"], IDX[f"wr_{s}"], .45, (.073, .068), "arm")          # Popeye forearm
            t = Vector(nodes[IDX[f"toe_{s}"]][0]); add(t + Vector((0, -.08, -.008)), (.062, .04), "shoe", IDX[f"toe_{s}"])   # long shoes
        ch = Vector(nodes[IDX["chest"]][0]); sp = Vector(nodes[IDX["spine"]][0])
        for sx in (-1, 1):
            add(ch + Vector((sx*.11, -.05, .02)), (.115, .085), "torso", IDX["chest"])                     # pecs: barrel chest
            add(ch + Vector((sx*.15, .02, -.06)), (.1, .1), "torso", IDX["chest"])                         # lats
            add(ch + Vector((sx*.09, .01, .11)), (.085, .07), "torso", IDX["chest"])                       # traps up into the neck
        add(sp + Vector((0, -.02, 0)), (.16, .12), "torso", IDX["spine"])
    else:            # tall and wiry, wide hips, big '80s hair
        r("pelvis", .182, .135); r("spine", .13, .1); r("chest", .158, .115); r("neck", .05)
        r("headb", .064, .072); r("headc", .082, .092); r("headt", .062, .07)
        ch = Vector(nodes[IDX["chest"]][0]); pv = Vector(nodes[IDX["pelvis"]][0])
        for sx in (-1, 1):
            add(ch + Vector((sx*.06, -.075, -.02)), (.075, .07), "torso", IDX["chest"])                    # bust
            add(pv + Vector((sx*.1, .01, -.01)), (.11, .11), "hips", IDX["pelvis"])                        # hips
        for s in "RL":
            r(f"clav_{s}", .072, .066); r(f"sh_{s}", .062, .06); r(f"el_{s}", .041); r(f"wr_{s}", .041, .039)
            r(f"pa_{s}", .056, .03); r(f"tip_{s}", .046, .025); r(f"th_{s}", .021)
            r(f"hip_{s}", .094); r(f"kn_{s}", .05); r(f"an_{s}", .04); r(f"toe_{s}", .055, .04)
            split(IDX[f"el_{s}"], IDX[f"wr_{s}"], .45, (.054, .05), "arm")
            a = Vector(nodes[IDX[f"an_{s}"]][0]); add((a.x, a.y + .03, .025 + ZMIN), (.028, .028), "shoe", IDX[f"an_{s}"])   # chunky heel
        hc, ht = Vector(nodes[IDX["headc"]][0]), Vector(nodes[IDX["headt"]][0])
        top = add(ht + Vector((0, .035, .06)), (.135, .125), "hair", IDX["headt"])
        for s in (-1, 1): add(hc + Vector((s*.085, .03, -.02)), (.075, .08), "hair", top)
        add(hc + Vector((0, .085, -.03)), (.085, .07), "hair", top)
        add(hc + Vector((0, .1, -.12)), (.06, .05), "hair", len(nodes) - 1)                               # hair down the back
    return [tuple(n) for n in nodes], edges

def labeler(nodes, edges, female):
    hc = P(IDX["headc"]); hb = P(IDX["headb"]); eye_z = hc.z + .005
    segs = [(Vector(nodes[a][0]) - Vector((0, 0, ZMIN)), Vector(nodes[b][0]) - Vector((0, 0, ZMIN)), nodes[a][2], nodes[b][2]) for a, b in edges]
    belt_lo, belt_hi = P(IDX["pelvis"]).z + .11, P(IDX["pelvis"]).z + .16
    def col(c):
        best = None
        for a, b, la, lb in segs:
            p, t = intersect_point_line(c, a, b); t = max(0, min(1, t)); d = (c - (a + (b - a)*t)).length
            if best is None or d < best[0]: best = (d, la if t < .5 else lb, la, lb, t)
        _, lab, la, lb, t = best
        if lab == "hair": return "hair"
        if lab == "head" or (lab == "neck" and c.z > hb.z - .02):
            if abs(c.z - eye_z) < .028 and c.y < -.05 and abs(c.x) < .075: return "face"     # eye band
            if c.z > hc.z + .035 or (c.y > .03 and c.z > hb.z): return "hair"                # hair / top of the mask
            return "head"
        if lab == "neck": return "neck" if c.z > P(IDX["neck"]).z + .01 else "top_trim"          # collar comes up the neck
        if lab == "hand": return "hand"
        if lab == "cuff": return "cuff" if not (t > .55 and lb == "hand") else "hand"
        if lab == "jeans": return "pants_trim" if c.z < .17 else "pants"
        if lab == "shoe": return "sole" if c.z < .03 else ("shoe" if c.z < .2 else "pants_trim")
        if belt_lo < c.z < belt_hi and lab in ("hips", "torso", "jeans"): return "belt"
        if lab in ("hips", "torso"):
            if c.z < belt_lo: return "pants"
            if c.z < belt_hi: return "belt"
            if c.z < belt_hi + .03: return "top_trim"                                              # hem
            if c.z > P(IDX["neck"]).z - .03 and abs(c.x) < .09: return "top_trim"                  # collar
            return "top"
        if lab == "arm": return "sleeve"
        return "top"
    return col

def uvpaint(bm, faces, cell):
    uv = bm.loops.layers.uv.verify(); u = cell_uv(cell)
    for f in faces:
        f.material_index = 0
        for l in f.loops: l[uv].uv = u

def box(bm, lo, hi, cell, M=None):
    M = M or Matrix.Identity(4)
    res = bmesh.ops.create_cube(bm, size=1, matrix=M @ Matrix.LocRotScale(Vector([(a + b)/2 for a, b in zip(lo, hi)]), None, Vector([b - a for a, b in zip(lo, hi)])))
    fs = list({f for v in res["verts"] for f in v.link_faces}); uvpaint(bm, fs, cell)
    for f in fs: f.smooth = False
    return fs

def build_body(name, female):
    nodes, edges = style(female)
    ob = skin_mesh(name, nodes, edges, 0, subsurf=1)
    col = labeler(nodes, edges, female)
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for v in bm.verts: v.co.z -= ZMIN
    bm.verts.ensure_lookup_table()
    for f in bm.faces:
        uvpaint(bm, [f], col(f.calc_center_median())); f.smooth = True
    # ---- face: modelled features sitting on the head surface ----
    hc = P(IDX["headc"]); ez = hc.z + .005
    def front_y(x, z, w=.012):
        ys = [v.co.y for v in bm.verts if abs(v.co.x - x) < w and abs(v.co.z - z) < w and v.co.y < 0]
        return min(ys) if ys else -.1
    for s in (-1, 1):
        ex = s*.034; y = front_y(ex, ez)
        box(bm, (ex - .013, y - .003, ez - .008), (ex + .013, y + .006, ez + .008), "eye_white")
        box(bm, (ex - .0055 + s*.003, y - .005, ez - .006), (ex + .0055 + s*.003, y - .002, ez + .005), "eyes")     # pupils, a bit wall-eyed
        by = front_y(ex, ez + .03)
        brow = Matrix.Translation((ex, by - .004, ez + .026)) @ Matrix.Rotation(-s*.25 if not female else s*.15, 4, "Y")
        box(bm, (-.024, -.004, -.006 if not female else -.003), (.024, .008, .006 if not female else .003), "brow", brow)     # heavy (or thin) brows
    ny = front_y(0, ez - .03)
    nose = [Vector(p) for p in ((-.016, ny + .004, ez - .005), (.016, ny + .004, ez - .005), (0, ny - (.042 if not female else .026), ez - .045),
                                (-.02, ny + .004, ez - .05), (.02, ny + .004, ez - .05))]
    vs = [bm.verts.new(p) for p in nose]
    fs = [bm.faces.new((vs[0], vs[2], vs[1])), bm.faces.new((vs[0], vs[3], vs[2])), bm.faces.new((vs[1], vs[2], vs[4])), bm.faces.new((vs[3], vs[4], vs[2]))]
    bmesh.ops.recalc_face_normals(bm, faces=fs); uvpaint(bm, fs, "head")
    for f in fs: f.smooth = False
    my = front_y(0, ez - .06)
    box(bm, (-.025, my - .004, ez - .066), (.025, my + .006, ez - .056 if not female else ez - .054), "mouth")
    if not female: box(bm, (-.03, my - .004, ez - .085), (.03, my + .01, ez - .073), "head")                    # jutting chin
    # ---- clothes details: buckle, badge, pocket ----
    pz = P(IDX["pelvis"]).z + .135; by = front_y(0, pz, .03)
    box(bm, (-.03, by - .008, pz - .02), (.03, by + .004, pz + .02), "buckle")
    cz = P(IDX["chest"]).z - .0; cy = front_y(-.08, cz, .03)
    box(bm, (-.105, cy - .006, cz - .035), (-.065, cy + .004, cz + .005), "badge")
    bm.to_mesh(ob.data); bm.free()
    m = bpy.data.materials.get("character")
    if not m:
        m = bpy.data.materials.new("character"); m.use_nodes = True
        t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(f"{SK}/male_burglar.png"); t.interpolation = 'Closest'
        m.node_tree.links.new(t.outputs[0], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    ob.data.materials.clear(); ob.data.materials.append(m)
    ob.data.calc_loop_triangles(); print(f"{name}: {len(ob.data.loop_triangles)} tris")
    return ob

# ---- put them on the real rig ----
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f"{SRC}/burglar.fbx")
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); tool = bpy.data.objects.get("tool")
for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o, do_unlink=True)
for a in bpy.data.actions: a.name = a.name.split("|")[-1]
arm.animation_data.action = None
for p in arm.pose.bones: p.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
chk = [(b.name, round((b.head_local - P(i)).length, 4)) for b, i in ((arm.data.bones["LeftUpperArm"], IDX["sh_L"]), (arm.data.bones["RightLowerLeg"], IDX["kn_R"]))]
print("rig vs nodes (should be ~0):", chk)
from rig import bind, export_rigged
for name, fem, fn in (("burglar", False, "burglar_v3.fbx"), ("character_female", True, "character_female_v3.fbx")):
    ob = build_body(name, fem)
    print("unweighted fixed:", bind(ob, arm))
    export_rigged(f"{D}/{fn}", [arm, ob] + ([tool] if tool else []), anim=True)
    bpy.data.objects.remove(ob, do_unlink=True)
print("takes:", len(bpy.data.actions))
