"""While You Were Out - art brief 1, part 4: drone, photo_camera (props_tools) and sprinkler (props_outside).
Pivot bottom centre, front toward -Y. Moving parts are child objects pivoted where they turn.
Run: python3 tools3.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build, folder): o = obj(name, build, MP); ITEMS.append((name, o, folder)); return o
def child(parent, name, build, loc):
    o = obj(name, build, MP); o.parent = parent; o.location = loc; return o

# ---- drone 0.45 x 0.45 x 0.15: homemade, hobby-shop parts, tape, a camcorder lens ----
ARM = .17                                       # motor centres at (+-ARM, +-ARM)
MZ = .125                                       # motor top = propeller hub height
def drone(bm):
    B(bm, (-.07, -.07, .055), (.07, .07, .065), "plastic_grey")                          # bottom plate
    B(bm, (-.06, -.06, .095), (.06, .06, .102), "plastic_grey")                           # top plate
    for x in (-.05, .05):
        for y in (-.05, .05): cyl(bm, (x, y, .08), .005, .03, "Z", "silver", 6)          # standoffs
    for sx in (-1, 1):
        for sy in (-1, 1):
            cyl_between(bm, (sx*.03, sy*.03, .075), (sx*ARM, sy*ARM, .075), .009, "oak", 6)   # balsa/dowel arms
            B(bm, (sx*.085 - .012, sy*.085 - .012, .063), (sx*.085 + .012, sy*.085 + .012, .087), "silver",
              mat=Matrix.Translation((0, 0, 0)))                                                # duct tape wrap
            cyl(bm, (sx*ARM, sy*ARM, .1), .018, .045, "Z", "black", 10)                      # motor
            cyl(bm, (sx*ARM, sy*ARM, MZ - .005), .008, .01, "Z", "copper", 8)                # motor bell top
            cyl_between(bm, (sx*ARM, sy*ARM, .077), (sx*ARM*.9, sy*ARM*.9, 0), .005, "plastic_grey", 5)  # legs
    B(bm, (-.04, -.025, .102), (.04, .025, .13), "red")                                   # battery pack on top
    B(bm, (-.045, -.005, .1), (.045, .005, .133), "silver")                               # taped down
    B(bm, (-.035, -.035, .065), (.035, .03, .095), "plastic_beige")                       # flight board box
    cyl(bm, (.02, .02, .085), .004, .002, "Z", "led_green", 6)
    # camcorder lens bolted under the front, looking forward (-Y)
    B(bm, (-.03, -.09, .02), (.03, -.03, .055), "black")
    cyl(bm, (0, -.1, .037), .022, .025, "Y", "black", 12)
    cyl(bm, (0, -.113, .037), .018, .003, "Y", "glass", 12)
    cyl(bm, (0, -.1, .037), .024, .008, "Y", "silver", 12)
    B(bm, (-.032, -.07, .05), (.032, -.05, .058), "silver")                               # tape holding it on
    cyl_between(bm, (.06, .07, .1), (.08, .1, .14), .002, "black", 4)                     # antenna wire
def prop(bm):                                   # two-blade propeller, local origin = hub centre
    cyl(bm, (0, 0, 0), .009, .012, "Z", "plastic_grey", 8)
    for s in (-1, 1):
        B(bm, (-.007, -.003, -.002), (.068, .003, .002), "plastic_grey",
          mat=Matrix.Rotation(0 if s > 0 else pi, 4, "Z") @ Matrix.Rotation(.25, 4, "X"))
d = item("drone", drone, "props_tools")
for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1)), 1):
    p = child(d, f"drone_prop_{i}", prop, (sx*ARM, sy*ARM, MZ + .008)); p.rotation_euler.z = pi/4 if sx*sy > 0 else -pi/4

# ---- photo_camera 0.15 x 0.1 x 0.1: compact '90s film camera, held in one hand ----
def camera(bm):
    B(bm, (-.075, -.025, 0), (.075, .025, .088), "black")                                  # body
    B(bm, (-.075, -.03, 0), (-.045, .025, .083), "plastic_grey")                            # grip bulge (right hand side)
    B(bm, (-.07, -.0255, .058), (.07, -.025, .083), "plastic_grey")                         # front top band
    cyl(bm, (.015, -.045, .04), .03, .04, "Y", "plastic_grey", 16)                       # lens barrel
    cyl(bm, (.015, -.06, .04), .022, .012, "Y", "black", 16)
    cyl(bm, (.015, -.0665, .04), .017, .002, "Y", "glass", 16)
    B(bm, (.045, -.026, .066), (.068, -.025, .08), "porcelain")                           # flash window
    B(bm, (-.035, -.026, .066), (-.02, -.025, .078), "glass")                              # viewfinder front
    B(bm, (-.035, .025, .066), (-.02, .026, .078), "glass")                                # viewfinder back
    cyl(bm, (-.055, -.005, .093), .007, .01, "Z", "silver", 10)                             # shutter button
    cyl(bm, (.04, .005, .091), .012, .006, "Z", "plastic_grey", 12)                        # film wind dial
    B(bm, (-.02, .0255, .01), (.03, .026, .04), "plastic_beige")                           # film window on back
    B(bm, (.074, -.005, .06), (.076, .005, .07), "silver")                                 # strap lug
item("photo_camera", camera, "props_tools")

# ---- sprinkler 0.12 x 0.12 x 0.15: spike base, impact head turns about Z as sprinkler_head ----
HZ = .085
def sprinkler_base(bm):
    cyl(bm, (0, 0, .006), .06, .012, "Z", "bin_green", 16)                                 # flat base
    cyl(bm, (0, 0, .02), .035, .016, "Z", "bin_green", 12, r2=.02)
    cyl(bm, (0, 0, .055), .012, .06, "Z", "brass", 10)                                    # riser
    cyl_between(bm, (.035, 0, .015), (.058, 0, .015), .01, "plastic_grey", 8)              # hose connector
    cyl(bm, (-.03, .03, .013), .006, .004, "Z", "silver", 6)
def sprinkler_head(bm):                         # local origin = bearing on top of the riser
    cyl(bm, (0, 0, .01), .014, .02, "Z", "brass", 10)
    cyl_between(bm, (0, 0, .015), (0, -.05, .04), .006, "brass", 8)                       # nozzle tube, angled up
    cyl(bm, (0, -.052, .041), .008, .006, "Y", "black", 8)
    cyl_between(bm, (0, 0, .02), (0, 0, .058), .003, "silver", 6)                         # arm spring post
    B(bm, (-.004, -.055, .058), (.004, .03, .064), "silver")                              # impact arm
    B(bm, (-.006, -.058, .045), (.006, -.054, .062), "black")                             # deflector spoon
    B(bm, (-.004, .02, .05), (.004, .03, .058), "silver")
s = item("sprinkler", sprinkler_base, "props_outside"); child(s, "sprinkler_head", sprinkler_head, (0, 0, HZ))

bpy.context.view_layer.update()
for name, root, folder in ITEMS:
    d = f"{OUT}/{folder}"; os.makedirs(d, exist_ok=True)
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:14s} tris={sum(tris(o) for o in objs):4d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} parts={[o.name for o in objs]}")
    export(d, name, objs)
