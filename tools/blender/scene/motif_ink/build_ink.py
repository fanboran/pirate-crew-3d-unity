# -*- coding: utf-8 -*-
"""build_ink.py —— MotifLab「水墨丹青意境」Blender 无头建模脚本（奇峰皴崖 + 飞檐观云亭 + 迎客松 + 立体体积流云）。

导出：`checkers-brawl/Assets/Art/Models/SceneKit/MotifLab/Motif_InkShanshui.fbx`
预览：`temp/motif-lab-out/ink_blender_check.jpg`

【坐标系约定（bake_space_transform=True）】
    Blender (x, y, z) -> Unity (x, y_up=z, z=y)。
    水平面 y 轴朝向屏幕北/远，z 向上；默认相机在 -Y 看向 +Y（30° 等距俯视）。

【造型要点】
  - 彻底告别五棱柱/圆锥积木山：三座错落主山台均采用不对称裂隙轮廓 + 垂直斧劈皴岩肋 +
    下收悬空倒挂奇峰岩根；西主峰顶立双尖峭峰与斜探云谷的苍劲迎客松。
  - 东中观云台立双层反宇翘角飞檐方亭（真实曲坡瓦垄与上翘翼角 + 朱砂四柱与美人靠栏 +
    独立描边朱砂篆印灵石焦点）。
  - 彻底淘汰横平噪声贴片雾：用《云端漫步》同源的蓬松立体体积流云絮分三层环绕山腰与幽谷。
"""

import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE_DIR = os.path.dirname(HERE)
if SCENE_DIR not in sys.path:
    sys.path.insert(0, SCENE_DIR)

import style_tokens as ST  # noqa: E402

ROOT = os.path.abspath(os.path.join(SCENE_DIR, "..", "..", ".."))
FBX_PATH = os.path.join(
    ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit", "MotifLab", "Motif_InkShanshui.fbx"
)
PREVIEW_PATH = os.path.join(ROOT, "temp", "motif-lab-out", "ink_blender_check.jpg")

TAU = math.pi * 2.0

# 国画青绿水墨 + 宣纸留白 + 一点朱砂 槽位色表（sRGB hex，Blender 内部转 linear）
INK_SLOTS = {
    "Ink_PaperTop":    ("#EDE5D4", 0.90),  # 宣纸暖白平顶台面
    "Ink_CliffLight":  ("#8FA69E", 0.86),  # 浅石青淡墨皴壁（向光面）
    "Ink_CliffMid":    ("#4D6266", 0.88),  # 青黛中墨崖身
    "Ink_CliffDark":   ("#242E34", 0.92),  # 焦墨深壑与悬崖底根
    "Ink_QingLv":      ("#5C8B74", 0.86),  # 丹青石绿点苔肩坡
    "Ink_StonePath":   ("#B8B2A2", 0.84),  # 青石台基与步阶
    "Ink_Vermilion":   ("#C93A28", 0.62),  # 朱砂印红（亭柱/栏杆/印石）
    "Ink_TimberDark":  ("#252427", 0.78),  # 乌木梁枋与黛瓦飞檐
    "Ink_PineBark":    ("#342C2A", 0.90),  # 古松虬枝树干
    "Ink_PineNeedles": ("#2C5145", 0.86),  # 苍松浓墨松针层
    "Ink_PineTip":     ("#4F7D69", 0.84),  # 松梢青翠受光层
    "Ink_CloudLight":  ("#F5EFE2", 0.92),  # 体积流云宣白顶面
    "Ink_CloudShade":  ("#C6CBC6", 0.94),  # 体积流云淡墨青影腹面
}


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hex_to_linear_rgb(hex_str):
    s = hex_str.lstrip("#")
    return tuple(srgb_to_linear(int(s[i:i + 2], 16) / 255.0) for i in (0, 2, 4))


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def get_mat(name):
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    hex_str, rough = INK_SLOTS[name]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*hex_to_linear_rgb(hex_str), 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = 0.0
    return mat


