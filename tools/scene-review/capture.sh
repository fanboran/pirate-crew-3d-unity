#!/usr/bin/env bash
# 场景出图（抓帧）—— 无头 Unity **带图形设备**跑 BattleHudScreenshot.CaptureHeadless。
#
# 口径：出图恒按默认显示倍数 2×（960×540 艺术画布 / 可见 15 米 / 每艺术像素 1/36 米），
# 不读玩家在设置里选的像素比例。
# 放大 = 管线内采样 2× 画面中央区域再放大（与游戏滚轮同一套），不重新渲染、不改相机。
#
# 用法:
#   bash tools/scene-review/capture.sh
#       基准图（唯一默认）：第 1 关 / 2× / 可见 15 米 / 只出 1 张
#       → temp/scene-review/canonical/battle.png
#       （构图锚 = 当前回合行动单位，复现旧「回合开始 pan」取景，便于和历史基准比世界区域）
#
#   bash tools/scene-review/capture.sh <名字> [KEY=VALUE ...]
#       变体图（名字必给）：产物 → temp/scene-review/<名字>~<参数名按字典序用~连接>/
#       文件名 battle-hud-N.png；口径戳写参数 / z / 裁切区 / 块 2z。
#
#   放大（连续倍数 1–4；管线内缩放，与游戏同一套；世界仍按 2× 渲染）:
#       PC3D_CAPTURE_ZOOM=4            显式倍数
#       PC3D_CAPTURE_VISIBLE=10        可见米数（3.75–15；z = 15 ÷ 米）
#       PC3D_CAPTURE_ORTHO=5           正交半高（1.875–7.5；等价可见 10 米）
#   ｜ 放大图只有世界画面，不叠 HUD。ZOOM 与 VISIBLE 同时给以 ZOOM 为准。
#
#   平移焦点（不改变可见范围）:
#       PC3D_CAPTURE_CENTER=1 PC3D_CAPTURE_CENTER_XZ=x,z [PC3D_CAPTURE_FOCUS_Y=y]
#
#   序列（世界层，960×540 艺术画布）:
#       PC3D_CAPTURE_JUMP=1 PC3D_CAPTURE_FRAMES=24 PC3D_CAPTURE_FPS=25 PC3D_CAPTURE_ZOOM=3  # 行动单位跳跃
#       PC3D_CAPTURE_FRAMES=72
#   连续放大缩小动画（只在序列模式有效；前半 1→峰值、后半峰值→1）:
#       PC3D_CAPTURE_FRAMES=60 PC3D_CAPTURE_ZOOM_ANIM=4
#       → frame_NNNN.png + <名字>.gif（20 fps；超过 15 MB 自动减帧）
#   绕场地中心转一圈（只在序列模式有效；焦点自动取场地中心；每帧 yaw = i×360/N）:
#       PC3D_CAPTURE_FRAMES=120 PC3D_CAPTURE_ORBIT=1
#       → frame_NNNN.png（可见高度按场地半对角线放大，帧尺寸随视野变大，每艺术像素仍 1/36 米）
#       GIF 另合成: python tools/scene-review/make_gif.py <产物目录> <输出.gif>
#   慢速平移（只在序列模式有效；焦点自动取场地中心；每帧只挪固定亚像素步、yaw 恒 0）:
#       PC3D_CAPTURE_FRAMES=60 PC3D_CAPTURE_PAN=0.01 PC3D_CAPTURE_ZOOM=4
#       → 验收像素吸附的整像素步进；加 PC3D_CAPTURE_PIXEL_SNAP=0 拍关吸附的对照组。
#       GIF 同样用 make_gif.py 另合成。
#
#   换关 / 隔离对象: PC3D_CAPTURE_LEVEL=<关卡号> / PC3D_CAPTURE_HIDE=<对象名>
#   PC3D_PROJ / PC3D_UNITY 覆盖工程目录与 Unity 路径（同 run.sh）。
#   分钟级命令，建议后台发起。拍完先看这里打印的 Shader error 条数，有就别看图了。
#
# 退出码: 0 = 出图且日志 0 条 Shader error；1 = Unity 失败或没有产物；
#         2 = 用法/参数错误（未启动 Unity）；3 = 本工程的 Library 锁被占；
#         4 = 日志里有 Shader error。
set -u
: "${TEMP:=${TMP:-/tmp}}"

