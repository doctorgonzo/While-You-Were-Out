"""Art briefs 12 and 13: blinds_closed and blinds_open (props_furniture), and the wet-lens overlay.
Pivot at the centre of the back, top edge at +0.75, front -Y, 1 x 0.06 x 1.5.
Run: python3 blinds.py <out_dir>"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wywo import *
from props_util import *
from kit3 import *
import bpy, bmesh
from mathutils import Vector, Matrix
OUT = sys.argv[-1]; mats = setup(OUT); MP = mats["palette"]
pi = math.pi
SLAT = "porcelain"                                       # off-white aluminium
W = .98                                                  # slat length inside the 1.0 rail
def head_rail(bm):
    B(bm, (-.5, -.05, .7), (.5, -.005, .75), "plastic_beige")                     # head rail, flush with the top edge
    for s in (-1, 1): B(bm, (s*.47 - .02, -.005, .705), (s*.47 + .02, 0, .745), "metal")   # brackets to the window frame
    B(bm, (.42, -.052, .715), (.46, -.05, .735), "plastic_grey")                  # tilt mechanism cover
def slat(bm, z, tilt, bend=False):
    bef = set(bm.verts)
    B(bm, (-W/2, -.027, -.0015), (W/2, .027, .0015), SLAT)
    M = Matrix.Translation((0, -.03, z)) @ Matrix.Rotation(tilt, 4, "X")
    bmesh.ops.transform(bm, matrix=M, verts=[v for v in bm.verts if v not in bef])
    if bend:                                                                        # one slat, kinked down at one end
        for v in [v for v in bm.verts if v not in bef]:
            if v.co.x > .15: v.co.z -= (v.co.x - .15)*.12; v.co.y -= (v.co.x - .15)*.05
def cord(bm, z_bottom):
    cyl(bm, (.44, -.055, (.72 + z_bottom)/2), .002, .72 - z_bottom, "Z", "porcelain", 4)
    cyl(bm, (.44, -.055, z_bottom - .02), .008, .04, "Z", "plastic_beige", 6)    # tassel / cord pull
    cyl(bm, (.38, -.055, .35), .003, .7, "Z", "plastic_grey", 4) if False else None

def closed(bm):
    head_rail(bm)
    n = 31; top, bot = .69, -.71
    for k in range(n):                                                              # 5 cm slats, tilted shut and overlapping: no gaps
        z = top - k*(top - bot)/(n - 1)
        slat(bm, z, math.radians(70), bend=(k == 19))
    for x in (-.3, .3): cyl(bm, (x, -.03, -.01), .0015, 1.42, "Z", "plastic_beige", 4)   # ladder strings
    B(bm, (-.49, -.045, -.75), (.49, -.015, -.725), "plastic_beige")               # bottom rail
    cord(bm, -.25)
def opened(bm):
    head_rail(bm)
    n = 14
    for k in range(n):                                                              # tight stack about 0.2 tall under the rail
        z = .69 - k*.013
        slat(bm, z, 0, bend=False)
    bef = set(bm.verts)                                                             # the bent slat, poking out of the stack
    B(bm, (-W/2, -.027, -.0015), (W/2, .027, .0015), SLAT)
    for v in [v for v in bm.verts if v not in bef]:
        v.co.y -= .03; v.co.z += .6
        if v.co.x > .15: v.co.z -= (v.co.x - .15)*.12; v.co.y -= (v.co.x - .15)*.05
    B(bm, (-.49, -.045, .495), (.49, -.015, .52), "plastic_beige")                 # bottom rail under the stack (stack ~0.2)
    for x in (-.3, .3): cyl(bm, (x, -.03, .6), .0015, .2, "Z", "plastic_beige", 4)
    cord(bm, -.6)                                                                    # cord hangs to 0.6 below the middle
ITEMS = [("blinds_closed", obj("blinds_closed", closed, MP), "props_furniture"),
         ("blinds_open", obj("blinds_open", opened, MP), "props_furniture")]
report_and_export(ITEMS, OUT)

# ---- art/ui/lens_wet.png 1920 x 1080, transparent: beads and runs, thicker at the edges ----
import numpy as np, cv2
Wd, Ht = 1920, 1080
rnd = np.random.default_rng(7)
mask = np.zeros((Ht, Wd), np.uint8)                       # union of all water
spec = np.zeros((Ht, Wd), np.uint8)                       # highlight spots
def bead(cx, cy, r):
    cv2.ellipse(mask, (int(cx), int(cy)), (int(r), int(r*.93)), 0, 0, 360, 255, -1, cv2.LINE_AA)
    if r > 4:
        cv2.ellipse(spec, (int(cx - r*.35), int(cy - r*.4)), (max(1, int(r*.28)), max(1, int(r*.2))), -30, 0, 360, 255, -1, cv2.LINE_AA)
n = 0
while n < 1300:
    cx, cy = rnd.uniform(0, Wd), rnd.uniform(0, Ht)
    e = max(abs(cx/Wd - .5), abs(cy/Ht - .5))*2
    if rnd.random() > .06 + .94*e**2.4: continue          # thicker toward the edges and corners
    bead(cx, cy, rnd.uniform(3, 9) + 24*rnd.random()**4*(.4 + e)); n += 1
for k in range(8):                                        # a few runs: a fat drop with a tapering trail behind it
    cx = float(rnd.choice([rnd.uniform(20, 320), rnd.uniform(1600, 1900), rnd.uniform(320, 1600)]))
    cy = rnd.uniform(0, 450); L = rnd.uniform(180, 520); r = rnd.uniform(6, 11)
    pts = [(cx + 7*math.sin(t*.012 + k), cy + t) for t in np.arange(0, L, 4)]
    for j, (x, y) in enumerate(pts):
        w = r*(.35 + .65*j/len(pts))
        cv2.circle(mask, (int(x), int(y)), max(1, int(w)), 255, -1, cv2.LINE_AA)
    x, y = pts[-1]; bead(x, y + r*.6, r*1.5)
    cv2.line(spec, (int(pts[0][0] - 2), int(pts[0][1])), (int(x - 2), int(y)), 160, 2, cv2.LINE_AA)
m = mask.astype(np.float32)/255
inner = cv2.erode(mask, np.ones((5, 5), np.uint8)).astype(np.float32)/255
rim = cv2.GaussianBlur(np.clip(m - inner, 0, 1), (0, 0), 1.6)                   # soft dark edges
shade = cv2.GaussianBlur(np.clip(m - cv2.GaussianBlur(inner, (0, 0), 3), 0, 1), (0, 0), 2)
hl = cv2.GaussianBlur(spec.astype(np.float32)/255, (0, 0), 1.2)
a = np.clip(rim*.6 + shade*.25 + m*.07, 0, 1)
rgb = np.zeros((Ht, Wd, 3), np.float32); rgb[:] = (.07, .09, .1)
rgb = rgb*(1 - hl[..., None]) + np.array((.93, .96, 1.0))*hl[..., None]
a = np.clip(np.maximum(a, hl*.9), 0, 1)
out = (np.dstack([rgb, a])*255).astype(np.uint8)
os.makedirs(f"{OUT}/art_ui", exist_ok=True)
cv2.imwrite(f"{OUT}/art_ui/lens_wet.png", cv2.cvtColor(out, cv2.COLOR_RGBA2BGRA)); print("lens_wet")
