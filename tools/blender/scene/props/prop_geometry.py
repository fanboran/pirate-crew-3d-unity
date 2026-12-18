"""按轮廓建模：每一层是封闭宽面。材质插槽以 GP_ 开头，对应 Blender 与 Unity 共用调色表。"""
from math import sin, cos, tau, pi, radians
from mathutils import Vector
import bpy

PALETTE = {
    'Iron':      '#37414E', 'Ridge': '#74888E', 'Silver': '#B7CED0',
    'Ink':       '#232C38', 'Ceramic': '#E7DDB7', 'Amber': '#E4AF59',
    'Ivory':     '#F7EAC6', 'Rubber': '#3E3C4B', 'Brick': '#C66450',
    'Moss':      '#8CAE6D', 'Jade': '#278D77', 'Mint': '#83E8C5',
    'Ocean':     '#276B83', 'Cyan': '#79C9DF', 'Aubergine': '#614E76',
    'Lilac':     '#B3A1E4', 'Sand': '#B88C6D', 'Chalk': '#DCCA9E',
    'Wood':      '#926342', 'Sienna': '#665040', 'Copper': '#CF8C67',
    'Plum':      '#914A64', 'Fruit': '#DC5F78', 'Coral': '#F2A07E',
    'Peel':      '#F1CC5B', 'PeelShade': '#BE8F47', 'Leaf': '#5A9B74',
}


def colors():
    def tolinear(v):
        v /= 255
        return v/12.92 if v <= .04045 else ((v+.055)/1.055)**2.4
    result = {}
    for key, color in PALETTE.items():
        mat = bpy.data.materials.new("GP_"+key)
        mat.diffuse_color = (*(tolinear(int(color[i:i+2], 16)) for i in (1,3,5)),1)
        mat.roughness = .61
        result[key] = mat
    return result


def rect(w,d,r=0):
    x,y=w/2,d/2
    r=min(r, x*.94, y*.94)
    if r <= 1e-6:
        return [(-x,-y),(x,-y),(x,y),(-x,y)]
    # 主轮廓圆角是真弧，不靠一刀斜边。固定采样以便几层表皮能一一缝合。
    pts=[]
    for i,(u,v) in enumerate(((x-r,-y+r),(x-r,y-r),(-x+r,y-r),(-x+r,-y+r))):
        for k in range(7):
            a=(i-1)*pi*.5+(k/6)*pi*.5
            pts.append((u+r*cos(a),v+r*sin(a)))
    return pts


def ring(rx,ry,n=12,phase=0):
    return [(rx*cos(phase+i*tau/n),ry*sin(phase+i*tau/n)) for i in range(n)]


def tr(ring,x,y,z,theta=0):
    c,s=cos(theta),sin(theta)
    return [(x+u*c-v*s,y+u*s+v*c,z) for u,v in ring]


