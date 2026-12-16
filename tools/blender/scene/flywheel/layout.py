"""飞轮总装厂：坐标是厂区平面米制，+X 出坯、+Y 送检。地形、出生和承重壳共用图纸。"""
from dataclasses import dataclass
import json
from math import cos, sin, tau
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
ASSETS = ROOT / "checkers-brawl" / "Assets"
CENTRE = 34
WATER = -.4
NUMBER = 9
STEP = 5.5


def game(x, y):
    # 预制体以 -90° 入场；机关自己的父坐标仍是原生 291 的 (x, z, y)。
    return round(CENTRE-y, 3), round(CENTRE+x, 3)


@dataclass(frozen=True)
class Seat:
    key: str
    x: float
    y: float
    top: float
    w: float
    d: float
    cut: float
    kind: str

    def edge(self):
        a, b, c = self.w*.5, self.d*.5, self.cut
        if self.kind in ('reel', 'jig'):
            return [(a*cos(i*tau/48), a*sin(i*tau/48)) for i in range(48)]
        return [(a-c,-b), (a,-b+c), (a,b-c), (a-c,b),
                (-a+c,b), (-a,b-c), (-a,-b+c), (-a+c,-b)]

    def island(self):
        return dict(topY=self.top, outline=[n for u,v in self.edge() for n in game(u+self.x,v+self.y)])

    @property
    def origin(self):
        return (self.x, self.y, self.top)


decks = {}


def station(key, x, y, h, w, d, cut=.85, kind='yard'):
    decks[key] = Seat(key, x, y, h, w, d, cut, kind)


# 红色队长所在的冲床在机头左下。反方向绕机背是带落差的检修栈道。
station('Hammer',   -22.6, -2.6,3.50, 12.2, 9.4,1.2,'press')
station('Operator', -22.9,-10.2,3.75, 15.6, 5.1, .8,'apron')
station('Hoist',    -24.4,  6.5,4.75,  5.9, 7.6, .8,'shelf')
station('Bed',      -15.6, 14.8,4.75, 17.0, 8.8,1.5,'engine')
station('Gallery',  -13.6,  6.7,5.75, 14.4, 6.1,1.1,'apron')
station('Dies',     -12.0, -1.2,4.25,  8.4, 4.8, .8,'shelf')
station('Sensor',    -2.6, 10.2,5.00,  6.1, 6.4,1.6,'shelf')
# 高台。炉、风塔和验收台围成散热管沟。高位返回线沿北侧栈桥落到雷达站。
station('Kiln',      -1.8, 20.0,4.25, 10.1,10.8,1.1,'thermal')
station('Gauge',      9.0, 24.0,5.50, 10.6, 8.8, .9,'apron')
station('Scanner',   17.8, 21.5,4.25,  6.0, 7.3,1.1,'radio')
station('Winch',     19.8, 13.1,4.00,  9.4, 7.5, .9,'shelf')
# 两条步进工件车滚道不相交。中间留一整片水，斜过可以省一次交接。
station('RollOut',    -.8, -6.5,3.25, 20.0, 4.3,.72,'belt')
station('RollIn',     9.0,  9.6,4.00,  4.3,17.6,.72,'belt')
station('Turntable',  -.6,  2.1,3.75,  9.2, 9.2,  0,'jig')
station('Elbow',     14.14,-4.905,3.00, 8.68,10.01,1.25,'apron')
station('Pack',      22.95, 4.7,3.50, 18.0, 8.5,1.1,'yard')
station('Chiller',   22.8, -4.9,2.75,  7.7, 6.3,1.75,'thermal')
# 近侧是临水装箱区。低线经放线盘和错高货柜绕过步进线，两块外伸臂可以折返。
station('Stock',    -21.85,-18.775,2.50,19.9,10.05,1.1,'yard')
station('Outrigger',-9.55,-13.1,2.00,  3.8, 6.5, .45,'shelf')
station('Cable',     -6.5,-20.8,1.50,  7.8, 7.8,  0,'reel')
station('Packer',     1.65,-15.3,2.25,  8.0, 8.6, 1.3,'yard')
station('Receipt',    9.7,-17.2,2.00,  7.3, 5.8, .65,'shelf')
station('Spool',     17.3,-13.6,1.50,  7.1, 7.1,  0,'reel')
station('Freight',  23.95,-12.8,2.25,  5.7, 7.6, 1.1,'shipping')

# 最短交手在下层，伙伴则隔着各自的机头。不是按中线切两支队伍。
crew = [('redCrewCaptain','Gallery', 2.5,-1.0),('cabinBoyCaptain','Elbow',-1.24,1.105),
        ('redCrew','Operator',3.0,.3),('cabinBoy','Gauge',-.6,-1.0),
        ('redCrew','Stock',5.70,1.875),('cabinBoy','Pack',-4.25,-.4),
        ('redCrew','Packer',-1.6,1.3),('cabinBoy','Receipt',.8,.8)]


def projection():
    payload = dict(schema=4,kind='level',levelNumber=NUMBER,assetName='flywheel',displayName='飞轮总装厂',
                   sizeX=2*CENTRE,sizeZ=2*CENTRE,waterWorldY=WATER,airdropPool=[dict(id=2,count=10)],
                   units=[],terrain=dict(blockWorldHeight=.5,islands=[p.island() for p in decks.values()]),
                   bakedPieces=[dict(pieceId=1,instanceName='Flywheel',x=CENTRE,y=0,z=CENTRE,yawDeg=-90)])
    for name,key,u,v in crew:
        s=decks[key]
        assert abs(u)<s.w/2-.65 and abs(v)<s.d/2-.65, key
        x,z=game(s.x+u,s.y+v)
        payload['units'].append(dict(typeName=name,teamIndex=0 if name.startswith('red') else 1,x=x,z=z,luck=5,
                                     initialWeapons=[dict(id=0,count=10),dict(id=8,count=1)]))
    return payload


def audit():
    ordered=list(decks.values())
    for i,a in enumerate(ordered):
        for b in ordered[i+1:]:
            dx=abs(a.x-b.x)-(a.w+b.w)/2
            dy=abs(a.y-b.y)-(a.d+b.d)/2
            assert max(dx,dy)>.06, (a.key,b.key,dx,dy)
    data=projection()
    teams=';'.join(f"{u['typeName']}/{u['teamIndex']}/{u['x']:g}/{u['z']:g}/5" for u in data['units'])
    print(f"{NUMBER}|flywheel|飞轮总装厂|68x68|-0.4||units={teams}|air=Dynamite:10|terrain="
          f"{len(ordered)}/{sum(s.top for s in ordered):g}|pieces=1/Flywheel")


def export_level():
    audit()
    path=ASSETS/'Data'/'Levels'/'_golden'/'flywheel.json'
    path.write_text(json.dumps(projection(),ensure_ascii=False,indent=2)+'\n',encoding='utf8')


if __name__=='__main__':
    audit()
