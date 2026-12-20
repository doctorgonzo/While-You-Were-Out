"""Art briefs 4, 5 and 6: workbench set, sawn wall, police tape, traps, wall boxes, tools, piano, paint can, gas mask.
Run: python3 b4_6.py <out_dir>"""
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
def item(name, build, folder, mat=None): o = obj(name, build, mat or MP); ITEMS.append((name, o, folder)); return o
def child(parent, name, build, loc, mat=None):
    o = obj(name, build, mat or MP); o.parent = parent; o.location = loc; return o
def sphere(bm, c, r, col, scale=(1, 1, 1), seg=10, rings=6, mat=None):
    M = (mat or Matrix.Identity(4)) @ Matrix.Translation(c) @ Matrix.Diagonal((*scale, 1))
    res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=r, matrix=M)
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), col)
def xform_new(bm, before, M):
    """Apply M to every vertex added since `before` (a set of verts)."""
    bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in before])
def text_box(bm, s, cx, z_top, cell, y_face, col, depth=.002, facing=-1, mirror=False):
    y0, y1 = (y_face - depth, y_face) if facing < 0 else (y_face, y_face + depth)
    block_text(bm, s, cx, z_top, cell, y0, y1, col, mirror=mirror)

# ============================== BRIEF 4 ==============================
# ---- workbench 1.8 x 0.6 x 0.9: top flat, clear, exactly 0.9 ----
def workbench(bm):
    B(bm, (-.9, -.3, .84), (.9, .3, .9), "fence_wood")                                         # thick top
    for x in (-.85, .85):
        for y in (-.25, .25): B(bm, (x - .045, y - .045, 0), (x + .045, y + .045, .84), "door")   # 4x4 legs
    B(bm, (-.8, -.27, .74), (.8, -.25, .84), "door"); B(bm, (-.8, .25, .74), (.8, .27, .84), "door")    # aprons
    B(bm, (-.85, -.26, .13), (.85, .26, .16), "splinter")                                      # low shelf
    for x in (-.85, .85): B(bm, (x - .04, -.25, .1), (x + .04, .25, .13), "door")
    for x, d in ((-.6, .2), (.1, .35), (.55, -.15)):                                            # scuffs on the front edge (flat)
        B(bm, (x, -.301, .85), (x + d*.3 + .05, -.3, .88), "oak")
    # character on the low shelf
    for x, col in ((-.7, "blanket"), (-.52, "porcelain")):                                      # two paint cans
        cyl(bm, (x, .0, .26), .08, .2, "Z", "metal_light", 12); cyl(bm, (x, 0, .25), .081, .1, "Z", col, 12)
        cyl(bm, (x, -.06, .37), .02, .02, "Y", col, 6)                                         # a drip on the lid edge
    B(bm, (-.25, -.12, .16), (.05, .06, .34), "wood_tv")                                        # old radio
    B(bm, (-.23, -.121, .2), (-.03, -.12, .3), "black"); cyl(bm, (.0, -.12, .25), .02, .01, "Y", "silver", 8)
    cyl_between(bm, (.03, .05, .34), (.15, .1, .55), .004, "silver", 4)                         # antenna
    cyl(bm, (.35, .05, .25), .07, .18, "Z", "cash", 12); cyl(bm, (.35, .05, .345), .072, .01, "Z", "silver", 12)   # coffee can of screws
    for k in range(6): cyl(bm, (.33 + (k % 3)*.02, .04 + (k//3)*.02, .355), .006, .02, "Z", "silver", 4)
    B(bm, (.55, -.2, .16), (.8, .1, .19), "splinter"); B(bm, (.57, -.18, .19), (.78, .08, .21), "splinter")   # scrap boards
item("workbench", workbench, "props_storage")

# ---- pegboard 1.8 x 0.05 x 0.95: wall-hung, pivot centre of the back; nothing sticks out more than 0.03 ----
def pegboard(bm):
    for x in (-.88, .88): B(bm, (x - .02, -.02, -.475), (x + .02, 0, .475), "door")             # spacer battens
    B(bm, (-.9, -.035, -.475), (.9, -.02, .475), "splinter")                                     # board
    for k in range(-8, 9):                                                                       # holes (dark dots, very slightly proud)
        for j in range(-4, 5):
            x, z = k*.1, j*.1
            B(bm, (x - .005, -.0355, z - .005), (x + .005, -.035, z + .005), "door_dark")
    # painted outlines of tools that are gone (no depth)
    def outline(pts, col="black"):
        for a, b in zip(pts, pts[1:] + pts[:1]):
            cyl_between(bm, (a[0], -.0358, a[1]), (b[0], -.0358, b[1]), .006, col, 4)
    outline([(-.75, .3), (-.45, .3), (-.45, .36), (-.75, .36)])                                  # a hammer handle...
    outline([(-.5, .25), (-.4, .25), (-.4, .42), (-.5, .42)])                                    # ...and its head
    outline([(-.2, -.3), (-.16, -.3), (-.16, .2), (-.2, .2)])                                    # a screwdriver
    outline([(.25, .1), (.55, .1), (.55, .2), (.25, .2)])                                        # a level
    outline([(.62, -.35), (.68, -.35), (.68, .05), (.62, .05)])                                   # wrench
    for x, z in ((-.65, -.1), (-.3, .05), (.05, -.2), (.4, -.1), (.75, .3)):                    # pegs: short hooks, under 0.03 out
        cyl(bm, (x, -.045, z), .004, .02, "Y", "silver", 4)
        cyl(bm, (x, -.054, z + .01), .004, .02, "Z", "silver", 4)
    B(bm, (-.9, -.05, -.475), (-.86, -.035, .475), "door"); B(bm, (.86, -.05, -.475), (.9, -.035, .475), "door")   # thin frame
item("pegboard", pegboard, "props_storage")

# ---- work_light 1.3 x 0.12 x 0.5: shop light on two cords, pivot top centre; tube = child work_light_lamp ----
def work_light(bm):
    for x in (-.45, .45):
        cyl(bm, (x, 0, -.02), .02, .04, "Z", "metal", 6)                                         # ceiling hooks
        cyl(bm, (x, 0, -.21), .003, .38, "Z", "black", 4)                                        # chains/cords
    prof = [(-.06, -.4), (-.045, -.43), (.045, -.43), (.06, -.4), (.05, -.4), (.035, -.42), (-.035, -.42), (-.05, -.4)]   # (y, z) shade, open below
    extrude_profile(bm, prof, -.65, .65, 'X', "metal_light", lambda i: "metal_light")
    for x in (-.62, .62): B(bm, (x - .015, -.04, -.47), (x + .015, .04, -.42), "plastic_grey")   # tube sockets
    cyl_between(bm, (.55, 0, -.42), (.7, .0, -.5), .004, "black", 4) if False else None
wl = item("work_light", work_light, "props_storage")
child(wl, "work_light_lamp", lambda bm: cyl(bm, (0, 0, 0), .015, 1.22, "X", "window_lit", 8), (0, 0, -.46))

# ---- wall_plain_sawn 1 x 0.2 x 3: hole 0.7 x 2.1 from the floor, rough edges, two cut studs ----
rnd = random.Random(14)
def sawn_edge(x_side):
    """Points up one side of the hole, jitter only into the wall (never into the hole)."""
    pts = []; z = BB
    while z < OH - .05:
        pts.append((x_side*(OW/2 + rnd.uniform(0, .03)), z)); z += rnd.uniform(.08, .16)
    return pts
OW, OH = .7, 2.1
def sawn_wall(bm):
    left = sawn_edge(-1); right = sawn_edge(1)[::-1]
    top = [(x, OH + rnd.uniform(0, .03)) for x in [-.3 + k*.1 for k in range(7)]]
    outline = [(-.5, BB), (-OW/2, BB)] + left + [(-OW/2, OH)] + top + [(OW/2, OH)] + right + [(OW/2, BB), (.5, BB), (.5, H), (-.5, H)]
    slab_xz(bm, outline, [], -T/2, T/2, "paint", "paint", "slab")                                # cut faces show grey board
    for a, b in ((-.5, -OW/2), (OW/2, .5)):
        B(bm, (a, -T/2, 0), (b, T/2, BB), "trim")                                                # baseboard stays on the sides
    for s in (-1, 1):                                                                              # cut ends of two studs, 0.02 into the hole
        x0 = s*OW/2
        B(bm, (min(x0, x0 - s*.02), -.045, BB), (max(x0, x0 - s*.02), .045, OH), "fence_wood")
        for k in range(5):                                                                          # torn drywall flaps on both faces, < 0.03 in
            z = .4 + k*.35 + rnd.uniform(-.05, .05); w = rnd.uniform(.06, .12)
            for y in (-T/2, T/2 - .006):
                B(bm, (min(x0, x0 - s*.025), y, z), (max(x0, x0 - s*.025), y + .006, z + w), "paint")
    B(bm, (-OW/2, -.045, OH - .02), (OW/2, .045, OH), "fence_wood")                              # cut header plate
item("wall_plain_sawn", sawn_wall, "building")

def sawn_debris(bm):
    r = random.Random(3)
    for k in range(9):                                                                              # sawdust piles, flat
        sphere(bm, (r.uniform(-.4, .4), r.uniform(-.4, .4), 0), r.uniform(.06, .14), "splinter", (1, 1, .12), 8, 4)
    for k in range(8):                                                                              # drywall scraps, lying flat-ish
        x, y = r.uniform(-.38, .38), r.uniform(-.38, .38); w, d = r.uniform(.06, .18), r.uniform(.05, .14)
        bef = set(bm.verts)
        B(bm, (-w/2, -d/2, 0), (w/2, d/2, .012), "paint" if k % 2 else "slab")
        xform_new(bm, bef, Matrix.Translation((x, y, .006)) @ Matrix.Rotation(r.uniform(0, pi), 4, "Z") @ Matrix.Rotation(r.uniform(-.15, .15), 4, "X"))
    for x, y, a in ((-.2, -.3, .4), (.25, .28, -.7)):                                              # two short stud offcuts
        bef = set(bm.verts); B(bm, (-.1, -.02, 0), (.1, .02, .09), "fence_wood")
        xform_new(bm, bef, Matrix.Translation((x, y, 0)) @ Matrix.Rotation(a, 4, "Z") @ Matrix.Rotation(pi/2, 4, "X") @ Matrix.Translation((0, .045, .02)))
item("wall_plain_sawn_debris", sawn_debris, "building")

# ---- police_tape_door 1.15 x 0.04 x 1.1: three strips, POLICE LINE, pivot bottom centre of the doorway ----
def tape_strip(bm, x0, z0, x1, z1, y):
    L = math.hypot(x1 - x0, z1 - z0); a = math.atan2(z1 - z0, x1 - x0)
    bef = set(bm.verts)
    B(bm, (-L/2, -.004, -.035), (L/2, 0, .035), "hazard")
    for cx in (0,):
        block_text(bm, "POLICE LINE", cx, .0245, .007, -.0055, -.004, "black")
    for e in (-1, 1): B(bm, (-L/2, -.0045, e*.031 - .002), (L/2, -.004, e*.031 + .002), "black")  # edge stripes
    xform_new(bm, bef, Matrix.Translation(((x0 + x1)/2, y, (z0 + z1)/2)) @ Matrix.Rotation(-a, 4, "Y"))
def police_tape(bm):
    tape_strip(bm, -.54, 1.0, .54, 1.95, -.002)                                                    # crossed X...
    tape_strip(bm, -.54, 1.95, .54, 1.0, -.012)
    tape_strip(bm, -.575, 1.45, .575, 1.5, -.022)                                                 # ...and one across, slightly sagging
    for x, z in ((-.54, 1.0), (.54, 1.95), (-.54, 1.95), (.54, 1.0), (-.56, 1.45), (.56, 1.5)):
        B(bm, (x - .02, -.04, z - .025), (x + .02, -.03, z + .025), "plastic_beige")             # duct tape tabs on the wall
item("police_tape_door", police_tape, "props_outside")

# ============================== BRIEF 5 ==============================
def hazard_band(bm, x0, x1, z0, z1, y, n=8):
    """Yellow and black diagonal stripes on a front face at y."""
    w = (x1 - x0)/n
    for k in range(n):
        col = "hazard" if k % 2 == 0 else "black"
        xa = x0 + k*w
        vs = [(xa, z0), (min(xa + w, x1), z0), (min(xa + w + (z1 - z0)*.5, x1), z1), (min(xa + (z1 - z0)*.5, x1), z1)]
        v = [bm.verts.new((x, y, z)) for x, z in vs]; v2 = [bm.verts.new((x, y - .003, z)) for x, z in vs]
        fs = [bm.faces.new(v[::-1]), bm.faces.new(v2)] + [bm.faces.new((v[i], v[(i + 1) % 4], v2[(i + 1) % 4], v2[i])) for i in range(4)]
        bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, col)
def slam_frame(bm):
    for s in (-1, 1):                                                                               # U-channel rails both sides, both faces of the wall
        xo, xi = s*.43, s*.35
        B(bm, (min(xo, xi), -.15, 0), (max(xo, xi), -.11, 2.1), "metal")
        B(bm, (min(xo, xi), .11, 0), (max(xo, xi), .15, 2.1), "metal")
        B(bm, (min(xo, s*.39), -.11, 0), (max(xo, s*.39), .11, 2.1), "metal")
        B(bm, (min(xi, s*.355), -.06, 0), (max(xi, s*.355), -.045, 2.1), "black"); B(bm, (min(xi, s*.355), .045, 0), (max(xi, s*.355), .06, 2.1), "black")  # guide slot lips
        for z in (.3, 1.0, 1.7):
            for y in (-.151, .15): cyl(bm, (s*.39, y + (.0005 if y > 0 else -.0005), z), .012, .004, "Y", "silver", 6)   # bolts
    B(bm, (-.43, -.15, 2.1), (.43, .15, 2.25), "metal_light")                                     # housing the door drops from
    B(bm, (-.35, -.06, 2.095), (.35, .06, 2.1), "black")                                          # slot underneath
    hazard_band(bm, -.43, .43, 2.13, 2.22, -.15); hazard_band(bm, -.43, .43, 2.13, 2.22, .153)
    for x in (-.38, .38): cyl(bm, (x, -.152, 2.175), .014, .004, "Y", "red", 6)
item("slam_door_frame", slam_frame, "props_traps")
def slam_panel(bm):
    B(bm, (-.35, -.025, -2.1), (.35, .025, 0), "metal")
    for k in range(20):
        z = -2.05 + k*.1
        for y in (-.04, .025): B(bm, (-.34, y, z - .015), (.34, y + .015, z + .015), "metal_light")
    hazard_band(bm, -.35, .35, -2.1, -1.98, -.04, 6); hazard_band(bm, -.35, .35, -2.1, -1.98, .043, 6)
item("slam_door_panel", slam_panel, "props_traps")

def trapdoor(bm):
    box(bm, (0, -.495, -.04), (.49, .495, 0), {"+z": "carpet", "-z": "fence_wood"}, "slab")        # top matches floor_plain
    for y in (-.3, .3):                                                                              # hinges under the hinge edge
        B(bm, (0, y - .05, -.045), (.07, y + .05, -.04), "metal"); cyl(bm, (.008, y, -.052), .008, .1, "Y", "metal", 6)
    B(bm, (.42, -.04, -.05), (.47, .04, -.04), "metal"); B(bm, (.44, -.01, -.06), (.46, .01, -.05), "silver")   # latch
    for y in (-.4, 0, .4): B(bm, (.03, y - .03, -.06), (.4, y + .03, -.04), "fence_wood")           # cleats
item("trapdoor_flap", trapdoor, "props_traps")

def peg(bm):
    cyl(bm, (0, 0, .055), .006, .09, "Z", "metal", 6, r2=.006)
    cyl(bm, (0, 0, .005), .001, .01, "Z", "metal", 6, r2=.006)                                     # point
    cyl(bm, (0, 0, .11), .006, .02, "Z", "metal", 6)
    torus(bm, .012, .003, "silver", 10, 4, mat=Matrix.Translation((0, 0, .128)) @ Matrix.Rotation(pi/2, 4, "X"))   # eyelet
item("tripwire_peg", peg, "props_traps")

def deadbolt(bm):
    B(bm, (-.05, -.012, -.07), (.05, 0, .07), "brass")                                              # plate (rounded look via chamfer box)
    cyl(bm, (0, -.025, -.025), .03, .026, "Y", "brass", 14)                                         # cylinder
    B(bm, (-.003, -.039, -.04), (.003, -.038, -.015), "black"); cyl(bm, (0, -.0385, -.02), .006, .001, "Y", "black", 6)   # keyhole
    cyl(bm, (0, -.03, .035), .022, .02, "Y", "brass", 12); B(bm, (-.004, -.04, .02), (.004, -.03, .05), "brass")   # thumb turn
    for z in (-.06, .06): cyl(bm, (0, -.0125, z), .005, .002, "Y", "silver", 6)
item("deadbolt", deadbolt, "props_traps")

# ---- boxes on the wall: 0.24 x 0.07 x 0.3, pivot centre of the back ----
def gear(word, body, extra=None, w=.24, d=.07, h=.3):
    def build(bm):
        B(bm, (-w/2, -d, -h/2), (w/2, 0, h/2), body)
        B(bm, (-w/2 + .01, -d - .004, -h/2 + .01), (w/2 - .01, -d, -h/2 + .015), "black")          # lid seam lines (thin, top and bottom)
        B(bm, (-w/2 + .01, -d - .004, h/2 - .015), (w/2 - .01, -d, h/2 - .01), "black")
        for x in (-w/2 + .02, w/2 - .02):
            for z in (-h/2 + .025, h/2 - .025): cyl(bm, (x, -d - .002, z), .006, .004, "Y", "silver", 6)   # screws
        cell = min(.0055, (w - .05)/(len(word)*6 - 1))
        lw = text_width(word, cell) + .02
        B(bm, (-lw/2, -d - .003, h/2 - .03 - 7*cell - .01), (lw/2, -d, h/2 - .03), "porcelain")    # label plate up top
        text_box(bm, word, 0, h/2 - .035, cell, -d - .003, "black")
        if extra: extra(bm, w, d, h)
    return build
def pipes(n):
    def f(bm, w, d, h):
        for x in ([-.05, .05] if n == 2 else [0]):
            cyl(bm, (x, -d/2, h/2 + .05), .014, .1, "Z", "metal_light", 8)
            cyl(bm, (x, -d/2, h/2 + .005), .02, .01, "Z", "silver", 8)
    return f
def clock(bm, w, d, h):
    cx, cz = -.085, .0                                                                              # little clock face, left side
    cyl(bm, (cx, -d - .006, cz), .026, .012, "Y", "porcelain", 14)
    cyl(bm, (cx, -d - .0125, cz), .028, .001, "Y", "black", 14) if False else None
    B(bm, (cx - .002, -d - .014, cz), (cx + .002, -d - .012, cz + .018), "black"); B(bm, (cx, -d - .014, cz - .002), (cx + .014, -d - .012, cz + .002), "black")
    cyl(bm, (.085, -d/2, h/2 + .01), .012, .02, "Z", "silver", 8)                                   # winding knob on top
def bulb_x(bm, w, d, h):
    sphere(bm, (-.085, -d - .004, .02), .02, "window_lit", (1, .3, 1.2), 8, 5)                     # bulb, left side...
    B(bm, (-.092, -d - .006, -.01), (-.078, -d - .002, .005), "silver")
    for a in (.8, -.8):                                                                               # ...crossed out
        bef = set(bm.verts); B(bm, (-.035, -.003, -.004), (.035, 0, .004), "red")
        xform_new(bm, bef, Matrix.Translation((-.085, -d - .008, .01)) @ Matrix.Rotation(a, 4, "Y"))
def gas_extra(bm, w, d, h):
    cyl(bm, (.075, -d/2, h/2 + .05), .025, .1, "Y" if False else "Z", "bin_green", 10)               # small green canister standing on top
    cyl(bm, (.075, -d/2, h/2 + .105), .01, .01, "Z", "brass", 8)
    B(bm, (-.1, -d + .01, h/2), (.02, -.01, h/2 + .015), "metal")                                   # nozzle grille on top
    for k in range(5): B(bm, (-.09 + k*.025 - .004, -d + .015, h/2 + .015), (-.09 + k*.025 + .004, -.015, h/2 + .017), "black")
def sensor_extra(bm, w, d, h):
    bef = set(bm.verts)
    res = bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=6, radius=.04)
    for v in res["verts"]:
        if v.co.y > 0: v.co.y = 0                                                                     # half dome
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), "glass")
    xform_new(bm, bef, Matrix.Translation((0, -d, h/2 + .0)) @ Matrix.Diagonal((1, .8, 1, 1)))      # lens dome on the top edge
    cyl(bm, (0, -d - .001, h/2 - .0), .045, .004, "Y", "porcelain", 12)
