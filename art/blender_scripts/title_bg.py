"""Title background: a quiet suburban street at night, built from the game's own FBX models.
One house (neighbor_house_01) has its front door open with warm light spilling out; the centre stays dark and calm.
Usage: python3 title_bg.py <models_dir> <out.png> <width> <height> <samples>"""
import sys, bpy, math
from mathutils import Vector
a = sys.argv[1:]; MD, OUT, RW, RH, SPP = a[0], a[1], int(a[2]), int(a[3]), int(a[4])
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
pal = bpy.data.images.load(MD + "/palette.png")

def load(rel, loc=(0, 0, 0), rot=0, scale=1):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=f"{MD}/{rel}.fbx")
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        if o.parent is None:
            o.location = Vector(loc) + o.location; o.rotation_euler.z += math.radians(rot); o.scale *= scale
    return new
def dup(objs, loc, rot=0):
    out = []
    for o in objs:
        if o.parent is None:
            n = o.copy(); bpy.context.collection.objects.link(n)
            n.location = Vector(loc); n.rotation_euler.z = o.rotation_euler.z + math.radians(rot); out.append(n)
            for ch in o.children:
                c = ch.copy(); bpy.context.collection.objects.link(c); c.parent = n; c.matrix_parent_inverse = ch.matrix_parent_inverse.copy()
    return out
def mat(name, col, emit=0.0, ecol=None, rough=.8):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*col, 1); b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*(ecol or col), 1); b.inputs["Emission Strength"].default_value = emit
    return m
def box(name, lo, hi, m):
    bpy.ops.mesh.primitive_cube_add(location=[(l + h)/2 for l, h in zip(lo, hi)])
    o = bpy.context.object; o.name = name; o.scale = [(h - l)/2 for l, h in zip(lo, hi)]; o.data.materials.append(m); return o

# ---------------- ground ----------------
box("road", (-60, -6, -.05), (60, 4, 0), mat("asphalt", (.035, .035, .04), rough=.6))
box("lawn", (-60, 4.6, -.05), (60, 40, 0.0), mat("grass", (.04, .09, .035)))
box("lawn_near", (-60, -40, -.05), (60, -6.6, 0.0), mat("grass2", (.035, .07, .03)))
box("walk", (-60, 4.2, 0), (60, 5.4, .02), mat("concrete", (.25, .25, .24)))
for x in range(-28, 29, 3): box("dash", (x, -1.08, 0), (x + 1.5, -.92, .005), mat("paint", (.6, .55, .3)) if x == -28 else bpy.data.materials["paint"])

# ---------------- houses (front faces -Y) ----------------
HERO_X, HY = 8.5, 13.0
load("props_outside/neighbor_house_01", (HERO_X, HY, 0))
load("props_outside/neighbor_house_03", (-6.0, HY + 2, 0))
load("props_outside/neighbor_house_02", (-21.0, HY, 0))
load("props_outside/neighbor_house_02", (25.0, HY + 1, 0))

# open front door on the hero house: glowing doorway + door swung inward-left, light spilling onto the stoop
dy = HY - 3.6
box("doorway_glow", (HERO_X - .45, dy - .056, .02), (HERO_X + .45, dy - .051, 2.15), mat("door_light", (1, .75, .4), emit=6.0))
d = box("door_open", (0, 0, 0), (.9, .05, 2.13), mat("door_paint", (.35, .08, .07)))
for v in d.data.vertices: pass
d.location = (HERO_X - .45, dy - .05, .02 + 1.065); d.rotation_euler.z = math.radians(72)
for v in d.data.vertices: v.co.x += 1.0
bpy.ops.object.light_add(type='AREA', location=(HERO_X, dy + .3, 1.2)); L = bpy.context.object
L.data.shape = 'RECTANGLE'; L.data.size, L.data.size_y = .9, 2.1; L.data.energy = 200; L.data.color = (1, .7, .38)
L.rotation_euler = (math.radians(90), 0, 0)
bpy.ops.object.light_add(type='POINT', location=(HERO_X, dy + 1.0, 1.4)); P = bpy.context.object; P.data.energy = 60; P.data.color = (1, .68, .35)

