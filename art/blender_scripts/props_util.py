"""Small geometry helpers shared by the prop scripts."""
import math, bmesh
from mathutils import Vector, Matrix
from wywo import box, paint

pi = math.pi
ROT = {"Z": Matrix.Identity(4), "Y": Matrix.Rotation(pi/2, 4, "X"), "X": Matrix.Rotation(pi/2, 4, "Y")}

def B(bm, lo, hi, color, **kw):
    return box(bm, lo, hi, {}, color, **kw)

def cyl(bm, c, r, d, axis="Z", color="metal", seg=12, r2=None, extra=None):
    before = set(bm.faces)
    m = Matrix.Translation(c) @ (extra or Matrix.Identity(4)) @ ROT[axis]
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r,
                          radius2=r if r2 is None else r2, depth=d, matrix=m)
    paint(bm, [f for f in bm.faces if f not in before], color)

def cyl_between(bm, a, b, r, color, seg=8, r2=None):
    a, b = Vector(a), Vector(b); d = b - a
    q = d.normalized().to_track_quat('Z', 'Y')
    before = set(bm.faces)
    m = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r,
                          radius2=r if r2 is None else r2, depth=d.length, matrix=m)
    paint(bm, [f for f in bm.faces if f not in before], color)

def extrude_profile(bm, prof, a0, a1, axis, side_col, rim_col):
    """Prism from a 2D profile swept between a0 and a1 along 'X' (profile in YZ) or 'Y' (profile in XZ).
    rim_col(i) gives the color of segment i of the profile."""
    m = len(prof)
    def P(u, v, w): return (w, u, v) if axis == 'X' else (u, w, v)
    rings = {w: [bm.verts.new(P(u, v, w)) for u, v in prof] for w in (a0, a1)}
    for i in range(m):
        j = (i + 1) % m
        f = bm.faces.new((rings[a0][i], rings[a0][j], rings[a1][j], rings[a1][i])); paint(bm, [f], rim_col(i))
    nrm = Vector((1, 0, 0)) if axis == 'X' else Vector((0, 1, 0))
    for w in (a0, a1):
        vs = rings[w]
        edges = [bm.edges.get((vs[i], vs[(i+1) % m])) for i in range(m)]
        res = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges, normal=nrm)
        paint(bm, [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)], side_col)
