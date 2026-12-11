#!/usr/bin/env bash
# 全场景展示片：LevelCatalog 的 4 张正式关卡 + 7 个已完工母题，各一镜。
# 水墨丹青意境尚未完工，暂不进片。
# 相机走缓动运镜（慢），世界动画保持 1×（不拉长仿真时间）；录制端 PNG 无损，
# 最后由 x264 一次编码成 82 秒长片。
#
# 用法: bash tools/video/record_showcase.sh
#   PC3D_SHOWCASE_CRF  成片 CRF（默认 10；越低越清晰）
#   PC3D_VIDEO_KEEP_FRAMES=1  保留中间 PNG 帧目录（默认拼完删除）
#
# 输出: external/video/footage/raw/_cuts/showcase_long.mp4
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
CRF="${PC3D_SHOWCASE_CRF:-10}"
KEEP_FRAMES="${PC3D_VIDEO_KEEP_FRAMES:-0}"

export PC3D_VIDEO_PNG=1
export PC3D_VIDEO_KEEP_FRAMES=1
export PC3D_VIDEO_CRF=12

# ---- 正式关卡 --------------------------------------------------------------
echo "== [关卡 1/4] 云端漫步 =="
PC3D_CINE_YAW="-14,4" PC3D_CINE_FOCUS="0,0,2,0" PC3D_CINE_HOLD=0.15 \
bash "$ROOT/tools/video/record.sh" 1 cine 6

echo "== [关卡 2/4] 巨宝石金币岛 =="
# 对准北侧营地平台中心：平台台面 y≈9，平面中心 = 内容摆位点 (31.18, 29.14)，
# 不取竞技场中心（那是平台下方的金币地面，会把平台顶到画面上缘）。
# 机位后移 120 m，正交画面不变，只把前景巨宝石推离近裁剪面。
PC3D_CINE_DISTANCE=120 \
PC3D_CAPTURE_CENTER_XZ=31.18,29.14 PC3D_CAPTURE_FOCUS_Y=9 \
PC3D_CINE_YAW="-4,4" PC3D_CINE_FOCUS="0,0,0,0" PC3D_CINE_HOLD=0.15 \
bash "$ROOT/tools/video/record.sh" 2 cine 8

echo "== [关卡 3/4] 机械标准件示范 =="
PC3D_CINE_WIDE=1 PC3D_CINE_YAW="12,-8" PC3D_CINE_FOCUS="0,0,-1,0.6" \
PC3D_CINE_HOLD=0.15 bash "$ROOT/tools/video/record.sh" 3 cine 8

echo "== [关卡 4/4] 机械机关展示场 =="
PC3D_CINE_WIDE=1 PC3D_CINE_YAW="-10,8" PC3D_CINE_FOCUS="1,0,0,-0.8" \
PC3D_CINE_HOLD=0.15 bash "$ROOT/tools/video/record.sh" 4 cine 8

# ---- 母题：已完工 7 条，分两批保持 6 / 8 秒节奏 -----------------------------
# 不传 PC3D_MOTIF_CINE_SIM_SECONDS：默认按帧数/帧率走 1× 仿真，弹性体不慢放。
echo "== 母题 2 条（6 秒）=="
PC3D_MOTIF_CINE=1 \
PC3D_MOTIF_IDS="autumn-torii,aurora-glacier" \
PC3D_MOTIF_CINE_YAW="autumn-torii=-24,6;aurora-glacier=12,-10" \
PC3D_MOTIF_CINE_FOCUS="autumn-torii=0,0,0.2,-0.15;aurora-glacier=0,0,0.3,0.1" \
PC3D_MOTIF_CINE_FRAMES=180 \
PC3D_MOTIF_CINE_HOLD=0.15 \
bash "$ROOT/tools/video/record_motif.sh"

echo "== 母题 5 条（8 秒）=="
PC3D_MOTIF_CINE=1 \
PC3D_MOTIF_IDS="cyber-grid,desert-sandsea,gel-bio,geothermal-ash,stained-atrium" \
PC3D_MOTIF_CINE_YAW="cyber-grid=-18,6;desert-sandsea=8,-12;gel-bio=-14,10;geothermal-ash=-16,14;stained-atrium=-20,6" \
PC3D_MOTIF_CINE_FOCUS="cyber-grid=0,0,0.3,0.15;desert-sandsea=-0.4,0,0.4,0.2;gel-bio=0,0,-0.2,0.15;geothermal-ash=0,0,0.3,-0.2;stained-atrium=0,0,-0.3,0.2" \
PC3D_MOTIF_CINE_FRAMES=240 \
PC3D_MOTIF_CINE_HOLD=0.15 \
bash "$ROOT/tools/video/record_motif.sh"

# ---- 长片：11 个场景按创始人给定的发布顺序 ---------------------------------
# 云端（封面）→ 赛博 → 熔岩 → 冰川 → 樱庭 → 沙海 → 宝石 → 机械机关 →
# 机械标准件 → 凝胶 → 彩窗。全部从本次 PNG 帧一次编码。
echo "== 拼装全场景长片 =="
mkdir -p "$RAW/_cuts"
SHOWCASE="$RAW/_cuts/showcase_long.mp4"
"$PYTHON_BIN" -P "$ROOT/tools/video/encode.py" "$SHOWCASE" \
  "$RAW/maps/1_cloud_walk/cine.mp4.frames" \
  "$RAW/motif-lab/cyber-grid/cine.mp4.frames" \
  "$RAW/motif-lab/geothermal-ash/cine.mp4.frames" \
  "$RAW/motif-lab/aurora-glacier/cine.mp4" \
  "$RAW/motif-lab/autumn-torii/cine.mp4" \
  "$RAW/motif-lab/desert-sandsea/cine.mp4.frames" \
  "$RAW/maps/2_gem_map/cine.mp4.frames" \
  "$RAW/maps/4_mech_anim/cine.mp4.frames" \
  "$RAW/maps/3_mech_demo/cine.mp4.frames" \
  "$RAW/motif-lab/gel-bio/cine.mp4.frames" \
  "$RAW/motif-lab/stained-atrium/cine.mp4.frames" \
  --fps 30 --crf "$CRF" --preset slow

"$PYTHON_BIN" -P "$ROOT/tools/video/verify.py" "$SHOWCASE" \
  --expected-frames 2460 --fps 30 \
  --preview "$RAW/_cuts/showcase_long_preview.jpg"

if [ "$KEEP_FRAMES" != "1" ]; then
  rm -rf "$RAW/maps/1_cloud_walk/cine.mp4.frames" \
         "$RAW/maps/2_gem_map/cine.mp4.frames" \
         "$RAW/maps/3_mech_demo/cine.mp4.frames" \
         "$RAW/maps/4_mech_anim/cine.mp4.frames" \
         "$RAW/motif-lab/autumn-torii/cine.mp4.frames" \
         "$RAW/motif-lab/aurora-glacier/cine.mp4.frames" \
         "$RAW/motif-lab/cyber-grid/cine.mp4.frames" \
         "$RAW/motif-lab/desert-sandsea/cine.mp4.frames" \
         "$RAW/motif-lab/gel-bio/cine.mp4.frames" \
         "$RAW/motif-lab/geothermal-ash/cine.mp4.frames" \
         "$RAW/motif-lab/stained-atrium/cine.mp4.frames"
fi

echo "== 展示片完成 =="
