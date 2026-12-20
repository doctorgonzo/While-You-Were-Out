"""Art brief 21 part 1: dog_bed, drugged_steak, beware_sign.  Run: python3 dog_props.py <out_dir>"""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OUT = sys.argv[-1]
from wywo import *
from props_util import *
from kit3 import block_text, report_and_export
import bpy, bmesh
from mathutils import Vector, Matrix
mats = setup(OUT); MP = mats["palette"]
pi = math.pi
ITEMS = []
def item(name, build, folder): o = obj(name, build, MP); ITEMS.append((name, o, folder)); return o

def dog_bed(bm):   # oval, 0.9 x 0.7 x 0.15; rim low at the front (-Y = Unity +Z); cushion top 0.06 with a dent
    n = 20
    for i in range(n):
        a0, a1 = 2*pi*i/n, 2*pi*(i + 1)/n; am = (a0 + a1)/2
        front = max(0, -math.sin(am))                       # 1 at the front (-Y)
        h = .15 - .08*front**2
        p = lambda a, rx, ry: (rx*math.cos(a), ry*math.sin(a))
        o0, o1 = p(a0, .45, .35), p(a1, .45, .35); i0, i1 = p(a0, .33, .24), p(a1, .33, .24)
        v = [bm.verts.new((x, y, z)) for (x, y), z in ((o0, 0), (o1, 0), (i1, 0), (i0, 0), (o0, h), (o1, h), (i1, h), (i0, h))]
        for idx, col in (((0, 1, 5, 4), "fabric_mauve"), ((3, 7, 6, 2), "fabric_mauve"), ((4, 5, 6, 7), "mauve_dark"), ((0, 3, 2, 1), "black")):
            f = bm.faces.new([v[k] for k in idx]); paint(bm, [f], col)
    # cushion: flat oval (fan) at 0.06, with a dented middle at 0.045
    c = bm.verts.new((0, .02, .045)); ring = [bm.verts.new((.335*math.cos(2*pi*i/n), .245*math.sin(2*pi*i/n), .06)) for i in range(n)]
    for i in range(n):
        f = bm.faces.new((c, ring[i], ring[(i + 1) % n])); paint(bm, [f], "fabric_teal")
    base = [bm.verts.new((.335*math.cos(2*pi*i/n), .245*math.sin(2*pi*i/n), 0)) for i in range(n)]
    for i in range(n):
        f = bm.faces.new((base[i], base[(i + 1) % n], ring[(i + 1) % n], ring[i])); paint(bm, [f], "fabric_teal")
    # chew toy at the edge: a bone and a chewed ball
    for x in (.18, .3): cyl(bm, (x, .12, .085), .02, .045, "Y", "porcelain", 6)
    B(bm, (.18, .11, .075), (.3, .13, .095), "porcelain")
    cyl(bm, (-.22, .1, .09), .035, .06, "Z", "red", 8)
item("dog_bed", dog_bed, "props_furniture")

def steak(bm):   # T-bone, 0.2 x 0.14 x 0.03, pivot = middle (where the hand holds it), lies flat, pills on top
    pts = [(-.1, -.02), (-.085, .05), (-.04, .07), (.03, .068), (.08, .05), (.1, .01), (.095, -.04), (.06, -.068), (-.01, -.07), (-.07, -.055)]
    def slab(z0, z1, col, sc=1.0, dz=0):
        top = [bm.verts.new((x*sc, y*sc, z1)) for x, y in pts]; bot = [bm.verts.new((x*sc, y*sc, z0)) for x, y in pts]
        f = bm.faces.new(top); paint(bm, [f], col); f2 = bm.faces.new(bot[::-1]); paint(bm, [f2], col)
        for i in range(len(pts)):
            f3 = bm.faces.new((bot[i], bot[(i + 1) % len(pts)], top[(i + 1) % len(pts)], top[i])); paint(bm, [f3], "porcelain" if col == "red" else col)
    slab(-.015, .012, "red")                                                    # meat, its side is the fat rim
    B(bm, (-.008, -.07, -.015), (.008, .07, .016), "porcelain")               # the T of bone
    B(bm, (-.008, .04, -.015), (.06, .056, .016), "porcelain")
    B(bm, (-.1, -.024, .011), (-.06, -.012, .0125), "porcelain")              # fat marbling
    for x, y in ((-.05, .02), (.035, -.03), (-.03, -.04)):                     # pills, bright blue, sticking up
        B(bm, (x - .012, y - .007, .012), (x + .012, y + .007, .022), "blanket")
item("drugged_steak", steak, "props_tools")

def beware(bm):   # yard sign on a stake, 0.5 x 0.06 x 0.9; writing faces -Y (Unity +Z); stake 0.1 into the ground
    B(bm, (-.02, -.01, -.1), (.02, .03, .55), "fence_wood")
    B(bm, (-.25, -.01, .5), (.25, .0, .9), "porcelain")                       # sign board (weathered white)
    B(bm, (-.25, -.0105, .5), (.25, -.01, .52), "dirt"); B(bm, (-.25, -.0105, .88), (.25, -.01, .9), "dirt")
    B(bm, (-.25, .0, .78), (-.2, .01, .9), "fence_wood") if False else None
    def txt(s, z, cell, col):
        bef = set(bm.verts); block_text(bm, s, 0, z, cell, -.011, 0, col)
    txt("BEWARE", .875, .011, "red"); txt("OF DOG", .79, .011, "black")
    # black dog head silhouette (side view, facing left) under the words
    for x0, z0, x1, z1 in ((-.07, .54, .06, .64), (-.13, .565, -.07, .62), (-.15, .57, -.13, .6), (.02, .64, .06, .7), (-.03, .64, .0, .68), (.06, .53, .12, .6)):
        B(bm, (x0, -.012, z0), (x1, -.011, z1), "black")
    B(bm, (-.1, -.0125, .605), (-.09, -.012, .615), "porcelain")             # eye
    B(bm, (-.13, -.0125, .56), (-.1, -.012, .57), "red")                     # tongue
item("beware_sign", beware, "props_outside")

report_and_export(ITEMS, OUT)
