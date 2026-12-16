"""软化雪盖与雕刻冰面的边缘；功能物的撞模沿用进工序前的原网格。"""
from math import radians

import bpy


def lighting_shell(obj, amount, angle, segments=5):
    # 磨圆冰体保留平的建筑表面，灯光法线不沿对角三角面蹦变。
    smooth=obj.modifiers.new('Ice lapped edges','BEVEL')
    smooth.width=amount
    smooth.segments=segments
    smooth.limit_method='ANGLE'
    smooth.angle_limit=radians(angle)
    smooth.loop_slide=True
    smooth.use_clamp_overlap=True
    smooth.harden_normals=True
    normals=obj.modifiers.new('Broad surface normals','WEIGHTED_NORMAL')
    normals.weight=40
    normals.keep_sharp=True
    for f in obj.data.polygons:
        f.use_smooth=True


def round_shapes():
    for obj in list(bpy.context.scene.objects):
        name=obj.name
        if not name.startswith(('Bastion_','Brickwork_','Tropic','Heart','Spin_','Beacon_','PennonPole_','Calves_')):
            continue
        if name.startswith('Bastion_') or name=='Tropic':
            proxy=obj.copy()
            proxy.data=obj.data.copy()
            proxy.name='Collision_'+name
            proxy.data.name=proxy.name+'_Mesh'
            bpy.context.scene.collection.objects.link(proxy)
        if name.startswith('Calves_'):
            lighting_shell(obj,.09,23,5)
        elif name.startswith('Brickwork_'):
            # 砖缝应读得出来，保留真实分块，只磨单块的薄冰封边。
            lighting_shell(obj,.022,27,4)
        elif name.startswith(('Tropic','Heart','Spin_','Beacon_','PennonPole_')):
            lighting_shell(obj,.028,25,4)
        elif 'Chalet' in name or 'SnowHouse' in name:
            # 屋脊、穹顶和雪层原先就是连续高密度曲面。矩形木线只需小圆角，
            # 不把每一块雪砖门窗都铺六圈倒角交给实战深度/阴影反复绘制。
            lighting_shell(obj,.12,34,3)
        else:
            # 保留倒角宽度、宽面法线和原模型的架构，不从现役关移除细节或改低模风格。
            lighting_shell(obj,.078,35,2)