def new_mesh_object(name, bm, mat_names, smooth=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = smooth
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    for mname in mat_names:
        obj.data.materials.append(get_mat(mname))
    return obj


def _karst_profile(th, z_frac, seed, amp=0.28, notches=None):
    """不对称国画斧劈皴轮廓：尖峭岩岬 + 竖向凹涧，杜绝圆饼与正多边形。"""
    tri = abs(((th * 2.5 / math.pi + seed * 0.37) % 2.0) - 1.0) - 0.5
    n = (
        amp * 0.42 * math.sin(th * 2.0 + seed * 1.3)
        + amp * 0.28 * tri
        + amp * 0.18 * math.cos(th * 4.0 - seed * 1.9 + z_frac * 0.9)
        + amp * 0.12 * math.sin(th * 7.0 + seed * 2.5)
    )
    if notches:
        for n_ang, n_w, n_d in notches:
            d = abs((th - n_ang + math.pi) % TAU - math.pi)
            if d < n_w:
                t = 1.0 - d / n_w
                n -= n_d * (t ** 1.35)
    return max(-0.48, n)


def build_shanshui_mesa_bm(
    rx,
    ry,
    top_z,
    cliff_h,
    root_h,
    seed,
    segs=22,
    notches=None,
    root_offset=(0.15, 0.18),
    add_qinglv_shoulder=True,
):
    """构建一座带平整宣纸台顶、石绿肩坡、斧劈皴峭壁与下收悬空奇峰岩根的山台。

    材质索引：
      0 = Ink_PaperTop
      1 = Ink_QingLv
      2 = Ink_CliffLight
      3 = Ink_CliffMid
      4 = Ink_CliffDark
    """
    bm = bmesh.new()

    stations = [
        (0.24, -cliff_h - root_h,        4, 0.36, 1.00),  # 悬空倒挂岩尖
        (0.56, -cliff_h - root_h * 0.42, 4, 0.32, 0.58),  # 下收深墨岩根
        (0.86, -cliff_h,                 3, 0.28, 0.20),  # 中段崖腹
        (0.95, -cliff_h * 0.45,          2, 0.26, 0.08),  # 上段皴壁
        (1.02, -0.18,                    1 if add_qinglv_shoulder else 2, 0.22, 0.02),  # 丹青石绿岩檐
        (0.94,  0.00,                    0, 0.18, 0.00),  # 平整宣纸台缘
    ]

    rings = []
    for s_idx, (rad_scale, dz, _, amp, rshift) in enumerate(stations):
        ox = root_offset[0] * rshift
        oy = root_offset[1] * rshift
        ring = []
        for i in range(segs):
            th = TAU * i / segs
            pert = 1.0 + _karst_profile(th, s_idx * 0.22, seed, amp, notches)
            vx = rx * rad_scale * pert * math.cos(th)
            vy = ry * rad_scale * pert * math.sin(th)

            # 沿海岸线起伏的层理高差，避免水平蛋糕条纹
            z_wave = 0.0
            if s_idx == 4:
                z_wave = -0.10 * max(0.0, math.sin(th * 3.0 + seed * 1.4)) + 0.04 * math.cos(th * 2.0 - seed)
            elif s_idx in (2, 3):
                z_wave = 0.16 * math.sin(th * 2.0 + seed * 0.9) + 0.08 * math.cos(th * 5.0 - seed)
            elif s_idx == 1:
                z_wave = 0.22 * math.cos(th * 3.0 + seed * 1.2)

            ring.append(bm.verts.new((ox + vx, oy + vy, top_z + dz + z_wave)))
        rings.append(ring)

    # 顶面内环与中心（严格平整于 top_z）
    inner_ring = []
    for i in range(segs):
        th = TAU * i / segs
        pert = 1.0 + _karst_profile(th, 1.0, seed, 0.12, notches)
        vx = rx * 0.52 * pert * math.cos(th)
        vy = ry * 0.52 * pert * math.sin(th)
        inner_ring.append(bm.verts.new((vx, vy, top_z)))

    top_center = bm.verts.new((0.0, 0.0, top_z))
    bot_center = bm.verts.new((root_offset[0], root_offset[1], top_z - cliff_h - root_h - 0.18))

    for s_idx in range(len(rings) - 1):
        r0 = rings[s_idx]
        r1 = rings[s_idx + 1]
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            th_mid = TAU * (i + 0.5) / segs
            # 纵向皴劈分色：让岩肋按周向/方位呈竖向墨色起伏，消除水平蛋糕条带
            rib_val = math.sin(th_mid * 3.0 + seed * 1.4) + 0.55 * math.cos(th_mid * 5.0 - seed * 0.9)
            if s_idx == len(rings) - 2:
                if add_qinglv_shoulder and rib_val > -0.15:
                    f.material_index = 1
                elif rib_val < -0.65:
                    f.material_index = 3
                else:
                    f.material_index = 2
            elif s_idx == len(rings) - 3:
                if rib_val > 0.45:
                    f.material_index = 2
                elif rib_val > -0.35:
                    f.material_index = 3
                else:
                    f.material_index = 4
            elif s_idx == 1:
                f.material_index = 3 if rib_val > 0.25 else 4
            else:
                f.material_index = 4

    outer_top = rings[-1]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((outer_top[i], outer_top[j], inner_ring[j], inner_ring[i])).material_index = 0
        bm.faces.new((inner_ring[i], inner_ring[j], top_center)).material_index = 0

    bot_ring = rings[0]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((bot_ring[j], bot_ring[i], bot_center)).material_index = 4

    return bm


def _add_single_crag_column(bm, base_pos, height, wx, wy, lean_xy, yaw_deg, seed, mat_light, mat_mid, mat_dark, mat_moss):
    """单座方棱斧劈峭岩柱：顶部保留偏斜刀削山脊而非对称尖锥。"""
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)

    poly_2d = [
        (-0.58, -0.30),
        ( 0.12, -0.52),
        ( 0.56, -0.14),
        ( 0.40,  0.42),
        (-0.16,  0.50),
        (-0.50,  0.18),
    ]
    n = len(poly_2d)

    # 陡峭岩壁 + 上段骤然折肩 + 偏斜平脊峰顶（非对称笋尖）
    levels = [
        (-0.18, 1.08, (0.00, 0.00)),
        ( 0.34, 0.96, (lean_xy[0] * 0.22, lean_xy[1] * 0.22)),
        ( 0.72, 0.78, (lean_xy[0] * 0.62, lean_xy[1] * 0.62)),
        ( 0.92, 0.50, (lean_xy[0] * 0.88, lean_xy[1] * 0.88)),
        ( 1.00, 0.32, (lean_xy[0],        lean_xy[1])),
    ]

    rings = []
    for l_idx, (h_frac, scale, (lx, ly)) in enumerate(levels):
        ring = []
        for i, (px, py) in enumerate(poly_2d):
            jitter = 1.0 + 0.16 * math.sin(i * 2.3 + seed + l_idx * 0.8)
            sx = px * wx * scale * jitter
            sy_v = py * wy * scale * jitter
            rx_v = sx * cy - sy_v * sy + lx
            ry_v = sx * sy + sy_v * cy + ly
            # 顶部做明显斜劈刀脊（一侧高一侧低），中段带折带起伏
            dz = 0.0
            if l_idx >= len(levels) - 2:
                dz = (px * 0.36 - py * 0.20) * height * 0.34
            elif l_idx == 2:
                dz = 0.08 * height * math.sin(i * 1.9 + seed)
            ring.append(bm.verts.new((base_pos[0] + rx_v, base_pos[1] + ry_v, base_pos[2] + h_frac * height + dz)))
        rings.append(ring)

    top_center = bm.verts.new((
        base_pos[0] + lean_xy[0] + 0.06 * wx,
        base_pos[1] + lean_xy[1],
        base_pos[2] + height * 1.03,
    ))
    bot_center = bm.verts.new((base_pos[0], base_pos[1], base_pos[2] - 0.18 * height))

    for l_idx in range(len(rings) - 1):
        r0 = rings[l_idx]
        r1 = rings[l_idx + 1]
        for i in range(n):
            j = (i + 1) % n
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            # 纵向按迎光/背光面分色，而非水平分层
            if i in (0, 1):
                f.material_index = mat_light if l_idx >= 2 else mat_mid
            elif i in (2, 3):
                f.material_index = mat_mid if l_idx >= 1 else mat_dark
            else:
                f.material_index = mat_dark
            if l_idx == len(rings) - 2 and i in (1, 2):
                f.material_index = mat_moss

    top_r = rings[-1]
    bot_r = rings[0]
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top_r[i], top_r[j], top_center)).material_index = mat_moss if i % 2 == 0 else mat_light
        bm.faces.new((bot_r[j], bot_r[i], bot_center)).material_index = mat_dark


