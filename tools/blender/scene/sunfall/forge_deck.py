"""冷却中的玄武岩：各块顶面与关卡数据共用一条轮廓。"""
from layout import *
from random import Random
rng=Random(834337)


def rock(key,x,y,h,r,s=1,lean=0,angle=None,bottom=None):
    a=rng.uniform(-.3,.3) if angle is None else angle
    p=circle(x,y,r,6,a,s)
    base=SEA-.9 if bottom is None else bottom
    relief=min(.18*r,(h-base)*.225)
    q=shift(scale(p,rng.uniform(1.04,1.16)),lean,-.1*lean)
    capline=scale(p,rng.uniform(.83,.95))
    loft(key,[hloop(q,base),hloop(p,h-relief),hloop(capline,h)],[DARK,DARK],DARK)


def fissure(x,y,length,a,width,c,z,n=6):
    """熔蚀脉：从石边朝内分叉，末端自然消失。"""
    last=None
    for j in range(n+1):
        thickness=max(.001,width*(1-j/(n+.1)))
        dx,dy=-sin(a)*thickness,cos(a)*thickness
        p=(x-dx,y-dy,z);q=(x+dx,y+dy,z)
        if last is not None:
            face(c,[last[0],p,q,last[1]],GLOW)
        last=p,q
        x+=cos(a)*length/n
        y+=sin(a)*length/n
        a+=rng.uniform(-.62,.62)
        if j==1 and n>3:
            fissure(x,y,length*.41,a+rng.choice([-1,1])*.88,width*.42,c,z+.001,3)


def bridge(d):
    # 源自地热格的 AnvilBridge：单块通长黑钢，上下各一圈 14 cm 倒角。
    # 沿两端岩柱高差锻成一整片斜面，不在外面另贴一层遮挡边光的栈板。
    p=d.points
    x,y=centroid(p)
    a=atan2(p[1][1]-p[0][1],p[1][0]-p[0][0])
    dims=[rotate(u-x,v-y,-a) for u,v in p]
    w=max(u for u,v in dims)*2
    h=max(v for u,v in dims)*2
    banks={q.id:q.z for q in platforms if q.id in ('Prong','Lip')}
    slope=(banks['Prong']-banks['Lip'])/w
    def profile(loop,depth):
        return [(u,v,d.z-depth+slope*rotate(u-x,v-y,-a)[0]) for u,v in loop]
    bevel=.14
    inner=box(x,y,w-2*bevel,h-2*bevel,bevel*.65,a)
    loft(FLOOR+d.id,[profile(inner,.50),profile(p,.50-bevel),
                     profile(p,bevel),profile(inner,0)],[IRON],IRON,IRON)


def body(d):
    x,y=centroid(d.points)
    z,k,p,t=d.z,FLOOR+d.id,d.points,d.style
    if t=='bridge':
        bridge(d)
        return
    if t in ('column','tor'):
        slope=.17 if t=='column' else .115
        base=scale(p,1.16)
        loft(k,[hloop(base,SEA-.75),hloop(scale(p,1.09),z-slope),hloop(p,z)],[DARK,DARK],DARK)
        if t=='tor': return
    else:
        # 沿原板裂隙剥落的大面积横切面，既非平砌拼砖，也不是重复的等大圆台。
        base=scale(p,.93)
        toe=scale(p,1.023)
        loft(k,[hloop(base,SEA-.75),hloop(scale(p,1.034),z-.64),hloop(toe,z-.19),hloop(p,z)],
             [DARK,DARK,DARK],DARK)
    length=0
    for i,a in enumerate(p):
        b=p[(i+1)%len(p)]
        size=hypot(a[0]-b[0],a[1]-b[1])
        n=max(1,round(size/rng.uniform(.94,1.75)))
        for j in range(n):
            f=(j+rng.uniform(.23,.77))/n
            u=a[0]+(b[0]-a[0])*f;v=a[1]+(b[1]-a[1])*f
            if rng.random()>.24:
                r=rng.uniform(.39,.91) if t!='column' else rng.uniform(.26,.51)
                h=z-rng.uniform(.34,min(z+.14,1.92))
                key='Basalt' if rng.random()<.68 else 'Oxide'
                rock(key,u,v,h,r,rng.uniform(.82,1.19),rng.uniform(-.2,.2))
            if size>2 and rng.random()<.35:
                # 岩端裂隙极少保有鲜亮岩浆，其余已成低饱和的冷却灰。
                angle=atan2(y-v,x-u)
                channel='Fissures' if rng.random()<.15 else 'Seams'
                fissure(.965*u+.035*x,.965*v+.035*y,rng.uniform(.54,1.49),angle,
                        rng.uniform(.034,.102),channel,z+.012,5)
            length+=size/n
    if t!='column':
        for j in range(int(length*.19)):
            a,b=rng.sample(p,2)
            u=x*.34+a[0]*.47+b[0]*.19
            v=y*.34+a[1]*.47+b[1]*.19
            if min(hypot(u-ux,v-uy) for _,ux,uy in crews)<1.35:continue
            r=rng.uniform(.074,.25)
            for q in range(3):
                px=u+rng.uniform(-.33,.33);py=v+rng.uniform(-.25,.25)
                rock('Scoria',px,py,z+r*.47,r,.67,0,None,z-.06)
                r*=.62
