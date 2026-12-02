# -*- coding: utf-8 -*-
"""coralbay/mod_market.py —— 「渔火集」中央木栈广场、南门、灯架塔、栈桥、摊位。

参考图：docs/images/coral-bay/ref/market-pack.jpg（摊位/布幔/货箱）、
stalls-pixel.png（摊位构成）、tavern-patio.jpg（外摆/灯笼）、
sot-shop-beach.png（吊脚木构/挂鱼）。

坐标：局部基准 z=0 = 广场木甲板顶面（装配时整体抬到岛面 +0.5）。
"""

import math
import os
import random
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

DECK_X0, DECK_X1 = -11.0, 11.0
DECK_Y0, DECK_Y1 = -8.5, 6.2
DECK_TOP = 0.0          # 本模块局部：甲板顶面
PLANK_T = 0.09


# ---------------------------------------------------------------------------
# 甲板
# ---------------------------------------------------------------------------
def build_deck(m):
    rnd = random.Random(501)
    # 甲板板条：沿 X 铺，错缝分段
    y = DECK_Y0
    while y < DECK_Y1:
        x = DECK_X0
        seg_len = rnd.uniform(2.6, 4.6)
        while x < DECK_X1:
            xe = min(DECK_X1, x + seg_len)
            if xe - x > 0.4:
                mat = rnd.choice(["Kit_WoodMid", "Kit_WoodLight", "Kit_WoodMid",
                                  "Kit_WoodDark"])
                m.plank((x + 0.012, y, DECK_TOP - PLANK_T / 2),
                        (xe - 0.012, y, DECK_TOP - PLANK_T / 2),
                        0.285, PLANK_T, mat=mat, camber=0.0)
            x = xe + 0.015
            seg_len = rnd.uniform(2.6, 4.6)
        y += 0.30
    # 缘板：四周封边，遮住甲板下的空腔
    for (x0, y0, x1, y1) in (
            (DECK_X0, DECK_Y0, DECK_X1, DECK_Y0),
            (DECK_X0, DECK_Y1, DECK_X1, DECK_Y1),
            (DECK_X0, DECK_Y0, DECK_X0, DECK_Y1),
            (DECK_X1, DECK_Y0, DECK_X1, DECK_Y1)):
        n = max(2, int(abs(x1 - x0 + y1 - y0) / 0.34))
        for i in range(n):
            t0 = i / float(n)
            t1 = (i + 1) / float(n)
            p0 = (x0 + (x1 - x0) * t0, y0 + (y1 - y0) * t0, DECK_TOP - 0.20)
            p1 = (x0 + (x1 - x0) * t1, y0 + (y1 - y0) * t1, DECK_TOP - 0.20)
            m.plank(p0, p1, 0.30, 0.16, mat=rnd.choice(["Kit_WoodDark", "Kit_WoodMid"]),
                    camber=0.0)
    # 支柱与横梁（落到岛面 z=-0.48 附近）
    def post_at(px, py):
        h = DECK_TOP - 0.09 + 0.55
        props.post(m, (px, py, DECK_TOP - 0.55), h, r=0.13,
                   r_top=0.11, mat="Kit_WoodDark")
    for x in [DECK_X0 + 0.5 + i * 2.8 for i in range(int((DECK_X1 - DECK_X0) / 2.8) + 1)]:
        post_at(x, DECK_Y0 + 0.4)
        post_at(x, DECK_Y1 - 0.4)
    for y in [DECK_Y0 + 0.5 + i * 2.6 for i in range(int((DECK_Y1 - DECK_Y0) / 2.6) + 1)]:
        post_at(DECK_X0 + 0.4, y)
        post_at(DECK_X1 - 0.4, y)
    # 甲板下纵梁
    for y in (-8.1, -4.0, 0.0, 4.0, 5.9):
        props.beam(m, (DECK_X0, y, DECK_TOP - 0.28), (DECK_X1, y, DECK_TOP - 0.28),
                   0.18, 0.22, mat="Kit_WoodDark")
    # 斜撑
    for x in (DECK_X0 + 1.2, -4.0, 3.5, DECK_X1 - 1.2):
        for s in (-1, 1):
            y0 = DECK_Y0 + 0.4 if s < 0 else DECK_Y1 - 0.4
            m.tube([(x, y0, DECK_TOP - 0.50), (x, y0 - s * 0.05, DECK_TOP - 0.22)],
                   0.055, seg=5, mat="Kit_WoodDark", smooth=True)
    return m


def build_stairs(m):
    # 南门台阶（朝 -Y 下）
    for i in range(3):
        z = DECK_TOP - 0.17 * (i + 1)
        m.plank((DECK_X0 + 9.2, DECK_Y0 - 0.18 - i * 0.32, z),
                (DECK_X1 - 9.2, DECK_Y0 - 0.18 - i * 0.32, z),
                0.34, 0.10, mat="Kit_WoodMid", camber=0.006)
    # 东侧栈桥台阶
    for i in range(3):
        z = DECK_TOP - 0.17 * (i + 1)
        m.plank((DECK_X1 + 0.18 + i * 0.32, -4.2, z),
                (DECK_X1 + 0.18 + i * 0.32, -1.6, z),
                0.34, 0.10, mat="Kit_WoodMid", camber=0.006)
    return m


# ---------------------------------------------------------------------------
# 南门 / 招牌
# ---------------------------------------------------------------------------
def build_gate(m):
    """南门：立在台阶外侧的沙地上（本地 z=-0.48 = 岛面），门楣高过摊棚。"""
    gx, gy = 0.0, DECK_Y0 - 1.05
    gz = DECK_TOP - 0.48
    for s in (-1, 1):
        props.post(m, (gx + s * 2.25, gy, gz), 4.55, r=0.17,
                   bend=(s * 0.06, 0), mat="Kit_WoodDark")
        m.tube([(gx + s * 2.25, gy, gz + 3.30),
                (gx + s * 1.35, gy, gz + 3.70)],
               0.045, seg=5, mat="Kit_WoodDark", smooth=True)
    # 弧形门梁（高过 3.4 m 的摊棚）
    arc = []
    for i in range(13):
        t = i / 12.0
        x = gx - 2.4 + 4.8 * t
        z = gz + 4.05 + 0.46 * math.sin(math.pi * t)
        arc.append((x, gy, z))
    m.tube(arc, 0.105, seg=8, mat="Kit_WoodDark", smooth=True)
    # 竖挂招牌（正面朝南）
    props.board(m, (gx, gy - 0.06, gz + 4.10), 3.15, 0.92, 0.09, (0, -1, 0),
                mat="Kit_WoodDark", trim_mat="CB_PaintCream")
    # 招牌吊链
    for sx in (-1.25, 1.25):
        m.tube([(gx + sx, gy - 0.03, gz + 4.58), (gx + sx, gy - 0.03, gz + 4.74)],
               0.012, seg=3, mat="Kit_Rope", smooth=True)
    # 门灯
    for s in (-1, 1):
        props.lantern(m, (gx + s * 1.95, gy - 0.06, gz + 4.02), size=0.30, hang=0.36)
    # 门柱脚边的系缆桩与鱼篓
    for s in (-1, 1):
        props.barrel(m, (gx + s * 2.95, gy + 0.35, gz), h=0.72, r=0.26)
    props.crab_pot(m, (gx + 2.95, gy + 1.15, gz), r=0.28, h=0.34)
    return m


