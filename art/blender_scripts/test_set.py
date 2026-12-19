"""While You Were Out - test set (floor, wall, corner post, doorway + door).
Run:  python3 test_set.py <out_dir>   (needs the `bpy` module, Blender 4.x+)
Follows modeling-spec.md: 1 unit = 1 m, front faces -Y, Unity export -Z forward / Y up."""
import bpy, bmesh, os, sys, math
import numpy as np
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import setup, suv as swatch_uv
M = setup(OUT)["palette"]

# ---------- box builder: colors per side ----------
SIDES = {(1,0,0):"+x", (-1,0,0):"-x", (0,1,0):"+y", (0,-1,0):"-y", (0,0,1):"+z", (0,0,-1):"-z"}
def box(bm, lo, hi, colors, default):
    (x0,y0,z0),(x1,y1,z1) = lo, hi
    v = [bm.verts.new((x, y, z)) for x in (x0,x1) for y in (y0,y1) for z in (z0,z1)]
    uv = bm.loops.layers.uv.verify()
    quads = {"-x":(0,1,3,2), "+x":(4,6,7,5), "-y":(0,4,5,1), "+y":(2,3,7,6), "-z":(0,2,6,4), "+z":(1,5,7,3)}
    for side, q in quads.items():
        if colors.get(side) == "skip": continue
        f = bm.faces.new([v[i] for i in q])
        for l in f.loops: l[uv].uv = swatch_uv(colors.get(side, default))
    return v

def obj(name, build):
    me = bpy.data.meshes.new(name); bm = bmesh.new(); build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free(); me.materials.append(M)
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob

T, H = 0.2, 3.0          # wall thickness, story height
BB = 0.10                # baseboard band height

# floor tile: 1x1x0.2, pivot on the walking surface (top at z=0)
floor = obj("floor_plain", lambda bm: box(bm, (-.5,-.5,-.2), (.5,.5,0),
            {"+z":"carpet", "-z":"ceiling"}, "slab"))

# wall: 1 x 0.2 x 3, pivot bottom center, both sides visible.
# Baseboard is a colored band, not extra depth, so the edges stay exactly on size.
def wall_body(bm, x0, x1, z0, z1, ends="paint"):
    if z0 < BB:
        box(bm, (x0,-T/2,z0), (x1,T/2,BB), {"+z":"skip","-z":"skip","-x":ends,"+x":ends}, "trim")
        z0 = BB; bottom = "skip"
    else:
        bottom = "trim"
    box(bm, (x0,-T/2,z0), (x1,T/2,z1), {"-z":bottom, "-x":ends, "+x":ends, "+z":"paint"}, "paint")
wall = obj("wall_plain", lambda bm: wall_body(bm, -.5, .5, 0, H))

# corner post: 0.24 x 0.24 x 3, pivot bottom center
post = obj("post_corner", lambda bm: box(bm, (-.12,-.12,0), (.12,.12,H), {}, "post"))

# doorway: 1 x 0.2 x 3, opening 0.7 wide x 2.1 tall; jambs and header faces in trim color
OW, OH = 0.7, 2.1
def doorway(bm):
    wall_body(bm, -.5, -OW/2, 0, OH, ends="paint")
    wall_body(bm,  OW/2, .5, 0, OH, ends="paint")
    box(bm, (-.5,-T/2,OH), (.5,T/2,H), {"-z":"trim","-x":"paint","+x":"paint"}, "paint")
    # recolor jamb faces (the sides facing into the opening) to trim
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(abs(c.x) - OW/2) < 1e-4 and c.z < OH:
            for l in f.loops: l[uv].uv = swatch_uv("trim")
dw = obj("doorway_plain", doorway)

# door: 0.7 x 0.05 x 2.1, pivot at the hinge line (bottom), door extends along +x
DT = 0.05
def door(bm):
    box(bm, (0,-DT/2,0), (OW,DT/2,OH), {}, "door")
    for y in (-DT/2 - .008, DT/2):            # two recessed-look panels each side
        for z0, z1 in ((0.2, 0.95), (1.1, 1.9)):
            box(bm, (0.12, y, z0), (OW-0.12, y+.008, z1), {}, "door_dark")
    for y in (-DT/2 - .05, DT/2):             # knob, both sides
        box(bm, (OW-0.11, y, 0.95), (OW-0.05, y+.05, 1.01), {}, "brass")
dr = obj("door_plain", door)
dr.parent = dw; dr.location = (-OW/2, 0, 0)   # hinge on the left jamb, centered in wall

# ---------- report + export ----------
def tris(ob):
    ob.data.calc_loop_triangles(); return len(ob.data.loop_triangles)
for ob in (floor, wall, post, dw, dr):
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    size = [round(max(p[i] for p in bb) - min(p[i] for p in bb), 3) for i in range(3)]
    print(f"{ob.name:15s} tris={tris(ob):4d} size(x,y,z)={size}")

def export(name, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f"{OUT}/{name}.fbx", use_selection=True,
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
        axis_forward='-Z', axis_up='Y', object_types={'MESH'}, mesh_smooth_type='FACE',
        path_mode='STRIP', use_custom_props=False)
export("floor_plain", [floor]); export("wall_plain", [wall])
export("post_corner", [post]);  export("doorway_plain", [dw, dr])

# ---------- preview: a 2x2 room assembled on the grid ----------
def place(src, loc, rz=0, child_rot=None):
    o = src.copy(); [setattr(c,'parent',None) for c in []]; bpy.context.collection.objects.link(o)
    o.location = loc; o.rotation_euler.z = rz; o.hide_render = False
    if child_rot is not None:
        d = dr.copy(); bpy.context.collection.objects.link(d)
        d.parent = o; d.location = (-OW/2, 0, 0); d.rotation_euler.z = child_rot; d.hide_render = False
    return o
for o in (floor, wall, post, dw, dr): o.hide_render = True
for x in (0.5, 1.5):
    for y in (0.5, 1.5): place(floor, (x, y, 0))
place(wall, (0.5, 0, 0)); place(dw, (1.5, 0, 0), 0, child_rot=math.radians(-70))  # front, door ajar
place(wall, (0, 0.5, 0), math.pi/2); place(wall, (0, 1.5, 0), math.pi/2)        # left
place(wall, (0.5, 2, 0)); place(wall, (1.5, 2, 0))                               # back
for x in (0, 1, 2):
    for y in (0, 2): place(post, (x, y, 0))
place(post, (0, 1, 0))
bpy.ops.mesh.primitive_cylinder_add(radius=0.25, depth=1.8, location=(2.55, 0.5, 0.9))  # 1.8 m player
bpy.ops.mesh.primitive_plane_add(size=14, location=(1, 1, -0.201))
bpy.ops.object.camera_add(location=(5.6, -5.4, 5.2)); cam = bpy.context.object
cam.rotation_euler = (Vector((1.1, 0.9, 0.9)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
sc = bpy.context.scene; sc.camera = cam
bpy.ops.object.light_add(type='SUN', rotation=(0.7, 0.25, 0.9)); bpy.context.object.data.energy = 3
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.55, 0.62, 1)
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 24
sc.render.resolution_x, sc.render.resolution_y = 1200, 900
sc.render.filepath = f"{OUT}/preview.png"; bpy.ops.render.render(write_still=True)
