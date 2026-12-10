# -*- coding: utf-8 -*-
"""build_desert.py —— MotifLab「炽沙风蚀台」Blender 无头建模脚本（风蚀雅丹砂岩群岛与滑沙坡冠）。

导出：`checkers-brawl/Assets/Art/Models/SceneKit/MotifLab/Motif_DesertSandsea.fbx`
预览：`temp/motif-lab-out/desert_blender_check.jpg`

【造型要点】
  - 三座明显分隔的雅丹砂岩孤岛（西高崖 1.98 m / 中主沙台 1.05 m / 东低礁台 0.28 m）+
    南侧跳石岩块（0.62 m），相互之间留足 1.4~2.2 m 开阔流沙海通道，零粘连。
  - 破除均质圆饼盖顶：砂岩崖壁叠加竖向风蚀沟肋与不对称断层崖凸角；顶部风积沙冠只在避风侧与
    1~2 处沙瀑缺口溢出崖缘，其余岩缘自然裸露风化砂岩顶脊，消去“煎饼盖”观感。
  - 废除三球堆叠与方盒方尖碑：中台后缘雕风蚀弯曲残拱与半埋断石，西高台立斜断风化古碑残片与
    嵌金日轮纹饰，岛脚各配独立顺风积沙裙斜坡半埋进 y=-0.35 m 沙海。
"""

import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE_DIR = os.path.dirname(HERE)
if SCENE_DIR not in sys.path:
    sys.path.insert(0, SCENE_DIR)

import style_tokens as ST  # noqa: E402

ROOT = os.path.abspath(os.path.join(SCENE_DIR, "..", "..", ".."))
FBX_PATH = os.path.join(
    ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit", "MotifLab", "Motif_DesertSandsea.fbx"
)
PREVIEW_PATH = os.path.join(ROOT, "temp", "motif-lab-out", "desert_blender_check.jpg")

TAU = math.pi * 2.0

DESERT_SLOTS = {
    "Desert_IslandSand":     ("#F2C982", 0.88),
    "Desert_SandApron":      ("#E5B567", 0.88),
    "Desert_SandstoneLight": ("#DFAA65", 0.84),
    "Desert_SandstoneWarm":  ("#B9763E", 0.86),
    "Desert_RockShadow":     ("#7C4828", 0.90),
    "Desert_RelicGold":      ("#F0C24B", 0.24),
    "Desert_DryShrub":       ("#6D7844", 0.88),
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
    hex_str, rough = DESERT_SLOTS[name]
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


def _mesa_plan_pert(th, z_frac, seed, amp=0.25, coves=None):
    """Angular wind-fractured sandstone coastline with asymmetric promontories & coves."""
    tri = abs(((th * 2.5 / math.pi + seed * 0.37) % 2.0) - 1.0) - 0.5
    n = (
        amp * 0.42 * math.sin(th * 2.0 + seed * 1.1)
        + amp * 0.28 * tri
        + amp * 0.18 * math.cos(th * 4.0 - seed * 1.6 + z_frac * 0.7)
        + amp * 0.12 * math.sin(th * 7.0 + seed * 2.2)
    )
    if coves:
        for angle_rad, depth, width in coves:
            diff = ((th - angle_rad + math.pi) % TAU) - math.pi
            n -= depth * math.exp(-(diff * diff) / (width * width))
    return n


def add_sandstone_buttress_rib(bm, pos, height, wx, wy, yaw_deg, seed, mat_top=0, mat_mid=1, mat_low=2):
    """Vertical wind-fluted Yardang sandstone rib attached to cliff wall to break pancake strata."""
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)
    px, py, pz = pos

    rings_spec = [
        (0.0,  1.25, mat_low),
        (0.32, 1.04, mat_low),
        (0.65, 0.92, mat_mid),
        (0.92, 0.78, mat_top),
        (1.00, 0.58, mat_top),
    ]
    segs = 7
    rings = []
    for zf, sc, _ in rings_spec:
        ring = []
        for i in range(segs):
            th = TAU * i / segs
            chisel = 1.0 + 0.22 * math.sin(th * 2.0 + seed + zf * 1.4)
            lx = wx * 0.5 * sc * chisel * math.cos(th)
            ly = wy * 0.5 * sc * chisel * math.sin(th)
            # Slight windward lean
            lx += (1.0 - zf) * 0.08
            tilt = (0.06 * lx - 0.04 * ly) * (1.0 if zf > 0.8 else 0.3)
            ring.append(bm.verts.new((
                px + lx * cy - ly * sy,
                py + lx * sy + ly * cy,
                pz + zf * height + tilt,
            )))
        rings.append(ring)

    top_c = bm.verts.new((px, py, pz + height))
    bot_c = bm.verts.new((px, py, pz - 0.04))
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        mi = rings_spec[k][2]
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((r0[i], r0[j], r1[j], r1[i])).material_index = mi
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((rings[-1][i], rings[-1][j], top_c)).material_index = mat_top
        bm.faces.new((rings[0][j], rings[0][i], bot_c)).material_index = mat_low


