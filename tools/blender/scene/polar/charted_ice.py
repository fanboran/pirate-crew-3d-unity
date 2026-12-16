"""极夜星仪的航图：中心相对坐标 (x, z)，米；同一组折岸既是雪檐也是地图数据。"""
from math import cos, sin, pi, radians, hypot
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
LEVELS = ROOT / 'checkers-brawl/Assets/Data/Levels'
KEY = 'polar_orrery'
SIZE = (56, 42)
LEVEL = 6

# 名称 : (中心 x/z, 顶高, 横/纵半径, 平面角度, 切口角, 面型种子)
FLOES = {
    # 山脊紧贴极夜星仪。星仪后倾，进场始终能看到下方的主齿盘和中心空地。
    'Crown':     (-.55, 14.1, 6, 5.30, 3.95,  11, 195, 2),
    'Meridian':  (-10, 11.5, 4.5, 3.85, 3.38, -32, 122, 3),
    'Sextant':   (9.7, 10.4, 4.5, 4.25, 3.2, 38, 20, 4),
    'WestSpur':  (-17.8, 14.6, 5.5, 2.95, 2.55,  7, 45, 23),
    'EastSpur':  (17.7, 14.3, 5.5, 2.93, 2.58, 38, 150, 24),
    # 非对称两翼，侦察手位于前场冰舌，后方两座观测站互相支援。
    'RedShift':   (-19.75, 6.2, 3.5, 5.5, 4.18, -22, 48, 8),
    'BlueShift':  (19.6, 6.1, 3.5, 5.12, 4.16, 10, 120, 11),
    'Sunset':     (-20.35, -3.45, 2.5, 5.35, 3.65, 22, 160, 7),
    'Moonrise':   (20.15, -3.75, 2.5, 4.85, 3.8, -14, 285, 9),
    'Perihelion': (-10.6, .1, 3, 3.58, 3.08, -38,  80, 6),
    'Aphelion':   (10.9, -.65, 3, 3.64, 2.90, -48,  85, 1),
    # 中庭与过渡冰阶：大盘上的两处残缺刻度露出高低掩体。
    'Astrolabe':  (0, .15, 3.5, 6.05, 4.88, 6, 135, 15),
    'Key':        (1.65, 7.5, 5, 2.04, 1.37, -22, 210, 19),
    # 低线两座滑雪谷包住破碎星迹；不必回中庭就能直接打侧背。
    'Vale':       (-13.95, -11.7, 1.5, 4.62, 3.05, -19,  40, 13),
    'Sound':      (14.40, -11.9, 1.5, 5.22, 3.09,  23, 125, 16),
    'Dawn':       (-5.25, -12.1, 1, 2.33, 2.02, -12,  110, 5),
    'Dusk':       (5.8, -12, 1, 2.60, 2.08,  26,  290, 21),
    'Transit':    (-.7, -8.0, 2, 2.44, 1.68, -27, 140, 17),
    'WinterStar': (.25, -16.15, .5, 3.32, 2.56, 2,  58, 22),
}

# 仅使用战斗系统已有出战符号与库存。
STATIONS = ('Perihelion', 'Meridian', 'Vale', 'RedShift',
            'Aphelion', 'Sextant', 'Sound', 'BlueShift')


def coast(spec):
    """沿棱线切开原本连续的冰原，留出一长一短的冻裂谷；绝对平顶。"""
    x, z, y, a, b, yaw, bearing, seed = spec
    rot = radians(yaw)
    n = 36 if a > 5 else (26 if a > 3 else 18)
    for i in range(n):
        u = (i + .15 * sin(3.1 * i + seed)) * 2 * pi / n
        edge = 1 + .085 * sin(3*u + seed) + .062 * cos(5*u - .61*seed)
        edge += .041 * sin(9*u + seed) + .059 * sin(2*u - seed)
        for angle, depth, width in ((bearing,.28,.46), (bearing+143,.14,.37)):
            v = (u + rot - radians(angle) + pi) % (2*pi) - pi
            edge -= depth * max(0, 1 - abs(v) / width)
        # 偏方的裂面与突进的岬尖交替，俯视可辨。
        dx = a * edge * cos(u)
        dz = b * edge * sin(u)
        yield (round(x + dx*cos(rot) - dz*sin(rot), 3),
               round(z + dx*sin(rot) + dz*cos(rot), 3))


def intersects(p, q, a, b):
    def orient(i, j, k):
        return (j[0]-i[0])*(k[1]-i[1]) - (j[1]-i[1])*(k[0]-i[0])
    return orient(p,q,a) * orient(p,q,b) < 0 and orient(a,b,p) * orient(a,b,q) < 0


def check(outlines):
    for label, points in outlines.items():
        assert all(abs(x)<SIZE[0]/2 and abs(z)<SIZE[1]/2 for x,z in points), label
        for other, second in outlines.items():
            if other <= label: continue
            if hypot(FLOES[label][0]-FLOES[other][0], FLOES[label][1]-FLOES[other][1]) > 15: continue
            if any(intersects(p, points[i-1], q, second[j-1])
                   for i,p in enumerate(points) for j,q in enumerate(second)):
                raise ValueError(f'重叠雪檐: {label}/{other}')


def write_level():
    outlines = {n:list(coast(f)) for n,f in FLOES.items()}
    check(outlines)
    cx, cz = (s//2 for s in SIZE)
    units = []
    for i, name in enumerate(STATIONS):
        x, z = FLOES[name][:2]
        crew = ('redCrew','cabinBoy')[i//4] + ('Captain' if i%4 == 3 else '')
        units.append(dict(typeName=crew, teamIndex=i//4, x=cx+x, z=cz+z, luck=5,
                          initialWeapons=[dict(id=0,count=10), dict(id=8,count=1)]))
    pieces = [dict(pieceId=1,instanceName='PolarOrrery',x=cx,y=0,z=cz,yawDeg=0)]
    chunks = [dict(topY=FLOES[n][2], outline=[round(v,3) for x,z in ps for v in (x+cx,z+cz)])
              for n,ps in outlines.items()]
    level = dict(schema=4, kind='level', levelNumber=LEVEL, assetName=KEY, displayName='极夜星仪',
                 sizeX=SIZE[0], sizeZ=SIZE[1], waterWorldY=-.4,
                 airdropPool=[dict(id=2,count=10)], units=units,
                 terrain=dict(blockWorldHeight=.5,islands=chunks), bakedPieces=pieces)
    path = LEVELS / '_golden' / (KEY + '.json')
    path.write_text(json.dumps(level, ensure_ascii=False, indent=2) + '\n', encoding='utf8')
    print('POLAR_MAP_OK', len(chunks), 'shelves, spawns:',len(units))


if __name__ == '__main__':
    write_level()