# ---------------------------------------------------------------------------
# 灯架塔（广场中心地标）
# ---------------------------------------------------------------------------
def build_light_tower(m, cx=0.6, cy=-0.6):
    base = Vector((cx, cy, DECK_TOP))
    half = 1.25
    h_leg = 4.35
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = base + Vector((sx * half, sy * half, 0))
            props.post(m, p, h_leg, r=0.16, r_top=0.13, mat="Kit_WoodDark",
                       bend=(sx * 0.05, sy * 0.05))
    # 交叉斜撑 + 横档
    for level in (1.2, 2.5, 3.8):
        z = DECK_TOP + level
        for s in (-1, 1):
            m.tube([(cx - half, cy + s * half, z), (cx + half, cy + s * half, z)],
                   0.05, seg=5, mat="Kit_WoodDark", smooth=True)
            m.tube([(cx + s * half, cy - half, z), (cx + s * half, cy + half, z)],
                   0.05, seg=5, mat="Kit_WoodDark", smooth=True)
    for z0, z1 in ((0.2, 1.2), (1.2, 2.5), (2.5, 3.8)):
        for sx in (-1, 1):
            m.tube([(cx + sx * half, cy - half, DECK_TOP + z0),
                    (cx + sx * half, cy + half, DECK_TOP + z1)],
                   0.035, seg=4, mat="Kit_WoodMid", smooth=True)
    # 平台
    m.lathe([(0.0, 0.0), (1.95, 0.0), (2.05, 0.08), (2.05, 0.16)],
            seg=28, mat="Kit_WoodMid", smooth=True,
            at=(cx, cy, DECK_TOP + h_leg))
    # 平台栏杆
    for i in range(12):
        a = TAU * i / 12.0
        p = (cx + math.cos(a) * 1.85, cy + math.sin(a) * 1.85, DECK_TOP + h_leg + 0.16)
        m.tube([p, (p[0], p[1], p[2] + 0.62)], 0.035, seg=5,
               mat="Kit_WoodDark", smooth=True)
    ring = [(cx + math.cos(TAU * i / 28.0) * 1.85,
             cy + math.sin(TAU * i / 28.0) * 1.85,
             DECK_TOP + h_leg + 0.78) for i in range(29)]
    m.tube(ring, 0.045, seg=6, mat="Kit_WoodDark", smooth=True)
    # 中桅
    mast_bottom = DECK_TOP + h_leg + 0.10
    mast_top = DECK_TOP + 10.2
    props.post(m, (cx, cy, mast_bottom), mast_top - mast_bottom, r=0.16,
               r_top=0.07, mat="Kit_WoodDark")
    # 顶部十字横杆与渔旗
    m.tube([(cx - 1.35, cy, DECK_TOP + 8.85), (cx + 1.35, cy, DECK_TOP + 8.85)],
           0.07, seg=6, mat="Kit_WoodDark", smooth=True)
    for i in range(6):
        t = i / 5.0
        x = cx - 1.15 + 2.3 * t
        props.lantern(m, (x, cy, DECK_TOP + 8.78), size=0.30, hang=0.38)
    # 鱼形风向标
    props.fish(m, (cx + 0.35, cy, mast_top + 0.10), length=1.15, height=0.30,
               body_mat="CB_Brass" if False else "Kit_Brass",
               fin_mat="CB_PaintCoral", yaw=0.4)
    m.tube([(cx, cy, mast_top - 0.10), (cx, cy, mast_top + 0.22)], 0.035, seg=5,
           mat="Kit_Brass", smooth=True)
    # 钟
    m.lathe([(0.0, 0.0), (0.34, 0.04), (0.30, 0.30), (0.20, 0.42), (0.0, 0.44)],
            seg=20, mat="Kit_Brass", smooth=True,
            at=(cx, cy, DECK_TOP + h_leg - 0.55))
    m.tube([(cx, cy, DECK_TOP + h_leg), (cx, cy, DECK_TOP + h_leg - 0.12)],
           0.03, seg=5, mat="Kit_Rope", smooth=True)
    # 塔下挂大鱼与晾网
    for i in range(3):
        fx = cx - 0.62 + i * 0.62
        props.fish(m, (fx, cy - 1.05, DECK_TOP + 3.05), length=1.05, height=0.26,
                   body_mat="CB_FishSilver" if i % 2 else "CB_FishBlue",
                   fin_mat="CB_FishYellow", vertical=True, yaw=0.2 * i)
        m.tube([(fx, cy - 1.05, DECK_TOP + 3.45),
                (fx, cy - 1.05, DECK_TOP + 3.05)], 0.012, seg=3,
               mat="Kit_Rope", smooth=True)
    props.net_panel(m, (cx - 1.05, cy - 1.26, DECK_TOP + 2.75),
                    (cx + 1.05, cy - 1.26, DECK_TOP + 2.75),
                    width=2.0, height=1.45, sag=0.22)
    # 平台四角灯笼
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        props.lantern(m, (cx + math.cos(a) * 1.72, cy + math.sin(a) * 1.72,
                          DECK_TOP + h_leg + 0.72), size=0.32, hang=0.42)
    # 桅杆爬梯（绳梯）
    for s in (-1, 1):
        pts = []
        for i in range(10):
            t = i / 9.0
            pts.append((cx + s * 0.28, cy - 0.20, DECK_TOP + h_leg + 0.2 + t * 4.6))
        m.tube(pts, 0.022, seg=4, mat="Kit_Rope", smooth=True)
    for i in range(1, 9):
        z = DECK_TOP + h_leg + 0.2 + i * 0.52
        m.tube([(cx - 0.28, cy - 0.20, z), (cx + 0.28, cy - 0.20, z)],
               0.018, seg=4, mat="Kit_Rope", smooth=True)
    return m


