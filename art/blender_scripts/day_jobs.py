"""Day-job screens, same low-poly rendered style as title_background. 2560 x 1440, no words, no brands.
The middle (x 600-1960, y 180-900 from the top) is kept calm and fairly dark for text.
Usage: python3 day_jobs.py <out_dir> <width> <height> <samples> [data_entry|register|filing ...]"""
import sys, bpy, math, random
from mathutils import Vector
OUT, RW, RH, SPP = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]); ONLY = sys.argv[5:]

_m = {}
def M(col, rough=.75, emit=0, ecol=None):
    k = (tuple(col), rough, emit)
    if k in _m: return _m[k]
    m = bpy.data.materials.new("m"); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*col, 1); b.inputs["Roughness"].default_value = rough
    if emit: b.inputs["Emission Color"].default_value = (*(ecol or col), 1); b.inputs["Emission Strength"].default_value = emit
    _m[k] = m; return m
import bmesh
_batch = {}                                   # material -> bmesh; plain boxes are merged into one mesh per material (fast)
def box(lo, hi, col, rough=.75, emit=0, ecol=None, bevel=0.0, rot=None, solo=False):
    if not (bevel or rot or solo):
        m = M(col, rough, emit, ecol); bm = _batch.setdefault(m.name, (m, bmesh.new()))[1]
        bmesh.ops.create_cube(bm, size=1, matrix=__import__("mathutils").Matrix.LocRotScale(
            Vector([(a + b)/2 for a, b in zip(lo, hi)]), None, Vector([b - a for a, b in zip(lo, hi)])))
        return None
    bpy.ops.mesh.primitive_cube_add(location=[(a + b)/2 for a, b in zip(lo, hi)]); o = bpy.context.object
    o.scale = [(b - a)/2 for a, b in zip(lo, hi)]; o.data.materials.append(M(col, rough, emit, ecol))
    if rot: o.rotation_euler = rot
    if bevel: bm = o.modifiers.new("b", "BEVEL"); bm.width = bevel; bm.segments = 2
    return o
def flush():
    for name, (m, bm) in _batch.items():
        me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); me.materials.append(m)
        o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    _batch.clear()
def cylz(c, r, h, col, seg=16, rough=.7):
    bpy.ops.mesh.primitive_cylinder_add(vertices=seg, radius=r, depth=h, location=c); o = bpy.context.object
    o.data.materials.append(M(col, rough)); return o
def light(kind, loc, energy, col=(1, 1, 1), size=1.0, rot=(0, 0, 0)):
    bpy.ops.object.light_add(type=kind, location=loc, rotation=rot); L = bpy.context.object
    L.data.energy = energy; L.data.color = col
    if kind == 'AREA': L.data.size = size
    return L
def camera(loc, look, lens):
    bpy.ops.object.camera_add(location=loc); c = bpy.context.object; bpy.context.scene.camera = c
    c.rotation_euler = (Vector(look) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); c.data.lens = lens
def person(x, y, h, shirt, skin, hair, face_cam=True, rnd=None):
    """Simple blocky figure standing, about h tall, facing -Y."""
    s = h/1.75
    box((x - .15*s, y - .1*s, 0), (x - .02*s, y + .1*s, .85*s), (.15, .17, .25))
    box((x + .02*s, y - .1*s, 0), (x + .15*s, y + .1*s, .85*s), (.15, .17, .25))
    box((x - .22*s, y - .13*s, .85*s), (x + .22*s, y + .13*s, 1.45*s), shirt, bevel=.01)
    for sx in (-1, 1): box((x + sx*.22*s, y - .07*s, .9*s), (x + sx*.3*s, y + .07*s, 1.42*s), shirt)
    box((x - .13*s, y - .13*s, 1.47*s), (x + .13*s, y + .13*s, 1.75*s), skin, bevel=.01)
    box((x - .14*s, y - .1*s, 1.68*s), (x + .14*s, y + .15*s, 1.79*s), hair)
