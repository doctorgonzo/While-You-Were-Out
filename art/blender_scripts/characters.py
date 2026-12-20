"""While You Were Out - characters: burglar body (A-pose) + first-person hands.
Meshes are grown from a skeleton with Blender's Skin modifier, so each is one clean,
connected surface that is easy to rig.  Run: python3 characters.py <out_dir>"""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.geometry import intersect_point_line

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]

def skin_mesh(name, nodes, edges, root, subsurf=1):
    """nodes: list of (co, (rx, ry), label). Returns object with modifiers applied."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([n[0] for n in nodes], edges, [])
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    mod = ob.modifiers.new("skin", 'SKIN'); mod.branch_smoothing = 0.6
    sv = me.skin_vertices[0].data
    for i, n in enumerate(nodes):
        sv[i].radius = n[1]; sv[i].use_root = (i in (root if isinstance(root, (list, tuple)) else [root]))
    if subsurf:
        ob.modifiers.new("sub", 'SUBSURF').levels = subsurf
    bpy.context.view_layer.objects.active = ob
    for m in list(ob.modifiers): bpy.ops.object.modifier_apply(modifier=m.name)
    return ob

def label_faces(ob, nodes, edges, colorfn):
    """Color each face by the skeleton bone nearest to it."""
    segs = [(Vector(nodes[a][0]), Vector(nodes[b][0]), nodes[a][2], nodes[b][2]) for a, b in edges]
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for f in bm.faces:
        c = f.calc_center_median(); best = None
        for a, b, la, lb in segs:
            p, t = intersect_point_line(c, a, b); t = max(0, min(1, t))
            q = a + (b - a) * t; d = (c - q).length
            if best is None or d < best[0]: best = (d, la if t < .5 else lb, la, lb, t)
        paint(bm, [f], colorfn(c, best))
    for f in bm.faces: f.smooth = True
    return bm

# ============================ BURGLAR BODY (A-pose, ~1.8 tall) ============================
N = []; E = []
def add(co, r, label, parent=None):
    N.append((co, r if isinstance(r, tuple) else (r, r), label))
    if parent is not None: E.append((parent, len(N) - 1))
    return len(N) - 1
pelvis = add((0, 0, .95), (.17, .125), "hips")
spine  = add((0, 0, 1.13), (.16, .12), "torso", pelvis)
chest  = add((0, 0, 1.33), (.19, .13), "torso", spine)
neck   = add((0, 0, 1.50), (.055, .055), "neck", chest)
headb  = add((0, -.005, 1.585), (.075, .08), "head", neck)
headc  = add((0, -.01, 1.665), (.098, .108), "head", headb)
headt  = add((0, -.005, 1.735), (.072, .08), "head", headc)
for s in (-1, 1):
    clav = add((s*.14, 0, 1.42), (.075, .07), "torso", chest)
    sh   = add((s*.235, 0, 1.415), (.07, .07), "arm", clav)
    d = Vector((s, 0, 0))                                # T-pose: arms straight out
    el   = add(tuple(Vector(N[sh][0]) + d*.28), (.055, .055), "arm", sh)
    wr   = add(tuple(Vector(N[el][0]) + d*.24), (.042, .042), "cuff", el)
    pa   = add(tuple(Vector(N[wr][0]) + d*.07), (.045, .028), "hand", wr)
    add(tuple(Vector(N[pa][0]) + d*.075), (.035, .02), "hand", pa)                    # fingers (mitten)
    add(tuple(Vector(N[wr][0]) + d*.04 + Vector((0, -.04, -.005))), (.018, .018), "hand", wr)   # thumb
    hip  = add((s*.10, 0, .90), (.095, .095), "jeans", pelvis)
    kn   = add((s*.11, -.01, .50), (.066, .066), "jeans", hip)
    an   = add((s*.11, .0, .10), (.047, .047), "shoe", kn)
    add((s*.115, -.16, .05), (.048, .04), "shoe", an)
def body_color(c, best):
    _, lab, la, lb, t = best
    if lab == "head" or (lab == "neck" and c.z > 1.56*SC):
        if 1.648*SC < c.z < 1.69*SC and c.y < -.06 and abs(c.x) < .085: return "skin"   # eye slot
        return "black"                                                          # balaclava
    if lab in ("hand",): return "glove"
    if lab == "cuff": return "glove" if t > .5 and lb == "hand" else "sweater"
    if lab in ("jeans",): return "jeans"
    if lab in ("hips", "torso"):
        if c.z < .965*SC: return "jeans"
        if c.z < 1.0*SC: return "black"                                            # belt
    if lab == "shoe": return "sneaker" if c.z < .16*SC else "jeans"
    return "sweater"
SC = 1.8 / 1.706
N[:] = [(tuple(Vector(c)*SC), (r[0]*SC, r[1]*SC), l) for c, r, l in N]
body = skin_mesh("burglar", N, E, pelvis, subsurf=1)
bm = label_faces(body, N, E, body_color)
for s in (-1, 1):                                    # eyes inside the balaclava slot
    box(bm, ((s*.035 - .011)*SC, -.113*SC, 1.66*SC), ((s*.035 + .011)*SC, -.104*SC, 1.674*SC), {}, "black")
zmin = min(v.co.z for v in bm.verts)
for v in bm.verts: v.co.z -= zmin                     # pivot at the feet
bm.to_mesh(body.data); bm.free(); body.data.materials.append(MP)

# ============================ FIRST-PERSON HANDS ============================
# Built in a hand-local frame (elbow at origin, pointing -Y, palm facing down),
# then placed in camera space: origin = the player's eyes, front = -Y (Unity +Z).
GRIP_C = Vector((0, -.349, -.027))      # handle axis (along X) for the closed hand, hand-local
def hand_nodes(side, grip=False):
    n = []; e = []
    def a(co, r, lab, par=None):
        n.append((Vector(co), r if isinstance(r, tuple) else (r, r), lab))
        if par is not None: e.append((par, len(n) - 1))
        return len(n) - 1
    el = a((0, 0, 0), (.052, .05), "sleeve")
    m1 = a((0, -.13, .003), (.047, .045), "sleeve", el)
    cf = a((0, -.235, .004), (.05, .048), "cuff", m1)          # sweater cuff, slightly flared
    wr = a((0, -.255, .002), (.036, .026), "glove", cf)
    pm = a((0, -.30, 0), (.042, .018), "glove", wr)
    kn_y = -.345
    fingers = [(-.028, (.045, .028, .022)), (-.009, (.05, .031, .024)),
               (.010, (.047, .029, .022)), (.028, (.037, .023, .018))]
    for x, segs in fingers:
        k = a((x*.8, kn_y + .01, 0), .0125, "glove", pm)
        p = Vector((x, kn_y, 0)); ang = math.radians(12)
        prev = a(tuple(p), .0122, "glove", k)
        if grip:      # wrap each finger around a 0.03 handle running across the palm
            c = Vector((x, GRIP_C.y, GRIP_C.z)); R = (p - c).length
            phi = -math.atan2((p - c).y, (p - c).z)
            for i, L in enumerate(segs):
                phi += L / R
                q = c + Vector((0, -R*math.sin(phi), R*math.cos(phi)))
                prev = a(tuple(q), .0112 - i*.0008, "glove", prev)
            continue
        for i, L in enumerate(segs):
            ang += math.radians(18 if i else 8)
            p = p + Vector((0, -math.cos(ang)*L, -math.sin(ang)*L))
            prev = a(tuple(p), .0112 - i*.0008, "glove", prev)
    if grip:                                                  # thumb wraps over the front of the fist
        t0 = a((-.03, -.29, -.012), .015, "glove", pm)
        t1 = a((-.046, -.322, -.03), .0132, "glove", t0)
        t2 = a((-.034, -.36, -.046), .012, "glove", t1)
        a((-.012, -.382, -.046), .011, "glove", t2)
    else:
        t0 = a((-.026, -.29, -.008), .015, "glove", pm)       # thumb on the inner side
        t1 = a((-.044, -.312, -.016), .0132, "glove", t0)
        t2 = a((-.054, -.333, -.022), .012, "glove", t1)
        a((-.058, -.353, -.026), .011, "glove", t2)
    if side < 0:                                              # mirror for the left hand
        n = [(Vector((-c.x, c.y, c.z)), r, l) for c, r, l in n]
    return n, e
def hand_color(c, best):
    _, lab, la, lb, t = best
    if lab == "sleeve": return "sweater"
    if lab == "cuff": return "sweater" if (la != "glove" and lb != "glove") or t < .7 else "glove"
    return "glove"
HN, HE = [], []
for side in (1, -1):
    n, e = hand_nodes(side)
    place = (Matrix.Translation((side*.19, -.04, -.36)) @ Matrix.Rotation(math.radians(side*8), 4, 'Z')
             @ Matrix.Rotation(math.radians(-26), 4, 'X'))
    off = len(HN)
    HN += [(tuple(place @ c), r, l) for c, r, l in n]
    HE += [(a + off, b + off) for a, b in e]
hands = skin_mesh("hands_fp", HN, HE, [0, len(HN)//2], subsurf=1)
# skin modifier needs one root per connected piece: mark the left elbow too
bm = label_faces(hands, HN, HE, hand_color)
bm.to_mesh(hands.data); bm.free(); hands.data.materials.append(MP)

def hand_mesh(name, parts):
    """parts: list of (side, grip, matrix). One mesh, one skin root per hand."""
    NN, EE, roots = [], [], []
    for side, grip, m in parts:
        n, e = hand_nodes(side, grip); off = len(NN); roots.append(off)
        NN += [(tuple(m @ c), r, l) for c, r, l in n]; EE += [(a + off, b + off) for a, b in e]
    o = skin_mesh(name, NN, EE, roots, subsurf=1)
    bm = label_faces(o, NN, EE, hand_color); bm.to_mesh(o.data); bm.free(); o.data.materials.append(MP)
    return o
# Grip pivot: the center of the handle, with the handle along +Z here (= Unity +Y), thumb side up.
# The hand's own handle axis is X, so turn it onto Z (right hand -90 about Y, left hand +90, mirrored).
to_grip = lambda side: Matrix.Rotation(math.radians(90 if side > 0 else -90), 4, 'Y') @ Matrix.Translation(-GRIP_C)
hand_right = hand_mesh("hand_right", [(-1, True, to_grip(-1))])
hand_left = hand_mesh("hand_left", [(1, False, to_grip(1))])
# carrying a 0.6-wide TV: palms face each other 0.6 apart, pivot midway between them
contact = Vector((0, -.30, -.018))
carry = []
for side in (1, -1):
    rot = Matrix.Rotation(math.radians(90*side), 4, 'Y')
    c = rot @ contact
    carry.append((side, False, Matrix.Translation(Vector((side*.30, 0, 0)) - c) @ rot))
hands_carry = hand_mesh("hands_carry", carry)

for o in (body, hands): report(o)
d = f"{OUT}/characters"; os.makedirs(d, exist_ok=True)

# ============================ RIGS ============================
from rig import build_armature, bind, export_rigged
def P(i, dz=0): c = Vector(N[i][0]); c.z -= zmin; return tuple(c + Vector((0, 0, dz)))
bb = [("Hips", P(0), P(1), None), ("Spine", P(1), P(2), "Hips"), ("Chest", P(2), P(3), "Spine"),
      ("Neck", P(3), P(4), "Chest"), ("Head", P(4), P(6, .06), "Neck")]
for side, base in (("Right", 7), ("Left", 18)):         # s=-1 is -X = the character's right
    clav, sh, el, wr, pa, tip, th, hip, kn, an, toe = range(base, base + 11)
    cl0 = Vector(P(clav)); cl0.x *= .25
    bb += [(f"{side}Shoulder", tuple(cl0), P(sh), "Chest"),
           (f"{side}UpperArm", P(sh), P(el), f"{side}Shoulder"),
           (f"{side}LowerArm", P(el), P(wr), f"{side}UpperArm"),
           (f"{side}Hand", P(wr), P(tip), f"{side}LowerArm"),
           (f"{side}UpperLeg", P(hip), P(kn), "Hips"),
           (f"{side}LowerLeg", P(kn), P(an), f"{side}UpperLeg"),
           (f"{side}Foot", P(an), P(toe), f"{side}LowerLeg"),
           (f"{side}Toes", P(toe), tuple(Vector(P(toe)) + Vector((0, -.05, 0))), f"{side}Foot")]
body_rig = build_armature("burglar_rig", bb)
print("burglar: unweighted verts fixed =", bind(body, body_rig))

hb = [("Root", (0, 0, 0), (0, 0, .08), None)]
FN = ["Index", "Middle", "Ring", "Little"]
for side, off in (("Left", 0), ("Right", 29)):           # first hand built at +X = viewer's left
    Q = lambda i: tuple(HN[off + i][0])
    hb += [(f"{side}LowerArm", Q(0), Q(3), "Root"), (f"{side}Hand", Q(3), Q(4), f"{side}LowerArm")]
    for f, fname in enumerate(FN):
        k, p0, j1, j2, j3 = [5 + 5*f + i for i in range(5)]
        hb += [(f"{side}{fname}Proximal", Q(p0), Q(j1), f"{side}Hand"),
               (f"{side}{fname}Intermediate", Q(j1), Q(j2), f"{side}{fname}Proximal"),
               (f"{side}{fname}Distal", Q(j2), Q(j3), f"{side}{fname}Intermediate")]
    hb += [(f"{side}ThumbProximal", Q(25), Q(26), f"{side}Hand"),
           (f"{side}ThumbIntermediate", Q(26), Q(27), f"{side}ThumbProximal"),
           (f"{side}ThumbDistal", Q(27), Q(28), f"{side}ThumbIntermediate")]
hands_rig = build_armature("hands_fp_rig", hb)
print("hands: unweighted verts fixed =", bind(hands, hands_rig))
print("bones:", len(body_rig.data.bones), len(hands_rig.data.bones))
# ---- 'tool' empty in the right palm, lined up like the grip on hand_right ----
bpy.context.view_layer.update()
wr_i, pa_i = 7 + 3, 7 + 4                                   # right wrist and palm nodes
palm = Vector(P(pa_i)) + Vector((0, 0, -.012))
# hand_right's frame: +Z = handle (thumb side), +Y = toward the elbow, +X = palm normal.
# In the T-pose the right hand is palm down at -X, thumb forward:  X->-Z, Y->+X, Z->-Y
rotm = Matrix(((0, 1, 0), (0, 0, -1), (-1, 0, 0)))
tool = bpy.data.objects.new("tool", None); tool.empty_display_type = 'ARROWS'; tool.empty_display_size = .08
bpy.context.collection.objects.link(tool)
tool.parent = body_rig; tool.parent_type = 'BONE'; tool.parent_bone = "RightHand"
bpy.context.view_layer.update()
mw = rotm.to_4x4(); mw.translation = palm; tool.matrix_world = mw
bpy.context.view_layer.update()
print("tool at", [round(x, 3) for x in tool.matrix_world.translation])

# ---- animations ----
import anim
bpy.context.scene.render.fps = anim.FPS
A = anim.Animator(body_rig)
ACTIONS, ACTDEF = anim.make_all(A)
import anim2
ACTIONS += anim2.make_more(A, ACTDEF)
body_rig.animation_data.action = None
for p_ in body_rig.pose.bones: p_.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
print("actions:", [a.name for a in ACTIONS])

export_rigged(f"{d}/burglar.fbx", [body_rig, body, tool], anim=True)
export_rigged(f"{d}/hands_fp.fbx", [hands_rig, hands])
for o in (hand_right, hand_left, hands_carry):
    report(o); export(d, o.name, [o])

# ============================ previews ============================
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 24
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.58, 0.64, 1)
bpy.ops.object.light_add(type='SUN', rotation=(0.9, 0.2, 0.5)); bpy.context.object.data.energy = 3
bpy.ops.mesh.primitive_plane_add(size=40)
bpy.ops.object.camera_add(); cam = bpy.context.object; sc.camera = cam
def shot(path, loc, target, lens=50, res=(1200, 900)):
    cam.location = loc; cam.data.lens = lens
    cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = path; bpy.ops.render.render(write_still=True)
hands_rig.location = (0, 0, -50)
body_rig.location.x = 1.1; body_rig.rotation_euler.z = math.radians(35)
pb = body_rig.pose.bones
for n, ax, a in (("LeftUpperArm","X",-40), ("LeftLowerArm","X",-70), ("RightUpperArm","Z",35), ("RightLowerArm","X",-60),
                 ("LeftUpperLeg","X",35), ("LeftLowerLeg","X",-60), ("Head","Z",25), ("Spine","X",10)):
    pb[n].rotation_mode = 'XYZ'; setattr(pb[n].rotation_euler, ax.lower(), math.radians(a))
b2 = body.copy(); b2.data = body.data; bpy.context.collection.objects.link(b2); b2.parent = None
b2.modifiers.clear(); b2.matrix_world = Matrix.Identity(4)
shot(f"{OUT}/preview_burglar.png", (0.55, -4.6, 1.3), (0.55, 0, .9), 50)
body_rig.location.z = -50; b2.location.z = -50
hands_rig.location = (0, 0, 1.65); bpy.data.objects["Plane"].location.z = 0
cam.data.sensor_fit = 'VERTICAL'; cam.data.angle = math.radians(60)        # Unity default FOV
cam.location = (0, 0, 1.65); cam.rotation_euler = (math.radians(80), 0, math.pi)
sc.render.resolution_x, sc.render.resolution_y = 1280, 720
bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 1.2, 1.5), rotation=(math.pi/2, 0, 0))
bpy.context.object.location = (0, -2.5, 1.5)
sc.render.filepath = f"{OUT}/preview_hands_fp.png"; bpy.ops.render.render(write_still=True)
cam.data.sensor_fit = 'AUTO'
bpy.context.object.location.z = -50
shot(f"{OUT}/preview_hands_detail.png", (.75, -.95, 1.75), (.12, -.3, 1.42), 50, (1200, 900))

# posed hands: make a loose fist on the right hand, keep the left open
for pbn in hands_rig.pose.bones:
    pbn.rotation_mode = 'XYZ'
    if pbn.name.startswith("Right") and any(k in pbn.name for k in ("Proximal","Intermediate","Distal")):
        pbn.rotation_euler.x = math.radians(55 if "Thumb" not in pbn.name else 25)
hands_rig.pose.bones["RightHand"].rotation_euler.x = math.radians(15)
shot(f"{OUT}/preview_hands_posed.png", (.75, -.95, 1.75), (.12, -.3, 1.42), 50, (1200, 900))
