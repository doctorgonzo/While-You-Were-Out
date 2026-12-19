"""Art brief 3, parts 1 and 4: headlamp, yard_of_the_month, toolbelt, drone_controller.
Run: python3 tools4.py <out_dir>"""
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
def item(name, build, folder, mat=None): o = obj(name, build, mat or MP); ITEMS.append((name, o, folder)); return o
def child(parent, name, build, loc, mat=None, uv01=False):
    o = obj(name, build, mat or MP); o.parent = parent; o.location = loc
    if uv01: planar_uv(o)
    return o

# ---- headlamp 0.19 x 0.25 x 0.07: elastic strap round the hat, lamp on the forehead (-Y) ----
# Pivot = middle of the strap's loop. The burglar's head (with hat) is 0.17 wide x 0.19 deep at strap height,
# so the strap's inside is a 0.172 x 0.192 ellipse.
RX, RY = .086, .096
def headlamp(bm):
    ellipse_band(bm, RX, RY, -.012, .012, .008, "black", 28)                                  # elastic strap
    for a in (0.0, pi):                                                                         # buckle/adjusters on the sides
        B(bm, (math.cos(a)*(RX + .004) - .006, -.012, -.014), (math.cos(a)*(RX + .004) + .006 + (.004 if a == 0 else -.004), .012, .014), "plastic_grey")
    B(bm, (-.03, -RY - .012, -.03), (.03, -RY - .004, .03), "plastic_grey")                    # mounting plate on the strap
    B(bm, (-.034, -RY - .05, -.025), (.034, -RY - .012, .032), "hazard")                       # lamp housing ('90s yellow)
    cyl(bm, (0, -RY - .05, .004), .026, .012, "Y", "black", 14)                                # bezel
    B(bm, (.02, -RY - .04, .032), (.03, -RY - .02, .036), "black")                             # switch
    cyl(bm, (.0, -RY - .03, -.03), .005, .02, "X", "plastic_grey", 6)                         # tilt hinge
hl = item("headlamp", headlamp, "props_tools")
child(hl, "headlamp_lens", lambda bm: cyl(bm, (0, 0, 0), .02, .004, "Y", "glass", 14), (0, -RY - .058, .004))

# ---- yard_of_the_month 0.7 x 0.08 x 0.9: smug lawn sign on two stakes, text both sides, a rosette ----
def yard_sign(bm):
    for x in (-.25, .25): B(bm, (x - .012, -.008, 0), (x + .012, .008, .55), "fence_wood")    # stakes
    B(bm, (-.35, -.01, .25), (.35, .01, .78), "sign_green")                                    # board
    for s in (-1, 1):
        y0, y1 = (-.013, -.01) if s < 0 else (.01, .013)
        B(bm, (-.33, y0, .27), (.33, y1, .29), "porcelain"); B(bm, (-.33, y0, .74), (.33, y1, .76), "porcelain")   # trim lines
        cell = .019
        for i, (line, z) in enumerate((("YARD", .725), ("OF THE", .58), ("MONTH", .435))):
            c = cell if i != 1 else .015
            block_text(bm, line, 0 if line != "OF THE" else 0, z, c, y0 - (.002 if s < 0 else 0), y1 + (.002 if s > 0 else 0), "gold" if i != 1 else "porcelain", mirror=(s > 0))
    # rosette ribbon on the top right corner, both faces
    for s in (-1, 1):
        y = -.02 if s < 0 else .012
        m = Matrix.Translation((.3, y + .004, .79))
        cyl(bm, (0, 0, 0), .07, .008, "Y", "blanket", 12, extra=m)
        cyl(bm, (0, s*-.002, 0), .05, .008, "Y", "porcelain", 12, extra=m)
        cyl(bm, (0, s*-.004, 0), .032, .008, "Y", "blanket", 12, extra=m)
        cyl(bm, (0, s*-.006, 0), .016, .008, "Y", "gold", 10, extra=m)
        for dx in (-.025, .025):
            B(bm, (.3 + dx - .015, y, .62), (.3 + dx + .015, y + .008, .74), "blanket")
            B(bm, (.3 + dx - .015, y, .62), (.3 + dx + .015, y + .008, .64), "porcelain")
item("yard_of_the_month", yard_sign, "props_outside")

