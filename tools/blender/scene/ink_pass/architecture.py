"""山门、飞栈、拱桥、水碓和塔院。有功能的地标先准落点，再画细部。"""

import random
from math import cos, sin, pi, tau, sqrt
import bmesh
import bpy
import build_ink as ink
from landscape import ROCK, finish, mesh, face, vector, spur

BUILD = [
    "Ink_StonePath",
    "Ink_Vermilion",
    "Ink_TimberDark",
    "Ink_Tiles",
    "Ink_Plaster",
    "Ink_Ochre",
    "Ink_Clay",
    "Ink_Cinnabar",
    "Ink_CliffMid",
    "Ink_CloudLight",
]
box, post = ink.add_box, ink.add_cylinder


def twig(bm, a, b, r, mat):
    ink.add_curved_branch(bm, [a, b], [r, r], 8, mat)


def place(name, bm, point, yaw=0, slots=BUILD):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    data = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(data)
    bm.free()
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    for slot in slots:
        data.materials.append(ink.get_mat(slot))
    obj.location = point
    obj.rotation_euler[2] = yaw
    return finish(obj)


def lintel(bm, x, y, z, w, mat=2):
    box(bm, (x, y, z), (w, 0.21, 0.16), mat)
    box(bm, (x, y, z - 0.15), (w * 0.8, 0.18, 0.14), 1)
    for sign in (-1, 1):
        a = x + sign * w * 0.36
        box(bm, (a, y, z - 0.33), (0.42, 0.39, 0.14), 5)
        box(bm, (a, y, z - 0.225), (0.62, 0.63, 0.12), mat)


def eaves(bm, z, r, rise, tip=0.12):
    ink.add_curved_eave_roof(bm, z, r, tip, rise, 0.31 * r, 3, 2)
    for s in (-1, 1):
        for t in (-1, 1):
            x, y = s * r * 1.12, t * r * 1.12
            # 檐角铎铃与垂脊
            twig(bm, (x, y, z + 0.31 * r), (x, y, z + 0.31 * r - 0.29), 0.024, 2)
            post(bm, (x, y, z + 0.31 * r - 0.32), 0.076, 0.15, 10, 5)
            pts = []
            for k in range(8):
                f = k / 7
                d = (r * (1 - f) + tip * f) * (1 + 0.14 * (1 - f))
                pts.append((d * s, d * t, z + rise * f**1.38 + 0.31 * r * (1 - f) ** 1.5 + 0.023))
            ink.add_curved_branch(bm, pts, [0.058] * 8, 6, 2)


def tower():
    bm = bmesh.new()
    for k in range(3):
        d = 5.2 - 0.32 * k
        box(bm, (0, 0, 0.09 + k * 0.18), (d, d, 0.18), 0)
    # 山门看去是错落的四层院塔。每级挑檐有独立飞角、矮廊、窗棂和承托。
    z = 0.54
    for floor in range(4):
        r = 1.88 - 0.235 * floor
        height = 2.45 if floor == 0 else 1.69
        box(bm, (0, 0, z + height * 0.48), (1.38 * r, 1.38 * r, height * 0.97), 4)
        box(bm, (0, 0, z + 0.14), (2.18 * r, 2.18 * r, 0.25), 2)
        for s in (-1, 1):
            for t in (-1, 1):
                post(bm, (r * s, r * t, z + height * 0.5), 0.095, height, 12, 1)
                box(bm, (r * s, r * t, z + height - 0.19), (0.38, 0.38, 0.22), 5)
            for j in range(-1, 2):
                x = j * 0.48 * r
                box(bm, (x, s * 0.73 * r, z + height * 0.53), (0.32 * r, 0.09, height * 0.55), 2)
                box(bm, (s * 0.73 * r, x, z + height * 0.53), (0.09, 0.32 * r, height * 0.55), 2)
                box(bm, (x, s * 0.76 * r, z + height * 0.53), (0.16 * r, 0.08, height * 0.42), 5)
                box(bm, (s * 0.76 * r, x, z + height * 0.53), (0.08, 0.16 * r, height * 0.42), 5)
            box(bm, (0, r * s, z + 0.52), (2 * r, 0.12, 0.11), 1)
            box(bm, (r * s, 0, z + 0.52), (0.12, 2 * r, 0.11), 1)
            box(bm, (0, r * s, z + height - 0.18), (2.16 * r, 0.19, 0.19), 1)
            box(bm, (r * s, 0, z + height - 0.18), (0.19, 2.16 * r, 0.19), 1)
        z += height
        top = r * 0.87 if floor != 3 else 0.075
        eaves(bm, z, r * 1.55, 0.92 if floor != 3 else 1.55, top)
        z += 0.94 if floor != 3 else 1.55
    post(bm, (0, 0, z + 0.67), 0.074, 1.5, 12, 2)
    for k in range(5):
        post(bm, (0, 0, z + 0.14 + k * 0.195), 0.39 - 0.052 * k, 0.1, 12, 5)
    place("Cover_Pagoda", bm, (19.1, 18, 8), -0.2)


