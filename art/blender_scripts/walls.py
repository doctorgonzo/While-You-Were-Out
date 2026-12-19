import bpy, bmesh, random, os, sys
from mathutils import Vector

OUT = sys.argv[-1]
H = 2.5  # wall height (m)
random.seed(7)

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def mat(name, rgb, rough=0.8, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1)
    return m

def box(bm, center, size, mi):
    cx, cy, cz = center; sx, sy, sz = (s / 2 for s in size)
    vs = [bm.verts.new((cx + x * sx, cy + y * sy, cz + z * sz))
          for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
    for f in [(0,1,3,2),(4,6,7,5),(0,4,5,1),(2,3,7,6),(0,2,6,4),(1,5,7,3)]:
        face = bm.faces.new([vs[i] for i in f]); face.material_index = mi

def make(name, build, mats):
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    # smart UV project for texturing later
    bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.cube_project(cube_size=1.0); bpy.ops.object.mode_set(mode='OBJECT')
    ob.select_set(False)
    return ob

import math
def four_sides(bm, face_fn):
    """Build detail for the +Y face, then copy it rotated to all 4 sides."""
    for k in range(4):
        before = set(bm.verts)
        face_fn(bm)
        new = [v for v in bm.verts if v not in before]
        bmesh.ops.rotate(bm, verts=new, cent=(0,0,0),
            matrix=__import__('mathutils').Matrix.Rotation(k*math.pi/2, 3, 'Z'))
C = 0.88  # core size; details fill out to the 0.5 tile edge

def wood(bm):
    box(bm, (0, 0, H/2), (C, C, H), 0)
    n = 9; ph = H / n
    def side(bm):
        for i in range(n):
            box(bm, (0, 0.47, ph*i + ph/2), (0.86, 0.06, ph*0.88), 1)
        for x in (-0.46, 0.46):                       # corner posts
            box(bm, (x, 0.46, H/2), (0.08, 0.08, H), 0)
    four_sides(bm, side)

def brick(bm):
    box(bm, (0, 0, (H-0.08)/2), (C, C, H-0.08), 1)
    rows = 20; bh = (H-0.08) / rows
    def side(bm):
        for r in range(rows):
            z = bh*r + bh/2; shift = 0.125 if r % 2 else 0
            for k in range(5):
                x0 = -0.5 + shift + 0.25*k
                a, b2 = max(x0, -0.44), min(x0 + 0.25, 0.44)
                if b2 - a < 0.03: continue
                mi = 0 if random.random() > 0.2 else 2
                box(bm, ((a+b2)/2, 0.47, z), (b2 - a - 0.02, 0.06, bh - 0.022), mi)
        box(bm, (0.47, 0.47, (H-0.08)/2), (0.06, 0.06, H-0.08), 1)   # corner quoin
    four_sides(bm, side)
    box(bm, (0, 0, H - 0.04), (1, 1, 0.08), 1)

def steel(bm):
    box(bm, (0, 0, H/2), (C, C, H - 0.2), 0)
    def side(bm):
        for z0, z1 in ((0.1, 1.22), (1.28, 2.4)):
            box(bm, (0, 0.465, (z0+z1)/2), (0.8, 0.03, z1-z0), 1)
            for x in (-0.34, 0.34):
                for z in (z0 + 0.07, z1 - 0.07):
                    box(bm, (x, 0.485, z), (0.04, 0.03, 0.04), 2)
        box(bm, (0, 0.47, 1.25), (0.88, 0.06, 0.06), 0)
        box(bm, (0.47, 0.47, H/2), (0.06, 0.06, H), 0)               # corner angle
    four_sides(bm, side)
    box(bm, (0, 0, 0.05), (1, 1, 0.1), 0); box(bm, (0, 0, H - 0.05), (1, 1, 0.1), 0)

reset()
SETS = {
  "Wall_Wood":  (wood,  [mat("M_WoodFrame", (0.30, 0.18, 0.09)), mat("M_WoodPlank", (0.52, 0.34, 0.18))]),
  "Wall_Brick": (brick, [mat("M_Brick", (0.55, 0.22, 0.15)), mat("M_Mortar", (0.62, 0.58, 0.52)),
                         mat("M_BrickDark", (0.40, 0.16, 0.11))]),
  "Wall_Steel": (steel, [mat("M_SteelFrame", (0.25, 0.27, 0.29), 0.5, 1), mat("M_SteelPlate", (0.45, 0.47, 0.50), 0.45, 1),
                         mat("M_Rivet", (0.65, 0.66, 0.68), 0.3, 1)]),
}
os.makedirs(OUT, exist_ok=True)
objs = []
for name, (fn, mats) in SETS.items():
    ob = make(name, fn, mats); objs.append(ob)
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f"{OUT}/{name}.fbx", use_selection=True,
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
        axis_forward='-Z', axis_up='Y', object_types={'MESH'}, mesh_smooth_type='FACE')
    print(name, len(ob.data.polygons), "faces", [round(d, 3) for d in ob.dimensions])

# ---- preview render ----
for i, ob in enumerate(objs): ob.location.x = (i - 1) * 1.6
bpy.ops.object.camera_add(location=(5.5, -7.5, 5.5)); cam = bpy.context.object
cam.rotation_euler = (Vector((0, 0, 1.1)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
bpy.context.scene.camera = cam
bpy.ops.object.light_add(type='SUN', rotation=(0.8, 0.2, 0.6))
sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device='CPU'; sc.cycles.samples = 24
bpy.data.lights[0].energy = 2.5
w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (0.55,0.58,0.62,1)
bpy.ops.mesh.primitive_plane_add(size=12)
sc.render.resolution_x, sc.render.resolution_y = 1400, 800
sc.render.film_transparent = False
sc.render.filepath = f"{OUT}/preview.png"; bpy.ops.render.render(write_still=True)
