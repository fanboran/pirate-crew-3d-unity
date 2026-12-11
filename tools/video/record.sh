#!/usr/bin/env bash
# 视频录制（MP4）——带图形 Unity 跑 BattleHudScreenshot 的视频分支。
# 与 capture.sh 的区别：不写 PNG，直接 H.264 MP4；复用同一套关卡/取景/像素画布。
#
# 用法:
#   bash tools/video/record.sh <关卡号> <镜头> [秒数]
#   镜头: orbit | pan | pan-hud | close | close-hud | cine
#   默认秒数: orbit 10，cine 6，其余 8；默认 30fps（PC3D_VIDEO_FPS 可覆盖）。
#   cine 镜头读 PC3D_CINE_YAW（起,止）、PC3D_CINE_FOCUS（dx0,dz0,dx1,dz1，相对场地中心）、
#   PC3D_CINE_HOLD、PC3D_CINE_EASE；PC3D_CAPTURE_SLOWMO 对整条素材生效（1–4）。
#   PC3D_VIDEO_PNG=1 走无损 PNG 序列 + 外部 x264（CRF 由 PC3D_VIDEO_CRF 控制，默认 12）；
#   PC3D_VIDEO_KEEP_FRAMES=1 编码后保留帧目录，供一次编码拼接样片。
#
# 输出:
#   external/video/footage/raw/maps/<号>_<asset>/<镜头>.mp4
#   同目录 <镜头>_preview.jpg（verify.py 抽 4 帧拼图）
#
# 退出码: 0 = 成功且 0 条 Shader error；1 = Unity 失败/无产物；
#         2 = 用法错误；3 = Library 被占；4 = Shader error；5 = 视频校验失败。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PROJ="${PC3D_PROJ:-$ROOT/checkers-brawl}"
UNITY="${PC3D_UNITY:-F:/Unity/2022.3.62f1/Editor/Unity.exe}"
if [ -n "${PC3D_PYTHON:-}" ]; then
  PYTHON_BIN="$PC3D_PYTHON"
elif [ -x "C:/Users/fanbo/AppData/Local/Programs/Python/Python312/python.exe" ]; then
  PYTHON_BIN="C:/Users/fanbo/AppData/Local/Programs/Python/Python312/python.exe"
else
  PYTHON_BIN="python"
fi
OUT_ROOT="${PC3D_VIDEO_ROOT:-$ROOT/external/video/footage/raw/maps}"
FPS="${PC3D_VIDEO_FPS:-30}"
TEMP_DIR="${TEMP:-${TMP:-/tmp}}"

usage() {
  cat <<'EOF'
用法: bash tools/video/record.sh <关卡号> <镜头> [秒数]
  关卡号: 1 cloud_walk / 2 gem_map / 3 mech_demo / 4 mech_anim
  镜头:   orbit | pan | pan-hud | close | close-hud | cine | cine-close
  默认秒数: orbit 10，cine 6，cine-close 5，其余 8；默认 30fps
  cine 参数: PC3D_CINE_YAW / PC3D_CINE_FOCUS / PC3D_CINE_HOLD / PC3D_CINE_EASE
  PC3D_CINE_WIDE=1 用环拍加宽 RT 收全图（正式关卡展示用，像素 1:1）
  PC3D_CINE_DISTANCE=120 机位沿视线后移；正交画面不变，只解决前景大件近裁剪切面
  慢动作: PC3D_CAPTURE_SLOWMO=2 表示半速（输出帧率不变）
EOF
}

err() { echo "❌ $*" >&2; exit 2; }

[ $# -ge 2 ] || { usage; exit 2; }
LEVEL="$1"
SHOT="$2"
DURATION_ARG="${3:-}"

case "$LEVEL" in
  1) ASSET="cloud_walk" ;;
  2) ASSET="gem_map" ;;
  3) ASSET="mech_demo" ;;
  4) ASSET="mech_anim" ;;
  *) err "关卡号必须是 1–4：$LEVEL" ;;
esac

HUD=0
DEFAULT_SECONDS=8
EXTRA=()
case "$SHOT" in
  orbit)
    DEFAULT_SECONDS=10
    EXTRA=("PC3D_CAPTURE_ORBIT=1")
    ;;
  pan)
    EXTRA=("PC3D_CAPTURE_PAN=0.02")
    ;;
  pan-hud)
    HUD=1
    EXTRA=("PC3D_CAPTURE_PAN=0.02")
    ;;
  close)
    EXTRA=("PC3D_CAPTURE_ZOOM=3" "PC3D_CAPTURE_CENTER=1" "PC3D_CAPTURE_PAN=0.01")
    ;;
  close-hud)
    HUD=1
    EXTRA=("PC3D_CAPTURE_ZOOM=3" "PC3D_CAPTURE_CENTER=1" "PC3D_CAPTURE_PAN=0.01")
    ;;
  cine)
    DEFAULT_SECONDS=6
    EXTRA=("PC3D_CAPTURE_CINE=1")
    if [ -n "${PC3D_CINE_YAW:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_YAW=$PC3D_CINE_YAW"); fi
    if [ -n "${PC3D_CINE_FOCUS:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_FOCUS=$PC3D_CINE_FOCUS"); fi
    if [ -n "${PC3D_CINE_HOLD:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_HOLD=$PC3D_CINE_HOLD"); fi
    if [ -n "${PC3D_CINE_EASE:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_EASE=$PC3D_CINE_EASE"); fi
    if [ -n "${PC3D_CINE_WIDE:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_WIDE=$PC3D_CINE_WIDE"); fi
    if [ -n "${PC3D_CINE_DISTANCE:-}" ]; then EXTRA+=("PC3D_CAPTURE_DISTANCE=$PC3D_CINE_DISTANCE"); fi
    ;;
  cine-close)
    DEFAULT_SECONDS=5
    EXTRA=("PC3D_CAPTURE_CINE=1" "PC3D_CAPTURE_ZOOM=2")
    if [ -n "${PC3D_CINE_YAW:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_YAW=$PC3D_CINE_YAW"); fi
    if [ -n "${PC3D_CINE_FOCUS:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_FOCUS=$PC3D_CINE_FOCUS"); fi
    if [ -n "${PC3D_CINE_HOLD:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_HOLD=$PC3D_CINE_HOLD"); fi
    if [ -n "${PC3D_CINE_EASE:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_EASE=$PC3D_CINE_EASE"); fi
    if [ -n "${PC3D_CINE_WIDE:-}" ]; then EXTRA+=("PC3D_CAPTURE_CINE_WIDE=$PC3D_CINE_WIDE"); fi
    if [ -n "${PC3D_CINE_DISTANCE:-}" ]; then EXTRA+=("PC3D_CAPTURE_DISTANCE=$PC3D_CINE_DISTANCE"); fi
    ;;
  *)
    err "未知镜头：$SHOT（orbit | pan | pan-hud | close | close-hud | cine | cine-close）"
    ;;
