"""跳棋乱斗 3D 标题字骨：正常字体轮廓 → 挤压 + 倒角 → 按区域分材质。

产物：
  Assets/Art/Models/SceneKit/PosterTitleLetters.fbx  （跳/棋/乱 三个字，四个材质槽）
  Assets/Art/Models/SceneKit/PosterTitleLetters.json （字格包围盒，米；y 为字高方向）

区域约定（按每个字自身墨迹包围盒归一化，x 右 y 上）：
  默认槽 = 云材质（整组字骨用云材质）。
  棋：x>0.40 的右半（其）分机械烤漆材质。
  乱：x>0.60（乚）分宝石材质。
  斗：正常字形（横竖都是字笔画），两点位置上摆红蓝棋子。

用法（仓库根）：
  B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
  "$B" -b --factory-startup -P tools/blender/poster/build_title_letters.py
"""

import json
import os

import bmesh
import bpy

FONT_PATH = "C:/Windows/Fonts/simhei.ttf"
ROOT = r"F:/VSCode/pirate-crew-3d-unity/temp/poster-ocean"
FBX_PATH = os.path.join(ROOT, "checkers-brawl/Assets/Art/Models/SceneKit/PosterTitleLetters.fbx")
JSON_PATH = os.path.join(ROOT, "checkers-brawl/Assets/Art/Models/SceneKit/PosterTitleLetters.json")

CELL = 0.09
GLYPH_H = 18 * CELL      # 1.62 m
GAP = 1.5 * CELL
THICK = 3.0 * CELL       # 总厚度（extrude 各半）
BEVEL = 0.30 * CELL
CHARS = "跳棋乱斗"

QI_MECH_X = 0.40         # 棋：右侧「其」分机械烤漆材质
LUAN_GEM_X = 0.60        # 乱：右侧「乚」分宝石材质


def ensure_material(name, color):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Roughness"].default_value = 0.45
    mat.diffuse_color = color
    return mat


def make_glyph(ch):
    cu = bpy.data.curves.new("curve_" + ch, type="FONT")
    cu.body = ch
    cu.font = bpy.data.fonts.load(FONT_PATH)
    cu.size = 10.0
    cu.resolution_u = 6
    cu.extrude = THICK * 0.5
    cu.bevel_depth = BEVEL
    cu.bevel_resolution = 3
    ob = bpy.data.objects.new("Glyph_" + ch, cu)
    bpy.context.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.convert(target="MESH")
    ob = bpy.context.view_layer.objects.active
    # 文字默认躺在 XY 平面（Y 是字高、Z 是厚度）：转 90° 立起来，
    # 字高变到 Z、厚度落到 Y，和 Unity 的 Y-up 对齐。
    ob.rotation_euler = (1.5707963267948966, 0.0, 0.0)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return ob


def mesh_bounds(ob):
    """返回 (minX, minZ, maxX, maxZ)：X 横向、Z 字高方向（厚度 Y 不参与）。"""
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
    """extrude/bevel 建在 size=10 的字形空间里，会跟着字高缩放一起被压薄；
    这里在字形定高后按 Y（厚度方向）单独归一到目标厚度。"""
    ys = [(ob.matrix_world @ v.co).y for v in ob.data.vertices]
    t = max(ys) - min(ys)
    ob.scale.y = target_t / max(t, 1e-6)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)


def bisect_x(ob, x):
    """沿 x 处的竖直平面把网格切开：字面/字背的大 n-gon 一分为二，
    区域材质才能落在可见的正面上（按面中心分材质只对切开的碎面有效）。"""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.bisect_plane(
        bm,
        geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
        plane_co=(x, 0.0, 0.0),
        plane_no=(1.0, 0.0, 0.0),
    )
    bm.to_mesh(ob.data)
    bm.free()


def assign_regions(ob, mats):
    me = ob.data
    me.materials.clear()
    for m in mats:
        me.materials.append(m)
    bm = bmesh.new()
    bm.from_mesh(me)
    box = mesh_bounds(ob)
    for f in bm.faces:
        c = f.calc_center_median()
        nx = (c.x - box[0]) / max(box[2] - box[0], 1e-6)
        idx = 0
        if ob.name.startswith("Glyph_乱") and nx > LUAN_GEM_X:
            idx = 1
        elif ob.name.startswith("Glyph_棋") and nx > QI_MECH_X:
            idx = 3
        f.material_index = idx
    bm.to_mesh(me)
    bm.free()
    return box


