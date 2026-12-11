#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""按给定时刻从长片抽帧，拼成带场景名的联系表（contact sheet）。

用法:
    python -P tools/video/contact_sheet.py <视频.mp4> <输出.jpg> \
        --times 3,10,18,26 --labels 云端漫步,巨宝石金币岛,机械标准件示范,机械机关展示场 \
        [--cols 4] [--thumb 480x270]
"""
import argparse
import sys
from pathlib import Path

import av
from PIL import Image, ImageDraw, ImageFont


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("video")
    ap.add_argument("output")
    ap.add_argument("--times", required=True, help="秒，逗号分隔")
    ap.add_argument("--labels", required=True, help="逗号分隔，数量与 times 一致")
    ap.add_argument("--cols", type=int, default=4)
    ap.add_argument("--thumb", default="480x270")
    args = ap.parse_args()

    times = [float(x) for x in args.times.split(",") if x.strip()]
    labels = [x.strip() for x in args.labels.split(",") if x.strip()]
    if len(times) != len(labels):
        print(f"times/labels count mismatch: {len(times)} vs {len(labels)}", file=sys.stderr)
        return 1

    tw, th = (int(x) for x in args.thumb.lower().split("x"))
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 20)
    except OSError:
        font = ImageFont.load_default()

    frames = [None] * len(times)
    target = 0
    container = av.open(args.video)
    try:
        for frame in container.decode(container.streams.video[0]):
            t = float(frame.time or 0)
            while target < len(times) and t >= times[target]:
                frames[target] = frame.to_image().convert("RGB").resize((tw, th), Image.LANCZOS)
                target += 1
            if target >= len(times):
                break
    finally:
        container.close()

    if any(f is None for f in frames):
        print("some timestamps were not reached", file=sys.stderr)
        return 1

    rows = (len(frames) + args.cols - 1) // args.cols
    sheet = Image.new("RGB", (tw * args.cols, th * rows), (12, 12, 12))
    draw = ImageDraw.Draw(sheet)
    for i, im in enumerate(frames):
        x, y = (i % args.cols) * tw, (i // args.cols) * th
        sheet.paste(im, (x, y))
        text = f"{i + 1:02d}  {labels[i]}"
        bbox = draw.textbbox((0, 0), text, font=font)
        draw.rectangle([x + 8, y + 8, x + 20 + bbox[2], y + 16 + bbox[3]], fill=(0, 0, 0))
        draw.text((x + 14, y + 11), text, font=font, fill=(255, 230, 60))

    out = Path(args.output)
    out.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out, quality=90)
    print(f"contact sheet: {out}  {sheet.width}x{sheet.height}  {len(frames)} scenes")
    return 0


if __name__ == "__main__":
    sys.exit(main())
