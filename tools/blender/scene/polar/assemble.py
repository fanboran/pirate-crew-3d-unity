"""极夜星仪 | Blender -b --factory-startup -P tools/blender/scene/polar/assemble.py

行星进动、极光、雪、冰晶、鳐与旗帜的动态由 PolarOrreryMotion 及场景材质驱动。
"""
from pathlib import Path
import sys
from math import sin, cos, radians
from random import Random
import bpy
from mathutils import Vector as V

HERE=Path(__file__).resolve().parent
sys.path[:0]=[str(HERE),str(HERE.parent)]
sys.dont_write_bytecode=True
import style_tokens as ST
from charted_ice import FLOES, ROOT, write_level
from craft import Form, X, Y, Z
import glacier
import orrery
import frost
import snow_houses
import masonry
import vignettes
import horizon
import refine
import station_town


def sky():
    # 在 GPU 上用 UV 输出齐次坐标，大包围盒随整张地图可见。
    sky=Form()
    sky.face(sky.loop([(-85,-85,-12),(85,-85,-12),(85,85,-12),(-85,85,-12)]),'Sky')
    mesh=sky.finish('PolarBackdrop',open_face=True).data
    uv=mesh.uv_layers.new(name='UVMap')
    for loop in mesh.loops:
        v=mesh.vertices[loop.vertex_index].co
        uv.data[loop.index].uv=(v.x/170+.5,v.y/170+.5)


def ray():
    """极光鳐体长沿 X，分离的两翼以肩线为枢轴扇动。"""
    body=Form()
    import math
    for i,(x,w,h,z) in enumerate([(-2.4,.06,.12,-.16),(-1.2,.54,.33,-.05),(.16,.91,.52,.0),
                                   (.85,.94,.48,.12),(1.53,.83,.35,.17),(1.95,.37,.12,.10)]):
        row=body.loop((x, w*cos(j*math.tau/12),z+h*sin(j*math.tau/12)) for j in range(12))
        if i==0:body.face(row[::-1],'Wake')
        else:body.skin(prev,row,lambda j:'Azure' if j<6 else 'Rime')
        prev=row
    body.face(row,'Wake')
    for s in (-1,1):
        body.tube([(1.04,s*.6,.12),(1.62,s*.74,.12),(2.22,s*.91,.32),(2.53,s*1.21,.53)],
                  [.25,.19,.116,.024],'Core',8)
        body.gem((1.25,s*.76,.24),.26,.23,'Light')
        body.tube([(-1.44,s*.22,.02),(-2.62,s*.44,0),(-3.65,s*.56,.24),(-4.55,s*.89,.42)],
                  [.079,.061,.042,.014],'Core',6)
    body.tube([(-1.6,0,-.14),(-3.2,0,-.28),(-4.78,0,.21),(-5.61,0,.33)],
              [.175,.1,.054,.022],'Wake',7)
    body.gem((-5.44,0,.31),.27,.32,'Core')
    for j in range(6):
        body.gem((.8-.39*j,0,.61-j*j*.022),.23-.024*j,.19,'Core')
    home=V((.45,4.32,-3.6))
    body.finish('StarRay',smooth=True).location=home
    for s in (-1,1):
        wing=Form()
        foils=[(.42,-1.76,1.62,.06),(.90,-1.4,1.34,.08),
               (1.4,-1.1,1.06,-.17),(2.24,-1.08,.49,-.29),
               (3.22,-1.35,-.21,-.06),(3.91,-1.75,-1.21,.32),(4.34,-1.9,-1.88,.72)]
        for i,(y,l,r,h) in enumerate(foils):
            row=wing.loop((l+(r-l)*u,s*y,h+dz*(r-l)) for u,dz in
                          [(0,0),(.25,.067),(.60,.088),(.89,.043),(1,0),(.5,-.081)])
            if i:wing.skin(prev,row,lambda j:'Core' if j==3 else 'Azure' if j in (0,1) else 'Wake')
            else:wing.face(row,'Wake')
            prev=row
        wing.face(prev,'Core')
        for y,l,r,h in foils[1:5]:
            wing.gem((l+(r-l)*.41,s*y,h+.08*(r-l)),.195,.15,'Light')
        obj=wing.finish('Fin_'+('L' if s<0 else 'R'),(0,.46*s,0),smooth=True)
        obj.location+=home


def preview(objects):
    scene=bpy.context.scene
    scene.view_settings.view_transform='Standard'
    world=bpy.data.worlds.new('Indigo')
    world.color=(.014,.034,.101)
    scene.world=world
    bpy.data.objects['PolarBackdrop'].hide_render=True
    light=bpy.data.lights.new('Studio','SUN')
    light.energy=3.15
    sun=bpy.data.objects.new('Sun',light)
    scene.collection.objects.link(sun)
    sun.rotation_euler=(radians(31),radians(-37),radians(-10))
    camera=bpy.data.cameras.new('Whole')
    camera.type='ORTHO'
    camera.ortho_scale=68
    cam=bpy.data.objects.new('Review',camera)
    scene.collection.objects.link(cam)
    scene.camera=cam
    target=V((0,0,6.2))
    cam.location=target+V((6,-60,42))
    cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
    # 预览中也不显示碰撞代理。
    for obj in objects:
        if obj.name.startswith('Collision_'): obj.hide_render=True
    scene.render.engine='CYCLES'
    scene.cycles.samples=3
    scene.cycles.max_bounces=2
    scene.cycles.use_denoising=True
    scene.render.resolution_x=1440
    scene.render.resolution_y=924
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG'
    scene.render.filepath=str(ROOT/'temp/polar/blender.png')
    bpy.ops.render.render(write_still=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system='METRIC'
    for label, spec in FLOES.items():
        glacier.shelf(label,spec)
    glacier.drift()
    orrery.build()
    frost.clocks()
    snow_houses.build()
    station_town.build()
    vignettes.build()
    masonry.build()
    horizon.build()
    ray()
    sky()
    refine.round_shapes()
    objects=list(bpy.context.scene.objects)
    if '--review-only' not in sys.argv:
        write_level()
        ST.export_fbx(objects,ROOT/'checkers-brawl/Assets/Art/Models/SceneKit/PolarOrrery.fbx',True)
    print('ASSEMBLE_OK',len(objects),'pieces',sum(len(obj.data.polygons) for obj in objects),'triangles')
    if '--review-only' in sys.argv or '--preview' in sys.argv: preview(objects)


if __name__=='__main__':
    main()
