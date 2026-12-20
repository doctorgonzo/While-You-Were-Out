"""Police: officer and detective skins, police cap, duty belt, handheld gear, unmarked car, paddy wagon.
Run: python3 police.py <out_dir>"""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import block_text, report_and_export
import bpy, bmesh, numpy as np
from mathutils import Vector, Matrix
from PIL import Image
mats = setup(OUT); MP, MG = mats["palette"], mats["palette_glass"]
pi = math.pi
ITEMS = []
def item(name, build, folder, mat=None):
    o = obj(name, build, mat or MP); ITEMS.append((name, o, folder)); return o
def text_on(bm, s, cx, ztop, cell, y, col, M=None):
    bef = set(bm.verts); block_text(bm, s, cx, ztop, cell, y, 0, col)
    if M: bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in bef])

# ============================== skins ==============================
CELLS = ["head", "face", "eyes", "mouth", "hair", "neck", "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat", "eye_white", "brow", "ear", "vest", "vest_stripe"]
def cell_uv(c): i = CELLS.index(c); r, q = divmod(i, 8); return ((q + .5)/8, 1 - (r + .5)/8)
bsrc = open(f"{HERE}/blocky2.py").read()
G = {}; exec(bsrc[bsrc.index("def skin(skin_c"):bsrc.index("MALE = {")], G); skin = G["skin"]
S1, S2, S3, S4, S5 = "e8c0a0", "d0a080", "a87050", "6a4428", "f0d0b8"
SK = f"{OUT}/characters/skins/police"; os.makedirs(SK, exist_ok=True)
def write_palette(path, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(cols[c][k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(path)
NAMES = []
def make(name, sk, hair, top, pants, shoe, trim, accent, badge, hat, vest, stripe, g):
    d = skin(sk, hair, top, pants, shoe, trim=trim, accent=accent, belt="141418", badge=badge, hat=hat, sole="101010",
             mouth="8a4a40" if g == "m" else "a04050")
    d.update(eye_white="ece6d6", brow=hair, ear=sk, vest=vest, vest_stripe=stripe)
    write_palette(f"{SK}/{name}.png", d); NAMES.append(name)
# patrol officers: navy shirt, gold badge, navy cap (hat), dark trousers with a stripe
for i, (sk, hair) in enumerate(((S2, "3a2a1a"), (S4, "141414"), (S5, "c08040")), 1):
    make(f"male_police_officer_{i}", sk, hair, "2a3a5a", "1e2638", "101010", "1e2638", "d8b040", "d8b040", "1e2638", "2a2a2a", "c8c8c8", "m")
for i, (sk, hair) in enumerate(((S1, "6a3a1a"), (S3, "141414"), (S5, "e8c060")), 1):
    make(f"female_police_officer_{i}", sk, hair, "2a3a5a", "1e2638", "101010", "1e2638", "d8b040", "d8b040", "1e2638", "2a2a2a", "c8c8c8", "f")
# detectives: plain clothes, trench coat over shirt (top = coat), badge on the belt
for i, (sk, hair, coat, pants) in enumerate(((S2, "5a4a3a", "a08860", "4a4a50"), (S4, "1a1a1a", "5a5a60", "2a2a30")), 1):
    make(f"male_detective_{i}", sk, hair, coat, pants, "3a2418", "e8e4d8", "7a2a2a", "d8b040", "4a3a2a", "2a2a2a", "c8c8c8", "m")
for i, (sk, hair, coat, pants) in enumerate(((S1, "2a1a10", "6a4a2a", "2a2a30"), (S3, "141414", "b8a888", "4a4a50")), 1):
    make(f"female_detective_{i}", sk, hair, coat, pants, "1a1a1a", "e8e4d8", "2a3a5a", "d8b040", "4a3a2a", "2a2a2a", "c8c8c8", "f")
# SWAT-ish riot officer for when it goes really wrong (vest = body armour)
make("male_police_tactical", S3, "141414", "2a2a2a", "2a2a2a", "101010", "1a1a1a", "1a1a1a", "e8e8e8", "1a1a1a", "1a1a1a", "e8e8e8", "m")
make("female_police_tactical", S2, "2a1a10", "2a2a2a", "2a2a2a", "101010", "1a1a1a", "1a1a1a", "e8e8e8", "1a1a1a", "1a1a1a", "e8e8e8", "f")

# ============================== worn items (character material) ==============================
CM = bpy.data.materials.new("character"); CM.use_nodes = True
_t = CM.node_tree.nodes.new("ShaderNodeTexImage"); _t.image = bpy.data.images.load(f"{SK}/male_police_officer_1.png"); _t.interpolation = 'Closest'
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
def police_cap(bm):   # peaked "8-point" cap: pivot = centre of the bottom edge, 0.142 above the Head bone (like the hard hat)
    cbox(bm, (-.13, -.135, 0), (.13, .13, .05), "hat"); cbox(bm, (-.14, -.15, .05), (.14, .145, .12), "hat")
    cbox(bm, (-.131, -.136, .03), (.131, .131, .045), "belt")                                # band
    cbox(bm, (-.12, -.25, .0), (.12, -.13, .014), "belt")                                    # peak
    cbox(bm, (-.03, -.152, .06), (.03, -.15, .1), "badge")                                   # cap badge
worn("police_cap", police_cap)
def campaign_hat(bm):   # detective's fedora; same attach point
    cbox(bm, (-.2, -.21, 0), (.2, .2, .014), "hat"); cbox(bm, (-.12, -.13, .014), (.12, .12, .13), "hat")
    cbox(bm, (-.121, -.131, .014), (.121, .121, .04), "top_trim"); cbox(bm, (-.02, -.13, .11), (.02, .12, .135), "hat")
worn("fedora", campaign_hat)
HX, HY = .178, .128
def ring(bm, ix, iy, z0, z1, t, cell):
    cbox(bm, (-ix - t, -iy - t, z0), (ix + t, -iy, z1), cell); cbox(bm, (-ix - t, iy, z0), (ix + t, iy + t, z1), cell)
    cbox(bm, (-ix - t, -iy, z0), (-ix, iy, z1), cell); cbox(bm, (ix, -iy, z0), (ix + t, iy, z1), cell)
def duty_belt(bm):   # pivot = centre of the ring, worn 0.96 up like tool_belt. Gun holster on the right hip (-X), cuffs at the back,
                     # radio on the left hip, flashlight ring and baton loop. Holster is closed and plain.
    ring(bm, HX, HY, -.035, .035, .014, "belt")
    cbox(bm, (-.035, -HY - .024, -.03), (.035, -HY - .014, .03), "buckle")
    cbox(bm, (-HX - .07, -.06, -.2), (-HX - .014, .05, .03), "belt")                       # holster
    cbox(bm, (-HX - .075, -.03, -.02), (-HX - .065, .03, .05), "belt")
    cbox(bm, (HX + .014, -.06, -.09), (HX + .05, .0, .04), "belt"); cbox(bm, (HX + .02, -.055, .04), (HX + .03, -.045, .14), "belt")   # radio + antenna
    cbox(bm, (HX + .014, .02, -.06), (HX + .04, .07, .03), "buckle")                        # flashlight ring
    cbox(bm, (-.06, HY + .014, -.04), (.06, HY + .04, .03), "buckle")                       # cuff case
    cbox(bm, (.09, HY + .014, -.05), (.12, HY + .04, .03), "belt")                          # baton loop
    cbox(bm, (.06, -HY - .024, -.02), (.11, -HY - .016, .025), "badge")                     # badge on the belt (detectives)
worn("duty_belt", duty_belt)
def shoulder_radio(fy):   # mic clipped to the left shoulder; pivot = character origin
    def b(bm): cbox(bm, (.1, fy - .03, 1.44), (.15, fy, 1.52), "belt"); cbox(bm, (.105, fy - .032, 1.46), (.145, fy - .03, 1.5), "buckle")
    return b
worn("shoulder_radio", shoulder_radio(-.163)); worn("shoulder_radio_female", shoulder_radio(-.19))
def armor_vest(female):   # tactical body armour, same fit as safety_vest; "POLICE" goes on the skin's vest_stripe panel
    fy, by_, w = (-.19, .155, .235) if female else (-.163, .163, .238)
    def b(bm):
        cbox(bm, (-w, fy - .03, 1.05), (w, fy, 1.5), "vest"); cbox(bm, (-w, by_, 1.05), (w, by_ + .03, 1.5), "vest")
        for s in (-1, 1): cbox(bm, (min(s*w, s*(w + .02)), fy, 1.05), (max(s*w, s*(w + .02)), by_, 1.4), "vest"); cbox(bm, (min(s*.06, s*.15), fy, 1.5), (max(s*.06, s*.15), by_, 1.55), "vest")
        cbox(bm, (-.16, by_ + .03, 1.3), (.16, by_ + .032, 1.4), "vest_stripe"); cbox(bm, (-.12, fy - .032, 1.34), (.12, fy - .03, 1.4), "vest_stripe")
        for x in (-.15, -.05, .05, .15): cbox(bm, (x - .04, fy - .06, 1.08), (x + .04, fy - .03, 1.22), "vest")   # pouches
    return b
worn("armor_vest", armor_vest(False)); worn("armor_vest_female", armor_vest(True))

# ============================== handheld gear (palette) ==============================
T = "props_tools"
def flashlight(bm):   # long police flashlight, pivot = grip, beam points -Y (forward)
    cyl(bm, (0, .02, 0), .018, .26, "Y", "black", 8); cyl(bm, (0, -.14, 0), .028, .08, "Y", "black", 10)
    cyl(bm, (0, -.181, 0), .025, .004, "Y", "window_lit", 10); B(bm, (-.006, -.02, .016), (.006, .02, .022), "metal")
item("police_flashlight", flashlight, T)
def cuffs(bm):   # handcuffs, pivot at the middle of the chain
    for s in (-1, 1):
        for k in range(8):
            a = k*pi/4; B(bm, (s*.06 + .032*math.cos(a) - .006, -.004, .032*math.sin(a) - .006), (s*.06 + .032*math.cos(a) + .006, .004, .032*math.sin(a) + .006), "silver")
        B(bm, (s*.02 - .006, -.003, -.003), (s*.03 + .006, .003, .003), "silver")
item("handcuffs", cuffs, T)
def baton(bm): cyl(bm, (0, 0, 0), .016, .6, "Z", "black", 8); cyl(bm, (.06, 0, .15), .012, .12, "X", "black", 6)   # pivot = grip (middle)
item("nightstick", baton, T)
def radio_hh(bm):
    B(bm, (-.03, -.02, -.07), (.03, .02, .07), "black"); cyl(bm, (.018, 0, .11), .006, .08, "Z", "black", 6)
    B(bm, (-.02, -.021, .0), (.02, -.02, .05), "metal"); B(bm, (-.01, -.022, .055), (.01, -.02, .065), "led_green")
item("police_radio", radio_hh, T)
def badge_wallet(bm):
    B(bm, (-.045, -.005, -.06), (.045, .005, .06), "door_dark")
    for k in range(10):
        r = .035 if k % 2 == 0 else .016; a = pi/2 + k*pi/5
        B(bm, (r*math.cos(a) - .006, -.008, r*math.sin(a) - .006), (r*math.cos(a) + .006, -.005, r*math.sin(a) + .006), "gold")
item("police_badge", badge_wallet, T)
def notepad(bm):
    B(bm, (-.04, -.004, -.06), (.04, .004, .06), "porcelain"); B(bm, (-.041, -.005, .05), (.041, .005, .062), "black")
    for k in range(5): B(bm, (-.03, -.0045, .03 - k*.015), (.03, -.004, .033 - k*.015), "blanket")
item("police_notepad", notepad, T)

# ============================== vehicles ==============================
V = "props_outside"
L, W = 2.35, .9
def sedan(bm, body, roof):
    prof = [(-L, .34), (-L, .72), (-1.45, .84), (-.75, 1.36), (.85, 1.38), (1.55, .96), (L, .9), (L, .34)]
    cols = {0: body, 1: body, 2: "glass", 3: roof, 4: "glass", 5: body, 6: body, 7: body}
    extrude_profile(bm, prof, -W + .02, W - .02, 'X', body, lambda i: cols[i])
    for s in (-1, 1):
        x = s*(W - .02); a, b = sorted((x, s*(W - .015)))
        B(bm, (a, -.68, .9), (b, .02, 1.3), "glass"); B(bm, (a, .12, .9), (b, .78, 1.3), "glass")
        a2, b2 = sorted((s*(W - .02), s*W)); B(bm, (a2, -1.2, .36), (b2, 1.15, .88), body)
        B(bm, (a2 - (.001 if s < 0 else 0), -.08, .38), (b2 + (.001 if s > 0 else 0), -.06, .86), "black")
        for y in (-1.5, 1.5):
            cyl(bm, (s*.8, y, .33), .33, .22, "X", "tire", 12); cyl(bm, (s*.915, y, .33), .2, .01, "X", "black", 10); cyl(bm, (s*.922, y, .33), .08, .01, "X", "silver", 8)
    for s in (-1, 1):
        B(bm, (s*.6 - .22, -L - .01, .58), (s*.6 + .22, -L, .7), "lampshade"); B(bm, (s*.62 - .2, L, .64), (s*.62 + .2, L + .01, .82), "red")
    B(bm, (-.4, -L - .015, .55), (.4, -L, .72), "black")
    B(bm, (-.9, -L - .05, .36), (.9, -L, .52), "silver"); B(bm, (-.9, L, .36), (.9, L + .05, .52), "silver")
def unmarked(bm):   # plain '90s sedan, steel wheels, spotlight, antennas, a red light you can stick on the dash
    sedan(bm, "car_maroon", "car_maroon")
    cyl(bm, (W + .03, -.75, 1.05), .015, .1, "Z", "silver", 6); cyl(bm, (W + .03, -.82, 1.12), .06, .1, "Y", "silver", 10); cyl(bm, (W + .03, -.875, 1.12), .05, .005, "Y", "lampshade", 10)
    for x in (-.6, -.3): cyl(bm, (x, 1.9, 1.04), .008, .5, "Z", "black", 4)
    B(bm, (-.55, -1.38, .86), (-.38, -1.26, .95), "red")                                     # dash light (inside the windscreen, passenger side)
    for s in (-1, 1): B(bm, (s*.25 - .06, -L - .02, .4), (s*.25 + .06, -L - .05, .48), "blanket")   # hidden grille strobes
o = item("unmarked_car", unmarked, V)
def dash_light(bm):   # magnetic "Kojak" light for the unmarked car's roof (child, pivot bottom centre)
    B(bm, (-.08, -.08, 0), (.08, .08, .02), "black"); cyl(bm, (0, 0, .08), .07, .12, "Z", "red", 10, r2=.055)
c = obj("unmarked_car_roof_light", dash_light, MP); c.parent = o; c.location = (.35, -.3, 1.37)
def wagon(bm):   # paddy wagon: van body, POLICE, barred rear windows, light bar, rear doors
    Wd, Lg = 2.0, 5.4; y0 = -Lg/2
    prof = [(y0, .45), (y0, 1.1), (y0 + .25, 1.35), (y0 + .9, 2.1), (y0 + 1.2, 2.4), (Lg/2, 2.4), (Lg/2, .45)]
    cols = {0: "black", 1: "black", 2: "glass", 3: "porcelain", 4: "porcelain", 5: "porcelain", 6: "porcelain"}
    extrude_profile(bm, prof, -Wd/2, Wd/2, 'X', "porcelain", lambda i: cols[i])
    for s in (-1, 1):
        a, b = sorted((s*Wd/2, s*(Wd/2 + .006)))
        B(bm, (a, y0 + .5, 1.3), (b, y0 + 1.15, 1.9), "glass")
        B(bm, (a, y0, .45), (b, y0 + 1.2, 1.25), "black")                                    # black cab doors
        B(bm, (a, y0 + 1.25, .8), (b, Lg/2 - .1, .95), "blanket")                            # blue stripe
        for k in range(2):                                                                       # small barred windows
            yy = .6 + k*1.0; B(bm, (a, yy, 1.6), (b, yy + .6, 2.0), "glass")
            for j in range(4): B(bm, (min(a, b) - .004*(s < 0), yy + .05 + j*.15, 1.6), (max(a, b) + .004*(s > 0), yy + .08 + j*.15, 2.0), "metal")
        bef = set(bm.verts); block_text(bm, "POLICE", 0, .25, .05, -.003, 0, "black")
        bmesh.ops.transform(bm, matrix=Matrix.Translation((s*(Wd/2 + .007), .9, 1.25)) @ Matrix.Rotation(pi/2*(1 if s > 0 else -1), 4, "Z"), verts=[v for v in bm.verts if v not in bef])
    B(bm, (-.95, Lg/2, .5), (-.02, Lg/2 + .03, 2.3), "porcelain"); B(bm, (.02, Lg/2, .5), (.95, Lg/2 + .03, 2.3), "porcelain")   # rear doors
    for x in (-.5, .5):
        B(bm, (x - .3, Lg/2 + .03, 1.5), (x + .3, Lg/2 + .035, 2.0), "glass")
        for j in range(4): B(bm, (x - .28 + j*.18, Lg/2 + .035, 1.5), (x - .25 + j*.18, Lg/2 + .045, 2.0), "metal")
    B(bm, (-Wd/2, y0 - .06, .35), (Wd/2, y0, .5), "metal_light"); B(bm, (-Wd/2, Lg/2, .3), (Wd/2, Lg/2 + .08, .45), "metal_light")
    for s in (-1, 1): B(bm, (s*.7 - .14, y0 - .01, .8), (s*.7 + .14, y0, .92), "lampshade"); B(bm, (s*.85 - .1, Lg/2 + .03, 1.0), (s*.85 + .1, Lg/2 + .045, 1.4), "red")
    B(bm, (-.5, y0 - .01, .55), (.5, y0, .75), "metal")
    B(bm, (-.75, -1.3, 2.4), (.75, -1.0, 2.44), "black"); B(bm, (.05, -1.28, 2.44), (.73, -1.02, 2.56), "red"); B(bm, (-.73, -1.28, 2.44), (-.05, -1.02, 2.56), "blanket")
    for x in (-.85, .85):
        for y in (y0 + .95, Lg/2 - .95): cyl(bm, (x, y, .36), .36, .24, "X", "tire", 12); cyl(bm, (x + (.13 if x > 0 else -.13), y, .36), .2, .01, "X", "metal_light", 10)
item("police_wagon", wagon, V)
def barricade(bm):   # sawhorse barricade, POLICE LINE
    for x in (-.8, .8):
        for s in (-1, 1): cyl_between(bm, (x, 0, .95), (x, s*.3, 0), .025, "porcelain", 6)
    B(bm, (-1, -.03, .8), (1, .03, 1.0), "porcelain")
    for k in range(6): B(bm, (-.95 + k*.33, -.035, .8), (-.8 + k*.33, .035, 1.0), "storage_orange")
    bef = set(bm.verts); block_text(bm, "POLICE LINE", 0, .07, .01, -.036, 0, "black")
    bmesh.ops.transform(bm, matrix=Matrix.Translation((0, 0, .9)), verts=[v for v in bm.verts if v not in bef])
item("police_barricade", barricade, V)

report_and_export(ITEMS, OUT)
os.makedirs(f"{OUT}/props_tools", exist_ok=True)
for name, o in WORN:
    me = o.data; me.calc_loop_triangles(); print(f"{name:22s} tris={len(me.loop_triangles)}"); export(f"{OUT}/props_tools", name, [o])
print("skins", len(NAMES))