gears = [("gear_switch", "SWITCH", "metal", None), ("gear_timer", "TIMER", "metal", clock), ("gear_both", "BOTH", "bin_green", pipes(2)),
         ("gear_not", "NOT", "bin_green", pipes(1)), ("gear_blackout", "LIGHTS", "plastic_beige", bulb_x),
         ("gear_gas", "GAS", "bin_green", gas_extra), ("gear_sensor", "MOTION", "plastic_beige", sensor_extra)]
for name, word, col, ex in gears: item(name, gear(word, col, ex), "props_security")
def breaker_extra(bm, w, d, h):
    for z in (h/2 - .12, -h/2 + .05): cyl(bm, (-w/2 + .008, -d - .005, z), .008, .06, "Z", "silver", 6)   # cover hinges, left
    B(bm, (w/2 - .03, -d - .008, -.03), (w/2 - .015, -d, .03), "silver")                             # cover catch
    P = [(.12, h/2 - .05), (.17, h/2 - .14), (.07, h/2 - .14)]                                        # yellow warning sticker, top right
    v = [bm.verts.new((x, -d - .004, z)) for x, z in P]; v2 = [bm.verts.new((x, -d - .001, z)) for x, z in P]
    fs = [bm.faces.new(v[::-1]), bm.faces.new(v2)] + [bm.faces.new((v[i], v[(i + 1) % 3], v2[(i + 1) % 3], v2[i])) for i in range(3)]
    bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, "hazard")
    B(bm, (.117, -d - .006, h/2 - .125), (.123, -d - .004, h/2 - .085), "black"); B(bm, (.117, -d - .006, h/2 - .135), (.123, -d - .004, h/2 - .128), "black")
    B(bm, (-w/2 + .02, -d - .003, -h/2 + .07), (w/2 - .02, -d, h/2 - .15), "metal_light") if False else None
    cyl(bm, (-.12, -d/2, -h/2 - .03), .02, .06, "Z", "metal_light", 8)                               # conduit out of the bottom left
