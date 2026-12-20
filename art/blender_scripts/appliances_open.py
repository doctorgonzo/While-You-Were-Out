"""Art brief 15, part 1: fridge_open, stove_open, toilet_open, microwave_open (the shut models from kitchen.py / loot2.py,
same size, pivot and materials, standing open), and part 2: shower_head with child shower_head_curtain.
Front is -Y here (Unity +Z). Run: python3 appliances_open.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
from mathutils import Vector, Matrix
OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build, folder): o = obj(name, build, MP); ITEMS.append((name, o, folder)); return o
def around(bm, bef, M): bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in bef])
def hinge(px, py, ang): return Matrix.Translation((px, py, 0)) @ Matrix.Rotation(ang, 4, "Z") @ Matrix.Translation((-px, -py, 0))
def sphere(bm, c, r, col, scale=(1, 1, 1), seg=8, rings=5):
    res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=r, matrix=Matrix.Translation(c) @ Matrix.Diagonal((*scale, 1)))
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), col)
def open_box(bm, lo, hi, wall, outside, inside, floor_col=None):
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    box(bm, (x0, y0, z0), (x1, y1, z0 + wall), {"+z": floor_col or inside}, outside)
    box(bm, (x0, y0, z0 + wall), (x0 + wall, y1, z1), {"+x": inside}, outside)
    box(bm, (x1 - wall, y0, z0 + wall), (x1, y1, z1), {"-x": inside}, outside)
    box(bm, (x0 + wall, y0, z0 + wall), (x1 - wall, y0 + wall, z1), {"+y": inside}, outside)
    box(bm, (x0 + wall, y1 - wall, z0 + wall), (x1 - wall, y1, z1), {"-y": inside}, outside)

# ---------------- fridge_open (fridge 0.75 x 0.7 x 1.75) ----------------
def fridge_open(bm):
    W, D, H = .375, .3275, 1.75
    t = .03                                                                                  # cabinet walls
    y0 = -D + .02
    B(bm, (-W, y0, 1.2), (W, D, H), "appliance")                                             # freezer section, unchanged
    B(bm, (-W, y0, .06), (W, D, .07 + t), "appliance")                                       # fridge cavity: floor...
    B(bm, (-W, y0, 1.2 - t), (W, D, 1.2), "appliance")                                       # ...ceiling
    B(bm, (-W, y0, .06), (-W + t, D, 1.2), "appliance"); B(bm, (W - t, y0, .06), (W, D, 1.2), "appliance")   # sides
    B(bm, (-W, D - t, .06), (W, D, 1.2), "appliance")                                        # back
    B(bm, (-W + t, y0 + .005, .1), (W - t, D - t, .1001), "porcelain")                       # liner floor
    B(bm, (-W + .02, -D + .04, 0), (W - .02, D - .05, .06), "black")                        # toe kick
    B(bm, (-W + .03, -D + .015, .02), (W - .03, -D + .04, .07), "black")                   # grille
    B(bm, (-W, -D, 1.22), (W, -D + .02, H - .01), "appliance")                              # freezer door, shut
    B(bm, (-W, -D + .005, 1.20), (W, -D + .02, 1.22), "slab")
    B(bm, (W - .09, -D - .045, 1.30), (W - .06, -D - .015, 1.62), "silver")                # freezer handle
    for z in (1.31, 1.59): B(bm, (W - .09, -D - .015, z), (W - .06, -D, z + .02), "silver")
    B(bm, (-.15, -D - .008, 1.455), (-.1, -D, 1.505), "rug_teal")                           # the freezer's magnet
    # wire shelves (Unity heights): 0.45, 0.95 (middle left empty), crisper drawer at the bottom
    for z in (.45, .95):
        B(bm, (-W + t, y0 + .03, z - .006), (W - t, D - t, z), "metal_light") if False else None
        for k in range(9): cyl(bm, (-W + t + .03 + k*.077, (y0 + D - t)/2 + .015, z), .003, D - t - y0 - .04, "Y", "metal_light", 4)
        for y in (y0 + .03, D - t - .01): cyl(bm, (0, y, z), .004, 2*W - 2*t, "X", "metal_light", 4)
    B(bm, (-W + t + .01, y0 + .02, .1), (W - t - .01, D - t - .01, .3), "glass")             # crisper drawer
    B(bm, (-W + t + .01, y0 + .019, .26), (W - t - .01, y0 + .025, .3), "plastic_beige")
    r = random.Random(5)
    # groceries at the back and the sides, the middle of the 0.95 shelf clear
    def carton(x, y, z, col): B(bm, (x - .04, y - .04, z), (x + .04, y + .04, z + .2), col); B(bm, (x - .04, y - .005, z + .2), (x + .04, y + .005, z + .23), col)
    carton(-.27, .2, .45, "porcelain"); carton(.27, .18, .45, "hazard")                      # milk, juice
    for x, col in ((-.1, "red"), (.05, "leaf"), (.17, "car_maroon")):
        cyl(bm, (x, .22, .52), .035, .14, "Z", col, 8); cyl(bm, (x, .22, .6), .02, .02, "Z", "porcelain", 6)   # jars at the back
    for x, y in ((-.27, .18), (.27, .1)):                                                     # 0.95 shelf: only at the sides
        cyl(bm, (x, y, 1.0), .04, .1, "Z", r.choice(["glass", "cash", "porcelain"]), 8)
    B(bm, (-.1, .19, .95), (.12, .26, 1.0), "oak")                                            # leftovers at the back, middle stays empty in front
    B(bm, (-.25, .0, .101), (.2, .15, .16), "leaf")                                           # lettuce in the crisper
    # the big lower door, swung about 100 degrees on the hinge side away from the handle (left, -X)
    bef = set(bm.verts)
    B(bm, (-W, -D, .07), (W, -D + .02, 1.20), "appliance")
    B(bm, (-W + .02, -D + .02, .1), (W - .02, -D + .05, 1.17), "porcelain")                  # door liner
    for z in (.3, .6, .9):                                                                     # door shelves with bottles
        B(bm, (-W + .03, -D + .05, z), (W - .03, -D + .12, z + .01), "porcelain")
        B(bm, (-W + .03, -D + .11, z), (W - .03, -D + .12, z + .07), "porcelain")
        for k in range(4): cyl(bm, (-.25 + k*.16, -D + .085, z + .1), .025, .18 if z < .9 else .1, "Z", r.choice(["glass", "hazard", "leaf", "red"]), 6)
    B(bm, (W - .09, -D - .045, .75), (W - .06, -D - .015, 1.10), "silver")                   # handle
    for z in (.76, 1.07): B(bm, (W - .09, -D - .015, z), (W - .06, -D, z + .02), "silver")
    for x, z, c in ((-.2, 1.0, "red"), (-.1, .92, "hazard"), (-.24, .78, "blanket"), (.02, 1.04, "leaf"), (.05, .6, "curtain")):
        B(bm, (x - .025, -D - .008, z - .025), (x + .025, -D, z + .025), c)
    B(bm, (-.2, -D - .006, .55), (.0, -D - .001, .72), "porcelain"); B(bm, (-.12, -D - .009, .68), (-.08, -D - .006, .72), "red")
    around(bm, bef, hinge(-W, -D, math.radians(-100)))
item("fridge_open", fridge_open, "props_furniture")

# ---------------- stove_open (stove 0.75 x 0.65 x 0.95) ----------------
def stove_open(bm):
    W, D = .375, .30
    B(bm, (-W, -D + .02, .70), (W, D, .88), "appliance")                                     # above the oven
    B(bm, (-W, -D + .02, .08), (W, D, .1), "appliance")                                      # oven floor slab
    for x0, x1 in ((-W, -W + .04), (W - .04, W)): B(bm, (x0, -D + .02, .1), (x1, D, .7), "appliance")
    B(bm, (-W, D - .04, .1), (W, D, .7), "appliance")
    B(bm, (-W + .04, -D + .03, .1), (W - .04, D - .04, .101), "black")                       # dark inside
    for x0, x1 in ((-W + .04, -W + .041), (W - .041, W - .04)): B(bm, (x0, -D + .03, .1), (x1, D - .04, .7), "black")
    B(bm, (-W + .04, D - .041, .1), (W - .04, D - .04, .7), "black"); B(bm, (-W + .04, -D + .03, .699), (W - .04, D - .04, .7), "black")
    for z in (.2, .45, .58):                                                                    # rack runners on the side walls
        for x in (-W + .045, W - .045): B(bm, (x - .005, -D + .05, z), (x + .005, D - .05, z + .008), "metal")
    for k in range(10): cyl(bm, (-W + .07 + k*.07, .0, .3), .003, D*2 - .14, "Y", "metal_light", 4)   # one rack at 0.3, empty
    for y in (-D + .07, D - .07): cyl(bm, (0, y, .3), .004, 2*W - .1, "X", "metal_light", 4)
    B(bm, (-W + .02, -D + .04, 0), (W - .02, D - .05, .08), "black")
    B(bm, (-W, -D, .88), (W, D, .91), "black")                                                 # cooktop and burners, unchanged
    for x, y, rr in ((-.17, -.12, .085), (.17, -.12, .085), (-.17, .14, .07), (.17, .14, .07)):
        cyl(bm, (x, y, .913), rr + .02, .006, "Z", "silver", 10); cyl(bm, (x, y, .918), rr, .006, "Z", "black", 10)
        cyl(bm, (x, y, .9185), rr - .014, .006, "Z", "slab", 10); cyl(bm, (x, y, .919), rr*.55, .006, "Z", "black", 8)
    B(bm, (-W, D - .06, .91), (W, D, .95), "appliance")
    B(bm, (-W, -D - .005, .74), (W, -D + .02, .87), "appliance")
    for x in (-.27, -.15, .15, .27): cyl(bm, (x, -D - .02, .805), .025, .03, "Y", "black", 10)
    B(bm, (-.06, -D - .006, .78), (.06, -D, .83), "black"); B(bm, (-.045, -D - .008, .795), (.045, -D - .006, .815), "led_green")
    # oven door folded down flat, hinged along the bottom edge at z 0.10
    bef = set(bm.verts)
    B(bm, (-W, -D, .10), (W, -D + .02, .70), "appliance")
    B(bm, (-.22, -D - .003, .26), (.22, -D, .55), "black")
    B(bm, (-.22, -D + .02, .26), (.22, -D + .023, .55), "black")                               # window seen from inside
    B(bm, (-.28, -D - .05, .63), (.28, -D - .02, .655), "silver")
    for x in (-.25, .25): B(bm, (x - .012, -D - .02, .625), (x + .012, -D, .66), "silver")
    around(bm, bef, Matrix.Translation((0, -D, .10)) @ Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Translation((0, D, -.10)))
item("stove_open", stove_open, "props_furniture")

# ---------------- toilet_open (toilet 0.45 x 0.7 x 0.8) ----------------
def toilet_open(bm):
    cyl(bm, (0, -.06, .2), .12, .4, "Z", "porcelain", 12, r2=.14)
    bowl = Matrix.Translation((0, -.12, .36)) @ Matrix.Diagonal((1, 1.25, 1, 1))
    cyl(bm, (0, 0, 0), .18, .1, "Z", "porcelain", 14, r2=.17, extra=bowl)
    seat = Matrix.Translation((0, -.12, .41)) @ Matrix.Diagonal((1, 1.25, 1, 1))
    cyl(bm, (0, 0, 0), .19, .02, "Z", "porcelain", 14, extra=seat)
    cyl(bm, (0, 0, 0), .11, .004, "Z", "slab", 14, extra=Matrix.Translation((0, -.13, .421)) @ Matrix.Diagonal((1, 1.3, 1, 1)))
    open_box(bm, (-.2, .11, .40), (.2, .29, .76), .015, "porcelain", "porcelain", "porcelain")          # tank, open top
    B(bm, (-.185, .125, .70), (.185, .275, .705), "glass")                                    # water, a little below the rim
    B(bm, (-.185, .125, .415), (.185, .275, .70), "rug_teal") if False else None
    cyl(bm, (.0, .2, .55), .012, .3, "Z", "plastic_grey", 6)                                 # fill valve
    cyl_between(bm, (.0, .2, .66), (.12, .2, .7), .004, "silver", 4); sphere(bm, (.14, .2, .705), .035, "plastic_beige", (1, 1, .8))   # float arm and ball
    cyl(bm, (-.09, .2, .44), .03, .04, "Z", "red", 8)                                         # flapper
    cyl_between(bm, (-.09, .2, .47), (-.15, .12, .665), .002, "silver", 3)                   # chain to the handle
    B(bm, (-.17, .04, .36), (.17, .13, .405), "porcelain")
    B(bm, (-.2, .095, .66), (-.14, .11, .675), "silver")
    B(bm, (-.1, .04, 0), (.1, .26, .38), "porcelain")
    for x in (-.11, .11): cyl(bm, (x, .05, .01), .02, .02, "Z", "porcelain", 6)
    # the lid, lifted off and leaning against the +X side of the toilet (on the right as you face it)
    bef = set(bm.verts)
    B(bm, (-.02, -.095, 0), (.02, .095, .43), "porcelain")                                     # standing on its long edge
    around(bm, bef, Matrix.Translation((.29, .2, 0)) @ Matrix.Rotation(math.radians(-15), 4, "Y"))
item("toilet_open", toilet_open, "props_furniture")

# ---------------- microwave_open (microwave 0.5 x 0.38 x 0.3) ----------------
def microwave_open(bm):
    t = .015
    B(bm, (-.25, -.17, .01), (.25, .19, .01 + t), "appliance"); B(bm, (-.25, -.17, .3 - t), (.25, .19, .3), "appliance")
    B(bm, (-.25, -.17, .01), (-.25 + t, .19, .3), "appliance"); B(bm, (.11 - t, -.17, .01), (.25, .19, .3), "appliance")
    B(bm, (-.25, .19 - t, .01), (.25, .19, .3), "appliance")
    B(bm, (-.25 + t, -.17, .01 + t), (.11 - t, .19 - t, .0251), "porcelain")                  # cavity floor
    for (a, b) in (((-.25 + t, -.17, .025), (-.25 + t + .001, .19 - t, .3 - t)), ((.11 - t - .001, -.17, .025), (.11 - t, .19 - t, .3 - t)),
                   ((-.25 + t, .19 - t - .001, .025), (.11 - t, .19 - t, .3 - t)), ((-.25 + t, -.17, .3 - t - .001), (.11 - t, .19 - t, .3 - t))):
        B(bm, a, b, "porcelain")
    cyl(bm, (-.07, .01, .065), .13, .006, "Z", "glass", 16)                                   # glass plate at 0.07, empty
    cyl(bm, (-.07, .01, .04), .03, .03, "Z", "plastic_grey", 8)
    for x in (-.21, .21):
        for y in (-.13, .15): B(bm, (x - .02, y - .02, 0), (x + .02, y + .02, .01), "black")
    B(bm, (.11, -.19, .01), (.25, -.17, .3), "plastic_grey")                                  # control panel, unchanged
    B(bm, (.14, -.193, .24), (.22, -.19, .275), "black"); B(bm, (.15, -.195, .25), (.21, -.193, .265), "led_green")
    for rr in range(4):
        for c in range(3): B(bm, (.135 + c*.03, -.193, .08 + rr*.035), (.16 + c*.03, -.19, .105 + rr*.035), "plastic_beige")
    # door, swung about 100 degrees on the left hinge
    bef = set(bm.verts)
    B(bm, (-.25, -.19, .01), (.11, -.17, .3), "appliance")
    B(bm, (-.22, -.192, .05), (.06, -.19, .26), "black")
    for k in range(6): B(bm, (-.21, -.193, .07 + k*.03), (.05, -.192, .075 + k*.03), "slab")
    B(bm, (-.22, -.17, .05), (.06, -.168, .26), "black")
    B(bm, (.085, -.21, .06), (.1, -.19, .25), "silver")
    around(bm, bef, hinge(-.25, -.19, math.radians(-100)))
item("microwave_open", microwave_open, "props_loot")

# ---------------- shower_head: same pivot as bathtub (0.8 x 1.6, back end +Y here = Unity -Z) ----------------
RX, RY, RZ = .42, .82, 1.95                                                                     # rail around the whole tub
def shower(bm):
    cyl(bm, (0, .78, 1.05), .012, 1.1, "Z", "silver", 8)                                       # pipe up the back end, from the taps
    cyl(bm, (0, .78, .5), .03, .02, "Y", "silver", 8)                                          # escutcheon
    cyl_between(bm, (0, .78, 1.6), (0, .78, 2.05), .012, "silver", 8)
    cyl_between(bm, (0, .78, 2.05), (0, .5, 2.08), .012, "silver", 8)                         # arm over the tub
    cyl_between(bm, (0, .5, 2.08), (0, .44, 2.03), .012, "silver", 8)
    cyl(bm, (0, .42, 2.0), .05, .03, "Z", "silver", 12)                                          # head at 2.0 high, 0.42 behind the middle
    cyl(bm, (0, .42, 1.984), .045, .003, "Z", "metal", 12)
    for k in range(7): cyl(bm, (.025*math.cos(k*pi/3.5)*(k > 0), .42 + .025*math.sin(k*pi/3.5)*(k > 0), 1.982), .004, .002, "Z", "black", 4)
    # curtain rail round the whole tub (rounded rectangle) and ceiling/wall stays
    corners = [(-RX, -RY), (RX, -RY), (RX, RY), (-RX, RY)]
    for a, b in zip(corners, corners[1:] + corners[:1]): cyl_between(bm, (a[0], a[1], RZ), (b[0], b[1], RZ), .01, "silver", 6)
    for x, y in corners: cyl(bm, (x, y, RZ), .014, .03, "Z", "silver", 6)
    for x in (-RX, RX): cyl(bm, (x, RY, RZ + .0), .012, .02, "Y", "silver", 6)
sh = item("shower_head", shower, "props_furniture")
def curtain(bm):                                                                                # pushed to the back end, bunched
    for k in range(10):                                                                          # rings
        cyl(bm, (RX - .02, .45 + k*.04, RZ - .02), .02, .006, "Y", "silver", 6) if False else None
    n = 9
    for k in range(n):
        x = -RX + .01 + k*(2*RX - .02)/(n - 1)
        cyl(bm, (x, RY - .03, (RZ - .03 + .6)/2), .045, RZ - .03 - .6, "Z", "curtain", 6)     # folds hanging along the back end
    B(bm, (-RX, RY - .055, .6), (RX, RY - .02, RZ - .03), "curtain")
    for k in range(n): cyl(bm, (-RX + .01 + k*(2*RX - .02)/(n - 1), RY, RZ), .016, .006, "X", "silver", 6)   # hooks
child_c = obj("shower_head_curtain", curtain, MP); child_c.parent = sh
report_and_export(ITEMS, OUT)
