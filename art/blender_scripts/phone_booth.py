"""Walk-in payphone booth. Run: python3 phone_booth.py <out_dir>
Footprint 1.1 x 1.1, height 2.5. Front (doorway) faces -Y = Unity +Z. Pivot bottom centre.
Children: phone_booth_door (bifold door leaf, pivot on its hinge, swing about Z),
phone_booth_handset (pivot where it hangs in the cradle), phone_booth_glass (palette_glass)."""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import block_text, report_and_export
import bpy, bmesh
from mathutils import Vector, Matrix
mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
W, H, T = .55, 2.5, .05          # half width, height, post size
FRAME, TRIM = "metal", "metal_light"
def booth(bm):
    B(bm, (-W, -W, 0), (W, W, .08), "slab")                                   # base plinth
    B(bm, (-W + .04, -W + .04, .08), (W - .04, W - .04, .1), "black")           # floor mat
    for x in (-W, W - T):                                                       # corner posts
        for y in (-W, W - T): B(bm, (x, y, .1), (x + T, y + T, H - .2), FRAME)
    for z0, z1 in ((.1, .2), (1.0, 1.04), (H - .26, H - .2)):                   # rails: kick, middle, top (not across the doorway)
        for s in (-1, 1):
            a, b = sorted((s*W, s*(W - .04))); B(bm, (a, -W, z0), (b, W, z1), FRAME)
        B(bm, (-W, W - .04, z0), (W, W, z1), FRAME)
    B(bm, (-W, -W, H - .26), (W, -W + .04, H - .2), FRAME)                     # header over the door
    # roof + lit sign box
    B(bm, (-W - .03, -W - .03, H - .2), (W + .03, W + .03, H - .16), TRIM)
    B(bm, (-W + .02, -W + .02, H - .16), (W - .02, W - .02, H - .02), "porcelain")
    B(bm, (-W - .03, -W - .03, H - .02), (W + .03, W + .03, H), TRIM)
    for s, rot in ((-1, 0), (1, math.pi)):                                     # TELEPHONE on front and back
        bef = set(bm.verts); block_text(bm, "TELEPHONE", 0, H - .09, .011, -W + .019, 0, "blanket")
        if rot: bmesh.ops.transform(bm, matrix=Matrix.Rotation(rot, 4, "Z"), verts=[v for v in bm.verts if v not in bef])
    for s in (-1, 1):                                                           # sides too
        bef = set(bm.verts); block_text(bm, "TELEPHONE", 0, H - .09, .011, -W + .019, 0, "blanket")
        bmesh.ops.transform(bm, matrix=Matrix.Rotation(s*math.pi/2, 4, "Z"), verts=[v for v in bm.verts if v not in bef])
    # payphone on the back wall, centred, at standing height
    B(bm, (-.3, W - .09, .7), (.3, W - .04, 1.75), "metal_light")             # back panel the unit is bolted to
    B(bm, (-.17, W - .21, 1.0), (.17, W - .09, 1.6), "metal")                 # phone body
    B(bm, (-.16, W - .215, 1.56), (.16, W - .2, 1.59), "blanket")             # blue band
    B(bm, (-.07, W - .215, 1.3), (.07, W - .2, 1.48), "black")                # keypad plate
    for r in range(4):
        for c in range(3): B(bm, (-.055 + c*.04, W - .222, 1.31 + r*.04), (-.025 + c*.04, W - .215, 1.34 + r*.04), "metal_light")
    B(bm, (.04, W - .22, 1.5), (.12, W - .21, 1.53), "black")                 # coin slot
    B(bm, (-.06, W - .22, 1.08), (.06, W - .205, 1.18), "black")              # coin return
    B(bm, (-.24, W - .2, 1.2), (-.17, W - .12, 1.26), "metal")                # cradle hook on the left side
    B(bm, (-.22, W - .2, 1.0), (-.17, W - .14, 1.2), "metal")
    cyl(bm, (-.26, W - .17, 1.0), .012, .2, "Z", "black", 6)                  # armoured cord down from the phone
    B(bm, (.17, W - .3, .9), (.3, W - .05, .94), "metal_light")               # little shelf (phone book)
    B(bm, (.18, W - .28, .94), (.29, W - .08, 1.0), "sign_yellow" if "sign_yellow" in PALETTE else "hazard")
    B(bm, (-.27, W - .24, 1.72), (.27, W - .21, 1.75), "lampshade")           # dome light strip
def glass(bm):   # fixed panes: back and both sides, upper and lower
    for z0, z1 in ((.2, 1.0), (1.04, H - .26)):
        for s in (-1, 1):
            a, b = sorted((s*(W - .015), s*(W - .025))); B(bm, (a, -W + T, z0), (b, W - T, z1), "glass")
        B(bm, (-W + T, W - .025, z0), (W - T, W - .015, z1), "glass")
def door(bm):    # one-piece folding door shown closed across the doorway; pivot on the +X hinge post, opens inward-out
    w = 2*W - 2*T
    for z0, z1 in ((.12, .2), (.98, 1.06), (H - .3, H - .26)): B(bm, (-w, -.02, z0), (0, .02, z1), FRAME)
    for x in (-w, -w/2 - .02, -.04): B(bm, (x, -.02, .12), (x + .04, .02, H - .26), FRAME)
    B(bm, (-w + .05, -.025, 1.0), (-w + .09, -.05, 1.2), "metal_light")       # handle
def door_glass(bm):
    w = 2*W - 2*T
    for x0, x1 in ((-w + .04, -w/2 - .02), (-w/2 + .02, -.04)):
        for z0, z1 in ((.2, .98), (1.06, H - .3)): B(bm, (x0, -.005, z0), (x1, .005, z1), "glass")
def handset(bm): # pivot = where it rests in the cradle; earpiece up
    B(bm, (-.025, -.025, -.1), (.025, .025, .1), "metal")
    B(bm, (-.035, -.045, .07), (.035, .02, .13), "metal"); B(bm, (-.035, -.045, -.13), (.035, .02, -.07), "metal")
b = obj("phone_booth", booth, MP)
def child(parent, name, build, loc, mat=MP):
    o = obj(name, build, mat); o.parent = parent; o.location = loc; return o
child(b, "phone_booth_glass", glass, (0, 0, 0), MG)
dr = child(b, "phone_booth_door", door, (W - T, -W + .02, 0))
child(dr, "phone_booth_door_glass", door_glass, (0, 0, 0), MG)
child(b, "phone_booth_handset", handset, (-.205, W - .17, 1.13))
report_and_export([("phone_booth", b, "props_outside")], OUT)
