"""塔背泉路：石屏聚水、挑槽偏击、兜轮泄水；四段用相连的水色而不是平行白瀑。"""

from math import cos, sin, sqrt, tau, pi
import bmesh
import bpy
from mathutils import Vector
import build_ink as ink
from landscape import finish, mesh, spur, ROCK, ROTATION

AXLE = (26.9, 3.4, 3.13)
RADIUS = 2.95
SCOOPS = 14
RUN = [
    (29.87, 11.65, 6.61, 0.78),
    (29.02, 10.97, 6.60, 0.81),
    (27.39, 10.5, 6.583, 1.11),
    (26.84, 9.75, 6.568, 1.02),
    (26.39, 8.45, 6.551, 0.64),
    (25.88, 7.4, 6.532, 0.57),
    (25.85, 6.38, 6.536, 0.57),
    (25.81, 5.94, 6.524, 0.572),
    (25.76, 5.15, 6.452, 0.57),
    (25.74, 3.94, 6.361, 0.59),
]
STRIKE_X = 25.56
STRIKE_Z = AXLE[2] + sqrt(RADIUS**2 - (AXLE[0] - STRIKE_X) ** 2)
IMPACT = (STRIKE_X, AXLE[1], STRIKE_Z)
ink.INK_SLOTS.update(
    {
        "Ink_SpringRun": ("#599E9B", 0.8),
        "Ink_SpringJet": ("#64ADAA", 0.8),
        "Ink_SpringTail": ("#6CA7A2", 0.8),
        "Ink_SpringFoam": ("#91B6AC", 0.8),
    }
)
WOOD = ["Ink_TimberDark", "Ink_Clay", "Ink_Ochre", "Ink_StonePath", "Ink_CliffMid"]


def pivot(obj, point):
    """只转到轮毂或溅点，不绕关卡中心转。"""
    pivot_world = ROTATION @ Vector(point)
    for v in obj.data.vertices:
        v.co -= pivot_world
    obj.location = pivot_world
    return obj


def curve(points, steps):
    pts = [Vector(p) for p in points]
    for i in range(len(pts) - 1):
        a, b, c, d = pts[max(0, i - 1)], pts[i], pts[i + 1], pts[min(i + 2, len(pts) - 1)]
        for j in range(steps):
            t = j / steps
            yield tuple(
                0.5
                * (
                    (2 * b)
                    + (c - a) * t
                    + (2 * a - 5 * b + 4 * c - d) * t * t
                    + (3 * b - a - 3 * c + d) * t * t * t
                )
            )
    yield points[-1]


def ribbon(name, path, slot, *, sheet="floor", width_axis=None, bank=0.0):
    """每束都是从上游展开的真网格；宽边和下行距离供水纹随河道推进。"""
    points = list(curve(path, 9))
    rows = []
    uv = []
    faces = []
    length = 0
    n = 12
    for i, (x, y, z, w) in enumerate(points):
        f = i / max(len(points) - 1, 1)
        p = Vector((x, y, z))
        if i:
            length += (p - Vector(points[i - 1][:3])).length
        tangent = Vector(points[min(i + 1, len(points) - 1)][:3]) - Vector(points[max(0, i - 1)][:3])
        if width_axis:
            axis = Vector(width_axis)
        else:
            axis = Vector((tangent.y, -tangent.x, 0)).normalized()
        for j in range(n + 1):
            u = j / n
            side = u - 0.5
            r = 1 + bank * sin(11 * f + 1.4) * cos(3 * side) + 0.05 * sin(f * 29 + u * 11) * sin(pi * f)
            pos = p + axis * (w * side * r)
            detail = 0.018 * cos(u * 7 + f * 32) * sin(pi * f)
            if sheet == "jet":
                pos.y += detail
            else:
                pos.z += detail * 0.28
            rows.append(tuple(pos))
            uv.append((u, length))
        if i:
            s = i * (n + 1)
            for j in range(n):
                k = s + j
                faces.append((k - (n + 1), k - n, k + 1, k))
    data = bpy.data.meshes.new(name + "_Mesh")
    data.from_pydata(rows, [], faces)
    data.materials.append(ink.get_mat(slot))
    tex = data.uv_layers.new(name="Flow")
    tex.data.foreach_set("uv", [c for poly in faces for q in poly for c in uv[q]])
    data.polygons.foreach_set("use_smooth", [True] * len(faces))
    data.update()
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    return finish(obj)


