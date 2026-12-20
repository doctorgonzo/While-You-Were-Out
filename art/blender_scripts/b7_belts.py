"""Art brief 7: tool_belt (worn round the hips) and back_strap (bandolier over the right shoulder). Both props_tools.
Burglar: hips 0.35 x 0.21 at the Hips bone, chest 0.38 x 0.26 at 1.33, faces -Y; the burglar's right is -X.
Run: python3 b7_belts.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
from mathutils import Vector, Matrix
OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build): o = obj(name, build, MP); ITEMS.append((name, o, "props_tools")); return o

# ---- tool_belt: about 0.36 x 0.3 x 0.09, pivot at the centre of the ring (worn with that point 0.96 above the floor) ----
BX, BY = .177, .107                                         # inside of the loop: 0.354 x 0.214, over the jeans
def tool_belt(bm):
    ellipse_band(bm, BX, BY, -.03, .03, .009, "glove", 36)                                    # worn leather, 6 cm tall
    B(bm, (-.035, -BY - .02, -.035), (.035, -BY - .009, .035), "silver")                      # steel buckle frame
    B(bm, (-.025, -BY - .021, -.025), (.025, -BY - .02, .025), "glove")                       # the belt showing through it
    B(bm, (-.003, -BY - .024, -.022), (.003, -BY - .02, .022), "silver")                      # prong
    B(bm, (.035, -BY - .015, -.03), (.07, -BY - .009, .03), "door_dark")                      # tongue end
    for a in [math.radians(d) for d in (-150, -120, -60, -30, 30, 70, 110, 150, 200, 250, 290, 330)][:9]:   # empty loops
        cx, cy = (BX + .012)*math.cos(a), (BY + .012)*math.sin(a)
        if abs(cx) < .05 and cy < 0: continue
        m = Matrix.Translation((cx, cy, 0)) @ Matrix.Rotation(a + pi/2, 4, "Z")
        B(bm, (-.012, -.012, -.04), (.012, 0, -.03), "door_dark", mat=m)                     # loop: strap standing off the belt
        B(bm, (-.012, -.012, .03), (.012, 0, .04), "door_dark", mat=m)
        B(bm, (-.012, -.016, -.04), (.012, -.012, .04), "door_dark", mat=m)
    for k in range(18):                                                                          # stitching wear (darker dashes)
        a = 2*pi*k/18
        x, y = (BX + .0095)*math.cos(a), (BY + .0095)*math.sin(a)
        if abs(x) < .08 and y < 0: continue
        B(bm, (x - .003, y - .003, .024), (x + .003, y + .003, .026), "door_dark")
item("tool_belt", tool_belt)

# ---- back_strap: over the right shoulder, across chest and back, under the left arm. Pivot at the burglar's origin ----
PATH = [(-.155, .0, 1.515), (-.12, -.115, 1.46), (-.05, -.162, 1.41), (.04, -.162, 1.36), (.12, -.145, 1.32),
        (.19, -.06, 1.285), (.2, .03, 1.275), (.165, .105, 1.29), (.08, .158, 1.33), (.0, .162, 1.38),
        (-.08, .158, 1.43), (-.13, .115, 1.475)]
def ribbon(bm, pts, w, t, col):
    n = len(pts); ring = []
    for i, p in enumerate(pts):
        p = Vector(p); a = Vector(pts[(i - 1) % n]); b = Vector(pts[(i + 1) % n])
        tan = (b - a).normalized()
        out = Vector((p.x, p.y, 0)) if i else Vector((p.x, p.y, 0)) + Vector((0, 0, 1.2))*0
        if i == 0: out = Vector((-.3, 0, 1))                                                  # over the top of the shoulder
        out = (out - tan*out.dot(tan)).normalized()
        side = tan.cross(out).normalized()
        ring.append([bm.verts.new(p + side*sx*w/2 + out*so*t) for sx, so in ((-1, 0), (1, 0), (1, 1), (-1, 1))])
    fs = []
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        for k in range(4): fs.append(bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k])))
    bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, col)
def smooth(pts, sub=4):                                                                       # closed Catmull-Rom
    out = []; n = len(pts)
    for i in range(n):
        p0, p1, p2, p3 = [Vector(pts[(i + k) % n]) for k in (-1, 0, 1, 2)]
        for s in range(sub):
            t = s/sub
            out.append(tuple(.5*((2*p1) + (-p0 + p2)*t + (2*p0 - 5*p1 + 4*p2 - p3)*t*t + (-p0 + 3*p1 - 3*p2 + p3)*t**3)))
    return out
def back_strap(bm):
    ribbon(bm, smooth(PATH), .05, .007, "glove")
    for (x, z) in ((.08, 1.335), (-.05, 1.425)):                                                # two buckles at the back
        y = .16 + .009
        B(bm, (x - .03, y, z - .032), (x + .03, y + .006, z + .032), "silver")
        B(bm, (x - .02, y + .006, z - .022), (x + .02, y + .007, z + .022), "glove")
        B(bm, (x - .003, y + .006, z - .028), (x + .003, y + .01, z + .028), "silver")
    B(bm, (-.02, -.176, 1.36), (.05, -.169, 1.41), "silver")                                  # adjuster slide on the chest
item("back_strap", back_strap)
report_and_export(ITEMS, OUT)
