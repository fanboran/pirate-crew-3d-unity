# -*- coding: utf-8 -*-
"""coralbay/mod_buildings.py —— 渔市主建筑：双桅酒馆「咸鱼与朗姆」+ 杂货铺。

参考图：docs/images/coral-bay/ref/thatch-stilt-house.jpg（吊脚木构/茅草顶）、
sot-shop-beach.png（开店木屋/挂布/招牌）、thatch-treehouse.jpeg（二层阳台）、
tavern-patio.jpg（外摆/酒桶/灯笼）。
"""

import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kit_common as K
import flora
import props

TAU = math.pi * 2.0


def _window(m, center, normal, w=0.85, h=0.95, frame="CB_PaintCream",
            glass="CB_SeaGlass", shutters=True, shutter_mat="CB_PaintTeal"):
    c = Vector(center)
    n = Vector(normal).normalized()
    props.board(m, c, w, h, 0.035, normal, mat=glass)
    up = Vector((0, 0, 1))
    right = up.cross(n).normalized()
    # 窗框
    for s in (-1, 1):
        m.tube([c + right * (s * w / 2) + up * (-h / 2) + n * 0.03,
                c + right * (s * w / 2) + up * (h / 2) + n * 0.03],
               0.045, seg=5, mat=frame, smooth=True)
        m.tube([c + right * (-w / 2) + up * (s * h / 2) + n * 0.03,
                c + right * (w / 2) + up * (s * h / 2) + n * 0.03],
               0.045, seg=5, mat=frame, smooth=True)
    # 中梃
    m.tube([c + up * (-h / 2) + n * 0.03, c + up * (h / 2) + n * 0.03],
           0.022, seg=4, mat=frame, smooth=True)
    m.tube([c + right * (-w / 2) + n * 0.03, c + right * (w / 2) + n * 0.03],
           0.022, seg=4, mat=frame, smooth=True)
    if shutters:
        for s in (-1, 1):
            sc = c + right * (s * (w / 2 + 0.24)) + n * 0.02
            props.board(m, sc, 0.42, h, 0.05, normal, mat=shutter_mat)
            for k in range(4):
                zz = (k - 1.5) * h / 4.0
                m.tube([sc - right * 0.18 + up * zz + n * 0.04,
                        sc + right * 0.18 + up * zz + n * 0.04],
                       0.018, seg=4, mat="CB_PaintCream", smooth=True)
    return m


def _door(m, center, normal, w=0.95, h=1.95, mat="Kit_WoodDark"):
    c = Vector(center)
    n = Vector(normal).normalized()
    up = Vector((0, 0, 1))
    right = up.cross(n).normalized()
    props.board(m, c + up * (h / 2), w, h, 0.07, normal, mat=mat)
    for s in (-1, 1):
        m.tube([c + right * (s * w / 2) + n * 0.05,
                c + right * (s * w / 2) + up * h + n * 0.05],
               0.05, seg=5, mat="CB_PaintCream", smooth=True)
    m.tube([c + right * (-w / 2) + up * h + n * 0.05,
            c + right * (w / 2) + up * h + n * 0.05],
           0.05, seg=5, mat="CB_PaintCream", smooth=True)
    # 门把手
    m.sphere(0.05, at=tuple(c + right * 0.30 + up * (h * 0.45) + n * 0.07),
             seg=10, rings=6, mat="Kit_Brass", smooth=True)
    return m


