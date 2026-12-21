"""17 more businesses (20 in all with Thrifty Basket, Starlite, Buzzy's). For each: a wall sign, plus its own fittings.
Shared storefront dressing: awnings in 6 colour schemes, neon OPEN sign, door mat, A-frame sidewalk sign.
Run: python3 businesses2.py <out_dir>"""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import block_text, text_width, report_and_export
import bpy, bmesh
from mathutils import Vector, Matrix
mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
random.seed(21); pi = math.pi
ITEMS = []; F = "props_business"
def item(name, build, folder=F, mat=None):
    o = obj(name, build, mat or MP); ITEMS.append((name, o, folder)); return o
def child(parent, name, build, loc=(0, 0, 0), mat=None):
    o = obj(name, build, mat or MP); o.parent = parent; o.location = loc; return o
def text_on(bm, s, cx, ztop, cell, y, col, M=None):
    bef = set(bm.verts); block_text(bm, s, cx, ztop, cell, y, 0, col)
    if M: bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in bef])
def fit_cell(s, w, cmax): return min(cmax, w/max(1e-6, text_width(s, 1.0)))
BRIGHT = ["red", "hazard", "leaf", "blanket", "sign_green", "storage_orange", "porcelain", "flamingo", "siding_yellow", "cash", "sunburst", "fabric_teal", "velvet", "copper"]

# ============================== shared helpers ==============================
def wall_sign(name, text, sub, body, txt, w, trim="metal", sub_col=None):
    def f(bm):   # wall sign box: pivot = centre of its back, faces -Y (Unity +Z). 1 m tall.
        B(bm, (-w/2, -.25, -.5), (w/2, 0, .5), body)
        for z in (-.54, .5): B(bm, (-w/2 - .04, -.27, z), (w/2 + .04, -.23, z + .04), trim)
        c1 = fit_cell(text, w*.9, .055); c2 = fit_cell(sub, w*.9, .028)
        text_on(bm, text, 0, .1 + 3.5*c1, c1, -.25, txt); text_on(bm, sub, 0, -.15, c2, -.25, sub_col or txt)
    item(name, f)
def glass_case(name, goods, w=1.2, h=1.0):
    """Glass-topped display counter, pivot bottom centre, customer side -Y. goods(bm, x0, x1, y0, y1, z) fills the shelf."""
    def f(bm):
        B(bm, (-w/2, -.3, 0), (w/2, .3, .45), "oak"); B(bm, (-w/2, -.3, .45), (w/2, .3, .5), "metal_light")
        B(bm, (-w/2 + .03, -.27, .5), (w/2 - .03, .27, .52), "velvet")
        goods(bm, -w/2 + .06, w/2 - .06, -.22, .22, .52)
        for x in (-w/2, w/2 - .02): B(bm, (x, -.3, .5), (x + .02, .3, h), "metal_light")
        B(bm, (-w/2, -.3, h - .02), (w/2, .3, h), "metal_light")
    def g(bm):
        B(bm, (-w/2 + .02, -.3, .5), (w/2 - .02, -.29, h - .02), "glass"); B(bm, (-w/2 + .02, .29, .5), (w/2 - .02, .3, h - .02), "glass")
        B(bm, (-w/2 + .02, -.29, h - .025), (w/2 - .02, .29, h - .02), "glass")
    o = item(name, f); child(o, name + "_glass", g, mat=MG); return o
def shelf_wall(name, goods, w=2.0, h=2.0, levels=5, wood="oak"):
    """Open shelving unit against a wall, pivot = centre of the back at floor level, faces -Y. goods(bm, x0, x1, y0, y1, z, level)."""
    def f(bm):
        B(bm, (-w/2, -.03, 0), (w/2, 0, h), wood)
        for x in (-w/2, w/2 - .03): B(bm, (x, -.4, 0), (x + .03, 0, h), wood)
        for k in range(levels):
            z = .08 + k*(h - .1)/levels; B(bm, (-w/2, -.4, z), (w/2, 0, z + .03), wood); goods(bm, -w/2 + .05, w/2 - .05, -.37, -.04, z + .03, k)
        B(bm, (-w/2, -.4, h - .03), (w/2, 0, h), wood)
    item(name, f)
def rowfill(bm, x0, x1, y0, y1, z, make, step):
    x = x0
    while x + step <= x1 + 1e-6: make(bm, x, x + step, y0, y1, z); x += step
def bottle(bm, x, y, z, h, col):
    cyl(bm, (x, y, z + h*.35), h*.13, h*.7, "Z", col, 6); cyl(bm, (x, y, z + h*.82), h*.05, h*.25, "Z", col, 6); cyl(bm, (x, y, z + h*.96), h*.055, h*.05, "Z", "gold", 6)
def tv(bm, x, y, z, s, face="-y"):
    B(bm, (x - .25*s, y - .2*s, z), (x + .25*s, y + .2*s, z + .4*s), "wood_tv")
    B(bm, (x - .2*s, y - .201*s, z + .06*s), (x + .12*s, y - .2*s, z + .34*s), "black"); B(bm, (x + .15*s, y - .201*s, z + .08*s), (x + .22*s, y - .2*s, z + .3*s), "plastic_grey")

# ============================== shared storefront dressing ==============================
AWN = {"red": ("red", "porcelain"), "green": ("sign_green", "porcelain"), "blue": ("blanket", "porcelain"), "yellow": ("hazard", "porcelain"),
       "brown": ("bark", "plastic_beige"), "teal": ("fabric_teal", "porcelain")}
for nm, (c1, c2) in AWN.items():
    def awn(bm, c1=c1, c2=c2):   # 1 m wide sloped awning for the house grid, pivot = centre of its top back edge (fix at 2.6 m)
        for k in range(4):
            m = Matrix.Rotation(math.radians(25), 4, "X")
            B(bm, (-.5 + k*.25, -.9, -.02), (-.25 + k*.25, 0, 0), c1 if k % 2 == 0 else c2, mat=m)
        m = Matrix.Translation((0, -.9*math.cos(math.radians(25)), -.9*math.sin(math.radians(25))))
        for k in range(4): B(bm, (-.5 + k*.25, -.01, -.22), (-.25 + k*.25, 0, 0), c1 if k % 2 == 0 else c2, mat=m)
    item(f"awning_{nm}", awn)
    def cap(bm, c1=c1):   # side flap for the open end of a run: pivot = top back corner; place at the run's end and mirror (scale X -1) for the other end
        P = ((0, 0), (-.816, -.38), (-.816, -.6), (0, -.3))
        a_ = [bm.verts.new((0, y, z)) for y, z in P]; b_ = [bm.verts.new((.01, y, z)) for y, z in P]
        for face in (a_[::-1], b_):
            f = bm.faces.new(face); paint(bm, [f], c1)
        for i in range(4):
            f = bm.faces.new((a_[i], a_[(i + 1) % 4], b_[(i + 1) % 4], b_[i])); paint(bm, [f], c1)
    item(f"awning_{nm}_endcap", cap)
