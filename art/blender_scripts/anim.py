"""Procedural animation for the burglar rig.
Poses are described in armature space (character faces -Y, up +Z, the character's left is +X):
  hips      : (dx, dy, dz) offset of the pelvis
  hips_rot  : (rx, ry, rz) degrees; rx < 0 leans back, rx > 0 leans forward
  foot_L/R  : ankle target (absolute, armature space) -> two-bone leg IK, knees point forward
  dirs      : {bone: direction} aim a bone (armature space)
"""
import bpy, math
from mathutils import Vector, Matrix, Quaternion, Euler

FPS = 30
DRIVE_ORIGIN = (.42, -.80, .55)   # where the burglar pivot goes in van space for sit_drive (on the cab floor, under the driver seat)

class Animator:
    def __init__(self, rig):
        self.rig = rig; self.pb = rig.pose.bones
        for p in self.pb: p.rotation_mode = 'QUATERNION'
        b = rig.data.bones
        self.rest_ankle = {s: b[f"{s}LowerLeg"].tail_local.copy() for s in ("Left", "Right")}
        self.L1 = {s: b[f"{s}UpperLeg"].length for s in ("Left", "Right")}
        self.L2 = {s: b[f"{s}LowerLeg"].length for s in ("Left", "Right")}
        self.hips_head = b["Hips"].head_local.copy()
        self.order = [x.name for x in self._walk(b["Hips"])]
        self.prevq = {}

    def _walk(self, bone):
        yield bone
        for c in bone.children: yield from self._walk(c)

    def upd(self): bpy.context.view_layer.update()

    def aim(self, name, d):
        p = self.pb[name]; m = p.matrix.copy()
        cur = m.col[1].xyz.normalized(); D = cur.rotation_difference(Vector(d).normalized())
        r = D.to_matrix() @ m.to_3x3()
        n = r.to_4x4(); n.translation = m.translation
        p.matrix = n; self.upd()

    def leg_ik(self, side, F):
        H = self.pb[f"{side}UpperLeg"].head.copy(); F = Vector(F)
        L1, L2 = self.L1[side], self.L2[side]
        d = F - H; dist = min(d.length, (L1 + L2) * .999); dh = d.normalized()
        a = (L1*L1 - L2*L2 + dist*dist) / (2*dist); h = math.sqrt(max(0, L1*L1 - a*a))
        fwd = Vector((0, -1, 0)); n = (fwd - dh * fwd.dot(dh))
        n = n.normalized() if n.length > 1e-6 else Vector((0, -1, 0))
        K = H + dh*a + n*h; Fp = H + dh*dist
        self.aim(f"{side}UpperLeg", K - H); self.aim(f"{side}LowerLeg", Fp - K)

    def arm_ik(self, side, W, pole):
        """Two-bone arm IK: put the wrist at W, elbow bending toward 'pole' (a direction)."""
        S = self.pb[f"{side}UpperArm"].head.copy(); W = Vector(W)
        L1 = self.pb[f"{side}UpperArm"].bone.length; L2 = self.pb[f"{side}LowerArm"].bone.length
        d = W - S; dist = min(d.length, (L1 + L2)*.999); dh = d.normalized()
        a = (L1*L1 - L2*L2 + dist*dist)/(2*dist); h = math.sqrt(max(0, L1*L1 - a*a))
        pv = Vector(pole); n = pv - dh*pv.dot(dh); n = n.normalized() if n.length > 1e-6 else Vector((0, 0, -1))
        E = S + dh*a + n*h; Wp = S + dh*dist
        self.aim(f"{side}UpperArm", E - S); self.aim(f"{side}LowerArm", Wp - E)

    def pose(self, P):
        for p in self.pb: p.matrix_basis = Matrix.Identity(4)
        self.upd()
        hp = self.pb["Hips"]; m = hp.matrix.copy()
        rx, ry, rz = [math.radians(v) for v in P.get("hips_rot", (0, 0, 0))]
        R = Euler((rx, ry, rz), 'XYZ').to_matrix()
        n = (R @ m.to_3x3()).to_4x4(); n.translation = self.hips_head + Vector(P.get("hips", (0, 0, 0)))
        hp.matrix = n; self.upd()
        dirs = P.get("dirs", {})
        for name in self.order:
            if name == "Hips": continue
            for side in ("Left", "Right"):
                if name == f"{side}UpperLeg" and f"foot_{side[0]}" in P:
                    self.leg_ik(side, P[f"foot_{side[0]}"])
                if name == f"{side}UpperArm" and f"hand_{side[0]}" in P:
                    wrist, pole = P[f"hand_{side[0]}"]
                    self.arm_ik(side, wrist, pole)
            if name in dirs: self.aim(name, dirs[name])
        for side in ("Left", "Right"):                       # keep feet level unless told otherwise
            if f"{side}Foot" not in dirs: self.aim(f"{side}Foot", (0, -1, -.3))

    def key(self, frame):
        for p in self.pb:
            q = p.rotation_quaternion.copy()
            if p.name in self.prevq: q.make_compatible(self.prevq[p.name])
            p.rotation_quaternion = q; self.prevq[p.name] = q
            p.keyframe_insert("rotation_quaternion", frame=frame)
            if p.name == "Hips": p.keyframe_insert("location", frame=frame)

    def action(self, name, frames, fn, loop):
        """fn(frame) -> pose dict. Samples every 2 frames; a loop ends on a copy of frame 0."""
        act = bpy.data.actions.new(name); act.use_fake_user = True
        self.rig.animation_data_create(); self.rig.animation_data.action = act
        self.prevq = {}
        for f in list(range(0, frames, 2)) + [frames]:
            self.pose(fn(0 if (loop and f == frames) else f)); self.key(f)
        act.frame_range = (0, frames); act.use_frame_range = True; act.use_cyclic = loop
        return act