def build_yardang_cliff_object(
    name,
    center_xy,
    rx,
    ry,
    crown_z,
    base_z,
    seed,
    segs=28,
    coves=None,
    strata_undercut=0.10,
    buttress_angles=(),
):
    """Stratified Yardang sandstone cliff with exposed rugged rim + vertical sandstone buttresses."""
    bm = bmesh.new()
    cx, cy = center_xy

    depth = crown_z - base_z
    stations = [
        (1.14, base_z - 0.14, 2),
        (1.03, base_z + depth * 0.20, 2),
        (0.95, base_z + depth * 0.40, 2),   # wind-scoured lower groove
        (1.04, base_z + depth * 0.58, 1),   # jutting terracotta stratum
        (0.98, base_z + depth * 0.77, 1),   # upper wind groove
        (1.01, crown_z - 0.04, 0),          # exposed sun-bleached sandstone rim crest
        (0.92, crown_z - 0.02, 0),          # inset upper shelf receiving sand cap
    ]

    rings = []
    for s_idx, (rad_scale, z_val, _) in enumerate(stations):
        zf = s_idx / float(len(stations) - 1)
        ring = []
        shear_x = (1.0 - zf) * 0.10
        shear_y = (1.0 - zf) * 0.05
        for i in range(segs):
            th = TAU * i / segs
            pert = 1.0 + _mesa_plan_pert(th, zf, seed, amp=0.24, coves=coves)
            wind_face = max(0.0, -0.82 * math.cos(th) - 0.57 * math.sin(th))
            band_cut = (1.0 - strata_undercut * wind_face) if s_idx in (2, 4) else 1.0
            vx = cx + shear_x + rx * rad_scale * pert * band_cut * math.cos(th)
            vy = cy + shear_y + ry * rad_scale * pert * band_cut * math.sin(th)
            z_wave = (
                0.065 * math.sin(th * 2.0 + seed + s_idx * 0.7)
                + 0.032 * math.cos(th * 5.0 - seed)
            )
            if s_idx == len(stations) - 2:
                # Uneven sandstone cliff parapet rising around rock promontories
                z_wave += 0.055 * max(0.0, math.cos(th * 3.0 + seed * 1.4))
            vz = crown_z - 0.02 if s_idx == len(stations) - 1 else (z_val + z_wave)
            ring.append(bm.verts.new((vx, vy, vz)))
        rings.append(ring)

    top_center = bm.verts.new((cx, cy, crown_z - 0.03))
    bot_center = bm.verts.new((cx, cy, base_z - 0.18))

    for s_idx in range(len(rings) - 1):
        r0 = rings[s_idx]
        r1 = rings[s_idx + 1]
        mat_i = stations[s_idx][2]
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            # Break horizontal stripe monotony on sunlit cliff face
            if s_idx == 2 and ((i + int(seed)) % 7 in (0, 1)):
                f.material_index = 1
            elif s_idx == 4 and ((i + int(seed * 2)) % 6 == 0):
                f.material_index = 0
            else:
                f.material_index = mat_i

    outer_top = rings[-1]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((outer_top[i], outer_top[j], top_center)).material_index = 0

    bot_ring = rings[0]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((bot_ring[j], bot_ring[i], bot_center)).material_index = 2

    # Attached vertical sandstone buttress ribs so silhouette never looks like stacked cylinders
    for b_idx, b_deg in enumerate(buttress_angles):
        th = math.radians(b_deg)
        pert = 1.0 + _mesa_plan_pert(th, 0.5, seed, amp=0.22, coves=coves)
        bx = cx + rx * 0.90 * pert * math.cos(th)
        by = cy + ry * 0.90 * pert * math.sin(th)
        bh = depth * (0.72 + 0.14 * math.sin(b_idx + seed))
        add_sandstone_buttress_rib(
            bm,
            (bx, by, base_z - 0.08),
            height=bh,
            wx=0.68,
            wy=0.52,
            yaw_deg=b_deg + 15.0,
            seed=seed + b_idx * 1.9,
        )

    return new_mesh_object(
        name,
        bm,
        ["Desert_SandstoneLight", "Desert_SandstoneWarm", "Desert_RockShadow"],
        smooth=False,
    )


