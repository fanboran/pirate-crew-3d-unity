"""冰架的显示雕塑。产出毫米级连续雪檐与厘米级曲面，碰撞另保留原坐标。

立面没有四边形材质交错。山冰、厚雪与冻湖使用不同的剖面数学，色层取连续的冰体位置。
"""
from math import sin, cos, tau, pi, ceil, atan2
from craft import Form, mat
from craft import V, Z
import bmesh
from mathutils.geometry import delaunay_2d_cdt

from snowpack import top


def mix(a,b,t):
    return a + (b - a)*t


def ease(x):
    x=max(0,min(1,x))
    return x*x*(3-2*x)


def smooth_profile(stops,t):
    """插值连续斜率。宽肩、鼓起、回缩各自有长度，避免横向台阶。"""
    a=stops[0]
    for i,b in enumerate(stops[1:]):
        if t <= b[0]:
            dt=b[0]-a[0]
            s=(t-a[0])/dt
            last=stops[max(0,i-1)]
            following=stops[min(len(stops)-1,i+2)]
            m0=(b[1]-last[1])*dt/(b[0]-last[0])
            m1=(following[1]-a[1])*dt/(following[0]-a[0])
            return (2*s**3-3*s*s+1)*a[1]+(s**3-2*s*s+s)*m0+(-2*s**3+3*s*s)*b[1]+(s**3-s*s)*m1
        a=b
    return stops[-1][1]


def contour(points,max_width=.32,target=.175):
    """过每个手画折点的近邻曲线；不删缺口，不做凸包，也不顺便搬动落脚点。"""
    pts=[]
    for i,p in enumerate(points):
        a,b=points[i-1],points[(i+1)%len(points)]
        r=min((a-p).length*.27,(b-p).length*.27,max_width)
        pts.append((p+(a-p).normalized()*r,p+(b-p).normalized()*r))
    result=[]
    for i, (enter,leave) in enumerate(pts):
        # 二次弧控制点是原来的岬尖，长直边在其间顺滑接续。
        steps=max(3,ceil((enter-leave).length/target))
        p=points[i]
        result.extend(enter.lerp(p,k/steps).lerp(p.lerp(leave,k/steps),k/steps) for k in range(steps))
        q=pts[(i+1)%len(pts)][0]
        steps=max(1,ceil((q-leave).length/target))
        result.extend(leave.lerp(q,k/steps) for k in range(steps))
    return result


# 银雾厚冰偏雪岩，青玻山冰往下拧出宽脊，冻湖成扁平冰鳞。高度局部另乘宽度。
PROFILES={
    'Snow':((0,1),(.07,1.022),(.22,.957),(.43,.815),(.64,.637),(.82,.39),(1,.041)),
    'SeaGlass':((0,1),(.08,1.036),(.32,.969),(.52,.875),(.73,.633),(.88,.424),(1,.035)),
    'Lake':((0,1),(.07,1.037),(.22,1.005),(.37,.881),(.55,.742),(.78,.43),(1,.042)),
}


def sculpt(label,centre,walk,rx,rz,seed):
    root=Form()
    material=top(label)
    # 大雪台的深长悬冰和结壳湖冰悬崖比较扁。气候决定轮廓而非统一锥体放缩。
    depth=max(2.1, rx * {'Snow':1.27,'SeaGlass':1.38,'Lake':.95}[material] + .55)
    outline=contour(walk,max_width=.31,target=.16)
    n=len(outline)
    ds=[0]
    for i in range(n):
        ds.append(ds[-1]+(outline[(i+1)%n]-outline[i]).length)
    drift=V((cos(seed*.92),sin(seed*.92),0)) * (.32*rx)
    nSteps=max(23,ceil(depth/.166))
    slopes=PROFILES[material]
    for k in range(nSteps+1):
        t=1-k/nSteps
        gf=smooth_profile(slopes,t)
        lower=(1-t)**.5 * ease(t*4.2)
        points=[]
        for i,q in enumerate(outline):
            theta=tau*ds[i]/ds[-1]
            # 用冰体中心的压缩方向，不沿折点各自的边法线推；后者内凹处会把相邻面扭过来。
            side=q.normalized()
            # 背风沟槽扭成下沉的绳索，两个主涡掠过较细的长冰须。没有面与面颜色轮换。
            ridge=(.46*sin(theta*4 + .7*seed + t*2.7)+.27*sin(theta*9 - t*5.8 + seed*.53)
                   +.19*sin(theta*17 + t*4.4 - seed) + .09*sin(theta*29 - t*10.1 + seed))
            lens=(.48*sin(theta*2 + seed*.7) + .37*sin(theta*5 + 2.7*t - seed)+.15*sin(theta*8-seed*.4))
            scoop=-(max(0,sin(theta*3 + seed+.41*t))**4)*.54
            wind=atan2(q.y,q.x)
            # 每个岛只有一处主劈口和一缕凹进去的流线，避免圆胶块也避免整圈千篇一律。
            inlet=sin(wind + seed*1.19)
            slit=abs(inlet + .24*sin(3.1*t+seed))
            turn=(ease(t*9) - ease((t-.36)*2.05)) * ease((inlet+.66)*1.55)
            gouge=(max(0.0,.52-slit)/.52)**2.5 * turn * .137
            erosional=rx*lower*(.082*ridge + .068*lens + .025*scoop - gouge)
            lean=drift*(t*t*(.59+.4*sin(theta*2+t*.68)))
            thaw=sin(wind*2+.97*seed)*.30+cos(wind*3+.82*seed)*.20
            fold=depth*t + lower*(thaw + .41*sin(theta*3+seed+.72*t)+.25*sin(theta*6-t*3.1))
            # 雪檐贴着平的站立面；倒挂弧形唇的厚度在局部剖面随风变化。
            hem=V((cos(theta*2+seed),sin(theta*2+seed),0))*(.035*ease(t*19)*(1-t))
            component=centre + gf*q + lean + side*erosional + hem - Z*fold
            points.append(component)
        row=root.loop(points)
        if k==0:
            root.face(row[::-1],'Wall')
        else:
            root.skin(prev,row,'Wall')
        prev=row
    upper=[V((q.x,q.y)) for q in outline]
    # 顶上的小三角只用来钉住同一条边法线，内侧仍是严格的平面。
    pts, _, tris, _, _, _=delaunay_2d_cdt(upper,[],[list(range(n))],1,1e-6)
    lookup={tuple(outline[i].xy):row[i] for i in range(n)}
    idx=[]
    for problem in pts:
        key=tuple(problem)
        code=lookup.get(key)
        if code is None:
            nearest=min(range(n),key=lambda k:(outline[k].xy-problem).length_squared)
            if (outline[nearest].xy-problem).length_squared>1e-9:
                code=root.loop([centre+V((problem.x,problem.y,0))])[0]
            else:
                code=row[nearest]
        idx.append(code)
    for tri in tris: root.face([idx[i] for i in tri],material)
    shell=root.finish('Shelf_'+label,centre,smooth=True)
    shell.data.materials.append(mat('Fracture'))
    break_planes(shell, outline, depth, seed, material)
    return shell, outline


