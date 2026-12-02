# -*- coding: utf-8 -*-
"""coralbay/mod_watch.py —— 望楼岛：高浮礁岛 + 吊脚瞭望塔 + 信号火 + 断桥。

参考图：docs/images/coral-bay/ref/sot-fort-night.jpg（礁岛高台/火盆）、
island-cartoon-3d.png（浮空岛高差）、thatched-palapa（小顶棚）。
"""

import math
import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kit_common as K
import flora
import props

TAU = math.pi * 2.0

#: 世界摆位：高于主岛 3 m，东北方向。
PLACE = (23.0, 10.0, 3.0)


def tower(m):
    """四腿瞭望塔：平台 4.9 m、茅草小顶、信号火、旗杆、铜钟、望远镜、梯子。"""
    half = 1.15
    h_leg = 5.0
    for sx in (-1, 1):
        for sy in (-1, 1):
            props.post(m, (sx * half, sy * half, 0.0), h_leg, r=0.14, r_top=0.11,
                       mat="Kit_WoodDark", bend=(sx * 0.06, sy * 0.06))
    # 横档与斜撑
    for z in (1.4, 2.8, 4.2):
        for s in (-1, 1):
            m.tube([(-half, s * half, z), (half, s * half, z)], 0.045, seg=5,
                   mat="Kit_WoodDark", smooth=True)
            m.tube([(s * half, -half, z), (s * half, half, z)], 0.045, seg=5,
                   mat="Kit_WoodDark", smooth=True)
    for z0, z1 in ((0.2, 1.4), (1.4, 2.8), (2.8, 4.2)):
        for sx in (-1, 1):
            m.tube([(sx * half, -half, z0), (sx * half, half, z1)], 0.032, seg=4,
                   mat="Kit_WoodMid", smooth=True)
    # 平台
    for i in range(7):
        y = -1.55 + i * 0.52
        m.plank((-1.75, y, 4.86), (1.75, y, 4.86), 0.48, 0.10,
                mat="Kit_WoodMid" if i % 2 else "Kit_WoodLight", camber=0.0)
    m.torus(2.0, 0.07, seg=28, sides=6, mat="Kit_WoodDark",
            at=(0, 0, 4.90), squash=0.5)
    # 围栏
    for i in range(12):
        a = TAU * i / 12.0
        p = (math.cos(a) * 1.78, math.sin(a) * 1.78, 4.94)
        m.tube([p, (p[0], p[1], p[2] + 0.78)], 0.035, seg=5,
               mat="Kit_WoodDark", smooth=True)
    ring = [(math.cos(TAU * i / 30.0) * 1.78, math.sin(TAU * i / 30.0) * 1.78, 5.72)
            for i in range(31)]
    m.tube(ring, 0.045, seg=6, mat="Kit_WoodDark", smooth=True)
    # 储物角小顶（不压信号火）
    for sx, sy in ((0.30, 0.30), (1.55, 0.30), (1.55, 1.55)):
        m.tube([(sx, sy, 5.00), (sx, sy, 6.10)], 0.055, seg=5,
               mat="Kit_WoodDark", smooth=True)
    props.thatch_roof(m, 0.95, 0.95, 2.35, 2.15, 6.02, 6.62, ridge_axis="X",
                      overhang=0.35, seed=210)
    # 信号火：外挑平台，火口朝天
    for s in (-0.45, 0.45):
        m.tube([(1.45, s, 4.90), (2.55, s, 4.90)], 0.055, seg=5,
               mat="Kit_WoodDark", smooth=True)
        m.tube([(1.55, s, 4.35), (2.45, s, 4.90)], 0.035, seg=4,
               mat="Kit_WoodDark", smooth=True)
    for i in range(4):
        y = -0.55 + (i - 1.5) * 0.26
        m.plank((1.75, y, 4.86), (2.55, y, 4.86), 0.24, 0.08,
                mat="Kit_WoodMid", camber=0.0)
    for s in (-0.55, 0.55):
        for x in (1.80, 2.48):
            m.tube([(x, s, 4.94), (x, s, 5.52)], 0.025, seg=4,
                   mat="Kit_WoodDark", smooth=True)
    m.tube([(1.80, -0.55, 5.50), (2.48, -0.55, 5.50)], 0.025, seg=4,
           mat="Kit_WoodDark", smooth=True)
    m.lathe([(0.0, 0.0), (0.34, 0.02), (0.42, 0.22), (0.40, 0.34), (0.0, 0.36)],
            seg=16, mat="Kit_Brass", smooth=True, at=(2.12, 0.0, 4.94))
    for i in range(9):
        a = TAU * i / 9.0
        m.sphere(0.09, at=(2.12 + math.cos(a) * 0.20, math.sin(a) * 0.20, 5.34),
                 seg=8, rings=5, mat="CB_Fire" if i % 3 else "CB_Ember", smooth=True)
    for i in range(8):
        t = i / 7.0
        m.sphere(0.17 - 0.010 * i,
                 at=(2.12 + 0.22 * math.sin(t * 4.5) + 0.12 * t,
                     0.16 * math.cos(t * 3.2),
                     5.55 + t * 1.75), seg=10, rings=6,
                 mat="CB_Smoke", smooth=True)
    # 旗杆与旗
    m.tube([(0.0, 0.0, 6.55), (0.0, 0.0, 9.0)], 0.06, seg=6,
           mat="Kit_WoodDark", smooth=True)
    for k in range(6):
        z0 = 8.9 - k * 0.20
        props.flag(m, (0.0, 0.0, z0), (0.0, 0.0, z0 - 0.18),
                   (0.9, 0.0, z0 - 0.10), mat="CB_CanvasRed")
    m.sphere(0.08, at=(0, 0, 9.02), seg=10, rings=6, mat="Kit_Brass", smooth=True)
    # 铜钟
    m.lathe([(0.0, 0.0), (0.26, 0.03), (0.22, 0.22), (0.15, 0.31), (0.0, 0.33)],
            seg=18, mat="Kit_Brass", smooth=True, at=(0.0, 1.10, 5.95))
    m.tube([(0.0, 1.10, 6.30), (0.0, 1.10, 6.10)], 0.02, seg=4,
           mat="Kit_Rope", smooth=True)
    # 望远镜三脚架
    for i in range(3):
        a = TAU * i / 3.0
        m.tube([(0.55 + math.cos(a) * 0.28, 0.55 + math.sin(a) * 0.28, 4.95),
                (0.55, 0.55, 5.55)], 0.025, seg=4, mat="Kit_WoodDark", smooth=True)
    m.tube([(0.15, 0.55, 5.60), (0.70, 0.55, 5.62), (1.05, 0.55, 5.66)],
           [0.05, 0.06, 0.08], seg=8, mat="Kit_Brass", smooth=True)
    # 梯子（从地面斜靠平台）
    a0 = Vector((1.65, -1.55, 0.02))
    a1 = Vector((1.55, -1.55, 4.90))
    for s in (-0.22, 0.22):
        m.tube([a0 + Vector((0, s, 0)), a1 + Vector((0, s, 0))], 0.035, seg=5,
               mat="Kit_WoodDark", smooth=True)
    for k in range(15):
        t = k / 14.0
        p = a0.lerp(a1, t)
        m.tube([p + Vector((0, -0.22, 0)), p + Vector((0, 0.22, 0))], 0.022,
               seg=4, mat="Kit_WoodMid", smooth=True)
    # 平台上的箱子与灯
    props.crate(m, (-1.05, 0.55, 4.98), 0.55, 0.42, 0.48, mat="Kit_WoodLight")
    props.barrel(m, (1.05, 0.75, 4.98), h=0.60, r=0.22)
    props.lantern(m, (-1.35, -1.35, 6.10), size=0.24, hang=0.32)
    # 栏杆海鸥与鹦鹉
    flora.bird(m, (1.40, 0.55, 5.74), scale=1.0, yaw=2.4, flying=False,
               body_mat="CB_ShellCream", wing_mat="Kit_RockLight",
               beak_mat="CB_FruitYellow", seed=890)
    flora.bird(m, (-1.30, 0.90, 5.74), scale=1.0, yaw=-0.8, flying=False,
               body_mat="CB_ShellCream", wing_mat="Kit_RockLight",
               beak_mat="CB_FruitYellow", seed=891)
    return m


