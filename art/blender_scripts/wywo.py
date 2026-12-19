"""Shared helpers for While You Were Out models (palette, box builder, export)."""
import bpy, bmesh, os, math
import numpy as np
from mathutils import Vector, Matrix

N, PX = 8, 16
# Order matters: new colors are only ever APPENDED so existing UVs stay valid.
PALETTE = {
    "paint":     (0.86, 0.80, 0.68),
    "trim":      (0.95, 0.93, 0.86),
    "carpet":    (0.62, 0.52, 0.42),
    "ceiling":   (0.92, 0.91, 0.88),
    "slab":      (0.55, 0.54, 0.52),
    "post":      (0.80, 0.74, 0.62),
    "door":      (0.55, 0.36, 0.20),
    "door_dark": (0.42, 0.27, 0.15),
    "brass":     (0.80, 0.64, 0.25),
    # --- added for the building set ---
    "glass":      (0.68, 0.84, 0.90),
    "roof":       (0.34, 0.33, 0.33),  # tar-and-gravel
    "insulation": (0.93, 0.60, 0.64),  # pink fiberglass in broken walls
    "splinter":   (0.82, 0.66, 0.44),  # raw wood
    "metal":      (0.30, 0.31, 0.33),
    # --- added for props ---
    "metal_light":  (0.60, 0.62, 0.64),
    "black":        (0.07, 0.07, 0.08),
    "plastic_grey": (0.52, 0.52, 0.53),
    "plastic_beige":(0.82, 0.78, 0.66),
    "red":          (0.80, 0.12, 0.10),
    "led_green":    (0.25, 0.90, 0.35),
    "cash":         (0.55, 0.67, 0.47),
    "gold":         (0.86, 0.68, 0.22),
    "silver":       (0.80, 0.81, 0.82),
    "wood_tv":      (0.40, 0.26, 0.15),
    "oak":          (0.72, 0.54, 0.33),
    "fabric_teal":  (0.28, 0.50, 0.50),
    "fabric_mauve": (0.66, 0.44, 0.52),
    "mauve_dark":   (0.50, 0.32, 0.40),
    "blanket":      (0.40, 0.45, 0.68),
    "lampshade":    (0.96, 0.88, 0.68),
    "brick":        (0.64, 0.27, 0.19),
    "velvet":       (0.50, 0.10, 0.18),
    # --- added for characters ---
    "skin":         (0.85, 0.65, 0.52),
    "sweater":      (0.17, 0.19, 0.25),
    "jeans":        (0.24, 0.30, 0.42),
    "glove":        (0.22, 0.16, 0.12),
    "sneaker":      (0.86, 0.86, 0.83),
    # --- added for traps ---
    "copper":       (0.74, 0.45, 0.22),
    "dirt":         (0.34, 0.27, 0.20),
    "concrete":     (0.62, 0.61, 0.58),
    "hazard":       (0.90, 0.75, 0.15),
    # --- added for the outside ---
    "van_paint":    (0.80, 0.76, 0.64),
    "tire":         (0.11, 0.11, 0.12),
    "sodium":       (1.00, 0.74, 0.38),
    "fence_wood":   (0.56, 0.42, 0.28),
    "leaf":         (0.25, 0.42, 0.18),
    "leaf_dark":    (0.16, 0.30, 0.13),
    "bark":         (0.33, 0.24, 0.16),
    "bin_green":    (0.20, 0.34, 0.23),
    # --- added for kitchen, bathroom, loot, decor and the street ---
    "appliance":    (0.91, 0.87, 0.77),  # almond appliances
    "porcelain":    (0.96, 0.96, 0.94),
    "laminate":     (0.80, 0.74, 0.60),  # countertop
    "car_maroon":   (0.42, 0.11, 0.14),
    "siding_blue":  (0.56, 0.64, 0.72),
    "siding_yellow":(0.86, 0.78, 0.52),
    "siding_green": (0.55, 0.63, 0.50),
    "window_lit":   (1.00, 0.84, 0.50),
    "terracotta":   (0.70, 0.38, 0.24),
    "curtain":      (0.55, 0.24, 0.27),
    "sunburst":     (0.78, 0.36, 0.10),
    "rug_teal":     (0.15, 0.55, 0.55),
    # --- added for brief 3 ---
    "sign_green":   (0.08, 0.40, 0.22),
    "flamingo":     (0.96, 0.45, 0.62),
    # --- added for art brief 3 (last free cell) ---
    "storage_orange": (1.00, 0.42, 0.04),
}
NAMES = list(PALETTE)
T, H, BB = 0.2, 3.0, 0.10