# ---------------------------------------------------------------------------
# 栈桥（东侧出海，无船）
# ---------------------------------------------------------------------------
def build_jetty(m):
    x0 = DECK_X1
    x1 = DECK_X1 + 4.8
    y0, y1 = -4.2, -1.6
    z = DECK_TOP
    # 桥面板
    x = x0
    while x < x1:
        xe = min(x1, x + 1.35)
        for yy in [y0 + 0.15 + i * 0.30 for i in range(int((y1 - y0) / 0.30))]:
            m.plank((x + 0.01, yy, z - PLANK_T / 2), (xe - 0.01, yy, z - PLANK_T / 2),
                    0.285, PLANK_T, mat="Kit_WoodMid", camber=0.0)
        x = xe + 0.015
    # 柱与斜撑
    for xx in (x0 + 0.5, x0 + 2.4, x1 - 0.4):
        for yy in (y0 + 0.25, y1 - 0.25):
            props.post(m, (xx, yy, z - 0.55), 0.62, r=0.13, r_top=0.11,
                       mat="Kit_WoodDark")
    for yy in (y0 + 0.15, y1 - 0.15):
        m.tube([(x0 + 0.4, yy, z - 0.12), (x1 - 0.3, yy, z - 0.12)],
               0.07, seg=5, mat="Kit_WoodDark", smooth=True)
    # 绳索栏杆
    for yy in (y0 + 0.06, y1 - 0.06):
        for xx in (x0 + 0.4, x1 - 0.3):
            m.tube([(xx, yy, z), (xx, yy, z + 0.95)], 0.05, seg=5,
                   mat="Kit_WoodDark", smooth=True)
        for hh in (0.45, 0.90):
            m.tube([(x0 + 0.4, yy, z + hh), (x1 - 0.3, yy, z + hh)],
                   0.018, seg=4, mat="Kit_Rope", smooth=True)
    # 端头系缆桩
    for yy in (y0 + 0.3, y1 - 0.3):
        m.lathe([(0.0, 0.0), (0.16, 0.02), (0.16, 0.45), (0.22, 0.52), (0.0, 0.56)],
                seg=14, mat="Kit_WoodDark", smooth=True, at=(x1 - 0.35, yy, z))
    # 端头货堆
    props.crate(m, (x1 - 0.9, y1 - 0.7, z + 0.10), 0.75, 0.55, 0.6,
                mat="Kit_WoodLight")
    props.barrel(m, (x1 - 1.6, y1 - 0.6, z + 0.10), h=0.85, r=0.30)
    props.fish(m, (x1 - 1.2, y0 + 0.7, z + 0.12), length=0.72, height=0.20,
               body_mat="CB_FishBlue", fin_mat="CB_FishYellow", yaw=0.7)
    props.net_panel(m, (x0 + 1.4, y1 + 0.02, z + 1.55),
                    (x0 + 3.5, y1 + 0.02, z + 1.55),
                    width=2.0, height=1.55, sag=0.22)
    # 栏杆上的海鸥
    for i, (gx, gy) in enumerate(((x0 + 1.3, y1 - 0.06), (x0 + 3.1, y1 - 0.06),
                                   (x1 - 0.35, y0 + 0.30))):
        flora.bird(m, (gx, gy, z + (0.95 if i < 2 else 0.56)), scale=1.0,
                   yaw=(-0.6 + i * 0.7), flying=False,
                   body_mat="CB_ShellCream", wing_mat="Kit_RockLight",
                   beak_mat="CB_FruitYellow", seed=880 + i)
    # 小吊杆
    m.tube([(x1 - 0.6, y0 + 0.3, z), (x1 - 0.6, y0 + 0.3, z + 2.4),
            (x1 - 0.6, y0 + 1.5, z + 2.55)], 0.055, seg=5,
           mat="Kit_WoodDark", smooth=True)
    m.tube([(x1 - 0.6, y0 + 1.5, z + 2.55),
            (x1 - 0.6, y0 + 1.5, z + 1.30)], 0.012, seg=4,
           mat="Kit_Rope", smooth=True)
    return m


# ---------------------------------------------------------------------------
# 摊位（本地 -Y 为柜台正面）
# ---------------------------------------------------------------------------
def stall_base(m, w=3.0, d=2.0, h=3.15, seed=1, awning=("CB_CanvasCream", "CB_CanvasRed")):
    rnd = random.Random(seed)
    # 四柱
    for sx in (-1, 1):
        for sy in (-1, 1):
            props.post(m, (sx * (w / 2 - 0.10), sy * (d / 2 - 0.10), 0.0), h,
                       r=0.075, r_top=0.065, mat="Kit_WoodDark",
                       bend=(sx * 0.03, sy * 0.02))
    # 柜台
    m.plank((-w / 2 + 0.05, -d / 2 + 0.30, 1.02), (w / 2 - 0.05, -d / 2 + 0.30, 1.02),
            0.52, 0.09, mat="Kit_WoodLight", camber=0.01)
    # 柜台前立板
    m.plank((-w / 2 + 0.08, -d / 2 + 0.10, 0.52), (w / 2 - 0.08, -d / 2 + 0.10, 0.52),
            0.60, 0.06, mat=awning[1], camber=0.0)
    for i in range(5):
        x = -w / 2 + 0.25 + i * (w - 0.5) / 4.0
        m.tube([(x, -d / 2 + 0.12, 0.05), (x, -d / 2 + 0.12, 0.98)],
               0.025, seg=4, mat="Kit_WoodDark", smooth=True)
    # 后架
    m.plank((-w / 2 + 0.15, d / 2 - 0.35, 1.55), (w / 2 - 0.15, d / 2 - 0.35, 1.55),
            0.55, 0.07, mat="Kit_WoodMid", camber=0.01)
    m.plank((-w / 2 + 0.15, d / 2 - 0.12, 0.85), (w / 2 - 0.15, d / 2 - 0.12, 0.85),
            0.95, 0.05, mat="Kit_WoodDark", camber=0.0)
    # 布棚：只盖后 2/3，让柜台与货品露出来
    awn_depth = d * 0.70
    awn_front_y = d / 2 - awn_depth
    props.awning(m, (0.0, d / 2, 3.18), w + 0.30, awn_depth,
                 z_back=3.34, z_front=2.88, sag=0.09, colors=list(awning),
                 stripe_w=0.42, valance=0.24)
    # 棚前支柱
    for sx in (-1, 1):
        m.tube([(sx * (w / 2 + 0.08), awn_front_y, 0.02),
                (sx * (w / 2 + 0.08), awn_front_y, 2.88)], 0.045, seg=5,
               mat="Kit_WoodDark", smooth=True)
    # 柜台上方的挂杆（鱼摊挂鱼用）
    m.tube([(-w / 2 + 0.12, awn_front_y + 0.12, 2.42),
            (w / 2 - 0.12, awn_front_y + 0.12, 2.42)],
           0.028, seg=5, mat="Kit_WoodDark", smooth=True)
    return m


