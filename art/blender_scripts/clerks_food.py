"""Store clerks (skins + worn items), Buzzy's Burgers fast-food place, and holdable food and drink.
Run: python3 clerks_food.py <out_dir>"""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import block_text, report_and_export
import bpy, bmesh, numpy as np
from mathutils import Vector, Matrix
from PIL import Image
mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
random.seed(11); pi = math.pi
ITEMS = []
def item(name, build, folder, mat=None):
    o = obj(name, build, mat or MP); ITEMS.append((name, o, folder)); return o
def child(parent, name, build, loc, mat=None):
    o = obj(name, build, mat or MP); o.parent = parent; o.location = loc; return o
def text_on(bm, s, cx, ztop, cell, y, col, rot=0, at=(0, 0, 0)):
    bef = set(bm.verts); block_text(bm, s, cx, ztop, cell, y, 0, col)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(at) @ Matrix.Rotation(rot, 4, "Z"), verts=[v for v in bm.verts if v not in bef])

# ============================== clerk skins ==============================
CELLS = ["head", "face", "eyes", "mouth", "hair", "neck", "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat", "eye_white", "brow", "ear", "vest", "vest_stripe"]
def cell_uv(c): i = CELLS.index(c); r, q = divmod(i, 8); return ((q + .5)/8, 1 - (r + .5)/8)
bsrc = open(f"{HERE}/blocky2.py").read()
G = {}; exec(bsrc[bsrc.index("def skin(skin_c"):bsrc.index("MALE = {")], G); skin = G["skin"]
S1, S2, S3, S4, S5 = "e8c0a0", "d0a080", "a87050", "6a4428", "f0d0b8"
SK = f"{OUT}/characters/skins/clerks"; os.makedirs(SK, exist_ok=True)
def write_palette(path, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(cols[c][k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(path)
# vest = apron colour, vest_stripe = apron trim/pocket, hat = cap/visor/paper hat colour, badge = name tag
SHOPS = {
  "grocery": dict(top="e8e8e0", trim="c83030", pants="2a2a30", hat="c83030", vest="c83030", stripe="e8e8e0", badge="f0f0e8"),   # Thrifty Basket: white shirt, red apron
  "gas":     dict(top="6a8ac8", trim="2a3a6a", pants="3a3a44", hat="2a4a9a", vest="2a4a9a", stripe="f0d020", badge="f0d020"),   # Starlite: blue polo, navy cap
  "burger":  dict(top="f0d020", trim="c83030", pants="2a2a30", hat="c83030", vest="e8e8e0", stripe="c83030", badge="f0f0e8"),   # Buzzy's: yellow shirt, red visor/paper hat
}
people = {"male": [(S2, "3a2a1a"), (S4, "141414"), (S5, "a04018")], "female": [(S1, "8a4a1a"), (S3, "1a1a1a"), (S5, "e8c060")]}
NAMES = []
for shop, c in SHOPS.items():
    for g, ppl in people.items():
        for k, (sk, hair) in enumerate(ppl):
            d = skin(sk, hair, c["top"], c["pants"], "1a1a1a", trim=c["trim"], accent=c["trim"], belt="1a1a1a",
                     badge=c["badge"], hat=c["hat"], sole="1a1a1a", mouth="8a4a40" if g == "male" else "a04050")
            d.update(eye_white="ece6d6", brow=hair, ear=sk, vest=c["vest"], vest_stripe=c["stripe"])
            n = f"{g}_{shop}_clerk_{k + 1}"; write_palette(f"{SK}/{n}.png", d); NAMES.append(n)

# ============================== clerk worn items (material `character`) ==============================
CM = bpy.data.materials.new("character"); CM.use_nodes = True
_t = CM.node_tree.nodes.new("ShaderNodeTexImage"); _t.image = bpy.data.images.load(f"{SK}/male_grocery_clerk_1.png"); _t.interpolation = 'Closest'
CM.node_tree.links.new(_t.outputs[0], CM.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
def cbox(bm, lo, hi, cell):
    res = bmesh.ops.create_cube(bm, size=1, matrix=Matrix.LocRotScale(Vector([(a + b)/2 for a, b in zip(lo, hi)]), None, Vector([b - a for a, b in zip(lo, hi)])))
    uv = bm.loops.layers.uv.verify(); u = cell_uv(cell)
    for f in {f for v in res["verts"] for f in v.link_faces}:
        for l in f.loops: l[uv].uv = u
WORN = []
def worn(name, build):
    bm = bmesh.new(); build(bm); me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); me.materials.append(CM)
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o); WORN.append((name, o)); return o
# hats: pivot = centre of the bottom edge, worn 0.142 above the Head bone, like the hard hat and headlamp
def cap(bm):
    cbox(bm, (-.13, -.135, 0), (.13, .13, .1), "hat"); cbox(bm, (-.11, -.115, .1), (.11, .11, .125), "hat")
    cbox(bm, (-.12, -.25, 0), (.12, -.13, .016), "hat")                                   # brim
    cbox(bm, (-.04, -.137, .035), (.04, -.135, .075), "badge")                            # logo patch
def visor(bm):
    for s in (-1, 1): cbox(bm, (min(s*.13, s*.112), -.135, 0), (max(s*.13, s*.112), .13, .045), "hat")
    cbox(bm, (-.13, -.135, 0), (.13, -.117, .045), "hat"); cbox(bm, (-.13, .112, 0), (.13, .13, .045), "hat")
    cbox(bm, (-.13, -.27, 0), (.13, -.135, .016), "hat")
def paper_hat(bm):   # folded paper "garrison" hat
    cbox(bm, (-.06, -.14, 0), (.06, .14, .03), "vest")
    cbox(bm, (-.05, -.13, .03), (.05, .13, .08), "vest"); cbox(bm, (-.03, -.12, .08), (.03, .12, .11), "vest")
    for s in (-1, 1): cbox(bm, (min(s*.06, s*.062), -.1, .02), (max(s*.06, s*.062), .1, .06), "vest_stripe")
def apron(female):   # pivot = character origin. Bib on the chest, neck strap, waist ties, long skirt with a pocket
    fy = -.19 if female else -.163
    def b(bm):
        cbox(bm, (-.13, fy - .012, 1.2), (.13, fy, 1.44), "vest")
        for s in (-1, 1): cbox(bm, (min(s*.1, s*.12), fy, 1.44), (max(s*.1, s*.12), -.02, 1.5), "vest")
        cbox(bm, (-.2, -.16, .62), (.2, -.148, 1.2), "vest")                                # skirt
        cbox(bm, (-.21, -.161, 1.12), (.21, .15, 1.16), "vest")                             # waist tie, round to the back
        cbox(bm, (-.21, .15, 1.12), (.21, .162, 1.16), "vest")
        cbox(bm, (-.14, -.163, .82), (.14, -.16, .98), "vest_stripe")                       # pocket
        cbox(bm, (-.2, -.163, .62), (.2, -.16, .65), "vest_stripe")                         # hem
        cbox(bm, (.05, fy - .014, 1.36), (.11, fy - .012, 1.4), "badge")                    # name tag
    return b
for n, f in (("clerk_cap", cap), ("clerk_visor", visor), ("paper_hat", paper_hat), ("clerk_apron", apron(False)), ("clerk_apron_female", apron(True))):
    worn(n, f)
# hand-held clerk tools (shared palette)
def price_gun(bm):   # pivot = grip
    B(bm, (-.02, -.03, -.06), (.02, .03, .04), "red"); B(bm, (-.03, -.12, .04), (.03, .06, .11), "red")
    B(bm, (-.028, -.13, .06), (.028, -.12, .1), "porcelain"); cyl(bm, (0, .03, .075), .03, .06, "X", "porcelain", 8)
item("price_gun", price_gun, "props_tools")
def mop_bucket(bm):
    B(bm, (-.25, -.2, .05), (.25, .2, .45), "hazard"); B(bm, (-.24, -.19, .38), (.24, .19, .4), "blanket")
    for x in (-.2, .2):
        for y in (-.15, .15): cyl(bm, (x, y, .03), .03, .03, "X", "black", 6)
    cyl_between(bm, (.05, .05, .4), (.18, .12, 1.4), .015, "oak", 6); B(bm, (-.08, -.06, .4), (.12, .14, .44), "porcelain")
item("mop_bucket", mop_bucket, "props_business")
def wet_floor(bm):
    for s in (-1, 1):
        m = Matrix.Translation((0, s*.1, .32)) @ Matrix.Rotation(-s*math.radians(14), 4, "X")
        bef = set(bm.verts); B(bm, (-.15, -.01, -.32), (.15, .01, .32), "hazard"); bmesh.ops.transform(bm, matrix=m, verts=[v for v in bm.verts if v not in bef])
    for s, rot in ((-1, 0), (1, pi)):
        bef = set(bm.verts); block_text(bm, "WET", 0, .17, .012, -.012, 0, "black"); block_text(bm, "FLOOR", 0, .07, .009, -.012, 0, "black")
        m = Matrix.Translation((0, s*.1, .32)) @ Matrix.Rotation(-s*math.radians(14), 4, "X") @ Matrix.Rotation(rot, 4, "Z")
        bmesh.ops.transform(bm, matrix=m, verts=[v for v in bm.verts if v not in bef])
item("wet_floor_sign", wet_floor, "props_business")

# ============================== Buzzy's Burgers ==============================
F = "props_business"
def store_sign(text, sub, body, txt, w):
    def f(bm):
        B(bm, (-w/2, -.3, -.5), (w/2, 0, .5), body)
        B(bm, (-w/2 - .04, -.32, -.54), (w/2 + .04, -.28, -.5), "red"); B(bm, (-w/2 - .04, -.32, .5), (w/2 + .04, -.28, .54), "red")
        text_on(bm, text, 0, .42, .055, -.3, txt); text_on(bm, sub, 0, -.12, .03, -.3, "red")
    return f
item("sign_buzzys", store_sign("BUZZY'S", "BURGERS  FRIES  SHAKES", "hazard", "red", 5.0), F)
def pole_sign(bm):   # roadside sign with a big burger on top
    B(bm, (-.18, -.18, 0), (.18, .18, 5.0), "red")
    B(bm, (-1.3, -.25, 3.6), (1.3, .25, 4.8), "hazard")
    for rot in (0, pi):
        text_on(bm, "BUZZY'S", 0, 4.65, .06, -.251, "red", rot); text_on(bm, "DRIVE-THRU", 0, 4.05, .03, -.251, "red", rot)
    cyl(bm, (0, 0, 5.15), .7, .2, "Z", "sunburst", 14, r2=.75); cyl(bm, (0, 0, 5.35), .78, .12, "Z", "bark", 14)
    cyl(bm, (0, 0, 5.45), .8, .06, "Z", "leaf", 14); cyl(bm, (0, 0, 5.6), .75, .25, "Z", "sunburst", 14, r2=.5)
item("buzzys_pole_sign", pole_sign, F)
def menu_board(bm):   # lit menu board hung behind the counter, pivot = centre of the back, faces -Y
    B(bm, (-1.5, -.1, 0), (1.5, 0, .9), "black")
    for i, (t, p) in enumerate((("BURGER", "1.29"), ("CHEESE", "1.49"), ("FRIES", "0.79"), ("SHAKE", "0.99"), ("SODA", "0.69"), ("HOT DOG", "0.89"))):
        c, r = divmod(i, 3); x = -1.0 + c*1.55
        text_on(bm, t, x - .45 + .0, .8 - r*.27, .016, -.101, "hazard", 0, (.0, 0, 0)) if False else None
        text_on(bm, t, 0, .8 - r*.27, .016, -.101, "hazard", 0, (x - .25, 0, 0)); text_on(bm, p, 0, .8 - r*.27, .016, -.101, "porcelain", 0, (x + .45, 0, 0))
item("menu_board", menu_board, F)
def ff_counter(bm):   # front counter, pivot bottom centre, staff side +Y; put cash_register(s) on top
    B(bm, (-2, -.35, 0), (2, .35, 1.0), "red"); B(bm, (-2.05, -.4, 1.0), (2.05, .4, 1.04), "porcelain")
    B(bm, (-2, -.36, .8), (2, -.35, .9), "hazard")
    for x in (-1.6, 1.6): B(bm, (x - .2, -.3, 1.04), (x + .2, .3, 1.06), "metal_light")              # tray spots
    B(bm, (-.5, .1, 1.04), (.5, .35, 1.5), "metal_light"); B(bm, (-.48, .1, 1.3), (.48, .33, 1.32), "window_lit")   # heat lamp pass
item("fastfood_counter", ff_counter, F)
def fryer(bm):
    B(bm, (-.45, -.35, 0), (.45, .35, .9), "metal_light"); B(bm, (-.4, -.3, .9), (-.02, .3, .92), "sunburst"); B(bm, (.02, -.3, .9), (.4, .3, .92), "sunburst")
    for x in (-.21, .21): B(bm, (x - .15, -.25, .95), (x + .15, .15, 1.05), "metal"); B(bm, (x - .02, -.42, .98), (x + .02, -.25, 1.01), "black")
    B(bm, (-.45, .3, .9), (.45, .35, 1.4), "metal_light")
item("deep_fryer", fryer, F)
def grill(bm):
    B(bm, (-.7, -.4, 0), (.7, .4, .85), "metal_light"); B(bm, (-.68, -.38, .85), (.68, .38, .88), "black")
    for i in range(6): cyl(bm, (-.5 + i*.2, -.1 + (i % 2)*.2, .9), .07, .02, "Z", "bark", 10)
    B(bm, (-.7, .35, .85), (.7, .4, 1.1), "metal_light"); B(bm, (-.7, -.41, .6), (.7, -.4, .8), "metal")
item("flat_grill", grill, F)
def soda_fountain(bm):
    B(bm, (-.6, -.3, 0), (.6, .3, .9), "laminate"); B(bm, (-.5, -.2, .9), (.5, .25, 1.6), "metal_light")
    for i, col in enumerate(("red", "black", "leaf", "storage_orange", "hazard", "porcelain")):
        x = -.4 + i*.16; B(bm, (x - .06, -.21, 1.25), (x + .06, -.2, 1.5), col); B(bm, (x - .02, -.25, 1.15), (x + .02, -.2, 1.22), "black")
    B(bm, (-.5, -.3, .9), (.5, -.2, .93), "metal")
    for i in range(3): cyl(bm, (.45 + 0, .1, 1.0 + i*.1), .045, .1, "Z", "porcelain", 8, r2=.04) if False else None
    text_on(bm, "BUZZY'S", 0, 1.59, .01, -.201, "red")
item("soda_fountain", soda_fountain, F)
def booth(bm):   # booth: two benches and a table, pivot bottom centre, table long axis X
    B(bm, (-.6, -.4, .7), (.6, .4, .74), "laminate"); cyl(bm, (0, 0, .35), .05, .7, "Z", "metal", 8); B(bm, (-.25, -.25, 0), (.25, .25, .03), "metal")
    for s in (-1, 1):
        y0 = s*.55
        B(bm, (-.6, y0 - .22, 0), (.6, y0 + .22, .45), "red")
        a, b = sorted((s*.72, s*.77)); B(bm, (-.6, a, 0), (.6, b, 1.1), "red")
        B(bm, (-.6, min(a, b) - .01, .95), (.6, max(a, b) + .01, 1.12), "hazard")
item("booth_seat", booth, F)
def trash_station(bm):   # trash cabinet with THANK YOU flap and a tray shelf on top
    B(bm, (-.35, -.3, 0), (.35, .3, 1.1), "oak"); B(bm, (-.25, -.31, .7), (.25, -.3, .9), "metal_light")
    B(bm, (-.4, -.32, 1.1), (.4, .32, 1.14), "laminate"); text_on(bm, "THANK YOU", 0, .65, .007, -.302, "porcelain")
    for i in range(4): B(bm, (-.25, -.2, 1.14 + i*.02), (.25, .15, 1.155 + i*.02), "red")
item("trash_station", trash_station, F)
def drive_thru(bm):   # 1 m storefront piece with a sliding window at 1.0-1.7 m, pivot bottom centre (fits the house grid)
    B(bm, (-.5, -T/2, 0), (.5, T/2, 1.0), "brick"); B(bm, (-.5, -T/2, 1.7), (.5, T/2, 3.0), "brick")
    for x in (-.5, .45): B(bm, (x, -T/2, 1.0), (x + .05, T/2, 1.7), "metal_light")
    B(bm, (-.5, -T/2 - .25, .98), (.5, -T/2, 1.02), "metal_light")                       # ledge outside
    B(bm, (-.5, -T/2 - .01, 1.8), (.5, -T/2, 2.1), "hazard"); text_on(bm, "PAY HERE", 0, 2.0, .009, -T/2 - .011, "red")
def dt_window(bm): B(bm, (0, -.01, 0), (.45, .01, .7), "glass")       # sliding pane, pivot at its left edge; slide +X to open
dt = item("wall_drive_thru", drive_thru, "building"); child(dt, "wall_drive_thru_window", dt_window, (-.45, 0, 1.0), MG)
def speaker(bm):   # drive-thru order speaker post
    B(bm, (-.06, -.06, 0), (.06, .06, 1.1), "metal"); B(bm, (-.25, -.1, 1.0), (.25, .05, 1.6), "red")
    for i in range(5): B(bm, (-.12, -.105, 1.2 + i*.04), (.12, -.1, 1.22 + i*.04), "black")
    text_on(bm, "ORDER", 0, 1.55, .01, -.101, "hazard")
item("drive_thru_speaker", speaker, F)
def napkins(bm):
    B(bm, (-.6, -.25, 0), (.6, .25, .9), "laminate")
    B(bm, (-.5, -.15, .9), (-.3, .1, 1.05), "metal_light"); B(bm, (-.48, -.16, .92), (-.32, -.15, 1.03), "porcelain")
    for i, col in enumerate(("red", "hazard")): B(bm, (-.1 + i*.2, -.1, .9), (.05 + i*.2, .1, 1.1), "metal_light"); B(bm, (-.08 + i*.2, -.11, .95), (.03 + i*.2, -.1, 1.05), col)
    for i in range(6): cyl(bm, (.35 + (i % 3)*.06, -.05 + (i//3)*.1, .96), .02, .12, "Z", "porcelain", 6)
item("condiment_station", napkins, F)

# ============================== holdable food and drink (pivot = where the hand holds it, unless noted) ==============================
P = "props_food"
def burger(bm):   # pivot bottom centre
    cyl(bm, (0, 0, .012), .055, .024, "Z", "sunburst", 12, r2=.05)
    cyl(bm, (0, 0, .03), .058, .012, "Z", "leaf", 12)
    cyl(bm, (0, 0, .045), .056, .018, "Z", "bark", 12)
    B(bm, (-.055, -.055, .055), (.055, .055, .06), "hazard")
    cyl(bm, (0, 0, .08), .055, .04, "Z", "sunburst", 12, r2=.035)
item("food_burger", burger, P)
def wrapped_burger(bm):
    cyl(bm, (0, 0, .03), .06, .06, "Z", "porcelain", 10, r2=.05); text_on(bm, "BUZZY'S", 0, .045, .0018, -.059, "red") if False else None
    B(bm, (-.03, -.061, .02), (.03, -.058, .04), "red")
item("food_burger_wrapped", wrapped_burger, P)
def fries(bm):   # red carton of fries, pivot bottom centre
    B(bm, (-.04, -.022, 0), (.04, .022, .09), "red"); B(bm, (-.045, -.025, .06), (.045, .025, .1), "red")
    for i in range(9): B(bm, (-.035 + (i % 5)*.016, -.012 + (i // 5)*.015, .08), (-.028 + (i % 5)*.016, -.005 + (i // 5)*.015, .13 + (i*7 % 4)*.012), "hazard")
    B(bm, (-.015, -.0255, .03), (.015, -.025, .06), "hazard")
item("food_fries", fries, P)
def soda_cup(bm):   # fast food cup with lid and straw, pivot bottom centre
    cyl(bm, (0, 0, .085), .03, .17, "Z", "porcelain", 10, r2=.04); cyl(bm, (0, 0, .175), .043, .012, "Z", "porcelain", 10)
    B(bm, (-.041, -.03, .07), (.041, .03, .11), "red"); cyl(bm, (.01, 0, .22), .004, .1, "Z", "red", 6)
item("drink_soda_cup", soda_cup, P)
def shake(bm):
    cyl(bm, (0, 0, .09), .032, .18, "Z", "hazard", 10, r2=.042); cyl(bm, (0, 0, .19), .045, .02, "Z", "porcelain", 10)
    cyl(bm, (-.01, 0, .24), .005, .1, "Z", "flamingo", 6)
item("drink_milkshake", shake, P)
def coffee_cup(bm):
    cyl(bm, (0, 0, .055), .03, .11, "Z", "porcelain", 10, r2=.038); cyl(bm, (0, 0, .112), .04, .01, "Z", "black", 10); B(bm, (-.039, -.02, .04), (.039, .02, .07), "bark")
item("drink_coffee_cup", coffee_cup, P)
def can(bm): cyl(bm, (0, 0, .06), .033, .12, "Z", "red", 10); cyl(bm, (0, 0, .121), .028, .004, "Z", "metal_light", 10); B(bm, (-.034, -.015, .04), (.034, .015, .08), "porcelain")
item("drink_soda_can", can, P)
def bottle(bm):
    cyl(bm, (0, 0, .09), .032, .18, "Z", "glass", 10); cyl(bm, (0, 0, .2), .015, .04, "Z", "glass", 8); cyl(bm, (0, 0, .225), .016, .015, "Z", "blanket", 8)
    cyl(bm, (0, 0, .1), .0325, .06, "Z", "blanket", 10)
item("drink_water_bottle", bottle, P)
def hotdog(bm):
    B(bm, (-.08, -.025, 0), (.08, .025, .03), "sunburst"); cyl(bm, (0, 0, .03), .014, .19, "X", "red", 8)
    for i in range(5): B(bm, (-.06 + i*.03, -.005, .043), (-.045 + i*.03, .005, .047), "hazard")
item("food_hotdog", hotdog, P)
def pizza(bm):   # slice, pivot at the crust
    bm2 = bm; v = [bm2.verts.new(p) for p in ((-.06, 0, 0), (.06, 0, 0), (0, -.17, 0), (-.06, 0, .01), (.06, 0, .01), (0, -.17, .01))]
    for idx, col in (((0, 2, 1), "sunburst"), ((3, 4, 5), "hazard"), ((0, 1, 4, 3), "sunburst"), ((1, 2, 5, 4), "sunburst"), ((2, 0, 3, 5), "sunburst")):
        f = bm2.faces.new([v[i] for i in idx]); paint(bm2, [f], col)
    B(bm, (-.065, -.015, 0), (.065, .01, .02), "bark")
    for x, y in ((-.02, -.04), (.02, -.06), (0, -.1)): cyl(bm, (x, y, .012), .012, .004, "Z", "red", 8)
item("food_pizza_slice", pizza, P)
def donut(bm):
    for i in range(8):
        a = i*pi/4; cyl(bm, (.035*math.cos(a), .035*math.sin(a), .015), .02, .03, "Z", "sunburst", 6)
    for i in range(8):
        a = i*pi/4; cyl(bm, (.035*math.cos(a), .035*math.sin(a), .032), .019, .006, "Z", "flamingo", 6)
item("food_donut", donut, P)
def candy(bm): B(bm, (-.06, -.015, 0), (.06, .015, .01), "bark"); B(bm, (-.04, -.016, .002), (.04, -.015, .008), "red")
item("food_candy_bar", candy, P)
def chips(bm):
    B(bm, (-.07, -.025, 0), (.07, .025, .18), "hazard"); B(bm, (-.07, -.012, .18), (.07, .012, .2), "hazard"); B(bm, (-.07, -.012, -.02), (.07, .012, 0), "hazard")
    B(bm, (-.04, -.026, .07), (.04, -.025, .12), "red")
item("food_chips_bag", chips, P)
def apple(bm):
    cyl(bm, (0, 0, .035), .035, .07, "Z", "red", 8); B(bm, (-.003, -.003, .07), (.003, .003, .085), "bark"); B(bm, (0, -.01, .075), (.02, .01, .079), "leaf")
item("food_apple", apple, P)
def tray(bm):   # fast food tray with a meal on it, pivot bottom centre; meant to be carried with two hands
    B(bm, (-.22, -.15, 0), (.22, .15, .015), "red")
    for s in (-1, 1): B(bm, (-.22, min(s*.15, s*.14), .015), (.22, max(s*.15, s*.14), .03), "red")
    B(bm, (-.18, -.12, .015), (.05, .12, .017), "porcelain")
item("food_tray_meal", tray, P)
bpy.context.view_layer.update()
tm = bpy.data.objects["food_tray_meal"]
for nm, loc in (("food_burger", (-.08, .0, .017)), ("food_fries", (.06, -.06, .017)), ("drink_soda_cup", (.12, .07, .017))):
    src = bpy.data.objects[nm]; c = src.copy(); c.data = src.data.copy(); c.name = f"food_tray_meal_{nm.split('_', 1)[1]}"
    bpy.context.collection.objects.link(c); c.parent = tm; c.location = loc

report_and_export(ITEMS, OUT)
os.makedirs(f"{OUT}/props_tools", exist_ok=True)
for name, o in WORN:
    me = o.data; me.calc_loop_triangles(); print(f"{name:22s} tris={len(me.loop_triangles)}"); export(f"{OUT}/props_tools", name, [o])
print("skins", len(NAMES))
