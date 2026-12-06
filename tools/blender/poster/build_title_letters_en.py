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
from mathutils import Vector

FONT_PATH = "C:/Windows/Fonts/ariblk.ttf"
ROOT = r"F:/VSCode/pirate-crew-3d-unity"
FBX_PATH = os.path.join(ROOT, "checkers-brawl/Assets/Art/Models/SceneKit/PosterTitleLettersEn.fbx")
JSON_PATH = os.path.join(ROOT, "checkers-brawl/Assets/Art/Models/SceneKit/PosterTitleLettersEn.json")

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


def silhouette(ob, z, x_min, x_max, step=0.0015):
    """沿 +Y 打射线取字形在高度 z 的横向墨迹区间（对象空间，字面在 XZ 平面）。"""
    spans = []
    x = x_min
    inside = False
    start = 0.0
    while x <= x_max:
        hit = ob.ray_cast(Vector((x, -2.0, z)), Vector((0.0, 1.0, 0.0)), distance=4.0)[0]
        if hit and not inside:
            inside = True
            start = x
        elif not hit and inside:
            inside = False
            spans.append((start, x - step))
        x += step
    if inside:
        spans.append((start, x_max))
    return spans


def fit_line(pa, pb):
    (xa, za), (xb, zb) = pa, pb
    m = (xb - xa) / (zb - za)
    return lambda z: xa + m * (z - za)


def make_prism(name, poly_xz, y0=-0.5, y1=0.5):
    verts = [(x, y0, z) for x, z in poly_xz] + [(x, y1, z) for x, z in poly_xz]
    n = len(poly_xz)
    faces = [tuple(range(n)), tuple(range(n, 2 * n))]
    for i in range(n):
        j = (i + 1) % n
        faces.append((i, j, n + j, n + i))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.validate()
    mesh.update()
    cutter = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(cutter)
    return cutter


def cut_w_strokes(ob):
    """把 W 的两条左斜线（“\\”，第 1、3 笔）整条切掉，槽位留给 Unity 侧的红蓝棋子。

    不能沿笔画中线摆一窄条切刀：Arial Black 的字重使得 W 下半部两笔连成实心楔形，
    窄切刀只能削掉笔画中段，两侧肩膀会从棋子圆头旁露出残条。这里按实测轮廓边界的
    半平面/带状区域切：
      - 切掉“笔画 2 左沿”左侧的一切（= 笔画 1 与左楔形）；
      - 切掉“笔画 2 右沿”与“笔画 4 左沿”之间的带状区（= 笔画 3 与右楔形）。
    结果恰好剩两条直的“/”笔画（2、4），边界即字体的原生笔画边。"""
    x0, z0, x1, z1 = mesh_bounds(ob)
    h = z1 - z0

    def spans(frac):
        return silhouette(ob, z0 + frac * h, x0 - 0.05, x1 + 0.05)

    s30, s50, s70, s96 = spans(0.30), spans(0.50), spans(0.70), spans(0.96)
    if (len(s30), len(s50), len(s70), len(s96)) != (2, 4, 3, 3):
        raise RuntimeError("W 字形区间数异常: %d/%d/%d/%d"
                           % (len(s30), len(s50), len(s70), len(s96)))
    # 笔画 2 的左沿：左反白（V 形空隙）的右边界，在 0.70/0.96 高度都可见。
    line2_l = fit_line((s70[1][0], z0 + 0.70 * h), (s96[1][0], z0 + 0.96 * h))
    # 笔画 2 的右沿：中反白的左边界（0.30 处左楔形右沿、0.50 处笔画 2 右沿）。
    line2_r = fit_line((s30[0][1], z0 + 0.30 * h), (s50[1][1], z0 + 0.50 * h))
    # 笔画 4 的左沿：右反白的右边界。
    line4_l = fit_line((s70[2][0], z0 + 0.70 * h), (s96[2][0], z0 + 0.96 * h))

    z_bot, z_top = z0 - 0.3, z1 + 0.3
    x_far = x0 - 0.6
    cut_left = [(x_far, z_bot), (line2_l(z_bot), z_bot),
                (line2_l(z_top), z_top), (x_far, z_top)]
    cut_mid = [(line2_r(z_bot), z_bot), (line4_l(z_bot), z_bot),
               (line4_l(z_top), z_top), (line2_r(z_top), z_top)]
    for poly in (cut_left, cut_mid):
        cutter = make_prism("cut_w", poly)
        modifier = ob.modifiers.new("cut_w", "BOOLEAN")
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
