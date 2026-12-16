"""雪原沿途：有各自用途的场所，而不是在每座冰架摆同一种标本。"""
from math import pi,tau,sin,cos,radians
from craft import Form,V,X,Y,Z
from orrery import anchor


def windharp():
    """西边山谷的七弦风琴弯成贝壳形，雪檐悬在冰缝上。"""
    o=anchor('Meridian',-2.16,2.99)
    f=Form()
    for i,h in enumerate([1.16,2.05,2.88,3.39,2.64,1.95,1.26,.92,.78]):
        a=(i-4)*.225
        p=o + X*sin(a)*2.39+Y*(cos(a)-1)*1.68
        lean=X*sin(a)*.65
        f.lathe(p,[(-.18,.33,'Deep'),(.44,.36,'Wall'),(h*.77,.27,'Glass',lean*.69),
                   (h*.87,.253,'Deep',lean*.82),(h*.91,.32,'Cornice',lean*.84),
                   (h,.29,'Snow',lean),(h+.01,.182,'Keel',lean)],10)
        if 1 <= i <= 6:
            f.tube([p-Y*.34+Z*.46,p-Y*.34+Z*(h*.76)+lean*.69],.039,'Rime',6)
    for j in range(2):
        f.tube([o+X*sin(i*.09)*2.4+Y*((cos(i*.09)-1)*1.69-.29)+Z*(.38+j*.18) for i in range(-11,12)],
               .11,'Cornice' if j else 'Deep',7)
    f.finish('Bastion_WindHarp',o)


def sled():
    """西谷旧雪橇，雪埋到滑条，篷布下面有半截观测镜。"""
    o=anchor('Vale',-2.38,-1.69)+Z*.04
    u=V((.976,-.217,0)); v=Z.cross(u)
    f=Form()
    for side in (-1,1):
        base=o+v*side*.43
        f.tube([base+u*x+Z*z for x,z in [(-1.13,.26),(-.95,.04),(.61,.04),(.96,.18),(1.12,.51),(1.05,.68)]],
               .081,'Deep',7)
        for x in [-.65, .01, .6]:
            p=base+u*x
            f.tube([p,p+Z*.39],.067,'Glass',6)
    for i in range(6):
        x=-.89+i*.29
        p=o+u*x+Z*.36
        f.tube([p-v*.50,p+v*.50],.16,'Rime' if i%2==0 else 'Wall',6)
    barrel=o+Z*.72
    f.lathe(barrel,[(-.75,.19,'Deep'),(-.32,.18,'Wall'),(-.29,.25,'Rime'),(.68,.26,'Deep'),
                    (.73,.37,'Rime'),(.83,.34,'Deep'),(.86,.26,'Glass')],10,U=v,W=Z)
    f.tube([o-u*.88+v*y+Z*h for y,h in [(-.41,.32),(-.43,1.02),(.45,1.02),(.45,.32)]],.07,'Wall',6)
    f.finish('Bastion_Sled',o)


def breakwater():
    """背风岸卷成一排雪浪，暗湾的弧拱开口朝向村子。"""
    o=anchor('Sound',1.44,-2.65)
    u=V((.93,.37,0)); n=Z.cross(u)
    f=Form()
    for j in range(2):
        p=o+n*j*.44+u*j*.35
        for i in range(15):
            t=i/14
            x=t*2.62-1.38
            h=(sin(t*pi)**.77)*(.76-j*.15)+.19
            a=p+u*x
            row=f.loop(a+n*w+Z*z for w,z in [(-.25,-.11),(-.36,h*.44),(-.29,h*.80),
                        (-.1,h),(.22,h*.89),(.26,h*.62),(.31,-.11)])
            if i==0:f.face(row[::-1],'Wall')
            else:f.skin(prev,row,lambda k:'Snow' if k in (2,3,4) else ('Glass' if k==1 else 'Wall'))
            prev=row
        f.face(row,'Wall')
    f.finish('Bastion_WindDrift',o)


def lens():
    """被冻在盘边、仍然指向极星的短管望远镜。"""
    o=anchor('Astrolabe',1.32,3.68)
    f=Form()
    for j in range(3):
        a=j*tau/3
        f.tube([o+X*cos(a)*.61+Y*sin(a)*.61-Z*.12,o+Z*.97],[.14,.08],'Deep',6)
    f.lathe(o,[(.79,.20,'Wall'),(.96,.36,'Rime'),(1.19,.27,'Deep')],10)
    u=(X*.73+Y*.47+Z*.52).normalized()
    v=Z.cross(u).normalized()
    w=u.cross(v)
    p=o+Z*1.31
    f.lathe(p,[(-1.03,.14,'Deep'),(-.77,.16,'Rime'),(-.72,.24,'Deep'),(.1,.24,'Wall'),
               (.16,.31,'Deep'),(.75,.34,'Rime'),(.81,.43,'Deep'),(.94,.39,'Cornice'),(.95,.32,'Glass')],
            12,U=v,W=w)
    f.band(p+u*.66,.37,.08,.12,'Light',U=v,W=w,n=12)
    f.finish('Bastion_FrozenLens',o)


def skein():
    """上风口的风向轮，有浅冰封结的半片帆。"""
    o=anchor('BlueShift',.18,2.54)
    f=Form()
    f.lathe(o,[(-.23,.42,'Deep'),(.23,.54,'Wall'),(.39,.35,'Rime'),(1.61,.091,'Deep')],8)
    u=(X*.95+Y*.32).normalized()
    v=Z.cross(u)
    hub=o-v*.22+Z*1.64
    for i in range(4):
        a=i*pi/2+.34
        d=u*cos(a)+Z*sin(a)
        w=v.cross(d)
        f.tube([hub,hub+d*.98],.048,'Deep',5)
        for j,k in enumerate([-.044,.044]):
            row=f.loop(hub+d*x+w*y+v*k for x,y in [(.14,.01),(.76,.32),(1.04,.14),(.99,-.04)])
            if j==0:f.face(row[::-1],'Glass')
            else:
                f.skin(prior,row,'Wall')
                f.face(row,'Rime' if i%2 else 'SeaGlass')
            prior=row
    f.lathe(hub,[(-.12,.16,'Deep'),(.11,.18,'Light')],8,U=u,W=Z)
    f.finish('Bastion_FrozenWindmill',o)


def build():
    windharp()
    sled()
    breakwater()
    lens()
    skein()
