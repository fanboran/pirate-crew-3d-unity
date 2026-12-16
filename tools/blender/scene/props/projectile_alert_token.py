"""Build a purely fictional pixel-art alert token; no timing or gameplay data."""
import argparse
import math
from pathlib import Path
import sys

import bpy


def soft_diamond(radius, y_scale, z):
    vertices = []
    for i in range(32):
        angle = 2 * math.pi * i / 32
        c, s = math.cos(angle), math.sin(angle)
        x = math.copysign(abs(c) ** 0.62, c) * radius
        y = math.copysign(abs(s) ** 0.62, s) * radius
        vertices.append(((x - y) * 0.70710678, (x + y) * 0.70710678 * y_scale, z))
    return vertices


def loft(name, rings):
    count = len(rings[0])
    vertices = [p for r in rings for p in r]
    faces = [tuple(range(count - 1, -1, -1))]
    for layer in range(len(rings) - 1):
        for i in range(count):
            a = layer * count + i
            b = layer * count + (i + 1) % count
            faces.append((a, b, b + count, a + count))
    faces.append(tuple(range(len(vertices) - count, len(vertices))))
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    data.update()
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    return obj


def stamp(name, points, low, high):
    return loft(name, [[(x, y, z) for x, y in points] for z in (low, high)])


def build(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)

    # 像素风铃是厚实的圆角菱格，不用实物形制；四角剪影即使没有刻印也可辨。
    loft("ArcadeBody", [soft_diamond(radius, .86, z) for radius, z in
         [(0.42, -.205), (0.49, -.154), (0.53, -.074),
          (0.53, .074), (0.49, .154), (0.42, .205)]])
    loft("ArcadeFaceTop", [soft_diamond(.366, .83, .202), soft_diamond(.343, .83, .231)])
    loft("ArcadeFaceBack", [soft_diamond(.343, .83, -.231), soft_diamond(.366, .83, -.202)])

    # 三道短钟刻只传达「待触发」，不显示秒数也不决定游戏时机。
    for side, (slab_low, slab_high) in enumerate(((.203, .229), (-.229, -.203))):
        for k, (x, y, tilt) in enumerate([(-.339, .061, -.39), (-.318, .166, -.75),
                                          (-.235, .255, -1.03)]):
            c, s = math.cos(tilt), math.sin(tilt)
            rect = [(-.057, -.023), (.057, -.023), (.057, .023), (-.057, .023)]
            points = [(x + u*c - v*s, y + u*s + v*c) for u, v in rect]
            stamp(f"ArcadeAmber{side}{k}", points, slab_low, slab_high)

    exclaim = [(-.059, -.024), (.059, -.024), (.093, .207),
               (.061, .243), (-.061, .243), (-.093, .207)]
    dot = [(.077 * math.cos(math.tau * i / 8), -.143 + .069 * math.sin(math.tau * i / 8))
           for i in range(8)]
    for side, (glyph_low, glyph_high) in enumerate(((.227, .264), (-.264, -.227))):
        stamp(f"ArcadeAlertStem{side}", exclaim, glyph_low, glyph_high)
        stamp(f"ArcadeAlertDot{side}", dot, glyph_low, glyph_high)

    assert all(o.type == "MESH" and o.parent is None for o in bpy.context.scene.objects)
    out.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=str(out), object_types={"MESH"}, use_selection=False, bake_anim=False,
        add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP",
        use_mesh_modifiers=True, global_scale=1.0)
    print("DYNAMITE_ALERT_TOKEN", out, "meshes", len(bpy.context.scene.objects))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    build(args.out)
