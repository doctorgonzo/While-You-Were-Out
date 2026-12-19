"""Re-import burglar.fbx, attach a crowbar to 'tool', render a contact sheet of every take."""
import sys, os, math, bpy
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh
from wywo import box, seg_box, paint
from props_util import cyl, B
FBX, PAL, OUT = sys.argv[-3], sys.argv[-2], sys.argv[-1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
tool = bpy.data.objects.get("tool")
img = bpy.data.images.load(PAL)
for m in bpy.data.materials:
    if m.node_tree:
        for n in m.node_tree.nodes:
            if n.type == 'TEX_IMAGE': n.image = img; n.interpolation = 'Closest'
print("takes:", [a.name for a in bpy.data.actions], "tool:", tool is not None, "tool parent:", tool.parent_bone if tool else None)
# crowbar built exactly as in props.py (grip at origin, shaft along +Z)
me = bpy.data.meshes.new("cb"); bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
cyl(bm, (0,0,.15), .013, .70, "Z", "red", 8)
pts = [(0,0,.50), (0,-.03,.565), (0,-.08,.60), (0,-.13,.595), (0,-.16,.565)]
for a, b in zip(pts, pts[1:]): seg_box(bm, a, b, .026, .026, "red")
bm.to_mesh(me); bm.free()
mr = bpy.data.materials.new("red"); mr.diffuse_color = (.8, .1, .1, 1); mr.use_nodes = True
mr.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.8, .1, .1, 1); me.materials.append(mr)
cb = bpy.data.objects.new("crowbar", me); bpy.context.collection.objects.link(cb)
cb.parent = tool; cb.matrix_parent_inverse = Matrix.Identity(4); cb.matrix_basis = Matrix.Identity(4)
sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 6; sc.cycles.device = 'CPU'
sc.cycles.use_denoising = False
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.62, 0.64, 0.68, 1)
bpy.ops.object.light_add(type='SUN', rotation=(0.8, 0.2, -0.6)); bpy.context.object.data.energy = 3.5
bpy.ops.mesh.primitive_plane_add(size=30)
bpy.ops.object.camera_add(location=(-3.4, -4.2, 1.6)); cam = bpy.context.object; sc.camera = cam
cam.rotation_euler = (Vector((0, 0, .85)) - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.lens = 45
sc.render.resolution_x, sc.render.resolution_y = 260, 320
os.makedirs(OUT, exist_ok=True)
arm.animation_data_create()
rows = []
for act in sorted(bpy.data.actions, key=lambda a: a.name):
    arm.animation_data.action = act
    if hasattr(arm.animation_data, "action_slot") and act.slots:
        arm.animation_data.action_slot = act.slots[0]
    f0, f1 = act.frame_range; frames = [round(f0 + (f1 - f0) * k / 5) for k in range(6)]
    row = []
    for f in frames:
        sc.frame_set(int(f)); p = f"{OUT}/{act.name.split('|')[-1]}_{int(f):03d}.png"
        sc.render.filepath = p; bpy.ops.render.render(write_still=True); row.append(p)
    rows.append((act.name, row))
import json; json.dump(rows, open(f"{OUT}/rows.json", "w"))