# ---- toolbelt 0.38 x 0.26 x 0.25: leather belt, a pouch each side, a crowbar loop. Pivot = middle of the belt loop ----
BX, BY = .176, .106                                     # body at the Hips bone is 0.35 x 0.21
def toolbelt(bm):
    ellipse_band(bm, BX, BY, -.025, .025, .01, "glove", 32)                                    # dark leather belt
    B(bm, (-.03, -BY - .016, -.022), (.03, -BY - .01, .022), "brass")                          # buckle
    B(bm, (-.02, -BY - .018, -.012), (.02, -BY - .016, .012), "glove")
    for s in (-1, 1):                                                                            # pouches on the front of each hip
        a = -pi/2 + s*.72                                                                        # angle round the belt
        cx, cy = (BX + .02)*math.cos(a), (BY + .025)*math.sin(a)
        m = Matrix.Translation((cx, cy, 0)) @ Matrix.Rotation(a + pi/2, 4, "Z")                  # local -y faces outward
        B(bm, (-.045, -.025, -.2), (.045, .02, .02), "door_dark", mat=m)
        B(bm, (-.04, -.029, -.13), (.04, -.025, .0), "oak", mat=m)                               # pocket flap
        B(bm, (-.012, -.031, -.06), (.012, -.029, -.04), "brass", mat=m)                         # snap
        for xx in (-.025, .0, .025): cyl(bm, (xx, 0, .035), .006, .03, "Z", "metal", 6, extra=m)   # tool handles poking out
    # crowbar loop at the back right: a metal ring hanging off a leather tab
    B(bm, (.08, BY + .008, -.06), (.12, BY + .018, .02), "glove")
    torus(bm, .035, .006, "metal", 16, 5, mat=Matrix.Translation((.1, BY + .03, -.095)) @ Matrix.Rotation(pi/2, 4, "Y") @ Matrix.Rotation(pi/2, 4, "X"))
    # trim: rivets
    for a in [k*pi/6 for k in range(12)]:
        cyl(bm, ((BX + .011)*math.cos(a), (BY + .011)*math.sin(a), 0), .004, .003, "X", "brass", 5, extra=Matrix.Rotation(a, 4, "Z"))
item("toolbelt", toolbelt, "props_tools")

# ---- drone_controller 0.25 x 0.18 x 0.1: hobby-shop radio, two sticks, long antenna, small screen ----
def controller(bm):
    B(bm, (-.11, -.06, 0), (.11, .05, .04), "black")                                            # case
    B(bm, (-.125, -.05, .0), (-.08, .03, .035), "plastic_grey"); B(bm, (.08, -.05, 0), (.125, .03, .035), "plastic_grey")  # grips
    for x in (-.06, .06):                                                                         # gimbals and sticks
        cyl(bm, (x, -.01, .041), .022, .004, "Z", "metal", 12)
        cyl(bm, (x, -.01, .055), .003, .03, "Z", "silver", 6); cyl(bm, (x, -.01, .072), .006, .008, "Z", "black", 8)
    for x in (-.1, -.09, .09, .1): B(bm, (x - .003, .02, .04), (x + .003, .035, .05), "silver")   # toggle switches
    B(bm, (-.03, .02, .04), (.03, .045, .043), "plastic_grey")                                  # screen bezel
    B(bm, (-.012, -.045, .04), (.012, -.04, .042), "red")                                       # power LED strip
    cyl(bm, (.09, .045, .045), .006, .012, "Z", "metal", 8)                                      # antenna base
    cyl_between(bm, (.09, .045, .05), (.11, .12, .1), .004, "silver", 6)                       # long telescopic antenna, raked back
    cyl(bm, (.11, .12, .1), .006, .006, "Z", "black", 6)
    B(bm, (-.1, -.045, .03), (-.07, -.035, .04), "hazard")                                     # a strip of tape with a note
dc = item("drone_controller", controller, "props_tools")
child(dc, "drone_controller_screen", lambda bm: B(bm, (-.024, 0, -.009), (.024, .002, .009), "black"),
      (0, .032, .044), screen_mat())
dc.children[0].rotation_euler.x = pi/2 - .0                                                    # screen lies flat, facing up
for o in [dc.children[0]]:
    me = o.data; uv = me.uv_layers.active or me.uv_layers.new()
    xs = [v.co.x for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    for p in me.polygons:
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = ((co.x - min(xs))/(max(xs) - min(xs)), (co.z - min(zs))/(max(zs) - min(zs)))

report_and_export(ITEMS, OUT)
