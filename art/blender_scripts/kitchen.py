"""While You Were Out - kitchen and bathroom (pivot bottom center, front toward -Y = Unity +Z).
Run: python3 kitchen.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def add(name, build): ITEMS.append((name, obj(name, build, MP)))

def open_box(bm, lo, hi, wall, outside, inside, floor_col=None):
    """Box with an open top: floor and four walls."""
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    box(bm, (x0, y0, z0), (x1, y1, z0 + wall), {"+z": floor_col or inside}, outside)
    box(bm, (x0, y0, z0 + wall), (x0 + wall, y1, z1), {"+x": inside}, outside)
    box(bm, (x1 - wall, y0, z0 + wall), (x1, y1, z1), {"-x": inside}, outside)
    box(bm, (x0 + wall, y0, z0 + wall), (x1 - wall, y0 + wall, z1), {"+y": inside}, outside)
    box(bm, (x0 + wall, y1 - wall, z0 + wall), (x1 - wall, y1, z1), {"-y": inside}, outside)

# ---------------- fridge 0.75 x 0.7 x 1.75: top freezer, magnets ----------------
def fridge(bm):
    W, D, H = .375, .3275, 1.75                       # depth incl. handles = 0.7
    B(bm, (-W, -D + .02, .06), (W, D, H), "appliance")
    B(bm, (-W + .02, -D + .04, 0), (W - .02, D - .05, .06), "black")                     # toe kick
    B(bm, (-W + .03, -D + .015, .02), (W - .03, -D + .04, .07), "black")                # grille
    B(bm, (-W, -D, 1.22), (W, -D + .02, H - .01), "appliance")                           # freezer door
    B(bm, (-W, -D, .07), (W, -D + .02, 1.20), "appliance")                               # fridge door
    B(bm, (-W, -D + .005, 1.20), (W, -D + .02, 1.22), "slab")                            # door gap
    for z0, z1 in ((1.30, 1.62), (.75, 1.10)):                                           # handles, right side
        B(bm, (W - .09, -D - .045, z0), (W - .06, -D - .015, z1), "silver")
        for z in (z0 + .01, z1 - .03): B(bm, (W - .09, -D - .015, z), (W - .06, -D, z + .02), "silver")
    for x, z, c in ((-.2, 1.0, "red"), (-.1, .92, "hazard"), (-.24, .78, "blanket"), (.02, 1.04, "leaf"),
                    (-.15, 1.48, "rug_teal"), (.05, .6, "curtain")):                    # magnets
        B(bm, (x - .025, -D - .008, z - .025), (x + .025, -D, z + .025), c)
    B(bm, (-.2, -D - .006, .55), (.0, -D - .001, .72), "porcelain")                       # a note under a magnet
    B(bm, (-.12, -D - .009, .68), (-.08, -D - .006, .72), "red")
add("fridge", fridge)

# ---------------- stove 0.75 x 0.65 x 0.95: coil burners ----------------
def stove(bm):
    W, D = .375, .30                                   # depth incl. knobs and handle = 0.65
    B(bm, (-W, -D + .02, .08), (W, D, .88), "appliance")
    B(bm, (-W + .02, -D + .04, 0), (W - .02, D - .05, .08), "black")
    B(bm, (-W, -D, .88), (W, D, .91), "black")                                           # cooktop
    for x, y, r in ((-.17, -.12, .085), (.17, -.12, .085), (-.17, .14, .07), (.17, .14, .07)):
        cyl(bm, (x, y, .913), r + .02, .006, "Z", "silver", 10)                         # drip pan
        cyl(bm, (x, y, .918), r, .006, "Z", "black", 10)                                 # outer coil
        cyl(bm, (x, y, .9185), r - .014, .006, "Z", "slab", 10)                          # gap
        cyl(bm, (x, y, .919), r*.55, .006, "Z", "black", 8)                              # inner coil
    B(bm, (-W, D - .06, .91), (W, D, .95), "appliance")                                   # low back guard
    B(bm, (-W, -D - .005, .74), (W, -D + .02, .87), "appliance")                         # control panel
    for x in (-.27, -.15, .15, .27): cyl(bm, (x, -D - .02, .805), .025, .03, "Y", "black", 10)
    B(bm, (-.06, -D - .006, .78), (.06, -D, .83), "black"); B(bm, (-.045, -D - .008, .795), (.045, -D - .006, .815), "led_green")  # clock
    B(bm, (-W, -D, .10), (W, -D + .02, .70), "appliance")                                # oven door
    B(bm, (-.22, -D - .003, .26), (.22, -D, .55), "black")                                # oven window
    B(bm, (-.28, -D - .05, .63), (.28, -D - .02, .655), "silver")                         # handle
    for x in (-.25, .25): B(bm, (x - .012, -D - .02, .625), (x + .012, -D, .66), "silver")
add("stove", stove)

# ---------------- counter 1 x 0.6 x 0.9, repeats with no gaps ----------------
def counter_base(bm, sink=False):
    B(bm, (-.5, -.27, .1), (.5, .3, .86), "oak")                                         # cabinet box
    B(bm, (-.5, -.22, 0), (.5, .3, .1), "black")                                         # recessed kick
    B(bm, (-.495, -.29, .68), (.495, -.27, .84), "door")                                 # drawer front(s)
    if not sink: B(bm, (-.003, -.292, .68), (.003, -.27, .84), "door_dark")
    for x0, x1 in ((-.495, -.005), (.005, .495)):                                         # cabinet doors
        B(bm, (x0, -.29, .13), (x1, -.27, .66), "door")
        B(bm, (x0 + .05, -.293, .18), (x1 - .05, -.29, .61), "door_dark")
    for x in ((-.25, .25) if not sink else (0,)):                                         # drawer pulls
        B(bm, (x - .04, -.31, .75), (x + .04, -.29, .77), "brass")
    for x in (-.04, .04):                                                                 # door knobs
        B(bm, (x - .012, -.31, .52), (x + .012, -.29, .56), "brass")
def counter(bm):
    counter_base(bm)
    box(bm, (-.5, -.3, .86), (.5, .3, .9), {"-y": "laminate"}, "laminate")               # flat top, exactly 1 wide
add("counter", counter)

def counter_sink(bm):
    counter_base(bm, sink=True)
    x0, x1, y0, y1 = -.25, .25, -.2, .17                                                 # basin cut-out in the top
    for lo, hi in (((-.5, -.3, .86), (x0, .3, .9)), ((x1, -.3, .86), (.5, .3, .9)),
                   ((x0, -.3, .86), (x1, y0, .9)), ((x0, y1, .86), (x1, .3, .9))):
        B(bm, lo, hi, "laminate")
    open_box(bm, (x0, y0, .70), (x1, y1, .9), .01, "silver", "silver", "metal")          # steel basin
    cyl(bm, (0, -.02, .701 + .005), .03, .01, "Z", "black", 10)                         # drain
    cyl(bm, (0, .23, .93), .022, .06, "Z", "silver", 10)                                 # tap base
    pts = [(0, .23, .96), (0, .23, 1.12), (0, .19, 1.17), (0, .12, 1.16), (0, .08, 1.10)]
    for a, b in zip(pts, pts[1:]): cyl_between(bm, a, b, .014, "silver", 8)
    for x in (-.09, .09):
        cyl(bm, (x, .23, .925), .02, .05, "Z", "silver", 8)
        B(bm, (x - .03, .225, .95), (x + .03, .235, .96), "silver")
add("counter_sink", counter_sink)

# ---------------- toilet 0.45 x 0.7 x 0.8 ----------------
def toilet(bm):
    cyl(bm, (0, -.06, .2), .12, .4, "Z", "porcelain", 12, r2=.14)                        # pedestal
    bowl = Matrix.Translation((0, -.12, .36)) @ Matrix.Scale(1.0, 4, (1, 0, 0)) @ Matrix.Diagonal((1, 1.25, 1, 1))
    cyl(bm, (0, 0, 0), .18, .1, "Z", "porcelain", 14, r2=.17, extra=bowl)                # bowl rim
    seat = Matrix.Translation((0, -.12, .41)) @ Matrix.Diagonal((1, 1.25, 1, 1))
    cyl(bm, (0, 0, 0), .19, .02, "Z", "porcelain", 14, extra=seat)                       # seat
    cyl(bm, (0, 0, 0), .11, .004, "Z", "slab", 14, extra=Matrix.Translation((0, -.13, .421)) @ Matrix.Diagonal((1, 1.3, 1, 1)))
    B(bm, (-.2, .11, .40), (.2, .29, .76), "porcelain")                                   # tank, sitting on the bowl
    B(bm, (-.215, .10, .76), (.215, .29, .8), "porcelain")                                # tank lid
    B(bm, (-.17, .04, .36), (.17, .13, .405), "porcelain")                                # bowl-to-tank neck
    B(bm, (-.2, .095, .66), (-.14, .11, .675), "silver")                                  # flush handle
    B(bm, (-.1, .04, 0), (.1, .26, .38), "porcelain")                                     # back of the base
    for x in (-.11, .11): cyl(bm, (x, .05, .01), .02, .02, "Z", "porcelain", 6)          # bolt caps
add("toilet", toilet)

# ---------------- bathtub 0.8 x 1.6 x 0.55 ----------------
def bathtub(bm):
    open_box(bm, (-.4, -.8, 0), (.4, .8, .55), .07, "porcelain", "porcelain", "porcelain")
    B(bm, (-.33, -.73, .07), (.33, .73, .072), "porcelain")
    cyl(bm, (0, .62, .074), .03, .006, "Z", "silver", 10)                                # drain
    pts = [(0, .77, .42), (0, .72, .45), (0, .68, .43)]                                  # spout
    for a, b in zip(pts, pts[1:]): cyl_between(bm, a, b, .016, "silver", 8)
    for x in (-.1, .1):
        cyl(bm, (x, .77, .5), .022, .02, "Y", "silver", 8)
add("bathtub", bathtub)

# ---------------- bathroom_sink 0.55 x 0.45 x 0.85, on a pedestal ----------------
def bathroom_sink(bm):
    cyl(bm, (0, .06, .02), .13, .04, "Z", "porcelain", 12)
    cyl(bm, (0, .06, .37), .075, .66, "Z", "porcelain", 12, r2=.11)                      # pedestal
    x0, x1, y0, y1 = -.17, .17, -.17, .1
    for lo, hi in (((-.275, -.225, .70), (x0, .225, .85)), ((x1, -.225, .70), (.275, .225, .85)),
                   ((x0, -.225, .70), (x1, y0, .85)), ((x0, y1, .70), (x1, .225, .85))):
        B(bm, lo, hi, "porcelain")
    open_box(bm, (x0, y0, .70), (x1, y1, .85), .008, "porcelain", "porcelain", "porcelain")
    cyl(bm, (0, -.04, .711), .02, .006, "Z", "silver", 8)
    cyl(bm, (0, .17, .87), .018, .04, "Z", "silver", 8)                                  # tap
    cyl_between(bm, (0, .17, .89), (0, .11, .89), .012, "silver", 8)
    for x in (-.1, .1): cyl(bm, (x, .17, .865), .02, .03, "Z", "silver", 8)
add("bathroom_sink", bathroom_sink)

# ---------------- washing_machine 0.7 x 0.7 x 1.05, top loader ----------------
def washer(bm):
    W, D = .35, .35
    B(bm, (-W, -D, .06), (W, D, .90), "porcelain")
    B(bm, (-W + .03, -D + .03, 0), (W - .03, D - .03, .06), "black")
    B(bm, (-W, .17, .90), (W, D, 1.05), "porcelain")                                     # back console
    for x in (-.24, .2): cyl(bm, (x, .165, .985), .035, .03, "Y", "silver", 10)          # dials
    B(bm, (-.12, .168, .95), (.1, .171, 1.02), "black")
    B(bm, (-.3, -.31, .90), (.3, .13, .905), "slab")                                     # lid seam
    B(bm, (-.29, -.30, .90), (.29, .12, .912), "porcelain")                              # lid
    B(bm, (-.06, -.305, .912), (.06, -.27, .92), "plastic_grey")                         # lid grip
    B(bm, (-.2, -D - .003, .7), (.2, -D, .74), "blanket")                                # brand stripe
add("washing_machine", washer)

# ---------------- export ----------------
bpy.context.view_layer.update()
d = f"{OUT}/props_furniture"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    if not root.children:                                         # pivot: centered on the footprint, at the bottom
        vs = root.data.vertices
        cx = (min(v.co.x for v in vs) + max(v.co.x for v in vs)) / 2
        cy = (min(v.co.y for v in vs) + max(v.co.y for v in vs)) / 2
        root.data.transform(Matrix.Translation((-cx, -cy, 0))); bpy.context.view_layer.update()
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    size = [round(h - l, 3) for h, l in zip(hi, lo)]
    print(f"{name:16s} tris={sum(tris(o) for o in objs):4d} size={size} min={lo}")
    export(d, name, objs)
