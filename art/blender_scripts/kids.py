"""Kids: the blocky body on the burglar skeleton with a bigger head, exported at 0.64 scale (armature object scale,
so every adult take plays unchanged). kid_boy.fbx, kid_girl.fbx + 10 skins. Run: python3 kids.py <src dir> <out_dir>"""
import sys, os
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
src = open(f"{HERE}/blocky2.py").read()
src = src[:src.index("from rig import export_rigged")]
src = src.replace("def body(female):", "def body(female, kid=False):")
src = src.replace("    # pelvis/belt stay the same size", "    if kid: head_s = 1.36; ua *= 1.12; la_ *= 1.12\n    # pelvis/belt stay the same size")
for a, b in (("1.68), (hw + .001, -hd - .002, 1.75)", "1.6 + .08*head_s), (hw + .001, -hd - .002, 1.6 + .15*head_s)"),
             ("-hd - .008, 1.70), (s*.045 + .02, -hd - .005, 1.73)", "-hd - .008, 1.6 + .1*head_s), (s*.045 + .02, -hd - .005, 1.6 + .13*head_s)"),
             ("-hd - .007, 1.63), (.03, -hd - .004, 1.645)", "-hd - .007, 1.6 + .03*head_s), (.03, -hd - .004, 1.6 + .045*head_s)"),
             ("    if female: bx((-.13, -ch_d - .04", "    if female and not kid: bx((-.13, -ch_d - .04"),
             ("(.045 if female else .006)", "(.045 if female and not kid else .006)"),
             ("(-.075, -ch_d - .006, 1.36) if not female else", "(-.075, -ch_d - .006, 1.36) if not (female and not kid) else"),
             ("(.075, -ch_d - .004, 1.39) if not female else", "(.075, -ch_d - .004, 1.39) if not (female and not kid) else"),
             ('return B.finish("character_female" if female else "burglar", arm)', 'return B.finish(("kid_girl" if female else "kid_boy") if kid else ("character_female" if female else "burglar"), arm)')):
    assert a in src, a; src = src.replace(a, b)
exec(src)
from rig import export_rigged
KS = {"boy": [skin(S1, "6a4020", "c83030", "3a5a9a", "e8e8e8", trim="e8e8e8", ptrim="3a5a9a"),
              skin(S3, "141414", "2a8a4a", "6a5a40", "3a2a1a", accent="f0d020"),
              skin(S2, "c89040", "f0a020", "2a3a6a", "c83030", trim="1a1a1a", accent="1a1a1a"),
              skin(S4, "141414", "4060c0", "c8b890", "e8e8e8", accent="e04040"),
              skin(S5, "a04018", "8a3aa0", "2a2a3a", "1a1a1a", trim="40c0c0", accent="40c0c0")],
      "girl": [skin(S1, "c89040", "e060a0", "3a5a9a", "e8e8e8", trim="ffffff", accent="f0d020"),
               skin(S3, "1a1a1a", "f0d020", "8a3aa0", "e8e8e8", trim="8a3aa0", accent="8a3aa0"),
               skin(S2, "6a3a1a", "40a0c0", "e8e0d0", "c83030", accent="c83030"),
               skin(S4, "141414", "c83030", "1a1a2a", "1a1a1a", trim="e8e8e8", accent="e8e8e8"),
               skin(S5, "e8c060", "60b060", "c8b890", "6a3a1a", accent="e060a0")]}
for g, lst in KS.items():
    for i, d in enumerate(lst, 1):
        d.update(eye_white="ece6d6", brow=d["hair"], ear=d["head"]); write_palette(f"{SK}/kid_{g}_{i:02d}.png", d)
D2 = f"{OUT}/characters"
K = .64   # bake the kid scale into bones, mesh and location keys (FBX drops an armature object scale)
for x in bpy.context.view_layer.objects: x.select_set(False)
arm.select_set(True); bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
for eb in arm.data.edit_bones: eb.head *= K; eb.tail *= K
bpy.ops.object.mode_set(mode='OBJECT')
for a in bpy.data.actions:
    fcs = a.fcurves if hasattr(a, "fcurves") else [fc for l in a.layers for st in l.strips for cb in st.channelbags for fc in cb.fcurves]
    for fc in fcs:
        if fc.data_path.endswith("location"):
            for kp in fc.keyframe_points: kp.co.y *= K; kp.handle_left.y *= K; kp.handle_right.y *= K
if tool: tool.location = tool.location*K; tool.scale = tool.scale*K
for female, n in ((False, "kid_boy"), (True, "kid_girl")):
    m = body(female, kid=True); m.data.transform(Matrix.Scale(K, 4)); bpy.context.view_layer.update()
    export_rigged(f"{D2}/{n}.fbx", [arm, m] + ([tool] if tool else []), anim=True)
    bpy.data.objects.remove(m, do_unlink=True)