def stall_fish(m, seed=11):
    stall_base(m, seed=seed, awning=("CB_CanvasCream", "CB_CanvasBlue"))
    m.plank((-1.25, -0.42, 1.10), (1.25, -0.42, 1.10), 0.72, 0.08,
            mat="Kit_WoodDark", camber=0.01)
    # 冰床
    def fn(u, v):
        return ((u - 0.5) * 2.0, -0.42 + (v - 0.5) * 0.7,
                1.18 + 0.10 * math.sin(math.pi * u) * math.sin(math.pi * v))
    K.thick_surface(m, fn, 10, 6, thickness=0.09, mat="CB_Foam", smooth=True)
    for i in range(6):
        x = -0.88 + i * 0.35
        props.fish(m, (x, -0.45 + (i % 2) * 0.12, 1.26), length=0.55,
                   height=0.16, body_mat=("CB_FishSilver" if i % 2 else "CB_FishBlue"),
                   fin_mat="CB_FishYellow", yaw=0.15 * (i - 2.5))
    # 挂鱼
    for i in range(3):
        x = -0.85 + i * 0.85
        props.fish(m, (x, -0.42, 2.36), length=0.62, height=0.18,
                   body_mat="CB_FishSilver", fin_mat="CB_FishRed",
                   vertical=True, yaw=0.2)
    # 砧板与刀
    m.plank((0.82, -0.42, 1.13), (1.32, -0.42, 1.13), 0.42, 0.10,
            mat="Kit_WoodLight", camber=0.0)
    m.plank((0.90, -0.42, 1.20), (1.24, -0.42, 1.20), 0.05, 0.02,
            mat="Kit_Iron", camber=0.0)
    # 侧边木桶与鱼篓
    props.barrel(m, (1.55, 0.15, 0.02), h=0.72, r=0.26)
    props.basket(m, (-1.55, 0.30, 0.02), r=0.26, h=0.34, fruit=0)
    return m


def stall_fruit(m, seed=12):
    stall_base(m, seed=seed, awning=("CB_CanvasCream", "CB_CanvasGreen"))
    # 筐装水果
    for i, (x, fruit) in enumerate(((-0.95, 5), (-0.15, 4), (0.65, 6))):
        props.basket(m, (x, -0.42, 1.10), r=0.30, h=0.36, fruit=fruit, seed=seed + i)
    # 西瓜
    for i in range(3):
        m.sphere(0.22, at=(1.15 - i * 0.05, -0.30 + i * 0.18, 1.38),
                 seg=16, rings=9, mat="CB_FruitGreen", smooth=True)
    # 菠萝
    for i, x in enumerate((-1.35, 1.35)):
        base = (x, -0.55, 1.15)
        prof = [(0.0, 0.0), (0.16, 0.04), (0.20, 0.20), (0.17, 0.42), (0.0, 0.48)]
        m.lathe(prof, seg=14, mat="CB_FruitYellow", smooth=True, at=base)
        for k in range(7):
            a = TAU * k / 7.0
            m.ribbon([(base[0], base[1], base[2] + 0.46),
                      (base[0] + math.cos(a) * 0.10, base[1] + math.sin(a) * 0.10,
                       base[2] + 0.66),
                      (base[0] + math.cos(a) * 0.16, base[1] + math.sin(a) * 0.16,
                       base[2] + 0.86)],
                     [0.07, 0.05, 0.01], mat="CB_FruitGreen", smooth=True, fold=0.02)
    # 秤（简化：木杆 + 两只盘）
    m.tube([(0.55, 0.35, 1.60), (0.55, 0.35, 2.05), (1.05, 0.35, 2.05)],
           0.025, seg=4, mat="Kit_WoodDark", smooth=True)
    for s in (0.75, 1.30):
        m.tube([(s, 0.35, 2.03), (s, 0.35, 1.82)], 0.008, seg=3,
               mat="Kit_Rope", smooth=True)
        m.lathe([(0.0, 0.0), (0.17, 0.02), (0.15, 0.08), (0.0, 0.09)],
                seg=14, mat="Kit_Brass", smooth=True, at=(s, 0.35, 1.76))
    return m


def stall_cloth(m, seed=13):
    stall_base(m, seed=seed, awning=("CB_CanvasRed", "CB_CanvasCream"))
    # 后架挂布：几幅有厚度的垂布
    for i, col in enumerate(("CB_CanvasBlue", "CB_CanvasYellow", "CB_CanvasRed",
                             "CB_CanvasGreen")):
        x = -1.15 + i * 0.78

        def fn(u, v, x=x):
            return (x + (u - 0.5) * 0.62 + 0.04 * math.sin(v * 3.0 + x),
                    0.70 + 0.05 * math.sin(u * 4.0),
                    2.42 - v * 1.05 - 0.06 * math.sin(u * math.pi))
        K.thick_surface(m, fn, 5, 9, thickness=0.018, mat=col, smooth=True)
    # 布卷
    for i in range(5):
        c = ("CB_CanvasCream", "CB_CanvasBlue", "CB_CanvasYellow",
             "CB_CanvasRed", "CB_CanvasGreen")[i]
        x = -1.20 + i * 0.60
        prof = [(0.0, 0.0), (0.13, 0.0), (0.13, 0.62), (0.0, 0.62)]
        m.lathe(prof, seg=12, mat=c, smooth=True,
                at=(x, -0.38, 1.22), scale=(1.0, 1.0, 1.0))
    # 剪刀/线轴
    m.torus(0.10, 0.014, seg=12, sides=4, mat="Kit_Iron",
            at=(-1.30, -0.60, 1.22), squash=1.0)
    for i in range(3):
        m.lathe([(0.0, 0.0), (0.06, 0.03), (0.06, 0.12), (0.0, 0.15)],
                seg=10, mat="CB_CanvasCream", smooth=True,
                at=(0.10 + i * 0.2, -0.55, 1.18))
    return m


def stall_pottery(m, seed=14):
    stall_base(m, seed=seed, awning=("CB_CanvasCream", "CB_CanvasCream"))
    for i in range(4):
        props.pot(m, (-1.15 + i * 0.42, -0.42, 1.10), h=0.34 + 0.06 * (i % 2),
                  r=0.17, mat="CB_Clay" if i % 2 else "CB_ClayDark")
    for i in range(3):
        props.pot(m, (-0.75 + i * 0.55, 0.45, 0.02), h=0.55 + 0.12 * (i % 2),
                  r=0.25, mat="CB_Clay" if i % 2 else "CB_ClayDark")
    # 挂碗
    for i in range(4):
        x = -1.0 + i * 0.48
        m.lathe([(0.0, 0.0), (0.16, 0.02), (0.18, 0.10), (0.0, 0.12)],
                seg=14, mat="CB_ShellCream", smooth=True, at=(x, 0.45, 2.50 + 0.06 * (i % 2)))
        m.tube([(x, 0.45, 2.88), (x, 0.45, 2.60)], 0.008, seg=3,
               mat="Kit_Rope", smooth=True)
    return m