def build_sand_cap_object(
    name,
    center_xy,
    rx,
    ry,
    crown_z,
    seed,
    segs=32,
    coves=None,
    dune_ridge_xy=(0.25, 0.55),
    ridge_amp=0.16,
    spill_angles=(),
):
    """Organic wind-drifted sand blanket nestled INSIDE rocky rim except at wind-spill chutes.

    Avoids the mushroom-cap / pancake-lid silhouette by keeping most of the perimeter slightly
    tucked inside the exposed sandstone rock lip while letting 1-2 sand tongues spill down.
    """
    bm = bmesh.new()
    cx, cy = center_xy

    def rim_radius_factor(th):
        # Default inside exposed rock rim (~0.90..0.96), bulging out to 1.015 only at spill chutes
        spill = 0.0
        for ang_deg in spill_angles:
            diff = ((th - math.radians(ang_deg) + math.pi) % TAU) - math.pi
            spill = max(spill, math.exp(-(diff * diff) / 0.24))
        return 0.90 + 0.115 * spill + 0.03 * math.sin(th * 3.0 + seed), spill

    ring_specs = [
        (1.00, -0.075, 0.00),   # tucked edge meeting rock shelf (or spilling lower)
        (0.93,  0.002, 0.30),
        (0.76,  0.015, 0.68),
        (0.50,  0.012, 0.92),
        (0.24,  0.005, 1.00),
    ]

    rings = []
    for r_idx, (r_scale, z_off, dome_w) in enumerate(ring_specs):
        ring = []
        for i in range(segs):
            th = TAU * i / segs
            pert = 1.0 + _mesa_plan_pert(th, 0.95, seed, amp=0.22, coves=coves)
            rf, spill = rim_radius_factor(th)
            lx = rx * rf * r_scale * pert * math.cos(th)
            ly = ry * rf * r_scale * pert * math.sin(th)
            wind_crest = max(0.0, (lx * dune_ridge_xy[0] + ly * dune_ridge_xy[1]) / max(rx, ry))
            micro_swell = 0.014 * math.sin(lx * 1.15 - ly * 0.85 + seed)
            spill_dip = (-0.045 * spill) if r_idx == 0 else (0.015 * spill if r_idx == 1 else 0.0)
            vz = crown_z + z_off + spill_dip + dome_w * (ridge_amp * wind_crest * wind_crest + micro_swell)
            ring.append(bm.verts.new((cx + lx, cy + ly, vz)))
        rings.append(ring)

    under_ring = []
    for i in range(segs):
        th = TAU * i / segs
        pert = 1.0 + _mesa_plan_pert(th, 0.95, seed, amp=0.22, coves=coves)
        rf, _ = rim_radius_factor(th)
        vx = cx + rx * rf * 0.90 * pert * math.cos(th)
        vy = cy + ry * rf * 0.90 * pert * math.sin(th)
        under_ring.append(bm.verts.new((vx, vy, crown_z - 0.12)))

    top_center = bm.verts.new((cx, cy, crown_z + 0.004))
    bot_center = bm.verts.new((cx, cy, crown_z - 0.13))

    for s_idx in range(len(rings) - 1):
        r0 = rings[s_idx]
        r1 = rings[s_idx + 1]
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((r0[i], r0[j], r1[j], r1[i])).material_index = 0

    inner = rings[-1]
    outer_skirt = rings[0]
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((inner[i], inner[j], top_center)).material_index = 0
        bm.faces.new((under_ring[i], under_ring[j], outer_skirt[j], outer_skirt[i])).material_index = 0
        bm.faces.new((under_ring[j], under_ring[i], bot_center)).material_index = 0

    return new_mesh_object(name, bm, ["Desert_IslandSand"], smooth=True)


