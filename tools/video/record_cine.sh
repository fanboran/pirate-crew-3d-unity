#!/usr/bin/env bash
# 宣传镜头样片：一图一镜，全部是缓动运镜 + 慢动作，不是等速环绕。
# 镜头列表是创作选择；场景范围仍以 LevelCatalog / MotifLabCatalog 为准。
#
# 录制端写无损 PNG 序列，再由 x264 CRF 编码——Unity MediaEncoder 的三档码率会把
# 2× 像素边缘和有序抖动磨平，不能作为母版。
#
# 用法: bash tools/video/record_cine.sh
#   固定文件名 cine.mp4，每次直接覆盖（样片素材重录）。
#   PC3D_VIDEO_CRF 控制画质（默认 12，越小越清晰、文件越大）。
#
# 输出:
#   external/video/footage/raw/maps/1_cloud_walk/cine.mp4
#   external/video/footage/raw/motif-lab/{autumn-torii,aurora-glacier}/cine.mp4
#   external/video/footage/raw/_cuts/sample_01.mp4（三条原始 PNG 一次编码拼接）
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
if [ -n "${PC3D_PYTHON:-}" ]; then
  PYTHON_BIN="$PC3D_PYTHON"
elif [ -x "C:/Users/fanbo/AppData/Local/Programs/Python/Python312/python.exe" ]; then
  PYTHON_BIN="C:/Users/fanbo/AppData/Local/Programs/Python/Python312/python.exe"
else
  PYTHON_BIN="python"
fi

RAW="$ROOT/external/video/footage/raw"
MAP_FRAMES="$RAW/maps/1_cloud_walk/cine.mp4.frames"
AUTUMN_FRAMES="$RAW/motif-lab/autumn-torii/cine.mp4.frames"
AURORA_FRAMES="$RAW/motif-lab/aurora-glacier/cine.mp4.frames"

KEEP_FRAMES="${PC3D_VIDEO_KEEP_FRAMES:-0}"
export PC3D_VIDEO_PNG=1
export PC3D_VIDEO_KEEP_FRAMES=1
export PC3D_VIDEO_CRF="${PC3D_VIDEO_CRF:-12}"

# ---- 正式地图：云端漫步 ----------------------------------------------------
# −14°→+4° 慢弧，焦点同时横移 2 m：画面在转，构图也在换，不是原地自转。
echo "== [1/3] 云端漫步 · 缓动弧 + 横移 =="
PC3D_CAPTURE_SLOWMO="${PC3D_CAPTURE_SLOWMO:-1.5}" \
PC3D_CINE_YAW="-14,4" \
PC3D_CINE_FOCUS="0,0,2,0" \
PC3D_CINE_HOLD="0.15" \
bash "$ROOT/tools/video/record.sh" 1 cine 6

# ---- 母题：暮秋樱庭 + 极光冰川 ---------------------------------------------
# 一镜一个运动方向：樱庭由左后向右前绕，冰川反向。仿真时间各拉长到 1.2 s。
echo "== [2/3] 母题 · 暮秋樱庭 =="
echo "== [3/3] 母题 · 极光冰川 =="
PC3D_MOTIF_CINE=1 \
PC3D_MOTIF_IDS="autumn-torii,aurora-glacier" \
PC3D_MOTIF_CINE_YAW="autumn-torii=-24,6;aurora-glacier=12,-10" \
PC3D_MOTIF_CINE_FOCUS="autumn-torii=0,0,0.2,-0.15;aurora-glacier=0,0,0.3,0.1" \
PC3D_MOTIF_CINE_FRAMES=360 \
PC3D_MOTIF_CINE_SIM_SECONDS=1.2 \
PC3D_MOTIF_CINE_HOLD=0.15 \
bash "$ROOT/tools/video/record_motif.sh"

# ---- 样片：直接从三份原始 PNG 一次编码，避免二次压缩 ------------------------
mkdir -p "$RAW/_cuts"
SAMPLE="$RAW/_cuts/sample_01.mp4"
echo "== 拼接样片 =="
"$PYTHON_BIN" -P "$ROOT/tools/video/encode.py" "$SAMPLE" \
  "$MAP_FRAMES" "$AUTUMN_FRAMES" "$AURORA_FRAMES" \
  --fps 60 --crf "${PC3D_VIDEO_CRF}" --preset slow
"$PYTHON_BIN" -P "$ROOT/tools/video/verify.py" "$SAMPLE" \
  --expected-frames 1080 --fps 60 \
  --preview "$RAW/_cuts/sample_01_preview.jpg"

if [ "$KEEP_FRAMES" != "1" ]; then
  rm -rf "$MAP_FRAMES" "$AUTUMN_FRAMES" "$AURORA_FRAMES"
fi

echo "== 样片素材完成 =="