# ---------------- street furniture ----------------
load("props_outside/streetlight", (-10.5, 5.8, 0))
bpy.ops.object.light_add(type='SPOT', location=(-10.5, 5.0, 5.6)); S = bpy.context.object
S.data.energy = 1400; S.data.color = (1, .62, .3); S.data.spot_size = math.radians(95); S.data.spot_blend = .6
load("props_outside/power_pole", (17.0, 5.9, 0))
tree = load("props_outside/tree", (-1.5, 8.5, 0), 20)
dup(tree, (15.0, 9.5, 0), 80); dup(tree, (-27.0, 9.0, 0), 140)
import random; r = random.Random(5)
for k in range(26): dup(tree, (-45 + k*3.6 + r.uniform(-1, 1), 28 + r.uniform(0, 6), 0), r.uniform(0, 360))   # tree line behind the houses
load("props_outside/mailbox", (HERO_X - 3.0, 4.9, 0))
load("props_outside/mailbox", (-6.0, 4.9, 0), 0)
load("props_outside/fire_hydrant", (4.0, 4.9, 0))
load("props_outside/car_parked", (-18.0, 2.6, 0), 90)
load("props_outside/trash_can", (HERO_X + 3.0, 4.9, 0))
bush = load("props_outside/bush", (HERO_X - 2.4, HY - 4.2, 0))
dup(bush, (HERO_X + 2.4, HY - 4.2, 0)); dup(bush, (-4.0, HY - 2.3, 0)); dup(bush, (-8.0, HY - 2.3, 0))
curb = load("props_outside/curb", (0, 4.15, 0))
for x in range(-40, 41):
    if x: dup(curb, (x, 4.15, 0))
load("props_outside/porch_light", (-6.0 + 1.2, HY + 2 - 3.05, 1.9))

# palette texture on everything imported; window glass dark
for m in bpy.data.materials:
    if not m.node_tree: continue
    for n in m.node_tree.nodes:
        if n.type == 'TEX_IMAGE': n.image = pal; n.interpolation = 'Closest'
    if m.name.startswith("palette_glass"):
        b = m.node_tree.nodes.get("Principled BSDF")
        if b: b.inputs["Base Color"].default_value = (.02, .03, .05, 1); b.inputs["Roughness"].default_value = .15
        for n in list(m.node_tree.nodes):
            if n.type == 'TEX_IMAGE': m.node_tree.nodes.remove(n)

# windows: dark glass everywhere, except a dim lived-in glow next door (house_03)
dark = mat("window_dark", (.015, .02, .035), rough=.15); dim = mat("window_dim", (.3, .2, .1), emit=.9, ecol=(1, .62, .3))
for o in bpy.data.objects:
    if o.name.endswith("_windows") or "_windows." in o.name:
        o.data = o.data.copy(); o.data.materials.clear(); o.data.materials.append(dim if o.name.startswith("neighbor_house_03") else dark)

# ---------------- night sky with stars, moonlight ----------------
w = bpy.data.worlds.new("night"); sc.world = w; w.use_nodes = True; nt = w.node_tree; N = nt.nodes
bg = N["Background"]; bg.inputs[1].default_value = 1.0
tc = N.new("ShaderNodeTexCoord"); grad = N.new("ShaderNodeSeparateXYZ"); nt.links.new(tc.outputs["Generated"], grad.inputs[0])
sky = N.new("ShaderNodeValToRGB"); sky.color_ramp.elements[0].position = .5; sky.color_ramp.elements[0].color = (.012, .016, .04, 1)
sky.color_ramp.elements[1].position = .75; sky.color_ramp.elements[1].color = (.002, .003, .012, 1)
nt.links.new(grad.outputs[2], sky.inputs[0])
vor = N.new("ShaderNodeTexVoronoi"); vor.inputs["Scale"].default_value = 350; nt.links.new(tc.outputs["Generated"], vor.inputs["Vector"])
st = N.new("ShaderNodeValToRGB"); st.color_ramp.elements[0].position = 0; st.color_ramp.elements[0].color = (1, 1, 1, 1)
st.color_ramp.elements[1].position = .06; st.color_ramp.elements[1].color = (0, 0, 0, 1)
nt.links.new(vor.outputs["Distance"], st.inputs[0])
mul = N.new("ShaderNodeMath"); mul.operation = 'MULTIPLY'; mul.inputs[1].default_value = 5; nt.links.new(st.outputs[0], mul.inputs[0])
add = N.new("ShaderNodeMix"); add.data_type = 'RGBA'; add.blend_type = 'ADD'; add.inputs[0].default_value = 1
nt.links.new(sky.outputs[0], add.inputs[6]); nt.links.new(mul.outputs[0], add.inputs[7]); nt.links.new(add.outputs[2], bg.inputs[0])
bpy.ops.object.light_add(type='SUN', rotation=(math.radians(55), 0, math.radians(-30))); M = bpy.context.object
M.data.energy = .07; M.data.color = (.55, .65, 1.0); M.data.angle = math.radians(1)

# ---------------- camera ----------------
bpy.ops.object.camera_add(location=(1.0, -9.5, 1.7)); cam = bpy.context.object; sc.camera = cam
cam.rotation_euler = (Vector((1.0, 12, 3.2)) - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.lens = 26

sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = SPP; sc.cycles.use_denoising = True
sc.cycles.max_bounces = 4; sc.view_settings.view_transform = 'AgX'; sc.view_settings.exposure = -.3
sc.render.resolution_x, sc.render.resolution_y = RW, RH; sc.render.filepath = OUT
sc.render.image_settings.file_format = 'PNG'
bpy.ops.render.render(write_still=True)
print("done", OUT)
