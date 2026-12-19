"""Art brief 3, part 2: the self-storage lot (Models/props_storage).
Run: python3 storage.py <out_dir>"""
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
def item(name, build, folder="props_storage", mat=None): o = obj(name, build, mat or MP); ITEMS.append((name, o, folder)); return o
def child(parent, name, build, loc, mat=None):
    o = obj(name, build, mat or MP); o.parent = parent; o.location = loc; return o
def quad_y(bm, x0, x1, z0, z1, y, col, facing=-1):
    """Single flat face in an XZ plane at y (for mortar lines and ribs that don't need thickness)."""
    v = [bm.verts.new(p) for p in ((x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1))]
    f = bm.faces.new(v if facing < 0 else list(reversed(v))); paint(bm, [f], col); return f

# ================= storage_row 12 x 6.2 x 3.4: cinder block, flat metal roof, four door openings =================
DOORS = (-4.5, -1.5, 1.5, 4.5); DW, DH = 2.6, 2.6
L, D, WH = 12.0, 6.0, 3.2                                          # walls; roof overhangs to 6.2 deep and 3.4 high
def storage_row(bm):
    y0, y1 = -D/2 + .1, D/2 + .1                                    # shift so the 6.2 with the roof overhang is centred
    # front wall pieces between openings (block wall 0.2 thick)
    xs = [-L/2] + [v for x in DOORS for v in (x - DW/2, x + DW/2)] + [L/2]
    for a, b in zip(xs[0::2], xs[1::2]): B(bm, (a, y0, 0), (b, y0 + .2, WH), "concrete")
    for x in DOORS:
        B(bm, (x - DW/2, y0, DH), (x + DW/2, y0 + .2, WH), "concrete")                         # lintel (plain: the game puts a number here)
        B(bm, (x - DW/2, y0 + .2, 0), (x + DW/2, y0 + .35, DH), "black")                       # shallow black space, 0.15 deep
        B(bm, (x - DW/2 - .06, y0 - .02, 0), (x - DW/2, y0, DH + .06), "metal")                # steel door frame
        B(bm, (x + DW/2, y0 - .02, 0), (x + DW/2 + .06, y0, DH + .06), "metal")
        B(bm, (x - DW/2 - .06, y0 - .02, DH), (x + DW/2 + .06, y0, DH + .06), "metal")
        B(bm, (x - DW/2 - .2, y0 - .06, -0.0), (x - DW/2 - .08, y0 - .02, .8), "hazard")         # bollard-style corner guards
    B(bm, (-L/2, y1 - .2, 0), (L/2, y1, WH), "concrete")                                       # back wall
    for sx in (-1, 1): B(bm, (sx*L/2 - (.2 if sx > 0 else 0), y0, 0), (sx*L/2 + (0 if sx > 0 else .2), y1, WH), "concrete")
    # block coursing: mortar lines on the outside of the front and ends (0.2 courses, 0.4 blocks, staggered)
    for k in range(1, int(WH/.2)):
        z = k*.2
        for a, b in zip(xs[0::2], xs[1::2]):
            quad_y(bm, a, b, z - .008, z + .008, y0 - .001, "slab")
        if z > DH:
            for x in DOORS: quad_y(bm, x - DW/2, x + DW/2, z - .008, z + .008, y0 - .001, "slab")
        off = .2 if k % 2 else 0
        x = -L/2 + off
        while x < L/2:
            inside_door = any(abs(x - d) < DW/2 + .01 for d in DOORS) and z - .2 < DH
            if not inside_door and x > -L/2 + .05:
                quad_y(bm, x - .008, x + .008, z - .2 + .008, z - .008, y0 - .001, "slab")
            x += .4
    for sx in (-1, 1):                                                                          # end walls get courses only
        for k in range(1, int(WH/.2)):
            z = k*.2; xw = sx*(L/2 + .001)
            v = [bm.verts.new(p) for p in ((xw, y0, z - .008), (xw, y1, z - .008), (xw, y1, z + .008), (xw, y0, z + .008))]
            f = bm.faces.new(v if sx < 0 else list(reversed(v))); paint(bm, [f], "slab")
    # flat metal roof with fascia, overhanging the front by 0.2
    B(bm, (-L/2, y0 - .2, WH), (L/2, y1, WH + .1), "metal_light")
    B(bm, (-L/2, y0 - .2, WH + .1), (L/2, y0 - .14, 3.4), "metal")                 # fascia up to 3.4
    for x in (-5.5, 5.5): cyl(bm, (x, y0 - .12, (WH + .05)/2), .05, WH + .05, "Z", "metal_light", 8)   # downpipes
    B(bm, (-L/2, y0 - .02, 0), (L/2, y0, .1), "slab")                                          # plinth strip
