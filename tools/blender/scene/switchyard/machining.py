"""Blender 造型库。坐标 (屏幕右、远、上)，法线按右手序。UV.x 是调色槽，UV.y 是信号沿线的路程。"""
from math import cos, sin, tau, pi, hypot, atan2
from mathutils import Vector
import bpy
from layout import world

(INK, HULL, WALL, JADE, DECK, PORCELAIN, NICKEL, BRASS, COPPER, VIOLET,
 TRACE, MINT, LIME, MILK, AMBER, AQUA, ORANGE, STREAM, FLUX, FACE,
 SHADOW, SHADE, VIA, DIAL, DUST, CORE) = range(26)


def transform(p):
    return (*world(p[0], p[1]), p[2])


def circle(x, z, r, n=24, phase=0):
    return [(x+r*cos(phase+tau*i/n), z+r*sin(phase+tau*i/n)) for i in range(n)]


def rect(x, z, w, d, cut=0, angle=0):
    w, d = w*.5, d*.5
    cut = min(cut, min(w,d)*.95)
    poly = [(-w,-d),(w,-d),(w,d),(-w,d)] if not cut else [
        (-w+cut,-d),(w-cut,-d),(w,-d+cut),(w,d-cut),(w-cut,d),(-w+cut,d),(-w,d-cut),(-w,-d+cut)]
    c,s = cos(angle),sin(angle)
    return [(x+u*c-v*s,z+u*s+v*c) for u,v in poly]


class Part:
    def __init__(self,name):
        self.name = name
        self.v, self.f, self.uv = [], [], []

    def face(self, points, color, phase=0, uv=None):
        i = len(self.v)
        self.v.extend(transform(p) for p in points)
        self.f.append(tuple(range(i,len(self.v))))
        if uv is not None:
            self.uv.extend(uv)
        else:
            self.uv.extend((color,t) for t in (phase if isinstance(phase,tuple) else [phase]*len(points)))

    def slab(self, poly, top, thick, mat, side=None):
        wall = mat if side is None else side
        high = [(x,z,top) for x,z in poly]
        self.face(high,mat)
        if thick<=0:
            return
        low = [(x,z,top-thick) for x,z in poly]
        self.face(low[::-1],wall)
        for i in range(len(poly)):
            self.face((low[i-1],low[i],high[i],high[i-1]),wall)

    def box(self,x,z,y,w,d,h,mat,cut=0,angle=0,side=None):
        self.slab(rect(x,z,w,d,cut,angle),y,h,mat,side)

    def disc(self,x,z,y,r,h,mat,n=24,side=None):
        self.slab(circle(x,z,r,n),y,h,mat,side)

    def trim(self,outer,inner,y,mat):
        for i in range(len(outer)):
            self.face([(*outer[i-1],y),(*outer[i],y),(*inner[i],y),(*inner[i-1],y)],mat,
                      (i*.3,i*.3+.3,i*.3+.3,i*.3))

    def ring(self,x,z,y,r,width,mat,n=32):
        self.trim(circle(x,z,r,n),circle(x,z,r-width,n),y,mat)

    def line(self,path,y,width,mat,seed=0):
        for (x,z),(u,v) in zip(path,path[1:]):
            l=hypot(u-x,v-z)
            if l<1e-5:
                continue
            a,b=(u-x)/l*width*.5,(v-z)/l*width*.5
            self.face([(x+b,z-a,y),(u+b,v-a,y),(u-b,v+a,y),(x-b,z+a,y)],
                      mat,(seed,seed+l,seed+l,seed))
            seed+=l

    def tube(self,points,r,mat,n=8,offset=0,caps=True):
        """最小旋转管缆截面。每圈共用相位，沿弧长匀速传输。"""
        pts=[Vector(p) for p in points]
        old=None
        side=None
        for i,p in enumerate(pts):
            tangent=(pts[min(i+1,len(pts)-1)]-pts[max(i-1,0)]).normalized()
            if side is None:
                side=Vector((0,0,1) if abs(tangent.z)<.88 else (1,0,0))
            perp=tangent.cross(side).normalized()
            side=perp.cross(tangent).normalized()
            new=[p+r*(side*cos(tau*j/n)+perp*sin(tau*j/n)) for j in range(n)]
            if old is None:
                if caps:
                    self.face(new[::-1],mat,offset)
            else:
                end=offset+(p-pts[i-1]).length
                for j in range(n):
                    self.face((old[j-1],old[j],new[j],new[j-1]),mat,(offset,offset,end,end))
                offset=end
            old=new
        if caps:
            self.face(old,mat,offset)

    def curve(self,points,r,mat,n=8,offset=0,steps=18):
        a,b,c,d=map(Vector,points)
        pts=[a*(1-t)**3+3*b*(1-t)**2*t+3*c*(1-t)*t*t+d*t**3 for t in (i/steps for i in range(steps+1))]
        self.tube(pts,r,mat,n,offset)

    def build(self):
        mesh=bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.v,[],self.f)
        mesh.update()
        if mesh.validate():
            raise RuntimeError("bad geometry: "+self.name)
        uv=mesh.uv_layers.new(name="Signal")
        uv.data.foreach_set('uv',[a for pair in self.uv for a in pair])
        obj=bpy.data.objects.new(self.name,mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj
