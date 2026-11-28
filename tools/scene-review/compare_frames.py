#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""两帧对齐比分（出图评审用）：先按画面结构求两图之间的整像素平移，再报告整体与分区的颜色 / 纹理起伏，
可另存一张按该平移对齐后的「参照｜现在」并排图。

用法:
    python tools/scene-review/compare_frames.py <参照图.png> <现在的图.png>
        [--shift dx dy]              不自动对齐，直接给定平移
        [--max-shift 32]             自动对齐的搜索范围（像素）
        [--region 名字=x0,y0,x1,y1]  分区，参照图坐标，可重复；数值都 ≤ 1 时按画面比例读
        [--crop x0,y0,x1,y1]         并排图只取这一块（参照图坐标）
        [--zoom N]                   并排图最近邻放大倍数
        [--out 输出.png]             另存并排图
        [--max-diff X]               整体亮度差均值超过 X 时退出码 1（给脚本化门禁用）
        [--no-ui-mask]              不排除左上角对白框区域

· 两张图尺寸必须相同。同一机位两次抓帧的取景可能差十几个像素（帧时刻不同、云影漂移），
  不对齐就逐像素比，会把「错位」读成「颜色变了」。
· 对齐用截顶的亮度差均值：只认云台 / 地形这类稳定结构，换掉的生物、漂移的云影不干扰。
· 每个分区报：两张图各自的平均色、亮度起伏（标准差）、逐像素亮度差的均值与中位数。
  中位数小、均值大 = 多数像素一致、少数区域变了；起伏差一截 = 纹理或影子的有无变了。
