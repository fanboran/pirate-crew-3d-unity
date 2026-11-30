# -*- coding: utf-8 -*-
"""mech_kit2.py —— 机械视觉语言样板 v2：大尺度海港 + 坦克/APC + 更多标准件。

口径：2:1 等距、现代超合金微缩沙盘；胖、圆、厚、油亮、干净；平顶/厚倒角，禁圆拱。
镜头按游戏战斗相机：1 艺术像素 = 1/24 m（可见 22.5 m 高）。
单位 2.0321 m；主平台 22×16 m、下平台 12×10 m、高台 8×8 m；间距 8～9 m。
"""

import math

import bpy
from mathutils import Vector

import kit_common as K
import mech_kit as MK
from mech_kit import (bevel_box, plate, frame_rect, rivet, hex_bolt, seam,
                      hazard_plate, hazard_plate_oriented, wall_frame,
                      vent_panel, pipe_run, railing, ladder)

TAU = math.pi * 2.0


def _obj(m, name, at, yaw=0.0, smooth=False):
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=smooth)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


# ---------------------------------------------------------------------------
# 建筑
# ---------------------------------------------------------------------------
def part_workshop(name="Mech_Workshop", at=(0, 0, 0), yaw=0.0):
    """8×5 胖平顶车间：蓝烤漆墙 + 红女儿墙 + 奶油门框 + 卷帘门 + 屋面机组。"""
    m = K.Surf()
    bevel_box(m, (8.4, 5.4, 0.35), (0, 0, 0.0), 0.10, "ME_Gunmetal")
    bevel_box(m, (7.6, 4.6, 4.6), (0, 0, 0.35), 0.18, "ME_Blue")
    # 横向色带
    for z, col in ((0.72, "ME_Red"), (4.35, "ME_Cream")):
        bevel_box(m, (7.7, 4.7, 0.20), (0, 0, z), 0.05, col)
    # 竖向护角
    for sx in (-3.72, 3.72):
        for sy in (-2.22, 2.22):
            bevel_box(m, (0.24, 0.24, 4.3), (sx, sy, 0.40), 0.05, "ME_SilverDark")
            for z in (0.8, 2.2, 3.8):
                rivet(m, (sx, sy, z), 0.09, "ME_Silver")
    # 正面卷帘门（-Y）
    bevel_box(m, (3.55, 0.12, 3.65), (0, -2.28, 0.35), 0.04, "ME_Black")
    bevel_box(m, (3.25, 0.10, 3.40), (0, -2.33, 0.45), 0.03, "ME_Yellow")
    for i in range(9):
        z = 0.60 + i * 0.36
        bevel_box(m, (3.05, 0.03, 0.06), (0, -2.39, z), 0.012, "ME_SilverDark")
    wall_frame(m, 3.75, 4.00, (0, -2.36, 2.25), (0, -1, 0), 0.18, 0.16, "ME_Cream")
    bevel_box(m, (4.20, 1.10, 0.16), (0, -2.70, 4.20), 0.05, "ME_SilverDark")
    for s in (-1, 1):
        m.tube([(s * 1.55, -2.30, 3.55), (s * 1.55, -3.10, 4.12)], 0.08, seg=5,
               mat="ME_Silver", smooth=True)
    hazard_plate_oriented(m, 3.60, 0.26, (0, -2.42, 0.12), (0, -1, 0), stripe=0.22)
    # 编号牌
    bevel_box(m, (1.85, 0.07, 0.80), (0, -2.34, 4.62), 0.025, "ME_Cream")
    MK._digit_7seg(m, -0.45, 4.86, 0.34, 0.34, 0b0111111, "ME_Black", 0.11, -2.40)
    MK._digit_7seg(m, 0.45, 4.86, 0.34, 0.34, 0b0000111, "ME_Black", 0.11, -2.40)
    # 侧窗（+X）
    for i in range(3):
        y = -1.35 + i * 1.35
        bevel_box(m, (0.09, 1.00, 0.78), (3.82, y, 2.55), 0.025, "ME_Glass")
        wall_frame(m, 1.10, 0.88, (3.84, y, 2.55), (1, 0, 0), 0.11, 0.11, "ME_Cream")
    # 背面格栅/管
    vent_panel(m, 1.10, 0.80, (-1.20, 2.31, 2.60), normal=(0, 1, 0), slats=5)
    vent_panel(m, 0.80, 0.60, (1.60, 2.31, 1.40), normal=(0, 1, 0), slats=4)
    pipe_run(m, [(-3.20, 2.34, 0.40), (-3.20, 2.34, 4.10), (-2.20, 2.34, 4.10)],
             r=0.12, mat="ME_Silver", flanges=True)
    pipe_run(m, [(3.20, 2.34, 0.40), (3.20, 2.34, 2.30)], r=0.10,
             mat="ME_Orange", flanges=True)
    # 屋面
    bevel_box(m, (8.0, 5.0, 0.25), (0, 0, 4.95), 0.06, "ME_SilverDark")
    for s in (-1, 1):
        bevel_box(m, (8.05, 0.30, 0.48), (0, s * 2.32, 5.20), 0.07, "ME_Red")
        bevel_box(m, (0.30, 5.05, 0.48), (s * 3.85, 0, 5.20), 0.07, "ME_Red")
    bevel_box(m, (1.80, 1.30, 0.65), (-1.30, 0.80, 5.20), 0.07, "ME_Cream")
    vent_panel(m, 1.10, 0.70, (-1.30, 0.80, 5.86), normal=(0, 0, 1), slats=4)
    m.lathe([(0.0, 0.0), (0.34, 0.02), (0.36, 0.18), (0.26, 0.26), (0.0, 0.28)],
            seg=16, mat="ME_Silver", smooth=True, at=(1.30, 0.80, 5.20))
    m.torus(0.36, 0.045, seg=16, sides=5, mat="ME_Glow", at=(1.30, 0.80, 5.36),
            squash=0.6)
    # 屋顶小管 + 航标
    m.tube([(2.90, 1.70, 5.20), (2.90, 1.70, 6.40)], 0.05, seg=6,
           mat="ME_SilverDark", smooth=True)
    m.sphere(0.11, at=(2.90, 1.70, 6.45), seg=10, rings=6, mat="ME_Glow", smooth=True)
    return _obj(m, name, at, yaw)


