"""熔日天炉 | Blender 场景建模工具。局部 (u,v,h) : 右、远、海拔，单位米。"""
from collections import defaultdict
from math import cos, sin, pi, radians, hypot, atan2, sqrt, tau
import bpy
from mathutils import Vector

CENTER = (32, 32)
SEA = -0.4


def xy(u, v):
    """默认相机从 +X,+Z 看向场心；FBX 烘焙轴转换后 Blender Y 即 Unity Z。"""
    return (-(u+v)*0.7071067811865476, (u-v)*0.7071067811865476)


def game(p):
    x,z=xy(*p)
    return (round(x+CENTER[0], 3), round(z+CENTER[1], 3))


def rotate(x,y,a):
    return (x*cos(a)-y*sin(a), x*sin(a)+y*cos(a))


def shift(points,x,y,rot=0):
    return [(x+a,y+b) for a,b in (rotate(i,j,rot) for i,j in points)]


def box(x,y,w,d,c=0,rot=0):
    a,b=w/2,d/2
    c=min(a*.98,b*.98,c)
    p=[(-a,-b),(a,-b),(a,b),(-a,b)] if c<.0001 else [
        (-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]
    return shift(p,x,y,rot)


def circle(x,y,r,n=12,a=0,sy=1):
    return [(x+r*cos(a+i*tau/n), y+sy*r*sin(a+i*tau/n)) for i in range(n)]


def centroid(p):
    return tuple(sum(v[i] for v in p)/len(p) for i in (0,1))


def scale(p,k,origin=None):
    x,y=origin or centroid(p)
    return [(x+(a-x)*k,y+(b-y)*k) for a,b in p]


def radius(p,org):
    return min(hypot(x-org[0],y-org[1]) for x,y in p)


def hloop(p,z):
    return [(x,y,z) for x,y in p]


def xyz(v):
    return (*xy(v[0],v[1]),v[2])


class Buffer:
    def __init__(self):
        self.vertices=[]
        self.faces=[]
        self.colors=[]
        self.uvs=[]

    def face(self,p,color,uv=None):
        first=len(self.vertices)
        self.vertices.extend(xyz(v) for v in p)
        self.faces.append(tuple(range(first,first+len(p))))
        # 两组 UV 承载定色与表面类别；避开 FBX 版本对顶点色的 sRGB 二次转换。
        self.colors.extend([color]*len(p))
        self.uvs.extend(uv if uv is not None else [(0,0)]*len(p))

    def build(self,key):
        mesh=bpy.data.meshes.new(key)
        mesh.from_pydata(self.vertices,[],self.faces)
        mesh.update()
        # 点按面独有，同一面同一颜色；材质不随配色拆批。
        for n in ('PigmentRG','PigmentBM','Flow'):
            mesh.uv_layers.new(name=n)
        first,second,third=mesh.uv_layers
        a=[];b=[];c=[]
        for colour,(u,v) in zip(self.colors,self.uvs):
            col,mode=colour if isinstance(colour,tuple) else (colour,0)
            rgb=int(col,16)
            a.extend(((rgb>>16&255)/255,(rgb>>8&255)/255))
            b.extend(((rgb&255)/255,mode))
            c.extend((u,v))
        first.data.foreach_set('uv',c if key=='Haze' else a)
        second.data.foreach_set('uv',b)
        third.data.foreach_set('uv',c)
        obj=bpy.data.objects.new(key,mesh)
        bpy.context.collection.objects.link(obj)
        return obj


parts=defaultdict(Buffer)


def face(key,p,c,uv=None):
    parts[key].face(p,c,uv)


def cap(key,p,z,c):
    face(key,hloop(p,z),c)


def join(key,p,q,c,closed=True):
    assert len(p)==len(q)
    for i in range(len(p) if closed else len(p)-1):
        j=(i+1)%len(p)
        face(key,[p[i],p[j],q[j],q[i]],c[i%len(c)] if isinstance(c,list) else c)


def loft(key,profiles,bands,top=None,bottom=None):
    for i in range(len(profiles)-1):
        join(key,profiles[i],profiles[i+1],bands[min(i,len(bands)-1)])
    if top:
        face(key,profiles[-1],top)
    if bottom:
        face(key,list(reversed(profiles[0])),bottom)


def slab(key,p,z0,z1,side,top=None,b=0,bevel=None):
    q=hloop(p,z0)
    if b>0:
        k=max(.35,1-b/radius(p,centroid(p)))
        loft(key,[q,hloop(p,max(z0,z1-b)),hloop(scale(p,k),z1)],[side,bevel or top or side],top or side,side)
    else:
        loft(key,[q,hloop(p,z1)],[side],top or side,side)


def band(key,p,q,z,c):
    join(key,hloop(p,z),hloop(q,z),c)


def arc(key,x,y,r0,r1,z,a,b,c,n=16):
    p=[(x+r1*cos(a+t*(b-a)/n),y+r1*sin(a+t*(b-a)/n),z) for t in range(n+1)]
    q=[(x+r0*cos(a+t*(b-a)/n),y+r0*sin(a+t*(b-a)/n),z) for t in range(n+1)]
    join(key,p,q,c,False)


def beam(key,p,q,r,c,n=8,r2=None):
    p,q=Vector(p),Vector(q)
    d=(q-p).normalized()
    x=d.cross(Vector((0,0,1) if abs(d.z)<.96 else (0,1,0))).normalized()
    y=d.cross(x)
    pts=[x*cos(i*tau/n)+y*sin(i*tau/n) for i in range(n)]
    loft(key,[[p+v*r for v in pts],[q+v*(r2 if r2 is not None else r) for v in pts]],[c],c,c)


def cable(key,path,r,c,n=7):
    for a,b in zip(path,path[1:]):
        beam(key,a,b,r,c,n)


def rod_z(key,x,y,z0,z1,r,c,n=12,r2=None,top=None):
    q=circle(x,y,r,n)
    p=circle(x,y,r2 if r2 else r,n)
    loft(key,[hloop(q,z0),hloop(p,z1)],[c],top or c,c)


def border(key,p,z,r,c,n=6):
    pts=hloop(p,z)
    cable(key,pts+[pts[0]],r,c,n)
