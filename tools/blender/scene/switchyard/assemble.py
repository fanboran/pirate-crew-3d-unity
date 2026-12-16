"""零号交换机。仓库根：blender -b --factory-startup -P tools/blender/scene/switchyard/assemble.py"""
from pathlib import Path
import sys
import bpy
here = Path(__file__).resolve().parent
sys.path[:0] = [str(here),str(here.parent)]
from style_tokens import export_fbx
from layout import ASSETS, export_level
from panels import make_panels
from relay import signal
from machines import core, storage, flux


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    export_level()
    parts = make_panels()+signal()+core()+storage()+flux()
    objects = [part.build() for part in parts]
    print("SWITCHYARD meshes:",len(objects), "triangles:",sum(len(o.data.loop_triangles) for o in objects))
    export_fbx(objects, ASSETS/'Art'/'Models'/'SceneKit'/'Switchyard.fbx',bake_space_transform=True)


if __name__ == '__main__':
    main()