def world(col):
    w = bpy.data.worlds.new("w"); bpy.context.scene.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (*col, 1)
def render(name, exposure=0.0):
    flush()
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = SPP
    sc.cycles.use_denoising = True; sc.cycles.max_bounces = 4
    sc.view_settings.view_transform = 'AgX'; sc.view_settings.exposure = exposure
    sc.render.resolution_x, sc.render.resolution_y = RW, RH
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGB'
    sc.render.filepath = f"{OUT}/{name}.png"; bpy.ops.render.render(write_still=True); print("done", name)
def reset(): bpy.ops.wm.read_factory_settings(use_empty=True); _m.clear(); _batch.clear()

BEIGE, FABRIC, DESK = (.62, .56, .44), (.18, .2, .24), (.45, .36, .26)

# ================= data entry: a cubicle, beige computer, fluorescent tube, sad plant, wordless poster =================
def data_entry():
    reset(); world((.01, .01, .012))
    box((-3, -2, -.05), (3, 3, 0), (.12, .12, .14))                                        # carpet tile floor
    box((-3, 1.5, 0), (3, 1.56, 1.65), FABRIC)                                              # cubicle back panel
    for sx in (-1, 1): box((sx*1.2 - .03, -1.5, 0), (sx*1.2 + .03, 1.56, 1.65), FABRIC)    # side panels
    for sx in (-1, 1): box((sx*1.2 - .04, -1.5, 1.63), (sx*1.2 + .04, 1.56, 1.67), (.4, .4, .42))
    box((-1.2, 1.48, 1.63), (1.2, 1.58, 1.67), (.4, .4, .42))
    box((-1.17, .6, .72), (1.17, 1.5, .76), DESK)                                           # desk
    box((-3, 1.56, 0), (3, 1.6, 3.5), (.32, .31, .28))                                      # office wall behind
    for x in (-2.4, -.6, 1.2): box((x, -2, 2.95), (x + 1.2, 3, 3.0), (.5, .5, .48))       # ceiling grid
    box((-3, -2, 3.0), (3, 3, 3.05), (.4, .4, .38))
    box((-.9, .1, 2.93), (.3, .7, 2.95), (.9, 1, .9), emit=1.4, ecol=(.85, 1, .85))          # flickery fluorescent panel
    light('AREA', (-.3, .4, 2.9), 70, (.82, 1, .86), 1.0, (0, 0, 0))
    # beige computer, left
    box((-1.15, .8, .76), (-.6, 1.4, .86), BEIGE, bevel=.01)                                 # desktop case
    box((-1.12, .85, .86), (-.64, 1.35, 1.24), BEIGE, bevel=.02)                                 # CRT
    box((-1.08, .84, .9), (-.68, .86, 1.2), (.05, .12, .06), emit=1.2, ecol=(.15, .7, .25), rot=None)  # green screen glow
    light('POINT', (-.88, .7, 1.05), 5, (.3, 1, .4))
    box((-1.05, .5, .76), (-.5, .68, .79), BEIGE, bevel=.005)                                  # keyboard
    box((-.25, .55, .76), (-.17, .65, .79), BEIGE, bevel=.01)                                  # mouse
    box((-.05, .9, .76), (.25, 1.15, .9), (.7, .7, .66))                                       # in-tray
    for k in range(7): box((-.04, .92, .9 + k*.012), (.24, 1.13, .91 + k*.012), (.92, .92, .88))
    cylz((.45, .8, .81), .045, .1, (.7, .2, .15))                                              # mug
    # sad plant, right
    cylz((1.02, 1.2, .84), .1, .16, (.5, .3, .2))
    box((1.01, 1.18, .92), (1.03, 1.22, 1.2), (.3, .35, .15))
    for a, l in ((.4, .25), (-.9, .2), (2.6, .22), (3.6, .18)):
        o = box((0, -.02, -.005), (l, .02, .005), (.55, .5, .2), solo=True); o.location = (1.02, 1.2, 1.18 - l*.3)
        o.rotation_euler = (0, .9, a)                                                           # drooping yellow leaves
    box((.82, .95, .77), (.9, 1.0, .775), (.5, .42, .15))                                      # a fallen leaf
    # poster: a lone tree on a hill at sunset, pinned to the right panel, no words
    box((1.17, -.1, 1.0), (1.175, .55, 1.55), (.06, .05, .08))
    box((1.165, -.08, 1.02), (1.168, .53, 1.4), (.85, .45, .25), emit=.15)
    box((1.163, -.08, 1.02), (1.166, .53, 1.12), (.2, .3, .15))
    box((1.161, .2, 1.1), (1.164, .24, 1.25), (.05, .04, .03)); box((1.16, .13, 1.2), (1.163, .31, 1.32), (.05, .06, .04))
    box((1.163, -.08, 1.42), (1.166, .53, 1.53), (.06, .05, .08))                              # dark band where words would be: none
    box((-1.165, .9, 1.3), (-1.16, 1.2, 1.5), (.9, .85, .4))                                   # sticky notes on the left panel
    box((-1.165, .5, 1.25), (-1.16, .62, 1.37), (.95, .6, .7))
    camera((0, -1.15, 1.3), (0, 1.5, 1.12), 21)
    render("job_data_entry", -1.3)