def add_axe_cut_spire(bm, base_pos, height, wx, wy, lean_xy, yaw_deg, seed, mat_light=2, mat_mid=3, mat_dark=4, mat_moss=1):
    """国画叠嶂斧劈奇峰：主峰配一高一低两座错落伴生肩崖，彻底告别单调铅笔圆锥。"""
    _add_single_crag_column(bm, base_pos, height, wx, wy, lean_xy, yaw_deg, seed, mat_light, mat_mid, mat_dark, mat_moss)

    # 伴生副肩峰（紧贴主峰侧翼，呈「山」字叠嶂轮廓）
    yaw = math.radians(yaw_deg)
    ox = math.cos(yaw) * wx * 0.44
    oy = math.sin(yaw) * wy * 0.44
    _add_single_crag_column(
        bm,
        (base_pos[0] + ox, base_pos[1] + oy, base_pos[2] - 0.08),
        height * 0.64, wx * 0.68, wy * 0.64,
        (lean_xy[0] * 0.5, lean_xy[1] * 0.5), yaw_deg + 28.0, seed + 1.7,
        mat_light, mat_mid, mat_dark, mat_moss,
    )


def add_hanging_root_rib(bm, pos, length, wx, wy, yaw_deg, mat_idx, seed):
    """山台底部悬空倒挂的竖向皴劈岩根。"""
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)
    poly = [(-0.5, -0.35), (0.45, -0.45), (0.55, 0.25), (0.05, 0.55), (-0.48, 0.25)]
    n = len(poly)
    levels = [(0.0, 1.05), (-0.45, 0.72), (-0.85, 0.30)]
    rings = []
    for li, (hf, sc) in enumerate(levels):
        r = []
        for i, (px, py) in enumerate(poly):
            jit = 1.0 + 0.12 * math.sin(i * 1.9 + seed + li)
            sx = px * wx * sc * jit
            sy_v = py * wy * sc * jit
            rx_v = sx * cy - sy_v * sy
            ry_v = sx * sy + sy_v * cy
            r.append(bm.verts.new((pos[0] + rx_v, pos[1] + ry_v, pos[2] + hf * length)))
        rings.append(r)
    tip = bm.verts.new((pos[0], pos[1], pos[2] - length))
    cap = bm.verts.new((pos[0], pos[1], pos[2] + 0.05))
    for li in range(len(rings) - 1):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((rings[li + 1][i], rings[li + 1][j], rings[li][j], rings[li][i])).material_index = mat_idx
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((rings[0][i], rings[0][j], cap)).material_index = mat_idx
        bm.faces.new((rings[-1][j], rings[-1][i], tip)).material_index = mat_idx


def add_scholar_rock(bm, center, radii, seed, mat_idx, subdiv=2):
    """玲珑太湖石/景石点缀。"""
    ret = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    verts = ret["verts"]
    cx, cy, cz = center
    rx, ry, rz = radii
    for v in verts:
        p = v.co
        n = (
            0.22 * math.sin(p.x * 3.4 + seed)
            + 0.16 * math.cos(p.y * 2.9 - seed * 1.3)
            + 0.14 * math.sin(p.z * 3.8 + seed * 0.7)
        )
        s = 1.0 + n
        pz = p.z * rz * s
        if pz < -rz * 0.42:
            pz = -rz * 0.42 + (pz + rz * 0.42) * 0.25
        v.co = Vector((cx + p.x * rx * s, cy + p.y * ry * s, cz + pz))
    for v in verts:
        for f in v.link_faces:
            f.material_index = mat_idx


def add_curved_branch(bm, points, radii, segs, mat_idx):
    """沿 3D 骨架折线生成苍劲弯曲的树干/树枝。"""
    rings = []
    for k, pt in enumerate(points):
        p = Vector(pt)
        if k == 0:
            tangent = (Vector(points[1]) - p).normalized()
        elif k == len(points) - 1:
            tangent = (p - Vector(points[k - 1])).normalized()
        else:
            tangent = (Vector(points[k + 1]) - Vector(points[k - 1])).normalized()

        ref = Vector((0.0, 0.0, 1.0)) if abs(tangent.z) < 0.85 else Vector((1.0, 0.0, 0.0))
        u = tangent.cross(ref).normalized()
        v = tangent.cross(u).normalized()
        rad = radii[k]
        ring = []
        for i in range(segs):
            th = TAU * i / segs
            offset = (u * math.cos(th) + v * math.sin(th)) * rad
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((r0[i], r0[j], r1[j], r1[i])).material_index = mat_idx

    # 封端
    start_c = bm.verts.new(Vector(points[0]))
    end_c = bm.verts.new(Vector(points[-1]))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((rings[0][j], rings[0][i], start_c)).material_index = mat_idx
        bm.faces.new((rings[-1][i], rings[-1][j], end_c)).material_index = mat_idx


