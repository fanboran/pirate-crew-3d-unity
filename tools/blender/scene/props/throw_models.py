"""抛投物只画原创游戏剪影，不描述现实功能。可见枢轴按包围盒上下居中。"""
from math import pi,cos,sin,tau
from prop_geometry import Sculpture,rect,tr,ring


def banana():
    g=Sculpture("SpringBanana")
    pts=[(-.486,.035,.349),(-.378,.032,.192),(-.187,.015,.141),
         (.038,-.014,.155),(.243,-.032,.249),(.408,-.006,.384),(.475,.002,.452)]
    sz=[(.04,.047),(.076,.094),(.108,.126),(.112,.132),(.082,.108),(.055,.078),(.043,.041)]
    colors=['Peel']*6
    g.sweep(pts,sz,colors,'Sienna','Leaf',32,curve=8)
    g.sweep([(.439,-.003,.413),(.501,.010,.495),(.519,.009,.536)],
            [(.051,.045),(.041,.042),(.027,.036)],['Leaf','Chalk'],'PeelShade','Wood',18,curve=4)
    g.axis((-.489,.036,.335),(-.505,.037,.361),.039,'Wood',14)
    return g


def boulder():
    g=Sculpture("LoadStone")
    rings=[]
    for row,(dx,dy,z,rx,ry) in enumerate([(.02,.01,.016,.43,.40),(-.028,.017,.195,.69,.61),
                                            (.032,-.025,.552,.70,.59),(-.04,.013,.875,.51,.46),
                                            (.073,.053,1.019,.251,.294)]):
        rings.append([(dx+a*(1+.10*sin(i*.64+.23*row)+.04*cos(i*1.21)),dy+b*(1-.12*cos(i*.541)),
                         z+(.056*sin(i*.63+.35*row) if row else 0)) for i,(a,b) in
                        enumerate(ring(rx,ry,32,-.268))])
    g.loft(rings,['Sienna','Sand','Sand','Chalk'],'Sienna','Chalk')
    # 一条宽且折进外轮廓的矿色脉，以相同棱面作坐标，不是裂纹贴图。
    def line(row,i,a,b):
        return tuple((1-b)*((1-a)*rings[row][i][j]+a*rings[row][(i+1)%32][j])+
                          b*((1-a)*rings[row+1][i][j]+a*rings[row+1][(i+1)%32][j])
                          for j in range(3))
    for i in range(12,22):
        a,b=rings[1][i],rings[1][(i+1)%32]
        nx,ny=(a[1]-b[1])*.065,(b[0]-a[0])*.065
        def p(u,v):
            x,y,z=line(1,i,u,v)
            return (x+nx,y+ny,z+.009)
        s=sin((i-12)*.48)*.09
        e=sin((i-11)*.48)*.09
        g.patch([p(0,.49+s),p(1,.49+e),p(1,.65+e),p(0,.65+s)],'Silver',True)
    return g


def fruit():
    g=Sculpture("CherryCharge")
    for i,(x,y,scale) in enumerate([(-.243,-.024,1),(.207,.06,.91)]):
        def fruit_layer(z,r):
            return (z*scale+.11*i,r*scale,r*scale*.962)
        g.shell(x,y,[fruit_layer(z,r) for z,r in [(0,.105),(.085,.216),(.24,.282),(.39,.246),(.436,.161),(.443,.073)]],
                ['Plum','Fruit',('Coral','Fruit','Fruit','Fruit'),'Fruit','Plum'],'Ceramic','Plum',36)
        hinge=(x*.74+.033*i,.082,.611-.031*i)
        g.sweep([(x,y,.426*scale+.11*i),hinge,(.026,-.003,.746)],
                [(.030,.029),(.040,.031),(.024,.027)],['Leaf','Jade'],'Leaf','Mint',18,curve=7)
    leaf=[(.018,-.017,.748),(.174,.048,.793),(.361,.107,.829),(.265,.181,.841),(.118,.135,.814)]
    g.loft([[(x,y,z-.022) for x,y,z in leaf],leaf],['Jade'],'Jade','Leaf')
    return g


def battery():
    g=Sculpture("BatteryBoard")
    g.loft([tr(rect(.567,.374,.091),0,0,0),tr(rect(.669,.462,.107),0,0,.059),
            tr(rect(.669,.462,.107),0,0,.123),tr(rect(.56,.374,.095),0,0,.174)],
           ['Ocean','Iron','Ridge'],'Iron','Jade')
    for s in (-1,1):
        g.block(s*.255,.001,.019,.101,.395,.116,.049,'Silver','Ridge')
    g.block(-.011,.019,.168,.413,.248,.080,.069,'Ink','Silver')
    g.block(-.021,.017,.250,.303,.195,.025,.049,'Jade','Mint')
    p=[(-.073,.062),(.03,.062),(-.007,.014),(.070,.014),(-.040,-.070),(-.005,-.015),(-.084,-.015)]
    g.stamped(p,.276,'Ivory')
    for j in range(4):
        g.block((j-1.5)*.102,-.219,.06,.052,.083,.042,.017,'Ivory','Ivory')
    return g


