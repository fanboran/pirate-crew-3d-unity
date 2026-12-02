# -*- coding: utf-8 -*-
"""coralbay/assemble_coralbay.py —— 珊瑚湾总装：岛体 + 渔市 + 建筑 + 海面，出成品图/导出 FBX。

用法：
    blender -b --factory-startup -P tools/blender/scene/coralbay/assemble_coralbay.py
    可选：-- --samples 40 --res 1440 --views hero,market --no-render --no-export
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
import flora
import mod_buildings
import mod_island
import mod_market
import mod_shrine
import mod_watch
import props

TAU = math.pi * 2.0

#: 世界摆位：岛顶面局部 z=0；市场/建筑整体抬到岛面上 0.5 m 的木甲板。
DECK_LIFT = 0.5


def parse_args():
    import argparse
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--samples", type=int, default=40)
    p.add_argument("--res", type=int, default=1440)
    p.add_argument("--views", type=str, default="hero,market,tavern")
    p.add_argument("--no-render", action="store_true")
    p.add_argument("--no-export", action="store_true")
    return p.parse_args(argv)


def build_sky_life():
    """远处云团 + 空中海鸥（给天空一点纵深与生气）。"""
    m = K.Surf()
    # 云：几团扁球叠成的暖白积云
    rnd = random.Random(77)
    for i in range(7):
        a = rnd.uniform(0, TAU)
        r = rnd.uniform(78, 108)
        cx, cy, cz = math.cos(a) * r, math.sin(a) * r, rnd.uniform(24, 38)
        for k in range(rnd.randint(4, 6)):
            ox = rnd.uniform(-4.5, 4.5)
            oy = rnd.uniform(-3.0, 3.0)
            oz = rnd.uniform(-0.6, 0.9)
            rr = rnd.uniform(2.2, 4.4)
            m.sphere(rr, at=(cx + ox, cy + oy, cz + oz), seg=14, rings=8,
                     z_lo=-0.5, z_hi=1.0,
                     mat="CB_CloudWhite" if k % 3 else "CB_CloudShade",
                     smooth=True)
    # 海鸥
    gulls = [(9, -21, 13.5, 0.5), (-15, -17, 16.0, 2.2),
             (21, 3, 18.0, -1.0), (-7, 13, 20.0, 0.3), (27, -11, 12.0, 2.8)]
    for i, (x, y, z, yaw) in enumerate(gulls):
        flora.bird(m, (x, y, z), scale=1.6, yaw=yaw, flying=True,
                   body_mat="CB_ShellCream", wing_mat="Kit_RockLight",
                   beak_mat="CB_FruitYellow", seed=900 + i)
    obj = m.to_object("CoralBay_SkyLife")
    K.finish(obj, weld=True, smooth_all=True)
    return [obj]


def build_sea():
    """展示用海面：大圆盘 + 同心波纹 + 远处礁石。"""
    m = K.Surf()
    m.disc(260, 260, z=-0.08, rings=12, seg=112, mat="CB_SeaDeep", smooth=True)
    m.disc(110, 110, z=0.0, rings=12, seg=112, mat="CB_Sea", smooth=True)
    rnd = random.Random(91)
    # 碎浪：短弧，不做同心圆靶环
    for i in range(26):
        a0 = rnd.uniform(0, TAU)
        r = rnd.uniform(8, 44)
        span = rnd.uniform(0.10, 0.28)
        pts = []
        for k in range(9):
            a = a0 + span * k / 8.0
            pts.append((math.cos(a) * (r + 0.25 * math.sin(a * 7 + i)),
                        math.sin(a) * (r + 0.25 * math.sin(a * 7 + i)), 0.04))
        m.tube(pts, 0.035, seg=4, mat="CB_Foam", smooth=True)
    for i in range(5):
        a = rnd.uniform(0, TAU)
        r = rnd.uniform(28, 55)
        cx, cy = math.cos(a) * r, math.sin(a) * r
        flora.rock_chunk(m, (cx, cy, 0.1), rx=rnd.uniform(0.8, 2.0),
                         ry=rnd.uniform(0.7, 1.6), rz=rnd.uniform(0.5, 1.5),
                         seed=1200 + i, mat="Kit_RockMid")
        if r < 40:
            flora.coral_cluster(m, (cx, cy, 0.6), size=rnd.uniform(0.8, 1.4),
                                seed=1300 + i)
    sea = m.to_object("CoralBay_Sea")
    K.finish(sea, smooth_all=True)
    return sea


def build_backdrop():
    """远景浮礁：给主岛一个大小对比与纵深（独立对象，不并入主件）。"""
    objs = []
    specs = [(-34, 16, 3.6, 2.8, 5.0, 1.5), (30, 22, 4.2, 3.2, 6.0, 3.0),
             (26, -26, 2.6, 2.2, 4.0, 0.5), (-28, -22, 3.0, 2.4, 4.5, 2.2)]
    for i, (x, y, rx, ry, d, lift) in enumerate(specs):
        body, rim, rings = K.rock_island("CoralBay_BackdropRock_%d" % i, rx, ry,
                                         depth=d, seed=1400 + i, seg=64, levels=14,
                                         lean=(0.2, -0.2))
        body.location = (x, y, lift)
        K.band_materials(body, [(-0.2, -2.0, "Kit_RockMid"),
                                (-2.0, -6.0, "Kit_RockDark")], seed=1450 + i,
                         speckle=0.08, speckle_mat="Kit_RockDark")
        roll_m = K.Surf()
        K.rim_roll(roll_m, rim, radius=0.26, z=0.02, mat="Kit_RockMid")
        roll = roll_m.to_object("CoralBay_BackdropRim_%d" % i)
        K.finish(roll, subsurf=1, smooth_all=True)
        roll.location = (x, y, lift)
        plants = K.Surf()
        flora.palm(plants, (0.0, 0.0, 0.03), height=3.8, lean=(0.9, 0.3),
                   fronds=9, seed=1500 + i)
        flora.grass_tuft(plants, (0.8, -0.7, 0.02), size=0.5, seed=1600 + i)
        flora.coral_cluster(plants, (-0.9, 0.6, 0.02), size=0.6, seed=1700 + i)
        pobj = plants.to_object("CoralBay_BackdropFlora_%d" % i)
        K.finish(pobj, weld=True, smooth_all=True)
        pobj.location = (x, y, lift)
        objs.extend([body, roll, pobj])
    return objs


def assemble():
    K.reset_scene()
    objs = []
    island, rim = mod_island.build_main_isle()
    objs.extend(island)
    market = mod_market.build_market()
    for o in market:
        o.location.z += DECK_LIFT
    objs.extend(market)
    gate_text = K.text_object("CORAL  BAY", size=0.40, mat="CB_PaintCream",
                              extrude=0.02, bevel=0.005)
    gate_text.matrix_world = Matrix.Translation((0.0, -9.70, 4.28))         @ Matrix.Rotation(math.pi / 2, 4, "X")
    objs.append(gate_text)
    gate_sub = K.text_object("FISH   MARKET", size=0.17, mat="CB_CanvasYellow",
                             extrude=0.012, bevel=0.003)
    gate_sub.matrix_world = Matrix.Translation((0.0, -9.72, 3.86))         @ Matrix.Rotation(math.pi / 2, 4, "X")
    objs.append(gate_sub)
    blds, texts = mod_buildings.build_buildings()
    for o in blds:
        o.location.z += DECK_LIFT
    objs.extend(blds)
    objs.extend(texts)
    watch_objs, _ = mod_watch.build_watch()
    shrine_objs, _ = mod_shrine.build_shrine()
    objs.extend(watch_objs)
    objs.extend(shrine_objs)
    objs.extend(build_sky_life())
    # 海面（低 12.3 m，岛基悬在其上）
    sea = build_sea()
    sea.location.z = -12.3
    objs.append(sea)
    objs.extend(build_backdrop())
    return objs, rim


def render_views(objs, args):
    scene = bpy.context.scene
    K.setup_render(res=(args.res, int(args.res * 0.625)), samples=args.samples)
    K.setup_sky("#3E7E9E", "#CFE8E4", strength=1.0)
    sun = K.add_sun(energy=3.0, rot_deg=(46.0, 0.0, 36.0), color=(1.0, 0.94, 0.82))
    fill = K.add_sun(energy=0.75, rot_deg=(58.0, 0.0, -128.0),
                     color=(0.62, 0.78, 1.0))
    views = {
        "hero": ((50, -58, 34), (2, -1, 2.0), 44),
        "market": ((30, -32, 20), (0, -1.5, 3.2), 55),
        "tavern": ((8, -24, 15), (-6.5, 1.5, 4.2), 55),
        "west": ((-34, -38, 22), (0, -1, 2.0), 55),
        "south": ((0, -36, 12), (0, -4.0, 2.6), 55),
        "gate": ((0, -28, 7), (0, -8.6, 2.2), 60),
        "watch": ((36, -12, 19), (22.5, 10.0, 6.4), 50),
        "shrine": ((-4, -26, 9), (-19.0, -8.0, 0.4), 55),
        "top": ((0, -2, 135), (0, -2, 0.0), 52),
    }
    out_dir = K.SHOT_DIR
    os.makedirs(out_dir, exist_ok=True)
    for name in args.views.split(","):
        if name not in views:
            continue
        cam, target, lens = views[name]
        cam_obj = K.make_camera(cam, target, lens)
        scene.render.filepath = os.path.join(out_dir, "CoralBay_%s.jpg" % name)
        bpy.ops.render.render(write_still=True)
        print("[coralbay] view %s -> %s" % (name, scene.render.filepath), flush=True)
        bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.objects.remove(sun, do_unlink=True)
    bpy.data.objects.remove(fill, do_unlink=True)


def export(objs):
    os.makedirs(K.FBX_DIR, exist_ok=True)
    path = os.path.join(K.FBX_DIR, "CoralBay.fbx")
    K.apply_all_transforms()
    skip = {"CoralBay_Sea", "CoralBay_SkyLife"}
    export_objs = [o for o in objs if o.type == "MESH" and o.name not in skip]
    ST.export_fbx(export_objs, path)
    K.stats(export_objs, "CoralBay")
    print("[coralbay] FBX -> %s" % path, flush=True)
    return path


def main():
    args = parse_args()
    objs, rim = assemble()
    K.stats([o for o in objs if o.type == "MESH"], "CoralBay")
    if not args.no_render:
        render_views(objs, args)
    if not args.no_export:
        export(objs)


if __name__ == "__main__":
    main()