usage() {
  cat <<'EOF'
用法:
  bash tools/scene-review/capture.sh --loot-replace       # 满槽替换
  bash tools/scene-review/capture.sh --loot               # 战后分配
  bash tools/scene-review/capture.sh --level-select       # 选关入口 → temp/scene-review/level-select/LevelSelect.png
  bash tools/scene-review/capture.sh                      # 基准图 → temp/scene-review/canonical/battle.png
  bash tools/scene-review/capture.sh <名字> [KEY=VALUE...] # 变体图（名字必给，目录带参数名标记）
放大（管线内缩放，与游戏同一套）: PC3D_CAPTURE_ZOOM=<1..4> | PC3D_CAPTURE_VISIBLE=<米，3.75..15> | PC3D_CAPTURE_ORTHO=<半高，1.875..7.5>
动画: PC3D_CAPTURE_FRAMES=60 PC3D_CAPTURE_ZOOM_ANIM=4   # 序列帧 + 同目录 <名字>.gif
旋转: PC3D_CAPTURE_FRAMES=120 PC3D_CAPTURE_ORBIT=1     # 绕场地中心一圈的序列帧，GIF 另用 make_gif.py 合成
其余: PC3D_CAPTURE_CENTER=1 PC3D_CAPTURE_CENTER_XZ=x,z PC3D_CAPTURE_FOCUS_Y=y
      PC3D_CAPTURE_LEVEL=<关卡号> PC3D_CAPTURE_HIDE=<对象名>
EOF
}

err() { echo "❌ $*" >&2; exit 2; }

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PROJ="${PC3D_PROJ:-$ROOT/checkers-brawl}"
UNITY="${PC3D_UNITY:-F:/Unity/2022.3.62f1/Editor/Unity.exe}"

if [ "$#" -eq 1 ] && { [ "$1" = "--level-select" ] || [ "$1" = "--loot" ] || [ "$1" = "--loot-replace" ]; }; then
  NAME="level-select"
  if [ "$1" = "--loot" ]; then NAME="loot-select"; export PC3D_UI_CAPTURE_LOOT=1; fi
  if [ "$1" = "--loot-replace" ]; then NAME="loot-replace"; export PC3D_UI_CAPTURE_LOOT=1 PC3D_UI_CAPTURE_REPLACE=1; fi
  OUT="temp/scene-review/$NAME"
  LOG="$TEMP/pc3d-capture-level-select.log"
  MODE="选关"