def claw_boulder():
    bm = bmesh.new()
    for j, (x, y, z, h, w, d, lean) in enumerate(
        [
            (30.75, 11.83, 6.31, 2.96, 1.28, 0.84, 0.58),
            (29.74, 12.15, 6.35, 2.17, 0.89, 1.1, -0.37),
            (31.67, 12.42, 6.31, 2.28, 0.83, 0.59, 0.44),
            (30.93, 10.99, 6.44, 0.87, 0.5, 0.47, -0.15),
            (29.38, 11.43, 6.37, 0.91, 0.53, 0.38, -0.12),
        ]
    ):
        spur(bm, x, y, z, h, w, d, lean, j * 0.49, 89 + j * 27)
    mesh("SpringRock", bm, ROCK, True)
    # 嘴藏在低岩肩后面，顺着石槽的浅水接上挑槽，不是从台边平白挂下。
    ribbon(
        "MillSource",
        [
            (30.28, 12.09, 7.69, 0.11),
            (30.09, 11.84, 7.42, 0.29),
            (29.92, 11.68, 6.81, 0.4),
            (29.87, 11.64, 6.622, 0.79),
        ],
        "Ink_SpringJet",
        sheet="jet",
        width_axis=(1, 0, 0),
        bank=0.09,
    )


def chute():
    bm = bmesh.new()
    widths = []
    for i, p in enumerate(list(curve(RUN[4:], 7))):
        x, y, z, w = p
        if i < 6:
            continue
        stock = w * 0.5 + 0.096
        widths.append((x, y, z - 0.042, stock))
    for side in (-1, 1):
        pts = [(x + side * w, y, z + 0.115) for x, y, z, w in widths]
        ink.add_curved_branch(bm, pts, [0.096] * len(pts), 7, 1)
        trim = [(x + side * (w + 0.055), y + 0.022, z + 0.02) for x, y, z, w in widths]
        ink.add_curved_branch(bm, trim, [0.069] * len(trim), 6, 0)
    for x, y, z, w in widths[::2]:
        ink.add_box(bm, (x, y, z - 0.034), (2 * w, 0.315, 0.065), 0 if y < 5.1 else 1)
    for i, y in enumerate((6.71, 5.89, 5.04, 4.24)):
        x = 25.75 + 0.09 * (y - 4.24) / 2.47
        z = 6.38 + 0.124 * (y - 4.24) / 2.47
        ink.add_box(bm, (x, y, z - 0.14), (1.16, 0.22, 0.19), 2 if i % 2 else 0)
        if i < 3:
            for side in (-1, 1):
                ink.add_curved_branch(
                    bm,
                    [(x + side * 0.58, y + 0.96, z - 0.63), (x + side * 0.45, y, z - 0.15)],
                    [0.102, 0.093],
                    7,
                    0,
                )
    # 洞口两块水蚀过的短牵石抱住木槽；装置的中段留出空弓让来水和轮叶同时可见。
    for side in (-1, 1):
        ink.add_box(bm, (25.84 + side * 0.56, 6.78, 6.54), (0.39, 1.21, 0.16), 3)
    mesh("MillChute", bm, WOOD)


def wheel():
    bm = bmesh.new()
    # 双轮箍、木辐和灌水斗共用真实轴心。斗横跨两轮箍，侧板和槽底能接住白水。
    for side in (-0.48, 0.48):
        pts = [(RADIUS * cos(i * tau / 80), side, RADIUS * sin(i * tau / 80)) for i in range(81)]
        ink.add_curved_branch(bm, pts, [0.119] * len(pts), 8, 0)
        pts = [(2.735 * cos(i * tau / 80), side, 2.735 * sin(i * tau / 80)) for i in range(81)]
        ink.add_curved_branch(bm, pts, [0.075] * len(pts), 7, 1)
    for j in range(SCOOPS):
        a = j * tau / SCOOPS
        radial = Vector((cos(a), 0, sin(a)))
        tangent = Vector((-sin(a), 0, cos(a)))

        def place(t, y, r):
            return r * radial + t * tangent + Vector((0, y, 0))

        for side in (-0.46, 0.46):
            ink.add_curved_branch(
                bm,
                [place(0.02, side, 0.2), place(-0.027, side, 1.5), place(0, side, 2.97)],
                [0.117, 0.083, 0.073],
                8,
                1,
            )
            jewel = [place(-0.16, side, 3.075), place(0.01, side, 3.104), place(0.10, side, 2.76)]
            ink.add_curved_branch(bm, jewel, [0.064, 0.06, 0.039], 7, 2)
        profile = [
            (-0.168, 3.083),
            (-0.192, 3.014),
            (-0.15, 2.87),
            (-0.046, 2.73),
            (0.12, 2.661),
            (0.27, 2.642),
        ]
        for row in (0, 1):
            side = -0.5 if not row else 0.5
            verts = [bm.verts.new(place(t, side, r)) for t, r in profile]
            back = [bm.verts.new(place(t, side + 0.051 * (1 - 2 * row), r - 0.072)) for t, r in profile]
            f = bm.faces.new(verts + back[::-1])
            f.material_index = 2 if j % 3 == 0 else 1
        for (t, r), (u, s) in zip(profile, profile[1:]):
            vs = [
                bm.verts.new(place(t, -0.49, r)),
                bm.verts.new(place(t, 0.49, r)),
                bm.verts.new(place(u, 0.49, s)),
                bm.verts.new(place(u, -0.49, s)),
            ]
            f = bm.faces.new(vs)
            f.material_index = 2 if r > 2.99 or (j % 3 == 1 and s < 2.8) else 1
    ink.add_curved_branch(bm, [(0, -1.03, 0), (0, 1.01, 0)], [0.257, 0.257], 16, 0)
    for side in (-0.58, 0.58):
        ink.add_curved_branch(bm, [(0, side - 0.085, 0), (0, side + 0.085, 0)], [0.43, 0.43], 14, 2)
    obj = mesh("Waterwheel", bm, WOOD, True)
    obj.location = ROTATION @ Vector(AXLE)
    bm = bmesh.new()
    for y in (2.57, 4.21):
        for sign in (-1, 1):
            ink.add_curved_branch(bm, [(26.9, y, 3.13), (26.9 + sign * 1.26, y, -0.52)], [0.151, 0.15], 8, 0)
        ink.add_box(bm, (26.9, y, 3.13), (0.96, 0.28, 0.29), 1)
        ink.add_box(bm, (26.9, y, 3.34), (0.61, 0.295, 0.127), 2)
    mesh("MillStrut", bm, WOOD)


