# -*- coding: utf-8 -*-
"""stand_surface —— 云端漫步旧「可站面」建模辅助 / 现关卡数据投影参考（纯 Python，不 import bpy）。

【现状】运行时碰撞已改由平台模型 MeshCollider 提供：可站面在内容 prefab 上用
TerrainSurfaceMarker 显式声明（TerrainSurfaceRules 生成 Terrain 层代理），不再读取本模块的
逻辑轮廓 / 实心格 / 站面外廓。本模块目前只被 tools/level-design/rebuild_cloudsea_terrain.py
用来投影关卡地图数据（terrain.islands 的 16 边形轮廓）与早期建模参考，不参与碰撞。

以下为旧建模口径留档：
  · 逻辑轮廓：每座云台一条 16 边形，半径 = min(半宽 x, 半宽 z) × INSET；
  · 参考采样格：格心落在轮廓内的整格；
  · 旧站面外廓 = 参考采样格 ⊕ 脚底外伸圆（半径 FOOT_REACH）；现役单位碰撞体半径 0.30 m，
    运行时站位由平台模型 MeshCollider 射线决定。

【坐标】本模块一律用 Unity 世界 XZ：Blender 本地 (x, y) + (ARENA_CX, ARENA_CZ)。
关卡脚本与 Blender 建模都从这一份算格子，不再各抄一套。
"""

import math

CELL = 2.0                      # 采样格边长（= LevelAssetSchema.RasterCellSize）
ARENA_CX, ARENA_CZ = 20.0, 15.0  # Blender 本地原点在 Unity 世界的 XZ（竞技场中心）
NGON = 16                       # 逻辑轮廓边数
INSET = 0.92                    # 逻辑轮廓半径 / 视觉半宽
BLOCK = 0.5                     # 块高（= LevelGeometry.BlockWorldHeight）

FOOT_REACH = math.sqrt(0.5)     # 旧 1×1 碰撞箱的外接圆半径（历史建模参考；现役单位胶囊半径 0.30 m）
UNIT_HEIGHT = 2.0321            # 单位造型总高（米）：脚底以上这么高之内不该有别的面；再往上是头顶外的邻台
TOP_TOLERANCE = 0.021           # 顶面与逻辑顶高允许的偏差（米）：站面上雨水洼的设计高度 +0.020 再高 1 mm，且不到一个艺术像素（2.8 cm）
EPS = 1e-6


def logic_radius(half_x, half_y):
    return min(half_x, half_y) * INSET


def outline_points(cx, cy, half_x, half_y):
    """逻辑轮廓顶点 [(x, z), …]（Unity 世界系，16 边形，顶点落在 0° 方向起每 22.5°）。"""
    r = logic_radius(half_x, half_y)
    return [(ARENA_CX + cx + math.cos(math.pi * 2.0 * i / NGON) * r,
             ARENA_CZ + cy + math.sin(math.pi * 2.0 * i / NGON) * r) for i in range(NGON)]


def point_in_ring(x, z, ring):
    """偶奇包含（ring = [x0, z0, x1, z1, …]）。地图数据轮廓点包含判定。"""
    inside = False
    count = len(ring) // 2
    j = count - 1
    for i in range(count):
        xi, zi = ring[i * 2], ring[i * 2 + 1]
        xj, zj = ring[j * 2], ring[j * 2 + 1]
        if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi:
            inside = not inside
        j = i
    return inside


def solid_cells(cx, cy, half_x, half_y):
    """单座云台的实心格 [(x0, z0), …]（格左下角，Unity 世界系）：格心在逻辑轮廓内。"""
    ring = [v for point in outline_points(cx, cy, half_x, half_y) for v in point]
    x_max = max(ring[0::2]) + CELL
    z_max = max(ring[1::2]) + CELL
    cells = []
    row = 0
    while row * CELL < z_max:
        col = 0
        while col * CELL < x_max:
            x, z = (col + 0.5) * CELL, (row + 0.5) * CELL
            if point_in_ring(x, z, ring):
                cells.append((col * CELL, row * CELL))
            col += 1
        row += 1
    return cells


def footprint_distance(x, z, cells):
    """点到实心格并集的距离（格内为 0）。≤ FOOT_REACH 即在站面外廓内。"""
    best = float("inf")
    for x0, z0 in cells:
        dx = max(x0 - x, 0.0, x - (x0 + CELL))
        dz = max(z0 - z, 0.0, z - (z0 + CELL))
        d = math.hypot(dx, dz)
        if d < best:
            best = d
    return best


def in_footprint(x, z, cells):
    return footprint_distance(x, z, cells) <= FOOT_REACH


