"""icon_outfits (art brief 19): a shirt on a clothes hanger. Same rules as icons.py. Run: python3 icons4.py <out_dir>"""
import sys, os, math
import cairocffi as cairo
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "icons.py")).read().split("# ---------------- money")[0]
exec(_src)
@icon("icon_outfits")
def _(c):
    c.set_line_width(14); c.arc(128, 38, 16, math.pi, 2.1*math.pi); c.stroke()          # hanger hook
    line(c, (144, 42), (144, 54))
    c.set_line_width(14); line(c, (128, 56), (30, 100)); line(c, (128, 56), (226, 100))   # hanger arms
    # T-shirt hanging from the hanger, a V notch at the collar
    poly(c, [(92, 82), (128, 104), (164, 82), (234, 116), (212, 164), (186, 152), (186, 236), (70, 236), (70, 152), (44, 164), (22, 116)]); c.fill()
    c.save(); c.set_operator(cairo.OPERATOR_CLEAR); poly(c, [(108, 86), (128, 116), (148, 86)]); c.fill(); c.restore()
from PIL import Image
im = Image.open(f"{OUT}/icon_outfits.png"); sh = Image.new("RGBA", (200, 110), (60, 64, 72, 255))
sh.alpha_composite(im.resize((64, 64), Image.LANCZOS), (10, 20)); sh.alpha_composite(im.resize((32, 32), Image.LANCZOS), (100, 36))
sh.alpha_composite(im.resize((38, 38), Image.LANCZOS), (150, 33)); sh.resize((600, 330), Image.NEAREST).save("/tmp/outfits.png")
