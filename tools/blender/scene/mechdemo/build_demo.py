# -*- coding: utf-8 -*-
"""mechdemo/build_demo.py —— 标准件示范场景：三块浮空平台 + 平顶烤漆建筑 + 吊机。

参考图：docs/images/mech-pixel-ref/（核心：advance-wars / cel-vs-pixel）。
口径：2:1 等距、现代超合金微缩沙盘、胖平顶、无脏旧；跳跃按 8～13 m 间距。
"""

import math
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kit_common as K
import mech_kit as MK
import mech_kit2 as MK2
import style_tokens as ST

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
WORK = os.path.join(ROOT, "external", "coralbay-work")


def build():
    K.reset_scene()
    return MK2.build_demo()


def render_iso(objs, out, target=(0.0, 2.5, 0.0), res=(1280, 720), samples=32,
               ortho_width=40.0, az_deg=45.0, pitch_deg=30.0):
    """2:1 等距正交预览：30° 俯角 / 45° 偏航；与游戏相机口径一致。"""
    import bpy
    from mathutils import Vector
    scene = bpy.context.scene
    K.setup_render(res=res, samples=samples)
    K.setup_sky("#7FB7D9", "#F2E8D5", strength=1.0)
    sun = K.add_sun(energy=3.0, rot_deg=(52.0, 0.0, 38.0), color=(1.0, 0.95, 0.86))
    fill = K.add_sun(energy=0.55, rot_deg=(62.0, 0.0, -128.0),
                     color=(0.62, 0.78, 1.0))
    cam_data = bpy.data.cameras.new("_iso_cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho_width
    cam_data.clip_end = 400
    cam = bpy.data.objects.new("_iso_cam", cam_data)
    scene.collection.objects.link(cam)
    az, pitch = math.radians(az_deg), math.radians(pitch_deg)
    # 与游戏 CameraDirection 同向：az 45 = 从 +X/+Y 侧看（不是旧预览的 -Y 侧）。
    d = Vector((math.cos(pitch) * math.sin(az),
                math.cos(pitch) * math.cos(az), math.sin(pitch)))
    t = Vector(target)
    cam.location = t + d * 90.0
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam
    scene.render.filepath = os.path.abspath(out)
    bpy.ops.render.render(write_still=True)
    for o in (sun, fill, cam):
        bpy.data.objects.remove(o, do_unlink=True)
    print("[mechdemo] iso ->", out, flush=True)


def _apply_static_transforms():
    """静态件把位移/旋转烘进顶点；`Anim_` 可动件保留自身原点 = 转轴/枢轴。"""
    bpy.ops.object.select_all(action="DESELECT")
    meshes = [o for o in bpy.context.scene.objects
              if o.type == "MESH" and not o.name.startswith("Anim_")]
    for obj in meshes:
        obj.select_set(True)
    if meshes:
        bpy.context.view_layer.objects.active = meshes[0]
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.select_all(action="DESELECT")


def export(objs):
    _apply_static_transforms()
    path = os.path.join(ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit", "MechDemo.fbx")
    export_objs = [o for o in objs if o.type == "MESH" and o.name != "Demo_Sea"]
    ST.export_fbx(export_objs, path)
    K.stats(export_objs, "MechDemo")
    print("[mechdemo] FBX ->", path, flush=True)
    return path


def main():
    objs = build()
    K.stats(objs, "MechDemo")
    K.preview(objs, os.path.join(WORK, "mech_demo_preview.jpg"),
              cam=(44, -50, 30), target=(0, 2.5, 0), res=(1280, 800),
              samples=28, floor=False)
    render_iso(objs, os.path.join(WORK, "mech_demo_iso.png"),
               res=(1280, 720), samples=32, ortho_width=40.0)
    export(objs)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "mech_demo_preview.blend"))


if __name__ == "__main__":
    main()
