"""零号交换机：同一份图纸决定导出轮廓、落点、甲板和各座标高。
u 是基准镜头的右方，v 是远方。仅在导出时转到世界 XZ。
"""
from dataclasses import dataclass
from math import cos, sin, radians, sqrt, dist
import json
from pathlib import Path

LEVEL = 7
CENTER = 32
KEY = "switchyard"
HERE = Path(__file__).resolve().parent
ASSETS = HERE.parents[3] / 'checkers-brawl' / 'Assets'


def world(u, v):
    return (-(u+v)/sqrt(2), (u-v)/sqrt(2))


def position(u, v):
    return tuple(round(CENTER + n, 3) for n in world(u, v))


@dataclass(frozen=True)
class Board:
    key: str
    x: float
    z: float
    h: float
    width: float
    depth: float
    cut: str
    turn: float
    lane: str
    side: int = 1

    def xy(self, u=0, v=0):
        a = radians(self.turn)
        return (self.x+self.side*(u*cos(a)-v*sin(a)), self.z+u*sin(a)+v*cos(a))

    def outline(self, margin=0):
        """按板材外形留切角；插口仅切外侧，不挤占落脚中心。"""
        w = self.width*.5-margin
        d = self.depth*.5-margin
        s = min(w,d)
        if self.cut == "drum":
            pts = [(w*cos(radians(i*15+7.5)), d*sin(radians(i*15+7.5))) for i in range(24)]
        elif self.cut == "socket":
            pts = [(-w,-.55*d),(-.72*w,-d),(.72*w,-d),(w,-.55*d),(w,.55*d),
                   (.72*w,d),(-.72*w,d),(-w,.55*d)]
        elif self.cut == "wing":
            pts = [(-w,-.34*d),(-.36*w,-d),(.78*w,-d),(w,-.72*d),(w,.62*d),
                   (.8*w,d),(-.72*w,d),(-w,.54*d)]
        elif self.cut == "tab":
            pts = [(-w,-.70*d),(-.76*w,-d),(.30*w,-d),(.52*w,-.66*d),(.85*w,-.66*d),
                   (w,-.50*d),(w,.78*d),(.80*w,d),(-.40*w,d),(-w,.25*d)]
        elif self.cut == "blade":
            pts = [(-w,-.15*d),(-.42*w,-d),(.42*w,-d),(w,-.25*d),
                   (w,.19*d),(.44*w,d),(-.58*w,d),(-w,.40*d)]
        else:
            r = s*.22
            pts = [(-w+r,-d),(w-r,-d),(w,-d+r),(w,d-r),(w-r,d),(-w+r,d),(-w,d-r),(-w,-d+r)]
        return [self.xy(*p) for p in (pts if self.side == 1 else reversed(pts))]


# 纵深从交换机顶端的时钟，经两路错位的板卡，降到下面的故障恢复区。
BOARDS = [
    Board("Clock",   0, 13.9, 4.25, 10.4, 6.5, 'socket', 0, 'clock'),
    Board("Switch",  0,  4.1, 2.50,  8.3, 8.3, 'drum',   0, 'hub'),
    Board("Latch",   0, -4.2,  .50,  4.8, 4.7, 'socket', 0, 'bit'),
    Board("Reset",   0,-15.9, 1.25,  9.5, 6.3, 'socket', 0, 'reset'),
]
for direction, label in [(-1, 'W'), (1, 'E')]:
    for row in (
        ('Register', 10.1, 12.8, 3.50, 7.0, 6.0,'wing',   -8, 'clock'),
        ('Cache',    19.7, 10.5, 2.75, 8.4, 7.6,'tab',   -11, 'clock'),
        ('Power',    26.8,  3.3, 1.50, 6.6, 8.3,'socket',-12, 'power'),
        ('Input',    17.6,  1.0, 1.75, 7.1, 6.9,'wing',    7, 'io'),
        ('Bridge',    9.0,  3.5, 2.00, 6.5, 6.8,'tab',     0, 'io'),
        ('Buffer',   24.8, -5.7,  .75, 7.3, 5.5,'tab',   -27, 'power'),
        ('Bus',      15.6, -7.7, 1.00, 7.5, 6.4,'socket',-12, 'bus'),
        ('Pin',       7.5, -5.2,  .50, 5.8, 5.1,'blade',  12, 'bus'),
        ('Port',     10.2,-14.9, 1.00, 7.1, 4.9,'wing',    8, 'reset'),
        ('Rescue',   20.1,-13.9,  .25, 4.4, 4.0,'drum',  -23, 'bit'),
        ('Bit',       4.0, -9.6,  .75, 3.6, 3.3,'blade',  -5, 'bit'),
    ):
        n, u, v, h, w, d, cut, angle, lane = row
        BOARDS.append(Board(n+label, direction*u, v, h, w, d, cut, angle, lane, direction))

