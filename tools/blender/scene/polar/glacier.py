"""冰川的折岸、风蚀沟、冰塔、海蓝冰柱与雪纹；顶面和侧壁共一条边。"""
from math import sin, cos, tau, pi, radians, atan2
from random import Random

from craft import Form, V, X, Y, Z
from charted_ice import FLOES, coast
import snowpack

# 故意留出两端不同的弱侧。高的冰塔挡抛物线，矮的冰坎可以翻上去。
SERACS = {
    'Meridian': [(-2.67,1.82,1.5,1.7, -28),(1.8,-2.15,.85,1.25,20)],
    'Sextant':  [(2.24,1.6,1.8,1.65,28),(-1.9,-2.0,.88,1.20,-25)],
    'RedShift': [(-2.66,2.62,2.4,2.2,38),(2,2.74,1.18,1.6,-40)],
    'BlueShift':[(2.65,1.55,2.7,2.2,-17),(-2.2,1.5,1.3,1.45,35)],
    'Sunset':   [(.55,-2.32,1.25,1.6,7)],
    'Moonrise': [(-1.05,-2.76,1.25,1.7,-42)],
    'Perihelion':[(-1.35,1.42,1.35,1.65,32)],
    'Aphelion': [(-1.65,1.21,1.36,1.48,35)],
    'Astrolabe':[(-3.5,1.65,1.82,2.1,60),(3.45,-1.73,1.0,2.25,53)],
    'Vale':     [(-2.83,1.86,1.05,1.8,-30)],
    'Sound':    [(2.95,2.48,1.2,1.84,25)],
    'Crown':    [(-4.26,.18,1.85,1.70,30),(3.73,-.81,1.55,1.65,27)],
}


def buttress(m, position, width, high, angle, seed):
    """雪顶错断的斜冰塔，断开的矮肩也可站。"""
    base=V(position)
    u=V((cos(angle),sin(angle),0))
    v=Z.cross(u)
    poly=[(-.6,-.13),(-.3,-.35),(.18,-.37),(.50,-.27),(.56,.21),(.25,.31),(-.40,.22)]
    for i,(h,r,c) in enumerate([(-.24,1.06,'Deep'),(.29,1.08,'Wall'),(.80,.91,'Wall'),(.93,.95,'Cornice'),(1,.84,'Snow')]):
        row=m.loop(base+(u*x+v*y)*width*r + u*h*.19+v*h*.12+
                   Z*(h*high+(.05*sin(i+seed+x*7) if i<4 else 0)) for x,y in poly)
        if i==0: m.face(row[::-1],c)
        else: m.skin(prev,row,c)
        prev=row
    m.face(prev,'Snow')


