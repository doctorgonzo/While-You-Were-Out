"""Three rough logo directions for While You Were Out. 2048 x 1024, transparent PNG.
Fonts (all SIL Open Font License): Archivo Black, Comic Relief, Montserrat, DejaVu Sans Mono.
Run: python3 logo_roughs.py <out_dir>"""
import sys, os, math, random
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
G = "/usr/share/fonts/truetype/google-fonts/ofl/"
ARCHIVO = G + "archivoblack/ArchivoBlack-Regular.ttf"
HAND = G + "comicrelief/ComicRelief-Bold.ttf"
MONTS = G + "montserrat/Montserrat[wght].ttf"
MONO = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf"
W, H = 2048, 1024

def font(path, size, weight=None):
    f = ImageFont.truetype(path, size)
    if weight is not None:
        try: f.set_variation_by_axes([weight])
        except Exception: pass
    return f
def shadow(img, offset=(14, 18), blur=18, alpha=110):
    a = img.split()[3].point(lambda v: v*alpha//255)
    sh = Image.new("RGBA", img.size, (0, 0, 0, 0)); sh.putalpha(a)
    sh = sh.filter(ImageFilter.GaussianBlur(blur))
    out = Image.new("RGBA", img.size, (0, 0, 0, 0)); out.alpha_composite(sh, offset); out.alpha_composite(img)
    return out
def text_center(d, cx, y, s, f, fill):
    w = d.textlength(s, font=f); d.text((cx - w/2, y), s, font=f, fill=fill)

# ---------------- A: the pink phone-message pad ----------------
def rough_a():
    pad = Image.new("RGBA", (1500, 860), (0, 0, 0, 0)); d = ImageDraw.Draw(pad)
    PINK, INK, RED, BLUE = (247, 182, 200, 255), (60, 30, 40, 255), (170, 30, 50, 255), (35, 55, 150, 255)
    d.rectangle((0, 24, 1500, 860), fill=PINK)
    rnd = random.Random(3)                                                       # torn top edge from the pad
    pts = [(0, 24)] + [(x, 24 + rnd.randint(-10, 12)) for x in range(0, 1501, 30)] + [(1500, 24), (1500, 60), (0, 60)]
    d.polygon(pts, fill=PINK)
    for x in range(30, 1500, 46): d.ellipse((x - 5, 46, x + 5, 56), fill=(0, 0, 0, 0))   # perforation holes
    text_center(d, 750, 100, "WHILE YOU WERE OUT", font(ARCHIVO, 108), RED)
    d.rectangle((70, 255, 1430, 263), fill=RED)
    f = font(MONTS, 40, 700); fh = font(HAND, 54)
    d.text((80, 300), "M", font=f, fill=INK); d.line((130, 345, 760, 345), fill=INK, width=3)
    d.text((150, 285), "the people at 1428 Elm", font=fh, fill=BLUE)
    d.text((800, 300), "OF", font=f, fill=INK); d.line((870, 345, 1420, 345), fill=INK, width=3)
    d.text((890, 285), "your house", font=fh, fill=BLUE)
    boxes = [("TELEPHONED", False), ("CAME TO SEE YOU", True), ("WILL CALL AGAIN", True), ("TOOK THE TV", True)]
    for i, (label, ticked) in enumerate(boxes):
        x = 80 + (i % 2)*690; y = 410 + (i // 2)*110
        d.rectangle((x, y, x + 56, y + 56), outline=INK, width=5)
        d.text((x + 80, y + 4), label, font=f, fill=INK)
        if ticked:
            d.line((x - 6, y + 4, x + 62, y + 60), fill=BLUE, width=10); d.line((x + 62, y - 2, x - 4, y + 62), fill=BLUE, width=10)
    d.text((80, 660), "MESSAGE", font=f, fill=INK); d.line((290, 705, 1420, 705), fill=INK, width=3)
    d.text((310, 640), "Thanks for leaving the window open :)", font=fh, fill=BLUE)
    pad = pad.rotate(-3, resample=Image.BICUBIC, expand=True)
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0)); img.alpha_composite(pad, ((W - pad.width)//2, (H - pad.height)//2))
    return shadow(img)

# ---------------- B: VCR on-screen display / security tape ----------------
PIX = {  # 5 x 7 pixel font, like a VCR's on-screen display
 "A":["01110","10001","10001","11111","10001","10001","10001"], "C":["01110","10001","10000","10000","10000","10001","01110"],
 "D":["11110","10001","10001","10001","10001","10001","11110"], "E":["11111","10000","10000","11110","10000","10000","11111"],
 "H":["10001","10001","10001","11111","10001","10001","10001"], "I":["01110","00100","00100","00100","00100","00100","01110"],
 "L":["10000","10000","10000","10000","10000","10000","11111"], "M":["10001","11011","10101","10101","10001","10001","10001"],
 "O":["01110","10001","10001","10001","10001","10001","01110"], "P":["11110","10001","10001","11110","10000","10000","10000"],
 "R":["11110","10001","10001","11110","10100","10010","10001"], "T":["11111","00100","00100","00100","00100","00100","00100"],
 "U":["10001","10001","10001","10001","10001","10001","01110"], "W":["10001","10001","10001","10101","10101","11011","10001"],
 "Y":["10001","10001","01010","00100","00100","00100","00100"], "0":["01110","10011","10101","10101","11001","10001","01110"],
 "1":["00100","01100","00100","00100","00100","00100","01110"], "3":["11110","00001","00001","01110","00001","00001","11110"],
 "4":["00010","00110","01010","10010","11111","00010","00010"], "9":["01110","10001","10001","01111","00001","00010","01100"],
 ":":["00000","01100","01100","00000","01100","01100","00000"], ">":["10000","01000","00100","00010","00100","01000","10000"],
 " ":["00000"]*7}
def pixel_text(s, px, color):
    """Blocky OSD letters from the 5 x 7 font; px = letter height."""
    cell = px/7; gap = cell
    w = int(len(s)*(5*cell + gap)); t = Image.new("L", (w + 2, int(px) + 2), 0); d = ImageDraw.Draw(t)
    for i, ch in enumerate(s):
        x0 = i*(5*cell + gap)
        for r, row in enumerate(PIX[ch]):
            for c, bit in enumerate(row):
                if bit == "1": d.rectangle((x0 + c*cell, r*cell, x0 + (c + 1)*cell - 1, (r + 1)*cell - 1), fill=255)
    layer = Image.new("RGBA", t.size, color); layer.putalpha(t); return layer
def rough_b():
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    WHITE, RED, GREEN = (245, 245, 240, 255), (230, 40, 40, 255), (120, 255, 150, 255)
    l1 = pixel_text("WHILE YOU", 210, WHITE); l2 = pixel_text("WERE OUT", 210, WHITE)
    for layer, y in ((l1, 250), (l2, 520)):
        sh = Image.new("RGBA", layer.size, (0, 0, 0, 255)); sh.putalpha(layer.split()[3])
        img.alpha_composite(sh, ((W - layer.width)//2 + 14, y + 14)); img.alpha_composite(layer, ((W - layer.width)//2, y))
    rec = pixel_text("REC", 80, RED); img.alpha_composite(rec, (330, 120))
    d = ImageDraw.Draw(img); d.ellipse((240, 128, 310, 198), fill=RED)
    ts = pixel_text("DEC 19 1993  03:14AM", 64, GREEN); img.alpha_composite(ts, (W - ts.width - 260, 870))
    pl = pixel_text("> PLAY", 64, GREEN); img.alpha_composite(pl, (260, 870))
    sl = Image.new("RGBA", (W, H), (0, 0, 0, 0)); ds = ImageDraw.Draw(sl)        # scanlines over the letters only
    for y in range(0, H, 10): ds.line((0, y, W, y), fill=(0, 0, 0, 45), width=3)
    a = img.split()[3]; sl.putalpha(Image.composite(sl.split()[3], Image.new("L", (W, H), 0), a))
    img.alpha_composite(sl)
    return img

# ---------------- C: chunky '90s suburbia with a little house ----------------
def rough_c():
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    TEAL, PINK, NAVY, YEL = (32, 160, 160, 255), (245, 90, 140, 255), (30, 30, 70, 255), (255, 214, 90, 255)
    hx, hy = 330, 560                                                            # house icon, door open, light spilling out
    d.polygon([(hx - 210, hy - 40), (hx, hy - 230), (hx + 210, hy - 40)], fill=NAVY)
    d.rectangle((hx - 170, hy - 50, hx + 170, hy + 230), fill=NAVY)
    d.polygon([(hx - 40, hy + 230), (hx + 40, hy + 230), (hx + 120, hy + 330), (hx - 120, hy + 330)], fill=(255, 214, 90, 150))
    d.rectangle((hx - 40, hy + 60, hx + 40, hy + 230), fill=YEL)
    d.polygon([(hx + 40, hy + 60), (hx + 85, hy + 80), (hx + 85, hy + 245), (hx + 40, hy + 230)], fill=PINK)  # door swung open
    for wx in (hx - 125, hx + 75): d.rectangle((wx, hy + 10, wx + 50, hy + 60), fill=(80, 80, 120, 255))
    f = font(ARCHIVO, 190)
    for i, line in enumerate(("WHILE YOU", "WERE OUT")):
        x, y = 640, 250 + i*240
        for k in range(22, 0, -2): d.text((x + k, y + k), line, font=f, fill=PINK)   # stacked offset shadow
        d.text((x, y), line, font=f, fill=TEAL)
        d.text((x - 4, y - 4), line, font=f, fill=NAVY) if False else None
    rnd = random.Random(9)
    for _ in range(26):                                                          # confetti
        x, y = rnd.randint(620, 1980), rnd.choice([rnd.randint(140, 230), rnd.randint(760, 880)])
        c = rnd.choice([TEAL, PINK, YEL, NAVY]); a = rnd.uniform(0, math.pi)
        d.line((x, y, x + 34*math.cos(a), y + 34*math.sin(a)), fill=c, width=10)
    return img

for name, fn in (("logo_rough_A_message_pad", rough_a), ("logo_rough_B_security_tape", rough_b), ("logo_rough_C_suburbia", rough_c)):
    fn().save(f"{OUT}/{name}.png"); print(name)
