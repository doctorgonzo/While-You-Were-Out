"""Flat one-colour UI icons: white on transparent, 256 x 256, bold enough to read at 32 px. The game tints them.
Run: python3 icons.py <out_dir>"""
import sys, os, math
import cairocffi as cairo
OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
S = 256; LW = 22                     # stroke width that survives scaling to 32 px (~3 px)

def icon(name):
    def deco(fn):
        surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, S, S); c = cairo.Context(surf)
        c.set_source_rgba(1, 1, 1, 1); c.set_line_width(LW); c.set_line_cap(cairo.LINE_CAP_ROUND); c.set_line_join(cairo.LINE_JOIN_ROUND)
        fn(c); surf.write_to_png(f"{OUT}/{name}.png"); return fn
    return deco
def rrect(c, x, y, w, h, r):
    c.new_sub_path(); c.arc(x + w - r, y + r, r, -math.pi/2, 0); c.arc(x + w - r, y + h - r, r, 0, math.pi/2)
    c.arc(x + r, y + h - r, r, math.pi/2, math.pi); c.arc(x + r, y + r, r, math.pi, 3*math.pi/2); c.close_path()
def circle(c, x, y, r): c.new_sub_path(); c.arc(x, y, r, 0, 2*math.pi)
def poly(c, pts): c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]; c.close_path()
def line(c, *pts): c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]; c.stroke()
def clear(c):
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR)
def done_clear(c): c.restore()
def arrow_arc(c, cx, cy, r, a0, a1, ccw):
    """Thick arc with an arrow head at a1."""
    if ccw: c.arc_negative(cx, cy, r, a0, a1)
    else: c.arc(cx, cy, r, a0, a1)
    c.stroke()
    ex, ey = cx + r*math.cos(a1), cy + r*math.sin(a1)
    t = a1 + (-math.pi/2 if ccw else math.pi/2)                 # tangent direction of travel
    tx, ty = math.cos(t), math.sin(t); nx, ny = math.cos(a1), math.sin(a1)
    poly(c, [(ex + tx*34, ey + ty*34), (ex + nx*30 - tx*6, ey + ny*30 - ty*6), (ex - nx*30 - tx*6, ey - ny*30 - ty*6)]); c.fill()

# ---------------- money ----------------
@icon("icon_vault")
def _(c):
    rrect(c, 28, 36, 200, 184, 24); c.stroke()
    circle(c, 128, 128, 52); c.stroke()
    for k in range(4):
        a = k*math.pi/2 + math.pi/4
        line(c, (128 + 18*math.cos(a), 128 + 18*math.sin(a)), (128 + 44*math.cos(a), 128 + 44*math.sin(a)))
    circle(c, 128, 128, 12); c.fill()
    c.rectangle(48, 218, 32, 18); c.fill(); c.rectangle(176, 218, 32, 18); c.fill()
@icon("icon_bank")
def _(c):
    poly(c, [(128, 22), (236, 82), (20, 82)]); c.fill()
    for x in (56, 104, 152, 200): c.rectangle(x - 12, 100, 24, 96); c.fill()
    c.rectangle(24, 206, 208, 28); c.fill()
@icon("icon_debt")
def _(c):                                             # a bill with a downward arrow: money owed
    rrect(c, 40, 24, 132, 168, 14); c.stroke()
    for y in (68, 104, 140): line(c, (72, y), (140, y))
    c.set_line_width(26); line(c, (196, 120), (196, 222)); c.set_line_width(LW)
    poly(c, [(150, 186), (242, 186), (196, 240)]); c.fill()
@icon("icon_storage")
def _(c):                                             # a storage box with a lid and a handle hole
    c.rectangle(20, 40, 216, 52); c.fill()
    rrect(c, 36, 92, 184, 136, 10); c.stroke()
    rrect(c, 92, 120, 72, 26, 12); c.fill()
@icon("icon_job")
def _(c):                                             # a briefcase
    rrect(c, 22, 76, 212, 150, 22); c.stroke()
    rrect(c, 88, 34, 80, 52, 14); c.stroke()
    line(c, (22, 140), (234, 140))
    c.rectangle(112, 124, 32, 32); c.fill()
@icon("icon_sell")
def _(c):                                             # a price tag
    poly(c, [(30, 40), (120, 40), (226, 146), (146, 226), (40, 120)]); c.stroke()
    circle(c, 78, 88, 18); c.fill()