def part_tower(name="Mech_Tower", at=(0, 0, 0), yaw=0.0):
    """4×4 控制塔：奶油基座 + 玻璃带 + 蓝机房 + 红顶 + 天线；总高约 8.8 m。"""
    m = K.Surf()
    bevel_box(m, (4.5, 4.5, 0.40), (0, 0, 0.0), 0.10, "ME_Gunmetal")
    bevel_box(m, (3.7, 3.7, 3.4), (0, 0, 0.40), 0.16, "ME_Cream")
    for z, col in ((0.85, "ME_Blue"), (3.10, "ME_Red")):
        bevel_box(m, (3.8, 3.8, 0.18), (0, 0, z), 0.04, col)
    # 基座门 + 窗
    bevel_box(m, (1.35, 0.10, 2.20), (0, -1.87, 0.42), 0.03, "ME_Glass")
    wall_frame(m, 1.50, 2.35, (0, -1.90, 1.50), (0, -1, 0), 0.14, 0.12, "ME_Yellow")
    for sx in (-1.05, 0.0, 1.05):
        bevel_box(m, (0.50, 0.08, 0.62), (sx, -1.87, 2.95), 0.02, "ME_Glass")
        wall_frame(m, 0.58, 0.70, (sx, -1.90, 2.95), (0, -1, 0), 0.09, 0.08, "ME_Glow")
    # 阳台 + 玻璃带
    bevel_box(m, (4.25, 4.25, 0.18), (0, 0, 3.80), 0.05, "ME_SilverDark")
    railing(m, (-2.05, -2.05, 3.98), (2.05, -2.05, 3.98), h=0.82)
    railing(m, (2.05, -2.05, 3.98), (2.05, 2.05, 3.98), h=0.82)
    bevel_box(m, (3.30, 3.30, 1.15), (0, 0, 3.98), 0.08, "ME_Glass")
    for s in (-1, 1):
        bevel_box(m, (3.34, 0.10, 1.20), (0, s * 1.63, 4.00), 0.03, "ME_Silver")
        bevel_box(m, (0.10, 3.34, 1.20), (s * 1.63, 0, 4.00), 0.03, "ME_Silver")
    # 蓝机房 + 红顶
    bevel_box(m, (3.05, 3.05, 1.85), (0, 0, 5.13), 0.12, "ME_Blue")
    bevel_box(m, (3.10, 3.10, 0.18), (0, 0, 5.55), 0.04, "ME_Cream")
    vent_panel(m, 0.85, 0.60, (1.55, 0.55, 5.85), normal=(1, 0, 0), slats=4)
    vent_panel(m, 0.85, 0.60, (-1.55, -0.55, 5.65), normal=(-1, 0, 0), slats=4)
    bevel_box(m, (3.85, 3.85, 0.40), (0, 0, 6.98), 0.08, "ME_Red")
    # 屋面设备 + 天线
    bevel_box(m, (1.20, 1.00, 0.45), (-0.70, 0.45, 7.38), 0.06, "ME_Cream")
    m.lathe([(0.0, 0.0), (0.26, 0.02), (0.28, 0.12), (0.20, 0.18), (0.0, 0.20)],
            seg=14, mat="ME_Silver", smooth=True, at=(0.95, -0.55, 7.38))
    m.tube([(-1.20, 1.10, 7.38), (-1.20, 1.10, 8.85)], 0.06, seg=6,
           mat="ME_SilverDark", smooth=True)
    m.sphere(0.11, at=(-1.20, 1.10, 8.90), seg=10, rings=6, mat="ME_Glow", smooth=True)
    return _obj(m, name, at, yaw)


