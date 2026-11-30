# -*- coding: utf-8 -*-
"""motion_gif.py —— 把播放器 `-pixelartMotionFrames` 连拍的帧拼成机关循环 GIF。

用法：
  python tools/blender/scene/mechdemo/motion_gif.py <帧目录> <输出.gif> [Player.log]

帧长按 Player.log 里 `[PlayerArtCapture] motion frame i t=…` 的真实游戏时间差来定
（连拍间隔不只是 0.25 s 等待，还有落盘耗时），没有日志时退回固定 300 ms。
1920 屏抓按 2× 整点抽样回 960×540 艺术画布（项目固定 2×），不另存第二套图。
"""

import glob
import os
import re
import sys

from PIL import Image

FRAME_TIME = re.compile(r"motion frame (\d+) t=([0-9.]+)")


def frame_times(log_path):
    times = {}
    if not log_path or not os.path.exists(log_path):
        return times
    with open(log_path, encoding="utf-8", errors="ignore") as handle:
        for line in handle:
            match = FRAME_TIME.search(line)
            if match:
                times[int(match.group(1))] = float(match.group(2))
    return times


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        sys.exit(2)
    frame_dir, out = sys.argv[1], sys.argv[2]
    times = frame_times(sys.argv[3] if len(sys.argv) > 3 else None)
    files = sorted(glob.glob(os.path.join(frame_dir, "*-motion-*.png")))
    if not files:
        print("no *-motion-*.png in", frame_dir)
        sys.exit(1)
    frames = []
    for path in files:
        im = Image.open(path).convert("RGB")
        frames.append(im.resize((im.width // 2, im.height // 2), Image.NEAREST))
    palette = frames[0].quantize(colors=255, method=Image.MEDIANCUT,
                                 dither=Image.Dither.NONE)
    indexed = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]

    durations = []
    for i in range(len(files)):
        t0, t1 = times.get(i), times.get(i + 1)
        durations.append(300 if t0 is None or t1 is None else int(round((t1 - t0) * 1000)))
    indexed[0].save(out, save_all=True, append_images=indexed[1:], duration=durations,
                    loop=0, optimize=False)
    print("gif ->", out, "frames=%d" % len(files), "size=%s" % (indexed[0].size,),
          "durations(ms)=%s" % durations)


if __name__ == "__main__":
    main()