def _gable_wall(m, cx, cy, half_w, z_eave, z_ridge, axis="X", mat="CB_PaintTeal",
                thick=0.10, side=1):
    """山墙三角（带小圆窗）。axis=X 时三角面法线朝 X，side 指向屋外。"""
    if axis == "X":
        # 三角在 YZ 平面：底边 y=cy±half_w，顶点 y=cy, z=z_ridge
        pts = [(cx - thick / 2, cy - half_w, z_eave),
               (cx - thick / 2, cy + half_w, z_eave),
               (cx - thick / 2, cy, z_ridge),
               (cx + thick / 2, cy - half_w, z_eave),
               (cx + thick / 2, cy + half_w, z_eave),
               (cx + thick / 2, cy, z_ridge)]
    else:
        pts = [(cx - half_w, cy - thick / 2, z_eave),
               (cx + half_w, cy - thick / 2, z_eave),
               (cx, cy - thick / 2, z_ridge),
               (cx - half_w, cy + thick / 2, z_eave),
               (cx + half_w, cy + thick / 2, z_eave),
               (cx, cy + thick / 2, z_ridge)]
    m.add(pts, [(0, 2, 1), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)],
          mat=mat, smooth=False)
    # 圆窗
    cc = (cx - thick / 2 - 0.02, cy, z_eave + half_w * 0.55) if axis == "X" \
        else (cx, cy - thick / 2 - 0.02, z_eave + half_w * 0.55)
    nn = (-1, 0, 0) if axis == "X" else (0, -1, 0)
    props.board(m, cc, 0.45, 0.45, 0.03, nn, mat="CB_SeaGlass")
    m.torus(0.25, 0.03, seg=18, sides=5, mat="CB_PaintCream",
            at=cc, axis="Y" if axis == "X" else "X")
    return m


