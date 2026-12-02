# -*- coding: utf-8 -*-
"""coralbay/props.py —— 渔市道具库（曲面/放样；全部追加到 Surf 累加器）。

参考图：docs/images/coral-bay/ref/market-pack.jpg（摊棚布幔与货箱）、
stalls-pixel.png（摊位构成）、sot-shop-beach.png（吊脚木构与挂鱼）、
tavern-patio.jpg（酒馆外摆与灯笼）。
"""

import math
import random

from mathutils import Vector, Matrix

import kit_common as K

TAU = math.pi * 2.0


def _ellipse_pt(cx, cy, rx, ry, a):
    return (cx + rx * math.cos(a), cy + ry * math.sin(a))


# ---------------------------------------------------------------------------
# 1. 桶 / 箱 / 筐 / 袋 / 罐 / 绳圈
# ---------------------------------------------------------------------------
def barrel(m, base, h=0.95, r=0.34, seed=1, mat="Kit_WoodMid",
           hoop_mat="CB_IronDark", lid_mat="Kit_WoodDark", tilt=0.0):
    """鼓腹木桶：竖向微凹的桶板 + 三道铁箍 + 木盖。"""
    rnd = random.Random(seed)
    base = Vector(base)
    seg = 24

    def fn(u, v):
        th = TAU * u
        z = h * v
        prof = 1.0 - 0.14 * (2.0 * v - 1.0) ** 2
        flute = 1.0 + 0.012 * math.cos(th * 18.0)
        rr = r * prof * flute
        return (base.x + rr * math.cos(th) + tilt * z,
                base.y + rr * math.sin(th), base.z + z)
    m.grid_surface(fn, seg, 8, mat=mat, smooth=True, close_u=True)
    m.disc(r * 0.84, r * 0.84, z=0.01, rings=2, seg=seg, mat=lid_mat,
           at=(base.x, base.y, base.z))
    m.disc(r * 0.86, r * 0.86, z=h - 0.01, rings=2, seg=seg, mat=lid_mat,
           at=(base.x, base.y, base.z))
    for t in (0.16, 0.5, 0.84):
        rr = r * (1.0 - 0.14 * (2.0 * t - 1.0) ** 2) + 0.012
        m.torus(rr, 0.028, seg=seg, sides=6, mat=hoop_mat,
                at=(base.x + tilt * h * t, base.y, base.z + h * t))
    return m


def crate(m, base, w=0.8, h=0.6, d=0.6, seed=2, mat="Kit_WoodLight",
          edge_mat="Kit_WoodDark"):
    """板条箱：四面板条 + 角柱 + 斜撑；板间留缝。"""
    base = Vector(base)
    rnd = random.Random(seed)
    b = base
    # 角柱
    for sx in (-1, 1):
        for sy in (-1, 1):
            m.plank((b.x + sx * w / 2, b.y + sy * d / 2, b.z),
                    (b.x + sx * w / 2, b.y + sy * d / 2, b.z + h),
                    0.075, 0.075, mat=edge_mat, camber=0.01)
    # 四面横板
    for side in range(4):
        yaw = side * math.pi / 2
        L = w if side in (0, 2) else d
        for k in range(3):
            z = b.z + 0.06 + k * (h - 0.14) / 2.9
            if side == 0:
                m.plank((b.x - L / 2, b.y - d / 2, z), (b.x + L / 2, b.y - d / 2, z),
                        0.115, 0.04, mat=mat, camber=0.008)
            elif side == 2:
                m.plank((b.x - L / 2, b.y + d / 2, z), (b.x + L / 2, b.y + d / 2, z),
                        0.115, 0.04, mat=mat, camber=0.008)
            elif side == 1:
                m.plank((b.x + w / 2, b.y - L / 2, z), (b.x + w / 2, b.y + L / 2, z),
                        0.115, 0.04, mat=mat, camber=0.008)
            else:
                m.plank((b.x - w / 2, b.y - L / 2, z), (b.x - w / 2, b.y + L / 2, z),
                        0.115, 0.04, mat=mat, camber=0.008)
    # 顶板
    for k in range(4):
        y = b.y - d / 2 + 0.08 + k * (d - 0.16) / 3.0
        m.plank((b.x - w / 2 + 0.04, y, b.z + h), (b.x + w / 2 - 0.04, y, b.z + h),
                (d - 0.16) / 3.4, 0.035, mat=mat, camber=0.006)
    return m


