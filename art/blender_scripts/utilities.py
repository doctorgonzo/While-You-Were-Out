"""Utility workers: five made-up companies, each with worker skins (male + female, blocky bodies), a hard hat and a hi-vis
vest (both on the `character` material, so their colours come from the skin), a vehicle with the company livery
(shared palette.png), and a 2D logo PNG.
Companies (all invented): Lantern Electric, Partyline Telephone, Undertown Sewer & Water, Kettle Gas, Static Cable TV.
Run: python3 utilities.py <out_dir>"""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix
from PIL import Image
mats = setup(OUT); MP = mats["palette"]
pi = math.pi

# ============================== skins (character palette) ==============================
CELLS = ["head", "face", "eyes", "mouth", "hair", "neck", "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat", "eye_white", "brow", "ear", "vest", "vest_stripe"]
def cell_uv(c): i = CELLS.index(c); r, q = divmod(i, 8); return ((q + .5)/8, 1 - (r + .5)/8)
bsrc = open(f"{HERE}/blocky2.py").read()
G = {}; exec(bsrc[bsrc.index("def skin(skin_c"):bsrc.index("MALE = {")], G); skin = G["skin"]
S1, S2, S3, S4, S5 = "e8c0a0", "d0a080", "a87050", "6a4428", "f0d0b8"
CO = {   # company: shirt, trim, pants, hard hat, vest, vest stripe, badge (logo patch colour)
  "electric":  dict(top="e8d040", trim="2a2a2a", pants="2a3a5a", hat="f0d020", vest="f0e040", stripe="c8c8c8", badge="1a1a1a"),
  "telephone": dict(top="6a8ac8", trim="e8e8e8", pants="3a3a44", hat="e8e8e8", vest="f08a20", stripe="d8d8d8", badge="2a4a9a"),
  "sewer":     dict(top="3a6a3a", trim="2a4a2a", pants="4a4a3a", hat="e8e8e8", vest="d0f040", stripe="d0d0d0", badge="1a5a2a"),
  "gas":       dict(top="e8e4d8", trim="f06a10", pants="2a2a30", hat="f06a10", vest="f06a10", stripe="d8d8d8", badge="f06a10"),
  "cable":     dict(top="2a8a8a", trim="1a5a5a", pants="4a4a50", hat="2a2a2a", vest="f0e040", stripe="c8c8c8", badge="e04aa0"),
  "water":     dict(top="a8c8e8", trim="2a4a9a", pants="2a3a5a", hat="2a6ac8", vest="f0e040", stripe="d0d0d0", badge="2a6ac8"),
  "sanitation":dict(top="6a6a50", trim="3a3a2a", pants="3a3a2a", hat="f0f0e8", vest="f08a20", stripe="d8d8d8", badge="3a7a2a"),
  "oil":       dict(top="7a2a2a", trim="e8c040", pants="2a2a2a", hat="e8c040", vest="f0e040", stripe="c8c8c8", badge="7a2a2a"),
}
SK = f"{OUT}/characters/skins"; os.makedirs(SK, exist_ok=True)
def write_palette(path, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(cols[c][k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(path)
people = {"male": [(S2, "3a2a1a"), (S4, "141414")], "female": [(S1, "8a4a1a"), (S3, "1a1a1a")]}
SKIN_NAMES = []
for co, c in CO.items():
    for g, ppl in people.items():
        for k, (sk, hair) in enumerate(ppl):
            d = skin(sk, hair, c["top"], c["pants"], "5a3a20", trim=c["trim"], accent=c["trim"], belt="3a2a1c",
                     badge=c["badge"], hat=c["hat"], sole="2a1a10", mouth="8a4a40" if g == "male" else "a04050")
            d.update(eye_white="ece6d6", brow=hair, ear=sk, vest=c["vest"], vest_stripe=c["stripe"])
            n = f"{g}_{co}_worker" + ("" if k == 0 else "_2"); write_palette(f"{SK}/{n}.png", d); SKIN_NAMES.append(n)

# ============================== hard hat and vests (character material, blocky) ==============================
CM = bpy.data.materials.new("character"); CM.use_nodes = True
_t = CM.node_tree.nodes.new("ShaderNodeTexImage"); _t.image = bpy.data.images.load(f"{SK}/male_electric_worker.png"); _t.interpolation = 'Closest'
CM.node_tree.links.new(_t.outputs[0], CM.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
def cbox(bm, lo, hi, cell, M=None):
    res = bmesh.ops.create_cube(bm, size=1, matrix=(M or Matrix.Identity(4)) @ Matrix.LocRotScale(Vector([(a + b)/2 for a, b in zip(lo, hi)]), None, Vector([b - a for a, b in zip(lo, hi)])))
    uv = bm.loops.layers.uv.verify(); u = cell_uv(cell)
    for f in {f for v in res["verts"] for f in v.link_faces}:
        for l in f.loops: l[uv].uv = u
def cobj(name, build):
    bm = bmesh.new(); build(bm); me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); me.materials.append(CM)
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o); return o
def hard_hat(bm):        # pivot: centre of the hat's bottom edge, worn 0.142 above the Head bone (bottom at 1.79)
    cbox(bm, (-.13, -.135, 0), (.13, .13, .085), "hat")             # shell, clears both heads and the female hair
    cbox(bm, (-.11, -.115, .085), (.11, .11, .115), "hat")          # crown
    cbox(bm, (-.02, -.14, .07), (.02, .135, .125), "hat")           # ridge front to back
    cbox(bm, (-.135, -.2, 0), (.135, -.13, .014), "hat")            # front brim
    cbox(bm, (-.135, .13, 0), (.135, .15, .014), "hat")
    cbox(bm, (-.035, -.137, .03), (.035, -.135, .065), "badge")     # company sticker on the front
def vest(female):        # pivot: the character's origin; front panels, back panel, shoulder straps, reflective stripes
    fy, by_, w, wn = (-.19, .155, .235, .17) if female else (-.163, .163, .238, .225)
    def build(bm):
        for s in (-1, 1):
            cbox(bm, (min(s*.035, s*w), fy - .012, 1.1), (max(s*.035, s*w), fy, 1.48), "vest")               # front halves, open at the middle
            cbox(bm, (min(s*.035, s*w), fy - .014, 1.2), (max(s*.035, s*w), fy - .012, 1.24), "vest_stripe")
            cbox(bm, (min(s*.035, s*w), fy - .014, 1.32), (max(s*.035, s*w), fy - .012, 1.36), "vest_stripe")
            cbox(bm, (min(s*.06, s*.14), fy, 1.48), (max(s*.06, s*.14), by_, 1.535), "vest")                 # over the shoulders
            cbox(bm, (min(s*w, s*(w + .012)), fy, 1.1), (max(s*w, s*(w + .012)), by_, 1.36), "vest")         # sides, under the arms
        cbox(bm, (-w, by_, 1.1), (w, by_ + .012, 1.48), "vest")                                                # back
        cbox(bm, (-w, by_ + .012, 1.2), (w, by_ + .014, 1.24), "vest_stripe"); cbox(bm, (-w, by_ + .012, 1.32), (w, by_ + .014, 1.36), "vest_stripe")
        cbox(bm, (-.09, by_ + .012, 1.38), (.09, by_ + .014, 1.46), "badge")                                   # company panel on the back
        cbox(bm, (.08, fy - .014, 1.4), (.13, fy - .012, 1.45), "badge")                                       # chest logo patch
    return build
WORN = [("hard_hat", cobj("hard_hat", hard_hat)), ("safety_vest", cobj("safety_vest", vest(False))),
        ("safety_vest_female", cobj("safety_vest_female", vest(True)))]

# ============================== 2D logos ==============================
import cairocffi as cairo
LOGO = {"electric": ("LANTERN", "ELECTRIC", (.9, .75, .15), (.07, .07, .08)), "telephone": ("PARTYLINE", "TELEPHONE", (.4, .45, .68), (.96, .96, .94)),
        "sewer": ("UNDERTOWN", "SEWER & WATER", (.08, .4, .22), (.96, .96, .94)), "gas": ("KETTLE", "GAS CO.", (1, .42, .04), (.07, .07, .08)),
        "cable": ("STATIC", "CABLE TV", (.15, .55, .55), (.96, .96, .94)),
        "water": ("WELLSPRING", "WATER WORKS", (.68, .84, .9), (.15, .25, .55)), "sanitation": ("CURBSIDE", "SANITATION", (.25, .42, .18), (.96, .96, .94)),
        "oil": ("HEARTHSTONE", "HEATING OIL", (.42, .11, .14), (.9, .75, .15))}
def emblem(c, co, x, y, s, col, col2):
    c.save(); c.translate(x, y); c.scale(s, s); c.set_source_rgb(*col)
    if co == "electric":   # lantern with a lightning bolt
        c.rectangle(-40, -60, 80, 110); c.fill(); c.set_source_rgb(*col2); c.rectangle(-46, -72, 92, 14); c.fill(); c.rectangle(-46, 50, 92, 14); c.fill()
        c.move_to(8, -48); c.line_to(-22, 6); c.line_to(0, 6); c.line_to(-10, 44); c.line_to(24, -12); c.line_to(2, -12); c.line_to(14, -48); c.close_path(); c.fill()
    elif co == "telephone":   # old handset over three rings
        for r in (60, 44, 28): c.set_line_width(8); c.arc(0, 10, r, math.pi*1.15, math.pi*1.85); c.stroke()
        c.set_source_rgb(*col); c.rectangle(-50, 30, 100, 20); c.fill(); c.rectangle(-58, 18, 26, 40); c.fill(); c.rectangle(32, 18, 26, 40); c.fill()
    elif co == "sewer":       # a drop over a manhole cover
        c.move_to(0, -64); c.curve_to(30, -20, 40, 0, 40, 14); c.curve_to(40, 40, 20, 52, 0, 52); c.curve_to(-20, 52, -40, 40, -40, 14); c.curve_to(-40, 0, -30, -20, 0, -64); c.fill()
        c.set_source_rgb(*col2)
        for k in range(-2, 3): c.rectangle(-26, 14 + k*7, 52, 3); c.fill()
    elif co == "gas":         # a kettle with a blue-tipped flame under it
        c.rectangle(-44, -14, 88, 46); c.fill(); c.arc(0, -14, 30, math.pi, 2*math.pi); c.fill(); c.rectangle(44, -6, 26, 10); c.fill()
        c.set_source_rgb(.9, .75, .15); c.move_to(-14, 60); c.curve_to(-20, 46, -4, 42, 0, 34); c.curve_to(6, 44, 20, 46, 14, 60); c.close_path(); c.fill()
    elif co == "water":       # a tap with a drop
        c.rectangle(-50, -40, 70, 22); c.fill(); c.rectangle(10, -40, 22, 50); c.fill(); c.rectangle(-30, -60, 16, 24); c.fill(); c.rectangle(-46, -64, 48, 10); c.fill()
        c.move_to(21, 22); c.curve_to(36, 44, 36, 60, 21, 62); c.curve_to(6, 60, 6, 44, 21, 22); c.fill()
    elif co == "sanitation":  # a trash can
        c.rectangle(-36, -30, 72, 88); c.fill(); c.rectangle(-46, -46, 92, 14); c.fill(); c.rectangle(-12, -58, 24, 12); c.fill()
        c.set_source_rgb(*col2)
        for k in (-18, 0, 18): c.rectangle(k - 3, -18, 6, 64); c.fill()
    elif co == "oil":         # a drop with a flame inside
        c.move_to(0, -64); c.curve_to(30, -20, 44, 0, 44, 16); c.curve_to(44, 44, 22, 58, 0, 58); c.curve_to(-22, 58, -44, 44, -44, 16); c.curve_to(-44, 0, -30, -20, 0, -64); c.fill()
        c.set_source_rgb(*col2); c.move_to(-16, 44); c.curve_to(-26, 20, -4, 10, 0, -8); c.curve_to(6, 14, 26, 20, 16, 44); c.close_path(); c.fill()
    else:                     # a TV with a zigzag of static
        c.rectangle(-56, -40, 112, 82); c.fill(); c.set_source_rgb(*col2); c.rectangle(-46, -30, 92, 62); c.fill(); c.set_source_rgb(*col)
        c.set_line_width(7); c.move_to(-40, 4); [c.line_to(-40 + k*10, 4 + (-14 if k % 2 else 14)) for k in range(1, 9)]; c.stroke()
        c.rectangle(-20, 42, 8, 16); c.fill(); c.rectangle(12, 42, 8, 16); c.fill()
    c.restore()
os.makedirs(f"{OUT}/art_logos", exist_ok=True)
FONT = "/usr/share/fonts/truetype/google-fonts/ofl/archivoblack/ArchivoBlack-Regular.ttf"
from PIL import ImageFont, ImageDraw
for co, (n1, n2, col, col2) in LOGO.items():
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, 1024, 512); c = cairo.Context(s)
    c.set_source_rgb(*col); c.rectangle(40, 120, 944, 272); c.fill()                       # badge plate
    c.set_source_rgb(*col2); c.set_line_width(10); c.rectangle(56, 136, 912, 240); c.stroke()
    emblem(c, co, 200, 256, 1.5, col2, col)
    s.write_to_png(f"{OUT}/art_logos/logo_{co}.png")
    im = Image.open(f"{OUT}/art_logos/logo_{co}.png").convert("RGBA"); d = ImageDraw.Draw(im)
    txt = tuple(int(v*255) for v in col2)
    f1 = ImageFont.truetype(FONT, 96 if len(n1) < 9 else 80); f2 = ImageFont.truetype(FONT, 52 if len(n2) < 11 else 42)
    d.text((340, 160), n1, font=f1, fill=txt); d.text((344, 282), n2, font=f2, fill=txt)
    im.save(f"{OUT}/art_logos/logo_{co}.png")

# ============================== vehicles (shared palette) ==============================
ITEMS = []
def item(name, build): o = obj(name, build, MP); ITEMS.append((name, o, "props_outside")); return o
def child(parent, name, build, loc):
    o = obj(name, build, MP); o.parent = parent; o.location = loc; return o
def around(bm, bef, M): bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in bef])
def side_text(bm, s, x_face, y_center, z_top, cell, col):
    """Block letters on the +X (s=1) or -X (s=-1) side, reading front-to-back from outside."""
    bef = set(bm.verts); block_text(bm, s and s and s and s and None or "", 0, 0, cell, 0, 0, col) if False else None
