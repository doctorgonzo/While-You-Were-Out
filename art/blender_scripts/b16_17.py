"""Art brief 16 (corkboard, tape_shelf, vhs_tape) and brief 17 (arcade_cabinet with a closed black bezel).
Front -Y here = Unity +Z. Run: python3 b16_17.py <out_dir>"""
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

# ---- corkboard 0.9 x 0.6 x 0.04: pivot middle of the back ----
def corkboard(bm):
    B(bm, (-.45, -.02, -.3), (.45, 0, .3), "oak")                                          # backing board
    for (x0, z0, x1, z1) in ((-.45, .27, .45, .3), (-.45, -.3, .45, -.27), (-.45, -.27, -.42, .27), (.42, -.27, .45, .27)):
        B(bm, (x0, -.04, z0), (x1, 0, z1), "door")                                           # wood frame
    B(bm, (-.42, -.032, -.27), (.42, -.0, .27), "oak") if False else None
    B(bm, (-.42, -.033, -.27), (.42, -.02, .27), "splinter")                                # cork
    r = random.Random(16)
    pins = []
    cards = [(-.28, .12, 0), (-.05, .14, 0), (.2, .1, 6), (-.2, -.12, 0), (.1, -.1, 0), (.3, -.14, 0)]
    for k, (x, z, tilt) in enumerate(cards):                                                 # blank index cards
        bef = set(bm.verts); B(bm, (-.075, -.0015, -.045), (.075, 0, .045), "porcelain")
        for j in range(3): B(bm, (-.065, -.0017, .028 - j*.02), (.065, -.0015, .03 - j*.02), "blanket") if j == 0 else None   # just the red-ish top rule? keep blank: one blue rule only
        around(bm, bef, Matrix.Translation((x, -.034, z)) @ Matrix.Rotation(math.radians(tilt), 4, "Y"))
        px, pz = x + (.03*math.sin(math.radians(tilt)) if tilt else 0), z + .035
        cyl(bm, (px, -.04, pz), .008, .01, "Y", ["red", "hazard", "blanket", "leaf"][k % 4], 8); cyl(bm, (px, -.036, pz), .002, .006, "Y", "silver", 4)
        pins.append((px, pz))
    a, b = pins[0], pins[4]                                                                 # red string between two of them
    cyl_between(bm, (a[0], -.045, a[1]), (b[0], -.045, b[1]), .002, "red", 4)
item("corkboard", corkboard, "props_furniture")

# ---- tape_shelf 0.6 wide x 1.1 high x 0.2 deep: four rows of VHS on end, spines out, uneven ----
TW, TH, TD = .025, .19, .105                                                                 # a tape on end: 0.025 wide, 0.19 tall, 0.105 deep
def tape_shelf(bm):
    for x in (-.3, .285): B(bm, (x, -.1, 0), (x + .015, .1, 1.1), "oak")                   # sides
    B(bm, (-.3, .085, 0), (.3, .1, 1.1), "fence_wood")                                       # back
    shelves = [.03, .3, .57, .84]
    for z in shelves + [1.085]: B(bm, (-.285, -.1, z - .015), (.285, .085, z), "oak")
    B(bm, (-.3, -.1, 0), (.3, -.09, .03), "oak")
    r = random.Random(11)
    for row, z in enumerate(shelves):
        fill = [1.0, .55, .8, .35][row]                                                      # some rows half empty
        x = -.28; n_max = int(.56/TW*fill)
        for k in range(n_max):
            lean = (k == n_max - 1 and fill < .9)
            bef = set(bm.verts)
            B(bm, (0, -TD/2, 0), (TW - .001, TD/2, TH), "black")                            # the tape box/spine
            B(bm, (.0005, -TD/2 - .0005, .03), (TW - .0015, -TD/2, .16), "porcelain")         # blank white spine label
            M = Matrix.Translation((x, -.01, z))
            if lean: M = Matrix.Translation((x + .055, -.01, z)) @ Matrix.Rotation(math.radians(-16), 4, "Y")   # base slid out, top resting on its neighbour
            around(bm, bef, M)
            x += TW + (r.uniform(0, .004) if not lean else 0)
            if x > .26: break
item("tape_shelf", tape_shelf, "props_furniture")