def basket(m, base, r=0.32, h=0.42, mat="CB_Sack", rim_mat="Kit_WoodDark",
           seed=3, fruit=0):
    """藤编筐：碗形 + 三圈编箍 + 竖条 + 可选水果。"""
    rnd = random.Random(seed)
    base = Vector(base)
    prof = [(r * 0.62, 0.0), (r * 0.88, h * 0.18), (r, h * 0.55), (r * 0.98, h)]
    m.lathe(prof, seg=22, mat=mat, smooth=True, at=tuple(base))
    for t, rr in ((0.18, r * 0.90), (0.55, r * 1.005), (0.94, r * 1.00)):
        m.torus(rr, 0.022, seg=22, sides=5, mat=rim_mat,
                at=(base.x, base.y, base.z + h * t))
    for i in range(12):
        a = TAU * i / 12.0
        x = base.x + math.cos(a) * r * 0.93
        y = base.y + math.sin(a) * r * 0.93
        m.tube([(x, y, base.z + 0.02), (x, y, base.z + h * 0.55),
                (x, y, base.z + h * 0.96)], 0.018, seg=4, mat=rim_mat, smooth=True)
    if fruit:
        colors = ["CB_FruitOrange", "CB_FruitGreen", "CB_FruitRed", "CB_FruitYellow"]
        for i in range(fruit):
            a = rnd.uniform(0, TAU)
            rr = rnd.uniform(0, r * 0.7)
            fr = rnd.uniform(0.09, 0.15)
            m.sphere(fr, at=(base.x + math.cos(a) * rr, base.y + math.sin(a) * rr,
                             base.z + h * 0.82 + fr * 0.4),
                     seg=10, rings=6, mat=rnd.choice(colors), smooth=True)
    return m


def sack(m, base, h=0.62, r=0.26, seed=4, mat="CB_Sack"):
    base = Vector(base)
    prof = [(0.0, 0.0), (r * 0.8, 0.02), (r, h * 0.28), (r * 0.92, h * 0.62),
            (r * 0.42, h * 0.86), (r * 0.30, h), (0.0, h + 0.02)]
    m.lathe(prof, seg=18, mat=mat, smooth=True, at=tuple(base))
    m.torus(r * 0.36, 0.022, seg=14, sides=5, mat="Kit_Rope",
            at=(base.x, base.y, base.z + h * 0.86))
    return m


def pot(m, base, h=0.55, r=0.26, mat="CB_Clay", rim_mat="CB_ClayDark"):
    """陶罐：鼓腹 + 收口 + 双耳。"""
    base = Vector(base)
    prof = [(0.0, 0.0), (r * 0.62, 0.02), (r, h * 0.32), (r * 0.86, h * 0.68),
            (r * 0.48, h * 0.88), (r * 0.52, h), (r * 0.44, h + 0.02)]
    m.lathe(prof, seg=20, mat=mat, smooth=True, at=tuple(base))
    m.torus(r * 0.52, 0.026, seg=16, sides=5, mat=rim_mat,
            at=(base.x, base.y, base.z + h * 0.99))
    for s in (-1, 1):
        m.tube([(base.x + s * r * 0.80, base.y, base.z + h * 0.62),
                (base.x + s * r * 1.02, base.y, base.z + h * 0.76),
                (base.x + s * r * 0.60, base.y, base.z + h * 0.88)],
               0.025, seg=5, mat=mat, smooth=True)
    return m


def rope_coil(m, base, r=0.30, turns=4, mat="Kit_Rope"):
    base = Vector(base)
    for i in range(turns):
        rr = r - i * 0.045
        m.torus(rr, 0.035, seg=24, sides=5, mat=mat,
                at=(base.x, base.y, base.z + 0.04 + i * 0.032), squash=0.55)
    return m


