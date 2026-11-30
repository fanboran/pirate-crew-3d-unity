#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""把出图（六档 PNG）与标题 PNG 合成 Steam 全套海报。

输入：temp/poster/shots/{header,main,small,vertical,library,hero}.png（PosterCapture 产物）
      temp/poster/out/title.png（title.py 产物）
输出：temp/poster/final/{档位}.png + temp/poster/final/thumbs/*.png
      + temp/poster/final/library-logo.png（1280 宽/720 高透明 PNG，Steamworks 上传用）
      + temp/poster/final/hero-logo-positions.png（hero + logo 四位置示意）

规则：
  - header/main 标题左上；vertical/library 标题上方居中；small 极简（左上小标题）；
  - hero 严禁任何文字（Steam Library Hero 规则），只做（可选）后期；
  - 每档另出半尺寸 NEAREST 缩略图；header 额外出 462x174 与 231x87 两档验收图；
  - 后期（暖色光晕 / 暗角 / 饱和对比）默认开，--no-fx 全关。

用法：
  python tools/poster/compose.py
  python tools/poster/compose.py --no-fx --saturation 1.0 --contrast 1.0
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont

# 档位 → 画布尺寸（与 PosterCapture.Shots 一致；只用于告警，不裁剪）。
TIERS = {
    "header": (920, 430),
    "main": (1232, 706),
    "small": (462, 174),
    "vertical": (748, 896),
    "library": (600, 900),
    "hero": (3840, 1240),
}
ORDER = ["header", "main", "small", "vertical", "library", "hero"]

# 标题布局：width_ratio = 标题图宽 / 画布宽；anchor = topleft | topcenter。
# header 的 0.326 ≈ 300/920，沿用已人工验收的观感。
TITLE_LAYOUT = {
    "header":   {"anchor": "topleft",    "width_ratio": 0.326, "margin": (14, 10)},
    "main":     {"anchor": "topleft",    "width_ratio": 0.300, "margin": (18, 14)},
    "small":    {"anchor": "topleft",    "width_ratio": 0.260, "margin": (8, 6)},
    "vertical": {"anchor": "topcenter",  "width_ratio": 0.720, "margin_y": 24},
    "library":  {"anchor": "topcenter",  "width_ratio": 0.720, "margin_y": 24},
}


def resolve(root: Path, path: str) -> Path:
    p = Path(path)
    return p if p.is_absolute() else root / p


def soft_mask(mask: Image.Image, radius: float) -> Image.Image:
    """大图上的大半径高斯模糊先在 1/4 尺寸做，再放大，避免 hero 档等十几秒。"""
    w, h = mask.size
    shrink = 4 if max(w, h) >= 1200 else 1
    if shrink > 1:
        small = mask.resize((max(1, w // shrink), max(1, h // shrink)), Image.BILINEAR)
        small = small.filter(ImageFilter.GaussianBlur(max(0.5, radius / shrink)))
        return small.resize((w, h), Image.BILINEAR)
    return mask.filter(ImageFilter.GaussianBlur(radius))


def add_glow(image: Image.Image, strength: float = 0.38) -> Image.Image:
    """右中部暖色光晕（椭圆遮罩 + 高斯模糊 + 暖色叠加）。"""
    w, h = image.size
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).ellipse([w * 0.30, h * 0.22, w * 0.80, h * 0.95], fill=110)
    mask = soft_mask(mask, h * 0.14).point(lambda v: int(v * strength))
    warm = Image.new("RGB", (w, h), (255, 190, 90))
    return Image.composite(warm, image, mask)


def add_vignette(image: Image.Image, strength: float = 0.55) -> Image.Image:
    """四角压暗：椭圆内保持原图，椭圆外渐黑。"""
    w, h = image.size
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).ellipse([-w * 0.20, -h * 0.26, w * 1.20, h * 1.26], fill=255)
    mask = soft_mask(mask, h * 0.23)
    mask = mask.point(lambda v: 255 - int((255 - v) * strength))
    return Image.composite(image, Image.new("RGB", (w, h), (0, 0, 0)), mask)


def apply_fx(image: Image.Image, saturation: float, contrast: float,
             glow: bool, vignette: bool) -> Image.Image:
    if saturation != 1.0:
        image = ImageEnhance.Color(image).enhance(saturation)
    if contrast != 1.0:
        image = ImageEnhance.Contrast(image).enhance(contrast)
    if glow:
        image = add_glow(image)
    if vignette:
        image = add_vignette(image)
    return image


def place_title(background: Image.Image, title: Image.Image, tier: str) -> Image.Image:
    layout = TITLE_LAYOUT[tier]
    target_w = max(1, round(background.width * layout["width_ratio"]))
    target_h = max(1, round(title.height * target_w / title.width))
    title = title.resize((target_w, target_h), Image.NEAREST)

    if layout["anchor"] == "topcenter":
        position = ((background.width - target_w) // 2, layout["margin_y"])
    else:
        position = layout["margin"]

    canvas = background.convert("RGBA")
    canvas.alpha_composite(title, position)
    return canvas.convert("RGB")


def save_thumbnail(image: Image.Image, path: Path, size: tuple[int, int] | None = None) -> None:
    if size is None:
        size = (max(1, image.width // 2), max(1, image.height // 2))
    image.resize(size, Image.NEAREST).save(path)


def save_library_logo(title: Image.Image, out_dir: Path) -> Path:
    """Library Logo：1280 宽或 720 高，透明 PNG（Steamworks 上传用，位置在后台预览工具选）。"""
    scale = min(1280 / title.width, 720 / title.height)
    logo = title.resize(
        (max(1, round(title.width * scale)), max(1, round(title.height * scale))),
        Image.NEAREST,
    )
    path = out_dir / "library-logo.png"
    logo.save(path)
    return path


def save_logo_positions(hero: Image.Image, title: Image.Image, out_dir: Path) -> Path:
    """Library Hero + Logo 四位置示意：left bottom corner / centered top / middle / bottom。"""
    cell_w, cell_h = 900, 291
    hero_s = hero.resize((cell_w, cell_h), Image.LANCZOS)
    logo_w = 300
    logo_h = max(1, round(title.height * logo_w / title.width))
    logo_s = title.resize((logo_w, logo_h), Image.LANCZOS)

    positions = [
        ("left bottom corner", (24, cell_h - logo_h - 24)),
        ("centered top", ((cell_w - logo_w) // 2, 24)),
        ("centered middle", ((cell_w - logo_w) // 2, (cell_h - logo_h) // 2)),
        ("centered bottom", ((cell_w - logo_w) // 2, cell_h - logo_h - 24)),
    ]

    canvas = Image.new("RGB", (cell_w * 2 + 30, (cell_h + 46) * 2 + 20), (18, 18, 22))
    draw = ImageDraw.Draw(canvas)
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 17)
    except Exception:
        font = ImageFont.load_default()
    for index, (name, (x, y)) in enumerate(positions):
        cell = hero_s.convert("RGBA")
        cell.alpha_composite(logo_s, (x, y))
        cx = (index % 2) * (cell_w + 10) + 10
        cy = (index // 2) * (cell_h + 46) + 10
        canvas.paste(cell.convert("RGB"), (cx, cy))
        draw.text((cx, cy + cell_h + 6), name, fill=(235, 235, 235), font=font)

    path = out_dir / "hero-logo-positions.png"
    canvas.save(path)
    return path


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="六档出图 + 标题 → Steam 全套海报")
    parser.add_argument("--root", help="仓库根（默认由脚本位置推导）")
    parser.add_argument("--shots", default="temp/poster/shots", help="出图目录（默认 temp/poster/shots）")
    parser.add_argument("--title", default="temp/poster/out/title.png",
                        help="标题 PNG（默认 temp/poster/out/title.png）")
    parser.add_argument("--out", default="temp/poster/final", help="输出目录（默认 temp/poster/final）")
    parser.add_argument("--no-title", action="store_true", help="只做后期与缩略图，不叠任何标题")
    parser.add_argument("--no-fx", action="store_true", help="关闭全部后期（光晕/暗角/饱和对比）")
    parser.add_argument("--glow", action=argparse.BooleanOptionalAction, default=True,
                        help="暖色光晕（默认开）")
    parser.add_argument("--vignette", action=argparse.BooleanOptionalAction, default=True,
                        help="暗角（默认开）")
    parser.add_argument("--saturation", type=float, default=1.20, help="饱和度倍率（默认 1.20）")
    parser.add_argument("--contrast", type=float, default=1.10, help="对比度倍率（默认 1.10）")
    args = parser.parse_args(argv)

    root = Path(args.root).resolve() if args.root else Path(__file__).resolve().parents[2]
    shots_dir = resolve(root, args.shots)
    title_path = resolve(root, args.title)
    out_dir = resolve(root, args.out)

    if args.no_fx:
        args.glow = False
        args.vignette = False
        args.saturation = 1.0
        args.contrast = 1.0

    missing = [name for name in ORDER if not (shots_dir / f"{name}.png").is_file()]
    if missing:
        print(f"错误: 出图目录 {shots_dir} 缺档位: {', '.join(missing)}", file=sys.stderr)
        print("  先跑出图：bash tools/poster/build.sh --bridge（或 --batch）", file=sys.stderr)
        return 2

    title = None
    if not args.no_title:
        if not title_path.is_file():
            print(f"错误: 找不到标题 PNG {title_path}（先跑 title.py 或 build.sh）", file=sys.stderr)
            return 2
        title = Image.open(title_path).convert("RGBA")

    out_dir.mkdir(parents=True, exist_ok=True)
    thumbs_dir = out_dir / "thumbs"
    thumbs_dir.mkdir(parents=True, exist_ok=True)

    outputs: list[Path] = []
    for tier in ORDER:
        source = Image.open(shots_dir / f"{tier}.png").convert("RGB")
        expected = TIERS[tier]
        if source.size != expected:
            print(f"⚠️ {tier}.png 尺寸 {source.width}x{source.height}，"
                  f"期望 {expected[0]}x{expected[1]}（照常合成）", file=sys.stderr)

        image = apply_fx(source, args.saturation, args.contrast, args.glow, args.vignette)
        if tier != "hero" and title is not None:
            image = place_title(image, title, tier)

        final_path = out_dir / f"{tier}.png"
        image.save(final_path)
        outputs.append(final_path)

        half_path = thumbs_dir / f"{tier}-half.png"
        save_thumbnail(image, half_path)
        outputs.append(half_path)

        print(f"  {tier}: {source.width}x{source.height} → {final_path}")

    # header 额外出 Steam small capsule 与半尺寸验收图（看小图是否还读得出主体）。
    header = Image.open(out_dir / "header.png").convert("RGB")
    for width, height in ((462, 174), (231, 87)):
        path = thumbs_dir / f"header-{width}x{height}.png"
        header.resize((width, height), Image.NEAREST).save(path)
        outputs.append(path)

    # Library Logo 与 hero 四位置示意（位置本身在 Steamworks 后台选，这里只做预览）。
    if title is not None:
        outputs.append(save_library_logo(title, out_dir))
        hero = Image.open(out_dir / "hero.png").convert("RGB")
        outputs.append(save_logo_positions(hero, title, out_dir))

    print(f"\n合成完成: {len(outputs)} 个文件 → {out_dir}")
    for path in outputs:
        print(f"  {path.relative_to(root) if path.is_relative_to(root) else path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
