"""西北破火山口，顺裂谷下泄。熔火从地层的断口溢出；镜头看到的是源头和去向。"""
from forge_deck import *


def strip(key,path,seed):
    # 沿原来的裂口和落穴做异形薄瀑，不把火做成转向相机的贴画或圆管。
    # 保留熔流中段的扁宽，在横断面吹卷和最热处留实厚，侧看有立体轮廓。
    r=Random(seed)
    previous=None
    widths=(-.52,-.46,-.22,.03,.32,.47,.53)
    for i,(x,y,z,w) in enumerate(path):
        ay,az=path[max(0,i-1)][1:3]
        by,bz=path[min(len(path)-1,i+1)][1:3]
        dy,dz=by-ay,bz-az
        k=max(.01,hypot(dy,dz))
        ny,nz=-dz/k,dy/k
        face_points=[(x+w*t,y+.04*r.random(),z+.024*r.random()) for t in widths]
        depth=max(.16,min(.68,.21+.17*w))
        # 鼓起的中心并不宽到盖住熔岸，边缘仍是一段贴岩冷凝的薄壳。
        back=[]
        for j,(px,py,pz) in enumerate(face_points):
            t=j/(len(widths)-1)
            thickness=depth*(.42+.58*sin(pi*t))*(.91+.18*sin(i*1.47+t*3.3))
            back.append((px+(x-px)*.06,py+ny*thickness,pz+nz*thickness))
        if previous:
            front0,back0=previous
            for j in range(len(widths)-1):
                # 原有热芯与两处结壳仍是同一批材质，不用平行的独立亮片假造层次。
                target='Crust' if j in (0,5) else key
                face(target,[front0[j],face_points[j],face_points[j+1],front0[j+1]],GLOW)
                face(target,[back0[j+1],back[j+1],back[j],back0[j]],GLOW)
            for j in (0,len(widths)-1):
                side=[front0[j],back0[j],back[j],face_points[j]]
                face(key,side if j==0 else side[::-1],GLOW)
        if i==0 or i==len(path)-1:
            loop=face_points+back[::-1]
            face(key,loop if i==0 else loop[::-1],GLOW)
        previous=(face_points,back)


def haze(u,v,z,r):
    q=[(u-r,v,SEA),(u+r,v,SEA),(u+r,v,z),(u-r,v,z)]
    face('Haze',q,'FFFFFF',[(0,0),(1,0),(1,1),(0,1)])


def spray(u,v,z,w):
    for i in range(14):
        a=rng.uniform(0,tau)
        r=rng.uniform(.08,w*.58)
        rod_z('Spume',u+cos(a)*r,v+sin(a)*r*.62,z-.09,z+rng.uniform(.02,.54),
              rng.uniform(.08,.21),BRIGHT if i%3 else GLOW,6,.02)
    for i in (0,1):
        arc('Spume',u,v,w*(.5+i*.12),w*(.526+i*.12),z+.022,pi+.16,tau-.26,
            BRIGHT if not i else GLOW,18)