def part_gate(name="Mech_Gate", at=(0, 0, 0), yaw=0.0):
    """5.4×1.2×5.1 平顶门楼：双柱 + 平过梁 + 警示条 + 信号灯；净宽约 3.4 m。"""
    m = K.Surf()
    for s in (-1, 1):
        bevel_box(m, (0.95, 1.20, 4.35), (s * 2.20, 0, 0.0), 0.09, "ME_Cream")
        bevel_box(m, (1.05, 1.30, 0.35), (s * 2.20, 0, 0.0), 0.05, "ME_Gunmetal")
        bevel_box(m, (1.02, 1.27, 0.60), (s * 2.20, 0, 3.90), 0.05, "ME_Red")
        hazard_plate_oriented(m, 0.65, 1.70, (s * 2.20, -0.62, 1.45), (0, -1, 0),
                              stripe=0.20)
        m.sphere(0.10, at=(s * 2.20, -0.66, 4.62), seg=10, rings=6,
                 mat="ME_Glow", smooth=True)
    bevel_box(m, (5.40, 1.20, 0.70), (0, 0, 4.35), 0.09, "ME_Blue")
    bevel_box(m, (5.45, 1.25, 0.16), (0, 0, 5.00), 0.04, "ME_Red")
    bevel_box(m, (2.50, 0.08, 0.62), (0, -0.64, 4.45), 0.025, "ME_Cream")
    hazard_plate_oriented(m, 5.20, 0.22, (0, -0.66, 4.05), (0, -1, 0), stripe=0.20)
    return _obj(m, name, at, yaw)


# ---------------------------------------------------------------------------
# 工业件
# ---------------------------------------------------------------------------
def part_pipe_rack(name="Mech_PipeRack", at=(0, 0, 0), yaw=0.0):
    """4.4×1.2×2.5 管架：立柱 + 横梁 + 三层法兰管 + 阀门。"""
    m = K.Surf()
    for sx in (-1.95, 1.95):
        for sy in (-0.42, 0.42):
            bevel_box(m, (0.22, 0.22, 2.35), (sx, sy, 0.0), 0.04, "ME_SilverDark")
    for z in (0.85, 1.55, 2.25):
        bevel_box(m, (4.10, 0.26, 0.22), (0, 0, z), 0.05, "ME_Yellow")
    pipe_run(m, [(-2.35, -0.36, 1.12), (2.35, -0.36, 1.12)], r=0.16,
             mat="ME_Silver", flanges=True)
    pipe_run(m, [(-2.35, 0.36, 1.75), (2.35, 0.36, 1.75)], r=0.14,
             mat="ME_Orange", flanges=True)
    pipe_run(m, [(-2.35, -0.36, 2.42), (2.35, -0.36, 2.42)], r=0.11,
             mat="ME_Silver", flanges=True)
    m.torus(0.17, 0.09, seg=16, sides=6, mat="ME_Red", at=(0.75, -0.36, 1.12),
            axis="Z", squash=1.0)
    m.tube([(0.75, -0.36, 1.28), (0.75, -0.36, 1.55)], 0.05, seg=6,
           mat="ME_Red", smooth=True)
    hazard_plate(m, 0.60, 0.18, (0, -0.55, 0.02), stripe=0.14)
    return _obj(m, name, at, yaw)


def part_fuel_tank(name="Mech_FuelTank", at=(0, 0, 0), yaw=0.0):
    """r1.4×3.4 油罐：奶油罐体 + 红箍 + 顶阀 + 爬梯 + 警示基座。"""
    m = K.Surf()
    bevel_box(m, (3.6, 3.6, 0.22), (0, 0, 0.0), 0.06, "ME_Gunmetal")
    m.lathe([(0.0, 0.0), (1.18, 0.02), (1.34, 0.20), (1.40, 0.55),
             (1.40, 2.65), (1.28, 3.05), (0.95, 3.28), (0.0, 3.38)],
            seg=24, mat="ME_Cream", smooth=True, at=(0, 0, 0.22))
    for z in (0.80, 1.75, 2.70):
        m.torus(1.41, 0.09, seg=26, sides=6, mat="ME_Red", at=(0, 0, z), squash=0.7)
    m.lathe([(0.0, 0.0), (0.22, 0.02), (0.24, 0.22), (0.14, 0.30), (0.0, 0.32)],
            seg=14, mat="ME_Silver", smooth=True, at=(0, 0, 3.58))
    pipe_run(m, [(0.0, 0.0, 3.70), (0.0, 0.0, 4.00), (0.85, 0.0, 4.00)],
             r=0.11, mat="ME_Orange", flanges=True)
    ladder(m, (1.42, 0.0, 0.22), h=3.10, w=0.55, yaw=math.radians(90))
    hazard_plate_oriented(m, 1.30, 0.26, (0, -1.80, 0.10), (0, -1, 0), stripe=0.20)
    return _obj(m, name, at, yaw, smooth=True)


def part_silo(name="Mech_Silo", at=(0, 0, 0), yaw=0.0):
    """r1.1×4.8 筒仓：蓝身 + 奶油箍 + 锥顶 + 爬梯/通风。"""
    m = K.Surf()
    bevel_box(m, (2.8, 2.8, 0.22), (0, 0, 0.0), 0.06, "ME_Gunmetal")
    m.lathe([(0.0, 0.0), (0.92, 0.02), (1.06, 0.16), (1.10, 0.45),
             (1.10, 3.55), (0.98, 3.92), (0.62, 4.28), (0.0, 4.45)],
            seg=24, mat="ME_Blue", smooth=True, at=(0, 0, 0.22))
    for z in (0.80, 2.00, 3.20):
        m.torus(1.11, 0.085, seg=26, sides=6, mat="ME_Cream", at=(0, 0, z),
                squash=0.7)
    m.tube([(0.0, 0.0, 4.55), (0.0, 0.0, 4.85)], 0.14, seg=8,
           mat="ME_SilverDark", smooth=True)
    vent_panel(m, 0.80, 0.55, (0.0, -1.12, 3.55), normal=(0, -1, 0), slats=4)
    ladder(m, (1.14, 0.0, 0.22), h=4.05, w=0.52, yaw=math.radians(90))
    return _obj(m, name, at, yaw, smooth=True)


