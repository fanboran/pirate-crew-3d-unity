"""断崖按侵蚀线落笔。一个连续地块可容纳多个决策点，决策点不决定地形的外形。"""
from dataclasses import dataclass
from math import sin, cos, pi, hypot
from layout import SHORES


@dataclass
class Platform:
    name: str
    height: float
    controls: list

    @property
    def ring(self):
        controls = self.controls
        n = len(controls)
        result=[]
        for j in range(n):
            for k in range(4):
                t=k/4
                pt=[]
                for a,b,c,d in zip(controls[j-1],controls[j],controls[(j+1)%n],controls[(j+2)%n]):
                    pt.append(b + .5*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*b-a-3*c+d))))
                result.append(tuple(pt))
        area=sum(x*b-y*a for (x,y),(a,b) in zip(result,result[1:]+result[:1]))
        return result if area>0 else result[::-1]


# 背风的城塞悬在高处，下城与北崖之间故意留一线天。
LAND = [
    Platform("Silo",4,[
        (-39,9),(-37,12),(-34,11),(-31,8),(-30,5),(-27,6),(-23,6),
        (-20,5),(-19,2),(-21,.4),(-25,-.5),(-25,-4),(-27,-7),
        (-31,-8),(-35,-6),(-37,-4),(-36,0),(-38,3)]),
    Platform("Cistern",5.5,[
        (-32,14),(-30,17),(-25,18),(-19,20),(-15,18),(-14,14),(-16,11),
        (-13.8,8),(-13,5),(-15,3),(-18,4),(-21,7),(-26,9),(-29,9.4)]),
    Platform("Post",7,[
        (-12,22),(-7,24),(-4,21),(-.5,20.3),(2,17),(1,14),
        (-3,14),(-4.5,11),(-7,6),(-10,6),(-12,10),(-10.3,16)]),
    Platform("Sundial",5.5,[
        (2,10),(4,14),(7,17),(9,14),(14,14.3),(19,11),(15,8.5),
        (11,8.8),(8,7.6),(4,7.3)]),
    Platform("Bell",3.5,[
        (-23,-11),(-21,-6),(-17,-5),(-16,-1),(-13,1),(-10,.1),(-9,-3),
        (-11,-6),(-15,-7),(-17,-11),(-21,-12)]),
    # 沙舟转弯处每一岸都是一笔不同的风迹；不向中线铺满。
    Platform("Fork",4,[
        (4,.2),(6,3.7),(10,5.5),(14.5,4.2),(19,5.6),(22,2.7),
        (21,.4),(17,-1.2),(12,1),(8,-1.5),(5,-2)]),
    Platform("Prow",2.5,[
        (19,18),(21,20),(28,19.6),(32,21),(37,19),(37,15),(34,12),
        (38,10),(39,5),(36,3),(33,5),(31,11),(26,13),(21,14)]),
    Platform("Pier",2,[
        (23.6,7),(25,10),(29,9),(30,6),(28,2),(32,-2),(31,-5.5),
        (28,-6),(26,-3),(26,.4),(23,3.5)]),
    Platform("Slip",1.5,[
        (17,-13),(19,-9),(23,-6.3),(25,-7.7),(29,-8.5),(28,-13),
        (23,-16),(22,-20),(20,-24),(16,-23),(16.7,-19),(20,-15.7)]),
    Platform("Well",3,[
        (1,-9),(4,-5),(8,-5.5),(12,-3),(15,-3.6),(19,-5),
        (15,-9),(10,-10),(9,-12.1),(6,-11.6),(4,-12.4)]),
    Platform("Steps",2,[
        (-1,-17),(2,-15),(7,-15),(10,-13.5),(15,-14.6),(13,-18),
        (9,-19),(6,-19.3),(3,-21.5),(0,-21)]),
    # 前湾的狭脊逐渐扎进流沙。
    Platform("Mouth",1.5,[
        (-32,-16),(-29,-13),(-25,-11),(-23,-14),(-20,-15),(-15,-15.4),
        (-13,-18),(-17.4,-20.3),(-22,-19),(-28,-20)]),
    Platform("Bone",2,[
        (-10.8,-16),(-9,-13.5),(-5.5,-12),(-3,-14),(-5,-17),(-8,-19)]),
]

PLACES = {
    "Silo":"Silo Court Bazaar", "Cistern":"Cistern Loft Scribes", "Post":"Post Fin Scar",
    "Sundial":"Sundial Spur", "Bell":"Bell Scale", "Fork":"Fork Beacon", "Prow":"Shell Prow Anchor",
    "Pier":"Pier Reef", "Slip":"Slip Tail", "Well":"Bones Well", "Steps":"Steps Palm",
    "Mouth":"Mouth Shoal", "Bone":"Bone"
}
for p in LAND:
    for b in SHORES:
        if b.name in PLACES[p.name].split():
            b.height=p.height
LAND.extend(b for b in SHORES if b.scale)
