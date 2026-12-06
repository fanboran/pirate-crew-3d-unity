#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""用游戏字体渲染像素标题，输出 1× 基准位图（透明 PNG，供 compose.py 放大合成）。

基准口径：12px 字体的 1 个字形像素 = 输出 PNG 的 1 px。所有描边、内锐边、双色带、
硬投影都在这个 1× 网格上完成，不做任何缩放或抗锯齿；compose.py 再按档位用整数块
（4/6/8… 输出像素）NEAREST 放大，保证成片里每个标题像素块边长一致且为偶数。

配色取游戏 UI 的实际色值（出处写在常量旁），组成「亮边 → 中金 → 暗金」三阶：
  外描边 / 投影  #0D0A08  Pixel_Window_Warn.png 的通用墨色（theme.xml editor_sprite_border 为 #000000）
  内锐边（亮）   #FFD98A  Pixel_Window_Warn.png 的亮带
  填充上带       #E1B85F  theme.xml <color id="selected">
  填充下带       #7A5C34  Pixel_Window_Warn.png 的暗带
亮边 + 双色带是 UI 窗框的读法（同色相三阶明暗），比平滑渐变更贴合像素 UI。

兼容：--size 仍是旧参数（输出预放大倍数），默认 1；传 >1 时按旧行为输出放大图，
并额外保存 <名>-1x.png 基准图，compose.py 优先读基准图。旧的浮动 width_ratio 缩放不再使用。

用法：
  python tools/poster/title.py --text 跳棋乱斗
  python tools/poster/title.py --text 跳棋乱斗 --size 8 --out temp/poster/out/title.png
  python tools/poster/title.py --text 跳棋乱斗 --fill-mode gradient --fill-top "#FFD65A"

材质实验（从出图里取材质 patch，按字形掩膜填 3 阶色带；只支持等宽 CJK 字形）：
  python tools/poster/title.py --text 跳棋乱斗 --stroke 2 \
    --material-shot temp/poster/shots/header.png \
    --material-patches "gold=430,250,48,24;wood=566,172,48,24;stone=420,320,48,24;sea=800,80,48,24" \
    --material-coin --out temp/poster/title-lab/material.png
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont, PngImagePlugin

DEFAULT_TEXT = "跳棋乱斗"
DEFAULT_SIZE = 1          # 基准 1×（1 字体像素 = 1 px）；>1 只为兼容旧调用
DEFAULT_STROKE = 3        # 外描边宽（字体像素）
DEFAULT_INNER_STROKE = 1  # 内锐边宽（字体像素）
DEFAULT_FILL_TOP = "#E1B85F"
DEFAULT_FILL_BOTTOM = "#7A5C34"
DEFAULT_OUTLINE = "#0D0A08"
DEFAULT_INNER_OUTLINE = "#FFD98A"
DEFAULT_SHADOW = "#0D0A08"
DEFAULT_SHADOW_OFFSET = 2
DEFAULT_BAND_SPLIT = 0.58
EM_PX = 12                # 游戏字体原生 em
MATERIAL_ORDER = ("gold", "wood", "stone", "sea")
# 金币点缀：5×5，H 高光 / L 亮金 / D 暗金 / # 墨边。
COIN_SPRITE = (
    ".###.",
    "#HLL#",
    "#LLD#",
    "#LDD#",
    ".###.",
)
COIN_CHAR = 3              # 替换「斗」左上角两点（第 4 个字）
COIN_OFFSET = (2, 1)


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


def parse_patches(value: str) -> dict[str, tuple[int, int, int, int]]:
    """gold=x,y,w,h;wood=... → 字典。"""
    patches: dict[str, tuple[int, int, int, int]] = {}
    for item in value.split(";"):
        item = item.strip()
        if not item:
            continue
        name, _, coords = item.partition("=")
        try:
            x, y, w, h = (int(v) for v in coords.split(","))
        except ValueError as exc:
            raise argparse.ArgumentTypeError(f"patch 需为 name=x,y,w,h: {item!r}") from exc
        patches[name.strip()] = (x, y, w, h)
    if not patches:
        raise argparse.ArgumentTypeError("--material-patches 不能为空")
    return patches


def render_masks(text: str, font: ImageFont.FreeTypeFont, stroke: int, inner_stroke: int,
                 canvas_size: tuple[int, int], origin: tuple[int, int]
                 ) -> tuple[Image.Image, Image.Image, Image.Image]:
    """填充 / 内锐边 / 外描边三张 1× 遮罩，坐标系一致。

    PIL 的 stroke_width 是矢量描边，12px 下会带半透明过渡；这里一律二值化，
    保证 1 个字体像素就是一个硬像素，放大后不会出现混色边。
    """
    masks = []
    for width in (0, inner_stroke, stroke):
        mask = Image.new("L", canvas_size, 0)
        if width == 0:
            ImageDraw.Draw(mask).text(origin, text, font=font, fill=255)
        else:
            ImageDraw.Draw(mask).text(origin, text, font=font, fill=255,
                                      stroke_width=width, stroke_fill=255)
        mask = mask.point(lambda v: 255 if v >= 128 else 0)
        masks.append(mask)
    return masks[0], masks[1], masks[2]


