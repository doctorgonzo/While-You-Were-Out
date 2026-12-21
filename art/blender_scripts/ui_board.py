"""UI brief 1: style board + building-screen mockup, drawn with the brief's 11 colours, plus 9-slice sprite kit.
Run: python3 ui_board.py <icons_dir> <out_dir>"""
import sys, os, glob
from PIL import Image, ImageDraw, ImageFont
ICONS, OUT = sys.argv[-2], sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
H = lambda h: tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))
bg, panel, panel2, line, ink, dim, faint, pink, green, red, gold = map(H, ("#0f1420", "#171d2b", "#1d2436", "#262f45", "#e8e4d4", "#8b90a3", "#5a6078", "#f7b3c6", "#7fd6a4", "#ff7a7a", "#f2c46d"))
FB = "/usr/share/fonts/truetype/google-fonts/ofl/archivoblack/ArchivoBlack-Regular.ttf"
FR = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"; FRB = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
if not os.path.exists(FR): FR = FRB = FB
def font(p, s): return ImageFont.truetype(p, s)
E = 2
def bevel(d, r, sunk=False, hi=line, lo=bg):
    x0, y0, x1, y1 = r
    if sunk: hi, lo = lo, hi
    d.rectangle((x0, y0, x1 - 1, y0 + E - 1), hi); d.rectangle((x0, y0, x0 + E - 1, y1 - 1), hi)
    d.rectangle((x0, y1 - E, x1 - 1, y1 - 1), lo); d.rectangle((x1 - E, y0, x1 - 1, y1 - 1), lo)
def shadow(d, r, by=4): d.rectangle((r[0] + by, r[1] + by, r[2] + by - 1, r[3] + by - 1), bg)
def text(d, xy, s, f, col, anchor="la", sh=True):
    if sh: d.text((xy[0] + 1, xy[1] + 1), s, font=f, fill=bg, anchor=anchor)
    d.text(xy, s, font=f, fill=col, anchor=anchor)
def icon(im, name, box, col):
    p = f"{ICONS}/icon_{name}.png"
    if not os.path.exists(p): return
    a = Image.open(p).convert("RGBA").resize((box[2] - box[0], box[3] - box[1]), Image.LANCZOS)
    tint = Image.new("RGBA", a.size, col + (255,)); tint.putalpha(a.getchannel("A")); im.alpha_composite(tint, box[:2])
def panel_(d, r, title=None, f=None):
    shadow(d, r); d.rectangle((r[0], r[1], r[2] - 1, r[3] - 1), panel); bevel(d, r)
    if title:
        d.rectangle((r[0] + E, r[1] + E, r[2] - E - 1, r[1] + E + 25), panel2); d.rectangle((r[0] + E, r[1] + E + 26, r[2] - E - 1, r[1] + E + 27), line)
        text(d, (r[0] + 10, r[1] + 15), title, f, ink, "lm")
