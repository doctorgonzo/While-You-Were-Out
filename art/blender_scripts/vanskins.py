"""Robbery van skins. Rebuilds the van from outside.py, moves its paint onto a new material `van_skin` with a
1024x1024 livery atlas, exports van.fbx, and paints 10 livery PNGs.
Atlas: rows 0-384 = +X side (the van's left, front at the image's left), rows 384-768 = -X side (front at the
image's right), rows 768-1024: x 256-1024 = rear doors, x 0-256 = plain colour for the nose and roof.
Run: python3 vanskins.py <out_dir>"""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
src = open(f"{HERE}/outside.py").read()
exec(src[:src.index("# ================================ export")])
import bpy, bmesh, numpy as np
from mathutils import Vector

# ---------------- remap the van's paint to van_skin ----------------
SK = bpy.data.materials.new("van_skin"); SK.use_nodes = True
tex = SK.node_tree.nodes.new("ShaderNodeTexImage")
SK.node_tree.links.new(tex.outputs[0], SK.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
PAINT = [suv(n) for n in ("van_paint", "door", "door_dark")]
def is_paint(uv): return any(abs(uv[0] - p[0]) < 1e-4 and abs(uv[1] - p[1]) < 1e-4 for p in PAINT)
def remap(o, offset=Vector((0, 0, 0))):
    me = o.data; me.materials.append(SK); slot = len(me.materials) - 1
    bm = bmesh.new(); bm.from_mesh(me); uv = bm.loops.layers.uv.active; n = 0
    for f in bm.faces:
        if not is_paint(f.loops[0][uv].uv): continue
        f.material_index = slot; nx, ny, nz = f.normal; n += 1
        for l in f.loops:
            x, y, z = l.vert.co + offset
            if nx > .7:    u, v = (y + 2)/4, .625 + .375*z/2.2
            elif nx < -.7: u, v = (2 - y)/4, .25 + .375*z/2.2
            elif ny > .7 and o.name != "van":  u, v = .25 + .75*(.9 - x)/1.8, .25*(z - .45)/1.6 * .98 + .002
            else:          u, v = .12, .12
            l[uv].uv = (min(max(u, 0), 1), min(max(v, 0), 1))
    bm.to_mesh(me); bm.free(); return n
print("van faces", remap(v))
for c in v.children:
    if c.name.startswith("van_door"): print(c.name, remap(c, Vector((c.location.x, 0, c.location.z))))
bpy.context.view_layer.update()
d = f"{OUT}/props_outside"; os.makedirs(d, exist_ok=True)
objs = [v] + list(v.children); print("van tris", sum(tris(o) for o in objs)); export(d, "van", objs)

# ---------------- liveries ----------------
import cairocffi as cairo
from PIL import Image, ImageDraw, ImageFont
F = "/usr/share/fonts/truetype/google-fonts/ofl/"
FONTS = {"block": F + "archivoblack/ArchivoBlack-Regular.ttf", "tall": F + "anton/Anton-Regular.ttf",
         "slab": F + "bitter/Bitter[wght].ttf", "casual": F + "comicrelief/ComicRelief-Bold.ttf"}
for k, p in list(FONTS.items()):
    if not os.path.exists(p):
        import glob; FONTS[k] = (glob.glob(os.path.dirname(p) + "/*.ttf") or [FONTS["block"]])[0]
def hexc(h): return tuple(int(h[i:i + 2], 16)/255 for i in (0, 2, 4))
SIDE_H = 384
def zrow(z, top): return top + (2.2 - z)/2.2*SIDE_H
class Side:
    """Draw in van units: f = metres back from the front bumper (0..4), z = metres up. Text is never mirrored."""
    def __init__(s, c, top, mirror): s.c, s.top, s.m = c, top, mirror
    def x(s, f): return (4 - f)*256 if s.m else f*256
    def rect(s, f0, f1, z0, z1, col):
        a, b = sorted((s.x(f0), s.x(f1))); s.c.set_source_rgb(*hexc(col)); s.c.rectangle(a, zrow(z1, s.top), b - a, zrow(z0, s.top) - zrow(z1, s.top)); s.c.fill()
    def poly(s, pts, col):
        s.c.set_source_rgb(*hexc(col)); s.c.move_to(s.x(pts[0][0]), zrow(pts[0][1], s.top))
        for f, z in pts[1:]: s.c.line_to(s.x(f), zrow(z, s.top))
        s.c.close_path(); s.c.fill()
    def circle(s, f, z, r, col):
        s.c.set_source_rgb(*hexc(col)); s.c.arc(s.x(f), zrow(z, s.top), r*256, 0, 2*math.pi); s.c.fill()
TEXTS = []   # (side top, mirror, f centre, z centre, text, font, max width m, height m, colour, outline)
def text(S, f, z, t, font, w, h, col, outline=None):
    if z < 1.15: f, w = 2.0, min(w, 1.6)          # low slogans sit between the wheel wells
    elif f >= 2.8: f, w = 2.88, min(w, 1.3)       # clear of the emblem and the tail lights
    TEXTS.append((S.top, S.m, f, z, t, font, w, h, col, outline))

def livery(name, body, paint):
    s = cairo.ImageSurface(cairo.FORMAT_RGB24, 1024, 1024); c = cairo.Context(s)
    c.set_source_rgb(*hexc(body)); c.paint(); TEXTS.clear()
    for top, m in ((0, False), (384, True)): paint(Side(c, top, m))
    # rear doors: reuse the side painter's colours by painting a band at the same heights
    rear = Side(c, 0, False); rear_rows = (768, 1024)
    c.save(); c.rectangle(256, 768, 768, 256); c.clip()
    c.translate(256, 768); c.scale(768/1024, 256/SIDE_H*(SIDE_H/2.2*1.6/256)); c.restore()
    s.write_to_png("/tmp/_liv.png")
    im = Image.open("/tmp/_liv.png").convert("RGB")
    # rear doors: copy the side's stripe band (cargo part) so stripes wrap round the back
    band = im.crop((int(2.0*256), 0, int(3.9*256), SIDE_H)).resize((768, int(SIDE_H/2.2*1.6)))
    zoff = int((2.2 - 2.05)/2.2*SIDE_H)
    im.paste(band.crop((0, zoff, 768, zoff + 256)), (256, 768))
    dr = ImageDraw.Draw(im)
    for top, m, f, z, t, font, w, h, col, outline in TEXTS:
        size = int(h*SIDE_H/2.2*1.35)
        while True:
            fn = ImageFont.truetype(FONTS[font], size); bb = dr.textbbox((0, 0), t, font=fn)
            if bb[2] - bb[0] <= w*256 or size < 8: break
            size -= 2
        x = ((4 - f) if m else f)*256 - (bb[2] - bb[0])/2 - bb[0]; y = zrow(z, top) - (bb[3] - bb[1])/2 - bb[1]
        if outline: dr.text((x, y), t, font=fn, fill=outline, stroke_width=max(2, size//14), stroke_fill=outline)
        dr.text((x, y), t, font=fn, fill="#" + col)
    os.makedirs(f"{OUT}/props_outside/van_skins", exist_ok=True)
    im.save(f"{OUT}/props_outside/van_skins/van_skin_{name}.png")

CARGO = (1.6, 3.9)   # cargo panel, front to back
# ---- knock-offs of the five utility companies ----
def lanturn(S):
    S.rect(0, 4, .9, 1.12, "1a1a1a"); S.rect(0, 4, .86, .9, "f0d020")
    S.poly([(2.0, 1.9), (1.78, 1.5), (1.9, 1.5), (1.8, 1.2), (2.05, 1.62), (1.93, 1.62), (2.05, 1.9)], "1a1a1a")   # wonky bolt
    text(S, 2.95, 1.78, "LANTURN", "block", 1.75, .28, "1a1a1a"); text(S, 2.95, 1.43, "ELECTRICAL-ISH", "block", 1.75, .16, "1a1a1a")
    text(S, 2.75, 1.25, "we probably know what we're doing", "casual", 2.0, .09, "1a1a1a")
def partyline(S):
    S.rect(0, 4, .95, 1.05, "2a4a9a"); S.rect(0, 4, .88, .92, "2a4a9a")
    for k, r in enumerate((.34, .25, .16)): S.circle(1.98, 1.55, r, "2a4a9a" if k % 2 == 0 else "e8e8e8")
    S.circle(1.98, 1.55, .07, "2a4a9a")
    text(S, 3.0, 1.8, "PARTY LION", "block", 1.7, .24, "2a4a9a"); text(S, 3.0, 1.5, "TELEFONE CO.", "block", 1.7, .16, "2a4a9a")
    text(S, 3.0, 1.27, "Is this thing on?", "casual", 1.6, .1, "2a4a9a")
def undertone(S):
    S.rect(0, 4, .45, 1.08, "1a5a2a"); S.rect(0, 4, 1.08, 1.13, "e8e8e8")
    S.poly([(1.95, 1.95), (2.15, 1.55), (2.12, 1.4), (1.95, 1.3), (1.78, 1.4), (1.75, 1.55)], "1a5a2a")
    text(S, 3.0, 1.8, "UNDERTONE", "block", 1.7, .24, "1a5a2a"); text(S, 3.0, 1.5, "SEWER & SMELL", "block", 1.7, .15, "1a5a2a")
    text(S, 2.6, .78, "Your #2 is our #1", "casual", 1.8, .14, "e8e8e8")
def kettel(S):
    S.rect(0, 4, .9, 1.15, "f06a10"); S.rect(0, 4, 1.15, 1.19, "1a1a1a")
    S.rect(1.75, 2.15, 1.35, 1.6, "f06a10"); S.circle(1.95, 1.6, .17, "f06a10"); S.rect(2.15, 2.3, 1.48, 1.54, "f06a10")
    S.poly([(1.88, 1.3), (1.95, 1.16), (2.02, 1.3)], "3a6ac8") if False else None
    text(S, 3.0, 1.8, "KETTEL", "block", 1.6, .3, "1a1a1a"); text(S, 3.0, 1.45, "GAS & STUFF", "block", 1.6, .15, "f06a10")
    text(S, 2.6, 1.02, "SMELL GAS? SO DO WE.", "block", 2.2, .12, "ffffff")
def statik(S):
    S.rect(0, 4, .45, .8, "1a5a5a"); S.rect(0, 4, .8, .86, "e04aa0")
    S.rect(1.7, 2.2, 1.35, 1.8, "1a5a5a"); S.rect(1.76, 2.14, 1.41, 1.74, "c8c8c8")
    for k in range(7): S.rect(1.78 + k*.05, 2.14, 1.43 + (k % 3)*.1, 1.47 + (k % 3)*.1, "1a5a5a") if False else S.rect(1.78 + k*.05, 1.81 + k*.05, 1.43 + (k*37 % 5)*.05, 1.5 + (k*37 % 5)*.05, "e04aa0")
    text(S, 3.05, 1.8, "STATIK", "block", 1.6, .3, "1a5a5a"); text(S, 3.05, 1.46, "KABLE & SATELITE", "block", 1.6, .13, "e04aa0")
    text(S, 3.05, 1.25, "ALL 39 CHANNELS!", "casual", 1.5, .1, "1a5a5a")
# ---- era vans ----
def bugs(S):
    S.rect(0, 4, .45, 1.0, "c83020"); S.rect(0, 4, 1.0, 1.05, "1a1a1a")
    S.circle(2.0, 1.6, .26, "1a1a1a"); S.circle(2.0, 1.6, .2, "f0f0e8")
    S.circle(2.0, 1.6, .09, "6a3a1a"); S.circle(2.0, 1.72, .05, "6a3a1a")
    for k in (-1, 1): S.rect(1.86, 2.14, 1.6 + k*.05, 1.62 + k*.05, "6a3a1a")
    S.poly([(1.82, 1.76), (2.18, 1.44), (2.21, 1.47), (1.85, 1.79)], "c83020")                 # the slash
    text(S, 3.05, 1.8, "BUG-B-GONE", "block", 1.65, .24, "c83020"); text(S, 3.05, 1.5, "EXTERMINATORS", "block", 1.65, .14, "1a1a1a")
    text(S, 2.6, .72, "WE KILL 'EM DEAD", "block", 2.2, .14, "f0f0e8")
def carpet(S):
    for k, col in enumerate(("6a3a1a", "c86a1a", "e8a030", "f0d070")):                       # 70s stripes sweeping up the back
        S.poly([(0, .9 + k*.1), (2.4, .9 + k*.1), (3.3, 1.5 + k*.1), (4, 1.5 + k*.1), (4, 1.6 + k*.1), (3.25, 1.6 + k*.1), (2.35, 1.0 + k*.1), (0, 1.0 + k*.1)], col)
    text(S, 2.3, 1.82, "Golden Fleece", "slab", 1.9, .22, "6a3a1a"); text(S, 2.0, 1.53, "CARPET & RUG CLEANING", "block", 1.5, .1, "6a3a1a")
    text(S, 2.5, .65, "Steam Clean Your Scene!", "casual", 1.7, .13, "6a3a1a")
def plumbing(S):
    S.rect(0, 4, 1.0, 1.06, "2a4a9a")
    S.rect(1.7, 1.78, 1.3, 1.85, "8a8a90"); S.rect(1.7, 2.2, 1.77, 1.85, "8a8a90"); S.rect(2.12, 2.2, 1.6, 1.85, "8a8a90")
    S.circle(2.16, 1.55, .04, "4a8ae0")
    text(S, 3.1, 1.78, "DAVE & SON", "tall", 1.5, .27, "2a4a9a"); text(S, 3.1, 1.46, "PLUMBING · HEATING", "block", 1.5, .11, "2a4a9a")
    text(S, 3.1, 1.26, "Since 1961 · No Job Too Small", "slab", 1.5, .09, "1a1a1a")
    text(S, 2.6, .75, "KL5-0142", "block", 1.2, .14, "2a4a9a")
def tvrepair(S):
    S.rect(0, 4, .45, .75, "1a1a1a")
    for k, col in enumerate(("e04040", "f0a020", "40b040", "4080e0")): S.rect(0, 4, .75 + k*.05, .8 + k*.05, col)
    S.rect(1.68, 2.22, 1.3, 1.82, "1a1a1a"); S.rect(1.74, 2.16, 1.36, 1.76, "6ac0e0"); S.rect(1.9, 2.0, 1.22, 1.3, "1a1a1a")
    text(S, 1.95, 1.56, "OK!", "block", .35, .14, "1a1a1a")
    text(S, 3.05, 1.8, "MR. FIX-IT", "block", 1.65, .25, "1a1a1a"); text(S, 3.05, 1.5, "TV · VCR · STEREO", "block", 1.65, .13, "e04040")
    text(S, 3.05, 1.26, "Betamax spoken here", "casual", 1.5, .1, "1a1a1a")
def sunset(S):
    for k, col in enumerate(("2a1a4a", "6a2a6a", "c03a6a", "f06a3a", "f0a030")):                   # airbrushed sunset mural
        S.rect(1.5, 3.95, 2.05 - k*.17, 2.22 - k*.17, col)
    S.circle(2.7, 1.25, .38, "f8e060")
    S.rect(1.5, 3.95, .45, 1.2, "2a1a2a")
    for k in range(9): S.poly([(1.6 + k*.27, 1.2), (1.73 + k*.27, 1.2 + .18 + (k % 3)*.1), (1.86 + k*.27, 1.2)], "2a1a2a")   # mountains
    S.poly([(3.4, 1.2), (3.45, 1.95), (3.5, 1.2)], "2a1a2a"); S.poly([(3.22, 1.75), (3.45, 1.95), (3.68, 1.75), (3.45, 1.85)], "2a1a2a")   # palm
    S.rect(0, 1.5, .9, 1.0, "f06a3a"); S.rect(0, 1.5, 1.0, 1.06, "f0a030")
    text(S, 2.4, .8, "Midnight Rider", "slab", 1.6, .2, "f8e060")
LIVERIES = [("lanturn", "f8f0e0", lanturn), ("party_lion", "e8e8e8", partyline), ("undertone", "e8e4d0", undertone),
            ("kettel", "f0ece0", kettel), ("statik", "e0e8e8", statik), ("bug_b_gone", "f0f0e8", bugs),
            ("golden_fleece", "f0e0b8", carpet), ("dave_and_son", "f4f4f0", plumbing), ("mr_fix_it", "e8e0c8", tvrepair),
            ("midnight_rider", "1a1a2a", sunset)]
for n, b, p in LIVERIES: livery(n, b, p)
print("skins", [n for n, _, _ in LIVERIES])
