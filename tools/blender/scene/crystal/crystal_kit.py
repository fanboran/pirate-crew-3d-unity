# -*- coding: utf-8 -*-
"""宝石岛 kit —— 沙滩岛 + 规则刻面宝石（对照参考视频）+ 参考金锭重建。

【这一套件回答什么】「云端漫步」之外的新关卡原型：**海里的一座沙滩岛，岛上撒满闪光的
刻面宝石**。口径直接对照参考视频 timbercyke《一颗钻石里藏着多少光？》（已抽帧，
external/crystal-ref/frames/）与 MIT 开源工程 pixel-gem-workshop-open-gems：
    · 宝石是**规则切割**（圆明亮式：大台面 + 冠部风筝/星面 + 腰围 + 亭部），
      不是乱长的晶体山、不是锥子；
    · **没有真透明**：原作是 unshaded 平色晶面 + 奶白高光面 + 假折射，靠「平色晶面 +
      细晶棱线 + 深色外轮廓」读出宝石感；本套件照此做不透明几何；
    · 晶面棱线是**几何细带**（约 1 艺术像素），抛光态是低 alpha 的深色缝；
    · 宝石大小 2.5~4.8 m（像素游戏里的“大颗宝石”），在 1 m = 24 艺术像素下可读。
沙滩岛按关卡设计语言：整块岛体、平顶可站（回合制跳跃落点）、岛缘向下收形、水线湿沙带。

【资产纪律】色值只走 style_tokens（Crystal_* / Kit_GemEdge / Cloud_*），本文件不散写 sRGB；
固定种子重跑同图；岛顶尺寸随 FBX 同目录写 spots JSON（Unity 侧站位/取景的单一来源）。

【参考金锭的来路（第一手）】参照工程 SL0ANE 的 GoldIngot.fbx 是 Blockbench 导出的
  ASCII FBX，Blender 的 FBX 导入器不支持；这里直接解析 Vertices / PolygonVertexIndex
  重建同一网格（16 顶点 / 14 个四边面）。金锭与铁锭是同一网格换材质。MIT，声明见
  ref/LICENSE-Sloane-MIT.txt。
"""

import json
import math
import os
import random

import cloudsea_common as H
import kit_common as K
import style_tokens as ST

TAU = math.tau
SEED = 20261129

WATER_Z = H.SEA_TOP_Z        # -0.4
BOTTOM_Z = H.SEA_BOTTOM_Z    # -3.2

REF_INGOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ref", "GoldIngot.fbx")
INGOT_SCALE = 0.8 / 106.25

#: 沙滩岛：中心、顶高（可站面）、顶半径 rx/ry、边数。平顶高度按 0.5 档。
#: 底面半径远大于顶面半径 → 缓坡沙滩（不是直上直下的蛋糕）。
ISLAND = {
    "cx": 0.0, "cy": 1.0, "top": 1.0, "rx": 12.5, "ry": 10.8, "sides": 14,
}

#: 宝石色卡（每颗随机取一档）与尺寸档。
GEM_COLORS = ("Crystal_Ruby", "Crystal_Sapphire", "Crystal_Emerald",
              "Crystal_Amethyst", "Crystal_Topaz", "Crystal_Diamond")

#: 宝石外轮廓壳材质（反向外扩，1.045×；Unity 侧走 PixelGemOutline）。
OUTLINE_MAT = "Crystal_Outline"
OUTLINE_SCALE = 1.045

#: 晶面棱线材质（抛光态深色低 alpha；Unity 侧走 PixelGemSeam）。
SEAM_MAT = "Crystal_Seam"

#: 宝石网格环带：(相对高度, 相对半径) —— 本地坐标、圆明亮式的简化剖面。
#: 台面占腰围直径 45–55%（原作规格）；冠部/亭部各占一半高度，腰围最宽。
#: 环间做**半格错位**（GEM_RING_PHASE），让相邻环的四边形扭成风筝面而不是车削圈。
GEM_RINGS = (
    (0.00, 0.07),    # 底尖（贴沙看不到，封口用）
    (0.26, 0.46),    # 亭部下圈
    (0.52, 0.94),    # 亭部上圈（近腰围）
    (0.62, 1.00),    # 腰围（最宽；冠部约占全高 1/3，同原作明亮式）
    (0.82, 0.82),    # 冠部风筝面
    (0.94, 0.64),    # 冠部星面
    (1.00, 0.53),    # 台面（平顶大面）
)

