# -*- coding: utf-8 -*-
"""巨宝石金币岛：金币堆岛屿 + 中央宝石板 + 6 颗巨型标准切工宝石墙。

口径：
  · 岛体 = 金币堆。核心是低模金币色山体，表面铺静态金币壳；另导出表层金币点，
    Unity 侧实例化成带 Rigidbody/BoxCollider 的物理金币。中央板浮空，板底金币不挖洞。
  · 中央板 = 16 × 10 m，台面 y=9，板底 y=7，浮在金币场上方 1 m。
  · 巨宝石 = 9–11 m 高的场景墙，不是摆件：标准圆明亮 / 祖母绿阶梯 / 梨形 / 马眼 /
    枕形 / Asscher 六种标准切工，每种不同宝石材质；按最低顶点落地并下沉 1 m 嵌入岛面。
  · 15 m 标准视角下金币直径 0.44 m（0.22 m 半径），能读出币形。

用法（仓库根）：
    B="F:/SteamLibrary/steamapps/common/Blender/blender.exe"
    "$B" -b --factory-startup -P tools/blender/scene/crystal/gem_map.py
产物：
    checkers-brawl/Assets/Art/Models/SceneKit/GemMap.fbx
    checkers-brawl/Assets/Art/Models/SceneKit/GemMap.spots.json
"""

import itertools
import json
import math
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SCENE_DIR = os.path.dirname(HERE)
CHEMPLANT_DIR = os.path.join(SCENE_DIR, "chemplant")
CLOUDSEA_DIR = os.path.join(SCENE_DIR, "cloudsea")
for path in (HERE, SCENE_DIR, CHEMPLANT_DIR, CLOUDSEA_DIR):
    if path not in sys.path:
        sys.path.insert(0, path)

import bpy  # noqa: E402

import crystal_kit as CK      # noqa: E402
import kit_common as K        # noqa: E402
import style_tokens as ST     # noqa: E402

TAU = math.tau
SEED = 20261130

#: 金币岛尺寸 / 高度：椭圆形岛，平顶 y=6，边缘落水。
#: 岛比 15 m 画面大得多：实机自由镜头会绕到巨宝石墙背面和外圈金币坡。
ISLAND_RX, ISLAND_RY = 30.0, 24.0
ISLAND_TOP = 6.0
WATER_Z = -0.4
PLATEAU_Q = 0.80

#: 中央宝石板（12 × 8 m）的半宽，金币壳避开板底。
SLAB_HALF_X, SLAB_HALF_Z = 8.0, 5.0

#: 金币尺寸：15 m 标准视角下直径 0.44 m。
COIN_R, COIN_H = 0.22, 0.07

#: 巨宝石墙：名字 / 切型 / 中心 / 半径 / 高 / 材质 / 边数 / 椭圆比。
GEMS = (
    ("GemWall_Standard", "standard", (-20.0, 8.0), 10.0, "Crystal_Ruby", 0.3),
    ("GemWall_Emerald", "emerald53", (-20.0, -8.0), 11.0, "Crystal_Emerald", -0.2),
    ("GemWall_Pear", "pear148", (0.0, -19.0), 11.0, "Crystal_Topaz", 0.6),
    ("GemWall_Marquise", "cullinan_vi91", (20.0, -8.0), 10.0, "Crystal_Sapphire", -0.5),
    ("GemWall_Cushion", "cushion85", (20.0, 8.0), 10.0, "Crystal_Amethyst", 0.1),
    ("GemWall_Asscher", "asher", (-6.0, 19.0), 9.0, "Crystal_Diamond", 0.4),
)


def smoothstep(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3.0 - 2.0 * t)


def island_height(x, y):
    """金币岛高度：中央平顶，向外缓坡落水。"""
    q = math.sqrt((x / ISLAND_RX) ** 2 + (y / ISLAND_RY) ** 2)
    if q <= PLATEAU_Q:
        return ISLAND_TOP
    t = (q - PLATEAU_Q) / (1.0 - PLATEAU_Q)
    return WATER_Z + (ISLAND_TOP - WATER_Z) * (1.0 - smoothstep(t))


