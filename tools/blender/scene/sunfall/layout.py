"""熔日天炉：离炉口越近，越容易绕后，也越容易被打入火海。"""
from forge_geo import *
from dataclasses import dataclass,field
import json

LEVEL=5
NAME='sunfall'
TITLE='熔日天炉'
FLOOR='Walk_'
FURNACE='Furnace'
RIM='Edgework'
ROCK='Basalt'
WALL='Caldera'
GLOW=('FF7526',1)
BRIGHT=('FFE071',1)
EMBER=('C83319',1)
DARK='292331'
IRON='565E6E'


@dataclass
class Platform:
    id:str
    z:float
    points:list
    style:str
    hole:list=field(default_factory=list)

    def island(self):
        obj=dict(topY=self.z,outline=[t for p in self.points for t in game(p)])
        if self.hole:
            obj['holes']=[t for p in self.hole for t in game(p)]
        return obj


def platform(id,z,p,style='mill',hole=None):
    platforms.append(Platform(id,z,p,style,hole or []))


platforms=[]
# 上游西岸是错开的冷却断层。陡壁与河床之间没有对称的中央据点。
platform('Crater',6.85,[(-26.8,9.3),(-24.1,7.1),(-20.7,7.7),(-18.4,6.25),(-15.25,7),
             (-13.18,10.55),(-14,14.1),(-17.75,15.3),(-23.5,14.4),(-26.8,12.5)],'ridge')
platform('Fault',5.42,[(-19.7,2.2),(-16.1,-.1),(-12.6,.1),(-10.2,-1.5),(-8.17,.38),
             (-6.1,3.2),(-8.5,5.6),(-11.06,5.94),(-12.57,8.38),(-15.9,6.13),(-19.2,5.55)],'ridge')
platform('Cleaver',4.06,[(-25.82,.1),(-22.4,-3.4),(-18.2,-4.2),(-16.6,-2.45),(-17.1,-.33),
             (-20,1.8),(-20.23,5.07),(-23.6,6.27),(-26.2,3.5)],'ridge')
platform('Vent',3.27,[(-15.3,-5),(-12.3,-6.78),(-9.76,-5.95),(-8.1,-3.22),
             (-10.9,-1.6),(-13.96,-.95),(-15.47,-2.52)],'warm')
platform('AshFan',2.34,[(-23.8,-9.2),(-22.8,-12.9),(-19.15,-15.24),(-16.4,-14.38),
              (-13.7,-14.6),(-11.2,-12.6),(-7.07,-12.53),(-5.27,-10.13),
              (-6.8,-7.36),(-12.25,-8.28),(-15.45,-6.4),(-20.5,-6.38)],'fan')
platform('Tail',.98,[(-12,-16.24),(-8.05,-18.9),(-4.85,-18.23),(-2.81,-18.9),
              (2.07,-16.8),(1.08,-13.62),(-2.61,-11.9),(-6.4,-13.81),(-9.11,-13.71)],'warm')
# 东岸的三股齿状熔岩舌交错伸入河道，最高点偏在海拔不占优的一侧。
platform('Shelf',4.16,[(.21,12.9),(1.66,9.38),(4.65,8.05),(9.36,8.9),(12.17,11.3),
             (11.73,14.47),(7.07,17.22),(4.7,16.5),(2.13,17.1),(-.12,15.5)],'ridge')
platform('Flow',3.05,[(-2.74,6.43),(.78,5.2),(3.25,5.13),(6.55,3.62),(10.44,4.61),
              (10.22,7.38),(4.02,7.57),(1.1,8.77),(-1.7,8.14)],'warm')
platform('Horn',5.83,[(12.33,10.07),(15.32,7.81),(19.3,8.34),(22.33,11.92),
              (21.3,15.68),(16.57,17.0),(13.62,15.16)],'ridge')
platform('Lee',4.1,[(11.5,3.4),(16.1,1.52),(19.42,3),(22.55,2.65),(24.68,5.74),
             (23.7,8.74),(20.33,9.0),(18.3,7.36),(14.46,7.1),(11.21,7.43)],'fan')
platform('Peninsula',2.51,[(2.5,-2.18),(5.8,-4.91),(8.18,-4.3),(11.75,-6.33),
             (14.55,-4.73),(16.34,-1.52),(14.72,1.70),(10.27,3.13),(7.48,1.56),(5.67,-.37)],'fan')
