"""极夜星仪的航图：中心相对坐标 (x, z)，米；同一组折岸既是雪檐也是地图数据。"""
from math import cos, sin, pi, radians, hypot
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
LEVELS = ROOT / 'checkers-brawl/Assets/Data/Levels'
KEY = 'polar_orrery'
SIZE = (64, 44)
LEVEL = 6


# 冰川从西侧极冠分裂为两支。北臂是长而锐的高冰舌，南臂低而宽，东端分开并无环接。
# 名称 : (中心 x/z, 顶高, 横/纵基准, 平面角, 冰缝方位, 风蚀种子)
FLOES = {
    'Crown':     (-20.85, 9.5, 10, 6.5, 5.0,   6,  40, 2),
    'Meridian':  (-10,14.5, 9, 5.4, 4.4,  16,  52, 3),
    'Sextant':   (.9, 15.7, 8, 5.5, 4.2,  -6, 310, 4),
    'BlueShift': (11.8,13,  7, 5.6, 4.2, -17, 220, 11),
    'EastSpur':  (21.1,8.5, 6, 4.9, 3.5, -34,  22, 24),
    'Key':       (27.32,3.41,4, 2.1, 1.53,-36, 100, 19),
    # 西岔口，绕过最陡的山壁，或由两段斜跨冰川的跳线从中途转臂。
    'WestSpur':  (-27.05,1.51, 8, 3.11, 2.84, -33, 242, 23),
    'RedShift':  (-19.6,-2.3,6.5,5.2,4.4, -31,  88, 8),
    'Sunset':    (-24.41,-10.2, 5,4.9, 3.4,   16, 137, 7),
    'Perihelion':(-11.1,5.7, 7.5,3.4,2.6,  25, 207, 6),
    'Dawn':      (-6.4,-2.25,5,2.75,1.95, -51, 230, 5),
    'Aphelion':  (7.9,5.3, 5.5,3.65,2.65, -34, 76, 1),
    'Transit':   (13.9,-2.25,3,2.42,1.84, -48, 70, 17),
    # 分度盘已随塌方掉到南侧沟谷。越往下，平台横向开阔，回到北臂的落脚点越小。
    'Vale':      (-13,-9.7,4.5,5.6,3.5, -24, 155, 13),
    'Astrolabe': (-2.6,-12,3.5,6.0,5.3, -13,  95, 15),
    'WinterStar':(-10.34,-18.65,2,2.88,1.95,   15,  75, 22),
    'Sound':     (8.55,-12.7,2.5,5.8,3.5,12,94, 16),
    'Moonrise':  (18.55,-11, 1.5,5.6,4.1, 7,146,9),
    'Dusk':      (26.79,-14.45, .5,2.72,1.74, -38, 32,21),
}

# 双方沿断层交错分队：红队拥有最高处与南侧低谷，蓝队压住高脊转折和西岔口。
STATIONS = ('Perihelion', 'EastSpur', 'Sound', 'Crown',
            'RedShift', 'BlueShift', 'Vale', 'Moonrise')

