"""Characters v4: smooth sculpted caricature bodies (metaball volumes blended into one clean mesh, then reduced),
PS2-era look, on exactly the same rig/joints as burglar.fbx, coloured from the character palette (every skin is a
palette PNG; same cell layout as the blocky set plus eye_white, brow, ear).
Run: python3 charmeta.py <dir with current burglar.fbx> <out_dir>"""
import sys, os, math
HERE = "/home/claude/scripts"; sys.path.insert(0, HERE)
SRC, OUT = sys.argv[-2], sys.argv[-1]
import bpy, bmesh
from mathutils import Vector, Matrix
# reuse the node skeleton, palette cells, skins and small helpers from characters_v3
_s = open(f"{HERE}/characters_v3.py").read()
G = {"__name__": "v3", "__file__": f"{HERE}/characters_v3.py"}
sys.argv = [sys.argv[0], SRC, OUT]
exec(_s[:_s.index("# ---- shapes:")], G)
P, IDX, CELLS, cell_uv, D, SK = G["P"], G["IDX"], G["CELLS"], G["cell_uv"], f"{OUT}/characters", f"{OUT}/characters/skins"
_u = _s.index("def uvpaint"); exec(_s[_u:_s.index("def build_body")], G); uvpaint, box = G["uvpaint"], G["box"]
K = 1/0.55                                   # metaball radius -> surface radius (stiffness 2, threshold 0.6)

def volumes(female):
    """(centre, (sx, sy, sz) surface half-sizes, label). Limbs are chains of balls."""
    V = []; v = lambda c, s, lab: V.append((Vector(c), s if isinstance(s, tuple) else (s, s, s), lab))
    def chain(a, b, r0, r1, lab, n=None, flat=1.0):
        a, b = Vector(a), Vector(b); n = n or max(3, int((b - a).length/.03))
        for i in range(n + 1):
            t = i/n; r = r0 + (r1 - r0)*t; v(a.lerp(b, t), (r, r*flat, r) if abs((b - a).x) < abs((b - a).z) else (r, r, r*flat), lab)
    pv, sp, ch, nk = P(IDX["pelvis"]), P(IDX["spine"]), P(IDX["chest"]), P(IDX["neck"])
    hb, hc, ht = P(IDX["headb"]), P(IDX["headc"]), P(IDX["headt"])
    if not female:
        v(pv + Vector((0, 0, .03)), (.15, .1, .1), "hips")
        v(sp, (.145, .105, .11), "torso")
        v(ch + Vector((0, 0, -.03)), (.22, .14, .13), "torso")                         # barrel chest
        for s in (-1, 1):
            v(ch + Vector((s*.09, -.06, .01)), (.1, .07, .08), "torso")                # pecs
            v(ch + Vector((s*.1, .02, .1)), (.09, .065, .055), "torso")                # traps
        chain(nk + Vector((0, 0, -.04)), hb, .062, .055, "neck", 4)
        v(hc + Vector((0, .008, .01)), (.078, .088, .085), "head")                     # small head
        v(hb + Vector((0, -.03, .015)), (.064, .055, .045), "head")                    # jutting jaw
        v(hc + Vector((0, -.088, -.02)), (.014, .028, .022), "head")                   # big nose
        for s in (-1, 1): v(hc + Vector((s*.078, .005, -.005)), (.012, .022, .028), "head")   # ears
        arm_r = (.07, .048, .046, .074, .055); hand = (.075, .045, .022); leg = (.07, .045, .046, .04); shoe = (.06, .14, .045)
    else:
        v(pv + Vector((0, 0, .02)), (.17, .11, .1), "hips")
        for s in (-1, 1): v(pv + Vector((s*.09, .01, -.01)), (.09, .09, .09), "hips")
        v(sp, (.11, .085, .1), "torso")                                                 # narrow waist
        v(ch + Vector((0, 0, -.03)), (.15, .1, .12), "torso")
        for s in (-1, 1): v(ch + Vector((s*.05, -.06, -.035)), (.055, .045, .05), "torso")    # bust
        chain(nk + Vector((0, 0, -.04)), hb, .044, .04, "neck", 5)
        v(hc + Vector((0, .008, .008)), (.074, .084, .082), "head")
        v(hb + Vector((0, -.022, .02)), (.052, .045, .04), "head")
        v(hc + Vector((0, -.083, -.02)), (.011, .02, .016), "head")
        v(ht + Vector((0, .03, .05)), (.115, .11, .09), "hair")                        # big '80s hair
        for s in (-1, 1): v(hc + Vector((s*.07, .03, -.02)), (.05, .07, .08), "hair")
        v(hc + Vector((0, .08, -.04)), (.08, .05, .09), "hair")
        arm_r = (.052, .038, .036, .05, .042); hand = (.066, .04, .02); leg = (.074, .042, .04, .034); shoe = (.05, .12, .04)
    for side, s in (("R", -1), ("L", 1)):
        sh, el, wr, pa, tip = (P(IDX[f"{k}_{side}"]) for k in ("sh", "el", "wr", "pa", "tip"))
        cl = P(IDX[f"clav_{side}"])
        chain(cl + Vector((-s*.03, 0, 0)), sh, arm_r[0]*.95, arm_r[0], "arm", 4)                  # clavicle bridge into the shoulder
        v(sh + Vector((-s*.01, 0, .005)), arm_r[0], "arm")                              # shoulder ball
        chain(sh, el, arm_r[0]*.8, arm_r[1], "arm")
        mid = el.lerp(wr, .55)
        chain(el, mid, arm_r[2], arm_r[3], "arm"); chain(mid, wr, arm_r[3], arm_r[4], "cuff")   # Popeye forearm
        v(pa + Vector((s*.01, 0, 0)), hand, "hand"); v(tip, (hand[0]*.7, hand[1]*.9, hand[2]*.9), "hand")
        v(P(IDX[f"th_{side}"]) + Vector((0, -.01, 0)), (.03, .022, .02), "hand")       # thumb
        hip, kn, an = (P(IDX[f"{k}_{side}"]) for k in ("hip", "kn", "an"))
        chain(hip + Vector((0, 0, .03)), kn, leg[0], leg[1], "jeans"); chain(kn, an + Vector((0, 0, .03)), leg[2], leg[3], "jeans")
        v(an + Vector((0, -.06, -.035)), shoe, "shoe")                                   # big shoes
        if female: v(an + Vector((0, .04, -.06)), (.022, .022, .03), "shoe")              # heel
    return V

