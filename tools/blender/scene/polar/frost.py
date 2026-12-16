"""雪原遗迹的小尺度语汇：古代星官以蓝冰埋线，低地风化，山脊保留弦月标柱。"""
from math import cos,sin,tau,pi,radians
from craft import Form, X, Y, Z, V
from orrery import anchor
from charted_ice import FLOES
import snowpack


def traces(name,points):
    ground=anchor(name)
    if snowpack.top(name)=='Snow': ground.z+=.062
    m=Form()
    pts=[ground+V((x,y,.028)) for x,y in points]
    for i,p in enumerate(pts):
        a=.21 if i==0 or i==len(pts)-1 else .135
        # 脚下封进冰面的星距尺，断成一小串，临近雪檐即结束。
        m.fleck(p,a*2,a*2,pi/4,'Azure')
        m.fleck(p+Z*.004,a*1.65,a*1.65,0,'Glass')
        if i:
            d=(p-pts[i-1]).normalized()
            u=pts[i-1]+d*.17
            v=p-d*.17
            w=Z.cross(d)*.043
            m.face(m.loop((u-w,v-w,v+w,u+w)),'Wall')
    m.finish('Chart_'+name,ground,open_face=True)


def sundial(name,side):
    """上脊路标：弯月刻尺从背风面的蓝冰中生出。"""
    p=anchor(name,side*.15,2.1)
    u=(X*.953 + Y*(side*.303))
    v=Z
    f=Form()
    f.lathe(p,[(-.26,.87,'Deep'),(.29,.84,'Azure'),(.43,.71,'Snow'),(.57,.55,'Deep')],9)
    center=p+Z*1.74
    # 向内开口的弦月，沿弦向尖端渐薄。
    for i in range(29):
        a=radians(-118+i*236/28)
        d=u*(cos(a)*side)+v*sin(a)
        thickness=.14+.23*sin(i*pi/28)
        row=f.loop(center+d*(1.15 + radial*thickness) + u.cross(v)*z*thickness for radial,z in
                   [(-.65,-.65),(.62,-.65),(1,0),(.6,.65),(-.62,.65),(-1,0)])
        if i:
            f.skin(prev,row,lambda j:'Snow' if j in (1,2,4,5) else 'Azure')
        else:f.face(row,'Light')
        prev=row
    f.face(prev,'Light')
    f.lathe(center,[(-.44,.04,'Deep'),(-.29,.29,'Glass'),(-.07,.39,'Core'),
                    (.12,.38,'Core'),(.33,.28,'Rime'),(.41,.08,'Snow')],12)
    f.band(center,.47,.086,.10,'Snow',U=u,W=Y*.89+Z*.455,n=24)
    f.finish('Bastion_Crescent_'+name,p)


def clocks():
    sundial('Sextant',1)
    # 断开的星距刻痕只在观测长廊附近保留。
    traces('Meridian',[(-1.15,-1.34),(.03,-1.71),(.86,-1.12),(1.81,-1.38),(2.54,-.92)])
    traces('RedShift',[(-2.86,-.08),(-1.81,-.68),(-.55,-1.69),(.82,-1.54),(2,-1.91)])
