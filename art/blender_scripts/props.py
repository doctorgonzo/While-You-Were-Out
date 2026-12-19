"""While You Were Out - prop sets (security, loot, tools, furniture).
Run: python3 props.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
import bpy, bmesh
from mathutils import Vector, Matrix

OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
random.seed(11)
pi = math.pi

# Screens and canvases get their own material and a full 0-1 UV, so video, the alarm log
# or a painting texture can be dropped onto them in Unity.
def flat_mat(name, rgb, emit=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    p = m.node_tree.nodes["Principled BSDF"]; p.inputs["Base Color"].default_value = (*rgb, 1)
    p.inputs["Roughness"].default_value = 0.3
    if emit:
        p.inputs["Emission Color"].default_value = (*rgb, 1); p.inputs["Emission Strength"].default_value = emit
    return m
M_SCREEN = flat_mat("screen", (0.10, 0.22, 0.16), 1.5)
M_CANVAS = flat_mat("canvas", (0.45, 0.58, 0.62))

ROT = {"Z": Matrix.Identity(4), "Y": Matrix.Rotation(pi/2, 4, "X"), "X": Matrix.Rotation(pi/2, 4, "Y")}
def cyl(bm, c, r, d, axis="Z", color="metal", seg=12, r2=None, extra=None):
    before = set(bm.faces)
    m = Matrix.Translation(c) @ (extra or Matrix.Identity(4)) @ ROT[axis]
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r,
                          radius2=r if r2 is None else r2, depth=d, matrix=m)
    paint(bm, [f for f in bm.faces if f not in before], color)

def B(bm, lo, hi, color, **kw): return box(bm, lo, hi, {}, color, **kw)

def planar_uv(ob):
    """Full 0-1 UV projected on the XZ plane (the front)."""
    me = ob.data; uv = me.uv_layers.active or me.uv_layers.new()
    xs = [v.co.x for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = ((co.x - x0) / (x1 - x0), (co.z - z0) / (z1 - z0))

SETS = {}            # set -> list of (root, kind) ; kind: floor | wall | hand
CHILD = []
def make(set_, name, build, kind="floor", mat=MP):
    o = obj(name, build, mat); SETS.setdefault(set_, []).append((o, kind)); return o
def child(parent, name, build, loc, mat=MP, uv01=False):
    o = obj(name, build, mat); o.parent = parent; o.location = loc
    if uv01: planar_uv(o)
    return o

# =============================== SECURITY ===============================
# Vault: door is a child pivoted at its hinge, the wheel a child of the door pivoted at its center.
def vault(bm):
    # hollow body: the cavity sits behind the door opening (x -.35..+.35, z .21..1.17), open at the front
    IN = "metal"                                                     # darker interior
    box(bm, (-.45,-.40,.08), (.45,.40,.21), {"+z": IN}, "metal_light")             # floor slab
    box(bm, (-.45,-.40,1.17), (.45,.40,1.30), {"-z": IN}, "metal_light")           # roof slab
    box(bm, (-.45,-.40,.21), (-.35,.40,1.17), {"+x": IN}, "metal_light")           # left wall
    box(bm, (.35,-.40,.21), (.45,.40,1.17), {"-x": IN}, "metal_light")             # right wall
    box(bm, (-.35,.32,.21), (.35,.40,1.17), {"-y": IN}, "metal_light")             # back wall
    B(bm, (-.35,-.36,.67), (.35,.32,.69), "metal_light")                            # shelf
    for x in (-.38, .38):
        for y in (-.33, .33): B(bm, (x-.05,y-.05,0), (x+.05,y+.05,.08), "black")
    B(bm, (-.45,-.42,.14), (-.37,-.40,1.24), "metal"); B(bm, (.37,-.42,.14), (.45,-.40,1.24), "metal")
    B(bm, (-.45,-.42,1.16), (.45,-.40,1.24), "metal"); B(bm, (-.45,-.42,.08), (.45,-.40,.18), "metal")
    B(bm, (-.25,-.401,1.25), (.25,-.39,1.29), "gold")             # nameplate
def vault_door(bm):
    box(bm, (0,-.08,0), (.70,0,.96), {"+y": "metal"}, "metal_light")          # inside face darker
    for z in (.2, .48, .76): B(bm, (.55,0,z), (.68,.03,z+.05), "silver")      # bolts on the inside edge
    B(bm, (.05,-.085,.05), (.65,-.08,.91), "metal")
    for z in (.15, .80): cyl(bm, (0,-.04,z), .03, .16, "Z", "black", 8)
    cyl(bm, (.35,-.095,.82), .045, .03, "Y", "silver", 12)          # combination dial
def vault_wheel(bm):
    cyl(bm, (0,-.03,0), .05, .06, "Y", "silver", 10)
    for k in range(3):
        m = Matrix.Translation((0,-.05,0)) @ Matrix.Rotation(k*pi/3, 4, "Y")
        B(bm, (-.19,-.012,-.012), (.19,.012,.012), "silver", mat=m)
        for s in (-1, 1):
            p = m @ Vector((s*.19, 0, 0)); cyl(bm, p, .022, .03, "Y", "black", 8)
v = make("security", "vault", vault)
vd = child(v, "vault_door", vault_door, (-.35, -.40, .21))
child(vd, "vault_wheel", vault_wheel, (.35, -.08, .48))

# Front door camera: armored, cannot be smashed. Hangs on a wall (pivot = back face center).
def cam_front(bm):
    B(bm, (-.11,-.03,-.14), (.11,0,.14), "metal")
    for x in (-.08,.08):
        for z in (-.11,.11): cyl(bm, (x,-.035,z), .012, .012, "Y", "silver", 6)
    B(bm, (-.04,-.16,-.04), (.04,-.03,.04), "metal")
    B(bm, (-.10,-.44,-.03), (.10,-.12,.13), "metal")               # housing
    B(bm, (-.12,-.48,.13), (.12,-.10,.16), "black")                # hood
    for x in (-.12,.10): B(bm, (x,-.48,-.03), (x+.02,-.14,.16), "black")  # side armor
    cyl(bm, (0,-.45,.05), .05, .03, "Y", "black", 12)
    cyl(bm, (0,-.465,.05), .03, .01, "Y", "glass", 10)
    for x in (-.06, 0, .06): B(bm, (x-.008,-.49,-.03), (x+.008,-.48,.13), "metal_light")  # cage
    B(bm, (.06,-.445,.10), (.08,-.44,.115), "red")
make("security", "camera_front_door", cam_front, "wall")

# Indoor camera: wall mount; the head is a child pivoted at the mount joint.
def cam_mount(bm):
    cyl(bm, (0,-.01,0), .05, .02, "Y", "plastic_beige", 10)
    B(bm, (-.012,-.12,-.012), (.012,-.02,.012), "plastic_beige")
def cam_head(bm):
    cyl(bm, (0,0,0), .022, .03, "Z", "plastic_grey", 8)
    B(bm, (-.045,-.20,-.01), (.045,-.01,.07), "plastic_beige")
    cyl(bm, (0,-.205,.03), .028, .02, "Y", "black", 10)
    cyl(bm, (0,-.216,.03), .016, .004, "Y", "glass", 8)
    B(bm, (.025,-.202,.055), (.035,-.2,.063), "red")
def cam_head_broken(bm):
    cyl(bm, (0,0,0), .022, .03, "Z", "plastic_grey", 8)
    B(bm, (-.045,-.10,-.01), (.045,-.01,.07), "plastic_beige")     # back half still on
    m = Matrix.Translation((.01,-.10,-.02)) @ Matrix.Rotation(.6,4,"X") @ Matrix.Rotation(.25,4,"Z")
    B(bm, (-.045,-.09,-.03), (.04,0,.05), "plastic_beige", mat=m)  # front half bent down
    seg_box(bm, (0,-.08,.0), (.02,-.13,-.12), .006, .006, "red")   # dangling wire
    seg_box(bm, (-.01,-.08,.0), (.0,-.11,-.10), .006, .006, "black")
    cyl(bm, (.02,-.14,-.14), .028, .02, "Y", "black", 8, extra=Matrix.Rotation(.5,4,"X"))
    for p in ((-.03,-.16,-.06), (.04,-.15,-.03)):                  # lens shards
        B(bm, (p[0]-.008,p[1]-.002,p[2]-.012), (p[0]+.008,p[1]+.002,p[2]+.012), "glass",
          mat=Matrix.Rotation(random.uniform(0,1),4,"Y"))
cm = make("security", "camera_indoor", cam_mount, "wall"); child(cm, "camera_indoor_head", cam_head, (0,-.12,0))
cmb = make("security", "camera_indoor_broken", cam_mount, "wall")
child(cmb, "camera_indoor_head_broken", cam_head_broken, (0,-.12,0))

# Alarm panel: hangs on a wall; the screen is a separate flat object with 0-1 UVs for the log.
def alarm(bm):
    B(bm, (-.16,-.05,-.12), (.16,0,.12), "plastic_beige")
    B(bm, (-.145,-.052,-.08), (.025,-.05,.09), "black")            # screen bezel
    for r in range(4):
        for c in range(3):
            x = .05 + c*.033; z = .045 - r*.035
            B(bm, (x,-.058,z), (x+.025,-.05,z+.022), "plastic_grey")
    B(bm, (-.12,-.053,-.105), (-.10,-.05,-.095), "led_green"); B(bm, (-.09,-.053,-.105), (-.07,-.05,-.095), "red")
ap = make("security", "alarm_panel", alarm, "wall")
child(ap, "alarm_panel_screen", lambda bm: B(bm, (-.075,-.003,-.075), (.075,0,.075), "black"),
      (-.06,-.052,.005), M_SCREEN, uv01=True)

# Monitor for watching tapes: screen is a separate object with 0-1 UVs.
def monitor(bm):
    B(bm, (-.25,-.20,.06), (.25,0,.48), "plastic_grey")
    B(bm, (-.18,0,.10), (.18,.30,.44), "plastic_grey")
    B(bm, (-.15,-.15,0), (.15,.15,.06), "black")
    for x in (.12, .16, .20): B(bm, (x,-.205,.08), (x+.025,-.2,.095), "black")
    B(bm, (.21,-.203,.105), (.225,-.2,.115), "led_green")
mn = make("security", "monitor_crt", monitor)
child(mn, "monitor_crt_screen", lambda bm: B(bm, (-.20,-.004,-.155), (.20,0,.155), "black"),
      (0,-.20,.29), M_SCREEN, uv01=True)

# ================================ LOOT ================================
def jbox(bm):
    B(bm, (-.09,-.06,0), (.09,.06,.06), "door_dark")
    B(bm, (-.085,-.055,.0601), (.085,.055,.061), "velvet")
    B(bm, (-.091,-.061,.0), (.091,.061,.008), "gold")
def jlid(bm):
    B(bm, (-.09,-.12,0), (.09,0,.03), "door_dark")
    B(bm, (-.091,-.121,.022), (.091,.001,.03), "gold")
    B(bm, (-.012,-.125,.0), (.012,-.12,.022), "gold")
jb = make("loot", "jewelry_box", jbox); child(jb, "jewelry_box_lid", jlid, (0,.06,.06))

def cash(bm):
    B(bm, (-.08,-.035,0), (.08,.035,.04), "cash")
    B(bm, (-.015,-.036,-.0005), (.015,.036,.0405), "trim")
make("loot", "cash_stack", cash)

def watch(bm):
    cyl(bm, (0,0,.012), .023, .012, "Z", "gold", 12)
    cyl(bm, (0,0,.0185), .018, .002, "Z", "trim", 12)
    B(bm, (-.011,-.10,.0), (.011,-.02,.006), "black"); B(bm, (-.011,.02,.0), (.011,.10,.006), "black")
    B(bm, (-.013,.08,.0), (.013,.09,.008), "gold")
make("loot", "watch", watch)

def vcr(bm):
    B(bm, (-.215,-.15,.01), (.215,.15,.09), "black")
    for x in (-.18,.18):
        for y in (-.11,.11): B(bm, (x-.02,y-.02,0), (x+.02,y+.02,.01), "black")
    B(bm, (-.13,-.152,.045), (.07,-.15,.065), "plastic_grey")
    B(bm, (.10,-.152,.05), (.18,-.15,.07), "led_green")
    for k in range(5): B(bm, (-.19+k*.035,-.152,.02), (-.165+k*.035,-.15,.032), "silver")
make("loot", "vcr", vcr)

def boombox(bm):
    B(bm, (-.24,-.07,0), (.24,.07,.24), "plastic_grey")
    for x in (-.15, .15):
        cyl(bm, (x,-.075,.11), .075, .012, "Y", "black", 14)
        cyl(bm, (x,-.082,.11), .03, .006, "Y", "silver", 10)
    B(bm, (-.06,-.073,.06), (.06,-.07,.17), "black")
    for k in range(6): B(bm, (-.09+k*.032,-.02,.24), (-.07+k*.032,.02,.255), "silver")
    for x in (-.17, .17): B(bm, (x-.012,-.012,.24), (x+.012,.012,.31), "black")
    B(bm, (-.182,-.014,.30), (.182,.014,.325), "black")
make("loot", "boombox", boombox)

def console(bm):
    B(bm, (-.13,-.10,0), (.13,.10,.06), "plastic_grey")
    B(bm, (-.13,-.10,.0), (.13,-.03,.065), "black")
    B(bm, (-.055,.0,.06), (.055,.03,.11), "black")                 # cartridge
    B(bm, (-.045,.002,.075), (.045,.004,.1), "red")
    B(bm, (.07,-.102,.02), (.09,-.1,.035), "red")
    for x in (-.08,-.04): B(bm, (x,-.102,.015), (x+.025,-.1,.03), "plastic_grey")
make("loot", "game_console", console)

def tv(bm):
    B(bm, (-.30,-.24,0), (.30,.24,.50), "wood_tv")
    B(bm, (-.27,-.245,.04), (.14,-.24,.46), "black")
    B(bm, (.17,-.245,.06), (.27,-.24,.44), "plastic_grey")
    for z in (.36, .27): cyl(bm, (.22,-.255,z), .025, .02, "Y", "silver", 10)
    for k in range(5): B(bm, (.18,-.247,.08+k*.025), (.26,-.245,.09+k*.025), "black")
    cyl(bm, (0,.05,.51), .04, .02, "Z", "black", 8)
    for s in (-1, 1): seg_box(bm, (0,.05,.52), (s*.18,.05,.80), .008, .008, "silver")
tvo = make("loot", "tv_crt", tv)
child(tvo, "tv_crt_screen", lambda bm: B(bm, (-.19,-.004,-.18), (.19,0,.18), "black"),
      (-.065,-.245,.25), M_SCREEN, uv01=True)

def frame(w, h, col):
    def f(bm):
        t = .06
        B(bm, (-w/2,-.05,h/2-t), (w/2,0,h/2), col); B(bm, (-w/2,-.05,-h/2), (w/2,0,-h/2+t), col)
        B(bm, (-w/2,-.05,-h/2+t), (-w/2+t,0,h/2-t), col); B(bm, (w/2-t,-.05,-h/2+t), (w/2,0,h/2-t), col)
        B(bm, (-w/2+t,-.01,-h/2+t), (w/2-t,0,h/2-t), "trim")        # backing
    return f
def canvas(w, h): return lambda bm: B(bm, (-w/2+.05,-.005,-h/2+.05), (w/2-.05,0,h/2-.05), "trim")
pl = make("loot", "painting_large", frame(1.0, .7, "gold"), "wall")
child(pl, "painting_large_canvas", canvas(1.0, .7), (0,-.03,0), M_CANVAS, uv01=True)
ps = make("loot", "painting_small", frame(.5, .4, "oak"), "wall")
child(ps, "painting_small_canvas", canvas(.5, .4), (0,-.03,0), M_CANVAS, uv01=True)

def safe(bm):
    # hollow body: cavity behind the door opening (x -.20..+.20, z .055..0.485), open at the front
    IN = "metal_light"
    box(bm, (-.25,-.22,0), (.25,.25,.055), {"+z": IN}, "metal")                    # floor
    box(bm, (-.25,-.22,.485), (.25,.25,.55), {"-z": IN}, "metal")                  # roof
    box(bm, (-.25,-.22,.055), (-.20,.25,.485), {"+x": IN}, "metal")                # left wall
    box(bm, (.20,-.22,.055), (.25,.25,.485), {"-x": IN}, "metal")                  # right wall
    box(bm, (-.20,.21,.055), (.20,.25,.485), {"-y": IN}, "metal")                  # back wall
    B(bm, (-.20,-.20,.26), (.20,.21,.275), "metal")                                 # shelf
    B(bm, (-.25,-.24,.04), (-.21,-.22,.51), "black"); B(bm, (.21,-.24,.04), (.25,-.22,.51), "black")
def safe_door(bm):
    box(bm, (0,-.05,0), (.40,0,.43), {"+y": "metal"}, "metal_light")          # inside face darker
    cyl(bm, (.15,-.06,.27), .045, .02, "Y", "silver", 12)          # combination dial
    cyl(bm, (.31,-.065,.27), .022, .03, "Y", "silver", 10)         # handle hub, beside the dial
    B(bm, (.30,-.09,.20), (.32,-.07,.34), "silver")                 # lever handle
    cyl(bm, (.31,-.08,.345), .013, .02, "Y", "black", 8)
    for z in (.06,.38): cyl(bm, (0,-.025,z), .015, .08, "Z", "black", 6)
sf = make("loot", "safe", safe); child(sf, "safe_door", safe_door, (-.20,-.22,.055))

# ================================ TOOLS (pivot at the grip) ================================
def crowbar(bm):
    cyl(bm, (0,0,.15), .013, .70, "Z", "red", 8)
    pts = [(0,0,.50), (0,-.03,.565), (0,-.08,.60), (0,-.13,.595), (0,-.16,.565)]
    for a, b in zip(pts, pts[1:]): seg_box(bm, a, b, .026, .026, "red")
    seg_box(bm, (0,0,-.20), (0,-.035,-.255), .03, .012, "metal")
    B(bm, (-.016,-.016,-.06), (.016,.016,.08), "black")            # grip tape
make("tools", "crowbar", crowbar, "hand")
def brick(bm):
    """Standard brick, 215 x 100 x 65, with three round core holes running top to bottom."""
    holes = []
    for cx in (-.06, 0, .06):
        holes.append([(cx + .017*math.cos(a), .017*math.sin(a))
                      for a in [2*pi*k/10 for k in range(10)]][::-1])
    before = set(bm.verts)
    # build in the XZ plane (Z here = brick depth), then turn it so the holes run vertically
    slab_xz(bm, [(-.1075,-.05), (.1075,-.05), (.1075,.05), (-.1075,.05)], holes,
            -.0325, .0325, "brick", "brick", "brick")
    rot = Matrix.Rotation(-pi/2, 3, "X")
    for v in bm.verts:
        if v not in before: v.co = rot @ v.co
make("tools", "brick", brick, "hand")
def saw(bm):
    B(bm, (-.018,-.012,-.055), (.018,.012,.055), "oak")
    seg_box(bm, (0,0,.05), (.09,0,.075), .024, .025, "oak")
    seg_box(bm, (0,0,-.05), (.09,0,-.07), .024, .025, "oak")
    B(bm, (.075,-.013,-.085), (.11,.013,.095), "oak")
    teeth = [(.55 - i*.025, -.065 + (.012 if i % 2 else 0)) for i in range(18)]
    outline = [(.10,.08), (.55,.01)] + [(.55,-.065)] + teeth[1:] + [(.10,-.065)]
    slab_xz(bm, outline[::-1], [], -.0015, .0015, "silver", "silver", "silver")
make("tools", "saw", saw, "hand")

# ================================ FURNITURE ================================
def legs(bm, xs, ys, h, w, col):
    for x in xs:
        for y in ys: B(bm, (x-w/2,y-w/2,0), (x+w/2,y+w/2,h), col)
def sofa(width, seats):
    def f(bm):
        hw = width/2
        legs(bm, (-hw+.08, hw-.08), (-.37,.37), .10, .06, "door_dark")
        B(bm, (-hw+.18,-.45,.10), (hw-.18,.45,.40), "mauve_dark")
        B(bm, (-hw,-.45,.10), (-hw+.18,.45,.66), "fabric_mauve"); B(bm, (hw-.18,-.45,.10), (hw,.45,.66), "fabric_mauve")
        B(bm, (-hw+.18,.22,.40), (hw-.18,.45,.86), "mauve_dark")
        cw = (width - .36) / seats
        for i in range(seats):
            x0 = -hw + .18 + i*cw
            B(bm, (x0+.01,-.44,.40), (x0+cw-.01,.22,.53), "fabric_mauve")
            B(bm, (x0+.02,.08,.53), (x0+cw-.02,.24,.82), "fabric_mauve")
    return f
make("furniture", "couch", sofa(2.0, 3)); make("furniture", "armchair", sofa(.9, 1))

def coffee_table(bm):
    B(bm, (-.55,-.30,.36), (.55,.30,.42), "oak")
    legs(bm, (-.5,.5), (-.25,.25), .36, .05, "oak")
    B(bm, (-.5,-.25,.10), (.5,.25,.12), "oak")
make("furniture", "coffee_table", coffee_table)

def tv_stand(bm):
    B(bm, (-.5,-.22,0), (.5,.22,.50), "oak")
    B(bm, (-.46,-.221,.28), (.46,-.22,.46), "black")                 # open shelf (VCR)
    for x0 in (-.46, .01):
        B(bm, (x0,-.226,.05), (x0+.45,-.22,.25), "oak")
        B(bm, (x0+.20,-.235,.13), (x0+.25,-.226,.17), "brass")
make("furniture", "tv_stand", tv_stand)

def bookshelf(bm):
    B(bm, (-.45,-.17,0), (-.43,.17,1.8), "oak"); B(bm, (.43,-.17,0), (.45,.17,1.8), "oak")
    B(bm, (-.43,.15,0), (.43,.17,1.8), "door_dark")
    for z in (0, .45, .9, 1.35, 1.78): B(bm, (-.43,-.17,z), (.43,.15,z+.02), "oak")
    cols = ["red", "fabric_teal", "blanket", "fabric_mauve", "door", "cash", "black"]
    for z in (.02, .47, .92, 1.37):
        x = -.42
        while x < .3:
            w = random.uniform(.035, .07); h = random.uniform(.24, .36)
            B(bm, (x,-.12,z), (x+w,.12,z+h), random.choice(cols)); x += w + .004
make("furniture", "bookshelf", bookshelf)

def bed(bm):
    B(bm, (-.70,-1.0,.12), (.70,1.0,.32), "oak")
    legs(bm, (-.65,.65), (-.95,.95), .12, .06, "oak")
    B(bm, (-.68,-.98,.32), (.68,.98,.50), "trim")
    B(bm, (-.71,-1.01,.28), (.71,.50,.56), "blanket")
    B(bm, (-.72,.98,0), (.72,1.05,1.05), "oak")
    B(bm, (-.72,-1.05,0), (.72,-1.0,.62), "oak")
    for x in (-.33,.33): B(bm, (x-.27,.62,.50), (x+.27,.94,.64), "trim")
make("furniture", "bed", bed)

def dresser(bm):
    B(bm, (-.5,-.25,.06), (.5,.25,.85), "oak")
    legs(bm, (-.45,.45), (-.2,.2), .06, .06, "oak")
    for r in range(3):
        for c in range(2):
            x0 = -.47 + c*.475; z0 = .09 + r*.25
            B(bm, (x0,-.26,z0), (x0+.455,-.25,z0+.22), "door")
            B(bm, (x0+.20,-.275,z0+.09), (x0+.255,-.26,z0+.13), "brass")
make("furniture", "dresser", dresser)

def dining_table(bm):
    B(bm, (-.6,-.4,.71), (.6,.4,.75), "oak")
    legs(bm, (-.54,.54), (-.34,.34), .71, .06, "oak")
make("furniture", "dining_table", dining_table)

def chair(bm):
    B(bm, (-.22,-.22,.43), (.22,.22,.47), "oak")
    legs(bm, (-.19,.19), (-.19,.19), .43, .04, "oak")
    for x in (-.19,.19): B(bm, (x-.02,.17,.47), (x+.02,.21,.92), "oak")
    for z in (.62, .82): B(bm, (-.19,.18,z), (.19,.20,z+.07), "oak")
make("furniture", "dining_chair", chair)

def lamp(bm):
    cyl(bm, (0,0,.015), .14, .03, "Z", "brass", 12)
    cyl(bm, (0,0,.74), .014, 1.42, "Z", "brass", 6)
    cyl(bm, (0,0,1.55), .21, .32, "Z", "lampshade", 12, r2=.13)
make("furniture", "floor_lamp", lamp)

# ================================ checks + export ================================
bpy.context.view_layer.update()
def descend(o): return [o] + [d for c in o.children for d in descend(c)]
LIMIT = {"jewelry_box":.2, "cash_stack":.2, "watch":.2, "vcr":.5, "boombox":.5, "game_console":.5}
for set_, items in SETS.items():
    d = f"{OUT}/props_{set_}"; os.makedirs(d, exist_ok=True)
    print(f"--- {set_}")
    for root, kind in items:
        objs = descend(root)
        pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
        size = [round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)]
        t = sum(tris(o) for o in objs)
        note = ""
        if root.name in LIMIT and max(size) > LIMIT[root.name] + 1e-6: note = f"  !! over {LIMIT[root.name]}"
        if root.name in ("tv_crt", "safe") and size[0] > .6 + 1e-6: note = "  !! wider than 0.6"
        print(f"{root.name:24s} tris={t:4d} size={size} parts={[o.name for o in objs]}{note}")
        if any(o.parent and o.parent.parent for o in objs):
            # nested moving parts (vault -> door -> wheel): the baked-axis export misplaces
            # grandchildren, so export like the rigs and tick "Bake Axis Conversion" in Unity
            from rig import export_rigged
            export_rigged(f"{d}/{root.name}.fbx", objs)
        else:
            export(d, root.name, objs)

# ================================ previews ================================
import mathutils
def bounds(objs):
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    return Vector([min(p[i] for p in pts) for i in range(3)]), Vector([max(p[i] for p in pts) for i in range(3)])
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 20
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.58, 0.64, 1)
bpy.ops.object.light_add(type='SUN', rotation=(0.8, 0.15, 0.45)); bpy.context.object.data.energy = 3
bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, 0))
bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0.02, 0), rotation=(pi/2, 0, 0))   # backdrop wall
bpy.ops.object.camera_add(); cam = bpy.context.object; sc.camera = cam
roots_all = [r for items in SETS.values() for r, _ in items]
for r in roots_all: r.location.z -= 500
for set_, items in SETS.items():
    x = 0.0; placed = []
    for r, kind in items:
        lo, hi = bounds(descend(r)); wdt = hi.x - lo.x
        x += wdt/2
        r.location.x = x - (lo.x + hi.x)/2 + r.location.x
        if kind == "wall":
            r.location.y = 0; r.location.z = 1.3 if hi.z - lo.z > .5 else 1.0
        else:
            r.location.z += -lo.z; r.location.y += -(hi.y) - .05
            if kind == "hand": r.location.y -= .1
        x += wdt/2 + (.15 if wdt < .5 else .3); placed.append(r)
    lo, hi = bounds([d for r in placed for d in descend(r)])
    c = (lo + hi) / 2; span = max(hi.x - lo.x, (hi.z - lo.z) * 1.9)
    cam.data.lens = 50
    dist = span * 1.55 + .4
    cam.location = (c.x, c.y - dist, c.z + dist * .45)
    cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.resolution_x, sc.render.resolution_y = 1600, 840
    sc.render.filepath = f"{OUT}/preview_{set_}.png"; bpy.ops.render.render(write_still=True)
    for r in placed: r.location.z -= 500
