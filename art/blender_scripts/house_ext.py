"""While You Were Out - outsides of houses (brief 3, part 2).  Run: python3 house_ext.py <out_dir>
Front toward -Y (= Unity +Z). Walls: the -Y face is the outside (siding / brick), the +Y face matches wall_plain."""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
pi = math.pi
ITEMS = []
def item(name, build, mat=MP): o = obj(name, build, mat); ITEMS.append((name, o)); return o
def child(parent, name, build, loc, mat=MP):
    o = obj(name, build, mat); o.parent = parent; o.location = loc; return o

# ================================ roof set: 1 x 1 tiles, rising 0.5 per tile toward +Y ================================
RISE, TH = .5, .08                    # rise per tile, shingle thickness
def slope_z(y): return RISE*(y + .5)  # underside height across a tile
def shingle_slab(bm, x0, x1, y0, y1, z_of_y):
    """Shingle slab between y0 and y1 following z_of_y, with three courses of shingle lips."""
    prof = [(y0, z_of_y(y0)), (y1, z_of_y(y1)), (y1, z_of_y(y1) + TH), (y0, z_of_y(y0) + TH)]
    extrude_profile(bm, prof, x0, x1, 'X', "roof", lambda i: {0: "ceiling", 1: "roof", 2: "roof", 3: "roof"}[i])
def courses(bm, x0, x1, y0, y1, z_of_y, n=3):
    """Shadow lines across the slope, sitting just above the shingle surface."""
    for k in range(1, n):
        y = y0 + (y1 - y0)*k/n; z = z_of_y(y) + TH
        seg_box(bm, (x0, y - .02, z + .003), (x1, y - .02, z + .003), .012, .006, "black")
def roof_slope(bm):
    shingle_slab(bm, -.5, .5, -.5, .5, slope_z); courses(bm, -.5, .5, -.5, .5, slope_z)
def roof_corner(bm):                  # slope with a fascia board along its -X end (mirror X for the other end)
    roof_slope(bm)
    prof = [(-.5, slope_z(-.5) - .12), (.5, slope_z(.5) - .12), (.5, slope_z(.5) + TH + .01), (-.5, slope_z(-.5) + TH + .01)]
    extrude_profile(bm, prof, -.54, -.5, 'X', "trim", lambda i: "trim")
def roof_ridge(bm):                   # peak tile for odd spans: up to the middle, then down, with a cap
    up = lambda y: RISE*(y + .5); dn = lambda y: RISE*(.5 - y)
    shingle_slab(bm, -.5, .5, -.5, 0, up); shingle_slab(bm, -.5, .5, 0, .5, dn)
    courses(bm, -.5, .5, -.5, 0, up, 2); courses(bm, -.5, .5, 0, .5, dn, 2)
    extrude_profile(bm, [(-.08, .25 + TH - .03), (.08, .25 + TH - .03), (0, .25 + TH + .05)], -.5, .5, 'X', "slab", lambda i: "slab")
def roof_gable(bm):                   # end-wall triangle under one row of slope, sits on the wall line (0.2 thick)
    extrude_profile(bm, [(-.5, 0), (.5, 0), (.5, RISE)], -.1, .1, 'X', "trim", lambda i: "trim")
    for k in range(1, 3):             # siding lines on both faces
        z = k*RISE/3; y0 = -.5 + z/RISE
        for x in (-.1005, .1):
            B(bm, (x, y0 + .01, z), (x + .0005, .5, z + .012), "slab")
def roof_gable_fill(bm):              # 1 x 0.5 strip of siding under the gable triangles of higher rows
    B(bm, (-.1, -.5, 0), (.1, .5, RISE), "trim")
    for x in (-.1005, .1): B(bm, (x, -.5, .25), (x + .0005, .5, .262), "slab")
item("roof_slope", roof_slope); item("roof_corner", roof_corner); item("roof_ridge", roof_ridge)
item("roof_gable", roof_gable); item("roof_gable_fill", roof_gable_fill)