def stall_grill(m, seed=15):
    stall_base(m, seed=seed, awning=("CB_CanvasRed", "CB_CanvasRed"), h=2.55)
    # 石砌炉台（圆润礁石 + 石台面，不用方块）
    flora.rock_chunk(m, (0.0, -0.35, -0.10), rx=1.05, ry=0.52, rz=0.48,
                     seed=1515, mat="Kit_RockDark")
    m.disc(0.82, 0.36, z=0.74, rings=3, seg=24, mat="Kit_RockMid",
           at=(0.0, -0.35, 0.0))
    # 炭火
    for i in range(7):
        x = -0.60 + i * 0.20
        m.sphere(0.07, at=(x, -0.35, 0.80), seg=8, rings=5,
                 mat="CB_Ember" if i % 2 else "CB_Fire", smooth=True)
    # 铁格栅
    for i in range(7):
        x = -0.72 + i * 0.24
        m.tube([(x, -0.62, 0.88), (x, -0.08, 0.88)], 0.018, seg=4,
               mat="Kit_Iron", smooth=True)
    # 烤串
    for i in range(4):
        x = -0.45 + i * 0.30
        m.tube([(x, -0.58, 0.92), (x, -0.10, 0.98)], 0.012, seg=4,
               mat="Kit_Iron", smooth=True)
        for k in range(3):
            m.sphere(0.05, at=(x, -0.50 + k * 0.13, 0.97), seg=8, rings=5,
                     mat="CB_FruitOrange", smooth=True)
    # 铁锅
    m.lathe([(0.0, 0.0), (0.24, 0.02), (0.26, 0.18), (0.24, 0.26), (0.0, 0.28)],
            seg=18, mat="Kit_Iron", smooth=True, at=(1.12, -0.30, 0.02))
    # 烟
    for i in range(3):
        pts = []
        for k in range(7):
            t = k / 6.0
            pts.append((0.15 + 0.18 * math.sin(t * 5.0 + i * 2.0) + i * 0.25,
                        -0.30 + 0.10 * math.cos(t * 4.0 + i),
                        0.95 + t * 1.25))
        m.tube(pts, [0.10 - 0.012 * k for k in range(7)], seg=6,
               mat="CB_Foam", smooth=True)
    return m


def stall_trinket(m, seed=16):
    stall_base(m, seed=seed, awning=("CB_CanvasBlue", "CB_CanvasCream"))
    # 宝箱（板条箱身 + 弧形盖）
    props.crate(m, (0.0, -0.30, 0.10), 1.25, 0.54, 0.62, mat="Kit_WoodDark",
                edge_mat="Kit_WoodLight")
    m.lathe([(0.0, 0.0), (0.60, 0.0), (0.60, 0.14), (0.46, 0.20), (0.0, 0.22)],
            seg=20, mat="Kit_WoodDark", smooth=True,
            at=(0.0, -0.30, 0.72), scale=(1.02, 0.55, 1.0))
    for xx in (-0.44, 0.44):
        m.tube([(xx, -0.62, 0.72), (xx, -0.62, 1.00)], 0.04, seg=5,
               mat="Kit_Brass", smooth=True)
    m.plank((0.0, -0.63, 0.62), (0.0, -0.63, 0.92), 0.20, 0.06,
            mat="Kit_Brass", camber=0.0)
    # 金币/贝壳/珍珠
    rnd = random.Random(seed)
    for i in range(10):
        m.lathe([(0.0, 0.0), (0.055, 0.0), (0.035, 0.02), (0.0, 0.025)],
                seg=10, mat="Kit_Brass", smooth=True,
                at=(-0.35 + rnd.uniform(0, 0.7), -0.30 + rnd.uniform(-0.1, 0.1),
                    0.80 + rnd.uniform(0, 0.06)))
    for i in range(4):
        flora.shell_scallop(m, (-1.10 + i * 0.24, -0.35, 1.10),
                            normal=(0, 0, 1), radius=0.18, height=0.10,
                            mat="CB_ShellPink" if i % 2 else "CB_ShellCream")
    for i in range(3):
        m.sphere(0.075, at=(0.55 + i * 0.18, -0.28, 1.18), seg=12, rings=7,
                 mat="CB_Pearl", smooth=True)
    # 吊挂的贝壳风铃
    for i in range(5):
        x = -1.15 + i * 0.55
        m.tube([(x, 0.20, 2.95), (x, 0.20, 2.58)], 0.008, seg=3,
               mat="Kit_Rope", smooth=True)
        flora.shell_scallop(m, (x, 0.20, 2.56), normal=(0, 0, 1),
                            radius=0.13, height=0.08,
                            mat="CB_ShellPink" if i % 2 else "CB_ShellCream")
    return m


def build_stalls(m):
    layout = [
        (stall_fish, (-6.0, -5.7), 0.0),
        (stall_fruit, (-1.3, -6.3), 0.0),
        (stall_cloth, (4.2, -5.9), 0.0),
        (stall_pottery, (8.9, -2.6), math.pi / 2),
        (stall_grill, (8.9, 1.6), math.pi / 2),
        (stall_trinket, (-1.8, 4.4), math.pi),
    ]
    for i, (fn, (cx, cy), yaw) in enumerate(layout):
        s = K.Surf()
        fn(s, seed=20 + i)
        mtx = Matrix.Translation((cx, cy, DECK_TOP)) @ Matrix.Rotation(yaw, 4, "Z")
        K.append_mesh(m, s, mtx)
    return m


# ---------------------------------------------------------------------------
# 灯笼串 / 彩旗 / 台面杂物
# ---------------------------------------------------------------------------
def build_strings(m):
    # 灯架塔 → 门 / 酒馆 / 东摊 / 西摊 / 北店
    top = Vector((0.6, -0.6, DECK_TOP + 8.2))
    anchors = [
        Vector((0.0, DECK_Y0 + 0.2, DECK_TOP + 3.4)),
        Vector((-4.2, 2.4, DECK_TOP + 4.8)),
        Vector((6.6, -1.0, DECK_TOP + 3.4)),
        Vector((-7.4, -2.4, DECK_TOP + 3.2)),
        Vector((2.6, 5.2, DECK_TOP + 3.6)),
    ]
    for a in anchors:
        props.lantern_string(m, top, a, sag=0.9, count=6, size=0.30)
    # 摊位之间的低灯串
    props.lantern_string(m, (-6.3, -5.4, DECK_TOP + 2.45),
                         (-1.6, -6.0, DECK_TOP + 2.45), sag=0.35, count=4, size=0.26)
    props.lantern_string(m, (-1.6, -6.0, DECK_TOP + 2.45),
                         (3.9, -5.6, DECK_TOP + 2.45), sag=0.35, count=4, size=0.26)
    # 彩旗
    props.bunting(m, top, anchors[0], sag=1.0, count=12)
    props.bunting(m, top, anchors[1], sag=0.9, count=10)
    props.bunting(m, top, anchors[2], sag=0.9, count=10)
    props.bunting(m, top, anchors[3], sag=0.9, count=10)
    props.bunting(m, top, anchors[4], sag=0.9, count=10)
    return m


