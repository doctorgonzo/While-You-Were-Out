"""Awkward studio family portraits of invented blocky people (no real people), 1024x768.
Usage: python3 family_photos.py <out_dir> <samples> [photo numbers...]"""
import sys, bpy, math, random
from mathutils import Vector
OUT, SPP = sys.argv[1], int(sys.argv[2]); ONLY = [int(v) for v in sys.argv[3:]]

SKIN = [(.93, .76, .62), (.80, .58, .42), (.56, .37, .24), (.36, .23, .15), (.98, .84, .72)]
HAIR = {"brown": (.25, .14, .07), "blonde": (.85, .68, .35), "black": (.008, .008, .01), "grey": (.7, .7, .68),
        "red": (.55, .18, .06), "white": (.92, .92, .9)}

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
_mats = {}
def M(col, rough=.7, emit=0):
    k = (tuple(round(c, 3) for c in col), rough)
    if k in _mats: return _mats[k]
    m = bpy.data.materials.new("m"); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*col, 1); b.inputs["Roughness"].default_value = rough
    _mats[k] = m; return m
def box(c, size, col, rot=(0, 0, 0), parent=None, bevel=.015, rough=.7):
    bpy.ops.mesh.primitive_cube_add(location=c); o = bpy.context.object
    o.scale = [s/2 for s in size]; o.rotation_euler = [math.radians(r) for r in rot]
    o.data.materials.append(M(col, rough))
    if bevel:
        bm = o.modifiers.new("b", "BEVEL"); bm.width = bevel; bm.segments = 2
    if parent: o.parent = parent; o.matrix_parent_inverse = parent.matrix_world.inverted()
    return o

def person(x, y, z, h=1.0, skin=0, hair="brown", style="short", shirt=(.2, .3, .6), tilt=0, turn=0,
           glasses=False, mustache=False, smile="grin", collar=None, pattern=None, seed=0):
    """Waist-up blocky figure. z = shoulder line height. h scales the whole figure."""
    rnd = random.Random(seed)
    bpy.ops.object.empty_add(location=(x, y, z)); root = bpy.context.object; root.rotation_euler.z = math.radians(turn)
    S = SKIN[skin]; hc = HAIR[hair]
    tw, td = .46*h, .26*h
    box((x, y, z - .45*h), (tw, td, .9*h), shirt, parent=root)                                 # torso
    for s in (-1, 1): box((x + s*(tw/2 + .06*h), y, z - .42*h), (.12*h, .14*h, .82*h), shirt, parent=root)  # arms
    if pattern:                                                                                 # 90s sweater stripes / blocks
        for k in range(3): box((x, y - td/2 - .004, z - .2*h - k*.13*h), (tw*.98, .01, .05*h), pattern, parent=root, bevel=0)
    if collar: box((x, y - td/2 - .005, z - .05*h), (.2*h, .01, .1*h), collar, rot=(0, 45, 0), parent=root, bevel=0)
    box((x, y, z + .06*h), (.13*h, .13*h, .12*h), S, parent=root)                              # neck
    bpy.ops.object.empty_add(location=(x, y, z + .12*h)); head = bpy.context.object
    head.parent = root; head.matrix_parent_inverse = root.matrix_world.inverted()
    hz = z + .27*h; hs = .3*h
    box((x, y, hz), (hs, hs*.95, hs*1.05), S, parent=head)
    fy = y - hs*.95/2 - .004
    for s in (-1, 1):
        box((x + s*.065*h, fy, hz + .03*h), (.035*h, .01, .04*h), (.02, .02, .02), parent=head, bevel=0)     # eyes
        box((x + s*.065*h, fy, hz + .075*h), (.07*h, .01, .015*h), hc if hair != "bald" else (.3, .2, .15), parent=head, bevel=0)  # brows
        box((x + s*(hs/2 + .012*h), y, hz), (.03*h, .06*h, .08*h), S, parent=head, bevel=.005)  # ears
    box((x, fy - .02*h, hz - .01*h), (.05*h, .05*h, .07*h), [c*.92 for c in S], parent=head, bevel=.008)     # nose
    if smile == "grin": box((x, fy, hz - .085*h), (.12*h, .01, .025*h), (.95, .95, .92), parent=head, bevel=0)
    elif smile == "tight": box((x, fy, hz - .085*h), (.09*h, .01, .012*h), (.35, .12, .1), parent=head, bevel=0)
    else: box((x, fy, hz - .085*h), (.06*h, .01, .03*h), (.3, .08, .08), parent=head, bevel=0)              # 'o' mouth
    if mustache: box((x, fy - .005, hz - .05*h), (.14*h, .02, .035*h), hc, parent=head, bevel=.004)
    if glasses:
        for s in (-1, 1): box((x + s*.065*h, fy - .012, hz + .03*h), (.085*h, .008, .07*h), (.75, .6, .3), parent=head, bevel=0, rough=.3)
        box((x, fy - .012, hz + .05*h), (.05*h, .008, .01*h), (.75, .6, .3), parent=head, bevel=0)
    top = hz + hs*1.05/2
    if style == "short": box((x, y + .01, top + .02*h), (hs*1.06, hs*1.0, .07*h), hc, parent=head)
    elif style == "flattop": box((x, y + .01, top + .07*h), (hs*1.04, hs*.98, .16*h), hc, parent=head, bevel=.004)
    elif style == "big":                                                                         # big '90s perm
        for dx, dz, sz in ((0, .1, .5), (-.17, -.02, .3), (.17, -.02, .3), (-.2, -.17, .25), (.2, -.17, .25), (0, .02, .44)):
            box((x + dx*h, y + .05*h, top + dz*h), (sz*h, sz*.9*h, sz*.75*h), hc, parent=head, bevel=.03)
    elif style == "bob":
        box((x, y + .02*h, top + .02*h), (hs*1.14, hs*1.1, .1*h), hc, parent=head)
        for s in (-1, 1): box((x + s*hs*.55, y + .02*h, hz - .03*h), (.06*h, hs*1.05, .3*h), hc, parent=head)
    elif style == "pony":
        box((x, y + .01, top + .02*h), (hs*1.06, hs*1.0, .07*h), hc, parent=head)
        box((x, y + hs*.6, hz - .02*h), (.08*h, .1*h, .3*h), hc, parent=head)
    elif style == "bun":
        box((x, y + .01, top + .02*h), (hs*1.06, hs*1.0, .07*h), hc, parent=head); box((x, y + .02, top + .1*h), (.14*h, .14*h, .12*h), hc, parent=head, bevel=.03)
    elif style == "baldtop":
        for s in (-1, 1): box((x + s*hs*.5, y + .01, hz + .03*h), (.04*h, hs*.9, .14*h), hc, parent=head)
    head.rotation_euler.y = math.radians(tilt)
    return root