def doll():
    g=Sculpture("VotiveDoll")
    # 缩短肢体，大钮与裂木纹是角色，不做血污或现实配件。
    g.loft([tr(rect(.29,.28,.080),0,0,.115),
            tr(rect(.434,.31,.103),0,0,.166),
            tr(rect(.41,.29,.103),0,0,.455),
            tr(rect(.226,.221,.070),0,0,.512)],['Wood','Sand','Chalk'],'Wood','Sand')
    for k in (-1,1):
        g.sweep([(k*.114,.016,.169),(k*.153,-.016,.056),(k*.152,-.059,.01)],
                [(.090,.071),(.076,.063),(.072,.065)],['Wood','Copper'],'Wood','Sienna',18,curve=4)
        g.sweep([(k*.182,.01,.428),(k*.279,.026,.357),(k*.310,-.019,.278+k*.053)],
                [(.081,.072),(.069,.063),(.058,.055)],['Wood','Sand'],'Wood','Sienna',18,curve=4)
    g.shell(0,-.011,[(.468,.17,.127),(.536,.256,.192),(.739,.264,.201),(.844,.210,.16),(.873,.128,.11)],
            ['Wood','Sand','Sand','Chalk'],'Chalk','Wood',36)
    # 单颗大钮用宽凹眼，另一侧用两枚斜木楔。沿斜视仍识别。
    g.axis((.102,-.185,.692),(.102,-.227,.692),.075,'Aubergine',24,'Ink')
    for x in (.075,.129):
        g.axis((x,-.228,.695),(x,-.241,.695),.015,'Ivory',6)
    for z in (.632,.680):
        g.axis((-.083,-.179,z),(-.083,-.213,z+.03),.024,'Ink',4)
    g.block(0,-.15,.256,.126,.052,.109,.026,'Aubergine','Copper')
    return g


def anchor():
    """叉云状重锚外观，只用于卡通关卡与挂件同语义的轮廓。"""
    g=Sculpture("CloudAnchor")
    g.extruded([(-.097,.24),(.104,.24),(.106,.68),(.305,.78),(.304,.889),(.103,.872),(.102,1.123),
                (-.084,1.121),(-.089,.883),(-.303,.89),(-.301,.794),(-.096,.682)],
               -.075,.075,'Ridge','Iron','Iron')
    g.extruded([(-.614,.42),(-.535,.18),(-.345,.124),(-.20,.014),(.21,.012),(.386,.099),(.562,.241),(.618,.452),
                (.392,.401),(.371,.302),(.234,.223),(.092,.195),(-.127,.19),(-.325,.267),(-.374,.369)],
               -.085,.083,'Silver','Ridge','Ridge')
    for s in (-1,1):
        g.sweep([(s*.191,-.092,.14),(s*.315,-.100,.161),(s*.419,-.096,.244)],
                [(.028,.032)]*3,['Mint','Jade'],'Jade','Mint',6)
    for y in (-.091,.091):
        g.axis((0,y,.785),(0,y*1.29,.785),.113,'Ocean',10,'Amber')
    # 闭合圆眼用管环围出真实空口，而不是盖一块贴纸。
    g.sweep([(.131*cos(t),0,1.227+.136*sin(t)) for t in (tau*j/18 for j in range(19))],
            [(.048,.048)]*19,['Silver','Ridge']*9,None,None,8,normal=(0,1,0))
    return g


def barrel():
    g=Sculpture("SealedCask")
    g.shell(0,0,[(0,.307,.303),(.066,.345,.332),(.184,.359,.348),(.426,.432,.411),
                 (.607,.397,.381),(.820,.318,.305),(.873,.301,.292)],
            ['Iron','Copper','Wood','Wood','Wood','Copper'],'Wood','Iron',n=48)
    for z,r in ((.177,.382),(.573,.426),(.801,.34)):
        g.shell(0,0,[(z-.035,r-.031,r-.041),(z,r,r-.012),(z+.075,r,r-.012),(z+.107,r-.033,r-.043)],
                ['Iron','Ridge','Silver'],None,None,n=48)
    g.block(.052,-.049,.873,.283,.228,.051,.055,'Plum','Copper')
    g.block(.052,-.049,.925,.148,.126,.017,.028,'Copper','Copper')
    return g
