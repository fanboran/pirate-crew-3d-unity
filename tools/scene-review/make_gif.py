#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""序列帧 → GIF（场景评审用；创始人看动态只看 GIF，不看静帧）。

用法:
    python tools/scene-review/make_gif.py <帧目录> <输出.gif> [--div 2] [--crop x0,y0,x1,y1] [--zoom 1]
                       [--max-frames N] [--start S] [--palette-frames K]

· 帧目录里是 capture.sh 序列模式落的 frame_NNNN.png + frames.txt（每帧模拟时间）。
· --div 2：出图 RT 是艺术画布的 2 倍锐利放大，每 2×2 块取左上像素即回到艺术画布（无损）。
· --crop：在出图坐标上裁一块（特写），坐标取 div 的整数倍。
· --zoom：裁切后再整数倍最近邻放大。
· 帧间隔按 frames.txt 的真实时间戳排（量化到 1/100 s），抓帧快慢不影响播放速度。
· 全片共用一张 256 色调色板（取若干帧拼图算），逐帧无抖动量化——像素画的色块不会出噪点。
"""
import argparse
import os
import sys

from PIL import Image


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("frames_dir")
    ap.add_argument("out")
    ap.add_argument("--div", type=int, default=1)
    ap.add_argument("--crop", default="")
    ap.add_argument("--zoom", type=int, default=1)
    ap.add_argument("--max-frames", type=int, default=0)
    ap.add_argument("--start", type=int, default=0)
    ap.add_argument("--palette-frames", type=int, default=6)
    args = ap.parse_args()

    names = sorted(f for f in os.listdir(args.frames_dir) if f.startswith("frame_") and f.endswith(".png"))
    if not names:
        sys.exit("no frames in " + args.frames_dir)
    names = names[args.start:]
    if args.max_frames > 0:
        names = names[:args.max_frames]

    stamps = {}
    txt = os.path.join(args.frames_dir, "frames.txt")
    if os.path.exists(txt):
        for line in open(txt, encoding="utf-8-sig"):
            parts = line.split()
            if len(parts) == 2:
                stamps[int(parts[0])] = float(parts[1])

    crop = tuple(int(v) for v in args.crop.split(",")) if args.crop else None

    def load(name):
        img = Image.open(os.path.join(args.frames_dir, name)).convert("RGB")
        if crop:
            img = img.crop(crop)
        if args.div > 1:
            img = img.resize((img.width // args.div, img.height // args.div), Image.NEAREST)
        if args.zoom > 1:
            img = img.resize((img.width * args.zoom, img.height * args.zoom), Image.NEAREST)
        return img

    frames = [load(n) for n in names]
    w, h = frames[0].size

    # 共用调色板：等距取若干帧横向拼成一张再量化。
    step = max(1, len(frames) // max(1, args.palette_frames))
    picks = frames[::step][:args.palette_frames]
    mosaic = Image.new("RGB", (w * len(picks), h))
    for i, f in enumerate(picks):
        mosaic.paste(f, (i * w, 0))
    palette = mosaic.quantize(colors=256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    quant = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]

    # 帧间隔（毫秒）：按真实时间戳，量化到 1/100 s，下限 40 ms。
    first_index = int(names[0][6:10])
    durations = []
    for i in range(len(names) - 1):
        a, b = first_index + i, first_index + i + 1
        dt = (stamps.get(b, stamps.get(a, 0.0) + 0.1) - stamps.get(a, 0.0)) if a in stamps else 0.1
        durations.append(max(40, int(round(dt * 100.0)) * 10))
    if durations:
        durations.append(durations[-1])

    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    quant[0].save(args.out, save_all=True, append_images=quant[1:], duration=durations, loop=0)
    total_s = sum(durations) / 1000.0
    print("GIF %s  %dx%d  frames=%d  %.2fs  %.1f MB" % (
        args.out, w, h, len(quant), total_s, os.path.getsize(args.out) / 1048576.0))


if __name__ == "__main__":
    main()