def gate(u, v, z, angle=0):
    bm = bmesh.new()
    for s in (-1, 1):
        post(bm, (s * 2, 0, 2.12), 0.17, 4.24, 12, 1)
        box(bm, (s * 2, 0, 0.24), (0.62, 0.62, 0.49), 0)
        box(bm, (s * 2, 0, 0.51), (0.51, 0.51, 0.16), 8)
        for side in (-1, 1):
            twig(bm, (s * 2, 0, 1.57), (s * 2, side * 0.59, 0.3), 0.092, 7)
        for k in range(2):
            box(bm, (s * 2, 0, 3.54 + 0.14 * k), (0.52 + 0.24 * k, 0.5 + 0.21 * k, 0.14), 2 if k else 5)
    lintel(bm, 0, 0, 4.1, 5.9)
    box(bm, (0, 0, 3.27), (3.92, 0.18, 0.21), 7)
    box(bm, (0, -0.2, 3.6), (1.37, 0.23, 0.8), 2)
    # 题额的篆饰作为地标本身的阴刻，不充当 HUD 文本。
    for k in (-1, 0, 1):
        box(bm, (k * 0.38, -0.33, 3.58), (0.19, 0.04, 0.34), 5)
    for s in (-1, 1):
        pts = [(x * 0.72, s * 0.66, 4.22 + 0.41 * (abs(x) * 0.25) ** 3) for x in range(-4, 5)]
        ink.add_curved_branch(bm, pts, [0.102] * 9, 9, 2)
        for i in range(-9, 10):
            x = i * 0.29
            twig(
                bm,
                (x, s * 0.68, 4.22 + 0.41 * (abs(x) / 2.9) ** 3),
                (x, 0, 4.78 + 0.33 * (abs(x) / 2.9) ** 3),
                0.157,
                3,
            )
    place("Cover_Gate", bm, (u, v, z), angle)


def gallery(u, v, z, length, angle):
    bm = bmesh.new()
    span = length / 2
    box(bm, (0, 0, 0.18), (length + 0.7, 2.9, 0.38), 0)
    box(bm, (0, 0.5, 1.55), (length, 1.5, 2.5), 4)
    for i in range(6):
        x = -span + length * i / 5
        post(bm, (x, -1.13, 1.63), 0.092, 2.55, 10, 1)
        box(bm, (x, -1.13, 2.71), (0.39, 0.38, 0.3), 5)
        if i < 5:
            x += length / 10
            box(bm, (x, -0.3, 1.52), (length / 7, 0.13, 1.82), 2)
            for k in (-1, 0, 1):
                box(bm, (x + k * length / 28, -0.38, 1.6), (0.13, 0.13, 1.51), 5)
    box(bm, (0, -1.13, 2.9), (length + 1.3, 0.24, 0.25), 7)
    for i in range(41):
        f = (i - 20) / 20
        x = f * (span + 0.51)
        for s in (-1, 1):
            pts = [
                (x, s * 1.92 * k / 6, 4.14 - 1.14 * (k / 6) ** 0.68 + 0.47 * abs(f) ** 5) for k in range(7)
            ]
            ink.add_curved_branch(bm, pts, [length / 70] * 7, 6, 2 if i % 5 == 0 else 3)
    place("Cover_Store", bm, (u, v, z), angle)


