"""utility_work_sign: a proper A-frame sidewalk sign, UTILITY WORK on both faces, letters flush on the board.
Run: python3 work_sign.py <out_dir>"""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import block_text, text_width, report_and_export
import bpy, bmesh
from mathutils import Matrix
mats = setup(OUT); MP = mats["palette"]
H, W, T = 1.0, .6, .025          # each board: 1 m long, 0.6 m wide, 25 mm thick
TILT = math.radians(15)          # each board leans 15 deg, so the feet are ~0.52 m apart
def board(bm):
    """One board hanging down from the hinge (top edge at z = 0), front face at y = -T/2, writing on the front."""
    B(bm, (-W/2, -T/2, -H), (W/2, T/2, 0), "storage_orange")
    B(bm, (-W/2 + .02, -T/2 - .001, -H + .02), (W/2 - .02, -T/2, -H + .05), "porcelain")    # reflective stripe at the bottom
    B(bm, (-W/2 + .02, -T/2 - .001, -.07), (W/2 - .02, -T/2, -.04), "porcelain")           # and at the top
    for word, ztop, maxw in (("UTILITY", -.2, .5), ("WORK", -.46, .42)):
        cell = min(.02, maxw/text_width(word, 1.0))
        block_text(bm, word, 0, ztop, cell, -T/2 - .001, 0, "black")
    B(bm, (-W/2 + .05, -T/2 - .002, -H + .1), (W/2 - .05, -T/2, -H + .13), "black")         # underline bar
def sign(bm):
    for side in (1, -1):
        bef = set(bm.verts); board(bm)
        M = Matrix.Translation((0, 0, H*math.cos(TILT))) @ Matrix.Rotation(side*-TILT, 4, "X") @ (Matrix.Identity(4) if side > 0 else Matrix.Rotation(math.pi, 4, "Z"))
        bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in bef])
    z = H*math.cos(TILT)
    cyl(bm, (0, 0, z), .02, W + .02, "X", "metal", 8)                                       # hinge rod along the top
    for x in (-W/2 + .06, W/2 - .06): B(bm, (x - .01, -.15, .35), (x + .01, .15, .37), "metal")   # spreader arms keep it open
    for side in (1, -1):                                                                     # rubber feet
        y = -side*H*math.sin(TILT)
        for x in (-W/2 + .03, W/2 - .03): B(bm, (x - .03, y - .03, 0), (x + .03, y + .03, .03), "black")
o = obj("utility_work_sign", sign, MP)
report_and_export([("utility_work_sign", o, "props_outside")], OUT)
