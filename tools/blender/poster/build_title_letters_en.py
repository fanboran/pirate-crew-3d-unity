"""Checkers Brawl 3D 标题字骨（英文版）：正常字体轮廓 → 挤压 + 倒角 → 按字分材质。

产物：
  Assets/Art/Models/SceneKit/PosterTitleLettersEn.fbx  （两行：CHECKERS / BRAWL）
  Assets/Art/Models/SceneKit/PosterTitleLettersEn.json （字格包围盒，米；y 为字高方向）

区域约定（整字级）：
  默认槽 = 云材质；BRAWL 的 B 分机械烤漆材质；BRAWL 的 A 分宝石材质。
  红蓝棋子由 Unity 侧摆在 W 的两条左斜线（或 B 的两个字怀）上，不在字骨里。

用法（仓库根）：
  B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
  "$B" -b --factory-startup -P tools/blender/poster/build_title_letters_en.py
"""

import json
import math
import os

import bmesh
import bpy

FONT_PATH = "C:/Windows/Fonts/ariblk.ttf"
ROOT = r"F:/VSCode/pirate-crew-3d-unity"
FBX_PATH = os.path.join(ROOT, "pirate-crew/Assets/Art/Models/SceneKit/PosterTitleLettersEn.fbx")
JSON_PATH = os.path.join(ROOT, "pirate-crew/Assets/Art/Models/SceneKit/PosterTitleLettersEn.json")

CELL = 0.09
GLYPH_H = 18 * CELL      # 1.62 m
THICK = 3.0 * CELL       # 总厚度（extrude 各半）
BEVEL = 0.30 * CELL
TRACKING = 0.35 * CELL   # 拉丁字距
LINE_GAP = 0.55 * CELL   # 两行间距
LINES = ["CHECKERS", "BRAWL"]
MECH_CHARS = {"B"}       # BRAWL 的 B = 机械烤漆
GEM_CHARS = {"A"}        # BRAWL 的 A = 宝石


def ensure_material(name, color):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Roughness"].default_value = 0.45
    mat.diffuse_color = color
    return mat


def make_glyph(ch, index):
    cu = bpy.data.curves.new("curve_" + ch + str(index), type="FONT")
    cu.body = ch
    cu.font = bpy.data.fonts.load(FONT_PATH)
    cu.size = 10.0
    cu.resolution_u = 6
    cu.extrude = THICK * 0.5
    cu.bevel_depth = BEVEL
    cu.bevel_resolution = 3
    ob = bpy.data.objects.new("Glyph_%02d_%s" % (index, ch), cu)
    bpy.context.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.convert(target="MESH")
    ob = bpy.context.view_layer.objects.active
    # 文字默认躺在 XY 平面（Y 是字高、Z 是厚度）：转 90° 立起来。
    ob.rotation_euler = (1.5707963267948966, 0.0, 0.0)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return ob


def mesh_bounds(ob):
    xs, zs = [], []
    for v in ob.data.vertices:
        p = ob.matrix_world @ v.co
        xs.append(p.x)
        zs.append(p.z)
    return min(xs), min(zs), max(xs), max(zs)


def fit_height(ob, target_h):
    x0, z0, x1, z1 = mesh_bounds(ob)
    s = target_h / max(z1 - z0, 1e-6)
    ob.scale = (s, s, s)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)


def fit_thickness(ob, target_t):
    ys = [(ob.matrix_world @ v.co).y for v in ob.data.vertices]
    t = max(ys) - min(ys)
    ob.scale.y = target_t / max(t, 1e-6)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)