elif [ $# -eq 0 ]; then
  # ---------------- 基准图（唯一默认） ----------------
  NAME="canonical"
  MODE="基准"
  OUT="temp/scene-review/canonical"
  # 基准内部钉死：第 1 关 / 2×；不接受任何变体参数（含环境里已经 export 的）。
  for v in PC3D_CAPTURE_ZOOM PC3D_CAPTURE_VISIBLE PC3D_CAPTURE_ORTHO \
           PC3D_CAPTURE_CENTER PC3D_CAPTURE_CENTER_XZ PC3D_CAPTURE_FOCUS_Y PC3D_CAPTURE_ZOOM_ANIM \
           PC3D_CAPTURE_FRAMES PC3D_CAPTURE_FPS PC3D_CAPTURE_HIDE PC3D_CAPTURE_PROBE \
           PC3D_CAPTURE_MIN_SIM_TIME PC3D_PIXEL_SCALE PC3D_CAPTURE_SCENE PC3D_CAPTURE_ORBIT; do
    if [ -n "${!v:-}" ]; then err "基准模式不接受变体参数 $v（不要带参数：零参数 = 基准图）"; fi
  done
  if [ -n "${PC3D_CAPTURE_LEVEL:-}" ] && [ "${PC3D_CAPTURE_LEVEL}" != "1" ]; then
    err "基准模式只拍第 1 关（当前 PC3D_CAPTURE_LEVEL=${PC3D_CAPTURE_LEVEL}）"
  fi
  export PC3D_CAPTURE_CANONICAL=1
  export PC3D_CAPTURE_DIR="$OUT"
  export PC3D_CAPTURE_LEVEL=1
  LOG="$TEMP/pc3d-capture-canonical.log"
else
  # ---------------- 变体图（名字必给） ----------------
  NAME="$1"
  if [[ "$NAME" == *=* ]]; then err "变体必须给名字：第一个参数是名字，KEY=VALUE 放后面"; fi
  shift
  if [ "$NAME" = "canonical" ]; then err "canonical 是基准图专用名，不能用作变体名字"; fi
  if [ "${PC3D_CAPTURE_CANONICAL:-}" = "1" ]; then
    err "PC3D_CAPTURE_CANONICAL=1 不能与变体参数同时出现"
  fi

  MODE="变体"
  KEYS=()
  ARGS=()
  for kv in "$@"; do
    if [[ "$kv" != *=* ]]; then err "参数必须是 KEY=VALUE：$kv"; fi
    key="${kv%%=*}"; val="${kv#*=}"
    case "$key" in
      PC3D_PIXEL_SCALE)
        err "PC3D_PIXEL_SCALE 已废除：出图恒按默认 2×（像素比例是玩家在设置里选的，出图不读它），放大请用 PC3D_CAPTURE_ZOOM";;
      PC3D_CAPTURE_PROBE)
        err "PC3D_CAPTURE_PROBE 已废除：相机没有改可见范围的路径，特写请用 PC3D_CAPTURE_ZOOM";;
      PC3D_CAPTURE_ZOOM)
        if awk -v v="$val" 'BEGIN{exit !(v+0 < 1 || v+0 > 4)}'; then
          err "PC3D_CAPTURE_ZOOM=$val 超出 1–4（管线内缩放与游戏滚轮同一域）"
        fi;;
      PC3D_CAPTURE_VISIBLE)
        if awk -v v="$val" 'BEGIN{exit !(v+0 > 15)}'; then
          err "PC3D_CAPTURE_VISIBLE=$val 超过 15 米：2× 基准下一张 1080p 图最多可见 15 米，要拍更大范围请分段拍"
        fi
        if awk -v v="$val" 'BEGIN{exit !(v+0 > 0 && v+0 < 3.75)}'; then
          err "PC3D_CAPTURE_VISIBLE=$val 需要 z>4，超过管线内缩放上限（可见至少 3.75 米）"
        fi;;
      PC3D_CAPTURE_ORTHO)
        if awk -v v="$val" 'BEGIN{exit !(v+0 > 7.5)}'; then
          err "PC3D_CAPTURE_ORTHO=$val 超过 7.5：2× 基准下一张 1080p 图最多可见 15 米，要拍更大范围请分段拍"
        fi
        if awk -v v="$val" 'BEGIN{exit !(v+0 > 0 && v+0 < 1.875)}'; then
          err "PC3D_CAPTURE_ORTHO=$val 需要 z>4，超过管线内缩放上限（半高至少 1.875）"
        fi;;
      PC3D_CAPTURE_RUNTIME_ZOOM|PC3D_CAPTURE_RUNTIME_ZOOM_REF)
        err "$key 已删除：放大统一走 PC3D_CAPTURE_ZOOM（管线内缩放，与游戏同一套）";;
    esac
    export "$kv"
    ARGS+=("$kv")
    KEYS+=("$key")
  done

  # 动画只在序列模式有效（参数可能在环境里，也可能在命令行里）。
  if [ -n "${PC3D_CAPTURE_ZOOM_ANIM:-}" ]; then
    if [ -z "${PC3D_CAPTURE_FRAMES:-}" ] || [ "${PC3D_CAPTURE_FRAMES:-0}" -le 0 ]; then
      err "PC3D_CAPTURE_ZOOM_ANIM 只在序列模式（PC3D_CAPTURE_FRAMES>0）下有效"
    fi
    if awk -v v="$PC3D_CAPTURE_ZOOM_ANIM" 'BEGIN{exit !(v+0 < 1 || v+0 > 4)}'; then
      err "PC3D_CAPTURE_ZOOM_ANIM=$PC3D_CAPTURE_ZOOM_ANIM 峰值超出 1–4（管线内缩放与游戏滚轮同一域）"
    fi
  fi

  KEYLIST=""
  if [ ${#KEYS[@]} -gt 0 ]; then
    KEYLIST="$(printf '%s\n' "${KEYS[@]}" | sort -u | paste -sd '~' -)"
    OUT="temp/scene-review/${NAME}~${KEYLIST}"
  else
    OUT="temp/scene-review/${NAME}"
  fi
  export PC3D_CAPTURE_DIR="$OUT"
  export PC3D_CAPTURE_VARIANT_LABEL="${ARGS[*]:-}"
  export PC3D_CAPTURE_LEVEL="${PC3D_CAPTURE_LEVEL:-1}"
  LOG="$TEMP/pc3d-capture-$NAME.log"
  echo "非基准图：${ARGS[*]:-（无参数）}"
fi

mkdir -p "$TEMP"

if [ ! -d "$PROJ/Assets" ]; then
  echo "❌ 找不到 Unity 工程：$PROJ（worktree 里跑请确认脚本在该 worktree 内）" >&2
  exit 1
fi

# 单飞锁：Library 锁是独占资源，一次只许一个 Unity 进程（AGENTS.md batchmode 铁律）
LOCK="$PROJ/Temp/UnityLockfile"
if [ -f "$LOCK" ] && tasklist 2>/dev/null | grep -qi "Unity.exe"; then
  echo "❌ 拒绝执行：检测到 Unity.exe 正在运行，Temp/UnityLockfile 被占用。" >&2
  echo "   先等编辑器 / 无头实例退出再跑。" >&2
  exit 3
fi

if [ "$MODE" = "选关" ]; then
  mkdir -p "$ROOT/$OUT"
  export PC3D_UI_CAPTURE_DIR="$(cygpath -m "$ROOT/$OUT")"
  rm -f "$ROOT/$OUT/LevelSelect.png"
  "$UNITY" -batchmode -projectPath "$PROJ" \
    -executeMethod CheckersBrawl.EditorTools.UiPixelScreenCapture.CaptureLevelSelect -logFile "$LOG" || exit 1
  [ -s "$ROOT/$OUT/LevelSelect.png" ] || exit 1
  if grep -q 'Shader error' "$LOG"; then exit 4; fi
  echo "$PC3D_UI_CAPTURE_DIR/LevelSelect.png"
  exit 0
fi

rm -rf "$ROOT/$OUT"

cd "$ROOT"
"$UNITY" -batchmode -projectPath "$PROJ" \
  -executeMethod CheckersBrawl.EditorTools.BattleHudScreenshot.CaptureHeadless -logFile "$LOG"
RC=$?

SHADER_ERRORS="$(grep -c 'Shader error' "$LOG" 2>/dev/null || true)"
FILES="$(ls "$ROOT/$OUT" 2>/dev/null | wc -l)"
to_win() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else echo "$1"; fi; }

# 连续放大缩小动画：序列帧抓完后合成 GIF（20 fps；文件 >15 MB 自动减帧）。
GIF=""
if [ "$RC" -eq 0 ] && [ -n "${PC3D_CAPTURE_ZOOM_ANIM:-}" ]; then
  GIF="$ROOT/$OUT/$NAME.gif"
  if python -c 'import PIL' >/dev/null 2>&1; then
    python "$ROOT/tools/scene-review/make_gif.py" "$ROOT/$OUT" "$GIF" >/dev/null 2>&1 || true
    if [ -f "$GIF" ]; then
      SIZE="$(stat -c%s "$GIF" 2>/dev/null || echo 0)"
      MAX=$((15 * 1024 * 1024))
      FRAME_FILES="$(ls "$ROOT/$OUT"/frame_*.png 2>/dev/null | wc -l)"
      KEEP=$((FRAME_FILES > 0 ? FRAME_FILES : 1))
      while [ "$SIZE" -gt "$MAX" ] && [ "$KEEP" -gt 8 ]; do
        KEEP=$((KEEP * 2 / 3))
        python "$ROOT/tools/scene-review/make_gif.py" "$ROOT/$OUT" "$GIF" --max-frames "$KEEP" >/dev/null 2>&1 || true
        SIZE="$(stat -c%s "$GIF" 2>/dev/null || echo 0)"
      done
    fi
  else
    echo "⚠ 未安装 Pillow，跳过 GIF 合成（帧仍在 $OUT）"
  fi
fi

echo "== capture.sh 结果 =="
echo "模式: $MODE  名字: $NAME  目录: $OUT"
echo "Unity 退出码: $RC  产物文件数: $FILES  Shader error: $SHADER_ERRORS"
echo "产物: $(to_win "$ROOT/$OUT")"
[ -n "$GIF" ] && echo "GIF: $(to_win "$GIF") ($(stat -c%s "$GIF" 2>/dev/null || echo 0) bytes)"
echo "日志: $(to_win "$LOG")"
if [ "$RC" -ne 0 ] || [ "$SHADER_ERRORS" -gt 0 ]; then
  echo "-- 异常摘要（前 12 条）--"
  grep -nE "Shader error|error CS|Scripts have compiler errors|Aborting batchmode|Exception|Failed|出图口径|基准校验" "$LOG" 2>/dev/null | head -12
fi

if [ "$RC" -ne 0 ] || [ "$FILES" -eq 0 ]; then exit 1; fi
if [ "$SHADER_ERRORS" -gt 0 ]; then exit 4; fi
exit 0
