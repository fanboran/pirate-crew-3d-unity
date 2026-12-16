"""交换机本体。后方的「零」由钟环、分离的瞳孔、两列阵列机柜组成。"""
from machining import *
from layout import BY_ID
import random


def mount(u,z,y):
    # 圆盘向后斜 23°，使环面在游戏机位中接近正圆。
    return (u,20.30+z*.9205+y*.3907,8.55-z*.3907+y*.9205)


def hoop(g,r,w,a,b,depth,mat,n=30):
    g.tube([mount(r*cos(t),depth,r*sin(t)) for t in (a+(b-a)*i/n for i in range(n+1))],w,mat,8)


def screen(g,r,z,mat,n=48):
    g.face([mount(r*cos(tau*i/n),z,r*sin(tau*i/n)) for i in range(n)],mat)


def mainframe():
    g=Part("Halo")
    eye=Part("Eye")
    rotor=Part("Rotor")
    # 三层钟罩，断开的外轨、深槽边、16 进制齿。
    hoop(g,3.82,.56,0,tau,.40,HULL,72)
    hoop(g,3.50,.22,0,tau,-.045,NICKEL,72)
    hoop(g,3.36,.095,0,tau,-.26,AMBER,72)
    hoop(g,2.96,.26,0,tau,.035,JADE,72)
    hoop(g,2.76,.088,0,tau,-.17,MINT,72)
    screen(g,3.40,.11,INK)
    screen(g,2.68,.01,FACE)
    for j in range(4):
        a=pi*.5*j
        hoop(g,4.42,.22,a+.085,a+1.48,.32,JADE,21)
        hoop(g,4.45,.12,a+.14,a+1.45,.02,MINT if j!=1 else AQUA,21)
        hoop(g,4.89,.055,a+.36,a+1.25,.53,AMBER,16)
        hoop(rotor,3.05,.088,a+.05,a+1.16,-.26,FLUX,18)
        for k in range(8):
            t=a+k*tau/32
            p,q=(3.60,4.28) if not k%4 else (3.84,4.12)
            g.tube([mount(p*cos(t),-.16,p*sin(t)), mount(q*cos(t),-.16,q*sin(t))],
                   .126 if not k%4 else .058,BRASS if k%4 else MILK,6)
    # 从值班终端里探出头的像素瞳孔。外框是可读的尖括号，和底下复位口呼应。
    for side in (-1,1):
        for j in (-1,1):
            g.tube([mount(side*1.37,-.24,j*1.01),mount(side*2.31,-.24,0)],.185,AMBER,6)
        g.tube([mount(side*4.13,.10,-.15),mount(side*4.66,.10,-.15)],.46,HULL,12)
        g.tube([mount(side*4.60,.10,-.15),mount(side*5,.10,-.15)],.34,MINT,12)
    # 竖瞳和玻璃反光。
    for w,h,c,y in [(1.66,2.72,JADE,-.10),(1.38,2.41,MINT,-.16),(.78,1.75,INK,-.23)]:
        eye.face([mount(a,y,b) for a,b in rect(0,0,w,h,.27)],c)
    for x,y,l in [(-.36,.65,.41),(.20,.16,.18)]:
        eye.face([mount(a,-.29,b) for a,b in rect(x,y,l,l)],MILK)
    # 陶瓷悬臂与导线。天线组处于最后一个落脚点之外，前沿不压住角色。
    for s in (-1,1):
        for k in range(3):
            g.curve([(s*(.74+k*.59),19.6,2.3),(s*4.6,19.2,2.9),
                     (s*(7.4+k*.9),18.75,4.55+k*.89),(s*(5.1+k*.38),20.3,8.56+k*.4)],
                    .19 if k!=1 else .11, (HULL,STREAM,BRASS)[k],8)
        for k,h in enumerate((7.88,10.63,9.41,6.88)):
            x = s*(7.7+1.75*k)
            z = 19.3+.8*(k%2)
            g.box(x,z,h,1.59,2.26,h+3.25,HULL,.23,0,INK)
            for j in range(6):
                top=h-.73-j*.71
                g.box(x,z,top,1.63,2.31,.45,WALL,.14,0,HULL)
                g.box(x,z-1.17,top-.09,.9,.056,.14,NICKEL if j%3 else STREAM,.02)
                for i in range((k+j)%3):
                    g.box(x-.44+i*.22,z-1.19,top-.25,.13,.04,.10,AMBER,0)
            g.box(x,z,h+.11,1.56,2.08,.33,NICKEL,.18,0,JADE)
            g.box(x,z,h+.24,1.11,1.61,.15,HULL,.11)
            for j in (-1,0,1):
                g.box(x+j*.27,z,h+.29,.14,1.28,.08,MINT if k%2 else BRASS,.02)
            for j in (-1,1):
                g.box(x+j*.62,z-1.13,h-.31,.084,.14,3.79,TRACE if k%2 else COPPER,.018)
            if k==1:
                g.disc(x,z,h+.55,.40,.31,NICKEL,12,HULL)
                g.disc(x,z,h+2.32,.094,1.84,JADE,8)
                g.disc(x,z,h+2.45,.136,.32,AMBER,8)
            if k%2==0:
                g.curve([(x,z,h-2),(x+s*.43,21.9,h+1.4),
                         (s*5.4,23.0,10.45),(s*3.4,21,9.27)],.17,HULL)
        # 时钟散热阵列背后两束下行光缆。
        for j in range(4):
            x=s*(7.90+j*.43)
            g.curve([(x,19.16,5.2),(x,18.97,1.9),(s*(5.75+j*.3),16.77,1.36),
                     (s*(3.1+j*.23),15.4,3.46)],.116,(HULL,COPPER,STREAM,HULL)[j])
    return [g,eye,rotor]