def broken_bridge(m):
    """断桥：从望楼岛西缘伸向主岛，半截塌落。"""
    y = 0.6
    z0 = 0.55
    # 两根主绳（左半 intact，右半断开下垂）
    for s in (-0.9, 0.9):
        pts = []
        for k in range(9):
            t = k / 8.0
            x = -3.3 - t * 4.8
            zz = z0 - 1.7 * t - 0.55 * math.sin(t * math.pi)
            pts.append((x, y + s, zz))
        m.tube(pts, 0.050, seg=5, mat="Kit_Rope", smooth=True)
        # 断头垂下的绳
        m.tube([pts[-1], (pts[-1][0] - 0.1, pts[-1][1] + s * 0.25,
                          pts[-1][2] - 1.4), (pts[-1][0] + 0.2, pts[-1][1] + s * 0.5,
                                             pts[-1][2] - 2.4)],
               0.026, seg=5, mat="Kit_Rope", smooth=True)
    # 半截桥板
    for k in range(5):
        x = -3.55 - k * 0.62
        t = (x + 3.3) / -4.8
        zz = z0 - 1.7 * abs(t) - 0.55 * math.sin(abs(t) * math.pi)
        m.plank((x, y - 0.95, zz), (x, y + 0.95, zz), 0.52, 0.065,
                mat="Kit_WoodMid" if k % 2 else "Kit_WoodDark", camber=0.0)
        # 悬吊细绳
        for s in (-0.9, 0.9):
            m.tube([(x, y + s, zz + 0.30), (x, y + s, zz + 0.02)], 0.008,
                   seg=3, mat="Kit_Rope", smooth=True)
    # 岛缘桥桩 + 手绳
    for s in (-0.9, 0.9):
        props.post(m, (-3.15, y + s, 0.02), 3.3, r=0.13, r_top=0.10,
                   mat="Kit_WoodDark")
        pts = []
        for k in range(9):
            t = k / 8.0
            pts.append((-3.3 - t * 4.8, y + s * 1.05,
                        1.45 - 1.7 * t - 0.55 * math.sin(t * math.pi)))
        m.tube(pts, 0.028, seg=4, mat="Kit_Rope", smooth=True)
        for k in range(5):
            t = k / 4.0
            xx = -3.4 - t * 4.3
            m.tube([(xx, y + s, 0.55 - 1.7 * t - 0.55 * math.sin(t * math.pi)),
                    (xx, y + s * 1.05, 1.45 - 1.7 * t - 0.55 * math.sin(t * math.pi))],
                   0.010, seg=3, mat="Kit_Rope", smooth=True)
    # 主岛侧断桩（单独建在断桥末端附近）
    props.post(m, (-10.8, y, -2.95), 2.2, r=0.12, r_top=0.10, mat="Kit_WoodDark")
    m.tube([(-10.8, y, -0.85), (-10.5, y + 0.4, -1.2),
            (-10.2, y + 0.7, -2.2)], 0.025, seg=4, mat="Kit_Rope", smooth=True)
    return m


