#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""校验录出来的 MP4：分辨率、帧率、帧数、时长，并抽 4 帧拼一张预览图。

用法:
    python -P tools/video/verify.py <video.mp4> [--expected-frames N] [--fps F] [--preview out.jpg]
"""
import argparse
import sys
from pathlib import Path

import av
from PIL import Image, ImageDraw, ImageFont


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("video")
    ap.add_argument("--expected-frames", type=int, default=0)
    ap.add_argument("--fps", type=float, default=0.0)
    ap.add_argument("--preview", default="")
    args = ap.parse_args()

    path = Path(args.video)
    if not path.is_file():
        print(f"missing: {path}", file=sys.stderr)
        return 1

    container = av.open(str(path))
    if not container.streams.video:
        print("no video stream", file=sys.stderr)
        return 1
    stream = container.streams.video[0]
    fps = float(stream.average_rate or 0)
    frames = 0
    duration = float(stream.duration * stream.time_base) if stream.duration else 0.0
    wanted = [0.1, 0.4, 0.7, 0.95]
    targets = [duration * r for r in wanted] if duration > 0 else []
    thumbs = []
    target_index = 0
    for frame in container.decode(stream):
        t = float(frame.time or 0)
        while target_index < len(targets) and t >= targets[target_index]:
            if args.preview:
                thumbs.append(frame.to_image())
            target_index += 1
        frames += 1
    container.close()

    print(f"file: {path.name}")
    print(f"size: {stream.width}x{stream.height}")
    print(f"fps: {fps:.3f}")
    print(f"frames: {frames}")
    print(f"duration: {duration:.3f}s")
    if args.fps and abs(fps - args.fps) > 0.5:
        print(f"fps mismatch: expected {args.fps}", file=sys.stderr)
        return 1
    if args.expected_frames and abs(frames - args.expected_frames) > 2:
        print(f"frame count mismatch: expected {args.expected_frames}", file=sys.stderr)
        return 1

    if args.preview and thumbs:
        font = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 18)
        tw, th = 480, 270
        sheet = Image.new("RGB", (tw * 2, th * 2), (12, 12, 12))
        for i, im in enumerate(thumbs[:4]):
            x, y = (i % 2) * tw, (i // 2) * th
            sheet.paste(im.convert("RGB").resize((tw, th)), (x, y))
            d = ImageDraw.Draw(sheet)
            d.rectangle([x + 6, y + 6, x + 116, y + 30], fill=(0, 0, 0))
            d.text((x + 10, y + 8), f"frame {i + 1}", font=font, fill=(255, 230, 60))
        sheet.save(args.preview, quality=90)
        print(f"preview: {args.preview}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