esac

DURATION="${DURATION_ARG:-$DEFAULT_SECONDS}"
case "$DURATION" in
  ''|*[!0-9]*) err "秒数必须是正整数：$DURATION" ;;
esac
[ "$DURATION" -gt 0 ] || err "秒数必须大于 0"

FRAMES=$((DURATION * FPS))
OUT="$OUT_ROOT/${LEVEL}_${ASSET}"
VIDEO="$OUT/${SHOT}.mp4"
mkdir -p "$OUT"
rm -f "$VIDEO"
if [ "${PC3D_VIDEO_PNG:-0}" = "1" ]; then
  rm -rf "$VIDEO.frames"
fi

if [ ! -d "$PROJ/Assets" ]; then
  err "找不到 Unity 工程：$PROJ"
fi

LOCK="$PROJ/Temp/UnityLockfile"
if [ -f "$LOCK" ] && tasklist 2>/dev/null | grep -qi "Unity.exe"; then
  echo "❌ 拒绝执行：检测到 Unity.exe 正在运行，Temp/UnityLockfile 被占用。" >&2
  exit 3
fi

export PC3D_CAPTURE_VIDEO=1
export PC3D_CAPTURE_VIDEO_PATH="$VIDEO"
export PC3D_CAPTURE_VIDEO_HUD="$HUD"
if [ "${PC3D_VIDEO_PNG:-0}" = "1" ]; then
  export PC3D_CAPTURE_VIDEO_PNG=1
fi
export PC3D_CAPTURE_DIR="$OUT/.capture-$SHOT"
export PC3D_CAPTURE_VARIANT_LABEL="$SHOT"
export PC3D_CAPTURE_LEVEL="$LEVEL"
export PC3D_CAPTURE_FRAMES="$FRAMES"
export PC3D_CAPTURE_FPS="$FPS"
for kv in "${EXTRA[@]}"; do
  export "$kv"
done

LOG="$TEMP_DIR/pc3d-video-${LEVEL}-${SHOT}.log"
echo "== 视频录制 =="
echo "地图: $LEVEL $ASSET  镜头: $SHOT  ${DURATION}s @ ${FPS}fps（$FRAMES 帧）"
echo "输出: $VIDEO"
echo "日志: $LOG"

cd "$ROOT"
set +e
"$UNITY" -batchmode -projectPath "$PROJ" \
  -executeMethod CheckersBrawl.EditorTools.BattleHudScreenshot.CaptureHeadless \
  -logFile "$LOG"
RC=$?
set -e

SHADER_ERRORS="$(grep -c 'Shader error' "$LOG" 2>/dev/null || true)"
echo "Unity 退出码: $RC | Shader errors: $SHADER_ERRORS"

if [ "$RC" -ne 0 ] || [ "$SHADER_ERRORS" -gt 0 ]; then
  echo "-- 异常摘要（前 20 条）--" >&2
  grep -nE "error CS|Shader error|Exception|Failed|视频|MediaEncoder|Aborting" "$LOG" 2>/dev/null | head -20 >&2
  exit 4
fi

if [ "${PC3D_VIDEO_PNG:-0}" = "1" ]; then
  if [ ! -d "$VIDEO.frames" ]; then
    echo "❌ 没有 PNG 帧目录：$VIDEO.frames" >&2
    exit 4
  fi
  echo "== 外部编码（x264）=="
  "$PYTHON_BIN" -P "$ROOT/tools/video/encode.py" "$VIDEO" "$VIDEO.frames" \
    --fps "$FPS" --crf "${PC3D_VIDEO_CRF:-12}" --preset "${PC3D_VIDEO_PRESET:-slow}"
fi

if [ ! -s "$VIDEO" ]; then
  echo "-- 异常摘要（前 20 条）--" >&2
  grep -nE "error CS|Shader error|Exception|Failed|视频|MediaEncoder|Aborting" "$LOG" 2>/dev/null | head -20 >&2
  exit 4
fi

echo "== 视频校验 =="
"$PYTHON_BIN" -P "$ROOT/tools/video/verify.py" "$VIDEO" \
  --expected-frames "$FRAMES" --fps "$FPS" --preview "$OUT/${SHOT}_preview.jpg"
echo "✅ $VIDEO"

if [ "${PC3D_VIDEO_PNG:-0}" = "1" ] && [ "${PC3D_VIDEO_KEEP_FRAMES:-0}" != "1" ]; then
  rm -rf "$VIDEO.frames"
fi
