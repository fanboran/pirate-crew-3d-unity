# -*- coding: utf-8 -*-
"""build_anim.py —— `PixelartMechAnim` 专用展示场：只有红警建筑式可动机关，不混旧件。

场地 = 30×24 m 深灰甲板（第一版口径：Gunmetal 基座 + SilverDark 顶板 + 2 m 拼缝 + 角铆钉
+ 红黄防撞块 + 黄黑警示 + 奶油侧裙红条），中间给战车工厂留一个升降台竖井。
六件机关各占建筑体量：冲压线 / 开合碉堡 / 战车工厂 / 精炼厂 / 雷达塔 / 冷却塔。
海面、机位、光照与游戏战斗关同口径；导出 `MechAnim.fbx`。

`Anim_*` 可动件导出时**不烘**变换（原点 = 转轴 / 枢轴），其余静态件才烘。
"""

import io
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kit_common as K
import mech_anim as MA
import mech_kit as MK
import mech_kit2 as MK2
import scene_qa as QA
import style_tokens as ST
from mech_kit import bevel_box, hazard_plate, rivet, seam

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
WORK = os.path.join(ROOT, "external", "coralbay-work")

# 游戏战斗相机 wide 档：可见 22.5 m（高）/ 40 m（宽），构图中心对应 Unity (0.4, 2, -0.8)
ISO_WIDTH = 40.0
ISO_TARGET = (0.4, -0.8, 2.0)