def shelf(label,spec):
    x,z,y,rx,rz,heading,_,seed=spec
    p=V((x,z,y))
    rand=Random(701+seed)
    rng=rand.uniform
    ring=[V((u,w,y))-p for u,w in coast(spec)]
    core=Form()
    large=rx>3
    cliff=rx*.41 + .22
    keel=rx*.89
    drift=V((cos(seed),sin(seed),0))*(.27*rx)
    # 并非圆柱分层：沿折口不同相位扭斜，背风的冰面有露出和下垂的雪唇。
    for k,(size,desc,rough,shift,layer) in enumerate([
            (.16,cliff+keel,.32,1,'Keel'),(.58,cliff+keel*.45,.44,.47,'Keel'),
            (.86,cliff,.28,.21,'Deep'),(.965,cliff*.43,.12,.06,'Wall'),
            (1.015,.25,.078,0,'Wall'),(1,.09,.028,0,'Cornice'),(1,0,0,0,'Snow')]):
        coords=[]
        for i,q in enumerate(ring):
            a=tau*i/len(ring)
            dz=rough*(sin(3*a+seed+k*.6)+.41*sin(7*a-k)+.45*cos(a+seed))
            noise=.078*max(0,1-k/4)*sin(k+seed+3.3*i)
            if k==0: dz*=.6
            if k==4: dz=min(dz,.10)
            coords.append(p+q*(size+noise)+drift*shift+Z*(-desc+dz))
        row=core.loop(coords)
        if k==0:
            tip=core.loop([p+drift-Z*(cliff+keel+.48)])[0]
            for i,a in enumerate(row): core.face([a,row[i-1],tip],'Keel')
        else:
            def tone(i):
                if k==2 and cos(i*.6+seed)>.49:return 'Wall'
                if k==3 and sin(i*.84+seed)>.32:return 'Deep'
                if k==5 and cos(i*.46+seed)>.38:return 'Snow'
                return layer
            core.skin(prev,row,tone)
        prev=row
    # 裂岸有回折；按非凸多边形切耳，保留实打实的缺口。
    core.face(row,snowpack.top(label))
    snowpack.blanket(label,p,ring)
    # 视觉与碰撞同源，局部矮坎和高台都保留平顶。
    for dx,dz,h,w,yaw in SERACS.get(label,[]):
        at=p+V((dx,dz,0))
        buttress(core,at,w,h,radians(yaw),seed)
        if h>1.5:
            side=V((cos(radians(yaw)),sin(radians(yaw)),0))
            buttress(core,at+side*(.43*w)+Z.cross(side)*.25,w*.74,h*.55,radians(yaw-25),seed+.8)
    core.finish('Shelf_'+label,p)
    ribs=Form()
    for i,d in enumerate(ring):
        q=p+d
        if i%3==1:
            h=rng(.48,1.26)*cliff
            a=atan2(d.y,d.x)
            bottom=q-d*.11-Z*(h+.35)
            ribs.lathe(bottom,[
                (-h*rng(.25,.75),.028,'Deep',tuple(d*-.08)),
                (-h*.10,rng(.13,.32),'Deep'),
                (h*.49, rng(.19,.38),'Wall',tuple(d*.06)),
                (h, .16,'Wall',tuple(d*.108))],5,a)
        if i%7==0:
            for j in range(4 if large else 2):
                s=j*.16
                corner=p+(ring[i-1]*s+d*(1-s))*1.006-Z*.16
                length=rng(.24,1.02)*(1.2 if large else .8)
                ribs.lathe(corner,[(-length,.008,'Wall'),(-length*.26,.074,'Glass'),(0,.11,'Cornice')],5,.2*j)
        if large and i%8==0:
            anchor=p+d*.46-Z*(cliff+.38*keel)
            ribs.gem(anchor,.69,keel*1.42, 'Deep',lean=(.3,-.52),n=5)
    if any(vertex[2] >= y for vertex in ribs.v): raise ValueError('冰肋穿过雪檐：'+label)
    ribs.finish('Ribs_'+label,p)
    # 高脊下缘的斜向冰川瀑布：冰笋成簇从横岩下垂，总在可站区域下面。
    if label in ('Crown','Meridian','Sextant','BlueShift','EastSpur','RedShift','Sound'):
        falls=Form()
        axis = -1 if label in ('RedShift','Crown','Meridian') else 1
        for i,d in enumerate(ring):
            if d.y > -rz*.48 or (d.x * axis > rx*.23): continue
            for j in range(3):
                q=d.lerp(ring[i-1],j*.28+.08)
                color='Wall' if j==0 else ('Glass' if (i+j)%4==0 else 'Deep')
                start=p+q*.98-Z*rng(.16,.31)
                shaft=rng(.46,1.55)*cliff
                t=V((.26*shaft*axis, .11*shaft,0))
                w=rng(.09,.24)
                falls.lathe(start,[(-shaft,.012,'Deep',t),(-shaft*.63,w*.58,color,t*.47),
                                   (-.35,w,'Wall'),(-.01,w*.79,'Cornice')],5,i*.1)
        falls.finish('Cascade_'+label,p)
    # 丝状风痕沿盛行风向卷成小窝，边缘露出青蓝色老冰。
    inks=Form()
    if snowpack.top(label)=='Snow': p.z += .062
    for i,d in enumerate(ring):
        if i%4!=2: continue
        n=len(ring)
        strip=[]
        for f in [.41,.74,.92]:
            path=[]
            for j in range(-2,3):
                radius=.97-(1-abs(j)*.36)*f*rng(.11,.29)
                path.append(p+ring[(i+j)%n]*radius+Z*(.006+f*.012))
            strip.append(inks.loop(path))
        for j in range(2):
            for k in range(4):
                # 必须法线朝上，即外圈在前；收边用尖细的风痕截断。
                a,b=strip[j],strip[j+1]
                inks.face([a[k],a[k+1],b[k+1],b[k]],'Rime' if j else 'Cornice')
    for i in range(int(rx*4)):
        d=ring[rand.randrange(len(ring))]
        a=p+d*rng(.38,.78)+Z*.023
        if label=='Astrolabe' and (p-a).length < 3.6:continue
        inks.fleck(a,rng(.14,.67),rng(.05,.17),.2+rng(-.18,.18),'Rime' if i%5 else 'Cornice')
    inks.finish('Sastrugi_'+label,p,open_face=True)


def drift():
    """雪檐以下的远景薄云与冰屑，永远在落水线下，避让正面的跳跃空间。"""
    import bpy, bmesh
    r=Random(4213)
    piles=[(-29,8,-4,1.65),(-14,18,-7,1.43),(12,19,-5,1.34),(25,10,-6,1.38),
           (21,-8,-5,1.18),(-14,-1,-6,1.3),(-26,-5,-4,1.66),(-4,17,-4,1.20),
           (-17,-15,-4,1.3),(7,-13,-4,1.61),(2,-16,-4,1.05)]
    for idx,(x,y,z,s) in enumerate(piles):
        cloud=Form()
        for k in range(9):
            offset=V((x+(k-4)*s*.56,y+r.uniform(-.76,.76)*s,z+r.uniform(-.25,.25)*s))
            bm=bmesh.new()
            bmesh.ops.create_icosphere(bm,subdivisions=2,radius=1)
            bm.verts.index_update()
            size=s*r.uniform(.49,.94)*(1.3-.115*abs(k-4))
            vertices=cloud.loop(offset+V((v.co.x*1.65,v.co.y,max(v.co.z*.56,-.18)+.13*sin(k+v.co.x*3)))*size for v in bm.verts)
            for f in bm.faces:
                cloud.face([vertices[v.index] for v in f.verts],'Cloud' if f.calc_center_median().z>.26 else 'Shade')
            bm.free()
        cloud.finish('Mist_'+str(idx),(x,y,z),smooth=True)
    for k in range(6):
        shard=Form()
        for j in range(10):
            a=tau*(k+j*.1)/6
            x=cos(a)*r.uniform(21,29)
            y=sin(a)*r.uniform(14,19)
            # 冰川剥落的侧片被冰流磨扁，背光，远看不能当作新落点。
            radius = r.uniform(.21,.84)
            shard.lathe((x,y,r.uniform(-5.6,-2.4)),[
                (-.48,radius*.53,'Keel',(.11,.07,0)),(-.13,radius,'Deep'),
                (.08,radius*.91,'Deep'),(.14,radius*.78,'FarBlue')],5,r.random())
        shard.finish('Calves_'+str(k))