item("gear_breaker", gear("POWER", "metal", breaker_extra, .4, .12, .55), "props_security")

# ---- tools, pivot where the hand holds them ----
def wire_cutters(bm):                                                     # handles at the bottom (grip at the origin), jaws up top
    for s in (-1, 1):
        cyl_between(bm, (s*.02, 0, -.09), (s*.035, 0, .05), .011, "red", 6)                        # red handles
        cyl_between(bm, (s*.05, 0, -.1), (s*.02, 0, -.09), .011, "red", 6)
        cyl_between(bm, (s*.035, 0, .05), (s*.008, 0, .12), .007, "metal", 5)
        bef = set(bm.verts); B(bm, (-.012, -.007, 0), (.012, .007, .08), "metal")                     # jaws
        xform_new(bm, bef, Matrix.Translation((-s*.008, 0, .12)) @ Matrix.Rotation(s*.12, 4, "Y"))
    cyl(bm, (0, 0, .12), .014, .02, "Y", "silver", 10)                                               # pivot rivet
item("wire_cutters", wire_cutters, "props_tools")
def plank(bm):                                                            # on end; hand a bit below the middle (origin)
    z0, z1 = -.5, .7
    B(bm, (-.09, -.0175, z0), (.09, .0175, z1), "splinter")
    for k in range(5): B(bm, (-.07 + k*.035, -.018, z0 + .05), (-.068 + k*.035, -.0175, z1 - .05), "oak")   # grain lines
    for x, z, a in ((-.05, .55, .6), (.04, -.3, -.8)):                                                # bent nails
        cyl(bm, (x, -.025, z), .003, .015, "Y", "silver", 4); cyl_between(bm, (x, -.032, z), (x + .03*math.cos(a), -.034, z + .03*math.sin(a)), .003, "silver", 4)
    for z in (.69, -.49):                                                                              # splintered ends
        for x in (-.07, -.02, .03, .07): B(bm, (x - .01, -.012, z), (x + .01, .012, z + (.02 if z > 0 else -.02)*random.Random(int(x*100)).uniform(.3, 1)), "splinter")