def neon_open(bm):   # window neon sign, pivot = centre of the back, faces -Y
    B(bm, (-.32, -.01, -.14), (.32, 0, .14), "black")
    text_on(bm, "OPEN", 0, .09, .022, -.012, "window_lit")
    for x0, z0, x1, z1 in ((-.3, -.12, .3, -.1), (-.3, .1, .3, .12), (-.3, -.12, -.28, .12), (.28, -.12, .3, .12)): B(bm, (x0, -.02, z0), (x1, -.01, z1), "red")
item("neon_open_sign", neon_open)
def mat_(bm): B(bm, (-.45, -.3, 0), (.45, .3, .012), "bark"); B(bm, (-.4, -.25, .012), (.4, .25, .014), "black"); text_on(bm, "WELCOME", 0, .01, .02, 0, "plastic_beige", Matrix.Translation((0, 0, .015)) @ Matrix.Rotation(-pi/2, 4, "X") @ Matrix.Translation((0, 0, -.01)))
item("door_mat", mat_)
def aframe(bm):   # sidewalk chalkboard, pivot bottom centre, both faces
    for s in (-1, 1):
        m = Matrix.Translation((0, s*.15, .45)) @ Matrix.Rotation(-s*math.radians(16), 4, "X")
        B(bm, (-.3, -.015, -.45), (.3, .015, .45), "oak", mat=m); B(bm, (-.25, -.017*s - (.001 if s < 0 else 0), -.35), (.25, -.017*s + (.001 if s > 0 else 0), .4), "black", mat=m)
        for k in range(4): B(bm, (-.18, -.019*s - .001, .25 - k*.15), (.18 - (k % 2)*.08, -.019*s + .001, .27 - k*.15), "porcelain", mat=m)
item("sidewalk_aframe_sign", aframe)

# ============================== 1. Lucky Loan Pawn ==============================
wall_sign("sign_lucky_loan", "LUCKY LOAN", "PAWN  BUY  SELL  LOANS", "hazard", "black", 5.0, "gold")
def pawn_balls(bm):   # the three gold balls, hung from a bracket on the wall; pivot = wall plate centre
    B(bm, (-.05, -.02, -.1), (.05, 0, .1), "metal"); B(bm, (-.01, -.6, -.01), (.01, 0, .01), "metal")
    for x, z in ((-.12, -.45), (.12, -.45), (0, -.25)): cyl_between(bm, (0, -.55, 0), (x, -.55, z + .08), .005, "metal", 4); cyl(bm, (x, -.55, z), .08, .14, "Z", "gold", 10)
item("pawn_balls_sign", pawn_balls)
glass_case("jewelry_case", lambda bm, x0, x1, y0, y1, z: rowfill(bm, x0, x1, y0, y1, z, lambda bm, a, b, c, d, z: (cyl(bm, ((a + b)/2, -.05, z + .02), .025, .015, "Z", random.choice(("gold", "silver", "gold")), 8), B(bm, (a + .02, .05, z), (b - .02, .12, z + .06), "velvet"), cyl(bm, ((a + b)/2, .085, z + .07), .012, .012, "Y", random.choice(("gold", "silver")), 8)), .12))
def guitar_wall(bm):   # wall of hung guitars, pivot = centre of back, faces -Y
    B(bm, (-1.2, -.02, .6), (1.2, 0, 2.4), "fence_wood")
    for i in range(5):
        x = -1.0 + i*.5; col = random.choice(("red", "bark", "black", "sunburst", "blanket"))
        cyl(bm, (x, -.06, 1.05), .17, .08, "Y", col, 12); cyl(bm, (x, -.06, 1.33), .13, .08, "Y", col, 12)
        B(bm, (x - .025, -.07, 1.4), (x + .025, -.05, 2.05), "bark"); B(bm, (x - .04, -.07, 2.05), (x + .04, -.05, 2.18), "black"); cyl(bm, (x, -.105, 1.15), .04, .005, "Y", "black", 8)
item("guitar_wall", guitar_wall)
def tv_stack(bm):   # pawned TVs and VCRs piled on a pallet
    B(bm, (-.7, -.4, 0), (.7, .4, .12), "fence_wood")
    tv(bm, -.35, 0, .12, 1.2); tv(bm, .35, 0, .12, 1.0); tv(bm, -.1, 0, .6, 1.0)
    for k in range(3): B(bm, (.12, -.15, .52 + k*.09), (.55, .15, .6 + k*.09), random.choice(("black", "plastic_grey")))
item("pawn_tv_stack", tv_stack)
def window_bars(bm):   # security bars for a 1 m storefront window; pivot bottom centre, sits on the outside face (-Y)
    for x in range(9): B(bm, (-.45 + x*.11, -.14, .5), (-.43 + x*.11, -.12, 2.6), "metal")
    for z in (.55, 1.55, 2.55): B(bm, (-.48, -.15, z), (.48, -.12, z + .03), "metal")
item("window_bars", window_bars, "building")

# ============================== 2. Corner Spirits (liquor) ==============================
wall_sign("sign_corner_spirits", "CORNER SPIRITS", "LIQUOR  BEER  WINE  LOTTO", "black", "red", 5.0, "red", "porcelain")
def neon_liquor(bm):
    B(bm, (-.45, -.01, -.15), (.45, 0, .15), "black"); text_on(bm, "LIQUOR", 0, .1, .022, -.012, "window_lit")
item("neon_liquor_sign", neon_liquor)
shelf_wall("liquor_shelf", lambda bm, x0, x1, y0, y1, z, k: [bottle(bm, x0 + .05 + i*.09, -.2, z, .3 if k > 1 else .34, random.choice(("bark", "leaf_dark", "glass", "copper", "car_maroon", "porcelain"))) for i in range(int((x1 - x0)/.09))])
def plexi_counter(bm):   # counter with a bulletproof plexi screen and a cash tray, pivot bottom centre, clerk side +Y
    B(bm, (-1.2, -.35, 0), (1.2, .35, 1.0), "laminate"); B(bm, (-1.25, -.4, 1.0), (1.25, .4, 1.04), "plastic_beige")
    B(bm, (-.2, -.36, 1.0), (.2, -.2, 1.03), "metal"); B(bm, (-1.25, -.03, 1.04), (1.25, -.01, 1.08), "metal")