def button(im, d, r, label, state, f, ic=None):
    x0, y0, x1, y1 = r
    if state == "disabled": face, col = panel, faint
    elif state == "picked": face, col = pink, bg
    else: face, col = panel2, (pink if state == "hover" else ink)
    if state in ("normal", "hover"): shadow(d, r, 3)
    if state == "pressed": r = (x0 + 1, y0 + 1, x1 + 1, y1 + 1)
    d.rectangle((r[0], r[1], r[2] - 1, r[3] - 1), face)
    if state == "disabled": bevel(d, r, False, line, line)
    elif state == "picked": bevel(d, r, True, ink, bg)
    else: bevel(d, r, state == "pressed", pink if state == "hover" else line, bg)
    cx = (r[0] + r[2])//2
    if ic:
        s = r[3] - r[1] - 12; icon(im, ic, (r[0] + 8, r[1] + 6, r[0] + 8 + s, r[1] + 6 + s), col)
        text(d, (r[0] + s + 16, (r[1] + r[3])//2), label, f, col, "lm", state in ("normal", "hover", "pressed"))
    else: text(d, (cx, (r[1] + r[3])//2), label, f, col, "mm", state in ("normal", "hover", "pressed"))
def tab(im, d, r, label, on, f, ic=None, vertical=True):
    x0, y0, x1, y1 = r
    d.rectangle((x0, y0, x1 - 1, y1 - 1), panel if on else panel2)
    d.rectangle((x0, y0, x1 - 1, y0 + E - 1), pink if on else line); d.rectangle((x0, y0, x0 + E - 1, y1 - 1), line)
    d.rectangle((x0, y1 - E, x1 - 1, y1 - 1), bg)
    if not on: d.rectangle((x1 - E, y0, x1 - 1, y1 - 1), line)
    col = pink if on else dim
    if ic: s = min(x1 - x0, y1 - y0) - 14; icon(im, ic, ((x0 + x1 - s)//2, (y0 + y1 - s)//2, (x0 + x1 + s)//2, (y0 + y1 + s)//2), col)
    else: text(d, ((x0 + x1)//2, (y0 + y1)//2), label, f, col, "mm")
def price(d, xy, dollars, ok, f):
    s = f"${dollars:,}"; w = int(d.textlength(s, font=f)) + 22; x, y = xy
    d.rectangle((x + 2, y + 2, x + w + 1, y + 23), bg); d.rectangle((x, y, x + w - 1, y + 21), gold if ok else red)
    d.rectangle((x + 5, y + 9, x + 8, y + 12), bg); text(d, (x + 12 + (w - 12)//2 - 1, y + 11), s, f, bg, "mm", False)
    return w
def tip(d, r, s, f, col=ink):
    shadow(d, r, 3); d.rectangle((r[0], r[1], r[2] - 1, r[3] - 1), bg); bevel(d, r, False, line if col == ink else col, bg)
    text(d, ((r[0] + r[2])//2, (r[1] + r[3])//2), s, f, col, "mm")
def problems(d, r, lines, f, fb):
    shadow(d, r); d.rectangle((r[0], r[1], r[2] - 1, r[3] - 1), panel); bevel(d, r, False, red, bg)
    d.rectangle((r[0] + E, r[1] + E, r[2] - E - 1, r[1] + E + 23), red); text(d, (r[0] + 10, r[1] + 14), f"{len(lines)} problems", fb, bg, "lm", False)
    for i, s in enumerate(lines): text(d, (r[0] + 10, r[1] + 34 + i*22), "!", fb, red); text(d, (r[0] + 26, r[1] + 34 + i*22), s, f, ink)

W, Hh = 1280, 720
# ================= style board =================
im = Image.new("RGBA", (W, Hh), bg + (255,)); d = ImageDraw.Draw(im)
fT, fH, fB, fS, fSB = font(FB, 30), font(FB, 16), font(FB, 17), font(FR, 15), font(FRB, 15)
text(d, (40, 30), "WHILE YOU WERE OUT  \u2014  UI STYLE BOARD", fT, pink)
text(d, (42, 72), "Bevelled 2 px edges, hard 4 px shadows, square corners, 32 px+ targets, the 11 colours only.", fS, dim)
panel_(d, (40, 110, 620, 400), "A panel, with a title bar", fH)
for i, st in enumerate(("normal", "hover", "pressed", "picked", "disabled")):
    y = 160 + i*46; button(im, d, (70, y, 290, y + 36), {"normal": "Go inside", "hover": "Go inside", "pressed": "Go inside", "picked": "Walls", "disabled": "Prove it"}[st], st, fB)
    text(d, (310, y + 18), st, fS, dim, "lm")
button(im, d, (400, 160, 590, 196), "Undo", "normal", fB, "undo"); button(im, d, (400, 206, 590, 242), "Rob it", "hover", fB, "rob")
button(im, d, (400, 252, 590, 300), "PROVE IT", "picked", font(FB, 20), "prove")
tip(d, (360, 330, 610, 360), "Put a front door in first", fS, red); text(d, (360, 368), "\u2191 a disabled button says why", fS, faint)
panel_(d, (660, 110, 1240, 400), "Tabs, prices, a tile", fH)
for i, (ic, on) in enumerate((("walls", True), ("doors", False), ("traps", False), ("wiring", False), ("security", False))): tab(im, d, (680, 150 + i*46, 728, 196 + i*46), "", on, fS, ic)
d.rectangle((726, 150, 1220, 382), panel); d.rectangle((726, 150, 727, 381), line)
for i, (nm, pr, ic, ok) in enumerate((("Wall", 15, "walls", True), ("Steel wall", 60, "brick", True), ("Pit", 150, "traps", True), ("Piano", 500, "furniture", False))):
    x = 744 + i*118; r = (x, 166, x + 108, 290); shadow(d, r, 3); d.rectangle((x, 166, x + 107, 289), panel2); bevel(d, r, False, pink if i == 0 else line, bg)
    icon(im, ic, (x + 24, 174, x + 84, 234), ink); text(d, (x + 54, 246), nm, fSB, ink, "mm"); price(d, (x + 20, 260), pr, ok, fSB)
text(d, (744, 304), "Tiles: picture, name, price. Red price = can't pay. Pink edge = picked.", fS, dim)
price(d, (744, 334), 2500, True, fSB); price(d, (850, 334), 12000, False, fSB)
problems(d, (40, 440, 620, 600), ["No front door", "Bedroom 2 has no way in", "Wire from plate 3 goes nowhere"], fS, fSB)
panel_(d, (660, 440, 1240, 600), "Colours", fH)
for i, (nm, c) in enumerate((("bg", bg), ("panel", panel), ("panel2", panel2), ("line", line), ("ink", ink), ("dim", dim), ("faint", faint), ("pink", pink), ("green", green), ("red", red), ("gold", gold))):
    x = 680 + (i % 6)*92; y = 482 + (i//6)*54; d.rectangle((x, y, x + 36, y + 36), c); bevel(d, (x, y, x + 37, y + 37), False, line, bg); text(d, (x + 44, y + 18), nm, fS, ink, "lm")
text(d, (40, 640), "Headings & buttons: one bold blocky face (shown: Archivo Black, SIL OFL \u2014 check with Nick before shipping a font). Body: plain sans.", fS, faint)
im.convert("RGB").save(f"{OUT}/ui_style_board.png")

# ================= building screen mockup =================
im = Image.new("RGBA", (W, Hh), (52, 60, 52, 255)); d = ImageDraw.Draw(im)
# a fake top-down house behind the UI
for x in range(330, 960, 40): d.line((x, 120, x, 620), fill=(62, 72, 62))
for y in range(120, 621, 40): d.line((330, y, 960, y), fill=(62, 72, 62))
for r in ((420, 200, 860, 520),): d.rectangle(r, outline=ink, width=6)
d.rectangle((600, 200, 680, 206), (52, 60, 52)); d.rectangle((560, 360, 860, 366), ink); d.rectangle((640, 360, 700, 366), (52, 60, 52))
d.rectangle((700, 420, 780, 500), outline=green, width=3); d.rectangle((704, 424, 776, 496), (60, 120, 80))
tip(d, (790, 470, 1000, 498), "Pit  \u2022  fits here", fS, green); price(d, (790, 504), 150, True, fSB)
d.rectangle((486, 260, 546, 320), outline=red, width=3); text(d, (556, 282), "Too close to the door", fS, red)
# left: tabs + tiles
L = (0, 60, 312, 660); d.rectangle((0, 60, 311, 659), panel); bevel(d, L)
groups = (("walls", "Building"), ("doors", "Doors"), ("outside", "Outside"), ("furniture", "Furniture"), ("kitchen", "Kitchen"), ("decor", "Decor"), ("loot", "Valuables"), ("vault", "Vault"), ("traps", "Traps"), ("wiring", "Wiring"), ("security", "Security"), ("dogs", "Dogs"))
for i, (ic, nm) in enumerate(groups): tab(im, d, (4, 68 + i*48, 52, 114 + i*48), nm, ic == "traps", fS, ic)
text(d, (64, 84), "TRAPS", fH, pink, "lm")
for i, (nm, pr, ic) in enumerate((("Pit", 150, "traps"), ("Plate", 50, "wire_link"), ("Electric", 100, "wiring"), ("Trapdoor", 250, "doors"), ("Tripwire", 30, "wiring"), ("Slam door", 300, "doors"), ("Piano", 500, "furniture"), ("Paint cans", 150, "storage"))):
    x = 62 + (i % 2)*122; y = 104 + (i//2)*118; r = (x, y, x + 114, y + 110); sel = i == 0
    shadow(d, r, 3); d.rectangle((x, y, x + 113, y + 109), panel2); bevel(d, r, False, pink if sel else line, bg)
    icon(im, ic, (x + 31, y + 8, x + 83, y + 60), pink if sel else ink); text(d, (x + 57, y + 70), nm, fSB, ink, "mm"); price(d, (x + 22, y + 82), pr, True, fSB)
button(im, d, (62, 586, 298, 622), "Remove", "normal", fB, "erase")
text(d, (180, 640), "R", fSB, faint, "mm")
# top bar
T = (0, 0, W, 56); d.rectangle((0, 0, W - 1, 55), panel); bevel(d, T)
text(d, (16, 28), "STORY 2", fH, ink, "lm")
button(im, d, (110, 10, 146, 46), "", "normal", fS, "story_up"); button(im, d, (152, 10, 188, 46), "", "normal", fS, "story_down")
for k in range(5): d.rectangle((200, 42 - k*8, 232, 47 - k*8), pink if k == 1 else (dim if k < 1 else line))
button(im, d, (252, 10, 372, 46), "Undo", "normal", fS, "undo"); button(im, d, (380, 10, 500, 46), "Redo", "disabled", fS, "redo")
icon(im, "vault", (900, 12, 932, 44), gold); text(d, (940, 28), "$12,480", fH, gold, "lm"); icon(im, "bank", (1060, 12, 1092, 44), gold); text(d, (1100, 28), "$3,200", fH, gold, "lm")
# right: problems + prove it + quiet buttons
problems(d, (980, 80, 1272, 230), ["No front door", "Wire from plate 3 goes nowhere"], fS, fSB)
button(im, d, (980, 244, 1272, 304), "PROVE IT", "disabled", font(FB, 22), "prove")
tip(d, (980, 310, 1272, 338), "Fix the 2 problems first", fS, red)
for i, (nm, ic) in enumerate((("Go inside", "go_in"), ("Rob it", "rob"), ("Money & storage", "money"), ("Saves & ready-made", "slots"))): button(im, d, (1000, 380 + i*46, 1272, 416 + i*46), nm, "normal", fS, ic)
# bottom: current tool
Bt = (330, 640, 960, 712); shadow(d, Bt); d.rectangle((330, 640, 959, 711), panel); bevel(d, Bt)
icon(im, "traps", (342, 648, 398, 704), pink); text(d, (410, 660), "Pit", fH, ink, "lm"); text(d, (410, 688), "Anyone who walks onto it falls in and is stuck for a while.", fS, dim, "lm")
for i, (k, a) in enumerate((("Q", "turn"),)): d.rectangle((880, 662, 904, 686), panel2); bevel(d, (880, 662, 905, 687)); text(d, (892, 674), k, fSB, ink, "mm"); text(d, (912, 674), a, fS, dim, "lm")
im.convert("RGB").save(f"{OUT}/ui_building_mockup.png")

# ================= 9-slice sprite kit (border 6 px on every side) =================
K = f"{OUT}/sprites"; os.makedirs(K, exist_ok=True)
def sprite(name, fill, hi, lo, sunk=False, size=32, sh=0):
    s = Image.new("RGBA", (size + sh, size + sh), (0, 0, 0, 0)); dd = ImageDraw.Draw(s)
    if sh: dd.rectangle((sh, sh, size + sh - 1, size + sh - 1), bg + (230,))
    dd.rectangle((0, 0, size - 1, size - 1), fill); bevel(dd, (0, 0, size, size), sunk, hi, lo); s.save(f"{K}/{name}.png")
sprite("ui_panel", panel, line, bg, sh=4); sprite("ui_panel_inner", panel2, line, bg)
sprite("ui_button_normal", panel2, line, bg, sh=3); sprite("ui_button_hover", panel2, pink, bg, sh=3)
sprite("ui_button_pressed", panel2, line, bg, True); sprite("ui_button_picked", pink, ink, bg, True); sprite("ui_button_disabled", panel, line, line)
sprite("ui_tooltip", bg, line, bg, sh=3); sprite("ui_tooltip_warning", bg, red, bg, sh=3); sprite("ui_problems", panel, red, bg, sh=4)
t = Image.new("RGBA", (48, 48), (0, 0, 0, 0)); dd = ImageDraw.Draw(t); tab(t, dd, (0, 0, 48, 48), "", False, fS); t.save(f"{K}/ui_tab.png")
t = Image.new("RGBA", (48, 48), (0, 0, 0, 0)); dd = ImageDraw.Draw(t); tab(t, dd, (0, 0, 48, 48), "", True, fS); t.save(f"{K}/ui_tab_picked.png")
for nm, c in (("ui_price_tag", gold), ("ui_price_tag_short", red)):
    t = Image.new("RGBA", (34, 26), (0, 0, 0, 0)); dd = ImageDraw.Draw(t); dd.rectangle((2, 2, 33, 25), bg); dd.rectangle((0, 0, 31, 23), c); dd.rectangle((5, 10, 8, 13), (0, 0, 0, 0)); t.save(f"{K}/{nm}.png")
print("done")
