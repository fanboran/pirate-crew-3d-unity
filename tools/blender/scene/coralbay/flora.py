# -*- coding: utf-8 -*-
"""coralbay/flora.py —— 珊瑚湾植被与珊瑚件（全部曲面/放样，追加到 Surf 累加器）。

参考图：docs/images/coral-bay/ref/stilt-houses-real.jpg（椰林与吊脚屋）、
island-cartoon-3d.png（浮空岛植被层次）、overwater-bungalow.jpg（浅滩珊瑚色）。
"""

import math
import random

from mathutils import Matrix, Vector

import kit_common as K

TAU = math.pi * 2.0


# ---------------------------------------------------------------------------
# 1. 棕榈 / 蕨 / 草
# ---------------------------------------------------------------------------
def palm(m, base, height=7.0, lean=(1.4, 0.3), fronds=13, seed=1,
         trunk_mat="Kit_WoodMid", leaf_mat="Kit_GrassMid", coconut_mat="CB_ClayDark"):
    """一棵椰子树：弯曲树干（环状起伏）+ 两层羽状叶冠 + 椰果。"""
    rnd = random.Random(seed)
    base = Vector(base)
    n = 14
    pts, radii = [], []
    for i in range(n + 1):
        t = i / float(n)
        p = base + Vector((lean[0] * t ** 1.35, lean[1] * t ** 1.35,
                           height * t + 0.35 * math.sin(t * math.pi)))
        pts.append(p)
        r = (0.36 - 0.16 * t) * (1.0 + 0.07 * math.sin(t * 34.0 + seed))
        if t > 0.92:
            r *= 1.30
        radii.append(max(0.06, r))
    m.tube(pts, radii, seg=10, mat=trunk_mat, smooth=True)
    crown = pts[-1]
    # 冠部叶鞘
    for i in range(6):
        a = TAU * i / 6.0 + 0.4
        out = Vector((math.cos(a), math.sin(a), 0))
        m.ribbon([crown, crown + out * 0.30 + Vector((0, 0, -0.10)),
                  crown + out * 0.52 + Vector((0, 0, -0.38))],
                 [0.30, 0.24, 0.05], mat=leaf_mat, smooth=True, fold=0.05)

    def frond(ang, L, rise, droop, scale):
        out = Vector((math.cos(ang), math.sin(ang), 0.0))
        perp = Vector((-math.sin(ang), math.cos(ang), 0.0))
        spine = []
        for i in range(9):
            t = i / 8.0
            p = crown + out * (L * t) + perp * (0.14 * math.sin(t * 2.2 + ang)) \
                + Vector((0, 0, rise * t - droop * t * t))
            spine.append(p)
        m.tube(spine, [(0.038 - 0.026 * (i / 8.0)) * scale for i in range(9)],
               seg=5, mat=leaf_mat, smooth=True)
        for i in range(1, 9):
            t = i / 9.0
            p = spine[i]
            tam = spine[min(i + 1, 8)] - spine[i - 1]
            tam.normalize()
            for side in (-1.0, 1.0):
                leaf_len = (0.86 - 0.42 * t) * rnd.uniform(0.92, 1.10) * scale
                drop = 0.42 + 0.34 * t
                mid = p + perp * (side * leaf_len * 0.48) + tam * (leaf_len * 0.18) \
                    + Vector((0, 0, -drop * leaf_len * 0.20))
                tip = p + perp * (side * leaf_len) + tam * (leaf_len * 0.45) \
                    + Vector((0, 0, -drop * leaf_len))
                m.ribbon([p, mid, tip], [0.13 * scale, 0.11 * scale, 0.02 * scale],
                         mat=leaf_mat, smooth=True, fold=0.045)
        # 叶尖
        m.ribbon([spine[-1], spine[-1] + out * (L * 0.08) + Vector((0, 0, -0.12)),
                  spine[-1] + out * (L * 0.13) + Vector((0, 0, -0.30))],
                 [0.10 * scale, 0.07 * scale, 0.01], mat=leaf_mat, smooth=True, fold=0.03)

    # 外层长叶（下垂）+ 内层短叶（上扬），冠幅才不稀
    for f in range(fronds):
        ang = TAU * f / fronds + rnd.uniform(-0.08, 0.08)
        frond(ang, rnd.uniform(2.9, 3.7), rnd.uniform(1.25, 1.65),
              rnd.uniform(1.25, 1.65), 1.0)
    for f in range(max(5, fronds // 2)):
        ang = TAU * (f + 0.5) / max(5, fronds // 2) + rnd.uniform(-0.1, 0.1)
        frond(ang, rnd.uniform(1.9, 2.5), rnd.uniform(1.5, 1.9),
              rnd.uniform(0.75, 1.05), 0.85)
    # 椰果
    for i in range(rnd.randint(4, 6)):
        a = rnd.uniform(0, TAU)
        p = crown + Vector((math.cos(a) * 0.22, math.sin(a) * 0.22, -0.16 - rnd.uniform(0, 0.14)))
        m.lathe([(0.0, -0.15), (0.11, -0.11), (0.16, 0.0), (0.11, 0.11), (0.0, 0.15)],
                seg=14, mat=coconut_mat, smooth=True, at=tuple(p))
    return m


def fern(m, base, size=0.9, blades=8, seed=2, mat="Kit_GrassMid"):
    """丛生蕨：从根部放射的折面叶带。"""
    rnd = random.Random(seed)
    base = Vector(base)
    for b in range(blades):
        ang = TAU * b / blades + rnd.uniform(-0.15, 0.15)
        out = Vector((math.cos(ang), math.sin(ang), 0))
        perp = Vector((-math.sin(ang), math.cos(ang), 0))
        L = size * rnd.uniform(0.75, 1.15)
        rise = L * rnd.uniform(0.55, 0.85)
        droop = L * rnd.uniform(0.35, 0.6)
        pts, widths = [], []
        for i in range(7):
            t = i / 6.0
            pts.append(base + out * (L * t) + Vector((0, 0, rise * t - droop * t * t)))
            widths.append(0.16 * (1.0 - t) + 0.02)
        m.ribbon(pts, widths, mat=mat, smooth=True, fold=0.05, up_hint=(0, 0, 1))
    return m


def grass_tuft(m, base, size=0.45, blades=7, seed=3, mat="Kit_GrassMid"):
    rnd = random.Random(seed)
    base = Vector(base)
    for b in range(blades):
        ang = rnd.uniform(0, TAU)
        out = Vector((math.cos(ang), math.sin(ang), 0))
        L = size * rnd.uniform(0.6, 1.2)
        bend = rnd.uniform(0.15, 0.45)
        m.ribbon([base, base + out * (L * 0.35) + Vector((0, 0, L * 0.55)),
                  base + out * (L * 0.75) + Vector((0, 0, L * 0.72)),
                  base + out * (L * 1.05) + Vector((0, 0, L * 0.55))],
                 [0.09, 0.075, 0.045, 0.008], mat=mat, smooth=True, fold=0.02)
    return m


def vine(m, top, length=3.0, seed=4, mat="Kit_GrassDark", leaf_mat="Kit_GrassMid"):
    """从岛缘垂下的藤蔓：主藤 + 疏叶。"""
    rnd = random.Random(seed)
    top = Vector(top)
    n = 9
    pts = []
    for i in range(n + 1):
        t = i / float(n)
        pts.append(top + Vector((0.18 * math.sin(t * 5.0 + seed) + 0.10 * t,
                                 0.12 * math.cos(t * 4.0 + seed),
                                 -length * t)))
    m.tube(pts, [0.035 - 0.018 * (i / float(n)) for i in range(n + 1)],
           seg=5, mat=mat, smooth=True)
    for i in range(2, n, 2):
        p = pts[i]
        a = rnd.uniform(0, TAU)
        out = Vector((math.cos(a), math.sin(a), 0))
        m.ribbon([p, p + out * 0.22 + Vector((0, 0, -0.12)),
                  p + out * 0.34 + Vector((0, 0, -0.34))],
                 [0.11, 0.09, 0.01], mat=leaf_mat, smooth=True, fold=0.02)
    return m


# ---------------------------------------------------------------------------
# 2. 珊瑚
# ---------------------------------------------------------------------------
def coral_branch(m, base, height=1.1, spread=0.6, seed=5, depth=2,
                 mat="CB_CoralOrange", radius=0.075):
    """枝状珊瑚：递归分叉的锥形管，末端收细。"""
    rnd = random.Random(seed)
    base = Vector(base)

    def grow(p, direction, length, r, level):
        d = Vector(direction).normalized()
        n = 6
        pts, radii = [], []
        side = d.cross(Vector((1, 0, 0)))
        if side.length < 1e-5:
            side = d.cross(Vector((0, 1, 0)))
        side.normalize()
        for i in range(n + 1):
            t = i / float(n)
            bend = side * (0.16 * math.sin(t * 2.0 + rnd.uniform(0, 0.5))) * t
            pts.append(p + d * (length * t) + bend + Vector((0, 0, 0.10 * math.sin(t * math.pi))))
            radii.append(r * (1.0 - 0.55 * t))
        m.tube(pts, radii, seg=6, mat=mat, smooth=True)
        if level > 0:
            tip = pts[-1]
            for k in range(rnd.randint(2, 3)):
                a = rnd.uniform(0, TAU)
                nd = (d + Vector((math.cos(a) * 0.55, math.sin(a) * 0.55, 0.35))).normalized()
                grow(tip, nd, length * rnd.uniform(0.55, 0.8), r * 0.65, level - 1)

    grow(base, Vector((0.10, 0.05, 1.0)), height, radius, depth)
    return m


def coral_fan(m, base, normal, radius=1.0, height=1.2, ribs=9,
              mat="CB_CoralPurple", seed=6):
    """扇珊瑚：放射肋 + 横档，薄而通透（不做膜面，避免单面裁切）。"""
    rnd = random.Random(seed)
    base = Vector(base)
    nrm = Vector(normal).normalized()
    right = nrm.cross(Vector((0, 0, 1)))
    if right.length < 1e-5:
        right = Vector((1, 0, 0))
    right.normalize()
    up = Vector((0, 0, 1))
    rib_pts = []
    for k in range(ribs):
        v = -0.95 + 1.9 * k / float(ribs - 1)
        a = v * 0.95
        L = radius * (0.75 + 0.25 * math.cos(a)) * rnd.uniform(0.92, 1.06)
        pts = []
        for i in range(6):
            t = i / 5.0
            p = base + right * (math.sin(a) * L * t) + up * (math.cos(a) * height * t) \
                + nrm * (0.06 * math.sin(t * 3.0 + k) + 0.04 * t)
            pts.append(p)
        rib_pts.append(pts)
        m.tube(pts, [0.030 - 0.018 * (i / 5.0) for i in range(6)],
               seg=5, mat=mat, smooth=True)
    for t in (0.32, 0.62, 0.88):
        idx = min(5, max(0, int(round(t * 5))))
        arc = [rib_pts[k][idx] for k in range(ribs)]
        m.tube(arc, 0.016, seg=5, mat=mat, smooth=True)
    return m


def tube_sponge(m, base, height=1.3, radius=0.16, tubes=4, seed=7,
                mat="CB_CoralTeal"):
    """管状海绵：一丛直立的开口管，管口压一圈深色。"""
    rnd = random.Random(seed)
    base = Vector(base)
    for i in range(tubes):
        a = TAU * i / tubes + rnd.uniform(-0.2, 0.2)
        off = Vector((math.cos(a) * radius * 0.85, math.sin(a) * radius * 0.85, 0))
        h = height * rnd.uniform(0.75, 1.15)
        p0 = base + off
        p1 = p0 + Vector((0.06 * math.cos(a), 0.06 * math.sin(a), h * 0.55))
        p2 = p0 + Vector((0.12 * math.cos(a), 0.12 * math.sin(a), h))
        m.tube([p0, p1, p2], [0.13, 0.115, 0.10], seg=9, mat=mat, smooth=True, caps=False)
        m.disc(0.085, 0.085, z=0.0, rings=2, seg=12, mat="CB_ClayDark",
               at=(p2.x, p2.y, p2.z - 0.03))
        m.torus(0.10, 0.018, seg=14, sides=6, mat=mat, at=tuple(p2), squash=1.0)
    return m


def starfish(m, base, r=0.28, arms=5, mat="CB_CoralOrange", seed=8):
    base = Vector(base)
    ell = [(0.10 * math.cos(TAU * k / 8), 0.035 * math.sin(TAU * k / 8)) for k in range(8)]
    for i in range(arms):
        a = TAU * i / arms + 0.2
        out = Vector((math.cos(a), math.sin(a), 0))
        pts = [base, base + out * (r * 0.45) + Vector((0, 0, 0.04)),
               base + out * (r * 0.80) + Vector((0, 0, 0.02)),
               base + out * r]
        m.profile_tube(pts, ell, mat=mat, smooth=True)
    m.sphere(0.10, at=tuple(base + Vector((0, 0, 0.03))), seg=14, rings=8,
             z_lo=-0.2, z_hi=1.0, mat=mat, smooth=True)
    return m


def shell_scallop(m, base, normal, radius=0.55, height=0.42, mat="CB_ShellPink",
                  ribs=7):
    """扇贝：厚壳 + 放射肋（厚曲面，背面也成立）。"""
    base = Vector(base)
    nrm = Vector(normal).normalized()
    right = nrm.cross(Vector((0, 0, 1)))
    if right.length < 1e-5:
        right = Vector((1, 0, 0))
    right.normalize()
    up = Vector((0, 0, 1))

    def fn(u, v):
        a = (v - 0.5) * 2.0 * 1.15
        rib = 0.020 * math.sin(v * math.pi * ribs * 2.0) * (u ** 1.5)
        p = base + right * (math.sin(a) * radius * u) \
            + up * (math.cos(a) * height * u) \
            + nrm * (rib + 0.10 * u * u)
        return p
    K.thick_surface(m, fn, 10, 28, thickness=0.035, mat=mat, smooth=True)
    return m


def rock_chunk(m, center, rx=0.8, ry=0.6, rz=0.5, seed=9, mat="Kit_RockMid"):
    """圆润礁石：球面网格 + 多频噪声起伏（不是图元球）。"""
    c = Vector(center)

    def fn(u, v):
        th = TAU * u
        ph = math.pi * (v - 0.5)
        n = 1.0 + 0.22 * (K.fbm((math.cos(th) * 1.2, math.sin(th) * 1.2, v * 2.0), 3, seed) - 0.5) \
            + 0.10 * math.sin(th * 3.0 + seed) * math.cos(ph * 2.0)
        return (c.x + rx * n * math.cos(ph) * math.cos(th),
                c.y + ry * n * math.cos(ph) * math.sin(th),
                c.z + rz * n * math.sin(ph))
    m.grid_surface(fn, 28, 14, mat=mat, smooth=True, close_u=True)
    return m


def coral_cluster(m, base, size=1.0, seed=10, palette=None):
    """礁石上的混合珊瑚丛：枝状 + 随机扇/脑/管/海星/贝壳，形态不重样。"""
    palette = palette or ["CB_CoralOrange", "CB_CoralPink", "CB_CoralTeal",
                          "CB_CoralRed", "CB_CoralTeal"]
    rnd = random.Random(seed)
    base = Vector(base)
    coral_branch(m, base, height=0.85 * size, spread=0.5 * size,
                 seed=seed, mat=palette[0], radius=0.075 * max(0.6, size))
    kinds = ["fan", "brain", "tube", "star", "shell"]
    rnd.shuffle(kinds)
    for i, kind in enumerate(kinds[:rnd.randint(2, 3)]):
        off = Vector((rnd.uniform(-0.4, 0.4) * size,
                      rnd.uniform(-0.4, 0.4) * size, 0.0))
        col = palette[(i + 1) % len(palette)]
        if kind == "fan":
            coral_fan(m, base + off + Vector((0, 0, 0.05)),
                      normal=(rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0.2),
                      radius=0.65 * size, height=0.95 * size,
                      mat=col, seed=seed + 11)
        elif kind == "brain":
            coral_brain(m, base + off, r=0.42 * size, mat=col, seed=seed + 12)
        elif kind == "tube":
            tube_sponge(m, base + off, height=0.9 * size, radius=0.16 * size,
                        tubes=3, seed=seed + 13, mat=col)
        elif kind == "star":
            starfish(m, base + off + Vector((0, 0, 0.04)), r=0.22 * size,
                     mat=col, seed=seed + 14)
        else:
            shell_scallop(m, base + off + Vector((0, 0, 0.03)),
                          normal=(0, 0, 1), radius=0.18 * size,
                          height=0.10 * size, mat="CB_ShellCream")
    return m


def bird(m, base, scale=1.0, yaw=0.0, flying=False,
         body_mat="CB_ShellCream", wing_mat="CB_ShellPink",
         beak_mat="CB_FruitYellow", seed=21):
    """海鸥/鹦鹉：放样身体 + 头/喙 + 折翼或展翼 + 尾羽 + 细腿。

    flying=True 时双翼展开、腿收起；否则站在 base 上。
    """
    rnd = random.Random(seed)
    f = K.Surf()
    L = 0.46 * scale
    H = 0.13 * scale
    # 身体
    rings = []
    n = 7
    for i in range(n + 1):
        t = i / float(n)
        x = -L * 0.5 + L * t
        r = H * (0.35 + 0.65 * math.sin(math.pi * min(1.0, t * 1.15)) ** 0.8)
        r *= 1.0 - 0.45 * max(0.0, t - 0.85) / 0.15
        ring = []
        for k in range(10):
            a = K.TAU * k / 10.0
            ring.append((x, r * 0.82 * math.cos(a), r * math.sin(a) + H * 0.25))
        rings.append(ring)
    tail_pt = (-L * 0.5 - 0.01, 0.0, H * 0.28)
    head_pt = (L * 0.5 + 0.01, 0.0, H * 0.28)
    rings.insert(0, [tail_pt] * 10)
    rings.append([head_pt] * 10)
    f.loft(rings, mat=body_mat, smooth=True, closed=True)
    # 头
    head = Vector((L * 0.48, 0.0, H * 0.55))
    f.sphere(H * 0.55, at=tuple(head), seg=12, rings=8, mat=body_mat, smooth=True)
    # 喙
    f.tube([head + Vector((H * 0.38, 0, 0)),
            head + Vector((H * 0.75, 0, -0.02 * scale)),
            head + Vector((H * 1.02, 0, -0.05 * scale))],
           [0.055 * scale, 0.035 * scale, 0.006 * scale], seg=8,
           mat=beak_mat, smooth=True)
    # 眼睛
    for s in (-1, 1):
        f.sphere(0.016 * scale, at=(head.x + 0.02, s * H * 0.42, head.z + 0.05),
                 seg=8, rings=5, mat="CB_Ink", smooth=True)
    # 翅膀
    for s in (-1, 1):
        if flying:
            pts = [Vector((L * 0.10, s * H * 0.45, H * 0.50)),
                   Vector((L * 0.02, s * H * 1.9, H * 1.15)),
                   Vector((-L * 0.22, s * H * 3.0, H * 1.55)),
                   Vector((-L * 0.40, s * H * 3.5, H * 1.35))]
            f.ribbon(pts, [0.42 * scale, 0.34 * scale, 0.22 * scale, 0.05 * scale],
                     mat=wing_mat, smooth=True, fold=0.04)
        else:
            pts = [Vector((L * 0.18, s * H * 0.42, H * 0.55)),
                   Vector((-L * 0.10, s * H * 0.55, H * 0.42)),
                   Vector((-L * 0.40, s * H * 0.50, H * 0.30))]
            f.ribbon(pts, [0.34 * scale, 0.30 * scale, 0.07 * scale],
                     mat=wing_mat, smooth=True, fold=0.03)
    # 尾羽
    for k in range(3):
        a = (k - 1) * 0.18
        f.ribbon([Vector((-L * 0.42, 0.0, H * 0.35)),
                  Vector((-L * 0.62, math.sin(a) * H * 0.7, H * 0.28)),
                  Vector((-L * 0.80, math.sin(a) * H * 1.1, H * 0.20))],
                 [0.12 * scale, 0.09 * scale, 0.02 * scale],
                 mat=wing_mat, smooth=True, fold=0.02)
    # 腿
    if not flying:
        for s in (-1, 1):
            f.tube([(0.02 * scale, s * 0.045 * scale, H * 0.10),
                    (0.02 * scale, s * 0.055 * scale, -H * 0.55),
                    (0.04 * scale, s * 0.070 * scale, -H * 0.62)],
                   0.012 * scale, seg=4, mat=beak_mat, smooth=True)
    mtx = Matrix.Translation(Vector(base)) @ Matrix.Rotation(yaw, 4, "Z")
    K.append_mesh(m, f, mtx)
    return m


def flower_bush(m, base, size=0.7, leaf="Kit_GrassDark",
                flowers=("CB_CoralPink", "CB_CoralRed", "CB_FruitYellow"),
                seed=22):
    """灌木花丛：一团叶片 + 几朵彩色花。"""
    rnd = random.Random(seed)
    base = Vector(base)
    for i in range(4):
        a = K.TAU * i / 4.0 + rnd.uniform(-0.3, 0.3)
        p = base + Vector((math.cos(a) * 0.20 * size,
                           math.sin(a) * 0.20 * size, 0.0))
        m.sphere(0.19 * size, at=(p.x, p.y, p.z + 0.16 * size), seg=12, rings=7,
                 z_lo=-0.2, z_hi=1.0, mat=leaf, smooth=True)
    for i in range(9):
        a = rnd.uniform(0, K.TAU)
        r = rnd.uniform(0.10, 0.30) * size
        m.sphere(0.085 * size, at=(base.x + math.cos(a) * r,
                                   base.y + math.sin(a) * r,
                                   base.z + 0.22 * size + rnd.uniform(0, 0.18 * size)),
                 seg=8, rings=5, mat=rnd.choice(flowers), smooth=True)
    return m


def coral_brain(m, base, r=0.62, mat="CB_CoralPink", seed=15):
    """脑珊瑚：半球壳 + 迷宫状沟槽（不是光滑球）。"""
    base = Vector(base)

    def fn(u, v):
        th = TAU * u
        ph = (math.pi / 2.0) * v
        groove = 0.055 * math.sin(6.0 * th + 2.6 * math.sin(3.0 * th + ph * 2.0))
        rr = r * (1.0 + groove)
        return (base.x + rr * math.cos(ph) * math.cos(th),
                base.y + rr * math.cos(ph) * math.sin(th),
                base.z + r * 0.78 * math.sin(ph))
    m.grid_surface(fn, 36, 10, mat=mat, smooth=True, close_u=True)
    return m
