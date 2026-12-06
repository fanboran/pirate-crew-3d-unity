# -*- coding: utf-8 -*-
"""props/build_props.py —— 标准小炸弹 / 大金币（Blender 无头）。

产物：
  checkers-brawl/Assets/Art/Models/SceneKit/Prop_StandardBomb.fbx
  checkers-brawl/Assets/Art/Models/SceneKit/Prop_BigCoin.fbx

口径：
  · 炸弹 = 海盗黑铁圆炸弹，不是机械件。0.6 m 球身、总高约 0.9 m，几何中心在原点；
    暗铁球体 + 外扩奶油色弹口 + 粗引信 + 多舌火头。
    Unity 弹体预制体的 Visual 子节点统一再缩 0.5×，实机可见体量为这里的一半。
    像素 Shader 下只保留"大色块 + 大轮廓"：
    铆钉、警示带、贴片徽记这类 1–2 像素的细节一律不做。
  · 大金币 = 场景里金币平台同款：20 边扁圆，直径 0.84 m、厚 0.06 m，无凸缘/无中心凸台。
    Unity 弹体预制体的 Visual 子节点统一再缩 0.5×，实机可见直径为 0.42 m。
    Unity 侧统一换 GemIsland_Gold；本文件的 ME_Yellow 只用于 Blender 预览。
  · 1 Blender 单位 = 1 m；flat shading；材质槽 ≤8。

运行：
  "F:/SteamLibrary/steamapps/common/Blender/blender.exe" -b --factory-startup \
      --python-exit-code 1 -P tools/blender/scene/props/build_props.py
"""

import math
import os
import sys
import importlib.util

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE = os.path.dirname(HERE)
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(HERE))))

for path in (SCENE, os.path.join(SCENE, "mechdemo")):
    if path not in sys.path:
        sys.path.insert(0, path)

import bpy

import style_tokens as ST
import kit_common as K
import mech_kit as MK

# mechdemo 的 kit_common 是珊瑚湾变体（Surf/preview 走海面）；道具自检图用通用灰底版。
_spec = importlib.util.spec_from_file_location(
    "scene_kit_common", os.path.join(SCENE, "kit_common.py"))
SK = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(SK)

OUT_DIR = os.path.join(ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit")
PREVIEW_DIR = os.path.join(ROOT, "export", "props")


def build_bomb():
    """海盗黑铁圆炸弹：暗铁球身 + 外扩奶油色弹口 + 粗引信 + 多舌火头。

    像素 Shader 下不靠表面细节：球身给低面数明暗面，弹口给一个亮色大块，
    火头给三片不规则火舌；没有铆钉、警示带、贴片徽记这些会糊成噪点的东西。
    """
    m = K.Surf()
    body_r = 0.30
    body_z = -0.02

    # 球身：低边数 flat 球，像素化后每个面读成一块明暗色阶。
    m.sphere(body_r, at=(0, 0, body_z), seg=16, rings=10, mat="ME_Rubber", smooth=False)

    # 弹口：短而窄的奶油色布箍，顶部一圈黑口；不做大喇叭，避免读成帽子。
    m.cyl(0.078, 0.045, at=(0, 0, 0.248), seg=16, r_top=0.066,
          mat="ME_Cream", smooth=False)
    m.cyl(0.048, 0.008, at=(0, 0, 0.288), seg=16, mat="ME_Black", smooth=False)

    # 引信：深色粗绳向外弯出，末端略垂；靠轮廓和火头的亮点读，不靠白线。
    m.tube([(0, 0, 0.285), (0.035, 0.008, 0.335),
            (0.095, 0.018, 0.372), (0.148, 0.012, 0.368)],
           radii=0.027, seg=6, mat="ME_Black", smooth=False)
    # 烧红的引信口。
    m.sphere(0.026, at=(0.152, 0.012, 0.372), seg=8, rings=5,
             mat="ME_Orange", smooth=False)

    # 火头：两片错开的小火舌（外橙内黄），总高约 8 cm，集中在引信尖上。
    m.cyl(0.040, 0.075, at=(0.152, 0.012, 0.380), seg=6, r_top=0.008,
          ry=-0.18, mat="ME_Orange", smooth=False)
    m.cyl(0.028, 0.060, at=(0.140, 0.020, 0.388), seg=6, r_top=0.006,
          ry=0.30, mat="ME_Yellow", smooth=False)

    return m.to_object("Prop_StandardBomb")


def build_coin():
    """大金币：与场景金币平台同款，20 边扁圆，不做任何凸起细节。"""
    m = K.Surf()
    m.cyl(0.42, 0.06, at=(0, 0, -0.03), seg=20, mat="ME_Yellow", smooth=False)
    return m.to_object("Prop_BigCoin")


def preview(obj, other, name, cam, target):
    other.hide_render = True
    path = os.path.join(PREVIEW_DIR, name + ".png")
    SK.preview([obj], path, cam=cam, target=target, res=(900, 700), samples=32)
    other.hide_render = False
    return path


def main():
    K.reset_scene()

    bomb = build_bomb()
    coin = build_coin()

    ST.print_stats("Prop_StandardBomb", [bomb], slot_limit=8)
    ST.print_stats("Prop_BigCoin", [coin], slot_limit=8)

    bomb_front = preview(bomb, coin, "standard-bomb",
                         cam=(1.7, -2.2, 1.25), target=(0, 0, 0.12))
    bomb_side = preview(bomb, coin, "standard-bomb-side",
                        cam=(2.4, 0.7, 1.10), target=(0, 0, 0.12))

    # 金币预览摆成竖立，和游戏里抛出后的姿态一致；导出时恢复平放。
    coin.rotation_euler = (math.radians(90), 0, math.radians(18))
    coin_preview = preview(coin, bomb, "big-coin",
                           cam=(2.0, -2.0, 1.3), target=(0, 0, 0.0))
    coin.rotation_euler = (0, 0, 0)

    bomb_path = ST.export_fbx([bomb], os.path.join(OUT_DIR, "Prop_StandardBomb.fbx"))
    coin_path = ST.export_fbx([coin], os.path.join(OUT_DIR, "Prop_BigCoin.fbx"))

    print("[props] bomb -> " + bomb_path, flush=True)
    print("[props] coin -> " + coin_path, flush=True)
    print("[props] preview -> " + bomb_front, flush=True)
    print("[props] preview -> " + bomb_side, flush=True)
    print("[props] preview -> " + coin_preview, flush=True)


if __name__ == "__main__":
    main()