def footprint_ray(x, z, cells, angle):
    """从 (x, z) 沿 angle 方向的射线到站面外廓边界的长度。

    站面外廓 = 实心格 ⊕ 圆，对格内任一点是星形的；从云台中心（必在实心格内）出发的射线
    在外廓内的部分是一段，二分求它的端点。
    """
    ca, sa = math.cos(angle), math.sin(angle)
    reach = max(math.hypot(x0 + CELL * 0.5 - x, z0 + CELL * 0.5 - z) for x0, z0 in cells)
    lo, hi = 0.0, reach + CELL + FOOT_REACH + 1.0
    if not in_footprint(x, z, cells):
        raise ValueError("云台中心 (%.3f, %.3f) 不在实心格内，站面外廓对它不是星形" % (x, z))
    for _ in range(48):
        mid = 0.5 * (lo + hi)
        if in_footprint(x + ca * mid, z + sa * mid, cells):
            lo = mid
        else:
            hi = mid
    return 0.5 * (lo + hi)


OUTLINE_SAGITTA = 0.05         # 台面内接多边形的连线离真实外廓的最大距离（米）：旧站面巡检已删除，仅保留为建模参考


def outline_angles(cells, cx, cz, sagitta=OUTLINE_SAGITTA):
    """把站面外廓离散成从云台中心 (cx, cz) 看出去的一圈方向角（弧度，升序，首角 0）。

    相邻两个方向上的外廓点用直线相连，台面是这片外廓的内接多边形。外廓上的小圆弧
    （半径 = 脚底外伸）出现在格角处：沿每段圆弧每 30° 先下种子，再逐段二分加密到
    弦上 1/4、1/2、3/4 三处离真实外廓都不超过 sagitta。台面之外紧接的是环带宽度
    处处一致的缓圆（mod_clouds 把台面多边形沿法线等距外推），每 0.2 m 才降 2 cm 左右，
    所以 0.05 m 的削进量换算成高度不到 5 mm，远小于 TOP_TOLERANCE。
    """
    radius = lambda a: footprint_ray(cx, cz, cells, a)
    seeds = set(i * math.pi / 12.0 for i in range(24))
    for x0, z0 in cells:
        for sx in (-1.0, 1.0):
            for sz in (-1.0, 1.0):
                kx, kz = x0 + (CELL if sx > 0 else 0.0), z0 + (CELL if sz > 0 else 0.0)
                on_edge = True                              # 这一角的外侧没有别的实心格，圆弧才露在外廓上
                for step in (0.2, 0.8, 1.4):
                    qx = kx + sx * FOOT_REACH * 0.9 * math.cos(step)
                    qz = kz + sz * FOOT_REACH * 0.9 * math.sin(step)
                    if any(abs(qx - (ox0 + CELL * 0.5)) < CELL * 0.5
                           and abs(qz - (oz0 + CELL * 0.5)) < CELL * 0.5
                           for ox0, oz0 in cells):
                        on_edge = False
                if not on_edge:
                    continue
                for step in (0.0, math.pi / 6.0, math.pi / 3.0, math.pi / 2.0):
                    seeds.add(math.atan2(kz + sz * FOOT_REACH * math.sin(step) - cz,
                                         kx + sx * FOOT_REACH * math.cos(step) - cx) % (2.0 * math.pi))
    angles = sorted(seeds)

    def chord_gap(a, b):
        pa = (cx + math.cos(a) * radius(a), cz + math.sin(a) * radius(a))
        pb = (cx + math.cos(b) * radius(b), cz + math.sin(b) * radius(b))
        ux, uz = pb[0] - pa[0], pb[1] - pa[1]
        length2 = ux * ux + uz * uz
        if length2 < 1e-12:
            return 0.0
        gap = 0.0
        for t in (0.25, 0.5, 0.75):                         # 弧顶不一定在正中：三处都量
            m = a + (b - a) * t
            pmx, pmz = cx + math.cos(m) * radius(m), cz + math.sin(m) * radius(m)
            u = max(0.0, min(1.0, ((pmx - pa[0]) * ux + (pmz - pa[1]) * uz) / length2))
            gap = max(gap, math.hypot(pmx - pa[0] - u * ux, pmz - pa[1] - u * uz))
        return gap

    # 逐段二分加密；首尾两段跨 0°，用展开角处理。
    out = [0.0]
    full = angles + [angles[0] + 2.0 * math.pi]
    for a, b in zip(full, full[1:]):
        stack = [(a, b)]
        while stack:
            p, q = stack.pop()
            m = 0.5 * (p + q)
            if q - p > 1e-4 and chord_gap(p, q) > sagitta:
                stack.append((m, q))
                stack.append((p, m))
            else:
                out.append(m % (2.0 * math.pi))
    out = sorted(out)
    return [a for i, a in enumerate(out) if i == 0 or a - out[i - 1] > 1e-6]
