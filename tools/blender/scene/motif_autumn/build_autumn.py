# -*- coding: utf-8 -*-
"""build_autumn.py —— MotifLab 标杆样板「暮秋红叶幽庭」Blender 无头建模脚本。

导出：`checkers-brawl/Assets/Art/Models/SceneKit/MotifLab/Motif_AutumnTorii.fbx`
同时输出：`temp/motif-lab-out/autumn_blender_check.jpg`（供进 Unity 前核验轮廓与零积木感）。

【坐标系约定（bake_space_transform=True）】
    Blender (x, y, z) -> Unity (x, y_up=z, z=y)。
    水平面 y 轴朝向屏幕南/前，z 向上；水面在 z = -0.35 m。
"""

import math
import os
import random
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
    ROOT, "checkers-brawl", "Assets", "Art", "Models", "SceneKit", "MotifLab", "Motif_AutumnTorii.fbx"
)
PREVIEW_PATH = os.path.join(ROOT, "temp", "motif-lab-out", "autumn_blender_check.jpg")

TAU = math.pi * 2.0
WATER_Z = -0.35

# sRGB color tokens tailored to Twilight Autumn Sanctuary (converted to linear inside Blender)
AUTUMN_SLOTS = {
    "Autumn_Slate":        ("#3B3746", 0.86),
    "Autumn_Moss":         ("#536D45", 0.88),
    "Autumn_Paving":       ("#92887F", 0.82),
    "Autumn_RiverStone":   ("#595462", 0.78),
    "Autumn_PondBed":      ("#1D2130", 0.92),
    "Autumn_Vermilion":    ("#D83929", 0.65),
    "Autumn_TimberDark":   ("#241B22", 0.76),
    "Autumn_BronzeGold":   ("#DFAC49", 0.22),
    "Autumn_StoneLantern": ("#837D7B", 0.84),
    "Autumn_LanternPaper": ("#FFD670", 0.30),
    "Autumn_MapleBark":    ("#3D2B27", 0.90),
    "Autumn_LeafRed":      ("#D63829", 0.85),
    "Autumn_LeafOrange":   ("#EA6D28", 0.85),
    "Autumn_LeafGold":     ("#F2B63D", 0.85),
    "Autumn_RelicCharm":   ("#46D4CF", 0.25),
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
    hex_str, rough = AUTUMN_SLOTS[name]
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


def _rock_perturbation(theta, z_rel, seed, amp=0.14):
    return (
        amp * 0.55 * math.sin(theta * 3.0 + seed * 1.7 + z_rel * 1.4)
        + amp * 0.30 * math.cos(theta * 5.0 - seed * 2.3 + z_rel * 2.1)
        + amp * 0.15 * math.sin(theta * 8.0 + seed * 0.9)
    )


def build_organic_island_bm(rx, ry, top_z, bottom_z, seed, segs=36, is_paving_top=True):
    """Build a multi-station organic mossy rock terrace flaring outward smoothly into the pond bed."""
    bm = bmesh.new()
    # Profile stations flare OUTWARD below water so no underwater overhang depth jump triggers dark outlines.
    stations = [
        (1.24, bottom_z,                      0, 0.14),  # wide submerged shoal apron sitting on pond bed
        (1.13, WATER_Z - 0.25,                0, 0.16),  # shallow submerged stone shelf
        (1.06, WATER_Z + 0.04,                0, 0.16),  # waterline rock shelf
        (1.03, top_z - 0.24,                  1, 0.15),  # overhanging mossy cliff rim above waterline
        (0.98, top_z - 0.05,                  1, 0.10),  # rounded chamfer lip
        (0.91, top_z,                         2 if is_paving_top else 1, 0.06),  # standable courtyard edge
    ]

    rings = []
    for rad_scale, zz, _, amp in stations:
        ring = []
        for i in range(segs):
            th = TAU * i / segs
            pert = 1.0 + _rock_perturbation(th, zz - top_z, seed, amp)
            vx = rx * rad_scale * pert * math.cos(th)
            vy = ry * rad_scale * pert * math.sin(th)
            ring.append(bm.verts.new((vx, vy, zz)))
        rings.append(ring)

    top_center = bm.verts.new((0.0, 0.0, top_z))
    bot_center = bm.verts.new((0.0, 0.0, bottom_z))

    # Side walls between rings
    for s_idx in range(len(rings) - 1):
        r0 = rings[s_idx]
        r1 = rings[s_idx + 1]
        mat_idx = stations[s_idx + 1][2]
        if s_idx == len(rings) - 2:
            mat_idx = 1  # stone collar chamfer keeps moss/rock accent
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.material_index = mat_idx

    # Top flat courtyard face
    top_mat = 2 if is_paving_top else 1
    top_ring = rings[-1]
    for i in range(segs):
        j = (i + 1) % segs
        f = bm.faces.new((top_ring[i], top_ring[j], top_center))
        f.material_index = top_mat

    # Bottom cap
    bot_ring = rings[0]
    for i in range(segs):
        j = (i + 1) % segs
        f = bm.faces.new((bot_ring[j], bot_ring[i], bot_center))
        f.material_index = 0

    return bm


def add_faceted_boulder(bm, center, radii, seed, mat_idx, subdiv=2, stretch_z=1.0):
    ret = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    verts = ret["verts"]
    cx, cy, cz = center
    rx, ry, rz = radii
    for v in verts:
        p = v.co
        n = (
            0.18 * math.sin(p.x * 3.1 + seed)
            + 0.14 * math.cos(p.y * 2.7 - seed * 1.3)
            + 0.10 * math.sin(p.z * 4.0 + seed * 0.7)
        )
        s = 1.0 + n
        # Flatten bottom slightly so boulders sit naturally
        pz = p.z * rz * s * stretch_z
        if pz < -rz * 0.45:
            pz = -rz * 0.45 + (pz + rz * 0.45) * 0.25
        v.co = Vector((cx + p.x * rx * s, cy + p.y * ry * s, cz + pz))
    for v in verts:
        for f in v.link_faces:
            f.material_index = mat_idx


def create_pond_bed():
    bm = bmesh.new()
    nx, ny = 40, 40
    half = 32.0
    grid = []
    # Main island (~(-1.6, 1.1)), Side islet (~(4.5, -2.7))
    for iy in range(ny + 1):
        row = []
        y = -half + 2.0 * half * iy / ny
        for ix in range(nx + 1):
            x = -half + 2.0 * half * ix / nx
            d_main = math.hypot((x + 1.6) / 4.4, (y - 1.1) / 3.9)
            d_side = math.hypot((x - 4.5) / 2.8, (y + 2.7) / 2.6)
            d_step = min(
                math.hypot(x - 1.55, y + 0.85) / 1.1,
                math.hypot(x - 2.28, y + 1.78) / 1.2,
            )
            shelf = (
                0.76 * math.exp(-max(0.0, d_main - 0.78) ** 2 * 2.2)
                + 0.72 * math.exp(-max(0.0, d_side - 0.74) ** 2 * 2.4)
                + 0.56 * math.exp(-max(0.0, d_step - 0.60) ** 2 * 2.8)
            )
            ripple = 0.07 * math.sin(x * 0.65 + y * 0.45) + 0.05 * math.cos(x * 1.1 - y * 0.85)
            z = -1.42 + shelf + ripple
            z = min(z, WATER_Z - 0.18)
            row.append(bm.verts.new((x, y, z)))
        grid.append(row)

    for iy in range(ny):
        for ix in range(nx):
            f = bm.faces.new((
                grid[iy][ix],
                grid[iy][ix + 1],
                grid[iy + 1][ix + 1],
                grid[iy + 1][ix],
            ))
            # Keep single uniform pond bed material so depth tinting comes cleanly from per-pixel water depth
            f.material_index = 0

    obj = new_mesh_object("Autumn_PondBed", bm, ["Autumn_PondBed"], smooth=False)
    return obj


def create_main_garden():
    bm = build_organic_island_bm(rx=3.35, ry=2.95, top_z=0.85, bottom_z=-1.10, seed=1.4, segs=40, is_paving_top=True)

    # Organic perimeter boulders & moss outcrops hugging west and north cliff edge (leaving foreground clear)
    boulder_specs = [
        ((-2.55,  1.65, 0.72), (0.88, 0.74, 0.55), 3.1, 1),
        ((-2.95,  0.45, 0.62), (0.76, 0.85, 0.52), 5.2, 0),
        ((-2.10,  2.42, 0.70), (0.92, 0.66, 0.48), 7.8, 1),
        (( 2.45,  2.10, 0.60), (0.74, 0.68, 0.46), 2.4, 0),
        (( 2.75, -0.55, 0.45), (0.85, 0.78, 0.52), 4.7, 1),
        (( 0.85, -2.55, 0.38), (0.88, 0.64, 0.52), 6.1, 0),
    ]
    for pos, rad, sd, m_idx in boulder_specs:
        add_faceted_boulder(bm, pos, rad, sd, mat_idx=m_idx, subdiv=2)

    # Raised stepping slate stones inlaid on the courtyard
    paving_steps = [
        (( 0.10,  0.10, 0.85), (0.72, 0.56, 0.05), 0.25),
        (( 0.85, -0.55, 0.85), (0.64, 0.50, 0.05), -0.18),
        (( 1.55, -1.25, 0.85), (0.58, 0.44, 0.05), 0.12),
    ]
    for pos, (sx, sy, sz), rot_z in paving_steps:
        m = Matrix.Translation(Vector((pos[0], pos[1], pos[2] + sz * 0.5))) @ Matrix.Rotation(rot_z, 4, "Z")
        ret = bmesh.ops.create_cube(bm, size=1.0)
        for v in ret["verts"]:
            v.co = m @ Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
        for v in ret["verts"]:
            for f in v.link_faces:
                f.material_index = 0

    obj = new_mesh_object("Autumn_MainGarden", bm, ["Autumn_Slate", "Autumn_Moss", "Autumn_Paving"], smooth=False)
    obj.location = (-1.6, 1.1, 0.0)
    return obj


def create_side_islet():
    bm = build_organic_island_bm(rx=2.10, ry=1.95, top_z=0.25, bottom_z=-1.10, seed=4.2, segs=32, is_paving_top=True)
    boulder_specs = [
        (( 1.45,  0.95, 0.12), (0.68, 0.62, 0.46), 1.9, 1),
        ((-1.55, -0.85, 0.05), (0.58, 0.54, 0.40), 3.7, 0),
        (( 0.90, -1.55, 0.08), (0.72, 0.55, 0.38), 6.5, 1),
    ]
    for pos, rad, sd, m_idx in boulder_specs:
        add_faceted_boulder(bm, pos, rad, sd, mat_idx=m_idx, subdiv=2)

    obj = new_mesh_object("Autumn_SideIslet", bm, ["Autumn_Slate", "Autumn_Moss", "Autumn_Paving"], smooth=False)
    obj.location = (4.5, -2.7, 0.0)
    return obj


def create_stepping_rocks():
    bm = bmesh.new()
    # Single sloped mound per stepping stone flaring outward onto shoal bed (zero underwater overhang silhouette)
    specs = [
        ((1.55, -0.85, -0.04), 0.54, 0.44, 2.1),
        ((2.28, -1.78,  0.00), 0.62, 0.50, 5.3),
    ]
    for (cx, cy, top_z), rx, ry, sd in specs:
        bm_stone = build_organic_island_bm(
            rx=rx, ry=ry, top_z=top_z, bottom_z=-1.05, seed=sd, segs=18, is_paving_top=False
        )
        for v in bm_stone.verts:
            v.co += Vector((cx, cy, 0.0))
        me_tmp = bpy.data.meshes.new("_tmp_stone")
        bm_stone.to_mesh(me_tmp)
        bm_stone.free()
        bm.from_mesh(me_tmp)
        bpy.data.meshes.remove(me_tmp)
    return new_mesh_object("Autumn_SteppingRocks", bm, ["Autumn_RiverStone", "Autumn_RiverStone"], smooth=False)


def add_cylinder_segment(bm, p0, p1, r0, r1, segs, mat_idx):
    d = p1 - p0
    length = d.length
    if length < 1e-6:
        return
    q = d.to_track_quat("Z", "Y").to_matrix().to_4x4()
    ring0, ring1 = [], []
    for i in range(segs):
        a = TAU * i / segs
        vx0, vy0 = r0 * math.cos(a), r0 * math.sin(a)
        vx1, vy1 = r1 * math.cos(a), r1 * math.sin(a)
        ring0.append(bm.verts.new(p0 + (q @ Vector((vx0, vy0, 0.0)))))
        ring1.append(bm.verts.new(p1 + (q @ Vector((vx1, vy1, 0.0)))))
    for i in range(segs):
        j = (i + 1) % segs
        f = bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
        f.material_index = mat_idx
    f_bot = bm.faces.new(tuple(reversed(ring0)))
    f_bot.material_index = mat_idx
    f_top = bm.faces.new(tuple(ring1))
    f_top.material_index = mat_idx


def add_oriented_box(bm, center, size, rot_matrix, mat_idx):
    sx, sy, sz = size
    ret = bmesh.ops.create_cube(bm, size=1.0)
    for v in ret["verts"]:
        local = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
        v.co = center + (rot_matrix @ local)
    for v in ret["verts"]:
        for f in v.link_faces:
            f.material_index = mat_idx


def create_torii_gate():
    """Create detailed curved Myojin Torii seated cleanly on MainGarden (y_up = 0.85)."""
    bm = bmesh.new()
    # Slots: 0=Slate(kamebara plinth), 1=Vermilion, 2=TimberDark, 3=BronzeGold
    span_half = 1.28
    # 1. Octagonal Kamebara plinth stones (z = 0.0 .. 0.34)
    for sx in (-span_half, span_half):
        add_cylinder_segment(bm, Vector((sx, 0, 0.0)), Vector((sx, 0, 0.16)), 0.36, 0.33, 8, 0)
        add_cylinder_segment(bm, Vector((sx, 0, 0.16)), Vector((sx, 0, 0.34)), 0.31, 0.25, 8, 0)

    # 2. Twin tapered Hashira pillars with authentic slight inward lean (korobi)
    for sx in (-span_half, span_half):
        inward = -math.copysign(0.08, sx)
        p_bot = Vector((sx, 0.0, 0.30))
        p_top = Vector((sx + inward, 0.0, 2.95))
        add_cylinder_segment(bm, p_bot, p_top, 0.185, 0.160, 14, 1)
        # Dark Nemaki wooden collar at column foot
        add_cylinder_segment(bm, Vector((sx, 0.0, 0.30)), Vector((sx + inward * 0.25, 0.0, 0.72)), 0.205, 0.195, 14, 2)

    # 3. Lower horizontal Nuki tie beam + dark Kusabi wedge blocks + Gakuzuka vertical strut
    add_oriented_box(bm, Vector((0, 0, 2.30)), (3.55, 0.16, 0.20), Matrix.Identity(3), 1)
    for sx in (-span_half, span_half):
        inward = -math.copysign(0.06, sx)
        add_oriented_box(bm, Vector((sx + inward, 0, 2.41)), (0.28, 0.21, 0.08), Matrix.Identity(3), 2)
    add_oriented_box(bm, Vector((0, 0, 2.66)), (0.22, 0.16, 0.56), Matrix.Identity(3), 1)
    # Framed shrine nameplate plaque (Hashira-Gaku) facing +Y (front) and -Y
    add_oriented_box(bm, Vector((0, 0, 2.66)), (0.42, 0.24, 0.52), Matrix.Identity(3), 2)
    add_oriented_box(bm, Vector((0, 0, 2.66)), (0.30, 0.26, 0.38), Matrix.Identity(3), 3)

    # 4. Sweeping curved Kasagi & Shimaki top roof across 13 stations (upward flared eaves!)
    n_stations = 13
    half_len = 2.32
    stations = []
    for k in range(n_stations):
        u = -1.0 + 2.0 * k / (n_stations - 1)
        x = u * half_len
        lift = 0.24 * (u ** 4) + 0.06 * (u ** 2)
        z_mid = 3.00 + lift
        y_half = 0.24 + 0.03 * abs(u)
        tip_tilt = math.copysign(0.14 * (abs(u) ** 2.2), u)
        pts_shimaki = [
            Vector((x - tip_tilt * 0.3, -y_half * 0.78, z_mid - 0.14)),
            Vector((x - tip_tilt * 0.3,  y_half * 0.78, z_mid - 0.14)),
            Vector((x,                   y_half * 0.96, z_mid)),
            Vector((x,                  -y_half * 0.96, z_mid)),
        ]
        pts_kasagi = [
            Vector((x,                  -y_half * 1.06, z_mid)),
            Vector((x,                   y_half * 1.06, z_mid)),
            Vector((x + tip_tilt * 0.4,  y_half * 0.84, z_mid + 0.19)),
            Vector((x + tip_tilt * 0.4, -y_half * 0.84, z_mid + 0.19)),
        ]
        stations.append((
            [bm.verts.new(p) for p in pts_shimaki],
            [bm.verts.new(p) for p in pts_kasagi],
        ))

    for k in range(n_stations - 1):
        s0, k0 = stations[k]
        s1, k1 = stations[k + 1]
        for edge in range(4):
            ne = (edge + 1) % 4
            fs = bm.faces.new((s0[edge], s0[ne], s1[ne], s1[edge]))
            fs.material_index = 1
            fk = bm.faces.new((k0[edge], k0[ne], k1[ne], k1[edge]))
            fk.material_index = 2
    # Cap both wing tips with slim gilded bronze end-caps
    for end_idx, reverse_order in ((0, True), (-1, False)):
        s_end, k_end = stations[end_idx]
        for loop_verts in (s_end, k_end):
            f = bm.faces.new(tuple(reversed(loop_verts)) if reverse_order else tuple(loop_verts))
            f.material_index = 3

    obj = new_mesh_object(
        "Autumn_Torii",
        bm,
        ["Autumn_Slate", "Autumn_Vermilion", "Autumn_TimberDark", "Autumn_BronzeGold"],
        smooth=False,
    )
    obj.location = (-1.05, 1.55, 0.85)
    obj.rotation_euler = (0.0, 0.0, math.radians(-30.0))
    return obj


def create_stone_lantern(name, world_xy_z, rot_z_deg=0.0):
    """Carved hexagonal Yukimi/Tachi stone lantern with open firebox window & bronze Hoju finial."""
    bm = bmesh.new()
    # Slots: 0=StoneLantern, 1=LanternPaper, 2=BronzeGold
    # Base plinth + pedestal stem + platform
    add_cylinder_segment(bm, Vector((0, 0, 0.00)), Vector((0, 0, 0.16)), 0.40, 0.34, 6, 0)
    add_cylinder_segment(bm, Vector((0, 0, 0.16)), Vector((0, 0, 0.68)), 0.18, 0.15, 6, 0)
    add_cylinder_segment(bm, Vector((0, 0, 0.68)), Vector((0, 0, 0.84)), 0.20, 0.34, 6, 0)

    # Open firebox: 4 thin stone corner posts framing glowing shoji paper core
    add_oriented_box(bm, Vector((0, 0, 1.02)), (0.30, 0.30, 0.34), Matrix.Identity(3), 1)
    for px in (-0.17, 0.17):
        for py in (-0.17, 0.17):
            add_oriented_box(bm, Vector((px, py, 1.02)), (0.07, 0.07, 0.38), Matrix.Identity(3), 0)

    # Broad curved hexagonal overhanging stone Kasa roof
    add_cylinder_segment(bm, Vector((0, 0, 1.19)), Vector((0, 0, 1.29)), 0.56, 0.44, 6, 0)
    add_cylinder_segment(bm, Vector((0, 0, 1.29)), Vector((0, 0, 1.44)), 0.44, 0.16, 6, 0)
    # Metallic bronze Hoju lotus jewel finial on top
    add_cylinder_segment(bm, Vector((0, 0, 1.44)), Vector((0, 0, 1.54)), 0.12, 0.09, 8, 2)
    add_faceted_boulder(bm, (0, 0, 1.62), (0.10, 0.10, 0.13), 0.5, mat_idx=2, subdiv=1)

    obj = new_mesh_object(name, bm, ["Autumn_StoneLantern", "Autumn_LanternPaper", "Autumn_BronzeGold"], smooth=False)
    obj.location = world_xy_z
    obj.rotation_euler = (0.0, 0.0, math.radians(rot_z_deg))
    return obj


def create_maple_tree():
    """Gnarled curving maple tree with organic multi-cluster autumn foliage canopy."""
    bm = bmesh.new()
    # Slots: 0=MapleBark, 1=LeafRed, 2=LeafOrange, 3=LeafGold
    # Sweeping forked trunk & leaning boughs arching eastward over shrine threshold
    branches = [
        # Root + main curved trunk
        [(0.00, 0.00, 0.00, 0.24), (0.08, 0.05, 0.65, 0.18), (0.28, -0.05, 1.35, 0.15), (0.58, -0.18, 2.05, 0.11)],
        # Upper east crown bough
        [(0.58, -0.18, 2.05, 0.11), (1.05, -0.25, 2.45, 0.08), (1.55, -0.35, 2.68, 0.05)],
        # Back north branch
        [(0.28, -0.05, 1.35, 0.13), (0.05, 0.52, 1.95, 0.09), (-0.25, 0.95, 2.38, 0.05)],
        # West overhanging branch
        [(0.08, 0.05, 0.65, 0.14), (-0.42, -0.28, 1.38, 0.09), (-0.82, -0.52, 1.85, 0.05)],
        # Surface root spurs gripping stone rim
        [(0.0, 0.0, 0.12, 0.14), (-0.45, -0.35, -0.05, 0.07)],
        [(0.0, 0.0, 0.12, 0.14), (0.48, 0.25, -0.02, 0.07)],
        [(0.0, 0.0, 0.12, 0.14), (-0.15, 0.52, -0.02, 0.07)],
    ]
    for chain in branches:
        for k in range(len(chain) - 1):
            x0, y0, z0, r0 = chain[k]
            x1, y1, z1, r1 = chain[k + 1]
            add_cylinder_segment(bm, Vector((x0, y0, z0)), Vector((x1, y1, z1)), r0, r1, 8, 0)

    # Multi-lobe organic layered pixel foliage cushions framing (never burying) the Torii
    canopies = [
        (( 0.82, -0.25, 2.75), (0.86, 0.78, 0.44), 1.1, 1),
        (( 0.25, -0.10, 2.65), (0.88, 0.80, 0.46), 2.3, 2),
        (( 0.98,  0.15, 2.48), (0.64, 0.62, 0.38), 3.7, 3),
        (( 0.05,  0.35, 2.48), (0.82, 0.74, 0.44), 4.9, 1),
        ((-0.45,  0.90, 2.42), (0.78, 0.76, 0.42), 5.6, 2),
        ((-0.78,  0.48, 2.15), (0.68, 0.65, 0.38), 6.2, 3),
        ((-0.88, -0.52, 2.02), (0.78, 0.74, 0.44), 7.4, 1),
        ((-0.42, -0.62, 2.24), (0.68, 0.64, 0.38), 8.1, 2),
        (( 0.45, -0.75, 2.32), (0.68, 0.64, 0.38), 9.5, 3),
        ((-0.10, -0.20, 2.98), (0.82, 0.76, 0.44), 10.2, 1),
    ]
    for pos, rad, sd, m_idx in canopies:
        add_faceted_boulder(bm, pos, rad, sd, mat_idx=m_idx, subdiv=2)

    obj = new_mesh_object(
        "Autumn_MapleTree",
        bm,
        ["Autumn_MapleBark", "Autumn_LeafRed", "Autumn_LeafOrange", "Autumn_LeafGold"],
        smooth=False,
    )
    obj.location = (-3.75, 1.45, 0.85)
    return obj


def create_shrine_relic():
    """Sculpted offering pedestal + focal suspended Shrine Spirit Charm (semantic highlight target)."""
    # Pedestal on SideIslet
    bm_ped = bmesh.new()
    add_cylinder_segment(bm_ped, Vector((0, 0, 0.0)), Vector((0, 0, 0.14)), 0.46, 0.40, 8, 0)
    add_cylinder_segment(bm_ped, Vector((0, 0, 0.14)), Vector((0, 0, 0.56)), 0.24, 0.20, 8, 0)
    add_cylinder_segment(bm_ped, Vector((0, 0, 0.56)), Vector((0, 0, 0.70)), 0.34, 0.36, 8, 0)
    ped = new_mesh_object("Autumn_RelicPedestal", bm_ped, ["Autumn_StoneLantern"], smooth=False)
    ped.location = (4.05, -2.25, 0.25)

    # Separate relic mesh so it can float/rotate & take a focused OutlineSeparate highlight!
    bm_rel = bmesh.new()
    add_cylinder_segment(bm_rel, Vector((0, 0, -0.26)), Vector((0, 0, -0.08)), 0.04, 0.16, 8, 1)
    add_cylinder_segment(bm_rel, Vector((0, 0,  0.08)), Vector((0, 0,  0.26)), 0.16, 0.04, 8, 1)
    add_faceted_boulder(bm_rel, (0, 0, 0.0), (0.20, 0.20, 0.24), 1.8, mat_idx=0, subdiv=1)
    relic = new_mesh_object("Autumn_RelicCharm", bm_rel, ["Autumn_RelicCharm", "Autumn_BronzeGold"], smooth=False)
    relic.location = (4.05, -2.25, 1.28)
    return [ped, relic]


def create_floating_lantern_template():
    """Reusable carved wooden water lantern mesh placed in open foreground pond."""
    bm = bmesh.new()
    add_oriented_box(bm, Vector((0, 0, 0.05)), (0.64, 0.64, 0.08), Matrix.Identity(3), 0)
    add_oriented_box(bm, Vector((0, 0, 0.30)), (0.38, 0.38, 0.42), Matrix.Identity(3), 1)
    for px in (-0.21, 0.21):
        for py in (-0.21, 0.21):
            add_oriented_box(bm, Vector((px, py, 0.30)), (0.05, 0.05, 0.46), Matrix.Identity(3), 0)
    add_oriented_box(bm, Vector((0, 0, 0.54)), (0.48, 0.48, 0.05), Matrix.Identity(3), 0)
    obj = new_mesh_object("Autumn_FloatLanternTemplate", bm, ["Autumn_TimberDark", "Autumn_LanternPaper"], smooth=False)
    obj.location = (-4.6, -2.9, WATER_Z + 0.02)
    return obj


def render_preview(objs, out_path):
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    scene = bpy.context.scene
    scene.view_settings.view_transform = ST.PREVIEW_VIEW_TRANSFORM
    world, floor_obj = ST.setup_preview_world(scene)
    # Give floor dark pond tint for legible silhouette review
    floor_mat = get_mat("Autumn_PondBed")
    floor_obj.data.materials.append(floor_mat)
    floor_obj.location.z = WATER_Z

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 16.5
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam)
    # Isometric 30 deg pitch from southeast matching MotifLab Unity framing
    target = Vector((0.3, -0.3, 0.8))
    yaw = math.radians(-38.0)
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
    bpy.data.objects.remove(floor_obj, do_unlink=True)


def main():
    reset_scene()
    objs = [
        create_pond_bed(),
        create_main_garden(),
        create_side_islet(),
        create_stepping_rocks(),
        create_torii_gate(),
        create_stone_lantern("Autumn_StoneLantern_West", (-3.15, -0.25, 0.85), rot_z_deg=25.0),
        create_stone_lantern("Autumn_StoneLantern_East", ( 5.05, -3.20, 0.25), rot_z_deg=-40.0),
        create_maple_tree(),
        *create_shrine_relic(),
        create_floating_lantern_template(),
    ]

    ST.export_fbx(objs, FBX_PATH, bake_space_transform=True)
    ST.print_stats("Motif_AutumnTorii", objs, slot_limit=32)
    render_preview(objs, PREVIEW_PATH)
    print("ASSEMBLE_OK:", FBX_PATH)


if __name__ == "__main__":
    main()
