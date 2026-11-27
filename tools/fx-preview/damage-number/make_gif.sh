#!/usr/bin/env bash
# 伤害跳字预览 GIF 一条龙：规则核采样 → 像素字体渲染 → ffmpeg 合成。
# 用法: tools/fx-preview/damage-number/make_gif.sh [输出.gif]
# 依赖: dotnet 8 SDK、python + Pillow、PATH 里的 ffmpeg（本机可用 F:\FormatFactory）。
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="${1:-$HERE/damage-number_preview.gif}"

cd "$HERE"
dotnet run -c Release
python render_frames.py
ffmpeg -y -v error -framerate 30 -i frames/f_%03d.png \
  -vf "scale=960:540:flags=neighbor,split[a][b];[a]palettegen=max_colors=255:stats_mode=full[p];[b][p]paletteuse=dither=none" \
  -loop 0 "$OUT"
echo "GIF -> $OUT"