def build_stage():
    """32×24 深灰甲板：按竖井切成 8 块基座 + 8 块顶板，拼缝跳过竖井。"""
    m = K.Surf()
    W, D = 32.0, 24.0
    x0, x1, y0, y1 = MA.LIFT_PIT
    xs = (-W / 2, x0, x1, W / 2)
    ys = (-D / 2, y0, y1, D / 2)
    inset = 0.16
    for i in range(3):
        for j in range(3):
            if i == 1 and j == 1:
                continue
            xa, xb, ya, yb = xs[i], xs[i + 1], ys[j], ys[j + 1]
            # 基座顶面 -0.06、顶板占 [-0.06, 0]：两层顶面不能同为 z=0（整块甲板会共面 z-fighting）。
            bevel_box(m, (xb - xa, yb - ya, 1.0), ((xa + xb) / 2, (ya + yb) / 2, -1.06),
                      0.02, "ME_Gunmetal")
            ta = xa + (inset if i == 0 else 0.0)
            tb = xb - (inset if i == 2 else 0.0)
            tc = ya + (inset if j == 0 else 0.0)
            td = yb - (inset if j == 2 else 0.0)
            bevel_box(m, (tb - ta, td - tc, 0.06), ((ta + tb) / 2, (tc + td) / 2, -0.06),
                      0.015, "ME_SilverDark")
    # 2 m 拼缝（跳过竖井）
    for x in range(-14, 15, 2):
        spans = [(-D / 2 + 0.2, D / 2 - 0.2)]
        if x0 <= x <= x1:
            spans = [(-D / 2 + 0.2, y0), (y1, D / 2 - 0.2)]
        for a, b in spans:
            seam(m, (x, a, 0), (x, b, 0), 0.035, "ME_Black", z=0.006)
    for y in range(-10, 11, 2):
        spans = [(-W / 2 + 0.2, W / 2 - 0.2)]
        if y0 <= y <= y1:
            spans = [(-W / 2 + 0.2, x0), (x1, W / 2 - 0.2)]
        for a, b in spans:
            seam(m, (a, y, 0), (b, y, 0), 0.035, "ME_Black", z=0.006)
    # 竖井：黑井壁 + 黑井底（井深 5.1 m：运兵车沉到底时车顶也在视线以下；井口离前缘够远，
    # 井壁在甲板以下被甲板自己挡住）
    depth = 5.1
    for s in (-1, 1):
        bevel_box(m, (x1 - x0, 0.1, depth), ((x0 + x1) / 2, (y0 + y1) / 2 + s * (y1 - y0) / 2,
                                             -depth), 0.01, "ME_Groove")
        bevel_box(m, (0.1, y1 - y0, depth), ((x0 + x1) / 2 + s * (x1 - x0) / 2, (y0 + y1) / 2,
                                             -depth), 0.01, "ME_Groove")
    bevel_box(m, (x1 - x0 + 0.2, y1 - y0 + 0.2, 0.1), ((x0 + x1) / 2, (y0 + y1) / 2, -depth - 0.1),
              0.01, "ME_Groove")
    # 角铆钉 + 四边防撞块 / 警示 / 奶油侧裙红条
    for sx in (-W / 2 + 0.22, W / 2 - 0.22):
        for sy in (-D / 2 + 0.22, D / 2 - 0.22):
            rivet(m, (sx, sy, 0.0), 0.13, "ME_Silver")
    n = 7
    for s in (-1, 1):
        for i in range(n):
            x = -W / 2 + (i + 0.5) * W / n
            bevel_box(m, (W / n - 0.10, 0.22, 0.20), (x, s * (D / 2 - 0.02), -0.10),
                      0.055, "ME_Red" if i % 2 else "ME_Yellow")
        hazard_plate(m, W - 0.4, 0.24, (0, s * (D / 2 - 0.20), 0.0), stripe=0.24)
        bevel_box(m, (W - 0.5, 0.16, 0.46), (0, s * (D / 2 - 0.06), -0.50), 0.04, "ME_Cream")
        bevel_box(m, (W - 0.5, 0.10, 0.12), (0, s * (D / 2 - 0.13), -0.28), 0.025, "ME_Red")
    n = 5
    for s in (-1, 1):
        for i in range(n):
            y = -D / 2 + (i + 0.5) * D / n
            bevel_box(m, (0.22, D / n - 0.10, 0.20), (s * (W / 2 - 0.02), y, -0.10),
                      0.055, "ME_Yellow" if i % 2 else "ME_Red")
        # 警示条先在局部平面做好再整体转 90°（hazard_plate 的 rz 只转各条自身，不转偏移）
        local = K.Surf()
        hazard_plate(local, D - 0.4, 0.24, (0, 0, 0), stripe=0.24)
        K.append_mesh(m, local, Matrix.Translation(Vector((s * (W / 2 - 0.20), 0, 0.0)))
                      @ Matrix.Rotation(math.pi / 2, 4, "Z"))
        bevel_box(m, (0.16, D - 0.5, 0.46), (s * (W / 2 - 0.06), 0, -0.50), 0.04, "ME_Cream")
        bevel_box(m, (0.10, D - 0.5, 0.12), (s * (W / 2 - 0.13), 0, -0.28), 0.025, "ME_Red")
    # 悬浮舱 / 中央引擎 / 推进器（梁避开竖井 x∈[-13,-9] y∈[-6.1,-2.1]）
    for sx in (-14.5, 14.5):
        m.lathe([(0.0, 0.0), (0.52, 0.05), (0.56, 0.30), (0.48, 0.62), (0.0, 0.66)],
                seg=20, mat="ME_SilverDark", smooth=True, at=(sx, 0, -1.62))
        m.torus(0.56, 0.055, seg=22, sides=6, mat="ME_Glow", at=(sx, 0, -1.28), squash=0.75)
        m.tube([(sx, 0, -1.60), (sx * 0.6, 0, -1.05)], 0.06, seg=6, mat="ME_Gunmetal",
               smooth=True)
    m.lathe([(0.0, 0.0), (0.95, 0.06), (1.05, 0.35), (0.92, 0.75), (0.55, 0.92), (0.0, 0.96)],
            seg=24, mat="ME_SilverDark", smooth=True, at=(0, 0, -1.62))
    m.torus(0.92, 0.075, seg=28, sides=6, mat="ME_Glow", at=(0, 0, -1.18), squash=0.8)
    for sx in (-15.1, 15.1):
        for sy in (-11.1, 11.1):
            m.lathe([(0.0, 0.0), (0.34, 0.04), (0.38, 0.30), (0.26, 0.48), (0.0, 0.50)],
                    seg=16, mat="ME_SilverDark", smooth=True, at=(sx, sy, -1.42))
            m.torus(0.30, 0.045, seg=16, sides=6, mat="ME_Glow", at=(sx, sy, -1.10), squash=0.7)
    for y in (-7.5, 0.0, 7.5):
        bevel_box(m, (W - 0.6, 0.28, 0.30), (0, y, -0.84), 0.06, "ME_SilverDark")
    for x in (-15.2, -4.5, 4.5, 15.2):
        bevel_box(m, (0.26, D - 0.6, 0.24), (x, 0, -1.02), 0.05, "ME_SilverDark")
    # 栏杆：后缘 + 左缘（面向镜头的两条边留给观看）
    MK.railing(m, (-W / 2 + 0.25, D / 2 - 0.22, 0), (W / 2 - 0.25, D / 2 - 0.22, 0),
               h=1.0, mat="ME_Yellow", post_mat="ME_SilverDark")
    MK.railing(m, (-W / 2 + 0.22, -D / 2 + 0.25, 0), (-W / 2 + 0.22, D / 2 - 0.25, 0),
               h=1.0, mat="ME_Yellow", post_mat="ME_SilverDark")
    stage = m.to_object("Anim_Stage")
    K.finish(stage, weld=True, smooth_all=False)
    return [stage]


