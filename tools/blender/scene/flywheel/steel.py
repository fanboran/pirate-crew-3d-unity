"""复用机械展台的烤漆、银切角、壳体和管件。所有尺寸以米计。"""
from math import pi, sin, cos, tau, atan2, hypot
from mathutils import Vector, Matrix
import kit_common as K
import mech_anim as A
import mech_kit as M

cream, steel, tin, grey, black = A.LID, A.BEVEL, A.BODY, A.DARK, A.BLACK
yellow, orange, green = A.INDUSTRY, A.THERMAL, A.DEFENSE
red, cyan, rubber, glass = 'ME_Red', 'ME_Glow', 'ME_Rubber', 'ME_Glass'
blue = 'ME_Blue'
st = A._st
plate = M.bevel_box
housing = A.housing
box = A.heavy_box
surface = K.Surf


def emit(mesh, name, at=(0,0,0), yaw=0.):
    o=mesh.to_object(name)
    o.location=at
    o.rotation_euler=(0,0,yaw)
    return o


def embed(dst, src, at=(0,0,0), yaw=0., pitch=0.):
    xf=Matrix.Translation(Vector(at)) @ Matrix.Rotation(yaw,4,'Z') @ Matrix.Rotation(pitch,4,'X')
    K.append_mesh(dst,src,xf)


def prism(m, points, z, h, color, at=(0,0,0), angle=0.):
    pts=[(x,y,k) for k in (z,z+h) for x,y in points]
    n=len(points)
    sides=[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    m.add(pts,sides+[tuple(reversed(range(n))),tuple(range(n,n*2))],
          at=at,rz=angle,mat=color,smooth=False)


def collar(m,ri,ro,z,h,color,seg=72):
    """实心剖面的开孔环；上、下切角和轮唇连成一体。"""
    c=min(h*.28,(ro-ri)*.28,.14)
    section=[(ri+c,z),(ro-c,z),(ro,z+c),(ro,z+h-c),
             (ro-c,z+h),(ri+c,z+h),(ri,z+h-c),(ri,z+c)]
    m.lathe(section+[section[0]],seg=seg,mat=color,smooth=False,caps=False)


def pipe(m,a,b,r,paint=steel,seg=18):
    m.tube([a,b],r,seg=seg,mat=paint,smooth=True)


def band(m,x,y,z,w,d,paint,angle=0.,h=.014):
    m.box((w,d,h),at=(x,y,z),rz=angle,mat=paint)


def dot(m,x,y,z,r,paint=steel,n=8,h=.026):
    m.cyl(r,h,at=(x,y,z),seg=n,mat=paint,smooth=False)


def pair(m,a,b,z,paint,wide=.17):
    x,y=a;u,v=b
    band(m,(x+u)/2,(y+v)/2,z,hypot(x-u,y-v),wide,paint,atan2(v-y,u-x))


def bolt_ring(m,count,r,z,size,paint=steel,phase=0):
    for j in range(count):
        a=(j+phase)*tau/count
        x,y=r*cos(a),r*sin(a)
        dot(m,x,y,z,size*1.35,black,h=.04)
        dot(m,x,y,z+.04,size,paint,h=.07)


def strip(m,at,a,length,breadth,paint=yellow,pitch=.56):
    """内嵌、带切向的警示条。仅画在真的传送区、检修口和防撞端。"""
    w=length/2
    t=breadth/2
    plane=surface()
    band(plane,0,0,0,length,breadth,black,h=.018)
    n=max(1,int(length/pitch))
    for j in range(n):
        x=-w+(j+.5)*length/n
        d=length/n*.245
        prism(plane,[(x-d*.1,-t),(x+d*1.85,-t),(x+d*.1,t),(x-d*1.85,t)],.018,.01,paint)
    embed(m,plane,at,a)


def marks(m,p1,p2,depth=.17,thickness=.18):
    x,y,z=p1; u,v,_=p2
    length=hypot(x-u,y-v)
    n=max(2,int(length/1.25))
    for j in range(n):
        plate(m,(length/n-.08,depth,thickness),
              (x+(j+.5)*(u-x)/n,y+(j+.5)*(v-y)/n,z),
              .04,cream if j%2 else red,rz=atan2(v-y,u-x))