def plexi(bm): B(bm, (-1.25, -.03, 1.08), (1.25, -.01, 2.3), "glass"); B(bm, (-.15, -.032, 1.08), (.15, -.008, 1.14), "black")
pc = item("plexi_counter", plexi_counter); child(pc, "plexi_counter_glass", plexi, mat=MG)
def beer_stack(bm):   # case stack
    for i in range(3):
        for j in range(2):
            for k in range(4 - i): B(bm, (-.4 + j*.4, -.2, k*.25), (-.02 + j*.4, .2, k*.25 + .24), random.choice(("blanket", "red", "hazard", "porcelain", "sign_green")))
item("beer_case_stack", beer_stack)
item("liquor_bottle", lambda bm: bottle(bm, 0, 0, 0, .3, "bark"), "props_loot")

# ============================== 3. First Penny Savings (bank) ==============================
wall_sign("sign_first_penny", "FIRST PENNY SAVINGS", "SINCE 1922  MEMBER FDIC", "porcelain", "sign_green", 6.0, "gold", "black")
def teller_line(bm):   # 3 teller windows, 4.2 m, marble counter with brass grilles, pivot bottom centre, tellers +Y
    B(bm, (-2.1, -.35, 0), (2.1, .35, 1.1), "concrete"); B(bm, (-2.15, -.42, 1.1), (2.15, .42, 1.16), "porcelain")
    for i in range(3):
        x = -1.4 + i*1.4
        for xx in (x - .6, x + .55): B(bm, (xx, -.05, 1.16), (xx + .05, .05, 2.3), "brass")
        for k in range(8): B(bm, (x - .45 + k*.13, -.02, 1.45), (x - .43 + k*.13, .02, 2.2), "brass")
        B(bm, (x - .55, -.05, 2.2), (x + .6, .05, 2.3), "brass"); B(bm, (x - .3, -.06, 1.16), (x + .3, .06, 1.2), "brass")
        text_on(bm, f"TELLER {i + 1}", 0, 2.28, .008, -.06, "black", Matrix.Translation((x, 0, 0)))
item("bank_teller_counter", teller_line)
def vault(bm):   # vault wall section 2.4 wide x 3 tall with the round door opening; pivot bottom centre, faces -Y
    B(bm, (-1.2, -.3, 0), (1.2, 0, 3.0), "metal")
    cyl(bm, (0, -.31, 1.3), 1.0, .02, "Y", "metal_light", 20)
def vault_door(bm):   # round door, pivot on its hinge (+X edge); swings open about Z
    cyl(bm, (-.9, -.2, 0), .9, .4, "Y", "silver", 24)
    cyl(bm, (-.9, -.42, 0), .2, .05, "Y", "metal", 12)
    for a in range(3): B(bm, (-.9 - .03, -.47, -.35), (-.9 + .03, -.44, .35), "metal", mat=Matrix.Translation((-.9, -.455, 0)) @ Matrix.Rotation(a*pi/3, 4, "Y") @ Matrix.Translation((.9, .455, 0)))
    for k in range(8):
        a = k*pi/4; cyl(bm, (-.9 + .78*math.cos(a), -.41, .78*math.sin(a)), .05, .03, "Y", "metal", 8)
    for z in (-.5, .5): B(bm, (-.05, -.25, z - .1), (.06, -.15, z + .1), "metal")
v = item("bank_vault", vault); child(v, "bank_vault_door", vault_door, (.9, -.31, 1.3))
def deposit_boxes(bm):   # wall of safe-deposit boxes, pivot centre back, faces -Y
    B(bm, (-1, -.45, 0), (1, 0, 2.2), "brass")
    for r in range(10):
        for c in range(8): B(bm, (-.97 + c*.245, -.452, .05 + r*.215), (-.74 + c*.245, -.45, .25 + r*.215), "gold"); cyl(bm, (-.855 + c*.245, -.46, .15 + r*.215), .012, .02, "Y", "black", 6)
item("deposit_box_wall", deposit_boxes)
def atm(bm):   # wall/kiosk ATM, pivot bottom centre, faces -Y
    B(bm, (-.4, -.35, 0), (.4, .3, 1.7), "metal_light"); B(bm, (-.42, -.37, 1.7), (.42, .32, 1.9), "sign_green")
    text_on(bm, "CASH", 0, 1.86, .012, -.371, "porcelain")
    B(bm, (-.3, -.42, 1.15), (.3, -.35, 1.5), "metal"); B(bm, (-.22, -.43, 1.2), (.22, -.42, 1.45), "led_green")
    B(bm, (-.3, -.5, .95), (.3, -.35, 1.05), "metal")
    for r in range(4):
        for c in range(3): B(bm, (-.1 + c*.05, -.505, .96 + r*.02), (-.065 + c*.05, -.5, .975 + r*.02), "plastic_grey")
    B(bm, (-.15, -.36, .82), (.15, -.35, .86), "black"); B(bm, (.15, -.36, 1.08), (.25, -.35, 1.1), "black")
item("atm_machine", atm)
def rope_post(bm): cyl(bm, (0, 0, .02), .16, .04, "Z", "brass", 12); cyl(bm, (0, 0, .5), .025, .95, "Z", "brass", 8); cyl(bm, (0, 0, 1.0), .05, .06, "Z", "brass", 8); cyl_between(bm, (0, 0, .92), (0, -1.0, .92), .02, "velvet", 6)
item("velvet_rope_post", rope_post)
def money_bag(bm): cyl(bm, (0, 0, .15), .14, .3, "Z", "plastic_beige", 10, r2=.09); cyl(bm, (0, 0, .33), .05, .06, "Z", "plastic_beige", 8); text_on(bm, "$", 0, .22, .01, -.13, "sign_green") if False else B(bm, (-.04, -.14, .12), (.04, -.13, .2), "sign_green")
item("money_bag", money_bag, "props_loot")
item("gold_bar", lambda bm: B(bm, (-.09, -.04, 0), (.09, .04, .045), "gold"), "props_loot")

