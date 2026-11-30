#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""用游戏字体渲染像素标题，输出透明 PNG（供 compose.py 合成）。

渲染链：12px 字体原生绘制 → 三层遮罩（外描边 / 内亮边 / 填充）→ NEAREST 放大
→ 金色竖直渐变填充 → 软投影。像素块先放大再上色，边缘保持硬像素，不做任何平滑。

用法：
  python tools/poster/title.py --text 跳棋乱斗 --size 8
  python tools/poster/title.py --text "Pirate Crew" --size 6 --out temp/poster/out/en.png

路径默认相对仓库根（本文件位于 tools/poster/，向上一级 tools/，再上一级即仓库根）；
所有默认值都可用参数覆盖，不依赖当前工作目录。
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

DEFAULT_TEXT = "跳棋乱斗"
DEFAULT_SIZE = 8          # 字号倍率：12px 字体 × 8 = 96px 字高
DEFAULT_STROKE = 3        # 外描边宽（字体像素，放大后 × size）
DEFAULT_INNER_STROKE = 1  # 内亮边宽（字体像素）
DEFAULT_FILL_TOP = "#FFD65A"
DEFAULT_FILL_BOTTOM = "#FF6028"
DEFAULT_OUTLINE = "#101430"
DEFAULT_INNER_OUTLINE = "#FFEC96"


def hex_color(value: str) -> tuple[int, int, int, int]:
    """#RRGGBB / RRGGBB → RGBA。"""
    text = value.strip().lstrip("#")
    if len(text) != 6:
        raise argparse.ArgumentTypeError(f"颜色需为 #RRGGBB: {value!r}")
    try:
        rgb = tuple(int(text[i:i + 2], 16) for i in (0, 2, 4))
    except ValueError as exc:
        raise argparse.ArgumentTypeError(f"颜色需为 #RRGGBB: {value!r}") from exc
    return (*rgb, 255)


def resolve(root: Path, path: str) -> Path:
    """相对路径按仓库根解析；绝对路径原样返回。"""
    p = Path(path)
    return p if p.is_absolute() else root / p


def render_mask(text: str, font: ImageFont.FreeTypeFont, stroke: int,
                size: tuple[int, int], origin: tuple[int, int]) -> Image.Image:
    mask = Image.new("L", size, 0)
    ImageDraw.Draw(mask).text(origin, text, font=font, fill=255,
                              stroke_width=stroke, stroke_fill=255)
    return mask


