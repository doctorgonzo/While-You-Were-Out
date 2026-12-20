"""More burglar takes (art briefs 6, 8, 11, 14): knocked_down, take_photo, fly_drone, grab, grab_hold, held, shove.
Uses the Animator from anim.py. Key poses are captured as bone rotations and blended, so poses built with IK
(feet, hands) can be mixed freely. Character faces -Y; its left is +X. All takes stay on the spot."""
import math, bpy
from mathutils import Vector, Quaternion
from anim import norm, lerp, smooth, arm_dirs

def snap(A, P):
    A.pose(P)
    return {p.name: (p.rotation_quaternion.copy(), p.location.copy()) for p in A.pb}
def blend(a, b, t):
    out = {}
    for k in a:
        qa, la = a[k]; qb, lb = b[k]
        qb2 = qb.copy(); qb2.make_compatible(qa)
        out[k] = (qa.slerp(qb2, t), la.lerp(lb, t))
    return out
def apply(A, S):
    for p in A.pb:
        q, l = S[p.name]; p.rotation_quaternion = q; p.location = l
    A.upd()
def keyed(A, name, frames, fn, loop):
    """fn(frame) -> snapshot. Keys every 2 frames; a loop ends on a copy of frame 0."""
    act = bpy.data.actions.new(name); act.use_fake_user = True
    A.rig.animation_data_create(); A.rig.animation_data.action = act; A.prevq = {}
    for f in list(range(0, frames, 2)) + [frames]:
        apply(A, fn(0 if (loop and f == frames) else f)); A.key(f)
    act.frame_range = (0, frames); act.use_frame_range = True; act.use_cyclic = loop
    return act
def track(keys):
    """keys: [(frame, snapshot)], returns fn(frame) blending with smoothstep between keys."""
    def fn(f):
        for (f0, s0), (f1, s1) in zip(keys, keys[1:]):
            if f0 <= f <= f1: return blend(s0, s1, smooth((f - f0)/(f1 - f0)) if f1 > f0 else 1)
        return keys[-1][1]
    return fn