item("plank", plank, "props_tools")
def lock_picks(bm):                                                       # leather roll, three picks out the top; origin mid-roll
    B(bm, (-.04, -.008, -.08), (.04, .008, .06), "glove")
    cyl(bm, (0, 0, -.08), .01, .08, "X", "glove", 8)                                                 # rolled bottom
    B(bm, (-.041, -.0085, -.03), (.041, .0085, -.02), "door_dark")                                    # tie
    for x, top, tip in ((-.022, .13, "hook"), (0, .14, "rake"), (.022, .12, "diamond")):
        cyl(bm, (x, 0, (.06 + top)/2), .0018, top - .06, "Z", "silver", 4)
        if tip == "hook": B(bm, (x, -.0015, top - .008), (x + .007, .0015, top), "silver")
        elif tip == "rake":
            for k in range(3): B(bm, (x - .0015, -.0015, top - .03 + k*.01), (x + .006, .0015, top - .026 + k*.01), "silver")
        else: B(bm, (x - .004, -.0015, top - .01), (x + .004, .0015, top), "silver")
    B(bm, (-.03, -.0085, .03), (.03, .0085, .06), "black")                                           # handles of the picks in the pocket
item("lock_picks", lock_picks, "props_tools")
def doorstop(bm):                                                         # wedge, thick end down; origin mid
    prof = [(-.035, -.075), (.035, -.075), (.0, .075), (-.012, .075)]                                 # (y, z)
    extrude_profile(bm, prof, -.035, .035, 'X', "oak", lambda i: "oak")
    for k in range(3): B(bm, (-.036, -.03 + k*.015, -.06), (.036, -.025 + k*.015, -.05), "door")     # grip ridges