def add_pine_canopy_pad(bm, center, rx, ry, rz, seed, mat_dark, mat_tip):
    """国画苍松松针云簇：由 3 团大小错落的扁圆松簇叠加，富有蓬松层次。"""
    cx, cy, cz = center
    sub_blobs = [
        ((0.0, 0.0, 0.04 * rz), 0.78, 0.76, 1.05, seed),
        (( 0.42 * rx, -0.18 * ry, -0.10 * rz), 0.56, 0.54, 0.82, seed + 1.3),
        ((-0.38 * rx,  0.22 * ry, -0.06 * rz), 0.58, 0.52, 0.86, seed + 2.7),
    ]
    for (ox, oy, oz), sx, sy, sz, sd in sub_blobs:
        ret = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
        verts = ret["verts"]
        bcx, bcy, bcz = cx + ox, cy + oy, cz + oz
        brx, bry, brz = rx * sx, ry * sy, rz * sz
        for v in verts:
            p = v.co
            wob = 1.0 + 0.16 * math.sin(p.x * 3.8 + sd) + 0.12 * math.cos(p.y * 3.4 - sd * 1.4)
            lz = p.z * brz * wob
            if lz < -brz * 0.26:
                lz = -brz * 0.26 + (lz + brz * 0.26) * 0.24
            v.co = Vector((bcx + p.x * brx * wob, bcy + p.y * bry * wob, bcz + lz))
        for v in verts:
            for f in v.link_faces:
                fc = f.calc_center_median()
                f.material_index = mat_tip if fc.z > bcz + brz * 0.08 else mat_dark


def create_pine_tree(name, location, scale=1.0, yaw_deg=0.0, lean_dir=(1.0, -0.4)):
    """悬崖迎客松：弯曲遒劲主干 + 分叉斜枝 + 多层错落松针云片。"""
    bm = bmesh.new()
    dx, dy = lean_dir
    s = scale

    # 主干：先斜出崖面，再优雅昂起
    trunk_pts = [
        (0.0,          0.0,          -0.20 * s),
        (0.28 * dx * s, 0.28 * dy * s, 0.42 * s),
        (0.85 * dx * s, 0.85 * dy * s, 0.92 * s),
        (1.42 * dx * s, 1.42 * dy * s, 1.38 * s),
        (1.92 * dx * s, 1.92 * dy * s, 1.66 * s),
    ]
    trunk_rad = [0.16 * s, 0.13 * s, 0.10 * s, 0.075 * s, 0.045 * s]
    add_curved_branch(bm, trunk_pts, trunk_rad, segs=7, mat_idx=0)

    # 上扬侧枝
    b1_pts = [
        trunk_pts[2],
        (0.60 * dx * s - 0.35 * s, 0.60 * dy * s + 0.38 * s, 1.48 * s),
        (0.45 * dx * s - 0.58 * s, 0.45 * dy * s + 0.62 * s, 1.96 * s),
    ]
    add_curved_branch(bm, b1_pts, [0.085 * s, 0.06 * s, 0.038 * s], segs=6, mat_idx=0)

    # 低探迎客枝
    b2_pts = [
        trunk_pts[1],
        (0.85 * dx * s + 0.28 * s, 0.85 * dy * s - 0.34 * s, 0.70 * s),
        (1.38 * dx * s + 0.45 * s, 1.38 * dy * s - 0.58 * s, 0.88 * s),
    ]
    add_curved_branch(bm, b2_pts, [0.075 * s, 0.052 * s, 0.032 * s], segs=6, mat_idx=0)

    # 多层松针云片
    pads = [
        ((trunk_pts[-1][0] + 0.18 * dx * s, trunk_pts[-1][1] + 0.18 * dy * s, trunk_pts[-1][2] + 0.14 * s), 0.78 * s, 0.62 * s, 0.24 * s, 1.1),
        ((trunk_pts[3][0] - 0.15 * s, trunk_pts[3][1] + 0.20 * s, trunk_pts[3][2] + 0.24 * s), 0.68 * s, 0.56 * s, 0.22 * s, 2.3),
        ((b1_pts[-1][0], b1_pts[-1][1], b1_pts[-1][2] + 0.12 * s), 0.84 * s, 0.68 * s, 0.26 * s, 3.7),
        ((b1_pts[1][0] + 0.20 * s, b1_pts[1][1] - 0.10 * s, b1_pts[1][2] + 0.16 * s), 0.58 * s, 0.48 * s, 0.20 * s, 4.9),
        ((b2_pts[-1][0] + 0.12 * dx * s, b2_pts[-1][1] + 0.12 * dy * s, b2_pts[-1][2] + 0.12 * s), 0.72 * s, 0.54 * s, 0.22 * s, 6.2),
    ]
    for c, rx, ry, rz, sd in pads:
        add_pine_canopy_pad(bm, c, rx, ry, rz, sd, mat_dark=1, mat_tip=2)

    obj = new_mesh_object(name, bm, ["Ink_PineBark", "Ink_PineNeedles", "Ink_PineTip"], smooth=False)
    obj.location = location
    obj.rotation_euler = (0.0, 0.0, math.radians(yaw_deg))
    return obj