def break_planes(shell, outline, depth, seed, material):
    """下方是带高模平整断壁的剪切带，不是贴图的横竖分格。
    刀口由实际平面裁出，不经曲面法线平均，离开切面的有机侧壁仍然连续。
    """
    bm=bmesh.new()
    bm.from_mesh(shell.data)
    planes=[(-1.58+.57*sin(.33+seed*.69), .93 + .19*sin(seed*.72)),
            ( .06+.46*sin(seed*1.4), .85 + .16*cos(seed*2.4)),
            ( 2.03+.72*cos(.71+seed*.56), .78 + .18*sin(seed*3.23)),
            (-2.76+.44*sin(seed*.79), .68 + .16*cos(seed*.55))]
    if depth < 4.5: planes=planes[:2]
    elif material=='Snow': planes=planes[:3]
    cuts=0
    for a, strength in planes:
        wall=V((cos(a),sin(a),0))
        edge=max(p.dot(wall) for p in outline) + .10
        slope=(edge + .24) * strength / (depth*.94)
        normal=(wall - Z*slope).normalized()
        origin=wall*edge
        selected=bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
                                      dist=.00008,plane_co=origin,plane_no=normal,clear_outer=True)
        perimeter=[e for e in selected['geom_cut'] if isinstance(e,bmesh.types.BMEdge) and e.is_valid and e.is_boundary]
        if not perimeter:
            continue
        cut=bmesh.ops.holes_fill(bm,edges=perimeter,sides=0)
        if not cut['faces']:
            raise RuntimeError('冰川真实断壁开口未封：'+shell.name)
        for face in cut['faces']:
            face.smooth=False
            face.material_index=len(shell.data.materials)-1
        for edge in perimeter:
            edge.smooth=False
        cuts+=1
    if cuts < 2: raise RuntimeError('缺少大型剖切面：'+shell.name)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    # 凹岸上的连续斜切有时会把闭壳整体重算法线朝内；闭件用有向体积裁决。
    # 保持原折壁和剪影，正向/深度/描边三条 pass 都可以继续单面绘制。
    if bm.calc_volume(signed=True) < 0:
        bmesh.ops.reverse_faces(bm,faces=list(bm.faces))
    bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>3])
    if bm.calc_volume(signed=True) <= 0 or any(not edge.is_manifold for edge in bm.edges):
        raise ValueError('冰架必须是外朝、闭合的壳：'+shell.name)
    bm.to_mesh(shell.data)
    bm.free()
    shell.data.update()


def icicle(form,start,shaft,radius,phase,lean=V((0,0,0)),colour='Wall'):
    """磨圆的水冰。22 方位 × 24 断面；细长尖端保韧性，不是大菱晶。"""
    for k in range(25):
        t=k/24
        q=start-Z*(shaft*t)+lean*(t**1.6)
        q.x+=radius*sin(phase+t*4.6)*.78*t
        q.y+=radius*cos(phase-t*3.1)*.66*t
        r=radius*max(.035, (1-t)**1.2 + sin(t*3.5)*.3)
        row=form.loop(q+V((r*cos(i*tau/22),r*(.80+.12*sin(phase+t*2))*sin(i*tau/22),
            radius*.18*sin(i*tau/11+phase)*sin(t*pi))) for i in range(22))
        if k==0: form.face(row[::-1],colour)
        else: form.skin(prev,row,colour)
        prev=row
    form.face(row,colour)