# ---- vhs_tape 0.19 x 0.105 x 0.025, lying flat, label on top (+Z), flap at the back (+Y here = Unity -Z) ----
def vhs(bm):
    W, D, H = .19, .105, .025
    B(bm, (-W/2, -D/2, -H/2), (W/2, D/2, H/2), "black")
    B(bm, (-.07, -.035, H/2), (.07, .02, H/2 + .0006), "porcelain")                           # blank label on top
    B(bm, (-.06, -D/2 - .0005, -.006), (.06, -D/2, .008), "plastic_grey")                    # window strip on the front edge...
    for x in (-.045, .045):                                                                   # ...with the two reels behind it
        cyl(bm, (x, -D/2 - .0006, .001), .009, .0004, "Y", "porcelain", 10)
        for k in range(6): B(bm, (x - .0008, -D/2 - .0009, .001 - .008), (x + .0008, -D/2 - .0006, .001 + .008), "black") if k == 0 else None
    for k in range(9): B(bm, (-W/2 + .01 + k*.004, -D/2 + .01, -H/2 - .0006), (-W/2 + .012 + k*.004, D/2 - .01, -H/2), "door_dark")   # ridges underneath
    for k in range(9): B(bm, (W/2 - .046 + k*.004, -D/2 + .01, -H/2 - .0006), (W/2 - .044 + k*.004, D/2 - .01, -H/2), "door_dark")
    B(bm, (-W/2 + .008, D/2, -H/2 + .003), (W/2 - .008, D/2 + .0006, H/2 - .003), "door_dark")   # the flap at the back
    B(bm, (-W/2 + .004, -.02, H/2), (-W/2 + .014, .02, H/2 + .0006), "door_dark")             # ridged grip end
    B(bm, (W/2 - .02, D/2 - .01, H/2), (W/2 - .008, D/2 - .002, H/2 + .0006), "red")         # record tab
item("vhs_tape", vhs, "props_loot")

# ---- brief 17: arcade_cabinet, same as brief 3 but with a black bezel closing the gap round the screen ----
def arcade(bm):
    side = [(-.4, 0), (.4, 0), (.4, 1.75), (-.15, 1.75), (-.25, 1.45), (-.1, 1.25), (-.4, 1.0), (-.4, .95)]
    for x0, x1 in ((-.35, -.33), (.33, .35)): extrude_profile(bm, side, x0, x1, 'X', "black", lambda i: "black")
    for x0, x1 in ((-.351, -.35), (.35, .351)):
        B(bm, (x0, -.38, .2), (x1, .35, .35), "storage_orange"); B(bm, (x0, -.38, .38), (x1, .35, .45), "flamingo")
    B(bm, (-.33, -.4, 0), (.33, .4, .02), "black")
    B(bm, (-.33, -.4, .02), (.33, -.38, .95), "black")
    B(bm, (-.1, -.41, .55), (.1, -.4, .7), "metal"); B(bm, (-.04, -.415, .6), (-.02, -.41, .64), "hazard"); B(bm, (.02, -.415, .6), (.04, -.41, .64), "hazard")
    B(bm, (-.33, -.4, .95), (.33, -.1, 1.0), "blanket")                                       # control panel
    for x in (-.18, .12):
        cyl(bm, (x, -.33, 1.03), .008, .06, "Z", "black", 6)
        res = bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=5, radius=.02, matrix=Matrix.Translation((x, -.33, 1.07)))
        paint(bm, list({f for v in res["verts"] for f in v.link_faces}), "red")
        for k in range(3): cyl(bm, (x + .05 + k*.03, -.31, 1.005), .011, .01, "Z", ["hazard", "led_green", "blanket"][k], 8)
    B(bm, (-.33, -.1, 1.0), (.33, .4, 1.45), "black")                                        # solid body behind the screen (no see-through)
    B(bm, (-.33, -.17, 1.45), (.33, .4, 1.75), "black")
    B(bm, (-.31, -.175, 1.5), (.31, -.17, 1.7), "window_lit")
    B(bm, (-.2, -.177, 1.56), (.2, -.175, 1.64), "storage_orange")
    res = bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=5, radius=.03, matrix=Matrix.Translation((0, -.179, 1.6)) @ Matrix.Diagonal((1, .2, 1, 1)))
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), "hazard")
    # black bezel: a tilted frame round the screen, from the control panel up to the marquee and out to both sides
    tilt = Matrix.Translation((0, -.18, 1.27)) @ Matrix.Rotation(math.radians(-28), 4, "X")
    for (x0, z0, x1, z1) in ((-.33, -.21, .33, -.17), (-.33, .17, .33, .26), (-.33, -.17, -.25, .17), (.25, -.17, .33, .17)):
        bef = set(bm.verts); B(bm, (x0, -.004, z0), (x1, .02, z1), "black"); around(bm, bef, tilt)
    bef = set(bm.verts); B(bm, (-.33, .0, -.21), (.33, .3, .26), "black"); around(bm, bef, tilt @ Matrix.Translation((0, .001, 0)))   # back box behind the bezel
ac = item("arcade_cabinet", arcade, "props_loot")
scr = obj("arcade_cabinet_screen", lambda bm: B(bm, (-.25, -.004, -.17), (.25, 0, .17), "black"), screen_mat())
planar_uv(scr); scr.parent = ac; scr.location = (0, -.18, 1.27); scr.rotation_euler.x = math.radians(-28)
report_and_export(ITEMS, OUT)
