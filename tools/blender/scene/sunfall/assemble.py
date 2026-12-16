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
        # 每颗火屑为短小、有方向的三维熔珠。局部尺度很小，不另增显眼的菱形摆件。
        # 单颗共用一个相位，整珠漂移，不能四个顶点各跑各的把它拉成火焰纸片。
        phases=[(rng.random(),rng.random()) for _ in range(4)]
        a=phases[1][0]*tau
        ring=[(x+r*cos(a+j*tau/5),y+r*.82*sin(a+j*tau/5),h+r*.14*sin(j*2.1)) for j in range(5)]
        low=(x-r*.12,y+r*.08,h-r*.66)
        tip=(x+r*.28,y-r*.22,h+r*1.62)
        for j in range(5):
            k=(j+1)%5
            face('Ash',[low,ring[k],ring[j]],c,[phases[0]]*3)
            face('Ash',[tip,ring[j],ring[k]],c,[phases[0]]*3)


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
