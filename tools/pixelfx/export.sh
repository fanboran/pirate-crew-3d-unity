#!/usr/bin/env bash
# pixelfx 精灵表导出 → Unity 像素资源目录（管线唯一入口）。
# 用法: tools/pixelfx/export.sh <pixelfx 检出目录> [effect-id ...]
#   effect-id 形如 ice/frost-nova（缺省导出战斗用三件套）。
set -euo pipefail

REPO="${1:?用法: tools/pixelfx/export.sh <pixelfx-repo> [effect-id ...]}"
shift || true
if [ "$#" -eq 0 ]; then
  set -- ice/frost-nova impacts/hit-spark explosions/small-explosion
fi

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
DEST="$ROOT/checkers-brawl/Assets/Art/Textures/Pixel/Fx/Resources/PixelFx"

if [ ! -f "$REPO/tools/render.mjs" ]; then
  echo "找不到 $REPO/tools/render.mjs —— 先 git clone --depth 1 https://github.com/patch-gg/pixelfx.git external/pixelfx" >&2
  exit 1
fi

for effect in "$@"; do
  category="${effect%%/*}"
  name="${effect##*/}"
  echo "== render $effect"
  node "$REPO/tools/render.mjs" "$effect" --sheet
  src="$REPO/records/$category/$name"
  mkdir -p "$DEST/$category"
  cp "$src/$name.png" "$DEST/$category/$name.png"
  cp "$src/$name.json" "$DEST/$category/$name.json"
  echo "   -> $DEST/$category/$name.{png,json}"
done

echo "完成。Unity 重新导入后由 PixelFxLayer 按 Resources 路径播放。"