PROP_KINDS = ("Prop_FuelTank", "Prop_PipeRack", "Prop_Container", "Prop_Crate", "Prop_Lamp", "Prop_Tile")


def build_props():
    """静态配景：油罐 / 管架 / 货柜 / 货箱 / 灯 / 步道砖 / 精炼厂→冷却塔管束（都矮，不挡机关）。
    摆位在 mech_anim.PROP_LAYOUT，依据登记在 scene_qa.PROP_RULES。"""
    objs = []
    for name, (at, yaw, color) in sorted(MA.PROP_LAYOUT.items()):
        # 单件道具（油罐 / 管架）没有 _A/_0 尾缀，按整名查；带尾缀的去掉尾缀
        kind = name if name in PROP_KINDS else name.rsplit("_", 1)[0]
        if kind not in PROP_KINDS:
            raise ValueError("PROP_LAYOUT 里有不认识的道具类型：" + name)
        if kind == "Prop_FuelTank":
            objs.append(MK2.part_fuel_tank(name, at, yaw))
        elif kind == "Prop_PipeRack":
            objs.append(MK2.part_pipe_rack(name, at, yaw))
        elif kind == "Prop_Container":
            objs.append(MK.part_container(name, at, yaw, color))
        elif kind == "Prop_Crate":
            objs.append(MK.part_crate(name, at, yaw, color))
        elif kind == "Prop_Lamp":
            objs.append(MK.part_lamp(name, at, yaw))
        elif kind == "Prop_Tile":
            objs.append(MK.part_tile(name, at, yaw, variant=0))
    # 精炼厂 → 冷却塔的冷却水管：沿精炼厂右前缘走到冷却塔背后，落到支架上
    m = K.Surf()
    fx, fy = MA.LAYOUT["refinery"][0], MA.LAYOUT["refinery"][1]
    cx, cy = MA.LAYOUT["cooling"][0], MA.LAYOUT["cooling"][1]
    px = cx + 0.4
    # 精炼厂右前缘的底板上立起 → 沿 y 走到冷却塔背后（离塔身 2 cm）；两个落地支架托着
    MK.pipe_run(m, [(px, fy - 4.3, 0.42), (px, fy - 4.3, 0.65), (px, cy + 1.66, 0.65)], r=0.18,
                mat="ME_Silver", flanges=True)
    for y in (0.9, -0.4):        # 落在甲板上（精炼厂底板前缘 y=1.3 以外）
        bevel_box(m, (0.3, 0.3, 0.46), (px, y, 0.0), 0.04, "ME_SilverDark")
    obj = m.to_object("Prop_Pipe")
    K.finish(obj, weld=True, smooth_all=False)
    objs.append(obj)
    return objs


def build():
    K.reset_scene()
    objs = build_stage() + build_props() + MA.build_showcase_props()

    sea = K.Surf()
    sea.disc(150, 150, z=-5.5, rings=8, seg=96, mat="CB_Sea", smooth=True)
    sea.disc(151, 151, z=-5.62, rings=2, seg=96, mat="CB_SeaDeep", smooth=True)
    sea_obj = sea.to_object("Demo_Sea")
    K.finish(sea_obj, smooth_all=True)
    objs.append(sea_obj)
    return objs