def logo_side(bm, co, s, x, y0, z0, cell, text_col, n1, n2):
    for line, zt, cl in ((n1, z0, cell), (n2, z0 - cell*9, cell*.6)):
        bef = set(bm.verts); block_text(bm, line, 0, 0, cl, -.003, 0, text_col)
        around(bm, bef, Matrix.Translation((x + s*.0015, y0, zt)) @ Matrix.Rotation(pi/2*(1 if s > 0 else -1), 4, "Z"))
def emblem3d(bm, co, s, x, y, z, size, col, col2):
    """Flat blocky emblem on a vehicle side (front of the logo), built from boxes in a side plane."""
    def bx(a0, a1, b0, b1, c, d=.004):
        bef = set(bm.verts); B(bm, (a0, -d, b0), (a1, 0, b1), c)
        around(bm, bef, Matrix.Translation((x + s*.0015, y, z)) @ Matrix.Rotation(pi/2*(1 if s > 0 else -1), 4, "Z") @ Matrix.Diagonal((size, 1, size, 1)))
    if co == "electric":
        bx(-.4, .4, -.6, .5, col); bx(-.46, .46, -.72, -.6, col2); bx(-.46, .46, .5, .62, col2)
        for (a0, a1, b0, b1) in ((-.05, .15, .1, .45), (-.2, .1, -.1, .1), (-.15, .05, -.45, -.1)): bx(a0, a1, b0, b1, col2, .006)
    elif co == "telephone":
        bx(-.5, .5, -.2, 0, col); bx(-.58, -.3, -.3, .1, col); bx(.3, .58, -.3, .1, col)
        for k, r in enumerate((.6, .45, .3)): bx(-r, r, .2 + k*.12, .26 + k*.12, col)
    elif co == "sewer":
        bx(-.35, .35, -.5, .1, col); bx(-.22, .22, .1, .35, col); bx(-.08, .08, .35, .6, col)
        for k in range(3): bx(-.25, .25, -.35 + k*.12, -.31 + k*.12, col2, .006)
    elif co == "gas":
        bx(-.45, .45, -.15, .3, col); bx(-.3, .3, .3, .45, col); bx(.45, .7, .0, .1, col); bx(-.15, .15, -.6, -.25, col2)
    elif co == "water":
        bx(-.5, .2, .2, .4, col); bx(.1, .3, -.1, .4, col); bx(-.3, -.15, .4, .6, col); bx(.12, .28, -.55, -.25, col)
    elif co == "sanitation":
        bx(-.36, .36, -.6, .3, col); bx(-.46, .46, .3, .44, col); bx(-.12, .12, .44, .56, col)
        for k in (-.18, 0, .18): bx(k - .03, k + .03, -.45, .2, col2, .006)
    elif co == "oil":
        bx(-.4, .4, -.55, .15, col); bx(-.25, .25, .15, .4, col); bx(-.08, .08, .4, .6, col); bx(-.15, .15, -.45, -.05, col2, .006)
    else:
        bx(-.56, .56, -.4, .42, col); bx(-.46, .46, -.3, .32, col2)
        for k in range(8): bx(-.4 + k*.1, -.34 + k*.1, (-.1 if k % 2 else .08), (.0 if k % 2 else .18), col, .006)
        bx(-.2, -.12, -.58, -.4, col); bx(.12, .2, -.58, -.4, col)
