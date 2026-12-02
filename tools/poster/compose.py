#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""把出图（六档 PNG）与 1× 标题 PNG 合成 Steam 全套海报。

输入：temp/poster/shots/{header,main,small,vertical,library,hero}.png（PosterCapture 产物）
      temp/poster/out/title.png（title.py 产物；优先读同名 -1x 基准图）
输出：temp/poster/final/{档位}.png + thumbs/*.png
      + final/library-logo.png（1280 宽/720 高透明 PNG，Steamworks 上传用）
      + final/hero-logo-positions.png（hero + logo 四位置示意）

规则：
  - header/main 标题左上；vertical/library 标题上方居中；small 极简（左上小标题）；
  - hero 严禁任何文字（Steam Library Hero 规则），只做（可选）后期；
  - 标题只做整数块放大：块边长取 4/6/8/10（2 的整数倍），放置坐标取偶数，
    与「1 艺术像素 = 2 输出像素」的游戏网格对齐；不再按浮点 width_ratio 缩放；
  - 每档另出半尺寸 NEAREST 缩略图；header 额外出 462x174 与 231x87 两档验收图；
  - 后期（暖色光晕 / 暗角 / 饱和对比）默认开，--no-fx 全关。

用法：
  python tools/poster/compose.py
  python tools/poster/compose.py --no-fx --saturation 1.0 --contrast 1.0
  python tools/poster/compose.py --out temp/poster/title-lab/final --measure
"""

from __future__ import annotations

import argparse
import sys
from collections import Counter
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

# 标题布局：target = 标题宽 / 画布宽；blocks = 允许的块边长（全为偶数）；
# max_ratio 防止长文案/英文标题撑破画面。块边长按「最接近 target 且不超 max」选。
TITLE_LAYOUT = {
    "header":   {"anchor": "topleft",   "target": 0.36, "max": 0.50,
                 "blocks": (2, 4, 6, 8), "margin": (16, 12), "legacy": 0.326},
    "main":     {"anchor": "topleft",   "target": 0.44, "max": 0.50,
                 "blocks": (4, 6, 8, 10), "margin": (18, 14), "legacy": 0.300},
    "small":    {"anchor": "topleft",   "target": 0.56, "max": 0.80,
                 "blocks": (2, 4, 6), "margin": (8, 6), "legacy": 0.420},
    "vertical": {"anchor": "topcenter", "target": 0.84, "max": 0.90,
                 "blocks": (4, 6, 8, 10, 12), "margin_y": 24, "legacy": 0.720},
    "library":  {"anchor": "topcenter", "target": 0.88, "max": 0.95,
                 "blocks": (4, 6, 8, 10), "margin_y": 24, "legacy": 0.720},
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


def to_block_base(image: Image.Image, block: int) -> Image.Image:
    """把预放大的标题图按整数块缩回 1×（每 block×block 取一块，保证无混色）。"""
    if block <= 1:
        return image
    return image.resize((max(1, image.width // block), max(1, image.height // block)),
                        Image.NEAREST)


def load_title_base(path: Path) -> tuple[Image.Image, int | None]:
    """读标题：优先同名 -1x 基准图；否则读 PNG 元数据块尺寸。返回 (图, 基准块)；None = 旧格式。"""
    image = Image.open(path).convert("RGBA")
    main_text = image.info.get("pc3d-text")
    sidecar = path.with_name(f"{path.stem}-1x{path.suffix}")
    if sidecar.is_file():
        side_image = Image.open(sidecar).convert("RGBA")
        side_text = side_image.info.get("pc3d-text")
        # 同名 -1x 是上一次文案的残留时，以主文件为准，避免标题和出图对不上。
        if not main_text or not side_text or main_text == side_text:
            return side_image, 1
    try:
        block = int(image.info.get("pc3d-block", "0") or 0)
    except ValueError:
        block = 0
    if block == 1:
        return image, 1
    if block > 1 and image.width % block == 0 and image.height % block == 0:
        return to_block_base(image, block), 1
    return image, None


def choose_block(base_w: int, canvas_w: int, layout: dict) -> int:
    """在允许的偶数块里，选宽占比最接近 target 且不超 max 的一档。"""
    best, best_score = None, None
    for block in layout["blocks"]:
        ratio = base_w * block / canvas_w
        if ratio > layout["max"]:
            continue
        score = abs(ratio - layout["target"])
        if best_score is None or score < best_score:
            best, best_score = block, score
    if best is not None:
        return best
    return min(layout["blocks"])


def even(value: int) -> int:
    """向下取偶：让标题落点与 2 输出像素 = 1 艺术像素的网格对齐。"""
    return value - (value % 2)


def place_title(background: Image.Image, title_base: Image.Image, tier: str,
                block_override: int | None = None) -> tuple[Image.Image, dict]:
    layout = TITLE_LAYOUT[tier]
    block = block_override or choose_block(title_base.width, background.width, layout)
    block = max(2, block)
    if block % 2:
        block += 1
    scaled = title_base.resize((title_base.width * block, title_base.height * block),
                               Image.NEAREST)

    if layout["anchor"] == "topcenter":
        x = even((background.width - scaled.width) // 2)
        y = even(layout["margin_y"])
    else:
        x = even(layout["margin"][0])
        y = even(layout["margin"][1])

    canvas = background.convert("RGBA")
    canvas.alpha_composite(scaled, (x, y))
    info = {"block": block, "pos": (x, y), "size": scaled.size}
    return canvas.convert("RGB"), info


def place_title_legacy(background: Image.Image, title: Image.Image, tier: str,
                       width_ratio: float) -> Image.Image:
    """旧格式标题（无 -1x / 无块元数据）退路：保持原浮点缩放，避免直接报错。"""
    target_w = max(1, round(background.width * width_ratio))
    target_h = max(1, round(title.height * target_w / title.width))
    title = title.resize((target_w, target_h), Image.NEAREST)
    if TITLE_LAYOUT[tier]["anchor"] == "topcenter":
        position = ((background.width - target_w) // 2, TITLE_LAYOUT[tier]["margin_y"])
    else:
        position = TITLE_LAYOUT[tier]["margin"]
    canvas = background.convert("RGBA")
    canvas.alpha_composite(title, position)
    return canvas.convert("RGB")


def save_thumbnail(image: Image.Image, path: Path, size: tuple[int, int] | None = None) -> None:
    if size is None:
        size = (max(1, image.width // 2), max(1, image.height // 2))
    image.resize(size, Image.NEAREST).save(path)


def save_library_logo(title_base: Image.Image, out_dir: Path, block_mode: bool) -> Path:
    """Library Logo：1280 宽/720 高内取最大偶数块，透明 PNG（Steamworks 上传用）。"""
    if block_mode:
        block = min(1280 // title_base.width, 720 // title_base.height)
        block = max(2, even(block))
        logo = title_base.resize((title_base.width * block, title_base.height * block),
                                 Image.NEAREST)
    else:
        scale = min(1280 / title_base.width, 720 / title_base.height)
        logo = title_base.resize(
            (max(1, round(title_base.width * scale)), max(1, round(title_base.height * scale))),
            Image.NEAREST,
        )
    path = out_dir / "library-logo.png"
    logo.save(path)
    return path


def save_logo_positions(hero: Image.Image, title: Image.Image,
                        out_dir: Path, block_mode: bool) -> Path:
    """Library Hero + Logo 四位置示意：left bottom corner / centered top / middle / bottom。"""
    cell_w, cell_h = 900, 291
    hero_s = hero.resize((cell_w, cell_h), Image.LANCZOS)
    if block_mode:
        candidates = [b for b in range(2, 64, 2)
                      if title.width * b <= cell_w - 48 and title.height * b <= cell_h - 48]
        block = min(candidates, key=lambda b: abs(title.width * b - 300)) if candidates else 2
        logo_s = title.resize((title.width * block, title.height * block), Image.NEAREST)
    else:
        logo_w = 300
        logo_h = max(1, round(title.height * logo_w / title.width))
        logo_s = title.resize((logo_w, logo_h), Image.LANCZOS)
    logo_w, logo_h = logo_s.size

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


def measure_blocks(layer: Image.Image, block: int) -> dict:
    """量标题图层：横向同色游程长度是否全是 block 的整数倍（透明段不计）。"""
    pixels = layer.load()
    lengths: Counter[int] = Counter()
    breaks: Counter[int] = Counter()
    for y in range(layer.height):
        x = 0
        while x < layer.width:
            if pixels[x, y][3] == 0:
                x += 1
                continue
            start = x
            color = pixels[x, y]
            while x < layer.width and pixels[x, y] == color:
                x += 1
            run = x - start
            lengths[run] += 1
            if run % block:
                breaks[run] += 1
    total = sum(lengths.values())
    bad = sum(breaks.values())
    return {"runs": total, "bad": bad, "lengths": lengths, "bad_lengths": breaks}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="六档出图 + 标题 → Steam 全套海报")
    parser.add_argument("--root", help="仓库根（默认由脚本位置推导）")
    parser.add_argument("--shots", default="temp/poster/shots", help="出图目录（默认 temp/poster/shots）")
    parser.add_argument("--title", default="temp/poster/out/title.png",
                        help="标题 PNG（默认 temp/poster/out/title.png；优先读同名 -1x 基准图）")
    parser.add_argument("--out", default="temp/poster/final", help="输出目录（默认 temp/poster/final）")
    parser.add_argument("--no-title", action="store_true", help="只做后期与缩略图，不叠任何标题")
    parser.add_argument("--no-fx", action="store_true", help="关闭全部后期（光晕/暗角/饱和对比）")
    parser.add_argument("--glow", action=argparse.BooleanOptionalAction, default=False,
                        help="暖色光晕（默认关：海床本身偏黄，再叠暖光会把金堆吞掉）")
    parser.add_argument("--vignette", action=argparse.BooleanOptionalAction, default=True,
                        help="暗角（默认开）")
    parser.add_argument("--saturation", type=float, default=1.10, help="饱和度倍率（默认 1.10）")
    parser.add_argument("--contrast", type=float, default=1.08, help="对比度倍率（默认 1.08）")
    parser.add_argument("--title-block", default="",
                        help="按档覆盖块边长，如 header=6,main=8（默认按布局表自动选）")
    parser.add_argument("--measure", action="store_true",
                        help="只做放置并打印标题块边长量测（不写文件）")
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

    overrides: dict[str, int] = {}
    for item in filter(None, (s.strip() for s in args.title_block.split(","))):
        name, _, value = item.partition("=")
        if name not in TITLE_LAYOUT:
            parser.error(f"--title-block 档位未知: {name}")
        try:
            overrides[name.strip()] = int(value)
        except ValueError:
            parser.error(f"--title-block 需为 name=N: {item!r}")

    missing = [name for name in ORDER if not (shots_dir / f"{name}.png").is_file()]
    if missing:
        print(f"错误: 出图目录 {shots_dir} 缺档位: {', '.join(missing)}", file=sys.stderr)
        print("  先跑出图：bash tools/poster/build.sh --bridge（或 --batch）", file=sys.stderr)
        return 2

    title = None
    title_base = None
    base_block = None
    if not args.no_title:
        if not title_path.is_file():
            print(f"错误: 找不到标题 PNG {title_path}（先跑 title.py 或 build.sh）", file=sys.stderr)
            return 2
        title_base, base_block = load_title_base(title_path)
        if base_block is None:
            title = title_base
            title_base = None
            print(f"⚠️ {title_path} 无块尺寸信息（旧格式），回退浮点缩放；"
                  f"建议用 title.py 重出 1× 基准图", file=sys.stderr)
        else:
            print(f"标题基准: {title_base.width}x{title_base.height}（1×）")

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
        measure = None
        if tier != "hero" and (title is not None or title_base is not None):
            if title_base is not None:
                block = overrides.get(tier)
                if block is not None and block % 2:
                    block += 1
                image, placed = place_title(image, title_base, tier, block)
                scaled = title_base.resize(
                    (title_base.width * placed["block"], title_base.height * placed["block"]),
                    Image.NEAREST)
                measure = measure_blocks(scaled, placed["block"])
                if args.measure:
                    print(f"[measure] {tier}: block={placed['block']} pos={placed['pos']} "
                          f"size={placed['size']} runs={measure['runs']} "
                          f"uniform={100.0 * (1 - measure['bad'] / max(1, measure['runs'])):.1f}% "
                          f"lens={sorted(measure['lengths'])}")
                    if measure["bad"]:
                        print(f"[measure] {tier}: 非整数倍游程 {dict(measure['bad_lengths'])}")
            else:
                image = place_title_legacy(image, title, tier,
                                           TITLE_LAYOUT[tier]["legacy"])

        if args.measure:
            continue

        final_path = out_dir / f"{tier}.png"
        image.save(final_path)
        outputs.append(final_path)

        half_path = thumbs_dir / f"{tier}-half.png"
        save_thumbnail(image, half_path)
        outputs.append(half_path)

        detail = f"，标题块 {measure['lengths'].most_common(3)}" if measure else ""
        print(f"  {tier}: {source.width}x{source.height} → {final_path}{detail}")

    if args.measure:
        return 0

    # header 额外出 Steam small capsule 与半尺寸验收图（看小图是否还读得出主体）。
    header = Image.open(out_dir / "header.png").convert("RGB")
    for width, height in ((462, 174), (231, 87)):
        path = thumbs_dir / f"header-{width}x{height}.png"
        header.resize((width, height), Image.NEAREST).save(path)
        outputs.append(path)

    # Library Logo 与 hero 四位置示意（位置本身在 Steamworks 后台选，这里只做预览）。
    if title_base is not None:
        outputs.append(save_library_logo(title_base, out_dir, block_mode=True))
        hero = Image.open(out_dir / "hero.png").convert("RGB")
        outputs.append(save_logo_positions(hero, title_base, out_dir, block_mode=True))
    elif title is not None:
        outputs.append(save_library_logo(title, out_dir, block_mode=False))
        hero = Image.open(out_dir / "hero.png").convert("RGB")
        outputs.append(save_logo_positions(hero, title, out_dir, block_mode=False))

    print(f"\n合成完成: {len(outputs)} 个文件 → {out_dir}")
    for path in outputs:
        print(f"  {path.relative_to(root) if path.is_relative_to(root) else path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