def build_sand_aprons_object(apron_specs, sea_y=-0.35):
    """Tightly sculpted wind-drifted sand aprons clinging to island feet (not bridging channels)."""
    bm = bmesh.new()
    for cx, cy, rx, ry, peak_z, yaw_deg, seed in apron_specs:
        segs = 22
        yaw = math.radians(yaw_deg)
        cyw, syw = math.cos(yaw), math.sin(yaw)

        ring_specs = [
            (1.12, sea_y - 0.14),
            (0.90, sea_y + 0.03),
            (0.64, sea_y + (peak_z - sea_y) * 0.56),
            (0.34, peak_z),
        ]
        rings = []
        for s_idx, (rs, pz) in enumerate(ring_specs):
            ring = []
            for i in range(segs):
                th = TAU * i / segs
                tail = 1.0 + 0.28 * math.cos(th) + 0.09 * math.sin(th * 2.0 + seed)
                lx = rx * rs * tail * math.cos(th)
                ly = ry * rs * (1.0 + 0.08 * math.cos(th * 3.0 - seed)) * math.sin(th)
                z_bias = (0.06 * math.cos(th) * (1.0 - s_idx / 3.0)) if s_idx > 0 else 0.0
                wx = cx + lx * cyw - ly * syw
                wy = cy + lx * syw + ly * cyw
                ring.append(bm.verts.new((wx, wy, pz + z_bias)))
            rings.append(ring)

        top_c = bm.verts.new((cx, cy, peak_z + 0.03))
        bot_c = bm.verts.new((cx, cy, sea_y - 0.16))
        for k in range(len(rings) - 1):
            r0, r1 = rings[k], rings[k + 1]
            for i in range(segs):
                j = (i + 1) % segs
                bm.faces.new((r0[i], r0[j], r1[j], r1[i])).material_index = 0
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((rings[-1][i], rings[-1][j], top_c)).material_index = 0
            bm.faces.new((rings[0][j], rings[0][i], bot_c)).material_index = 0

    return new_mesh_object("Desert_SandAprons", bm, ["Desert_SandApron"], smooth=True)


def add_weathered_arch(bm, base_pos, yaw_deg, span, height, mat_light=0, mat_warm=1, mat_shadow=2, mat_gold=3):
    """Angular wind-chiselled curved sandstone natural arch with inlaid sun relic crest."""
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)
    bx, by, bz = base_pos

    def to_world(lx, ly, lz):
        return Vector((bx + lx * cy - ly * sy, by + lx * sy + ly * cy, bz + lz))

    arch_segs = 13
    prof_segs = 6
    rings = []
    for s in range(arch_segs):
        t = s / float(arch_segs - 1)
        ang = math.pi * (1.0 - t)
        cx = math.cos(ang) * (span * 0.5)
        cz = math.sin(ang) * height - 0.08
        w_thick = 0.24 + 0.13 * (1.0 - math.sin(ang)) + 0.045 * math.sin(t * 10.0)
        d_thick = 0.20 + 0.10 * (1.0 - math.sin(ang))
        tx = math.sin(ang) * (span * 0.5)
        tz = -math.cos(ang) * height
        t_len = max(1e-5, math.hypot(tx, tz))
        nx, nz = -tz / t_len, tx / t_len

        ring = []
        for p in range(prof_segs):
            ph = TAU * p / prof_segs + 0.3
            chisel = 1.0 + 0.18 * math.sin(ph * 2.0 + s * 1.2)
            off_n = math.cos(ph) * w_thick * chisel
            off_y = math.sin(ph) * d_thick * chisel
            ring.append(bm.verts.new(to_world(cx + nx * off_n, off_y, cz + nz * off_n)))
        rings.append((t, ring))

    for s in range(len(rings) - 1):
        t0, r0 = rings[s]
        _, r1 = rings[s + 1]
        for p in range(prof_segs):
            q = (p + 1) % prof_segs
            if t0 < 0.22 or t0 > 0.78:
                mi = mat_shadow if p in (3, 4) else mat_warm
            else:
                mi = mat_warm if p in (3, 4) else mat_light
            bm.faces.new((r0[p], r0[q], r1[q], r1[p])).material_index = mi

    for end_idx, rev in ((0, True), (-1, False)):
        r = rings[end_idx][1]
        c_pos = sum((v.co for v in r), Vector()) / len(r)
        cv = bm.verts.new(c_pos)
        for p in range(prof_segs):
            q = (p + 1) % prof_segs
            verts = (r[q], r[p], cv) if rev else (r[p], r[q], cv)
            bm.faces.new(verts).material_index = mat_shadow

    # Recessed bronze sun-disc relic embedded near arch crown
    ret = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=True, segments=6, radius1=0.14, radius2=0.14, depth=0.10)
    for v in ret["verts"]:
        p = v.co
        # Rotate face toward camera (+Y/-Y)
        v.co = to_world(p.x - 0.05, p.z * 0.8, height - 0.02 + p.y)
        for f in v.link_faces:
            f.material_index = mat_gold


