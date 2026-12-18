"""通用道具造型。入口：Blender -b --factory-startup --python-exit-code 2 -P 本文件。
同一份调色表驱动 FBX 命名槽和 Unity PostLine 材质。Unity 生成入库预制体；本工具只写模型及其表。
"""
import json
from pathlib import Path
import sys

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[3]
sys.path[:0]=[str(HERE),str(HERE.parent)]
import bpy
from prop_geometry import PALETTE,colors
from supply_models import supply,ammo,barricade,canopy
from throw_models import banana,boulder,fruit,battery,doll,anchor,barrel
from reward_models import armor,field_kit,springs,optic,echo
from airdrop_shapes import bud, capacitor, glacier
from style_tokens import export_fbx

DEST=ROOT/'checkers-brawl'/'Assets'/'Art'/'Models'/'GameplayProps'


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats=colors()
    DEST.mkdir(parents=True,exist_ok=True)
    objects=[]
    rows=[]
    def add(shape,label,group,id,center=False):
        obj=shape.mesh(mats,center)
        export_fbx([obj],DEST/(obj.name+".fbx"),bake_space_transform=True)
        objects.append(obj)
        rows.append(dict(name=obj.name,label=label,group=group,key=id,pivot='center' if center else 'ground',
                         triangles=len(obj.data.loop_triangles),
                         slots=[m.name for m in obj.data.materials]))
        print("PROP", rows[-1],flush=True)
    add(barricade(),'战术木箱','武器','WeaponId.WoodenCrate;RoguelikeWeaponId.TacticalCrate')
    add(barrel(),'封印桶','武器','WeaponId.GunpowderBarrel;RoguelikeWeaponId.DynamiteBarrel')
    add(anchor(),'云叉重锚','武器','WeaponId.Anchor;RoguelikeWeaponId.HeavyAnchor',True)
    add(fruit(),'双枝樱桃弹','投掷物','RoguelikeWeaponId.CherryBomb',True)
    add(banana(),'弹跳蕉','投掷物','WeaponId.Banana;RoguelikeWeaponId.BananaBouncer',True)
    add(boulder(),'滚石','投掷物','WeaponId.Boulder;RoguelikeWeaponId.Boulder',True)
    add(battery(),'电池板','投掷物','RoguelikeWeaponId.BatteryPanel',True)
    add(doll(),'木偶','投掷物','WeaponId.VoodooDoll;RoguelikeWeaponId.VoodooDoll',True)
    add(ammo(),'三枚补给','弹药','reserve-ammo;visual-only')
    for name,label in [('AirdropSupply','补给箱'),('AirdropReserve','重装补给箱'),('AirdropCare','急救补给箱')]:
        add(supply(name),label,'空投','airdrop-container;proposal')
    add(canopy(),'浮云伞盖','空投','airdrop-canopy;visual-only')
    for label,compose in [('浮云陶苞',bud),('矩阵折翼',capacitor),('极光冰颌',glacier)]:
        add(compose(False),label+' · 待领取','空投·待领','airdrop-draw-ready;proposal')
        add(compose(True),label+' · 触发','空投·触发','airdrop-draw-pulse;proposal')
    add(armor(),'铁甲护壳','构筑','AttachmentId.ArmorShell')
    add(springs(),'弹簧靴','构筑','AttachmentId.SpringBoots')
    add(field_kit(),'急救备件','构筑','AttachmentId.FirstAidKit')
    add(optic(),'目镜','构筑','AttachmentId.SniperScope')
    add(echo(),'回响晶','构筑','BreakFrameId.EchoFuse')
    # .blend 为本机便于接手的可编辑陈列源；版本化的真源是 Python 与独立 FBX。
    for i,obj in enumerate(objects):
        obj.location.x=(i%6-2.5)*2.6
        obj.location.y=(i//6-1)*2.7
    print("PROP_COUNT",len(rows),flush=True)
    doc=dict(palette=[dict(slot='GP_'+a,hex=b) for a,b in PALETTE.items()],items=rows)
    (DEST/'prop-index.json').write_text(json.dumps(doc,ensure_ascii=False,indent=2)+'\n',encoding='utf8',newline='\n')
    source=ROOT/'temp'/'gameplay-props-source.blend'
    source.parent.mkdir(parents=True,exist_ok=True)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)


if __name__=='__main__':
    main()