# ---------------------------------------------------------------- the moves
def norm(*v): return Vector(v).normalized()
def lerp(a, b, t): return a + (b - a) * t
def smooth(t): t = max(0, min(1, t)); return t*t*(3 - 2*t)

def arm_dirs(s_name, up, low, hand=None):
    d = {f"{s_name}UpperArm": up, f"{s_name}LowerArm": low}
    if hand is not None: d[f"{s_name}Hand"] = hand
    return d

def make_all(A):
    ra = A.rest_ankle
    def ank(side, dy=0, dz=0, dx=0):
        r = ra["Left" if side == "L" else "Right"]; return (r.x + dx, r.y + dy, r.z + dz)
    S = {"L": 1, "R": -1}

    def hanging(t_swing, side_name, s, bend=18, out=.12):
        a = math.radians(t_swing)
        up = norm(s*out, -math.sin(a), -math.cos(a))
        b = math.radians(t_swing + bend)
        low = norm(s*out*.5, -math.sin(b), -math.cos(b))
        return arm_dirs(side_name, up, low)

    # ---- idle (2 s loop): breathing, small weight shift
    def idle(f):
        t = f / 60 * 2*math.pi
        P = {"hips": (.012*math.sin(t), 0, -.02 + .004*math.sin(2*t)),
             "foot_L": ank("L", 0, 0, .03), "foot_R": ank("R", 0, 0, -.03),
             "dirs": {"Spine": norm(0, -.03, 1), "Chest": norm(0, -.02 - .015*math.sin(2*t), 1),
                      "Head": norm(.05*math.sin(t*.5), -.08, 1)}}
        for side, s in (("Left", 1), ("Right", -1)):
            P["dirs"].update(hanging(2 + 2*math.sin(t + s), side, s, bend=12, out=.17))
        return P

    # ---- gait used by walk / run / crouch walk / carry walk
    def gait(f, N, stride, lift, base, bob, lean, arm_amp, arm_bend, arms=True, out=.13):
        t = (f % N) / N
        P = {"dirs": {}}
        for side, ph in (("L", 0), ("R", .5)):
            u = (t + ph) % 1
            if u < .5:
                y = lerp(-stride/2, stride/2, u/.5); z = 0                      # stance: foot slides back
            else:
                v = (u - .5)/.5; y = lerp(stride/2, -stride/2, smooth(v)); z = lift*math.sin(math.pi*v)
            P[f"foot_{side}"] = ank(side, y, z)
            if u >= .5: P["dirs"][f"{'Left' if side == 'L' else 'Right'}Foot"] = norm(0, -1, -.3 - .6*math.sin(math.pi*(u-.5)/.5))
        P["hips"] = (0, 0, base + bob*abs(math.sin(2*math.pi*t)))
        P["hips_rot"] = (lean, 0, 6*math.sin(2*math.pi*t))
        P["dirs"]["Spine"] = norm(0, -math.sin(math.radians(lean*.6)), 1)
        P["dirs"]["Head"] = norm(0, -.05, 1)
        if arms:
            for side, s, ph in (("Left", 1, .5), ("Right", -1, 0)):
                P["dirs"].update(hanging(arm_amp*math.cos(2*math.pi*(t + ph)) + lean*.3, side, s, arm_bend, out))
        return P

    walk = lambda f: gait(f, 30, .50, .10, -.055, .03, 4, 20, 18)
    run  = lambda f: gait(f, 20, .85, .26, -.10, .06, 14, 38, 75)
    cwalk = lambda f: {**(g := gait(f, 40, .34, .07, -.40, .015, 26, 10, 40)),
                       "dirs": {**g["dirs"], "Head": norm(0, -.45, 1), "Chest": norm(0, -.25, 1)}}

    def carry(f):
        P = gait(f, 34, .38, .07, -.05, .02, -3, 0, 0, arms=False)
        for side, s in (("Left", 1), ("Right", -1)):
            P["dirs"].update(arm_dirs(side, norm(s*.22, -.85, -.48), norm(-s*.42, -.88, .18), norm(-s*.3, -.95, 0)))
        return P

    def crouch_idle(f):
        t = f / 60 * 2*math.pi
        P = {"hips": (0, .04, -.40 + .006*math.sin(2*t)), "hips_rot": (24, 0, 0),
             "foot_L": ank("L", -.12, 0, .04), "foot_R": ank("R", .10, 0, -.04),
             "dirs": {"Spine": norm(0, -.38, 1), "Chest": norm(0, -.3, 1), "Head": norm(.08*math.sin(t*.5), -.4, 1)}}
        for side, s in (("Left", 1), ("Right", -1)):
            P["dirs"].update(arm_dirs(side, norm(s*.2, -.55, -.8), norm(s*.05, -.9, -.4)))
        return P

    # ---- jump (0.8 s): crouch, launch, tuck, land
    J = [(0, -.02, 0, 0, -5), (6, -.26, 0, 0, 30), (10, .05, .05, 0, -30), (14, .34, .30, 0, 10),
         (19, -.22, 0, 0, 35), (24, -.02, 0, 0, -5)]
    def jump(f):
        for (f0, h0, k0, _, a0), (f1, h1, k1, _, a1) in zip(J, J[1:]):
            if f0 <= f <= f1:
                t = smooth((f - f0)/(f1 - f0)); h = lerp(h0, h1, t); k = lerp(k0, k1, t); a = lerp(a0, a1, t); break
        P = {"hips": (0, 0, h), "hips_rot": (max(0, -h)*30, 0, 0),
             "foot_L": ank("L", -.03, max(0, h) * .5 + k*.4), "foot_R": ank("R", .03, max(0, h) * .5 + k*.4),
             "dirs": {"Head": norm(0, -.1, 1)}}
        for side, s in (("Left", 1), ("Right", -1)):
            ang = math.radians(a)
            P["dirs"].update(arm_dirs(side, norm(s*.25, -math.sin(ang), -math.cos(ang)), norm(s*.1, -math.sin(ang + .5), -math.cos(ang + .5))))
        return P

    # ---- swing (0.4 s): ready, overhead, strike, follow-through (right hand holds the tool)
    SW = [(0,  norm(-.15, -.8, -.6), norm(-.05, -.9, .1), -2, 0),
          (5,  norm(-.18, .25, 1),   norm(-.08, .75, .65), -10, 18),
          (8,  norm(-.12, -.98, .05), norm(-.04, -.85, -.5), 16, -10),
          (12, norm(-.1, -.55, -.83), norm(0, -.35, -.94), 20, -16)]
    def swing(f):
        for a, b in zip(SW, SW[1:]):
            if a[0] <= f <= b[0]:
                t = smooth((f - a[0])/(b[0] - a[0]))
                up = a[1].slerp(b[1], t) if hasattr(a[1], 'slerp') else lerp(a[1], b[1], t).normalized()
                low = lerp(a[2], b[2], t).normalized(); lean = lerp(a[3], b[3], t); tw = lerp(a[4], b[4], t); break
        P = {"hips": (0, 0, -.08), "hips_rot": (lean*.5, 0, tw),
             "foot_L": ank("L", -.22, 0, .02), "foot_R": ank("R", .18, 0, -.02),
             "dirs": {"Spine": norm(0, -math.sin(math.radians(lean)), 1), "Chest": norm(0, -math.sin(math.radians(lean)), 1),
                      "Head": norm(0, -.15, 1),
                      "RightUpperArm": up, "RightLowerArm": low}}
        P["dirs"].update(arm_dirs("Left", norm(.3, -.45, -.84), norm(.15, -.8, -.58)))
        return P

    # ---- climb over a 0.9 sill (0.8 s), in place, ends standing on the far side
    def climb(f):
        k = [(0, 0, 0, 0, 0, 0, 0), (4, .05, 10, -.25, 0, .10, 0), (8, .25, 30, -.30, .88, .12, .10),
             (13, .55, 42, -.05, .90, .05, .75), (18, .25, 20, .10, .30, -.25, .55), (24, 0, 0, 0, 0, 0, 0)]
        for a, b in zip(k, k[1:]):
            if a[0] <= f <= b[0]:
                t = smooth((f - a[0])/(b[0] - a[0])); v = [lerp(x, y, t) for x, y in zip(a[1:], b[1:])]; break
        h, lean, ly, lz, ry_, rz = v[0], v[1], v[2], v[3], v[4], v[5]
        P = {"hips": (0, 0, h - .04), "hips_rot": (lean, 0, 0),
             "foot_L": ank("L", ly, lz), "foot_R": ank("R", ry_, rz),
             "dirs": {"Spine": norm(0, -math.sin(math.radians(lean)), 1), "Head": norm(0, -.3, 1)}}
        reach = smooth(min(1, f/5)) * (1 - smooth((f - 16)/8))
        for side, s in (("Left", 1), ("Right", -1)):
            P["dirs"].update(arm_dirs(side, lerp(norm(s*.15, 0, -1), norm(s*.2, -.95, -.25), reach).normalized(),
                                      lerp(norm(s*.05, -.2, -1), norm(s*.05, -.6, -.8), reach).normalized()))
        return P

    # ---- shocked (1.5 s): rigid convulsions, then collapse backward onto the ground
    import random
    rnd = random.Random(5); jit = {f: [rnd.uniform(-1, 1) for _ in range(8)] for f in range(0, 50)}
    def shocked(f):
        j = jit[f]
        if f <= 22:
            P = {"hips": (j[0]*.01, j[1]*.01, -.03 + j[2]*.015), "hips_rot": (-6 + j[3]*4, 0, j[4]*5),
                 "foot_L": ank("L", 0, 0, .06), "foot_R": ank("R", 0, 0, -.06),
                 "dirs": {"Spine": norm(0, .12, 1), "Chest": norm(0, .2 + j[5]*.05, 1), "Head": norm(j[6]*.1, .45, 1)}}
            for side, s in (("Left", 1), ("Right", -1)):
                P["dirs"].update(arm_dirs(side, norm(s, j[7]*.15, .35 + j[s]*.15), norm(s, j[2]*.2, .6 + j[3]*.2),
                                          norm(s, 0, .8)))
            return P
        t = smooth((f - 22)/23)                                  # collapse backward
        lay = {"Spine": norm(0, 1, .05), "Chest": norm(0, 1, 0), "Neck": norm(0, 1, .1), "Head": norm(.15, 1, .2),
               "LeftUpperLeg": norm(.1, -1, .15), "LeftLowerLeg": norm(.05, -1, -.12), "LeftFoot": norm(.1, -.2, 1),
               "RightUpperLeg": norm(-.15, -1, .05), "RightLowerLeg": norm(-.1, -1, 0), "RightFoot": norm(-.2, -.2, 1),
               "LeftUpperArm": norm(1, .4, .05), "LeftLowerArm": norm(.8, .6, 0),
               "RightUpperArm": norm(-1, .2, 0), "RightLowerArm": norm(-.9, -.3, 0)}
        stand = {"Spine": norm(0, .12, 1), "Chest": norm(0, .2, 1), "Neck": norm(0, 0, 1), "Head": norm(0, .45, 1),
                 "LeftUpperLeg": norm(.06, 0, -1), "LeftLowerLeg": norm(.02, 0, -1), "LeftFoot": norm(0, -1, -.3),
                 "RightUpperLeg": norm(-.06, 0, -1), "RightLowerLeg": norm(-.02, 0, -1), "RightFoot": norm(0, -1, -.3),
                 "LeftUpperArm": norm(1, 0, .35), "LeftLowerArm": norm(1, 0, .6),
                 "RightUpperArm": norm(-1, 0, .35), "RightLowerArm": norm(-1, 0, .6)}
        hz = A.hips_head.z
        return {"hips": (0, lerp(0, .35, t), lerp(-.03, .13 - hz, t*t)), "hips_rot": (lerp(-6, -90, t), 0, lerp(0, 8, t)),
                "dirs": {k: lerp(stand[k], lay[k], t).normalized() for k in stand}}

    # ---- fall into a pit (1 s): drop with flailing arms, crumple on landing
    def fall(f):
        if f <= 20:
            t = f/20; w = math.sin(f*.9)
            P = {"hips": (0, 0, -.05), "hips_rot": (-12 + 6*w, 0, 4*w),
                 "foot_L": ank("L", -.15, .25 + .05*w), "foot_R": ank("R", .1, .12 - .05*w),
                 "dirs": {"Spine": norm(0, .15, 1), "Head": norm(0, .25, 1)}}
            for side, s in (("Left", 1), ("Right", -1)):
                P["dirs"].update(arm_dirs(side, norm(s*.8, .1*w*s, .6 + .25*w*s), norm(s*.5, -.2, .85)))
            return P
        t = smooth((f - 20)/10)
        P = {"hips": (0, .05, lerp(-.05, -.55, t)), "hips_rot": (lerp(-12, 35, t), 0, 0),
             "foot_L": ank("L", lerp(-.15, -.18, t), lerp(.25, 0, t)), "foot_R": ank("R", lerp(.1, .12, t), lerp(.12, 0, t)),
             "dirs": {"Spine": lerp(norm(0, .15, 1), norm(0, -.6, .8), t).normalized(), "Head": norm(0, -.6, .8)}}
        for side, s in (("Left", 1), ("Right", -1)):
            P["dirs"].update(arm_dirs(side, lerp(norm(s*.8, 0, .6), norm(s*.3, -.6, -.75), t).normalized(),
                                      lerp(norm(s*.5, -.2, .85), norm(s*.1, -.5, -.85), t).normalized()))
        return P

    acts = [("idle", 60, idle, True), ("walk", 30, walk, True), ("run", 20, run, True),
            ("crouch_idle", 60, crouch_idle, True), ("crouch_walk", 40, cwalk, True), ("carry_walk", 34, carry, True),
            ("jump", 24, jump, False), ("swing", 12, swing, False), ("climb", 24, climb, False),
            ("shocked", 45, shocked, False), ("fall", 30, fall, False)]
    # ---- sit_drive (2 s loop): seated in van_cab, both hands on van_steering_wheel.
    # Body pivot goes at van-space DRIVE_ORIGIN; targets below are in van space minus that origin.
    O = Vector(DRIVE_ORIGIN)
    def V(x, y, z): return Vector((x, y, z)) - O
    WHEEL_C = Vector((.42, -1.21, 1.18)); WHEEL_U = Vector((0, -.42, .91)).normalized(); WHEEL_R = .19
    def sit_drive(f):
        t = f/60*2*math.pi
        sway = math.sin(t); bob = math.sin(2*t)
        hips = V(.42, -.74, .86)                                         # pelvis just above the seat cushion
        P = {"hips": (hips - A.hips_head + Vector((.008*sway, 0, .004*bob)))[:],
             "hips_rot": (-8, 0, 1.5*sway),
             "foot_L": tuple(V(.52, -1.30, .62)), "foot_R": tuple(V(.32, -1.33, .62)),
             "dirs": {"Spine": norm(.02*sway, .10, 1), "Chest": norm(.03*sway, .02, 1),
                      "Neck": norm(0, -.05, 1), "Head": norm(.06*sway, -.12, 1),
                      "LeftFoot": norm(0, -1, -.15), "RightFoot": norm(0, -1, -.15)}}
        for side, s_ in (("Left", 1), ("Right", -1)):                     # grips at 10 and 2 o'clock
            ang = math.radians(25)
            grip = WHEEL_C + Vector((s_*math.cos(ang)*WHEEL_R, 0, 0)) + WHEEL_U*math.sin(ang)*WHEEL_R
            grip += Vector((0, 0, .01*sway*s_))                               # a little steering
            wrist = grip + Vector((s_*.03, .07, -.02))                         # wrist sits just behind the rim
            P[f"hand_{side[0]}"] = (tuple(wrist - O), (s_*.6, .2, -1))
            P["dirs"][f"{side}Hand"] = tuple((grip - wrist + Vector((0, -.04, .0))).normalized())
        return P
    acts.append(("sit_drive", 60, sit_drive, True))

    out = []
    for name, n, fn, loop in acts:
        out.append(A.action(name, n, fn, loop))
    return out, {a[0]: a for a in acts}