def build_body(name, female):
    V = volumes(female)
    mb = bpy.data.metaballs.new(name); mb.resolution = .009; mb.threshold = .6
    o = bpy.data.objects.new(name, mb); bpy.context.collection.objects.link(o)
    for c, s, lab in V:
        e = mb.elements.new(type='ELLIPSOID'); e.co = c; m = max(s); e.radius = m*K; e.stiffness = 2
        e.size_x, e.size_y, e.size_z = s[0]/m, s[1]/m, s[2]/m
    for x in bpy.context.view_layer.objects: x.select_set(False)
    bpy.context.view_layer.objects.active = o; o.select_set(True); bpy.ops.object.convert(target='MESH')
    ob = bpy.context.object; ob.name = name
    dm = ob.modifiers.new("dec", 'DECIMATE'); dm.ratio = .5
    bpy.ops.object.modifier_apply(modifier="dec")
    tgt = 4500
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if n > tgt:
        dm = ob.modifiers.new("dec", 'DECIMATE'); dm.ratio = tgt/n; bpy.ops.object.modifier_apply(modifier="dec")
    # colour each face from the nearest volume + height bands
    hc, hb, nk, pv = P(IDX["headc"]), P(IDX["headb"]), P(IDX["neck"]), P(IDX["pelvis"])
    belt_lo, belt_hi = pv.z + .095, pv.z + .145
    MID_X = abs(P(IDX["el_L"]).lerp(P(IDX["wr_L"]), .55).x)
    def label_at(c):
        best = None
        for cc, s, lab in V:
            d = Vector(((c.x - cc.x)/s[0], (c.y - cc.y)/s[1], (c.z - cc.z)/s[2])).length
            if best is None or d < best[0]: best = (d, lab)
        return best[1]
    def cell(c):
        lab = label_at(c)
        if lab == "hair": return "hair"
        if lab == "head":
            if female and (c.z > hc.z + .028 or (abs(c.x) > .055 and c.z > hb.z + .01)): return "hair"   # fringe and sides frame the face
            if abs(c.z - (hc.z + .005)) < .026 and c.y < -.045 and abs(c.x) < .07: return "face"
            if c.z > hc.z + .035 or (c.y > .035 and c.z > hb.z): return "hair"
            return "head"
        if lab == "neck": return "neck" if c.z > nk.z + .01 else "top_trim"
        if lab == "hand": return "hand"
        if belt_lo < c.z < belt_hi and lab in ("hips", "torso", "jeans") and abs(c.x) < .2: return "belt"
        if lab in ("jeans", "hips"): return "pants_trim" if c.z < .16 else "pants"
        if lab == "shoe": return "sole" if c.z < .025 else "shoe"
        if lab in ("cuff", "arm") and abs(c.x) > MID_X and c.z > 1.2: return "cuff"
        if lab == "torso":
            if c.z < belt_lo: return "pants"
            if c.z < belt_hi + .025: return "top_trim"
            return "top"
        return "sleeve"
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.loops.layers.uv.verify()
    # cut the mesh along every colour boundary first, so edges between colours are clean straight lines
    wr_x = abs(P(IDX["wr_L"]).x); mid_x = abs(P(IDX["el_L"]).lerp(P(IDX["wr_L"]), .55).x)
    planes = [((0, 0, z), (0, 0, 1)) for z in (belt_lo, belt_hi, belt_hi + .025, nk.z + .01, hc.z + .035, hc.z + .005 - .026, hc.z + .005 + .026, .16, .025)]
    planes += [((sx*x, 0, 0), (1, 0, 0)) for x in (wr_x, mid_x, .07, .055) for sx in (-1, 1)]
    planes += [((0, 0, hc.z + .028), (0, 0, 1)), ((0, 0, hb.z + .01), (0, 0, 1)), ((0, -.06, 0), (0, 1, 0))]
    planes += [((0, -.045, 0), (0, 1, 0)), ((0, .035, 0), (0, 1, 0))]
    for co, no in planes:
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=co, plane_no=no)
    for f in bm.faces: uvpaint(bm, [f], cell(f.calc_center_median())); f.smooth = True
    # ---- modelled face details ----
    ez = hc.z + .005
    def front_y(x, z, w=.012):
        ys = [v.co.y for v in bm.verts if abs(v.co.x - x) < w and abs(v.co.z - z) < w and v.co.y < 0]
        return min(ys) if ys else -.09
    def ball(c, s, cellname, seg=8):
        res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=5, radius=1, matrix=Matrix.Translation(c) @ Matrix.Diagonal((*s, 1)))
        fs = list({f for vv in res["verts"] for f in vv.link_faces}); uvpaint(bm, fs, cellname)
        for f in fs: f.smooth = True
    for s in (-1, 1):
        ex = s*(.03 if not female else .029); y = front_y(ex, ez)
        ball((ex, y + .006, ez), (.016, .01, .012 if not female else .013), "eye_white")
        ball((ex + s*.003, y - .0035, ez - .001), (.0065, .004, .0075), "eyes", 6)
        by = front_y(ex, ez + .027)
        box(bm, (-.021, -.004, -.005 if not female else -.0025), (.021, .007, .005 if not female else .0025), "brow",
            Matrix.Translation((ex, by - .002, ez + .024)) @ Matrix.Rotation(-s*.28 if not female else s*.12, 4, "Y"))
    my = front_y(0, ez - .06)
    box(bm, (-.022 if not female else -.017, my - .004, ez - .065), (.022 if not female else .017, my + .005, ez - .057), "mouth")
    pz = pv.z + .12; by = front_y(0, pz, .03); box(bm, (-.028, by - .008, pz - .018), (.028, by + .004, pz + .018), "buckle")
    cz = P(IDX["chest"]).z - .07; cy = front_y(-.085, cz, .03)
    box(bm, (-.11, cy - .006, cz - .032), (-.07, cy + .004, cz + .006), "badge")
    bm.to_mesh(ob.data); bm.free()
    m = bpy.data.materials.get("character")
    if not m:
        m = bpy.data.materials.new("character"); m.use_nodes = True
        t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(f"{SK}/male_burglar.png"); t.interpolation = 'Closest'
        m.node_tree.links.new(t.outputs[0], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    ob.data.materials.clear(); ob.data.materials.append(m)
    ob.data.calc_loop_triangles(); print(f"{name}: {len(ob.data.loop_triangles)} tris")
    return ob

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f"{SRC}/burglar.fbx")
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); tool = bpy.data.objects.get("tool")
for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o, do_unlink=True)
for a in bpy.data.actions: a.name = a.name.split("|")[-1]
arm.animation_data.action = None
for p in arm.pose.bones: p.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
from rig import bind, export_rigged
for name, fem, fn in (("burglar", False, "burglar_v4.fbx"), ("character_female", True, "character_female_v4.fbx")):
    ob = build_body(name, fem)
    print("unweighted fixed:", bind(ob, arm))
    export_rigged(f"{D}/{fn}", [arm, ob] + ([tool] if tool else []), anim=True)
    bpy.data.objects.remove(ob, do_unlink=True)
print("takes:", len(bpy.data.actions))