def build_plaza_inlay(m):
    """广场中心：放射状木板圆台 + 木环 + 四角灯柱，压住大甲板的直线感。"""
    cx, cy = 0.6, -0.6
    n = 48
    for i in range(n):
        a = TAU * i / n
        p0 = (cx + math.cos(a) * 1.55, cy + math.sin(a) * 1.55, 0.04)
        p1 = (cx + math.cos(a) * 3.30, cy + math.sin(a) * 3.30, 0.04)
        mat = "Kit_WoodMid" if i % 3 else "Kit_WoodDark"
        m.plank(p0, p1, 0.30, 0.055, mat=mat, camber=0.0)
    m.torus(3.34, 0.055, seg=64, sides=6, mat="Kit_WoodDark",
            at=(cx, cy, 0.055), squash=0.7)
    m.torus(1.56, 0.045, seg=48, sides=5, mat="Kit_WoodDark",
            at=(cx, cy, 0.055), squash=0.7)
    # 四角灯柱
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        px, py = cx + math.cos(a) * 3.62, cy + math.sin(a) * 3.62
        props.post(m, (px, py, 0.04), 2.35, r=0.09, r_top=0.075,
                   mat="Kit_WoodDark")
        m.tube([(px, py, 2.30), (px + math.cos(a) * 0.30, py + math.sin(a) * 0.30, 2.30)],
               0.035, seg=5, mat="Kit_WoodDark", smooth=True)
        props.lantern(m, (px + math.cos(a) * 0.30, py + math.sin(a) * 0.30, 2.28),
                      size=0.25, hang=0.34)
        props.barrel(m, (px - math.cos(a) * 0.45, py - math.sin(a) * 0.45, 0.04),
                     h=0.72, r=0.26)
    # 中心一圈珊瑚石/贝壳装饰
    for k in range(12):
        a = TAU * k / 12.0 + 0.1
        flora.shell_scallop(m, (cx + math.cos(a) * 1.32, cy + math.sin(a) * 1.32, 0.06),
                            normal=(0, 0, 1), radius=0.17, height=0.09,
                            mat="CB_ShellCream" if k % 2 else "CB_ShellPink")
    return m


def build_plaza_market(m):
    """广场中央的鱼拍卖桌/鱼堆/凉棚，填住塔与摊位之间的空场。"""
    rnd = random.Random(930)
    # 两张拍卖长桌
    for cx, cy, yaw in ((-3.7, -3.2, 0.18), (4.5, -3.0, -0.12)):
        mtx = Matrix.Translation((cx, cy, DECK_TOP)) @ Matrix.Rotation(yaw, 4, "Z")
        t = K.Surf()
        t.plank((-1.25, 0.0, 0.80), (1.25, 0.0, 0.80), 0.92, 0.10,
                mat="Kit_WoodLight", camber=0.01)
        t.plank((-1.15, 0.0, 0.42), (1.15, 0.0, 0.42), 0.55, 0.05,
                mat="Kit_WoodDark", camber=0.0)
        for sx in (-1.05, 1.05):
            for sy in (-0.34, 0.34):
                t.tube([(sx, sy, 0.02), (sx, sy, 0.79)], 0.045, seg=5,
                       mat="Kit_WoodDark", smooth=True)
        # 鱼与筐
        for k in range(4):
            props.fish(t, (-0.85 + k * 0.52, rnd.uniform(-0.18, 0.18), 0.88),
                       length=0.55, height=0.15,
                       body_mat=("CB_FishSilver" if k % 2 else "CB_FishBlue"),
                       fin_mat="CB_FishYellow", yaw=rnd.uniform(-0.4, 0.4))
        props.basket(t, (1.45, 0.0, 0.02), r=0.26, h=0.32, fruit=0)
        # 秤
        t.tube([(0.55, 0.36, 0.86), (0.55, 0.36, 1.36), (1.02, 0.36, 1.36)],
               0.022, seg=4, mat="Kit_WoodDark", smooth=True)
        for sx in (0.72, 1.20):
            t.tube([(sx, 0.36, 1.34), (sx, 0.36, 1.16)], 0.007, seg=3,
                   mat="Kit_Rope", smooth=True)
            t.lathe([(0.0, 0.0), (0.15, 0.02), (0.13, 0.07), (0.0, 0.08)],
                    seg=12, mat="Kit_Brass", smooth=True, at=(sx, 0.36, 1.10))
        K.append_mesh(m, t, mtx)
    # 鱼堆（铺布 + 一堆鱼）
    tarp = K.Surf()

    def fn(u, v):
        return (-0.2 + (u - 0.5) * 2.6, -4.36 + (v - 0.5) * 1.5,
                0.035 + 0.02 * math.sin(u * 4.0) * math.sin(v * 3.0))
    K.thick_surface(tarp, fn, 8, 6, thickness=0.02, mat="CB_CanvasBlue", smooth=True)
    K.append_mesh(m, tarp, Matrix.Identity(4))
    for i in range(10):
        a = rnd.uniform(0, TAU)
        rr = rnd.uniform(0, 0.55)
        props.fish(m, (-0.2 + math.cos(a) * rr, -4.36 + math.sin(a) * rr,
                       0.10 + rnd.uniform(0, 0.16)),
                   length=rnd.uniform(0.45, 0.65), height=0.14,
                   body_mat=rnd.choice(["CB_FishSilver", "CB_FishBlue", "CB_FishRed"]),
                   fin_mat="CB_FishYellow", yaw=rnd.uniform(0, TAU))
    for i in range(2):
        props.basket(m, (-1.25 + i * 2.3, -4.4, 0.02), r=0.28, h=0.34, fruit=0)
    # 凉棚：四柱 + 条纹布顶（广场边）
    px, py = 2.2, -4.1
    for sx in (-0.8, 0.8):
        for sy in (-0.7, 0.7):
            m.tube([(px + sx, py + sy, 0.02), (px + sx, py + sy, 2.35)],
                   0.05, seg=5, mat="Kit_WoodDark", smooth=True)
    props.awning(m, (px, py + 0.7, 2.36), 2.15, 1.55, z_back=2.48, z_front=2.18,
                 sag=0.06, colors=["CB_CanvasCream", "CB_CanvasBlue"],
                 stripe_w=0.37, valance=0.18)
    return m


