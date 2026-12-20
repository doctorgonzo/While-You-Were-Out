"""Art brief 8: police_car, early-'90s full-size sedan, black and white. Pivot on the ground, in the middle; front -Y.
Run: python3 police_car.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
from mathutils import Vector, Matrix
OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]

L = 2.35; W = .9
def car(bm):
    prof = [(-L, .34), (-L, .72), (-1.45, .84), (-.75, 1.36), (.85, 1.38), (1.55, .96), (L, .9), (L, .34)]   # (y, z)
    cols = {0: "black", 1: "black", 2: "glass", 3: "porcelain", 4: "glass", 5: "black", 6: "black", 7: "black"}
    extrude_profile(bm, prof, -W + .02, W - .02, 'X', "black", lambda i: cols[i])
    for s in (-1, 1):
        x = s*(W - .02); a, b = sorted((x, s*(W - .015)))
        B(bm, (a, -.68, .9), (b, .02, 1.3), "glass"); B(bm, (a, .12, .9), (b, .78, 1.3), "glass")         # side windows
        a2, b2 = sorted((s*(W - .02), s*W))
        B(bm, (a2, -1.2, .36), (b2, 1.15, .88), "porcelain")                                             # white doors
        B(bm, (a2 - (.001 if s < 0 else 0), -.08, .38), (b2 + (.001 if s > 0 else 0), -.06, .86), "black") # door seam
        xf = s*(W + .002)
        # plain gold star on the front door
        cx, cz = -.65, .62
        pts = []
        for k in range(10):
            r = .1 if k % 2 == 0 else .045; ang = math.pi/2 + k*math.pi/5
            pts.append((cx + r*math.cos(ang)*(1 if s > 0 else -1), cz + r*math.sin(ang)))
        v = [bm.verts.new((xf, y, z)) for y, z in pts]; v2 = [bm.verts.new((xf - s*.004, y, z)) for y, z in pts]
        fs = [bm.faces.new(v), bm.faces.new(v2[::-1])] + [bm.faces.new((v[i], v[(i + 1) % 10], v2[(i + 1) % 10], v2[i])) for i in range(10)]
        bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, "gold")
        # POLICE on the back door, reading front-to-back on each side
        bef = set(bm.verts)
        block_text(bm, "POLICE", 0, .07, .022, -.003, .0, "black")
        rot = Matrix.Rotation(math.pi/2*(1 if s > 0 else -1), 4, "Z")
        bmesh.ops.transform(bm, matrix=Matrix.Translation((xf - s*.002, .5, .58)) @ rot, verts=[vv for vv in bm.verts if vv not in bef])
        B(bm, (a2, -L, .6), (b2, L, .64), "silver") if False else None
        # steel wheels with small hubcaps
        for y in (-1.5, 1.5):
            cyl(bm, (s*.8, y, .33), .33, .22, "X", "tire", 12)
            cyl(bm, (s*.915, y, .33), .2, .01, "X", "black", 10)
            cyl(bm, (s*.922, y, .33), .08, .01, "X", "silver", 8)
    for s in (-1, 1):
        B(bm, (s*.6 - .22, -L - .01, .58), (s*.6 + .22, -L, .7), "lampshade")                          # headlights
        B(bm, (s*.62 - .2, L, .64), (s*.62 + .2, L + .01, .82), "red")                                   # tail lights
    B(bm, (-.4, -L - .015, .55), (.4, -L, .72), "black")
    B(bm, (-.9, -L - .05, .36), (.9, -L, .52), "silver"); B(bm, (-.9, L, .36), (.9, L + .05, .52), "silver")   # bumpers
    # push bar on the front
    for x in (-.45, .45):
        B(bm, (x - .04, -L - .2, .3), (x + .04, -L - .05, .38), "black")
        B(bm, (x - .04, -L - .24, .3), (x + .04, -L - .2, .95), "black")
    B(bm, (-.55, -L - .25, .82), (.55, -L - .19, .9), "black"); B(bm, (-.55, -L - .25, .5), (.55, -L - .19, .58), "black")
    # light bar: red on the left (+X, driver's left from inside), blue on the right
    B(bm, (-.7, -.2, 1.38), (.7, .1, 1.42), "black")
    B(bm, (.05, -.18, 1.42), (.68, .08, 1.55), "red"); B(bm, (-.68, -.18, 1.42), (-.05, .08, 1.55), "blanket")
    B(bm, (-.05, -.18, 1.42), (.05, .08, 1.53), "silver")
    for x in (-.69, .69): B(bm, (x - .01, -.21, 1.36), (x + .01, .11, 1.42), "black")
    # spotlight by the driver's window (driver sits on the left, +X)
    cyl(bm, (W + .03, -.75, 1.05), .015, .1, "Z", "silver", 6)
    cyl(bm, (W + .03, -.82, 1.12), .06, .1, "Y", "silver", 10); cyl(bm, (W + .03, -.875, 1.12), .05, .005, "Y", "lampshade", 10)
    cyl(bm, (-.6, 1.9, 1.04), .008, .5, "Z", "black", 4)                                                  # whip antenna
o = obj("police_car", car, MP)
report_and_export([("police_car", o, "props_outside")], OUT)