def part_conveyor(name="Mech_Conveyor", at=(0, 0, 0), yaw=0.0):
    """4.2×1.3×1.9 传送带：斜皮带 + 滚筒 + 侧板 + 支腿 + 警示条。"""
    m = K.Surf()
    for s in (-1, 1):
        bevel_box(m, (4.10, 0.14, 0.55), (0, s * 0.62, 0.0), 0.04, "ME_SilverDark")
        bevel_box(m, (4.20, 0.10, 0.16), (0, s * 0.66, 0.75), 0.03, "ME_Yellow")
        for x in (-1.75, 0.0, 1.75):
            m.tube([(x, s * 0.62, 0.0), (x, s * 0.62, 0.95)], 0.09, seg=6,
                   mat="ME_SilverDark", smooth=True)
    # 斜面皮带：分段板条，读出“传送带”而不是一根圆管
    for i in range(13):
        x = -1.90 + i * 0.31
        z = 0.88 + (x + 1.90) / 3.80 * 0.54
        bevel_box(m, (0.30, 1.10, 0.09), (x, 0, z - 0.05), 0.02, "ME_Rubber")
        m.tube([(x, -0.68, z), (x, 0.68, z)], 0.075, seg=6, mat="ME_Silver",
               smooth=True)
    # 端部滚筒 + 电机
    for x, z in ((-1.95, 0.90), (1.95, 1.44)):
        m.tube([(x, -0.70, z), (x, 0.70, z)], 0.24, seg=12, mat="ME_SilverDark",
               smooth=True)
    bevel_box(m, (0.65, 0.55, 0.50), (-1.95, -0.86, 0.20), 0.05, "ME_Orange")
    hazard_plate_oriented(m, 1.20, 0.22, (0, -0.72, 0.55), (0, -1, 0), stripe=0.18)
    return _obj(m, name, at, yaw)


def part_bridge_stub(name="Mech_BridgeStub", at=(0, 0, 0), yaw=0.0):
    """3.2×2.0 断桥头：格栅桥面 + 桁架 + 栏杆 + 断口。"""
    m = K.Surf()
    bevel_box(m, (3.2, 2.0, 0.16), (0, 0, -0.16), 0.04, "ME_SilverDark")
    for i in range(10):
        x = -1.5 + i * 0.33
        bevel_box(m, (0.10, 1.80, 0.05), (x, 0, -0.01), 0.012, "ME_Silver")
    for s in (-1, 1):
        bevel_box(m, (3.2, 0.12, 0.55), (0, s * 0.96, -0.48), 0.04, "ME_SilverDark")
        railing(m, (-1.55, s * 0.98, 0), (1.55, s * 0.98, 0), h=0.85,
                mat="ME_Yellow", post_mat="ME_SilverDark")
        for x in (-1.4, 1.4):
            bevel_box(m, (0.16, 0.16, 0.50), (x, s * 0.96, -0.42), 0.03,
                      "ME_SilverDark")
    hazard_plate_oriented(m, 1.60, 0.22, (0, -1.01, 0.18), (0, -1, 0), stripe=0.18)
    return _obj(m, name, at, yaw)


def part_floodlight(name="Mech_Floodlight", at=(0, 0, 0), yaw=0.0):
    """4.6 m 泛光灯：杆 + 双灯头 + 发光面 + 警示基座。"""
    m = K.Surf()
    bevel_box(m, (0.75, 0.75, 0.24), (0, 0, 0.0), 0.05, "ME_Gunmetal")
    m.tube([(0, 0, 0.24), (0, 0, 4.35)], 0.12, seg=8, mat="ME_SilverDark",
           smooth=True)
    bevel_box(m, (1.70, 0.20, 0.20), (0, 0, 4.20), 0.04, "ME_SilverDark")
    for s in (-1, 1):
        bevel_box(m, (0.78, 0.55, 0.42), (s * 0.62, -0.06, 4.12), 0.05, "ME_Yellow")
        bevel_box(m, (0.62, 0.06, 0.28), (s * 0.62, -0.34, 4.18), 0.015, "ME_Glow")
    hazard_plate(m, 0.55, 0.18, (0, -0.40, 0.30), stripe=0.14)
    return _obj(m, name, at, yaw)