#: 逐环相位错位（单位：1/sides 圈）：0.5 = 半格。
GEM_RING_PHASE = (0.0, 0.5, 0.0, 0.5, 0.0, 0.5, 0.0)

#: 晶面棱线带宽：每个晶面朝中心收缩到 EDGE_SHRINK（在晶面平面内）。
#: 原作缝线 1 px @ 约 130 px 宽的宝石 ≈ 0.8%；本仓宝石半径 2 m、晶面中心到边约 0.5 m，
#: 收缩 4.5% ≈ 0.023 m = 1 艺术像素。再窄会碎成点线。
EDGE_SHRINK = 0.945

#: 岛上宝石数量与尺寸范围：大颗主景 6 颗 + 中颗 8 颗（1 m = 24 艺术像素）。
GEM_LAYOUT = (
    # (数量, 矮轴半径 R 范围, 高 h 范围, 是否允许躺倒)
    (6, (1.75, 2.35), (3.6, 4.8), True),
    (8, (1.15, 1.60), (2.5, 3.2), True),
)

#: 金锭 / 铁锭落点（相对岛心，米）：每处 3 块小锭。
GOLD_SPOTS = [(-2.4, -1.2), (2.0, 1.6), (0.6, 3.0)]
IRON_SPOTS = [(-1.2, 2.2), (3.0, -1.8), (-3.2, 1.0)]

#: 单位站位（相对岛心，米）：随 spots JSON 导给 Unity，宝石摆放会避开这些点。
CREW_SPOTS = [(-2.4, -1.0), (0.9, 2.2), (2.8, -2.0), (-1.2, 3.2)]


# ---------------------------------------------------------------------------
# 参考金锭：ASCII FBX 第一手解析
# ---------------------------------------------------------------------------

def _fbx_array(text, tag):
    start = text.index(tag)
    a = text.index("a:", start)
    end = text.index("}", a)
    raw = text[a + 2:end].replace("\n", " ")
    return [float(v) for v in raw.split(",") if v.strip()]


def load_ingot(path=REF_INGOT):
    """解析参考金锭：返回 (顶点表, 面表)，坐标换到 Blender Z-up、单位保持原样。"""
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        text = f.read()

    raw = _fbx_array(text, "Vertices: *")
    verts = [(raw[i], raw[i + 2], raw[i + 1]) for i in range(0, len(raw), 3)]

    indices = _fbx_array(text, "PolygonVertexIndex: *")
    faces = []
    poly = []
    for value in indices:
        index = int(value)
        if index < 0:
            poly.append(-index - 1)
            faces.append(tuple(poly))
            poly = []
        else:
            poly.append(index)
    if poly:
        raise ValueError("参考金锭的面数据没有闭合：%r" % (poly,))
    return verts, faces


# ---------------------------------------------------------------------------
# 沙滩岛（整块岛体、平顶、水线湿沙带）
# ---------------------------------------------------------------------------

def _ellipse_ring(verts, z, rx, ry, sides, phase, jitter, rng):
    ring = []
    for i in range(sides):
        angle = phase + TAU * i / sides
        r = 1.0 + rng.uniform(-jitter, jitter)
        verts.append((math.cos(angle) * rx * r, math.sin(angle) * ry * r, z))
        ring.append(len(verts) - 1)
    return ring


def _bridge(faces, lower, upper, mat_list, mat):
    n = len(lower)
    for i in range(n):
        faces.append((lower[i], lower[(i + 1) % n], upper[(i + 1) % n], upper[i]))
        mat_list.append(mat)


def _bottom_cap(verts, faces, mat_list, ring, mat):
    center = len(verts)
    verts.append((0.0, 0.0, 0.0))
    n = len(ring)
    for i in range(n):
        faces.append((center, ring[(i + 1) % n], ring[i]))
        mat_list.append(mat)