item("storage_row", storage_row)

# ================= storage_door 2.6 x 0.1 x 2.6: ribbed roll-up, garish orange. Pivot top middle =================
def storage_door(bm):
    B(bm, (-DW/2, -.02, -DH), (DW/2, .02, 0), "storage_orange")
    for k in range(26):                                                                           # ribs every 0.1
        z = -DH + .05 + k*.1
        B(bm, (-DW/2 + .01, -.045, z - .015), (DW/2 - .01, -.02, z + .015), "storage_orange")
    B(bm, (-DW/2, -.05, -DH), (DW/2, .0, -DH + .06), "metal")                                     # bottom bar
    B(bm, (-.2, -.05, -DH + .12), (.2, -.035, -DH + .16), "metal_light")                           # handle bar
    for x in (-.18, .18): B(bm, (x - .015, -.05, -DH + .1), (x + .015, -.035, -DH + .16), "metal_light")
    B(bm, (.35, -.05, -DH + .03), (.45, -.04, -DH + .13), "metal")                                # padlock hasp
    B(bm, (.37, -.05, -DH + .0), (.43, -.04, -DH + .07), "brass")                                  # padlock
    B(bm, (-DW/2, .0, -.05), (DW/2, .05, 0), "metal")                                             # top rail
item("storage_door", storage_door)

# ================= storage_unit 5 x 6 x 3: the inside, seen from inside =================
UW, UD, UH = 5.0, 6.0, 3.0; T = .08
def storage_unit(bm):
    y0, y1 = -UD/2, UD/2
    B(bm, (-UW/2, y0, -.1), (UW/2, y1, 0), "concrete")                                          # floor
    B(bm, (-UW/2, y0, UH - .05), (UW/2, y1, UH), "metal_light")                                  # ceiling
    B(bm, (-UW/2, y1 - T, 0), (UW/2, y1, UH), "metal_light")                                     # back wall
    for sx in (-1, 1): B(bm, (sx*UW/2 - (T if sx > 0 else 0), y0, 0), (sx*UW/2 + (0 if sx > 0 else T), y1, UH), "metal_light")
    for a, b in ((-UW/2, -DW/2), (DW/2, UW/2)): B(bm, (a, y0, 0), (b, y0 + T, UH), "metal_light")   # front wall with opening
    B(bm, (-DW/2, y0, DH), (DW/2, y0 + T, UH), "metal_light")
    # corrugation: vertical ribs on the inside of every wall
    for k in range(int(UW/.25) + 1):
        x = -UW/2 + .125 + k*.25
        if x > UW/2 - .1: break
        B(bm, (x - .04, y1 - T - .03, 0), (x + .04, y1 - T, UH), "plastic_grey")
        if abs(x) > DW/2 + .05: B(bm, (x - .04, y0 + T, 0), (x + .04, y0 + T + .03, UH), "plastic_grey")
        elif True: B(bm, (x - .04, y0 + T, DH), (x + .04, y0 + T + .03, UH), "plastic_grey")
    for sx in (-1, 1):
        for k in range(int(UD/.25)):
            y = y0 + .125 + k*.25
            x = sx*(UW/2 - T)
            B(bm, (min(x, x - sx*.03), y - .04, 0), (max(x, x - sx*.03), y + .04, UH), "plastic_grey")
    for y in (-1.5, 0, 1.5): B(bm, (-UW/2, y - .05, UH - .17), (UW/2, y + .05, UH - .05), "metal")     # ceiling joists
    cyl(bm, (.6, 1.2, .002), .12, .006, "Z", "metal", 14)                                         # floor drain
    for k in range(-3, 4): B(bm, (.6 + k*.03 - .008, 1.2 - .1, .004), (.6 + k*.03 + .008, 1.2 + .1, .007), "black")
    B(bm, (-UW/2 + T, y0 + T, 0), (UW/2 - T, y0 + T + .02, .06), "slab")                          # kick strip
    B(bm, (-DW/2, y0, -.01), (DW/2, y0 + T, .01), "metal")                                  # door sill
    for x in (-DW/2 - .06, DW/2): B(bm, (x, y0 + T, 0), (x + .06, y0 + T + .06, DH), "metal")     # door guide rails
