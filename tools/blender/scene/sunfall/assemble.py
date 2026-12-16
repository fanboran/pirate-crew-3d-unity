"""Blender -b --factory-startup --python-exit-code 1 --python tools/blender/scene/sunfall/assemble.py"""
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
sys.path[:0]=[str(HERE),str(HERE.parent)]
from forge_furnace import *
from style_tokens import export_fbx

ASSETS=ROOT/'checkers-brawl'/'Assets'
KIT=ASSETS/'Art'/'Models'/'SceneKit'/'Sunfall'
GOLDEN=ASSETS/'Data'/'Levels'/'_golden'/f'{NAME}.json'


def sparks():
    for i in range(410):
        if i<190:
            x,y=rng.choice([(-9.85,21),(-8,16),(-23,15),(23.6,16),(0,9),(-2,-8),
                            (-8,19),(-9,20),(1,-2)])
            x+=rng.uniform(-1.9,1.9);y+=rng.uniform(-1.5,1.5)
        else:
            x=rng.uniform(-31,31);y=rng.uniform(-19,25)
        r=rng.uniform(.021,.058)
        h=rng.uniform(.81,5.3)+(12 if y>18 and x<0 else 0)
        c=rng.choice([GLOW,BRIGHT,EMBER,('FFB549',1)])
        pts=[(x-r,y,h),(x,y,h-r),(x+r,y,h),(x,y,h+1.75*r)]
        face('Ash',pts,c,[(rng.random(),rng.random())]*4)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for d in platforms:
        body(d)
    scenery()
    sparks()
    cap('Melt',box(0,0,186,186),SEA,'F4501E')
    KIT.mkdir(parents=True,exist_ok=True)
    objects=[buf.build(name) for name,buf in parts.items()]
    export_fbx(objects,str(KIT/'Sunfall.fbx'),bake_space_transform=True)
    write_level(GOLDEN)
    print('SUNFALL',len(platforms),'walkable meshes;',sum(len(o.data.polygons) for o in objects),
          'faces;',len(objects),'objects;',KIT)


if __name__=='__main__':
    build()
