"""旧冰檐上的航标；各建筑复用以地形为基准的本地放置接口。"""
from math import sin, hypot
from craft import Form,V,X,Y,Z
from charted_ice import FLOES, coast
def anchor(label,du=0,dv=0):
    x,z,h=FLOES[label][:3]
    return V((x+du,z+dv,h))


def fitted_anchor(label, du, dv, footprint):
    """把脚基放入真实折岸的包络内；不把外挑屋檐、瓦片算作承重。平面和屋顶共用位移。"""
    start=anchor(label,du,dv)
    poly=list(coast(FLOES[label]))
    edges=list(zip(poly,poly[1:]+poly[:1]))
    tx=[tuple(v)[:2] for v in footprint]
    def good(x,y):
        inside=False
        for (a,b),(c,d) in edges:
            if (b>y)!=(d>y) and x < a+(y-b)*(c-a)/(d-b): inside=not inside
            dx,dy=c-a,d-b
            t=max(0,min(1,((x-a)*dx+(y-b)*dy)/(dx*dx+dy*dy)))
            if hypot(x-a-t*dx,y-b-t*dy)<.15:return False
        return inside
    options=sorted((a*a+b*b,a,b) for a in range(-20,21) for b in range(-20,21))
    for _,a,b in options:
        x=start.x+.145*a; y=start.y+.145*b
        if all(good(x+u,y+v) for u,v in tx):
            print('POLAR_FOOTING', label, round(x-start.x,3), round(y-start.y,3), len(tx))
            return V((x,y,start.z))
    raise ValueError('承重范围不适合冰台：'+label)


def bearing_rectangle(u,n,left,right,back,front):
    """沿完整底边取多个稳定样点，不能只有四角在台上而中间越过缺口。"""
    points=[]
    for i in range(13):
        t=i/12
        x=left+(right-left)*t; y=back+(front-back)*t
        points.extend((u*x+n*back,u*x+n*front,u*left+n*y,u*right+n*y))
    return points


def lodestones():
    # 在各冰台固定的旧旗座上升旗，旗帜不承担物理阻挡。
    points={'RedShift':(-2.66,2.62,2.4,-1),'BlueShift':(2.65,1.55,2.7,1),
            'Vale':(-2.83,1.86,1.05,-1),'Sound':(2.95,2.48,1.20,1)}
    for name,(x,z,h,side) in points.items():
        p=anchor(name,x,z)
        p+=Z*h
        m=Form()
        m.lathe(p,[(-.43,.25,'Deep'),(.12,.31,'Glass'),(.25,.26,'Snow'),(1.88,.071,'Rime')],8)
        m.lathe(p,[(1.83,.09,'Deep'),(1.9,.145,'Wall'),(2.02,.116,'Snow')],8)
        m.finish('PennonPole_'+name,p)
        cloth=Form()
        start=p+Z*1.65
        for i in range(13):
            t=i/12
            u=start+X*t*1.84+Y*.155*sin(t*6)+Z*(.102*sin(t*7)-.27*t)
            s=.76*(1-t*.89)
            row=cloth.loop([u,u-Z*s*.2,u-Z*s*.85,u-Z*s])
            if i:
                cloth.skin(prev,row,lambda j: ('Snow' if j!=1 else ('Dawn' if side<0 else 'Dusk')),wrap=False)
            prev=row
        # 风旗正反两面都可读。
        back=cloth.loop([V(p)+Y*.006 for p in cloth.v])
        for j in range(len(cloth.faces)):
            cloth.face([back[v] for v in cloth.faces[j][::-1]],cloth.slots[cloth.indices[j]])
        cloth.finish('Pennon_'+name,start,open_face=True)


def build():
    lodestones()
