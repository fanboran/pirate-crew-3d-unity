# -*- coding: utf-8 -*-
"""build_aurora.py —— MotifLab「极光冰川秘境」Blender 无头建模脚本（断裂冰崖精雕版）。

导出：`checkers-brawl/Assets/Art/Models/SceneKit/MotifLab/Motif_AuroraGlacier.fbx`
预览：`temp/motif-lab-out/aurora_blender_check.jpg`

【造型要点】
  - 消除圆饼与水平分层蛋糕感：平面轮廓引入强烈凹缺裂隙与不对称冰岬角，雪檐沿径向高低起伏
    交错露冰；侧壁叠加垂直解理扶壁与断裂冰肋，底部为不对称斜劈冰川龙骨群。
  - 碎裂分离：三座主断层冰台（西高崖 2.25 m / 中主台 1.15 m / 东低台 0.22 m）之间与旁侧
    浮冰片均保留清晰可见的错落空隙（含东侧刚裂开的半幅孪生碎冰与中空漂浮踏冰），绝不粘连。
  - 谷底霜云絮：沿用《云端漫步》蓬松球团聚簇语法，衬托高崖悬空体量。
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
    ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit", "MotifLab", "Motif_AuroraGlacier.fbx"
)
PREVIEW_PATH = os.path.join(ROOT, "temp", "motif-lab-out", "aurora_blender_check.jpg")

TAU = math.pi * 2.0

AURORA_SLOTS = {
    "Aurora_SnowCrust":   ("#EBF6FF", 0.86),
    "Aurora_GlacierWall": ("#63BEEA", 0.38),
    "Aurora_DeepIce":     ("#1C589C", 0.22),
    "Aurora_PolarSlate":  ("#2B3B55", 0.84),
    "Aurora_CrystalCore": ("#3CF5CA", 0.16),
    "Aurora_FrostCloud":  ("#F2F9FF", 0.86),
    "Aurora_CloudShade":  ("#8CB1DF", 0.88),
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
    hex_str, rough = AURORA_SLOTS[name]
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


def _cleave_profile(th, z_frac, seed, amp=0.32, notches=None):
    """Strong asymmetric glacial coastline with deep jagged crevasse inlets & promontories."""
    # Asymmetric 2-lobe + triangular facet + high-freq angular shatter
    tri = abs(((th * 2.5 / math.pi + seed * 0.41) % 2.0) - 1.0) - 0.5
    n = (
        amp * 0.44 * math.sin(th * 2.0 + seed * 1.1)
        + amp * 0.28 * tri
        + amp * 0.18 * math.cos(th * 4.0 - seed * 1.7 + z_frac * 1.4)
        + amp * 0.10 * math.sin(th * 7.0 + seed * 2.3)
    )
    if notches:
        for n_ang, n_w, n_d in notches:
            d = abs((th - n_ang + math.pi) % TAU - math.pi)
            if d < n_w:
                t = 1.0 - d / n_w
                n -= n_d * (t ** 1.4)
    return max(-0.52, n)


def build_cleaved_glacier_bm(
    rx,
    ry,
    top_z,
    cliff_h,
    keel_h,
    seed,
    segs=20,
    snow_mat_idx=0,
    wall_mat_idx=1,
    deep_mat_idx=2,
    keel_offset=(0.18, 0.22),
    notches=None,
    cleave_planes=None,
):
    """Build an organic asymmetrically fractured glacier shelf with undulated snow-cornice thickness."""
    bm = bmesh.new()

    stations = [
        (0.28, -cliff_h - keel_h,        deep_mat_idx,  0.38, 1.00),
        (0.62, -cliff_h - keel_h * 0.38, deep_mat_idx,  0.34, 0.56),
        (0.90, -cliff_h,                 wall_mat_idx,  0.30, 0.18),
        (0.95, -cliff_h * 0.42,          wall_mat_idx,  0.29, 0.08),
        (1.03, -0.15,                    snow_mat_idx,  0.26, 0.02),
        (0.98,  0.00,                    snow_mat_idx,  0.22, 0.00),
    ]

    rings = []
    for s_idx, (rad_scale, dz, _, amp, kshift) in enumerate(stations):
        ox = keel_offset[0] * kshift
        oy = keel_offset[1] * kshift
        ring = []
        for i in range(segs):
            th = TAU * i / segs
            pert = 1.0 + _cleave_profile(th, s_idx * 0.25, seed, amp, notches)
            vx = rx * rad_scale * pert * math.cos(th)
            vy = ry * rad_scale * pert * math.sin(th)

            if cleave_planes:
                for nx, ny, d_max in cleave_planes:
                    proj = vx * nx + vy * ny
                    limit = d_max * rad_scale
                    if proj > limit:
                        over = proj - limit
                        vx -= nx * over * 0.94
                        vy -= ny * over * 0.94

            # Vary vertical band heights along coastline so cliff layers never look like flat uniform stripes
            z_wave = 0.0
            if s_idx == 4:      # uneven wind-blown snow lip dipping into exposed ice
                z_wave = -0.09 * max(0.0, math.sin(th * 3.0 + seed * 1.6)) + 0.03 * math.cos(th * 2.0 - seed)
            elif s_idx in (2, 3):
                z_wave = 0.14 * math.sin(th * 2.0 + seed * 0.8) + 0.07 * math.cos(th * 5.0 - seed)
            elif s_idx == 1:
                z_wave = 0.20 * math.cos(th * 3.0 + seed * 1.4)

            ring.append(bm.verts.new((ox + vx, oy + vy, top_z + dz + z_wave)))
        rings.append(ring)

    inner_ring = []
    for i in range(segs):
        th = TAU * i / segs
        pert = 1.0 + _cleave_profile(th, 1.0, seed, 0.14, notches)
        vx = rx * 0.55 * pert * math.cos(th)
        vy = ry * 0.55 * pert * math.sin(th)
        if cleave_planes:
            for nx, ny, d_max in cleave_planes:
                proj = vx * nx + vy * ny
                limit = d_max * 0.58
                if proj > limit:
                    over = proj - limit
                    vx -= nx * over * 0.90
                    vy -= ny * over * 0.90
        inner_ring.append(bm.verts.new((vx, vy, top_z + 0.01 * math.sin(th * 2.0 + seed))))

    top_center = bm.verts.new((0.0, 0.0, top_z))
    bot_center = bm.verts.new((keel_offset[0], keel_offset[1], top_z - cliff_h - keel_h - 0.16))

    for s_idx in range(len(rings) - 1):
        r0 = rings[s_idx]
        r1 = rings[s_idx + 1]
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            if s_idx == len(rings) - 2:
                # Some sun-scoured cornice bays expose bare blue glacier edge
                th_mid = TAU * (i + 0.5) / segs
                f.material_index = wall_mat_idx if math.sin(th_mid * 3.0 + seed * 1.6) > 0.65 else snow_mat_idx
            elif s_idx == len(rings) - 3:
                f.material_index = wall_mat_idx
            elif s_idx == 1:
                th_mid = TAU * (i + 0.5) / segs
                f.material_index = deep_mat_idx if math.cos(th_mid * 2.0 + seed) > 0.15 else wall_mat_idx
            else:
                f.material_index = deep_mat_idx

    outer_top = rings[-1]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((outer_top[i], outer_top[j], inner_ring[j], inner_ring[i])).material_index = snow_mat_idx
        bm.faces.new((inner_ring[i], inner_ring[j], top_center)).material_index = snow_mat_idx

    bot_ring = rings[0]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((bot_ring[j], bot_ring[i], bot_center)).material_index = deep_mat_idx

    return bm


def add_tabular_serac_block(
    bm,
    base_pos,
    height,
    wx,
    wy,
    lean_xy,
    yaw_deg,
    tilt_roof_slope,
    wall_mat_idx,
    snow_cap_mat_idx,
    seed,
    has_snow_cap=True,
):
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)

    poly_2d = [
        (-0.56, -0.34),
        ( 0.06, -0.54),
        ( 0.58, -0.22),
        ( 0.48,  0.38),
        (-0.08,  0.52),
        (-0.52,  0.22),
    ]
    n = len(poly_2d)

    levels = [
        (-0.14, 1.08, (0.0, 0.0)),
        ( 0.50, 0.94, (lean_xy[0] * 0.5, lean_xy[1] * 0.5)),
        ( 1.00, 0.78, lean_xy),
    ]

    rings = []
    for lv_idx, (t_h, scale, shift) in enumerate(levels):
        ring = []
        for idx, (px, py) in enumerate(poly_2d):
            jit = 1.0 + 0.14 * math.sin(idx * 2.1 + seed + lv_idx)
            lx = px * wx * scale * jit
            ly = py * wy * scale * jit
            rx = lx * cy - ly * sy + base_pos[0] + shift[0]
            ry = lx * sy + ly * cy + base_pos[1] + shift[1]
            roof_dz = (px * tilt_roof_slope[0] + py * tilt_roof_slope[1]) * (0.35 if lv_idx == 1 else (1.0 if lv_idx == 2 else 0.0))
            rz = base_pos[2] + t_h * height + roof_dz
            ring.append(bm.verts.new((rx, ry, rz)))
        rings.append(ring)

    for s in range(len(rings) - 1):
        r0, r1 = rings[s], rings[s + 1]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((r0[i], r0[j], r1[j], r1[i])).material_index = wall_mat_idx

    top_ring = rings[-1]
    cap_mat = snow_cap_mat_idx if has_snow_cap else wall_mat_idx
    top_center = bm.verts.new((
        base_pos[0] + lean_xy[0],
        base_pos[1] + lean_xy[1],
        base_pos[2] + height + 0.04,
    ))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top_ring[i], top_ring[j], top_center)).material_index = cap_mat

    bot_ring = rings[0]
    bot_center = bm.verts.new((base_pos[0], base_pos[1], base_pos[2] - 0.14 * height))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bot_ring[j], bot_ring[i], bot_center)).material_index = wall_mat_idx


def add_keel_rib(bm, top_pos, depth, wx, wy, yaw_deg, mat_idx, seed):
    add_tabular_serac_block(
        bm,
        base_pos=top_pos,
        height=-depth,
        wx=wx,
        wy=wy,
        lean_xy=(0.18 * math.cos(seed), 0.18 * math.sin(seed)),
        yaw_deg=yaw_deg,
        tilt_roof_slope=(0.22, -0.14),
        wall_mat_idx=mat_idx,
        snow_cap_mat_idx=mat_idx,
        seed=seed,
        has_snow_cap=False,
    )


def add_cleaved_boulder(bm, center, radii, yaw_deg, seed, mat_idx, subdiv=2):
    ret = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    verts = ret["verts"]
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)
    cx, ccy, cz = center
    rx, ry, rz = radii
    for v in verts:
        p = v.co
        n = (
            0.22 * math.sin(p.x * 2.8 + seed)
            + 0.16 * math.cos(p.y * 3.1 - seed * 1.4)
            + 0.10 * math.sin(p.z * 3.9 + seed * 0.6)
        )
        lx = p.x * rx * (1.0 + n)
        ly = p.y * ry * (1.0 + n)
        lz = p.z * rz * (1.0 + n * 0.6)
        if lz > rz * 0.42:
            lz = rz * 0.42 + (lz - rz * 0.42) * 0.25
        if lz < -rz * 0.35:
            lz = -rz * 0.35 + (lz + rz * 0.35) * 0.25
        v.co = Vector((cx + lx * cy - ly * sy, ccy + lx * sy + ly * cy, cz + lz))
    for v in verts:
        for f in v.link_faces:
            f.material_index = mat_idx


def create_main_glacier():
    """Center fractured glacier massif (Z=1.15m) with jagged crescent bays, buttress cliffs & snow steps."""
    bm = build_cleaved_glacier_bm(
        rx=2.55, ry=2.15, top_z=1.15, cliff_h=0.92, keel_h=1.80, seed=2.4, segs=22,
        keel_offset=(0.18, 0.26),
        notches=[(math.radians(245.0), 0.70, 0.36), (math.radians(55.0), 0.55, 0.28)],
        cleave_planes=[(0.82, -0.56, 1.88)],
    )

    # Cleaved side buttress ribs breaking silhouette of cliff wall
    add_tabular_serac_block(
        bm, (-1.92, -0.42, 0.42), height=0.84, wx=0.72, wy=0.62,
        lean_xy=(-0.06, -0.04), yaw_deg=35.0, tilt_roof_slope=(0.18, 0.12),
        wall_mat_idx=1, snow_cap_mat_idx=0, seed=1.9, has_snow_cap=True,
    )
    add_keel_rib(bm, (-0.72, -0.45, 0.20), 1.95, 1.10, 0.85, 22.0, mat_idx=2, seed=1.1)
    add_keel_rib(bm, ( 0.88,  0.38, 0.15), 1.65, 0.92, 0.72, 74.0, mat_idx=2, seed=2.5)

    # Raised upper snow terrace & rear sheared serac ridge
    add_tabular_serac_block(
        bm, (-1.05, 1.18, 1.06), height=0.72, wx=1.42, wy=1.02,
        lean_xy=(-0.08, 0.08), yaw_deg=18.0, tilt_roof_slope=(0.10, -0.04),
        wall_mat_idx=1, snow_cap_mat_idx=0, seed=3.1, has_snow_cap=True,
    )
    add_tabular_serac_block(
        bm, (0.12, 1.44, 1.08), height=0.52, wx=1.12, wy=0.84,
        lean_xy=(0.06, 0.06), yaw_deg=-24.0, tilt_roof_slope=(-0.10, 0.06),
        wall_mat_idx=2, snow_cap_mat_idx=0, seed=4.2, has_snow_cap=True,
    )
    add_cleaved_boulder(bm, (1.26, 0.82, 1.22), (0.74, 0.52, 0.32), -16.0, 5.4, mat_idx=3, subdiv=2)
    add_cleaved_boulder(bm, (-1.52, 0.96, 1.74), (0.48, 0.38, 0.26), 34.0, 6.0, mat_idx=3, subdiv=2)

    obj = new_mesh_object(
        "Aurora_GlacierMain", bm,
        ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce", "Aurora_PolarSlate"],
        smooth=False,
    )
    obj.location = (-0.30, 0.05, 0.0)
    return obj


def create_west_peak():
    """High fractured West massif (Z=2.28m) separated cleanly across a deep glacial chasm."""
    bm = build_cleaved_glacier_bm(
        rx=2.05, ry=1.82, top_z=2.28, cliff_h=1.08, keel_h=2.05, seed=6.1, segs=20,
        keel_offset=(-0.22, 0.25),
        notches=[(math.radians(315.0), 0.68, 0.34), (math.radians(165.0), 0.60, 0.28)],
        cleave_planes=[(0.84, -0.54, 1.62)],
    )

    add_tabular_serac_block(
        bm, (1.42, -0.38, 1.56), height=0.78, wx=0.68, wy=0.56,
        lean_xy=(0.06, -0.04), yaw_deg=-22.0, tilt_roof_slope=(-0.18, 0.12),
        wall_mat_idx=1, snow_cap_mat_idx=0, seed=6.7, has_snow_cap=True,
    )
    add_keel_rib(bm, (-0.35, -0.30, 1.12), 2.15, 1.12, 0.88, -18.0, mat_idx=2, seed=4.4)
    add_keel_rib(bm, ( 0.65,  0.42, 1.05), 1.68, 0.88, 0.72,  48.0, mat_idx=2, seed=5.9)

    add_tabular_serac_block(
        bm, (-0.75, 0.92, 2.20), height=1.22, wx=1.24, wy=0.92,
        lean_xy=(-0.14, 0.10), yaw_deg=26.0, tilt_roof_slope=(0.24, -0.10),
        wall_mat_idx=2, snow_cap_mat_idx=0, seed=7.1, has_snow_cap=True,
    )
    add_tabular_serac_block(
        bm, (0.34, 1.08, 2.22), height=0.84, wx=1.02, wy=0.80,
        lean_xy=(0.10, 0.12), yaw_deg=-18.0, tilt_roof_slope=(-0.18, 0.12),
        wall_mat_idx=1, snow_cap_mat_idx=0, seed=7.8, has_snow_cap=True,
    )
    add_cleaved_boulder(bm, (-1.14, 0.30, 2.40), (0.68, 0.54, 0.34), 30.0, 8.2, mat_idx=3, subdiv=2)

    obj = new_mesh_object(
        "Aurora_GlacierWest", bm,
        ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce", "Aurora_PolarSlate"],
        smooth=False,
    )
    obj.location = (-5.75, 2.55, 0.0)
    return obj


def create_east_landing():
    """Lower East terrace (Z=0.22m) + fractured calving sibling floe separated by visible chasm."""
    bm_e = build_cleaved_glacier_bm(
        rx=1.95, ry=1.72, top_z=0.22, cliff_h=0.84, keel_h=1.45, seed=9.3, segs=18,
        keel_offset=(0.12, -0.10),
        notches=[(math.radians(145.0), 0.65, 0.32), (math.radians(340.0), 0.60, 0.24)],
        cleave_planes=[(0.74, -0.68, 1.48)],
    )
    add_keel_rib(bm_e, (0.25, -0.20, -0.52), 1.48, 0.96, 0.78, 32.0, mat_idx=2, seed=9.1)
    add_tabular_serac_block(
        bm_e, (0.98, 0.72, 0.16), height=0.82, wx=0.96, wy=0.76,
        lean_xy=(0.12, 0.06), yaw_deg=-26.0, tilt_roof_slope=(0.20, -0.10),
        wall_mat_idx=1, snow_cap_mat_idx=0, seed=10.2, has_snow_cap=True,
    )
    add_cleaved_boulder(bm_e, (0.56, 0.92, 0.28), (0.58, 0.44, 0.26), -32.0, 9.8, mat_idx=3, subdiv=2)

    obj_e = new_mesh_object(
        "Aurora_GlacierEast", bm_e,
        ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce", "Aurora_PolarSlate"],
        smooth=False,
    )
    obj_e.location = (4.65, -2.25, 0.0)

    # Calved twin ice floe cleanly split off East landing with open starlit chasm
    bm_c = build_cleaved_glacier_bm(
        rx=1.04, ry=0.88, top_z=-0.06, cliff_h=0.62, keel_h=0.96, seed=12.4, segs=14,
        keel_offset=(0.16, -0.18),
        cleave_planes=[(-0.74, 0.68, 0.76)],
    )
    add_keel_rib(bm_c, (0.04, -0.04, -0.62), 0.90, 0.60, 0.48, 14.0, mat_idx=2, seed=12.9)
    obj_c = new_mesh_object(
        "Aurora_CalvedEast", bm_c,
        ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce"],
        smooth=False,
    )
    obj_c.location = (6.85, -3.95, 0.0)
    return [obj_e, obj_c]


def create_calved_stepping_and_shards():
    """Clearly separated floating stepping blocks & calved angular drift shards (open sky gaps!)."""
    objs = []

    # Offset slightly south of the Main-East line so open sky separates East / Step1 / Main cleanly
    bm_s1 = build_cleaved_glacier_bm(
        rx=0.82, ry=0.70, top_z=0.68, cliff_h=0.52, keel_h=0.82, seed=15.1, segs=12,
        cleave_planes=[(0.82, 0.56, 0.68)],
    )
    s1 = new_mesh_object("Aurora_StepFloe_East", bm_s1, ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce"])
    s1.location = (1.75, -2.65, 0.0)
    objs.append(s1)

    # Offset slightly north of the Main-West line so open sky gap separates West / Step2 / Main
    bm_s2 = build_cleaved_glacier_bm(
        rx=0.84, ry=0.72, top_z=1.74, cliff_h=0.56, keel_h=0.88, seed=17.6, segs=12,
        cleave_planes=[(-0.76, -0.64, 0.70)],
    )
    s2 = new_mesh_object("Aurora_StepFloe_West", bm_s2, ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce"])
    s2.location = (-2.95, 2.65, 0.0)
    objs.append(s2)

    shard_specs = [
        ("Aurora_Shard_South",  (-2.05, -2.65, -0.45), 0.74, 0.56, 0.52,  26.0, 21.1, True),
        ("Aurora_Shard_West",   (-6.75,  0.55,  1.05), 0.76, 0.54, 0.60, -38.0, 22.7, False),
        ("Aurora_Shard_North",  ( 1.75,  2.72,  0.55), 0.74, 0.58, 0.54,  14.0, 24.3, True),
        ("Aurora_Shard_MidGap", ( 0.35, -3.25, -0.55), 0.56, 0.44, 0.44, -20.0, 25.9, False),
    ]
    for sname, pos, wx, wy, h, yaw, sd, has_snow in shard_specs:
        bm_sh = bmesh.new()
        add_tabular_serac_block(
            bm_sh, (0.0, 0.0, -h * 0.4), height=h, wx=wx, wy=wy,
            lean_xy=(0.06, -0.04), yaw_deg=yaw, tilt_roof_slope=(0.24, 0.16),
            wall_mat_idx=1 if has_snow else 2, snow_cap_mat_idx=0, seed=sd, has_snow_cap=has_snow,
        )
        sh = new_mesh_object(sname, bm_sh, ["Aurora_SnowCrust", "Aurora_GlacierWall", "Aurora_DeepIce"])
        sh.location = pos
        objs.append(sh)

    return objs


def create_crystal_shrine_focal():
    """Frost-bound arctic slate cairn + suspended Aurora Crystal Core (OutlineSeparate focal target)."""
    bm_ped = bmesh.new()
    add_cleaved_boulder(bm_ped, (0.0, 0.0, 0.10), (0.50, 0.42, 0.18), 14.0, 31.1, mat_idx=0, subdiv=2)
    add_cleaved_boulder(bm_ped, (0.0, 0.0, 0.30), (0.32, 0.28, 0.24), -22.0, 32.4, mat_idx=0, subdiv=2)
    ped = new_mesh_object("Aurora_CairnPedestal", bm_ped, ["Aurora_PolarSlate"])
    ped.location = (-0.42, -0.14, 1.15)

    bm_c = bmesh.new()
    verts_mid, verts_top = [], []
    n_c = 6
    for i in range(n_c):
        th = TAU * i / n_c
        r = 0.22 * (1.0 + 0.14 * math.sin(th * 2.0))
        verts_mid.append(bm_c.verts.new((r * math.cos(th), r * math.sin(th), 0.0)))
        r2 = 0.14 * (1.0 + 0.14 * math.cos(th * 3.0))
        verts_top.append(bm_c.verts.new((r2 * math.cos(th + 0.15), r2 * math.sin(th + 0.15), 0.22)))
    apex_top = bm_c.verts.new((0.0, 0.0, 0.44))
    apex_bot = bm_c.verts.new((0.0, 0.0, -0.30))
    for i in range(n_c):
        j = (i + 1) % n_c
        bm_c.faces.new((verts_mid[i], verts_mid[j], verts_top[j], verts_top[i])).material_index = 0
        bm_c.faces.new((verts_top[i], verts_top[j], apex_top)).material_index = 0
        bm_c.faces.new((verts_mid[j], verts_mid[i], apex_bot)).material_index = 0

    crys = new_mesh_object("Aurora_CrystalCore", bm_c, ["Aurora_CrystalCore"])
    crys.location = (-0.42, -0.14, 1.91)
    return [ped, crys]


def create_polar_frost_clouds():
    """Billowy CloudSea-style sculpted puff clusters floating gently beneath the chasms."""
    bm = bmesh.new()
    puff_specs = [
        ((-3.75, 0.95, -1.02), (0.98, 0.74, 0.54), 41.1),
        ((-3.12, 0.80, -0.94), (1.10, 0.82, 0.60), 41.8),
        ((-2.42, 0.62, -1.04), (0.86, 0.68, 0.46), 42.3),
        ((-4.35, 1.18, -1.12), (0.80, 0.62, 0.42), 42.9),
        ((-3.38, 0.35, -1.14), (0.72, 0.56, 0.38), 43.4),
        (( 2.95, -1.75, -1.24), (0.92, 0.68, 0.48), 45.2),
        (( 3.55, -1.96, -1.18), (0.78, 0.60, 0.44), 46.1),
        (( 2.38, -1.52, -1.32), (0.66, 0.52, 0.36), 46.8),
    ]
    for pos, rad, sd in puff_specs:
        ret = bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
        for v in ret["verts"]:
            p = v.co
            wob = 1.0 + 0.08 * math.sin(p.x * 2.5 + sd) + 0.06 * math.cos(p.y * 2.1 - sd)
            lz = p.z * rad[2] * wob
            if lz < -rad[2] * 0.25:
                lz = -rad[2] * 0.25 + (lz + rad[2] * 0.25) * 0.35
            v.co = Vector((pos[0] + p.x * rad[0] * wob, pos[1] + p.y * rad[1] * wob, pos[2] + lz))
            for f in v.link_faces:
                f.material_index = 1 if p.z < -0.10 else 0

    obj = new_mesh_object("Aurora_FrostClouds", bm, ["Aurora_FrostCloud", "Aurora_CloudShade"], smooth=True)
    return obj


def render_preview(objs, out_path):
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    scene = bpy.context.scene
    scene.view_settings.view_transform = ST.PREVIEW_VIEW_TRANSFORM
    world, floor_obj = ST.setup_preview_world(scene)
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (*hex_to_linear_rgb("#0E1D33"), 1.0)
    bg.inputs[1].default_value = 1.45
    bpy.data.objects.remove(floor_obj, do_unlink=True)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 17.5
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam)
    target = Vector((-0.3, 0.1, 0.90))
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
        create_main_glacier(),
        create_west_peak(),
        *create_east_landing(),
        *create_calved_stepping_and_shards(),
        *create_crystal_shrine_focal(),
        create_polar_frost_clouds(),
    ]

    ST.export_fbx(objs, FBX_PATH, bake_space_transform=True)
    ST.print_stats("Motif_AuroraGlacier", objs, slot_limit=32)
    render_preview(objs, PREVIEW_PATH)
    print("ASSEMBLE_OK:", FBX_PATH)


if __name__ == "__main__":
    main()