def add_broken_stele(bm, base_pos, height, wx, wy, yaw_deg, lean_xy, seed, mat_light=0, mat_warm=1, mat_shadow=2, mat_gold=3):
    """Fractured weathered sandstone stele monolith with oblique broken crown & gilt band."""
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)
    bx, by, bz = base_pos
    segs = 6
    stations = [
        (0.0,  1.15, mat_shadow),
        (0.28, 1.00, mat_warm),
        (0.65, 0.88, mat_light),
        (1.00, 0.72, mat_light),
    ]
    rings = []
    for zf, sc, _ in stations:
        ring = []
        for i in range(segs):
            th = TAU * i / segs + 0.35
            chisel = 1.0 + 0.14 * math.sin(th * 2.0 + seed)
            lx = wx * 0.5 * sc * chisel * math.cos(th) + lean_xy[0] * zf
            ly = wy * 0.5 * sc * chisel * math.sin(th) + lean_xy[1] * zf
            fracture_z = (0.14 * lx - 0.08 * ly) if zf > 0.9 else 0.0
            ring.append(bm.verts.new((
                bx + lx * cy - ly * sy,
                by + lx * sy + ly * cy,
                bz + zf * height + fracture_z,
            )))
        rings.append(ring)

    top_c = bm.verts.new((bx + lean_xy[0], by + lean_xy[1], bz + height + 0.02))
    bot_c = bm.verts.new((bx, by, bz - 0.05))
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        mi = stations[k][2]
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((r0[i], r0[j], r1[j], r1[i])).material_index = mi
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((rings[-1][i], rings[-1][j], top_c)).material_index = mat_gold if i in (0, 2, 4) else mat_light
        bm.faces.new((rings[0][j], rings[0][i], bot_c)).material_index = mat_shadow


def add_weathered_rock(bm, center, radii, yaw_deg, seed, mat_light=0, mat_warm=1, mat_shadow=2, subdiv=2):
    """Stratified wind-worn desert boulder or buried stone fragment."""
    ret = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    verts = ret["verts"]
    yaw = math.radians(yaw_deg)
    cy, sy = math.cos(yaw), math.sin(yaw)
    cx, ccy, cz = center
    rx, ry, rz = radii
    for v in verts:
        p = v.co
        strata = 0.09 * math.sin(p.z * 7.5 + seed)
        noise = 0.18 * math.sin(p.x * 3.2 + seed) + 0.13 * math.cos(p.y * 2.9 - seed * 1.4)
        lx = p.x * rx * (1.0 + noise + strata)
        ly = p.y * ry * (1.0 + noise + strata)
        lz = p.z * rz * (1.0 + 0.10 * math.sin(p.x * 2.1 + p.y * 2.3))
        if lz < -rz * 0.42:
            lz = -rz * 0.42 + (lz + rz * 0.42) * 0.25
        v.co = Vector((cx + lx * cy - ly * sy, ccy + lx * sy + ly * cy, cz + lz))
        for f in v.link_faces:
            if p.z > 0.35:
                f.material_index = mat_light
            elif p.z < -0.25:
                f.material_index = mat_shadow
            else:
                f.material_index = mat_warm


