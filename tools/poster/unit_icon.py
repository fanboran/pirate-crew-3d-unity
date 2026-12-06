#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""红色单位头像后期：把 PosterCapture 的纯引擎图做成 1024 AppIcon。

前置：Unity 带图形设备跑
  CheckersBrawl.EditorTools.PosterCapture.CaptureRedUnitHeadless
产物：temp/poster/unit-red/red-unit-poster.png（纯引擎、天空底）

本脚本做的是**离线海报底**：按行取背景色抠出单位，换深色渐变 + 暖背光 +
金色轮廓光 + 暗角，再缩到 1024 写回 Assets/Art/Textures/AppIcon.png。
AppIcon 的 .meta 保持原 GUID，PlayerSettings 的 8 个图标槽不漂移。
"""
from __future__ import annotations

import argparse
import math
import random
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_SRC = ROOT / "temp/poster/unit-red/red-unit-poster.png"
DEFAULT_OUT = ROOT / "checkers-brawl/Assets/Art/Textures/AppIcon.png"
DEFAULT_PREVIEW_DIR = ROOT / "temp/poster/unit-red/appicon-preview"


def subject_mask(im: Image.Image) -> Image.Image:
    """按左右边缘的逐行背景色抠主体；背景是平滑天空，单位是红/木/深色。"""
    w, h = im.size
    edge_x = list(range(0, 16)) + list(range(w - 16, w))
    mask = Image.new("L", (w, h), 0)
    px = mask.load()
    for y in range(h):
        vals = [im.getpixel((x, y)) for x in edge_x]
        bg = tuple(sorted(v[c] for v in vals)[len(vals) // 2] for c in range(3))
        for x in range(w):
            r, g, b = im.getpixel((x, y))
            d = math.sqrt((r - bg[0]) ** 2 + (g - bg[1]) ** 2 + (b - bg[2]) ** 2)
            if d > 52:
                px[x, y] = 255
    # 闭运算补洞 + 外扩 1px，保留像素硬边
    mask = mask.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(3))
    return mask.filter(ImageFilter.MaxFilter(3))


def poster_background(w: int, h: int) -> Image.Image:
    bg = Image.new("RGB", (w, h))
    bp = bg.load()
    top = (7, 16, 28)
    bottom = (12, 34, 46)
    for y in range(h):
        t = y / (h - 1)
        c = tuple(int(top[i] * (1 - t) + bottom[i] * t) for i in range(3))
        for x in range(w):
            bp[x, y] = c

    horizon = Image.new("RGB", (w, h), (0, 0, 0))
    ImageDraw.Draw(horizon).rectangle(
        (0, int(h * 0.28), w, int(h * 0.34)), fill=(18, 90, 105))
    bg = ImageChops.add(bg, horizon.filter(ImageFilter.GaussianBlur(70)))

    cx, cy = w * 0.5, h * 0.47
    glow = Image.new("RGB", (w, h), (0, 0, 0))
    ImageDraw.Draw(glow).ellipse(
        (cx - 300, cy - 300, cx + 300, cy + 300), fill=(150, 92, 38))
    bg = ImageChops.add(bg, glow.filter(ImageFilter.GaussianBlur(95)))

    red_glow = Image.new("RGB", (w, h), (0, 0, 0))
    ImageDraw.Draw(red_glow).ellipse(
        (cx - 170, cy - 170, cx + 170, cy + 170), fill=(120, 20, 12))
    return ImageChops.add(bg, red_glow.filter(ImageFilter.GaussianBlur(70)))


def compose(src: Path, out: Path, preview_dir: Path | None) -> None:
    im = Image.open(src).convert("RGB")
    w, h = im.size
    mask = subject_mask(im)
    bbox = mask.getbbox()
    if bbox is None:
        raise SystemExit("没抠到主体：检查 " + str(src))

    bg = poster_background(w, h)
    gold = Image.new("RGB", (w, h), (225, 184, 95))
    bg.paste(gold, (0, 0), mask.filter(ImageFilter.GaussianBlur(10)).point(
        lambda v: int(v * 0.55)))

    shadow = Image.new("RGB", (w, h), (0, 0, 0))
    bx0, _, bx1, by1 = bbox
    sw = int((bx1 - bx0) * 0.75)
    ImageDraw.Draw(shadow).ellipse(
        (w * 0.5 - sw, by1 + 28, w * 0.5 + sw, by1 + 72), fill=(0, 0, 0))
    bg = ImageChops.subtract(bg, shadow.filter(ImageFilter.GaussianBlur(24)).point(
        lambda v: int(v * 0.55)))

    rng = random.Random(20261202)
    sp = ImageDraw.Draw(bg)
    for _ in range(26):
        x = rng.randrange(40, w - 40)
        y = rng.randrange(60, h - 80)
        if mask.getpixel((x, y)) > 0:
            continue
        a = rng.randint(30, 90)
        sp.point((x, y), fill=(225 - a // 4, 184 - a // 5, 95 - a // 6))

    bg.paste(im, (0, 0), mask)

    vig = Image.new("L", (w, h), 0)
    vp = vig.load()
    for y in range(h):
        for x in range(w):
            dx = (x - w / 2) / (w / 2)
            dy = (y - h / 2) / (h / 2)
            d = min(1.0, math.sqrt(dx * dx + dy * dy) / 1.25)
            vp[x, y] = int(255 * (d ** 2.2) * 0.55)
    bg = Image.composite(Image.new("RGB", (w, h), (0, 0, 0)), bg, vig)
    bg = ImageEnhance.Contrast(bg).enhance(1.06)
    bg = ImageEnhance.Color(bg).enhance(1.08)

    out.parent.mkdir(parents=True, exist_ok=True)
    icon = bg.resize((1024, 1024), Image.Resampling.LANCZOS)
    icon.save(out, optimize=True)
    print("icon", out, icon.size)

    if preview_dir is not None:
        preview_dir.mkdir(parents=True, exist_ok=True)
        for size in (512, 256, 128, 64, 32, 16):
            icon.resize((size, size), Image.Resampling.LANCZOS).save(
                preview_dir / f"appicon-{size}.png")
        print("preview", preview_dir)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--src", type=Path, default=DEFAULT_SRC)
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT)
    ap.add_argument("--preview-dir", type=Path, default=DEFAULT_PREVIEW_DIR)
    args = ap.parse_args()
    compose(args.src, args.out, args.preview_dir)


if __name__ == "__main__":
    main()
