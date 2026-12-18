"""棋子的直挂物件，造型随用途分家，展示底座不在道具文件中。"""
from math import pi,cos,sin,tau
from prop_geometry import Sculpture,rect,ring,tr
from supply_models import cross,mark


def armor():
    g=Sculpture("ArmorShell")
    # 结果是能看见内衬与空心卡口的半封装，而不是一个几何色方块。
    phases=[-.22+i*2*pi/48 for i in range(48)]
    def band(z,ax,by,s):
        return [(ax*cos(t),by*sin(t),z+s*(abs(cos(t))**2)) for t in phases]
    outside=[band(.034,.35,.233,0),band(.114,.419,.276,.02),band(.39,.453,.318,.12),band(.475,.379,.245,.085)]
    inside=[band(.04,.279,.183,0),band(.13,.304,.193,.02),band(.37,.324,.211,.106),band(.475,.304,.173,.085)]
    g.loft(outside,['Iron','Iron','Silver'])
    for lo,hi in zip(inside,inside[1:]):
        g.rib(hi,lo,'Rubber')
    g.rib(inside[0],outside[0],'Iron')
    g.rib(outside[-1],inside[-1],'Silver')
    # 前胸重板向下缩，两侧扣耳同材但不盖住空心。
    plate=[(-.263,.29),(-.218,.144),(-.111,.093),(0,.069),(.111,.097),(.214,.138),(.261,.284),(.229,.364),
           (.114,.407),(0,.429),(-.111,.415),(-.226,.367)]
    def front(m,y):
        return [(u*m,y,.25+(z-.25)*m) for u,z in plate]
    g.loft([front(.91,-.276),front(1.02,-.302),front(1.02,-.32),front(.936,-.343),front(.795,-.351)],
           ['Iron','Ridge','Ridge','Silver'],'Iron','Ridge')
    g.extruded([(-.143,.285),(0,.161),(.143,.285),(.093,.346),(-.092,.346)],
               -.369,-.349,'Copper','Amber')
    for s in (-1,1):
        g.block(s*.372,.024,.19,.139,.211,.173,.045,'Iron','Ridge')
        g.block(s*.413,.024,.228,.087,.142,.076,.021,'Copper','Amber')
    return g


def field_kit():
    g=Sculpture("FirstAidKit")
    g.loft([tr(rect(.622,.438,.091),0,0,.016),tr(rect(.70,.52,.136),0,0,.11),
            tr(rect(.701,.52,.134),0,0,.303),tr(rect(.632,.451,.104),0,0,.394)],
           ['Ink','Jade','Mint'],'Ink','Mint')
    g.block(0,0,.394,.451,.335,.019,.061,'Ivory','Ivory','Ivory')
    mark(g,cross(),0,0,.414,.411,'Jade')
    g.sweep([(-.203,.252,.14),(-.167,.351,.142),(.162,.351,.142),(.203,.252,.14)],
            [(.037,.054)]*4,['Ink','Ridge','Ink'],'Ink','Ink',n=6)
    for x in (-.231,.228):
        g.block(x,-.230,.098,.093,.083,.149,.026,'Silver','Ivory')
    return g


def springs():
    g=Sculpture("SpringBoots")
    for k,a in [(0,-.12),(1,.17)]:
        x=(-.25,.24)[k]
        v=(-.04,.08)[k]
        g.block(x,v-.045,0,.36,.512,.093,.062,'Iron','Ridge',angle=a)
        g.block(x,v-.02,.07,.31,.447,.053,.052,'Ridge','Silver',angle=a)
        pts=[(x+.118*cos(t),v-.061+.143*sin(t),.121+.184*t/(2.52*tau))
             for t in (2.52*tau*i/84 for i in range(85))]
        g.sweep(pts,[(.027,.028)]*len(pts),['Copper']*84,'Amber','Amber',16)
        g.loft([tr(rect(.292,.437,.108),x,v-.046,.305,a),tr(rect(.314,.492,.114),x,v-.060,.347,a),
                tr(rect(.312,.469,.110),x,v-.046,.403,a),tr(rect(.291,.390,.098),x,v-.010,.459,a),
                tr(rect(.264,.326,.091),x,v+.031,.526,a)],
               ['Ocean','Jade','Jade','Jade'],'Ocean','Jade')
        g.loft([tr(rect(.27,.30,.077),x,v+.056,.433,a),tr(rect(.279,.29,.077),x,v+.059,.545,a),
                tr(rect(.265,.270,.065),x,v+.06,.58,a)],
               ['Ocean','Silver'],'Ocean','Ink')
        g.block(x,v-.18,.379,.164,.134,.053,.043,'Silver','Jade',angle=a)
    return g


def optic():
    """幻想透镜，不装在任何实际器械上；外凸晶体与单眼支架。"""
    g=Sculpture("ScopeLens")
    for i in range(2):
        g.block((-1)**i*.31,-.004,.029,.149,.451,.186,.052,'Iron','Ridge')
    g.sweep([(0,.267,.331),(0,.20,.331),(0,-.061,.331),(0,-.21,.331),(0,-.291,.331)],
            [(.265,.216),(.296,.244),(.296,.244),(.298,.248),(.261,.211)],
            ['Iron','Aubergine','Iron','Silver'],'Ink',None,48,phase=0)
    g.sweep([(0,-.29,.331),(0,-.319,.331),(0,-.344,.331),(0,-.366,.331),(0,-.379,.331),(0,-.394,.331)],
            [(.222,.185),(.217,.183),(.204,.174),(.177,.151),(.134,.115),(.044,.040)],
            ['Ocean','Cyan','Cyan','Cyan','Cyan'],None,'Cyan',48,phase=0)
    g.block(0,.034,.578,.147,.135,.054,.029,'Lilac','Silver')
    for x in (-.274,.274):
        g.block(x,.006,.226,.108,.238,.065,.035,'Ridge','Silver')
    return g


def echo():
    """非具体设备：双侧套环包住有断面反光的幻想回响晶。"""
    g=Sculpture("EchoToken")
    g.shell(0,0,[(.01,.287,.215),(.107,.319,.246),(.139,.319,.246),(.169,.287,.215)],
            ['Iron','Aubergine','Silver'],'Ink','Ink',n=10)
    for i in range(2):
        pts=[]
        for k in range(13):
            a=-pi*.12+k*pi*.103
            pts.append(((-1)**i*.265*sin(a),(-1)**i*.191*cos(a),.321+.225*cos(a)))
        g.sweep(pts,[(.041,.037)]*len(pts),['Silver','Lilac']*6,'Iron','Lilac',6)
    g.shell(0,0,[(.13,.055,.047),(.291,.194,.127),(.397,.203,.133),(.553,.09,.057),(.596,.024,.019)],
            [('Aubergine','Lilac'),('Lilac','Cyan'),('Cyan','Lilac'),'Ivory'],'Ivory','Aubergine',n=8,phase=pi/8)
    return g
