#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""把若干条 1080p60 素材硬切拼成一条样片（无音轨）。

用法:
    python -P tools/video/montage.py <输出.mp4> <输入1.mp4> <输入2.mp4> ...

要求输入同分辨率/帧率；只做解码→重编码，不做缩放与调色。
"""
import argparse
import sys
from fractions import Fraction
from pathlib import Path

import av


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("output")
    ap.add_argument("inputs", nargs="+")
    ap.add_argument("--crf", type=int, default=16)
    args = ap.parse_args()

    inputs = [Path(p) for p in args.inputs]
    for p in inputs:
        if not p.is_file():
            print(f"missing: {p}", file=sys.stderr)
            return 1

    first = av.open(str(inputs[0]))
    v0 = first.streams.video[0]
    width, height = v0.codec_context.width, v0.codec_context.height
    fps = int(v0.average_rate or 60)
    first.close()

    out_path = Path(args.output)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out = av.open(str(out_path), "w")
    stream = out.add_stream("libx264", rate=fps)
    stream.width = width
    stream.height = height
    stream.pix_fmt = "yuv420p"
    stream.options = {"crf": str(args.crf), "preset": "medium"}

    total = 0
    for path in inputs:
        container = av.open(str(path))
        video = container.streams.video[0]
        if video.codec_context.width != width or video.codec_context.height != height:
            print(f"size mismatch: {path}", file=sys.stderr)
            container.close()
            out.close()
            return 1
        for frame in container.decode(video):
            # 逐条素材的 pts 都从 0 起，直接拼接会让编码器看到回退的时间戳；
            # 统一按输出帧序重新编号，时间基固定 1/fps。
            if frame.format.name != "yuv420p":
                frame = frame.reformat(format="yuv420p")
            frame.pts = total
            frame.time_base = Fraction(1, fps)
            for packet in stream.encode(frame):
                out.mux(packet)
            total += 1
        container.close()
        print(f"appended: {path.name}")

    for packet in stream.encode():
        out.mux(packet)
    out.close()
    print(f"output: {out_path}  {width}x{height} @ {fps}fps  {total} frames  {total / fps:.2f}s")
    return 0


if __name__ == "__main__":
    sys.exit(main())