def add_curved_eave_roof(bm, z_base, half_w_bot, half_w_top, height, corner_lift, mat_roof, mat_ridge):
    """真正的中国古建反宇曲线攒尖/重檐飞檐：屋坡内凹、四角上翘、带垂脊立体感。"""
    u_steps = 8   # 每条边细分段数
    v_steps = 5   # 檐口到屋脊分层数

    # 生成四面曲坡网格：按 (face_idx, v, u)
    # 先用统一周向环来建无缝封闭四角曲顶
    ring_pts_count = u_steps * 4
    rings = []
    for iv in range(v_steps + 1):
        vf = iv / v_steps  # 0 = 檐口, 1 = 顶口
        # 经典凹曲线：中段下沉（sag），越靠檐口越舒展
        hw = half_w_bot * (1.0 - vf) + half_w_top * vf
        # 屋坡凹度：在 vf=0.45 处略下凹
        z_curve = z_base + height * (vf ** 1.38)

        ring = []
        for side in range(4):
            for iu in range(u_steps):
                uf = iu / u_steps  # [0, 1)
                # 沿正方形四边插值，t_edge ∈ [-1, 1]
                t = uf * 2.0 - 1.0
                if side == 0:
                    x, y = t * hw, -hw
                elif side == 1:
                    x, y = hw, t * hw
                elif side == 2:
                    x, y = -t * hw, hw
                else:
                    x, y = -hw, -t * hw

                # 翼角起翘：越接近四角 (|t|→1) 且越接近檐口 (vf→0)，向上翘起并略微外探
                corner_t = max(0.0, abs(t) - 0.35) / 0.65
                eave_w = (1.0 - vf) ** 1.5
                lift = corner_lift * (corner_t ** 2.1) * eave_w
                flare = 1.0 + 0.14 * (corner_t ** 2.0) * eave_w

                # 瓦垄轻微凹凸（仅外表面细节）
                tile_wave = 0.015 * math.sin(uf * math.pi * 6.0) * (1.0 - vf * 0.7)

                ring.append(bm.verts.new((x * flare, y * flare, z_curve + lift + tile_wave)))
        rings.append(ring)

    # 外坡面
    for iv in range(v_steps):
        r0 = rings[iv]
        r1 = rings[iv + 1]
        for k in range(ring_pts_count):
            kn = (k + 1) % ring_pts_count
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            # 四条垂脊附近用深色脊瓦材质
            is_ridge = (k % u_steps == 0) or (kn % u_steps == 0)
            f.material_index = mat_ridge if is_ridge else mat_roof

    # 檐底厚度封口（避免从下看穿帮）
    under_ring = []
    for v in rings[0]:
        under_ring.append(bm.verts.new((v.co.x * 0.90, v.co.y * 0.90, v.co.z - 0.08)))
    for k in range(ring_pts_count):
        kn = (k + 1) % ring_pts_count
        bm.faces.new((under_ring[k], under_ring[kn], rings[0][kn], rings[0][k])).material_index = mat_ridge

    # 顶封口（若 half_w_top 很小则汇聚于顶心）
    if half_w_top <= 0.08:
        apex = bm.verts.new((0.0, 0.0, z_base + height + 0.06))
        for k in range(ring_pts_count):
            kn = (k + 1) % ring_pts_count
            bm.faces.new((rings[-1][k], rings[-1][kn], apex)).material_index = mat_ridge
    else:
        top_c = bm.verts.new((0.0, 0.0, z_base + height))
        for k in range(ring_pts_count):
            kn = (k + 1) % ring_pts_count
            bm.faces.new((rings[-1][k], rings[-1][kn], top_c)).material_index = mat_ridge

    bot_c = bm.verts.new((0.0, 0.0, z_base - 0.06))
    for k in range(ring_pts_count):
        kn = (k + 1) % ring_pts_count
        bm.faces.new((under_ring[kn], under_ring[k], bot_c)).material_index = mat_ridge


def add_box(bm, center, size, mat_idx, yaw_deg=0.0):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    mat_scale = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    mat_rot = Matrix.Rotation(math.radians(yaw_deg), 4, "Z")
    mat_tr = Matrix.Translation(center)
    xform = mat_tr @ mat_rot @ mat_scale
    bmesh.ops.transform(bm, matrix=xform, verts=verts)
    for v in verts:
        for f in v.link_faces:
            f.material_index = mat_idx


def add_cylinder(bm, center, radius, height, segs, mat_idx):
    ret = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs,
        radius1=radius, radius2=radius * 0.94, depth=height
    )
    verts = ret["verts"]
    bmesh.ops.transform(bm, matrix=Matrix.Translation(center), verts=verts)
    for v in verts:
        for f in v.link_faces:
            f.material_index = mat_idx


