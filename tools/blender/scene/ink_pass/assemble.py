"""从仓库根执行：blender -b --factory-startup -P tools/blender/scene/ink_pass/assemble.py"""

from pathlib import Path
import sys
import bpy

HERE = Path(__file__).resolve().parent


def main():
    sys.path[:0] = [str(HERE), str(HERE.parent), str(HERE.parent / "motif_ink")]
    from style_tokens import export_fbx
    from layout import SHORES, ASSETS, export_level
    from landscape import bluff, range_behind, river
    from architecture import pavilions, bridge
    from spring_mill import spring_mill

    bpy.ops.wm.read_factory_settings(use_empty=True)
    export_level()
    pavilions()
    for bank in SHORES:
        if bank.kind == "rock":
            bluff(bank)
        else:
            bridge(bank)
    range_behind()
    river()
    spring_mill()
    parts = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    print("InkPass meshes", len(parts), "triangles", sum(len(o.data.loop_triangles) for o in parts))
    export_fbx(parts, ASSETS / "Art" / "Models" / "SceneKit" / "InkPass.fbx", bake_space_transform=True)


if __name__ == "__main__":
    main()