def part_billboard(name="Mech_Billboard", at=(0, 0, 0), yaw=0.0):
    """4.2×2.4 广告牌：双柱 + 厚框 + 高饱和色块 + 发光边。"""
    m = K.Surf()
    for s in (-1, 1):
        bevel_box(m, (0.24, 0.24, 0.22), (s * 1.55, 0, 0.0), 0.04, "ME_Gunmetal")
        m.tube([(s * 1.55, 0, 0.22), (s * 1.55, 0, 3.25)], 0.10, seg=6,
               mat="ME_SilverDark", smooth=True)
    bevel_box(m, (4.20, 0.20, 2.40), (0, 0, 2.90), 0.06, "ME_Cream")
    bevel_box(m, (3.90, 0.08, 2.10), (0, -0.13, 3.05), 0.03, "ME_Blue")
    bevel_box(m, (3.90, 0.05, 0.52), (0, -0.19, 4.10), 0.015, "ME_Red")
    bevel_box(m, (1.10, 0.05, 0.95), (-0.95, -0.19, 3.35), 0.02, "ME_Yellow")
    bevel_box(m, (0.45, 0.05, 0.45), (0.55, -0.19, 3.42), 0.015, "ME_Glow")
    hazard_plate(m, 3.60, 0.22, (0, -0.13, 2.83), stripe=0.20)
    m.tube([(0, 0, 5.30), (0, 0, 5.85)], 0.06, seg=6, mat="ME_SilverDark",
           smooth=True)
    return _obj(m, name, at, yaw)


# ---------------------------------------------------------------------------
# 车辆：坦克 / APC
# ---------------------------------------------------------------------------
def _tank_track(m, length, width, body, trim, wheels=5):
    """两侧履带 + 负重轮 + 侧裙/挡泥板。y = ±width/2；履带底 z=0。"""
    hw = width / 2.0
    for s in (-1, 1):
        y = s * (hw - 0.34)
        bevel_box(m, (length, 0.62, 0.60), (0, y, 0.0), 0.10, "ME_Gunmetal")
        bevel_box(m, (length + 0.06, 0.66, 0.10), (0, y, 0.48), 0.03, "ME_Rubber")
        bevel_box(m, (length + 0.06, 0.66, 0.10), (0, y, 0.02), 0.03, "ME_Rubber")
        # 负重轮（外露圆盘）
        for i in range(wheels):
            x = -length / 2 + 0.50 + i * (length - 1.0) / max(1, wheels - 1)
            y0 = s * (hw - 0.03)
            m.tube([(x, y, 0.31), (x, y0, 0.31)], 0.235, seg=14,
                   mat="ME_SilverDark", smooth=True)
            m.tube([(x, y0, 0.31), (x, y0 + s * 0.035, 0.31)], 0.10, seg=10,
                   mat="ME_Silver", smooth=True)
        # 履带板：上下各一排，深色带银边，读出“履带”而不是一根黑条
        for i in range(9):
            x = -length / 2 + 0.18 + i * (length - 0.36) / 8.0
            bevel_box(m, (0.17, 0.64, 0.05), (x, y, 0.615), 0.012,
                      "ME_SilverDark")
            bevel_box(m, (0.17, 0.64, 0.05), (x, y, 0.005), 0.012,
                      "ME_SilverDark")
        # 前后泥挡
        for sx2 in (-1, 1):
            bevel_box(m, (0.14, 0.66, 0.28), (sx2 * (length / 2 + 0.04), y, 0.20),
                      0.02, "ME_Rubber")
        # 挡泥板 + 支架
        bevel_box(m, (length + 0.28, 0.16, 0.10), (0, s * (hw - 0.02), 0.62),
                  0.025, trim)
        for x in (-length / 2 + 0.45, 0.0, length / 2 - 0.45):
            bevel_box(m, (0.10, 0.10, 0.16), (x, s * (hw - 0.02), 0.54),
                      0.015, "ME_SilverDark")