def create_scholar_pavilion(location):
    """东中观云台：双层翘角飞檐朱砂观云亭 + 独立朱砂篆印灵石（OutlineSeparate）。"""
    # 材质索引：0=Ink_StonePath, 1=Ink_Vermilion, 2=Ink_TimberDark, 3=Ink_CliffDark
    bm = bmesh.new()

    # 1. 两级青石须弥台基 + 西南踏步
    add_box(bm, (0.0, 0.0, 0.08), (2.05, 2.05, 0.16), mat_idx=0)
    add_box(bm, (0.0, 0.0, 0.21), (1.76, 1.76, 0.10), mat_idx=0)
    # 踏步（朝西南 -X, -Y 方向引向云谷）
    add_box(bm, (0.0, -1.10, 0.05), (0.76, 0.28, 0.10), mat_idx=0)
    add_box(bm, (0.0, -0.96, 0.12), (0.68, 0.18, 0.10), mat_idx=0)

    # 2. 四根朱砂圆亭柱 + 石柱础
    col_r = 0.68
    col_h = 1.24
    col_base_z = 0.26
    for sx in (-1, 1):
        for sy in (-1, 1):
            cx, cy = sx * col_r, sy * col_r
            add_cylinder(bm, (cx, cy, col_base_z + 0.04), 0.11, 0.08, 8, mat_idx=0)
            add_cylinder(bm, (cx, cy, col_base_z + col_h * 0.5), 0.075, col_h, 10, mat_idx=1)

    # 3. 顶部额枋与三面低矮美人靠朱砂栏杆（南侧留入口不封死）
    beam_z = col_base_z + col_h - 0.06
    add_box(bm, (0.0, -col_r, beam_z), (col_r * 2.08, 0.11, 0.13), mat_idx=2)
    add_box(bm, (0.0,  col_r, beam_z), (col_r * 2.08, 0.11, 0.13), mat_idx=2)
    add_box(bm, (-col_r, 0.0, beam_z), (0.11, col_r * 2.08, 0.13), mat_idx=2)
    add_box(bm, ( col_r, 0.0, beam_z), (0.11, col_r * 2.08, 0.13), mat_idx=2)

    rail_z = col_base_z + 0.30
    add_box(bm, (0.0,  col_r, rail_z), (col_r * 1.90, 0.08, 0.07), mat_idx=1)
    add_box(bm, (-col_r, 0.0, rail_z), (0.08, col_r * 1.90, 0.07), mat_idx=1)
    add_box(bm, ( col_r, 0.0, rail_z), (0.08, col_r * 1.90, 0.07), mat_idx=1)

    # 4. 下层大飞檐（反宇曲坡 + 四角优雅起翘）
    eave1_z = col_base_z + col_h + 0.02
    add_curved_eave_roof(
        bm, z_base=eave1_z, half_w_bot=1.32, half_w_top=0.66,
        height=0.52, corner_lift=0.28, mat_roof=2, mat_ridge=3
    )

    # 5. 重檐短腰脖（朱砂小额枋夹层）
    neck_z = eave1_z + 0.56
    add_box(bm, (0.0, 0.0, neck_z), (1.12, 1.12, 0.18), mat_idx=1)

    # 6. 上层攒尖飞檐 + 宝珠刹尖
    eave2_z = neck_z + 0.08
    add_curved_eave_roof(
        bm, z_base=eave2_z, half_w_bot=0.92, half_w_top=0.06,
        height=0.62, corner_lift=0.24, mat_roof=2, mat_ridge=3
    )
    # 宝顶葫芦刹
    add_cylinder(bm, (0.0, 0.0, eave2_z + 0.72), 0.08, 0.16, 8, mat_idx=1)
    ret_ball = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.09)
    bmesh.ops.transform(bm, matrix=Matrix.Translation((0.0, 0.0, eave2_z + 0.86)), verts=ret_ball["verts"])
    for v in ret_ball["verts"]:
        for f in v.link_faces:
            f.material_index = 1

    pav = new_mesh_object(
        "Ink_ScholarPavilion", bm,
        ["Ink_StonePath", "Ink_Vermilion", "Ink_TimberDark", "Ink_CliffDark"],
        smooth=False,
    )
    pav.location = location
    pav.rotation_euler = (0.0, 0.0, math.radians(-16.0))

    # 7. 亭前/亭心独立朱砂篆印灵石（OutlineSeparate 焦点物件，运行时悬浮微旋）
    bm_seal = bmesh.new()
    add_box(bm_seal, (0.0, 0.0, 0.0), (0.30, 0.30, 0.42), mat_idx=0)
    add_box(bm_seal, (0.0, 0.0, 0.25), (0.18, 0.18, 0.14), mat_idx=0)
    seal = new_mesh_object("Ink_SealFocal", bm_seal, ["Ink_Vermilion"], smooth=False)
    seal.location = (location[0], location[1], location[2] + 0.92)
    return [pav, seal]


def create_west_main_peak():
    """西后主峰台（z = 2.35m）+ 双尖斧劈孤峰（最高 5.45m）+ 悬空倒挂岩根 + 崖边迎客松。"""
    mats = ["Ink_PaperTop", "Ink_QingLv", "Ink_CliffLight", "Ink_CliffMid", "Ink_CliffDark"]
    bm = build_shanshui_mesa_bm(
        rx=2.55, ry=2.15, top_z=2.35, cliff_h=2.55, root_h=2.10,
        seed=3.1, segs=24,
        notches=[(0.35, 0.45, 0.24), (-1.45, 0.50, 0.26), (2.45, 0.42, 0.20)],
        root_offset=(-0.22, 0.25),
        add_qinglv_shoulder=True,
    )

    # 后侧双尖孤峭主峰（高耸镇北，留出顶部宣纸留白呼吸感）
    add_axe_cut_spire(
        bm, base_pos=(-0.82, 1.02, 2.28), height=2.48, wx=1.68, wy=1.36,
        lean_xy=(-0.22, 0.18), yaw_deg=24.0, seed=4.2
    )
    add_axe_cut_spire(
        bm, base_pos=(0.45, 1.28, 2.25), height=1.85, wx=1.26, wy=1.04,
        lean_xy=(0.16, 0.22), yaw_deg=-32.0, seed=5.7
    )
    # 西侧伴生斜削岩翼
    add_axe_cut_spire(
        bm, base_pos=(-1.85, 0.12, 1.95), height=1.75, wx=1.12, wy=0.95,
        lean_xy=(-0.30, -0.08), yaw_deg=55.0, seed=6.4
    )

    # 底部悬空倒挂皴劈岩根群
    add_hanging_root_rib(bm, (-0.85, -0.65, -0.25), 2.15, 0.95, 0.80, 18.0, mat_idx=4, seed=7.1)
    add_hanging_root_rib(bm, ( 0.95,  0.35, -0.35), 1.85, 0.88, 0.72, -42.0, mat_idx=3, seed=8.3)
    add_hanging_root_rib(bm, (-0.15,  0.85, -0.55), 2.35, 1.05, 0.86, 62.0, mat_idx=4, seed=9.0)

    # 台缘太湖石景石
    add_scholar_rock(bm, (-1.42, -0.82, 2.48), (0.48, 0.36, 0.42), 11.2, mat_idx=3)

    peak = new_mesh_object("Ink_PeakWest", bm, mats, smooth=False)
    peak.location = (-3.45, 2.25, 0.0)

    # 崖东探出的悬崖迎客松
    pine = create_pine_tree(
        "Ink_CliffPine_West",
        location=(-1.42, 1.85, 2.32),
        scale=1.18,
        yaw_deg=8.0,
        lean_dir=(0.95, -0.38),
    )
    return [peak, pine]