class Sculpture:
    def __init__(self,key):
        self.key=key
        self.vertices=[]
        self.faces=[]
        self.slots=[]
        self.curved=[]

    def patch(self,coords,slot,curved=False):
        pts=list(coords)
        if len(pts)<3:
            raise ValueError("patch needs a face")
        offset=len(self.vertices)
        self.vertices.extend(pts)
        self.faces.append(tuple(range(offset,offset+len(pts))))
        self.slots.append(slot)
        self.curved.append(curved)

    def rib(self,lo,hi,slot,curved=True):
        if len(lo)!=len(hi):
            raise ValueError(self.key+": number of vertices changed in loft")
        for a in range(len(lo)):
            b=(a+1)%len(lo)
            self.patch([lo[a],lo[b],hi[b],hi[a]], slot[a%len(slot)] if isinstance(slot,tuple) else slot,curved)

    def loft(self,rings,edges,bottom=None,top=None,curved=True):
        if bottom:
            self.patch(rings[0][::-1],bottom)
        for l,h,mat in zip(rings,rings[1:],edges):
            self.rib(l,h,mat,curved)
        if top:
            self.patch(rings[-1],top)

    def block(self,x,y,z,w,d,h,r,main,bevel=None,top=None,angle=0):
        # z 是部件底沿，斜边按厚度限幅。
        b=min(.11*w,.11*d,.29*h,r*.73)
        def edge(dz,horizontal):
            return tr(rect(w-2*horizontal,d-2*horizontal,max(.01,r-horizontal)),x,y,z+dz,angle)
        lower=[edge(b*(1-cos(t)),b*(1-sin(t))) for t in (i*pi/12 for i in range(7))]
        upper=[edge(h-b*(1-cos(t)),b*(1-sin(t))) for t in (i*pi/12 for i in reversed(range(7)))]
        self.loft(lower+upper,[bevel or main]*6+[main]+[bevel or main]*6,main,top or main)

    def stamped(self,poly,z,mat,x=0,y=0,angle=0):
        self.patch(tr(poly,x,y,z,angle),mat)

    def shell(self,x,y,layers,materials,cap=None,bottom=None,n=32,phase=0):
        # layers: z, radius_x, radius_y
        return self.loft([tr(ring(a,b,n,phase),x,y,z) for z,a,b in layers],materials,bottom,cap)

    def sweep(self,points,sections,materials,cap1=None,cap2=None,n=16,normal=(0,0,1),phase=0,curve=1):
        points=[Vector(p) for p in points]
        if curve>1 and len(points)>2:
            def blend(a,b,c,d,t):
                return .5*((2*b)+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t)
            def samples(values):
                return [blend(values[max(0,i-1)],values[i],values[i+1],values[min(len(values)-1,i+2)],j/curve)
                        for i in range(len(values)-1) for j in range(curve)]+[values[-1]]
            points=samples(points)
            sections=list(zip(*(samples(list(values)) for values in zip(*sections))))
            materials=[m for m in materials for _ in range(curve)]
        sections3=[]
        ref=Vector(normal)
        for i,p in enumerate(points):
            tangent=(points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
            left=ref.cross(tangent).normalized()
            if left.length < .001:
                left=Vector((1,0,0)).cross(tangent).normalized()
            up=tangent.cross(left).normalized()
            rx,ry=sections[i]
            sections3.append([p+u*left+v*up for u,v in ring(rx,ry,n,phase)])
        self.loft(sections3,materials,cap1,cap2)

    def axis(self,a,b,r,mat,n=16,cap=None):
        self.sweep([a,b],[(r,r)]*2,[mat],cap or mat,cap or mat,n)

    def extruded(self,poly,y0,y1,main,front=None,back=None):
        # 自 x-z 截面向两侧生长；面片正反均独立。
        a=[(x,y1,z) for x,z in poly]
        b=[(x,y0,z) for x,z in poly]
        self.loft([a,b],[main],back or main,front or main,False)

    def mesh(self,mats,centered=False):
        low=min(float(v[2]) for v in self.vertices)
        high=max(float(v[2]) for v in self.vertices)
        dz=(high+low)*.5 if centered else low
        assert high-low>.03, (self.key,high,low)
        # 合并同一接缝上的顶点，连贯曲面共享法线；造型切口和材质交界仍是实几何。
        welded={}
        indices=[]
        points=[]
        for v in self.vertices:
            key=tuple(round(float(x),6) for x in v)
            index=welded.get(key)
            if index is None:
                index=len(points)
                welded[key]=index
                points.append((v[0],v[1],v[2]-dz))
            indices.append(index)
        polygons=[tuple(indices[i] for i in face) for face in self.faces]
        mesh=bpy.data.meshes.new(self.key)
        mesh.from_pydata(points,[],polygons)
        mesh.update()
        mesh.set_sharp_from_angle(angle=radians(38))
        if mesh.validate():
            raise ValueError("无效面: "+self.key)
        indices={}
        for poly,name,smooth in zip(mesh.polygons,self.slots,self.curved):
            poly.use_smooth=smooth
            if poly.area < 1e-8:
                raise ValueError("退化面: " + self.key)
            if name not in indices:
                indices[name]=len(indices)
                mesh.materials.append(mats[name])
            poly.material_index=indices[name]
        obj=bpy.data.objects.new(self.key,mesh)
        bpy.context.scene.collection.objects.link(obj)
        mesh.calc_loop_triangles()
        if len(mesh.loop_triangles)>22000 or len(mesh.materials)>8:
            raise ValueError((self.key, len(mesh.loop_triangles), len(mesh.materials)))
        return obj
