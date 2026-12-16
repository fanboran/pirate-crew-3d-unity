"""战斗密封补给物的可追溯 Blender 真源；不改原 GameplayProps 或奖励玩法。
Blender -b --factory-startup --python-exit-code 2 -P tools/blender/scene/props/build_live_supply_capsules.py
"""
import json
from math import cos, pi, radians, sin, tau
from pathlib import Path
import os
import re
import sys
import uuid

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
sys.path[:0] = [str(HERE), str(HERE.parent)]
import bpy
from mathutils import Vector
from airdrop_shapes import interpolate
from prop_geometry import Sculpture, colors
from style_tokens import export_fbx

ASSETS = ROOT / 'checkers-brawl' / 'Assets'
MODEL = ASSETS / 'Art' / 'Models' / 'GameplayProps'
PREFAB = ASSETS / 'Prefabs' / 'CheckersBrawl' / 'GameplayProps'
MAT = ASSETS / 'Art' / 'Materials' / 'GameplayProps'
LIVE = ASSETS / 'Resources' / 'GameplayProps' / 'SupplyBeaconViewArt.asset'
OUT = Path(os.environ.get('PC3D_SUPPLY_ART_OUT', ROOT / 'temp' / 'sealed-supply-review'))
MODEL_GUID = '797c78ed71ac07745a23efe936041b9e'
PREFAB_GO = 4125338675838349844
RENDERER = -7511558181221131132

# 清楚的大层次：每个形制只让一条真接缝拿暖色。零件不靠文字或发光冒充功能。
FORMS = {
    'Lacquer': dict(parts=3, xy=(1., .93), lobes=3, lobe=.053, twist=.20,
        yaw=(16,-16), limits=(.66,.66,1.24), prefix='cloud',
        hull=[(.015,.32),(.040,.40),(.104,.49),(.153,.518),(.208,.534),
              (.265,.542),(.312,.515),(.362,.505),(.389,.548),(.418,.532)],
        paint=['Ink','Ink','Ocean','Ocean','Ocean','Ocean','Ink','Copper','Ocean'],
        petals=[(.533,.418),(.554,.515),(.570,.637),(.526,.777),(.426,.923),
                (.286,1.038),(.132,1.144),(.030,1.169)],
        cap=['Ocean','Ocean','Ocean','Ocean','Ceramic','Ivory','Ivory'],
        inside='Copper', rim='Copper', bowl='Ink', crest='Ceramic', seam='Copper'),
    'Turbine': dict(parts=3, xy=(1., .96), lobes=3, lobe=.115, twist=-.43,
        yaw=(25,-25,14,-14), limits=(.80,.80,.57), prefix='data',
        hull=[(.015,.44),(.038,.53),(.069,.638),(.105,.707),(.143,.731),
              (.177,.732),(.211,.693),(.241,.668),(.263,.700),(.288,.690)],
        paint=['Ink','Ink','Iron','Iron','Iron','Iron','Ink','Copper','Ridge'],
        petals=[(.694,.291),(.712,.320),(.698,.366),(.622,.428),(.516,.472),
                (.369,.489),(.202,.506),(.041,.519)],
        cap=['Iron','Iron','Aubergine','Aubergine','Aubergine','Aubergine','Ridge'],
        inside='Ridge', rim='Ridge', bowl='Ink', crest='Copper', seam='Copper'),
    'Rime': dict(parts=2, xy=(1.39,.72), lobes=2, lobe=.033, twist=.068,
        yaw=(36,-36), limits=(.97,.83,.82), prefix='ice',
        hull=[(.015,.39),(.035,.49),(.077,.583),(.121,.661),(.170,.681),
              (.207,.671),(.239,.627),(.284,.612),(.316,.650),(.345,.632)],
        paint=['Ink','Ink','Ocean','Ocean','Ocean','Ocean','Ocean','Iron','Copper'],
        petals=[(.638,.346),(.659,.413),(.649,.507),(.599,.582),(.498,.649),
                (.347,.701),(.165,.755),(.031,.765)],
        cap=['Ocean','Ocean','Ocean','Ridge','Ridge','Copper','Amber'],
        inside='Ocean', rim='Cyan', bowl='Ink', crest='Copper', seam='Copper'),
}


def ring(shape, r, z, n=72, deform=1.):
    xy = shape['xy']
    return [path(shape, r, i*tau/n, z, deform) for i in range(n)]


def path(shape, radius, a, z, deform=1.):
    r = radius * (1. + deform * shape['lobe'] * cos(shape['lobes']*a+.35))
    return (shape['xy'][0]*r*cos(a), shape['xy'][1]*r*sin(a), z)


