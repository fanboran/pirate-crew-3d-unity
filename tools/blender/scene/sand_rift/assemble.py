"""从仓库根执行 blender -b --factory-startup -P tools/blender/scene/sand_rift/assemble.py"""
import sys
from pathlib import Path

import bpy


def main():
    here = Path(__file__).resolve().parent
    sys.path[:0] = [str(here), str(here.parent)]
    from style_tokens import export_fbx
    from layout import ASSETS, export_level
    from yardang import terraces, range_behind
    from relics import terrace_work
    bpy.ops.wm.read_factory_settings(use_empty=True)
    export_level()
    terraces()
    range_behind()
    terrace_work()
    parts = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    print("SandRift", len(parts), "meshes", sum(len(o.data.loop_triangles) for o in parts), "triangles")
    export_fbx(parts, ASSETS / "Art" / "Models" / "SceneKit" / "SandRift.fbx", bake_space_transform=True)


if __name__ == "__main__":
    main()