def wheels(bm, xs, ys, r=.4, w=.28):
    for x in xs:
        for y in ys:
            cyl(bm, (x, y, r), r, w, "X", "tire", 12); cyl(bm, (x + (w/2 + .002)*(1 if x > 0 else -1), y, r), r*.55, .01, "X", "metal_light", 10)
def cab(bm, y_front, y_back, W, H, body, roofcol=None):
    """Truck cab: (y, z) profile extruded across X. Front is -Y."""
    prof = [(y_front, .5), (y_front, 1.25), (y_front + .25, 1.55), (y_front + .55, H), (y_back, H), (y_back, .5)]
    cols = {0: body, 1: "glass", 2: roofcol or body, 3: roofcol or body, 4: body, 5: body}
    extrude_profile(bm, prof, -W/2, W/2, 'X', body, lambda i: cols[i])
    for s in (-1, 1):
        a, b = sorted((s*W/2, s*(W/2 + .004)))
        B(bm, (a, y_front + .35, 1.3), (b, y_back - .15, H - .2), "glass")                     # side windows
        B(bm, (a, y_front + .3, .55), (b, y_back - .1, .6), "black")                             # door seam
    B(bm, (-W/2, y_front - .06, .4), (W/2, y_front, .58), "metal_light")                          # bumper
    for s in (-1, 1): B(bm, (s*W/2*.7 - .14, y_front - .01, .7), (s*W/2*.7 + .14, y_front, .82), "lampshade")
    B(bm, (-.5, y_front - .01, .65), (.5, y_front, .95), "metal")                                 # grille
    B(bm, (-W/2 - .02, y_front, .0 + .3), (W/2 + .02, y_back, .5), "black")                       # chassis under the cab