# ---------------------------------------------------------------------------
# 2. 鱼 / 渔具
# ---------------------------------------------------------------------------
def fish(m, base, length=0.9, height=0.26, body_mat="CB_FishSilver",
         fin_mat="CB_FishRed", yaw=0.0, vertical=False, seed=5):
    """一条鱼：放样鱼身 + 叉尾/背鳍 + 眼睛；vertical=True 时头朝上（挂鱼）。

    先在局部系（+X 鱼头、+Z 鱼背）建完，再整体变换并入 m。
    """
    f = K.Surf()
    n = 10
    rings = []
    for i in range(n + 1):
        t = i / float(n)
        x = -length / 2 + length * t
        if t < 0.22:                       # 尾柄
            rr = height * (0.09 + 0.22 * (t / 0.22))
        elif t < 0.62:                     # 腹身最厚
            rr = height * (0.31 + 0.22 * math.sin((t - 0.22) / 0.40 * math.pi))
        else:                              # 头部收圆
            rr = height * (0.53 - 0.34 * ((t - 0.62) / 0.38) ** 1.5)
        rr = max(0.012, rr)
        ring = []
        for k in range(12):
            a = TAU * k / 12.0
            ring.append((x, rr * 1.55 * math.cos(a), rr * math.sin(a) + height * 0.18))
        rings.append(ring)
    rings.insert(0, [(rings[0][k][0], 0.0, rings[0][k][2]) for k in range(12)])
    rings.append([(rings[-1][k][0], 0.0, rings[-1][k][2]) for k in range(12)])
    f.loft(rings, mat=body_mat, smooth=True, closed=True, cap_start=False, cap_end=False)
    for s in (-1, 1):
        f.sphere(0.030, at=(length * 0.40, s * height * 0.58, height * 0.36),
                 seg=10, rings=6, mat="CB_Ink", smooth=True)
    # 叉尾：尾鳍在 XY 平面展开（局部 +X 朝头，尾在 -X）
    for s in (-1, 1):
        f.profile_tube([
            (-length / 2 + 0.02, 0.0, height * 0.18),
            (-length / 2 - 0.10, 0.0, height * 0.18 + s * height * 0.30),
            (-length / 2 - 0.22, 0.0, height * 0.18 + s * height * 0.62)],
            [(0.10 * math.cos(TAU * k / 8), 0.012 * math.sin(TAU * k / 8))
             for k in range(8)], mat=fin_mat, smooth=True, up_hint=(0, 1, 0))
    # 背鳍
    f.profile_tube([(-length * 0.12, 0.0, height * 0.62),
                    (length * 0.10, 0.0, height * 0.78),
                    (length * 0.30, 0.0, height * 0.58)],
                   [(0.012 * math.cos(TAU * k / 8), 0.09 * math.sin(TAU * k / 8))
                    for k in range(8)], mat=fin_mat, smooth=True, up_hint=(0, 1, 0))
    if vertical:
        mtx = Matrix.Translation(Vector(base)) @ Matrix.Rotation(-math.pi / 2, 4, "Y") \
            @ Matrix.Rotation(yaw, 4, "Z")
    else:
        mtx = Matrix.Translation(Vector(base)) @ Matrix.Rotation(yaw, 4, "Z")
    K.append_mesh(m, f, mtx)
    return m


def crab_pot(m, base, r=0.34, h=0.42, seed=6, mat="Kit_WoodDark", rope="Kit_Rope"):
    """蟹笼：半球骨架 + 编箍 + 开口。"""
    base = Vector(base)

    def fn(u, v):
        th = TAU * u
        ph = (math.pi / 2.0) * v
        return (base.x + r * math.cos(ph) * math.cos(th),
                base.y + r * math.cos(ph) * math.sin(th),
                base.z + h * math.sin(ph))
    m.grid_surface(fn, 20, 6, mat=mat, smooth=True, close_u=True)
    for t in (0.25, 0.55, 0.8):
        rr = r * math.cos(math.pi / 2.0 * t) + 0.015
        m.torus(rr, 0.022, seg=20, sides=5, mat=mat,
                at=(base.x, base.y, base.z + h * math.sin(math.pi / 2.0 * t)))
    for i in range(8):
        a = TAU * i / 8.0
        m.tube([(base.x + r * math.cos(a), base.y + r * math.sin(a), base.z),
                (base.x + r * 0.72 * math.cos(a), base.y + r * 0.72 * math.sin(a),
                 base.z + h * 0.64),
                (base.x, base.y, base.z + h)],
               0.020, seg=4, mat=mat, smooth=True)
    # 开口（小圆环）
    m.torus(0.10, 0.02, seg=12, sides=5, mat=mat,
            at=(base.x + r * 0.30, base.y, base.z + h * 0.55, ), squash=1.0)
    return m


