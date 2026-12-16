"""雪原遗迹的小尺度语汇：古代星官以蓝冰埋线，低地风化，山脊保留弦月标柱。"""
from math import cos,sin,tau,pi,radians
from craft import Form, X, Y, Z, V
from orrery import anchor
from charted_ice import FLOES
import snowpack


def crystals(name,x,y,angle,scale,height=0):
    """雾凇封住的水晶花沿断层外侧斜生。"""
    o=anchor(name,x,y)+Z*height
    u=cos(angle)*X+sin(angle)*Y
    n=Z.cross(u)
    f=Form()
    for i,(w,h,dx,lean) in enumerate([(.8,1.78,0,-.3),(.52,1.13,.39,.47),(.47,.89,-.57,-.55),(.32,.62,.74,.47)]):
        v=u*lean*scale
        pos=o+dx*u*scale+n*scale*(.1 if i%2==0 else -.18)
        f.lathe(pos,[(-.34,w*scale*.51,'Deep'),(.37*h*scale,w*scale*.48,'Wall',v*.28),
                     (.74*h*scale,w*scale*.36,'Glass',v*.65),(h*scale,.012,'Core',v)],6,angle+i*.56)
    for i in range(4):
        pos=o+u*(i-1.5)*.39*scale-n*scale*(.22+.1*sin(i))
        f.lathe(pos,[(-.43,.34*scale,'Keel'),(.13*scale,.31*scale,'Deep'),(.24*scale,.18*scale,'Cornice')],6,.44*i)
    f.finish('Bastion_IceBloom_'+name,o)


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
    f.gem(center,.71,1.52,'Core')
    f.band(center,.47,.086,.10,'Snow',U=u,W=Y*.89+Z*.455,n=24)
    f.finish('Bastion_Crescent_'+name,p)


def clocks():
    # 西侧只剩一排风琴状的封冰观测管，高低错落；东侧弦月刻尺仍能辨识。
    q=anchor('Meridian',.53,2.87)
    reeds=Form()
    for i,h in enumerate((1.03,1.64,2.05,2.58,1.73,1.32,.65)):
        b=q+X*((i-3)*.41)+Y*(.14*sin(i))
        reeds.lathe(b,[(-.23,.30,'Deep'),(.39,.32,'Wall'),(h*.85,.215,'Glass'),
                       (h*.91,.27,'Cornice'),(h,.26,'Snow'),(h+.035,.16,'Deep')],8)
    reeds.finish('Bastion_IceOrgan',q)
    sundial('Sextant',1)
    # 冰舌背侧、低谷外缘留出足够的水平落脚净空。
    for spec in [
            ('RedShift',-3.27,-2.04,-.65,.88),('BlueShift',3.53,-.54,.87,.91),
            ('Sunset',1.63,1.83,.33,.78),('Moonrise',-1.78,1.82,-.78,.91),
            ('Astrolabe',1.26,3.68,.16,.96),('Crown',-.50,-3.13,.8,.58),
            ('Vale',-2.4,-1.7,-.14,.79),('Sound',1.72,-2.66,.25,.77),
            ('WinterStar',-1.83,.72,-.17,.57),
            ('Perihelion',-1.56,1.41,.4,.49,1.35),('Aphelion',-1.58,1.21,.4,.49,1.36)]:
        crystals(*spec)
    chart=[(-1.15,-1.34),(.03,-1.71),(.86,-1.12),(1.81,-1.38),(2.54,-.92)]
    traces('Meridian',chart)
    traces('Sextant',[(-x,y) for x,y in chart])
    for side,name in [(-1,'Vale'),(1,'Sound')]:
        traces(name,[(side*x,y) for x,y in [(-3,.05),(-2.18,.67),(-1.4,.36),(-.26,1.43),(1.11,.98)]])
    for side,name in [(-1,'RedShift'),(1,'BlueShift')]:
        traces(name,[(side*x,y) for x,y in [(-3.14,-.08),(-1.86,-.68),(-.55,-1.69),(.82,-1.54),(2,-1.91)]])
