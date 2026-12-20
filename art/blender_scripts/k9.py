"""Blocky dogs: three breeds on one dog skeleton (same bone names, scaled per breed), material `character`
with dog palettes (same 8x8 cell layout as people; cell names are reused, see DOGCELLS below).
Breeds: k9_shepherd (police, vest + collar), dog_lab (friendly), dog_terrier (small, friendly).
Takes: idle, walk, run, sit, bark, bite, lie_down, sniff.
Run: python3 k9.py <out_dir>"""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
import bpy, bmesh, numpy as np
from mathutils import Vector, Matrix, Quaternion, Euler
from PIL import Image
from rig import build_armature, export_rigged
D = f"{OUT}/characters"; SK = f"{D}/skins"; os.makedirs(SK, exist_ok=True)
CELLS = ["head", "face", "eyes", "mouth", "hair", "neck", "top", "top_trim", "top_accent", "sleeve", "cuff", "hand",
         "belt", "buckle", "pants", "pants_trim", "shoe", "sole", "badge", "hat", "eye_white", "brow", "ear", "vest", "vest_stripe"]
# dog meaning of each cell: head=head fur, face=muzzle, eyes, mouth=nose, ear=ears, neck=neck fur, top=back/saddle,
# top_trim=belly/chest, sleeve=upper legs, cuff=lower legs, shoe=paws, hair=tail, belt=collar, buckle=tag,
# vest/vest_stripe/badge = police vest, its stripe and its K9 patch, hat=tongue
def cell_uv(c): i = CELLS.index(c); r, q = divmod(i, 8); return ((q + .5)/8, 1 - (r + .5)/8)
def write_palette(path, cols):
    a = np.zeros((128, 128, 3), np.uint8); a[:] = (255, 0, 255)
    for i, c in enumerate(CELLS):
        r, q = divmod(i, 8); h = cols.get(c, "ff00ff"); a[r*16:(r + 1)*16, q*16:(q + 1)*16] = [int(h[k:k + 2], 16) for k in (0, 2, 4)]
    Image.fromarray(a).save(path)
def dog(head, face, back, belly, legs, paws, ear, tail, collar="a02020", nose="1a1a1a", **kw):
    d = dict(head=head, face=face, eyes="1a1410", mouth=nose, ear=ear, neck=head, top=back, top_trim=belly, top_accent=back,
             sleeve=legs, cuff=legs, hand=paws, shoe=paws, sole="2a2a2a", hair=tail, belt=collar, buckle="d8b040",
             pants=legs, pants_trim=legs, hat="d86a78", eye_white="1a1410", brow=head, badge="e8e8e8", vest="1a1a1e", vest_stripe="c8c8c8")
    d.update(kw); return d
SKINS = {
  "k9_shepherd": {"police": dog("b8803a", "1e1a18", "1e1a18", "c89850", "b8803a", "a87030", "1e1a18", "3a2a1a", collar="1a1a1e"),
                  "police_black": dog("1e1e20", "141416", "141416", "2a2a2c", "1e1e20", "1a1a1c", "141416", "1e1e20", collar="1a1a1e"),
                  "civilian": dog("b8803a", "1e1a18", "1e1a18", "c89850", "b8803a", "a87030", "1e1a18", "3a2a1a", collar="2a5ac8", vest="b8803a", vest_stripe="b8803a", badge="b8803a")},
  "dog_lab": {"yellow": dog("e0b870", "d0a860", "e0b870", "ecd098", "e0b870", "d0a860", "c89850", "e0b870", collar="c83020"),
              "black": dog("1c1c1e", "1a1a1c", "1c1c1e", "26262a", "1c1c1e", "1a1a1c", "18181a", "1c1c1e", collar="2a8a3a"),
              "chocolate": dog("5a3420", "4a2a18", "5a3420", "6a4028", "5a3420", "4a2a18", "4a2a18", "5a3420", collar="e8a020")},
  "dog_terrier": {"white": dog("ece6d8", "ece6d8", "ece6d8", "f4f0e4", "ece6d8", "e0d8c8", "c8a070", "ece6d8", collar="c83060"),
                  "scruffy": dog("8a7a62", "6a5a48", "8a7a62", "a89878", "8a7a62", "6a5a48", "5a4a38", "8a7a62", collar="2a6ac8"),
                  "black_tan": dog("c08040", "c08040", "1e1a18", "c08040", "c08040", "a06a30", "1e1a18", "1e1a18", collar="c83020")},
}
for breed, sk in SKINS.items():
    for n, c in sk.items(): write_palette(f"{SK}/{breed}_{n}.png", c)