def buoy(m, base, h=0.7, r=0.22, mat="CB_CanvasRed", band="CB_CanvasCream",
         rope="Kit_Rope"):
    base = Vector(base)
    prof = [(0.0, 0.0), (r * 0.55, 0.02), (r, h * 0.28), (r * 0.88, h * 0.52),
            (r * 0.98, h * 0.72), (r * 0.72, h * 0.92), (0.0, h)]
    m.lathe(prof[:4], seg=18, mat=mat, smooth=True, at=tuple(base))
    m.lathe([(p[0], p[1] - h * 0.52) for p in prof[3:]], seg=18, mat=band,
            smooth=True, at=(base.x, base.y, base.z + h * 0.52))
    m.torus(0.055, 0.016, seg=10, sides=5, mat=rope,
            at=(base.x, base.y, base.z + h + 0.03), squash=1.0)
    return m


def net_panel(m, a, b, width=2.2, height=1.6, sag=0.35, spacing=0.26,
              mat="Kit_Rope", seed=7):
    """一张挂网：经/纬绳成格，底边挂软木浮子。"""
    a, b = Vector(a), Vector(b)
    rnd = random.Random(seed)
    top = a.lerp(b, 0.5)
    axis = (b - a)
    L = axis.length
    side = axis.normalized().cross(Vector((0, 0, 1))).normalized()
    for i in range(int(width / spacing) + 1):
        t = i * spacing
        p0 = a + axis.normalized() * t
        p1 = p0 + Vector((0, 0, -height))
        pts = []
        for k in range(7):
            u = k / 6.0
            p = p0.lerp(p1, u)
            p.z -= sag * math.sin(math.pi * u) * 0.35
            pts.append(p)
        m.tube(pts, 0.016, seg=4, mat=mat, smooth=True)
    for j in range(5):
        z = -height * j / 4.0
        p0 = a + Vector((0, 0, z))
        p1 = b + Vector((0, 0, z))
        pts = []
        for k in range(13):
            u = k / 12.0
            p = p0.lerp(p1, u)
            p.z -= sag * 0.35 * math.sin(math.pi * (j / 4.0)) * math.sin(math.pi * u)
            pts.append(p)
        m.tube(pts, 0.016, seg=4, mat=mat, smooth=True)
    # 浮子
    for i in range(int(L / 0.42)):
        p = a.lerp(b, (i + 0.5) / max(1, int(L / 0.42)))
        m.lathe([(0.0, 0.0), (0.055, 0.02), (0.075, 0.08), (0.0, 0.13)],
                seg=10, mat="CB_CanvasCream", smooth=True,
                at=(p.x, p.y, p.z - height + 0.05))
    return m