def amber_bar(bm, y, z, W):
    B(bm, (-W/2*.8, y - .12, z), (W/2*.8, y + .12, z + .05), "black"); B(bm, (-W/2*.7, y - .1, z + .05), (W/2*.7, y + .1, z + .15), "storage_orange")

# ---- bucket truck (Lantern Electric): 2.4 x 7.6 x 3.4, boom is a child pivoted at the turntable ----
def bucket_truck(bm):
    W = 2.3
    cab(bm, -3.8, -1.7, W, 2.5, "porcelain"); amber_bar(bm, -2.4, 2.5, W)
    B(bm, (-W/2, -1.65, .35), (W/2, 3.8, .55), "black")                                          # flatbed frame
    for s in (-1, 1):                                                                               # side bins with doors
        a, b = sorted((s*.55, s*W/2)); B(bm, (a, -1.6, .55), (b, 3.75, 1.75), "porcelain")
        for k in range(4):
            y0 = -1.5 + k*1.3; c0, c1 = sorted((s*W/2, s*(W/2 + .006))); B(bm, (c0, y0, .62), (c1, y0 + 1.2, 1.7), "porcelain")
            B(bm, (c0 - (0 if s > 0 else .004), y0 + .55, 1.1), (c1 + (.004 if s > 0 else 0), y0 + .65, 1.14), "metal")   # handles
        B(bm, (min(s*W/2, s*(W/2 + .008)), -1.6, .9), (max(s*W/2, s*(W/2 + .008)), 3.75, 1.0), "hazard")    # yellow stripe
        logo_side(bm, "electric", s, s*(W/2 + .008), .95 if s > 0 else 1.85, 1.62, .06, "black", "LANTERN", "ELECTRIC")
        emblem3d(bm, "electric", s, s*(W/2 + .008), -.95 if s > 0 else 3.4, 1.3, .32, "hazard", "black")
        logo_side(bm, "electric", s, s*(W/2 + .004), (-2.75) if s > 0 else (-2.75), 1.12, .03, "black", "LANTERN", "ELECTRIC") if False else None
    B(bm, (-.55, -1.6, .55), (.55, 3.75, 1.2), "metal")                                            # centre deck between bins
    cyl(bm, (0, 1.6, 1.3), .45, .2, "Z", "metal", 14)                                               # turntable base
    for s in (-1, 1):                                                                                # outriggers
        B(bm, (min(s*.8, s*1.25), 3.4, .1), (max(s*.8, s*1.25), 3.6, .5), "hazard"); cyl(bm, (s*1.2, 3.5, .06), .12, .06, "Z", "metal", 8)
    wheels(bm, (-1.0, 1.0), (-2.7, 1.2, 2.7), .45, .32)
