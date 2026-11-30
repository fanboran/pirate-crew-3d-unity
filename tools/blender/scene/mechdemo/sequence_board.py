# -*- coding: utf-8 -*-
"""sequence_board.py —— 从播放器连拍帧里按机关时间轴挑 9 帧，裁成 3×3 分镜图。

用法：
  python tools/blender/scene/mechdemo/sequence_board.py <连拍根目录> <输出目录>

连拍根目录下按件分子目录（bunker / factory / press / refinery），每个子目录里是同一次
`-pixelartMotionFrames` 运行的连拍帧 + 该次运行的 player.log——机位用 `-pixelartTargetX/Y/Z`
对准该件（可见范围不变，只平移镜头），这样 15 m 口径下每件都拍得全。
每件机关一张 sequence-<件名>.png：在 960×540 艺术画布上裁一块（框按对准后的构图定）再 2× 最近邻放大；
格子上方标**机关时间轴**秒数 = 游戏时间 − 钉相位偏移
（偏移读自该子目录 player.log 的 `机关时间轴钉到 X s（游戏时间 Y）`，即 Y − X）。
挑帧 = 离目标秒数最近的那一帧，所以连拍要用 `-pixelartMotionTime` 钉相位。
"""

import glob
import os
import re
import sys

from PIL import Image, ImageDraw

FRAME_TIME = re.compile(r"motion frame (\d+) t=([0-9.]+)")
PIN = re.compile(r"机关时间轴钉到 ([0-9.]+) s（游戏时间 ([0-9.]+)）")

# 件名 → (裁剪框 x0, y0, x1, y1（艺术画布坐标）, 9 个目标秒数（机关时间轴）)
# 目标秒数取连拍实际覆盖的时间窗（帧 0 约 1 s 起、间隔约 0.4 s），按各机关自己的时间线挑有代表性的一圈：
#   碉堡：折页中 → 全开 → 炮塔升起 → 第一发 → 扫射 → 第二发（炮口闪光）→ 缩回前 → 缩回 → 关盖中
#   精炼厂：起步上升 → 近顶 → 翻倒 → 卸矿 → 回正 → 下降前 → 下降 → 侧面溜槽装矿 → 矿块落进车
BOARDS = {
    "bunker": ((320, 120, 640, 420), (3.11, 3.93, 4.75, 5.56, 6.38, 7.20, 8.02, 9.25, 10.07)),
    "factory": ((300, 55, 660, 485), (1.05, 1.87, 2.70, 3.93, 5.15, 7.51, 8.84, 10.89, 11.70)),
    "press": ((315, 70, 645, 470), (5.7, 6.2, 6.4, 6.55, 6.8, 7.2, 7.8, 8.5, 9.7)),
    "refinery": ((315, 55, 645, 485), (1.05, 2.29, 3.11, 3.52, 3.93, 4.75, 6.38, 7.20, 7.61)),
}
SCALE = 2
BAR = 18


def read_log(log_path):
    times, offset = {}, 0.0
    with open(log_path, encoding="utf-8", errors="ignore") as handle:
        for line in handle:
            match = FRAME_TIME.search(line)
            if match:
                times[int(match.group(1))] = float(match.group(2))
            match = PIN.search(line)
            if match:
                offset = float(match.group(2)) - float(match.group(1))
    return times, offset


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        sys.exit(2)
    root_dir, out_dir = sys.argv[1], sys.argv[2]

    for name, (box, targets) in BOARDS.items():
        frame_dir = os.path.join(root_dir, name)
        times, offset = read_log(os.path.join(frame_dir, "player.log"))
        files = sorted(glob.glob(os.path.join(frame_dir, "*-motion-*.png")))
        if not files or not times:
            print("没找到连拍帧或帧时间日志：" + frame_dir)
            sys.exit(1)
        frames = {}
        for path in files:
            index = int(re.search(r"-(\d+)\.png$", path).group(1))
            frames[index] = Image.open(path).convert("RGB").reduce(2)   # 2× 整点抽样回艺术画布

        w = (box[2] - box[0]) * SCALE
        h = (box[3] - box[1]) * SCALE
        sheet = Image.new("RGB", (3 * w, 3 * (h + BAR)), (20, 20, 20))
        draw = ImageDraw.Draw(sheet)
        for k, target in enumerate(targets):
            index = min(times, key=lambda i: abs(times[i] - offset - target))
            shown = times[index] - offset
            cx, cy = (k % 3) * w, (k // 3) * (h + BAR)
            draw.text((cx + 6, cy + 3), "t=%.2f s" % shown, fill=(220, 220, 220))
            cell = frames[index].crop(box).resize((w, h), Image.NEAREST)
            sheet.paste(cell, (cx, cy + BAR))
            draw.rectangle([cx, cy + BAR, cx + w - 1, cy + BAR + h - 1], outline=(20, 20, 20))
        out = os.path.join(out_dir, "sequence-%s.png" % name)
        sheet.save(out)
        print(out, sheet.size)


if __name__ == "__main__":
    main()