# ---------------------------------------------------------------------------
# 3. 灯笼 / 布幔 / 彩旗
# ---------------------------------------------------------------------------
def lantern(m, center, size=0.30, hang=0.42, mat="CB_LanternPaper",
            cap_mat="Kit_WoodDark", rope="Kit_Rope", glow=True):
    """纸灯笼：鼓腹 + 上下木盖 + 吊绳 + 竖向灯骨。"""
    c = Vector(center)
    z = c.z - hang
    prof = [(0.0, 0.0), (size * 0.34, size * 0.06), (size * 0.62, size * 0.32),
            (size * 0.66, size * 0.58), (size * 0.46, size * 0.84),
            (size * 0.22, size * 0.98), (0.0, size * 1.02)]
    m.lathe(prof, seg=18, mat=mat, smooth=True, at=(c.x, c.y, z))
    for zz in (0.02, size * 1.0):
        m.disc(size * (0.34 if zz < 0.1 else 0.22), size * (0.34 if zz < 0.1 else 0.22),
               z=0.0, rings=2, seg=14, mat=cap_mat, at=(c.x, c.y, z + zz))
    for k in range(8):
        a = TAU * k / 8.0
        pts = []
        for i in range(5):
            t = i / 4.0
            rr = size * (0.30 + 0.36 * math.sin(math.pi * t))
            pts.append((c.x + math.cos(a) * rr, c.y + math.sin(a) * rr,
                        z + size * 1.0 * t))
        m.tube(pts, 0.008, seg=3, mat=cap_mat, smooth=True)
    m.tube([(c.x, c.y, c.z), (c.x, c.y, z + size * 1.02)], 0.012, seg=4,
           mat=rope, smooth=True)
    return m


def lantern_string(m, a, b, sag=0.8, count=6, size=0.26, offset=0.0):
    a, b = Vector(a), Vector(b)
    for i in range(count):
        t = (i + 0.5) / count
        p = a.lerp(b, t)
        p.z -= sag * 4.0 * t * (1.0 - t)
        lantern(m, p + Vector((0, 0, offset)), size=size, hang=0.38)
    # 吊绳本身
    pts = []
    for i in range(13):
        t = i / 12.0
        p = a.lerp(b, t)
        p.z -= sag * 4.0 * t * (1.0 - t)
        pts.append(p + Vector((0, 0, offset)))
    m.tube(pts, 0.012, seg=4, mat="Kit_Rope", smooth=True)
    return m


def flag(m, a, b, c, mat="CB_CanvasRed", thick=0.012):
    """三角旗（有厚度的三角棱柱）。a/b 为上边两点，c 为下垂尖。"""
    a, b, c = Vector(a), Vector(b), Vector(c)
    n = (b - a).cross(c - a)
    if n.length < 1e-6:
        return m
    n.normalize()
    n = n * (thick / 2.0)
    v = [a + n, b + n, c + n, a - n, b - n, c - n]
    f = [(0, 1, 2), (5, 4, 3), (0, 3, 4, 1), (1, 4, 5, 2), (2, 5, 3, 0)]
    return m.add([tuple(p) for p in v], f, mat=mat, smooth=False)


def bunting(m, a, b, sag=0.6, count=12, colors=None, seed=8):
    """三角彩旗串。"""
    colors = colors or ["CB_CanvasRed", "CB_CanvasCream", "CB_CanvasBlue",
                        "CB_CanvasYellow", "CB_CanvasGreen"]
    a, b = Vector(a), Vector(b)
    pts = []
    for i in range(25):
        t = i / 24.0
        p = a.lerp(b, t)
        p.z -= sag * 4.0 * t * (1.0 - t)
        pts.append(p)
    m.tube(pts, 0.010, seg=4, mat="Kit_Rope", smooth=True)
    for i in range(count):
        t0 = (i + 0.12) / count
        t1 = (i + 0.58) / count
        p0 = a.lerp(b, t0)
        p0.z -= sag * 4.0 * t0 * (1.0 - t0)
        p1 = a.lerp(b, t1)
        p1.z -= sag * 4.0 * t1 * (1.0 - t1)
        tip = (p0 + p1) * 0.5 + Vector((0, 0, -0.52))
        flag(m, p0, p1, tip, mat=colors[i % len(colors)])
    return m


