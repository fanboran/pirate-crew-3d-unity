# -*- coding: utf-8 -*-
"""祖母绿式阶梯切宝石平台：平顶台面 + 3 层冠部 + 腰围 + 4 层亭部 + 切角。

用法（仓库根）：
    B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
    "$B" -b --factory-startup -P tools/blender/scene/crystal/gem_slab.py

产物：
    checkers-brawl/Assets/Art/Models/SceneKit/GemSlab.fbx          （中央 16 × 10 台面）
    checkers-brawl/Assets/Art/Models/SceneKit/GemSlabSideA.fbx     （侧台 8 × 6 台面）
    checkers-brawl/Assets/Art/Models/SceneKit/GemSlabSideB.fbx     （侧台 6 × 4 台面）
    checkers-brawl/Assets/Art/Models/SceneKit/GemSlab.spots.json

口径（对照现实中的 emerald cut）：
  · 轮廓是矩形切四角（八角形），每角沿边切固定 1.2 m；
  · 台面是一整块平顶（table），单位站在上面；
  · 台面外 3 层冠部阶梯，每层沿 8 条边各一个平面；
  · 腰围是 0.3 m 高竖直窄带；腰围下 4 层亭部阶梯向内收底；
  · 总厚 2.0 m；所有面都是平面，没有缝线/描边/外轮廓壳。

多平台口径：
  · 台面长宽不同，但冠部/腰围/亭部的**每层外扩量固定**（0.4/0.3/0.3 m，
    腰围 0.3 m，亭部逐层内收固定值），所以切工不会被长宽等比拉伸；
  · 只改台面尺寸时，倒棱宽度、层高、总厚都保持同一套。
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

#: 四角沿边切掉的长度（米）；所有平台同一固定值。
CORNER_CUT = 1.20

#: 平台总厚（米）。
THICKNESS = 2.0

#: 台面半宽 / 平台名 / 是否写中央站位。顺序固定，中央必须是第一项。
PLATFORMS = (
    ("GemSlab", 8.0, 5.0, True),       # 16 × 10 台面，中央主平台
    ("GemSlabSideA", 4.0, 3.0, False),  # 8 × 6 台面
    ("GemSlabSideB", 3.0, 2.0, False),  # 6 × 4 台面
)

#: 中央平台单位站位（平台局部坐标；顶面 z=0）。
CREW_SPOTS = ((-3.2, -2.2), (2.6, -3.0), (3.4, 2.2), (-2.4, 3.0))


def profile(table_rx, table_ry):
    """台面 → 3 层冠部 → 腰围 → 4 层亭部 → 底；外扩/内收量固定。"""
    return (
        (table_rx, table_ry, 0.00),
        (table_rx + 0.4, table_ry + 0.4, -0.22),
        (table_rx + 0.7, table_ry + 0.7, -0.44),
        (table_rx + 1.0, table_ry + 1.0, -0.66),
        (table_rx + 1.0, table_ry + 1.0, -0.96),
        (table_rx + 0.7, table_ry + 0.7, -1.26),
        (table_rx + 0.2, table_ry + 0.2, -1.56),
        (table_rx - 0.5, table_ry - 0.5, -1.80),
        (table_rx - 1.5, table_ry - 1.5, -2.00),
    )


def oct_ring(rx, ry, z):
    """矩形切四角的八角环，逆时针；角沿边固定切 CORNER_CUT。"""
    c = CORNER_CUT
    return [
        (-rx + c, -ry, z), (rx - c, -ry, z),
        (rx, -ry + c, z), (rx, ry - c, z),
        (rx - c, ry, z), (-rx + c, ry, z),
        (-rx, ry - c, z), (-rx, -ry + c, z),
    ]


def build_slab(name, table_rx, table_ry):
    rings = [oct_ring(rx, ry, z) for rx, ry, z in profile(table_rx, table_ry)]

    m = K.Mesher()
    body = "Crystal_Diamond"

    # 冠部 3 层 + 腰围 1 条 + 亭部 4 层：每层沿 8 条边各 1 个平面四边形。
    for band in range(len(rings) - 1):
        lo, hi = rings[band], rings[band + 1]
        for i in range(8):
            j = (i + 1) % 8
            m.add([lo[i], hi[i], hi[j], lo[j]], [(0, 1, 2, 3)],
                  mat=body, smooth=False)

    # 顶面：一整块平顶台面。
    m.add(rings[0], [tuple(range(8))], mat=body, smooth=False)
    # 底面：keel 平面。
    m.add(rings[-1], [tuple(reversed(range(8)))], mat=body, smooth=False)

    obj = m.to_object(name, recalc_normals=False)
    CK._add_facet_attributes(obj)
    return obj


def main():
    K.reset_scene()
    fbx_dir = os.path.join("checkers-brawl", "Assets", "Art", "Models", "SceneKit")
    os.makedirs(fbx_dir, exist_ok=True)

    exported = []
    for name, table_rx, table_ry, is_center in PLATFORMS:
        obj = build_slab(name, table_rx, table_ry)
        fbx = os.path.join(fbx_dir, name + ".fbx")
        ST.export_fbx([obj], fbx, bake_space_transform=True)
        print("FBX", fbx, flush=True)
        exported.append({
            "name": name, "tableRx": table_rx, "tableRy": table_ry,
            "boardRx": table_rx + 1.0, "boardRy": table_ry + 1.0,
            "thickness": THICKNESS, "cornerCut": CORNER_CUT,
            "isCenter": is_center,
        })

    center = exported[0]
    spots = {
        "slab": {
            # 兼容旧读取器：中央板在原点、台面局部 y=0。
            "x": 0.0, "z": 0.0, "plateauTop": 0.0,
            "halfX": center["tableRx"], "halfZ": center["tableRy"],
            "top": 0.0, "rx": center["boardRx"], "ry": center["boardRy"],
            "table_rx": center["tableRx"], "table_ry": center["tableRy"],
            "thickness": THICKNESS,
            "corner_cut": CORNER_CUT,
            "crown_steps": 3, "girdle_height": 0.30, "pavilion_steps": 4,
            "profile": [list(p) for p in profile(center["tableRx"], center["tableRy"])],
        },
        "crew": [{"x": x, "z": z, "top": 0.0} for x, z in CREW_SPOTS],
        "platforms": exported,
    }
    spots_path = os.path.join(fbx_dir, "GemSlab.spots.json")
    with open(spots_path, "w", encoding="utf-8") as f:
        json.dump(spots, f, ensure_ascii=False, indent=1)
    print("SPOTS", spots_path, flush=True)
    print("SLAB_OK", flush=True)


if __name__ == "__main__":
    main()