def island_normal(x, y):
    """数值法线，金币贴坡。"""
    e = 0.25
    hx = island_height(x + e, y) - island_height(x - e, y)
    hy = island_height(x, y + e) - island_height(x, y - e)
    n = (-hx / (2.0 * e), -hy / (2.0 * e), 1.0)
    length = math.sqrt(sum(v * v for v in n))
    return tuple(v / length for v in n)


def under_slab(x, y, margin=0.6):
    return abs(x) < SLAB_HALF_X + margin and abs(y) < SLAB_HALF_Z + margin


# ---------------------------------------------------------------------------
# 金币岛：核心山体 + 静态金币壳
# ---------------------------------------------------------------------------

def build_coin_core():
    """低模金币色核心；Unity 侧只给它 MeshCollider，给物理金币当落脚面。"""
    m = K.Mesher()
    ring_q = (0.0, 0.30, PLATEAU_Q, 0.70, 0.85, 1.0)
    sides = 24
    rings = []
    for q in ring_q:
        ring = []
        for i in range(sides):
            a = TAU * i / sides
            x = math.cos(a) * ISLAND_RX * q
            y = math.sin(a) * ISLAND_RY * q
            z = island_height(x, y) - 0.05
            ring.append((x, y, z))
        rings.append(ring)
    verts = []
    for ring in rings:
        verts.extend(ring)
    faces = []
    for b in range(len(rings) - 1):
        lo = b * sides
        hi = (b + 1) * sides
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((lo + i, lo + j, hi + j, hi + i))
    # 顶心
    center = len(verts)
    verts.append((0.0, 0.0, ISLAND_TOP - 0.05))
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((center, j, i))
    # 底裙到水下，封底
    bottom = len(verts)
    for i in range(sides):
        a = TAU * i / sides
        verts.append((math.cos(a) * ISLAND_RX * 0.92,
                      math.sin(a) * ISLAND_RY * 0.92, -2.0))
    base_ring = len(rings) * sides - sides
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((base_ring + i, base_ring + j, bottom + j, bottom + i))
    faces.append(tuple(bottom + i for i in range(sides - 1, -1, -1)))
    m.add(verts, faces, mat="Kit_Brass", smooth=False)
    return m.to_object("CoinIslandCore", recalc_normals=False)


def build_coin_shell(rng):
    """静态金币壳：抖动网格铺满岛面（中央板下方也铺）；返回物理金币点。"""
    m = K.Mesher()
    spots = []
    spacing = 0.46
    row = 0
    y = -ISLAND_RY
    while y <= ISLAND_RY:
        x = -ISLAND_RX
        while x <= ISLAND_RX:
            q = math.sqrt((x / ISLAND_RX) ** 2 + (y / ISLAND_RY) ** 2)
            if q <= 0.99:
                z = island_height(x, y)
                if z > -0.3:
                    jx = x + rng.uniform(-0.12, 0.12)
                    jy = y + rng.uniform(-0.12, 0.12)
                    jz = island_height(jx, jy) - 0.02
                    n = island_normal(jx, jy)
                    # 小角度贴坡；平顶时也随机斜一点，币堆才有厚度和闪面。
                    rx = math.atan2(n[1], n[2]) * 0.85
                    ry = -math.atan2(n[0], n[2]) * 0.85
                    if jz > 2.8 and rng.random() < 0.35:
                        rx += rng.uniform(-0.35, 0.35)
                        ry += rng.uniform(-0.35, 0.35)
                        jz += 0.02
                    yaw = rng.uniform(0.0, TAU)
                    m.cyl(COIN_R, COIN_H, at=(jx, jy, jz), seg=12,
                          mat="Kit_Brass", rz=yaw, ry=ry, rx=rx,
                          smooth=False)
                    # 表层物理金币点：平顶/上坡，约每 5 枚取 1 枚。
                    if z > 2.6 and ((row * 7 + int(x * 3)) % 4 == 0):
                        spots.append({
                            "x": round(jx, 3), "y": round(jy, 3),
                            "z": round(jz, 3), "yaw": round(yaw, 3),
                        })
            x += spacing
        y += spacing
        row += 1

    # 第二层：平台边缘再压一层币，堆出厚度。
    for i in range(900):
        a = rng.uniform(0.0, TAU)
        q = rng.uniform(PLATEAU_Q * 0.72, 0.92)
        x = math.cos(a) * ISLAND_RX * q
        y = math.sin(a) * ISLAND_RY * q
        z = island_height(x, y) + rng.uniform(0.04, 0.12)
        yaw = rng.uniform(0.0, TAU)
        m.cyl(COIN_R, COIN_H, at=(x, y, z), seg=12,
              mat="Kit_Brass", rz=yaw,
              rx=rng.uniform(-0.35, 0.35), ry=rng.uniform(-0.35, 0.35),
              smooth=False)

    return m.to_object("CoinIslandCoins", recalc_normals=False), spots


