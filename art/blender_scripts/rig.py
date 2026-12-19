"""Rigging helpers for While You Were Out characters."""
import bpy
from mathutils import Vector, kdtree

def build_armature(name, bones):
    """bones: list of (name, head, tail, parent_name or None)."""
    arm = bpy.data.armatures.new(name); ob = bpy.data.objects.new(name, arm)
    bpy.context.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.view_layer.objects: o.select_set(False)
    ob.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = {}
    for n, h, t, p in bones:
        b = arm.edit_bones.new(n); b.head = Vector(h); b.tail = Vector(t)
        if p: b.parent = eb[p]; b.use_connect = (Vector(eb[p].tail) - Vector(h)).length < 1e-5
        eb[n] = b
    bpy.ops.object.mode_set(mode='OBJECT')
    return ob

def bind(mesh, arm):
    """Automatic (heat) weights, then give any unweighted vertex to its nearest bone."""
    for o in bpy.context.view_layer.objects: o.select_set(False)
    mesh.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    groups = {g.index: g.name for g in mesh.vertex_groups}
    segs = [(b.name, arm.matrix_world @ b.head_local, arm.matrix_world @ b.tail_local) for b in arm.data.bones]
    fixed = 0
    for v in mesh.data.vertices:
        if sum(g.weight for g in v.groups) > 0.01: continue
        co = mesh.matrix_world @ v.co; best = None
        for n, h, t in segs:
            d = t - h; s = max(0, min(1, (co - h).dot(d) / d.length_squared))
            dist = (co - (h + d*s)).length
            if best is None or dist < best[0]: best = (dist, n)
        vg = mesh.vertex_groups.get(best[1]) or mesh.vertex_groups.new(name=best[1])
        vg.add([v.index], 1.0, 'REPLACE'); fixed += 1
    return fixed

def prep_for_unity(objs):
    """Make nested / rigged exports import into Unity at rotation 0 without 'Bake Axis Conversion'.
    Each object's data is turned to Y-up and its transform counter-rotated, so after the exporter's
    axis conversion every object (root and children) carries rotation 0. World placement is unchanged,
    and bone-relative animation keys stay valid because the whole rest skeleton turns together."""
    import math
    from mathutils import Matrix
    R = Matrix.Rotation(-math.pi/2, 4, 'X'); Ri = R.inverted()
    def depth(o):
        d = 0
        while o.parent: o = o.parent; d += 1
        return d
    objs = sorted(objs, key=depth)
    bpy.context.view_layer.update()
    worlds = {o.name: o.matrix_world.copy() for o in objs}
    for o in objs:
        if o.get("_unity_prepped"): continue
        if o.type == 'MESH':
            o.data.transform(R)
        elif o.type == 'ARMATURE':
            for x in bpy.context.view_layer.objects: x.select_set(False)
            o.select_set(True); bpy.context.view_layer.objects.active = o
            bpy.ops.object.mode_set(mode='EDIT')
            for eb in o.data.edit_bones: eb.transform(R)
            bpy.ops.object.mode_set(mode='OBJECT')
        if o.type == 'EMPTY' and o.parent_type == 'BONE':
            o.matrix_world = worlds[o.name]                      # keep its world placement
        else:
            o.matrix_world = worlds[o.name] @ Ri
        o["_unity_prepped"] = True
        bpy.context.view_layer.update()

def export_rigged(path, objs, anim=False):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True,
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False,
        axis_forward='-Z', axis_up='Y', object_types={'ARMATURE', 'MESH', 'EMPTY'}, mesh_smooth_type='FACE',
        add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
        armature_nodetype='NULL', bake_anim=anim, bake_anim_use_all_actions=anim,
        bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0, bake_anim_step=1.0, path_mode='STRIP')