def awning(m, center, width, depth, z_back, z_front, sag=0.16,
           colors=None, stripe_w=0.5, valance=0.30):
    """摊位雨棚：斜布面 + 分条色 + 前缘波浪垂布。

    center = 棚后缘中点（世界坐标），向 -Y 方向伸出 depth；条带沿 X 分色。
    """
    colors = colors or ["CB_CanvasCream", "CB_CanvasRed"]
    c = Vector(center)
    n_stripes = max(1, int(round(width / stripe_w)))
    sw = width / n_stripes

    def surf(u0, u1, mat):
        def fn(u, v):
            uu = u0 + (u1 - u0) * u
            p = c + Vector(((uu - 0.5) * width, -depth * v,
                            z_back + (z_front - z_back) * v))
            p.z -= sag * math.sin(math.pi * uu) * math.sin(math.pi * v * 0.9)
            if v > 0.92:
                p.z -= 0.035 * math.sin(uu * math.pi * n_stripes * 2.0) * (v - 0.92) / 0.08
            return p
        K.thick_surface(m, fn, 5, 7, thickness=0.022, mat=mat, smooth=True)

    for i in range(n_stripes):
        surf(i / n_stripes, (i + 1) / n_stripes, colors[i % len(colors)])
    # 前缘垂布（小扇贝）
    n_val = max(2, int(round(width / 0.34)))
    for i in range(n_val):
        u0 = i / n_val
        u1 = (i + 1) / n_val
        mat = colors[i % len(colors)]
        def fn2(u, v, u0=u0, u1=u1):
            uu = u0 + (u1 - u0) * u
            drop = valance * (1.0 - 0.45 * math.sin(math.pi * (u * 0.5 + 0.25)))
            return (c.x + (uu - 0.5) * width, c.y - depth + 0.01,
                    c.z + z_front - drop * v - 0.03)
        K.thick_surface(m, fn2, 4, 4, thickness=0.018, mat=mat, smooth=True)
    return m


# ---------------------------------------------------------------------------
# 4. 茅草顶（木屋/摊亭）
# ---------------------------------------------------------------------------
def thatch_roof(m, cx, cy, w, d, eave_z, ridge_z, ridge_axis="X",
                overhang=0.55, seed=9, frond_density=0.22):
    """双坡茅草顶：两片草坡 + 脊上压草束 + 草叶层。

    w/d = 檐口外沿宽/深（含 overhang），ridge_axis 为屋脊方向。
    """
    rnd = random.Random(seed)
    along_x = ridge_axis == "X"
    W = w if along_x else d
    D = d if along_x else w
    cx, cy = float(cx), float(cy)
    ridge_len = W * 0.52

    def xf(p):
        # 局部（沿脊 u，坡向 v）→ 世界
        if along_x:
            return Vector((cx + p[0], cy + p[1], p[2]))
        return Vector((cx - p[1], cy + p[0], p[2]))

    # 两片草坡的底衬（防漏缝）
    for s in (-1, 1):
        def fn(u, v, s=s):
            x = (u - 0.5) * W
            y = s * (0.5 * D) * v
            z = ridge_z + (eave_z - ridge_z) * v + 0.10 * v * (1.0 - v)
            p = xf((x, y, z))
            return p
        K.thick_surface(m, fn, 12, 6, thickness=0.08, mat="CB_ThatchDark", smooth=True)

    # 草叶：横向成排的短草束，层叠盖住坡面（不是从脊拉到檐的长条）
    rows = 9
    for s in (-1, 1):
        for row in range(rows):
            v = (row + 0.35) / rows
            y0 = s * (0.5 * D) * v
            z0 = ridge_z + (eave_z - ridge_z) * v
            n_bundle = max(10, int(W / 0.30))
            for i in range(n_bundle):
                x = (-0.5 + (i + 0.5) / n_bundle) * W + rnd.uniform(-0.05, 0.05)
                v2 = min(1.0, v + 1.35 / rows)
                y1 = s * (0.5 * D + overhang * 0.25) * v2
                z1 = ridge_z + (eave_z - ridge_z) * v2 - rnd.uniform(0.04, 0.14)
                p0 = xf((x, y0, z0 + 0.04 + rnd.uniform(-0.02, 0.03)))
                p1 = xf((x + rnd.uniform(-0.08, 0.08), (y0 + y1) * 0.5,
                         (z0 + z1) * 0.5 + 0.05))
                p2 = xf((x + rnd.uniform(-0.12, 0.12), y1, z1))
                w = rnd.uniform(0.22, 0.33)
                mat = rnd.choice(["CB_ThatchLight", "CB_ThatchMid", "CB_ThatchMid",
                                  "CB_ThatchDark"])
                m.ribbon([p0, p1, p2], [w, w * 0.92, w * 0.55], mat=mat,
                         smooth=True, fold=0.035, up_hint=(0, 0, 1))
        # 檐口垂草
        for i in range(max(10, int(W / 0.34))):
            x = (-0.5 + (i + 0.5) / max(10, int(W / 0.34))) * W + rnd.uniform(-0.04, 0.04)
            p0 = xf((x, s * (0.5 * D + overhang * 0.2), eave_z + 0.05))
            p1 = xf((x + rnd.uniform(-0.08, 0.08), s * (0.5 * D + overhang * 0.34),
                     eave_z - rnd.uniform(0.18, 0.30)))
            m.ribbon([p0, p1], [0.26, 0.16],
                     mat=rnd.choice(["CB_ThatchMid", "CB_ThatchDark"]),
                     smooth=True, fold=0.03)
    # 屋脊压草：一排粗草束
    n_bundle = max(6, int(ridge_len / 0.36))
    for i in range(n_bundle):
        t = i / float(n_bundle - 1)
        x = (t - 0.5) * ridge_len
        p = xf((x, 0.0, ridge_z + 0.10))
        m.tube([p + Vector((-0.16, 0, -0.03)), p + Vector((0, 0, 0.10)),
                p + Vector((0.16, 0, -0.03))],
               [0.10, 0.13, 0.10], seg=6,
               mat=rnd.choice(["CB_ThatchMid", "CB_ThatchDark"]), smooth=True)
    return m


