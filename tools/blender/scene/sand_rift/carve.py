"""风蚀台共用的截面、扫掠与石作。局部坐标始终使用布局的 u/v/高。"""
from math import sin, cos, pi
import bpy
import bmesh
from mathutils import Vector
from layout import world

TAU = pi * 2


class Carving:
    def __init__(self):
        self.vertices, self.faces, self.slots = [], [], []

    def face(self, indices, slot, smooth=True):
        self.faces.append(indices)
        self.slots.append((slot, smooth))

    def stripe(self, section, slot, prev=None, smooth=True):
        idx = list(range(len(self.vertices), len(self.vertices) + len(section)))
        self.vertices.extend(section)
        if prev:
            for i in range(len(idx)):
                self.face((prev[i-1], prev[i], idx[i], idx[i-1]), slot, smooth)
        return idx

    def loft(self, bands, smooth=True):
        ring = None
        for mat, section in bands:
            if not ring:
                ring = self.stripe(section, mat)
                self.face(ring[::-1], mat, False)
            else:
                ring = self.stripe(section, mat, ring, smooth)
        self.face(ring, mat, False)

    def rod(self, a, b, r, material, tip=None, n=12):
        d = Vector(b)-Vector(a)
        tangent = d.orthogonal().normalized()
        up = d.cross(tangent).normalized()
        angles = [i * TAU / n for i in range(n)]
        self.loft([(material, [Vector(q)+rad*(tangent*cos(t)+up*sin(t)) for t in angles])
                   for q, rad in [(a, r), (b, tip if tip else r)]])

    def ring(self, x, y, h, r, wire, mat, vertical=False, n=64):
        last = None
        for i in range(n+1):
            t = i*TAU/n
            strip = []
            for j in range(10):
                w = TAU*j/10
                a = (r + wire*cos(w)) * cos(t)
                b = (r + wire*cos(w)) * sin(t)
                z = wire*sin(w)
                strip.append((x+a, y+(z if vertical else b), h+(b if vertical else z)))
            last = self.stripe(strip, mat, last)

    def block(self, x, y, h, a, b, c, slot, yaw=0, taper=1):
        bands = []
        for z, scale in [(h, 1), (h+c, taper)]:
            section = [(x+(u*a*cos(yaw)-v*b*sin(yaw))*scale*.5,
                        y+(u*a*sin(yaw)+v*b*cos(yaw))*scale*.5, z)
                       for u,v in [(-1,-1),(1,-1),(1,1),(-1,1)]]
            bands.append((slot,section))
        self.loft(bands, False)

    def emit(self, name, pivot=(0,0,0)):
        if not self.faces:
            return
        px, py = world(*pivot[:2])
        verts = [(*world(x-pivot[0], y-pivot[1]), z-pivot[2]) for x,y,z in self.vertices]
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(verts, [], self.faces)
        table = {}
        for poly, (slot, smooth) in zip(mesh.polygons, self.slots):
            if slot not in table:
                table[slot] = len(table)
                mesh.materials.append(bpy.data.materials.get(slot) or bpy.data.materials.new(slot))
            poly.material_index = table[slot]
            poly.use_smooth = smooth
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        flat=[f for f in bm.faces if len(f.verts)>4]
        if flat:
            bmesh.ops.triangulate(bm, faces=flat, quad_method='BEAUTY', ngon_method='BEAUTY')
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        obj.location = (px, py, pivot[2])
        bpy.context.collection.objects.link(obj)
        return obj
