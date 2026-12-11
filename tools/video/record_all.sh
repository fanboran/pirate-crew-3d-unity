#!/usr/bin/env bash
# 正式关卡全量录制：遍历 LevelCatalog 的关卡号，逐条跑 record.sh。
# 场景范围以 LevelCatalog 为准；这里只维护镜头矩阵。
#
# 用法: bash tools/video/record_all.sh [镜头...]
#   默认镜头: orbit pan pan-hud close close-hud
#   已存在的 mp4 默认跳过；PC3D_VIDEO_FORCE=1 强制重录。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SHOTS=("$@")
if [ ${#SHOTS[@]} -eq 0 ]; then
  SHOTS=(orbit pan pan-hud close close-hud)
fi

# 关卡号来自 LevelCatalog；当前正式关卡资产是 1–4。新增关卡时改这里或传参。
LEVELS="${PC3D_VIDEO_LEVELS:-1 2 3 4}"

FAILED=()
for level in $LEVELS; do
  for shot in "${SHOTS[@]}"; do
    asset=""
    case "$level" in
      1) asset="cloud_walk" ;;
      2) asset="gem_map" ;;
      3) asset="mech_demo" ;;
      4) asset="mech_anim" ;;
      *) echo "⚠ 未知关卡号 $level，跳过"; continue ;;
    esac
    out="$ROOT/external/video/footage/raw/maps/${level}_${asset}/${shot}.mp4"
    if [ -s "$out" ] && [ "${PC3D_VIDEO_FORCE:-0}" != "1" ]; then
      echo "↷ 已存在，跳过：$out"
      continue
    fi
    echo "==> 录 $level $asset $shot"
    if ! bash "$ROOT/tools/video/record.sh" "$level" "$shot"; then
      FAILED+=("${level}_${asset}_${shot}")
    fi
  done
done

echo "== 全量录制结束 =="
if [ ${#FAILED[@]} -gt 0 ]; then
  printf '失败: %s\n' "${FAILED[@]}"
  exit 1
fi
echo "全部成功"