def cone():
    # 主锥不是光滑的几何圆锥，而是十余条凝固的岩脊汇于撕裂的火口。
    x,y=-9.8,23.2
    n=53
    roots=[rng.uniform(-.95,1.3) for _ in range(n)]
    rings=[]
    for k,(rad,h) in enumerate([(17.5,-2),(15.65,4),(11.25,6.7),(9,8.73),(6.42,13.12),(4.64,14.15)]):
        loop=[]
        for j in range(n):
            a=tau*j/n
            r=rad+roots[j]*(1.36-.11*k)+.34*cos(a*7)+.28*sin(a*3)
            height=h+rng.uniform(-.34,.48)+(1.82*cos(a*2.8)+.54*sin(a*5))*(k/5)
            if sin(a)<-.52:
                height-=max(0,1.98-abs(cos(a)))*k/5
            loop.append((x+cos(a)*r,y+.56*sin(a)*r,height))
        if rings:
            for j in range(n):
                l=(j+1)%n
                colour='Scarp' if (j+2*k)%8 in (0,1,2) else 'Basalt'
                face(colour,[rings[-1][j],rings[-1][l],loop[l],loop[j]],DARK)
        rings.append(loop)
    inner=[(x+.64*(u-x),y+.64*(v-y),10.8) for u,v,h in rings[-1]]
    join('Oxide',rings[-1],inner,DARK)
    cap('Falls',circle(x,y,3.28,28,0,.55),11.25,BRIGHT)
    for j in range(58):
        r=rng.uniform(4.7,12)
        a=rng.uniform(pi,2*pi)
        u=x+cos(a)*r;v=y+.56*sin(a)*r
        if -13.7<u<-5.38:continue
        rock('Scarp' if j%3 else 'Oxide',u,v,15-r*.71+rng.uniform(-.35,1.5),
               rng.uniform(.58,1.49),rng.uniform(.84,1.34),cos(a)*1.85)
    # 岩浆越过坍塌的缺口，分为长、短两支。涌泉不盖住铁桥的可落面。
    strip('Falls',[(-10.56,22.55,13.44,2.5),(-10.19,20.47,13.72,3.31),(-9.35,19.74,12.73,3.68),
        (-8.69,18.52,10.56,3.12),(-8.98,17.65,9.68,2.89),(-9.05,16.6,9.13,3.18),
        (-8.02,15.57,6.61,2.27),(-7.82,14.81,5.82,2.47),(-7.57,14.33,5.12,2.37),
        (-7.42,13.68,-.62,1.72)],22)
    strip('Falls',[(-10.01,20.08,13.33,1.45),(-11.42,18.41,11.22,1.22),(-12.12,17.69,9.28,1.95),
                   (-12.11,16.75,9.18,1.28),(-11.51,15.63,7.46,.95),(-11.28,14.52,-.52,.61)],11)
    for i in range(3):
        u=-9.9+i*.65
        v=21.9
        # 岩浆喷流的短促上跃和飘散火屑，保留顶部开口读形。
        for j in range(9):
            a=rng.uniform(0,tau)
            r=rng.uniform(.18,4.04)
            h=rng.uniform(13.16,18.1)-.18*r
            q=circle(u+cos(a)*r,v+sin(a)*r*.6,rng.uniform(.08,.38),5)
            loft('Bombs',[hloop(scale(q,.36),h-.39),hloop(q,h),hloop(scale(q,.29),h+.28)],
                [GLOW,BRIGHT],BRIGHT)
    haze(-8.3,13.63,12.3,2.84)
    spray(-7.1,13.91,SEA+.037,2.2)


def scenery():
    cone()
    # 切口朝东南开敞；左壁受挤压抬升，右侧渐次破碎，前方留出较大开阔熔池。
    for j in range(80):
        u=-53+1.34*j
        v=29.8+2.8*sin(u*.32)+rng.uniform(-.8,2.6)
        h=6.15+1.65*cos(u*.36)+rng.random()*3.15+max(0,1-abs(u-19)/9)*6.5
        if -22<u<1: h*=.65
        rock('Far' if j%4 else 'Scarp',u,v,h,rng.uniform(1.6,3.65),rng.uniform(.88,1.25),
             rng.uniform(-2.2,2.1))
    for j in range(33):
        u=2+j*.94
        v=22.8+1.25*sin(u*.43)+rng.uniform(-1.4,1.65)
        h=1.25+rng.random()*3.4+max(0,1-abs(u-22)/11)*6.75
        rock('Scarp' if j%2 else 'Far',u,v,h,rng.uniform(1.3,2.4),1.24,1.02)
    for side in [-1,1]:
        for j in range(34):
            v=-16+j*1.18
            u=(32+1.12*sin(v*.34)+rng.uniform(-1.44,3.5))*side
            h=1.22+max(0,v+12)*(.29 if side<0 else .15)+rng.random()*3.12
            rock('Scarp' if j%4 else 'Far',u,v,h,rng.uniform(1.35,2.72),1.24,side*1.12)
    for x,y,v,w,h in [(-23.72,18.81,14.9,2.58,9.14),(.4,22.62,18.21,1.63,5.66),
                       (23.62,20.6,15.26,2.04,8.31),(27.91,9.12,5.55,1.44,4.53)]:
        for j in range(7):
            rock('Oxide' if j%3 else 'Basalt',x+(j-3)*.82,y+rng.uniform(-.35,1.6),
                 h-rng.uniform(.32,1.87),rng.uniform(.73,1.4),1.45)
        strip('Falls',[(x,y+.6,h-.22,w),(x-.08,y-.65,h,w*.82),(x+.21,y-1.63,h-.82,w),
               (x+.35,v+.44,h*.42,w*.79),(x-.02,v,-.56,w*.65)],int(abs(2*x)))
        haze(x,v-.8,h+1.9,w)
        spray(x,v,SEA+.041,w)
    for j in range(9):
        u=-28.6+6.16*j+rng.uniform(-.65,.85)
        v=-24.7+2.26*sin(u*.31)
        for i in range(5):
            rock('Far' if i%3 else 'Scarp',u+rng.uniform(-2.3,2.3),v+rng.uniform(-1.08,1.08),
                 rng.uniform(-.06,1.28),rng.uniform(.53,1.96),.96,.16)
    for u,v,h in [(-7.12,8.45,3.8),(1.7,1.6,3.1),(-2.8,-8.46,2.8),(8.7,-14.35,1.7)]:
        haze(u,v,h,1.96)
        spray(u,v,SEA+.042,.63)