bt = item("bucket_truck", bucket_truck)
def boom(bm):   # local origin = top of the turntable; boom lies along the bed toward the cab, bucket over the cab roof
    B(bm, (-.25, -.25, 0), (.25, .25, .5), "porcelain")                                            # pedestal
    m = Matrix.Translation((0, 0, .45)) @ Matrix.Rotation(math.radians(-4), 4, "X")
    B(bm, (-.16, -3.6, -.14), (.16, .3, .14), "porcelain", mat=m)                                   # boom arm
    B(bm, (-.17, -3.0, -.15), (.17, -2.6, .15), "hazard", mat=m)
    cyl(bm, (0, .0, .45), .2, .4, "X", "metal", 10)                                                 # pivot pin
    bef = set(bm.verts)
    B(bm, (-.45, -.45, 0), (.45, .45, 1.05), "hazard"); B(bm, (-.4, -.4, .9), (.4, .4, 1.06), "black")   # fibreglass bucket
    around(bm, bef, Matrix.Translation((0, -3.65, .2)))
child(bt, "bucket_truck_boom", boom, (0, 1.6, 1.4))

# ---- telecom van (Partyline Telephone): high-roof van with ladder rack ----
def phone_van(bm, co="telephone", body="porcelain", stripe="blanket", n1="PARTYLINE", n2="TELEPHONE", text="blanket", logo=("blanket", "porcelain")):
    W, L = 2.0, 5.4; y0 = -L/2
    prof = [(y0, .45), (y0, 1.1), (y0 + .25, 1.35), (y0 + .9, 2.1), (y0 + 1.2, 2.45), (L/2, 2.45), (L/2, .45)]
    cols = {0: body, 1: body, 2: "glass", 3: body, 4: body, 5: body, 6: body}
    extrude_profile(bm, prof, -W/2, W/2, 'X', body, lambda i: cols[i])
    for s in (-1, 1):
        a, b = sorted((s*W/2, s*(W/2 + .006)))
        B(bm, (a, y0 + .5, 1.3), (b, y0 + 1.15, 1.9), "glass")
        B(bm, (a, y0 + 1.25, .7), (b, L/2 - .1, .82), stripe)
        logo_side(bm, co, s, s*(W/2 + .006), .9 if s > 0 else .5, 2.1, .065, text, n1, n2)
        emblem3d(bm, co, s, s*(W/2 + .006), -.85 if s > 0 else 2.25, 1.45, .32, *logo)
    B(bm, (-W/2, y0 - .06, .35), (W/2, y0, .5), "metal_light"); B(bm, (-W/2, L/2, .35), (W/2, L/2 + .06, .5), "metal_light")
    for s in (-1, 1):
        B(bm, (s*.7 - .14, y0 - .01, .8), (s*.7 + .14, y0, .92), "lampshade"); B(bm, (s*.8 - .1, L/2, 1.0), (s*.8 + .1, L/2 + .01, 1.4), "red")
    B(bm, (-.5, y0 - .01, .55), (.5, y0, .75), "metal")
    for y in (-1.0, .4, 1.8): B(bm, (-.85, y - .03, 2.45), (.85, y + .03, 2.55), "metal")            # ladder rack
    for x in (-.55, -.25):                                                                              # an aluminium ladder on it
        B(bm, (x, -1.3, 2.55), (x + .05, 2.4, 2.6), "metal_light")
    for k in range(12): B(bm, (-.55, -1.2 + k*.3, 2.56), (-.2, -1.17 + k*.3, 2.59), "metal_light")
    amber_bar(bm, -1.2, 2.45, W) if co == "telephone" else None
    wheels(bm, (-.85, .85), (y0 + .95, L/2 - .95), .36, .24)