def add_desert_shrub(bm, base_pos, scale, seed, mat_idx=0):
    """Windswept tufted desert sage clump bent subtly leeward."""
    bx, by, bz = base_pos
    tufts = [
        ((0.00,  0.00, 0.12), (0.22, 0.19, 0.16), 0.1),
        ((0.16,  0.09, 0.10), (0.17, 0.15, 0.13), 1.4),
        ((-0.14, 0.06, 0.14), (0.16, 0.14, 0.15), 2.7),
        ((0.04, -0.14, 0.09), (0.15, 0.13, 0.12), 3.8),
    ]
    for off, rad, sd in tufts:
        ret = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
        for v in ret["verts"]:
            p = v.co
            wob = 1.0 + 0.24 * math.sin(p.x * 3.8 + sd + seed) + 0.18 * math.cos(p.y * 3.4 - sd)
            lx = p.x * rad[0] * scale * wob + p.z * 0.04 * scale
            ly = p.y * rad[1] * scale * wob + p.z * 0.02 * scale
            lz = p.z * rad[2] * scale * wob
            v.co = Vector((bx + off[0] * scale + lx, by + off[1] * scale + ly, bz + off[2] * scale + lz))
            for f in v.link_faces:
                f.material_index = mat_idx


def create_main_mesa():
    """Main scratched-sand desert island at (0.25, 0.55), sand crown ~1.05 m."""
    cx, cy = 0.25, 0.55
    coves = [
        (math.radians(225.0), 0.28, 0.42),
        (math.radians(42.0),  0.20, 0.36),
    ]
    cliff = build_yardang_cliff_object(
        "Desert_MesaMainCliff", (cx, cy), rx=2.72, ry=2.18, crown_z=1.05, base_z=-0.52,
        seed=2.1, segs=30, coves=coves, strata_undercut=0.12,
        buttress_angles=(205.0, 278.0, 342.0, 125.0),
    )
    cap = build_sand_cap_object(
        "Desert_MainSandCap", (cx, cy), rx=2.72, ry=2.18, crown_z=1.05,
        seed=2.1, segs=34, coves=coves, dune_ridge_xy=(-0.22, 0.72), ridge_amp=0.15,
        spill_angles=(250.0, 325.0),
    )

    bm_ruin = bmesh.new()
    add_weathered_arch(bm_ruin, (cx - 0.92, cy + 1.18, 1.00), yaw_deg=-22.0, span=1.42, height=1.18)
    add_weathered_rock(bm_ruin, (cx + 1.32, cy + 0.95, 1.07), (0.34, 0.26, 0.20), 18.0, 5.2, subdiv=2)
    add_weathered_rock(bm_ruin, (cx + 1.70, cy + 0.60, 1.03), (0.22, 0.18, 0.14), -32.0, 6.4, subdiv=1)
    add_weathered_rock(bm_ruin, (cx - 1.78, cy + 0.78, 1.03), (0.26, 0.20, 0.16), 42.0, 7.1, subdiv=1)
    ruin = new_mesh_object(
        "Desert_MainRuin",
        bm_ruin,
        ["Desert_SandstoneLight", "Desert_SandstoneWarm", "Desert_RockShadow", "Desert_RelicGold"],
        smooth=False,
    )

    bm_shrub = bmesh.new()
    add_desert_shrub(bm_shrub, (cx - 1.54, cy + 1.08, 1.02), 1.00, seed=1.4, mat_idx=0)
    add_desert_shrub(bm_shrub, (cx + 1.46, cy + 0.90, 1.02), 0.74, seed=2.9, mat_idx=0)
    shrub = new_mesh_object("Desert_MainShrubs", bm_shrub, ["Desert_DryShrub"], smooth=False)

    return [cliff, cap, ruin, shrub]