def build_boards(m):
    """广场告示板：悬赏/价目/航线图（纸片 + 木框 + 图钉）。"""
    specs = [(-4.9, -7.6, 0.3), (7.1, -6.9, -0.4)]
    for i, (x, y, yaw) in enumerate(specs):
        mtx = Matrix.Translation((x, y, DECK_TOP)) @ Matrix.Rotation(yaw, 4, "Z")
        b = K.Surf()
        props.post(b, (-1.3, 0, 0), 2.45, r=0.09, r_top=0.075, mat="Kit_WoodDark")
        props.post(b, (1.3, 0, 0), 2.45, r=0.09, r_top=0.075, mat="Kit_WoodDark")
        props.board(b, (0.0, -0.04, 1.45), 2.55, 1.45, 0.07, (0, -1, 0),
                    mat="Kit_WoodDark", trim_mat="Kit_WoodLight")
        rnd = random.Random(910 + i)
        for k in range(3):
            px = -0.75 + k * 0.72
            py = -0.10 - rnd.uniform(0.02, 0.10)
            props.board(b, (px, py, 1.55 + (k % 2) * 0.22), 0.44, 0.58, 0.015,
                        (0, -1, 0), mat="CB_Paper")
            z0 = 1.55 + (k % 2) * 0.22
            b.tube([(px - 0.10, py - 0.05, z0 + 0.22),
                    (px + 0.10, py - 0.05, z0 + 0.22)],
                   0.008, seg=3, mat="CB_Ink", smooth=True)
            # 手写墨线 + 红章
            for j in range(3):
                b.tube([(px - 0.16, py - 0.05, z0 + 0.10 - j * 0.10),
                        (px + 0.14 - 0.05 * j, py - 0.05, z0 + 0.10 - j * 0.10)],
                       0.006, seg=3, mat="CB_Ink", smooth=True)
            b.disc(0.055, 0.055, z=0.0, rings=2, seg=10, mat="CB_CanvasRed",
                   at=(px + 0.10, py - 0.05, z0 - 0.16))
        # 顶部小遮檐
        b.plank((-1.45, -0.05, 2.30), (1.45, -0.05, 2.30), 0.55, 0.06,
                mat="Kit_WoodDark", camber=0.02)
        K.append_mesh(m, b, mtx)
    return m


def build_beach(m):
    """岛面沙滩区：漂流木、蟹笼、浮标、晾网、鱼干架、卵石小径（本地 z=-0.48=岛面）。"""
    gz = DECK_TOP - 0.48
    rnd = random.Random(720)

    def driftwood(x, y, yaw, L=2.6):
        out = Vector((math.cos(yaw), math.sin(yaw), 0))
        side = Vector((-math.sin(yaw), math.cos(yaw), 0))
        pts = []
        for i in range(7):
            t = i / 6.0
            pts.append((x + out.x * L * t + side.x * 0.16 * math.sin(t * 4.0),
                        y + out.y * L * t + side.y * 0.16 * math.sin(t * 4.0),
                        gz + 0.16 + 0.05 * math.sin(t * 3.0)))
        m.tube(pts, [0.16, 0.15, 0.13, 0.11, 0.09, 0.06, 0.03], seg=7,
               mat="Kit_WoodDark", smooth=True)
        for k in (2, 4):
            p = Vector(pts[k])
            m.tube([p, p + side * 0.55 + Vector((0, 0, 0.28)),
                    p + side * 0.85 + Vector((0, 0, 0.55))],
                   [0.06, 0.035, 0.012], seg=5, mat="Kit_WoodDark", smooth=True)

    # 漂流木与礁石
    for x, y, yaw in ((13.6, 1.4, 0.7), (-13.2, -5.6, -0.9), (6.4, 9.2, 2.4)):
        driftwood(x, y, yaw)
        flora.rock_chunk(m, (x + 0.9, y + 0.4, gz), rx=0.6, ry=0.45, rz=0.30,
                         seed=721 + int(x))
    # 蟹笼堆
    for x, y, n in ((13.2, 4.8, 3), (-13.6, 1.2, 2), (-7.4, -10.2, 2)):
        for i in range(n):
            props.crab_pot(m, (x + 0.10 * i, y + 0.08 * i, gz + 0.32 * i),
                           r=0.32, h=0.38)
    # 浮标
    for x, y, col in ((12.8, 7.6, "CB_CanvasRed"), (-12.8, 6.2, "CB_CanvasYellow"),
                      (7.6, -10.0, "CB_CanvasBlue")):
        m.tube([(x, y, gz), (x, y, gz + 1.1)], 0.045, seg=5,
               mat="Kit_WoodDark", smooth=True)
        props.buoy(m, (x, y + 0.02, gz + 0.55), h=0.62, r=0.20, mat=col)
    # 晾网架
    for x, y, yaw in ((13.4, -1.8, 0.4), (-12.6, -2.6, -0.3)):
        out = Vector((math.cos(yaw), math.sin(yaw), 0))
        for s in (-1, 1):
            p = Vector((x, y, gz)) + out * (s * 1.2)
            m.tube([p, p + Vector((0, 0, 2.0))], 0.06, seg=5,
                   mat="Kit_WoodDark", smooth=True)
        a = Vector((x, y, gz + 1.95)) + out * (-1.2)
        b = Vector((x, y, gz + 1.95)) + out * 1.2
        m.tube([a, b], 0.045, seg=5, mat="Kit_WoodDark", smooth=True)
        props.net_panel(m, a, b, width=2.0, height=1.45, sag=0.24)
    # 鱼干架
    for x, y, yaw in ((11.4, 6.8, 0.0), (-7.0, 9.2, 1.4)):
        m.tube([(x, y, gz), (x, y, gz + 1.75)], 0.055, seg=5,
               mat="Kit_WoodDark", smooth=True)
        m.tube([(x, y, gz + 1.70), (x + 1.3 * math.cos(yaw), y + 1.3 * math.sin(yaw),
                                    gz + 1.70)], 0.04, seg=5,
               mat="Kit_WoodDark", smooth=True)
        for k in range(3):
            fx = x + (0.35 + 0.34 * k) * math.cos(yaw)
            fy = y + (0.35 + 0.34 * k) * math.sin(yaw)
            props.fish(m, (fx, fy, gz + 1.64), length=0.52, height=0.15,
                       body_mat="CB_FishSilver" if k % 2 else "CB_FishBlue",
                       fin_mat="CB_FishYellow", vertical=True, yaw=yaw)
    # 木桶/货箱/绳圈
    for x, y in ((14.0, -0.4), (-14.2, -6.0), (9.0, 9.0), (-9.6, 9.4)):
        if rnd.random() < 0.5:
            props.barrel(m, (x, y, gz), h=0.78, r=0.30)
        else:
            props.crate(m, (x, y, gz), 0.70, 0.55, 0.60, mat="Kit_WoodLight")
    props.rope_coil(m, (-12.2, -7.6, gz), r=0.30)
    props.rope_coil(m, (12.0, 8.9, gz), r=0.26)
    for i, (fx, fy) in enumerate(((-12.6, 3.6), (12.4, 3.0), (-8.4, 9.6),
                                   (8.6, 9.8), (-11.8, -9.2), (5.2, -10.4))):
        flora.flower_bush(m, (fx, fy, gz + 0.02), size=0.75, seed=780 + i)
    # 卵石小径：南门 → 台阶
    for i in range(7):
        t = i / 6.0
        m.disc(0.42 - 0.04 * (i % 2), 0.30, z=gz + 0.02, rings=2, seg=12,
               mat="Kit_RockLight" if i % 2 else "Kit_SandDark",
               at=(-0.9 + 0.30 * i + 0.5 * math.sin(t * 3.0), -10.6 + t * 1.5, 0.0))
    # 沙纹（浅弧线）
    for i in range(22):
        a0 = rnd.uniform(0, TAU)
        rr = rnd.uniform(12.2, 15.6)
        span = rnd.uniform(0.30, 0.65)
        pts = []
        for k in range(7):
            a = a0 + span * k / 6.0
            pts.append((math.cos(a) * (rr + 0.12 * math.sin(a * 3 + i)),
                        math.sin(a) * (rr + 0.12 * math.sin(a * 3 + i)),
                        gz + 0.012))
        m.tube(pts, 0.012, seg=3, mat="Kit_SandDark", smooth=True)
    # 沙滩上的贝壳/海星/草簇
    for i in range(16):
        a = rnd.uniform(0, TAU)
        r = rnd.uniform(12.4, 15.8)
        px, py = math.cos(a) * r, math.sin(a) * r
        if abs(px) < 11.5 and -8.6 < py < 6.5:
            continue
        if px > 10.0 and py < -3.6:
            continue
        if rnd.random() < 0.45:
            flora.shell_scallop(m, (px, py, gz + 0.04), normal=(0, 0, 1),
                                radius=rnd.uniform(0.12, 0.22), height=0.09,
                                mat="CB_ShellPink" if i % 2 else "CB_ShellCream")
        elif rnd.random() < 0.6:
            flora.starfish(m, (px, py, gz + 0.02), r=rnd.uniform(0.16, 0.26),
                           mat="CB_CoralOrange" if i % 2 else "CB_CoralRed")
        else:
            flora.grass_tuft(m, (px, py, gz + 0.02), size=rnd.uniform(0.35, 0.6),
                             seed=760 + i)
    return m


