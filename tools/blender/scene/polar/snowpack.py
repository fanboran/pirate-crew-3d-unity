"""极地积雪表皮。碰撞保留原冰架，细分仅提供表面压痕（脚下最多 7 厘米）。"""
import math
from mathutils import Vector
from mathutils.geometry import delaunay_2d_cdt
from craft import Form
from charted_ice import SIZE

# 分叉冰川上游是裂蓝多棱冰，下游是较平整的湖冰。其余为厚雪。
GLASS = {'WestSpur', 'Meridian', 'BlueShift', 'Aphelion', 'Key'}
LAKES = {'Dawn', 'Astrolabe', 'WinterStar', 'Dusk'}


def top(name):
    return 'SeaGlass' if name in GLASS else ('Lake' if name in LAKES else 'Snow')


def blanket(name, centre, rim):
    """裁在手绘雪檐以内的细分三角格，不影响原来经 PhysX 验证的地形和净空。"""
    if top(name) != 'Snow':
        return
    pitch = .157
    vs = []
    for i,corner in enumerate(rim):
        end = rim[(i+1) % len(rim)]
        n = max(1,math.ceil((end-corner).length / pitch))
        for j in range(n):
            vs.append(corner.lerp(end,j/n).xy)
    n = len(vs)
    xmin, xmax = min(p.x for p in vs), max(p.x for p in vs)
    ymin, ymax = min(p.y for p in vs), max(p.y for p in vs)
    for j in range(math.ceil((ymax-ymin)/pitch)):
        for i in range(math.ceil((xmax-xmin)/pitch)):
            vs.append(Vector((xmin + pitch*(i+.25+.5*(j%2)), ymin + pitch*(j+.44))))
    pts,_,tris,_,_,_ = delaunay_2d_cdt(vs, [], [list(range(n))], 1, 1e-5)
    if not tris: raise ValueError('无有效雪面 '+name)
    cap = Form()
    used = sorted(set(k for tri in tris for k in tri))
    index = {k:i for i,k in enumerate(used)}
    cap.loop((centre.x+pts[i].x, centre.y+pts[i].y, centre.z+.008) for i in used)
    for tri in tris:
        cap.face([index[i] for i in tri], 'Powder')
    obj = cap.finish('Powder_'+name,centre,open_face=True,smooth=True)
    mesh = obj.data
    if any(p.normal.z < .98 for p in mesh.polygons): raise ValueError('雪面法线反向 '+name)
    uv = mesh.uv_layers.new(name='UVMap')
    for loop in mesh.loops:
        p = mesh.vertices[loop.vertex_index].co + centre
        uv.data[loop.index].uv=(.5 + p.x/SIZE[0], .5 + p.y/SIZE[1])
    print('POWDER', name, len(mesh.vertices),'verts',len(tris),'tris')
