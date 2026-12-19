"""While You Were Out - making rooms look lived in.  Run: python3 decor.py <out_dir>
Floor pieces: pivot bottom center. Wall pieces (curtains, clock, phone): pivot at the center of the back,
front toward -Y (= Unity +Z)."""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def add(name, build, recenter=True): ITEMS.append((name, obj(name, build, MP), recenter))

def flat(bm, pts, z, color):
    """A flat, upward-facing polygon (pattern piece on a rug)."""
    f = bm.faces.new([bm.verts.new((x, y, z)) for x, y in pts]); paint(bm, [f], color)
    if f.normal.z < 0: f.normal_flip()
def ring(cx, cy, r, n=12, a0=0): return [(cx + r*math.cos(a0 + 2*pi*k/n), cy + r*math.sin(a0 + 2*pi*k/n)) for k in range(n)]

# ---------------- rugs: loud '90s patterns, 0.015 high ----------------
def rug(W, D, seed):
    def f(bm):
        rnd = random.Random(seed); hw, hd = W/2, D/2; T = .015; z = T + .0004
        box(bm, (-hw, -hd, 0), (hw, hd, T), {"+z": "black"}, "black")
        b = .06*W                                                                    # border bands
        for inset, col in ((.0, "rug_teal"), (b*.5, "curtain"), (b, "black")):
            x0, y0 = -hw + inset, -hd + inset
            flat(bm, [(x0, y0), (-x0, y0), (-x0, -y0), (x0, -y0)], z + inset*.0001, col)
        cols = ["rug_teal", "curtain", "hazard", "fabric_mauve", "blanket", "porcelain"]
        ix, iy = hw - b*1.4, hd - b*1.4
        for _ in range(int(14*W*D) + 6):                                             # confetti shapes
            x, y = rnd.uniform(-ix + .08, ix - .08), rnd.uniform(-iy + .08, iy - .08); s = rnd.uniform(.05, .13)*min(W, 1.2)
            kind = rnd.choice(["tri", "circle", "bar", "zig"]); c = rnd.choice(cols); zz = z + .0006 + rnd.random()*.0003
            if kind == "tri":
                a = rnd.uniform(0, 2*pi); flat(bm, ring(x, y, s, 3, a), zz, c)
            elif kind == "circle": flat(bm, ring(x, y, s*.6, 12), zz, c)
            elif kind == "bar":
                a = rnd.uniform(0, pi); dx, dy = math.cos(a)*s, math.sin(a)*s; nx, ny = -dy*.18, dx*.18
                flat(bm, [(x - dx - nx, y - dy - ny), (x + dx - nx, y + dy - ny), (x + dx + nx, y + dy + ny), (x - dx + nx, y - dy + ny)], zz, c)
            else:
                pts = [(x + (k - 2)*s*.45, y + (s*.35 if k % 2 else -s*.35)) for k in range(5)]
                for (ax, ay), (bx, by) in zip(pts, pts[1:]):
                    nx, ny = -(by - ay), (bx - ax); L = math.hypot(nx, ny); nx, ny = nx/L*.012, ny/L*.012
                    flat(bm, [(ax - nx, ay - ny), (bx - nx, by - ny), (bx + nx, by + ny), (ax + nx, ay + ny)], zz, c)
    return f
add("rug_large", rug(2.0, 1.4, 4)); add("rug_small", rug(1.0, .7, 9))

# ---------------- curtains 1 x 0.12 x 1.5: pivot centre of the back, top edge at +0.75 ----------------
def rod(bm):
    cyl(bm, (0, -.1, .73), .012, 1.0, "X", "brass", 8)
    for s in (-1, 1):
        cyl(bm, (s*.5, -.1, .73), .02, .01, "X", "brass", 8)
        B(bm, (s*.46 - .01, -.1, .72), (s*.46 + .01, 0, .74), "brass")                # brackets to the wall
def pleats(bm, x0, x1, y_back, z0, z1, n):
    """Pleated fabric: a solid backing panel plus rounded folds in front."""
    B(bm, (x0, y_back - .02, z0), (x1, y_back, z1), "curtain")
    w = (x1 - x0)/n
    for k in range(n):
        cyl(bm, (x0 + w*(k + .5), y_back - .02, (z0 + z1)/2), w*.45, z1 - z0, "Z", "curtain", 6)