def create_west_high_mesa():
    """High wind-eroded Yardang bluff on West side (-5.20, 1.45), crown ~1.98 m (wide sea channel!)."""
    cx, cy = -5.20, 1.45
    coves = [
        (math.radians(315.0), 0.24, 0.38),
        (math.radians(135.0), 0.18, 0.34),
    ]
    cliff = build_yardang_cliff_object(
        "Desert_MesaWestCliff", (cx, cy), rx=1.82, ry=1.46, crown_z=1.98, base_z=-0.54,
        seed=5.7, segs=26, coves=coves, strata_undercut=0.14,
        buttress_angles=(215.0, 295.0, 15.0),
    )
    cap = build_sand_cap_object(
        "Desert_WestSandCap", (cx, cy), rx=1.82, ry=1.46, crown_z=1.98,
        seed=5.7, segs=30, coves=coves, dune_ridge_xy=(-0.45, 0.55), ridge_amp=0.15,
        spill_angles=(285.0,),
    )

    bm_relic = bmesh.new()
    add_broken_stele(
        bm_relic, (cx - 0.62, cy + 0.58, 1.94), height=1.24, wx=0.46, wy=0.34,
        yaw_deg=24.0, lean_xy=(0.10, -0.06), seed=8.2,
    )
    add_broken_stele(
        bm_relic, (cx - 1.04, cy + 0.32, 1.94), height=0.68, wx=0.34, wy=0.28,
        yaw_deg=-15.0, lean_xy=(-0.06, 0.04), seed=9.4,
    )
    add_weathered_rock(bm_relic, (cx - 0.84, cy + 0.14, 1.99), (0.28, 0.22, 0.15), -18.0, 10.3, subdiv=1)
    relic = new_mesh_object(
        "Desert_WestRelic",
        bm_relic,
        ["Desert_SandstoneLight", "Desert_SandstoneWarm", "Desert_RockShadow", "Desert_RelicGold"],
        smooth=False,
    )
    return [cliff, cap, relic]


def create_east_low_mesa():
    """Low wind-scoured desert outcrop on East-South (4.95, -1.65), crown ~0.28 m."""
    cx, cy = 4.95, -1.65
    coves = [
        (math.radians(170.0), 0.22, 0.40),
    ]
    cliff = build_yardang_cliff_object(
        "Desert_MesaEastCliff", (cx, cy), rx=1.78, ry=1.38, crown_z=0.28, base_z=-0.54,
        seed=8.4, segs=24, coves=coves, strata_undercut=0.09,
        buttress_angles=(220.0, 310.0),
    )
    cap = build_sand_cap_object(
        "Desert_EastSandCap", (cx, cy), rx=1.78, ry=1.38, crown_z=0.28,
        seed=8.4, segs=28, coves=coves, dune_ridge_xy=(0.30, 0.50), ridge_amp=0.11,
        spill_angles=(210.0,),
    )

    bm_relic = bmesh.new()
    add_broken_stele(
        bm_relic, (cx + 0.72, cy + 0.48, 0.24), height=0.62, wx=0.40, wy=0.26,
        yaw_deg=-36.0, lean_xy=(-0.05, 0.04), seed=11.4,
    )
    add_weathered_rock(bm_relic, (cx + 0.38, cy + 0.72, 0.34), (0.28, 0.22, 0.20), 22.0, 12.1, subdiv=2)
    add_weathered_rock(bm_relic, (cx + 0.94, cy - 0.16, 0.30), (0.22, 0.16, 0.12), 50.0, 13.0, subdiv=1)
    relic = new_mesh_object(
        "Desert_EastRelic",
        bm_relic,
        ["Desert_SandstoneLight", "Desert_SandstoneWarm", "Desert_RockShadow", "Desert_RelicGold"],
        smooth=False,
    )

    bm_shrub = bmesh.new()
    add_desert_shrub(bm_shrub, (cx + 0.72, cy + 0.10, 0.27), 0.88, seed=4.5, mat_idx=0)
    shrub = new_mesh_object("Desert_EastShrub", bm_shrub, ["Desert_DryShrub"], smooth=False)
    return [cliff, cap, relic, shrub]


