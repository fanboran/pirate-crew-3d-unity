# -*- coding: utf-8 -*-
"""祖母绿式阶梯切宝石平台：平顶台面 + 3 层冠部 + 腰围 + 4 层亭部 + 切角。

用法（仓库根）：
    B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
    "$B" -b --factory-startup -P tools/blender/scene/crystal/gem_slab.py

产物：
    pirate-crew/Assets/Art/Models/SceneKit/GemSlab.fbx
    pirate-crew/Assets/Art/Models/SceneKit/GemSlab.spots.json

口径（对照现实中的 emerald cut）：
  · 轮廓是矩形切四角（八角形），每角沿边切 1.2 m；
  · 顶面是一整块 16 × 10 m 的平顶台面（table），单位站在上面；
  · 台面外 3 层冠部阶梯（crown steps），每层 8 个平面（4 长边 + 4 切角面）；
  · 腰围（girdle）是 0.3 m 高的竖直窄带；
  · 腰围下 4 层亭部阶梯（pavilion steps）向内收底到 13 × 7 m；
  · 总厚 2.0 m；所有面都是平面，直接相接，没有缝线/描边/外轮廓壳。
"""

import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE_DIR = os.path.dirname(HERE)
CHEMPLANT_DIR = os.path.join(SCENE_DIR, "chemplant")
CLOUDSEA_DIR = os.path.join(SCENE_DIR, "cloudsea")
for path in (HERE, SCENE_DIR, CHEMPLANT_DIR, CLOUDSEA_DIR):
    if path not in sys.path:
        sys.path.insert(0, path)

import bpy  # noqa: E402

import crystal_kit as CK      # noqa: E402
import kit_common as K        # noqa: E402
import style_tokens as ST     # noqa: E402

#: 平台尺寸与厚度（米）。
BOARD_RX, BOARD_RY = 9.0, 6.0
THICKNESS = 2.0

#: 四角沿边切掉的长度（米）。
CORNER_CUT = 1.20

#: 剖面：(rx, ry, z)。台面 → 3 层冠部 → 腰围 → 4 层亭部 → 底。
PROFILE = (
    (8.0, 5.0, 0.00),     # 台面缘（table）
    (8.4, 5.4, -0.22),    # 冠部 1
    (8.7, 5.7, -0.44),    # 冠部 2
    (9.0, 6.0, -0.66),    # 冠部 3 / 腰围顶
    (9.0, 6.0, -0.96),    # 腰围底
    (8.7, 5.7, -1.26),    # 亭部 1
    (8.2, 5.2, -1.56),    # 亭部 2
    (7.5, 4.5, -1.80),    # 亭部 3
    (6.5, 3.5, -2.00),    # 底（keel 平面）
)

#: 单位站位（平台局部坐标；顶面 z=0）。
CREW_SPOTS = ((-3.2, -2.2), (2.6, -3.0), (3.4, 2.2), (-2.4, 3.0))


def oct_ring(rx, ry, z):
    """矩形切四角的八角环，逆时针；角沿边固定切 CORNER_CUT。"""
    c = CORNER_CUT
    return [
        (-rx + c, -ry, z), (rx - c, -ry, z),
        (rx, -ry + c, z), (rx, ry - c, z),
        (rx - c, ry, z), (-rx + c, ry, z),
        (-rx, ry - c, z), (-rx, -ry + c, z),
    ]


def build_slab():
    rings = [oct_ring(rx, ry, z) for rx, ry, z in PROFILE]

    m = K.Mesher()
    body = "Crystal_Diamond"

    # 冠部 3 层 + 腰围 1 条 + 亭部 4 层：每层沿 8 条边各 1 个平面四边形。
    for band in range(len(rings) - 1):
        lo, hi = rings[band], rings[band + 1]
        for i in range(8):
            j = (i + 1) % 8
            m.add([lo[i], hi[i], hi[j], lo[j]], [(0, 1, 2, 3)],
                  mat=body, smooth=False)

    # 顶面：一整块 16 × 10 平顶台面。
    m.add(rings[0], [tuple(range(8))], mat=body, smooth=False)
    # 底面：keel 平面。
    m.add(rings[-1], [tuple(reversed(range(8)))], mat=body, smooth=False)

    obj = m.to_object("GemSlab", recalc_normals=False)
    CK._add_facet_attributes(obj)
    return obj


def main():
    K.reset_scene()
    obj = build_slab()

    fbx_dir = os.path.join("pirate-crew", "Assets", "Art", "Models", "SceneKit")
    os.makedirs(fbx_dir, exist_ok=True)
    fbx = os.path.join(fbx_dir, "GemSlab.fbx")
    ST.export_fbx([obj], fbx, bake_space_transform=True)
    print("FBX", fbx, flush=True)

    spots = {
        "slab": {
            "top": 0.0, "rx": BOARD_RX, "ry": BOARD_RY,
            "table_rx": PROFILE[0][0], "table_ry": PROFILE[0][1],
            "thickness": THICKNESS,
            "corner_cut": CORNER_CUT,
            "crown_steps": 3, "girdle_height": 0.30, "pavilion_steps": 4,
            "profile": [list(p) for p in PROFILE],
        },
        "crew": [{"x": x, "z": z, "top": 0.0} for x, z in CREW_SPOTS],
    }
    spots_path = os.path.join(fbx_dir, "GemSlab.spots.json")
    with open(spots_path, "w", encoding="utf-8") as f:
        json.dump(spots, f, ensure_ascii=False, indent=1)
    print("SPOTS", spots_path, flush=True)
    print("SLAB_OK", flush=True)


if __name__ == "__main__":
    main()
