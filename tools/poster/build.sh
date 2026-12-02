#!/usr/bin/env bash
# 海报流水线一条命令：Unity 出图（六档）→ 标题渲染 → 本地合成 → 打印产物清单。
# 出图走 PosterCapture.BuildAndCaptureHeadless（重建摄影场景并进 Play 出图）。
# 用法见 usage()；默认自动选择 bridge（编辑器已开）或 batch（新起 Unity）。
set -euo pipefail

: "${TEMP:=${TMP:-/tmp}}"   # Git Bash 下 $TEMP 可能未导出；批量出图日志落系统临时目录
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PROJ="${PC3D_PROJ:-$ROOT/pirate-crew}"
UNITY="${PC3D_UNITY:-F:/Unity/2022.3.62f1/Editor/Unity.exe}"
PYTHON="${PC3D_PYTHON:-python}"
SHOTS="$ROOT/temp/poster/shots"
TITLE="$ROOT/temp/poster/out/title.png"
FINAL="$ROOT/temp/poster/final"
LANG_ZH=1
WAIT_SECS="${PC3D_POSTER_WAIT:-300}"
TIERS=(header main small vertical library hero)

usage() {
  cat <<'EOF'
用法: bash tools/poster/build.sh [选项]
  --bridge             驱动常驻编辑器出图（tools/headless/run.sh bridge call；编辑器须已打开本工程）
  --batch              新起 batchmode Unity 出图（先清僵尸锁；带图形设备，不加 -nographics/-quit）
  --title 文案         标题文案（默认「跳棋乱斗」）
  --title-size N       字号倍率（12px × N，默认 8）
  --title-lang zh|en   标题语言（默认 zh；en 出 CHECKERS BRAWL 版，产物落 *-en 目录）
  --title-checkers w|b  英文版棋子位置（w = W 两条左斜线，默认；b = B 两个字怀）
  --no-fx              合成时不加暖色光晕 / 暗角 / 饱和对比
  -h, --help           显示本帮助

不传 --bridge/--batch 时自动探测：bridge ping 通 → bridge，否则 batch。
环境变量: PC3D_POSTER_WAIT 出图等待秒数（默认 300）；PC3D_PYTHON 指定 python；
          PC3D_UNITY / PC3D_PROJ 覆盖 Unity 与工程路径（与 tools/headless/run.sh 同口径）。

产物: temp/poster/shots/*.png（六档原图）、temp/poster/out/title.png、temp/poster/final/（成片 + thumbs/）
EOF
}

die() {
  echo "错误: $*" >&2
  exit 1
}

MODE="auto"
TEXT="跳棋乱斗"
TITLE_SIZE=8
NO_FX=0

while [ $# -gt 0 ]; do
  case "$1" in
    --bridge) MODE="bridge"; shift ;;
    --batch) MODE="batch"; shift ;;
    --title)
      [ $# -ge 2 ] || die "--title 需要文案参数"
      TEXT="$2"; shift 2 ;;
    --title-size)
      [ $# -ge 2 ] || die "--title-size 需要数字"
      TITLE_SIZE="$2"; shift 2 ;;
    --title-lang)
      [ $# -ge 2 ] || die "--title-lang 需要 zh 或 en"
      case "$2" in
        zh) LANG_ZH=1 ;;
        en) LANG_ZH=0 ;;
        *) die "--title-lang 只支持 zh / en，收到: $2" ;;
      esac
      shift 2 ;;
    --title-checkers)
      [ $# -ge 2 ] || die "--title-checkers 需要 w 或 b"
      export PC3D_POSTER_EN_CHECKERS="$2"
      shift 2 ;;
    --no-fx) NO_FX=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) die "未知参数: $1（--help 查看用法）" ;;
  esac
done

[ -n "$TEXT" ] || die "标题文案不能为空"

if [ "$LANG_ZH" -eq 1 ]; then
  export PC3D_POSTER_LANG=zh
else
  export PC3D_POSTER_LANG=en
  SHOTS="$ROOT/temp/poster/shots-en"
  FINAL="$ROOT/temp/poster/final-en"
fi
case "$TITLE_SIZE" in
  ''|*[!0-9]*) die "--title-size 必须是正整数，收到: $TITLE_SIZE" ;;
esac
case "$WAIT_SECS" in
  ''|*[!0-9]*) die "PC3D_POSTER_WAIT 必须是整数秒，收到: $WAIT_SECS" ;;
esac

command -v "$PYTHON" >/dev/null 2>&1 || die "找不到 Python（可用 PC3D_PYTHON 指定）"
[ -f "$ROOT/tools/headless/run.sh" ] || die "找不到 tools/headless/run.sh"
[ -f "$ROOT/pirate-crew/Assets/Art/Fonts/FusionPixel12-zh_hans.ttf" ] || die "找不到游戏字体"

wait_for_shots() {
  local deadline=$((SECONDS + WAIT_SECS)) missing name
  while :; do
    missing=""
    for name in "${TIERS[@]}"; do
      [ -s "$SHOTS/$name.png" ] || missing="$missing $name"
    done
    if [ -z "$missing" ]; then
      echo "出图完成: $SHOTS"
      return 0
    fi
    if [ "$SECONDS" -ge "$deadline" ]; then
      echo "错误: 等待出图超时（${WAIT_SECS}s），仍缺:$missing" >&2
      echo "  编辑器可能在编译 / 卡在 Play；可调大 PC3D_POSTER_WAIT。" >&2
      return 1
    fi
    sleep 2
  done
}

clear_shots() {
  mkdir -p "$SHOTS"
  # 先清旧图：bridge 档出图是异步的，靠文件存在判断完成，旧图会让等待提前结束。
  local name
  for name in "${TIERS[@]}"; do rm -f "$SHOTS/$name.png"; done
}

capture_bridge() {
  echo "== 1/3 出图（bridge：驱动常驻编辑器）=="
  clear_shots
  # 常驻编辑器可能停在上一轮的 Play 态（出图完不一定退出）：先让它停下，
  # 否则 BuildAndCaptureHeadless 里的 NewScene 会因 play mode 抛错。
  bash "$ROOT/tools/headless/run.sh" bridge call PirateCrew.EditorTools.PosterCapture.StopPlayFromMenu || true
  export PC3D_BRIDGE_TIMEOUT="${PC3D_BRIDGE_TIMEOUT:-180}"
  bash "$ROOT/tools/headless/run.sh" bridge call PirateCrew.EditorTools.PosterCapture.BuildAndCaptureHeadless
  wait_for_shots
}

capture_batch() {
  echo "== 1/3 出图（batch：新起 Unity，图形设备）=="
  [ -f "$UNITY" ] || die "找不到 Unity: $UNITY"
  bash "$ROOT/tools/headless/run.sh" unlock
  clear_shots

  local log="$TEMP/pc3d-poster-capture-$(date +%Y%m%d-%H%M%S).log"
  local rc=0
  set +e
  # 不能加 -nographics（出图需要图形设备），也不能加 -quit
  # （PosterCapture 进 Play 后由 EditorApplication.Exit 自己收口，-quit 会在出图前就退出）。
  "$UNITY" -batchmode -projectPath "$PROJ" \
    -executeMethod PirateCrew.EditorTools.PosterCapture.BuildAndCaptureHeadless \
    -logFile "$log"
  rc=$?
  set -e

  if [ "$rc" -ne 0 ]; then
    echo "错误: Unity 出图失败，退出码 $rc；日志: $log" >&2
    grep -nE "error CS|Exception|\[PosterCapture\]|\[PosterStudioSetup\]" "$log" 2>/dev/null | tail -20 >&2 || true
    return "$rc"
  fi
  wait_for_shots
}

if [ "$MODE" = "auto" ]; then
  if bash "$ROOT/tools/headless/run.sh" bridge ping >/dev/null 2>&1; then
    MODE="bridge"
  else
    MODE="batch"
  fi
  echo "自动选择出图方式: $MODE"
fi

case "$MODE" in
  bridge) capture_bridge ;;
  batch) capture_batch ;;
esac

[ -s "$SHOTS/hero.png" ] || die "出图缺失: $SHOTS/hero.png"

echo "== 2/3 合成（标题是场景内物体，成片不再叠 2D 标题）=="
# library-logo：把品红底渲的标题单独抠成透明 PNG（Steam 库封面用）。
"$PYTHON" "$ROOT/tools/poster/logo.py" --root "$ROOT" --shots "$SHOTS" --out "$FINAL"

COMPOSE_ARGS=(--root "$ROOT" --shots "$SHOTS" --out "$FINAL" --no-title)
[ "$NO_FX" -eq 1 ] && COMPOSE_ARGS+=(--no-fx)
"$PYTHON" "$ROOT/tools/poster/compose.py" "${COMPOSE_ARGS[@]}"

echo "== 3/3 产物清单 =="
find "$FINAL" -type f -name '*.png' -print | sort | while IFS= read -r f; do
  printf '  %6s  %s\n' "$(du -h "$f" | cut -f1)" "${f#"$ROOT"/}"
done
echo "完成。六档成片: $FINAL"
