"""《千嶂飞练》：顺水而下绘制两岸折崖。u 是画幅向右、v 是入画方向，单位为米。"""

import json
from math import sqrt, sin, hypot
from pathlib import Path
from dataclasses import dataclass

ASSETS = Path(__file__).resolve().parents[4] / "checkers-brawl" / "Assets"
C = 40
KEY = "ink_pass"


def world(u, v):
    return (-(u + v) / sqrt(2), (u - v) / sqrt(2))


def position(u, v):
    return [round(C + x, 3) for x in world(u, v)]


def area(poly):
    return sum(x * b - y * a for (x, y), (a, b) in zip(poly, poly[1:] + poly[:1])) / 2


def inside(p, poly):
    x, y = p
    return (
        sum(
            1
            for (a, b), (c, d) in zip(poly, poly[1:] + poly[:1])
            if (b > y) != (d > y) and x < a + (c - a) * (y - b) / (d - b)
        )
        % 2
    )


@dataclass
class Reach:
    name: str
    height: float
    step: tuple
    ring: list
    kind: str


SHORES = []


def contour(points):
    """长边保留整笔刀锋，短边破形；桥端靠岸一侧不切出缺口。"""
    fixed = {
        (-21.8, 3.6),
        (-21.8, 6.4),
        (-10.2, 3.6),
        (-10.2, 6.4),
        (-16.4, -16.6),
        (-16.4, -13.4),
        (-4.5, -17.7),
        (-4.5, -12.7),
    }

    def corner(a, b, c):
        x, y = b

        def rest(p):
            dx, dy = p[0] - x, p[1] - y
            return hypot(dx, dy), dx, dy

        l1, dx, dy = rest(a)
        l2, ex, ey = rest(c)
        trim = min(0.35 * min(l1, l2), 1.04 + 0.37 * sin(x * 2.1 + y)) if b not in fixed else 0
        if not trim:
            return [b]
        start = (x + dx * trim / l1, y + dy * trim / l1)
        end = (x + ex * trim / l2, y + ey * trim / l2)
        n = max(3, int(12 * trim))
        return [
            tuple(start[k] * (1 - t) ** 2 + 2 * b[k] * (1 - t) * t + end[k] * t * t for k in range(2))
            for t in [i / n for i in range(n + 1)]
        ]

    pieces = [corner(points[i - 1], p, points[(i + 1) % len(points)]) for i, p in enumerate(points)]
    ring = []
    for i, c in enumerate(pieces):
        a = pieces[i - 1][-1]
        b = c[0]
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = hypot(dx, dy)
        n = max(2, round(length / 0.155))
        line = a[0] == b[0] and a in fixed and b in fixed
        for k in range(1, n):
            t = k / n
            u, v = a[0] + dx * t, a[1] + dy * t
            d = (
                0
                if line
                else sin(t * 3.14159265) ** 1.5
                * (
                    0.148 * sin(u * 0.98 + v * 1.61)
                    + 0.056 * sin(4.57 * u - 2.71 * v)
                    + 0.021 * sin(6.43 * u + 8.77 * v)
                )
            )
            ring.append((u + d * dy / length, v - d * dx / length))
        ring.extend(c)
    return ring


def bank(name, top, step, ring, kind="rock"):
    if area(ring) < 0:
        ring.reverse()
    if kind == "rock":
        ring = contour(ring)
    assert inside(step, ring), (name, step)
    assert all(0 < x < 2 * C for p in ring for x in position(*p)), name
    SHORES.append(Reach(name, top, step, ring, kind))