# ================================ exterior walls: 1 x 0.2 x 3 ================================
T, H, BB = .2, 3.0, .1
def ext_profile(z0, z1, kind):
    """(y, z) profile from z0 to z1: outside face (-Y) shaped as lap siding or brick courses,
    inside face (+Y) flat with the baseboard band. Returns points and a colour function."""
    pts = []; cols = []
    yi, yo = T/2, -T/2
    # inside face, top to bottom (with baseboard split)
    pts.append((yi, z1)); cols.append("paint")
    if z0 < BB < z1: pts.append((yi, BB)); cols.append("trim")
    pts.append((yi, z0)); cols.append("concrete" if z0 == 0 else ("trim"))     # bottom / sill face
    # outside face, bottom to top
    if kind == "siding":
        step = .25; z = z0
        if z0 == 0:                                    # concrete foundation band
            pts.append((yo, 0)); cols.append("concrete"); pts.append((yo, .3)); cols.append("concrete"); z = .3
        else:
            pts.append((yo, z0)); cols.append("trim")
        while z < z1 - 1e-6:                           # each board: thin at the top, thick at the bottom
            zn = min(z1, z + step)
            pts.append((yo + .012, zn - .001)); cols.append("trim")
            if zn < z1 - 1e-6: pts.append((yo, zn)); cols.append("slab")
            z = zn
        pts.append((yo, z1)); cols.append("trim")
    else:                                              # brick: courses with recessed mortar lines
        # here cols[i] is the colour of the segment that STARTS at pts[i] (see wall_block)
        z = z0; pts.append((yo, z0)); cols.append("brick")
        course = .25
        while z < z1 - 1e-6:
            zn = min(z1, z + course)
            if zn < z1 - 1e-6:
                pts += [(yo, zn - .02), (yo + .012, zn - .02), (yo + .012, zn), (yo, zn)]
                cols += ["mortar_hint", "mortar_hint", "mortar_hint", "brick"]
            z = zn
        pts.append((yo, z1)); cols.append("brick")
    # top face back to start
    return pts, cols

def wall_block(bm, x0, x1, z0, z1, kind, end_col=None):
    pts, cols = ext_profile(z0, z1, kind)
    # colours: segment i runs from pts[i] to pts[i+1]; the profile closes from last point back to the first (top face)
    seg_cols = []
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        if i == len(pts) - 1: seg_cols.append("paint" if kind == "siding" else "paint")      # top face
        elif abs(a[0] - T/2) < 1e-6 and abs(b[0] - T/2) < 1e-6:                                # inside face
            seg_cols.append("trim" if max(a[1], b[1]) <= BB + 1e-6 else "paint")
        elif abs(a[1] - b[1]) < 1e-6 and a[1] == z0:                                         # bottom face
            seg_cols.append("concrete")
        else:                                                                                # outside face
            c = cols[i] if kind == "brick" else (cols[i + 1] if i + 1 < len(cols) else cols[-1])
            seg_cols.append("slab" if c == "mortar_hint" else ("concrete" if (kind == "siding" and z0 == 0 and max(a[1], b[1]) <= .3 + 1e-6) else ("trim" if kind == "siding" else c)))
    extrude_profile(bm, pts, x0, x1, 'X', end_col or ("trim" if kind == "siding" else "brick"), lambda i: seg_cols[i])
    if kind == "brick":                       # head joints: vertical mortar lines, staggered half a brick per course
        k = round(z0/.25); z = z0
        while z < z1 - 1e-6:
            zt = min(z1, k*.25 + .25) - (.02 if k*.25 + .25 < z1 - 1e-6 else 0)
            xs = (k % 2)*.25 - 1.0
            while xs < x1:
                a, b = max(x0, xs - .01), min(x1, xs + .01)      # a joint on a tile edge is split half-and-half between tiles
                if b - a > .004 and zt - z > .03:
                    B(bm, (a, -T/2 - .002, z), (b, -T/2 + .001, zt), "slab")
                xs += .5
            k += 1; z = k*.25

OW, DH = .7, 2.1                        # doorway opening, like doorway_plain
WX, WZ0, WZ1 = .35, .9, 2.1             # window opening, like wall_window
def wall(kind):
    return lambda bm: wall_block(bm, -.5, .5, 0, H, kind)
def wall_window(kind):
    def f(bm):
        wall_block(bm, -.5, -WX, 0, H, kind); wall_block(bm, WX, .5, 0, H, kind)
        wall_block(bm, -WX, WX, 0, WZ0, kind); wall_block(bm, -WX, WX, WZ1, H, kind)
        for z in (WZ0 - .02,):                                               # sill and head, inside the wall depth
            B(bm, (-WX, -T/2, z), (WX, T/2 - .03, WZ0), "concrete" if kind == "brick" else "trim")
    return f
