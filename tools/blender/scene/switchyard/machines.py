"""机芯与两端物理设备。数据阵列采用成套斜切卡槽，不用漂浮小装饰填空。"""
from machining import *


def fillet_cube(g,x,z,y,edge,t):
    """一次截去十二条边和八个角。每面各一层铣槽 + 一块自发光芯片。"""
    def xyz(i,s,u,v,r):
        p=[x,z,y]
        p[i]+=s*r
        p[(i+1)%3]+=u
        p[(i+2)%3]+=v
        return p
    w=edge*.5
    q=w-t
    for i in range(3):
        for s in (-1,1):
            def surface(r,l,c):
                pts = [xyz(i,s,u,v,r) for u,v in rect(0,0,l,l,.11*l)]
                g.face(pts if s==1 else pts[::-1],c)
            face=[xyz(i,s,u,v,w) for u,v in rect(0,0,q*2,q*2)]
            g.face(face if s==1 else face[::-1], [TRACE,MINT,FLUX][i])
            surface(w+.012,1.68*q,JADE)
            surface(w+.023,1.41*q,CORE)
            surface(w+.038,.70*q,MILK)
            for j in (-1,1):
                pts=[xyz(i,s,u,v,r) for u,v,r in [(j*q,-q,w),(j*w,-q,q),(j*w,q,q),(j*q,q,w)]]
                g.face(pts if s*j==1 else pts[::-1],FLUX)
    for i in (-1,1):
        for j in (-1,1):
            for k in (-1,1):
                pts=[(x+i*w,z+j*q,y+k*q),(x+i*q,z+j*w,y+k*q),(x+i*q,z+j*q,y+k*w)]
                g.face(pts if i*j*k==1 else pts[::-1],MILK)


def core():
    """浮空寄存器、两对弯臂、各转动一半的方形止推环。中间无可落脚平面。"""
    rotor=Part('Core')
    clamp=Part('Clamps')
    cage=Part('FloatCage')
    fillet_cube(rotor,0,0,1.88,1.92,.20)
    # 双层中断的钢框。每个角都是一个带内衬和白绿触点的定位爪。
    for i in range(4):
        a=i*pi*.5+pi*.25
        for j in (-1,1):
            r=2.01
            def tip(u,v,y):
                return (u*cos(a)-v*sin(a),u*sin(a)+v*cos(a),1.88+y)
            path=[tip(r-.48,-.86,j*.62),tip(r,0,j*.62),tip(r-.48,.86,j*.62)]
            cage.tube(path,.11,JADE,4)
            cage.tube([tip(r-.46,-.76,j*.62),tip(r+.032,0,j*.62),tip(r-.46,.76,j*.62)],.058,FLUX,4)
        cage.tube([tip(2.01,0,-.73),tip(2.01,0,.73)],.095,NICKEL,4)
        x,z=cos(a)*2.82,sin(a)*2.82
        # 底座向下消失在虚空里，没有横跨空洞的灰面。
        clamp.box(x,z,-1.31,.79,1.50,1.75,INK,.13,a,HULL)
        clamp.box(x,z,-1.28,.99,1.61,.35,NICKEL,.1,a,WALL)
        clamp.box(x,z,-.45,.62,1.37,.88,WALL,.11,a,JADE)
        clamp.box(x,z,-.29,.84,1.51,.22,MINT,.11,a,NICKEL)
        clamp.box(x,z,-.24,.51,1.24,.05,FLUX,.08,a)
        for side in (-1,1):
            clamp.tube([tip(k,side*.38,h-1.88) for k,h in [(2.50,-1.73),(2.04,-1.49),(1.50,-1.49)]],
                       .107,STREAM,6,i*.47)
    clamp.tube([(0,0,-4.3),(0,0,-1.8)],.55,INK,12)
    for i,r in enumerate([1.77,1.39,.81]):
        h=-1.74+i*.34
        clamp.disc(0,0,h,r,.22,WALL,16,NICKEL)
        clamp.ring(0,0,h+.012,r*.94,.125,STREAM,24)
    clamp.disc(0,0,-.84,.47,.32,CORE,12,MINT)
    return [rotor,clamp,cage]