# ============================== 4. Rewind Video ==============================
wall_sign("sign_rewind_video", "REWIND VIDEO", "NEW RELEASES  BE KIND REWIND", "blanket", "hazard", 5.0, "hazard", "porcelain")
shelf_wall("video_shelf", lambda bm, x0, x1, y0, y1, z, k: [B(bm, (x0 + i*.09, -.18, z), (x0 + i*.09 + .085, -.16, z + .2), random.choice(BRIGHT)) or B(bm, (x0 + i*.09, -.16, z), (x0 + i*.09 + .085, -.04, z + .2), "black") for i in range(int((x1 - x0)/.09))], h=2.0, levels=6)
def video_return(bm):   # night drop slot box
    B(bm, (-.3, -.25, 0), (.3, .25, 1.0), "blanket"); B(bm, (-.32, -.27, 1.0), (.32, .27, 1.06), "hazard"); B(bm, (-.2, -.26, .8), (.2, -.25, .85), "black")
    text_on(bm, "RETURNS", 0, .95, .008, -.251, "hazard")
item("video_return_box", video_return)
def cutout_standee(bm):   # cardboard movie standee: a robot with a laser and a starburst
    B(bm, (-.5, -.01, 0), (.5, .01, .12), "black")
    for x0, z0, x1, z1, c in ((-.2, .12, .2, 1.2, "metal_light"), (-.3, 1.2, .3, 1.7, "metal_light"), (-.15, 1.35, .15, 1.45, "red"), (.2, .8, .6, .9, "metal_light"), (.55, .75, .7, .95, "red"), (-.6, 1.6, -.2, 2.0, "hazard")):
        B(bm, (x0, -.012, z0), (x1, .012, z1), c)
    text_on(bm, "ROBO-MAN 3", 0, .1, .01, -.013, "hazard")
item("movie_standee", cutout_standee)

# ============================== 5. Suds City Laundromat ==============================
wall_sign("sign_suds_city", "SUDS CITY", "COIN LAUNDRY  OPEN LATE", "fabric_teal", "porcelain", 5.0, "porcelain")
def washer(bm):   # front-loading washer, door is a child
    B(bm, (-.33, -.33, 0), (.33, .33, .9), "appliance"); B(bm, (-.33, -.34, .78), (.33, -.33, .9), "metal_light")
    for i in range(3): B(bm, (-.25 + i*.1, -.345, .82), (-.18 + i*.1, -.34, .86), random.choice(("led_green", "red", "black")))
    B(bm, (.12, -.345, .8), (.25, -.34, .87), "metal"); cyl(bm, (0, -.335, .42), .22, .01, "Y", "metal", 14)
def washer_door(bm): cyl(bm, (.2, -.01, 0), .2, .04, "Y", "metal_light", 14); cyl(bm, (.2, -.035, 0), .15, .01, "Y", "glass", 14)   # pivot on its hinge (-X)
w = item("laundry_washer", washer); child(w, "laundry_washer_door", washer_door, (-.2, -.34, .42))
def dryer_stack(bm):
    B(bm, (-.35, -.35, 0), (.35, .35, 1.9), "appliance")
    for z in (.45, 1.35): cyl(bm, (0, -.355, z), .25, .01, "Y", "metal", 14); cyl(bm, (0, -.36, z), .18, .01, "Y", "black", 14)
    B(bm, (.18, -.36, .85), (.3, -.35, .95), "metal")
item("laundry_dryer_stack", dryer_stack)
def fold_table(bm): B(bm, (-.9, -.4, .8), (.9, .4, .84), "laminate"); [B(bm, (x - .03, y - .03, 0), (x + .03, y + .03, .8), "metal") for x in (-.85, .85) for y in (-.35, .35)]; [B(bm, (-.6 + i*.3, -.2, .84), (-.35 + i*.3, .15, .9 + .02*i), random.choice(BRIGHT)) for i in range(4)]
item("laundry_fold_table", fold_table)
def change_machine(bm):
    B(bm, (-.25, -.2, 0), (.25, .2, 1.6), "metal_light"); B(bm, (-.2, -.21, 1.2), (.2, -.2, 1.5), "hazard"); text_on(bm, "CHANGE", 0, 1.45, .007, -.211, "black")
    B(bm, (-.08, -.21, .9), (.08, -.2, 1.0), "black"); B(bm, (-.15, -.3, .5), (.15, -.2, .58), "metal")
item("change_machine", change_machine)
def laundry_cart(bm):
    for x in (-.25, .25):
        for y in (-.2, .2): cyl(bm, (x, y, .04), .04, .03, "X", "black", 6)
    B(bm, (-.3, -.25, .08), (.3, .25, .1), "metal"); [B(bm, (x, -.25, .08), (x + .02, .25, .7), "metal") for x in (-.3, .28)]
    for s in (-1, 1): B(bm, (-.3, min(s*.25, s*.23), .08), (.3, max(s*.25, s*.23), .7), "metal")
    B(bm, (-.28, -.23, .5), (.28, .23, .72), "blanket"); cyl(bm, (0, 0, 1.6), .015, 1.8, "Z", "metal", 6) if False else None
item("laundry_cart", laundry_cart)

# ============================== 6. Clip Joint barbers ==============================
wall_sign("sign_clip_joint", "CLIP JOINT", "BARBERS  WALK-INS WELCOME", "porcelain", "red", 4.0, "blanket", "blanket")
def barber_pole(bm):   # wall pole, pivot = centre of the wall bracket, faces -Y
    B(bm, (-.08, -.03, -.5), (.08, 0, .5), "metal_light"); cyl(bm, (0, -.15, .45), .09, .08, "Z", "silver", 10); cyl(bm, (0, -.15, -.45), .09, .08, "Z", "silver", 10)
    for k in range(10): cyl(bm, (0, -.15, -.38 + k*.08), .07, .08, "Z", ("red", "porcelain", "blanket", "porcelain")[k % 4], 10)
item("barber_pole", barber_pole)
def barber_chair(bm):
    cyl(bm, (0, 0, .03), .3, .06, "Z", "silver", 12); cyl(bm, (0, 0, .3), .08, .5, "Z", "silver", 8)
    B(bm, (-.28, -.28, .5), (.28, .28, .65), "red"); B(bm, (-.28, .2, .65), (.28, .3, 1.3), "red"); B(bm, (-.15, .22, 1.3), (.15, .3, 1.45), "red")
    for s in (-1, 1): B(bm, (s*.28 - .04, -.28, .65), (s*.28 + .04, .2, .8), "silver")
    B(bm, (-.2, -.55, .25), (.2, -.4, .3), "silver"); cyl_between(bm, (0, -.28, .45), (0, -.48, .28), .02, "silver", 6)
