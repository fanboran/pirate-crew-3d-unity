"""斧劈皴两岸、雾峰与飞瀑。全部用第三轴为高的画幅坐标建模。"""

import math
import random
from math import sin, cos, tau
import bpy
import bmesh
from mathutils import Matrix
import build_ink as ink
from cliffs import shelf, spine as spur

ROCK = ["Ink_PaperTop", "Ink_QingLv", "Ink_CliffLight", "Ink_CliffMid", "Ink_CliffDark", "Ink_Ridge"]
ROTATION = Matrix.Rotation(math.radians(135), 4, "Z")
# 同一套原件槽位，用额外专色分开檐上瓦当、灰瓦、枯枝与远景淡墨。
ink.INK_SLOTS.update(
    {
        key: (col, 0.8)
        for key, col in {
            "Ink_Ochre": "#BD8954",
            "Ink_Tiles": "#48565A",
            "Ink_Plaster": "#E7D7BA",
            "Ink_Clay": "#965639",
            "Ink_Cinnabar": "#A04329",
            "Ink_Grass": "#98AD79",
            "Ink_Spray": "#EDEADA",
            "Ink_Wash": "#BBCCC5",
            "Ink_Distance": "#D8D9CB",
            "Ink_CloudBank": "#E5E3D6",
            "Ink_Sun": "#D96B55",
            "Ink_Pond": "#80ACAA",
            "Ink_Fall": "#DEE6D8",
            "Ink_Field": "#EDE5D4",
        }.items()
    }
)


def finish(obj):
    # FBX 子件共用场心为原点，绕场心的风、转轮等在运行时读本地坐标。
    obj.data.transform(ROTATION @ obj.matrix_basis)
    obj.matrix_basis = Matrix.Identity(4)
    return obj