# ---------------------------------------------------------------------------
# 巨宝石：多种标准切工
# ---------------------------------------------------------------------------

def _ring_vertices(cx, cy, base, radius, height, t, r, sides, outline, phase):
    ring = []
    for i in range(sides):
        a = phase + TAU * i / sides
        sx, sy = outline(a)
        ring.append((cx + math.cos(a) * radius * r * sx,
                     cy + math.sin(a) * radius * r * sy,
                     base + height * t))
    return ring


def _add_rings(m, rings, mat):
    verts = []
    for ring in rings:
        verts.extend(ring)
    faces = []
    sides = len(rings[0])
    for b in range(len(rings) - 1):
        lo = b * sides
        hi = (b + 1) * sides
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((lo + i, lo + j, hi + j, hi + i))
    faces.append(tuple(range((len(rings) - 1) * sides,
                            len(rings) * sides)))
    m.add(verts, faces, mat=mat, smooth=False)


def build_brilliant(m, cx, cy, base, radius, height, mat, sides=16,
                    oval=1.0, shape="round"):
    """圆/椭圆/枕形/梨形明亮式：同一套七环剖面，只换外轮廓。"""
    if shape == "oval":
        def outline(a):
            return (1.0, oval)
    elif shape == "cushion":
        def outline(a):
            s = (abs(math.cos(a)) ** 4 + abs(math.sin(a)) ** 4) ** -0.25
            return (s, s)
    elif shape == "pear":
        def outline(a):
            k = 1.0 - 0.42 * max(0.0, math.cos(a))
            return (k, k)
    else:
        def outline(a):
            return (1.0, 1.0)

    phase = 0.0
    rings = []
    for t, r in CK.GEM_RINGS:
        rings.append(_ring_vertices(cx, cy, base, radius, height, t, r,
                                    sides, outline, phase))
    _add_rings(m, rings, mat)


