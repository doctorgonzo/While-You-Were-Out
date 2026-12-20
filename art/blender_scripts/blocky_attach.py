"""Blocky versions of everything worn on the character, fitted to BOTH new bodies (burglar.fbx and character_female.fbx).
Same names, pivots and attach points as before; shared palette.png like the other props.
  tool_belt / toolbelt : pivot = centre of the ring (tool_belt worn 0.96 up; toolbelt at the Hips bone)
  back_strap           : pivot = the character's origin
  headlamp             : pivot = middle of the strap loop, 0.11 above the Head bone
  gas_mask             : pivot = where the mask meets the face (the front of the blocky head)
Run: python3 blocky_attach.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
from mathutils import Vector, Matrix
OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
ITEMS = []
def item(name, build): o = obj(name, build, MP); ITEMS.append((name, o, "props_tools")); return o
def child(parent, name, build, loc):
    o = obj(name, build, MP); o.parent = parent; o.location = loc; return o

def square_ring(bm, ix, iy, z0, z1, t, col):
    """Rectangular band: inside half-widths ix, iy; thickness t."""
    B(bm, (-ix - t, -iy - t, z0), (ix + t, -iy, z1), col); B(bm, (-ix - t, iy, z0), (ix + t, iy + t, z1), col)
    B(bm, (-ix - t, -iy, z0), (-ix, iy, z1), col); B(bm, (ix, -iy, z0), (ix + t, iy, z1), col)

# ---- hips: the pants/belt block is 0.344 x 0.244 on both bodies (belt block 0.348 x 0.248) ----
HX, HY = .178, .128                                  # ring inside, a little clear of the belt block
def tool_belt(bm):                                   # worn leather, buckle at the front, empty loops
    square_ring(bm, HX, HY, -.03, .03, .012, "glove")
    B(bm, (-.04, -HY - .022, -.036), (.04, -HY - .012, .036), "silver")
    B(bm, (-.028, -HY - .023, -.024), (.028, -HY - .022, .024), "glove")
    B(bm, (-.004, -HY - .026, -.024), (.004, -HY - .022, .024), "silver")
    for x in (-.12, .12):
        B(bm, (x - .015, -HY - .03, -.036), (x + .015, -HY - .012, .036), "door_dark")     # loops on the front
    for y in (-.06, .06):
        for s in (-1, 1): B(bm, (min(s*(HX + .012), s*(HX + .03)), y - .015, -.036), (max(s*(HX + .012), s*(HX + .03)), y + .015, .036), "door_dark")
    for x in (-.1, 0, .1): B(bm, (x - .015, HY + .012, -.036), (x + .015, HY + .03, .036), "door_dark")
item("tool_belt", tool_belt)

def toolbelt(bm):                                    # brief 3 work belt: pouches on the front of each hip, crowbar loop
    square_ring(bm, HX, HY, -.025, .025, .012, "glove")
    B(bm, (-.035, -HY - .02, -.028), (.035, -HY - .012, .028), "brass")
    for s in (-1, 1):
        x = s*.125
        B(bm, (x - .05, -HY - .055, -.2), (x + .05, -HY - .012, .02), "door_dark")        # pouch
        B(bm, (x - .045, -HY - .058, -.12), (x + .045, -HY - .055, .0), "oak")            # flap
        B(bm, (x - .012, -HY - .06, -.065), (x + .012, -HY - .058, -.045), "brass")       # snap
        for dx in (-.025, 0, .025): B(bm, (x + dx - .006, -HY - .04, .02), (x + dx + .006, -HY - .028, .05), "metal")   # handles poking out
    B(bm, (.08, HY + .012, -.06), (.12, HY + .022, .02), "glove")                           # tab at the back right...
    square_ring(bm, .022, .004, -.14, -.07, .008, "metal") if False else None
    for (a, b) in (((.088, HY + .03, -.13), (.096, HY + .04, -.06)), ((.104, HY + .03, -.13), (.112, HY + .04, -.06)),
                   ((.088, HY + .03, -.138), (.112, HY + .04, -.13)), ((.088, HY + .03, -.068), (.112, HY + .04, -.06))):
        B(bm, a, b, "metal")                                                                  # ...and a square crowbar loop on it
    B(bm, (.095, HY + .022, -.07), (.105, HY + .035, -.06), "metal")
item("toolbelt", toolbelt)

# ---- back_strap: over the right shoulder (-X), across the chest, under the left arm, across the back ----
# Clears both bodies: male chest 0.43 x 0.28 (upper), female bust out to y -0.165, deltoids from x 0.15 at z 1.39-1.54.
PATH = [(-.13, -.02, 1.545), (-.13, -.185, 1.50), (.10, -.185, 1.36), (.20, -.185, 1.30), (.232, -.06, 1.29),
        (.232, .08, 1.29), (.20, .15, 1.31), (-.08, .15, 1.47), (-.13, .12, 1.545)]
def flat_strap(bm, pts, w, t, col):
    n = len(pts)
    for i in range(n):
        a, b = Vector(pts[i]), Vector(pts[(i + 1) % n])
        d = b - a; L = d.length; z = d.normalized()
        out = Vector(((a.x + b.x)/2, (a.y + b.y)/2, 0)); out = (out - z*out.dot(z))
        out = out.normalized() if out.length > 1e-4 else Vector((0, 0, 1))
        if a.z > 1.53 and b.z > 1.53: out = Vector((0, 0, 1))
        x = out.cross(z).normalized(); y = z.cross(x)
        M = Matrix((x, y, z)).transposed().to_4x4(); M.translation = a
        B(bm, (-w/2, 0, -.006), (w/2, t, L + .006), col, mat=M)
def back_strap(bm):
    flat_strap(bm, PATH, .05, .008, "glove")
    for (x, z) in ((.07, 1.36), (-.04, 1.43)):                                              # two buckles on the back
        y = .15 + .009
        B(bm, (x - .03, y, z - .03), (x + .03, y + .006, z + .03), "silver")
        B(bm, (x - .02, y + .006, z - .02), (x + .02, y + .007, z + .02), "glove")
    B(bm, (-.04, -.2, 1.42), (.03, -.193, 1.47), "silver")                                 # slide on the chest
item("back_strap", back_strap)

# ---- headlamp: strap round the blocky head (male 0.21 x 0.22, female hair out to 0.24 x 0.25 at this height) ----
SX, SY = .124, .131                                  # strap inside half-widths; pivot = middle of the loop
def headlamp(bm):
    square_ring(bm, SX, SY, -.013, .013, .008, "black")
    for s in (-1, 1): B(bm, (min(s*(SX + .008), s*(SX + .016)), -.012, -.015), (max(s*(SX + .008), s*(SX + .016)), .012, .015), "plastic_grey")
    B(bm, (-.03, -SY - .016, -.03), (.03, -SY - .008, .03), "plastic_grey")                 # mount plate
    B(bm, (-.036, -SY - .052, -.026), (.036, -SY - .016, .034), "hazard")                  # yellow housing
    B(bm, (-.029, -SY - .056, -.02), (.029, -SY - .052, .028), "black")                    # bezel
    B(bm, (.022, -SY - .042, .034), (.032, -SY - .022, .04), "black")                      # switch
hl = item("headlamp", headlamp)
child(hl, "headlamp_lens", lambda bm: B(bm, (-.022, -.003, -.022), (.022, 0, .022), "glass"), (0, -SY - .056, .004))

# ---- gas_mask: square face plate over the blocky head's front, open at the back ----
def gas_mask(bm):
    W, Ht = .108, (-.115, .095)                       # half width (head is 0.105) and height range around the pivot
    B(bm, (-W - .012, -.05, Ht[0]), (W + .012, -.012, Ht[1]), "black")                     # face plate
    for s in (-1, 1): B(bm, (min(s*W, s*(W + .012)), -.012, Ht[0]), (max(s*W, s*(W + .012)), .03, Ht[1]), "black")   # sides wrap the head
    B(bm, (-W - .012, -.012, Ht[1] - .02), (W + .012, .03, Ht[1]), "black")                # brow
    B(bm, (-W - .012, -.012, Ht[0]), (W + .012, .02, Ht[0] + .02), "black")                # chin
    for s in (-1, 1):                                                                         # two square lenses
        x = s*.048
        B(bm, (x - .036, -.058, .015), (x + .036, -.05, .075), "metal")
        B(bm, (x - .027, -.06, .024), (x + .027, -.058, .066), "glass")
    B(bm, (-.02, -.075, -.055), (.02, -.05, -.015), "black")                                # valve
    B(bm, (-.045, -.14, -.095), (.045, -.075, -.01), "bin_green")                          # one fat square filter
    for k in range(3): B(bm, (-.047, -.12 + k*.018, -.097), (.047, -.112 + k*.018, -.008), "leaf_dark")
    for s in (-1, 1):
        for z in (.06, -.06): B(bm, (min(s*(W + .012), s*(W + .02)), .0, z - .012), (max(s*(W + .012), s*(W + .02)), .03, z + .012), "black")   # strap stubs
item("gas_mask", gas_mask)

report_and_export(ITEMS, OUT)
