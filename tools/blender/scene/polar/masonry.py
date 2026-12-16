"""极光台几何。毛玻璃砖错缝圈砌，外挑檐不改变平台、站立面或开场位置。"""
from math import sin,cos,pi,tau,radians
from craft import Form,V,Z
from orrery import anchor
from glacier import SERACS


def wall(label):
    dx,dz,height,w,angle = SERACS[label][0]
    p = anchor(label,dx,dz)
    a=radians(angle)
    u=V((cos(a),sin(a),0)); v=Z.cross(u)
    profile=[(-.6,-.13),(-.3,-.35),(.18,-.37),(.50,-.27),(.56,.21),(.25,.31),(-.40,.22)]
    hull=[(u*x+v*y)*w for x,y in profile]
    f=Form()
    rows=max(3,round(height/.44))
    for j in range(rows):
        # 面分割错缝，冷芯、融解的切口和凝霜的明边。砖背紧贴现有冰塔。
        z0=j*.90/rows+.008
        z1=(j+1)*.90/rows-.007
        for i,start in enumerate(hull):
            end=hull[(i+1)%len(hull)]
            count=max(1,round((end-start).length/.64))
            ticks=[0]+[(m+.30*sin(pi*j+1.57))/count for m in range(1,count)]+[1]
            for k,(x0,x1) in enumerate(zip(ticks,ticks[1:])):
                def corner(z,s):
                    scale=1.15-max(0,z-.31)*.31
                    return p+(start*(1-s)+end*s)*scale+u*z*.19+v*z*.12+Z*z*height
                abcd=[corner(z0,x0+.014),corner(z0,x1-.014),
                      corner(z1,x1-.014),corner(z1,x0+.014)]
                q=sum(abcd,V((0,0,0)))/4
                t=(q-p);t.z=0;t.normalize()
                key=['Wall','SeaGlass','Lake','Rime','Wall','SeaGlass'][(j*2+i+k)%6]
                for m,(inset,bevel) in enumerate([(-.16,0),(.04,0),(.078,.15)]):
                    row=f.loop(q+(b-q)*(1-bevel)+t*inset for b in abcd)
                    if m==0:f.face(row[::-1],'Deep')
                    elif m==1:f.skin(prev,row,'Deep')
                    else:f.skin(prev,row,lambda edge:'Cornice' if edge==2 else key)
                    prev=row
                f.face(row,key)
    f.finish('Brickwork_'+label,p)


def build():
    for label in ('BlueShift','RedShift','Astrolabe','Meridian'):
        wall(label)
