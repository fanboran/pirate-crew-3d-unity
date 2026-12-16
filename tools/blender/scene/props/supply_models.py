"""空投容器与弹药备件。箱种是提案预制体，由调用方决定放入什么。"""
from math import pi,sin,cos,tau
from prop_geometry import Sculpture,rect,tr,ring


def cross():
    return [(-.30,-.11),(-.11,-.11),(-.11,-.30),(.11,-.30),(.11,-.11),(.30,-.11),
            (.30,.11),(.11,.11),(.11,.30),(-.11,.30),(-.11,.11),(-.30,.11)]


def mark(g,poly,x,y,z,s,color,angle=0):
    g.stamped([(u*s,v*s) for u,v in poly],z,color,x,y,angle)


def label(g,w,d,z,color,badge,s):
    g.block(0,0,z,w,d,.054,.09,'Ink','Ridge',color)
    mark(g,badge,0,0,z+.055,s,'Ivory')


def supply(style):
    props={
        'AirdropSupply':(1.51,1.03,.78,"Jade","Mint","Ink","Ridge","Ivory"),
        'AirdropReserve':(1.73,1.22,.92,"Sienna","Amber","Iron","Copper","Chalk"),
        'AirdropCare':(1.22,.98,1.08,"Ocean","Cyan","Ink","Silver","Ivory"),
    }
    w,d,h,skin,top,liner,frame,text=props[style]
    g=Sculpture(style)
    # 悬角与底托同一剪影，高箱脚包边、低箱大斜盖，两者旋转都不会认错。
    g.loft([tr(rect(w*.82,d*.85,.15),0,0,.11),
            tr(rect(w,d,.18),0,0,.25),
            tr(rect(w*.96,d*.95,.17),0,0,h-.16),
            tr(rect(w*.92,d*.94,.17),0,0,h-.06)],
           [frame,skin,liner],liner,liner)
    for x in (-1,1):
        for y in (-1,1):
            g.block(x*(w*.34),y*(d*.32),0,w*.17,d*.21,.27,.055,liner,frame)
    g.loft([tr(rect(w*.95,d*.93,.16),0,0,h-.041),
            tr(rect(w*1.04,d*1.04,.19),0,0,h+.005),
            tr(rect(w*1.04,d*1.04,.18),0,0,h+.105),
            tr(rect(w*.94,d*.89,.18),0,.027,h+.241)],
           [liner,frame,top],liner,top)
    for x in (-1,1):
        u=x*w*.31
        g.loft([tr(rect(.173,d*.85,.045),u,0,h+.166),
                tr(rect(.173,d*.92,.043),u,0,h+.225),
                tr(rect(.128,d*.84,.041),u,.001,h+.272)],
               [liner,frame],liner,frame)
        # 盖缩一道缝，扣片在缝处外凸，不在面上排铆钉。
        g.block(u,-d*.465,h-.245,.223,.118,.26,.037,frame,text,liner)
        g.block(u,-d*.527,h-.141,.126,.048,.09,.018,text)
    for s in (-1,1):
        y=-.06*s
        x=s*w*.498
        g.sweep([(x,y-d*.19,h*.55),(x+s*.10,y-d*.145,h*.59),
                 (x+s*.10,y+d*.145,h*.59),(x,y+d*.19,h*.55)],
                [(.05,.047)]*4,[frame,frame,frame],liner,liner,n=8)
    if style=='AirdropCare':
        label(g,.58,.53,h+.242,'Jade',cross(),.60)
    elif style=='AirdropReserve':
        label(g,.62,.59,h+.243,'Copper',
              [(-.44,-.30),(.44,-.30),(.34,.25),(.11,.25),(.11,.43),(-.11,.43),(-.11,.25),(-.34,.25)],.56)
        # 防护前缘的三根独立加厚横档只走下半身，正侧面都能看片。
        for t in (-1,0,1):
            for side in (-1,1):
                g.block(w*.27*t,side*d*.48,.19,w*.165,.083,h*.33,.037,frame,liner)
    else:
        label(g,.59,.51,h+.244,'Ocean',
              [(-.43,.12),(0,-.39),(.43,.12),(.237,.12),(.237,.36),(-.237,.36),(-.237,.12)],.57)
    return g