platform('Estuary',1.42,[(15.43,-11.0),(19.15,-14.45),(22.47,-13.91),(23.31,-10.12),
             (26.18,-7.82),(25.32,-4.1),(22.97,-1.5),(18.28,-2.06),(16.04,-4.78)],'warm')
platform('Cascade',1.24,[(5,-7.38),(6.43,-10),(9.37,-11.93),(12.2,-10.9),
             (13.64,-8.42),(11.13,-7.7),(8.27,-6.23)],'warm')
# 断桥只剩西北峡口的单跨。第二条横渡由自然冷却的柱顶连起来，第三条在河尾的散礁间抢渡。
platform('Span',5.12,box(-6.16,11.94,11.06,1.98,.21,.128),'bridge')
platform('Lip',5.93,circle(-11.99,11.21,1.72,6,.27),'column')
platform('Prong',4.64,circle(-.76,12.54,1.42,6,0),'column')
platform('Needle',3.6,circle(-3.39,.65,2.06,6,.35,1.22),'column')
platform('Shard',2.04,circle(-.09,-4.78,1.77,6,-.11),'column')
platform('Islet',1.51,circle(-4.33,-5.26,1.85,6,.11,.85),'column')
platform('Skerry',.62,circle(4.9,-14.3,1.95,6,.53,1.08),'column')
platform('Shore',.88,circle(12.6,-15.2,2.29,6,.13,.8),'column')
platform('Finger',.74,circle(9.7,-18.08,1.53,6,.26,.91),'column')
platform('Tip',3.01,circle(24.5,.15,1.75,6,.3),'column')
platform('Foot',1.32,circle(-25.75,-5.8,2.11,6,.29,1.25),'column')

# 在大岩盘边缘保留不同高度的真柱头；不是能看不能站的摆件。
for j,(x,y,r,h) in enumerate([
        (-24.32,12.16,1.21,7.59),(-23.11,13.42,.94,8.13),(-21.37,13.26,1.08,7.43),
        (-15.44,12.34,1.1,7.18),(-18.48,4.4,1.03,6.12),(-13.54,5.29,.96,5.98),
        (-24.68,2.42,1.15,4.82),(-23.39,4.4,1.26,5.4),(-18.4,-2.3,.81,4.41),
        (-21.2,-8.53,1.01,2.95),(-20.78,-10.52,.92,2.74),(-15.82,-7.56,.93,3.08),
        (-8.83,-16.87,.95,1.68),(7.4,15.8,1.02,5.16),(9.25,14.72,.88,4.86),
        (3.09,14.93,.9,4.78),(17.9,14.73,1.25,6.77),(19.94,13.18,1.02,7.54),
        (19.15,11.57,1.15,6.56),(22.2,5.8,1.19,4.98),(18.11,6.22,.91,4.77),
        (12.87,.99,.82,3.19),(10.84,1.74,.95,2.98),(24.32,-7.23,1.11,2.57),
        (22.64,-5.83,1.05,2.02),(18.21,-11.64,1.11,1.87),(20.05,-12.84,.89,2.31)]):
    platform('Tor%02d'%j,h,circle(x,y,r,6,.11+(j%5)*.22),'tor')

crews=[
    ('redCrew',-15.55,3.45),('redCrew',-9.2,-10.48),('redCrew',-18.01,-11.31),
    ('redCrewCaptain',-19.2,9.69),('soldier',3.48,6.35),('oldCrew',16.02,11.38),
    ('cabinBoy',20.52,-7.39),('soldierCaptain',9.73,-1.15)
]

def write_level(path):
    payload=dict(schema=4,kind='level',levelNumber=LEVEL,assetName=NAME,displayName=TITLE,
                 sizeX=CENTER[0]*2,sizeZ=CENTER[1]*2,waterWorldY=SEA,
                 airdropPool=[dict(id=2,count=10)],units=[],
                 terrain=dict(blockWorldHeight=.5,islands=[p.island() for p in platforms]),
                 bakedPieces=[dict(pieceId=1,instanceName='Sunfall',x=CENTER[0],y=0,z=CENTER[1],yawDeg=0)])
    for t,u,v in crews:
        x,z=game((u,v))
        payload['units'].append(dict(typeName=t,teamIndex=0 if t.startswith('red') else 1,x=x,z=z,luck=5,
                                     initialWeapons=[dict(id=0,count=10),dict(id=8,count=10)]))
    path.parent.mkdir(parents=True,exist_ok=True)
    path.write_text(json.dumps(payload,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