def tavern():
    """双桅酒馆：底层敞开酒 bar + 二层阳台 + 茅草顶 + 烟囱 + 吊招牌。

    本地：正面朝 -Y，x ∈ [-3.3, 3.3]，y ∈ [-2.5, 2.5]，z=0 为甲板面。
    """
    m = K.Surf()
    # 地板
    for i in range(17):
        y = -2.45 + i * 0.30
        m.plank((-3.25, y, -0.06), (3.25, y, -0.06), 0.285, 0.10,
                mat="Kit_WoodMid" if i % 3 else "Kit_WoodLight", camber=0.0)
    # 石基
    for sx in (-3.1, -1.0, 1.0, 3.1):
        flora.rock_chunk(m, (sx, 2.30, -0.15), rx=0.55, ry=0.4, rz=0.35, seed=310 + int(sx * 10))
        flora.rock_chunk(m, (sx, -2.30, -0.15), rx=0.55, ry=0.4, rz=0.35, seed=320 + int(sx * 10))
    # 柱（前后各 4 根）
    for sx in (-3.15, -1.05, 1.05, 3.15):
        for sy in (-2.35, 2.35):
            props.post(m, (sx, sy, 0.0), 5.25, r=0.15, r_top=0.12,
                       mat="Kit_WoodDark")
    # 底层墙：后墙 + 两侧（前脸敞开）
    props.plank_wall(m, (-3.15, 2.36, 0), (3.15, 2.36, 0), 0.12, 2.75,
                     width=0.20, mat="Kit_WoodMid")
    for sx in (-3.16, 3.16):
        props.plank_wall(m, (sx, -2.36, 0), (sx, 2.36, 0), 0.12, 2.75,
                         width=0.20, mat="Kit_WoodMid")
    # 侧窗
    _window(m, (-3.20, 0.6, 1.85), (-1, 0, 0), 0.85, 0.9)
    _window(m, (3.20, -0.6, 1.85), (1, 0, 0), 0.85, 0.9)
    # 后墙酒架与酒瓶
    props.plank_wall(m, (-2.8, 2.30, 0), (2.8, 2.30, 0), 2.30, 2.55, horizontal=True,
                     width=0.20, mat="Kit_WoodDark")
    for i in range(14):
        x = -2.55 + i * 0.38
        hh = 0.16 + 0.05 * (i % 3)
        m.lathe([(0.0, 0.0), (0.055, 0.01), (0.075, hh * 0.5), (0.035, hh),
                 (0.0, hh + 0.02)], seg=10, mat="CB_SeaGlass" if i % 2 else "CB_ClayDark",
                smooth=True, at=(x, 2.15, 2.56))
    # 吧台（沿后墙）
    m.plank((-2.9, 1.25, 1.10), (2.9, 1.25, 1.10), 0.72, 0.10,
            mat="Kit_WoodDark", camber=0.01)
    m.plank((-2.9, 1.52, 0.10), (2.9, 1.52, 0.10), 1.00, 0.08,
            mat="CB_PaintTealDeep", camber=0.0)
    for x in (-2.7, -1.0, 1.0, 2.7):
        m.tube([(x, 1.52, 0.02), (x, 1.52, 1.08)], 0.05, seg=5,
               mat="Kit_WoodDark", smooth=True)
    # 吧台上的杯子/酒瓶/木盘
    for i in range(5):
        m.lathe([(0.0, 0.0), (0.07, 0.01), (0.075, 0.16), (0.0, 0.17)],
                seg=10, mat="CB_CanvasCream", smooth=True,
                at=(-2.2 + i * 0.7, 1.30, 1.17))
    for i in range(2):
        m.lathe([(0.0, 0.0), (0.10, 0.02), (0.11, 0.32), (0.05, 0.38), (0.0, 0.40)],
                seg=12, mat="CB_SeaGlass", smooth=True,
                at=(-1.2 + i * 2.2, 1.28, 1.17))
    # 桶桌与长凳（室内）
    for x, y in ((-1.9, -0.4), (1.9, -0.6)):
        props.barrel(m, (x, y, 0.02), h=0.85, r=0.36)
        m.plank((x - 0.55, y, 0.86), (x + 0.55, y, 0.86), 0.62, 0.07,
                mat="Kit_WoodLight", camber=0.01)
        for s in (-1, 1):
            m.plank((x - 0.7, y + s * 0.75, 0.46), (x + 0.7, y + s * 0.75, 0.46),
                    0.28, 0.06, mat="Kit_WoodMid", camber=0.008)
            for sx in (-0.55, 0.55):
                m.tube([(x + sx, y + s * 0.75, 0.02), (x + sx, y + s * 0.75, 0.44)],
                       0.035, seg=4, mat="Kit_WoodDark", smooth=True)
        for k in range(3):
            m.lathe([(0.0, 0.0), (0.06, 0.01), (0.065, 0.13), (0.0, 0.14)],
                    seg=10, mat="CB_CanvasCream", smooth=True,
                    at=(x - 0.3 + k * 0.3, y + 0.05, 0.94))
    # 壁炉（后墙左侧）
    flora.rock_chunk(m, (-2.3, 2.10, 0.0), rx=0.55, ry=0.30, rz=1.05,
                     seed=330, mat="Kit_RockDark")
    m.disc(0.28, 0.16, z=0.36, rings=2, seg=14, mat="CB_Fire",
           at=(-2.3, 2.02, 0.0))
    m.tube([(-2.3, 1.95, 2.55), (-2.3, 1.6, 3.2), (-2.3, 1.9, 3.9)], 0.16,
           seg=8, mat="Kit_RockMid", smooth=True)
    # 二层楼板
    for i in range(16):
        y = -2.42 + i * 0.30
        m.plank((-3.25, y, 2.86), (3.25, y, 2.86), 0.285, 0.10,
                mat="Kit_WoodLight" if i % 4 else "Kit_WoodMid", camber=0.0)
    # 二层墙（前脸带阳台门+窗）
    props.plank_wall(m, (-3.15, 2.36, 2.95), (3.15, 2.36, 2.95), 2.95, 5.05,
                     width=0.20, mat="CB_PaintTeal")
    for sx in (-3.16, 3.16):
        props.plank_wall(m, (sx, -2.36, 2.95), (sx, 2.36, 2.95), 2.95, 5.05,
                         width=0.20, mat="CB_PaintTeal")
    props.plank_wall(m, (-3.15, -2.34, 2.95), (-0.9, -2.34, 2.95), 2.95, 5.05,
                     width=0.20, mat="CB_PaintTeal")
    props.plank_wall(m, (0.9, -2.34, 2.95), (3.15, -2.34, 2.95), 2.95, 5.05,
                     width=0.20, mat="CB_PaintTeal")
    _door(m, (0.0, -2.36, 3.00), (0, -1, 0), 1.15, 1.95, mat="Kit_WoodDark")
    _window(m, (-2.25, -2.40, 3.95), (0, -1, 0), 0.95, 1.0)
    _window(m, (2.25, -2.40, 3.95), (0, -1, 0), 0.95, 1.0)
    _window(m, (-3.20, 0.4, 4.0), (-1, 0, 0), 0.9, 1.0)
    # 阳台
    for i in range(12):
        x = -2.9 + i * 0.52
        m.plank((x, -3.42, 2.82), (x, -2.40, 2.82), 0.46, 0.10,
                mat="Kit_WoodMid", camber=0.0)
    for x in (-3.0, -1.0, 1.0, 3.0):
        props.post(m, (x, -3.32, 0.0), 2.86, r=0.09, r_top=0.08, mat="Kit_WoodDark")
    props.railing(m, (-3.05, -3.40, 2.92), (3.05, -3.40, 2.92), h=0.95, posts=8,
                  mat="Kit_WoodDark")
    # 晾衣绳
    m.tube([(-3.0, -3.30, 5.02), (3.0, -3.30, 5.02)], 0.014, seg=4,
           mat="Kit_Rope", smooth=True)
    for i, col in enumerate(("CB_CanvasCream", "CB_CanvasBlue", "CB_CanvasRed")):
        x = -1.8 + i * 1.6
        def fn(u, v, x=x, col=col):
            return (x + (u - 0.5) * 0.55, -3.32 - 0.04 * math.sin(u * 3.0),
                    4.98 - v * 0.62 - 0.04 * math.sin(u * math.pi))
        K.thick_surface(m, fn, 5, 7, thickness=0.015, mat=col, smooth=True)
    # 山墙
    _gable_wall(m, -3.16, 0.0, 2.45, 5.05, 7.32, axis="X", mat="CB_PaintCream", side=-1)
    _gable_wall(m, 3.16, 0.0, 2.45, 5.05, 7.32, axis="X", mat="CB_PaintCream", side=1)
    # 茅草顶
    props.thatch_roof(m, 0.0, 0.0, 8.1, 6.7, 5.10, 7.55, ridge_axis="X",
                      overhang=0.65, seed=71)
    # 烟囱
    m.lathe([(0.0, 0.0), (0.42, 0.0), (0.38, 1.4), (0.34, 2.6), (0.30, 3.1), (0.0, 3.1)],
            seg=18, mat="Kit_RockMid", smooth=True, at=(2.35, 1.65, 0.0))
    m.tube([(2.35, 1.65, 3.1), (2.35, 1.65, 5.2), (2.28, 1.55, 7.85)], 0.34,
           seg=16, mat="Kit_RockMid", smooth=True)
    m.lathe([(0.0, 0.0), (0.46, 0.0), (0.40, 0.18), (0.0, 0.18)], seg=16,
            mat="Kit_RockDark", smooth=True, at=(2.28, 1.55, 7.85))
    for i in range(7):
        t = i / 6.0
        m.sphere(0.19 - 0.012 * i,
                 at=(2.28 + 0.24 * math.sin(t * 4.2) + 0.10 * t,
                     1.55 + 0.14 * math.cos(t * 3.1), 8.15 + t * 1.55),
                 seg=10, rings=6, mat="CB_Smoke", smooth=True)
    # 招牌支架
    m.tube([(2.95, -2.55, 4.15), (3.55, -2.85, 4.15)], 0.05, seg=5,
           mat="Kit_WoodDark", smooth=True)
    for s in (-1, 1):
        m.tube([(3.35 + s * 0.25, -2.78, 4.15), (3.35 + s * 0.25, -2.78, 3.95)],
               0.012, seg=3, mat="Kit_Rope", smooth=True)
    props.board(m, (3.35, -2.80, 3.55), 1.5, 0.62, 0.07, (0, -1, 0),
                mat="Kit_WoodDark", trim_mat="CB_PaintCream")
    # 门口灯笼与长凳
    for x in (-2.7, 2.7):
        props.lantern(m, (x, -2.62, 3.25), size=0.27, hang=0.36)
    m.plank((-2.7, -2.85, 0.46), (-1.2, -2.85, 0.46), 0.30, 0.07,
            mat="Kit_WoodMid", camber=0.008)
    for x in (-2.5, -1.4):
        m.tube([(x, -2.85, 0.02), (x, -2.85, 0.44)], 0.035, seg=4,
               mat="Kit_WoodDark", smooth=True)
    # 门口货堆
    props.barrel(m, (-3.9, -1.8, 0.02), h=0.86, r=0.32)
    props.barrel(m, (3.9, -1.3, 0.02), h=0.76, r=0.28)
    props.crate(m, (3.7, -2.4, 0.02), 0.66, 0.52, 0.58, mat="Kit_WoodLight")
    props.crate(m, (-3.8, 0.4, 0.02), 0.72, 0.58, 0.62, mat="Kit_WoodMid")
    flora.bird(m, (2.1, -3.42, 3.90), scale=0.55, yaw=2.6, flying=False,
               body_mat="CB_CanvasRed", wing_mat="CB_CanvasBlue",
               beak_mat="CB_FruitYellow", seed=893)
    return m