item("barber_chair", barber_chair)
def barber_station(bm):   # mirror + counter with tools, pivot centre back
    B(bm, (-.6, -.4, 0), (.6, 0, .9), "porcelain"); B(bm, (-.62, -.42, .9), (.62, 0, .94), "laminate")
    B(bm, (-.55, -.02, 1.0), (.55, 0, 2.0), "glass"); B(bm, (-.58, -.03, .98), (.58, -.02, 2.02), "silver") if False else None
    for i, c in enumerate(("blanket", "leaf", "hazard")): cyl(bm, (-.4 + i*.1, -.2, 1.02), .03, .16, "Z", c, 8)
    cyl(bm, (.3, -.2, .99), .08, .1, "Z", "glass", 10); [cyl(bm, (.28 + i*.015, -.2, 1.05), .004, .16, "Z", "black", 4) for i in range(3)]
item("barber_station", barber_station)

# ============================== 7. Mercy Drug (pharmacy) ==============================
wall_sign("sign_mercy_drug", "MERCY DRUG", "PHARMACY  COSMETICS  FILM", "porcelain", "red", 5.0, "red", "black")
shelf_wall("pharmacy_shelf", lambda bm, x0, x1, y0, y1, z, k: [B(bm, (x0 + i*.08, -.3, z), (x0 + i*.08 + .07, -.12, z + random.choice((.1, .14, .18))), random.choice(("porcelain", "blanket", "flamingo", "leaf", "hazard", "plastic_beige"))) for i in range(int((x1 - x0)/.08))], levels=5, wood="appliance")
def rx_counter(bm):
    B(bm, (-1.5, -.35, 0), (1.5, .35, 1.05), "porcelain"); B(bm, (-1.55, -.4, 1.05), (1.55, .4, 1.09), "laminate")
    B(bm, (-1.5, -.02, 2.3), (1.5, .02, 2.6), "red"); text_on(bm, "PRESCRIPTIONS", 0, 2.53, .014, -.021, "porcelain")
    for i in range(10): cyl(bm, (-1.3 + i*.28, .1, 1.13), .035, .08, "Z", "storage_orange", 8); cyl(bm, (-1.3 + i*.28, .1, 1.18), .037, .015, "Z", "porcelain", 8)
item("pharmacy_counter", rx_counter)
def scale(bm):   # coin-op weight scale
    B(bm, (-.25, -.3, 0), (.25, .3, .1), "red"); B(bm, (-.08, .15, .1), (.08, .28, 1.4), "red"); cyl(bm, (0, .1, 1.5), .2, .1, "Y", "porcelain", 14); cyl(bm, (0, .04, 1.5), .17, .01, "Y", "hazard", 14)
item("coin_scale", scale)
item("pill_bottle", lambda bm: (cyl(bm, (0, 0, .04), .025, .08, "Z", "storage_orange", 8), cyl(bm, (0, 0, .085), .027, .015, "Z", "porcelain", 8)), "props_loot")

# ============================== 8. Nuts & Bolts Hardware ==============================
wall_sign("sign_nuts_bolts", "NUTS & BOLTS", "HARDWARE  PAINT  KEYS CUT", "storage_orange", "black", 5.0, "black")
def nail_bins(bm):   # bulk bins with scoops
    B(bm, (-.9, -.4, 0), (.9, .4, .8), "oak")
    for i in range(6): B(bm, (-.85 + i*.29, -.35, .8), (-.6 + i*.29, .3, .95), "metal_light"); B(bm, (-.82 + i*.29, -.32, .9), (-.63 + i*.29, .27, .92), random.choice(("metal", "silver", "brass", "copper")))
item("bulk_nail_bins", nail_bins)
def paint_mixer(bm):
    B(bm, (-.35, -.3, 0), (.35, .3, .9), "metal_light"); B(bm, (-.3, -.3, .9), (.3, .3, 1.5), "hazard"); B(bm, (-.2, -.31, 1.0), (.2, -.3, 1.4), "black")
    cyl(bm, (0, -.1, 1.15), .09, .2, "Z", "metal_light", 10)
    for i in range(5): cyl(bm, (-.35 + i*.17, .0, 1.62), .05, .2, "Z", random.choice(BRIGHT), 8)
item("paint_mixer", paint_mixer)
def lumber_rack(bm):
    for x in (-1.2, 0, 1.2): B(bm, (x - .04, -.04, 0), (x + .04, .5, 2.0), "metal")
    for z in (.5, 1.1, 1.7): B(bm, (-1.25, 0, z), (1.25, .5, z + .04), "metal")
    for z in (.54, 1.14, 1.74):
        for i in range(6): B(bm, (-1.25, .04 + i*.075, z), (1.25, .1 + i*.075, z + .04 + (i % 3)*.02), "fence_wood")
item("lumber_rack", lumber_rack)
def key_machine(bm):
    B(bm, (-.4, -.3, 0), (.4, .3, 1.0), "oak"); B(bm, (-.2, -.15, 1.0), (.2, .15, 1.2), "metal"); cyl(bm, (0, 0, 1.25), .05, .02, "X", "silver", 10)
    B(bm, (-.4, .28, 1.0), (.4, .3, 1.8), "fence_wood")
    for r in range(4):
        for c in range(8): B(bm, (-.35 + c*.09, .27, 1.1 + r*.17), (-.32 + c*.09, .28, 1.18 + r*.17), random.choice(("brass", "silver")))
item("key_cutting_machine", key_machine)

# ============================== 9. Pixel Palace arcade ==============================
wall_sign("sign_pixel_palace", "PIXEL PALACE", "ARCADE  PINBALL  PRIZES", "black", "flamingo", 5.0, "fabric_teal", "fabric_teal")
def pinball(bm):   # pivot bottom centre, player at -Y
    for x in (-.25, .2):
        for y in (-.5, .5): B(bm, (x, y - .03, 0), (x + .05, y + .03, .8), "black")
    m = Matrix.Translation((0, 0, .9)) @ Matrix.Rotation(math.radians(-6), 4, "X")
    B(bm, (-.3, -.6, -.1), (.3, .6, .1), "flamingo", mat=m); B(bm, (-.27, -.57, .1), (.27, .57, .11), "blanket", mat=m)
    for x, y in ((-.1, .2), (.1, .3), (0, 0)): cyl(bm, (x, y, 1.0 + y*.1), .05, .06, "Z", random.choice(("hazard", "red", "leaf")), 10)
    B(bm, (-.3, .5, .95), (.3, .62, 1.75), "black"); B(bm, (-.27, .495, 1.1), (.27, .5, 1.7), "flamingo")