# ---------------- building ----------------
@icon("icon_rooms")
def _(c):                                             # floor plan: four rooms
    c.rectangle(30, 30, 196, 196); c.stroke()
    line(c, (128, 30), (128, 100)); line(c, (128, 150), (128, 226))
    line(c, (30, 128), (90, 128)); line(c, (166, 128), (226, 128))
@icon("icon_walls")
def _(c):                                             # brick wall
    rows = [(36, 88), (88, 140), (140, 192)]
    for i, (y0, y1) in enumerate(rows):
        off = 0 if i % 2 == 0 else 46
        for x in range(-92 + off, 260, 92):
            x0, x1 = max(28, x + 6), min(228, x + 86)
            if x1 - x0 > 20: c.rectangle(x0, y0 + 4, x1 - x0, y1 - y0 - 8); c.fill()
    c.rectangle(20, 200, 216, 20); c.fill()
@icon("icon_traps")
def _(c):                                             # a sprung bear-trap jaw
    c.arc(128, 150, 92, math.pi, 2*math.pi); c.stroke()
    for k in range(7):
        x = 50 + k*26; poly(c, [(x - 12, 150), (x + 12, 150), (x, 116)]); c.fill()
    c.rectangle(24, 150, 208, 22); c.fill()
    circle(c, 128, 204, 26); c.stroke()
@icon("icon_security")
def _(c):                                             # a security camera on its bracket
    poly(c, [(40, 76), (190, 36), (210, 104), (60, 144)]); c.fill()
    poly(c, [(206, 70), (236, 62), (244, 92), (214, 100)]); c.fill()
    line(c, (112, 120), (124, 168), (60, 186)); c.rectangle(24, 164, 24, 64); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); circle(c, 90, 96, 14); c.fill(); c.restore()
@icon("icon_furniture")
def _(c):                                             # an armchair
    rrect(c, 56, 30, 144, 104, 20); c.fill()
    rrect(c, 20, 96, 50, 104, 18); c.fill(); rrect(c, 186, 96, 50, 104, 18); c.fill()
    c.rectangle(70, 140, 116, 60); c.fill()
    c.rectangle(34, 196, 26, 34); c.fill(); c.rectangle(196, 196, 26, 34); c.fill()
@icon("icon_loot")
def _(c):                                             # a sack with a dollar sign
    poly(c, [(100, 40), (156, 40), (140, 70), (116, 70)]); c.fill()
    c.move_to(116, 70); c.curve_to(30, 110, 20, 232, 128, 232); c.curve_to(236, 232, 226, 110, 140, 70); c.close_path(); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); c.set_line_width(18)
    c.move_to(152, 132); c.curve_to(140, 118, 104, 118, 104, 142); c.curve_to(104, 166, 152, 158, 152, 184)
    c.curve_to(152, 208, 112, 206, 102, 192); c.stroke(); line(c, (128, 108), (128, 216)); c.restore()
@icon("icon_outside")
def _(c):                                             # a tree and the sun
    circle(c, 196, 60, 32); c.fill()
    circle(c, 96, 104, 62); c.fill()
    c.rectangle(84, 150, 24, 76); c.fill()
    c.rectangle(20, 222, 216, 14); c.fill()
@icon("icon_undo")
def _(c): arrow_arc(c, 136, 140, 76, 0.2, math.pi + .35, True)
@icon("icon_redo")
def _(c): arrow_arc(c, 120, 140, 76, math.pi - .2, -.35, False)
@icon("icon_turn")
def _(c):                                             # rotate a piece: square with a turning arrow round it
    c.rectangle(92, 92, 72, 72); c.fill()
    arrow_arc(c, 128, 128, 92, math.pi*.75, math.pi*2.35, False)
@icon("icon_erase")
def _(c):                                             # an eraser, tipped
    c.save(); c.translate(128, 128); c.rotate(-math.pi/4)
    rrect(c, -100, -44, 200, 88, 14); c.stroke()
    c.rectangle(-100, -44, 80, 88); c.fill()
    c.restore()
    line(c, (130, 226), (232, 226))

# contact sheet: each at 256 and at 32 px on grey
from PIL import Image
names = sorted(f[:-4] for f in os.listdir(OUT) if f.endswith(".png"))
sheet = Image.new("RGBA", (len(names)*80, 140), (60, 64, 72, 255))
for i, n in enumerate(names):
    im = Image.open(f"{OUT}/{n}.png")
    sheet.alpha_composite(im.resize((64, 64), Image.LANCZOS), (i*80 + 8, 8))
    sheet.alpha_composite(im.resize((32, 32), Image.LANCZOS), (i*80 + 24, 90))
sheet.save("/tmp/icons_sheet.png"); print(len(names), "icons")
