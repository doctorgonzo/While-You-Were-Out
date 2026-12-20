"""Shared helpers for art brief 3 scripts: screen/canvas materials with 0-1 UVs, a 5x7 block font,
a torus, and an exporter that sorts items into folders."""
import math, bmesh, bpy, os
from mathutils import Vector, Matrix
from wywo import box, paint, obj, export, tris

def flat_mat(name, rgb, emit=0.0):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); m.use_nodes = True
    p = m.node_tree.nodes["Principled BSDF"]; p.inputs["Base Color"].default_value = (*rgb, 1)
    p.inputs["Roughness"].default_value = 0.3
    if emit: p.inputs["Emission Color"].default_value = (*rgb, 1); p.inputs["Emission Strength"].default_value = emit
    return m
def screen_mat(): return flat_mat("screen", (0.10, 0.22, 0.16), 1.5)
def canvas_mat(): return flat_mat("canvas", (0.45, 0.58, 0.62))
def planar_uv(ob, plane="XZ"):
    """Full 0-1 UV projected on the front (XZ) plane."""
    me = ob.data; uv = me.uv_layers.active or me.uv_layers.new()
    xs = [v.co.x for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = ((co.x - x0)/(x1 - x0), (co.z - z0)/(z1 - z0))

def torus(bm, R, r, col, seg=20, sides=6, mat=None, arc=2*math.pi):
    mat = mat or Matrix.Identity(4); rings = []
    closed = abs(arc - 2*math.pi) < 1e-6; n = seg if closed else seg + 1
    for i in range(n):
        t = arc*i/seg
        rings.append([bm.verts.new(mat @ Vector(((R + r*math.cos(u))*math.cos(t), (R + r*math.cos(u))*math.sin(t), r*math.sin(u))))
                      for u in [2*math.pi*k/sides for k in range(sides)]])
    fs = []
    for i in range(seg):
        a, b = rings[i], rings[(i + 1) % n]
        for k in range(sides): fs.append(bm.faces.new((a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k])))
    if not closed:
        fs.append(bm.faces.new(list(reversed(rings[0])))); fs.append(bm.faces.new(rings[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, col)
def ellipse_band(bm, rx, ry, z0, z1, t, col, seg=24, skip=None):
    """Upright band (like a belt or strap) following an ellipse, thickness t outward."""
    for i in range(seg):
        a0, a1 = 2*math.pi*i/seg, 2*math.pi*(i + 1)/seg
        if skip and skip(a0, a1): continue
        ps = []
        for a in (a0, a1):
            ps.append([(rx*math.cos(a), ry*math.sin(a)), ((rx + t)*math.cos(a), (ry + t)*math.sin(a))])
        vs = [bm.verts.new((x, y, z)) for p in ps for (x, y) in p for z in (z0, z1)]
        # vs: a0 inner z0,z1 ; a0 outer z0,z1 ; a1 inner z0,z1 ; a1 outer z0,z1
        q = [(0, 1, 5, 4), (2, 6, 7, 3), (0, 2, 3, 1), (4, 5, 7, 6), (0, 4, 6, 2), (1, 3, 7, 5)]
        fs = [bm.faces.new([vs[k] for k in f]) for f in q]
        bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, col)

FONT = {
 "A":"01110 10001 10001 11111 10001 10001 10001", "B":"11110 10001 10001 11110 10001 10001 11110",
 "C":"01110 10001 10000 10000 10000 10001 01110", "D":"11110 10001 10001 10001 10001 10001 11110",
 "E":"11111 10000 10000 11110 10000 10000 11111", "F":"11111 10000 10000 11110 10000 10000 10000",
 "G":"01110 10001 10000 10111 10001 10001 01111", "H":"10001 10001 10001 11111 10001 10001 10001",
 "I":"01110 00100 00100 00100 00100 00100 01110", "L":"10000 10000 10000 10000 10000 10000 11111",
 "M":"10001 11011 10101 10101 10001 10001 10001", "N":"10001 11001 10101 10011 10001 10001 10001",
 "O":"01110 10001 10001 10001 10001 10001 01110", "Q":"01110 10001 10001 10001 10101 10010 01101",
 "R":"11110 10001 10001 11110 10100 10010 10001", "S":"01111 10000 10000 01110 00001 00001 11110",
 "T":"11111 00100 00100 00100 00100 00100 00100", "U":"10001 10001 10001 10001 10001 10001 01110",
 "Y":"10001 10001 01010 00100 00100 00100 00100",
 "W":"10001 10001 10001 10101 10101 10101 01010", "P":"11110 10001 10001 11110 10000 10000 10000",
 "K":"10001 10010 10100 11000 10100 10010 10001", "V":"10001 10001 10001 10001 10001 01010 00100",
 "X":"10001 10001 01010 00100 01010 10001 10001", "J":"00111 00010 00010 00010 00010 10010 01100",
 "Z":"11111 00001 00010 00100 01000 10000 11111", " ":"00000 00000 00000 00000 00000 00000 00000"}

FONT.update({"0":"01110 10011 10101 10101 10101 11001 01110", "1":"00100 01100 00100 00100 00100 00100 01110",
 "2":"01110 10001 00001 00110 01000 10000 11111", "3":"11110 00001 00001 01110 00001 00001 11110",
 "4":"00010 00110 01010 10010 11111 00010 00010", "5":"11111 10000 11110 00001 00001 10001 01110",
 "6":"00110 01000 10000 11110 10001 10001 01110", "7":"11111 00001 00010 00100 01000 01000 01000",
 "8":"01110 10001 10001 01110 10001 10001 01110", "9":"01110 10001 10001 01111 00001 00010 01100",
 ".":"00000 00000 00000 00000 00000 01100 01100", "&":"01100 10010 10100 01000 10101 10010 01101",
 "-":"00000 00000 00000 11111 00000 00000 00000", "'":"00100 00100 01000 00000 00000 00000 00000",
 "!":"00100 00100 00100 00100 00100 00000 00100", "#":"01010 01010 11111 01010 11111 01010 01010"})
def text_width(s, cell): return (len(s)*6 - 1)*cell
def block_text(bm, s, cx, z_top, cell, y0, y1, col, mirror=False):
    """Raised block letters on a plane facing -Y (or +Y if mirror, so it reads from behind). Runs of pixels merge."""
    w = text_width(s, cell); x = cx - w/2
    for ch in s:
        rows = FONT[ch].split()
        for r, row in enumerate(rows):
            c = 0
            while c < 5:
                if row[c] == "1":
                    e = c
                    while e < 5 and row[e] == "1": e += 1
                    xa, xb = x + c*cell, x + e*cell
                    if mirror: xa, xb = 2*cx - xb, 2*cx - xa
                    box(bm, (xa, y0, z_top - (r + 1)*cell), (xb, y1, z_top - r*cell), {}, col)
                    c = e
                else: c += 1
        x += 6*cell

def report_and_export(items, out):
    bpy.context.view_layer.update()
    for name, root, folder in items:
        d = f"{out}/{folder}"; os.makedirs(d, exist_ok=True)
        objs = [root] + [c for c in root.children_recursive]
        pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
        lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
        print(f"{name:22s} tris={sum(tris(o) for o in objs):5d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} max={hi} parts={[o.name for o in objs]}")
        export(d, name, objs)

def flat_text(bm, s, cx, z_top, cell, y, col, facing=-1, mat=None):
    """Letters as single flat quads (2 tris per pixel run) on a plane at y, facing -Y (or +Y, mirrored to read right)."""
    w = text_width(s, cell); x = cx - w/2; fs = []
    M = mat or Matrix.Identity(4)
    for ch in s:
        for r, row in enumerate(FONT[ch].split()):
            c = 0
            while c < 5:
                if row[c] == "1":
                    e = c
                    while e < 5 and row[e] == "1": e += 1
                    xa, xb = x + c*cell, x + e*cell
                    if facing > 0: xa, xb = 2*cx - xb, 2*cx - xa
                    za, zb = z_top - (r + 1)*cell, z_top - r*cell
                    v = [bm.verts.new(M @ Vector(p)) for p in ((xa, y, za), (xb, y, za), (xb, y, zb), (xa, y, zb))]
                    fs.append(bm.faces.new(v if facing < 0 else list(reversed(v))))
                    c = e
                else: c += 1
        x += 6*cell
    paint(bm, fs, col); return fs