def storage():
    """西面磁带式卡匣箱。弯折到背面的长卡片不构成可登上的板面。"""
    g=Part('WestBank')
    servo=Part('WestReader')
    # 红绿电路环境中只用冷暖不同的薄荷白。卡片像一叠倒立的打孔纸。
    for i in range(4):
        x,z=-35.40+.52*i,2.62-1.12*i
        h=[4.82,3.85,3.06,2.3][i]
        a=-.24
        g.box(x,z,h,2.12,.50,8.5,HULL,.12,a,JADE)
        g.box(x,z,h+.13,2.24,.62,.31,FLUX,.13,a,NICKEL)
        for j in range(4):
            u=(j-1.5)*.434
            def face(side,top,d,w,c):
                v=side*.26
                g.box(x+u*cos(a)-v*sin(a),z+u*sin(a)+v*cos(a),top,w,.08,d,c,.012,a,c)
            for side in (-1,1):
                face(side,h-.47,1.16-.2*(j%2),.27,INK)
                face(side,h-.50,.69-.15*((j+i)%3),.15,MINT if j==i else NICKEL)
        g.box(x,z,h-2.41,2.19,.55,.15,MINT,.06,a,TRACE)
    # 联动读头在卡片表面上下扫描。
    for s in (-1,1):
        g.box(-34.15+s*1.4,-1.44,1.6,.32,.6,6,JADE,.07,0,HULL)
        g.box(-34.15+s*1.4,-1.44,1.7,.32,.6,.30,NICKEL,.07,0,FLUX)
        servo.box(-34.15+s*1.4,-1.40,-.26,.57,.74,.70,NICKEL,.08,0,WALL)
    servo.box(-34.15,-1.75,-.32,2.89,.33,.43,MINT,.1,0,FLUX)
    g.box(-34.5,.03,-2.5,3.5,5.76,.67,WALL,.28,-.24,HULL)
    g.box(-34.5,.03,-3.18,3.33,5.56,.13,NICKEL,.28,-.24,MINT)
    for j in (-1,1):
        g.curve([(-34,1.36*j,-2.85),(-33,3*j,-3.8),(-31,3.5*j,-2.8),(-30.2,4.57*j,-.03)],.21,JADE)
        g.curve([(-34,1.05*j,-2.5),(-33,3*j,-3.3),(-31,3.5*j,-2.55),(-30.1,4.57*j,-.05)],.08,STREAM)
    return [g,servo]


def flux():
    """东面感应仓。纵置飞轮以三片刃形窗口暴露内部绕线。"""
    g=Part('EastBank')
    wheel=Part('EastDrum')
    def p(u,v,h):
        return (34.65+u,v*.92+h*.39,.9-v*.39+h*.92)
    def arc(mesh,r,d,start,extent,l,c,n=24):
        mesh.tube([p(r*cos(t),d,r*sin(t)) for t in (start+extent*i/n for i in range(n+1))],l,c,8)
    arc(g,2.44,.4,0,tau,.43,JADE,48)
    arc(g,2.57,-.02,0,tau,.12,NICKEL,48)
    arc(g,2.21,.11,0,tau,.15,MINT,48)
    for i in range(3):
        a=i*tau/3
        arc(wheel,1.8,-.16,a,1.62,.23,WALL,14)
        arc(wheel,1.84,-.39,a+.03,1.5,.10,FLUX,14)
        wheel.tube([p(r*cos(t+a),-.21,r*sin(t+a)) for r,t in [(.61,.10),(1.26,.32),(1.87,.87)]],
                   .25,NICKEL,6)
    for rad,d,c in [(.88,-.33,HULL),(.70,-.36,NICKEL),(.55,-.39,CORE),(.26,-.43,FLUX)]:
        g.face([p(rad*cos(i*tau/16),d,rad*sin(i*tau/16)) for i in range(16)],c)
    for s in (-1,1):
        x=34.65+s*1.77
        g.box(x,.62,-.62,.82,1.88,4.1,WALL,.14,0,HULL)
        g.box(x,.62,-1.28,1.02,1.96,.51,JADE,.18,0,NICKEL)
        g.box(x,.62,-1.57,1.05,2.,.13,MINT,.18,0,FLUX)
        for j in range(2):
            g.curve([(34.65+s*1.72,.16,-1.85-j*.39),(34.65,2.99*s,-3.85-j*.33),
                     (31.62,3.58*s,-2.96-j*.43),(30.2,4.47*s,-.13)],.16 if j==0 else .085,
                    JADE if j==0 else STREAM)
    return [g,wheel]