def create_east_pavilion_peak():
    """东中观云台（z = 1.35m）+ 东侧护崖峭石 + 双层翘角观云亭 + 伴生小松。"""
    mats = ["Ink_PaperTop", "Ink_QingLv", "Ink_CliffLight", "Ink_CliffMid", "Ink_CliffDark"]
    bm = build_shanshui_mesa_bm(
        rx=2.55, ry=2.25, top_z=1.35, cliff_h=1.95, root_h=1.80,
        seed=13.5, segs=24,
        notches=[(-2.55, 0.48, 0.22), (0.85, 0.44, 0.24)],
        root_offset=(0.24, -0.15),
        add_qinglv_shoulder=True,
    )

    # 亭后东北方护崖峭石（烘托观云亭剪影，绝不遮挡正面视线）
    add_axe_cut_spire(
        bm, base_pos=(1.55, 1.18, 1.25), height=2.10, wx=1.28, wy=1.08,
        lean_xy=(0.22, 0.18), yaw_deg=-18.0, seed=14.6
    )
    add_hanging_root_rib(bm, (0.75, -0.85, -0.55), 1.75, 0.90, 0.78, 35.0, mat_idx=4, seed=15.2)
    add_hanging_root_rib(bm, (-0.95, 0.45, -0.45), 1.55, 0.82, 0.68, -28.0, mat_idx=3, seed=16.1)

    peak = new_mesh_object("Ink_PeakEast", bm, mats, smooth=False)
    peak.location = (3.15, 0.35, 0.0)

    pav_objs = create_scholar_pavilion((3.05, 0.55, 1.35))

    # 观云台东侧小墨松
    pine = create_pine_tree(
        "Ink_CliffPine_East",
        location=(4.85, -0.45, 1.32),
        scale=0.82,
        yaw_deg=142.0,
        lean_dir=(0.88, -0.45),
    )
    return [peak, *pav_objs, pine]


def create_front_low_terrace():
    """前中低崖石台（z = 0.25m）：保持前景开阔低矮，点缀太湖立石与小松。"""
    mats = ["Ink_PaperTop", "Ink_QingLv", "Ink_CliffLight", "Ink_CliffMid", "Ink_CliffDark"]
    bm = build_shanshui_mesa_bm(
        rx=2.30, ry=1.85, top_z=0.25, cliff_h=1.45, root_h=1.40,
        seed=21.4, segs=22,
        notches=[(1.25, 0.46, 0.22), (-0.75, 0.42, 0.20)],
        root_offset=(-0.10, -0.18),
        add_qinglv_shoulder=True,
    )

    # 台西侧玲珑孤石（高度克制在 1.35m，不挡后山）
    add_axe_cut_spire(
        bm, base_pos=(-1.48, -0.25, 0.18), height=1.22, wx=0.88, wy=0.72,
        lean_xy=(-0.16, -0.10), yaw_deg=42.0, seed=22.7
    )
    add_scholar_rock(bm, (1.28, -0.78, 0.32), (0.44, 0.34, 0.32), 23.9, mat_idx=2)
    add_hanging_root_rib(bm, (-0.35, -0.45, -1.15), 1.35, 0.82, 0.72, -14.0, mat_idx=4, seed=24.3)

    terrace = new_mesh_object("Ink_PeakFront", bm, mats, smooth=False)
    terrace.location = (-0.45, -2.95, 0.0)
    return terrace


def create_floating_step_and_far_peaks():
    """云谷间错落悬空的踏石浮峰与远景伴生孤峰（清晰分离、运行时微沉浮）。"""
    mats = ["Ink_PaperTop", "Ink_QingLv", "Ink_CliffLight", "Ink_CliffMid", "Ink_CliffDark"]
    objs = []

    # 1. 南中踏石浮峰（衔接前低台与东观云台）
    bm_s1 = build_shanshui_mesa_bm(
        rx=0.88, ry=0.74, top_z=0.82, cliff_h=0.68, root_h=0.92,
        seed=31.2, segs=14, root_offset=(0.08, -0.10), add_qinglv_shoulder=True
    )
    s1 = new_mesh_object("Ink_StepPeak_South", bm_s1, mats, smooth=False)
    s1.location = (1.15, -1.65, 0.0)
    objs.append(s1)

    # 2. 北中踏石浮峰（衔接东观云台与西高主峰）
    bm_s2 = build_shanshui_mesa_bm(
        rx=0.92, ry=0.76, top_z=1.82, cliff_h=0.76, root_h=1.05,
        seed=33.8, segs=14, root_offset=(-0.10, 0.12), add_qinglv_shoulder=True
    )
    s2 = new_mesh_object("Ink_StepPeak_North", bm_s2, mats, smooth=False)
    s2.location = (-0.42, 2.38, 0.0)
    objs.append(s2)

    # 3. 远景孤峭浮峰群（左右两侧烘托千山意境，不侵占构图中心）
    far_specs = [
        ("Ink_FarPeak_NW", (-6.35,  3.25,  0.95), 2.55, 1.32, 1.05, (-0.20, 0.15),  18.0, 41.1),
        ("Ink_FarPeak_NE", ( 5.75,  3.45,  0.45), 2.25, 1.18, 0.96, ( 0.18, 0.14), -26.0, 42.7),
        ("Ink_FarPeak_SW", (-4.85, -2.55, -0.55), 1.55, 0.96, 0.80, (-0.12, -0.10), 52.0, 44.3),
    ]
    for fname, pos, h, wx, wy, lean, yaw, sd in far_specs:
        bm_f = bmesh.new()
        add_axe_cut_spire(bm_f, (0.0, 0.0, 0.0), h, wx, wy, lean, yaw, sd)
        add_hanging_root_rib(bm_f, (0.0, 0.0, -0.15), h * 0.55, wx * 0.72, wy * 0.68, yaw + 15.0, mat_idx=4, seed=sd + 0.5)
        fobj = new_mesh_object(fname, bm_f, mats, smooth=False)
        fobj.location = pos
        objs.append(fobj)

    return objs


