"""Steam 库封面 logo：把出图时抓的品红底金币字键成透明 PNG。

输入 temp/poster/shots/title-logo-src.png（PosterCapture 以 SolidColor 品红清屏、
只留 PosterTitle 渲的一张）。金币是暖金/棕，与品红（洋红）没有重叠，直接按键色抠。

输出 temp/poster/final/library-logo.png（裁到字边 + 8px 透明留白），
另出 library-logo-preview.png（深色棋盘格底，方便人眼确认透明边缘）。

用法：python tools/poster/logo.py [--root 仓库根] [--shots 出图目录] [--out 成片目录]
"""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image


def resolve(root: Path, value: str) -> Path:
    path = Path(value)
    return path if path.is_absolute() else root / path


def is_magenta(pixel: tuple[int, int, int]) -> bool:
    r, g, b = pixel[:3]
    # 纯品红 255,0,255；金币边缘抗锯齿混出品红时 g 也不高，阈值放宽到 120。
    return r > 150 and b > 150 and g < 120


def key_out(source: Image.Image) -> Image.Image:
    source = source.convert("RGB")
    alpha = Image.new("L", source.size, 255)
    src = source.load()
    dst = alpha.load()
    width, height = source.size
    for y in range(height):
        for x in range(width):
            if is_magenta(src[x, y]):
                dst[x, y] = 0
    out = source.convert("RGBA")
    out.putalpha(alpha)
    return out


def main() -> int:
    parser = argparse.ArgumentParser(description="品红底金币字 → 透明 logo")
    parser.add_argument("--root", default=".")
    parser.add_argument("--shots", default="temp/poster/shots")
    parser.add_argument("--out", default="temp/poster/final")
    parser.add_argument("--pad", type=int, default=8, help="裁切后透明留白像素")
    args = parser.parse_args()

    root = Path(args.root).resolve()
    shots = resolve(root, args.shots)
    out_dir = resolve(root, args.out)
    source_path = shots / "title-logo-src.png"
    if not source_path.is_file():
        print(f"错误: 找不到 {source_path}（先跑 build.sh 出图）")
        return 2

    logo = key_out(Image.open(source_path))
    box = logo.getbbox()
    if box is None:
        print("错误: 键色后没有剩下任何像素，检查品红底/键色阈值")
        return 2
    logo = logo.crop(box)
    padded = Image.new("RGBA", (logo.width + args.pad * 2, logo.height + args.pad * 2), (0, 0, 0, 0))
    padded.alpha_composite(logo, (args.pad, args.pad))

    out_dir.mkdir(parents=True, exist_ok=True)
    logo_path = out_dir / "library-logo.png"
    padded.save(logo_path)
    print(f"  library-logo: {padded.width}x{padded.height} → {logo_path}")

    # 棋盘格预览（深色底，透明区一眼可辨）。
    cell = 16
    preview = Image.new("RGB", padded.size, (24, 24, 28))
    px = preview.load()
    for y in range(preview.height):
        for x in range(preview.width):
            if ((x // cell) + (y // cell)) % 2 == 0:
                px[x, y] = (46, 46, 52)
    preview = Image.alpha_composite(preview.convert("RGBA"), padded).convert("RGB")
    preview_path = out_dir / "library-logo-preview.png"
    preview.save(preview_path)
    print(f"  library-logo 预览: {preview_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