# 左上白练源头：沿瀑后高栈绕行，或抢前沿单拱桥。两个高度之间留出朝向观众的水口。
bank(
    "Hermitage",
    7,
    (-29, 14),
    [
        (-35, 13),
        (-33, 11),
        (-28, 10),
        (-25, 12),
        (-25, 16),
        (-26, 19),
        (-30, 21),
        (-34, 18),
        (-33.5, 16),
        (-36, 15),
    ],
)
bank("Sluice", 8, (-20, 17), [(-23.2, 15.5), (-20, 14), (-17.4, 15.5), (-16.5, 18.5), (-20, 20), (-24, 18.5)])
bank(
    "Scroll",
    7.5,
    (-11, 16),
    [(-15.6, 14), (-13, 12.7), (-8, 13.6), (-5, 17.5), (-7, 20.5), (-11, 21), (-14, 18)],
)
bank("Bell", 6, (-32, 6), [(-37, 6), (-35, 3), (-32.5, 2), (-28.5, 3.5), (-27, 8.5), (-31, 9.8), (-35, 10.2)])
bank(
    "Abbot",
    5,
    (-25, 5),
    [
        (-28, 2),
        (-24, 0),
        (-22.5, 1),
        (-21.8, 3.6),
        (-21.8, 6.4),
        (-21.5, 8.4),
        (-24.5, 10),
        (-26.2, 8),
        (-26.5, 5),
        (-28, 3),
    ],
)
bank("MoonBridge", 5, (-16, 5), [(-21.8, 3.6), (-10.2, 3.6), (-10.2, 6.4), (-21.8, 6.4)], "arch")
bank(
    "CliffGate",
    5,
    (-7, 6),
    [(-10.2, 3.6), (-7, 1), (-3, 3), (-2.8, 8), (-4.4, 11), (-9, 12), (-11, 10), (-10.2, 6.4)],
)
# 右岸从深处寺墙走到近处断面；一整片主脊前缘连续三折，不作环形平台。
bank("Inkstone", 6, (-1, 15), [(-5, 13), (-2, 10.5), (2, 11), (4, 15), (2, 18), (-2, 20), (-4.2, 17)])
bank(
    "Scriptorium", 7, (8, 16), [(3.3, 11.8), (8.5, 11), (12.8, 14), (14, 19), (10, 21), (5.4, 20), (4.8, 15)]
)
bank(
    "Pagoda",
    8,
    (18, 15),
    [(13.6, 13), (17, 11.5), (22.5, 13.8), (24, 16), (22.5, 19.5), (19.8, 20.5), (14.8, 19.3)],
)
bank(
    "Monastery",
    6.5,
    (26.5, 10),
    [(21.5, 8.5), (25.5, 6), (31, 5.5), (33.5, 8.5), (30, 12.5), (26, 14.5), (23.5, 12)],
)
bank("Incense", 5.5, (16, 7), [(11.6, 9), (13, 5), (16.5, 2.6), (21, 4), (20, 9), (17, 10.5), (13.2, 11.8)])
bank(
    "Brush",
    4,
    (5, 6),
    [(-2, 3.2), (1, 2), (5, 3), (8, 2.6), (11, 6), (10.5, 9), (7.5, 10), (1, 9.8), (-1.5, 7.8)],
)
bank(
    "Peninsula",
    3,
    (1, -2),
    [(-6, -3.4), (-4, -5.3), (0, -6.5), (5.8, -5.8), (7, -3.5), (5.4, 1.4), (1, 1), (-3, 1.5), (-6, -0.3)],
)
bank(
    "Stele", 4, (11, -1), [(7.8, -3), (10, -5.2), (15, -4.3), (15.8, -0.5), (13.8, 3.4), (9.9, 1.5), (7, 0.6)]
)
bank(
    "Mill",
    3,
    (22, -0.5),
    [
        (17.2, -3),
        (22.5, -5.8),
        (25.7, -3.36),
        (24.85, 0.73),
        (23.15, 1.44),
        (22.51, 4.89),
        (21.5, 3),
        (17.6, 1.5),
    ],
)
bank(
    "Clapper",
    4.5,
    (32, 1),
    [
        (29.68, 1.27),
        (29.1, -0.6),
        (31.3, -4),
        (35.2, -3.4),
        (37, 1.4),
        (34.6, 5.5),
        (31.4, 4.7),
        (30.84, 1.63),
    ],
)
# 近岸翻过两处裂隙，南面的栈桥是被逼退后能接住落点的低位反向路。
bank(
    "Pines",
    4,
    (-30, -4),
    [(-35, -1.5), (-33.2, -6), (-30, -8.5), (-26.3, -6.2), (-25.2, -2.6), (-29, 0.7), (-33, 0.5)],
)
bank("Buttress", 3, (-22, -7), [(-25.4, -6), (-23, -10.8), (-18, -10.4), (-16.8, -7), (-20.2, -3), (-24, -3)])
bank("Reed", 1.5, (-13, -6), [(-16, -5), (-15.6, -7.7), (-12, -9.4), (-8, -7.8), (-7.8, -5), (-11, -3.6)])
bank("Ford", 3, (-14, 0.3), [(-16, -0.6), (-14.8, -1.6), (-12.2, -1), (-11.7, 0.9), (-13.6, 2.1), (-16, 1.3)])
bank(
    "Landing",
    2.5,
    (-21, -15),
    [(-26, -14), (-23.2, -18), (-18.2, -19), (-16.4, -16.6), (-16.4, -13.4), (-17.6, -11.6), (-22, -12)],
)
bank("Jetty", 2.5, (-10, -15), [(-16.4, -16.6), (-4.5, -16.6), (-4.5, -13.4), (-16.4, -13.4)], "trestle")
bank(
    "Turn",
    2.5,
    (-1, -15),
    [(-4.5, -17.7), (-2, -19.5), (2.2, -20.8), (4.5, -17.5), (2.4, -13.5), (-2, -11), (-4.5, -12.7)],
)
bank("Weir", 1, (8, -11), [(5.8, -11.4), (6.5, -13.1), (9, -12.8), (10.4, -10.5), (8.2, -8.6), (6.1, -9.5)])
bank(
    "Steps",
    2,
    (16, -10),
    [(12.7, -9), (13, -12.8), (17, -14), (20.8, -11.6), (20.2, -7.2), (17.5, -5.9), (14.5, -6.8)],
)
bank(
    "Watch",
    3.5,
    (25, -9),
    [(21.7, -11.5), (23.6, -14), (27, -13.6), (30.6, -10), (31.8, -6), (28.8, -4), (25.5, -6.6), (22, -6.9)],
)