def wall_doorway(kind):
    def f(bm):
        wall_block(bm, -.5, -OW/2, 0, H, kind); wall_block(bm, OW/2, .5, 0, H, kind)
        wall_block(bm, -OW/2, OW/2, DH, H, kind)
    return f
def glass(bm): box(bm, (-WX, -.01, -(WZ1 - WZ0)/2), (WX, .01, (WZ1 - WZ0)/2), {}, "glass")
def door(bm):                           # same door as door_plain: 0.7 x 0.05 x 2.1, hinge at local x 0
    DT = .05
    box(bm, (0, -DT/2, 0), (OW, DT/2, DH), {}, "door")
    for y in (-DT/2 - .008, DT/2):
        for z0, z1 in ((0.2, 0.95), (1.1, 1.9)): box(bm, (.12, y, z0), (OW - .12, y + .008, z1), {}, "door_dark")
    for y in (-DT/2 - .05, DT/2): box(bm, (OW - .11, y, .95), (OW - .05, y + .05, 1.01), {}, "brass")

for kind in ("siding", "brick"):
    item(f"wall_{kind}", wall(kind))
    w = item(f"wall_{kind}_window", wall_window(kind)); child(w, "glass_window", glass, (0, 0, (WZ0 + WZ1)/2), MG)
    d = item(f"wall_{kind}_doorway", wall_doorway(kind)); child(d, "door_plain", door, (-OW/2, 0, 0))

# ================================ porch_step 1 x 1 x 0.2 ================================
def porch_step(bm):
    B(bm, (-.5, -.5, 0), (.5, .5, .17), "concrete")
    B(bm, (-.5, -.5, .17), (.5, .5, .2), "concrete")
    B(bm, (-.5, -.5, .168), (.5, -.49, .172), "slab")                               # nosing line
item("porch_step", porch_step)

# ================================ house numbers 0.12 x 0.02 x 0.2, brass, pivot centre of the back ================================
FONT = {  # 5 x 7, top row first
 "0": ["01110","10001","10011","10101","11001","10001","01110"], "1": ["00100","01100","00100","00100","00100","00100","01110"],
 "2": ["01110","10001","00001","00010","00100","01000","11111"], "3": ["11110","00001","00001","01110","00001","00001","11110"],
 "4": ["00010","00110","01010","10010","11111","00010","00010"], "5": ["11111","10000","11110","00001","00001","10001","01110"],
 "6": ["00110","01000","10000","11110","10001","10001","01110"], "7": ["11111","00001","00010","00100","01000","01000","01000"],
 "8": ["01110","10001","10001","01110","10001","10001","01110"], "9": ["01110","10001","10001","01111","00001","00010","01100"]}
def digit(ch):
    def f(bm):
        cw, chh = .12/5, .2/7
        for r, row in enumerate(FONT[ch]):
            c = 0
            while c < 5:                                                      # merge runs into single blocks
                if row[c] == "1":
                    c2 = c
                    while c2 + 1 < 5 and row[c2 + 1] == "1": c2 += 1
                    z1 = .1 - r*chh; z0 = z1 - chh
                    B(bm, (-.06 + c*cw, -.02, z0), (-.06 + (c2 + 1)*cw, 0, z1), "gold")
                    c = c2 + 1
                else: c += 1
    return f
for n in range(10): item(f"house_number_{n}", digit(str(n)))

# ================================ export ================================
bpy.context.view_layer.update()
d = f"{OUT}/building"; os.makedirs(d, exist_ok=True)
def clean_child_names(root):
    """Blender suffixes duplicate names (glass_window.001). The game finds doors and glass by name, so
    give this item's children their plain names for its export (other holders get a temporary name)."""
    for c in root.children:
        base = c.name.split(".")[0]
        if c.name != base:
            other = bpy.data.objects.get(base)
            if other: other.name = base + "_tmp_" + other.parent.name if other.parent else base + "_tmp"
            c.name = base
for name, root in ITEMS:
    clean_child_names(root)
    objs = [root] + list(root.children)
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:22s} tris={sum(tris(o) for o in objs):4d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} max={hi}")
    export(d, name, objs)