item("pinball_machine", pinball)
def prize_counter(bm):
    glass_case_items = lambda: None
    B(bm, (-1.2, -.3, 0), (1.2, .3, 1.0), "fabric_teal"); B(bm, (-1.2, -.3, 1.0), (1.2, .3, 1.03), "metal_light")
    B(bm, (-1.2, .3, 0), (1.2, .35, 2.4), "flamingo")
    for r in range(3):
        for c in range(8): cyl(bm, (-1.05 + c*.3, .2, 1.25 + r*.4), .1, .2, "Z", random.choice(BRIGHT), 8)
    text_on(bm, "PRIZES", 0, .9, .016, -.301, "hazard")
item("arcade_prize_counter", prize_counter)
def skeeball(bm):
    B(bm, (-.4, -1.5, 0), (.4, 1.5, .5), "oak"); m = Matrix.Translation((0, 0, .5)) @ Matrix.Rotation(math.radians(8), 4, "X")
    B(bm, (-.35, -1.4, 0), (.35, 1.0, .03), "fence_wood", mat=m); B(bm, (-.4, 1.2, .5), (.4, 1.5, 2.0), "blanket")
    for r, z in ((.3, .9), (.2, 1.2), (.1, 1.5)): cyl(bm, (0, 1.19, z), r, .02, "Y", "black", 12)
    for i in range(4): cyl(bm, (-.2 + i*.13, -1.35, .55), .05, .05, "Z", "bark", 8)
item("skeeball_lane", skeeball)
def token_machine(bm): B(bm, (-.25, -.2, 0), (.25, .2, 1.6), "flamingo"); B(bm, (-.2, -.21, 1.2), (.2, -.2, 1.5), "black"); text_on(bm, "TOKENS", 0, 1.45, .007, -.211, "hazard"); B(bm, (-.15, -.3, .5), (.15, -.2, .58), "metal")
item("token_machine", token_machine)

# ============================== 10. Tony's Pizza ==============================
wall_sign("sign_tonys_pizza", "TONY'S PIZZA", "BY THE SLICE  WE DELIVER", "sign_green", "porcelain", 5.0, "red", "hazard")
def pizza_oven(bm):   # stacked deck ovens, pivot centre back
    for z in (.3, .95):
        B(bm, (-.8, -.7, z), (.8, 0, z + .6), "silver"); B(bm, (-.7, -.71, z + .1), (.7, -.7, z + .5), "black"); B(bm, (-.6, -.75, z + .42), (.6, -.71, z + .46), "metal")
    for x in (-.7, .7): B(bm, (x - .05, -.65, 0), (x + .05, -.05, .3), "metal")
    cyl(bm, (0, -.35, 1.75), .12, .3, "Z", "metal", 8)
item("pizza_oven", pizza_oven)
def check_table(bm):   # red-checked table for 4
    for x in (-.35, .35):
        for y in (-.35, .35): B(bm, (x - .03, y - .03, 0), (x + .03, y + .03, .74), "metal")
    for i in range(4):
        for j in range(4): B(bm, (-.4 + i*.2, -.4 + j*.2, .74), (-.2 + i*.2, -.2 + j*.2, .76), "red" if (i + j) % 2 else "porcelain")
    cyl(bm, (.25, .25, .82), .03, .12, "Z", "glass", 8); cyl(bm, (-.25, .25, .8), .025, .08, "Z", "red", 6)
item("pizza_table", check_table)
item("pizza_box_stack", lambda bm: [B(bm, (-.23, -.23, k*.05), (.23, .23, k*.05 + .045), "plastic_beige") or B(bm, (-.1, -.231, k*.05 + .01), (.1, -.23, k*.05 + .035), "red") for k in range(7)])
def whole_pizza(bm):
    cyl(bm, (0, 0, .01), .2, .02, "Z", "sunburst", 16); cyl(bm, (0, 0, .022), .18, .006, "Z", "hazard", 16)
    for i in range(10): a = i*.63; cyl(bm, (.11*math.cos(a), .11*math.sin(a), .027), .025, .004, "Z", "red", 8)
item("food_whole_pizza", whole_pizza, "props_food")

# ============================== 11. Holey Moley Donuts ==============================
wall_sign("sign_holey_moley", "HOLEY MOLEY", "DONUTS  COFFEE  24 HOURS", "flamingo", "porcelain", 5.0, "bark", "bark")
def donut_row(bm, x0, x1, y0, y1, z):
    for r in range(3):
        for i in range(int((x1 - x0)/.11)):
            x = x0 + .05 + i*.11; y = y0 + .05 + r*.13; c = random.choice(("flamingo", "bark", "sunburst", "porcelain"))
            cyl(bm, (x, y, z + .02), .045, .035, "Z", "sunburst", 8); cyl(bm, (x, y, z + .04), .043, .008, "Z", c, 8)
glass_case("donut_case", donut_row, w=1.6, h=1.3)
def coffee_urns(bm):
    B(bm, (-.6, -.3, 0), (.6, .3, .9), "laminate")
    for x in (-.3, .3): cyl(bm, (x, 0, 1.15), .15, .5, "Z", "silver", 12); cyl(bm, (x, -.16, 1.0), .02, .05, "Y", "black", 6); cyl(bm, (x, 0, 1.42), .1, .04, "Z", "black", 10)
item("coffee_urns", coffee_urns)
def stool_counter(bm):   # diner-style counter with 4 stools, pivot bottom centre, stools at -Y
    B(bm, (-1.5, -.2, 0), (1.5, .3, 1.0), "flamingo"); B(bm, (-1.55, -.25, 1.0), (1.55, .3, 1.04), "porcelain")
    for i in range(4): x = -1.1 + i*.73; cyl(bm, (x, -.55, .35), .03, .7, "Z", "silver", 6); cyl(bm, (x, -.55, .72), .18, .07, "Z", "red", 12); cyl(bm, (x, -.55, .02), .18, .04, "Z", "silver", 12)
item("counter_with_stools", stool_counter)

# ============================== 12. Spin City Records ==============================
wall_sign("sign_spin_city", "SPIN CITY", "RECORDS  TAPES  CDS", "black", "hazard", 4.5, "flamingo", "flamingo")
def record_bin(bm):
    B(bm, (-.8, -.35, 0), (.8, .35, .7), "oak")
    for i in range(30):
        x = -.75 + i*.05; m = Matrix.Translation((x, 0, .7)) @ Matrix.Rotation(math.radians(-12), 4, "Y")
        B(bm, (-.003, -.31, -.1), (.003, .31, .2), random.choice(BRIGHT + ["black"]), mat=m)