def bridge(bank):
    u, v = bank.step
    top = bank.height
    if bank.kind == "arch":
        # 圆拱下方有实孔，石脊两头低挂，拱券与上方平整的可站桥面共用网格。
        bm = bmesh.new()
        a, b = -21.8, -10.2
        previous = None
        for i in range(49):
            x = a + (b - a) * i / 48
            h = 0.28 + 4.05 * (max(0, 1 - ((i - 24) / 24) ** 2) ** 0.58)
            row = [
                vector(bm, p)
                for p in [(x, v - 1.4, h), (x, v + 1.4, h), (x, v + 1.4, top), (x, v - 1.4, top)]
            ]
            if previous is None:
                face(bm, row, 8)
            else:
                for k in range(4):
                    face(bm, [previous[k - 1], previous[k], row[k], row[k - 1]], 0 if k == 3 else 8)
            previous = row
        face(bm, previous[::-1], 8)
        mesh("Bank_" + bank.name, bm, BUILD)
        bm = bmesh.new()
        for s in (-1, 1):
            for i in range(24):
                f = (i - 12) / 12
                g = (i - 11) / 12
                h1 = 0.29 + 4.05 * max(0, 1 - f * f) ** 0.58
                h2 = 0.29 + 4.05 * max(0, 1 - g * g) ** 0.58
                x1, x2 = a + (b - a) * i / 24, a + (b - a) * (i + 1) / 24
                twig(bm, (x1, v + s * 1.4, h1 + 0.16), (x2, v + s * 1.4, h2 + 0.16), 0.185, 0 if i % 3 else 4)
            for i in range(13):
                x = a + (b - a) * i / 12
                if i in (5, 6, 7):
                    continue
                box(bm, (x, v + s * 1.28, top + 0.38), (0.145, 0.145, 0.82), 1)
                box(bm, (x, v + s * 1.28, top + 0.84), (0.20, 0.20, 0.12), 5)
                if i < 12 and i != 4:
                    for dh in (0.29, 0.65):
                        box(bm, (x + 0.245 * 2, v + s * 1.28, top + dh), (0.985, 0.104, 0.093), 7)
        mesh("MoonRelief", bm, BUILD)
    else:
        a, b = -16.4, -4.5
        bm = bmesh.new()
        box(bm, ((a + b) / 2, v, top - 0.19), (b - a, 3.2, 0.38), 2)
        mesh("Bank_" + bank.name, bm, BUILD)
        bm = bmesh.new()
        for j in range(23):
            x = a + (j + 0.5) * (b - a) / 23
            box(bm, (x, v, top + 0.018), (0.478, 3.21 + 0.11 * sin(j), 0.037), 6 if j % 5 else 5)
        for s in (-1, 1):
            box(bm, ((a + b) / 2, v + s * 1.23, top - 0.36), (b - a, 0.31, 0.48), 2)
            for j in range(5):
                x = a + 0.3 + (b - a - 0.6) * j / 4
                post(bm, (x, v + s * 1.32, top * 0.5), 0.121, top + 1.25, 9, 2)
                if j > 0:
                    twig(bm, (x, v + s * 1.32, 0.1), (x - 2.7, v + s * 1.32, top - 0.47), 0.092, 6)
        mesh("WornBoards", bm, BUILD)


def wheel():
    # 暗榫轴与水磨共用同一转心，C# 只转轮体，木槽与支架留在原处。
    bm = bmesh.new()
    r = 2.95
    for side in (-0.44, 0.44):
        for i in range(28):
            a = i * tau / 28
            b = (i + 1) * tau / 28
            x, z = r * cos(a), r * sin(a)
            twig(bm, (x, side, z), (r * cos(b), side, r * sin(b)), 0.11, 2)
            if i % 2 == 0:
                twig(bm, (0, side, 0), (x, side, z), 0.074, 6)
                twig(bm, (x, -0.55, z), (x, 0.55, z), 0.19, 5)
    twig(bm, (0, -0.92, 0), (0, 0.98, 0), 0.27, 7)
    place("Waterwheel", bm, (26.9, 3.4, 3.13))
    bm = bmesh.new()
    for y in (2.67, 4.2):
        for s in (-1, 1):
            twig(bm, (26.9, y, 3.13), (26.9 + s * 1.25, y, -0.48), 0.14, 2)
        box(bm, (26.9, y, 3.13), (0.99, 0.26, 0.23), 6)
    mesh("MillStrut", bm, BUILD)