def shop():
    """杂货铺「锚与绳」：单层 + 阁楼，开敞前脸，绳圈/灯笼/工具。"""
    m = K.Surf()
    for i in range(12):
        y = -1.65 + i * 0.30
        m.plank((-2.15, y, -0.05), (2.15, y, -0.05), 0.285, 0.09,
                mat="Kit_WoodMid", camber=0.0)
    for sx in (-2.05, 2.05):
        for sy in (-1.65, 1.65):
            props.post(m, (sx, sy, 0.0), 3.25, r=0.12, r_top=0.10,
                       mat="Kit_WoodDark")
    # 后墙 + 侧墙
    props.plank_wall(m, (-2.05, 1.66, 0), (2.05, 1.66, 0), 0.10, 3.10,
                     width=0.19, mat="CB_PaintCream")
    for sx in (-2.06, 2.06):
        props.plank_wall(m, (sx, -1.66, 0), (sx, 1.66, 0), 0.10, 3.10,
                         width=0.19, mat="CB_PaintCream")
    # 前脸：只做半高柜台
    m.plank((-2.05, -1.55, 1.05), (2.05, -1.55, 1.05), 0.62, 0.10,
            mat="Kit_WoodLight", camber=0.01)
    m.plank((-2.05, -1.72, 0.15), (2.05, -1.72, 0.15), 0.80, 0.07,
            mat="CB_PaintTealDeep", camber=0.0)
    for x in (-1.9, -0.6, 0.6, 1.9):
        m.tube([(x, -1.60, 0.02), (x, -1.60, 1.04)], 0.04, seg=4,
               mat="Kit_WoodDark", smooth=True)
    # 内侧货架
    for z, mat in ((1.55, "Kit_WoodMid"), (2.15, "Kit_WoodMid")):
        m.plank((-1.9, 1.42, z), (1.9, 1.42, z), 0.45, 0.06, mat=mat, camber=0.0)
    for i in range(9):
        x = -1.65 + i * 0.42
        hh = 0.22 + 0.05 * (i % 3)
        m.lathe([(0.0, 0.0), (0.07, 0.01), (0.08, hh), (0.0, hh + 0.02)],
                seg=10, mat="CB_SeaGlass" if i % 2 else "CB_Clay", smooth=True,
                at=(x, 1.35, 1.60))
    # 绳圈与灯笼挂货
    for i in range(4):
        props.rope_coil(m, (-1.7 + i * 0.7, 1.45, 2.18), r=0.20)
    for i in range(3):
        props.lantern(m, (-1.5 + i * 1.1, 1.30, 2.95), size=0.22, hang=0.32)
    # 柜台上的货
    props.rope_coil(m, (-1.55, -1.42, 1.12), r=0.24)
    props.crab_pot(m, (0.2, -1.42, 1.12), r=0.28, h=0.32)
    m.lathe([(0.0, 0.0), (0.16, 0.02), (0.18, 0.28), (0.10, 0.34), (0.0, 0.36)],
            seg=14, mat="CB_Clay", smooth=True, at=(1.35, -1.42, 1.12))
    # 前脸上部与阁楼小窗
    props.plank_wall(m, (-2.05, -1.66, 0), (2.05, -1.66, 0), 2.25, 3.10,
                     width=0.19, mat="CB_PaintCream")
    _window(m, (0.0, -1.74, 2.68), (0, -1, 0), 0.8, 0.62)
    # 山墙与屋顶
    _gable_wall(m, -2.06, 0.0, 1.85, 3.10, 4.60, axis="X", mat="CB_PaintCream", side=-1)
    _gable_wall(m, 2.06, 0.0, 1.85, 3.10, 4.60, axis="X", mat="CB_PaintCream", side=1)
    props.thatch_roof(m, 0.0, 0.0, 5.6, 4.7, 3.15, 4.85, ridge_axis="X",
                      overhang=0.55, seed=81)
    # 招牌
    props.board(m, (0.0, -2.20, 3.05), 2.0, 0.55, 0.07, (0, -1, 0),
                mat="CB_PaintTealDeep", trim_mat="CB_PaintCream")
    m.tube([(-0.7, -2.10, 3.35), (-0.7, -2.10, 3.32)], 0.01, seg=3,
           mat="Kit_Rope", smooth=True)
    # 门口货堆：桶/箱/绳/蟹笼
    props.barrel(m, (-2.7, -1.2, 0.02), h=0.82, r=0.30)
    props.barrel(m, (2.6, -1.4, 0.02), h=0.70, r=0.26)
    props.crate(m, (2.45, -0.2, 0.02), 0.70, 0.55, 0.62, mat="Kit_WoodLight")
    props.rope_coil(m, (-2.5, 0.5, 0.02), r=0.30)
    props.crab_pot(m, (-2.6, 1.3, 0.02), r=0.30, h=0.38)
    # 门口吊灯
    for x in (-1.7, 1.7):
        props.lantern(m, (x, -1.90, 2.55), size=0.24, hang=0.32)
    return m