def make_more(A, ACTDEF):
    ra = A.rest_ankle; hz = A.hips_head.z
    def ank(side, dy=0, dz=0, dx=0):
        r = ra["Left" if side == "L" else "Right"]; return (r.x + dx, r.y + dy, r.z + dz)
    idle0 = ACTDEF["idle"][2](0); walk = ACTDEF["walk"][2]; crouch0 = ACTDEF["crouch_idle"][2](0)
    acts = []

    # ================= knocked_down (2.5 s, once): hit in the head by a paint can while walking =================
    lay = {"Spine": norm(0, 1, .05), "Chest": norm(0, 1, 0), "Neck": norm(0, 1, .1), "Head": norm(.15, 1, .2),
           "LeftUpperLeg": norm(.12, -1, .12), "LeftLowerLeg": norm(.06, -1, -.1), "LeftFoot": norm(.15, -.2, 1),
           "RightUpperLeg": norm(-.15, -1, .05), "RightLowerLeg": norm(-.1, -1, 0), "RightFoot": norm(-.2, -.2, 1),
           "LeftUpperArm": norm(1, .4, .05), "LeftLowerArm": norm(.8, .6, 0),
           "RightUpperArm": norm(-1, .2, 0), "RightLowerArm": norm(-.9, -.3, 0)}
    def lying(head, la=None):
        d = dict(lay); d["Head"] = head
        if la: d.update(la)
        return {"hips": (0, .35, .13 - hz), "hips_rot": (-90, 0, 6), "dirs": d}
    hit = {"hips": (0, .05, -.04), "hips_rot": (-18, 0, -6), "foot_L": ank("L", -.12, .06), "foot_R": ank("R", .2, 0),
           "dirs": {"Spine": norm(0, .3, 1), "Chest": norm(0, .45, 1), "Neck": norm(0, .6, 1), "Head": norm(-.2, 1, .6),
                    **arm_dirs("Left", norm(1, .3, .5), norm(.8, .2, .8)), **arm_dirs("Right", norm(-1, .4, .3), norm(-.7, .3, .8))}}
    falling = {"hips": (0, .25, -.5), "hips_rot": (-55, 0, 4), "foot_L": ank("L", -.35, .3), "foot_R": ank("R", -.15, .15),
               "dirs": {"Spine": norm(0, .7, .7), "Chest": norm(0, .8, .6), "Head": norm(0, .9, .5),
                        **arm_dirs("Left", norm(1, .2, .4), norm(.9, .4, .3)), **arm_dirs("Right", norm(-1, .3, .3), norm(-.9, .3, .2))}}
    sit_up = {"hips": (0, .18, .14 - hz), "hips_rot": (-12, 0, 0),
              "foot_L": (.13, -.42, .09), "foot_R": (-.15, -.34, .09),
              "dirs": {"Spine": norm(0, .25, 1), "Chest": norm(0, .15, 1), "Head": norm(.1, -.25, 1),
                       **arm_dirs("Left", norm(.35, .55, -.75), norm(.1, .35, -.9), norm(0, .3, -1)),
                       **arm_dirs("Right", norm(-.35, .55, -.75), norm(-.1, .35, -.9), norm(0, .3, -1))}}
    kneel = {"hips": (0, .1, -.48), "hips_rot": (20, 0, 0), "foot_L": ank("L", -.28, 0, .04), "foot_R": (-.12, .42, .12),
             "dirs": {"Spine": norm(0, -.3, 1), "Chest": norm(0, -.2, 1), "Head": norm(-.1, -.3, 1),
                      "RightFoot": norm(0, .2, -1),
                      **arm_dirs("Left", norm(.2, -.5, -.85), norm(.05, -.7, -.7)), **arm_dirs("Right", norm(-.3, -.3, -.9), norm(-.1, -.4, -.9))}}
    K = [(0, snap(A, walk(0))), (4, snap(A, hit)), (8, snap(A, falling)), (12, snap(A, lying(norm(0, 1, .1)))),
         (22, snap(A, lying(norm(.45, 1, .3)))), (32, snap(A, lying(norm(-.4, 1, .3), arm_dirs("Right", norm(-.6, .2, .8), norm(-.1, .6, .8))))),
         (42, snap(A, lying(norm(.2, 1, .45)))), (48, snap(A, lying(norm(0, 1, .5)))),
         (58, snap(A, sit_up)), (67, snap(A, kneel)), (75, snap(A, crouch0))]
    acts.append(keyed(A, "knocked_down", 75, track(K), False))

    # ================= take_photo (2 s loop): camera up to the right eye, elbows in =================
    def photo_P(f, hands=True):
        t = f/60*2*math.pi; br = math.sin(t); sw = math.sin(t*.5 + .4)
        P = {"hips": (.006*sw, 0, -.02 + .003*br), "hips_rot": (0, 0, 1.5*sw),
             "foot_L": ank("L", -.06, 0, .05), "foot_R": ank("R", .06, 0, -.05),
             "dirs": {"Spine": norm(0, -.02, 1), "Chest": norm(.01*sw, -.02 - .01*br, 1), "Neck": norm(-.04, -.08, 1),
                      "Head": norm(-.12, -.15, 1)}}                                   # head tipped a little into the camera
        if hands:
            A.pose(P); H = A.pb["Head"].head.copy()
            cam = H + Vector((0, -.17, -.04))                                        # where the game holds the camera
            P["hand_R"] = (tuple(cam + Vector((-.085, .045, -.01))), (-.2, .3, -1))  # elbows in and down
            P["hand_L"] = (tuple(cam + Vector((.085, .045, -.02))), (.2, .3, -1))
            P["dirs"]["RightHand"] = norm(.35, -.6, .5); P["dirs"]["LeftHand"] = norm(-.35, -.6, .5)
        return P
    acts.append(keyed(A, "take_photo", 60, lambda f: snap(A, photo_P(f)), True))

    # ================= fly_drone (3 s loop): controller at the stomach, thumbs on the sticks, head down =================
    def drone_P(f):
        t = f/90*2*math.pi
        lean = math.sin(t)**3                                                        # now and then a small lean to one side
        P = {"hips": (.01*lean, 0, -.025), "hips_rot": (4, 3*lean, 2*lean),
             "foot_L": ank("L", -.04, 0, .06), "foot_R": ank("R", .05, 0, -.06),
             "dirs": {"Spine": norm(.04*lean, -.12, 1), "Chest": norm(.05*lean, -.15, 1),
                      "Neck": norm(0, -.45, 1), "Head": norm(.03*lean, -.75, 1)}}
        A.pose(P); C = A.pb["Chest"].head.copy()
        ctr = C + Vector((.0, -.32, -.27))                                           # the controller, in front of the stomach
        tw = .006*math.sin(t*5); tw2 = .006*math.sin(t*7 + 1)                     # thumbs working the sticks
        P["hand_L"] = (tuple(ctr + Vector((.11, .03, -.01 + tw))), (.5, .4, -1))
        P["hand_R"] = (tuple(ctr + Vector((-.11, .03, -.01 + tw2))), (-.5, .4, -1))
        P["dirs"]["LeftHand"] = norm(-.15, -1, .15 + tw*4); P["dirs"]["RightHand"] = norm(.15, -1, .15 + tw2*4)
        return P
    acts.append(keyed(A, "fly_drone", 90, lambda f: snap(A, drone_P(f)), True))

    # ================= grab_hold (1 s loop): feet planted wide, leaning back, hands on the other's chest =================
    def hold_P(f):
        t = f/30*2*math.pi; j = math.sin(t*2); j2 = math.sin(t*3 + 1)
        P = {"hips": (0, .1 + .01*j, -.12), "hips_rot": (-10 - 2*j, 0, 4*j2),
             "foot_L": ank("L", -.25, 0, .12), "foot_R": ank("R", .22, 0, -.12),
             "dirs": {"Spine": norm(0, .12, 1), "Chest": norm(0, .05 + .03*j, 1), "Head": norm(0, -.2, 1)}}
        hands = Vector((0, -.6 - .03*j, 1.3 + .02*j2))                               # other person's chest, 1 apart
        P["hand_L"] = (tuple(hands + Vector((.11, .05, 0))), (.6, .2, -1)); P["hand_R"] = (tuple(hands + Vector((-.11, .05, .02*j))), (-.6, .2, -1))
        P["dirs"]["LeftHand"] = norm(-.2, -.6, .7); P["dirs"]["RightHand"] = norm(.2, -.6, .7)          # fists closed on the jacket
        return P
    # ================= grab (0.5 s): a lunge, both hands closing on a jacket 0.8 ahead, ending in grab_hold =================
    lunge = {"hips": (0, -.12, -.15), "hips_rot": (18, 0, 0), "foot_L": ank("L", -.45, 0, .1), "foot_R": ank("R", .2, 0, -.1),
             "dirs": {"Spine": norm(0, -.35, 1), "Chest": norm(0, -.3, 1), "Head": norm(0, -.2, 1)},
             "hand_L": ((.11, -.78, 1.3), (.6, .2, -1)), "hand_R": ((-.11, -.78, 1.3), (-.6, .2, -1))}
    reach = {**idle0, "dirs": {k: v for k, v in idle0["dirs"].items() if "Arm" not in k and "Hand" not in k},
             "hand_L": ((.2, -.4, 1.25), (.6, .3, -1)), "hand_R": ((-.2, -.4, 1.25), (-.6, .3, -1))}
    G = [(0, snap(A, idle0)), (5, snap(A, reach)), (10, snap(A, lunge)), (15, snap(A, hold_P(0)))]
    acts.append(keyed(A, "grab", 15, track(G), False))
    acts.append(keyed(A, "grab_hold", 30, lambda f: snap(A, hold_P(f)), True))

    # ================= held (1 s loop): grabbed from the front, twisting to get away, arms up, elbows out =================
    def held_P(f):
        t = f/30*2*math.pi; tw = math.sin(t); j = math.sin(t*2)
        P = {"hips": (.02*tw, .06, -.06), "hips_rot": (-6, 0, 14*tw),
             "foot_L": ank("L", -.1 + .05*tw, 0, .1), "foot_R": ank("R", .15 - .05*tw, 0, -.1),
             "dirs": {"Spine": norm(.05*tw, .08, 1), "Chest": norm(.1*tw, .1, 1), "Head": norm(-.35*tw, -.05, 1)}}
        for side, s in (("Left", 1), ("Right", -1)):
            P["dirs"].update(arm_dirs(side, norm(s*.85, -.25, .45 + .1*j*s), norm(-s*.45, -.35, .82), norm(-s*.2, -.4, .9)))
        return P
    acts.append(keyed(A, "held", 30, lambda f: snap(A, held_P(f)), True))

    # ================= shove (0.5 s): both palms into a chest, hard; lands at 0.15 s; back to idle =================
    load = {"hips": (0, .04, -.07), "hips_rot": (-4, 0, 0), "foot_L": ank("L", -.08, 0, .06), "foot_R": ank("R", .12, 0, -.06),
            "dirs": {"Spine": norm(0, .02, 1), "Head": norm(0, -.15, 1)},
            "hand_L": ((.16, -.3, 1.3), (.9, .4, -.3)), "hand_R": ((-.16, -.3, 1.3), (-.9, .4, -.3))}
    push = {"hips": (0, -.1, -.1), "hips_rot": (14, 0, 0), "foot_L": ank("L", -.35, 0, .08), "foot_R": ank("R", .15, 0, -.08),
            "dirs": {"Spine": norm(0, -.25, 1), "Chest": norm(0, -.2, 1), "Head": norm(0, -.15, 1),
                     "LeftHand": norm(.1, -.25, 1), "RightHand": norm(-.1, -.25, 1)},                 # palms forward, fingers up
            "hand_L": ((.15, -.62, 1.3), (.8, .2, -.5)), "hand_R": ((-.15, -.62, 1.3), (-.8, .2, -.5))}
    S_ = [(0, snap(A, idle0)), (2, snap(A, load)), (4.5, snap(A, push)), (7, snap(A, push)), (15, snap(A, idle0))]
    acts.append(keyed(A, "shove", 15, track(S_), False))
    return acts
