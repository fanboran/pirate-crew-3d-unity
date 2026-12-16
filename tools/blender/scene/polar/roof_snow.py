"""固定种子的离线屋顶积雪模拟：降落通量 + 上风遮蔽 + 重力侧流。

在真实屋面米制高度场里守恒转移雪深；跨檐流走的雪从屋顶移除。模拟不是全尺度颗粒动力学，
而是离散厚度场。仅把剩余厚度超过 1.4 厘米的区域网格化，薄处的 UV 传入材质混合。
"""
from math import cos,sin,sqrt,exp,pi
from random import Random

from craft import Form,V,Z
from ice_sculpt import icicle


def melt_cap(slope, pockets):
    return .043 + .46 * exp(-max(0,slope-.59)*4.0) + .053*pockets


def deposit(name, origin, u, n, width, span, height, crest, seed, sample):
    # 两坡计算在同一张图，包括屋脊两边的风影，而不是先给一侧画白边。
    along, across = 65,49
    ax=(width+.96)/(along-1)
    az=(span*1.08+.82)/(across-1)
    point=[]
    for j in range(across):
        side=-1 if j < across//2 else 1
        r=abs(2*j/(across-1)-1)
        for i in range(along):
            point.append(sample(origin,u,n,width,span,height,crest,side,i/(along-1),r))
    total=len(point)
    weather=Random(int(seed*84103+80012))
    height0=[p.z for p in point]
    mass=[0.0]*total
    coords=[]
    down=[]
    uplift=[]
    windshadow=[]
    slopes=[]
    for j in range(across):
        v=j/(across-1)
        for i in range(along):
            t=i/(along-1)
            k=i+along*j
            s0=(height0[min(i+1,along-1)+j*along]-height0[max(i-1,0)+j*along])/ (2*ax)
            s1=(height0[i+min(j+1,across-1)*along]-height0[i+max(j-1,0)*along])/ (2*az)
            grade=sqrt(s0*s0+s1*s1)
            slopes.append(grade)
            # 取沿屋面的有限上风探点，屋脊挡掉斜来的风雪；竖直份额仍能落到背风面。
            shadow=0.0
            wind=1 if seed%2 > .88 else -1
            for hop in (3,7,12,17):
                l=max(0,min(across-1,j+wind*hop))
                x=max(0,min(along-1,i-hop//4))
                delta=height0[x+l*along]-height0[k]
                if delta > (hop*az)*.51 + .074: shadow+=.20
            windshadow.append(shadow)
            uplift.append(1/sqrt(1+grade*grade))
            pool=(.38*sin(t*9.3 + seed) + .28*cos(v*7.38 + 4.8*t) + .22*sin(t*24+v*16.3+seed)
                  + .12*sin(t*35-v*20.8))
            coords.append(pool)
            adj=[]
            for dx,dz,d in [(1,0,ax),(-1,0,ax),(0,1,az),(0,-1,az),
                             (1,1,ax+az),(-1,1,ax+az),(1,-1,ax+az),(-1,-1,ax+az)]:
                x,z=i+dx,j+dz
                # 屋外不补邻居；临近檐口而且瓦向外倾的槽可以滑出边界。
                if 0 <= x < along and 0 <= z < across:
                    adj.append((x+z*along,d))
            down.append(adj)
    archived=0.; shed=0.; blown=0.
    for step in range(66):
        if step<46:
            for k in range(total):
                t=coords[k]
                # 重力分量 + 毫米级随机通量，背风不是“给一个漂亮白遮罩”。
                windability=.44 + .51*max(-.63,t) + .74*windshadow[k]
                depth=(.0031 + .0062*weather.random())*uplift[k]*windability
                mass[k]+=depth
                archived+=depth
        nextmass=mass[:]
        for k,d in enumerate(mass):
            if d<.003:continue
            j,i=divmod(k,along)
            windLoss=.095*max(0,.51-windshadow[k])*max(.0,.35 - coords[k])*(.53+.24*sin(step*.18))
            loft=d*windLoss
            nextmass[k]-=loft
            blown+=loft
            if d<.022:continue
            surface=height0[k]+d
            friction=.48 + max(0,coords[k])*.24 + min(.18,d*.95)
            greatest=friction
            low=-2
            for q,stepLen in down[k]:
                slope=(surface-height0[q]-mass[q])/stepLen
                if slope>greatest:greatest,low=slope,q
            if j in (0,across-1):
                upslope=i+(1 if j==0 else across-2)*along
                if (height0[upslope]-height0[k])/az>.28:
                    greatest,low=max(greatest,.87+slopes[k]*.53),-1
            if low==-2:continue
            take=max(0,d-melt_cap(slopes[k],coords[k]))*.24 + min(.077,d*.48)*min(1,(greatest-friction)*.66)
            nextmass[k]-=take
            if low<0:shed+=take
            else:nextmass[low]+=take
        # 悬挑雪唇承重有限；高于滞留深度的湿雪丧失支承并沿屋檐落下。
        for k,val in enumerate(nextmass):
            hold=.084 + .268*uplift[k] + .051*windshadow[k]
            if val>hold:
                shed+=val-hold
                nextmass[k]=hold
        mass=nextmass
    if abs(sum(mass)+shed+blown-archived)>.005:
        raise ValueError('屋坡雪的厚度交换不守恒 '+name)
    threshold=.014
    f=Form()
    weights={}
    seen={}
    def emit(triangle):
        poly=list(zip((point[i] for i in triangle),(mass[i] for i in triangle)))
        cropped=[]
        for i,(p,val) in enumerate(poly):
            prev,z=poly[i-1]
            if (val>threshold)!=(z>threshold):
                cropped.append((prev.lerp(p,(threshold-z)/(val-z)),threshold))
            if val>threshold:
                cropped.append((p,val))
        if len(cropped)<3:return
        face=[]
        for p,val in cropped:
            top=p+Z*val
            k=tuple(round(q,5) for q in top)
            if k not in seen:
                seen[k]=f.loop([top])[0]
                weights[tuple(round(a,5) for a in top-origin)]=val
            face.append(seen[k])
        if len(set(face))<3:return
        a,b,c=(V(f.v[face[i]]) for i in range(3))
        if (b-a).cross(c-a).z<0: face.reverse()
        f.face(face,'RoofDrift')
    for j in range(across-1):
        for i in range(along-1):
            k=i+j*along
            emit((k,k+1,k+along+1))
            emit((k,k+along+1,k+along))
    obj=f.finish('RoofDrift_'+name,origin,open_face=True,smooth=True)
    if not obj: raise ValueError('没有屋顶积雪可烘：'+name)
    uv=obj.data.uv_layers.new(name='UVMap')
    for loop in obj.data.loops:
        p=obj.data.vertices[loop.vertex_index].co
        k=tuple(round(a,5) for a in p)
        uv.data[loop.index].uv=(weights.get(k,.071), 0)
    glacial=Form()
    for side,j in ((-1,1),(1,across-2)):
        for i in range(7,along-7,7):
            k=i+j*along
            if mass[k]<.065 or mass[k-1]<.043:continue
            if weather.random()<.27:continue
            t=i/(along-1)
            root=sample(origin,u,n,width,span,height,crest,side,t,.991)-Z*.12
            icicle(glacial,root,min(.44,mass[k]*1.8),.024+mass[k]*.09,seed+t, n*.083*side,'Wall')
    glacial.finish('EaveIce_'+name,origin,smooth=True)
    print('ROOF_FALL',name, 'kept %.3f / shed %.3f / wind %.3f m3; depth %.3f m' %
          (sum(mass)*ax*az,shed*ax*az,blown*ax*az,max(mass)))
