#!/usr/bin/env bash
# MotifLab Batch 1 无头抓帧 + GIF / 总览图合成管线（带图形设备，退出前校验 Shader error == 0）。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PROJ="$ROOT/checkers-brawl"
UNITY="${PC3D_UNITY:-F:/Unity/2022.3.62f1/Editor/Unity.exe}"
OUT_DIR="${PC3D_MOTIF_OUT:-$ROOT/temp/motif-lab-out}"
TEMP_DIR="${TEMP:-${TMP:-/tmp}}"
LOG="$TEMP_DIR/pc3d-motiflab-capture-$(date +%Y%m%d-%H%M%S).log"

LOCK="$PROJ/Temp/UnityLockfile"
if [ -f "$LOCK" ] && tasklist 2>/dev/null | grep -qi "Unity.exe"; then
  echo "❌ 拒绝执行：检测到 Unity.exe 正在运行，Temp/UnityLockfile 被占用。" >&2
  exit 3
fi

mkdir -p "$OUT_DIR" "$TEMP_DIR"

export PC3D_MOTIF_OUT="$(cygpath -w "$OUT_DIR" 2>/dev/null || (cd "$OUT_DIR" && pwd -W))"

echo "[motif-lab/capture] 启动无头 Unity（含图形设备）抓取 MotifLab..."
echo "[motif-lab/capture] 工程: $PROJ"
echo "[motif-lab/capture] 输出: $OUT_DIR"
echo "[motif-lab/capture] 日志: $LOG"

# 注意：抓帧必须带图形设备（不加 -nographics），不带 -quit（由 MotifLabCapture 自己退出）。
set +e
"$UNITY" -batchmode -projectPath "$PROJ" \
  -executeMethod CheckersBrawl.EditorTools.MotifLabCapture.BuildAndCaptureHeadless \
  -logFile "$LOG"
RC=$?
set -e

SHADER_ERRORS=$(grep -cE "Shader error|Compilation failed" "$LOG" 2>/dev/null || true)
echo "[motif-lab/capture] Unity 退出码: $RC | Shader errors: $SHADER_ERRORS"

if [ "$RC" -ne 0 ] || [ "$SHADER_ERRORS" -gt 0 ]; then
  echo "❌ 抓帧失败或存在 Shader 编译错误，摘录如下：" >&2
  grep -nE "error CS|Shader error|Compilation failed|MotifLabCapture|Exception" "$LOG" 2>/dev/null | head -30 >&2
  exit 1
fi

PYTHON_BIN="${PC3D_PYTHON:-python}"
MAKE_GIF="$ROOT/tools/scene-review/make_gif.py"

for dir in "$OUT_DIR"/*/; do
  [ -d "$dir" ] || continue
  id="$(basename "$dir")"
  if [ -d "$dir/motion" ] && [ -f "$dir/motion/frames.txt" ]; then
    echo "[motif-lab/capture] 合成 $id-motion.gif..."
    "$PYTHON_BIN" "$MAKE_GIF" "$dir/motion" "$OUT_DIR/${id}-motion.gif"
  fi
  if [ -d "$dir/orbit" ] && [ -f "$dir/orbit/frames.txt" ]; then
    echo "[motif-lab/capture] 合成 $id-orbit.gif..."
    "$PYTHON_BIN" "$MAKE_GIF" "$dir/orbit" "$OUT_DIR/${id}-orbit.gif"
  fi
done

# 拼出 Batch 1 (2×2) 与 Batch 2 (3×2) 总览图，方便横评全部母题的质感与氛围区分度。
OUT_DIR_WIN="$PC3D_MOTIF_OUT" "$PYTHON_BIN" - <<'PY'
import os
from PIL import Image, ImageDraw

out_dir = os.environ["OUT_DIR_WIN"]

def make_montage(ids, cols, start_idx, filename):
    tiles = []
    for mid in ids:
        p = os.path.join(out_dir, mid, "preview.png")
        if os.path.isfile(p):
            tiles.append((mid, Image.open(p).convert("RGB")))
    if not tiles:
        return
    tw, th = 960, 540
    rows = (len(tiles) + cols - 1) // cols
    canvas = Image.new("RGB", (tw * cols, th * rows), (12, 14, 22))
    draw = ImageDraw.Draw(canvas)
    for idx, (mid, im) in enumerate(tiles):
        r, c = divmod(idx, cols)
        resized = im.resize((tw, th), Image.NEAREST)
        x0, y0 = c * tw, r * th
        canvas.paste(resized, (x0, y0))
        draw.rectangle([x0 + 8, y0 + 8, x0 + 230, y0 + 34], fill=(10, 12, 18))
        draw.text((x0 + 16, y0 + 14), f"{start_idx + idx}. {mid}", fill=(240, 245, 255))
    out_path = os.path.join(out_dir, filename)
    canvas.save(out_path)
    print(f"[motif-lab/capture] 总览拼图: {out_path}")

make_montage(["cyber-grid", "gel-bio", "geothermal-ash", "stained-atrium"], 2, 1, "batch1-overview.png")
make_montage(["aurora-glacier", "autumn-torii", "origami-pop", "ink-shanshui", "neon-synthwave", "desert-sandsea"], 3, 5, "batch2-overview.png")
PY

echo "✅ MotifLab 抓帧与 GIF 合成全部完成 → $OUT_DIR"
