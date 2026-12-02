# -*- coding: utf-8 -*-
"""coralbay/mod_shrine.py —— 贝母祠岛：巨贝神龛 + 珊瑚拱门 + 潮池。

参考图：docs/images/coral-bay/ref/overwater-bungalow.jpg（浅滩珊瑚色）、
island-cartoon-3d.png（浮空礁岛）、rock-stylized.jpg（礁石形体）。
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

#: 世界摆位：低于主岛 1.5 m，西南方向。
PLACE = (-20.0, -8.0, -1.5)


def clam(m, base, R=1.72, H=1.18, open_deg=76.0):
    """巨贝神龛：立在铰链上的两瓣扇贝，壳面朝前张开；珍珠在壳心。"""
    base = Vector(base)
    hinge = base + Vector((0.0, 0.10, 0.24))
    half = math.radians(open_deg * 0.5)
    for sign, mat in ((1, "CB_ShellCream"), (-1, "CB_ShellPink")):
        rot = Matrix.Rotation(half * sign, 4, "X")

        def fn(u, v, sign=sign, rot=rot):
            uu = 0.06 + 0.94 * u
            a = (v - 0.5) * 2.0 * 1.12
            rad = R * uu
            cup = 0.30 * (uu ** 2) * (1.0 - 0.34 * abs(v - 0.5) * 2.0)
            rib = 0.048 * math.sin(v * math.pi * 11.0) * (uu ** 1.5)
            local = Vector((math.sin(a) * rad, cup + rib, math.cos(a) * rad * H))
            return hinge + rot @ local
        K.thick_surface(m, fn, 14, 32, thickness=0.075, mat=mat, smooth=True)
        # 壳缘厚唇
        arc = [fn(1.0, k / 30.0) for k in range(31)]
        m.tube(arc, 0.045, seg=5, mat="CB_ShellPink" if sign > 0 else "CB_ShellCream",
               smooth=True)
        # 放射肋（叠在壳面上）
        for k in range(6):
            vv = 0.10 + 0.16 * k
            pts = [fn(uu, vv) for uu in (0.18, 0.38, 0.58, 0.78, 0.94, 1.0)]
            m.tube(pts, [0.020, 0.019, 0.018, 0.016, 0.014, 0.010], seg=4,
                   mat="CB_ShellPink" if sign > 0 else "CB_ShellCream", smooth=True)
    # 铰链与足丝
    m.tube([hinge + Vector((-1.0, 0, 0)), hinge, hinge + Vector((1.0, 0, 0))],
           [0.10, 0.13, 0.10], seg=8, mat="CB_ClayDark", smooth=True)
    for i in range(7):
        a = -1.0 + i * 0.33
        m.tube([hinge + Vector((math.sin(a) * 0.7, 0.06, 0.02)),
                hinge + Vector((math.sin(a) * 0.9, 0.10, -0.02))],
               0.02, seg=4, mat="CB_ClayDark", smooth=True)
    # 珍珠
    m.sphere(0.36, at=(hinge.x, hinge.y - 0.10, hinge.z + 0.56), seg=24, rings=14,
             mat="CB_Pearl", smooth=True)
    m.torus(0.40, 0.05, seg=26, sides=6, mat="Kit_Brass",
            at=(hinge.x, hinge.y - 0.10, hinge.z + 0.22), squash=0.35)
    # 石台与三级台阶
    m.lathe([(0.0, 0.0), (2.55, 0.03), (2.50, 0.20), (2.25, 0.26), (0.0, 0.30)],
            seg=32, mat="Kit_RockMid", smooth=True, at=(base.x, base.y, 0.0))
    for i in range(3):
        m.plank((base.x - 1.15, base.y - 2.75 - i * 0.30, 0.24 - i * 0.08),
                (base.x + 1.15, base.y - 2.75 - i * 0.30, 0.24 - i * 0.08),
                0.34, 0.09, mat="Kit_RockLight" if i % 2 else "Kit_RockMid",
                camber=0.0)
    # 台面珊瑚/贝壳/供品
    for i in range(9):
        a = TAU * i / 9.0
        flora.shell_scallop(m, (base.x + math.cos(a) * 2.05, base.y + math.sin(a) * 2.05, 0.33),
                            normal=(0, 0, 1), radius=0.18, height=0.10,
                            mat="CB_ShellCream" if i % 2 else "CB_ShellPink")
    for i in range(4):
        props.pot(m, (base.x - 1.7 + i * 0.35, base.y - 1.6, 0.30), h=0.28,
                  r=0.14, mat="CB_Clay" if i % 2 else "CB_ClayDark")
    # 蜡烛
    for i in range(5):
        x = base.x - 1.0 + i * 0.5
        m.lathe([(0.0, 0.0), (0.06, 0.0), (0.055, 0.26), (0.0, 0.28)],
                seg=10, mat="CB_ShellCream", smooth=True, at=(x, base.y - 1.95, 0.30))
        m.sphere(0.045, at=(x, base.y - 1.95, 0.60), seg=8, rings=5,
                 mat="CB_Ember", smooth=True)
    return m


def coral_arch(m, base):
    """珊瑚拱门：两侧各三根扭曲主枝 + 顶部横拱 + 分枝/息肉/扇珊瑚。"""
    base = Vector(base)
    mats = ("CB_CoralOrange", "CB_CoralPink", "CB_CoralRed")
    for s in (-1, 1):
        for k in (-1, 0, 1):
            pts = []
            for i in range(8):
                t = i / 7.0
                x = s * (1.48 + 0.14 * k - 0.62 * t * t) + 0.09 * math.sin(t * 5.0 + k * 2)
                y = 1.12 + 0.14 * math.sin(t * 3.0 + k)
                z = 0.02 + t * 3.20
                pts.append(Vector((x, y, z)))
            m.tube(pts, [0.18, 0.17, 0.16, 0.145, 0.125, 0.10, 0.075, 0.05],
                   seg=6, mat=mats[(k + 1) % 3], smooth=True)
            # 侧枝
            for i in (2, 4, 5):
                p = pts[i]
                side = -s * (0.45 + 0.15 * i)
                m.tube([p, p + Vector((side, 0.16, 0.30)),
                        p + Vector((side * 1.25, 0.24, 0.68)),
                        p + Vector((side * 1.35, 0.30, 0.98))],
                       [0.075, 0.055, 0.035, 0.012], seg=5,
                       mat=mats[(k + 2) % 3], smooth=True)
            # 珊瑚息肉（沿主枝的小球）
            for i in range(2, 8):
                p = pts[i]
                for j in range(3):
                    a = TAU * j / 3.0 + i
                    m.sphere(0.028, at=(p.x + math.cos(a) * 0.13,
                                        p.y + math.sin(a) * 0.13, p.z), seg=6, rings=4,
                             mat=mats[(k + j) % 3], smooth=True)
    # 顶部横拱（三根交错）
    for k in range(3):
        arc = []
        for i in range(15):
            t = i / 14.0
            x = -1.5 + 3.0 * t
            z = 3.05 + 0.42 * math.sin(math.pi * t) + 0.05 * k
            y = 1.12 + 0.10 * math.sin(t * 5.0 + k * 2)
            arc.append(Vector((x, y, z)))
        m.tube(arc, 0.065, seg=6, mat=mats[k], smooth=True)
        for i in range(2, 13, 2):
            p = arc[i]
            m.sphere(0.026, at=(p.x, p.y + 0.07, p.z + 0.05), seg=6, rings=4,
                     mat=mats[(k + 1) % 3], smooth=True)
    # 基部珊瑚团/扇珊瑚
    flora.coral_cluster(m, base + Vector((-1.9, 1.0, 0.02)), size=0.9, seed=311)
    flora.coral_cluster(m, base + Vector((1.9, 1.0, 0.02)), size=0.9, seed=312)
    flora.coral_fan(m, base + Vector((2.3, 1.4, 0.2)), normal=(-1, 0.3, 0),
                    radius=0.9, height=1.5, mat="CB_CoralOrange", seed=313)
    flora.coral_fan(m, base + Vector((-2.3, 1.4, 0.2)), normal=(1, 0.3, 0),
                    radius=0.9, height=1.5, mat="CB_CoralPink", seed=314)
    return m


def tide_pool(m, center):
    c = Vector(center)
    # 石盆（一圈礁石 + 水面）
    for i in range(9):
        a = TAU * i / 9.0
        flora.rock_chunk(m, (c.x + math.cos(a) * 1.25, c.y + math.sin(a) * 0.95, 0.02),
                         rx=0.34, ry=0.28, rz=0.24, seed=320 + i,
                         mat="Kit_RockDark" if i % 2 else "Kit_RockMid")
    m.disc(1.05, 0.78, z=0.12, rings=4, seg=28, mat="CB_SeaGlass",
           smooth=True, at=(c.x, c.y, 0.0))
    # 池中珊瑚/海星/贝壳
    flora.starfish(m, (c.x - 0.4, c.y + 0.15, 0.14), r=0.22, mat="CB_CoralOrange")
    flora.coral_branch(m, (c.x + 0.35, c.y - 0.10, 0.12), height=0.55, spread=0.3,
                       seed=330, mat="CB_CoralTeal")
    for i in range(3):
        flora.shell_scallop(m, (c.x + 0.15 * i - 0.2, c.y - 0.35, 0.14),
                            normal=(0, 0, 1), radius=0.14, height=0.07,
                            mat="CB_ShellCream")
    # 小水瀑从石缝落入池
    m.tube([(c.x + 1.15, c.y + 0.20, 0.85), (c.x + 1.02, c.y + 0.16, 0.55),
            (c.x + 0.88, c.y + 0.12, 0.26)], 0.06, seg=6, mat="CB_Foam", smooth=True)
    return m


def bell_post(m, base):
    base = Vector(base)
    props.post(m, base, 2.6, r=0.10, r_top=0.075, mat="Kit_WoodDark")
    m.tube([base + Vector((0, 0, 2.45)), base + Vector((0.55, 0, 2.45))],
           0.045, seg=5, mat="Kit_WoodDark", smooth=True)
    m.lathe([(0.0, 0.0), (0.22, 0.03), (0.18, 0.20), (0.12, 0.27), (0.0, 0.29)],
            seg=16, mat="Kit_Brass", smooth=True,
            at=(base.x + 0.55, base.y, base.z + 2.15))
    m.tube([base + Vector((0.55, 0, 2.44)), base + Vector((0.55, 0, 2.40))],
           0.012, seg=3, mat="Kit_Rope", smooth=True)
    return m


def build_shrine():
    body, rim, rings = K.rock_island("CoralBay_ShrineRock", 5.9, 5.1, depth=5.6,
                                     seed=41, seg=88, levels=18, lean=(-0.18, 0.22))
    K.displace(body, amp=0.22, freq=0.55, seed=43, z_max=-0.3)
    K.smooth_obj(body)
    K.band_materials(body, [(-0.3, -1.8, "CB_RockSun"),
                            (-1.8, -3.6, "CB_RockWarm"),
                            (-3.6, -6.0, "CB_RockShade")],
                     seed=45, speckle=0.09, speckle_mat="CB_RockShade")
    roll_m = K.Surf()
    K.rim_roll(roll_m, rim, radius=0.30, z=0.02, mat="CB_RockSun")
    roll = roll_m.to_object("CoralBay_ShrineRim")
    K.finish(roll, subsurf=1, smooth_all=True)
    top = K.island_top("CoralBay_ShrineTop", rim, patches=0)

    m = K.Surf()
    clam(m, (0.0, -0.15, 0.30), R=1.55, H=1.25, open_deg=58.0)
    coral_arch(m, (0.0, 0.9, 0.05))
    tide_pool(m, (-2.35, -1.35))
    bell_post(m, (2.35, -1.55, 0.02))
    # 两盏石灯
    for x in (-1.75, 1.75):
        props.post(m, (x, -2.75, 0.02), 1.55, r=0.08, r_top=0.07, mat="Kit_WoodDark")
        m.lathe([(0.0, 0.0), (0.22, 0.02), (0.24, 0.26), (0.16, 0.34), (0.0, 0.36)],
                seg=14, mat="CB_LanternPaper", smooth=True,
                at=(x, -2.75, 1.55))
    # 岛缘植被与珊瑚
    flora.palm(m, (-4.2, 2.6, 0.03), height=5.4, lean=(-0.9, 0.5), fronds=10,
               seed=340)
    flora.palm(m, (4.0, 2.9, 0.03), height=4.6, lean=(0.8, 0.4), fronds=9,
               seed=341)
    flora.fern(m, (-3.6, -2.9, 0.02), size=1.0, seed=342)
    flora.fern(m, (3.2, -3.4, 0.02), size=0.9, seed=343)
    for i in range(10):
        a = TAU * i / 10.0
        flora.grass_tuft(m, (math.cos(a) * 3.8, math.sin(a) * 3.2, 0.02),
                         size=0.45, seed=350 + i)
    for i in range(4):
        a = TAU * i / 4.0 + 0.2
        flora.coral_cluster(m, (math.cos(a) * 4.4, math.sin(a) * 3.6, 0.04),
                            size=0.8, seed=360 + i)
    # 崖壁珊瑚
    for k in range(2, 8, 2):
        ring = rings[k]
        for i in range(0, len(ring), 10):
            p = ring[i]
            if math.cos(math.atan2(p[1], p[0])) < -0.4:
                continue
            flora.rock_chunk(m, (p[0] * 1.02, p[1] * 1.02, p[2]),
                             rx=0.5, ry=0.4, rz=0.28, seed=370 + k * 10 + i)
            flora.coral_cluster(m, (p[0] * 1.02, p[1] * 1.02, p[2] + 0.18),
                                size=0.7, seed=380 + k * 10 + i)
    obj = m.to_object("CoralBay_Shrine")
    K.finish(obj, weld=True, smooth_all=True)
    for o in (body, roll, top, obj):
        o.location.x += PLACE[0]
        o.location.y += PLACE[1]
        o.location.z += PLACE[2]
    return [body, roll, top, obj], rim


def main():
    K.reset_scene()
    objs, rim = build_shrine()
    K.stats(objs, "CoralBay_Shrine")
    K.preview(objs, os.path.join(K.WORK_DIR, "shrine_check.jpg"),
              cam=(10, -12, 8), target=(PLACE[0] + 1, PLACE[1], PLACE[2] + 1.5),
              res=(900, 640), samples=28)


if __name__ == "__main__":
    main()