def _build_cloud_cluster_obj(name, puff_specs):
    """云海同源立体体积流云团：平缓云腹 + 蓬松翻卷云顶，彻底取代平铺噪声贴片。"""
    bm = bmesh.new()
    for pos, rad, sd in puff_specs:
        ret = bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
        for v in ret["verts"]:
            p = v.co
            wob = 1.0 + 0.09 * math.sin(p.x * 2.6 + sd) + 0.07 * math.cos(p.y * 2.2 - sd)
            lz = p.z * rad[2] * wob
            # 云腹略平压，符合国画云带与《云端漫步》立体云语汇
            if lz < -rad[2] * 0.24:
                lz = -rad[2] * 0.24 + (lz + rad[2] * 0.24) * 0.30
            v.co = Vector((pos[0] + p.x * rad[0] * wob, pos[1] + p.y * rad[1] * wob, pos[2] + lz))
            for f in v.link_faces:
                f.material_index = 1 if p.z < -0.12 else 0

    return new_mesh_object(name, bm, ["Ink_CloudLight", "Ink_CloudShade"], smooth=True)


def create_volumetric_cloud_layers():
    """三层立体体积流云群（低谷云海 / 山腰绕云 / 远山高云），运行时分层舒卷飘移。"""
    # 1. 低谷云带（承托山台底根，y = -1.05m 左右）
    low_puffs = [
        ((-2.25, -0.35, -1.02), (1.35, 0.92, 0.46), 51.1),
        ((-1.25, -0.55, -0.94), (1.55, 1.04, 0.52), 51.8),
        ((-0.15, -0.40, -1.04), (1.28, 0.88, 0.44), 52.4),
        (( 0.85,  0.15, -1.08), (1.18, 0.82, 0.42), 53.1),
        (( 2.45, -2.55, -1.12), (1.42, 0.94, 0.48), 54.2),
        (( 3.45, -2.30, -1.05), (1.24, 0.84, 0.44), 54.9),
        ((-3.65, -1.85, -1.15), (1.26, 0.86, 0.42), 55.6),
        ((-2.75, -2.35, -1.10), (1.10, 0.78, 0.40), 56.3),
    ]
    c_low = _build_cloud_cluster_obj("Ink_CloudLayer_Low", low_puffs)

    # 2. 山腰绕云（穿梭于西主峰、东观云台与北踏石之间，z = 0.25 ~ 0.65m）
    mid_puffs = [
        ((-1.45,  0.85,  0.42), (1.05, 0.72, 0.36), 61.2),
        ((-0.55,  0.72,  0.52), (1.18, 0.80, 0.40), 61.9),
        (( 0.32,  0.95,  0.44), (0.94, 0.66, 0.34), 62.5),
        (( 4.85,  1.85,  0.32), (1.15, 0.78, 0.38), 63.4),
        (( 5.65,  1.55,  0.26), (0.96, 0.66, 0.34), 64.1),
        ((-5.25,  0.55,  0.62), (1.10, 0.74, 0.38), 65.0),
        ((-5.95,  0.95,  0.56), (0.92, 0.64, 0.34), 65.8),
    ]
    c_mid = _build_cloud_cluster_obj("Ink_CloudLayer_Mid", mid_puffs)

    # 3. 远山高云（北侧远景云带，衬托主峰双尖，z = 1.45 ~ 1.85m）
    far_puffs = [
        ((-2.15,  4.45,  1.62), (1.35, 0.84, 0.42), 71.1),
        ((-0.95,  4.65,  1.72), (1.52, 0.92, 0.46), 71.8),
        (( 0.35,  4.35,  1.58), (1.28, 0.80, 0.40), 72.6),
        (( 2.65,  3.85,  1.42), (1.22, 0.76, 0.38), 73.4),
        (( 3.65,  3.65,  1.35), (1.02, 0.66, 0.34), 74.1),
    ]
    c_far = _build_cloud_cluster_obj("Ink_CloudLayer_Far", far_puffs)

    return [c_low, c_mid, c_far]


def render_preview(objs, out_path):
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    scene = bpy.context.scene
    scene.view_settings.view_transform = ST.PREVIEW_VIEW_TRANSFORM
    world, floor_obj = ST.setup_preview_world(scene)
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (*hex_to_linear_rgb("#EDE5D4"), 1.0)
    bg.inputs[1].default_value = 1.35
    bpy.data.objects.remove(floor_obj, do_unlink=True)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 17.5
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam)
    target = Vector((0.0, 0.25, 1.48))
    yaw = math.radians(0.0)
    pitch = math.radians(30.0)
    dist = 28.0
    dir_vec = Vector((
        math.sin(yaw) * math.cos(pitch),
        -math.cos(yaw) * math.cos(pitch),
        math.sin(pitch),
    ))
    cam.location = target + dir_vec * dist
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 960
    scene.render.resolution_y = 540
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.quality = 90
    scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)

    bpy.data.objects.remove(cam, do_unlink=True)


def main():
    reset_scene()
    objs = [
        *create_west_main_peak(),
        *create_east_pavilion_peak(),
        create_front_low_terrace(),
        *create_floating_step_and_far_peaks(),
        *create_volumetric_cloud_layers(),
    ]

    ST.export_fbx(objs, FBX_PATH, bake_space_transform=True)
    ST.print_stats("Motif_InkShanshui", objs, slot_limit=32)
    render_preview(objs, PREVIEW_PATH)
    print("ASSEMBLE_OK:", FBX_PATH)


if __name__ == "__main__":
    main()
