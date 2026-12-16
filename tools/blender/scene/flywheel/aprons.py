"""从机器的接口向外反推板缝、辊痕、扇形检修口与系固轨。坐标均相对各自工位。"""
from steel import *


def outline(x,y,w,h,c):
    a,b=w/2,h/2
    tl,tr,br,bl=(c,)*4 if isinstance(c,(int,float)) else c
    assert max(tl+tr,bl+br)<w and max(tl+bl,tr+br)<h
    return [(x-a+bl,y-b),(x+a-br,y-b),(x+a,y-b+br),(x+a,y+b-tr),
            (x+a-tr,y+b),(x-a+tl,y+b),(x-a,y+b-tl),(x-a,y-b+bl)]


def flange(m,x,y,w,h,c=.22,mat=steel,bolts=False):
    # 深槽只占外缘，朝光的一侧压出一道薄银切口。
    prism(m,outline(x,y,w,h,c),.001,.005,grey)
    prism(m,outline(x,y,w-.115,h-.115,c),.006,.006,mat)
    if bolts:
        for i in (-1,1):
            dot(m,x+.27*w*i,y-h*.5+.20,.013,.082,grey,n=6,h=.008)
            dot(m,x+.27*w*i,y-h*.5+.20,.021,.04,tin,n=6,h=.006)


def run(m,points,width,paint,z=.017,offset=0):
    """沿折线拼一根双 135° 内切的嵌条。拐点共边，禁止每段贴一个独立的矩形。"""
    v=[Vector(p) for p in points]
    n=[]
    for a,b in zip(v,v[1:]):
        d=(b-a).normalized()
        n.append(Vector((-d.y,d.x)))
    pair=[]
    for i,p in enumerate(v):
        a=n[max(i-1,0)]
        b=n[min(i,len(n)-1)]
        axis=(a+b).normalized()
        off=axis*(width*.5/axis.dot(b))
        mid=p+axis*(offset/axis.dot(b))
        pair.append((tuple(mid-off),tuple(mid+off)))
    for a,b in zip(pair,pair[1:]):
        prism(m,[a[0],b[0],b[1],a[1]],z,.007,paint)


def gutter(m,path,hot=False):
    # 墙根有封边，线路在设备接头处消失。没有墙的敞口不画同一套收边。
    run(m,path,.62,grey,.014)
    run(m,path,.39,black,.022)
    run(m,path,.17,orange if hot else tin,.030)
    for x,y in (path[0],path[-1]):
        dot(m,x,y,.039,.23,grey,h=.012)
        dot(m,x,y,.051,.155,orange if hot else steel,h=.011)


def grate(m,x,y,length,breadth=.54,angle=0):
    t=surface()
    band(t,0,0,.015,length,breadth,grey,h=.01)
    band(t,0,0,.026,length-.13,breadth-.13,black,h=.009)
    n=max(3,round(length/.26))
    for i in range(n):
        u=(length-.22)*((i+.5)/n-.5)
        band(t,u,0,.035,.112,breadth-.08,tin,h=.01)
    embed(m,t,(x,y,0),angle)


def tread(m,x,y,length,width,angle=0,paint=cream,n=3):
    """通行板按实际出入口宽度拼接。切口只在起止端，接缝反向相错。"""
    t=surface()
    edge=width*.28
    for i in range(n):
        w=length/n
        cut=min(edge,w*.24)
        c=(cut if i==0 else .09,.09,cut if i==n-1 else .09,.09)
        flange(t,(i+.5)*w-length*.5,0,w-.035,width,c,paint,False)
    for s in (-1,1):
        for i in range(3):
            u=length*.5-.37-.18*i
            band(t,s*u,.12*s,.025,.087,width*.49,tin if i else grey,h=.009)
    embed(m,t,(x,y,0),angle)


def tracks(m,x,y,length,width,angle=0,end=True):
    # 两道滚靴痕在装卸位外侧消失。内端止挡有横向冲击垫，轮缘只在重压一侧发亮。
    t=surface()
    for s in (-1,1):
        v=s*width*.5
        band(t,0,v,.016,length,.39,grey,h=.008)
        band(t,0,v,.025,length-.06,.18,steel,h=.007)
        band(t,0,v+s*.043,.032,length-.11,.057,cream,h=.007)
        for i in range(3):
            u=length*(-.27+.32*i)
            band(t,u,v+s*.245,.024,.31,.13,grey,h=.008)
        if end:
            band(t,.46*length,v,.038,.24,.65,black,h=.01)
            band(t,.46*length,v,.048,.135,.53,yellow,h=.008)
    embed(m,t,(x,y,0),angle)