· 它回答「变了多少、变在哪」，回答不了「好不好看」——好不好看交给创始人。
"""
import argparse
import sys

import numpy as np
from PIL import Image

TRIM = 24.0          # 对齐分数里单像素亮度差的截顶值


def load(path):
    return np.asarray(Image.open(path).convert("RGB")).astype(np.float64)


def lum(a):
    return 0.299 * a[..., 0] + 0.587 * a[..., 1] + 0.114 * a[..., 2]


def shrink(a, k):
    h, w = a.shape[:2]
    return a[:h // k * k, :w // k * k].reshape(h // k, k, w // k, k).mean(axis=(1, 3))


def best_shift(ref, now, radius, keep):
    """返回 (分数, dy, dx)：now 平移 (dy, dx) 后与 ref 最贴合。"""
    h, w = ref.shape
    best = None
    for dy in range(-radius, radius + 1):
        for dx in range(-radius, radius + 1):
            y0, y1 = max(0, dy), h + min(0, dy)
            x0, x1 = max(0, dx), w + min(0, dx)
            d = np.abs(ref[y0:y1, x0:x1] - now[y0 - dy:y1 - dy, x0 - dx:x1 - dx])
            mask = keep[y0:y1, x0:x1]
            score = float(np.minimum(d, TRIM)[mask].mean())
            if best is None or score < best[0]:
                best = (score, dy, dx)
    return best


def parse_box(spec, w, h):
    v = [float(x) for x in spec.split(",")]
    if len(v) != 4:
        sys.exit("坐标要四个数: " + spec)
    if all(x <= 1.0 for x in v):
        v = [v[0] * w, v[1] * h, v[2] * w, v[3] * h]
    x0, y0, x1, y1 = (int(round(x)) for x in v)
    x0, x1 = max(0, min(x0, x1)), min(w, max(x0, x1))
    y0, y1 = max(0, min(y0, y1)), min(h, max(y0, y1))
    return x0, y0, x1, y1


def report(name, ref, now, mask):
    r, n = ref[mask], now[mask]
    lr, ln = lum(ref)[mask], lum(now)[mask]
    diff = np.abs(lr - ln)
    print("%-10s 像素 %7d | 参照 (%3.0f,%3.0f,%3.0f) 起伏 %5.1f | 现在 (%3.0f,%3.0f,%3.0f) 起伏 %5.1f | "
          "亮度差 均值 %5.1f 中位 %5.1f" % (
              name, int(mask.sum()), r[:, 0].mean(), r[:, 1].mean(), r[:, 2].mean(), lr.std(),
              n[:, 0].mean(), n[:, 1].mean(), n[:, 2].mean(), ln.std(), diff.mean(), np.median(diff)))
    return float(diff.mean())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("ref")
    ap.add_argument("now")
    ap.add_argument("--shift", nargs=2, type=int, default=None)
    ap.add_argument("--max-shift", type=int, default=32)
    ap.add_argument("--region", action="append", default=[])
    ap.add_argument("--crop", default="")
    ap.add_argument("--zoom", type=int, default=1)
    ap.add_argument("--out", default="")
    ap.add_argument("--max-diff", type=float, default=None)
    ap.add_argument("--no-ui-mask", action="store_true")
    args = ap.parse_args()

    R, N = load(args.ref), load(args.now)
    if R.shape != N.shape:
        sys.exit("尺寸不一致: 参照 %s / 现在 %s" % (R.shape[1::-1], N.shape[1::-1]))
    h, w = R.shape[:2]

    ui = np.ones((h, w), bool)
    if not args.no_ui_mask:
        ui[: h // 12, : w // 3] = False          # 左上角对白框 / 血条一带
    LR, LN = lum(R), lum(N)

    if args.shift:
        dy, dx = args.shift
        print("按给定平移 (dy, dx) = (%d, %d)" % (dy, dx))
    else:
        k = 4
        coarse = best_shift(shrink(LR, k), shrink(LN, k), max(1, args.max_shift // k), shrink(ui.astype(float), k) > 0.99)
        dy, dx = coarse[1] * k, coarse[2] * k
        fine = best_shift(LR, LN, 2, ui)
        dy, dx = dy + fine[1], dx + fine[2]
        print("整像素平移 (dy, dx) = (%d, %d)；对齐分数 粗 %.2f / 细 %.2f（越小越贴合，细 > 12 多半是内容真的不同）"
              % (dy, dx, coarse[0], fine[0]))

    # 对齐：now 平移 (dy, dx) 后与 ref 同格
    A = np.full_like(R, 255.0)
    B = np.full_like(N, 255.0)
    ys = slice(max(0, dy), h + min(0, dy))
    xs = slice(max(0, dx), w + min(0, dx))
    ys2 = slice(max(0, -dy), h + min(0, -dy))
    xs2 = slice(max(0, -dx), w + min(0, -dx))
    A[ys, xs] = R[ys, xs]
    B[ys, xs] = N[ys2, xs2]
    valid = np.zeros((h, w), bool)
    valid[ys, xs] = True

    print("%-10s %s" % ("分区", "平均色 / 亮度起伏（标准差）/ 逐像素亮度差"))
    whole = report("整体", A, B, valid & ui)

    gate = whole
    for spec in args.region:
        name, box = spec.split("=", 1)
        x0, y0, x1, y1 = parse_box(box, w, h)
        mask = np.zeros((h, w), bool)
        mask[y0:y1, x0:x1] = True
        value = report(name, A, B, mask & valid & ui)
        if len(args.region) == 1:
            gate = value

    if args.out:
        if args.crop:
            x0, y0, x1, y1 = parse_box(args.crop, w, h)
        else:
            x0, y0, x1, y1 = 0, 0, w, h
        canvas = np.full((y1 - y0, (x1 - x0) * 2 + 8, 3), (255.0, 0.0, 255.0))
        canvas[:, :x1 - x0] = A[y0:y1, x0:x1]
        canvas[:, (x1 - x0) + 8:] = B[y0:y1, x0:x1]
        img = Image.fromarray(canvas.astype(np.uint8))
        if args.zoom > 1:
            img = img.resize((img.width * args.zoom, img.height * args.zoom), Image.NEAREST)
        img.save(args.out)
        print("并排图（左参照 / 右现在，已对齐）: %s  %dx%d" % (args.out, img.width, img.height))

    if args.max_diff is not None and gate > args.max_diff:
        print("超过阈值: 亮度差均值 %.1f > %s" % (gate, args.max_diff))
        sys.exit(1)


if __name__ == "__main__":
    main()