def build_sand_island(m, rng):
    """沙滩岛：海床上的整块沙岛，顶面平（可站），水线一圈湿沙（深一档）。"""
    cx, cy, top, rx, ry, sides = (ISLAND[k] for k in ("cx", "cy", "top", "rx", "ry", "sides"))
    base_z = BOTTOM_Z - 0.25
    height = top - base_z
    phase = rng.uniform(0.0, TAU)

    verts = []
    rings = (
        # (相对高度, 半径比例, 抖动, 材质)
        (0.0, 1.00, 0.05, "Beach_WetSand"),
        ((WATER_Z - base_z) / height, 0.99, 0.06, "Beach_WetSand"),
        ((WATER_Z - base_z) / height + 0.06, 0.94, 0.06, "Beach_Sand"),
        (0.55, 0.88, 0.04, "Beach_Sand"),
        (0.86, 0.82, 0.03, "Beach_Sand"),
        (1.0, 0.78, 0.02, "Beach_Sand"),
    )
    ring_ids = []
    for t, scale, jitter, _mat in rings:
        ring_ids.append(_ellipse_ring(verts, height * t, rx * scale, ry * scale,
                                      sides, phase, jitter, rng))

    # 逐带出一条 add（Mesher 按 mat 分槽）：带 = 下环 + 上环的独立顶点块。
    for i in range(len(ring_ids) - 1):
        low = [verts[j] for j in ring_ids[i]]
        high = [verts[j] for j in ring_ids[i + 1]]
        n = len(low)
        band_verts = low + high
        band_faces = [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)]
        m.add(band_verts, band_faces, at=(cx, cy, base_z),
              mat=rings[i + 1][3], smooth=False)

    # 顶面（可站）：整块平顶
    top_ring = [verts[j] for j in ring_ids[-1]]
    m.add(top_ring, [tuple(range(len(top_ring)))], at=(cx, cy, base_z),
          mat="Beach_Sand", smooth=False)

    # 底面封口（贴海床，看不到）
    bottom_ring = [verts[j] for j in ring_ids[0]]
    center = (0.0, 0.0, 0.0)
    cap_verts = bottom_ring + [center]
    n = len(bottom_ring)
    cap_faces = [(n, (k + 1) % n, k) for k in range(n)]
    m.add(cap_verts, cap_faces, at=(cx, cy, base_z), mat="Beach_WetSand", smooth=False)

    # 绕序在建模时已按「侧面朝外、顶盖朝上、底盖朝下」写好；出口禁 recalc ——
    # 顶盖是独立单面，Blender 的 recalc 会按"体积外侧"把它翻成朝下，进 Unity 被背面剔除。
    return m.to_object("Cloud_Sand_Island", recalc_normals=False)


# ---------------------------------------------------------------------------
# 刻面宝石（规则环带 + 白棱线细带 + 半透明晶面）
# ---------------------------------------------------------------------------

