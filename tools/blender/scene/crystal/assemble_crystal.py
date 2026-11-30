# -*- coding: utf-8 -*-
"""晶体岛总装：云海海水/海床（复用 cloudsea 建模函数）+ 晶体岛 + 参考金/铁锭 → 一个 FBX + 三视图成品图。

用法（仓库根）：
    B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
    "$B" -b --factory-startup -P tools/blender/scene/crystal/assemble_crystal.py
    # 可选：--no-render  --samples 32  --res 1100
"""

import argparse
import json
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE_DIR = os.path.dirname(HERE)
CLOUDSEA_DIR = os.path.join(SCENE_DIR, "cloudsea")
for path in (HERE, SCENE_DIR, CLOUDSEA_DIR):
    if path not in sys.path:
        sys.path.insert(0, path)

import cloudsea_common as H   # noqa: E402
import crystal_kit as CK      # noqa: E402
import kit_common as K        # noqa: E402
import mod_sea as SEA         # noqa: E402
import style_tokens as ST     # noqa: E402


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-render", action="store_true")
    ap.add_argument("--samples", type=int, default=32)
    ap.add_argument("--res", type=int, default=1100)
    args = ap.parse_args(argv)

    H.reset()
    rng = random.Random(CK.SEED)
    objects = []

    # 海床 / 水面：直接复用云海套件的建模函数（对象名 = 云海材质分流契约）。
    # 海床/水面是单面高度场，绕序在建模里已按 +Z 朝上写好，出口禁 recalc（见 mod_sea 头注）。
    bed = K.Mesher()
    SEA._build_bed(bed)
    objects.append(bed.to_object("Cloud_Sea_Bed", recalc_normals=False))

    surface = K.Mesher()
    SEA._build_surface(surface)
    objects.append(surface.to_object("Cloud_Sea_Surface", recalc_normals=False))

    # 晶体岛（整块岛体 + 二层台阶 + 岛缘晶柱 + 岛基晶簇）与参考金/铁锭。
    island_objects, spots = CK.build_island(rng)
    objects.extend(island_objects)

    H.stats(objects)
    os.makedirs(H.FBX_DIR, exist_ok=True)
    fbx = os.path.join(H.FBX_DIR, "CrystalIsland.fbx")
    ST.export_fbx(objects, fbx)
    print("FBX %s" % fbx, flush=True)

    # 岛顶平顶的尺寸表（Unity 侧站位/取景的单一来源）：随 FBX 同目录落 JSON。
    spots_path = os.path.join(H.FBX_DIR, "CrystalIsland.spots.json")
    with open(spots_path, "w", encoding="utf-8") as f:
        json.dump(spots, f, ensure_ascii=False, indent=1)
    print("SPOTS %s" % spots_path, flush=True)

    if not args.no_render:
        H.SHOT_DIR = os.path.join(H.ROOT, "docs", "images", "crystal-island")
        H.preview(objects, "crystal-island", views=("front34", "side", "top"),
                  res=(args.res, int(args.res * 0.62)), samples=args.samples)
    print("ASSEMBLE_OK", flush=True)


if __name__ == "__main__":
    main()