def keeper_shack(m):
    """守塔人小屋：2.6×2.2 m 吊脚棚 + 茅草顶 + 门口吊床。"""
    cx, cy = -3.9, -2.4
    for sx in (-1.3, 1.3):
        for sy in (-1.1, 1.1):
            props.post(m, (cx + sx, cy + sy, 0.02), 2.25, r=0.09, r_top=0.075,
                       mat="Kit_WoodDark")
    props.plank_wall(m, (cx - 1.3, cy + 1.1, 0), (cx + 1.3, cy + 1.1, 0), 0.10, 2.20,
                     width=0.18, mat="Kit_WoodMid")
    for sx in (-1.3, 1.3):
        props.plank_wall(m, (cx + sx, cy - 1.1, 0), (cx + sx, cy + 1.1, 0), 0.10, 2.20,
                         width=0.18, mat="Kit_WoodMid")
    # 前脸半墙 + 门洞
    props.plank_wall(m, (cx - 1.3, cy - 1.1, 0), (cx - 0.45, cy - 1.1, 0), 0.10, 2.20,
                     width=0.18, mat="CB_PaintTeal")
    props.plank_wall(m, (cx + 0.45, cy - 1.1, 0), (cx + 1.3, cy - 1.1, 0), 0.10, 2.20,
                     width=0.18, mat="CB_PaintTeal")
    props.thatch_roof(m, cx, cy, 3.4, 3.0, 2.22, 3.05, ridge_axis="X",
                      overhang=0.4, seed=215)
    props.barrel(m, (cx + 1.75, cy - 1.3, 0.02), h=0.68, r=0.25)
    props.crate(m, (cx - 1.85, cy - 1.1, 0.02), 0.62, 0.48, 0.52, mat="Kit_WoodLight")
    # 吊床
    a = Vector((cx + 1.9, cy + 1.6, 1.35))
    b = Vector((cx - 0.2, cy + 1.9, 1.35))
    for s in (-1, 1):
        p0 = a if s < 0 else b
        p1 = b if s < 0 else a
        m.tube([p0, p1], 0.015, seg=4, mat="Kit_Rope", smooth=True)
    def hammock_fn(u, v):
        p = a.lerp(b, u)
        p.z -= 0.42 * math.sin(math.pi * u) * math.sin(math.pi * v)
        p += Vector((0, 0, 0)) + Vector((0, 0.4 * (v - 0.5), 0))
        return p
    K.thick_surface(m, hammock_fn, 10, 4, thickness=0.02, mat="CB_CanvasCream",
                    smooth=True)
    # 小屋屋顶鹦鹉
    flora.bird(m, (cx + 0.6, cy - 0.2, 3.05), scale=0.55, yaw=0.7, flying=False,
               body_mat="CB_CanvasRed", wing_mat="CB_CanvasBlue",
               beak_mat="CB_FruitYellow", seed=892)
    # 踏石
    for i in range(5):
        m.disc(0.32, 0.24, z=0.04, rings=2, seg=10,
               mat="Kit_RockLight" if i % 2 else "Kit_RockMid",
               at=(cx + 1.6 + i * 0.62, cy + 1.9 - i * 0.16, 0.0))
    return m