def band_fill(size: tuple[int, int], top: tuple[int, int, int, int],
              bottom: tuple[int, int, int, int], split: float,
              mode: str) -> Image.Image:
    """双色带（UI 窗框读法）或旧式竖直渐变；都在 1× 网格上逐行上色。"""
    w, h = size
    image = Image.new("RGBA", (w, h))
    draw = ImageDraw.Draw(image)
    if mode == "gradient":
        for y in range(h):
            t = y / (h - 1) if h > 1 else 0.0
            draw.line([(0, y), (w, y)],
                      fill=tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(4)))
        return image
    split_y = max(0, min(h, int(round(h * split))))
    draw.rectangle([0, 0, w, split_y], fill=top)
    draw.rectangle([0, split_y, w, h], fill=bottom)
    return image


def material_palette(shot: Image.Image, box: tuple[int, int, int, int]
                     ) -> list[tuple[int, int, int]]:
    """从出图 patch 取 4 阶材质色（按亮度排序）；字形按上亮下暗的带填充。"""
    x, y, w, h = box
    patch = shot.crop((x, y, x + w, y + h)).resize((EM_PX, EM_PX), Image.NEAREST)
    quant = patch.quantize(colors=4, method=Image.MEDIANCUT).convert("RGB")
    colors = [color for _, color in sorted(quant.getcolors(100000), reverse=True)][:4]
    colors.sort(key=lambda c: c[0] * 299 + c[1] * 587 + c[2] * 114)
    while len(colors) < 2:
        colors.append(colors[-1])
    return colors