def render_title(text: str, font_path: Path, scale: int,
                 fill_top: tuple[int, int, int, int],
                 fill_bottom: tuple[int, int, int, int],
                 outline: tuple[int, int, int, int],
                 inner_outline: tuple[int, int, int, int],
                 stroke: int, inner_stroke: int,
                 shadow: bool) -> Image.Image:
    font = ImageFont.truetype(str(font_path), 12)
    bbox = font.getbbox(text)
    if bbox is None or (bbox[2] - bbox[0]) <= 0 or (bbox[3] - bbox[1]) <= 0:
        raise ValueError(f"字体渲染不出这段文案: {text!r}")

    # 留白要够描边外扩；origin 把字形左上角对齐到 (pad, pad)，三层遮罩同坐标系。
    pad = max(stroke, inner_stroke) + 4
    width = bbox[2] - bbox[0] + pad * 2
    height = bbox[3] - bbox[1] + pad * 2
    origin = (pad - bbox[0], pad - bbox[1])

    fill = render_mask(text, font, 0, (width, height), origin)
    inner = render_mask(text, font, inner_stroke, (width, height), origin)
    outer = render_mask(text, font, stroke, (width, height), origin)

    # 裁到描边外沿，去掉多余透明边，方便合成时按图幅定位。
    box = outer.getbbox()
    if box is None:
        raise ValueError(f"字体渲染不出这段文案: {text!r}")
    fill, inner, outer = (m.crop(box) for m in (fill, inner, outer))

    def up(mask: Image.Image) -> Image.Image:
        return mask.resize((mask.width * scale, mask.height * scale), Image.NEAREST)

    fill, inner, outer = up(fill), up(inner), up(outer)
    w, h = fill.size

    # 竖直渐变：顶部亮金 → 底部橙红。
    gradient = Image.new("RGBA", (w, h))
    gd = ImageDraw.Draw(gradient)
    for y in range(h):
        t = y / (h - 1) if h > 1 else 0.0
        gd.line([(0, y), (w, y)],
                fill=tuple(int(fill_top[i] + (fill_bottom[i] - fill_top[i]) * t) for i in range(4)))

    title = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    title.paste(outline, mask=outer)
    title.paste(inner_outline, mask=inner)
    title.paste(gradient, mask=fill)

    if not shadow:
        return title

    shadow_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    shadow_layer.paste((0, 0, 0, 255), mask=fill.point(lambda v: int(v * 0.55)))
    shadow_layer = shadow_layer.filter(ImageFilter.GaussianBlur(max(1.0, scale * 0.8)))

    margin = scale * 4
    canvas = Image.new("RGBA", (w + margin * 2, h + margin * 2 + scale * 2), (0, 0, 0, 0))
    canvas.alpha_composite(shadow_layer, (margin, margin + scale * 3))
    canvas.alpha_composite(title, (margin, margin))
    return canvas


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="用游戏字体渲染像素标题（透明 PNG）")
    parser.add_argument("--root", help="仓库根（默认由脚本位置推导）")
    parser.add_argument("--text", default=DEFAULT_TEXT, help=f"标题文案（默认 {DEFAULT_TEXT}）")
    parser.add_argument("--size", type=int, default=DEFAULT_SIZE,
                        help=f"字号倍率（12px × N，默认 {DEFAULT_SIZE}）")
    parser.add_argument("--font", help="字体路径（默认游戏字体 FusionPixel12-zh_hans.ttf）")
    parser.add_argument("--out", default="temp/poster/out/title.png",
                        help="输出 PNG（默认 temp/poster/out/title.png）")
    parser.add_argument("--fill-top", type=hex_color, default=DEFAULT_FILL_TOP,
                        help=f"渐变顶部色（默认 {DEFAULT_FILL_TOP}）")
    parser.add_argument("--fill-bottom", type=hex_color, default=DEFAULT_FILL_BOTTOM,
                        help=f"渐变底部色（默认 {DEFAULT_FILL_BOTTOM}）")
    parser.add_argument("--outline", type=hex_color, default=DEFAULT_OUTLINE,
                        help=f"外描边色（默认 {DEFAULT_OUTLINE}）")
    parser.add_argument("--inner-outline", type=hex_color, default=DEFAULT_INNER_OUTLINE,
                        help=f"内亮边色（默认 {DEFAULT_INNER_OUTLINE}）")
    parser.add_argument("--stroke", type=int, default=DEFAULT_STROKE,
                        help=f"外描边宽（字体像素，默认 {DEFAULT_STROKE}）")
    parser.add_argument("--inner-stroke", type=int, default=DEFAULT_INNER_STROKE,
                        help=f"内亮边宽（字体像素，默认 {DEFAULT_INNER_STROKE}）")
    parser.add_argument("--no-shadow", action="store_true", help="不画投影")
    args = parser.parse_args(argv)

    root = Path(args.root).resolve() if args.root else Path(__file__).resolve().parents[2]
    font_path = resolve(root, args.font) if args.font else (
        root / "pirate-crew/Assets/Art/Fonts/FusionPixel12-zh_hans.ttf")
    out_path = resolve(root, args.out)

    if args.size < 1:
        parser.error("--size 必须 ≥ 1")
    if args.stroke < 0 or args.inner_stroke < 0:
        parser.error("--stroke / --inner-stroke 不能为负")
    if not font_path.is_file():
        print(f"错误: 找不到字体 {font_path}", file=sys.stderr)
        return 2

    try:
        image = render_title(
            args.text, font_path, args.size,
            args.fill_top, args.fill_bottom,
            args.outline, args.inner_outline,
            args.stroke, args.inner_stroke, not args.no_shadow)
    except (OSError, ValueError) as exc:
        print(f"错误: 标题渲染失败: {exc}", file=sys.stderr)
        return 1

    out_path.parent.mkdir(parents=True, exist_ok=True)
    image.save(out_path)
    print(f"标题已保存: {out_path} ({image.width}x{image.height})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