item("telecom_van", phone_van)

# ---- sewer vacuum truck (Undertown Sewer & Water) ----
def sewer_truck(bm):
    W = 2.4
    cab(bm, -4.0, -2.0, W, 2.55, "sign_green", "porcelain"); amber_bar(bm, -2.7, 2.55, W)
    B(bm, (-W/2, -1.95, .35), (W/2, 4.0, .6), "black")
    cyl(bm, (0, 1.1, 1.75), 1.1, 5.4, "Y", "sign_green", 16)                                        # big tank
    cyl(bm, (0, 3.83, 1.75), 1.08, .06, "Y", "metal", 16); cyl(bm, (0, -1.63, 1.75), 1.08, .06, "Y", "metal", 16)
    for y in (-.5, 1.1, 2.7): cyl(bm, (0, y, 1.75), 1.12, .1, "Y", "metal", 16)                     # bands
    for s in (-1, 1):
        a, b = sorted((s*1.1, s*1.125))
        B(bm, (a, -1.2, 1.25), (b, 3.4, 1.32), "porcelain")                                          # white pinstripe
        logo_side(bm, "sewer", s, s*1.126, .9 if s > 0 else 1.3, 2.25, .07, "porcelain", "UNDERTOWN", "SEWER WATER")
        pass  # emblem left off: the name fills the tank side
    # hose boom on top, folded forward over the cab, with the big hose hanging down the front
    B(bm, (-.3, -1.7, 2.85), (.3, -1.2, 3.05), "metal")
    cyl_between(bm, (0, -1.45, 3.0), (0, -3.7, 3.05), .14, "hazard", 10)
    cyl_between(bm, (0, -3.7, 3.05), (0, -3.95, 2.1), .12, "black", 10)
    cyl(bm, (0, 3.95, 1.0), .25, .2, "Y", "metal", 12)                                              # rear valve
    for s in (-1, 1): B(bm, (min(s*.95, s*1.2), 3.9, .55), (max(s*.95, s*1.2), 4.0, .75), "red")
    wheels(bm, (-1.05, 1.05), (-3.0, 1.6, 3.0), .48, .34)
item("sewer_truck", sewer_truck)