def material_fill(size: tuple[int, int], text: str, em: int,
                  text_origin: tuple[int, int],
                  palettes: dict[str, list[tuple[int, int, int]]]
                  ) -> tuple[Image.Image, Image.Image]:
    """按字形掩膜填材质：每字一套材质 3 阶色，上亮 / 中 / 下暗，1 字体像素 = 1 材质像素。"""
    w, h = size
    fill = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    rim = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for index, _char in enumerate(text):
        name = MATERIAL_ORDER[index % len(MATERIAL_ORDER)]
        if name not in palettes:
            continue
        colors = palettes[name]
        dark, mid, light = colors[0], colors[len(colors) // 2], colors[-1]
        gx = text_origin[0] + index * em
        gy = text_origin[1]
        for yy in range(em - 1):
            t = yy / max(1, em - 2)
            color = light if t < 0.45 else (mid if t < 0.85 else dark)
            for xx in range(em):
                pos = (gx + xx, gy + yy)
                if 0 <= pos[0] < w and 0 <= pos[1] < h:
                    fill.putpixel(pos, (*color, 255))
                    rim.putpixel(pos, (*dark, 255))
    return fill, rim


def paint_coin(image: Image.Image, text_x: int, text_y: int,
               text_origin: tuple[int, int], crop_box: tuple[int, int, int, int],
               colors: dict[str, tuple[int, int, int, int]]) -> None:
    """把金币小图叠到字形上（墨边 + 亮金 + 高光）。"""
    ox = text_origin[0] - crop_box[0]
    oy = text_origin[1] - crop_box[1]
    for y, row in enumerate(COIN_SPRITE):
        for x, ch in enumerate(row):
            if ch == ".":
                continue
            px, py = ox + text_x + x, oy + text_y + y
            if 0 <= px < image.width and 0 <= py < image.height:
                image.putpixel((px, py), colors[ch])


def harden_alpha(image: Image.Image) -> Image.Image:
    """把 alpha 收成 0/255，杜绝半透明边被整数放大成混色块。"""
    image.putalpha(image.getchannel("A").point(lambda v: 255 if v >= 128 else 0))
    return image


def render_title(text: str, font_path: Path,
                 fill_top: tuple[int, int, int, int],
                 fill_bottom: tuple[int, int, int, int],
                 outline: tuple[int, int, int, int],
                 inner_outline: tuple[int, int, int, int],
                 stroke: int, inner_stroke: int,
                 fill_mode: str, band_split: float,
                 shadow_offset: int, shadow_color: tuple[int, int, int, int],
                 material_shot: Path | None = None,
                 material_patches: dict[str, tuple[int, int, int, int]] | None = None,
                 material_coin: bool = False) -> Image.Image:
    """渲染 1× 标题位图（含硬投影），每个字体像素就是 1 px。"""
    font = ImageFont.truetype(str(font_path), EM_PX)
    bbox = font.getbbox(text)
    if bbox is None or (bbox[2] - bbox[0]) <= 0 or (bbox[3] - bbox[1]) <= 0:
        raise ValueError(f"字体渲染不出这段文案: {text!r}")

    pad = max(stroke, inner_stroke) + max(shadow_offset, 0) + 2
    size = (bbox[2] - bbox[0] + pad * 2, bbox[3] - bbox[1] + pad * 2)
    origin = (pad - bbox[0], pad - bbox[1])
    ink_origin = (pad, pad)  # 字形墨迹左上角（绘制原点 + 字体 bbox 偏移）
    fill_mask, rim_mask, outer_mask = render_masks(text, font, stroke, inner_stroke, size, origin)

    box = outer_mask.getbbox()
    if box is None:
        raise ValueError(f"字体渲染不出这段文案: {text!r}")

    if material_shot is not None:
        palettes = {name: material_palette(material_shot, patch)
                    for name, patch in (material_patches or {}).items()}
        fill_layer, rim_layer = material_fill(size, text, EM_PX, ink_origin, palettes)
    else:
        fill_layer = band_fill(size, fill_top, fill_bottom, band_split, fill_mode)
        rim_layer = Image.new("RGBA", size, inner_outline)

    layers = [layer.crop(box) for layer in (fill_layer, rim_layer, fill_mask, rim_mask, outer_mask)]
    fill_layer, rim_layer, fill_mask, rim_mask, outer_mask = layers
    w, h = fill_mask.size

    title = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    title.paste(outline, mask=outer_mask)
    title.paste(rim_layer, mask=rim_mask)
    title.paste(fill_layer, mask=fill_mask)

    if material_coin and len(text) > COIN_CHAR:
        # 金币固定用 UI 金色三阶（#FAF0E6 高光 / #FFD98A 亮金 / #7A5C34 暗金 / #0D0A08 墨边）。
        paint_coin(title, COIN_CHAR * EM_PX + COIN_OFFSET[0], COIN_OFFSET[1], ink_origin, box,
                   {"#": outline,
                    "H": hex_color("#FAF0E6"),
                    "L": hex_color("#FFD98A"),
                    "D": hex_color("#7A5C34")})

    if shadow_offset <= 0:
        return harden_alpha(title)

    canvas = Image.new("RGBA", (w + shadow_offset, h + shadow_offset), (0, 0, 0, 0))
    canvas.paste(shadow_color, (shadow_offset, shadow_offset), outer_mask)
    canvas.alpha_composite(title, (0, 0))
    return harden_alpha(canvas)


def save_with_block(image: Image.Image, path: Path, block: int, text: str) -> None:
    """保存 PNG 并写入块尺寸元数据，compose.py 靠它判断能否整数放大。"""
    info = PngImagePlugin.PngInfo()
    info.add_text("pc3d-block", str(block))
    info.add_text("pc3d-em", str(EM_PX))
    info.add_text("pc3d-text", text)
    path.parent.mkdir(parents=True, exist_ok=True)
    image.save(path, pnginfo=info)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="用游戏字体渲染 1× 像素标题（透明 PNG）")
    parser.add_argument("--root", help="仓库根（默认由脚本位置推导）")
    parser.add_argument("--text", default=DEFAULT_TEXT, help=f"标题文案（默认 {DEFAULT_TEXT}）")
    parser.add_argument("--size", type=int, default=DEFAULT_SIZE,
                        help=f"输出预放大倍数（默认 {DEFAULT_SIZE}，1 = 基准 1×；>1 时另存 -1x 基准图）")
    parser.add_argument("--font", help="字体路径（默认游戏字体 FusionPixel12-zh_hans.ttf）")
    parser.add_argument("--out", default="temp/poster/out/title.png",
                        help="输出 PNG（默认 temp/poster/out/title.png）")
    parser.add_argument("--fill-top", type=hex_color, default=DEFAULT_FILL_TOP,
                        help=f"填充上带色（默认 {DEFAULT_FILL_TOP}）")
    parser.add_argument("--fill-bottom", type=hex_color, default=DEFAULT_FILL_BOTTOM,
                        help=f"填充下带色（默认 {DEFAULT_FILL_BOTTOM}）")
    parser.add_argument("--outline", type=hex_color, default=DEFAULT_OUTLINE,
                        help=f"外描边色（默认 {DEFAULT_OUTLINE}）")
    parser.add_argument("--inner-outline", type=hex_color, default=DEFAULT_INNER_OUTLINE,
                        help=f"内锐边色（默认 {DEFAULT_INNER_OUTLINE}）")
    parser.add_argument("--stroke", type=int, default=DEFAULT_STROKE,
                        help=f"外描边宽（字体像素，默认 {DEFAULT_STROKE}）")
    parser.add_argument("--inner-stroke", type=int, default=DEFAULT_INNER_STROKE,
                        help=f"内锐边宽（字体像素，默认 {DEFAULT_INNER_STROKE}）")
    parser.add_argument("--fill-mode", choices=("band", "gradient"), default="band",
                        help="填充方式：band 双色带（默认）/ gradient 竖直渐变")
    parser.add_argument("--band-split", type=float, default=DEFAULT_BAND_SPLIT,
                        help=f"双色带分界比例（默认 {DEFAULT_BAND_SPLIT}）")
    parser.add_argument("--shadow-offset", type=int, default=DEFAULT_SHADOW_OFFSET,
                        help=f"硬投影偏移（字体像素，默认 {DEFAULT_SHADOW_OFFSET}，0 = 无投影）")
    parser.add_argument("--shadow-color", type=hex_color, default=DEFAULT_SHADOW,
                        help=f"硬投影色（默认 {DEFAULT_SHADOW}）")
    parser.add_argument("--no-shadow", action="store_true", help="不画投影")
    parser.add_argument("--material-shot", help="材质实验：出图 PNG（默认关闭）")
    parser.add_argument("--material-patches",
                        help="材质实验 patch：gold=x,y,w,h;wood=...;stone=...;sea=...")
    parser.add_argument("--material-coin", action="store_true", help="材质实验：第 4 字左上两点换金币")
    args = parser.parse_args(argv)

    root = Path(args.root).resolve() if args.root else Path(__file__).resolve().parents[2]
    font_path = resolve(root, args.font) if args.font else (
        root / "checkers-brawl/Assets/Art/Fonts/FusionPixel12-zh_hans.ttf")
    out_path = resolve(root, args.out)

    if args.size < 1:
        parser.error("--size 必须 ≥ 1")
    if args.stroke < 0 or args.inner_stroke < 0:
        parser.error("--stroke / --inner-stroke 不能为负")
    if args.shadow_offset < 0:
        parser.error("--shadow-offset 不能为负")
    if not font_path.is_file():
        print(f"错误: 找不到字体 {font_path}", file=sys.stderr)
        return 2

    material_shot = None
    material_patches = None
    if args.material_shot or args.material_patches:
        if not (args.material_shot and args.material_patches):
            parser.error("--material-shot 与 --material-patches 必须同时给")
        shot_path = resolve(root, args.material_shot)
        try:
            material_shot = Image.open(shot_path).convert("RGB")
        except OSError as exc:
            print(f"错误: 读不了材质出图 {shot_path}: {exc}", file=sys.stderr)
            return 2
        try:
            material_patches = parse_patches(args.material_patches)
        except argparse.ArgumentTypeError as exc:
            parser.error(str(exc))

    shadow_offset = 0 if args.no_shadow else args.shadow_offset
    try:
        image = render_title(
            args.text, font_path,
            args.fill_top, args.fill_bottom,
            args.outline, args.inner_outline,
            args.stroke, args.inner_stroke,
            args.fill_mode, args.band_split,
            shadow_offset, args.shadow_color,
            material_shot, material_patches, args.material_coin)
    except (OSError, ValueError) as exc:
        print(f"错误: 标题渲染失败: {exc}", file=sys.stderr)
        return 1

    if args.size == 1:
        save_with_block(image, out_path, 1, args.text)
        print(f"标题基准图已保存: {out_path} ({image.width}x{image.height}, 1x)")
        return 0

    # 旧调用（build.sh 传 --size 8）仍要拿到放大图；同时保一份 1× 供 compose 整数放大。
    preview = image.resize((image.width * args.size, image.height * args.size), Image.NEAREST)
    if out_path.stem.endswith("-1x"):
        # 输出名本身是基准图：基准写这里，放大预览挪到 <名>Nx.png。
        preview_path = out_path.with_name(
            f"{out_path.stem[:-3]}{args.size}x{out_path.suffix}")
        save_with_block(image, out_path, 1, args.text)
        print(f"标题基准图已保存: {out_path} ({image.width}x{image.height}, 1x)")
        save_with_block(preview, preview_path, args.size, args.text)
        print(f"标题预览图已保存: {preview_path} ({preview.width}x{preview.height}, {args.size}x)")
    else:
        save_with_block(preview, out_path, args.size, args.text)
        print(f"标题预览图已保存: {out_path} ({preview.width}x{preview.height}, {args.size}x)")
        sidecar = out_path.with_name(f"{out_path.stem}-1x{out_path.suffix}")
        save_with_block(image, sidecar, 1, args.text)
        print(f"标题基准图已保存: {sidecar} ({image.width}x{image.height}, 1x)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