def dog(x, y, z, col=(.75, .55, .3)):
    box((x, y, z), (.24, .4, .22), col); box((x, y - .27, z + .12), (.2, .2, .18), col)
    box((x, y - .4, z + .09), (.1, .1, .08), [c*.8 for c in col]); box((x, y - .45, z + .1), (.04, .02, .03), (.02, .02, .02), bevel=0)
    for s in (-1, 1):
        box((x + s*.1, y - .27, z + .14), (.04, .06, .14), [c*.6 for c in col]); box((x + s*.05, y - .37, z + .17), (.025, .01, .025), (.02, .02, .02), bevel=0)
    box((x, y - .37, z + .02), (.06, .015, .08), (.85, .3, .35), bevel=0)                    # tongue

def studio(backdrop="mottled", seed=0):
    sc = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 1.2, 1.2), rotation=(math.radians(90), 0, 0))
    bd = bpy.context.object; bd.scale = (8, 5, 1)
    m = bpy.data.materials.new("backdrop"); m.use_nodes = True; nt = m.node_tree; N = nt.nodes; b = N["Principled BSDF"]
    b.inputs["Roughness"].default_value = 1
    noise = N.new("ShaderNodeTexNoise"); noise.inputs["Scale"].default_value = 3.5; noise.inputs["Detail"].default_value = 6
    ramp = N.new("ShaderNodeValToRGB")
    pal = {"mottled": ((.06, .1, .25), (.35, .45, .65)), "brown": ((.15, .09, .05), (.45, .32, .2)),
           "teal": ((.03, .18, .2), (.3, .55, .55)), "grey": ((.12, .12, .14), (.5, .5, .52))}[backdrop if backdrop != "laser" else "mottled"]
    ramp.color_ramp.elements[0].color = (*pal[0], 1); ramp.color_ramp.elements[1].color = (*pal[1], 1)
    ramp.color_ramp.elements[0].position = .3; ramp.color_ramp.elements[1].position = .75
    nt.links.new(noise.outputs["Fac"], ramp.inputs[0]); nt.links.new(ramp.outputs[0], b.inputs["Base Color"])
    if backdrop == "laser":                                                                      # the famous laser-beam backdrop
        b.inputs["Emission Strength"].default_value = 1.0
        wave = N.new("ShaderNodeTexWave"); wave.inputs["Scale"].default_value = 2.2; wave.inputs["Distortion"].default_value = 3
        wave.bands_direction = 'DIAGONAL'
        lr = N.new("ShaderNodeValToRGB"); lr.color_ramp.elements[0].position = .955; lr.color_ramp.elements[0].color = (0, 0, 0, 1)
        lr.color_ramp.elements[1].position = .97; lr.color_ramp.elements[1].color = (.2, .8, 1.0, 1)
        nt.links.new(wave.outputs["Fac"], lr.inputs[0]); nt.links.new(lr.outputs[0], b.inputs["Emission Color"])
    bd.data.materials.append(m)
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.02, .02, .02, 1)
    def area(loc, energy, size, col=(1, .96, .9)):
        bpy.ops.object.light_add(type='AREA', location=loc); L = bpy.context.object; L.data.energy = energy; L.data.size = size; L.data.color = col
        L.rotation_euler = (Vector((0, 0, 1.2)) - L.location).to_track_quat('-Z', 'Y').to_euler()
    area((-2.2, -3.0, 2.6), 140, 1.6); area((2.6, -2.5, 1.6), 45, 2.0); area((0, -.2, 3.2), 40, 1.0, (1, .9, .8))   # key, fill, hair light
    bpy.ops.object.camera_add(location=(0, -5.2, 1.45)); cam = bpy.context.object; sc.camera = cam
    cam.rotation_euler = (Vector((0, 0, 1.42)) - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.lens = 82
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = SPP; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 3
    sc.view_settings.view_transform = 'AgX'; sc.render.resolution_x, sc.render.resolution_y = 1024, 768
    return cam

def photo_01():   # mom, dad behind, two kids in front - classic mall portrait
    person(-.3, .35, 1.55, 1.0, 0, "brown", "flattop", (.15, .2, .35), tilt=6, mustache=True, collar=(.9, .9, .9), seed=1)
    person(.32, .3, 1.42, .92, 0, "blonde", "big", (.55, .1, .3), tilt=-8, seed=2)
    person(-.35, -.15, 1.0, .72, 0, "brown", "short", (.1, .45, .35), pattern=(.9, .75, .2), smile="tight", seed=3)
    person(.3, -.15, .92, .66, 0, "blonde", "pony", (.6, .35, .7), tilt=14, smile="o", seed=4)
def photo_02():   # couple in matching sweaters
    person(-.24, 0, 1.5, 1.0, 2, "black", "short", (.75, .7, .55), pattern=(.25, .3, .55), mustache=True, glasses=True, tilt=10, seed=5)
    person(.25, -.02, 1.42, .95, 2, "black", "bob", (.75, .7, .55), pattern=(.25, .3, .55), tilt=-12, seed=6)
def photo_03():   # grandparents and the dog
    person(-.26, .1, 1.45, .96, 4, "white", "baldtop", (.4, .3, .22), glasses=True, smile="tight", collar=(.85, .8, .7), seed=7)
    person(.27, .1, 1.38, .92, 4, "grey", "bun", (.55, .6, .75), glasses=True, tilt=-6, seed=8)
    dog(0, -.5, .98)
def photo_04():   # three siblings in matching denim, one fed up
    for i, (sk, hr, st, tl, sm) in enumerate(((1, "brown", "short", 0, "grin"), (1, "black", "pony", 18, "tight"), (1, "brown", "flattop", -4, "o"))):
        person(-.45 + i*.45, 0, 1.18 + (i % 2)*.12, .78 + (i % 2)*.06, sk, hr, st, (.25, .38, .6), tilt=tl, smile=sm, collar=(.85, .2, .2), seed=10 + i)
def photo_05():   # new parents with a baby, laser backdrop
    person(-.22, .1, 1.5, 1.0, 3, "black", "flattop", (.1, .1, .1), glasses=True, collar=(.85, .85, .85), seed=20)
    person(.26, .05, 1.42, .95, 3, "black", "big", (.85, .25, .45), tilt=-10, seed=21)
    person(.05, -.3, 1.02, .42, 3, "black", "baldtop", (.95, .95, .9), smile="o", tilt=8, seed=22)
PHOTOS = [(photo_01, "mottled"), (photo_02, "brown"), (photo_03, "grey"), (photo_04, "teal"), (photo_05, "laser")]
for i, (fn, bd) in enumerate(PHOTOS, 1):
    if ONLY and i not in ONLY: continue
    reset(); _mats.clear(); studio(bd); fn()
    bpy.context.scene.render.filepath = f"{OUT}/family_photo_{i:02d}.png"; bpy.ops.render.render(write_still=True); print("photo", i)