item("record_bin", record_bin)
def listening_station(bm):
    B(bm, (-.4, -.3, 0), (.4, .3, .9), "black"); B(bm, (-.35, -.25, .9), (.35, .25, 1.0), "wood_tv"); cyl(bm, (-.05, 0, 1.01), .15, .01, "Z", "black", 14)
    cyl(bm, (-.05, 0, 1.02), .04, .01, "Z", "red", 8); B(bm, (.18, -.15, 1.0), (.2, .15, 1.04), "silver")
    cyl(bm, (.3, .25, 1.4), .07, .05, "X", "black", 10); cyl(bm, (.3, .25, 1.2), .01, .4, "Z", "black", 4)
item("listening_station", listening_station)
def poster_wall(bm):
    B(bm, (-1.5, -.01, .5), (1.5, 0, 2.5), "black")
    for i in range(6):
        for j in range(2): x = -1.4 + i*.48; z = .6 + j*.95; B(bm, (x, -.012, z), (x + .42, -.01, z + .85), random.choice(BRIGHT)); B(bm, (x + .05, -.014, z + .1), (x + .37, -.012, z + .5), random.choice(("black", "porcelain", "velvet")))
item("poster_wall", poster_wall)

# ============================== 13. Petal Pushers florist ==============================
wall_sign("sign_petal_pushers", "PETAL PUSHERS", "FLOWERS FOR EVERY OCCASION", "porcelain", "leaf_dark", 5.0, "flamingo", "flamingo")
def flower_buckets(bm):   # tiered stand of buckets
    for t in range(3):
        B(bm, (-.8, -.4 + t*.25, 0), (.8, -.15 + t*.25, .3 + t*.3), "fence_wood")
        for i in range(6):
            x = -.65 + i*.26; y = -.28 + t*.25; z = .3 + t*.3
            cyl(bm, (x, y, z + .12), .09, .24, "Z", "metal_light", 8)
            for k in range(5): cyl(bm, (x + .04*math.cos(k*1.3), y + .04*math.sin(k*1.3), z + .45), .035, .04, "Z", random.choice(("red", "flamingo", "hazard", "porcelain", "fabric_mauve")), 6); cyl(bm, (x, y, z + .3), .01, .25, "Z", "leaf", 4)
item("flower_buckets", flower_buckets)
def flower_cooler(bm):
    B(bm, (-1, -.7, 0), (1, 0, .4), "appliance"); B(bm, (-1, -.7, 2.15), (1, 0, 2.2), "appliance"); B(bm, (-1, -.05, .4), (1, 0, 2.15), "appliance")
    for x in (-1, .96): B(bm, (x, -.7, .4), (x + .04, 0, 2.15), "appliance")
    for z in (.4, 1.0, 1.6):
        B(bm, (-.96, -.68, z), (.96, -.05, z + .02), "metal_light")
        for i in range(8): cyl(bm, (-.85 + i*.24, -.35, z + .15), .07, .25, "Z", "glass", 8); cyl(bm, (-.85 + i*.24, -.35, z + .35), .06, .1, "Z", random.choice(("red", "flamingo", "porcelain", "hazard")), 8)
def flower_cooler_glass(bm): B(bm, (-.98, -.71, .05), (.98, -.69, 2.15), "glass")
fc = item("flower_cooler", flower_cooler); child(fc, "flower_cooler_glass", flower_cooler_glass, mat=MG)
def bouquet(bm):
    cyl(bm, (0, 0, .12), .03, .24, "Z", "leaf", 6, r2=.09)
    for k in range(7): cyl(bm, (.05*math.cos(k), .05*math.sin(k), .27), .035, .04, "Z", random.choice(("red", "flamingo", "porcelain")), 6)
item("flower_bouquet", bouquet, "props_loot")

# ============================== 14. Toy Box ==============================
wall_sign("sign_toy_box", "TOY BOX", "TOYS  GAMES  HOBBIES", "hazard", "red", 4.0, "blanket", "blanket")
shelf_wall("toy_shelf", lambda bm, x0, x1, y0, y1, z, k: [B(bm, (x0 + i*.16, -.3, z), (x0 + i*.16 + .14, -.06, z + random.choice((.15, .2, .28))), random.choice(BRIGHT)) for i in range(int((x1 - x0)/.16))], levels=5, wood="porcelain")
def rocking_horse(bm):
    for s in (-1, 1): B(bm, (s*.15 - .02, -.5, 0), (s*.15 + .02, .5, .05), "red", mat=Matrix.Rotation(0, 4, "X"))
    for x in (-.15, .15):
        for y in (-.3, .3): B(bm, (x - .02, y - .02, .05), (x + .02, y + .02, .4), "porcelain")
    B(bm, (-.12, -.35, .4), (.12, .35, .6), "porcelain"); B(bm, (-.08, -.55, .55), (.08, -.3, .85), "porcelain"); B(bm, (-.03, -.4, .6), (.03, -.25, .9), "bark")
    B(bm, (-.13, -.05, .6), (.13, .12, .64), "red"); B(bm, (-.03, .35, .4), (.03, .45, .55), "bark")
item("rocking_horse", rocking_horse)
def teddy(bm):   # giant teddy bear (prize/loot), pivot bottom centre
    c = "copper"
    cyl(bm, (0, 0, .3), .28, .55, "Z", c, 10); cyl(bm, (0, 0, .75), .2, .3, "Z", c, 10)
    for s in (-1, 1): cyl(bm, (s*.15, -.15, .12), .1, .25, "Y", c, 8); cyl(bm, (s*.28, -.05, .45), .08, .3, "Z", c, 8); cyl(bm, (s*.14, 0, .93), .07, .05, "Y", c, 8)
    cyl(bm, (0, -.2, .73), .07, .06, "Y", "plastic_beige", 8); B(bm, (-.02, -.235, .74), (.02, -.225, .77), "black")
    for s in (-1, 1): B(bm, (s*.07 - .015, -.2, .8), (s*.07 + .015, -.19, .83), "black")
    B(bm, (-.1, -.21, .58), (.1, -.19, .62), "red")
item("giant_teddy", teddy, "props_loot")