# ---- gas company pickup (Kettle Gas Co.) with utility bed ----
def gas_truck(bm):
    W = 2.0
    cab(bm, -2.7, -.6, W, 1.85, "porcelain"); amber_bar(bm, -1.3, 1.85, W)
    B(bm, (-W/2, -.55, .35), (W/2, 2.7, .55), "black")
    for s in (-1, 1):
        a, b = sorted((s*.45, s*W/2)); B(bm, (a, -.5, .55), (b, 2.65, 1.35), "porcelain")             # utility bins
        c0, c1 = sorted((s*W/2, s*(W/2 + .006)))
        B(bm, (c0, -.5, .85), (c1, 2.65, .95), "storage_orange")
        logo_side(bm, "gas", s, s*(W/2 + .006), 1.25 if s > 0 else .9, 1.3, .05, "black", "KETTLE", "GAS CO")
        emblem3d(bm, "gas", s, s*(W/2 + .006), .1 if s > 0 else 2.05, 1.1, .25, "storage_orange", "hazard")
        a2, b2 = sorted((s*(W/2 + .006), s*(W/2 + .002)))
        B(bm, (a2, -2.0, .95), (b2, -1.2, 1.15), "storage_orange")                                   # door stripe
    B(bm, (-.45, -.5, .55), (.45, 2.65, .75), "metal")
    for y in (.4, 1.6): cyl(bm, (0, y, 1.05), .16, .5, "Z", "storage_orange", 10)                  # traffic cones in the bed
    wheels(bm, (-.88, .88), (-1.75, 1.75), .38, .26)
item("gas_truck", gas_truck)

# ---- cable van (Static Cable TV): same van body, teal livery, cable spool on the rack ----
def cable_van(bm):
    phone_van(bm, "cable", "porcelain", "rug_teal", "STATIC", "CABLE TV", "rug_teal", ("rug_teal", "black"))
    cyl(bm, (.5, 1.0, 2.82), .27, .45, "X", "fence_wood", 12); cyl(bm, (.5, 1.0, 2.82), .2, .4, "X", "black", 12)   # cable spool
item("cable_van", cable_van)

# ---- water works pickup (Wellspring Water Works): utility pickup with a pipe rack ----
def water_truck(bm):
    W = 2.0
    cab(bm, -2.7, -.6, W, 1.85, "porcelain", "blanket"); amber_bar(bm, -1.3, 1.85, W)
    B(bm, (-W/2, -.55, .35), (W/2, 2.7, .55), "black")
    for s in (-1, 1):
        a, b = sorted((s*.45, s*W/2)); B(bm, (a, -.5, .55), (b, 2.65, 1.35), "porcelain")
        c0, c1 = sorted((s*W/2, s*(W/2 + .006))); B(bm, (c0, -.5, .55), (c1, 2.65, .72), "blanket")
        logo_side(bm, "water", s, s*(W/2 + .006), 1.25 if s > 0 else .9, 1.3, .045, "blanket", "WELLSPRING", "WATER WORKS")
        emblem3d(bm, "water", s, s*(W/2 + .006), .05 if s > 0 else 2.15, 1.05, .25, "blanket", "porcelain")
    B(bm, (-.45, -.5, .55), (.45, 2.65, .75), "metal")
    for y in (-.4, 2.5): B(bm, (-.95, y - .04, 1.35), (.95, y + .04, 2.1), "metal")        # pipe rack
    B(bm, (-.95, -.44, 2.06), (.95, 2.54, 2.12), "metal")
    for k in range(4): cyl(bm, (-.6 + k*.4, 1.05, 2.2), .07, 3.6, "Y", "porcelain", 8)      # PVC pipes
    wheels(bm, (-.88, .88), (-1.75, 1.75), .38, .26)
item("water_truck", water_truck)

# ---- garbage truck (Curbside Sanitation): rear loader ----
def garbage_truck(bm):
    W = 2.4
    cab(bm, -4.0, -2.0, W, 2.5, "porcelain"); amber_bar(bm, -2.7, 2.5, W)
    B(bm, (-W/2, -1.95, .35), (W/2, 3.4, .6), "black")
    prof = [(-1.95, .6), (-1.95, 3.0), (2.6, 3.0), (3.4, 2.4), (3.6, 1.0), (3.4, .6)]       # body, taller at the front
    extrude_profile(bm, prof, -W/2, W/2, 'X', "leaf", lambda i: "leaf")
    B(bm, (-W/2 + .1, 3.45, .7), (W/2 - .1, 3.62, 1.5), "black")                           # hopper mouth
    B(bm, (-W/2 - .01, 3.3, .55), (W/2 + .01, 3.7, .7), "metal")                           # hopper lip
    for s in (-1, 1):
        a, b = sorted((s*W/2, s*(W/2 + .006)))
        B(bm, (a, -1.9, .65), (b, 3.3, .9), "porcelain")
        logo_side(bm, "sanitation", s, s*(W/2 + .006), .6 if s > 0 else 1.0, 2.55, .07, "porcelain", "CURBSIDE", "SANITATION")
        emblem3d(bm, "sanitation", s, s*(W/2 + .006), -1.35 if s > 0 else 2.85, 1.7, .4, "porcelain", "leaf")
        B(bm, (min(s*W/2, s*(W/2 + .2)), 3.4, .7), (max(s*W/2, s*(W/2 + .2)), 3.9, .76), "metal")   # riding step
        B(bm, (min(s*W/2, s*(W/2 + .03)), 3.3, .9), (max(s*W/2, s*(W/2 + .03)), 3.36, 2.2), "metal_light")   # grab bar
    wheels(bm, (-1.05, 1.05), (-3.0, 1.6, 2.8), .48, .34)