# ---------------------------------------------------------------------------
# 5. 木构件
# ---------------------------------------------------------------------------
def post(m, base, h, r=0.14, r_top=None, mat="Kit_WoodDark", bend=(0, 0),
         seed=10):
    """木柱：微弯、根粗梢细；柱脚一圈石/绳。"""
    base = Vector(base)
    r_top = r * 0.78 if r_top is None else r_top
    pts = []
    for i in range(6):
        t = i / 5.0
        pts.append(base + Vector((bend[0] * t * t, bend[1] * t * t, h * t)))
    m.tube(pts, [r + (r_top - r) * (i / 5.0) for i in range(6)], seg=8,
           mat=mat, smooth=True)
    m.torus(r * 1.10, 0.035, seg=14, sides=5, mat="Kit_Rope",
            at=(base.x, base.y, base.z + 0.22))
    return m


def beam(m, a, b, w=0.16, t=0.12, mat="Kit_WoodMid", camber=0.0,
         up_hint=(0.0, 0.0, 1.0)):
    """方梁：带圆角的方截面（不是生硬的长方体）。"""
    a, b = Vector(a), Vector(b)
    rx = w * 0.5
    ry = t * 0.5
    prof = []
    for k in range(16):
        ang = TAU * k / 16.0
        # 超椭圆截面，四角圆润
        cx = math.copysign(abs(math.cos(ang)) ** 0.55, math.cos(ang))
        cy = math.copysign(abs(math.sin(ang)) ** 0.55, math.sin(ang))
        prof.append((cx * rx, cy * ry))
    pts = [a, a.lerp(b, 0.5) + Vector((0, 0, camber)), b]
    return m.profile_tube(pts, prof, mat=mat, smooth=True, up_hint=up_hint)


def railing(m, a, b, h=1.0, posts=6, mat="Kit_WoodDark", rope_mat="Kit_Rope",
            rope_only=False):
    a, b = Vector(a), Vector(b)
    for i in range(posts + 1):
        t = i / float(posts)
        p = a.lerp(b, t)
        if not rope_only:
            m.tube([p, p + Vector((0, 0, h))], 0.055, seg=6, mat=mat, smooth=True)
    if rope_only:
        for k in range(2):
            pts = []
            for i in range(9):
                t = i / 8.0
                p = a.lerp(b, t)
                p.z += h * (0.55 + 0.45 * k) - 0.06 * math.sin(math.pi * t)
                pts.append(p)
            m.tube(pts, 0.018, seg=4, mat=rope_mat, smooth=True)
    else:
        top = a.lerp(b, 0.5) + Vector((0, 0, h))
        beam(m, a + Vector((0, 0, h)), top, 0.10, 0.07, mat=mat, camber=0.04)
        beam(m, top, b + Vector((0, 0, h)), 0.10, 0.07, mat=mat, camber=0.04)
        return m
    return m


