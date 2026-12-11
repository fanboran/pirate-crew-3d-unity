#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""把无损 PNG 序列和/或已有 MP4 一次编码成一条 H.264 母版（libx264 / CRF）。

录制端写的是 1920×1080 PNG 帧（`<视频>.frames/frame_0000.png`），本脚本负责最终压缩：
Unity 的 MediaEncoder 只有三档码率，会把像素边缘和抖动糊掉；x264 的 CRF 才能保住它们。
输入里也可以混入已有 MP4（已有母版直接参与拼接，只多一代编码）。

用法:
    python -P tools/video/encode.py <输出.mp4> <输入...>
        [--fps 60] [--crf 12] [--preset slow] [--pix-fmt yuv420p|yuv444p] [--tune grain]

输入可以是：
    - 帧目录（按文件名排序的 frame_*.png）
    - MP4 / MOV / MKV 文件（解码后重编码）
多个输入按给出的顺序拼接。
"""
import argparse
import sys
from fractions import Fraction
from pathlib import Path

import av
from PIL import Image

VIDEO_SUFFIXES = {".mp4", ".mov", ".mkv", ".webm"}


def iter_png_dir(path: Path, pix_fmt: str):
    files = sorted(path.glob("frame_*.png"))
    if not files:
        raise FileNotFoundError(f"no frame_*.png in: {path}")
    for frame_path in files:
        with Image.open(frame_path) as im:
            yield av.VideoFrame.from_image(im.convert("RGB")).reformat(format=pix_fmt)


def iter_video(path: Path, pix_fmt: str):
    container = av.open(str(path))
    try:
        if not container.streams.video:
            raise ValueError(f"no video stream: {path}")
        for frame in container.decode(container.streams.video[0]):
            if frame.format.name != pix_fmt:
                frame = frame.reformat(format=pix_fmt)
            yield frame
    finally:
        container.close()


def iter_source(source: str, pix_fmt: str, width: int, height: int):
    path = Path(source)
    if path.is_dir():
        reader = iter_png_dir(path, pix_fmt)
    elif path.is_file() and path.suffix.lower() in VIDEO_SUFFIXES:
        reader = iter_video(path, pix_fmt)
    else:
        raise FileNotFoundError(f"missing input: {path}")

    for frame in reader:
        if (frame.width, frame.height) != (width, height):
            raise ValueError(f"size mismatch: {path} {frame.width}x{frame.height}")
        yield frame


def probe_first(source: str):
    path = Path(source)
    if path.is_dir():
        files = sorted(path.glob("frame_*.png"))
        if not files:
            raise FileNotFoundError(f"no frame_*.png in: {path}")
        with Image.open(files[0]) as im:
            return im.size
    if path.is_file() and path.suffix.lower() in VIDEO_SUFFIXES:
        container = av.open(str(path))
        try:
            if not container.streams.video:
                raise ValueError(f"no video stream: {path}")
            video = container.streams.video[0]
            return video.codec_context.width, video.codec_context.height
        finally:
            container.close()
    raise FileNotFoundError(f"missing input: {path}")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("output")
    ap.add_argument("inputs", nargs="+")
    ap.add_argument("--fps", type=int, default=60)
    ap.add_argument("--crf", type=int, default=12)
    ap.add_argument("--preset", default="slow")
    ap.add_argument("--pix-fmt", default="yuv420p", choices=["yuv420p", "yuv444p"])
    ap.add_argument("--tune", default="", help="x264 tune（如 grain；像素画一般留空）")
    args = ap.parse_args()

    try:
        width, height = probe_first(args.inputs[0])
    except (FileNotFoundError, ValueError) as e:
        print(e, file=sys.stderr)
        return 1
    if width % 2 or height % 2:
        print(f"odd frame size: {width}x{height}", file=sys.stderr)
        return 1

    out_path = Path(args.output)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out = av.open(str(out_path), "w")
    stream = out.add_stream("libx264", rate=args.fps)
    stream.width = width
    stream.height = height
    stream.pix_fmt = args.pix_fmt
    options = {"crf": str(args.crf), "preset": args.preset}
    if args.tune:
        options["tune"] = args.tune
    stream.options = options

    total = 0
    for source in args.inputs:
        try:
            for frame in iter_source(source, args.pix_fmt, width, height):
                frame.time_base = Fraction(1, args.fps)
                frame.pts = total
                for packet in stream.encode(frame):
                    out.mux(packet)
                total += 1
        except (FileNotFoundError, ValueError) as e:
            print(e, file=sys.stderr)
            out.close()
            return 1
        print(f"appended: {source}")

    for packet in stream.encode():
        out.mux(packet)
    out.close()
    print(f"output: {out_path}  {width}x{height} @ {args.fps}fps  "
          f"{total} frames  {total / args.fps:.2f}s  crf={args.crf} preset={args.preset}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
