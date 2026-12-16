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
            r = s*.37
            pts = [(-w+r,-d),(w-r,-d),(w,-d+r),(w,d-r),(w-r,d),(-w+r,d),(-w,d-r),(-w,-d+r)]
        return [self.xy(*p) for p in (pts if self.side == 1 else reversed(pts))]


# 地址环：同队的下一个人隔着一名对方棋子；内侧四个 L 形插口无论如何都不直连。
# 每一轮闭合一对相反的跳线，另一对能靠留人压住保持接通。
BOARDS = [
    Board('Clock',0,20.6,2.25,7.8,6.3,'socket',0,'clock'),
    Board('Reset',0,-20.6,1.00,7.8,6.3,'socket',0,'reset'),
]
for side, label in [(-1,'W'),(1,'E')]:
    for name,x,z,y,w,d,cut,a,lane in (
        ('Read',   8.8, 18.9, 2.50,6.8,5.9,'corner',-19,'clock'),
        ('Cache', 16.5, 14.3, 3.25,6.3,6.0,'socket',-38,'clock'),
        ('Power', 21.4,  7.9, 2.50,6.1,5.9,'corner',-60,'power'),
        ('Swap',  23.4,   .0, 1.75,6.0,6.2,'socket',  2,'io'),
        ('Buffer',21.4, -7.9, 1.00,6.1,5.9,'corner', 53,'power'),
        ('Bus',   16.5,-14.3,  .50,6.3,6.0,'socket', 38,'bus'),
        ('Write',  8.8,-18.9,  .75,6.8,5.9,'corner', 19,'reset'),
        ('Input',  9.2,  9.2, 2.00,4.9,4.9,'socket',  0,'io'),
        ('Output', 9.2, -9.2, 1.25,4.9,4.9,'socket',  0,'io'),
        ('Eject', 29.9,  4.6, 1.50,4.8,5.3,'wing', -32,'reset'),
        ('Retry', 29.9, -4.6,  .75,4.8,5.3,'tab',   31,'bus'),
    ):
        BOARDS.append(Board(name+label,side*x,z,y,w,d,cut,a,lane,side))
GATES = ('GateN','GateS','GateW','GateE')
for key,x,z in zip(GATES,[0,0,-9.2,9.2],[9.2,-9.2,0,0]):
    BOARDS.append(Board(key,x,z,1.625,5.1,5.1,'drum',0,'bit'))

BY_ID = {b.key:b for b in BOARDS}
START = [('Read',0,0),('Buffer',0,0),('Write',0,0),('Power',0,0)]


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
    # 任一相位都不能把外环割断。永久外环的验证不依赖临界 12 米跳距。
    permanent = set(routes)-set(GATES)
    for skip in sorted(permanent):
        open_list = [next(k for k in sorted(permanent) if k != skip)]
        seen = set()
        while open_list:
            q = open_list.pop()
            if q in permanent and q != skip and q not in seen:
                seen.add(q)
                open_list.extend(routes[q])
        assert len(seen)==len(permanent)-1, (skip, permanent-seen)
    print("SWITCHYARD",len(BOARDS),"boards,",sum(map(len,routes.values()))//2,
          "candidate connections; smallest gap",round(clearance,2))


def export_level():
    check()
    units = []
    for name, u, v in START:
        for team, tag in enumerate(('E','W') if name in ('Power','Write') else ('W','E')):
            b = BY_ID[name+tag]
            x, z = position(*b.xy(u,v))
            role = ['redCrew','cabinBoy'][team] + ('Captain' if name=='Read' else '')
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