item("doorstop", doorstop, "props_tools")
def plank_laid(bm):
    for k in range(3):
        x = -.19 + k*.19
        B(bm, (x - .09, -.62, .015), (x + .09, .62, .04), "splinter")
        for y in (-.45, .45):
            for dx in (-.04, .04): cyl(bm, (x + dx, y, .0405), .004, .001, "Z", "silver", 5)        # nail heads
    for y in (-.45, .45): B(bm, (-.29, y - .045, 0), (.29, y + .045, .015), "fence_wood")           # battens
item("plank_laid", plank_laid, "props_tools")

# ============================== BRIEF 6 ==============================
DW = "wood_tv"
def piano(bm):
    B(bm, (-.7, -.1, .08), (.7, .3, .88), DW)                                                         # case (back at +0.3)
    for x in (-.7, .64): B(bm, (x, -.3, .08), (x + .06, .3, .64), DW)                                # cheeks
    B(bm, (-.64, -.3, .58), (.64, -.08, .64), DW)                                                     # keybed
    B(bm, (-.62, -.28, .64), (.62, -.12, .66), "porcelain")                                           # white keys
    for k in range(36):
        if k % 7 in (2, 6): continue
        x = -.6 + k*.034; B(bm, (x, -.22, .66), (x + .018, -.12, .68), "black")                      # black keys
    B(bm, (-.64, -.12, .66), (.64, -.08, .74), DW)                                                    # fallboard back
    B(bm, (-.66, -.12, .74), (.66, -.1, .86), "door")                                                  # music desk panel
    B(bm, (-.7, -.12, .86), (.7, .3, .88), DW)                                                         # lid
    for x in (-.55, .55): B(bm, (x - .03, -.3, .08), (x + .03, -.24, .58), DW)                       # front legs (toes)
    B(bm, (-.64, -.12, .08), (.64, -.1, .55), "door")                                                  # kneeboard
    for x in (-.04, .04): B(bm, (x - .012, -.16, .12), (x + .012, -.11, .14), "gold")                # pedals
    # underside: bare boards and braces (seen from below)
    B(bm, (-.7, -.3, .06), (.7, .3, .08), "splinter")
    for x in (-.6, -.2, .2, .6): B(bm, (x - .03, -.28, .03), (x + .03, .28, .06), "fence_wood")
    for x in (-.65, .65): cyl(bm, (x, .2, .015), .03, .03, "Z", "brass", 8)                           # castors (inside the footprint)
    # back: posts and a sagging panel
    for x in (-.55, -.18, .18, .55): B(bm, (x - .05, .3, .1), (x + .05, .3 - .0, .86), "fence_wood") if False else B(bm, (x - .05, .25, .1), (x + .05, .3, .86), "fence_wood")
    bef = set(bm.verts); B(bm, (-.5, -.005, -.3), (.5, .005, .3), "splinter")
    xform_new(bm, bef, Matrix.Translation((0, .245, .45)) @ Matrix.Rotation(.06, 4, "X"))           # sagging back panel
    B(bm, (-.6, .27, .82), (.6, .3, .86), "fence_wood")