def mesh(name, bm, slots, smooth=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    data = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(data)
    bm.free()
    if smooth:
        data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    for slot in slots:
        data.materials.append(ink.get_mat(slot))
    return finish(obj)


def face(bm, vs, mat):
    f = bm.faces.new(vs)
    f.material_index = mat


def vector(bm, co):
    return bm.verts.new(co)


def bluff(bank):
    return finish(shelf(bank))


def range_behind():
    # 左岸泉眼高、右岸寺背收，留中央纸白。山坳不复制成对称塔。
    bm = bmesh.new()
    for i, (u, v, top, w, d, dx) in enumerate(
        [
            (-41, 14, 7, 3, 3, 2),
            (-39, 21, 14, 4.8, 4, -1),
            (-34, 26, 23, 4.6, 4.4, 3.5),
            (-30, 22, 17, 3.6, 3.6, 1),
            (-27, 25, 15, 3.3, 3.8, 2),
            (-24, 26, 14, 3, 3, 0.1),
            (-18, 26, 13, 3.7, 3.8, -1),
            (-16, 24, 18, 3, 3, -1),
            (-13.6, 24, 14, 2.6, 3, -0.9),
            (-11.3, 24, 8, 2.5, 3, 1),
            (-37, -5, 3.8, 1.4, 2, -1.2),
            (21, 25, 11.5, 4, 4, 2.4),
            (29, 24, 16, 4.4, 3.8, 1.7),
            (32, 24, 12, 3.7, 4, 0.2),
            (34, 18, 9.7, 3.1, 3.7, 2),
            (38, 15, 11.2, 2.5, 3, -1.3),
            (40, 9, 7, 2.5, 3, 0),
            (34, -10, 4, 1.6, 1.9, 1),
            (-33, -12, 2.2, 1.8, 1.6, -0.9),
        ]
    ):
        spur(bm, u, v, -4.2, top + 4.2, w, d, dx, 0.15 * sin(i), i + 28)
        spur(
            bm,
            u + w * 0.75,
            v - d * 0.65,
            -4.2,
            (top + 4.2) * 0.69,
            w * 0.53,
            d * 0.48,
            dx * 0.7,
            -0.36,
            i + 145,
        )
    mesh("Foothills", bm, ROCK, True)
    for j, (v, key) in enumerate([(48, "Ink_Distance"), (35, "Ink_Wash")]):
        bm = bmesh.new()
        rng = random.Random(249 + j)
        for i in range(-15, 16):
            u = i * 4.7 + rng.uniform(-1, 1)
            height = rng.uniform(7, 16) + 3 * sin(i * 0.6 + j) - (5 if -13 < u < 16 else 0)
            spur(
                bm,
                u,
                v + rng.uniform(-3, 3),
                -5,
                height,
                rng.uniform(2.5, 5.5),
                2.9,
                rng.uniform(-2, 2),
                -0.1,
                32 + i * j,
                True,
            )
        mesh("FarRidge" + str(j), bm, [key], True)


def clouds():
    # 云团不能与崖顶同宽同高；雾腰透出石青崖脚，长带截断远峰。
    for i, (u, v, h, size) in enumerate(
        [
            (-31, 25, 11, 8),
            (-11, 21, 9.3, 5.4),
            (10, 25, 7.9, 8),
            (31, 23, 8.9, 10),
            (-32, -11, 0.6, 7.8),
            (27, -14, 0.28, 6.8),
            (-14, -19, 0.18, 6),
            (2, -22, 0.15, 7.5),
            (40, 3, 2, 5),
            (-42, 5, 3.3, 7),
            (-14, 32, 10, 9),
            (13, 37, 9, 10),
            (2, 36, 5, 14),
        ]
    ):
        bm = bmesh.new()
        rng = random.Random(i + 42)
        for k in range(8):
            f = (k - 3.5) / 4
            w = size * rng.uniform(0.18, 0.45)
            z = rng.uniform(0.35, 0.9) * (1 - 0.65 * abs(f))
            ink.add_scholar_rock(
                bm,
                (u + f * size, v + rng.uniform(-0.65, 0.65), h + z * 0.15),
                (w, w * 0.46, z),
                k + i,
                0 if k % 3 else 1,
                3,
            )
        mesh("Mist_%02d" % i, bm, ["Ink_CloudBank", "Ink_Spray"], True)


def cascade_lip(bank, u):
    """按真实肩线投影求出瀑源。坡顶浅水与瀑布共享第一排顶点，不穿模也不留白隙。"""
    crosses = []
    for (a, b), (c, d) in zip(bank.ring, bank.ring[1:] + bank.ring[:1]):
        if (a < u) != (c < u):
            crosses.append(b + (u - a) * (d - b) / (c - a))
    return min(crosses)


def feed_stream(bm, rows, j):
    """上游是从岩缝洇出的浅浅一笔；中央浅石留白，避免把能落脚的地方画成深水。"""
    pre = rows
    for i in range(1, 17):
        f = i / 16
        row = []
        for k, start in enumerate(rows):
            x, y, z = start.co
            t = k / (len(rows) - 1) - 0.5
            extent = {3: 4.36, 4: 2.31, 5: 2.78, 6: 1.7}[j] * (1 - 0.69 * t * t + 0.11 * sin(13 * t + j))
            bend = (-0.75 if j == 3 else 0.5) * sin(f * 2.7)
            cx = {3: -19.55, 4: -21.45, 5: 25.34, 6: 27.07}[j]
            x = (
                cx
                + (x - cx) * (1 - 0.35 * f + 0.19 * sin(4.6 * f))
                + bend * f
                + 0.07 * cos(12 * t + 19 * f) * f
            )
            y += f * extent
            row.append(vector(bm, (x, y, z - 0.015 * f + 0.007 * sin(7 * f + 6 * t) * f)))
        for k in range(1, len(rows)):
            face(bm, [pre[k - 1], pre[k], row[k], row[k - 1]], 1)
        pre = row


def river():
    # 浅水铺面和毛笔收锋形的瀑布共用物理水位，瀑纹与漂墨按世界坐标锁像素。
    bm = bmesh.new()
    q = [(-128, -128, -0.4), (128, -128, -0.4), (128, 128, -0.4), (-128, 128, -0.4)]
    face(bm, [vector(bm, p) for p in q], 0)
    mesh("River", bm, ["Ink_Field"])
    bm = bmesh.new()
    face(
        bm,
        [
            vector(
                bm,
                (
                    5 + 5.3 * cos(i * tau / 128),
                    38 + 2.65 * sin(i * tau / 128),
                    10.1 + 4.59 * sin(i * tau / 128),
                ),
            )
            for i in range(128)
        ],
        0,
    )
    mesh("SunDisk", bm, ["Ink_Sun"])
    # 井口在岩肩内，瀑流随着下落变宽，水花在崖底化为第一重流云。
    from layout import SHORES

    shores = {b.name: b for b in SHORES}
    for j, (u, v, top, w, drift, travel) in enumerate(
        [
            (-24, 23.4, 13.8, 3.8, -0.3, 3.8),
            (-22.7, 23, 13.3, 1.7, 1.2, 3.4),
            (-17.6, 21.1, 11.4, 1.8, 1, 3.5),
            (-19.1, 14.7, 8.1, 3.1, 0.4, 4.1),
            (-21.7, 15.2, 8, 1.05, -0.6, 3.5),
            (25.3, 6.18, 6.49, 1.67, 0.42, 2.7),
            (27, 5.88, 6.49, 1.05, -0.68, 2.6),
        ]
    ):
        bm = bmesh.new()
        pre = None
        shore = shores["Sluice" if j < 5 else "Monastery"] if j >= 3 else None
        lip = []
        for i in range(19):
            f = i / 18
            row = []
            for k in range(16):
                x = k / 15 - 0.5
                a = u + w * x * (0.92 + 0.47 * f) + drift * f + 0.07 * sin(k * 1.5 + f * 7)
                b = v - travel * math.sqrt(f) + 0.095 * cos(k * 1.3 + f)
                h = top - f * (top + 0.61) + 0.12 * sin(k * 0.77) * f
                if shore:
                    if not i:
                        lip.append(cascade_lip(shore, a) - 0.038)
                    b = lip[k] - travel * math.sqrt(f) + 0.046 * sin(k + 5 * f) * f
                    h += (shore.height + 0.052 - top) * (1 - f)
                row.append(vector(bm, (a, b, h)))
            if not i and shore:
                feed_stream(bm, row, j)
            if pre is not None:
                for k in range(1, len(row)):
                    face(bm, [pre[k - 1], pre[k], row[k], row[k - 1]], 0)
            pre = row
        mesh("Fall_%d" % j, bm, ["Ink_Fall", "Ink_Field"] if shore else ["Ink_Fall"], True)
        if shore:
            bm = bmesh.new()
            for k in range(8):
                x = k / 7 - 0.5
                z = w * (0.15 + 0.055 * sin(k * 3.7 + j)) + 0.076
                y = lip[round(k * 15 / 7)] - travel
                ink.add_scholar_rock(
                    bm, (u + drift + x * w * 1.29, y, -0.39), (z, 0.73 * z, z * 0.46), k + 3 * j, k % 2, 2
                )
            mesh("Froth_" + str(j), bm, ["Ink_Spray", "Ink_CloudBank"], True)
    clouds()
