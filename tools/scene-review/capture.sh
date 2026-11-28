#!/usr/bin/env bash
# 场景出图（抓帧）—— 无头 Unity **带图形设备**跑 BattleHudScreenshot.CaptureHeadless。
# 与 tools/headless/run.sh 的分工：run.sh 各档一律 -nographics（出不了像素），出图走本脚本；
# 单飞锁守卫、工程路径探测与 run.sh 同口径。
#
# 用法: bash tools/scene-review/capture.sh <名字> [KEY=VALUE ...]
#   产物落 <仓库根>/temp/scene-review/<名字>/（不入库；同名目录先清空）。
#   默认 = 第 1 关 / PostLine / 2 倍像素 / 单轮三张 battle-hud-N.png（1920×1080）。
#   序列模式:           PC3D_CAPTURE_FRAMES=72      frame_NNNN.png（艺术画布 960×540）+ frames.txt
#   换关:               PC3D_CAPTURE_LEVEL=<关卡号>
#   干图（隐藏对象）:   PC3D_CAPTURE_HIDE=<对象名>
#   特写（三件一起给）: PC3D_CAPTURE_CENTER=1 PC3D_CAPTURE_CENTER_XZ=x,z PC3D_CAPTURE_VISIBLE=<米>
#                       可选 PC3D_CAPTURE_FOCUS_Y=<y>
#   其余环境变量原样透传；完整口径见 BattleHudScreenshot.cs 头注释。
#   PC3D_PROJ / PC3D_UNITY 覆盖工程目录与 Unity 路径（同 run.sh）。
#   分钟级命令，建议后台发起。拍完先看这里打印的 Shader error 条数，有就别看图了。
# 退出码: 0 = 出图且日志 0 条 Shader error；1 = Unity 失败或没有产物；
#         3 = 本工程的 Library 锁被占；4 = 日志里有 Shader error。
set -u
: "${TEMP:=${TMP:-/tmp}}"

usage() {
  cat <<'EOF'
用法: bash tools/scene-review/capture.sh <名字> [KEY=VALUE ...]
  无头 Unity 带图形设备抓帧，产物落 <仓库根>/temp/scene-review/<名字>/（不入库，同名目录先清空）。
  常用: PC3D_CAPTURE_FRAMES=72（序列，配 make_gif.py）
        PC3D_CAPTURE_HIDE=<对象名>（干图）
        PC3D_CAPTURE_CENTER=1 PC3D_CAPTURE_CENTER_XZ=x,z PC3D_CAPTURE_VISIBLE=<米>（特写，三件一起给）
        PC3D_CAPTURE_LEVEL=<关卡号>
EOF
}

NAME="${1:-}"
if [ -z "$NAME" ]; then usage; exit 2; fi
shift

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PROJ="${PC3D_PROJ:-$ROOT/pirate-crew}"
UNITY="${PC3D_UNITY:-F:/Unity/2022.3.62f1/Editor/Unity.exe}"
OUT="temp/scene-review/$NAME"
LOG="$TEMP/pc3d-capture-$NAME.log"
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

rm -rf "$ROOT/$OUT"
export PC3D_CAPTURE_DIR="$OUT" PC3D_CAPTURE_LEVEL=1 PC3D_RENDER_STYLE=postline PC3D_PIXEL_SCALE=2
for kv in "$@"; do export "$kv"; done

cd "$ROOT"
"$UNITY" -batchmode -projectPath "$PROJ" \
  -executeMethod PirateCrew.EditorTools.BattleHudScreenshot.CaptureHeadless -logFile "$LOG"
RC=$?

SHADER_ERRORS="$(grep -c 'Shader error' "$LOG" 2>/dev/null || true)"
FILES="$(ls "$ROOT/$OUT" 2>/dev/null | wc -l)"
to_win() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else echo "$1"; fi; }
echo "== capture.sh 结果 =="
echo "名字: $NAME  Unity 退出码: $RC  产物文件数: $FILES  Shader error: $SHADER_ERRORS"
echo "产物: $(to_win "$ROOT/$OUT")"
echo "日志: $(to_win "$LOG")"
if [ "$RC" -ne 0 ] || [ "$SHADER_ERRORS" -gt 0 ]; then
  echo "-- 异常摘要（前 12 条）--"
  grep -nE "Shader error|error CS|Scripts have compiler errors|Aborting batchmode|Exception|Failed" "$LOG" 2>/dev/null | head -12
fi

if [ "$RC" -ne 0 ] || [ "$FILES" -eq 0 ]; then exit 1; fi
if [ "$SHADER_ERRORS" -gt 0 ]; then exit 4; fi
exit 0