item("piano", piano, "props_traps")
def piano_wreck(bm):
    r = random.Random(21)
    for k in range(16):                                                                                # splintered boards, low heap
        L = r.uniform(.3, .7); w = r.uniform(.06, .2)
        bef = set(bm.verts); B(bm, (-L/2, -w/2, 0), (L/2, w/2, .025), r.choice([DW, DW, "fence_wood", "splinter"]))
        xform_new(bm, bef, Matrix.Translation((r.uniform(-.45, .45), r.uniform(-.15, .15), r.uniform(.02, .14))) @ Matrix.Rotation(r.uniform(0, pi), 4, "Z") @ Matrix.Rotation(r.uniform(-.25, .25), 4, "X"))
    for k in range(26):                                                                                # loose keys on top
        bef = set(bm.verts); blk = k % 4 == 0
        B(bm, (-.012, -.07, 0), (.012, .07, .02), "black" if blk else "porcelain")
        xform_new(bm, bef, Matrix.Translation((r.uniform(-.6, .6), r.uniform(-.25, .25), r.uniform(.05, .2))) @ Matrix.Rotation(r.uniform(0, pi), 4, "Z"))
    for k in range(5):                                                                                 # curled strings
        torus(bm, r.uniform(.05, .12), .003, "silver", 14, 3, arc=r.uniform(3, 5),
              mat=Matrix.Translation((r.uniform(-.5, .5), r.uniform(-.25, .25), .18)) @ Matrix.Rotation(r.uniform(-.6, .6), 4, "X"))
    bef = set(bm.verts); B(bm, (-.6, -.03, 0), (.6, .03, .04), DW)                                    # the lid, mostly whole
    xform_new(bm, bef, Matrix.Translation((0, .2, .02)) @ Matrix.Rotation(.1, 4, "Z"))
