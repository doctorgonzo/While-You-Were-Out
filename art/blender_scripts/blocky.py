"""Prototype: a blocky version of the burglar on the SAME rig and with the same 19 takes, coloured from a small
character palette (8 x 8 cells, 16 px). Every skin is just a different palette PNG with the same cell layout.
Run: python3 blocky.py <burglar.fbx> <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix
from PIL import Image
SRC, OUT = sys.argv[-2], sys.argv[-1]
os.makedirs(f"{OUT}/characters", exist_ok=True)

# ---------------- the character palette: fixed cell layout, any colours ----------------
CELLS = ["head", "face", "eyes", "mouth", "hair", "neck",                       # 0-5
         "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",              # 6-11
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat"]   # 12-19
SKINS = {
  "burglar": {"head": "1c1c22", "face": "d8a07c", "eyes": "1b1b24", "mouth": "1c1c22", "hair": "1c1c22", "neck": "1c1c22",
              "top": "2e3550", "top_trim": "262b42", "top_accent": "2e3550", "sleeve": "2e3550", "cuff": "262b42", "hand": "4a3226",
              "belt": "3a2a1c", "buckle": "9a9aa0", "pants": "3f5f8f", "pants_trim": "355280", "shoe": "e8e8e0", "sole": "7a7a7a",
              "badge": "2e3550", "hat": "1c1c22"},
  "police":  {"head": "d0a080", "face": "d0a080", "eyes": "1b1b24", "mouth": "8a4a40", "hair": "3a2a1a", "neck": "d0a080",
              "top": "2a3a6a", "top_trim": "1e2a50", "top_accent": "d8b440", "sleeve": "2a3a6a", "cuff": "2a3a6a", "hand": "d0a080",
              "belt": "141414", "buckle": "c0c0c8", "pants": "1e2a50", "pants_trim": "141c38", "shoe": "141414", "sole": "0a0a0a",
              "badge": "d8b440", "hat": "1e2a50"},
  "dad":     {"head": "e8c0a0", "face": "e8c0a0", "eyes": "1b1b24", "mouth": "9a5040", "hair": "6a4020", "neck": "e8c0a0",
              "top": "c8b070", "top_trim": "8a3030", "top_accent": "4a6a9a", "sleeve": "c8b070", "cuff": "8a3030", "hand": "e8c0a0",
              "belt": "5a3a20", "buckle": "c0a040", "pants": "6a6a58", "pants_trim": "5a5a4a", "shoe": "5a3a20", "sole": "2a1a10",
              "badge": "c8b070", "hat": "6a4020"},
}
def write_palette(name, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)                  # unused cells magenta, easy to spot
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(cols[c][k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(f"{OUT}/characters/character_{name}.png")
for n, c in SKINS.items(): write_palette(n, c)
def cell_uv(c):
    i = CELLS.index(c); r, q = divmod(i, 8)
    return ((q + .5)/8, 1 - (r + .5)/8)

# ---------------- take the rig, takes and tool empty from the current burglar ----------------
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
tool = bpy.data.objects.get("tool")
for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o, do_unlink=True)
for a in bpy.data.actions: a.name = a.name.split("|")[-1]
arm.animation_data.action = None
for p in arm.pose.bones: p.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
bone = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in arm.data.bones}

# ---------------- blocky body: boxes per bone, rigid weights ----------------
bm = bmesh.new(); uvl = bm.loops.layers.uv.new(); dl = bm.verts.layers.deform.new()
groups = {}
def gid(name):
    if name not in groups: groups[name] = len(groups)
    return groups[name]
def blk(lo, hi, bone_name, col, faces=None):
    """Axis-aligned box. faces: {'-y': cell, '+z': cell, ...} overrides per side."""
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    v = [bm.verts.new(p) for p in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1))]
    g = gid(bone_name)
    for vv in v: vv[dl][g] = 1.0
    sides = {"-z": (0, 3, 2, 1), "+z": (4, 5, 6, 7), "-y": (0, 1, 5, 4), "+y": (2, 3, 7, 6), "-x": (3, 0, 4, 7), "+x": (1, 2, 6, 5)}
    for k, idx in sides.items():
        f = bm.faces.new([v[i] for i in idx]); c = (faces or {}).get(k, col); uv = cell_uv(c)
        for l in f.loops: l[uvl].uv = uv
def along_x(b, x0, x1, hy, hz, col, name, faces=None):
    h = bone[b][0]; blk((min(x0, x1), h.y - hy, h.z - hz), (max(x0, x1), h.y + hy, h.z + hz), name, col, faces)

# torso and head (the burglar's broad chest on a lanky frame)
blk((-.17, -.12, .90), (.17, .12, 1.07), "Hips", "pants")
blk((-.172, -.122, 1.04), (.172, .122, 1.1), "Hips", "belt")
blk((-.035, -.126, 1.045), (.035, -.12, 1.095), "Hips", "buckle")
blk((-.165, -.12, 1.1), (.165, .12, 1.25), "Spine", "top", {"-y": "top"})
blk((-.205, -.135, 1.25), (.205, .135, 1.40), "Chest", "top")                  # big chest
blk((-.215, -.14, 1.40), (.215, .14, 1.52), "Chest", "top", {"+z": "top_trim"})
blk((-.06, -.141, 1.42), (-.02, -.139, 1.47), "Chest", "badge")                 # chest badge spot (police use it)
blk((-.165, -.125, 1.1), (.165, .125, 1.12), "Spine", "top_trim")               # hem
blk((-.055, -.055, 1.52), (.055, .055, 1.6), "Neck", "neck")
blk((-.105, -.115, 1.6), (.105, .105, 1.84), "Head", "head", {"+z": "hair"})
blk((-.106, -.116, 1.68), (.106, -.112, 1.75), "Head", "face")                  # eye band (skin on the burglar = the mask slot)
for s in (-1, 1): blk((s*.045 - .02, -.118, 1.70), (s*.045 + .02, -.115, 1.73), "Head", "eyes")
blk((-.03, -.117, 1.63), (.03, -.114, 1.645), "Head", "mouth")
blk((-.108, -.11, 1.80), (.108, .108, 1.845), "Head", "hair")                    # hair / mask top
# arms (T-pose along X)
for side, s in (("Right", -1), ("Left", 1)):
    sh = bone[f"{side}Shoulder"]; ua = bone[f"{side}UpperArm"]; la = bone[f"{side}LowerArm"]; hd = bone[f"{side}Hand"]
    along_x(f"{side}UpperArm", s*.16, ua[0].x, .075, .07, "top", f"{side}Shoulder")              # deltoid
    along_x(f"{side}UpperArm", ua[0].x, ua[1].x, .065, .065, "sleeve", f"{side}UpperArm")         # bodybuilder biceps
    along_x(f"{side}LowerArm", la[0].x, la[1].x - s*.03, .052, .052, "sleeve", f"{side}LowerArm")  # lanky forearm
    along_x(f"{side}LowerArm", la[1].x - s*.03, la[1].x, .056, .056, "cuff", f"{side}LowerArm")
    along_x(f"{side}Hand", hd[0].x, hd[0].x + s*.15, .045, .03, "hand", f"{side}Hand")
    h0 = hd[0]; blk((min(h0.x + s*.02, h0.x + s*.07), h0.y - .075, h0.z - .02), (max(h0.x + s*.02, h0.x + s*.07), h0.y - .04, h0.z + .015), f"{side}Hand", "hand")   # thumb
    # legs
    ul = bone[f"{side}UpperLeg"]; ll = bone[f"{side}LowerLeg"]; ft = bone[f"{side}Foot"]
    x = ul[0].x
    blk((x - .075, -.075, ll[0].z), (x + .075, .075, .93), f"{side}UpperLeg", "pants")
    blk((x - .065, -.065, .12), (x + .065, .065, ll[0].z), f"{side}LowerLeg", "pants")
    blk((x - .067, -.067, .1), (x + .067, .067, .16), f"{side}LowerLeg", "pants_trim")           # turn-ups
    blk((x - .06, -.20, .025), (x + .06, .06, .11), f"{side}Foot", "shoe")
    blk((x - .062, -.205, 0), (x + .062, .065, .025), f"{side}Foot", "sole")
    blk((x - .055, -.27, 0), (x + .055, -.2, .07), f"{side}Toes", "shoe", {"-z": "sole"})

me = bpy.data.meshes.new("burglar_blocky"); bm.to_mesh(me); bm.free()
mat = bpy.data.materials.new("character"); mat.use_nodes = True
tex = mat.node_tree.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(f"{OUT}/characters/character_burglar.png"); tex.interpolation = 'Closest'
mat.node_tree.links.new(tex.outputs[0], mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"]); me.materials.append(mat)
body = bpy.data.objects.new("burglar_blocky", me); bpy.context.collection.objects.link(body)
for name, i in sorted(groups.items(), key=lambda kv: kv[1]): body.vertex_groups.new(name=name)
body.parent = arm; mod = body.modifiers.new("Armature", "ARMATURE"); mod.object = arm
me.calc_loop_triangles(); print("tris", len(me.loop_triangles), "groups", list(groups))

from rig import export_rigged
export_rigged(f"{OUT}/characters/burglar_blocky.fbx", [arm, body] + ([tool] if tool else []), anim=True)
print("actions:", [a.name for a in bpy.data.actions])