def build_watch():
    body, rim, rings = K.rock_island("CoralBay_WatchRock", 6.8, 5.6, depth=6.6,
                                     seed=31, seg=88, levels=18, lean=(0.25, 0.15))
    K.displace(body, amp=0.24, freq=0.55, seed=33, z_max=-0.3)
    K.smooth_obj(body)
    K.band_materials(body, [(-0.3, -1.8, "CB_RockSun"),
                            (-1.8, -4.0, "CB_RockWarm"),
                            (-4.0, -7.0, "CB_RockShade")],
                     seed=35, speckle=0.09, speckle_mat="CB_RockShade")
    roll_m = K.Surf()
    K.rim_roll(roll_m, rim, radius=0.30, z=0.02, mat="CB_RockSun")
    roll = roll_m.to_object("CoralBay_WatchRim")
    K.finish(roll, subsurf=1, smooth_all=True)
    top = K.island_top("CoralBay_WatchTop", rim, patches=0)

    m = K.Surf()
    tower(m)
    broken_bridge(m)
    keeper_shack(m)
    # 岛上植被/珊瑚/杂物
    flora.palm(m, (-4.6, 3.3, 0.03), height=4.8, lean=(-1.0, 0.6), fronds=10,
               seed=220)
    flora.palm(m, (3.8, -3.6, 0.03), height=4.2, lean=(0.9, -0.7), fronds=9,
               seed=221)
    flora.fern(m, (2.8, 3.6, 0.02), size=1.0, seed=222)
    flora.fern(m, (-2.6, -4.2, 0.02), size=0.9, seed=223)
    for i in range(10):
        a = TAU * i / 10.0
        flora.grass_tuft(m, (math.cos(a) * 4.2, math.sin(a) * 3.4, 0.02),
                         size=0.5, seed=230 + i)
    flora.coral_cluster(m, (-5.0, -1.0, 0.10), size=1.0, seed=240)
    flora.coral_cluster(m, (5.2, 1.2, 0.10), size=0.9, seed=241)
    props.crate(m, (-2.0, -3.4, 0.02), 0.7, 0.55, 0.6, mat="Kit_WoodLight")
    props.barrel(m, (-2.8, -3.5, 0.02), h=0.8, r=0.30)
    props.rope_coil(m, (2.2, -2.0, 0.02), r=0.28)
    # 崖壁珊瑚
    for k in range(2, 9, 2):
        ring = rings[k]
        for i in range(0, len(ring), 9):
            p = ring[i]
            if math.cos(math.atan2(p[1], p[0])) < -0.4:
                continue
            flora.rock_chunk(m, (p[0] * 1.02, p[1] * 1.02, p[2]),
                             rx=0.55, ry=0.45, rz=0.3, seed=250 + k * 10 + i)
            flora.coral_cluster(m, (p[0] * 1.02, p[1] * 1.02, p[2] + 0.2),
                                size=0.75, seed=260 + k * 10 + i)
    obj = m.to_object("CoralBay_WatchTower")
    K.finish(obj, weld=True, smooth_all=True)
    for o in (body, roll, top, obj):
        o.location.x += PLACE[0]
        o.location.y += PLACE[1]
        o.location.z += PLACE[2]
    return [body, roll, top, obj], rim


def main():
    K.reset_scene()
    objs, rim = build_watch()
    K.stats(objs, "CoralBay_Watch")
    K.preview(objs, os.path.join(K.WORK_DIR, "watch_check.jpg"),
              cam=(14, -16, 12), target=(PLACE[0] - 3, PLACE[1], 4.0),
              res=(900, 640), samples=28)


if __name__ == "__main__":
    main()
