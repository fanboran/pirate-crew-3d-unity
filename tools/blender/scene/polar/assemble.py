"""极夜星仪 | Blender -b --factory-startup -P tools/blender/scene/polar/assemble.py

积雪、极光与风中旗帜的表现由 PolarOrreryMotion 及场景材质驱动。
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
import snow_houses
import masonry
import vignettes
import horizon
import refine
import station_town
import adelie
import frost


def sky():
    # 在 GPU 上用 UV 输出齐次坐标，大包围盒随整张地图可见。
    sky=Form()
    sky.face(sky.loop([(-85,-85,-12),(85,-85,-12),(85,85,-12),(-85,85,-12)]),'Sky')
    mesh=sky.finish('PolarBackdrop',open_face=True).data
    uv=mesh.uv_layers.new(name='UVMap')
    for loop in mesh.loops:
        v=mesh.vertices[loop.vertex_index].co
        uv.data[loop.index].uv=(v.x/170+.5,v.y/170+.5)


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
    snow_houses.build()
    station_town.build()
    adelie.build()
    frost.build()
    vignettes.build()
    masonry.build()
    horizon.build()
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