def patch_cables():
    g=Part('Patch')
    # 下挂接线，不在上面做桥；局部留出无连线的断路，作为深度参照。
    for s in (-1,1):
        label='W' if s<0 else 'E'
        for k,(src,dst,drop,n,mat) in enumerate((
            ('Power','Cache',4.2,4,STREAM),('Cache','Register',3.8,2,BRASS),
            ('Register','Clock',4.8,3,STREAM),('Clock','Switch',4.8,4,BRASS),
            ('Input','Bridge',3.35,3,STREAM),('Power','Buffer',3.6,3,STREAM),
            ('Bridge','Switch',3.7,2,BRASS),('Bus','Pin',3.2,2,STREAM),
            ('Port','Reset',3.55,3,STREAM),('Input','Bus',4.1,2,COPPER),
            ('Bus','Port',4.2,3,STREAM))):
            a=BY_ID.get(src+label,BY_ID.get(src))
            b=BY_ID.get(dst+label,BY_ID.get(dst))
            dx,dz=b.x-a.x,b.z-a.z
            norm=hypot(dx,dz)
            for j in range(n):
                off=(j-n*.5)*.34 + (.98*s if src=='Clock' else 0)
                ax,az=a.x+dz/norm*off,a.z-dx/norm*off
                bx,bz=b.x+dz/norm*off,b.z-dx/norm*off
                y=min(a.h,b.h)-drop-j*.26
                g.curve([(ax,az,a.h-.86),(ax+dx*.18,az+dz*.18,y),
                         (bx-dx*.20,bz-dz*.20,y),(bx,bz,b.h-.86)],
                        .126 if j else .20,mat if j==1 else HULL,7,k*.74,12)
    return [g]


def coil():
    g=Part('Transformers')
    for s in (-1,1):
        # 旁路变压器，裸铜线圈的负空间和独立 8 位状态指示。
        x,z=s*31.85,4.0
        g.box(x,z,-.27,2.57,5.08,2.5,WALL,.46,0,INK)
        for i in (-1,1):
            p=z+1.26*i
            g.disc(x,p,3.45,.74,4.52,HULL,24,INK)
            for j in range(8):
                g.disc(x,p,-.16+j*.395,.85,.27,BRASS if i==s else JADE,20,COPPER if i==s else WALL)
            g.disc(x,p,3.07,.92,.18,NICKEL,20,HULL)
            g.disc(x,p,3.21,.78,.15,AMBER if i==s else MINT,20)
            g.disc(x,p,3.61,.68,.37,WALL,20,INK)
            g.ring(x,p,3.63,.52,.14,JADE if i==s else BRASS,20)
            g.curve([(x,p,3.60),(x,p,6.22),(s*29.1,6.9,5.24),(s*28.2,7.25,-.68)],.13,
                    COPPER if i==s else STREAM)
        # 舌片只在边缘以下探出，和可落脚的绿边框有意错层。
        for j in range(8):
            g.box(x+(j-3.5)*.24,z-2.63,-.54,.14,.58,.58,BRASS if j%3!=1 else TRACE,.021,0,COPPER)
        for i in range(3):
            g.curve([(x,3+i,-1),(x+s*1.16,3+i,-5.2),(s*28,1+i,-5.4),(s*27,2+i,.6)],
                    .14,HULL if i!=1 else STREAM)
    return [g]


def matrix():
    g=Part('Rain')
    g.face([(-21,-21,-10),(21,-21,-10),(21,21,-10),(-21,21,-10)],INK,
           uv=[(0,0),(1,0),(1,1),(0,1)])
    # 背景合成仍用项目的 0/1；远处另有不规则、不同深度的数据碎片。
    bits=Part('Bits')
    rng=random.Random(528)
    for i in range(108):
        x,z,y = rng.uniform(-32,32),rng.uniform(-16,27),rng.uniform(-5,-1.7)
        l=rng.choice([.16,.17,.22,.35,.47])
        bits.box(x,z,y,l,l,l,DUST if i%8 else TRACE,0,pi*.25,HULL)
    return [g,bits]


def signal():
    return mainframe()+patch_cables()+coil()+matrix()