def cut_w_strokes(ob):
    """把 W 的两条左斜线（“\”，第 1、3 笔）从字网格上切掉：用沿笔画方向的薄盒做布尔差，
    槽位留给 Unity 侧的红蓝棋子。笔画端点按字形归一化实测（像素采样）：谷点 x≈0.20/0.75、峰顶 x≈0/0.5。"""
    box = mesh_bounds(ob)
    width = box[2] - box[0]
    height = box[3] - box[1]
    strokes = [
        ((0.00, 1.00), (0.20, 0.00)),
        ((0.50, 1.00), (0.75, 0.00)),
    ]
    for p0, p1 in strokes:
        x0 = box[0] + p0[0] * width
        z0 = box[1] + p0[1] * height
        x1 = box[0] + p1[0] * width
        z1 = box[1] + p1[1] * height
        cx, cz = (x0 + x1) * 0.5, (z0 + z1) * 0.5
        length = math.hypot(x1 - x0, z1 - z0) + 0.12
        angle = math.atan2(z1 - z0, x1 - x0)
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=(cx, 0.0, cz))
        cutter = bpy.context.active_object
        cutter.scale = (length, 0.60, 0.30)
        cutter.rotation_euler = (0.0, -angle, 0.0)
        bpy.context.view_layer.objects.active = cutter
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
        modifier = ob.modifiers.new("cut_stroke", "BOOLEAN")
        modifier.operation = "DIFFERENCE"
        modifier.object = cutter
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        bpy.data.objects.remove(cutter, do_unlink=True)
    print("W_STROKES_CUT", len(ob.data.polygons))


def assign_regions(ob, mats):
    me = ob.data
    me.materials.clear()
    for m in mats:
        me.materials.append(m)
    bm = bmesh.new()
    bm.from_mesh(me)
    box = mesh_bounds(ob)
    char = ob.name.split("_")[-1]
    idx = 0
    if char in GEM_CHARS:
        idx = 1
    elif char in MECH_CHARS:
        idx = 3
    for f in bm.faces:
        f.material_index = idx
    bm.to_mesh(me)
    bm.free()
    return box


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gem = ensure_material("PosterLetterGem", (0.05, 0.15, 0.95, 1.0))
    cloud = ensure_material("PosterLetterCloud", (0.92, 0.94, 0.98, 1.0))
    mech = ensure_material("PosterLetterMech", (0.86, 0.82, 0.70, 1.0))

    glyphs = {}
    keep = []
    index = 0
    # 先建所有字，量宽高，再按行排。
    rows = []
    for line in LINES:
        objs = []
        for ch in line:
            ob = make_glyph(ch, index)
            index += 1
            fit_height(ob, GLYPH_H)
            fit_thickness(ob, THICK)
            if ch == "W":
                cut_w_strokes(ob)
            objs.append(ob)
            keep.append(ob)
        rows.append(objs)

    # 每行的字距排开、行间堆叠；整组以原点居中。
    line_step = GLYPH_H + LINE_GAP
    total_h = line_step * (len(rows) - 1)
    for row_index, objs in enumerate(rows):
        boxes = [mesh_bounds(ob) for ob in objs]
        widths = [b[2] - b[0] for b in boxes]
        total_w = sum(widths) + TRACKING * (len(objs) - 1)
        cursor = -total_w * 0.5
        for ob, box, width in zip(objs, boxes, widths):
            dx = cursor - box[0]
            dz = total_h * 0.5 - row_index * line_step - (box[1] + box[3]) * 0.5
            ob.location = (dx, 0.0, dz)
            bpy.context.view_layer.objects.active = ob
            bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
            glyphs[ob.name] = mesh_bounds(ob)
            cursor += width + TRACKING

    for ob in keep:
        glyphs[ob.name] = assign_regions(ob, [cloud, gem, cloud, mech])

    min_x = min(b[0] for b in glyphs.values())
    max_x = max(b[2] for b in glyphs.values())
    min_y = min(b[1] for b in glyphs.values())
    max_y = max(b[3] for b in glyphs.values())
    payload = {
        "cell": CELL,
        "glyphHeight": GLYPH_H,
        "width": max_x - min_x,
        "height": max_y - min_y,
        "minX": min_x,
        "minY": min_y,
        "maxX": max_x,
        "maxY": max_y,
        "glyphs": [
            {
                "name": name,
                "charName": name.split("_")[-1],
                "minX": glyphs[name][0],
                "minY": glyphs[name][1],
                "maxX": glyphs[name][2],
                "maxY": glyphs[name][3],
            }
            for name in glyphs
        ],
    }
    os.makedirs(os.path.dirname(JSON_PATH), exist_ok=True)
    with open(JSON_PATH, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, indent=2)

    bpy.ops.object.select_all(action="DESELECT")
    for ob in keep:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = keep[0]
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=True,
        axis_forward="-Z",
        axis_up="Y",
        path_mode="AUTO",
        embed_textures=False,
    )
    print("TITLE_LETTERS_EN_OK", json.dumps(payload, ensure_ascii=False))


if __name__ == "__main__":
    main()