def curtain_closed(bm):
    rod(bm)
    pleats(bm, -.5, .5, -.02, -.75, .715, 12)                                          # full width, full drop: blocks the view
    for x in (-.5 + k*(1/12) for k in range(13)): cyl(bm, (min(max(x, -.49), .49), -.1, .73), .016, .01, "X", "brass", 6)
def curtain_open(bm):
    rod(bm)
    for s in (-1, 1):                                                                   # gathered at each side, tied back
        x0, x1 = sorted((s*.5, s*.31))
        pleats(bm, x0, x1, -.02, -.75, .715, 4)
        B(bm, (x0 - .005, -.12, -.12), (x1 + .005, -.02, -.09), "hazard")              # tie-back
add("curtain_closed", curtain_closed, recenter=False); add("curtain_open", curtain_open, recenter=False)

# ---------------- nightstand 0.45 x 0.4 x 0.55 ----------------
def nightstand(bm):
    B(bm, (-.225, -.2, .52), (.225, .2, .55), "oak")
    B(bm, (-.21, -.18, .05), (.21, .19, .52), "oak")
    for x in (-.19, .19):
        for y in (-.16, .17): B(bm, (x - .02, y - .02, 0), (x + .02, y + .02, .05), "oak")
    B(bm, (-.2, -.19, .36), (.2, -.18, .5), "door")                                    # drawer
    B(bm, (-.03, -.2, .42), (.03, -.19, .44), "brass")
    B(bm, (-.2, -.181, .08), (.2, -.18, .34), "door_dark")                              # open shelf
add("nightstand", nightstand)

# ---------------- desk 1.2 x 0.6 x 0.75 ----------------
def desk(bm):
    B(bm, (-.6, -.3, .72), (.6, .3, .75), "oak")
    B(bm, (-.58, -.28, 0), (-.18, .28, .72), "oak")                                    # drawer pedestal
    for k, (z0, z1) in enumerate(((.5, .7), (.27, .48), (.03, .25))):
        B(bm, (-.57, -.29, z0), (-.19, -.28, z1), "door")
        B(bm, (-.42, -.30, (z0 + z1)/2 - .01), (-.34, -.29, (z0 + z1)/2 + .01), "brass")
    for y in (-.25, .25): B(bm, (.52, y - .03, 0), (.58, y + .03, .72), "oak")         # legs
    B(bm, (-.18, .22, .3), (.58, .25, .72), "oak")                                     # modesty panel
    B(bm, (-.17, -.28, .64), (.5, .2, .72), "oak")                                     # pencil drawer housing
    B(bm, (-.1, -.29, .655), (.44, -.28, .705), "door")
add("desk", desk)

# ---------------- houseplant 0.5 x 0.5 x 1.1 ----------------
def houseplant(bm):
    cyl(bm, (0, 0, .14), .13, .28, "Z", "terracotta", 12, r2=.16)
    cyl(bm, (0, 0, .29), .165, .03, "Z", "terracotta", 12)                             # pot rim
    cyl(bm, (0, 0, .305), .14, .005, "Z", "dirt", 12)
    rnd = random.Random(2)
    for k in range(13):                                                                 # stems with broad leaves
        a = k*2.4; tip_h = rnd.uniform(.55, 1.05); r = rnd.uniform(.05, .17) + .05*(tip_h < .7)
        stem_top = Vector((math.cos(a)*r*.5, math.sin(a)*r*.5, tip_h - .1))
        cyl_between(bm, (0, 0, .3), stem_top, .006, "leaf_dark", 4)
        leaf_c = stem_top + Vector((math.cos(a)*.06, math.sin(a)*.06, .04))
        m = (Matrix.Translation(leaf_c) @ Matrix.Rotation(a, 4, "Z") @ Matrix.Rotation(rnd.uniform(-.6, -.2), 4, "Y")
             @ Matrix.Diagonal((.13, .055, .012, 1)))
        res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1, matrix=m)
        paint(bm, list({f for v in res["verts"] for f in v.link_faces}), "leaf" if k % 2 else "leaf_dark")
add("houseplant", houseplant)