def _facet_with_edge(m, poly, body_mat, at, rx, ry, rz, scale):
    """一个晶面 → 外圈棱线细带（<色>_Seam） + 收缩后的内面（宝石体）。

    棱线细带与内面共面：带子在晶面外缘；内面按宝石体材质上色（不透明五档色带）。
    抛光态原作里棱线是低 alpha 的深色缝（seam_dark × seam_scale，净 alpha ≈0.07–0.13），
    本仓按像素密度取 0.20，颜色 = 宝石 deep 档。
    """
    n = len(poly)
    poly = list(poly)
    cxs = sum(p[0] for p in poly) / n
    cys = sum(p[1] for p in poly) / n
    czs = sum(p[2] for p in poly) / n
    inner = []
    for p in poly:
        inner.append((cxs + (p[0] - cxs) * EDGE_SHRINK,
                      cys + (p[1] - cys) * EDGE_SHRINK,
                      czs + (p[2] - czs) * EDGE_SHRINK))

    # 棱线细带：外圈 → 内圈
    band = poly + inner
    band_faces = [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    m.add(band, band_faces, at=at, rx=rx, ry=ry, rz=rz, scale=scale,
          mat=SEAM_MAT, smooth=False)
    # 内面
    m.add(inner, [tuple(range(n))], at=at, rx=rx, ry=ry, rz=rz, scale=scale,
          mat=body_mat, smooth=False)


def _add_facet_attributes(obj):
    """逐晶面顶点色：R = 晶面随机种子，G = 晶面面积（归一化，原作 UV2.y 的用途）。

    原作 gem.gdshader 从 UV.y / UV2.y 读这两项；FBX 只带一套 UV，改走 COLOR_0
    （Unity 侧 Mesh.colors，shader 的 COLOR 语义）。外面那层棱线带 / 轮廓壳也会
    分到值，但它们不用这支 shader，不影响。
    """
    mesh = obj.data
    attr = mesh.color_attributes.new(name="Facet", type='FLOAT_COLOR', domain='CORNER')
    areas = [p.area for p in mesh.polygons]
    max_area = max(areas) if areas else 1.0
    for p in mesh.polygons:
        seed = ((p.index * 1103515245 + 12345) & 0x7FFFFFFF) / float(0x7FFFFFFF)
        area = p.area / max_area if max_area > 0.0 else 0.0
        color = (seed, area, 0.0, 1.0)
        for loop_index in p.loop_indices:
            attr.data[loop_index].color = color
    mesh.color_attributes.active_color = attr
    mesh.color_attributes.render_color_index = 0
    mesh.update()


def build_gem(m, rng, cx, cy, base_z, radius, height, color, tilt=(0.0, 0.0)):
    """一颗刻面宝石：规则环带（台面/表冠/腰围/亭部）+ 棱线细带 + 外扩轮廓壳。

    `oval` 把圆明亮式压成**椭圆明亮式**（原作钻石 w/h≈1.50、红宝石≈1.06）：
    每颗随机取 0.80–1.00，形态不再是一排同模圆顶。
    """
    sides = rng.choice((8, 10, 10, 12))
    phase = rng.uniform(0.0, TAU)
    oval = rng.uniform(0.80, 1.0)

    rings = []
    local = []
    for ring_index, (t, r) in enumerate(GEM_RINGS):
        ring = []
        ring_phase = phase + GEM_RING_PHASE[ring_index] * TAU / sides
        for i in range(sides):
            angle = ring_phase + TAU * i / sides
            local.append((math.cos(angle) * radius * r,
                          math.sin(angle) * radius * r * oval,
                          height * t))
            ring.append(len(local) - 1)
        rings.append(ring)

    faces = []
    for band in range(len(rings) - 1):
        lo, hi = rings[band], rings[band + 1]
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((lo[i], lo[j], hi[j], hi[i]))
    # 台面封顶
    faces.append(tuple(rings[-1]))

    at = (cx, cy, base_z)
    for index, face in enumerate(faces):
        poly = [local[i] for i in face]
        # 固定间隔把环带四边形切成三角形，晶面大小错落（更像切割而非车削）。
        if len(poly) == 4 and (index + sides) % 3 == 0:
            tri_a = (poly[0], poly[1], poly[2])
            tri_b = (poly[0], poly[2], poly[3])
            _facet_with_edge(m, tri_a, color, at, tilt[0], tilt[1], 0.0, (1.0, 1.0, 1.0))
            _facet_with_edge(m, tri_b, color, at, tilt[0], tilt[1], 0.0, (1.0, 1.0, 1.0))
        else:
            _facet_with_edge(m, poly, color, at, tilt[0], tilt[1], 0.0, (1.0, 1.0, 1.0))

    # 外扩轮廓壳：整面外扩 1.045×、反转绕序（Unity 侧 Cull Back 看壳背面），
    # 颜色 = 宝石 deep 档（烘焙器给中性近黑）。原作 1.028×，按像素密度加粗。
    center_z = height * 0.5
    hull = [(x * OUTLINE_SCALE, y * OUTLINE_SCALE,
             center_z + (z - center_z) * OUTLINE_SCALE) for (x, y, z) in local]
    hull_faces = [tuple(reversed(face)) for face in faces]
    m.add(hull, hull_faces, at=at, rx=tilt[0], ry=tilt[1], rz=0.0,
          scale=(1.0, 1.0, 1.0), mat=OUTLINE_MAT, smooth=False)


# ---------------------------------------------------------------------------
# 整座岛
# ---------------------------------------------------------------------------

def build_island(rng):
    """造沙滩岛 + 宝石群 + 金/铁锭；返回 (对象表, spots 清单)。"""
    island_mesher = K.Mesher()
    objects = [build_sand_island(island_mesher, rng)]

    top = ISLAND["top"]
    top_rx = ISLAND["rx"] * 0.78
    top_ry = ISLAND["ry"] * 0.78
    spots = {
        "islands": [{
            "id": "sand", "x": ISLAND["cx"], "z": ISLAND["cy"], "top": top,
            "rx": top_rx, "ry": top_ry,
        }],
        "crew": [{
            "x": ISLAND["cx"] + dx, "z": ISLAND["cy"] + dy, "top": top,
        } for dx, dy in CREW_SPOTS],
    }

    # ---- 宝石群：随机撒在平顶内侧，避开单位站位 ----
    # 配色走「袋装洗牌」：每 6 颗把六种宝石各发一次，避免相邻同色扎堆。
    color_bag = []
    placed = []
    index = 0
    for count, radius_range, height_range, allow_fallen in GEM_LAYOUT:
        for _ in range(count):
            for _attempt in range(200):
                angle = rng.uniform(0.0, TAU)
                rr = math.sqrt(rng.uniform(0.0, 1.0)) * 0.84
                gx = ISLAND["cx"] + math.cos(angle) * top_rx * rr
                gy = ISLAND["cy"] + math.sin(angle) * top_ry * rr
                if any((gx - (ISLAND["cx"] + dx)) ** 2 + (gy - (ISLAND["cy"] + dy)) ** 2 < 2.2 ** 2
                       for dx, dy in CREW_SPOTS):
                    continue
                if all((gx - px) ** 2 + (gy - py) ** 2 > 3.2 ** 2 for px, py in placed):
                    placed.append((gx, gy))
                    break
            else:
                continue

            radius = rng.uniform(*radius_range)
            height = rng.uniform(*height_range)
            if not color_bag:
                color_bag = list(GEM_COLORS)
                rng.shuffle(color_bag)
            color = color_bag.pop()
            fallen = allow_fallen and rng.random() < 0.14
            if fallen:
                tilt = (rng.uniform(1.0, 1.4), rng.uniform(-0.3, 0.3))
                gem_base = top - 0.18
            else:
                tilt = (rng.uniform(-0.10, 0.10), rng.uniform(-0.10, 0.10))
                gem_base = top + 0.01

            gem = K.Mesher()
            build_gem(gem, rng, gx, gy, gem_base, radius, height, color, tilt=tilt)
            gem_object = gem.to_object("Crystal_Gem_%02d" % index, recalc_normals=False)
            _add_facet_attributes(gem_object)
            objects.append(gem_object)
            index += 1

    # ---- 参考金锭 / 铁锭 ----
    verts, faces = load_ingot()
    for spots_table, obj_name, mat in ((GOLD_SPOTS, "Crystal_GoldIngots", "Kit_Brass"),
                                       (IRON_SPOTS, "Crystal_IronIngots", "Kit_Iron")):
        mesher = K.Mesher()
        for dx, dy in spots_table:
            for _ in range(3):
                ox = dx + rng.uniform(-0.28, 0.28)
                oy = dy + rng.uniform(-0.24, 0.24)
                mesher.add(verts, faces,
                           at=(ISLAND["cx"] + ox, ISLAND["cy"] + oy, top + 0.01),
                           rz=rng.uniform(0.0, TAU),
                           scale=(INGOT_SCALE, INGOT_SCALE, INGOT_SCALE),
                           mat=mat, smooth=False)
        objects.append(mesher.to_object(obj_name))
    return objects, spots
