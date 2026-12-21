"""Police takes on the blocky burglar skeleton (shared by every person): officer takes and busted-burglar takes.
Exports police_anims.fbx: the male blocky body + rig with ONLY the new takes (same bone names as burglar.fbx and
character_female.fbx, so the clips play on any person).  Run: python3 police_anims.py <burglar.fbx> <out_dir>"""
import sys, os, math, copy
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
SRC, OUT = sys.argv[-2], sys.argv[-1]
import bpy
from mathutils import Vector
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
tool = next((o for o in bpy.data.objects if o.type == 'EMPTY' and o.name.startswith("tool")), None)
if rig.animation_data:
    rig.animation_data.action = None
    for t in list(rig.animation_data.nla_tracks): rig.animation_data.nla_tracks.remove(t)
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
import anim, anim2
from anim import norm, arm_dirs, smooth
from anim2 import snap, keyed, track
A = anim.Animator(rig)
_, ACTDEF = anim.make_all(A)
for a in list(bpy.data.actions): bpy.data.actions.remove(a)       # keep only what we make below
ra = A.rest_ankle
def ank(side, dy=0, dz=0, dx=0):
    r = ra["Left" if side == "L" else "Right"]; return (r.x + dx, r.y + dy, r.z + dz)
idleP = ACTDEF["idle"][2]; walkP = ACTDEF["walk"][2]
def with_(P, **dirs_over):
    Q = copy.deepcopy(P); Q.setdefault("dirs", {}).update(dirs_over.get("dirs", {}))
    for k, v in dirs_over.items():
        if k != "dirs": Q[k] = v
    return Q
# arm poses (character faces -Y, its left is +X)
HANDS_UP = {**arm_dirs("Left", norm(.55, 0, .85), norm(.1, -.1, 1)), **arm_dirs("Right", norm(-.55, 0, .85), norm(-.1, -.1, 1))}
CUFFED = {**arm_dirs("Left", norm(.22, .3, -1), norm(-.75, .55, -.3)), **arm_dirs("Right", norm(-.22, .3, -1), norm(.75, .55, -.3))}
FLASH = {**arm_dirs("Right", norm(-.15, -.3, -.94), norm(-.05, -1, -.12)), **arm_dirs("Left", norm(.15, -.5, -.85), norm(.1, -.3, -.9))}   # elbow bent, light at the hip, pointed ahead
FLASH2 = {**arm_dirs("Right", norm(-.2, -.6, -.75), norm(.2, -1, .5)), **arm_dirs("Left", norm(.2, -.6, -.75), norm(-.45, -1, .45))}   # two-handed, held up at the chest
POINT = {**arm_dirs("Right", norm(-.1, -1, .1), norm(0, -1, .1)), **arm_dirs("Left", norm(.3, -.2, -1), norm(.15, -.1, -1))}
RADIO = {**arm_dirs("Left", norm(.15, -.6, -.75), norm(-.55, -.4, .75)), **arm_dirs("Right", norm(-.25, .05, -1), norm(-.15, -.05, -1))}
REACH = {**arm_dirs("Left", norm(.2, -1, -.6), norm(-.25, -1, -.15)), **arm_dirs("Right", norm(-.2, -1, -.6), norm(.25, -1, -.15))}
TWIST = {**arm_dirs("Left", norm(.15, -1, -.7), norm(-.45, -.85, -.2)), **arm_dirs("Right", norm(-.15, -1, -.7), norm(.45, -.85, -.2))}
def P_idle(f, arms, lean=0): P = with_(idleP(f), dirs=arms); P["hips_rot"] = (lean, 0, 0); return P
acts = []
# ---------- the burglar's side ----------
acts.append(keyed(A, "hands_up", 60, lambda f: snap(A, P_idle(f, HANDS_UP)), True))
acts.append(keyed(A, "cuffed_idle", 60, lambda f: snap(A, P_idle(f, CUFFED, 6)), True))
acts.append(keyed(A, "cuffed_walk", 30, lambda f: snap(A, with_(walkP(f), dirs=CUFFED)), True))
s0 = snap(A, P_idle(0, {})); s1 = snap(A, P_idle(0, HANDS_UP)); s2 = snap(A, P_idle(0, CUFFED, 6))
acts.append(keyed(A, "give_up", 30, track([(0, s0), (12, s1), (30, s1)]), False))                  # idle -> hands up
acts.append(keyed(A, "get_cuffed", 75, track([(0, s1), (25, s1), (45, s2), (75, s2)]), False))       # hands up -> behind the back
# ---------- officer ----------
acts.append(keyed(A, "flashlight_idle", 60, lambda f: snap(A, P_idle(f, FLASH)), True))
acts.append(keyed(A, "flashlight_walk", 30, lambda f: snap(A, with_(walkP(f), dirs=FLASH)), True))
acts.append(keyed(A, "flashlight_aim", 60, lambda f: snap(A, P_idle(f, FLASH2, -4)), True))
acts.append(keyed(A, "freeze_point", 40, track([(0, s0), (8, snap(A, P_idle(0, POINT, -5))), (40, snap(A, P_idle(0, POINT, -5)))]), False))
acts.append(keyed(A, "radio_talk", 90, lambda f: snap(A, P_idle(f, RADIO)), True))
r0 = snap(A, P_idle(0, REACH, -14)); r1 = snap(A, P_idle(0, TWIST, -14))
acts.append(keyed(A, "cuff_suspect", 75, track([(0, s0), (18, r0), (32, r1), (42, r0), (52, r1), (62, r0), (75, s0)]), False))
print("takes:", [a.name for a in acts])
for a in acts:
    tr = rig.animation_data.nla_tracks.new(); tr.name = a.name; tr.strips.new(a.name, 0, a); tr.mute = True
rig.animation_data.action = None
from rig import export_rigged
os.makedirs(f"{OUT}/characters", exist_ok=True)
export_rigged(f"{OUT}/characters/police_anims.fbx", [rig] + meshes + ([tool] if tool else []), anim=True)