item("piano_wreck", piano_wreck, "props_traps")
def paint_can(bm):                                                         # pivot at the centre of the can
    cyl(bm, (0, 0, 0), .095, .22, "Z", "metal_light", 16)
    cyl(bm, (0, 0, -.115), .1, .01, "Z", "metal", 16); cyl(bm, (0, 0, .113), .1, .01, "Z", "metal", 16)   # rims
    cyl(bm, (0, 0, -.01), .096, .14, "Z", "porcelain", 16)                                             # paper label
    cyl(bm, (0, 0, -.035), .097, .05, "Z", "storage_orange", 16)                                       # colour band
    cyl(bm, (0, 0, .119), .085, .004, "Z", "blanket", 14)                                               # paint on the lid
    for a, L in ((.3, .09), (1.4, .05), (2.6, .12), (4.0, .07), (5.2, .04)):                           # drips down the side
        x, y = .098*math.cos(a), .098*math.sin(a)
        B(bm, (x - .008, y - .008, .11 - L), (x + .008, y + .008, .118), "blanket")
        sphere(bm, (x, y, .11 - L), .01, "blanket", seg=6, rings=4)
    for s in (-1, 1): cyl(bm, (s*.1, 0, .06), .008, .016, "X", "metal", 6)                               # ears
    torus(bm, .1, .003, "silver", 16, 4, arc=pi, mat=Matrix.Translation((0, 0, .06)) @ Matrix.Rotation(pi/2, 4, "X"))   # wire handle, straight up
