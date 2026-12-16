"""聚落仍在使用的痕迹：背风檐下的柴、工棚旁的雪橇、走得通的窄道边的标桩。"""
from math import sin,pi
from random import Random
from craft import Form,V,X,Y,Z
from orrery import anchor
from station_town import frame,box


def firewood(label,dx,dz,yaw,seed):
    o=anchor(label,dx,dz)
    u,n=frame(yaw)
    f=Form()
    rnd=Random(seed)
    for j in range(4):
        for i in range(5-j):
            w=rnd.uniform(.095,.175)
            q=o +u*((i-(4-j)*.5)*.29) + Z*(j*.221+w) + n*rnd.uniform(-.07,.08)
            d=rnd.uniform(.63,.96)
            f.lathe(q,[(-d*.52,w*.88,'Oak'),(-d*.51,w,'Spruce'),
                       (d*.44,w*.83,'Spruce'),(d*.50,w*.77,'Brownstone'),
                       (d*.506,w*.70,'StonePale')],18,.09*(i+j),U=u,W=Z)
            if j>=1 and (i+j)%2:
                f.lathe(q+n*.15,[(w*.72,w*.82,'RoofSnow'),(w*.91,w*.59,'RoofSnow'),
                                 (w*.95,w*.16,'LipSnow')],18)
    f.finish('Settlement_Wood_'+label,o,smooth=True)


def work_sled():
    o=anchor('Quarter',-2.86,-1.1)
    u,n=frame(13)
    f=Form()
    for s in (1,-1):
        p=o+n*s*.43
        pts=[p+u*x+Z*z for x,z in [(-1.41,.29),(-1.26,.07),(-.89,.045),
                                  (1.01,.045),(1.36,.23),(1.59,.47),(1.49,.63)]]
        f.tube(pts,.066,'Oak',11)
        f.tube([q-Z*.043 for q in pts],.032,'Iron',8)
        for i in range(4):
            q=p+u*(i-1.5)*.54
            f.tube([q+Z*.083,q+Z*.41],.061,'Mullion',9)
    for x in range(8):
        q=o+u*(x*.32-1.12)+Z*.395
        box(f,q,u,n,.27,1.09,.105,'Oak',.027)
    f.tube([o+u*1.5+n*r*.42+Z*(.55+.045*sin(r*pi)) for r in (-1,-.6,0,.6,1)],.038,'Stone',9)
    for j in range(3):
        q=o-u*.39+Z*(.52+j*.19)
        f.tube([q-u*1.0+n*j*.10,q+u*.49+n*j*.10],.093,'Spruce',14)
    f.finish('Settlement_LoadSled',o,smooth=True)


def path_stakes():
    # 物件只放进过岬口后的缓坡外沿，玩家跳跃线路仍然空着。
    for i,(name,x,z,yaw) in enumerate([
        ('Meridian',2.74,2.81,-21),('Harbor',1.86,1.47,31),('Quarter',3.25,.42,36)]):
        o=anchor(name,x,z)
        u,n=frame(yaw)
        f=Form()
        f.tube([o-Z*.07,o+u*.065+Z*.62,o+u*.104+Z*.90],[.12,.093,.07],'Oak',11)
        f.lathe(o+u*.064,[(.57,.10,'Spruce'),(.63,.10,'StonePale'),(.69,.096,'Spruce'),
                           (.74,.10,'StonePale'),(.80,.091,'Oak')],15)
        f.lathe(o,[(.01,.35,'LipSnow'),(.09,.28,'RoofSnow'),(.21,.12,'RoofSnow')],
                24,.03)
        f.finish('Settlement_Route_'+str(i),o)


def build():
    firewood('Harbor',-1.13,-1.81,94,941)
    firewood('NorthPost',2.88,2.06,-8,107)
    work_sled()
    path_stakes()
