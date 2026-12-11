#!/usr/bin/env bash
# MotifLab 全量录制：遍历 MotifLabCatalog.Entries，每个母题录 motion + orbit。
# 场景范围以 MotifLabCatalog.Entries 为准；可用 PC3D_MOTIF_IDS 只录指定条目。
#
# 用法: bash tools/video/record_motif.sh
#   PC3D_MOTIF_IDS=cyber-grid,autumn-torii  只录这几条
#   PC3D_MOTIF_MOTION_FRAMES=480            默认 480（8s @60）
#   PC3D_MOTIF_ORBIT_FRAMES=600             默认 600（10s @60）
#   PC3D_MOTIF_CINE=1                       只录宣传镜头 cine.mp4（帧数/参数见脚本头注释）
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
OUT_ROOT="${PC3D_VIDEO_ROOT:-$ROOT/external/video/footage/raw/motif-lab}"
FPS="${PC3D_VIDEO_FPS:-60}"
MOTION_FRAMES="${PC3D_MOTIF_MOTION_FRAMES:-480}"
ORBIT_FRAMES="${PC3D_MOTIF_ORBIT_FRAMES:-600}"
TEMP_DIR="${TEMP:-${TMP:-/tmp}}"

if [ ! -d "$PROJ/Assets" ]; then
  echo "❌ 找不到 Unity 工程：$PROJ" >&2
  exit 2
fi

LOCK="$PROJ/Temp/UnityLockfile"
if [ -f "$LOCK" ] && tasklist 2>/dev/null | grep -qi "Unity.exe"; then
  echo "❌ 拒绝执行：检测到 Unity.exe 正在运行，Temp/UnityLockfile 被占用。" >&2
  exit 3
fi

mkdir -p "$OUT_ROOT"
if [ "${PC3D_VIDEO_PNG:-0}" = "1" ] && [ "${PC3D_MOTIF_CINE:-0}" = "1" ]; then
  # 只清本次点名的条目：分两批录 6 秒/8 秒时，不能把上一批的帧目录一起删掉。
  if [ -n "${PC3D_MOTIF_IDS:-}" ]; then
    for id in $(echo "${PC3D_MOTIF_IDS}" | tr ',;' '  '); do
      [ -n "$id" ] || continue
      rm -rf "$OUT_ROOT/$id/cine.mp4.frames"
    done
  else
    rm -rf "$OUT_ROOT"/*/cine.mp4.frames
  fi
fi
export PC3D_MOTIF_VIDEO=1
export PC3D_MOTIF_FPS="$FPS"
export PC3D_MOTIF_MOTION_FRAMES="$MOTION_FRAMES"
export PC3D_MOTIF_ORBIT_FRAMES="$ORBIT_FRAMES"
export PC3D_MOTIF_SHOTS="${PC3D_MOTIF_SHOTS:-both}"
export PC3D_MOTIF_OUT="$OUT_ROOT"
if [ "${PC3D_VIDEO_PNG:-0}" = "1" ]; then
  export PC3D_MOTIF_VIDEO_PNG=1
fi

LOG="$TEMP_DIR/pc3d-video-motif.log"
echo "== MotifLab 全量录制 =="
echo "输出: $OUT_ROOT"
echo "日志: $LOG"

cd "$ROOT"
set +e
"$UNITY" -batchmode -projectPath "$PROJ" \
  -executeMethod CheckersBrawl.EditorTools.MotifLabCapture.BuildAndCaptureHeadless \
  -logFile "$LOG"
RC=$?
set -e

SHADER_ERRORS="$(grep -cE 'Shader error|Compilation failed' "$LOG" 2>/dev/null || true)"
echo "Unity 退出码: $RC | Shader errors: $SHADER_ERRORS"
if [ "$RC" -ne 0 ] || [ "$SHADER_ERRORS" -gt 0 ]; then
  echo "-- 异常摘要（前 30 条）--" >&2
  grep -nE "error CS|Shader error|Compilation failed|Exception|MotifLabCapture|MediaEncoder|Aborting" "$LOG" 2>/dev/null | head -30 >&2
  exit 4
fi

if [ "${PC3D_VIDEO_PNG:-0}" = "1" ] && [ "${PC3D_MOTIF_CINE:-0}" = "1" ]; then
  echo "== 外部编码（x264）=="
  for dir in "$OUT_ROOT"/*/cine.mp4.frames; do
    [ -d "$dir" ] || continue
    out="${dir%.frames}"
    "$PYTHON_BIN" -P "$ROOT/tools/video/encode.py" "$out" "$dir" \
      --fps "$FPS" --crf "${PC3D_VIDEO_CRF:-12}" --preset "${PC3D_VIDEO_PRESET:-slow}"
    if [ "${PC3D_VIDEO_KEEP_FRAMES:-0}" != "1" ]; then
      rm -rf "$dir"
    fi
  done
fi

FAILED=()
verify_cine() {
  local cine="$1"
  echo "== 校验 $cine"
  if ! "$PYTHON_BIN" -P "$ROOT/tools/video/verify.py" "$cine" \
      --expected-frames "$CINE_FRAMES" --fps "$FPS" \
      --preview "${cine%.mp4}_preview.jpg"; then
    FAILED+=("$cine")
  fi
}

if [ "${PC3D_MOTIF_CINE:-0}" = "1" ]; then
  CINE_FRAMES="${PC3D_MOTIF_CINE_FRAMES:-360}"
  if [ -n "${PC3D_MOTIF_IDS:-}" ]; then
    # 只校验本次点名的条目：同目录里可能还有别的时长（如旧的 6 秒素材）。
    for id in $(echo "${PC3D_MOTIF_IDS}" | tr ',;' '  '); do
      [ -n "$id" ] || continue
      [ -f "$OUT_ROOT/$id/cine.mp4" ] || continue
      verify_cine "$OUT_ROOT/$id/cine.mp4"
    done
  else
    for cine in "$OUT_ROOT"/*/cine.mp4; do
      [ -f "$cine" ] || continue
      verify_cine "$cine"
    done
  fi
else
  for motion in "$OUT_ROOT"/*/motion.mp4; do
    [ -f "$motion" ] || continue
    echo "== 校验 $motion"
    if ! "$PYTHON_BIN" -P "$ROOT/tools/video/verify.py" "$motion" \
        --expected-frames "$MOTION_FRAMES" --fps "$FPS" \
        --preview "${motion%.mp4}_preview.jpg"; then
      FAILED+=("$motion")
    fi
  done
  for orbit in "$OUT_ROOT"/*/orbit.mp4; do
    [ -f "$orbit" ] || continue
    echo "== 校验 $orbit"
    if ! "$PYTHON_BIN" -P "$ROOT/tools/video/verify.py" "$orbit" \
        --expected-frames "$ORBIT_FRAMES" --fps "$FPS" \
        --preview "${orbit%.mp4}_preview.jpg"; then
      FAILED+=("$orbit")
    fi
  done
fi

echo "== MotifLab 录制结束 =="
if [ ${#FAILED[@]} -gt 0 ]; then
  printf '校验失败: %s\n' "${FAILED[@]}"
  exit 5
fi
echo "全部成功"
