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
