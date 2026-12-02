# -*- coding: utf-8 -*-
"""coralbay/mod_island.py —— 主岛「渔火集」礁岩基座 + 顶面 + 岛缘植被 + 悬瀑。

参考图：docs/images/coral-bay/ref/island-cartoon-3d.png（浮空岛厚岩基与悬瀑）、
stilt-houses-real.jpg（椰林岸线）、overwater-bungalow.jpg（浅滩珊瑚色）。
"""

import math
import os
import random
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kit_common as K
import flora


def _rim_point(rim, angle):
    cx = sum(p[0] for p in rim) / len(rim)
    cy = sum(p[1] for p in rim) / len(rim)
    dx, dy = math.cos(angle), math.sin(angle)
    best, bestd = rim[0], -1e9
    for p in rim:
        d = (p[0] - cx) * dx + (p[1] - cy) * dy
        if d > bestd:
            best, bestd = p, d
    return Vector((best[0], best[1], 0.0))


def _waterfall(rim, angle=-0.55, drop=11.5, width=3.6):
    """岛缘悬瀑：厚水幕 + 亮水芯 + 顶部溪流/石槽 + 底部水花。"""
    rnd = random.Random(29)
    edge = _rim_point(rim, angle)
    out = Vector((math.cos(angle), math.sin(angle), 0.0))
    side = Vector((-math.sin(angle), math.cos(angle), 0.0))

    def sheet_mesh(w, mat, thickness=0.045):
        m = K.Surf()

        def fn(u, v):
            ww = w * (0.46 + 0.54 * v ** 0.42)
            ripple = 0.09 * math.sin(u * 7.0 + v * 10.0) * (0.15 + v)
            p = Vector((edge.x, edge.y, 0.02 - drop * v))
            p += out * (0.55 + 0.95 * v) + side * ((u - 0.5) * ww)
            p.z += ripple
            return p
        K.thick_surface(m, fn, 14, 26, thickness=thickness, mat=mat, smooth=True)
        obj = m.to_object("CoralBay_Waterfall_" + mat)
        K.finish(obj, solidify=0.015, smooth_all=True)
        return obj

    main = sheet_mesh(width, "CB_SeaGlass", 0.08)
    core = sheet_mesh(width * 0.30, "CB_WaterLight", 0.06)
    core.location = out * 0.10
    # 水幕两侧白边
    edge_m = K.Surf()
    for s in (-1, 1):
        pts = []
        for i in range(12):
            t = i / 11.0
            p = edge + out * (0.55 + 0.95 * t) + side * (s * width * (0.46 + 0.54 * t ** 0.42) * 0.5)                 + Vector((0, 0, 0.02 - drop * t))
            p.z += 0.09 * math.sin(t * 10.0 + s)
            pts.append(p)
        edge_m.tube(pts, 0.09, seg=6, mat="CB_Foam", smooth=True)
    # 水幕上的竖向泡沫纹
    for i in range(6):
        u = rnd.uniform(0.12, 0.88)
        pts = []
        for k in range(10):
            t = k / 9.0
            w = width * (0.46 + 0.54 * t ** 0.42)
            p = edge + out * (0.55 + 0.95 * t) + side * ((u - 0.5) * w)                 + Vector((0, 0, 0.02 - drop * t))
            p.z += 0.07 * math.sin(t * 13.0 + i)
            pts.append(p)
        edge_m.tube(pts, 0.035, seg=4, mat="CB_Foam", smooth=True)
    edge_obj = edge_m.to_object("CoralBay_WaterfallEdge")
    K.finish(edge_obj, subsurf=1, smooth_all=True)
    # 溢水唇
    lip = K.Surf()
    lip.tube([edge + side * (-width * 0.55) + Vector((0, 0, 0.10)),
              edge + out * 0.40 + Vector((0, 0, 0.02)),
              edge + out * 0.85 + Vector((0, 0, -0.22)),
              edge + out * 1.20 + side * (width * 0.55) + Vector((0, 0, -0.55))],
             [0.10, 0.15, 0.13, 0.08], seg=7, mat="CB_Foam", smooth=True)
    lip_obj = lip.to_object("CoralBay_WaterfallLip")
    K.finish(lip_obj, subsurf=1, smooth_all=True)
    # 顶部溪流：从岛内小潭流向崖口
    stream = K.Surf()
    start = edge - out * 5.6 + side * 0.5
    sp = []
    for i in range(9):
        t = i / 8.0
        p = start.lerp(edge, t) + side * (0.35 * math.sin(t * 4.0)) + Vector((0, 0, 0.055))
        sp.append(p)
    ell = [(math.cos(K.TAU * k / 12), 0.07 * math.sin(K.TAU * k / 12)) for k in range(12)]
    stream.profile_tube(sp, ell, mat="CB_SeaGlass", smooth=True,
                        scales=[0.55, 0.58, 0.62, 0.66, 0.70, 0.74, 0.80, 0.86, 0.95])
    # 溪流两侧湿石
    for s in (-1.0, 1.0):
        rocks = []
        for i in range(6):
            t = i / 5.0
            p = start.lerp(edge, t) + side * (s * 0.95)
            p.z = 0.02
            flora.rock_chunk(stream, (p.x, p.y, 0.0), rx=0.36, ry=0.30, rz=0.22,
                             seed=900 + i + (10 if s > 0 else 0))
    # 源头小潭
    stream.disc(1.15, 0.85, z=0.04, rings=5, seg=24, mat="CB_SeaGlass",
                smooth=True, at=(start.x, start.y, 0.0))
    stream_obj = stream.to_object("CoralBay_Stream")
    K.finish(stream_obj, weld=True, smooth_all=True)
    # 底部水花
    splash = K.Surf()
    rnd = random.Random(31)
    base = Vector((edge.x, edge.y, -drop - 0.35)) + out * 1.55
    for i in range(12):
        a = rnd.uniform(0, K.TAU)
        r = rnd.uniform(0.2, 1.3)
        splash.sphere(rnd.uniform(0.18, 0.46),
                      at=(base.x + math.cos(a) * r, base.y + math.sin(a) * r,
                          base.z + rnd.uniform(-0.1, 0.40)),
                      seg=12, rings=7, mat="CB_Foam", smooth=True)
    sp_obj = splash.to_object("CoralBay_WaterfallSplash")
    K.finish(sp_obj, subsurf=1, smooth_all=True)
    # 岛基落水泡沫环
    foam = K.Surf()
    foam_pts = []
    for i in range(40):
        a = K.TAU * i / 40.0
        rr = 3.4 + 0.5 * math.sin(a * 5.0) + 0.3 * math.sin(a * 9.0)
        foam_pts.append(Vector((edge.x * 0.15 + math.cos(a) * rr,
                                edge.y * 0.15 + math.sin(a) * rr, -drop - 0.55)))
    foam_pts.append(foam_pts[0])
    foam.tube(foam_pts, 0.16, seg=6, mat="CB_Foam", smooth=True)
    foam_obj = foam.to_object("CoralBay_TipFoam")
    K.finish(foam_obj, subsurf=1, smooth_all=True)
    # 底部水雾
    mist = K.Surf()
    for i in range(6):
        a = rnd.uniform(0, K.TAU)
        rr = rnd.uniform(0.2, 1.2)
        mist.sphere(rnd.uniform(0.3, 0.7),
                    at=(base.x + math.cos(a) * rr, base.y + math.sin(a) * rr,
                        base.z + rnd.uniform(-0.1, 0.5)), seg=12, rings=7,
                    mat="CB_Foam", smooth=True)
    mist_obj = mist.to_object("CoralBay_WaterfallMist")
    K.finish(mist_obj, subsurf=1, smooth_all=True)
    return [main, core, edge_obj, lip_obj, stream_obj, sp_obj, foam_obj, mist_obj]