def setup(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(out, exist_ok=True)
    img = np.ones((N*PX, N*PX, 4), np.float32); img[..., :3] = 0.5
    for i, n in enumerate(NAMES):
        r, c = divmod(i, N); img[r*PX:(r+1)*PX, c*PX:(c+1)*PX, :3] = PALETTE[n]
    b = bpy.data.images.new("palette", N*PX, N*PX)
    b.pixels = np.flipud(img).ravel(); b.filepath_raw = f"{out}/palette.png"
    b.file_format = 'PNG'; b.save()
    mats = {}
    for name, alpha in (("palette", 1.0), ("palette_glass", 0.35)):
        m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = b; t.interpolation = 'Closest'
        p = nt.nodes["Principled BSDF"]; p.inputs["Roughness"].default_value = 0.85 if alpha == 1 else 0.1
        p.inputs["Alpha"].default_value = alpha
        nt.links.new(t.outputs["Color"], p.inputs["Base Color"]); mats[name] = m
    return mats

def suv(name):
    i = NAMES.index(name); r, c = divmod(i, N)
    return ((c + 0.5) / N, 1 - (r + 0.5) / N)

def paint(bm, faces, name):
    uv = bm.loops.layers.uv.verify()
    for f in faces:
        for l in f.loops: l[uv].uv = suv(name)

def box(bm, lo, hi, colors=None, default="paint", mat=None):
    colors = colors or {}
    (x0,y0,z0),(x1,y1,z1) = lo, hi
    v = [bm.verts.new((x, y, z)) for x in (x0,x1) for y in (y0,y1) for z in (z0,z1)]
    q = {"-x":(0,1,3,2), "+x":(4,6,7,5), "-y":(0,4,5,1), "+y":(2,3,7,6), "-z":(0,2,6,4), "+z":(1,5,7,3)}
    for side, idx in q.items():
        if colors.get(side) == "skip": continue
        f = bm.faces.new([v[i] for i in idx]); paint(bm, [f], colors.get(side, default))
    if mat is not None:
        for vv in v: vv.co = mat @ vv.co
    return v

def seg_box(bm, a, b, w, h, color):
    """Thin box along segment a->b (rails etc.)."""
    a, b = Vector(a), Vector(b); d = b - a; L = d.length
    q = d.normalized().to_track_quat('X', 'Z')
    m = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()
    return box(bm, (-L/2, -w/2, -h/2), (L/2, w/2, h/2), {}, color, mat=m)

def slab_xz(bm, outer, holes, y0, y1, face, rim, hole_rim):
    """Prism in the XZ plane between y0 and y1. outer/holes are lists of (x,z) loops.
    Front/back filled (holes left open); outer edge colored `rim`, hole edges `hole_rim`."""
    uvl = bm.loops.layers.uv.verify()
    rings = []
    for loop, col in [(outer, rim)] + [(h_, hole_rim) for h_ in holes]:
        fr = [bm.verts.new((x, y0, z)) for x, z in loop]
        bk = [bm.verts.new((x, y1, z)) for x, z in loop]
        n = len(loop)
        for i in range(n):
            j = (i + 1) % n
            f = bm.faces.new((fr[i], fr[j], bk[j], bk[i])); paint(bm, [f], col)
        rings.append((fr, bk))
    for side in (0, 1):
        edges = []
        for ring in rings:
            vs = ring[side]
            for i in range(len(vs)):
                edges.append(bm.edges.get((vs[i], vs[(i+1) % len(vs)])))
        res = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges,
                                      normal=Vector((0, 1, 0)))
        paint(bm, [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)], face)

def obj(name, build, mat):
    me = bpy.data.meshes.new(name); bm = bmesh.new(); build(bm)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free(); me.materials.append(mat)
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob

def wall_body(bm, x0, x1, z0, z1, ends="paint"):
    if z0 < BB:
        box(bm, (x0,-T/2,z0), (x1,T/2,BB), {"+z":"skip","-z":"skip","-x":ends,"+x":ends}, "trim")
        z0 = BB; bottom = "skip"
    else:
        bottom = "trim"
    box(bm, (x0,-T/2,z0), (x1,T/2,z1), {"-z":bottom,"-x":ends,"+x":ends,"+z":"paint"}, "paint")

def tris(ob):
    ob.data.calc_loop_triangles(); return len(ob.data.loop_triangles)

def report(ob):
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    size = [round(max(p[i] for p in bb) - min(p[i] for p in bb), 3) for i in range(3)]
    print(f"{ob.name:24s} tris={tris(ob):4d} size(x,y,z)={size}")

def export(out, name, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f"{out}/{name}.fbx", use_selection=True,
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
        axis_forward='-Z', axis_up='Y', object_types={'MESH'}, mesh_smooth_type='FACE',
        path_mode='STRIP')