def part_tank(name="Mech_Tank", at=(0, 0, 0), yaw=0.0, body="ME_Blue",
              trim="ME_Cream", heavy=False, scale=1.0):
    """胖 SD 坦克：履带 + 船形甲板 + 炮塔 + 粗炮管；朝向 +X。"""
    m = K.Surf()
    length = 5.0 if heavy else 4.2
    width = 2.8 if heavy else 2.4
    _tank_track(m, length, width, body, trim, wheels=6 if heavy else 5)
    hw = width / 2.0
    # 车体（底 0.55，顶 1.25）
    bevel_box(m, (length - 0.55, width - 0.70, 0.72), (0, 0, 0.52), 0.12, body)
    bevel_box(m, (length - 0.30, 0.12, 0.16), (0, -hw + 0.55, 0.52), 0.03, trim)
    bevel_box(m, (length - 0.30, 0.12, 0.16), (0, hw - 0.55, 0.52), 0.03, trim)
    # 前倾斜甲板（楔形）+ 后甲板：车头不再是平盒子
    yw = width / 2.0 - 0.45
    gx0, gx1 = length / 2 - 1.05, length / 2 - 0.08
    m.add([(gx0, -yw, 0.52), (gx1, -yw, 0.52), (gx1, yw, 0.52), (gx0, yw, 0.52),
           (gx0, -yw, 1.18), (gx1, -yw, 0.72), (gx1, yw, 0.72), (gx0, yw, 1.18)],
          [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5),
           (2, 3, 7, 6), (3, 0, 4, 7)], mat=body)
    bevel_box(m, (0.80, width - 0.90, 0.20), (-length / 2 + 0.55, 0, 1.18),
              0.04, trim)
    # 车体拼缝 / 铆钉
    for z in (0.90, 1.18):
        for sy in (-1, 1):
            seam(m, (-length / 2 + 0.45, sy * (yw - 0.10), 0),
                 (length / 2 - 1.15, sy * (yw - 0.10), 0), 0.06,
                 "ME_Black", z=z)
    for sx in (-length / 2 + 0.35, length / 2 - 1.25):
        for sy in (-1, 1):
            rivet(m, (sx, sy * (yw - 0.10), 1.19), 0.07, "ME_Silver")
    # 侧裙 + 裙板拼缝
    for s in (-1, 1):
        bevel_box(m, (length - 0.75, 0.10, 0.34), (0, s * (hw - 0.72), 0.48),
                  0.025, trim)
        bevel_box(m, (0.90, 0.06, 0.16), (0.85, s * (hw - 0.70), 0.70),
                  0.015, "ME_Red")
        for x in (-length / 2 + 0.65, -length / 4, 0.0, length / 4,
                  length / 2 - 0.65):
            bevel_box(m, (0.06, 0.06, 0.30), (x, s * (hw - 0.76), 0.50),
                      0.012, "ME_SilverDark")
    # 炮塔：厚倒角 + 炮塔环 + 舱盖圈 + 烟幕发射器 + 尾篮
    tz = 1.24
    th = 0.80 if heavy else 0.70
    tw = 1.90 if heavy else 1.70
    bevel_box(m, (tw, 1.65 if heavy else 1.45, th), (0.05, 0, tz), 0.18, body)
    bevel_box(m, (0.60, 1.18, 0.24), (1.00, 0, tz + th * 0.45), 0.05, trim)
    m.torus(tw * 0.52, 0.07, seg=22, sides=6, mat="ME_SilverDark",
            at=(0.05, 0, tz + 0.03), squash=0.45)
    # 炮塔顶拼缝 + 角铆钉
    seam(m, (-0.45, 0, 0), (0.65, 0, 0), 0.06, "ME_Black", z=tz + th + 0.006)
    seam(m, (0.05, -0.55, 0), (0.05, 0.55, 0), 0.05, "ME_Black",
         z=tz + th + 0.006)
    for sx in (-0.55, 0.65):
        for sy in (-1, 1):
            rivet(m, (sx, sy * 0.55, tz + th), 0.07, "ME_Silver")
    # 烟幕发射器（两侧各两管）
    for sy in (-1, 1):
        for k in range(2):
            y = sy * (0.42 + k * 0.17)
            m.tube([(0.72, y, tz + th * 0.40), (0.98, y, tz + th * 0.40)],
                   0.045, seg=6, mat="ME_SilverDark", smooth=True)
    # 尾篮（细框）
    for sy in (-1, 1):
        bevel_box(m, (0.08, 0.08, 0.34), (-0.98, sy * 0.58, tz + 0.02),
                  0.012, "ME_SilverDark")
        bevel_box(m, (0.70, 0.08, 0.07), (-0.78, sy * 0.58, tz + 0.34),
                  0.012, "ME_SilverDark")
    bevel_box(m, (0.08, 1.24, 0.07), (-1.16, 0, tz + 0.34), 0.012,
              "ME_SilverDark")
    # 炮管：热护套 + 粗炮管 + 炮口制退器
    barrel_z = tz + th * 0.52
    barrel_len = 2.80 if heavy else 2.30
    m.tube([(0.85, 0, barrel_z), (1.35, 0, barrel_z)],
           0.16 if heavy else 0.14, seg=10, mat="ME_SilverDark", smooth=True)
    m.tube([(0.95, 0, barrel_z), (0.95 + barrel_len, 0, barrel_z)],
           0.13 if heavy else 0.11, seg=10, mat="ME_SilverDark", smooth=True)
    bevel_box(m, (0.30, 0.34, 0.34), (0.95 + barrel_len - 0.05, 0, barrel_z),
              0.04, "ME_Silver")
    for z in (-0.12, 0.12):
        bevel_box(m, (0.30, 0.36, 0.07), (0.95 + barrel_len - 0.05, 0,
                  barrel_z + z), 0.012, "ME_Black")
    # 炮盾铆钉
    for sy in (-1, 1):
        for z in (-0.14, 0.14):
            rivet(m, (1.02, sy * 0.42, tz + th * 0.45 + z), 0.06,
                  "ME_Silver")
    # 舱盖 + 观瞄 + 天线 + 工具箱
    m.lathe([(0.0, 0.0), (0.30, 0.02), (0.32, 0.12), (0.22, 0.17), (0.0, 0.18)],
            seg=14, mat="ME_Cream", smooth=True, at=(-0.42, 0.30, tz + th))
    m.torus(0.36, 0.05, seg=16, sides=5, mat="ME_Silver",
            at=(-0.42, 0.30, tz + th + 0.02), squash=0.5)
    bevel_box(m, (0.36, 0.30, 0.20), (-0.30, -0.35, tz + th), 0.03, "ME_Glow")
    m.tube([(-0.65, 0.55, tz + th), (-0.65, 0.55, tz + th + 1.15)], 0.035,
           seg=5, mat="ME_Black", smooth=True)
    for s in (-1, 1):
        bevel_box(m, (0.65, 0.25, 0.24), (-1.05, s * 0.62, 1.12), 0.03, "ME_Orange")
    # 拖钩 + 前灯 + 警示条
    for s in (-1, 1):
        m.tube([(gx1 + 0.02, s * 0.48, 0.42), (gx1 + 0.18, s * 0.48, 0.42)],
               0.06, seg=6, mat="ME_SilverDark", smooth=True)
        m.torus(0.09, 0.03, seg=12, sides=5, mat="ME_Silver",
                at=(gx1 + 0.18, s * 0.48, 0.42), axis="X")
        m.lathe([(0.0, 0.0), (0.13, 0.01), (0.14, 0.07), (0.10, 0.10), (0.0, 0.10)],
                seg=10, mat="ME_Glow", smooth=True,
                at=(length / 2 - 0.28, s * 0.62, 0.88))
    hazard_plate_oriented(m, 1.30, 0.20, (length / 2 - 0.40, 0, 0.72),
                          (1, 0, 0), stripe=0.16)
    obj = _obj(m, name, at, yaw)
    obj.scale = (scale, scale, scale)
    return obj