def build_step(m, cx, cy, base, radius, height, mat, sides=10, steps=8):
    """祖母绿阶梯切：八角轮廓 + 多层亭部/冠部台阶。"""
    # (高度比, 半径比)：底尖 → 亭部台阶 → 腰围 → 冠部台阶 → 台面
    profile = [(0.00, 0.58)]
    for i in range(steps // 2):
        profile.append((0.10 + i * (0.34 / max(1, steps // 2 - 1)),
                        0.72 + i * (0.28 / max(1, steps // 2 - 1))))
    profile.append((0.48, 1.0))
    profile.append((0.56, 1.0))
    for i in range(steps // 2):
        profile.append((0.64 + i * (0.36 / max(1, steps // 2 - 1)),
                        0.95 - i * (0.20 / max(1, steps // 2 - 1))))
    profile[-1] = (1.0, 0.74)

    def outline(a):
        return (1.0, 1.0)

    rings = []
    for t, r in profile:
        rings.append(_ring_vertices(cx, cy, base, radius, height, t, r,
                                    sides, outline, 0.0))
    _add_rings(m, rings, mat)


def build_princess(m, cx, cy, base, radius, height, mat):
    """公主方：方形轮廓 + 台面，四棱锥式冠部。"""
    sides = 4
    rings = []
    for t, r in ((0.0, 0.72), (0.55, 1.0), (0.68, 1.0), (1.0, 0.72)):
        ring = []
        for i in range(sides):
            a = math.pi / 4.0 + TAU * i / sides
            ring.append((cx + math.cos(a) * radius * r,
                         cy + math.sin(a) * radius * r,
                         base + height * t))
        rings.append(ring)
    _add_rings(m, rings, mat)


# ---------------------------------------------------------------------------
# 原作 20 切工平面表 → 凸多面体
# ---------------------------------------------------------------------------

def _repo_root():
    here = os.path.dirname(os.path.abspath(__file__))
    return os.path.abspath(os.path.join(here, *([".."] * 6)))


def _load_designs():
    candidates = (
        os.path.join(_repo_root(), "external", "宝石小工匠_files", "data", "designs.json"),
        os.path.join(_repo_root(), "external", "宝石小工匠_files", "data", "designs.json"),
    )
    for path in candidates:
        if os.path.exists(path):
            with open(path, "r", encoding="utf-8") as f:
                return json.load(f)
    raise RuntimeError("找不到 designs.json（external/宝石小工匠_files/data/designs.json）")


DESIGNS = _load_designs()


def _solve3(rows):
    a, b, c = rows
    det = (a[0] * (b[1] * c[2] - b[2] * c[1])
           - a[1] * (b[0] * c[2] - b[2] * c[0])
           + a[2] * (b[0] * c[1] - b[1] * c[0]))
    if abs(det) < 1e-9:
        return None
    inv = (
        ((b[1] * c[2] - b[2] * c[1]) / det, (a[2] * c[1] - a[1] * c[2]) / det,
         (a[1] * b[2] - a[2] * b[1]) / det),
        ((b[2] * c[0] - b[0] * c[2]) / det, (a[0] * c[2] - a[2] * c[0]) / det,
         (a[2] * b[0] - a[0] * b[2]) / det),
        ((b[0] * c[1] - b[1] * c[0]) / det, (a[1] * c[0] - a[0] * c[1]) / det,
         (a[0] * b[1] - a[1] * b[0]) / det),
    )
    return tuple(sum(inv[i][j] * rows[j][3] for j in range(3)) for i in range(3))


def _plane_points(planes):
    points = []
    for i, j, k in itertools.combinations(range(len(planes)), 3):
        p = _solve3((planes[i], planes[j], planes[k]))
        if p is None:
            continue
        if all(p[0] * q[0] + p[1] * q[1] + p[2] * q[2] <= q[3] + 1e-7 for q in planes):
            if not any(abs(p[0] - u[0]) < 1e-6 and abs(p[1] - u[1]) < 1e-6
                       and abs(p[2] - u[2]) < 1e-6 for u in points):
                points.append(p)
    return points


def build_design_gem(m, key, cx, cy, base_z, height, mat, yaw):
    """designs.json 的晶面半空间求交 → 真正的标准切工多面体。"""
    data = DESIGNS[key]
    planes = [tuple(p) for p in data["planes"]]
    pts = _plane_points(planes)
    if len(pts) < 8:
        raise RuntimeError("切工 %s 求交顶点不足：%d" % (key, len(pts)))

    # 设计坐标 Y 向上 → Blender Z 向上：(x, y, z) -> (x, -z, y)
    bl = [(p[0], -p[2], p[1]) for p in pts]
    zmin = min(p[2] for p in bl)
    zmax = max(p[2] for p in bl)
    scale = height / max(zmax - zmin, 1e-5)
    cyaw, syaw = math.cos(yaw), math.sin(yaw)
    world = []
    for x, y, z in bl:
        x *= scale
        y *= scale
        z = (z - zmin) * scale
        world.append((cx + x * cyaw - y * syaw,
                      cy + x * syaw + y * cyaw,
                      base_z + z))

    def dot(a, b):
        return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]

    def cross(a, b):
        return (a[1] * b[2] - a[2] * b[1],
                a[2] * b[0] - a[0] * b[2],
                a[0] * b[1] - a[1] * b[0])

    def norm(v):
        l = math.sqrt(dot(v, v))
        return (v[0] / l, v[1] / l, v[2] / l)

    faces = []
    seen = set()
    for plane in planes:
        n = (plane[0], plane[1], plane[2])
        d = plane[3]
        idx = [i for i, p in enumerate(pts)
               if abs(dot(n, p) - d) < 1e-5]
        if len(idx) < 3:
            continue
        key_idx = tuple(sorted(idx))
        if key_idx in seen:
            continue
        seen.add(key_idx)
        center = (sum(pts[i][0] for i in idx) / len(idx),
                  sum(pts[i][1] for i in idx) / len(idx),
                  sum(pts[i][2] for i in idx) / len(idx))
        up = (0.0, 1.0, 0.0) if abs(n[1]) < 0.9 else (1.0, 0.0, 0.0)
        u = norm(cross(n, up))
        v = norm(cross(n, u))
        idx.sort(key=lambda i: math.atan2(
            dot((pts[i][0] - center[0], pts[i][1] - center[1], pts[i][2] - center[2]), v),
            dot((pts[i][0] - center[0], pts[i][1] - center[1], pts[i][2] - center[2]), u)))
        p0 = pts[idx[0]]
        p1 = pts[idx[1]]
        p2 = pts[idx[2]]
        poly_n = norm(cross((p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]),
                            (p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2])))
        face = tuple(idx if dot(poly_n, n) >= 0 else reversed(idx))
        faces.append(face)

    m.add(world, faces, at=(0.0, 0.0, 0.0), mat=mat, smooth=False)


def build_giant_gems():
    objects = []
    for name, key, (cx, cy), height, mat, yaw in GEMS:
        m = K.Mesher()
        base = island_height(cx, cy) - 1.0
        build_design_gem(m, key, cx, cy, base, height, mat, yaw)
        obj = m.to_object(name, recalc_normals=False)
        CK._add_facet_attributes(obj)
        objects.append(obj)
    return objects


# ---------------------------------------------------------------------------
# 巨宝石重力落定：Blender 刚体模拟，结果直接烘进对象变换
# ---------------------------------------------------------------------------

def _select_only(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def _add_passive(obj, shape):
    _select_only(obj)
    bpy.ops.rigidbody.object_add(type='PASSIVE')
    rb = obj.rigid_body
    rb.collision_shape = shape
    rb.friction = 0.95
    rb.restitution = 0.0


def settle_giant_gems(gems, core, rng, frames=0):
    """巨宝石是场景墙，不做自由滚石：只按最低顶点落地，并下沉 0.8 m 嵌入岛面。

    自由刚体模拟会让 10 m 级宝石滚出岛/翻倒，墙的布局就没了；这里保留
    “重力落定”的落点判据（最低点贴岛面），但锁死朝向。金币/锭/碎宝石的
    自由落定交给 Unity 物理；巨宝石按地形件处理。
    """
    for obj in gems:
        # 把原点挪到包围盒中心，FBX 里是一个干净的、可复位的物体变换。
        _select_only(obj)
        bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
        zmin = min((obj.matrix_world @ v.co).z for v in obj.data.vertices)
        x, y = obj.location.x, obj.location.y
        surface = island_height(x, y)
        obj.location.z += (surface - 0.8) - zmin
        bottom = min((obj.matrix_world @ v.co).z for v in obj.data.vertices)
        print("SETTLED", obj.name,
              "x=%.3f y=%.3f z=%.3f" % (obj.location.x, obj.location.y, obj.location.z),
              "bottom=%.3f surface=%.3f" % (bottom, surface), flush=True)
    return gems

def main():
    K.reset_scene()
    rng = random.Random(SEED)

    core = build_coin_core()
    coins, spots = build_coin_shell(rng)
    gems = build_giant_gems()
    settle_giant_gems(gems, core, random.Random(SEED + 7))

    fbx_dir = os.path.join("checkers-brawl", "Assets", "Art", "Models", "SceneKit")
    os.makedirs(fbx_dir, exist_ok=True)
    fbx = os.path.join(fbx_dir, "GemMap.fbx")
    ST.export_fbx([core, coins] + gems, fbx, bake_space_transform=True)
    print("FBX", fbx, flush=True)

    payload = {
        "slab": {
            "x": 0.0, "z": 0.0, "plateauTop": ISLAND_TOP,
            "halfX": SLAB_HALF_X, "halfZ": SLAB_HALF_Z,
        },
        "coinPhysics": spots,
        "gemWalls": [
            {"name": name, "x": x, "z": z, "cut": key, "height": h, "mat": mat}
            for name, key, (x, z), h, mat, yaw in GEMS
        ],
    }
    spots_path = os.path.join(fbx_dir, "GemMap.spots.json")
    with open(spots_path, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, indent=1)
    print("SPOTS", spots_path, "coins", len(spots), flush=True)
    print("GEM_MAP_OK", flush=True)


if __name__ == "__main__":
    main()
