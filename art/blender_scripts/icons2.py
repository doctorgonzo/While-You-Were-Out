"""Six more tool icons, same rules as icons.py: white on transparent, 256 x 256, readable at 32 px.
Run: python3 icons2.py <out_dir>"""
import sys, os, math
import cairocffi as cairo
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "icons.py")).read().split("# ---------------- money")[0]
exec(_src)                                       # icon(), rrect, circle, poly, line, arrow_arc, S, LW, OUT

@icon("icon_crowbar")
def _(c):                                         # long bar with a hooked, split end
    c.set_line_width(26); line(c, (60, 222), (196, 54))
    c.arc_negative(176, 46, 26, math.radians(20), math.radians(-160)); c.stroke()
    poly(c, [(46, 210), (78, 236), (40, 244)]); c.fill()
@icon("icon_saw")
def _(c):                                         # hand saw: toothed blade and a D handle
    poly(c, [(96, 74), (236, 150), (236, 186), (96, 150)]); c.fill()
    for k in range(7):
        x = 108 + k*19; y = 150 + (x - 96)*36/140
        poly(c, [(x, y - 2), (x + 19, y + 7), (x + 6, y + 20)]); c.fill()
    rrect(c, 22, 70, 84, 96, 26); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); rrect(c, 46, 96, 40, 44, 12); c.fill(); c.restore()
@icon("icon_brick")
def _(c):                                         # one brick in 3/4 view with its three core holes
    poly(c, [(28, 108), (78, 70), (228, 70), (178, 108)]); c.fill()
    c.rectangle(28, 118, 150, 84); c.fill()
    poly(c, [(188, 112), (228, 80), (228, 164), (188, 196)]); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR)
    for x in (90, 128, 166): c.save(); c.translate(x - 12, 89); c.scale(1, .45); c.arc(0, 0, 14, 0, 2*math.pi); c.restore(); c.fill()
    c.restore()
@icon("icon_photo_camera")
def _(c):
    rrect(c, 20, 74, 216, 146, 22); c.fill()
    c.rectangle(70, 50, 64, 30); c.fill(); c.rectangle(176, 56, 36, 18); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); circle(c, 128, 146, 52); c.fill(); c.restore()
    circle(c, 128, 146, 30); c.fill()
@icon("icon_drone")
def _(c):                                         # four rotors on crossed arms, body in the middle
    c.set_line_width(22); line(c, (66, 66), (190, 190)); line(c, (190, 66), (66, 190))
    for x, y in ((62, 62), (194, 62), (62, 194), (194, 194)):
        c.set_line_width(14); c.save(); c.translate(x, y); c.scale(1, .32); circle(c, 0, 0, 46); c.restore(); c.stroke()
        circle(c, x, y, 12); c.fill()
    rrect(c, 96, 100, 64, 56, 14); c.fill()
@icon("icon_empty_hands")
def _(c):                                         # two open palms, nothing in them
    for s in (-1, 1):
        c.save(); c.translate(128 + s*58, 0); c.scale(-s, 1)
        rrect(c, -40, 112, 80, 104, 26); c.fill()                                 # palm
        for k, (x, h) in enumerate(((-32, 62), (-12, 82), (8, 78), (28, 60))):
            rrect(c, x - 9, 112 - h + 20, 18, h, 9); c.fill()                       # fingers
        c.save(); c.translate(40, 166); c.rotate(-.7); rrect(c, -10, -46, 20, 50, 10); c.fill(); c.restore()   # thumb
        c.restore()

from PIL import Image
names = ["icon_crowbar", "icon_saw", "icon_brick", "icon_photo_camera", "icon_drone", "icon_empty_hands"]
sheet = Image.new("RGBA", (len(names)*80, 140), (60, 64, 72, 255))
for i, n in enumerate(names):
    im = Image.open(f"{OUT}/{n}.png")
    sheet.alpha_composite(im.resize((64, 64), Image.LANCZOS), (i*80 + 8, 8))
    sheet.alpha_composite(im.resize((32, 32), Image.LANCZOS), (i*80 + 24, 90))
sheet.save("/tmp/icons2_sheet.png"); print(len(names), "icons")
