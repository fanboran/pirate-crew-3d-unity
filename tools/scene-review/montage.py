#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""序列帧抽帧拼图（场景评审用）：同一区域在若干帧里并排，看运动与量色。

用法:
    python tools/scene-review/montage.py <帧目录或单张图> <输出.png> --crop x0,y0,x1,y1 --frames 0,12,24,36
                      [--zoom 3] [--cols 2] [--ref <对照图>] [--nolabel]

· 帧目录里是 capture.sh 序列模式落的 frame_NNNN.png（艺术画布尺寸，默认 960×540）。
· --crop 坐标按帧图像素；--zoom 最近邻整数倍放大；左上角标帧号。
· --ref 另给一张同尺寸图时，先于抽帧排在最前（标 REF），做新旧对照。
"""
import argparse
import os
import sys

from PIL import Image, ImageDraw


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("out")
    ap.add_argument("--crop", default="")
    ap.add_argument("--frames", default="0,12,24,36,48,60")
    ap.add_argument("--zoom", type=int, default=3)
    ap.add_argument("--cols", type=int, default=0)
    ap.add_argument("--ref", default="")
    ap.add_argument("--nolabel", action="store_true")
    args = ap.parse_args()

    def load(name):
        img = Image.open(name).convert("RGB")
        if args.crop:
            img = img.crop(tuple(int(v) for v in args.crop.split(",")))
        if args.zoom > 1:
            img = img.resize((img.width * args.zoom, img.height * args.zoom), Image.NEAREST)
        return img

    tiles = []
    if args.ref:
        tiles.append(("REF", load(args.ref)))
    if os.path.isdir(args.src):
        for i in (int(v) for v in args.frames.split(",")):
            path = os.path.join(args.src, "frame_%04d.png" % i)
            if os.path.exists(path):
                tiles.append(("%04d" % i, load(path)))
    else:
        tiles.append(("", load(args.src)))
    if not tiles:
        sys.exit("no frames in " + args.src)

    w, h = tiles[0][1].size
    cols = args.cols or len(tiles)
    rows = (len(tiles) + cols - 1) // cols
    gap = 4
    sheet = Image.new("RGB", (cols * w + (cols + 1) * gap, rows * h + (rows + 1) * gap), (255, 0, 255))
    draw = ImageDraw.Draw(sheet)
    for n, (label, img) in enumerate(tiles):
        x = gap + (n % cols) * (w + gap)
        y = gap + (n // cols) * (h + gap)
        sheet.paste(img, (x, y))
        if label and not args.nolabel:
            draw.rectangle((x, y, x + 7 * len(label) + 4, y + 12), fill=(0, 0, 0))
            draw.text((x + 2, y), label, fill=(255, 255, 255))
    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    sheet.save(args.out)
    print("MONTAGE %s %dx%d tiles=%d" % (args.out, sheet.width, sheet.height, len(tiles)))


if __name__ == "__main__":
    main()