def create_stepping_rock_and_aprons():
    """Mid-channel stepping rock boulder + tightly hugging wind-drifted sand aprons."""
    sx, sy = -1.65, -2.55
    coves = [(math.radians(40.0), 0.15, 0.4)]
    step_cliff = build_yardang_cliff_object(
        "Desert_StepRockCliff", (sx, sy), rx=0.92, ry=0.75, crown_z=0.62, base_z=-0.50,
        seed=14.2, segs=20, coves=coves, strata_undercut=0.08,
        buttress_angles=(250.0,),
    )
    step_cap = build_sand_cap_object(
        "Desert_StepSandCap", (sx, sy), rx=0.92, ry=0.75, crown_z=0.62,
        seed=14.2, segs=22, coves=coves, dune_ridge_xy=(-0.2, 0.4), ridge_amp=0.06,
        spill_angles=(230.0,),
    )

    aprons = build_sand_aprons_object([
        ( 0.25 + 1.50,  0.55 - 1.15, 1.55, 0.72, -0.02, -32.0, 1.2),
        ( 0.25 - 1.45,  0.55 + 1.10, 1.45, 0.70,  0.02, 148.0, 2.3),
        (-5.20 - 0.85,  1.45 - 0.85, 1.42, 0.68,  0.04, -142.0, 3.4),
        (-5.20 + 0.95,  1.45 - 0.80, 1.32, 0.64,  0.02, -28.0, 4.1),
        ( 4.95 - 0.95, -1.65 + 0.60, 1.38, 0.66, -0.08, 148.0, 5.5),
        (-1.65 + 0.45, -2.55 - 0.30, 0.92, 0.48, -0.08, -28.0, 6.6),
    ], sea_y=-0.35)

    return [step_cliff, step_cap, aprons]


def create_rolling_boulder():
    """Centered weathered carved stone wheel/boulder (radius ~0.24 m) for live sand furrow rolling."""
    bm = bmesh.new()
    ret = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.24)
    for v in ret["verts"]:
        p = v.co
        # Subtle carved radial fluting + wind pitting so rotation reads cleanly
        flute = 1.0 + 0.08 * math.sin(math.atan2(p.y, p.x) * 6.0) + 0.05 * math.cos(p.z * 14.0)
        v.co = Vector((p.x * flute, p.y * flute, p.z * (0.96 + 0.04 * math.sin(p.x * 12.0))))
        for f in v.link_faces:
            f.material_index = 3 if abs(p.z) < 0.045 else (0 if p.z > 0.08 else 1)
    return new_mesh_object(
        "Desert_RollingBoulder",
        bm,
        ["Desert_SandstoneLight", "Desert_SandstoneWarm", "Desert_RockShadow", "Desert_RelicGold"],
        smooth=False,
    )


def render_preview(objs, out_path):
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    scene = bpy.context.scene
    scene.view_settings.view_transform = ST.PREVIEW_VIEW_TRANSFORM
    world, floor_obj = ST.setup_preview_world(scene)
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (*hex_to_linear_rgb("#E5BB74"), 1.0)
    bg.inputs[1].default_value = 1.1
    floor_obj.location = (0.0, 0.0, -0.35)
    mat_floor = bpy.data.materials.new("PreviewSandFloor")
    mat_floor.use_nodes = True
    bsdf = mat_floor.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*hex_to_linear_rgb("#D8A04E"), 1.0)
    bsdf.inputs["Roughness"].default_value = 0.9
    floor_obj.data.materials.append(mat_floor)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 18.0
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam)
    target = Vector((-0.15, 0.10, 0.90))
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
        *create_main_mesa(),
        *create_west_high_mesa(),
        *create_east_low_mesa(),
        *create_stepping_rock_and_aprons(),
        create_rolling_boulder(),
    ]

    ST.export_fbx(objs, FBX_PATH, bake_space_transform=True)
    ST.print_stats("Motif_DesertSandsea", objs, slot_limit=32)
    render_preview(objs, PREVIEW_PATH)
    print("ASSEMBLE_OK:", FBX_PATH)


if __name__ == "__main__":
    main()