item("garbage_truck", garbage_truck)
def trash_can(bm):
    cyl(bm, (0, 0, .4), .26, .8, "Z", "metal_light", 12); cyl(bm, (0, 0, .82), .28, .05, "Z", "metal_light", 12); B(bm, (-.07, -.02, .85), (.07, .02, .9), "metal")
item("trash_can", trash_can)

# ---- heating oil truck (Hearthstone Heating Oil): small tanker ----
def oil_truck(bm):
    W = 2.3
    cab(bm, -3.4, -1.4, W, 2.45, "porcelain", "car_maroon"); amber_bar(bm, -2.1, 2.45, W)
    B(bm, (-W/2, -1.35, .35), (W/2, 3.2, .6), "black")
    bef = set(bm.verts); cyl(bm, (0, .95, 1.55), .95, 4.3, "Y", "car_maroon", 16)
    bmesh.ops.scale(bm, vec=(1.15, 1, .95), space=Matrix.Translation((0, .95, 1.55)).inverted(), verts=[v for v in bm.verts if v not in bef])   # oval tank
    for y in (-1.15, .95, 3.05): cyl(bm, (0, y, 1.55), 1.0, .08, "Y", "metal_light", 16) if False else None
    for s in (-1, 1):
        logo_side(bm, "oil", s, s*1.1, .7, 1.95, .04, "hazard", "HEARTHSTONE", "HEATING OIL")
        emblem3d(bm, "oil", s, s*1.1, -.85 if s > 0 else 2.55, 1.6, .3, "hazard", "car_maroon")
    B(bm, (-.5, 3.1, .7), (.5, 3.4, 1.4), "metal")                                         # hose reel box
    cyl(bm, (0, 3.25, 1.05), .3, .8, "X", "black", 12)
    wheels(bm, (-1.0, 1.0), (-2.5, 1.9), .45, .32)
item("oil_truck", oil_truck)

# ---- traffic cone, and a sign for the street ----
def cone(bm):
    B(bm, (-.2, -.2, 0), (.2, .2, .03), "black")
    cyl(bm, (0, 0, .37), .15, .68, "Z", "storage_orange", 10, r2=.03)
    cyl(bm, (0, 0, .42), .095, .1, "Z", "porcelain", 10, r2=.075)
item("traffic_cone", cone)
def work_sign(bm):   # A-frame sign: MEN AT WORK is dated; this one says UTILITY WORK
    for s in (-1, 1):
        m = Matrix.Translation((0, s*.2, .5)) @ Matrix.Rotation(-s*math.radians(14), 4, "X")
        B(bm, (-.4, -.015, -.5), (.4, .015, .5), "storage_orange", mat=m)
        bef = set(bm.verts); block_text(bm, "UTILITY", 0, .25, .022, -.019, -.015, "black"); block_text(bm, "WORK", 0, -.02, .03, -.019, -.015, "black")
        if s > 0: bmesh.ops.transform(bm, matrix=m @ Matrix.Rotation(pi, 4, "Z"), verts=[v for v in bm.verts if v not in bef])
        else: bmesh.ops.transform(bm, matrix=m, verts=[v for v in bm.verts if v not in bef])
        P = [(0, .37), (.08, .23), (-.08, .23)]
        bef = set(bm.verts); B(bm, (-.25, -.017, -.42), (.25, -.015, -.38), "black")
        bmesh.ops.transform(bm, matrix=m if s < 0 else m @ Matrix.Rotation(pi, 4, "Z"), verts=[v for v in bm.verts if v not in bef])
item("utility_work_sign", work_sign)

report_and_export(ITEMS, OUT)
from wywo import export
os.makedirs(f"{OUT}/props_tools", exist_ok=True)
for name, o in WORN:
    me = o.data; me.calc_loop_triangles()
    print(f"{name:20s} tris={len(me.loop_triangles)} dims={[round(v, 3) for v in o.dimensions]}")
    export(f"{OUT}/props_tools", name, [o])
print("skins:", SKIN_NAMES)