# 棋子席位与地貌 step 分开；后者仍是造景与跨峡路径的基准，不挪山、桥与水碓。
# 同序红/蓝是桥头、高脊、中腹宽面、低栈。对侧来向应至少留一侧连续退地，
# 不是把棋子都塞向不可交战的后场。
SPAWNS = (
    ("Abbot", (-22.5, 5.0)),
    ("CliffGate", (-7.0, 5.0)),
    ("Scroll", (-11.5, 15.0)),
    ("Scriptorium", (7.0, 14.5)),
    ("Peninsula", (2.5, -2.0)),
    ("Brush", (2.5, 6.0)),
    ("Turn", (0.0, -15.5)),
    ("Steps", (14.5, -9.0)),
)


def export_level():
    by_name = {b.name: b for b in SHORES}
    units = []
    for i, (name, seat) in enumerate(SPAWNS):
        assert inside(seat, by_name[name].ring), (name, seat)
        x, z = position(*seat)
        role = ("redCrew", "cabinBoy")[i % 2] + ("Captain" if i < 2 else "")
        units.append(
            dict(
                typeName=role,
                teamIndex=i % 2,
                x=x,
                z=z,
                luck=5,
                initialWeapons=[dict(id=0, count=10), dict(id=8, count=1)],
            )
        )
    islands = [dict(topY=b.height, outline=[n for p in b.ring for n in position(*p)]) for b in SHORES]
    data = dict(
        schema=4,
        kind="level",
        levelNumber=8,
        assetName=KEY,
        displayName="千嶂飞练",
        sizeX=C * 2,
        sizeZ=C * 2,
        waterWorldY=-0.4,
        airdropPool=[dict(id=2, count=10)],
        units=units,
        terrain=dict(blockWorldHeight=0.5, islands=islands),
        bakedPieces=[dict(pieceId=1, instanceName="InkPass", x=C, y=0, z=C, yawDeg=0)],
    )
    text = json.dumps(data, ensure_ascii=False, indent=2)
    for item in islands:
        ring = item["outline"]
        text = text.replace(
            json.dumps(ring, indent=2).replace("\n", "\n        "),
            "[" + ", ".join(format(n, ".7g") for n in ring) + "]",
        )
    out = ASSETS / "Data" / "Levels" / "_golden" / (KEY + ".json")
    with out.open("w", encoding="utf8", newline="\n") as fp:
        fp.write(text + "\n")
    print(
        "SIGNATURE",
        ";".join("{typeName}/{teamIndex}/{x}/{z}/{luck}".format(**u) for u in units),
        "terrain=",
        len(SHORES),
        sum(b.height for b in SHORES),
    )


if __name__ == "__main__":
    export_level()