def willow(x, y, z, d, s):
    """低处的临水柳不作高松的缩略版。树根盘住岸边，长梢随风偏向峡外。"""
    bm = bmesh.new()
    rng = random.Random(413 + d)

    def draw(nodes, radii, color):
        shape = [(x + u * s * d, y + v * s, z + h * s) for u, v, h in nodes]
        ink.add_curved_branch(bm, shape, [r * s for r in radii], 7, color)

    trunk = [
        (0, 0, -0.24),
        (0.26, 0.09, 0.51),
        (0.25, -0.12, 1.08),
        (0.73, -0.2, 1.73),
        (0.9, 0.09, 2.3),
        (1.33, 0.21, 2.88),
    ]
    draw(trunk, [0.37, 0.26, 0.25, 0.19, 0.15, 0.087], 0)
    for i in range(4):
        a = i * 1.45
        draw(
            [trunk[1], (0.5 * cos(a), 0.4 * sin(a), 0.13), (0.9 * cos(a), 0.87 * sin(a), -0.085)],
            [0.13, 0.104, 0.04],
            0,
        )
    for j, (u, v, h) in enumerate(
        [
            (-0.37, 0.2, 2.76),
            (0.48, 0.8, 3.48),
            (1.53, -0.55, 3.35),
            (2.61, 0.25, 3.14),
            (2.53, -0.14, 2.26),
            (1.74, 0.66, 2.65),
        ]
    ):
        draw([trunk[3 + j % 2], (0.72 + u * 0.38, v * 0.75, h - 0.15), (u, v, h)], [0.128, 0.093, 0.044], 0)
        for k in range(7):
            a = k / 7 * tau
            u2, v2 = u + 0.58 * cos(a), v + 0.47 * sin(a)
            tall = rng.uniform(0.78, 1.9) * (1.34 if j == 4 else 1)
            draw(
                [
                    (u, v, h),
                    (u2, v2, h + 0.1),
                    (u2 + 0.18, v2 + 0.04, h - 0.14),
                    (u2 + 0.11, v2 - 0.035, h - tall * 0.48),
                    (u2 + 0.28, v2 + 0.04, h - tall * 0.81),
                    (u2 + 0.39, v2 + 0.08, h - tall),
                ],
                [0.06, 0.159, 0.157, 0.118, 0.071, 0.013],
                1 + (k + j) % 3,
            )
    mesh(
        "Willow_" + ("West" if d < 0 else "East"),
        bm,
        ["Ink_PineBark", "Ink_PineNeedles", "Ink_PineTip", "Ink_Grass"],
        True,
    )


def reeds():
    # 水口浅芦沿隙地散生，叶尖收笔，不在平台中心或桥上重复贴装饰。
    rng = random.Random(856)
    bm = bmesh.new()
    for i, (x, y, h) in enumerate(
        [
            (-20.8, 18.95, 8),
            (-18.37, 17.7, 8),
            (-22.1, 15.9, 8),
            (-5, -1.8, 3),
            (-4.16, -4.22, 3),
            (-12.45, -7.88, 1.5),
            (-15.3, -6.4, 1.5),
            (6.8, -11.22, 1),
            (16.77, -13.1, 2),
            (24.65, 7.85, 6.5),
            (-24.85, -15.62, 2.5),
            (-18, -16.1, 2.5),
            (1.58, -18.15, 2.5),
        ]
    ):
        size = rng.uniform(0.71, 1.18)
        for j in range(20):
            a = rng.uniform(-pi, pi)
            r = 0.35 * rng.random()
            u, v = x + cos(a) * r, y + sin(a) * r
            length = size * rng.uniform(0.31, 1.02)
            bend = length * (0.3 + 0.46 * rng.random())
            nodes = [
                (
                    u + cos(a) * bend * t * t + 0.08 * t,
                    v + sin(a) * bend * t,
                    h - 0.13 + length * (1.63 * t - 0.65 * t * t),
                )
                for t in (0, 0.33, 0.7, 1)
            ]
            ink.add_curved_branch(bm, nodes, [0.023, 0.064, 0.034, 0.004], 5, j % 3)
        if i % 2 == 0:
            for j in range(3):
                u, v = x + 0.23 * j, y + sin(j) * 0.12
                top = (u + 0.21, v + 0.1, h + size * (1 + 0.12 * cos(j * 4)))
                twig(bm, (u, v, h - 0.05), top, 0.022, 2)
                twig(bm, top, (top[0] + 0.12, top[1], top[2] + 0.29), 0.059, 3)
    mesh("RiverReeds", bm, ["Ink_PineTip", "Ink_Grass", "Ink_PineNeedles", "Ink_Ochre"], True)


