"""UI brief 1 icons: build-group tabs and building actions. White on transparent, 256 x 256, like the other menu icons.
Run: python3 icons5.py <out_dir>"""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
src = open(f"{HERE}/icons.py").read(); exec(src[:src.index("# ---------------- money")])

# ---------------- build groups (tabs) ----------------
@icon("icon_ready_made")                       # a house with a star on it
def _(c):
    poly(c, [(40, 120), (128, 44), (216, 120)]); c.stroke(); rrect(c, 62, 118, 132, 100, 6); c.stroke()
    pts = [(128 + (34 if k % 2 == 0 else 14)*math.cos(-math.pi/2 + k*math.pi/5), 168 + (34 if k % 2 == 0 else 14)*math.sin(-math.pi/2 + k*math.pi/5)) for k in range(10)]
    poly(c, pts); c.fill()
@icon("icon_doors")                             # a door with a knob, ajar
def _(c):
    line(c, (64, 228), (64, 32), (192, 32), (192, 228)); poly(c, [(76, 44), (160, 60), (160, 220), (76, 216)]); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); circle(c, 142, 138, 10); c.fill(); c.restore()
@icon("icon_wiring")                            # a plug and a wire with a kink
def _(c):
    rrect(c, 40, 92, 72, 72, 10); c.fill(); line(c, (112, 108), (150, 108)); line(c, (112, 148), (150, 148))
    line(c, (40, 128), (20, 128)); c.set_line_width(14); line(c, (20, 128), (20, 210), (120, 210), (150, 180), (236, 180))
@icon("icon_kitchen")                           # a tap dripping
def _(c):
    line(c, (40, 70), (150, 70), (180, 100), (180, 140)); line(c, (96, 70), (96, 40)); line(c, (66, 40), (126, 40))
    c.move_to(180, 170); c.curve_to(200, 200, 196, 226, 180, 226); c.curve_to(164, 226, 160, 200, 180, 170); c.fill()
@icon("icon_decor")                             # a framed picture with a mountain
def _(c):
    rrect(c, 32, 50, 192, 156, 8); c.stroke(); poly(c, [(56, 186), (110, 110), (146, 156), (168, 132), (204, 186)]); c.fill(); circle(c, 176, 88, 14); c.fill()
@icon("icon_dogs")                              # a dog bone
def _(c):
    c.set_line_width(40); line(c, (78, 178), (178, 78))
    for x, y in ((60, 172), (84, 196), (172, 60), (196, 84)): circle(c, x, y, 26); c.fill()
@icon("icon_shop_fittings")                     # a shop front with a striped awning
def _(c):
    poly(c, [(28, 110), (52, 52), (204, 52), (228, 110)]); c.stroke()
    for x in (52, 104, 156): poly(c, [(x + 4, 56), (x + 26, 56), (x + 26, 106), (x - 10, 106)]); c.fill()
    line(c, (48, 110), (48, 222), (208, 222), (208, 110)); rrect(c, 100, 150, 56, 72, 4); c.stroke()

# ---------------- building actions ----------------
@icon("icon_story_up")                          # floors with an up arrow
def _(c):
    for y in (150, 196): rrect(c, 30, y, 120, 30, 4); c.stroke()
    poly(c, [(196, 40), (240, 104), (212, 104), (212, 220), (180, 220), (180, 104), (152, 104)]); c.fill()
@icon("icon_story_down")
def _(c):
    for y in (40, 86): rrect(c, 30, y, 120, 30, 4); c.stroke()
    poly(c, [(196, 220), (240, 156), (212, 156), (212, 40), (180, 40), (180, 156), (152, 156)]); c.fill()
@icon("icon_prove")                             # a seal with a check mark: the house goes live
def _(c):
    pts = [(128 + (100 if k % 2 == 0 else 84)*math.cos(k*math.pi/12), 128 + (100 if k % 2 == 0 else 84)*math.sin(k*math.pi/12)) for k in range(24)]
    poly(c, pts); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); c.set_line_width(30); line(c, (82, 132), (116, 166), (178, 96)); c.restore()
@icon("icon_rob")                               # a burglar's eye mask
def _(c):
    c.move_to(24, 110); c.curve_to(60, 70, 196, 70, 232, 110); c.curve_to(224, 170, 160, 178, 128, 150); c.curve_to(96, 178, 32, 170, 24, 110); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR)
    for x in (84, 172): c.save(); c.translate(x, 120); c.scale(1.5, 1); circle(c, 0, 0, 16); c.fill(); c.restore()
    c.restore()
@icon("icon_go_in")                             # arrow into a doorway
def _(c):
    line(c, (150, 36), (220, 36), (220, 220), (150, 220))
    poly(c, [(176, 128), (116, 76), (116, 108), (30, 108), (30, 148), (116, 148), (116, 180)]); c.fill()
@icon("icon_go_out")                            # arrow out of a doorway
def _(c):
    line(c, (106, 36), (36, 36), (36, 220), (106, 220))
    poly(c, [(232, 128), (172, 76), (172, 108), (86, 108), (86, 148), (172, 148), (172, 180)]); c.fill()
@icon("icon_money")                             # a stack of bills with a dollar sign
def _(c):
    for k in range(3): rrect(c, 34 + k*10, 150 - k*36, 172, 70, 8); c.stroke() if k < 2 else c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); c.select_font_face("DejaVu Sans", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD); c.set_font_size(70)
    xb, yb, w, h, _, _ = c.text_extents("$"); c.move_to(140 - w/2 - xb, 113 - h/2 - yb); c.show_text("$"); c.restore()
@icon("icon_save")                              # a floppy disk
def _(c):
    poly(c, [(36, 36), (190, 36), (220, 66), (220, 220), (36, 220)]); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); c.rectangle(74, 36, 100, 58); c.fill(); c.rectangle(64, 136, 128, 84); c.fill(); c.restore()
    c.rectangle(146, 48, 18, 36); c.fill()
@icon("icon_warning")                           # a triangle with !
def _(c):
    poly(c, [(128, 24), (236, 220), (20, 220)]); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); c.set_line_width(26); line(c, (128, 92), (128, 156)); circle(c, 128, 190, 14); c.fill(); c.restore()
@icon("icon_locked")                            # a padlock: shown on disabled buttons
def _(c):
    c.set_line_width(26); c.arc(128, 104, 50, math.pi, 2*math.pi); c.stroke(); line(c, (78, 104), (78, 120)); line(c, (178, 104), (178, 120))
    rrect(c, 46, 118, 164, 112, 12); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); circle(c, 128, 164, 16); c.fill(); c.rectangle(120, 164, 16, 36); c.fill(); c.restore()
@icon("icon_wire_link")                         # two plates joined by a wire: "what's wired to what"
def _(c):
    rrect(c, 24, 160, 70, 50, 8); c.fill(); rrect(c, 162, 46, 70, 50, 8); c.fill()
    c.set_line_width(14); c.move_to(94, 185); c.curve_to(150, 185, 110, 70, 162, 70); c.stroke()
    circle(c, 128, 128, 14); c.fill()
@icon("icon_slots")                             # save slots: three floppies fanned
def _(c):
    for k, (x, y) in enumerate(((40, 70), (90, 50), (140, 30))): rrect(c, x, y, 90, 90 + 40, 6); c.stroke() if k < 2 else c.fill()
