"""icon_wanted (art brief 4) and the five pause-screen icons (art brief 18). Same rules as icons.py.
Run: python3 icons3.py <out_dir>"""
import sys, os, math
import cairocffi as cairo
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "icons.py")).read().split("# ---------------- money")[0]
exec(_src)
def hole(c, fn):
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); fn(); c.restore()

@icon("icon_wanted")
def _(c):                                           # old poster, torn corner, masked face, a bar where the word would be
    poly(c, [(40, 20), (216, 20), (216, 200), (196, 236), (40, 236)]); c.fill()
    def cut():
        c.rectangle(64, 38, 128, 22); c.fill()                                       # header bar (no letters)
        circle(c, 128, 132, 54); c.fill()                                             # face window
        c.rectangle(64, 200, 92, 14); c.fill()                                        # reward bar
        poly(c, [(196, 236), (216, 200), (190, 206)]); c.fill()                       # the torn corner
    hole(c, cut)
    circle(c, 128, 132, 42); c.fill()                                                  # balaclava head
    def eyes(): c.rectangle(98, 116, 60, 18); c.fill()
    hole(c, eyes)
    circle(c, 112, 125, 6); c.fill(); circle(c, 144, 125, 6); c.fill()                # eyes in the slot
    for x, y in ((52, 30), (204, 30)): circle(c, x, y, 7); c.fill()                     # tacks (inside the paper)
@icon("icon_resume")
def _(c): poly(c, [(76, 40), (212, 128), (76, 216)]); c.fill()
@icon("icon_settings")
def _(c):                                           # a gear
    n = 8; R0, R1 = 74, 104
    pts = []
    for k in range(n*2):
        a0 = k*math.pi/n - .17; a1 = k*math.pi/n + .17
        r = R1 if k % 2 == 0 else R0
        pts += [(128 + r*math.cos(a0), 128 + r*math.sin(a0)), (128 + r*math.cos(a1), 128 + r*math.sin(a1))]
    poly(c, pts); c.fill()
    hole(c, lambda: (circle(c, 128, 128, 36), c.fill()))
@icon("icon_build")
def _(c):                                           # house outline with a hammer over it
    c.set_line_width(20); poly(c, [(36, 118), (128, 40), (220, 118), (220, 228), (36, 228)]); c.stroke()
    c.save(); c.translate(128, 150); c.rotate(-math.pi/4)
    hole(c, lambda: (c.rectangle(-16, -78, 32, 150), c.fill(), c.rectangle(-58, -96, 116, 52), c.fill()))   # clear a gap round it
    c.rectangle(-9, -70, 18, 132); c.fill()                                           # handle
    rrect(c, -48, -88, 96, 36, 6); c.fill()                                           # head
    c.restore()
@icon("icon_admin")
def _(c):                                           # a ring of keys
    c.set_line_width(18); circle(c, 92, 86, 52); c.stroke()
    for ang in (.3, .95, 1.6):
        c.save(); c.translate(92 + 52*math.cos(ang), 86 + 52*math.sin(ang)); c.rotate(ang - math.pi/2)
        circle(c, 0, 26, 20); c.fill(); hole(c, lambda: (circle(c, 0, 26, 7), c.fill()))
        c.rectangle(-7, 40, 14, 78); c.fill(); c.rectangle(7, 92, 16, 10); c.fill(); c.rectangle(7, 108, 12, 10); c.fill()
        c.restore()
@icon("icon_quit")
def _(c):                                           # door ajar with an arrow going out
    c.set_line_width(18); line(c, (150, 60), (150, 30), (40, 30), (40, 226), (150, 226), (150, 196))
    poly(c, [(40, 30), (110, 52), (110, 244), (40, 226)]); c.fill()                   # the door, swung open toward us
    c.set_line_width(24); line(c, (124, 128), (196, 128))
    poly(c, [(244, 128), (190, 82), (190, 174)]); c.fill()

from PIL import Image
names = ["icon_wanted", "icon_resume", "icon_settings", "icon_build", "icon_admin", "icon_quit"]
sheet = Image.new("RGBA", (len(names)*80, 140), (60, 64, 72, 255))
for i, n in enumerate(names):
    im = Image.open(f"{OUT}/{n}.png")
    sheet.alpha_composite(im.resize((64, 64), Image.LANCZOS), (i*80 + 8, 8))
    sheet.alpha_composite(im.resize((32, 32), Image.LANCZOS), (i*80 + 24, 90))
sheet.save("/tmp/icons3_sheet.png"); sheet.resize((sheet.width*2, sheet.height*2), Image.NEAREST).save("/tmp/icons3_big.png"); print("ok")