# ---------------- clock_wall 0.3 x 0.05 x 0.3: pivot centre of the back ----------------
def clock(bm):
    cyl(bm, (0, -.02, 0), .15, .04, "Y", "black", 20)                                 # frame
    cyl(bm, (0, -.041, 0), .132, .004, "Y", "porcelain", 20)                          # face
    for k in range(12):
        a = k*pi/6; L = .022 if k % 3 == 0 else .012
        m = Matrix.Translation((math.sin(a)*.115, -.044, math.cos(a)*.115)) @ Matrix.Rotation(-a, 4, "Y")
        B(bm, (-.003, -.001, -L/2), (.003, .001, L/2), "black", mat=m)
    for a, L, w in ((pi*.35, .07, .006), (pi*1.3, .1, .004)):                           # hands at ten past ten-ish
        m = Matrix.Translation((0, -.047, 0)) @ Matrix.Rotation(-a, 4, "Y")
        B(bm, (-w/2, -.001, -.01), (w/2, .001, L), "black", mat=m)
    cyl(bm, (0, -.049, 0), .008, .004, "Y", "red", 8)
    B(bm, (-.03, -.002, -.03), (.03, 0, .03), "black")                                 # hanger plate (back)
add("clock_wall", clock, recenter=False)

# ---------------- phone_wall 0.2 x 0.1 x 0.25: base, hung handset, curly cord; pivot centre of the back ----------------
def phone(bm):
    B(bm, (-.1, -.04, -.11), (.1, 0, .11), "plastic_beige")                            # base on the wall
    B(bm, (-.095, -.041, .07), (-.005, -.04, .1), "plastic_grey")                      # handset cradle
    for r in range(4):                                                                  # keypad beside the handset
        for c in range(3): B(bm, (.02 + c*.025, -.043, .045 - r*.03), (.04 + c*.025, -.04, .065 - r*.03), "porcelain")
    B(bm, (.02, -.043, .075), (.09, -.04, .095), "red")                                 # ringer light / label
    hs = -.05                                                                           # handset hanging on the front-left
    B(bm, (hs - .025, -.075, -.08), (hs + .025, -.04, .09), "plastic_beige")           # grip
    B(bm, (hs - .03, -.09, .055), (hs + .03, -.045, .105), "plastic_beige")            # earpiece
    B(bm, (hs - .03, -.09, -.1), (hs + .03, -.045, -.05), "plastic_beige")             # mouthpiece
    cyl(bm, (hs, -.091, .08), .018, .003, "Y", "plastic_grey", 8)
    cyl(bm, (hs, -.091, -.075), .018, .003, "Y", "plastic_grey", 8)
    path = [Vector((hs, -.065, -.1)), Vector((hs + .005, -.06, -.122)), Vector((.0, -.05, -.123)), Vector((.03, -.04, -.11))]
    pts = []                                                                            # curly cord: a coil wound along the path
    for i in range(len(path) - 1):
        a, b = path[i], path[i + 1]
        for k in range(10):
            t = k/10; p = a.lerp(b, t); d = (b - a).normalized()
            u = d.cross(Vector((0, 1, 0))).normalized(); v = d.cross(u)
            ang = (i*10 + k)*1.4
            pts.append(p + (u*math.cos(ang) + v*math.sin(ang))*.006)
    pts.append(path[-1])
    for a, b in zip(pts, pts[1:]): cyl_between(bm, a, b, .003, "plastic_beige", 3)
    zs = [v.co.z for v in bm.verts]; dz = -(min(zs) + max(zs))/2                      # centre the back vertically
    for v in bm.verts: v.co.z += dz
add("phone_wall", phone, recenter=False)

# ---------------- export ----------------
bpy.context.view_layer.update()
d = f"{OUT}/props_furniture"; os.makedirs(d, exist_ok=True)
for name, root, rc in ITEMS:
    if rc:
        vs = root.data.vertices
        cx = (min(v.co.x for v in vs) + max(v.co.x for v in vs))/2; cy = (min(v.co.y for v in vs) + max(v.co.y for v in vs))/2
        root.data.transform(Matrix.Translation((-cx, -cy, -min(v.co.z for v in vs)))); bpy.context.view_layer.update()
    pts = [root.matrix_world @ Vector(c) for c in root.bound_box]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]; hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    print(f"{name:15s} tris={tris(root):4d} size={[round(h - l, 3) for h, l in zip(hi, lo)]} min={lo} max={hi}")
    export(d, name, [root])