# ================= register: behind the till at a big discount store, the line goes on forever =================
def register():
    reset(); world((.01, .01, .012)); rnd = random.Random(3)
    box((-6, -3, -.05), (6, 60, 0), (.42, .42, .4), rough=.35)                                 # shiny floor
    box((-6, -3, 4.5), (6, 60, 4.55), (.2, .2, .2))
    for k in range(12):                                                                           # rows of tube lights
        y = k*5
        for x in (-3, 0, 3): box((x - .08, y, 4.4), (x + .08, y + 2.2, 4.45), (1, 1, 1), emit=2.2 - k*.12, ecol=(.9, 1, .95))
    for k in range(5): light('AREA', (0, k*8, 4.3), 220, (.85, 1, .92), 3)
    for x in (-5.5, 5.5):                                                                         # tall shelves both sides, far
        for k in range(10):
            y = 6 + k*5; box((x - .4, y, 0), (x + .4, y + 4, 2.4), (.25, .26, .3))
            for z in (.5, 1.1, 1.7):
                for j in range(6): box((x - .35, y + .2 + j*.62, z), (x + .3, y + .7 + j*.62, z + .4), rnd.choice([(.6, .2, .2), (.2, .35, .6), (.7, .6, .2), (.3, .5, .3), (.6, .6, .6)]))
    # checkout counter, foreground: conveyor on the right, till on the left
    box((-.2, -2.2, 0), (2.6, 1.0, .9), (.55, .55, .58))
    box((.05, -2.2, .9), (1.0, 1.0, .93), (.05, .05, .05), rough=.4)                           # conveyor belt
    for k in range(5): box((.25, -1.6 + k*.5, .93), (.55 + rnd.uniform(0, .25), -1.35 + k*.5, 1.05 + rnd.uniform(0, .15)), rnd.choice([(.7, .2, .2), (.9, .8, .3), (.3, .5, .8)]))
    box((-1.6, -1.6, .9), (-.6, -.7, 1.2), (.3, .3, .33), bevel=.02)                            # cash register
    box((-1.5, -1.55, 1.2), (-.7, -1.0, 1.25), (.15, .15, .16))
    box((-1.4, -1.05, 1.25), (-.9, -.95, 1.45), (.3, .3, .33)); box((-1.38, -1.06, 1.3), (-.92, -1.055, 1.42), (.1, .4, .2), emit=1.5)
    box((-2.0, -2.2, 0), (-.5, -.4, .9), (.55, .55, .58))
    cylz((-2.3, -.3, 1.6), .03, 1.4, (.6, .6, .6)); box((-2.45, -.35, 2.25), (-2.15, -.25, 2.45), (.9, .9, .8), emit=1.0)   # lane light, number blank
    # the line: shoppers queue away into the distance, one behind the other
    shirts = [(.6, .2, .3), (.2, .4, .6), (.5, .5, .2), (.3, .3, .35), (.7, .45, .2), (.25, .5, .4)]
    skins = [(.93, .76, .62), (.8, .58, .42), (.56, .37, .24), (.36, .23, .15)]
    hairs = [(.25, .14, .07), (.85, .68, .35), (.03, .03, .03), (.7, .7, .68)]
    for k in range(40):
        y = 1.6 + k*1.25; x = 1.9 + math.sin(k*.6)*.12
        person(x, y, rnd.uniform(1.55, 1.85), rnd.choice(shirts), rnd.choice(skins), rnd.choice(hairs))
        if k % 3 == 0: box((x - .5, y - .3, 0), (x - .2, y + .3, .9), (.6, .6, .62))           # carts
    camera((-1.6, -3.2, 1.75), (.6, 12, 1.3), 30)
    render("job_register", -1.1)