def part_apc(name="Mech_APC", at=(0, 0, 0), yaw=0.0, body="ME_Green",
             trim="ME_Cream", scale=1.0):
    """4.2×2.3 装甲输送车：六轮 + 方舱 + 顶舱口 + 小机枪。"""
    m = K.Surf()
    length, width = 4.2, 2.3
    hw = width / 2.0
    for s in (-1, 1):
        for i in range(3):
            x = -1.35 + i * 1.35
            m.tube([(x, s * (hw - 0.55), 0.30), (x, s * (hw + 0.03), 0.30)],
                   0.30, seg=14, mat="ME_Rubber", smooth=True)
            m.tube([(x, s * (hw + 0.03), 0.30), (x, s * (hw + 0.06), 0.30)],
                   0.13, seg=10, mat="ME_Silver", smooth=True)
        bevel_box(m, (length - 0.70, 0.10, 0.32), (0, s * (hw - 0.30), 0.42),
                  0.025, trim)
    bevel_box(m, (length - 0.35, width - 0.55, 1.15), (0, 0, 0.48), 0.14, body)
    bevel_box(m, (1.15, width - 0.75, 0.30), (length / 2 - 0.55, 0, 1.28),
              0.05, body)
    bevel_box(m, (0.70, 1.20, 0.10), (-0.55, 0, 1.63), 0.03, "ME_SilverDark")
    m.lathe([(0.0, 0.0), (0.28, 0.02), (0.30, 0.12), (0.20, 0.16), (0.0, 0.17)],
            seg=12, mat="ME_Cream", smooth=True, at=(-0.55, 0, 1.63))
    m.tube([(0.75, 0, 1.63), (0.75, 0, 2.20)], 0.05, seg=6,
           mat="ME_SilverDark", smooth=True)
    m.tube([(0.75, 0, 2.20), (1.30, 0, 2.20)], 0.04, seg=6,
           mat="ME_SilverDark", smooth=True)
    for s in (-1, 1):
        bevel_box(m, (0.55, 0.20, 0.55), (-1.25, s * 0.80, 1.00), 0.03, trim)
        for i in range(2):
            y = s * (hw - 0.58)
            x = -0.85 + i * 1.10
            bevel_box(m, (0.62, 0.06, 0.38), (x, y, 1.12), 0.02, "ME_Glass")
            bevel_box(m, (0.70, 0.05, 0.06), (x, y - s * 0.03, 1.32), 0.01,
                      "ME_Silver")
        # 侧门拼缝
        bevel_box(m, (0.04, 0.04, 0.85), (0.10, s * (hw - 0.30), 0.95),
                  0.008, "ME_Black")
    # 顶舱口圈 + 前保险杠
    m.torus(0.32, 0.05, seg=14, sides=5, mat="ME_Silver",
            at=(-0.55, 0, 1.64), squash=0.5)
    bevel_box(m, (0.18, width - 0.40, 0.24), (length / 2 - 0.02, 0, 0.62),
              0.03, "ME_SilverDark")
    for s in (-1, 1):
        m.tube([(length / 2 + 0.04, s * 0.45, 0.40),
                (length / 2 + 0.18, s * 0.45, 0.40)], 0.05, seg=6,
               mat="ME_SilverDark", smooth=True)
    hazard_plate_oriented(m, 1.20, 0.20, (length / 2 - 0.20, 0, 0.70),
                          (1, 0, 0), stripe=0.16)
    obj = _obj(m, name, at, yaw)
    obj.scale = (scale, scale, scale)
    return obj