def shoe(m,x,y,w,d,c,paint=orange):
    flange(m,x,y,w,d,c,grey)
    for s in (-1,1):
        a=x+s*(w*.5-c-.08)
        b=y-d*.5+.20
        run(m,[(a-.29*s,b),(a,b),(a+s*(c-.04),b+c-.04),
               (a+s*(c-.04),b+c+.39)],.20,paint,.015)
        dot(m,a-.09*s,b+.23,.023,.108,steel,h=.016)
        dot(m,a-.09*s,b+.23,.039,.061,black,h=.005)


def mooring(m,x,y,angle,extent):
    # 只有吊货开口保留这一对沉入式系环，旁边留出完整的接货面。
    t=surface()
    for s in (-1,1):
        u=s*extent
        dot(t,u,0,.013,.32,grey,12,h=.011)
        dot(t,u,0,.024,.226,black,12,h=.011)
        band(t,u,0,.036,.47,.105,steel,h=.015)
        band(t,u-.52*s,0,.015,.21,.50,cream,h=.02)
        band(t,u-.86*s,0,.015,.21,.50,cream,h=.02)
    embed(m,t,(x,y,0),angle)


def sand_ring(m,x,y,r,n,paint):
    # 转动设备外的分体压环、等角止动螺栓。
    t=surface()
    collar(t,r-.18,r+.10,.004,.012,grey)
    collar(t,r-.065,r+.03,.016,.016,paint)
    for j in range(n):
        a=tau*j/n
        band(t,r*cos(a),r*sin(a),.033,.49,.19,grey,a,h=.013)
        dot(t,r*cos(a),r*sin(a),.046,.072,steel,h=.01)
    embed(m,t,(x,y,0))