BY_ID = {b.key:b for b in BOARDS}
START = [('Bridge', -.35, -.45), ('Cache', -.74, -.32), ('Bus', -.55, .15), ('Power', -.62, -.65)]


def inside(p, poly):
    x, z = p
    return sum((b > z) != (d > z) and x < a+(z-b)*(c-a)/(d-b)
               for (a,b),(c,d) in zip(poly,poly[1:]+poly[:1])) % 2 == 1


def check():
    routes = {b.key:[] for b in BOARDS}
    clearance = 999
    for i, b in enumerate(BOARDS):
        ab = b.outline()
        for other in BOARDS[:i]:
            cd = other.outline()
            for x, z in ab+cd:
                assert all(0 < n < 2*CENTER for n in position(x,z))
            for src, dst in [(ab,cd),(cd,ab)]:
                for p in src:
                    assert not inside(p,dst), (b.key,other.key)
                    for (x,z),(u,v) in zip(dst,dst[1:]+dst[:1]):
                        t = max(0,min(1, ((p[0]-x)*(u-x)+(p[1]-z)*(v-z))/((u-x)**2+(v-z)**2)))
                        gap = dist(p,(x+t*(u-x),z+t*(v-z)))
                        clearance = min(clearance, gap)
                        if gap < 0.75:
                            raise ValueError((b.key,other.key,gap))
            if dist(b.xy(), other.xy()) < 11.95:
                routes[b.key].append(other.key)
                routes[other.key].append(b.key)
    # 从中心直达的跳跃网在缺任意一座板时仍有退路（不把临界的 12m 算进去）。
    for skip in routes:
        open_list = [next(k for k in routes if k != skip)]
        seen = set()
        while open_list:
            q = open_list.pop()
            if q != skip and q not in seen:
                seen.add(q)
                open_list.extend(routes[q])
        assert len(seen)==len(routes)-1, (skip, set(routes)-seen)
    print("SWITCHYARD",len(BOARDS),"boards,",sum(map(len,routes.values()))//2,
          "candidate connections; smallest gap",round(clearance,2))


def export_level():
    check()
    units = []
    for name, u, v in START:
        for team, tag in enumerate(('W','E')):
            b = BY_ID[name+tag]
            x, z = position(*b.xy(u,v))
            role = ['redCrew','cabinBoy'][team] + ('Captain' if name=='Cache' else '')
            units.append(dict(typeName=role,teamIndex=team,x=x,z=z,luck=5,
                              initialWeapons=[dict(id=0,count=10),dict(id=8,count=1)]))
    islands = [dict(topY=b.h,outline=[a for p in b.outline() for a in position(*p)]) for b in BOARDS]
    data = dict(schema=4,kind='level',levelNumber=LEVEL,assetName=KEY,displayName="零号交换机",
                sizeX=CENTER*2,sizeZ=CENTER*2,waterWorldY=-.4,airdropPool=[dict(id=2,count=10)],
                units=units,terrain=dict(blockWorldHeight=.5,islands=islands),
                bakedPieces=[dict(pieceId=1,instanceName="Switchyard",x=CENTER,y=0,z=CENTER,yawDeg=0)])
    out = ASSETS/'Data'/'Levels'/'_golden'/(KEY+'.json')
    text = json.dumps(data,ensure_ascii=False,indent=2)
    for item in islands:
        ring = item['outline']
        text = text.replace(json.dumps(ring,indent=2).replace('\n','\n        '),
                            '['+', '.join(format(n,'.7g') for n in ring)+']')
    out.write_text(text+'\n',encoding='utf8',newline='\n')
    print("SKELETON", ';'.join('{typeName}/{teamIndex}/{x}/{z}/{luck}'.format(**u) for u in units),
          'terrain=',len(BOARDS),sum(b.h for b in BOARDS))


if __name__ == '__main__':
    export_level()