# ---------------------------------------------------------------------------
# 场景
# ---------------------------------------------------------------------------
def build_demo():
    objs = []
    # 平台：主 26×20 / 下 14×12（顶 -2）；间距 8 m
    objs.append(MK.part_platform("Yard_Main", (0, 0, 0), size=(26.0, 20.0)))
    objs.append(MK.part_platform("Yard_Lower", (28.0, 6.0, -2.0), size=(14.0, 12.0)))

    # 主平台：车间左、塔右后、门左前，中央留出坦克/搬运空地
    objs.append(part_workshop("Yard_Workshop", (-7.0, 0.0, 0.0), math.radians(90)))
    objs.append(part_tower("Yard_Tower", (9.0, -6.0, 0.0), math.radians(90)))
    objs.append(part_gate("Yard_Gate", (-10.0, 7.0, 0.0), 0.0))
    objs.append(part_fuel_tank("Yard_Fuel", (10.0, 1.0, 0.0)))
    objs.append(part_silo("Yard_Silo", (10.0, -2.2, 0.0)))
    objs.append(part_pipe_rack("Yard_Pipes", (0.0, 7.5, 0.0)))
    objs.append(part_bridge_stub("Yard_BridgeStub", (12.5, 8.5, 0.0), 0.0))
    objs.append(part_tank("Yard_Tank_Red", (2.0, 0.5, 0.0), math.radians(-25),
                          "ME_Red", "ME_Cream", heavy=False, scale=0.78))
    objs.append(part_apc("Yard_APC_Blue", (-1.0, 4.2, 0.0), math.radians(20),
                         "ME_Blue", "ME_Cream", scale=0.80))
    objs.append(MK.part_crane("Yard_Crane", (11.0, 5.0, 0.0), math.radians(-130),
                              scale=1.65))

    # 主平台沿边杂物；中央不塞小件
    objs.append(MK.part_container("Yard_Box_A", (5.5, 7.5, 0.0), 0.15, "ME_Orange"))
    objs.append(MK.part_container("Yard_Box_B", (4.0, -8.0, 0.0), -0.10, "ME_Blue"))
    objs.append(MK.part_crate("Yard_Crate_A", (-4.5, 7.5, 0.0), 0.2, "ME_Yellow"))
    objs.append(MK.part_crate("Yard_Crate_B", (2.0, 9.2, 0.0), -0.1, "ME_Cream"))
    objs.append(MK.part_canister("Yard_Can_A", (-6.2, 9.0, 0.0), 0.0, "ME_Green"))
    objs.append(MK.part_canister("Yard_Can_B", (9.5, 8.5, 0.0), 0.0, "ME_Red"))
    objs.append(MK.part_lamp("Yard_Lamp_A", (-12.2, -9.6, 0.0), 0.0))
    objs.append(MK.part_lamp("Yard_Lamp_B", (12.2, -9.2, 0.0), math.radians(180)))
    objs.append(MK.part_catwalk("Yard_Catwalk", (-11.0, 2.0, 0.0), math.radians(90),
                                length=4.0))
    objs.append(MK.part_antenna("Yard_Antenna", (1.0, -8.5, 0.0)))

    # 下平台：重坦 + 货柜 + 油罐 + 传送带 + 广告牌 + 泛光灯
    objs.append(part_tank("Yard_Tank_Blue", (26.0, 4.0, -2.0), math.radians(160),
                          "ME_Blue", "ME_Cream", heavy=True, scale=0.78))
    objs.append(part_fuel_tank("Yard_Lower_Fuel", (22.5, 2.2, -2.0)))
    objs.append(MK.part_container("Yard_Lower_Box_A", (30.0, 9.0, -2.0), 0.2, "ME_Blue"))
    objs.append(MK.part_container("Yard_Lower_Box_B", (24.0, 9.5, -2.0), -0.1,
                                  "ME_Orange"))
    objs.append(part_conveyor("Yard_Lower_Conveyor", (32.0, 2.5, -2.0),
                              math.radians(90)))
    objs.append(part_billboard("Yard_Lower_Billboard", (32.0, 7.0, -2.0), 0.0))
    objs.append(part_floodlight("Yard_Lower_Flood", (22.0, 6.0, -2.0),
                                math.radians(180)))
    objs.append(MK.part_lamp("Yard_Lower_Lamp", (24.0, 7.5, -2.0), 0.0))
    objs.append(MK.part_crate("Yard_Lower_Crate", (27.0, 10.5, -2.0), 0.3, "ME_Red"))

    # 第一版观感：甲板深灰，奶油 2×2 地砖沿近侧边缘铺成 L 形步道带
    # （前缘 4 块 + 转角/连接 2 块 + 左缘 2 块），不是远侧一小段，也不是整片奶油格栅。
    for i, (x, y) in enumerate(((-11.5, -4.0), (-11.5, -6.0), (-11.5, -8.0),
                                (-10.0, -8.0), (-8.0, -8.0), (-6.0, -8.0),
                                (-4.0, -8.0), (-2.0, -8.0))):
        objs.append(MK.part_tile("Yard_Tile_Main_%d" % i, (x, y, 0.0), 0.0,
                                 variant=i % 2))
    objs.append(MK.part_tile("Yard_Tile_Lower_0", (28.0, 7.0, -2.0), 0.0,
                             variant=1))

    # 海面：低于下平台底面，读得出浮空
    sea = K.Surf()
    sea.disc(160, 160, z=-5.5, rings=8, seg=96, mat="CB_Sea", smooth=True)
    sea.disc(161, 161, z=-5.62, rings=2, seg=96, mat="CB_SeaDeep", smooth=True)
    sea_obj = sea.to_object("Demo_Sea")
    K.finish(sea_obj, smooth_all=True)
    objs.append(sea_obj)
    return objs
