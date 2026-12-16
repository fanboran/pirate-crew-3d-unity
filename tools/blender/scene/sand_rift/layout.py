"""《鸣沙悬日》；顺风向转绘，u 向右，v 向内。碰撞、沙帽与缩略图共用岸线。"""
import json
from math import sqrt, sin, cos, pi
from pathlib import Path
from dataclasses import dataclass

ASSETS = Path(__file__).resolve().parents[4] / "checkers-brawl" / "Assets"
C = 44
KEY = "sand_rift"


def world(u, v):
    return (-(u + v) / sqrt(2), (u - v) / sqrt(2))


def position(u, v):
    return [round(C + x, 3) for x in world(u, v)]


@dataclass
class Bank:
    name: str
    u: float
    v: float
    height: float
    a: float
    b: float
    tilt: float

    @property
    def step(self):
        return self.u, self.v

    @property
    def scale(self):
        return self.name in ("Star", "Moon")

    def point(self, t, s=1):
        p = self.u * .39
        if self.scale:
            # 近矩形的断槽石，边角不宜比原落点突出太多。Mesh 与黄金关卡使用同一条边界。
            f = .43 if self.name == "Star" else .52
            deform = .955 + .067*sin(t*3+p) + .024*cos(t*5)
            def chamfer(w):
                return (abs(w)**f) * (1 if w >= 0 else -1)
            x, y = self.a*chamfer(cos(t)), self.b*chamfer(sin(t))
            return (self.u + s*deform*(x*cos(self.tilt) - y*sin(self.tilt)),
                    self.v + s*deform*(x*sin(self.tilt) + y*cos(self.tilt)))
        r = 1 + .076*sin(t*3+p) + .047*cos(t*5-p) + .029*cos(t*7+p)
        x = self.a * cos(t) * s * r
        y = self.b * sin(t) * s * r
        return (self.u + x*cos(self.tilt) - y*sin(self.tilt),
                self.v + x*sin(self.tilt) + y*cos(self.tilt))

    @property
    def ring(self):
        return [self.point(i*pi/24) for i in range(48)]


# 大风口的两条背鳍；西侧分叉走高，东侧渐低到贴壁驿站。
SHORES = [
    Bank("Silo", -34, 6, 4, 4.2, 3.6, .5),
    Bank("Cistern", -27, 13, 5.5, 5.1, 3.8, .48),
    Bank("Loft", -17, 15, 7, 4.55, 4.2, -.23),
    Bank("Post", -9, 20, 8, 4.4, 3.55, .44),
    Bank("Fin", -1, 17, 7, 3.85, 2.45, -.55),
    Bank("Sundial", 6, 12, 6, 4.4, 3.3, -.4),
    Bank("Spur", 15, 11, 4.5, 4.1, 2.8, .25),
    Bank("Shell", 22, 17, 3.5, 4.55, 3, .44),
    Bank("Prow", 32, 16, 2.5, 5.4, 4.3, -.46),
    Bank("Anchor", 36, 7, 1.5, 3.45, 3, -.83),
    Bank("Pier", 26, 6, 2.5, 5.45, 2.88, -.27),
    # 沙舌沿崖脚扫过，过了残碑才露出背侧低滩。
    Bank("Court", -24, 3, 4, 5.2, 3.7, .15),
    Bank("Scribes", -16, 6, 5.5, 3.1, 2.85, .34),
    Bank("Scar", -8, 9, 6, 4.7, 2.5, .16),
    Bank("Star", 0, 4, 5, 2.78, 2.31, -.52),
    Bank("Fork", 8, 2, 4, 5.1, 2.9, .46),
    Bank("Beacon", 18, 2, 3, 4, 3.15, -.66),
    Bank("Reef", 29, -3, 1.5, 5.65, 2.8, -1),
    Bank("Slip", 23, -11, 2, 5.7, 4.4, .62),
    Bank("Bones", 14, -6, 2.5, 4.5, 2.1, .22),
    Bank("Well", 6, -8, 3.5, 3.6, 3.35, 0),
    Bank("Moon", -4, -6, 3.5, 2.77, 2.44, -.31),
    # 左侧狭堤以外，反向羊角沙丘围出内陆洼地。
    Bank("Bell", -13, -3, 4, 4.6, 3.3, -.47),
    Bank("Scale", -20, -9, 3, 3.8, 2.5, .49),
    Bank("Bazaar", -30, -4, 3, 5.9, 4, -.23),
    Bank("Mouth", -26, -15, 2, 5, 3.5, -.08),
    Bank("Shoal", -16, -18, 1, 4.44, 2.4, -.42),
    Bank("Bone", -7, -16, 2, 4.1, 2.5, .55),
    Bank("Palm", 2, -18, 2.5, 4, 3, -.7),
    Bank("Steps", 11, -16, 2, 5, 2.8, .1),
    Bank("Tail", 19, -21, 1, 4.5, 2.8, -.26),
]

SPAWNS = ("Court", "Fork", "Prow", "Loft", "Well", "Scale", "Shoal", "Slip")



def export_level():
    from plates import LAND
    by_name = {b.name: b for b in SHORES}
    units = []
    for i, name in enumerate(SPAWNS):
        x, z = position(*by_name[name].step)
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
    islands = [dict(topY=b.height, outline=[n for p in b.ring for n in position(*p)]) for b in LAND]
    data = dict(
        schema=4,
        kind="level",
        levelNumber=11,
        assetName=KEY,
        displayName="鸣沙悬日",
        sizeX=C * 2,
        sizeZ=C * 2,
        waterWorldY=-0.4,
        airdropPool=[dict(id=2, count=10)],
        units=units,
        terrain=dict(blockWorldHeight=0.5, islands=islands),
        bakedPieces=[dict(pieceId=1, instanceName="SandRift", x=C, y=0, z=C, yawDeg=0)],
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
        len(LAND),
        sum(b.height for b in LAND),
    )


if __name__ == "__main__":
    export_level()