# ================= filing: a basement of filing cabinets that goes on too long =================
def filing():
    reset(); world((.0, .0, .0)); rnd = random.Random(11)
    L = 70
    box((-3, -2, -.05), (3, L, 0), (.18, .18, .17))                                            # concrete floor
    box((-3, -2, 2.6), (3, L, 2.65), (.15, .15, .14))
    for sx in (-1, 1): box((sx*2.4, -2, 0), (sx*2.4 + sx*.1, L, 2.6), (.22, .22, .2))
    for k in range(int(L/.48)):                                                                    # endless cabinets, both sides
        y = -1 + k*.48
        for sx in (-1, 1):
            x0 = sx*1.0; x1 = sx*1.7
            col = rnd.choice([(.38, .4, .36), (.4, .38, .32), (.33, .36, .38)])
            box((min(x0, x1), y, 0), (max(x0, x1), y + .46, 1.35), col, rough=.5)
            for d in range(4):
                z = .08 + d*.32
                box((x0 - sx*.005, y + .04, z), (x0 + sx*.002, y + .42, z + .28), [c*.85 for c in col], rough=.5)
                box((x0 - sx*.02, y + .18, z + .17), (x0, y + .28, z + .19), (.6, .6, .58), rough=.3)   # handle
                box((x0 - sx*.01, y + .19, z + .21), (x0, y + .27, z + .25), (.85, .82, .7))           # blank label
            if rnd.random() < .06:
                box((x0 - sx*.3, y + .04, .08 + rnd.randrange(4)*.32), (x0, y + .42, .36), col, rough=.5)   # a drawer left open
            if rnd.random() < .08:
                box((x0 - sx*.25, y + .1, 0), (x0 - sx*.05, y + .4, .3), (.55, .45, .3))                # bankers boxes on the floor
    for k in range(0, int(L/4)):                                                                   # bare bulbs down the middle
        y = k*4
        box((-.008, y - .008, 2.31), (.008, y + .008, 2.6), (.1, .1, .1))
        box((-.045, y - .045, 2.22), (.045, y + .045, 2.31), (1, .8, .5), emit=6 if k % 5 != 3 else .3, ecol=(1, .75, .45))
        if k < 12: light('POINT', (0, y, 2.15), 35 if k % 5 != 3 else 2, (1, .75, .45))
    for k in range(6): box((-1, 3 + k*9, 2.5), (1, 3.1 + k*9, 2.6), (.25, .22, .2))              # pipes across the ceiling
    camera((0.25, -1.6, 1.45), (0, 30, 1.2), 26)
    render("job_filing", -.4)

for name, fn in (("data_entry", data_entry), ("register", register), ("filing", filing)):
    if not ONLY or name in ONLY: fn()
