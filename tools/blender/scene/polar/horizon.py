"""极冠远景。远处是断开的冰城长廊和冰瀑，夜色压暗、无碰撞，雪台上空始终留白。"""
from math import sin,cos,radians,pi,tau
from random import Random
from craft import Form, X, Y, Z, V


def ice_column(f,o,u,v,r,length,tilt,phase,seed):
    # 沿冰壁切下的斜六方柱，俯冲方向不与地形同相。
    axis=u*tilt
    ring=[]
    for i,(height,w,color) in enumerate([(-length,.17,'FarNight'),(-length*.57,.94,'FarCold'),
                                         (-2.3,.94,'FarCold'),(-.32,.99,'FarBlue'),
                                         (0,.81,'FarLip')]):
        row=f.loop(o + (u*cos(phase+j*pi/3)+v*sin(phase+j*pi/3))*(r*w)
                   + axis*(height/length) + Z*(height+.42*r*sin(j*pi/3+seed))
                   for j in range(6))
        if i==0: f.face(row[::-1],color)
        else: f.skin(ring,row,lambda side:'FarNight' if i < 3 and sin(side+seed)>.41 else color)
        ring=row
    f.face(row,'FarLip')


def aqueduct(f,p,u,v):
    # 古冰城的三座修复过的拱顶；尽头是缺失的一跨。冰城墙永远处于焦点以外。
    q=p+v*1.4
    for i in range(4):
        o=q+u*((i-1.5)*4)
        f.lathe(o,[(-15,.93,'FarNight'),(-4,.88,'FarCold'),(-2.9,1.11,'FarBlue'),
                   (-2.48,.87,'FarBlue'),(-2.15,1.02,'FarLip'),(0,.81,'FarCold'),
                   (.36,1,'FarBlue'),(.59,.96,'FarLip')],8,.38)
        for j in range(5):
            c=o+u*(j-2)*.26
            length=.61+1.81*abs(sin(i*1.13+j*.5))
            f.lathe(c,[(.4,.23,'FarBlue'),(.67,.26,'FarCold'),(length+.72,.072,'FarLip')],5)
    for i in range(3):
        mid=q+u*((i-1)*4)-Z*1.06
        for j in range(9):
            f.band(mid,2,.83,1.27,'FarBlue' if j%2==0 else 'FarCold',j*20+.33,(j+1)*20-.33,U=u,W=Z,n=2)
        f.band(mid,2.4,.22,1.51,'FarLip',0,180,U=u,W=Z,n=24)


def build():
    # 每一扇都是静态的世界坐标。只有隔岸的深景进画，转相机时近侧不遮棋盘。
    rng = Random(31873)
    for index,(theta,hi,span) in enumerate([
        (-55,3.8,14),(-39,-2.8,11),(46,-3.7,12),(58,3.9,10),
        (104,.4,9),(132,-1,13),(156,-6,12),(215,-3,13),
        (232,1,11),(267,-.1,10)]):
        a=radians(theta)
        u=X*cos(a)-Y*sin(a)
        v=X*sin(a)+Y*cos(a)
        centre=v*(46+2*cos(index*8))
        f=Form()
        for j in range(span):
            fraction=(j+.4)/span
            x=(fraction-.5)*span*1.12
            h=hi+2.38*cos(fraction*4.45) + 2.41*sin(index*5+fraction*8)
            if index in (2,5): h-=5
            y=rng.uniform(-1.72,.88)
            top=centre+u*x+Z*(h+rng.uniform(-1.45,1.65))+v*y
            ice_column(f,top,u,v,rng.uniform(.94,1.98),rng.uniform(18,29),rng.uniform(-4.2,3.4),rng.random(),index+j)
            for k in range(3):
                p=top-v*(1.27+k*.24)+u*rng.uniform(-.76,.88)-Z*rng.uniform(.36,2.26)
                length=rng.uniform(4,12)
                f.lathe(p,[(-length,.026,'FarNight'),(-length*.58,.22,'FarCold'),
                           (-1.16,.32,'FarBlue'),(-.1,.21,'FarBlue'),(.21,.14,'FarLip')],5)
        if index in (2,5):
            aqueduct(f,centre+Z*(hi-.82),u,v)
        f.finish('Horizon_'+str(index),centre)