item("storage_unit", storage_unit)

# ================= storage_shelf 2 x 0.5 x 2: steel, 4 boards with tops at 0.12, 0.68, 1.24, 1.80 =================
def shelf(bm):
    for x in (-.98, .98):
        for y in (-.23, .23): B(bm, (x - .02, y - .02, 0), (x + .02, y + .02, 2.0), "metal")      # angle posts
    for top in (.12, .68, 1.24, 1.80):
        B(bm, (-.96, -.24, top - .025), (.96, .24, top), "metal_light")                            # boards
        B(bm, (-1.0, -.25, top - .05), (1.0, -.23, top), "metal")                                  # front lip
        B(bm, (-1.0, .23, top - .05), (1.0, .25, top), "metal")
    for x in (-.98, .98):                                                                           # side X-braces (back stays open at front)
        cyl_between(bm, (x, -.22, .15), (x, .22, 1.75), .006, "metal", 4); cyl_between(bm, (x, .22, .15), (x, -.22, 1.75), .006, "metal", 4)
    cyl_between(bm, (-.96, .24, .15), (.96, .24, 1.75), .006, "metal", 4)                         # one back brace
item("storage_shelf", shelf)

# ================= payphone 0.4 x 0.2 x 0.7: wall-hung, pivot at the centre of the back =================
def payphone(bm):
    B(bm, (-.2, -.03, -.35), (.2, 0, .35), "metal")                                                # back plate
    B(bm, (-.13, -.2, -.3), (.13, -.03, .3), "metal_light")                                        # body
    B(bm, (-.135, -.2, .28), (.135, -.03, .32), "metal")
    for r in range(4):                                                                              # keypad 3x4
        for c in range(3): B(bm, (-.05 + c*.035 - .012, -.205, .05 - r*.035 - .012), (-.05 + c*.035 + .012, -.2, .05 - r*.035 + .012), "silver")
    B(bm, (-.07, -.203, .1), (.07, -.2, .2), "plastic_grey")                                       # blank instruction card
    B(bm, (.06, -.205, .19), (.1, -.2, .21), "black")                                              # coin slot
    B(bm, (-.06, -.205, -.25), (.06, -.2, -.18), "metal")                                         # coin return
    B(bm, (-.2, -.09, .08), (-.13, -.03, .14), "metal")                                            # hook cradle
    cyl_between(bm, (-.15, -.16, -.2), (-.17, -.12, -.1), .008, "silver", 6)                      # armoured cord...
    cyl_between(bm, (-.17, -.12, -.1), (-.165, -.1, .0), .008, "silver", 6)                         # ...up to the receiver
pp = item("payphone", payphone)
def receiver(bm):                                                                                   # pivot at its middle
    B(bm, (-.025, -.02, -.08), (.025, .02, .08), "black")
    B(bm, (-.035, -.04, .06), (.035, .02, .11), "black"); B(bm, (-.035, -.04, -.11), (.035, .02, -.06), "black")
child(pp, "payphone_receiver", receiver, (-.165, -.075, .0))

# ================= storage_bulb 0.15 x 0.15 x 0.6: bare bulb on a cord, pivot at the top =================
def bulb_cord(bm):
    cyl(bm, (0, 0, -.015), .06, .03, "Z", "plastic_beige", 12)                                     # ceiling rose
    cyl(bm, (0, 0, -.23), .005, .4, "Z", "black", 6)                                               # cord
    cyl(bm, (0, 0, -.465), .022, .07, "Z", "black", 10)                                            # socket
    cyl(bm, (0, 0, -.505), .018, .012, "Z", "brass", 10)
