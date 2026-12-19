"""While You Were Out - more loot (pivot bottom center, front toward -Y = Unity +Z).  Run: python3 loot2.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi; random.seed(8)
ITEMS = []
def add(name, build): ITEMS.append((name, obj(name, build, MP)))

# computer_pc 0.45 x 0.45 x 0.45: beige desktop case with a CRT on top
def computer_pc(bm):
    B(bm, (-.225, -.21, 0), (.225, .22, .14), "plastic_beige")
    B(bm, (-.20, -.213, .05), (-.04, -.21, .062), "black"); B(bm, (-.20, -.213, .085), (-.04, -.21, .097), "black")  # drive slots
    B(bm, (.13, -.213, .06), (.18, -.21, .085), "plastic_grey")                                # power button
    B(bm, (.19, -.213, .07), (.2, -.21, .078), "led_green")
    for k in range(5): B(bm, (.02 + k*.018, -.212, .03), (.03 + k*.018, -.21, .11), "plastic_grey")  # vents
    B(bm, (-.19, -.19, .14), (.19, .17, .17), "plastic_beige")                                 # monitor stand
    B(bm, (-.2, -.2, .17), (.2, -.02, .45), "plastic_beige")                                   # CRT bezel
    B(bm, (-.16, -.02, .19), (.16, .2, .43), "plastic_beige")                                  # tube housing
    B(bm, (-.165, -.203, .2), (.165, -.2, .42), "black")                                       # screen
    B(bm, (-.15, -.205, .215), (-.02, -.203, .3), "glass")                                     # glare
    B(bm, (.12, -.203, .178), (.15, -.2, .188), "led_green")
add("computer_pc", computer_pc)

# stereo_system 0.45 x 0.35 x 0.5: stacked hi-fi
def stereo(bm):
    B(bm, (-.225, -.16, 0), (.225, .175, .04), "black")                                        # rack base
    units = [(.04, .14, "amp"), (.14, .24, "deck"), (.24, .34, "tuner"), (.34, .44, "cd")]
    for z0, z1, kind in units:
        B(bm, (-.215, -.15, z0 + .003), (.215, .175, z1), "black")
        B(bm, (-.21, -.152, z0 + .008), (.21, -.15, z1 - .005), "metal")                       # brushed front
        if kind == "amp":
            cyl(bm, (-.13, -.165, z0 + .05), .035, .03, "Y", "silver", 12)
            cyl(bm, (.13, -.165, z0 + .05), .025, .03, "Y", "silver", 10)
            for k in range(6): B(bm, (-.06 + k*.022, -.155, z0 + .04), (-.05 + k*.022, -.152, z0 + .06), "red" if k == 5 else "led_green")
        elif kind == "deck":
            for x in (-.1, .1):
                B(bm, (x - .085, -.155, z0 + .015), (x + .085, -.152, z1 - .015), "black")
                B(bm, (x - .05, -.157, z0 + .035), (x + .05, -.155, z0 + .06), "glass")
        elif kind == "tuner":
            B(bm, (-.18, -.155, z0 + .03), (.06, -.152, z0 + .07), "black")
            B(bm, (-.17, -.157, z0 + .045), (.05, -.155, z0 + .055), "sodium")
            cyl(bm, (.14, -.165, z0 + .05), .03, .03, "Y", "silver", 10)
        else:
            B(bm, (-.18, -.155, z0 + .055), (.05, -.152, z0 + .07), "black")                     # disc tray
            for k in range(4): B(bm, (.08 + k*.03, -.157, z0 + .03), (.1 + k*.03, -.152, z0 + .045), "silver")
    B(bm, (-.215, -.15, .44), (.215, .175, .5), "black")                                       # turntable lid
    B(bm, (-.21, -.152, .445), (.21, .17, .497), "glass")
add("stereo_system", stereo)

# microwave 0.5 x 0.38 x 0.3
def microwave(bm):
    B(bm, (-.25, -.17, .01), (.25, .19, .3), "appliance")
    for x in (-.21, .21):
        for y in (-.13, .15): B(bm, (x - .02, y - .02, 0), (x + .02, y + .02, .01), "black")
    B(bm, (-.25, -.19, .01), (.11, -.17, .3), "appliance")                                     # door
    B(bm, (-.22, -.192, .05), (.06, -.19, .26), "black")                                       # window
    for k in range(6): B(bm, (-.21, -.193, .07 + k*.03), (.05, -.192, .075 + k*.03), "slab")    # mesh lines
    B(bm, (.11, -.19, .01), (.25, -.17, .3), "plastic_grey")                                   # control panel
    B(bm, (.14, -.193, .24), (.22, -.19, .275), "black"); B(bm, (.15, -.195, .25), (.21, -.193, .265), "led_green")
    for r in range(4):
        for c in range(3): B(bm, (.135 + c*.03, -.193, .08 + r*.035), (.16 + c*.03, -.19, .105 + r*.035), "plastic_beige")
    B(bm, (.085, -.21, .06), (.1, -.19, .25), "silver")                                        # handle
add("microwave", microwave)

# camcorder 0.14 x 0.35 x 0.2: shoulder VHS-C camcorder, lens forward
def camcorder(bm):
    B(bm, (-.06, -.1, .0), (.06, .14, .13), "black")
    cyl(bm, (0, -.14, .07), .048, .1, "Y", "black", 12)                                        # lens barrel
    cyl(bm, (0, -.191, .07), .04, .004, "Y", "glass", 12)
    cyl(bm, (0, -.19, .07), .05, .006, "Y", "metal", 12)
    B(bm, (-.055, .07, .13), (.035, .145, .18), "black")                                       # viewfinder
    cyl(bm, (-.01, .15, .155), .022, .02, "Y", "plastic_grey", 8)
    B(bm, (.06, -.06, .02), (.07, .12, .11), "metal")                                          # hand strap
    B(bm, (-.07, -.05, .05), (-.06, .1, .11), "plastic_grey")                                  # tape door
    B(bm, (.02, -.09, .13), (.04, -.07, .145), "red")                                          # REC light
    B(bm, (-.04, -.02, .13), (.04, .06, .2), "black")                                          # top handle / mic
    cyl(bm, (0, -.05, .175), .012, .06, "Y", "metal", 8)
add("camcorder", camcorder)

# guitar 0.4 x 0.12 x 1: electric, standing upright, face toward -Y
def guitar(bm):
    body = [(0, 0), (.08, .005), (.15, .03), (.19, .08), (.20, .13), (.185, .19), (.15, .24), (.15, .28),
            (.17, .33), (.165, .38), (.14, .43), (.11, .47), (.085, .46), (.07, .41), (.045, .37), (.025, .36),
            (-.025, .36), (-.045, .37), (-.065, .40), (-.085, .43), (-.11, .44), (-.135, .41), (-.15, .36),
            (-.15, .30), (-.14, .25), (-.17, .20), (-.195, .14), (-.19, .08), (-.15, .03), (-.08, .005)][::-1]
    body = [(x, z + .03) for x, z in body]
    slab_xz(bm, body, [], -.022, .022, "sunburst", "black", "black")
    pick = [(-.12, .12), (-.06, .07), (.10, .10), (.12, .2), (.06, .3), (-.04, .31), (-.1, .24)]
    slab_xz(bm, [(x, z + .03) for x, z in pick][::-1], [], -.026, -.022, "porcelain", "porcelain", "porcelain")
    for z in (.17, .23, .29): B(bm, (-.04, -.029, z), (.04, -.026, z + .02), "black")          # pickups
    B(bm, (-.03, -.028, .08), (.04, -.026, .11), "silver")                                     # bridge
    for x, z in ((.08, .13), (.1, .17), (.12, .21)): cyl(bm, (x, -.03, z), .012, .012, "Y", "black", 8)
    B(bm, (-.022, -.018, .38), (.022, .012, .86), "oak")                                       # neck
    B(bm, (-.02, -.021, .38), (.02, -.018, .86), "door_dark")                                  # fretboard
    for k in range(10): B(bm, (-.02, -.0215, .40 + k*.045), (.02, -.021, .403 + k*.045), "silver")
    head = [(-.03, .86), (.03, .86), (.05, .95), (.04, 1.0), (-.01, 1.0), (-.035, .93)]
    slab_xz(bm, head[::-1], [], -.012, .006, "oak", "oak", "oak")
    for k in range(6): cyl(bm, (.055 if k < 3 else -.045, .0, .89 + (k % 3)*.035), .008, .02, "X", "silver", 6)
    B(bm, (-.003, .022, .0), (.003, .045, .05), "silver")                                      # strap button
    B(bm, (-.004, -.06, .0), (.004, .06, .01), "black")                                        # stand foot
add("guitar", guitar)

# trophy 0.15 x 0.15 x 0.35
def trophy(bm):
    B(bm, (-.075, -.075, 0), (.075, .075, .06), "porcelain")                                   # marble base
    B(bm, (-.06, -.0755, .015), (.06, -.075, .045), "gold")                                    # plaque
    B(bm, (-.05, -.05, .06), (.05, .05, .09), "black")
    cyl(bm, (0, 0, .15), .015, .12, "Z", "gold", 8)                                            # stem
    cyl(bm, (0, 0, .215), .045, .015, "Z", "gold", 10)
    cyl(bm, (0, 0, .28), .06, .12, "Z", "gold", 12, r2=.035)                                   # cup (wide at top)
    bm_flip = [v for v in bm.verts if v.co.z > .21 and abs(v.co.x) < .07 and abs(v.co.y) < .07 and v.co.z < .35]
    for s in (-1, 1):
        cyl_between(bm, (s*.045, 0, .32), (s*.066, 0, .3), .008, "gold", 6)
        cyl_between(bm, (s*.066, 0, .3), (s*.045, 0, .25), .008, "gold", 6)
add("trophy", trophy)

# coin_collection 0.25 x 0.2 x 0.04: wooden tray, velvet, rows of coins
def coins(bm):
    B(bm, (-.125, -.1, 0), (.125, .1, .02), "door")
    for lo, hi in (((-.125, -.1, .02), (.125, -.085, .04)), ((-.125, .085, .02), (.125, .1, .04)),
                   ((-.125, -.085, .02), (-.11, .085, .04)), ((.11, -.085, .02), (.125, .085, .04))):
        B(bm, lo, hi, "door")
    B(bm, (-.11, -.085, .02), (.11, .085, .024), "blanket")
    for r in range(3):
        for c in range(5):
            col = ["gold", "silver", "copper"][(r + c) % 3]
            cyl(bm, (-.08 + c*.04, -.05 + r*.05, .027), .014, .006, "Z", col, 6)
add("coin_collection", coins)

# silverware 0.3 x 0.2 x 0.08: a small wooden case with brass corners and clasps
def silverware(bm):
    B(bm, (-.15, -.1, 0), (.15, .1, .05), "door")
    B(bm, (-.152, -.102, .048), (.152, .102, .052), "door_dark")                               # lid seam
    B(bm, (-.15, -.1, .052), (.15, .1, .08), "door")
    B(bm, (-.13, -.08, .08), (.13, .08, .082), "door_dark")                                    # inset panel
    for x in (-.07, .07): B(bm, (x - .015, -.106, .035), (x + .015, -.1, .065), "brass")      # clasps
    for x in (-.15, .135):
        for y in (-.1, .085): B(bm, (x, y, .065), (x + .015, y + .015, .082), "brass")
    B(bm, (-.03, -.108, .06), (.03, -.104, .07), "silver")                                     # handle
add("silverware", silverware)

# ---------------- export ----------------
bpy.context.view_layer.update()
d = f"{OUT}/props_loot"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    vs = root.data.vertices
    cx = (min(v.co.x for v in vs) + max(v.co.x for v in vs)) / 2; cy = (min(v.co.y for v in vs) + max(v.co.y for v in vs)) / 2
    zmin = min(v.co.z for v in vs)
    root.data.transform(Matrix.Translation((-cx, -cy, -zmin))); bpy.context.view_layer.update()
    pts = [root.matrix_world @ Vector(c) for c in root.bound_box]
    size = [round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:16s} tris={tris(root):4d} size={size}")
    export(d, name, [root])
