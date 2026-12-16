"""飞轮总装厂。仓库根用 Blender --background --factory-startup --python-exit-code 1 -P 本文件。"""
from pathlib import Path
import sys

here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),str(here.parent/'mechdemo')]
import bpy
from steel import *
import mech_kit2 as M2
import style_tokens as ST
from layout import ASSETS, ROOT, WATER, decks, export_level
import decks as flooring
import plant
import chassis
import service
import inspection


def control():
    """折面通长风窗、滑门、遮阳檐、后排散热格，顶盖是可跳的最后一级。"""
    m=surface()
    housing(m,2.15,1.28,.49,[st(0,.15,steel),st(.15,0,green),st(1.52,0,steel),
        st(1.68,.16,black),st(1.83,.16,glass,green),st(2.80,.16,grey),
        st(2.80,-.12,black),st(2.96,-.12,green),st(3.34,-.12,steel),st(3.63,.17,cream)])
    for x in (-1.23,0,1.23):
        plate(m,(.074,.095,1.02),(x,-1.145,1.76),.02,steel)
        plate(m,(.83,.046,.082),(x*.71,-1.158,2.54),.014,cyan)
    M.vent_panel(m,1.4,.64,(2.15,0,.91),(1,0,0),slats=4)
    for s in (-1,1):
        plate(m,(1.34,.083,1.25),(s*.71,-1.313,.22),.03,grey)
        plate(m,(1.21,.056,1.1),(s*.71,-1.379,.26),.021,green)
        plate(m,(.13,.09,.31),(s*.20,-1.43,.68),.03,yellow)
        for f in (-1,1):
            A.corner_bolt(m,(s*1.65,f*.75,3.63),.14)
    plate(m,(.57,.16,.52),(1.61,-1.31,.75),.044,black)
    for j in range(3):
        plate(m,(.3,.054,.07),(1.61,-1.416,.83+j*.13),.02,cyan if j else red)
    M.ladder(m,(-2.25,.0,.04),h=3.65,w=.72,yaw=pi/2)
    emit(m,'Stop_TestOffice',(-3.15,11.25,decks['Sensor'].top))


def utility():
    """机身外壳以外的陈设。箱位、机脚、检修板都由工位接口决定。"""
    control()
    service.aprons()
    service.ferry()
    M2.part_floodlight('Stop_Inspection',(-19.6,8.69,5.75))
    M2.part_floodlight('Stop_NightShift',(12.7,26.23,5.50),yaw=pi*.31)
    tank=M2.part_fuel_tank('Stop_Hydraulic',(-24.46,7.31,4.75))
    tank.location.z-=min(v.co.z for v in tank.data.vertices)
    # 压铸 → 出坯，升斗 → 卸料，天线和风道各自复用试验场原时间线与材质。
    a=decks['Hammer'].origin
    parts=A.part_press(at=a)
    if A.PRESS_MIRROR<0:
        A.mirror_x(parts,a)
    A.part_refinery(at=(-3.62,20.87,decks['Kiln'].top))
    A.part_cooling(at=(23.8,-4.41,decks['Chiller'].top))
    A.part_radar(at=decks['Scanner'].origin)
    # 出库货物靠吊架、入库堆场靠临水外缘。箱盖均参与实际碰撞。
    for i,(x,y,k,angle,clr) in enumerate([
        (-30.12,-19.48,'Stock',pi/2,orange),(-28.05,-19.48,'Stock',pi/2,cream),
        (-29.06,-15.64,'Stock',0,green),(-14.76,-21.67,'Stock',0,yellow),
        (2.52,-12.25,'Packer',0,green),(30.06,3.44,'Pack',pi/2,yellow),
        (27.96,3.44,'Pack',pi/2,cream),(27.42,7.03,'Pack',0,orange),
        (-14.83,-1.15,'Dies',pi/2,cream),(16.79,-3.56,'Elbow',pi/2,yellow)]):
        M.part_container('Stop_Stock%02d'%i,(x,y,decks[k].top),yaw=angle,color=clr)
    for i,(x,y,k,clr) in enumerate([
        (-17.76,8.48,'Gallery',orange),(-16.22,8.48,'Gallery',cream),
        (-25.27,-10.74,'Operator',yellow),(5.44,23.87,'Gauge',green),
        (6.95,23.87,'Gauge',yellow),(7.53,-18.63,'Receipt',cream),
        (-9.66,-11.65,'Outrigger',orange)]):
        M.part_crate('Stop_Bin%02d'%i,(x,y,decks[k].top),color=clr)
    # 只有设备线的外沿设护栏，保持相邻工位的进出方向敞开。
    for idx,(a,b) in enumerate([
        ((-27.96,-6.35,3.5),(-27.96,1.15,3.5)),
        ((-5.64,24.79,4.25),(1.96,24.79,4.25)),
        ((6.9,27.84,5.5),(11.82,27.84,5.5)),
        ((-30.03,-23.41,2.5),(-21.61,-23.41,2.5)),
        ((31.55,1.99,3.5),(31.55,6.83,3.5))]):
        fence=surface()
        M.railing(fence,a,b,h=.83,post_step=1.62,post_r=.078)
        emit(fence,'Stop_Rail%02d'%idx)


def sea():
    for tag,size,z in [('Surface',170,WATER),('DeepFlat',172,WATER-.12)]:
        m=surface()
        m.disc(size,size,z=z,rings=18 if tag=='Surface' else 2,seg=72,mat=glass)
        m.to_object('Sea'+tag,recalc_normals=False)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    export_level()
    chassis.make()
    flooring.make()
    plant.flywheel()
    plant.crane()
    plant.shipping()
    utility()
    sea()
    objects=list(bpy.context.scene.objects)
    assert len([o for o in objects if o.name.startswith('Deck_')])==len(decks)
    assert not any('.00' in o.name for o in objects)
    for o in objects:
        assert all(mat.name in M.ME_SLOTS for mat in o.data.materials),o.name
        if o.name.startswith('Deck_'):
            assert abs(max(v.co.z for v in o.data.vertices))<.0001,o.name
    inspection.check(objects)
    K.stats(objects,'Flywheel')
    ST.export_fbx(objects,ASSETS/'Art'/'Models'/'SceneKit'/'Flywheel.fbx')
    print('FLYWHEEL_OK',len(objects),'nodes')
    if '--draft' in sys.argv:
        from build_anim import render_iso
        dest=ROOT/'temp'/'scene-review'/'flywheel'
        dest.mkdir(parents=True,exist_ok=True)
        for tag in ('SeaSurface','SeaDeepFlat'):
            o=bpy.data.objects[tag]
            o.data.materials.clear()
            o.data.materials.append(bpy.data.materials['ME_Green'])
        render_iso(str(dest/'model.png'),res=(1600,960),samples=3,ortho_width=77,
                   az_deg=135,pitch_deg=30,target=(-2,2,7.8))


if __name__=='__main__':
    main()