def floor(m,p):
    key=p.key
    if key=='Bed':
        # 斜装飞轮：两脚、两轴箱、下导块的固定孔按同一个斜率走，外沿才折回厂房轴。
        from plant import SKEW
        t=surface()
        for s in (-1,1):
            shoe(t,s*4.35,1.81,3.87,2.33,.46)
            shoe(t,s*6.62,0,2.4,3.40,.38)
            gutter(t,[(s*6.62,-1.5),(s*6.62,-1.88),(s*6.02,-2.48),(s*2.5,-2.48)],True)
        shoe(t,0,-1.45,5.69,3.01,.57,yellow)
        embed(m,t,yaw=SKEW)
        grate(m,2.5,-3.94,6.9)
    elif key=='Gallery':
        flange(m,-4.55,1.10,4.38,3.22,(.8,.2,.2,.87),steel)
        flange(m,3.81,.9,5.51,3.48,(.16,1.24,.21,.91),steel,True)
        gutter(m,[(-6.31,.01),(-5.29,-1.01),(-2.36,-1.01),(-1.40,-.05),
                  (-1.40,1.52),(-.5,2.42),(1.29,2.42)],True)
        tread(m,1.3,-1.90,9.33,1.39,n=4)
        grate(m,6.49,.18,3.24,.45,pi/2)
    elif key=='Hammer':
        shoe(m,0,0,11.26,7.92,.74,yellow)
        grate(m,-.47,-4.18,4.9,.47)
        for s in (-1,1):
            strip(m,(s*3.84,-4.17,.019),0,1.55,.48)
            gutter(m,[(s*5.47,-.38),(s*5.47,-2.63),(s*4.5,-3.6)],True)
    elif key=='Operator':
        # 人行面到冲床面前突然中断，挡油沟的另一侧留出换模碰擦带。
        tread(m,1.9,-.87,6.65,2.03,n=3)
        flange(m,-3.29,-.02,3.28,4.29,(.38,.76,.54,.26),steel)
        tracks(m,-3.31,.65,3.28,1.59,pi/2,False)
        gutter(m,[(-1.78,.15),(-1.78,.67),(-.99,1.46),(3.75,1.46),(4.6,.61)],True)
        grate(m,1.09,2.08,4.78,.37)
    elif key=='Hoist':
        sand_ring(m,-.06,.84,2.10,10,orange)
        gutter(m,[(1.94,.8),(1.94,-1.6),(1.31,-2.23),(.08,-2.23)],True)
        grate(m,.24,-3.09,3.8,.55)
    elif key=='Dies':
        flange(m,-1.82,.03,2.8,4.13,(.53,.3,.22,.37),steel)
        tracks(m,-.06,.0,5.96,2.05,pi)
        gutter(m,[(1.1,1.82),(2.23,1.82),(3.04,1.01),(3.04,-.21)])
    elif key=='Sensor':
        # 折窗底墙：排水沟遇见门口让开，踏板从门槛延伸到大工装盘。
        shoe(m,-.55,1.0,4.76,3.50,.79,green)
        tread(m,-.55,-1.85,2.04,1.94,-pi/2,n=2)
        gutter(m,[(2.2,1.27),(2.2,-.95),(1.53,-1.62),(.69,-1.62)])
        grate(m,-1.93,-1.47,1.55,.51,pi/2)
    elif key=='Kiln':
        shoe(m,-.18,.22,8.14,8.61,.79)
        for x in (-2,1.42):
            grate(m,x,-4.64,2.96,.70)
        gutter(m,[(4.39,3.03),(4.39,-3.09),(3.29,-4.19),(2.66,-4.19)],True)
        strip(m,(-4.50,.04,.022),pi/2,5.19,.48,orange)
    elif key=='Gauge':
        flange(m,-2.70,.93,4.21,3.86,(.34,.20,1.14,.31),steel)
        tread(m,1.52,.0,6.56,1.81,n=3)
        tracks(m,0,-1.71,2.85,2.25,pi/2)
        gutter(m,[(-4.45,-.58),(-3.32,-1.71),(-2.05,-1.71)])
        grate(m,1.23,2.23,4.85,.72)
    elif key=='Scanner':
        shoe(m,0,0,5.32,5.69,.75,green)
        grate(m,-.19,-3.02,3.23,.43)
    elif key=='Winch':
        for s in (-1,1):
            shoe(m,3.58*s,0,2.01,6.03,.33,yellow)
        tracks(m,-.04,.01,6.70,2.45,pi/2,False)
        for i in (-1,1):
            flange(m,1.93*i,0,1.05,5.43,.3,steel)
        mooring(m,0,-3.08,0,2.07)
    elif key=='Elbow':
        # 进入平台后折回半个工位，内外轨的转角同心；另一头咬住斜向升降段。
        bend=[(-3.41,-1.9),(-1.76,-1.9),(-.17,-.31),(-.17,.95),(-2.19,2.97)]
        run(m,bend,2.65,grey,.012)
        run(m,bend,2.33,tin,.021)
        for side in (-1,1):
            run(m,bend,.26,black,.029,side)
            run(m,bend,.105,steel,.037,side)
        for q in (-1.79,-1.33,-.87):
            band(m,-2.55,q-.57,.041,.19,.33,cream,h=.009)
        flange(m,2.03,.51,2.10,5.75,(.29,.2,.44,.58),steel)
        grate(m,.46,-3.69,3.41,.55)
    elif key=='Pack':
        flange(m,2.93,1.27,4.77,5.02,(.96,.42,.59,.18),steel)
        flange(m,-1.0,2.62,3.49,2.41,.42,steel)
        tracks(m,.04,-.39,9.81,2.28,0)
        # 两条窄轨穿过起重机，伸到打包点，休止处有磨亮的挡块。
        tracks(m,-.09,2.21,3.15,2.42,-pi/2)
        grate(m,-4.79,-.22,4.29,.69,pi/2)
        mooring(m,.0,-3.68,0,2.37)
    elif key=='Chiller':
        sand_ring(m,1,.49,2.31,12,orange)
        gutter(m,[(-1.19,1.83),(-1.85,1.83),(-2.63,1.05),(-2.63,-1.06),
                  (-1.66,-2.03),(-.14,-2.03)],True)
        grate(m,.61,-2.53,2.69,.49)
    elif key=='Stock':
        # 码头靠海的边是系泊口，箱位向吊车开口。车轮从正面推来，绕开堆垛。
        flange(m,-3.85,.03,4.51,6.46,(1.1,.23,.35,.38),steel)
        flange(m,3.87,-1.92,4.19,3.23,(.29,1.13,.19,.5),steel)
        tracks(m,-.12,.67,6.66,1.88,-pi/2)
        tracks(m,3.38,1.40,5.11,1.78,pi)
        mooring(m,-.06,-3.68,0,1.82)
    elif key=='Outrigger':
        tracks(m,0,.0,5.74,1.74,-pi/2)
        strip(m,(0,2.81,.023),0,1.54,.43,cream)
    elif key=='Packer':
        flange(m,.77,1.41,4.99,2.32,(.28,.46,.14,.87),steel)
        tracks(m,.04,-1.36,6.87,1.57,0,False)
        strip(m,(-2.97,1.01,.02),pi/2,1.49,.49,cream)
    elif key=='Receipt':
        tracks(m,.00,.36,6.82,1.53,pi,False)
        grate(m,2.32,.19,2.17,.55,pi/2)
    elif key=='Freight':
        flange(m,.40,-1.18,4.44,4.53,(.85,.44,.92,.42),steel)
        tracks(m,.14,1.79,3.52,2.60,-pi/2)
        mooring(m,-2.22,-.12,pi/2,1.87)
    else:
        raise AssertionError('未设计工位地面：'+key)