def stairs(m, top_center, width, steps=3, rise=0.16, run=0.30,
           yaw=0.0, mat="Kit_WoodMid"):
    """踏步：从 top_center 向局部 -Y 方向下落。"""
    c = Vector(top_center)
    rot = Matrix.Rotation(yaw, 3, "Z")
    for i in range(steps):
        p = c + rot @ Vector((0.0, -run * (i + 0.5), -rise * (i + 0.5)))
        m.plank(p + rot @ Vector((-width / 2, 0, 0)),
                p + rot @ Vector((width / 2, 0, 0)),
                run * 0.98, 0.09, mat=mat, camber=0.008)
    return m


def board(m, center, w, h, thick=0.06, normal=(0, -1, 0), mat="Kit_WoodDark",
          trim_mat=None):
    """朝向任意的板件（招牌/门板/窗板）：右手系 right×up=normal。"""
    c = Vector(center)
    n = Vector(normal).normalized()
    up = Vector((0, 0, 1))
    right = up.cross(n)
    if right.length < 1e-5:
        right = Vector((1, 0, 0))
    right.normalize()
    up = n.cross(right).normalized()
    hw, hh = w / 2.0, h / 2.0
    corners = [c + right * (-hw) + up * (-hh), c + right * hw + up * (-hh),
               c + right * hw + up * hh, c + right * (-hw) + up * hh]
    front = [p + n * (thick / 2) for p in corners]
    back = [p - n * (thick / 2) for p in corners]
    verts = [tuple(p) for p in front] + [tuple(p) for p in back]
    faces = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 3, 7, 4), (1, 5, 6, 2),
             (0, 4, 5, 1), (3, 2, 6, 7)]
    m.add(verts, faces, mat=mat, smooth=False)
    if trim_mat:
        # 四边压条
        edges = [(front[0], front[1]), (front[1], front[2]),
                 (front[2], front[3]), (front[3], front[0])]
        for a, b in edges:
            mid = (Vector(a) + Vector(b)) * 0.5 + n * 0.02
            m.tube([Vector(a) + n * 0.02, mid + n * 0.02, Vector(b) + n * 0.02],
                   0.035, seg=4, mat=trim_mat, smooth=True)
    return m


def plank_wall(m, a, b, z0, z1, horizontal=False, width=0.18, thick=0.05,
               mat="Kit_WoodMid", seed=11):
    """板墙：竖板或横板；a→b 为墙线（X/Y 任意方向）。"""
    a, b = Vector(a), Vector(b)
    d = b - a
    L = d.length
    if L < 1e-6:
        return m
    along = d.normalized()
    n_boards = max(1, int(L / width))
    for i in range(n_boards):
        t0 = i / float(n_boards)
        t1 = (i + 1) / float(n_boards)
        p0 = a + d * t0
        p1 = a + d * t1
        pc = (p0 + p1) * 0.5
        if horizontal:
            # 横板：沿墙线铺长条，高度方向叠
            pass
        else:
            # 竖板：每块从 z0 到 z1，宽度沿墙线
            h = z1 - z0 - 0.01
            if abs(along.x) > abs(along.y):
                beam(m, (pc.x, pc.y, z0), (pc.x, pc.y, z0 + h), width * 0.96,
                     thick, mat=mat, camber=0.0)
            else:
                beam(m, (pc.x, pc.y, z0), (pc.x, pc.y, z0 + h), width * 0.96,
                     thick, mat=mat, camber=0.0, up_hint=(1.0, 0.0, 0.0))
    if horizontal:
        n = max(1, int((z1 - z0) / width))
        for j in range(n):
            z = z0 + (j + 0.5) * (z1 - z0) / n
            beam(m, (a.x, a.y, z), (b.x, b.y, z), thick, width * 0.96,
                 mat=mat, camber=0.01)
    return m
