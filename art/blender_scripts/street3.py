"""While You Were Out - art brief 2, part 5: more life on the street (props_outside).
Pivot bottom centre, front toward -Y (garden_hose: wall-hung, pivot at centre of the back, wall at y = 0).
Run: python3 street3.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build): o = obj(name, build, MP); ITEMS.append((name, o)); return o

def torus(bm, c, R, r, col, seg=20, sides=6, mat=None):
    mat = mat or Matrix.Identity(4); rings = []
    for i in range(seg):
        t = 2*pi*i/seg
        rings.append([bm.verts.new(mat @ Vector((c[0] + (R + r*math.cos(u))*math.cos(t), c[1] + (R + r*math.cos(u))*math.sin(t), c[2] + r*math.sin(u))))
                      for u in [2*pi*k/sides for k in range(sides)]])
    fs = []
    for i in range(seg):
        a, b = rings[i], rings[(i + 1) % seg]
        for k in range(sides):
            fs.append(bm.faces.new((a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k])))
    bmesh.ops.recalc_face_normals(bm, faces=fs); paint(bm, fs, col)
def bowl(bm, c, R, depth, col, seg=16, rings=4, up=False):
    """Spherical cap: shallow dish opening up (up=True) or down."""
    s = 1 if up else -1; verts = []
    for j in range(rings + 1):
        phi = (pi/2)*j/rings; rr = R*math.sin(phi); z = c[2] + s*(-depth*math.cos(phi) + depth) if False else c[2] - s*depth*math.cos(phi)
        verts.append([bm.verts.new((c[0] + rr*math.cos(2*pi*i/seg), c[1] + rr*math.sin(2*pi*i/seg), z)) for i in range(seg)])
    fs = []
    for a, b in zip(verts, verts[1:]):
        for i in range(seg): fs.append(bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i])))
    bmesh.ops.remove_doubles(bm, verts=[v for r in verts for v in r], dist=1e-6)
    paint(bm, [f for f in fs if f.is_valid], col)

# ---- neighborhood_watch_sign 0.6 x 0.1 x 2.3: metal post, a pair of watching eyes, no words ----
def watch_sign(bm):
    B(bm, (-.03, .02, 0), (.03, .08, 2.3), "metal_light")                                      # U-channel post
    for y0, y1, s in ((-.0, .02, -1), (.08, .1, 1)):
        pass
    B(bm, (-.3, -.0, 1.7), (.3, .02, 2.3), "porcelain")                                        # panel
    for s in (-1, 1):                                                                           # both faces
        y = -.003 if s < 0 else .023
        f = lambda a, b, col: B(bm, (a[0], min(y, y - s*.003), a[1]), (b[0], max(y, y - s*.003), b[1]), col)
        B(bm, (-.28, min(0, y), 1.72), (.28, max(.02, y), 2.28), "hazard") if s < 0 else B(bm, (-.28, .02, 1.72), (.28, .023, 2.28), "hazard")
        yy0, yy1 = (-.006, -.003) if s < 0 else (.023, .026)
        for ex in (-.12, .12):                                                                  # two almond eyes
            for dz, w in ((0, .1), (.025, .08), (-.025, .08), (.045, .05), (-.045, .05)):
                B(bm, (ex - w, yy0, 2.03 + dz - .012), (ex + w, yy1, 2.03 + dz + .012), "porcelain")
            p0, p1 = (yy0 - .003, yy0) if s < 0 else (yy1, yy1 + .003)
            B(bm, (ex + s*.03 - .035, p0, 1.995), (ex + s*.03 + .035, p1, 2.065), "black")      # pupils look sideways
        bb0, bb1 = (yy0, yy1)
        B(bm, (-.22, bb0, 2.14), (-.02, bb1, 2.16), "black"); B(bm, (.02, bb0, 2.14), (.22, bb1, 2.16), "black")  # suspicious brows
        B(bm, (-.2, bb0, 1.8), (.2, bb1, 1.84), "black")                                       # bar under the eyes
    for z in (1.8, 2.2): cyl(bm, (0, .05, z), .012, .1, "Y", "metal", 6)                       # bolts
item("neighborhood_watch_sign", watch_sign)

# ---- kids_bike: lying on its side on the lawn (upright it is 0.5 wide x 1.3 long x 0.8 high) ----
def bike(bm):
    def W(p): return (p[2] - .406, p[1], p[0] + .25)   # upright (x across, y along, z up) -> lying on its left side
    def cb(a, b, r, col): cyl_between(bm, W(a), W(b), r, col, 6)
    rw = .24
    for yc in (-.39, .39):                                                                      # wheels
        m = Matrix.Translation(W((0, yc, rw + .04))) @ Matrix.Rotation(0, 4, "Z")
        torus(bm, (0, 0, 0), rw, .025, "black", 18, 5, mat=m)
        torus(bm, (0, 0, 0), rw - .03, .008, "metal_light", 14, 4, mat=m)
        for k in range(6):
            t = pi*k/6
            cb((0, yc + math.cos(t)*(rw - .03), rw + .04 + math.sin(t)*(rw - .03)), (0, yc - math.cos(t)*(rw - .03), rw + .04 - math.sin(t)*(rw - .03)), .003, "metal_light")
    hub_r, hub_f, crank = (0, .39, .28), (0, -.39, .28), (0, .05, .3)
    seat_t, head = (0, .2, .62), (0, -.3, .62)
    for a, b in ((hub_r, crank), (crank, seat_t), (seat_t, hub_r), (seat_t, head), (crank, head), (head, hub_f)):
        cb(a, b, .016, "red")
    B(bm, *sorted_box(W((-.07, .14, .64)), W((.07, .3, .68))), "black")                       # seat
    cb((0, .2, .62), (0, .2, .66), .01, "metal_light")
    cb((-.25, -.3, .78), (.25, -.3, .78), .012, "metal_light"); cb((0, -.3, .62), (0, -.3, .78), .012, "metal_light")
    for s in (-1, 1): cb((s*.25, -.3, .78), (s*.19, -.3, .78), .02, "porcelain")               # grips
    for s in (-1, 1):
        cb((s*.17, -.3, .78), (s*.25, -.28, .78), .003, "hazard")                             # streamers
    cyl(bm, W((0, .05, .3)), .06, .01, "X", "metal", 12)                                      # chainring
    for s in (-1, 1):
        cb((s*.02, .05, .3), (s*.1, .05 + s*.08, .3 - s*.1), .01, "metal")
        B(bm, *sorted_box(W((s*.1 - .04, .05 + s*.08 - .02, .3 - s*.1 - .01)), W((s*.1 + .04, .05 + s*.08 + .02, .3 - s*.1 + .01))), "black")
    B(bm, *sorted_box(W((-.04, .36, .55)), W((.04, .66, .57))), "red")                        # rear fender flap
def sorted_box(a, b): return tuple(min(p, q) for p, q in zip(a, b)), tuple(max(p, q) for p, q in zip(a, b))
item("kids_bike", bike)

# ---- garden_hose 0.6 x 0.3 x 0.5: hose coiled on a wall reel. Wall-hung: back on the wall at y = 0 ----
def hose(bm):
    B(bm, (-.15, -.02, -.2), (.15, 0, .2), "metal")                                          # wall plate
    cyl(bm, (0, -.04, 0), .03, .04, "Y", "metal", 10)
    cyl(bm, (0, -.15, 0), .1, .2, "Y", "bin_green", 14)                                       # drum
    for y in (-.05, -.25): cyl(bm, (0, y, 0), .21, .012, "Y", "bin_green", 18)               # side flanges
    for k in range(6):
        y = -.07 - k*.032
        torus(bm, (0, 0, 0), .145, .016, "leaf", 18, 5, mat=Matrix.Translation((0, y, 0)) @ Matrix.Rotation(pi/2, 4, "X"))   # coils
    cyl_between(bm, (-.13, -.2, -.07), (-.25, -.24, -.2), .016, "leaf", 6)                   # loose end hanging
    cyl_between(bm, (-.25, -.24, -.2), (-.3, -.22, -.24), .016, "leaf", 6)
    cyl(bm, (-.3, -.22, -.25), .02, .03, "Z", "brass", 8)                                     # nozzle
    cyl_between(bm, (.14, -.26, .1), (.14, -.3, .1), .01, "metal", 6); cyl(bm, (.14, -.3, .14), .012, .08, "Z", "plastic_grey", 6)  # crank
item("garden_hose", hose)

# ---- doghouse 0.9 x 1.1 x 0.9: empty ----
def doghouse(bm):
    W_, D_, H_ = .8, 1.0, .55
    B(bm, (-W_/2, -D_/2, 0), (W_/2, D_/2, .05), "fence_wood")                                  # floor
    B(bm, (-W_/2, -D_/2 + .03, .05), (W_/2, D_/2, H_), "red")                                  # body
    B(bm, (-.16, -D_/2 + .02, .05), (.16, -D_/2 + .2, .42), "black")                          # doorway (dark inside)
    for s in (-1, 1):                                                                           # gable ends
        y = -D_/2 + .03 if s < 0 else D_/2
        v = [bm.verts.new(p) for p in ((-W_/2, y, H_), (W_/2, y, H_), (0, y, .82))]
        f = bm.faces.new(v if s > 0 else list(reversed(v))); paint(bm, [f], "red")
    for s in (-1, 1):                                                                           # roof slopes
        m = Matrix.Translation((s*W_/4, 0, (H_ + .82)/2)) @ Matrix.Rotation(s*math.atan2(.82 - H_, W_/2), 4, "Y")
        B(bm, (-.26, -.55, -.02), (.26, .55, .02), "roof", mat=m)
    B(bm, (-.02, -.55, .84), (.02, .55, .9), "roof")                                          # ridge
    B(bm, (-.2, -D_/2 + .02, .44), (.2, -D_/2 + .03, .51), "porcelain")                        # blank name board
    B(bm, (-.2, -D_/2 + .012, .05), (.2, -D_/2 + .03, .08), "fence_wood")                      # threshold
    cyl(bm, (.32, -.5, .03), .07, .06, "Z", "metal_light", 12, r2=.08)                         # empty bowl
    cyl(bm, (.32, -.5, .055), .055, .012, "Z", "black", 12)
    cyl_between(bm, (-.4, -.35, .2), (-.45, -.48, .02), .008, "metal", 4)                    # chain from the wall...
    cyl_between(bm, (-.45, -.48, .02), (-.3, -.5, .015), .008, "metal", 4)                  # ...to an empty collar
    torus(bm, (-.28, -.5, .015), .05, .012, "red", 12, 4)
item("doghouse", doghouse)

# ---- grill 0.6 x 0.6 x 1: kettle barbecue ----
def grill(bm):
    c = (0, 0, .72)
    bowl(bm, c, .27, .27, "black", 16, 5)                                                       # kettle bowl
    bowl(bm, (0, 0, .73), .27, .2, "black", 16, 4, up=True)                                     # lid
    cyl(bm, (0, 0, .73), .275, .02, "Z", "metal", 16)                                           # lid seam
    cyl(bm, (0, 0, .96), .03, .02, "Z", "metal_light", 8)
    B(bm, (-.07, -.012, .97), (.07, .012, 1.0), "oak")                                          # lid handle
    for s in (-1, 1): B(bm, (s*.06 - .01, -.01, .94), (s*.06 + .01, .01, .975), "metal_light")
    for k in range(3):                                                                           # legs
        t = 2*pi*k/3 + pi/2
        cyl_between(bm, (.17*math.cos(t), .17*math.sin(t), .55), (.28*math.cos(t), .28*math.sin(t), .03), .015, "metal_light", 6)
    cyl(bm, (0, 0, .25), .16, .01, "Z", "metal_light", 12)                                       # ash tray shelf
    for k in (0, 1):
        t = 2*pi*k/3 + pi/2
        cyl(bm, (.28*math.cos(t), .28*math.sin(t), .045), .045, .03, "X", "black", 10)          # wheels
    cyl_between(bm, (.27, 0, .64), (.31, 0, .66), .012, "metal_light", 6)                     # side vent arm
item("grill", grill)

# ---- lawn_chair 0.6 x 0.6 x 0.8: aluminum tube and webbing ----
def lawn_chair(bm):
    r = .012; tube = "metal_light"
    for s in (-1, 1):
        x = s*.28
        cyl_between(bm, (x, -.28, r), (x, .2, r), r, tube, 6)                                    # floor runner
        cyl_between(bm, (x, -.28, 0), (x, -.27, .36), r, tube, 6)                               # front leg
        cyl_between(bm, (x, -.27, .36), (x, .18, .36), r, tube, 6)                              # seat rail
        cyl_between(bm, (x, .18, .36), (x, .28, .8), r, tube, 6)                                # back upright
        cyl_between(bm, (x, .2, 0), (x, .18, .36), r, tube, 6)
        B(bm, (x - .03, -.2, .5), (x + .03, .12, .52), "plastic_beige")                         # armrests
        cyl_between(bm, (x, -.2, .36), (x, -.2, .5), r, tube, 6); cyl_between(bm, (x, .12, .5), (x, .17, .36), r, tube, 6)
    for y, z in ((-.27, .36), (.18, .36), (.28, .8)): cyl_between(bm, (-.28, y, z), (.28, y, z), r, tube, 6)
    cols = ["fabric_teal", "porcelain", "hazard"]
    for k in range(6):                                                                           # seat webbing, front to back
        y = -.24 + k*.072
        B(bm, (-.27, y - .025, .355), (.27, y + .025, .365), cols[k % 3])
    for k in range(6):                                                                           # back webbing, sloping
        t = (k + .5)/6; y = .18 + .1*t; z = .36 + .44*t
        B(bm, (-.27, -.006, -.025), (.27, .006, .025), cols[k % 3], mat=Matrix.Translation((0, y, z)) @ Matrix.Rotation(-math.atan2(.1, .44), 4, "X"))
    for k in range(4):                                                                           # vertical straps woven through
        x = -.2 + k*.133
        B(bm, (x - .025, -.27, .366), (x + .025, .18, .37), cols[(k + 1) % 3])
item("lawn_chair", lawn_chair)

# ---- newspaper 0.35 x 0.12 x 0.1: rolled, rubber band ----
def newspaper(bm):
    m = Matrix.Diagonal((1, 1.2, 1, 1))
    cyl(bm, (0, 0, .05), .05, .35, "X", "porcelain", 10, extra=m)
    cyl(bm, (.176, 0, .05), .03, .003, "X", "slab", 8, extra=m)                                  # rolled ends show grey layers
    cyl(bm, (-.176, 0, .05), .03, .003, "X", "slab", 8, extra=m)
    cyl(bm, (.04, 0, .05), .052, .012, "X", "red", 10, extra=m)                                  # rubber band
    B(bm, (-.17, -.061, .03), (.1, -.059, .07), "slab")                                          # a strip of print showing
item("newspaper", newspaper)

# ---- satellite_dish 2 x 2 x 2.4: the big back-yard kind ----
def dish(bm):
    B(bm, (-.25, -.25, 0), (.25, .25, .08), "concrete")                                         # pad
    cyl(bm, (0, 0, .9), .05, 1.64, "Z", "metal", 10)                                            # pole
    cyl(bm, (0, 0, 1.73), .09, .14, "Z", "metal", 10)                                           # motor mount
    tilt = math.radians(35)                                                                      # dish faces -Y, tipped up
    M = Matrix.Translation((0, -.05, 1.75)) @ Matrix.Rotation(-tilt, 4, "X") @ Matrix.Rotation(pi/2, 4, "X")
    R, depth, seg, rings = .98, .25, 20, 5
    vs = []
    for j in range(rings + 1):
        rr = R*j/rings; z = depth*(rr/R)**2
        vs.append([bm.verts.new(M @ Vector((rr*math.cos(2*pi*i/seg), rr*math.sin(2*pi*i/seg), -z))) for i in range(seg)])
    fs = []
    for a, b in zip(vs, vs[1:]):
        for i in range(seg): fs.append(bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i])))
    bmesh.ops.remove_doubles(bm, verts=vs[0], dist=1e-6)
    fs = [f for f in fs if f.is_valid]
    for k, f in enumerate(fs): paint(bm, [f], "metal_light" if (k // seg) % 2 == 0 else "metal")   # mesh rings
    bmesh.ops.solidify(bm, geom=fs, thickness=.015)
    rim = [M @ Vector((R*math.cos(2*pi*i/seg), R*math.sin(2*pi*i/seg), -depth)) for i in range(seg)]
    for i in range(seg): cyl_between(bm, rim[i], rim[(i + 1) % seg], .015, "metal", 4)
    focus = M @ Vector((0, 0, .45))                                                              # LNB on a tripod
    for i in (0, 7, 13): cyl_between(bm, rim[i], focus, .012, "metal", 4)
    cyl(bm, tuple(focus), .05, .12, "Z", "plastic_grey", 8)
item("satellite_dish", dish)

bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
for name, root in ITEMS:
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:24s} tris={sum(tris(o) for o in objs):5d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} max={hi}")
    export(d, name, objs)