def air_and_tail():
    x, y, z = IMPACT
    ribbon(
        "MillJet",
        [
            RUN[-1],
            (25.73, 3.73, 6.29, 0.568),
            (25.685, 3.55, 6.124, 0.55),
            (25.61, 3.434, 5.969, 0.517),
            (x, y, z, 0.382),
        ],
        "Ink_SpringJet",
        sheet="jet",
        width_axis=(-1, 0.028, 0),
        bank=0.039,
    )

    bm = bmesh.new()
    for k, (dx, dy, dz, s) in enumerate(
        [
            (-0.01, -0.03, 0.075, 0.15),
            (0.16, -0.02, 0.16, 0.136),
            (-0.17, -0.06, 0.16, 0.15),
            (-0.31, -0.12, 0.17, 0.125),
            (-0.44, -0.2, 0.127, 0.092),
            (-0.35, 0.065, 0.26, 0.077),
            (0.24, -0.135, 0.23, 0.071),
            (0.04, -0.33, 0.074, 0.091),
        ]
    ):
        ink.add_scholar_rock(bm, (x + dx, y + dy, z + dz), (1.6 * s, 0.69 * s, 0.49 * s), 50 + k, k % 2, 3)
    pivot(mesh("MillImpact", bm, ["Ink_SpringFoam", "Ink_SpringJet"], True), IMPACT)

    ribbon(
        "MillDripNear",
        [
            (25.35, 3.042, 5.49, 0.163),
            (24.96, 2.92, 4.9, 0.3),
            (24.88, 2.85, 4.06, 0.37),
            (25.23, 2.69, 2.61, 0.38),
            (25.9, 2.49, 0.82, 0.37),
            (26.37, 2.37, -0.375, 0.54),
        ],
        "Ink_SpringFoam",
        sheet="jet",
        width_axis=(1, 0.1, 0),
        bank=0.12,
    )
    ribbon(
        "MillDripFar",
        [
            (25.37, 3.54, 5.47, 0.151),
            (24.84, 3.55, 4.61, 0.232),
            (24.76, 3.67, 3.43, 0.32),
            (25.22, 3.57, 2.29, 0.25),
            (25.91, 3.39, 0.61, 0.41),
            (26.55, 3.19, -0.373, 0.53),
        ],
        "Ink_SpringFoam",
        sheet="jet",
        width_axis=(1, 0.13, 0),
        bank=0.11,
    )
    # 旋轮下游的水色沿崖沟转弯，离开夹岸后才淡出。在场心湖里不加第二圈白带。
    ribbon(
        "MillTailwater",
        [
            (26.31, 2.63, -0.371, 0.86),
            (26.7, 1.35, -0.369, 1.28),
            (26.95, -0.3, -0.368, 1.66),
            (27.55, -2.72, -0.367, 1.86),
            (26.72, -4.6, -0.368, 1.92),
            (23.61, -5.93, -0.369, 1.64),
            (21.34, -8.38, -0.372, 0.83),
            (21.27, -11.5, -0.374, 0.24),
        ],
        "Ink_SpringTail",
        bank=0.17,
    )


def spring_mill():
    claw_boulder()
    ribbon("MillHeadwater", RUN, "Ink_SpringRun", bank=0.138)
    chute()
    wheel()
    air_and_tail()