# ---------------- skeleton (shepherd size; other breeds scale it) ----------------
# dog faces -Y (Unity +Z). Units: metres, shepherd shoulder height ~.62
def bones(P):
    hipZ, shZ, L = P["hip"], P["sh"], P["len"]; yH, yS = L/2, -L/2
    hw = P["w"]*.8
    b = [("Root", (0, 0, 0), (0, 0, .1), None),
         ("Hips", (0, yH, hipZ), (0, yH - .12*L/.8, hipZ + .01), "Root"),
         ("Spine", (0, yH - .12*L/.8, hipZ + .01), (0, 0, (hipZ + shZ)/2 + .02), "Hips"),
         ("Chest", (0, 0, (hipZ + shZ)/2 + .02), (0, yS, shZ + .02), "Spine"),
         ("Neck", (0, yS, shZ + .02), (0, yS - P["neck"]*.6, shZ + P["neck"]), "Chest"),
         ("Head", (0, yS - P["neck"]*.6, shZ + P["neck"]), (0, yS - P["neck"]*.6 - P["head"], shZ + P["neck"] - .02), "Neck"),
         ("Jaw", (0, yS - P["neck"]*.6 - P["head"]*.35, shZ + P["neck"] - P["head"]*.35), (0, yS - P["neck"]*.6 - P["head"]*1.25, shZ + P["neck"] - P["head"]*.4), "Head"),
         ("Tail1", (0, yH + .03, hipZ + .03), (0, yH + P["tail"]*.5, hipZ + .08), "Hips"),
         ("Tail2", (0, yH + P["tail"]*.5, hipZ + .08), (0, yH + P["tail"], hipZ + .1), "Tail1")]
    for side, s in (("L", 1), ("R", -1)):
        x = s*hw
        for end, y0, z0, par in (("Front", yS + .04, shZ - .02, "Chest"), ("Back", yH - .05, hipZ - .02, "Hips")):
            k = z0 - .02
            b += [(f"{end}Upper{side}", (x, y0, z0), (x, y0 + (.03 if end == "Front" else -.05), z0*.52), par),
                  (f"{end}Lower{side}", (x, y0 + (.03 if end == "Front" else -.05), z0*.52), (x, y0, .05), f"{end}Upper{side}"),
                  (f"{end}Paw{side}", (x, y0, .05), (x, y0 - .07*P["s"], .02), f"{end}Lower{side}")]
    return b
BREEDS = {   # hip/shoulder heights, body length, half-width, neck, head length, tail, overall scale s, ear style
  "k9_shepherd": dict(hip=.56, sh=.6, len=.78, w=.13, neck=.2, head=.26, tail=.42, s=1.0, ears="up", vest=True),
  "dog_lab":     dict(hip=.52, sh=.55, len=.72, w=.14, neck=.16, head=.24, tail=.36, s=.95, ears="flop", vest=False),
  "dog_terrier": dict(hip=.27, sh=.29, len=.42, w=.085, neck=.1, head=.16, tail=.15, s=.55, ears="up_small", vest=False),
}

class Builder:
    def __init__(s): s.bm = bmesh.new(); s.uv = s.bm.loops.layers.uv.new(); s.dl = s.bm.verts.layers.deform.new(); s.groups = {}
    def box(s, lo, hi, bone, col, faces=None, M=None):
        (x0, y0, z0), (x1, y1, z1) = lo, hi; M = M or Matrix.Identity(4)
        v = [s.bm.verts.new(M @ Vector(p)) for p in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1))]
        g = s.groups.setdefault(bone, len(s.groups))
        for vv in v: vv[s.dl][g] = 1.0
        for k, idx in {"-z": (0, 3, 2, 1), "+z": (4, 5, 6, 7), "-y": (0, 1, 5, 4), "+y": (2, 3, 7, 6), "-x": (3, 0, 4, 7), "+x": (1, 2, 6, 5)}.items():
            f = s.bm.faces.new([v[i] for i in idx]); u = cell_uv((faces or {}).get(k, col))
            for l in f.loops: l[s.uv].uv = u
    def seg(s, a, b, w, d, bone, col, faces=None):
        a, b = Vector(a), Vector(b); z = (b - a); L = z.length; z.normalize()
        ref = Vector((1, 0, 0)) if abs(z.x) < .9 else Vector((0, 0, 1))
        y = z.cross(ref).normalized(); x = y.cross(z)
        M = Matrix((x, y, z)).transposed().to_4x4(); M.translation = a
        s.box((-w/2, -d/2, 0), (w/2, d/2, L), bone, col, faces, M)
    def finish(s, name, arm, mat):
        me = bpy.data.meshes.new(name); s.bm.normal_update(); s.bm.to_mesh(me); s.bm.free(); me.materials.append(mat)
        o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
        for gname, i in sorted(s.groups.items(), key=lambda kv: kv[1]): o.vertex_groups.new(name=gname)
        o.parent = arm; o.modifiers.new("Armature", "ARMATURE").object = arm
        me.calc_loop_triangles(); print(f"{name}: {len(me.loop_triangles)} tris"); return o