def remove_dou_dots(ob):
    """斗的两点由棋子充当：按连通岛屿整体删掉两枚点笔画（含正反面与侧壁）。
    点的范围按字形归一化实测：中心 x ≤ 0.55、z ≥ 0.44，且岛屿尺寸不超过字格一半；
    用面中心条件会误删字面/字背的整块 n-gon——字体轮廓的正反面本来就是大面。"""
    box = mesh_bounds(ob)
    width = max(box[2] - box[0], 1e-6)
    height = max(box[3] - box[1], 1e-6)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.faces.ensure_lookup_table()
    seen = set()
    doomed = []
    for face in bm.faces:
        if face.index in seen:
            continue
        stack = [face]
        seen.add(face.index)
        island = []
        while stack:
            current = stack.pop()
            island.append(current)
            for edge in current.edges:
                for neighbor in edge.link_faces:
                    if neighbor.index not in seen:
                        seen.add(neighbor.index)
                        stack.append(neighbor)
        xs = [v.co.x for f in island for v in f.verts]
        zs = [v.co.z for f in island for v in f.verts]
        small = (max(xs) - min(xs)) < 0.45 * width and (max(zs) - min(zs)) < 0.45 * height
        cx = (min(xs) + max(xs)) * 0.5
        cz = (min(zs) + max(zs)) * 0.5
        nx = (cx - box[0]) / width
        nz = (cz - box[1]) / height
        if small and nx <= 0.55 and nz >= 0.44:
            doomed.extend(island)
    if doomed:
        bmesh.ops.delete(bm, geom=doomed, context="FACES")
    bm.to_mesh(ob.data)
    bm.free()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gem = ensure_material("PosterLetterGem", (0.05, 0.15, 0.95, 1.0))
    cloud = ensure_material("PosterLetterCloud", (0.92, 0.94, 0.98, 1.0))
    mech = ensure_material("PosterLetterMech", (0.86, 0.82, 0.70, 1.0))

    glyphs = {}
    objects = []
    for ch in CHARS:
        ob = make_glyph(ch)
        fit_height(ob, GLYPH_H)
        fit_thickness(ob, THICK)
        objects.append((ch, ob))

    keep = list(objects)
    for ch, ob in keep:
        box = mesh_bounds(ob)
        width = box[2] - box[0]
        if ch == "棋":
            bisect_x(ob, box[0] + QI_MECH_X * width)
        elif ch == "乱":
            bisect_x(ob, box[0] + LUAN_GEM_X * width)
        glyphs[ch] = assign_regions(ob, [cloud, gem, cloud, mech])
        if ch == "斗":
            remove_dou_dots(ob)
            glyphs[ch] = mesh_bounds(ob)

    # 等字距排开：每个字墨迹水平居中在自己的槽位里，竖向以 z=0 居中。
    slot = GLYPH_H + GAP
    total = slot * (len(CHARS) - 1)
    for i, ch in enumerate(CHARS):
        x0, z0, x1, z1 = glyphs[ch]
        cx = (x0 + x1) * 0.5
        sx = -total * 0.5 + slot * i
        dx = sx - cx
        dz = -(z0 + z1) * 0.5
        ob = dict(keep)[ch]
        ob.location = (dx, 0.0, dz)
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
        glyphs[ch] = mesh_bounds(ob)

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
                "name": ch,
                "minX": glyphs[ch][0],
                "minY": glyphs[ch][1],
                "maxX": glyphs[ch][2],
                "maxY": glyphs[ch][3],
            }
            for ch in CHARS
        ],
    }
    os.makedirs(os.path.dirname(JSON_PATH), exist_ok=True)
    with open(JSON_PATH, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, indent=2)

    bpy.ops.object.select_all(action="DESELECT")
    for ch, ob in keep:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = keep[0][1]
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=True,
        axis_forward="-Z",
        axis_up="Y",
        path_mode="AUTO",
        embed_textures=False,
    )
    print("TITLE_LETTERS_OK", json.dumps(payload, ensure_ascii=False))


if __name__ == "__main__":
    main()
