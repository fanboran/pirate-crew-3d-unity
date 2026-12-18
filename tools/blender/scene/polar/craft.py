"""只负责 Blender 雕刻和导出，所有坐标都用向东、向北、向上的米制右手系。"""
from math import sin,cos,radians,pi,tau
import bpy
import bmesh
from mathutils import Vector as V

# 源材质名保存 sRGB 令牌。着色路由见 PolarOrreryBaker。
PALETTE = {
    'Powder':'F5FCFF', 'Lake':'399CDF', 'SeaGlass':'44D9EE',
    'Snow':'F0FAFF', 'Cornice':'B9E9FA', 'Rime':'D4F1FB',
    'Fracture':'4B9CDD', 'Wall':'70CCF2', 'Deep':'346DB7', 'Keel':'223B7A', 'Glass':'48ECE2',
    'Azure':'3665A9',
    'Light':'FFE284', 'Core':'50FFE2', 'Dawn':'EA6074', 'Dusk':'728FF2',
    'FarNight':'182A53', 'FarCold':'225084', 'FarBlue':'4486BA', 'FarLip':'83CBED',
    'Spruce':'435369', 'Oak':'655E67', 'Gable':'566C83', 'Slate':'314B6E', 'Iron':'293848',
    'Stone':'697787', 'StonePale':'8394A7','Brownstone':'6D6B73', 'Mullion':'374E68',
    'RoofDrift':'ECF6FC', 'RoofSnow':'DBEAFE', 'LipSnow':'BACDEA','Amber':'D4B495','WarmInner':'7C6C71',
    'PenguinBack':'26303D', 'PenguinBreast':'E4E6E4', 'PenguinFeet':'99918B',
    'PenguinBeak':'51423D', 'PenguinEye':'141A20',
    'Cloud':'839DD6', 'Shade':'4054A2', 'Wake':'65C0D4', 'Sky':'0C1635',
}
MATS = {}
X,Y,Z = V((1,0,0)),V((0,1,0)),V((0,0,1))


def mat(key):
    if key not in MATS:
        h = PALETTE[key]
        m = bpy.data.materials.new('Polar_' + key + '_' + h)
        srgb = [int(h[j:j+2],16)/255 for j in (0,2,4)]
        m.diffuse_color = (*[v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4 for v in srgb],1.)
        MATS[key] = m
    return MATS[key]


class Form:
    """局部相邻面共享顶点。闭合件统一外法线，开放的刻线用调用者的绕序。"""
    def __init__(self):
        self.v, self.faces, self.indices, self.slots = [],[],[],[]

    def loop(self, coords):
        start = len(self.v)
        self.v.extend(tuple(p) for p in coords)
        return list(range(start,len(self.v)))

    def face(self, ids, key):
        if key not in self.slots: self.slots.append(key)
        self.indices.append(self.slots.index(key))
        self.faces.append(tuple(ids))

    def skin(self, a, b, key, wrap=True):
        for i in range(len(a) if wrap else len(a)-1):
            j = (i+1)%len(a)
            self.face((a[i],a[j],b[j],b[i]), key(i) if callable(key) else key)

    def lathe(self, origin, rows, n=12, angle=0, U=X, W=Y):
        """(高度, 半径, 下段材质[, 偏心值])；U×W 为轴线。"""
        o,N=V(origin),U.cross(W)
        prev = None
        for h,r,key,*rest in rows:
            shift = V(rest[0]) if rest else V((0,0,0))
            row=self.loop(o+N*h+shift+(cos(angle+tau*i/n)*U+sin(angle+tau*i/n)*W)*r for i in range(n))
            if prev is None: self.face(row[::-1],key)
            else: self.skin(prev,row,key)
            prev=row
        self.face(prev,key)

    def tube(self, path, width, key, n=7, side=Z):
        path=[V(x) for x in path]
        for i,p in enumerate(path):
            tangent=(path[min(len(path)-1,i+1)]-path[max(0,i-1)]).normalized()
            u=tangent.cross(side)
            if u.length < .001: u=tangent.cross(X)
            u.normalize()
            v=tangent.cross(u)
            r=width[i] if isinstance(width,(list,tuple)) else width
            row=self.loop(p+r*(cos(tau*j/n)*u+sin(tau*j/n)*v) for j in range(n))
            if i==0: self.face(row[::-1],key)
            else: self.skin(prev,row,key)
            prev=row
        self.face(prev,key)

    def band(self, origin, r, width, depth, key, a=0,b=360, U=X,W=Y,n=64):
        """带两侧倒角的截面，默认顺时针读作外壳，朝向由 U×W 决定。"""
        start=V(origin)
        axis=U.cross(W)
        w,d=width*.5,depth*.5
        c=min(w,d)*.42
        cross=((-w,-d+c),(-w+c,-d),(w-c,-d),(w,-d+c),
               (w,d-c),(w-c,d),(-w+c,d),(-w,d-c))
        closed=(b-a==360)
        for i in range(n if closed else n+1):
            theta = radians(a+(b-a)*i/n)
            radial=cos(theta)*U+sin(theta)*W
            cur=self.loop(start+(r+u)*radial+v*axis for u,v in cross)
            if i: self.skin(prev,cur,key)
            else: first=cur
            prev=cur
        if closed: self.skin(prev,first,key)
        else:
            self.face(first[::-1],key)
            self.face(prev,key)

    def gem(self, pos, width, height, key='Core', lean=(0,0), n=6):
        dx,dy=lean
        self.lathe(pos,[
            (-.54*height,.025*width,key,(-dx*.45,-dy*.45,0)),
            (-.06*height,.51*width,key),
            (.23*height,.36*width,key,(dx*.63,dy*.63,0)),
            (.52*height,.02*width,key,(dx,dy,0))], n, .31)

    def fleck(self, p, long, wide, u, key):
        c=V(p)
        a = V((cos(u),sin(u),0))*(long*.5)
        b = V((-sin(u),cos(u),0))*(wide*.5)
        self.face(self.loop([c+a,c+b,c-a,c-b]),key)

    def finish(self,name,pivot=(0,0,0), *, open_face=False, smooth=False):
        if not self.faces: return
        mesh=bpy.data.meshes.new(name+'_Mesh')
        o=V(pivot)
        mesh.from_pydata([V(p)-o for p in self.v],[],self.faces)
        for k in self.slots: mesh.materials.append(mat(k))
        for face,idx in zip(mesh.polygons,self.indices):
            face.material_index=idx
            face.use_smooth=smooth
        if mesh.validate(verbose=True): raise ValueError('退化面 '+name)
        bm=bmesh.new()
        bm.from_mesh(mesh)
        if not open_face:
            bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
        bmesh.ops.triangulate(bm,faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
        obj=bpy.data.objects.new(name,mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj.location=o
        return obj