def render_iso(out, res=(1920, 1080), samples=24, ortho_width=ISO_WIDTH,
               az_deg=135.0, pitch_deg=30.0, target=ISO_TARGET):
    """与游戏战斗相机同向的 2:1 正交预览（建模预览，不是游戏画面）。"""
    scene = bpy.context.scene
    K.setup_render(res=res, samples=samples)
    scene.render.image_settings.file_format = "PNG"
    K.setup_sky("#7FB7D9", "#F2E8D5", strength=1.0)
    sun = K.add_sun(energy=3.0, rot_deg=(52.0, 0.0, 38.0), color=(1.0, 0.95, 0.86))
    fill = K.add_sun(energy=0.55, rot_deg=(62.0, 0.0, -128.0), color=(0.62, 0.78, 1.0))
    cam_data = bpy.data.cameras.new("_anim_iso_cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho_width
    cam_data.clip_end = 400
    cam = bpy.data.objects.new("_anim_iso_cam", cam_data)
    scene.collection.objects.link(cam)
    az, pitch = math.radians(az_deg), math.radians(pitch_deg)
    d = Vector((math.cos(pitch) * math.sin(az), math.cos(pitch) * math.cos(az),
                math.sin(pitch)))
    t = Vector(target)
    cam.location = t + d * 90.0
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam
    scene.render.filepath = os.path.abspath(out)
    bpy.ops.render.render(write_still=True)
    for o in (sun, fill, cam):
        bpy.data.objects.remove(o, do_unlink=True)
    print("[animdemo] iso ->", out, flush=True)


def _apply_static_transforms():
    # 静态件烘变换；Anim_* 可动件保留自身原点 = 转轴/枢轴，Unity 运行时才绕自身枢轴动
    bpy.ops.object.select_all(action="DESELECT")
    meshes = [o for o in bpy.context.scene.objects
              if o.type == "MESH" and not o.name.startswith("Anim_")
              and o.name != "Demo_Sea"]
    for obj in meshes:
        obj.select_set(True)
    if meshes:
        bpy.context.view_layer.objects.active = meshes[0]
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.select_all(action="DESELECT")


def export(objs):
    _apply_static_transforms()
    path = os.path.join(ROOT, "checkers-brawl", "Assets", "Art", "Models",
                        "SceneKit", "MechAnim.fbx")
    export_objs = [o for o in objs if o.type == "MESH" and o.name != "Demo_Sea"]
    ST.export_fbx(export_objs, path)
    K.stats(export_objs, "MechAnim")
    print("[animdemo] FBX ->", path, flush=True)
    return path


def pose_for_preview(t=9.6):
    """把可动件摆到时刻 t 的姿态做枢轴 / 朝向检查图（导出之后才摆，不影响 FBX）。
    姿态直接取审计工具的时间线移植 `scene_qa.pose_parts`，不另抄一份：预览图里看到的动作
    就是扫掠审计查的那个动作。"""
    objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    poses = QA.pose_parts(QA.rest_transforms(objs), t)
    for n, (pos, rot, scale) in poses.items():
        bpy.data.objects[n].matrix_world = QA.world_matrix(pos, rot, scale)
    bpy.context.view_layer.update()
    print("[animdemo] posed for preview at t=%.2f" % t, flush=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    qa_only = "--qa-only" in argv
    no_qa = "--no-qa" in argv
    objs = build()
    K.stats(objs, "MechAnim")
    # 单一数据源：Unity 驱动用的机构常量 + 整条循环的姿态快照（契约测试比对用），每次构建重写
    rig_path = os.path.join(ROOT, "checkers-brawl", "Assets", "Scripts", "CheckersBrawl", "Rendering",
                            "Pixelart", "MechDemoRig.cs")
    with io.open(rig_path, "w", encoding="utf-8", newline=chr(10)) as handle:
        handle.write(QA.csharp_rig_text())
    pose_path = os.path.join(HERE, "mech_anim_poses.txt")
    with io.open(pose_path, "w", encoding="utf-8", newline=chr(10)) as handle:
        handle.write(QA.dump_pose_text(objs))
    print("[animdemo] -> MechDemoRig.cs / mech_anim_poses.txt", flush=True)
    if not no_qa:
        # 审计门禁：穿模 / 浮空 / 足迹重叠 / 通路被占。不过就停在这里，不渲染不导出。
        QA.run_qa(objs, strict=not qa_only, report_path=os.path.join(WORK, "mech_anim_qa.json"))
    if qa_only:
        return
    render_iso(os.path.join(WORK, "mech_anim_iso.png"))
    export(objs)
    pose_for_preview()
    render_iso(os.path.join(WORK, "mech_anim_posed.png"))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "mech_anim_preview.blend"))


if __name__ == "__main__":
    main()