item("paint_can", paint_can, "props_traps")

def gas_mask(bm):                                                          # pivot where the mask meets the face; mask goes toward -Y
    res = bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=10, radius=1)
    vs = res["verts"]
    for v in vs:
        if v.co.y > 0: v.co.y = 0                                                                        # flatten the back half onto the face plane
        v.co.x *= .085; v.co.y *= .07; v.co.z *= .11
        v.co.z += -.01
    back = [f for f in {f for v in vs for f in v.link_faces} if all(v.co.y > -1e-5 for v in f.verts)]
    bmesh.ops.delete(bm, geom=back, context='FACES')                                                    # open back
    paint(bm, list({f for v in vs if v.is_valid for f in v.link_faces}), "black")
    for s in (-1, 1):                                                                                     # two round lenses
        cyl(bm, (s*.035, -.06, .035), .024, .012, "Y", "metal", 14, extra=Matrix.Rotation(s*.25, 4, "Z") @ Matrix.Identity(4)) if False else None
        m = Matrix.Translation((s*.035, -.058, .035)) @ Matrix.Rotation(-s*.3, 4, "Z")
        cyl(bm, (0, 0, 0), .025, .014, "Y", "metal", 14, extra=m); cyl(bm, (0, -.007, 0), .019, .004, "Y", "glass", 14, extra=m)
    cyl(bm, (0, -.075, -.05), .02, .03, "Y", "black", 10)                                                # valve
    cyl(bm, (0, -.11, -.06), .04, .05, "Y", "bin_green", 14)                                             # one fat green filter
    cyl(bm, (0, -.137, -.06), .035, .006, "Y", "leaf_dark", 14)
    for k in range(3): cyl(bm, (0, -.09 - k*.012, -.06), .041, .003, "Y", "leaf_dark", 14)
    for s in (-1, 1):                                                                                     # strap stubs at the back
        for z in (.07, -.05): B(bm, (s*.07, -.004, z - .01), (s*.085, .0, z + .01), "black") if False else B(bm, (min(s*.07, s*.088), -.01, z - .012), (max(s*.07, s*.088), .0, z + .012), "black")
        cyl(bm, (s*.082, -.005, .07), .006, .004, "Y", "silver", 6)
item("gas_mask", gas_mask, "props_tools")

report_and_export(ITEMS, OUT)