def build_main_isle():
    body, rim, rings = K.rock_island("CoralBay_MainRock", 17.4, 13.4, depth=11.4,
                                     seed=21, seg=120, levels=24, lean=(0.55, -0.6))
    K.displace(body, amp=0.34, freq=0.48, seed=5, z_max=-0.35)
    K.smooth_obj(body)
    # 岩层色带：上暖下冷，随高度分三档 + 深色斑点
    K.band_materials(body, [
        (-0.30, -2.0, "CB_RockSun"),
        (-2.0, -5.2, "CB_RockWarm"),
        (-5.2, -12.0, "CB_RockShade"),
    ], seed=23, speckle=0.10, speckle_mat="CB_RockShade")
    # 顶缘圆唇
    roll_m = K.Surf()
    K.rim_roll(roll_m, rim, radius=0.34, z=0.02, mat="CB_RockSun")
    roll = roll_m.to_object("CoralBay_RimRoll")
    K.finish(roll, subsurf=1, smooth_all=True)

    top = K.island_top("CoralBay_MainTop", rim, patches=0, seed=13)

    # 岛缘植被（避开中央市场甲板 |x|<11.8, |y|<8.6）
    plants = K.Surf()
    rnd = random.Random(77)
    n = len(rim)
    for i in range(0, n, 5):
        p = rim[i]
        if abs(p[0]) < 12.0 and abs(p[1]) < 8.8:
            continue
        if abs(p[0]) < 7.5 and p[1] < -2.0:
            continue
        ang = math.atan2(p[1], p[0])
        scale = rnd.uniform(0.64, 0.76)
        base = (p[0] * scale, p[1] * scale, 0.03)
        rollv = rnd.random()
        if rollv < 0.34:
            flora.palm(plants, base, height=rnd.uniform(6.4, 9.4),
                       lean=(math.cos(ang) * rnd.uniform(0.7, 1.6),
                             math.sin(ang) * rnd.uniform(0.7, 1.6)),
                       fronds=rnd.randint(11, 14), seed=100 + i)
        elif rollv < 0.68:
            flora.fern(plants, base, size=rnd.uniform(0.9, 1.6), seed=200 + i)
        else:
            flora.grass_tuft(plants, base, size=rnd.uniform(0.55, 1.0),
                             blades=rnd.randint(8, 13), seed=300 + i)
    # 顶面散草簇与礁石（近边缘，中央留给甲板）
    for i in range(38):
        a = rnd.uniform(0, K.TAU)
        rr = rnd.uniform(0.55, 0.94)
        px = 17.4 * rr * math.cos(a)
        py = 13.4 * rr * math.sin(a)
        if abs(px) < 12.2 and abs(py) < 9.0:
            continue
        flora.grass_tuft(plants, (px, py, 0.03), size=rnd.uniform(0.5, 0.95),
                         blades=rnd.randint(7, 12), seed=1000 + i)
    for i in range(10):
        a = rnd.uniform(0, K.TAU)
        rr = rnd.uniform(0.82, 0.96)
        px, py = 17.4 * rr * math.cos(a), 13.4 * rr * math.sin(a)
        if abs(px) < 12.0 and abs(py) < 8.6:
            continue
        flora.rock_chunk(plants, (px, py, 0.0), rx=rnd.uniform(0.8, 1.5),
                         ry=rnd.uniform(0.6, 1.2), rz=rnd.uniform(0.5, 1.0),
                         seed=1100 + i,
                         mat="CB_RockWarm" if i % 2 else "CB_RockSun")
        flora.coral_cluster(plants, (px, py, 0.22), size=rnd.uniform(0.5, 0.9),
                            seed=1200 + i)
    plaster = plants.to_object("CoralBay_MainFlora")
    K.finish(plaster, weld=True, smooth_all=True)

    # 崖壁珊瑚台：沿岩层环挂大丛珊瑚/扇珊瑚/脑珊瑚，向光面加密
    shelves = K.Surf()
    palette = ["CB_CoralOrange", "CB_CoralPink", "CB_CoralTeal",
               "CB_CoralRed", "CB_CoralTeal"]
    for k in range(2, 13, 2):
        ring = rings[k]
        for i in range(0, len(ring), 5):
            p = ring[i]
            a = math.atan2(p[1], p[0])
            if math.cos(a) < -0.60:
                continue
            if rnd.random() < 0.30:
                continue
            nx, ny = math.cos(a), math.sin(a)
            base = (p[0] + nx * 0.25, p[1] + ny * 0.25, p[2] + 0.10)
            scale = 1.0 if k < 8 else 0.8
            flora.rock_chunk(shelves, base, rx=rnd.uniform(1.0, 2.1) * scale,
                             ry=rnd.uniform(0.8, 1.5) * scale,
                             rz=rnd.uniform(0.4, 0.8) * scale,
                             seed=2000 + k * 100 + i,
                             mat="CB_RockWarm" if i % 3 else "CB_RockShade")
            flora.coral_cluster(shelves, (base[0], base[1], base[2] + 0.28),
                                size=rnd.uniform(1.1, 2.0) * scale,
                                seed=3000 + k * 100 + i, palette=palette)
            if rnd.random() < 0.55:
                flora.coral_fan(shelves, (base[0], base[1], base[2] + 0.45),
                                normal=(nx, ny, 0.15),
                                radius=rnd.uniform(1.0, 2.0),
                                height=rnd.uniform(1.2, 2.4),
                                mat=rnd.choice(palette), seed=4000 + k * 100 + i)
            if rnd.random() < 0.45:
                flora.coral_brain(shelves, (base[0] + 0.3, base[1] + 0.2,
                                            base[2] + 0.25),
                                  r=rnd.uniform(0.35, 0.65),
                                  mat=rnd.choice(palette), seed=4500 + k + i)
    # 顶缘珊瑚/贝壳（打破圆唇的均匀感）
    for i in range(18):
        a = rnd.uniform(0, K.TAU)
        rx, ry = 17.4 * 0.995, 13.4 * 0.995
        px, py = math.cos(a) * rx, math.sin(a) * ry
        if abs(px) < 11.8 and -8.8 < py < 6.5:
            continue
        flora.rock_chunk(shelves, (px, py, -0.05), rx=rnd.uniform(0.5, 1.1),
                         ry=rnd.uniform(0.4, 0.9), rz=rnd.uniform(0.2, 0.45),
                         seed=5000 + i, mat="CB_RockSun")
        if rnd.random() < 0.7:
            flora.coral_cluster(shelves, (px, py, 0.18),
                                size=rnd.uniform(0.6, 1.2), seed=5100 + i,
                                palette=palette)
        if rnd.random() < 0.5:
            flora.shell_scallop(shelves, (px + 0.3, py + 0.2, 0.12),
                                normal=(0, 0, 1), radius=rnd.uniform(0.2, 0.35),
                                height=0.12, mat="CB_ShellCream")
    shelf_obj = shelves.to_object("CoralBay_CliffCoral")
    K.finish(shelf_obj, weld=True, smooth_all=True)

    falls = _waterfall(rim, angle=-0.55, drop=10.9, width=3.6)
    return [body, roll, top, plaster, shelf_obj] + falls, rim


def main():
    K.reset_scene()
    objs, rim = build_main_isle()
    K.stats(objs, "CoralBay_MainIsle")
    K.preview(objs, os.path.join(K.WORK_DIR, "island_check.jpg"),
              cam=(36, -44, 22), target=(0, 0, 1), res=(960, 640), samples=28)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(K.WORK_DIR, "island_check.blend"))


if __name__ == "__main__":
    main()