def build_buildings():
    """返回 (对象列表, 文字对象列表)；对象已按摆位落到市场坐标。"""
    objs = []
    texts = []
    placements = [
        ("CoralBay_Tavern", tavern, (-7.6, 1.9), math.pi / 2),
        ("CoralBay_Shop", shop, (4.7, 4.2), 0.0),
    ]
    for name, fn, (cx, cy), yaw in placements:
        m = fn()
        obj = m.to_object(name)
        K.finish(obj, weld=True, smooth_all=False)
        mtx = Matrix.Translation((cx, cy, 0.0)) @ Matrix.Rotation(yaw, 4, "Z")
        obj.matrix_world = mtx @ obj.matrix_world
        objs.append(obj)
        if name.endswith("Tavern"):
            t = K.text_object("SALTY  RUM", size=0.30, mat="CB_PaintCream",
                              extrude=0.015, bevel=0.004)
            t.matrix_world = mtx @ Matrix.Translation((3.35, -2.86, 3.52)) \
                @ Matrix.Rotation(math.pi / 2, 4, "X")
            texts.append(t)
        else:
            t = K.text_object("ANCHOR & ROPE", size=0.22, mat="CB_PaintCream",
                              extrude=0.012, bevel=0.003)
            t.matrix_world = mtx @ Matrix.Translation((0.0, -2.26, 3.02)) \
                @ Matrix.Rotation(math.pi / 2, 4, "X")
            texts.append(t)
    return objs, texts