def vessel(obj, s):
    # 修边连续曲率是造型的一部分；只让贴合面变材质，不用碎片假装细节。
    seq = list(interpolate([(r, z) for z, r in s['hull']], 4))
    rings = [ring(s, r, z) for r,z in seq]
    edges = [s['paint'][i//4] for i in range(len(rings)-1)]
    obj.loft(rings, edges, 'Ink')
    lip_r, lip_z = seq[-1]
    inner = [ring(s, lip_r-.041, lip_z+.008),
             ring(s, lip_r-.090, lip_z-.049),
             ring(s, lip_r-.143, s['hull'][2][0]+.065),
             ring(s, lip_r-.244, s['hull'][2][0])]
    obj.rib(rings[-1],inner[0],s['crest'],True)
    # 真实空腔，只露封边和底，闭壳封严，展开也没有奖励摆件。
    for i in range(len(inner)-1):
        obj.rib(inner[i],inner[i+1],s['inside'] if i == 0 else s['bowl'],True)
    obj.patch(inner[-1],s['bowl'],False)
    for k in range(s['parts']):
        a = k*tau/s['parts'] + .12
        points = [path(s, lip_r-.051, a+da, lip_z-.048 + dz)
                  for da,dz in [(-.21,-.018),(-.13,0),(-.051,.016),
                                 (.051,.016),(.13,0),(.21,-.018)]]
        obj.sweep(points,[(.042,.026),(.054,.036),(.063,.044),
                          (.063,.044),(.054,.036),(.042,.026)],
                  ['Ink','Iron',s['seam'],'Iron','Ink'],'Ink','Ink',16,curve=4)


def closed_lid(obj, s, deployed):
    n = 24
    panels = s['parts']
    section = list(interpolate(s['petals'], 5))
    vsteps = len(section)-1
    phi = pi/panels
    base_r = s['petals'][0][0]
    # 同一盖壳沿原铰座向上翻。根、底座和针脚位置不走；末端敞口不超过闭壳径。
    def sheet(a, inside):
        rows=[]
        for j,(r,z) in enumerate(section):
            u=j/vsteps
            row=[]
            for i in range(n+1):
                v=i/n
                m=(2*v-1)
                bb=sin(pi*v)**1.8
                span = phi-.046-.024*sin(pi*u)
                radius = r + .026*bb*sin(pi*u)
                h = z + .034*bb*sin(pi*u)
                family = s['prefix']
                if family == 'ice':
                    # 冰的宽面在两头明显高低不一，仍是整块磨出的实体、不是漂浮碎冰。
                    h += .041*sin(2.*a+.83+m*1.4)*sin(pi*u)
                    radius -= .025*cos(m*pi)*sin(pi*u)
                if family == 'data':
                    # 保护面绕根向外反拧；由实际阶梯折面组成，不画电子纹或外贴铭牌。
                    h += .018*sin(pi*u)*(1.-abs(m)) - .031*max(0.,m+.42)*sin(pi*u)
                    ridge = max(0., 1.-abs(m-(.30+.14*u))/.34)
                    h += .022 * ridge * sin(pi*u)**2
                release = 0.
                if deployed:
                    narrow, spread, raise_by = {'cloud':(.42,.17,.13),
                                                 'data':(.52,.31,.19),
                                                 'ice':(.28,.07,.11)}[family]
                    span *= 1.-narrow*u
                    release = spread*u*u * (1. if family!='ice' else cos(a))
                    rr = base_r*(.93+.064*bb)-.018*u
                    radius = (1.-u**1.23)*radius + (u**1.23)*rr
                    h += raise_by*u + .043*bb*u
                phase = a + m*span + s['twist']*u*u + release
                if inside:
                    radius -= .034 + .014*sin(pi*u)
                    h -= .044 + .017*sin(pi*u)
                # 尾尖仍留宽的封釉盖，不合并到奇点；闭态孔由同色实坯封住。
                row.append(path(s, radius, phase, h, 1.2))
            rows.append(row)
        return rows
    for k in range(panels):
        a=k*tau/panels
        out=sheet(a,False)
        inset=sheet(a,True)
        for j in range(vsteps):
            for i in range(n):
                c = s['cap'][j//5]
                # 暖/浅釉覆盖肩的连续宽面，不是把全部小线段发光。
                if (i==0 or i==n-1) and 2<j<vsteps-3:
                    c=s['rim']
                u=(j+.5)/vsteps
                m=2.*(i+.5)/n-1.
                if s['prefix']=='data' and .17<u<.86 and abs(m-(.30+.14*u))<.29*sin(pi*u):
                    c='Lilac'  # 有实际抬高的冷釉反光带，尺寸够在远镜头读形
                if s['prefix']=='ice' and .18<u<.68 and min(i,n-1-i)<1.+3.4*sin(pi*u)**2:
                    c='Cyan'   # 窄边凝霜随冰壳曲度收尾，不盖住暖端盖和深色腹
                obj.patch([out[j][i],out[j][i+1],out[j+1][i+1],out[j+1][i]],c,True)
                obj.patch([inset[j][i],inset[j+1][i],inset[j+1][i+1],inset[j][i+1]],s['inside'],True)
            for i in (0,n):
                quad=[out[j][i],inset[j][i],inset[j+1][i],out[j+1][i]]
                obj.patch(quad if i==n else quad[::-1],s['rim'],True)
        for j in (0,vsteps):
            for i in range(n):
                quad=[out[j][i],out[j][i+1],inset[j][i+1],inset[j][i]]
                obj.patch(quad if j else quad[::-1],s['rim'],True)

    if not deployed:
        z=s['petals'][-1][1]-.016
        obj.loft([ring(s, r, z+d, n=44, deform=.2)
                  for d,r in [(-.048,.052),(-.029,.069),(.002,.073),(.024,.052),(.027,.039)]],
                 [s['rim'],s['crest'],s['crest'],s['crest']], 'Ink', s['crest'])


def form(name, s, opened):
    mesh=Sculpture('Supply'+name+('Release' if opened else 'Seal'))
    vessel(mesh,s)
    closed_lid(mesh,s,opened)
    return mesh


def fit(s, ready, opened):
    """一套同比缩放，用既有三个闭合碰撞尺寸约束两态；检查每个实战 yaw。"""
    lx,ly,lz=s['limits']
    sx=1.
    for a in s['yaw']:
        a=radians(a)
        x=max(abs(x*cos(a)-y*sin(a)) for x,y,z in ready.vertices)
        y=max(abs(x*sin(a)+y*cos(a)) for x,y,z in ready.vertices)
        sx=min(sx,(lx-.016)/x,(ly-.016)/y)
    lo=min(v[2] for v in ready.vertices)
    sz=min(1.,(lz-.015)/(max(v[2] for v in ready.vertices)-lo))
    for mesh in (ready,opened):
        mesh.vertices=[(x*sx,y*sx,z*sz) for x,y,z in mesh.vertices]
    checks={}
    for a in s['yaw']:
        b=radians(a)
        def box(vs):
            return [round(max(abs(x*cos(b)-y*sin(b)) for x,y,z in vs),4),
                    round(max(abs(x*sin(b)+y*cos(b)) for x,y,z in vs),4),
                    round(max(v[2] for v in vs)-min(v[2] for v in vs),4)]
        r=box(ready.vertices); o=box(opened.vertices)
        assert r[0]<lx and r[1]<ly and r[2]<lz,(a,r,s['limits'])
        assert o[0]<=lx+.025 and o[1]<=ly+.025,(a,o,s['limits'])
        checks[str(a)]=dict(ready=r,release=o)
    return checks


def guid(path):
    match=re.search(r'^guid: (\w+)',path.read_text(encoding='utf8'),re.M)
    if not match:
        raise ValueError(path)
    return match[1]


def identity(name):
    return uuid.uuid5(uuid.NAMESPACE_URL,'checkers-brawl/sealed-supply/'+name).hex


def file_with(path, contents):
    path.write_text('\n'.join(line.rstrip() for line in contents.splitlines())+'\n',encoding='utf8',newline='\n')


def write_model_assets(obj):
    name=obj.name
    model=MODEL/(name+'.fbx')
    export_fbx([obj],model,bake_space_transform=True)
    fid=identity(name+'/model')
    pid=identity(name+'/prefab')
    imp=(MODEL/'CloudBudReady.fbx.meta').read_text(encoding='utf8').replace(MODEL_GUID,fid)
    file_with(model.with_suffix('.fbx.meta'),imp)
    source=(PREFAB/'CloudBudReady.prefab').read_text(encoding='utf8').replace(MODEL_GUID,fid).replace('CloudBudReady',name)
    insert=source.index('    - target: {fileID: '+str(RENDERER))
    past=source.index('    - target: {fileID: 919132149155446097',insert)
    patches=''
    mids=[]
    for i,m in enumerate(obj.data.materials):
        mat_id=guid(MAT/(m.name+'.mat.meta'))
        mids.append(m.name)
        patches+=f'    - target: {{fileID: {RENDERER}, guid: {fid}, type: 3}}\n'
        patches+=f'      propertyPath: m_Materials.Array.data[{i}]\n      value: \n'
        patches+=f'      objectReference: {{fileID: 2100000, guid: {mat_id}, type: 2}}\n'
    file_with(PREFAB/(name+'.prefab'),source[:insert]+patches+source[past:])
    file_with(PREFAB/(name+'.prefab.meta'),f'fileFormatVersion: 2\nguid: {pid}\nPrefabImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    return pid,mids


def render(objects):
    scene=bpy.context.scene
    scene.render.engine='BLENDER_WORKBENCH'
    scene.render.image_settings.file_format='PNG'
    scene.view_settings.view_transform='Standard'
    scene.display.render_aa='8'
    sh=scene.display.shading
    sh.light='STUDIO'
    sh.color_type='MATERIAL'
    sh.studiolight_rotate_z=.36
    sh.show_object_outline=True
    sh.object_outline_color=(.032,.039,.055)
    sh.show_shadows=True
    sh.show_cavity=True
    sh.cavity_type='WORLD'
    sh.cavity_ridge_factor=1.02
    sh.cavity_valley_factor=1.0
    sh.background_type='WORLD'
    scene.world=bpy.data.worlds.new('Slate');scene.world.color=(.083,.110,.153)
    bpy.ops.object.camera_add()
    cam=bpy.context.object
    scene.camera=cam
    cam.data.type='ORTHO'
    v=Vector((.292,-.815,.500)).normalized()
    rot=(-v).to_track_quat('-Z','Y')
    cam.rotation_euler=rot.to_euler()
    right=rot @ Vector((1,0,0))
    away=Vector((-v.x,-v.y,0)).normalized()
    def shot(name, center, scale, w, h):
        cam.location=Vector(center)+v*12
        cam.data.ortho_scale=scale
        scene.render.resolution_x=w
        scene.render.resolution_y=h
        scene.render.resolution_percentage=100
        scene.render.filepath=str(OUT/(name+'.png'))
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)
    for i,o in enumerate(objects):
        o.location=right*((i//2-1)*2.25)+away*((.5-i%2)*2.85)
    shot('forms',Vector((0,0,.40)),7.5,1100,760)
    ready=objects[::2]
    def stage(name, color, scale):
        mats=colors()
        stage=bpy.data.materials.new('Comparison floor')
        stage.diffuse_color=(*color,1)
        bpy.ops.mesh.primitive_plane_add(size=250,location=(0,0,-.013))
        floor=bpy.context.object
        floor.data.materials.append(stage)
        for i,o in enumerate(objects):
            o.hide_render=o not in ready
            o.location=right*((i//2-1)*2.25)
        shot(name,Vector((0,0,.38)),scale,900,410)
        bpy.data.objects.remove(floor,do_unlink=True)
    # 等效游戏艺术密度为 36 px/m；另保留同缩尺暗底与亮底，不冒称 Unity 实拍。
    stage('contrast-light',(.68,.66,.55),25.0)
    stage('contrast-dark',(.10,.14,.18),25.0)
    for i,o in enumerate(objects):
        o.hide_render=False
        o.location=right*((i//2-1)*2.25)+away*((.5-i%2)*2.85)
    cam.location=Vector((0,0,.40))+v*12
    cam.data.ortho_scale=7.5
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'live-supply-source.blend'),compress=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    OUT.mkdir(parents=True,exist_ok=True)
    mats=colors()
    preview=[]
    rows={}
    art=LIVE.read_text(encoding='utf8')
    for name,s in FORMS.items():
        both=[form(name,s,False),form(name,s,True)]
        boxes=fit(s,*both)
        rows[name]=dict(bounds=boxes,variants={})
        for i,shape in enumerate(both):
            obj=shape.mesh(mats)
            pid,slots=write_model_assets(obj)
            field=s['prefix']+('Ready' if i==0 else 'Triggered')
            art=re.sub(rf'^  {field}:.*$', f'  {field}: {{fileID: {PREFAB_GO}, guid: {pid}, type: 3}}',art, count=1,flags=re.M)
            rows[name]['variants'][obj.name]=dict(triangles=len(obj.data.loop_triangles),materials=slots)
            preview.append(obj)
        print('SUPPLY',name,rows[name],flush=True)
    file_with(LIVE,art)
    file_with(OUT/'bounds.json',json.dumps(rows,indent=2,ensure_ascii=False)+'\n')
    render(preview)

if __name__=='__main__':
    main()