def build_dog(name, P):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    BB = bones(P); arm = build_armature(name + "_rig", BB); J = {n: (Vector(h), Vector(t)) for n, h, t, _ in BB}
    mat = bpy.data.materials.new("character"); mat.use_nodes = True
    t = mat.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(f"{SK}/{name}_{list(SKINS[name])[0]}.png"); t.interpolation = 'Closest'
    mat.node_tree.links.new(t.outputs[0], mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    B = Builder(); w = P["w"]; hipZ, shZ = P["hip"], P["sh"]
    # torso: rump (Hips), barrel (Spine), chest (Chest)
    yH, yS = J["Hips"][0].y, J["Chest"][1].y
    B.box((-w, J["Spine"][0].y, hipZ - .17*P["s"]), (w, yH + .04*P["s"], hipZ + .07*P["s"]), "Hips", "top", {"-z": "top_trim"})
    B.box((-w*.95, J["Chest"][0].y, hipZ - .16*P["s"]), (w*.95, J["Spine"][0].y, shZ + .06*P["s"]), "Spine", "top", {"-z": "top_trim"})
    B.box((-w*1.05, yS - .04*P["s"], shZ - .24*P["s"]), (w*1.05, J["Chest"][0].y, shZ + .08*P["s"]), "Chest", "top", {"-z": "top_trim", "-y": "top_trim"})
    if P["vest"]:   # police vest over chest + barrel, with K9 patches and a handle on top
        B.box((-w*1.12, yS + .02, shZ - .2), (w*1.12, J["Spine"][0].y - .02, shZ + .1), "Chest", "vest")
        B.box((-w*1.02, J["Chest"][0].y, hipZ - .12), (w*1.02, J["Spine"][0].y - .06, shZ + .09), "Spine", "vest")
        for s in (-1, 1):
            a, b2 = sorted((s*w*1.12, s*(w*1.12 + .004))); B.box((a, yS + .08, shZ - .12), (b2, yS + .2, shZ + .02), "Chest", "badge")
            B.box((a, yS + .22, shZ - .16), (b2, J["Spine"][0].y - .04, shZ - .13), "Chest", "vest_stripe")
        B.box((-.02, yS + .1, shZ + .1), (.02, yS + .22, shZ + .14), "Chest", "vest")
    # neck, head, muzzle, jaw, ears, eyes, nose
    n0, n1 = J["Neck"]; B.seg(n0 + Vector((0, .02, -.04*P["s"])), n1, .14*P["s"], .16*P["s"], "Neck", "neck")
    h0, h1 = J["Head"]; hs = P["head"]
    B.box((-.085*P["s"], h0.y - hs*.5, h0.z - .07*P["s"]), (.085*P["s"], h0.y + .05*P["s"], h0.z + .09*P["s"]), "Head", "head", {"-y": "head"})
    B.box((-.045*P["s"], h0.y - hs*1.05, h0.z - .05*P["s"]), (.045*P["s"], h0.y - hs*.5, h0.z + .02*P["s"]), "Head", "face")
    B.box((-.022*P["s"], h0.y - hs*1.08, h0.z - .005*P["s"]), (.022*P["s"], h0.y - hs*1.0, h0.z + .03*P["s"]), "Head", "mouth")
    j0, _ = J["Jaw"]
    B.box((-.04*P["s"], h0.y - hs*1.0, h0.z - .085*P["s"]), (.04*P["s"], h0.y - hs*.45, h0.z - .05*P["s"]), "Jaw", "face")
    B.box((-.025*P["s"], h0.y - hs*.95, h0.z - .052*P["s"]), (.025*P["s"], h0.y - hs*.6, h0.z - .046*P["s"]), "Jaw", "hat")   # tongue
    for s in (-1, 1):
        B.box((s*.05*P["s"] - .014*P["s"], h0.y - hs*.5 - .004, h0.z + .02*P["s"]), (s*.05*P["s"] + .014*P["s"], h0.y - hs*.5 + .002, h0.z + .05*P["s"]), "Head", "eyes")
        ex = s*.06*P["s"]
        if P["ears"].startswith("up"):
            k = .75 if P["ears"] == "up_small" else 1
            B.box((ex - .028*P["s"], h0.y - .02*P["s"], h0.z + .09*P["s"]), (ex + .028*P["s"], h0.y + .03*P["s"], h0.z + .2*P["s"]*k), "Head", "ear")
            B.box((ex - .016*P["s"], h0.y - .015*P["s"], h0.z + .2*P["s"]*k), (ex + .016*P["s"], h0.y + .02*P["s"], h0.z + .25*P["s"]*k), "Head", "ear")
        else:
            a, b2 = sorted((s*.085*P["s"], s*.105*P["s"]))
            B.box((a, h0.y - .05*P["s"], h0.z - .07*P["s"]), (b2, h0.y + .03*P["s"], h0.z + .08*P["s"]), "Head", "ear")
    B.box((-.075*P["s"], n0.y - .1*P["s"], n0.z - .02*P["s"]), (.075*P["s"], n0.y - .02*P["s"], n0.z + .03*P["s"]), "Neck", "belt")   # collar
    B.box((-.015*P["s"], n0.y - .11*P["s"], n0.z - .06*P["s"]), (.015*P["s"], n0.y - .1*P["s"], n0.z - .02*P["s"]), "Neck", "buckle")
    # tail
    for tb, w2 in (("Tail1", .05), ("Tail2", .04)):
        a, b2 = J[tb]; B.seg(a, b2, w2*P["s"], w2*P["s"], tb, "hair")
    # legs
    for side in "LR":
        for end in ("Front", "Back"):
            u0, u1 = J[f"{end}Upper{side}"]; l0, l1 = J[f"{end}Lower{side}"]; p0, p1 = J[f"{end}Paw{side}"]
            th = (.085 if end == "Back" else .065)*P["s"]
            B.seg(u0 + Vector((0, 0, .05*P["s"])), u1, th, th*1.3, f"{end}Upper{side}", "sleeve")
            B.seg(l0, l1, .045*P["s"], .05*P["s"], f"{end}Lower{side}", "cuff")
            B.box((p0.x - .03*P["s"], p0.y - .09*P["s"], 0), (p0.x + .03*P["s"], p0.y + .025*P["s"], .05), f"{end}Paw{side}", "shoe")
    mesh = B.finish(name, arm, mat)
    return arm, mesh, J

# ---------------- animation ----------------
FPS = 30
def key_pose(arm, frame, rots, root=(0, 0, 0)):
    """rots: bone -> (x, y, z) degrees about the ARMATURE axes (x = pitch: +x lifts the front end/swings a leg forward)."""
    pb = arm.pose.bones
    for p in pb: p.rotation_mode = 'QUATERNION'
    for name in [b.name for b in arm.data.bones]:
        p = pb[name]; r = rots.get(name, (0, 0, 0))
        q_arm = Euler([math.radians(v) for v in r], 'XYZ').to_quaternion()
        rest = arm.data.bones[name].matrix_local.to_quaternion()
        p.rotation_quaternion = rest.inverted() @ q_arm @ rest       # rotation about armature axes, expressed in bone space
        p.keyframe_insert("rotation_quaternion", frame=frame)
    pb["Root"].location = (0, 0, 0)
    rb = arm.data.bones["Root"].matrix_local.to_3x3().inverted()
    pb["Root"].location = rb @ Vector(root); pb["Root"].keyframe_insert("location", frame=frame)
def take(arm, name, frames, fn, step=2):
    act = bpy.data.actions.new(name); arm.animation_data_create(); arm.animation_data.action = act
    for f in list(range(0, frames, step)) + [frames]:
        t = f/frames; rots, root = fn(t); key_pose(arm, f + 1, rots, root)
    tr = arm.animation_data.nla_tracks.new(); tr.name = name; tr.strips.new(name, 1, act); tr.mute = True
    arm.animation_data.action = None; return act
S = math.sin; C = math.cos; TAU = 2*math.pi; pi = math.pi
def legs(t, amp, phase):   # phase per leg: walk = LB, LF, RB, RF quarter offsets
    r = {}
    for leg, ph in phase.items():
        a = TAU*(t + ph); swing = amp*S(a); lift = max(0, C(a))*amp*.9
        r[f"{leg[:-1]}Upper{leg[-1]}"] = (swing, 0, 0)
        r[f"{leg[:-1]}Lower{leg[-1]}"] = ((-lift if leg.startswith("Front") else lift), 0, 0)
        r[f"{leg[:-1]}Paw{leg[-1]}"] = ((lift*.6 if leg.startswith("Front") else -lift*.6), 0, 0)
    return r
def make_takes(arm, P):
    smooth_ = lambda x: x*x*(3 - 2*x)
    hz = P["s"]
    def idle(t):
        b = S(TAU*t*2)
        return {"Chest": (b*1.2, 0, 0), "Head": (b*2, 0, 0), "Tail1": (10, 0, 20*S(TAU*t*4)), "Tail2": (0, 0, 25*S(TAU*t*4 - 1)), "Jaw": (-6 - 3*b, 0, 0)}, (0, 0, 0)
    def walk(t):
        r = legs(t, 22, {"BackL": 0, "FrontL": .25, "BackR": .5, "FrontR": .75})
        r.update({"Head": (3*S(TAU*t*2), 0, 0), "Tail1": (5, 0, 12*S(TAU*t*2)), "Hips": (0, 0, 3*S(TAU*t)), "Jaw": (-5, 0, 0)}); return r, (0, 0, .01*hz*abs(S(TAU*t*2)))
    def run(t):     # gallop: back legs together, front legs together, back arches
        r = legs(t, 40, {"BackL": 0, "BackR": .06, "FrontL": .5, "FrontR": .56})
        r.update({"Chest": (8*S(TAU*t), 0, 0), "Hips": (-10*S(TAU*t), 0, 0), "Head": (-8*S(TAU*t), 0, 0), "Tail1": (-15, 0, 0), "Jaw": (-14, 0, 0)})
        return r, (0, 0, .05*hz*max(0, S(TAU*t)))
    def sit(t):
        e = min(1, t*3) if t < .5 else 1
        e = e*e*(3 - 2*e)
        r = {"Hips": (-40*e, 0, 0), "Spine": (10*e, 0, 0), "Chest": (8*e, 0, 0), "Neck": (12*e, 0, 0), "Head": (-20*e, 0, 0),
             "BackUpperL": (-60*e, 0, 0), "BackUpperR": (-60*e, 0, 0), "BackLowerL": (100*e, 0, 0), "BackLowerR": (100*e, 0, 0),
             "BackPawL": (-30*e, 0, 0), "BackPawR": (-30*e, 0, 0), "FrontUpperL": (24*e, 0, 0), "FrontUpperR": (24*e, 0, 0),
             "Tail1": (-40*e, 0, 15*S(TAU*t*3)), "Jaw": (-8, 0, 0)}
        return r, (0, 0, -P["hip"]*.38*e)
    def bark(t):    # two barks
        k = max(0, S(TAU*t*2))**2
        return {"Chest": (4*k, 0, 0), "Neck": (12*k, 0, 0), "Head": (6*k, 0, 0), "Jaw": (-6 - 28*k, 0, 0),
                "FrontUpperL": (-6*k, 0, 0), "FrontUpperR": (-6*k, 0, 0), "Tail1": (25, 0, 10*S(TAU*t*4))}, (0, -.03*hz*k, .02*hz*k)
    def bite(t):    # crouch, lunge forward, bite, shake, back off
        c = S(min(1, t/.25)*pi/2) if t < .25 else 1
        l = 0 if t < .25 else (S(min(1, (t - .25)/.15)*pi/2) if t < .7 else max(0, 1 - (t - .7)/.3))
        sh = 10*S(TAU*t*8) if .4 < t < .7 else 0
        r = {"Hips": (-6*c + 4*l, 0, 0), "Chest": (-10*c + 14*l, 0, 0), "Neck": (-15*c + 10*l, 0, sh), "Head": (5*c, 0, sh),
             "Jaw": (-30*l if t < .45 else -8, 0, 0), "FrontUpperL": (25*l, 0, 0), "FrontUpperR": (25*l, 0, 0),
             "BackUpperL": (-20*l, 0, 0), "BackUpperR": (-20*l, 0, 0), "Tail1": (-20, 0, 0)}
        return r, (0, -.45*hz*l, -.06*hz*c + .08*hz*l)
    def lie_down(t):
        e = min(1, t*2.5); e = e*e*(3 - 2*e)
        r = {"FrontUpperL": (70*e, 0, 0), "FrontUpperR": (70*e, 0, 0), "FrontLowerL": (-30*e, 0, 0), "FrontLowerR": (-30*e, 0, 0),
             "FrontPawL": (-40*e, 0, 0), "FrontPawR": (-40*e, 0, 0), "BackUpperL": (-70*e, 0, 0), "BackUpperR": (-70*e, 0, 0),
             "BackLowerL": (130*e, 0, 0), "BackLowerR": (130*e, 0, 0), "BackPawL": (-60*e, 0, 0), "BackPawR": (-60*e, 0, 0),
             "Head": (-10*e + 3*S(TAU*t), 0, 0), "Tail1": (-20*e, 0, 10*S(TAU*t*2))}
        return r, (0, 0, -P["hip"]*.62*e)
    def sniff(t):
        k = S(TAU*t*6)
        return {"Chest": (12, 0, 0), "Neck": (32, 0, 15*S(TAU*t)), "Head": (12 + 4*k, 0, 0), "Tail1": (5, 0, 10*S(TAU*t*3)),
                "FrontUpperL": (8, 0, 0), "FrontUpperR": (8, 0, 0)}, (0, 0, -.03*hz)
    LD = lie_down(1.0)[0]; LDroot = lie_down(1.0)[1]
    def sleep(t):   # 3 s loop: from lie_down's last pose, head down onto the paws, slow breathing, one ear twitch, back up
        e = smooth_(min(1, t/.18)) if t < .5 else smooth_(min(1, (1 - t)/.18))
        r = dict(LD); br = S(TAU*t*3)
        r["Neck"] = (30*e, 0, 0); r["Head"] = (LD["Head"][0] + 14*e + 1.5*br*e, 0, 0); r["Chest"] = (1.5*br*e, 0, 0); r["Jaw"] = (0, 0, 0)
        tw = 14*max(0, S(TAU*(t - .55)*6)) if .55 < t < .63 else 0
        r["Head"] = (r["Head"][0], 0, tw*.3); r["Tail1"] = (-20, 0, 0)
        return r, LDroot
    def eat(t):     # 1.2 s loop: head down at the floor, tearing
        k = S(TAU*t*2); j = max(0, S(TAU*t*4))
        r = {"Chest": (10, 0, 0), "Neck": (42 - 4*k, 0, 6*S(TAU*t)), "Head": (15 + 6*k, 0, 10*S(TAU*t*2)), "Jaw": (-25*j, 0, 0),
             "FrontUpperL": (10, 0, 0), "FrontUpperR": (10, 0, 0), "Tail1": (8, 0, 10*S(TAU*t*2)), "Tail2": (0, 0, 10*S(TAU*t*2 - 1))}
        return r, (0, 0, -.03*hz)
    def happy(t):   # 1 s loop: looking up at someone, whole back end wagging
        w = S(TAU*t*3)
        r = {"Neck": (-22, 0, 0), "Head": (-18, 0, 4*S(TAU*t)), "Jaw": (-12 - 4*abs(w), 0, 0), "Hips": (0, 0, 9*w), "Spine": (0, 0, -4*w),
             "Tail1": (25, 0, 40*w), "Tail2": (0, 0, 30*S(TAU*t*3 - 1)), "BackUpperL": (0, 0, -4*w), "BackUpperR": (0, 0, -4*w)}
        return r, (0, 0, .015*hz*abs(S(TAU*t*2)))
    extra = [take(arm, "sleep", 90, sleep), take(arm, "eat", 36, eat, 1), take(arm, "happy", 30, happy, 1)]
    return extra + [take(arm, "idle", 60, idle), take(arm, "walk", 30, walk), take(arm, "run", 18, run, 1), take(arm, "sit", 60, sit),
            take(arm, "bark", 30, bark, 1), take(arm, "bite", 40, bite, 1), take(arm, "lie_down", 60, lie_down), take(arm, "sniff", 60, sniff)]

if __name__ == "__main__":
    for name, P in BREEDS.items():
        arm, mesh, J = build_dog(name, P)
        make_takes(arm, P)
        bpy.context.scene.render.fps = FPS
        export_rigged(f"{D}/{name}.fbx", [arm, mesh], anim=True)
        print(name, "takes", [a.name for a in bpy.data.actions])