# ============================== 15. Mr. Fix-It TV & VCR (matches the van skin) ==============================
wall_sign("sign_mr_fix_it", "MR. FIX-IT", "TV  VCR  STEREO REPAIR", "plastic_beige", "black", 5.0, "red", "red")
def tv_wall(bm):   # wall of TVs on shelves showing the same picture
    B(bm, (-1.5, -.45, 0), (1.5, 0, .05), "oak")
    for z in (.05, .7, 1.35):
        B(bm, (-1.5, -.45, z), (1.5, 0, z + .03), "oak")
        for i in range(5): tv(bm, -1.2 + i*.6, -.22, z + .03, 1.0); B(bm, (-1.36 + i*.6, -.304, z + .13), (-1.08 + i*.6, -.3, z + .35), "led_green") if (i + int(z*10)) % 3 == 0 else None
    for x in (-1.5, 1.47): B(bm, (x, -.45, 0), (x + .03, 0, 2.0), "oak")
item("tv_wall", tv_wall)
def repair_bench(bm):
    B(bm, (-1, -.4, .85), (1, .4, .9), "oak"); [B(bm, (x - .03, y - .03, 0), (x + .03, y + .03, .85), "metal") for x in (-.95, .95) for y in (-.35, .35)]
    tv(bm, -.4, 0, .9, .9); B(bm, (-.44, -.25, .95), (-.36, -.18, 1.25), "black")
    B(bm, (.2, -.2, .9), (.6, .1, 1.0), "black"); B(bm, (.25, -.21, .93), (.45, -.2, .97), "plastic_grey")
    cyl(bm, (.75, .2, .95), .06, .1, "Z", "metal", 8); cyl_between(bm, (.75, .2, 1.0), (.6, -.1, .92), .005, "red", 4)
    B(bm, (-.95, .3, .9), (.95, .4, 1.6), "fence_wood")
    for i in range(8): B(bm, (-.9 + i*.23, .28, 1.2), (-.88 + i*.23, .3, 1.45), random.choice(("metal", "red", "hazard", "black")))
item("repair_bench", repair_bench)

# ============================== 16. Moonlight Diner ==============================
wall_sign("sign_moonlight_diner", "MOONLIGHT DINER", "BREAKFAST ALL DAY  PIE", "blanket", "hazard", 6.0, "silver", "porcelain")
def pie_case(bm):   # rotating pie case on a counter (pies are a child that spins)
    cyl(bm, (0, 0, .02), .3, .04, "Z", "silver", 14); cyl(bm, (0, 0, .5), .02, .9, "Z", "silver", 6); cyl(bm, (0, 0, .95), .3, .02, "Z", "silver", 14)
def pies(bm):
    for z in (.15, .5):
        cyl(bm, (0, 0, z), .27, .01, "Z", "glass", 14)
        for k in range(3): a = k*2*pi/3; cyl(bm, (.15*math.cos(a), .15*math.sin(a), z + .03), .1, .05, "Z", "sunburst", 10); cyl(bm, (.15*math.cos(a), .15*math.sin(a), z + .056), .09, .005, "Z", random.choice(("red", "bark", "hazard")), 10)
def pie_glass(bm): cyl(bm, (0, 0, .5), .31, .9, "Z", "glass", 14)
pc2 = item("pie_case", pie_case); child(pc2, "pie_case_shelves", pies, (0, 0, .05)); child(pc2, "pie_case_glass", pie_glass, mat=MG)
def jukebox(bm):
    B(bm, (-.4, -.3, 0), (.4, .3, 1.2), "bark"); cyl(bm, (0, 0, 1.2), .4, .6, "Y", "bark", 14)
    B(bm, (-.3, -.31, .7), (.3, -.3, 1.3), "glass"); cyl(bm, (0, -.305, 1.2), .3, .01, "Y", "glass", 14)
    for x in (-.37, .37): B(bm, (x - .03, -.32, .1), (x + .03, -.3, 1.25), random.choice(("flamingo", "hazard")))
    for i in range(3): B(bm, (-.2, -.32, .3 + i*.1), (.2, -.31, .35 + i*.1), "window_lit")
item("jukebox", jukebox)
item("food_pie_slice", lambda bm: (B(bm, (-.05, -.08, 0), (.05, .03, .04), "sunburst"), B(bm, (-.045, -.075, .04), (.045, .02, .045), "red")), "props_food")

# ============================== 17. Golden Hour Jewelers ==============================
wall_sign("sign_golden_hour", "GOLDEN HOUR", "JEWELERS  WATCHES  REPAIR", "black", "gold", 5.0, "gold", "porcelain")
glass_case("watch_case", lambda bm, x0, x1, y0, y1, z: rowfill(bm, x0, x1, y0, y1, z, lambda bm, a, b, c, d, z: (B(bm, (a + .02, -.05, z), (b - .02, .1, z + .05), "plastic_beige"), cyl(bm, ((a + b)/2, .02, z + .065), .025, .01, "Z", random.choice(("gold", "silver")), 10), B(bm, ((a + b)/2 - .012, -.04, z + .05), ((a + b)/2 + .012, .08, z + .055), "bark")), .12), w=1.6)
def ring_tower(bm):   # tall display tower, pivot bottom centre
    B(bm, (-.25, -.25, 0), (.25, .25, 1.0), "black"); B(bm, (-.22, -.22, 1.0), (.22, .22, 1.7), "velvet")
    for r in range(4):
        for s in range(4):
            a = s*pi/2; x, y = .225*math.cos(a), .225*math.sin(a)
            cyl(bm, (x, y, 1.1 + r*.15), .02, .01, "Z", random.choice(("gold", "silver", "gold")), 8)
item("ring_tower", ring_tower)
def big_clock(bm):   # sidewalk clock on a post
    cyl(bm, (0, 0, 1.5), .08, 3.0, "Z", "black", 8); cyl(bm, (0, 0, 3.1), .35, .15, "Y", "black", 16)
    for s in (-1, 1): cyl(bm, (0, s*.08, 3.1), .3, .01, "Y", "porcelain", 16); B(bm, (-.01, s*.09 - .005, 3.1), (.01, s*.09 + .005, 3.32), "black"); B(bm, (-.01, s*.09 - .005, 3.09), (.18, s*.09 + .005, 3.11), "black")
    B(bm, (-.3, -.04, 3.45), (.3, .04, 3.55), "gold") if False else None
item("sidewalk_clock", big_clock)
item("necklace_box", lambda bm: (B(bm, (-.08, -.05, 0), (.08, .05, .03), "velvet"), B(bm, (-.08, .045, .03), (.08, .05, .12), "velvet"), [cyl(bm, (.05*math.cos(k*.5), -.01 + .03*math.sin(k*.5), .031), .006, .004, "Z", "gold", 4) for k in range(12)]), "props_loot")

report_and_export(ITEMS, OUT)
