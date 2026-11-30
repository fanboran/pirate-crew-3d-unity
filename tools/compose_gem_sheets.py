# -*- coding: utf-8 -*-
"""把逐张出图拼成联系表：全切工 5×4、六宝石 3×2。只做 1:1 粘贴，不缩放（保像素块）。"""
import glob
import os
import sys

from PIL import Image, ImageDraw, ImageFont

base = sys.argv[1] if len(sys.argv) > 1 else "export/crystal-island"
font = ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 16)
small = ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 13)

# designs.json 的切面数（只用于标签）
CUT_FACES = {
    "pink_diamond": 62, "paraiba": 91, "asher": 49, "triangle": 34,
    "moonstone": 67, "table": 13, "standard": 73, "butterfly": 84,
    "snowflake": 85, "barion": 98, "round1220": 97, "triad97": 97,
    "stewart85": 85, "pear148": 148, "step58": 58, "cullinan_vi91": 91,
    "cushion85": 85, "emerald53": 53, "square_barion61": 61,
    "snow_blossom91": 91,
}


def tile(path, label, sub):
    im = Image.open(path).convert("RGB")
    d = ImageDraw.Draw(im)
    d.text((8, 6), label, font=font, fill=(40, 40, 40))
    if sub:
        d.text((8, 24), sub, font=small, fill=(90, 90, 90))
    return im


def sheet(pattern, cols, out, prefix):
    paths = sorted(glob.glob(os.path.join(base, pattern)))
    if not paths:
        print("no files", pattern)
        return
    ims = []
    for p in paths:
        name = os.path.basename(p)[len(prefix):-4]
        sub = ("%d 面" % CUT_FACES[name]) if name in CUT_FACES else ""
        ims.append(tile(p, name, sub))
    w, h = ims[0].size
    rows = (len(ims) + cols - 1) // cols
    canvas = Image.new("RGB", (w * cols, h * rows), (232, 230, 226))
    for i, im in enumerate(ims):
        canvas.paste(im, ((i % cols) * w, (i // cols) * h))
    canvas.save(os.path.join(base, out))
    print("wrote", out, canvas.size, len(ims), "tiles")


sheet("allcut-sheet-*.png", 5, "allcuts-sheet.png", "allcut-sheet-")
sheet("truegem-*.png", 3, "truegems-sheet.png", "truegem-")