# 裂口两侧由同一条大冰川错开。每行以局部 x 为断面，z 是南北两条折岸；
# 岬角、缺口、冰臂尾端均手绘，非圆形台面扭曲。边界和碰撞共用这些控制点。
SECTIONS = {
    'Crown': [
        (-8.4,1.8,2.6),(-7.8,.7,2.91),(-6.2,-.4,3.26),(-6.9,-1.35,4.7),
        (-4.65,-3.26,5.38),(-3.32,-4.81,5.17),(-1.83,-4.24,6.83),(-.3,-5.38,5.99),
        (1.6,-3.65,6.42),(2.7,-3.3,5.65),(3.75,-1.2,5.62),(4.25,-2.0,4.2),
        (5.21,-1.65,3.61),(5.05,1.21,2.49)],
    'Meridian':[
        (-5.2,.1,1.63),(-4.3,-1.8,2.46),(-3.8,-2.55,3.64),(-2.1,-3.1,4.6),
        (-.7,-3.9,3.73),(.24,-3.3,4.1),(1.96,-4.1,3.95),(2.7,-2.6,5.25),
        (4.39,-1.93,4.85),(4.2,-.63,3.48),(5.22,.2,2.1)],
    'Sextant':[
        (-4.7,-2.2,-.08),(-3.9,-3.63,1.95),(-3.3,-2.56,3.98),(-2.3,-3.61,3.56),
        (-.55,-4.84,4.91),(.14,-3.7,4.84),(1.51,-4.13,3.2),(2.9,-2.88,3.78),
        (3.56,-3.11,2.63),(5.49,-2.81,2.1),(4.84,-1.2,.83)],
    'BlueShift':[
        (-4.42,-1.68,-.08),(-4.06,-1.96,1.81),(-3.6,-3.26,3.91),(-2.6,-2.59,4.62),
        (-1.5,-3.83,3.81),(-.2,-4.68,4.36),(1.16,-3.36,3.96),(2.67,-4.55,2.9),
        (3.3,-3.63,3.2),(4.22,-3.8,1.67),(5.25,-1.39,1.56),(5.8,.05,.71)],
    'EastSpur':[
        (-4.3,-.69,.69),(-3.65,-2.59,1.39),(-2.11,-2.22,3.35),(-.32,-3.73,2.99),
        (.5,-3.21,4.19),(1.81,-3.95,3.47),(2.79,-3.4,2.11),(3.4,-2.42,2.66),
        (4.11,-2.48,.55),(5.33,-2.76,-1.2)],
    'RedShift':[
        (-5.4,-.94,.23),(-4.3,-2.3,1.03),(-3.48,-4.28,2.43),(-2.33,-4.48,4.55),
        (-1.4,-3.2,4.94),(.16,-3.91,5.43),(1.57,-3.78,4.03),(2.48,-2,4.6),
        (3.8,-1.26,3.94),(4.21,-2.52,2.81),(5.85,-1.36,2.55),(6.36,.39,2.0)],
    'Sunset':[
        (-5,-2.5,-1),(-4.26,-3.76,.26),(-3.1,-3.25,1.15),(-1.91,-3.85,3.26),
        (-.24,-2.42,3.52),(.95,-3.43,2.63),(2.32,-2.69,2.02),(3.29,-3.06,2.13),
        (5.05,-1.59,1.39),(5.5,-.4,1.55)],
    'Vale':[
        (-5,-.4,2),(-4.26,-1.67,2.07),(-3.9,-2.81,3.25),(-2.48,-3.71,2.84),
        (-.38,-3.2,3.19),(.86,-4.4,4.73),(2.08,-4.73,4.17),(3.12,-4.25,4.46),
        (4.19,-3.66,2.56),(3.7,-1.78,1.45),(4.47,-.76,.24)],
    'Astrolabe':[
        (-5.9,-4.25,-2.2),(-5.02,-4.06,.13),(-4.93,-4.88,2.63),(-3.12,-4.31,4.3),
        (-1.7,-5.06,3.99),(.18,-4.43,5.54),(1.36,-5.59,4.82),(2.52,-4.1,5.11),
        (3.79,-4.88,3.05),(3.94,-3.2,4.15),(5.6,-3.15,2.73),(5.8,-1.49,1.49)],
    'Sound':[
        (-4.58,-1.57,1.17),(-3.73,-2.45,2.53),(-3.16,-3.72,2.09),(-2.1,-4.28,3.8),
        (-.7,-3.75,3.92),(1.35,-4.17,4.15),(2.18,-3.37,5.27),(3.36,-4.2,4.6),
        (3.81,-2.44,2.74),(4.94,-2.21,1.9),(4.86,.29,1.62)],
    'Moonrise':[
        (-4.26,-2.59,.67),(-3.7,-3.9,1.86),(-2.37,-3.62,3.65),(-1.21,-4.16,2.87),
        (.17,-3.42,3.64),(2.1,-4.46,4.35),(3.51,-3.49,4.14),(4.66,-2.46,5.14),
        (5.02,-.38,3.12),(6.95,.16,3.73),(7.61,1.53,3.21),(9.88,1.91,2.4)],
}


def coast(spec):
    """沿棱线切开原本连续的冰原，留出一长一短的冻裂谷；绝对平顶。"""
    x, z, y, a, b, yaw, bearing, seed = spec
    key = next(label for label, f in FLOES.items() if f == spec)
    if key in SECTIONS:
        rows=SECTIONS[key]
        for u,v,_ in rows: yield round(x+u,3),round(z+v,3)
        for u,_,w in reversed(rows): yield round(x+u,3),round(z+w,3)
        return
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
