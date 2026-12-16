"""纯 Blender 素材预检：从已保存网格测轮廓和近看材质。Unity 帧另由项目内出图。"""
import bpy
import json
from math import radians,cos,sin
from mathutils import Vector
from pathlib import Path
import os

ROOT=Path(__file__).resolve().parents[4]
DEST=Path(os.environ.get("PC3D_PROP_OUT",ROOT/'temp'/'gameplay-props-preview'))/'blender'
DEST.mkdir(parents=True,exist_ok=True)
meta=json.loads((ROOT/'checkers-brawl'/'Assets'/'Art'/'Models'/'GameplayProps'/'prop-index.json').read_text(encoding='utf8'))
scene=bpy.context.scene
scene.render.engine='BLENDER_WORKBENCH'
scene.render.image_settings.file_format='PNG'
scene.render.film_transparent=False
scene.view_settings.view_transform='Standard'
scene.display.render_aa='8'
sh=scene.display.shading
sh.light='STUDIO'
sh.color_type='MATERIAL'
sh.studiolight_rotate_z=.28
sh.show_shadows=True
sh.show_cavity=True
sh.cavity_type='WORLD'
sh.cavity_ridge_factor=1.09
sh.cavity_valley_factor=1.05
sh.show_object_outline=True
sh.object_outline_color=(.025,.032,.054)
sh.background_type='WORLD'
scene.world=scene.world or bpy.data.worlds.new('Review'); scene.world.color=(.047,.065,.104)
bpy.ops.object.camera_add()
cam=bpy.context.object
scene.camera=cam
cam.data.type='ORTHO'
assets=[bpy.data.objects[x['name']] for x in meta['items']]


def shot(id,width,height,scale,focus,angle=-58):
    offset=Vector((cos(radians(angle))*.867,sin(radians(angle))*.867,.500))
    cam.location=Vector(focus)+offset*12
    cam.rotation_euler=(-offset).to_track_quat('-Z','Y').to_euler()
    cam.data.ortho_scale=scale
    scene.render.resolution_x=width
    scene.render.resolution_y=height
    scene.render.resolution_percentage=100
    bpy.context.view_layer.update()
    scene.render.filepath=str(DEST/(id+'.png'))
    bpy.ops.render.render(write_still=True)


for i,(obj,row) in enumerate(zip(assets,meta['items'])):
    for o in assets:
        o.hide_render=o!=obj
    obj.location=(0,0,0)
    bpy.context.view_layer.update()
    box=[Vector(v) for v in obj.bound_box]
    mid=(box[0]+box[6])*.5
    # AABB 只用来取得适当取景，每件原尺寸由清单世界系保留。
    size=max(obj.dimensions)
    shot(obj.name,384,288,size*1.49,mid)
    if obj.name in ('AirdropSupply','BatteryBoard','SpringBoots','ArmorShell','FirstAidKit'):
        shot(obj.name+'-reverse',384,288,size*1.49,mid,132)
print('BLENDER_PROP_PREVIEWS',len(assets),DEST)