bl = item("storage_bulb", bulb_cord)
def bulb(bm):                                                                                        # glass bulb, local origin at its top
    res = bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=.04, matrix=Matrix.Translation((0, 0, -.045)))
    paint(bm, list({f for v in res["verts"] for f in v.link_faces}), "window_lit")
    cyl(bm, (0, 0, -.008), .02, .016, "Z", "window_lit", 10)
child(bl, "storage_bulb_lamp", bulb, (0, 0, -.51))

# ================= storage_sign 3 x 0.4 x 4.5: two posts, SELF STORAGE / NO QUESTIONS on both sides =================
def sign(bm):
    for x in (-1.2, 1.2): B(bm, (x - .1, -.1, 0), (x + .1, .1, 3.2), "metal")                     # posts
    B(bm, (-1.5, -.2, 3.0), (1.5, .2, 4.5), "storage_orange")                                      # box sign (0.4 deep)
    B(bm, (-1.5, -.2, 3.0), (1.5, .2, 3.06), "metal"); B(bm, (-1.5, -.2, 4.44), (1.5, .2, 4.5), "metal")
    for s in (-1, 1):
        y0, y1 = (-.205, -.2) if s < 0 else (.2, .205)
        B(bm, (-1.42, y0, 3.12), (1.42, y1, 4.38), "porcelain")                                    # white face
        B(bm, (-1.36, min(y0, y1) - (0 if s > 0 else .002) + (.003 if s > 0 else 0), 3.18), (1.36, max(y0, y1) + (.002 if s > 0 else 0) - (.003 if s < 0 else 0), 4.32), "storage_orange") if False else None
        ty0, ty1 = (y0 - .004, y0) if s < 0 else (y1, y1 + .004)
        block_text(bm, "SELF", 0, 4.28, .055, ty0, ty1, "black", mirror=(s > 0))
        block_text(bm, "STORAGE", 0, 3.85, .055, ty0, ty1, "black", mirror=(s > 0))
        block_text(bm, "NO QUESTIONS", 0, 3.4, .03, ty0, ty1, "storage_orange", mirror=(s > 0))
item("storage_sign", sign)

# ================= boxes and a pallet =================
def cbox(bm):
    B(bm, (-.25, -.2, 0), (.25, .2, .4), "oak")
    B(bm, (-.04, -.2, .4), (.04, .2, .403), "plastic_beige")                                       # tape along the top seam
    for y in (-.2, .2):                                                                               # tape down the ends
        B(bm, (-.04, y - (.003 if y < 0 else 0), .3), (.04, y + (.003 if y > 0 else 0), .4), "plastic_beige")
    B(bm, (-.2, -.203, .15), (-.05, -.2, .25), "porcelain")                                         # blank label
    B(bm, (-.25, -.0015, .3995), (.25, .0015, .4005), "splinter")                                  # flap seam
item("cardboard_box", cbox)
def cbox_open(bm):
    t = .006
    B(bm, (-.25, -.2, 0), (.25, .2, t), "oak")
    for y in (-.2, .2 - t): B(bm, (-.25, y, 0), (.25, y + t, .4), "oak")
    for x in (-.25, .25 - t): B(bm, (x, -.2, 0), (x + t, .2, .4), "oak")
    # flaps folded out, slightly up: long flaps on the front/back, short on the sides (stay inside 0.5 x 0.4)
    B(bm, (-.25, -.2, .4), (.25, -.2 + t, .43), "splinter"); B(bm, (-.25, .2 - t, .4), (.25, .2, .43), "splinter")
    B(bm, (-.25, -.2, .4), (-.25 + t, .2, .42), "splinter"); B(bm, (.25 - t, -.2, .4), (.25, .2, .42), "splinter")
item("cardboard_box_open", cbox_open)
def pallet(bm):
    for x in (-.55, 0, .55): B(bm, (x - .05, -.5, .02), (x + .05, .5, .12), "fence_wood")           # stringers
    for k in range(7):                                                                                 # top boards
        y = -.5 + .07 + k*(.86/6); B(bm, (-.6, y - .06, .12), (.6, y + .06, .15), "splinter")
    for y in (-.44, 0, .44): B(bm, (-.6, y - .06, 0), (.6, y + .06, .02), "splinter")                # bottom boards
item("storage_pallet", pallet)

report_and_export(ITEMS, OUT)
