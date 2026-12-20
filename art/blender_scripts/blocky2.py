"""Blocky characters, final: replaces burglar.fbx, hands_fp.fbx, hand_right.fbx, hand_left.fbx, hands_carry.fbx and adds
character_female.fbx. All use one material, `character`, whose texture is a character palette (8 x 8 cells of 16 px,
fixed layout below). Every skin is just a palette PNG.
The male and female bodies share the burglar's skeleton exactly (same bones, same joint positions), so all 19 takes,
the `tool` empty and every fitted prop (tool_belt, back_strap, headlamp, gas mask) work on both.
Run: python3 blocky2.py <old characters dir> <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix
from PIL import Image
SRC, OUT = sys.argv[-2], sys.argv[-1]
D = f"{OUT}/characters"; SK = f"{D}/skins"; os.makedirs(SK, exist_ok=True)

CELLS = ["head", "face", "eyes", "mouth", "hair", "neck",
         "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat"]
def cell_uv(c):
    i = CELLS.index(c); r, q = divmod(i, 8); return ((q + .5)/8, 1 - (r + .5)/8)

# ======================================================== skins ========================================================
def skin(skin_c, hair, top, pants, shoe, *, head=None, face=None, eyes="1b1b24", mouth="8a4a40", trim=None, accent=None,
         sleeve=None, cuff=None, hand=None, belt="3a2a1c", buckle="a0a0a8", ptrim=None, sole="2a2a2a", badge=None, hat=None):
    dk = lambda h, f=.8: "".join(f"{int(int(h[i:i + 2], 16)*f):02x}" for i in (0, 2, 4))
    return {"head": head or skin_c, "face": face or skin_c, "eyes": eyes, "mouth": mouth, "hair": hair, "neck": skin_c if not head else head,
            "top": top, "top_trim": trim or dk(top), "top_accent": accent or top, "sleeve": sleeve or top, "cuff": cuff or trim or dk(top),
            "hand": hand or skin_c, "belt": belt, "buckle": buckle, "pants": pants, "pants_trim": ptrim or dk(pants, .85),
            "shoe": shoe, "sole": sole, "badge": badge or (trim or dk(top)), "hat": hat or hair}
S1, S2, S3, S4, S5 = "e8c0a0", "d0a080", "a87050", "6a4428", "f0d0b8"         # skin tones
MALE = {
  "burglar":        skin(S2, "1c1c22", "2e3550", "3f5f8f", "e8e8e0", head="1c1c22", mouth="1c1c22", hand="4a3226", sole="7a7a7a"),
  "burglar_red":    skin(S3, "2a1414", "6a1e22", "2a2a30", "1c1c1c", head="2a1414", mouth="2a1414", hand="1c1c1c"),
  "burglar_camo":   skin(S1, "3a4a2a", "4a5a32", "5a5040", "3a2a1a", head="3a4a2a", mouth="3a4a2a", trim="3a4628", hand="2a2a20"),
  "police":         skin(S2, "3a2a1a", "2a3a6a", "1e2a50", "141414", accent="d8b440", badge="d8b440", belt="141414", buckle="c0c0c8", hat="1e2a50"),
  "police_sergeant":skin(S4, "141414", "2a3a6a", "1e2a50", "141414", trim="d8b440", badge="d8b440", belt="141414", buckle="d8b440", hat="1e2a50"),
  "detective":      skin(S1, "8a8a86", "8a7a5a", "4a4a50", "3a2a1a", trim="6a5a40", accent="7a2a2a", badge="d8b440"),
  "dad":            skin(S1, "6a4020", "c8b070", "6a6a58", "5a3a20", trim="8a3030", accent="4a6a9a", buckle="c0a040"),
  "photo_dad_01":   skin(S1, "4a2c1a", "26334f", "3a3a44", "1c1c1c", trim="e8e8e8", accent="c43b3b"),       # family_photo_01
  "photo_dad_02":   skin(S3, "0a0a0c", "c0b48c", "4a4a40", "3a2a1a", trim="404c8c", accent="404c8c"),       # family_photo_02, matching sweater
  "photo_grandpa":  skin(S5, "e8e8e4", "664c38", "5a5040", "3a2a1a", trim="d8ccb4", eyes="2a2a2a"),      # family_photo_03, cardigan
  "photo_dad_05":   skin(S4, "0a0a0c", "1a1a1a", "2a2a30", "141414", trim="d8d8d8"),                       # family_photo_05
  "jogger":         skin(S2, "2a1a10", "e8e8e0", "1e2a50", "e8e8e0", trim="c43b3b", accent="c43b3b", belt="1e2a50"),
  "mailman":        skin(S3, "1c1c1c", "6a8ab0", "2a3a5a", "141414", trim="c43b3b", badge="c43b3b", hat="2a3a5a"),
  "pizza_guy":      skin(S1, "a04a1a", "c43b3b", "2a2a30", "e8e8e0", trim="e8e8e0", hat="c43b3b"),
  "construction":   skin(S2, "3a2a1a", "f08a1a", "4a5a7a", "6a4a2a", trim="e8e8a0", accent="e8e8a0", hat="f0c020", belt="5a3a20"),
  "punk":           skin(S5, "3ab83a", "1c1c1c", "3a3a44", "6a1414", trim="c0c0c8", accent="c43b3b", buckle="c0c0c8"),
  "preppy":         skin(S1, "c09040", "f0f0e8", "d8c8a0", "6a3a1a", trim="2a3a6a", accent="2a3a6a", sleeve="2a3a6a"),
  "retiree":        skin(S5, "d8d8d4", "e07a8a", "d8c8a0", "e8e8e0", trim="40a0a0", accent="f0c040"),     # loud shirt
  "nerd":           skin(S1, "3a2a1a", "8a6a9a", "5a5040", "3a3a3a", trim="e8e8e8", eyes="0a0a0a"),
  "gardener":       skin(S3, "5a3a1a", "5a7a3a", "6a5a40", "3a4a2a", trim="4a6a2a", hat="c8b070"),
}
FEMALE = {
  "burglar":        skin(S2, "1c1c22", "2e3550", "3f5f8f", "e8e8e0", head="1c1c22", mouth="1c1c22", hand="4a3226", sole="7a7a7a"),
  "burglar_purple": skin(S5, "2a1a3a", "3a2a5a", "2a2a30", "1c1c1c", head="2a1a3a", mouth="2a1a3a", hand="1c1c1c"),
  "burglar_grey":   skin(S4, "3a3a3e", "5a5a60", "2a2a30", "141414", head="3a3a3e", mouth="3a3a3e", hand="2a2a2a"),
  "police":         skin(S2, "4a2a1a", "2a3a6a", "1e2a50", "141414", accent="d8b440", badge="d8b440", belt="141414", buckle="c0c0c8", mouth="a04050", hat="1e2a50"),
  "police_sergeant":skin(S3, "141414", "2a3a6a", "1e2a50", "141414", trim="d8b440", badge="d8b440", belt="141414", buckle="d8b440", mouth="8a3a40", hat="1e2a50"),
  "detective":      skin(S1, "a04a1a", "6a2a2a", "2a2a30", "1c1c1c", trim="d8c8a0", badge="d8b440", mouth="a03040"),
  "mom":            skin(S1, "c8a050", "c43b6a", "4a5a7a", "e8e8e0", trim="e8e8e8", mouth="b04050"),
  "photo_mom_01":   skin(S1, "d8b850", "8c1a4c", "3a3a44", "1c1c1c", mouth="b04050"),                       # family_photo_01, big blonde hair
  "photo_mom_02":   skin(S3, "0a0a0c", "c0b48c", "4a4a40", "3a2a1a", trim="404c8c", accent="404c8c", mouth="8a3a40"),   # family_photo_02
  "photo_grandma":  skin(S5, "a8a8ac", "8c98c0", "6a6a70", "3a2a1a", trim="e8e8e8", eyes="2a2a2a", mouth="b06070"),     # family_photo_03
  "photo_mom_05":   skin(S4, "0a0a0c", "d84070", "2a2a30", "1c1c1c", mouth="8a2a40"),                       # family_photo_05
  "jogger":         skin(S2, "5a3a1a", "f06aa0", "1e1e24", "e8e8e0", trim="e8e8e8", accent="e8e8e8", belt="1e1e24", mouth="b04050"),
  "mail_carrier":   skin(S3, "1c1c1c", "6a8ab0", "2a3a5a", "141414", trim="c43b3b", badge="c43b3b", hat="2a3a5a"),
  "nurse":          skin(S1, "6a4020", "7ac0b0", "7ac0b0", "e8e8e0", trim="5aa090", mouth="b04050"),
  "punk":           skin(S5, "e04aa0", "1c1c1c", "3a3a44", "1c1c1c", trim="c0c0c8", accent="e04aa0", buckle="c0c0c8", mouth="3a1a3a"),
  "aerobics":       skin(S2, "e0a040", "2ad0c0", "e04aa0", "e8e8e0", trim="f0e040", accent="f0e040", belt="f0e040", mouth="c04060"),
  "business":       skin(S1, "3a2a1a", "4a4a5a", "4a4a5a", "1c1c1c", trim="e8e8e8", accent="e8e8e8", mouth="a03040"),
  "retiree":        skin(S5, "e8e8e4", "a0c0e0", "d8c8a0", "e8e8e0", trim="e8e8e8", accent="e07a8a", mouth="c07080"),
  "gardener":       skin(S3, "5a3a1a", "c8a0c0", "5a6a8a", "3a4a2a", trim="4a6a2a", hat="c8b070", mouth="8a3a40"),
  "teen":           skin(S2, "2a1a10", "f0f080", "3a5a8a", "e8e8e0", trim="c43b3b", accent="2a80c0", mouth="b04050"),
}
def write_palette(path, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(cols[c][k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(path)
for g, table in (("male", MALE), ("female", FEMALE)):
    for n, c in table.items(): write_palette(f"{SK}/{g}_{n}.png", c)
# a labelled template showing which cell is which, for anyone making new skins
tpl = Image.new("RGB", (1024, 1024), (40, 40, 44))
from PIL import ImageDraw, ImageFont
dr = ImageDraw.Draw(tpl); ft = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 15)
for i in range(64):
    r, q = divmod(i, 8); x, y = q*128, r*128
    if i < len(CELLS):
        col = tuple(int(MALE["dad"][CELLS[i]][k:k + 2], 16) for k in (0, 2, 4))
        dr.rectangle((x + 2, y + 2, x + 125, y + 125), fill=col)
        lum = sum(col)/3; dr.text((x + 8, y + 52), f"{i}\n{CELLS[i]}", fill=(0, 0, 0) if lum > 120 else (255, 255, 255), font=ft)
    else:
        dr.rectangle((x + 2, y + 2, x + 125, y + 125), outline=(90, 90, 96)); dr.text((x + 8, y + 52), f"{i}\nfree", fill=(120, 120, 128), font=ft)
tpl.save(f"{SK}/skin_template_labelled.png")

# ======================================================== mesh helpers ========================================================
def new_mat():
    m = bpy.data.materials.get("character")
    if m: return m
    m = bpy.data.materials.new("character"); m.use_nodes = True
    t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(f"{SK}/male_burglar.png"); t.interpolation = 'Closest'
    m.node_tree.links.new(t.outputs[0], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"]); return m
class Builder:
    def __init__(s):
        s.bm = bmesh.new(); s.uv = s.bm.loops.layers.uv.new(); s.dl = s.bm.verts.layers.deform.new(); s.groups = {}
    def gid(s, name):
        if name not in s.groups: s.groups[name] = len(s.groups)
        return s.groups[name]
    def box(s, lo, hi, bone, col, faces=None, M=None):
        (x0, y0, z0), (x1, y1, z1) = lo, hi
        M = M or Matrix.Identity(4)
        v = [s.bm.verts.new(M @ Vector(p)) for p in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1))]
        if bone:
            g = s.gid(bone)
            for vv in v: vv[s.dl][g] = 1.0
        sides = {"-z": (0, 3, 2, 1), "+z": (4, 5, 6, 7), "-y": (0, 1, 5, 4), "+y": (2, 3, 7, 6), "-x": (3, 0, 4, 7), "+x": (1, 2, 6, 5)}
        fs = []
        for k, idx in sides.items():
            f = s.bm.faces.new([v[i] for i in idx]); c = (faces or {}).get(k, col); uv = cell_uv(c)
            for l in f.loops: l[s.uv].uv = uv
            fs.append(f)
        return v
    def seg(s, a, b, wx, wz, bone, col):
        """Square-section box from a to b (a block 'bone'), sized wx by wz across."""
        a, b = Vector(a), Vector(b); d = b - a; L = d.length
        z = d.normalized(); ref = Vector((0, 0, 1)) if abs(z.z) < .9 else Vector((1, 0, 0))
        x = ref.cross(z).normalized(); y = z.cross(x)
        M = Matrix((x, y, z)).transposed().to_4x4(); M.translation = a
        return s.box((-wx/2, -wz/2, 0), (wx/2, wz/2, L), bone, col, M=M)
    def finish(s, name, parent=None):
        me = bpy.data.meshes.new(name); s.bm.normal_update(); s.bm.to_mesh(me); s.bm.free()
        me.materials.append(new_mat())
        o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
        for gname, i in sorted(s.groups.items(), key=lambda kv: kv[1]): o.vertex_groups.new(name=gname)
        if parent:
            o.parent = parent; md = o.modifiers.new("Armature", "ARMATURE"); md.object = parent
        me.calc_loop_triangles(); print(f"{name}: {len(me.loop_triangles)} tris")
        return o

# ======================================================== bodies ========================================================
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f"{SRC}/burglar.fbx")
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); tool = bpy.data.objects.get("tool")
for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o, do_unlink=True)
for a in bpy.data.actions: a.name = a.name.split("|")[-1]
arm.animation_data.action = None
for p in arm.pose.bones: p.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
BONE = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in arm.data.bones}

def body(female):
    B = Builder(); bx = B.box
    if female:
        ch_w, ch_d, sp_w, hip_w, ua, la_, sh_w, head_s = .17, .125, .14, .17, .05, .043, .065, .97
    else:
        ch_w, ch_d, sp_w, hip_w, ua, la_, sh_w, head_s = .205, .135, .165, .17, .065, .052, .075, 1.0
    # pelvis/belt stay the same size on both, so tool_belt fits
    bx((-hip_w, -.12, .90), (hip_w, .12, 1.07), "Hips", "pants")
    bx((-hip_w - .002, -.122, 1.04), (hip_w + .002, .122, 1.1), "Hips", "belt")
    bx((-.035, -.126, 1.045), (.035, -.12, 1.095), "Hips", "buckle")
    bx((-sp_w, -.115, 1.1), (sp_w, .115, 1.25), "Spine", "top")
    bx((-sp_w, -.12, 1.1), (sp_w, .12, 1.12), "Spine", "top_trim")
    bx((-ch_w, -ch_d, 1.25), (ch_w, ch_d, 1.40), "Chest", "top")
    bx((-ch_w - .01, -ch_d - .005, 1.40), (ch_w + .01, ch_d + .005, 1.52), "Chest", "top", {"+z": "top_trim"})
    if female: bx((-.13, -ch_d - .04, 1.3), (.13, -ch_d + .01, 1.42), "Chest", "top")         # bust block
    bx((-.06, -ch_d - (.045 if female else .006) - .001, 1.43), (-.02, -ch_d - (.045 if female else .006) + .001, 1.48), "Chest", "badge")
    bx((-.075, -ch_d - .006, 1.36) if not female else (.03, -ch_d - .046, 1.33), (.075, -ch_d - .004, 1.39) if not female else (.1, -ch_d - .044, 1.36), "Chest", "top_accent")   # chest stripe / pocket
    bx((-.05, -.05, 1.52), (.05, .05, 1.6), "Neck", "neck")
    hw, hd = .105*head_s, .11*head_s
    bx((-hw, -hd - .005, 1.6), (hw, hd - .005, 1.6 + .24*head_s), "Head", "head", {"+z": "hair"})
    zt = 1.6 + .24*head_s
    bx((-hw - .001, -hd - .006, 1.68), (hw + .001, -hd - .002, 1.75), "Head", "face")
    for s in (-1, 1): bx((s*.045 - .02, -hd - .008, 1.70), (s*.045 + .02, -hd - .005, 1.73), "Head", "eyes")
    bx((-.03, -hd - .007, 1.63), (.03, -hd - .004, 1.645), "Head", "mouth")
    bx((-hw - .003, -hd - .008, zt - .045), (hw + .003, hd + .003, zt + .005), "Head", "hair")    # hair cap, over the front edge
    bx((-hw - .003, -hd - .008, zt - .07), (hw*.2, -hd - .002, zt - .04), "Head", "hair")          # side-parted fringe
    for s in (-1, 1): bx((min(s*hw, s*(hw + .006)), -hd*.6, 1.70), (max(s*hw, s*(hw + .006)), hd, zt - .04), "Head", "hair")   # sideburns
    if female:                                                                                      # sides and a ponytail, all below the headlamp strap height
        for s in (-1, 1): bx((s*hw - .012 if s < 0 else hw - .006, -hd * .4, 1.62), (s*hw + .006 if s < 0 else hw + .012, hd + .004, zt), "Head", "hair") if False else \
            bx((min(s*(hw - .006), s*(hw + .016)), -hd - .006, 1.6), (max(s*(hw - .006), s*(hw + .016)), hd, zt - .01), "Head", "hair")   # hair down both sides to the jaw
        bx((-hw, hd - .01, 1.62), (hw, hd + .018, zt - .01), "Head", "hair")                       # back of the hair
        bx((-.035, hd + .01, 1.50), (.035, hd + .06, 1.70), "Head", "hair")                         # ponytail
        bx((-.04, hd + .008, 1.66), (.04, hd + .03, 1.70), "Head", "top_accent")                   # hair band
    for side, s in (("Right", -1), ("Left", 1)):
        ua_b, la_b, hd_b = BONE[f"{side}UpperArm"], BONE[f"{side}LowerArm"], BONE[f"{side}Hand"]
        z = ua_b[0].z
        bx((min(s*.15, ua_b[0].x), -sh_w, z - sh_w), (max(s*.15, ua_b[0].x), sh_w, z + sh_w), f"{side}Shoulder", "top")
        bx((min(ua_b[0].x, ua_b[1].x), -ua, z - ua), (max(ua_b[0].x, ua_b[1].x), ua, z + ua), f"{side}UpperArm", "sleeve")
        x0, x1 = la_b[0].x, la_b[1].x - s*.03
        bx((min(x0, x1), -la_, z - la_), (max(x0, x1), la_, z + la_), f"{side}LowerArm", "sleeve")
        bx((min(x1, la_b[1].x), -la_ - .004, z - la_ - .004), (max(x1, la_b[1].x), la_ + .004, z + la_ + .004), f"{side}LowerArm", "cuff")
        h0 = hd_b[0]; hl = .14 if female else .15
        bx((min(h0.x, h0.x + s*hl), -.042, z - .028), (max(h0.x, h0.x + s*hl), .042, z + .028), f"{side}Hand", "hand")
        bx((min(h0.x + s*.02, h0.x + s*.07), h0.y - .072, z - .02), (max(h0.x + s*.02, h0.x + s*.07), h0.y - .04, z + .015), f"{side}Hand", "hand")
        ul, ll = BONE[f"{side}UpperLeg"], BONE[f"{side}LowerLeg"]; x = ul[0].x
        th = .072 if female else .075; sn = .058 if female else .065
        bx((x - th, -th, ll[0].z), (x + th, th, .93), f"{side}UpperLeg", "pants")
        bx((x - sn, -sn, .12), (x + sn, sn, ll[0].z), f"{side}LowerLeg", "pants")
        bx((x - sn - .002, -sn - .002, .1), (x + sn + .002, sn + .002, .16), f"{side}LowerLeg", "pants_trim")
        fw = .055 if female else .06
        bx((x - fw, -.20, .025), (x + fw, .06, .11), f"{side}Foot", "shoe")
        bx((x - fw - .002, -.205, 0), (x + fw + .002, .065, .025), f"{side}Foot", "sole")
        bx((x - fw + .005, -.265 if female else -.27, 0), (x + fw - .005, -.2, .065), f"{side}Toes", "shoe", {"-z": "sole"})
    return B.finish("character_female" if female else "burglar", arm)

from rig import export_rigged
male = body(False)
export_rigged(f"{D}/burglar.fbx", [arm, male] + ([tool] if tool else []), anim=True)
bpy.data.objects.remove(male, do_unlink=True)
fem = body(True)
export_rigged(f"{D}/character_female.fbx", [arm, fem] + ([tool] if tool else []), anim=True)
print("takes:", sorted(a.name for a in bpy.data.actions))

# ======================================================== first-person hands ========================================================
src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "characters.py")).read()
gc = [l for l in src.splitlines() if l.startswith("GRIP_C")][0]
exec(gc); exec(src[src.index("def hand_nodes"):src.index("def hand_color")])
def label(lab_a, lab_b):
    if "sleeve" in (lab_a, lab_b) and "cuff" not in (lab_a, lab_b): return "sleeve"
    if "cuff" in (lab_a, lab_b): return "cuff"
    return "hand"
def block_hand(B, nodes, edges, bone_of=None):
    for a, b in edges:
        (ca, ra, la), (cb, rb, lb) = nodes[a], nodes[b]
        col = label(la, lb)
        w = max(ra[0], rb[0])*2*(1.0 if col == "hand" else .95); h = max(ra[1], rb[1])*2
        if col == "hand" and (Vector(cb) - Vector(ca)).length < .006: continue
        bone = bone_of(a, b) if bone_of else None
        pa, pb = Vector(ca), Vector(cb)
        ext = (pb - pa).normalized()*min(.006, w*.25)                    # overlap the joints a little: no gaps
        B.seg(pa - ext, pb + ext, w, h, bone, col)

# hands_fp: same placement as before, boxes rigidly weighted to the nearest finger bone of the old rig
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f"{SRC}/hands_fp.fbx")
harm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o, do_unlink=True)
bpy.context.view_layer.update()
hb = [(b.name, b.head_local.copy(), b.tail_local.copy()) for b in harm.data.bones if b.name != "Root"]
def nearest_bone(p):
    best = None
    for n, h, t in hb:
        d = t - h; u = max(0, min(1, (p - h).dot(d)/max(d.length_squared, 1e-9))); dist = (h + d*u - p).length
        if best is None or dist < best[0]: best = (dist, n)
    return best[1]
B = Builder()
for side in (1, -1):
    n, e = hand_nodes(side)
    place = (Matrix.Translation((side*.19, -.04, -.36)) @ Matrix.Rotation(math.radians(side*8), 4, 'Z') @ Matrix.Rotation(math.radians(-26), 4, 'X'))
    nn = [(tuple(place @ c), r, l) for c, r, l in n]
    block_hand(B, nn, e, bone_of=lambda a, b, nn=nn: nearest_bone((Vector(nn[a][0]) + Vector(nn[b][0]))/2))
hands = B.finish("hands_fp", harm)
export_rigged(f"{D}/hands_fp.fbx", [harm, hands])

# static held-hand models, same frames as before
from wywo import export
def static_hand(name, parts):
    B = Builder()
    for side, grip, m in parts:
        n, e = hand_nodes(side, grip); nn = [(tuple(m @ c), r, l) for c, r, l in n]; block_hand(B, nn, e)
    return B.finish(name)
to_grip = lambda side: Matrix.Rotation(math.radians(90 if side > 0 else -90), 4, 'Y') @ Matrix.Translation(-GRIP_C)
contact = Vector((0, -.30, -.018)); carry = []
for side in (1, -1):
    rot = Matrix.Rotation(math.radians(90*side), 4, 'Y'); c = rot @ contact
    carry.append((side, False, Matrix.Translation(Vector((side*.30, 0, 0)) - c) @ rot))
for name, parts in (("hand_right", [(-1, True, to_grip(-1))]), ("hand_left", [(1, False, to_grip(1))]), ("hands_carry", carry)):
    o = static_hand(name, parts); export(D, name, [o])