def build_clutter(m):
    rnd = random.Random(601)
    spots = [(-8.4, -5.9), (-4.6, -7.2), (1.2, -7.3), (6.4, -6.8),
             (9.6, -2.3), (9.4, 3.4), (6.6, 5.4), (-6.4, 5.0),
             (-9.6, -1.0), (-3.2, 0.9), (2.3, -2.6), (7.4, -3.9)]
    for i, (x, y) in enumerate(spots):
        kind = i % 5
        if kind == 0:
            props.crate(m, (x, y, DECK_TOP), 0.72, 0.55, 0.62,
                        mat="Kit_WoodLight" if i % 2 else "Kit_WoodMid")
        elif kind == 1:
            props.barrel(m, (x, y, DECK_TOP), h=0.82, r=0.30)
        elif kind == 2:
            props.basket(m, (x, y, DECK_TOP), r=0.28, h=0.36,
                         fruit=rnd.randint(0, 4), seed=700 + i)
        elif kind == 3:
            props.rope_coil(m, (x, y, DECK_TOP), r=0.28)
        else:
            props.sack(m, (x, y, DECK_TOP), h=0.58, r=0.24)
    # 鱼干架
    for x, y, yaw in ((8.9, -5.9, 0.3), (-8.9, 1.4, -0.6)):
        m.tube([(x, y, DECK_TOP), (x, y, DECK_TOP + 1.9)], 0.05, seg=5,
               mat="Kit_WoodDark", smooth=True)
        m.tube([(x, y, DECK_TOP + 1.85), (x + 1.2 * math.cos(yaw), y + 1.2 * math.sin(yaw),
                                          DECK_TOP + 1.85)], 0.035, seg=5,
               mat="Kit_WoodDark", smooth=True)
        for k in range(3):
            fx = x + (0.35 + k * 0.35) * math.cos(yaw)
            fy = y + (0.35 + k * 0.35) * math.sin(yaw)
            props.fish(m, (fx, fy, DECK_TOP + 1.80), length=0.55, height=0.15,
                       body_mat="CB_FishBlue" if k % 2 else "CB_FishSilver",
                       fin_mat="CB_FishYellow", vertical=True, yaw=yaw)
    # 广场长桌与长凳
    for x, y, yaw in ((-3.2, 0.6, 0.2), (7.0, 1.4, -0.3)):
        mtx = Matrix.Translation((x, y, DECK_TOP)) @ Matrix.Rotation(yaw, 4, "Z")
        tbl = K.Surf()
        tbl.plank((-0.9, 0.0, 0.78), (0.9, 0.0, 0.78), 0.72, 0.09,
                  mat="Kit_WoodLight", camber=0.01)
        for sx in (-0.72, 0.72):
            tbl.tube([(sx, 0, 0.02), (sx, 0, 0.76)], 0.045, seg=5,
                     mat="Kit_WoodDark", smooth=True)
        for s in (-1, 1):
            tbl.plank((-0.95, s * 0.62, 0.42), (0.95, s * 0.62, 0.42), 0.30, 0.07,
                      mat="Kit_WoodMid", camber=0.008)
            for sx in (-0.7, 0.7):
                tbl.tube([(sx, s * 0.62, 0.02), (sx, s * 0.62, 0.40)],
                         0.035, seg=4, mat="Kit_WoodDark", smooth=True)
        # 桌上杯子/盘子
        for k in range(3):
            tbl.lathe([(0.0, 0.0), (0.06, 0.01), (0.065, 0.13), (0.0, 0.14)],
                      seg=10, mat="CB_CanvasCream", smooth=True,
                      at=(-0.5 + k * 0.45, 0.05 * (k % 2), 0.83))
        K.append_mesh(m, tbl, mtx)
    return m


# ---------------------------------------------------------------------------
# 总装
# ---------------------------------------------------------------------------
def build_market():
    m = K.Surf()
    build_deck(m)
    build_stairs(m)
    build_gate(m)
    build_light_tower(m)
    build_jetty(m)
    build_plaza_inlay(m)
    build_plaza_market(m)
    build_stalls(m)
    build_boards(m)
    build_beach(m)
    build_strings(m)
    build_clutter(m)
    obj = m.to_object("CoralBay_Market")
    K.finish(obj, weld=True, smooth_all=False)
    return [obj]


def main():
    K.reset_scene()
    objs = build_market()
    K.stats(objs, "CoralBay_Market")
    K.preview(objs, os.path.join(K.WORK_DIR, "market_check.jpg"),
              cam=(28, -34, 20), target=(0, -1, 2.5), res=(1100, 700), samples=32)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(K.WORK_DIR, "market_check.blend"))


if __name__ == "__main__":
    main()
