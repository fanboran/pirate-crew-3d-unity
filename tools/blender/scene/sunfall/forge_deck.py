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
    # 仅剩的一跨铁砧桥：磨损黑钢，两个浅色桥头。栈板和铆钉不参与落地。
    p,z=d.points,d.z
    x,y=centroid(p)
    slab(FLOOR+d.id,p,z-.38,z,IRON)
    a=.128
    def point(u,v):
        i,j=rotate(u,v,a)
        return x+i,y+j
    for j in range(-8,9):
        u,v=point(.598*j,0)
        cap('BridgeInsets',box(u,v,.51,1.53,.073,a),z+.018,IRON)
        for s in (-1,1):
            u,v=point(.598*j,s*.67)
            cap('AmberPipe',circle(u,v,.047,6),z+.028,GLOW)
    for s in (-1,1):
        start,end=point(-5.48,.88*s),point(5.48,.88*s)
        beam('BridgeLugs',(*start,z-.28),(*end,z-.28),.145,IRON,8)
        for u in [-5.17,-3,3,5.17]:
            px,py=point(u,s*.87)
            slab('AmberPipe',box(px,py,.21,.26,.03,a),z-.59,z+.03,IRON,IRON,.047)
        cable('BridgeLugs',[(*start,z-.36),(*point(0,.88*s),z-1.1),(*end,z-.36)],.12,IRON)
        for j in range(-8,9):
            u,v=point(.59*j,s*.88)
            beam('BridgeLugs',(u,v,z-.98+.07*abs(j)),(u,v,z-.34),.063,IRON,5)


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
