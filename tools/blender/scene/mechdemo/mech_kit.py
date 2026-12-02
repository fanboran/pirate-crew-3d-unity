# -*- coding: utf-8 -*-
"""mechdemo/mech_kit.py —— 「机械标准件」曲面/硬表面建模库（Blender 无头）。

参考口径（压缩上下文后仍按这份做）：
- 2:1 等距、现代超合金微缩沙盘；胖、圆、厚、油亮、干净，无写实脏旧。
- 主参考《高级战争》：胖墩墩 SD 比例、网格可读性、1px 亮边 + 深色漫画线。
- 《洛克人 EXE》赛璐璐 vs 像素：角色/场景共用同一套分色与明暗。
- 禁圆拱顶；建筑用**平顶 + 厚倒角 + 胖机械**。
- 跳跃参数：30 m/s / 13 m 间隔判据；平台间距 8～13 m。

几何口径：1 单位 = 1 m；标准格 2 m；站面顶 z=0；零件原点 = 底面中心。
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
import style_tokens as ST

TAU = math.pi * 2.0

# ---------------------------------------------------------------------------
# 0. 机械色板（烤漆主色 + 冷银骨架 + 少量发光）
# ---------------------------------------------------------------------------
ME_SLOTS = {
    "ME_Red":        ("D9433A", 0.42, 0.05),
    "ME_Yellow":     ("F7CB15", 0.42, 0.05),
    "ME_Blue":       ("2F6FD0", 0.42, 0.05),
    "ME_Green":      ("2FA36B", 0.42, 0.05),
    "ME_Orange":     ("E8782E", 0.42, 0.05),
    "ME_Cream":      ("F2E6CF", 0.48, 0.00),
    "ME_Silver":     ("B9C3CC", 0.38, 0.45),
    "ME_SilverDark": ("6F7C88", 0.44, 0.35),
    "ME_Gunmetal":   ("4A5560", 0.50, 0.25),
    "ME_Black":      ("2A2E36", 0.55, 0.10),
    "ME_Groove":     ("0B0D12", 0.35, 0.00),
    "ME_Glow":       ("6FE6E0", 0.28, 0.00),
    "ME_Glass":      ("1E3A4A", 0.20, 0.30),
    "ME_Rubber":     ("33363C", 0.78, 0.00),
}

for _name, (_hex, _rough, _metal) in ME_SLOTS.items():
    ST.SLOTS[_name] = {"hex": "#" + _hex, "roughness": _rough, "metallic": _metal}

# 发光面板（Blender 预览用；Unity 侧由材质配方/自发光近似）
K.EMISSIVE["ME_Glow"] = 0.8


# ---------------------------------------------------------------------------
# 1. 硬表面基础件
# ---------------------------------------------------------------------------
def chamfer_rect(hx, hy, c):
    """倒角矩形（8 点，逆时针）；c = 45° 倒角。"""
    c = max(0.001, min(c, min(hx, hy) * 0.9))
    return [(hx - c, -hy), (hx, -hy + c), (hx, hy - c), (hx - c, hy),
            (-hx + c, hy), (-hx, hy - c), (-hx, -hy + c), (-hx + c, -hy)]


def bevel_box(m, size, at=(0, 0, 0), bevel=0.10, mat="ME_SilverDark",
              smooth=False, rz=0.0, top_inset=None, bottom_inset=None):
    """胖倒角方体：四角 45° 倒角 + 上下沿倒角；at = 底面中心。"""
    sx, sy, sz = size
    hx, hy = sx / 2.0, sy / 2.0
    b = max(0.005, min(bevel, min(hx, hy) * 0.45, sz * 0.45))
    bi = b if bottom_inset is None else max(0.0, bottom_inset)
    ti = b if top_inset is None else max(0.0, top_inset)
    levels = [(0.0, bi), (b, 0.0), (max(b, sz - b), 0.0), (sz, ti)]
    rings = []
    for z, inset in levels:
        c = max(0.015, b - inset * 0.55)
        pts = chamfer_rect(hx - inset, hy - inset, c)
        rings.append([(x, y, z) for x, y in pts])
    verts = []
    for r in rings:
        verts.extend(r)
    n = len(rings[0])
    faces = []
    for k in range(len(rings) - 1):
        a = k * n
        bb = (k + 1) * n
        for i in range(n):
            j = (i + 1) % n
            faces.append((a + i, a + j, bb + j, bb + i))
    faces.append(tuple(range(n - 1, -1, -1)))
    last = (len(rings) - 1) * n
    faces.append(tuple(range(last, last + n)))
    m.add(verts, faces, at=at, rz=rz, mat=mat, smooth=smooth)


def plate(m, size, at, bevel=0.04, mat="ME_SilverDark", rz=0.0, smooth=False):
    bevel_box(m, size, at, bevel=min(bevel, size[2] * 0.4), mat=mat, rz=rz, smooth=smooth)


def frame_rect(m, w, h, bar=0.10, thick=0.10, at=(0, 0, 0), mat="ME_Silver",
               rz=0.0, z=0.0):
    """矩形框（四根胖倒角条），局部 XY 平面。"""
    bar = max(bar, 0.09)
    thick = max(thick, 0.08)
    bevel_box(m, (w, bar, thick), (at[0], at[1] + h / 2 - bar / 2, at[2] + z),
              bar * 0.35, mat, rz=rz)
    bevel_box(m, (w, bar, thick), (at[0], at[1] - h / 2 + bar / 2, at[2] + z),
              bar * 0.35, mat, rz=rz)
    bevel_box(m, (bar, h - 2 * bar, thick), (at[0] - w / 2 + bar / 2, at[1], at[2] + z),
              bar * 0.35, mat, rz=rz)
    bevel_box(m, (bar, h - 2 * bar, thick), (at[0] + w / 2 - bar / 2, at[1], at[2] + z),
              bar * 0.35, mat, rz=rz)


def rivet(m, at, size=0.10, mat="ME_Silver"):
    size = max(size, 0.14)
    bevel_box(m, (size, size, size * 0.55), at, size * 0.3, mat)


def rivet_row(m, a, b, count, size=0.10, mat="ME_Silver", z=0.0):
    a, b = Vector(a), Vector(b)
    for i in range(count):
        p = a.lerp(b, (i + 0.5) / count)
        rivet(m, (p.x, p.y, p.z + z), size, mat)


def hex_bolt(m, at, r=0.11, h=0.08, mat="ME_Silver"):
    r = max(r, 0.13)
    m.lathe([(0.0, 0.0), (r, 0.0), (r, h * 0.72), (r * 0.78, h), (0.0, h)],
            seg=6, mat=mat, smooth=False, at=at)


def seam(m, a, b, width=0.035, mat="ME_Black", z=0.012):
    """表面深色拼缝：在 XY 平面上一条窄条。"""
    width = max(width, 0.085)
    a, b = Vector(a), Vector(b)
    d = b - a
    L = d.length
    if L < 1e-5:
        return
    t = d.normalized()
    side = Vector((-t.y, t.x, 0.0))
    w = width / 2.0
    m.add([tuple(a - side * w + Vector((0, 0, z))),
           tuple(a + side * w + Vector((0, 0, z))),
           tuple(b + side * w + Vector((0, 0, z))),
           tuple(b - side * w + Vector((0, 0, z)))],
          [(0, 1, 2, 3)], mat=mat, smooth=False)


def hazard_plate(m, w, h, at=(0, 0, 0), mat_a="ME_Yellow", mat_b="ME_Black",
                 frame="ME_SilverDark", stripe=0.22, rz=0.0):
    """黄黑警示条（局部 XY，法线 +Z）：黄底 + 黑斜条 + 银框。"""
    plate(m, (w, h, 0.045), at, 0.018, mat_b, rz=rz)
    n = max(2, int(w / stripe))
    bar_w = max(stripe * 0.55, 0.11)
    for i in range(n):
        x = -w / 2 + (i + 0.5) * (w / n)
        # 斜条：小胖盒旋转 45°（在平面内），长度受带高约束
        L = min(h * 1.15, 0.55)
        bevel_box(m, (bar_w, L, 0.055), (at[0] + x, at[1], at[2] + 0.02),
                  bar_w * 0.25, mat_a, rz=rz + math.radians(45))
    frame_rect(m, w, h, 0.09, 0.10, at, frame, rz=rz, z=0.045)


def _orient_matrix(at, normal, rz=0.0):
    n = Vector(normal).normalized()
    q = n.to_track_quat("Z", "Y")
    return Matrix.Translation(Vector(at)) @ q.to_matrix().to_4x4() @ Matrix.Rotation(rz, 4, "Z")


def hazard_plate_oriented(m, w, h, at, normal, rz=0.0, mat_a="ME_Yellow",
                          mat_b="ME_Black", frame="ME_SilverDark", stripe=0.22):
    local = K.Surf()
    hazard_plate(local, w, h, (0, 0, 0), mat_a, mat_b, frame, stripe)
    K.append_mesh(m, local, _orient_matrix(at, normal, rz))


def wall_frame(m, w, h, at, normal, bar=0.06, depth=0.06, mat="ME_Silver",
               rz=0.0):
    local = K.Surf()
    frame_rect(local, w, h, bar, depth, (0, 0, 0), mat)
    K.append_mesh(m, local, _orient_matrix(at, normal, rz))


def vent_panel(m, w, h, at=(0, 0, 0), normal=(0, 0, 1), mat="ME_SilverDark",
               slats=5, rz=0.0):
    """格栅：局部 XY 平面（法线 +Z）→ 按 normal 旋转落位。"""
    local = K.Surf()
    frame_rect(local, w, h, 0.11, 0.13, (0, 0, 0), "ME_Silver", z=0.0)
    plate(local, (w - 0.18, h - 0.18, 0.03), (0, 0, 0.02), 0.01, mat)
    for i in range(slats):
        y = -h / 2 + 0.14 + i * (h - 0.28) / max(1, slats - 1)
        bevel_box(local, (w - 0.24, 0.075, 0.075), (0, y, 0.055),
                  0.012, "ME_Silver", smooth=False)
    n = Vector(normal).normalized()
    q = n.to_track_quat("Z", "Y")
    M = Matrix.Translation(Vector(at)) @ q.to_matrix().to_4x4() @ Matrix.Rotation(rz, 4, "Z")
    K.append_mesh(m, local, M)


def pipe_run(m, points, r=0.10, mat="ME_Silver", flange_every=1, flange_mat="ME_SilverDark",
             flanges=True, seg=10):
    pts = [Vector(p) for p in points]
    r = max(r, 0.12)
    m.tube(pts, r, seg=seg, mat=mat, smooth=True)
    if flanges:
        for i in range(1, len(pts) - 1, max(1, flange_every)):
            p = pts[i]
            m.torus(r * 1.35, max(r * 0.34, 0.07), seg=12, sides=6, mat=flange_mat,
                    at=tuple(p), axis="Z", squash=1.0)
    return pts


def pipe_elbow(m, a, b, r=0.10, mat="ME_Silver", bend=0.35):
    """L 形管：两段直管 + 弯头球。"""
    a, b = Vector(a), Vector(b)
    mid = Vector((b.x, a.y, a.z))
    m.tube([a, mid], r, seg=10, mat=mat, smooth=True)
    m.tube([mid, b], r, seg=10, mat=mat, smooth=True)
    m.sphere(r * 1.25, at=tuple(mid), seg=12, rings=7, mat=mat, smooth=True)


def railing(m, a, b, h=1.0, mat="ME_Yellow", post_mat="ME_SilverDark",
            post_step=0.9, post_r=0.095, rail_r=0.075):
    a, b = Vector(a), Vector(b)
    d = b - a
    L = d.length
    n = max(2, int(round(L / post_step)))
    for i in range(n + 1):
        p = a.lerp(b, i / n)
        m.tube([p, p + Vector((0, 0, h))], post_r, seg=6, mat=post_mat, smooth=True)
    for frac in (0.55, 1.0):
        m.tube([a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac))],
               rail_r, seg=6, mat=mat, smooth=True)


def ladder(m, base, h=2.2, w=0.55, mat="ME_SilverDark", rung="ME_Yellow",
           yaw=0.0):
    """竖直爬梯：局部 XZ 平面（梯级沿 X，梯面法线 ±Y），yaw 旋转到目标墙面。

    默认 yaw=0 面向 ±Y；贴在 ±X 墙面（平台右侧/油罐/筒仓）必须 yaw=90，
    否则梯级会横着插进墙体——这是第一版平台/罐体的真实穿模来源。
    """
    local = K.Surf()
    for s in (-1, 1):
        local.tube([(s * w / 2, 0, 0), (s * w / 2, 0, h)],
                   0.08, seg=6, mat=mat, smooth=True)
    n = max(3, int(h / 0.28))
    for i in range(1, n):
        z = h * i / n
        local.tube([(-w / 2, 0, z), (w / 2, 0, z)],
                   0.06, seg=5, mat=rung, smooth=True)
    K.append_mesh(m, local,
                  Matrix.Translation(Vector(base)) @ Matrix.Rotation(yaw, 4, "Z"))


# ---------------------------------------------------------------------------
# 2. 标准件：地砖 / 平台 / 平顶建筑 / 吊机 / 货柜 / 灯 / 管 / 栏杆 / 栈道
# ---------------------------------------------------------------------------
def part_tile(name="Mech_Tile", at=(0, 0, 0), yaw=0.0, variant=0):
    """2×2 标准地砖：顶面 z=0，厚 0.12；45° 倒角 + 拼缝 + 角铆钉 + 警示条。"""
    m = K.Surf()
    bevel_box(m, (2.0, 2.0, 0.12), (0, 0, -0.12), 0.055, "ME_Gunmetal", smooth=False)
    bevel_box(m, (1.86, 1.86, 0.035), (0, 0, -0.015), 0.018, "ME_Cream")
    frame_rect(m, 1.94, 1.94, 0.06, 0.05, (0, 0, 0.01), "ME_Gunmetal")
    # 拼缝
    seam(m, (-0.93, 0, 0), (0.93, 0, 0), 0.035, "ME_Black", z=0.024)
    seam(m, (0, -0.93, 0), (0, 0.93, 0), 0.035, "ME_Black", z=0.024)
    for sx in (-0.82, 0.82):
        for sy in (-0.82, 0.82):
            rivet(m, (sx, sy, 0.0), 0.11, "ME_Silver")
    # 边缘警示条（沿 -Y 边）
    hazard_plate(m, 1.55, 0.28, (0, -0.82, 0.0), stripe=0.20)
    if variant % 2 == 1:
        # 中央圆形舱盖 / 格栅
        m.lathe([(0.0, 0.0), (0.34, 0.02), (0.38, 0.08), (0.30, 0.12), (0.0, 0.13)],
                seg=20, mat="ME_SilverDark", smooth=True, at=(0, 0, -0.01))
        m.torus(0.34, 0.05, seg=20, sides=6, mat="ME_Silver", at=(0, 0, 0.11), squash=0.6)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_platform(name="Mech_Platform", at=(0, 0, 0), yaw=0.0, size=(8.0, 8.0)):
    """浮空平台：顶面 z=0，厚甲板 + 底部桁架/引擎舱 + 边缘防撞 + 栏杆/爬梯。"""
    sx, sy = size
    m = K.Surf()
    # 甲板：基座 Gunmetal，顶板 SilverDark（第一版可见面；受光 #677583，
    # 吃硬阴影 #414B57，不是第三种材质；浅色只留给建筑屋顶/设备）。
    # 【分层】基座顶面 -0.06，顶板占 [-0.06, 0]：两层顶面不能同为 z=0，否则整块甲板
    # 共面 z-fighting（两个机械场景都踩过）。
    bevel_box(m, (sx, sy, 0.52), (0, 0, -0.58), 0.14, "ME_Gunmetal")
    bevel_box(m, (sx - 0.16, sy - 0.16, 0.06), (0, 0, -0.06), 0.03, "ME_SilverDark")
    # 顶面拼缝 + 角铆钉。甲板保持深灰金属底，奶油地砖只沿边缘成带走（part_tile），
    # 不铺满整块甲板——第一版观感是“深色船甲板 + 边缘浅色步道”，不是整片奶油格。
    for i in range(1, int(sx / 2)):
        x = -sx / 2 + i * 2.0
        seam(m, (x, -sy / 2 + 0.2, 0), (x, sy / 2 - 0.2, 0), 0.035, "ME_Black", z=0.006)
    for j in range(1, int(sy / 2)):
        y = -sy / 2 + j * 2.0
        seam(m, (-sx / 2 + 0.2, y, 0), (sx / 2 - 0.2, y, 0), 0.035, "ME_Black", z=0.006)
    for sx2 in (-sx / 2 + 0.22, sx / 2 - 0.22):
        for sy2 in (-sy / 2 + 0.22, sy / 2 - 0.22):
            rivet(m, (sx2, sy2, 0.0), 0.13, "ME_Silver")
    # 边缘防撞块 + 警示条
    for s in (-1, 1):
        for i in range(4):
            x = -sx / 2 + (i + 0.5) * sx / 4
            bevel_box(m, (sx / 4 - 0.10, 0.22, 0.20), (x, s * (sy / 2 - 0.02), -0.10),
                      0.055, "ME_Red" if i % 2 else "ME_Yellow")
        hazard_plate(m, sx - 0.4, 0.24, (0, s * (sy / 2 - 0.20), 0.0), stripe=0.24)
        # 侧裙板（奶油/红），把厚甲板收成“船体”
        bevel_box(m, (sx - 0.5, 0.16, 0.46), (0, s * (sy / 2 - 0.06), -0.50),
                  0.04, "ME_Cream")
        bevel_box(m, (sx - 0.5, 0.10, 0.12), (0, s * (sy / 2 - 0.13), -0.28),
                  0.025, "ME_Red")
    # 两侧悬浮舱（大圆筒 + 发光环）
    for sx2 in (-sx / 2 + 1.45, sx / 2 - 1.45):
        m.lathe([(0.0, 0.0), (0.52, 0.05), (0.56, 0.30), (0.48, 0.62), (0.0, 0.66)],
                seg=20, mat="ME_SilverDark", smooth=True, at=(sx2, 0, -1.62))
        m.torus(0.56, 0.055, seg=22, sides=6, mat="ME_Glow",
                at=(sx2, 0, -1.28), squash=0.75)
        m.tube([(sx2, 0, -1.60), (sx2 * 0.55, 0, -1.05)], 0.06, seg=6,
               mat="ME_Gunmetal", smooth=True)
    # 底部纵梁/横梁 + 桁架
    for y in (-sy / 2 + 0.6, 0.0, sy / 2 - 0.6):
        bevel_box(m, (sx - 0.6, 0.28, 0.30), (0, y, -0.84), 0.06, "ME_SilverDark")
    for x in (-sx / 2 + 0.7, 0.0, sx / 2 - 0.7):
        bevel_box(m, (0.26, sy - 0.6, 0.24), (x, 0, -1.02), 0.05, "ME_SilverDark")
    for s in (-1, 1):
        m.tube([(-sx / 2 + 0.6, s * (sy / 2 - 0.5), -0.22),
                (0.0, s * (sy / 2 - 0.5), -0.95),
                (sx / 2 - 0.6, s * (sy / 2 - 0.5), -0.22)],
               0.10, seg=6, mat="ME_SilverDark", smooth=True)
    # 中央引擎舱 + 发光环 + 通风鳍
    m.lathe([(0.0, 0.0), (0.95, 0.06), (1.05, 0.35), (0.92, 0.75), (0.55, 0.92), (0.0, 0.96)],
            seg=24, mat="ME_SilverDark", smooth=True, at=(0, 0, -1.62))
    m.torus(0.92, 0.075, seg=28, sides=6, mat="ME_Glow", at=(0, 0, -1.18), squash=0.8)
    for i in range(8):
        a = TAU * i / 8.0
        bevel_box(m, (0.10, 0.42, 0.20), (math.cos(a) * 1.02, math.sin(a) * 1.02, -1.52),
                  0.03, "ME_Gunmetal", rz=a)
    # 四角推进器
    for sx2 in (-sx / 2 + 0.9, sx / 2 - 0.9):
        for sy2 in (-sy / 2 + 0.9, sy / 2 - 0.9):
            m.lathe([(0.0, 0.0), (0.34, 0.04), (0.38, 0.30), (0.26, 0.48), (0.0, 0.50)],
                    seg=16, mat="ME_SilverDark", smooth=True, at=(sx2, sy2, -1.42))
            m.torus(0.30, 0.045, seg=16, sides=6, mat="ME_Glow",
                    at=(sx2, sy2, -1.10), squash=0.7)
    # 栏杆（后/左两条边；前缘留给跳跃）
    rail_h = 1.0
    railing(m, (-sx / 2 + 0.25, sy / 2 - 0.22, 0), (sx / 2 - 0.25, sy / 2 - 0.22, 0),
            h=rail_h, mat="ME_Yellow", post_mat="ME_SilverDark")
    railing(m, (-sx / 2 + 0.22, -sy / 2 + 0.25, 0), (-sx / 2 + 0.22, sy / 2 - 0.25, 0),
            h=rail_h, mat="ME_Yellow", post_mat="ME_SilverDark")
    # 爬梯（右侧）
    ladder(m, (sx / 2 + 0.04, -sy / 2 + 0.9, -2.0), h=2.0, w=0.55,
           yaw=math.radians(90))
    # 顶部边缘大铆钉
    for i in range(5):
        x = -sx / 2 + 0.5 + i * (sx - 1.0) / 4
        hex_bolt(m, (x, -sy / 2 + 0.30, 0.0), 0.08, 0.06, "ME_Silver")
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def _digit_7seg(m, x, z, w, h, mask, mat="ME_Black", t=0.10, y=-0.012):
    """在 XZ 平面（法线 -Y）画 7 段数字；mask 位：a b c d e f g。"""
    seg = [
        (0b0000001, (x - w / 2, z + h, w, t)),
        (0b0000010, (x + w / 2, z + h / 2, t, h / 2)),
        (0b0000100, (x + w / 2, z, t, h / 2)),
        (0b0001000, (x - w / 2, z, w, t)),
        (0b0010000, (x - w / 2, z, t, h / 2)),
        (0b0100000, (x - w / 2, z + h / 2, t, h / 2)),
        (0b1000000, (x - w / 2, z + h / 2, w, t)),
    ]
    for bit, (cx, cz, sw, sh) in seg:
        if mask & bit:
            bevel_box(m, (sw, 0.035, sh), (cx, y, cz - sh / 2), 0.012, mat)


def part_building(name="Mech_Building", at=(0, 0, 0), yaw=0.0):
    """4×4 平顶胖机械建筑：烤漆墙 + 厚倒角 + 平顶女儿墙 + 门/窗/管/格栅/编号。"""
    m = K.Surf()
    W, D, H = 4.0, 4.0, 3.0
    # 基座
    bevel_box(m, (4.25, 4.25, 0.30), (0, 0, 0.0), 0.08, "ME_Gunmetal")
    # 主体
    bevel_box(m, (3.70, 3.70, 2.45), (0, 0, 0.30), 0.16, "ME_Blue")
    # 横向色带
    for z, col in ((0.55, "ME_Red"), (2.45, "ME_Yellow")):
        bevel_box(m, (3.76, 3.76, 0.18), (0, 0, z), 0.04, col)
    # 竖向护角
    for sx in (-1.78, 1.78):
        for sy in (-1.78, 1.78):
            bevel_box(m, (0.22, 0.22, 2.35), (sx, sy, 0.34), 0.05, "ME_SilverDark")
            for z in (0.55, 1.35, 2.15):
                rivet(m, (sx, sy, z), 0.09, "ME_Silver")
    # 正面门（-Y）：凹面板 + 门框 + 门槛 + 平顶雨棚
    bevel_box(m, (1.45, 0.10, 2.10), (0, -1.865, 0.34), 0.035, "ME_Black")
    bevel_box(m, (1.20, 0.08, 1.95), (0, -1.90, 0.44), 0.025, "ME_Yellow")
    wall_frame(m, 1.55, 2.30, (0, -1.90, 1.490), (0, -1, 0), 0.16, 0.14, "ME_Cream")
    hazard_plate_oriented(m, 1.45, 0.24, (0, -1.94, 0.10), (0, -1, 0), stripe=0.20)
    # 雨棚：平顶厚板 + 两根斜撑（不是拱顶）
    bevel_box(m, (1.90, 0.90, 0.14), (0, -2.25, 2.38), 0.045, "ME_SilverDark")
    for s in (-1, 1):
        m.tube([(s * 0.72, -1.84, 1.82), (s * 0.72, -2.55, 2.34)], 0.075, seg=5,
               mat="ME_Silver", smooth=True)
    # 正面编号牌（07）
    bevel_box(m, (1.25, 0.06, 0.52), (0, -1.90, 2.62), 0.02, "ME_Yellow")
    _digit_7seg(m, -0.28, 2.44, 0.34, 0.30, 0b0111111, "ME_Black", 0.105, -1.96)
    _digit_7seg(m, 0.28, 2.44, 0.34, 0.30, 0b0000111, "ME_Black", 0.105, -1.96)
    # 侧窗（-X 面，朝相机）：黑玻璃 + 青框 + 窗台
    for i in range(3):
        y = -0.95 + i * 0.95
        bevel_box(m, (0.08, 0.72, 0.62), (-1.875, y, 1.38), 0.02, "ME_Glass")
        wall_frame(m, 0.82, 0.72, (-1.90, y, 1.38), (-1, 0, 0), 0.10, 0.10, "ME_Glow")
    # 侧面格栅（+Y 背/侧面）
    vent_panel(m, 0.85, 0.65, (1.90, 0.9, 1.55), normal=(1, 0, 0), slats=5)
    vent_panel(m, 0.85, 0.65, (1.90, -0.2, 0.85), normal=(1, 0, 0), slats=5)
    # 背部管束
    pipe_run(m, [(-1.55, 1.92, 0.35), (-1.55, 1.92, 2.55), (-0.8, 1.92, 2.55)],
             r=0.09, mat="ME_Silver", flanges=True)
    pipe_run(m, [(1.40, 1.92, 0.35), (1.40, 1.92, 1.60)], r=0.07,
             mat="ME_Orange", flanges=True)
    # 屋顶板 + 女儿墙（平顶，厚倒角）
    bevel_box(m, (4.05, 4.05, 0.22), (0, 0, 2.75), 0.06, "ME_SilverDark")
    for s in (-1, 1):
        bevel_box(m, (4.05, 0.28, 0.42), (0, s * 1.88, 2.97), 0.06, "ME_Red")
        bevel_box(m, (0.28, 4.05, 0.42), (s * 1.88, 0, 2.97), 0.06, "ME_Red")
    # 屋顶设备：方箱 + 风扇 + 通风管
    bevel_box(m, (1.20, 0.85, 0.55), (-0.75, 0.55, 2.97), 0.06, "ME_Yellow")
    vent_panel(m, 0.70, 0.45, (-0.75, 0.55, 3.52), normal=(0, 0, 1), slats=4)
    m.lathe([(0.0, 0.0), (0.28, 0.02), (0.30, 0.14), (0.22, 0.20), (0.0, 0.22)],
            seg=16, mat="ME_Silver", smooth=True, at=(0.75, 0.55, 2.97))
    m.torus(0.30, 0.035, seg=16, sides=5, mat="ME_Glow",
            at=(0.75, 0.55, 3.10), squash=0.6)
    # 屋顶天线 + 航标灯
    m.tube([(1.45, 1.35, 2.97), (1.45, 1.35, 4.10)], 0.035, seg=6,
           mat="ME_SilverDark", smooth=True)
    m.sphere(0.09, at=(1.45, 1.35, 4.15), seg=10, rings=6, mat="ME_Glow", smooth=True)
    # 屋顶爬梯
    bevel_box(m, (0.08, 0.08, 0.9), (-1.75, -1.75, 2.97), 0.02, "ME_SilverDark")
    # 屋顶拼缝
    for x in (-1.0, 1.0):
        seam(m, (x, -1.7, 2.98), (x, 1.7, 2.98), 0.085, "ME_Black", z=0.0)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_crane(name="Mech_Crane", at=(0, 0, 0), yaw=0.0, scale=1.0):
    """胖机械吊机：基座 + 桁架塔 + 吊臂 + 配重 + 吊钩 + 驾驶舱。"""
    m = K.Surf()
    bevel_box(m, (1.85, 1.85, 0.30), (0, 0, 0.0), 0.08, "ME_Gunmetal")
    m.lathe([(0.0, 0.0), (0.70, 0.04), (0.75, 0.22), (0.55, 0.34), (0.0, 0.36)],
            seg=20, mat="ME_Yellow", smooth=True, at=(0, 0, 0.30))
    # 塔架四柱
    for sx in (-0.30, 0.30):
        for sy in (-0.30, 0.30):
            m.tube([(sx, sy, 0.55), (sx, sy, 2.95)], 0.10, seg=6,
                   mat="ME_SilverDark", smooth=True)
    for z in (1.0, 1.6, 2.2, 2.8):
        for s in (-1, 1):
            m.tube([(-0.30, s * 0.30, z), (0.30, s * 0.30, z)], 0.075, seg=5,
                   mat="ME_Silver", smooth=True)
            m.tube([(s * 0.30, -0.30, z), (s * 0.30, 0.30, z)], 0.075, seg=5,
                   mat="ME_Silver", smooth=True)
    for z0, z1 in ((0.7, 1.0), (1.0, 1.6), (1.6, 2.2), (2.2, 2.8)):
        m.tube([(-0.30, -0.30, z0), (0.30, -0.30, z1)], 0.06, seg=4,
               mat="ME_Silver", smooth=True)
    # 驾驶舱
    bevel_box(m, (1.15, 1.15, 0.90), (0.0, 0.0, 1.10), 0.10, "ME_Yellow")
    vent_panel(m, 0.55, 0.38, (0.0, -0.59, 1.55), normal=(0, -1, 0), slats=2,
               mat="ME_Glass")
    bevel_box(m, (1.20, 1.20, 0.12), (0.0, 0.0, 2.00), 0.04, "ME_Red")
    # 吊臂
    bevel_box(m, (3.0, 0.34, 0.34), (0.85, 0.0, 2.95), 0.07, "ME_Red")
    bevel_box(m, (3.0, 0.12, 0.10), (0.85, -0.20, 3.02), 0.03, "ME_Yellow")
    hazard_plate_oriented(m, 1.4, 0.22, (1.05, 0.18, 2.88), (0, -1, 0), stripe=0.18)
    # 配重
    bevel_box(m, (0.85, 0.85, 0.65), (-0.95, 0.0, 2.75), 0.07, "ME_SilverDark")
    for s in (-1, 1):
        rivet(m, (-0.95 + s * 0.30, -0.43, 3.0), 0.10, "ME_Silver")
    # 吊索 + 吊钩
    m.tube([(2.15, 0.0, 2.92), (2.15, 0.0, 1.85)], 0.045, seg=5,
           mat="ME_Black", smooth=True)
    bevel_box(m, (0.22, 0.18, 0.30), (2.15, 0.0, 1.65), 0.04, "ME_Silver")
    m.torus(0.12, 0.035, seg=12, sides=5, mat="ME_Silver",
            at=(2.15, 0.0, 1.50), axis="Z")
    # 顶部航标
    m.sphere(0.08, at=(0.0, 0.0, 3.0), seg=10, rings=6, mat="ME_Glow", smooth=True)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    obj.scale = (scale, scale, scale)
    return obj


def part_container(name="Mech_Container", at=(0, 0, 0), yaw=0.0, color="ME_Blue"):
    """3.0×1.6×1.8 货柜：竖向瓦楞 + 角件 + 门闩 + 警示条。"""
    m = K.Surf()
    bevel_box(m, (3.0, 1.6, 1.8), (0, 0, 0.0), 0.09, color)
    for i in range(8):
        x = -1.28 + i * 0.36
        bevel_box(m, (0.16, 1.64, 1.70), (x, 0, 0.05), 0.03, color)
    for sx in (-1.40, 1.40):
        for sy in (-0.76, 0.76):
            bevel_box(m, (0.20, 0.20, 0.22), (sx, sy, 0.0), 0.03, "ME_SilverDark")
            bevel_box(m, (0.20, 0.20, 0.22), (sx, sy, 1.58), 0.03, "ME_SilverDark")
    for sy in (-0.48, -0.16, 0.16, 0.48):
        bevel_box(m, (0.10, 0.12, 1.55), (1.42, sy, 0.12), 0.03, "ME_Silver")
    hazard_plate_oriented(m, 1.10, 0.24, (0.0, -0.82, 1.60), (0, -1, 0), stripe=0.18)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_crate(name="Mech_Crate", at=(0, 0, 0), yaw=0.0, color="ME_Cream"):
    m = K.Surf()
    bevel_box(m, (1.3, 1.3, 1.3), (0, 0, 0.0), 0.09, color)
    for z in (0.15, 1.15):
        bevel_box(m, (1.34, 1.34, 0.11), (0, 0, z), 0.025, "ME_SilverDark")
    for s in (-1, 1):
        bevel_box(m, (0.16, 1.34, 0.92), (s * 0.50, 0, 0.19), 0.035, "ME_Silver")
    hazard_plate_oriented(m, 0.75, 0.22, (0, -0.67, 0.94), (0, -1, 0), stripe=0.16)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_canister(name="Mech_Canister", at=(0, 0, 0), yaw=0.0, color="ME_Red"):
    m = K.Surf()
    m.lathe([(0.0, 0.0), (0.46, 0.03), (0.50, 0.18), (0.50, 0.90),
             (0.42, 1.06), (0.0, 1.10)], seg=20, mat=color, smooth=True)
    for z in (0.20, 0.62, 0.94):
        m.torus(0.51, 0.085, seg=20, sides=6, mat="ME_SilverDark",
                at=(0, 0, z), squash=0.9)
    m.lathe([(0.0, 0.0), (0.18, 0.02), (0.20, 0.20), (0.11, 0.27), (0.0, 0.29)],
            seg=12, mat="ME_Silver", smooth=True, at=(0, 0, 1.10))
    hazard_plate_oriented(m, 0.62, 0.20, (0, -0.52, 0.68), (0, -1, 0), stripe=0.15)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=True)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_lamp(name="Mech_Lamp", at=(0, 0, 0), yaw=0.0):
    m = K.Surf()
    bevel_box(m, (0.62, 0.62, 0.22), (0, 0, 0.0), 0.05, "ME_Gunmetal")
    m.tube([(0, 0, 0.22), (0, 0, 3.10)], 0.11, seg=8, mat="ME_SilverDark", smooth=True)
    m.tube([(0, 0, 3.05), (0.62, 0, 3.05)], 0.10, seg=6, mat="ME_SilverDark", smooth=True)
    bevel_box(m, (0.70, 0.38, 0.24), (0.82, 0, 2.94), 0.05, "ME_Yellow")
    bevel_box(m, (0.54, 0.27, 0.05), (0.82, 0, 2.89), 0.015, "ME_Glow")
    m.tube([(0, 0, 2.75), (0.40, 0, 3.02)], 0.02, seg=4, mat="ME_Black", smooth=True)
    hazard_plate(m, 0.45, 0.16, (0, -0.32, 0.35), stripe=0.14)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_pipe(name="Mech_Pipe", at=(0, 0, 0), yaw=0.0):
    """2 m 标准管段：法兰 + 阀门 + 支架。"""
    m = K.Surf()
    pipe_run(m, [(-1.3, 0, 0.65), (1.3, 0, 0.65)], r=0.18, mat="ME_Silver",
             flanges=True)
    for x in (-0.95, 0.0, 0.95):
        bevel_box(m, (0.16, 0.28, 0.55), (x, 0, 0.0), 0.04, "ME_SilverDark")
    m.torus(0.16, 0.08, seg=16, sides=6, mat="ME_Red", at=(0.35, 0, 0.55),
            axis="Z", squash=1.0)
    m.tube([(0.35, 0, 0.70), (0.35, 0, 0.92)], 0.045, seg=6, mat="ME_Red", smooth=True)
    hazard_plate(m, 0.55, 0.18, (0, -0.18, 0.05), stripe=0.15)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_railing(name="Mech_Railing", at=(0, 0, 0), yaw=0.0):
    m = K.Surf()
    railing(m, (-1.2, 0, 0), (1.2, 0, 0), h=1.1)
    for x in (-1.2, 1.2):
        bevel_box(m, (0.24, 0.24, 0.18), (x, 0, 0.0), 0.04, "ME_SilverDark")
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_catwalk(name="Mech_Catwalk", at=(0, 0, 0), yaw=0.0, length=5.0):
    """5×1.6 标准栈道：格栅板 + 两侧栏杆 + 底部梁。"""
    m = K.Surf()
    bevel_box(m, (length, 1.6, 0.16), (0, 0, -0.16), 0.04, "ME_SilverDark")
    n = int(length / 0.28)
    for i in range(n):
        x = -length / 2 + (i + 0.5) * length / n
        bevel_box(m, (0.12, 1.40, 0.05), (x, 0, -0.012), 0.015, "ME_Silver")
    for s in (-1, 1):
        railing(m, (-length / 2, s * 0.72, 0), (length / 2, s * 0.72, 0),
                h=0.90, mat="ME_Yellow", post_mat="ME_SilverDark")
        bevel_box(m, (length, 0.16, 0.16), (0, s * 0.70, -0.26), 0.04, "ME_SilverDark")
    hazard_plate(m, length * 0.45, 0.18, (0, -0.50, 0.0), stripe=0.15)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


def part_antenna(name="Mech_Antenna", at=(0, 0, 0), yaw=0.0):
    m = K.Surf()
    bevel_box(m, (0.85, 0.85, 0.28), (0, 0, 0.0), 0.06, "ME_Gunmetal")
    m.tube([(0, 0, 0.28), (0, 0, 3.9)], [0.20, 0.13], seg=8,
           mat="ME_SilverDark", smooth=True)
    bevel_box(m, (1.45, 0.18, 0.75), (0.50, 0, 3.45), 0.05, "ME_Silver")
    bevel_box(m, (1.10, 0.05, 0.52), (0.50, -0.11, 3.50), 0.02, "ME_Glow")
    m.sphere(0.11, at=(0, 0, 4.0), seg=10, rings=6, mat="ME_Glow", smooth=True)
    for z in (0.8, 1.5, 2.2, 2.9):
        m.torus(0.18, 0.06, seg=12, sides=5, mat="ME_Silver",
                at=(0, 0, z), squash=0.6)
    hazard_plate(m, 0.55, 0.18, (0, -0.44, 0.12), stripe=0.14)
    obj = m.to_object(name)
    K.finish(obj, weld=True, smooth_all=False)
    obj.location = at
    obj.rotation_euler = (0, 0, yaw)
    return obj


# ---------------------------------------------------------------------------
# 3. 场景装配/摆位
# ---------------------------------------------------------------------------
PARTS = [
    ("tile", part_tile),
    ("platform", part_platform),
    ("building", part_building),
    ("crane", part_crane),
    ("container", part_container),
    ("crate", part_crate),
    ("canister", part_canister),
    ("lamp", part_lamp),
    ("pipe", part_pipe),
    ("railing", part_railing),
    ("catwalk", part_catwalk),
    ("antenna", part_antenna),
]


def build_kit():
    """标准件目录：3×4 网格，每件落在 4 m 格上。"""
    objs = []
    grid = [(i % 3, i // 3) for i in range(len(PARTS))]
    for i, (key, fn) in enumerate(PARTS):
        gx, gy = grid[i]
        x = (gx - 1) * 5.0
        y = (gy - 1.5) * 5.5
        objs.append(fn("MechKit_%02d_%s" % (i + 1, key), (x, y, 0.0), 0.0))
    return objs


def build_demo():
    """示范场景：三块浮空平台 + 平顶建筑 + 吊机 + 天线 + 货柜/杂物。"""
    objs = []
    # 主平台 8×8，顶面 y=0
    objs.append(part_platform("Demo_MainPlatform", (0, 0, 0), size=(8, 8)))
    # 中平台 6×6，顶面 y=2.5，x=15（主右缘 4 → 中左缘 12，间隔 8 m）
    objs.append(part_platform("Demo_MidPlatform", (15, 3, 2.5), size=(6, 6)))
    # 高平台 4×4，顶面 y=5，x=27（中间隔 10 m）
    objs.append(part_platform("Demo_HighPlatform", (27, 6, 5.0), size=(4, 4)))
    # 主平台：建筑 + 地砖 + 货箱 + 灯 + 管 + 栏杆
    objs.append(part_building("Demo_Building", (-1.0, -0.8, 0.0), yaw=0.0))
    for i, (x, y) in enumerate(((-2.8, 2.8), (-0.8, 2.8), (1.2, 2.8),
                                (3.0, 2.8), (3.0, 0.8))):
        objs.append(part_tile("Demo_Tile_%d" % i, (x, y, 0.0), 0.0, variant=i % 2))
    objs.append(part_crate("Demo_Crate_A", (3.1, -1.6, 0.0), 0.2))
    objs.append(part_crate("Demo_Crate_B", (2.1, -2.4, 0.0), -0.1, "ME_Yellow"))
    objs.append(part_canister("Demo_Can_A", (-3.3, 1.6, 0.0)))
    objs.append(part_lamp("Demo_Lamp_A", (3.4, 0.6, 0.0), 0.0))
    objs.append(part_pipe("Demo_Pipe_A", (-2.9, -2.9, 0.0), 0.0))
    objs.append(part_railing("Demo_Rail_A", (0.0, -3.6, 0.0), 0.0))
    # 中平台：吊机 + 货柜 + 灯 + 栈道断段
    objs.append(part_crane("Demo_Crane", (14.2, 2.6, 2.5), math.radians(-30)))
    objs.append(part_container("Demo_Box_A", (16.8, 4.2, 2.5), 0.2, "ME_Blue"))
    objs.append(part_container("Demo_Box_B", (16.2, 1.2, 2.5), -0.15, "ME_Orange"))
    objs.append(part_lamp("Demo_Lamp_B", (12.2, 1.0, 2.5), 0.0))
    objs.append(part_catwalk("Demo_Catwalk", (10.0, -1.0, 2.5), 0.0, length=3.0))
    # 高平台：天线 + 编号牌/货箱
    objs.append(part_antenna("Demo_Antenna", (27.0, 6.4, 5.0)))
    objs.append(part_crate("Demo_Crate_C", (26.0, 4.8, 5.0), 0.3, "ME_Red"))
    objs.append(part_canister("Demo_Can_B", (28.4, 4.9, 5.0), 0.0, "ME_Green"))
    return objs


def _preview(objs, out, cam, target, res=(1100, 700), samples=24, sea=True):
    K.preview(objs, out, cam=cam, target=target, res=res, samples=samples,
              floor=sea)


def main():
    K.reset_scene()
    objs = build_kit()
    K.stats(objs, "MechKit")
    _preview(objs, os.path.join(K.WORK_DIR, "mech_kit_preview.jpg"),
             cam=(24, -30, 22), target=(0, 0, 1.5), res=(1200, 760), samples=24)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(K.WORK_DIR, "mech_kit_preview.blend"))


if __name__ == "__main__":
    main()
