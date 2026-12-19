"""While You Were Out - finished logos (three directions) and app icons.
Logos 2048 x 1024 transparent; icons 1024 x 1024. Drawn at 2x and scaled down for clean edges.
Fonts (SIL Open Font License): Archivo Black, Comic Relief, Montserrat.  Run: python3 logos_final.py <out_dir>"""
import sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops

OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
G = "/usr/share/fonts/truetype/google-fonts/ofl/"
ARCHIVO = G + "archivoblack/ArchivoBlack-Regular.ttf"
HAND = G + "comicrelief/ComicRelief-Bold.ttf"
MONTS = G + "montserrat/Montserrat[wght].ttf"
S = 2                                                     # supersampling
W, H = 2048*S, 1024*S

def font(path, size, weight=None):
    f = ImageFont.truetype(path, int(size*S))
    if weight is not None:
        try: f.set_variation_by_axes([weight])
        except Exception: pass
    return f
def down(img, size): return img.resize(size, Image.LANCZOS)
def shadow(img, offset=(14, 18), blur=18, alpha=120):
    a = img.split()[3].point(lambda v: v*alpha//255)
    sh = Image.new("RGBA", img.size, (0, 0, 0, 0)); sh.putalpha(a)
    sh = sh.filter(ImageFilter.GaussianBlur(blur*S))
    out = Image.new("RGBA", img.size, (0, 0, 0, 0)); out.alpha_composite(sh, (offset[0]*S, offset[1]*S)); out.alpha_composite(img)
    return out
def text_center(d, cx, y, s, f, fill, **kw):
    w = d.textlength(s, font=f); d.text((cx - w/2, y), s, font=f, fill=fill, **kw)
def grain(img, amount=7, seed=1):
    a = np.asarray(img).astype(np.int16); rng = np.random.default_rng(seed)
    n = rng.normal(0, amount, a.shape[:2])[..., None]
    a[..., :3] = np.clip(a[..., :3] + n, 0, 255); return Image.fromarray(a.astype(np.uint8), "RGBA")
P = lambda v: v*S                                          # design units -> pixels

# ================================ A: the pink phone-message pad ================================
def logo_a():
    pw, ph = P(1500), P(830)
    pad = Image.new("RGBA", (pw, ph), (0, 0, 0, 0)); d = ImageDraw.Draw(pad)
    PINK, INK, RED, BLUE = (248, 184, 201, 255), (70, 35, 45, 255), (176, 28, 52, 255), (30, 52, 160, 255)
    rnd = random.Random(3)
    top = [(0, P(30))] + [(x, P(30) + rnd.randint(-P(9), P(11))) for x in range(0, pw + 1, P(26))] + [(pw, P(30))]
    d.polygon(top + [(pw, ph), (0, ph)], fill=PINK)
    for x in range(P(28), pw, P(44)): d.ellipse((x - P(5), P(48), x + P(5), P(58)), fill=(0, 0, 0, 0))
    for y in range(P(300), ph - P(40), P(56)): d.line((P(60), y, pw - P(60), y), fill=(236, 160, 182, 255), width=P(2))  # faint rules
    text_center(d, pw/2, P(84), "WHILE YOU WERE OUT", font(ARCHIVO, 118), RED)
    d.rectangle((P(60), P(232), pw - P(60), P(242)), fill=RED)
    f = font(MONTS, 40, 700); fh = font(HAND, 56)
    d.text((P(70), P(286)), "M", font=f, fill=INK); d.line((P(118), P(332), P(760), P(332)), fill=INK, width=P(3))
    d.text((P(140), P(268)), "the people at 1428 Elm", font=fh, fill=BLUE)
    d.text((P(800), P(286)), "OF", font=f, fill=INK); d.line((P(868), P(332), P(1440), P(332)), fill=INK, width=P(3))
    d.text((P(890), P(268)), "your house", font=fh, fill=BLUE)
    for i, (label, tick) in enumerate((("TELEPHONED", False), ("CAME TO SEE YOU", True), ("WILL CALL AGAIN", True), ("TOOK THE TV", True))):
        x = P(70) + (i % 2)*P(700); y = P(398) + (i // 2)*P(106)
        d.rectangle((x, y, x + P(56), y + P(56)), outline=INK, width=P(5))
        d.text((x + P(80), y + P(4)), label, font=f, fill=INK)
        if tick:
            j = lambda: rnd.randint(-P(4), P(4))
            d.line((x - P(8) + j(), y + P(2), x + P(64), y + P(62) + j()), fill=BLUE, width=P(11))
            d.line((x + P(64) + j(), y - P(4), x - P(6), y + P(64) + j()), fill=BLUE, width=P(11))
    d.text((P(70), P(640)), "MESSAGE", font=f, fill=INK); d.line((P(278), P(686), P(1440), P(686)), fill=INK, width=P(3))
    d.text((P(300), P(620)), "Thanks for leaving the window open :)", font=fh, fill=BLUE)
    d.text((P(1180), P(740)), "- B.", font=fh, fill=BLUE)
    pad = grain(pad, 5)
    tape = Image.new("RGBA", (P(300), P(90)), (255, 250, 225, 150)).rotate(4, expand=True, resample=Image.BICUBIC)
    pad.alpha_composite(tape, (pw//2 - P(150), -P(6)) if False else (pw//2 - P(150), 0))
    pad = pad.rotate(-3, resample=Image.BICUBIC, expand=True)
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0)); img.alpha_composite(pad, ((W - pad.width)//2, (H - pad.height)//2))
    return down(shadow(img), (2048, 1024))

# ================================ B: security tape / VCR display ================================
PIX = {"A":["01110","10001","10001","11111","10001","10001","10001"], "C":["01110","10001","10000","10000","10000","10001","01110"],
 "D":["11110","10001","10001","10001","10001","10001","11110"], "E":["11111","10000","10000","11110","10000","10000","11111"],
 "H":["10001","10001","10001","11111","10001","10001","10001"], "I":["01110","00100","00100","00100","00100","00100","01110"],
 "L":["10000","10000","10000","10000","10000","10000","11111"], "M":["10001","11011","10101","10101","10001","10001","10001"],
 "O":["01110","10001","10001","10001","10001","10001","01110"], "P":["11110","10001","10001","11110","10000","10000","10000"],
 "R":["11110","10001","10001","11110","10100","10010","10001"], "T":["11111","00100","00100","00100","00100","00100","00100"],
 "U":["10001","10001","10001","10001","10001","10001","01110"], "W":["10001","10001","10001","10101","10101","11011","10001"],
 "Y":["10001","10001","01010","00100","00100","00100","00100"], "0":["01110","10011","10101","10101","11001","10001","01110"],
 "1":["00100","01100","00100","00100","00100","00100","01110"], "3":["11110","00001","00001","01110","00001","00001","11110"],
 "4":["00010","00110","01010","10010","11111","00010","00010"], "9":["01110","10001","10001","01111","00001","00010","01100"],
 ":":["00000","01100","01100","00000","01100","01100","00000"], ">":["10000","11000","11100","11110","11100","11000","10000"],
 " ":["00000"]*7}
def pixel_mask(s, px):
    cell = px/7; gap = cell
    w = int(len(s)*(5*cell + gap)); t = Image.new("L", (w + 2, int(px) + 2), 0); d = ImageDraw.Draw(t)
    for i, ch in enumerate(s):
        x0 = i*(5*cell + gap)
        for r, row in enumerate(PIX[ch]):
            for c, bit in enumerate(row):
                if bit == "1": d.rectangle((x0 + c*cell, r*cell, x0 + (c + 1)*cell - 1, (r + 1)*cell - 1), fill=255)
    return t
def paste_mask(img, mask, xy, color):
    layer = Image.new("RGBA", mask.size, color); layer.putalpha(mask); img.alpha_composite(layer, xy)
def logo_b():
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    WHITE, RED, GREEN = (246, 246, 240, 255), (235, 40, 40, 255), (120, 255, 150, 255)
    for i, line in enumerate(("WHILE YOU", "WERE OUT")):
        m = pixel_mask(line, P(200)); x = (W - m.width)//2; y = P(280) + i*P(260)
        paste_mask(img, m.filter(ImageFilter.MaxFilter(P(9) | 1)), (x, y), (10, 10, 14, 255))   # dark outline
        paste_mask(img, m, (x - P(7), y), (255, 40, 70, 200))                                     # colour fringing
        paste_mask(img, m, (x + P(7), y), (40, 220, 255, 200))
        paste_mask(img, m, (x, y), WHITE)
    for cx, cy, sx, sy in ((P(170), P(110), 1, 1), (W - P(170), P(110), -1, 1), (P(170), H - P(110), 1, -1), (W - P(170), H - P(110), -1, -1)):
        d.line((cx, cy, cx + sx*P(150), cy), fill=WHITE, width=P(12)); d.line((cx, cy, cx, cy + sy*P(110)), fill=WHITE, width=P(12))  # viewfinder corners
    d.ellipse((P(270), P(170), P(340), P(240)), fill=RED)
    paste_mask(img, pixel_mask("REC", P(70)), (P(370), P(170)), RED)
    paste_mask(img, pixel_mask("> PLAY", P(56)), (P(270), H - P(240)), GREEN)
    ts = pixel_mask("DEC 19 1993  03:14AM", P(56)); paste_mask(img, ts, (W - P(270) - ts.width, H - P(240)), GREEN)
    a = np.asarray(img).astype(np.int16)                                                     # scanlines on the letters
    a[::P(8), :, :3] = (a[::P(8), :, :3]*0.72).astype(np.int16)
    img = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGBA")
    glow = img.filter(ImageFilter.GaussianBlur(P(10))); glow.putalpha(glow.split()[3].point(lambda v: v//3))
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0)); out.alpha_composite(glow); out.alpha_composite(img)
    return down(out, (2048, 1024))

# ================================ C: chunky '90s suburbia ================================
TEAL, PINK, NAVY, YEL = (30, 165, 165, 255), (245, 92, 142, 255), (30, 30, 72, 255), (255, 216, 92, 255)
def house_icon(d, cx, base, s, door_open=True, spill=True):
    """Little house with its front door open and light spilling out. s = scale (1 = 420 px wide)."""
    k = lambda v: v*s*S
    d.rectangle((cx + k(70), base - k(470), cx + k(130), base - k(330)), fill=NAVY)                    # chimney
    d.polygon([(cx - k(235), base - k(255)), (cx, base - k(470)), (cx + k(235), base - k(255))], fill=NAVY)  # roof
    d.rectangle((cx - k(185), base - k(270), cx + k(185), base), fill=NAVY)                           # walls
    if spill: d.polygon([(cx - k(48), base), (cx + k(48), base), (cx + k(150), base + k(120)), (cx - k(150), base + k(120))], fill=(255, 216, 92, 140))
    d.rectangle((cx - k(48), base - k(185), cx + k(48), base), fill=YEL)                              # lit doorway
    if door_open: d.polygon([(cx + k(48), base - k(185)), (cx + k(100), base - k(160)), (cx + k(100), base + k(18)), (cx + k(48), base)], fill=PINK)
    d.rectangle((cx - k(150), base - k(205), cx - k(85), base - k(140)), fill=YEL)                    # lit window
    d.rectangle((cx + k(110), base - k(205), cx + k(160), base - k(140)), fill=(70, 70, 120, 255))
def logo_c():
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    house_icon(d, P(330), P(780), 1.0)
    f = font(ARCHIVO, 186)
    for i, line in enumerate(("WHILE YOU", "WERE OUT")):
        x, y = P(640), P(250) + i*P(240)
        for kk in range(24, 0, -2): d.text((x + P(kk), y + P(kk)), line, font=f, fill=PINK)
        d.text((x, y), line, font=f, fill=TEAL, stroke_width=P(7), stroke_fill=NAVY)
    rnd = random.Random(9)
    for _ in range(30):
        x = rnd.randint(P(620), P(1990)); y = rnd.choice([rnd.randint(P(130), P(220)), rnd.randint(P(770), P(900))])
        c = rnd.choice([TEAL, PINK, YEL, NAVY]); a = rnd.uniform(0, math.pi)
        d.line((x, y, x + P(34)*math.cos(a), y + P(34)*math.sin(a)), fill=c, width=P(10))
    return down(img, (2048, 1024))

# ================================ app icons 1024 x 1024 ================================
IW = 1024*S
def rounded(fill):
    img = Image.new("RGBA", (IW, IW), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    d.rounded_rectangle((0, 0, IW - 1, IW - 1), radius=P(190), fill=fill); return img, d
def icon_house():
    img, d = rounded((24, 26, 62, 255))
    d.ellipse((P(690), P(120), P(840), P(270)), fill=(250, 240, 200, 255)); d.ellipse((P(735), P(105), P(870), P(240)), fill=(24, 26, 62, 255))  # moon
    house_icon(d, P(512), P(800), 1.45, spill=True)
    # brighten the house outline so it reads on the dark tile at 32 px
    return down(img, (1024, 1024))
def icon_pad():
    img, d = rounded((248, 184, 201, 255))
    d.rectangle((0, P(250), IW, P(268)), fill=(176, 28, 52, 255))
    f = font(ARCHIVO, 250); text_center(d, IW/2, P(330), "WYWO", f, (176, 28, 52, 255))
    d.rectangle((P(250), P(700), P(370), P(820)), outline=(70, 35, 45, 255), width=P(14))
    d.line((P(232), P(690), P(392), P(840)), fill=(30, 52, 160, 255), width=P(30)); d.line((P(392), P(680), P(240), P(838)), fill=(30, 52, 160, 255), width=P(30))
    d.text((P(420), P(705)), "TV", font=font(ARCHIVO, 110), fill=(70, 35, 45, 255))
    return down(img, (1024, 1024))
def icon_rec():
    img, d = rounded((12, 12, 16, 255))
    for cx, cy, sx, sy in ((P(150), P(150), 1, 1), (IW - P(150), P(150), -1, 1), (P(150), IW - P(150), 1, -1), (IW - P(150), IW - P(150), -1, -1)):
        d.line((cx, cy, cx + sx*P(170), cy), fill=(246, 246, 240, 255), width=P(34)); d.line((cx, cy, cx, cy + sy*P(170)), fill=(246, 246, 240, 255), width=P(34))
    d.ellipse((P(312), P(312), P(712), P(712)), fill=(235, 40, 40, 255))
    return down(img, (1024, 1024))

logos = {"logo_a_message_pad": logo_a, "logo_b_security_tape": logo_b, "logo_c_suburbia": logo_c}
icons = {"app_icon": icon_house, "app_icon_alt_pad": icon_pad, "app_icon_alt_rec": icon_rec}
for n, fn in {**logos, **icons}.items(): fn().save(f"{OUT}/{n}.png"); print(n)