def ammo():
    """三枚宽头补给筹在一只开顶短匣内。发白的是库存，不是弹药壳或真实弹头。"""
    g=Sculpture("AmmoSpares")
    g.block(0,0,0,.84,.46,.108,.067,'Ink','Ridge','Ocean')
    for s in (-1,1):
        g.block(0,s*.198,.083,.785,.085,.146,.039,'Ocean','Silver')
        g.block(s*.385,0,.103,.086,.321,.147,.035,'Ocean','Ridge')
    for i,h in enumerate((.291,.354,.316)):
        x=(i-1)*.205
        g.loft([tr(rect(.17,.209,.046),x,.034,.102),
                tr(rect(.183,.237,.053),x,.034,.155),
                tr(rect(.183,.237,.053),x,.035,h-.053),
                tr(rect(.144,.188,.049),x,.035,h)],
               ['Ridge','Jade','Mint'],'Ridge','Mint')
        g.block(x,.035,h,.107,.108,.022,.017,'Ivory')
        g.block(x,-.18,.228,.09,.034,.033,.012,'Ivory')
    return g


def barricade():
    """常驻掩体是棕木错拼与粗护角，不带供给章纹。"""
    g=Sculpture("BarricadeCrate")
    w,d,h=1.20,.94,.97
    g.block(0,0,.074,w*.87,d*.86,h*.82,.14,'Sienna','Wood')
    for y in (-1,1):
        for i in range(3):
            g.block(0,y*d*.436,.198+i*.212,w*.81,d*.122,.183,.031,
                    'Wood','Sand','Chalk' if i==2 else 'Wood')
    for x in (-1,1):
        for y in (-1,1):
            g.block(x*w*.409,y*d*.392,0,w*.119,d*.167,h,.035,'Wood','Chalk')
    for s in (-1,1):
        g.block(0,s*d*.42,.07,w*.98,.18,.126,.036,'Iron','Ridge')
        g.block(0,s*d*.42,.828,w*.98,.18,.126,.036,'Iron','Ridge')
        g.sweep([(-.44,s*d*.50,.21),(.43,s*d*.50,.785)],[(.068,.073)]*2,
                ['Chalk'],'Sand','Sand',n=4)
    for i in range(4):
        g.block((i-1.5)*.221,0,.89,.198,.703,.075,.028,'Wood','Chalk')
    return g


def canopy():
    """独立伞盖视觉件，伞面到挂点的距离由游戏表现选择，不含运动逻辑。"""
    g=Sculpture("CloudCanopy")
    shells=[
        tr(ring(rx,ry,24,0),0,0,z)
        for z,rx,ry in [(1.93,.80,.625),(2.16,.724,.565),(2.37,.56,.435),(2.55,.29,.23),(2.59,.079,.060)]]
    g.loft(shells,[('Ocean','Ocean','Cyan','Cyan','Cyan','Ocean')]*4,None,'Ivory')
    inner=[tr(ring(rx,ry,24,0),0,0,z) for z,rx,ry in [(1.93,.78,.607),(2.17,.683,.529),(2.43,.39,.3),(2.48,.072,.063)]]
    for a,b in zip(inner,inner[1:]):
        g.rib(b,a,'Ceramic')
    g.rib(shells[0],inner[0],'Ivory')
    for i,(x,y) in enumerate(ring(.759,.60,6,pi/6)):
        t=.93 if i%2 else .89
        g.axis((x,y,1.94),(x*.14,y*.16,t),.019,'Silver',6)
    g.block(0,0,.82,.32,.25,.19,.06,'Iron','Ridge')
    return g