def trees():
    # 沿崖边向水探，近景松宜低，不遮住背后的落脚面。
    pines = [
        (-34, 14.1, 7, 1.65, -1),
        (-28, 18, 7, 1.38, 1),
        (-11.8, 18.2, 7.5, 1.6, -1),
        (-35, 6.2, 6, 1.42, -1),
        (-26.55, 7.9, 5, 1.01, -1),
        (-9, 9.6, 5, 1.28, -1),
        (1, 17, 6, 1.4, 1),
        (5.3, 19, 7, 1.64, -1),
        (14.75, 17, 8, 1.31, -1),
        (21, 16.8, 8, 1.37, 1),
        (30, 10.4, 6.5, 1.61, 1),
        (35, 0.4, 4.5, 1.63, 1),
        (19, 8, 5.5, 0.99, 1),
        (2.9, 8.7, 4, 1.21, -1),
        (-4.4, -0.7, 3, 1, -1),
        (14.3, -2, 4, 1.1, 1),
        (-33, -4, 4, 1.39, -1),
        (-27, -5.6, 4, 1.06, 1),
        (-23, -9, 3, 0.92, -1),
        (-23.2, -16.7, 2.5, 1.1, -1),
        (2, -18.8, 2.5, 0.87, 1),
        (28.9, -9, 3.5, 1.19, 1),
        (-37.7, 20.8, 12.2, 1.72, -1),
        (34.55, 19.05, 8.78, 1.44, 1),
    ]
    for i, (x, y, z, f, d) in enumerate(pines):
        if i in (14, 19, 21):
            continue
        obj = ink.create_pine_tree(
            "OldPine_%02d" % i, (x, y, z), f, 22 * sin(1.1 * i), (d * (1 + 0.23 * sin(i)), -0.45)
        )
        obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
        finish(obj)
    bm = bmesh.new()
    for j, (x, y, z, h) in enumerate(
        [
            (-34, 15.8, 7, 2.7),
            (-26.2, 13, 7, 3.1),
            (-34.5, 8, 6, 2.8),
            (-9.6, 17.9, 7.5, 3.6),
            (-4.2, 8.9, 5, 2.65),
            (-1.7, 17.9, 6, 3.4),
            (11.6, 16.3, 7, 1.7),
            (23.8, 11.3, 6.5, 2.35),
            (18, 4.9, 5.5, 1.81),
            (9.7, 7, 4, 1.99),
            (-1, -5.3, 3, 1.42),
            (-31.9, -5.5, 4, 2.61),
            (-24, -6.4, 3, 1.75),
            (-13.7, -8.4, 1.5, 1.2),
            (-18.5, -17, 2.5, 1.39),
            (18.1, -11.9, 2, 2.1),
            (30, -8, 3.5, 1.67),
        ]
    ):
        spur(bm, x, y, z - 0.4, h, 1.1, 0.88, 0.45 * cos(j), j * 0.4, 76 + j)
        spur(bm, x + 0.8, y - 0.2, z - 0.28, h * 0.64, 0.6, 0.55, 0.19, -j * 0.5, 7 + j)
    mesh("Cover_Shoulder", bm, ROCK, True)
    willow(-23.55, -16.2, 2.5, -1, 1.03)
    willow(29.4, -8.1, 3.5, 1, 0.86)
    # 低矮苔根只落在岸线，给跳跃的空白自然收边。
    bm = bmesh.new()
    rng = random.Random(331)
    from layout import SHORES

    for b in SHORES:
        if b.kind != "rock":
            continue
        # 以岸长而非网格细分数决定苔簇数量。相机拉近时细轮廓不能变成一整圈串珠。
        step = max(1, len(b.ring) // 9)
        for i in range(0, len(b.ring), step):
            if rng.random() > 0.49:
                continue
            x, y = b.ring[i]
            u, v = b.ring[i - 1]
            dx, dy = b.step[0] - x, b.step[1] - y
            norm = max(1, sqrt(dx * dx + dy * dy))
            for j in range(3):
                f = rng.uniform(0.32, 0.68)
                r = rng.uniform(0.095, 0.255)
                w = 0.08 + r * 0.6
                p = (x + (u - x) * f + dx * w / norm, y + (v - y) * f + dy * w / norm, b.height - 0.036)
                ink.add_scholar_rock(bm, p, (r * 1.5, r, r * 0.56), i + j, (i + j) % 3)
    mesh("Moss", bm, ["Ink_PineTip", "Ink_Grass", "Ink_CliffLight"], True)


def pavilions():
    for i, (u, v, z, s, a) in enumerate([(-30.3, 17.3, 7, 1.49, 0.24), (33.35, 2.86, 4.5, 1.23, -0.34)]):
        for j, obj in enumerate(ink.create_scholar_pavilion((u, v, z))):
            obj.name = ("Seal_" if j else "Cover_Bellhouse_") + str(i)
            obj.rotation_euler[2] = a
            obj.scale = (s, s, s)
            if j:
                obj.location.z = z + 0.92 * s
            finish(obj)
    gate(14.7, 9.1, 5.5, 0.12)
    gallery(9.4, 19.5, 7, 7.3, -0.12)
    tower()
    wheel()
    trees()
    reeds()
