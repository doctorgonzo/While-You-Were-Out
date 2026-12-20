"""Render exported FBX files in a grid, three-quarter view, to check them from the files themselves.
Usage: python3 grid_preview.py out.png palette.png cols cell_size file1.fbx ..."""
import sys, bpy, math
from mathutils import Vector
out, pal, cols, cell, files = sys.argv[1], sys.argv[2], int(sys.argv[3]), float(sys.argv[4]), sys.argv[5:]
bpy.ops.wm.read_factory_settings(use_empty=True)
img = bpy.data.images.load(pal)
rows = math.ceil(len(files)/cols)
for i, f in enumerate(files):
    b = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=f)
    for o in set(bpy.data.objects) - b:
        if o.parent is None: o.location += Vector(((i % cols - (cols - 1)/2)*cell, (i // cols - (rows - 1)/2)*cell, 0))
for m in bpy.data.materials:
    if m.node_tree:
        for n in m.node_tree.nodes:
            if n.type == 'TEX_IMAGE': n.image = img; n.interpolation = 'Closest'
sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 16; sc.cycles.use_denoising = True
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.65, .67, .72, 1)
bpy.ops.object.light_add(type='SUN', rotation=(0.7, 0.2, 0.6)); bpy.context.object.data.energy = 3
bpy.ops.mesh.primitive_plane_add(size=500, location=(0, 0, -.001))
span = max(cols, rows)*cell
bpy.ops.object.camera_add(location=(-span*.55, -span*1.0, span*.75)); c = bpy.context.object; sc.camera = c
c.rotation_euler = (Vector((0, 0, cell*.15)) - c.location).to_track_quat('-Z', 'Y').to_euler(); c.data.lens = 40
sc.render.resolution_x, sc.render.resolution_y = 1600, 1000; sc.render.filepath = out
bpy.ops.render.render(write_still=True)
