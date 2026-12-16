"""星官遗址：一台进动中的浑天仪、分度盘、两座小观测所，以及断层上的导航灯。"""
from math import cos,sin,radians,pi,tau
from craft import Form,V,X,Y,Z
from charted_ice import FLOES


def anchor(label,du=0,dv=0):
    x,z,h=FLOES[label][:3]
    return V((x+du,z+dv,h))


def rose(m,p,r,angle,skin,center):
    # 每根指向线由一明一暗两半组成，避免透视下难认的细字。
    for j in range(8):
        t=j*pi/4+angle
        u=V((cos(t),sin(t),0))
        v=Z.cross(u)
        size=r if j%2==0 else .56*r
        hub=p-.064*r*u
        a=p+u*size
        b=p+u*.26*r+v*.128*r
        c=p+u*.26*r-v*.128*r
        m.face(m.loop((hub,a,b)),skin)
        m.face(m.loop((hub,c,a)),center)


def chart():
    p=anchor('Astrolabe')+Z*.015
    # 半埋在冰雪里的蓝冰黄道刻尺，刻度在断崖处缺口。
    dial=Form()
    for i in range(4):
        for r,w,k,d in [(3.33,.24,'Deep',.034),(3.15,.072,'Rime',.042),(2.61,.084,'Wall',.040)]:
            dial.band(p,r,w,d,k,i*90-34,i*90+32,n=18)
        for j in range(-4,5):
            a=radians(90*i+7.5*j)
            u=V((cos(a),sin(a),0))
            length=.37 if j%2==0 else .19
            dial.tube([p+u*(3.1-length),p+u*3.1],.047 if j%2==0 else .031,'Glass',5)
        a=radians(45+i*90)
        u=V((cos(a),sin(a),0))
        dial.band(p+u*3.0,.235,.085,.054,'Wall',n=12)
    dial.lathe(p,[(-.04,.56,'Deep'),(.031,.52,'Rime'),(.041,.41,'Wall')],16)
    dial.finish('Zodiac',p)
    ink=Form()
    rose(ink,p+Z*.034,2.59,0,'Wall','Deep')
    ink.fleck(p+Z*.055,.59,.43,pi/2,'Snow')
    ink.fleck(p+Z*.057,.59,.26,0,'Snow')
    ink.finish('Compass',p,open_face=True)
    for name,scale,b in [('Dawn',.75,.4),('Dusk',.75,-.4),('WinterStar',1.66,.0),
                          ('Transit',.73,0),('Key',.65,0)]:
        star=Form()
        p=anchor(name)
        rose(star,p+Z*.012,scale,b,'Cornice','Wall')
        star.finish('Inlay_'+name,p,open_face=True)


def capital(m,p,s=1.):
    rings=[(-.22,1,'Keel'),(.06,1,'Deep'),(.13,.92,'Rime'),(.29,.88,'Wall'),
           (.39,.74,'Deep'),(.49,.66,'Glass'),(.54,.66,'Snow')]
    m.lathe(p,[(h*s,r*s,k) for h,r,k in rings],12,pi/12)


def sphere():
    base=anchor('Crown',.2,2.4)
    pivot=base+Z*4.65
    stand=Form()
    capital(stand,base,1.86)
    stand.lathe(base,[(.88,1.13,'Rime'),(1.08,.95,'Deep'),(1.33,.62,'Glass'),(1.58,.54,'Rime')],12)
    # 细长的异形偏心支臂，双侧以齿形灯座锁住黄道环。
    for side in (-1,1):
        a=X*side
        stem=[base+a*x+Z*z for x,z in [(.5,.45),(2.3,.94),(3.5,2.22),(3.95,3.65),(3.95,4.65)]]
        stand.tube(stem,[.65,.48,.32,.23,.29],'Deep',8,Y)
        stand.tube([v-Y*.31 for v in stem],[.20,.14,.11,.095,.125],'Rime',6,Y)
        stand.lathe(pivot+a*3.95,[(-.47,.36,'Glass'),(-.22,.48,'Deep'),(.27,.48,'Wall'),
                                (.38,.32,'Rime'),(.53,.23,'Core')],8,U=Z,W=X)
        stand.gem(pivot+a*3.96+Z*.85,.44,1.48)
    stand.finish('Bastion_Atlas',base)
    rim=Form()
    rim.band(pivot,3.52,.38,.5,'Deep',U=X,W=Z,n=100)
    rim.band(pivot-Y*.21,3.66,.105,.18,'Rime',U=X,W=Z,n=100)
    rim.band(pivot-Y*.24,3.32,.1,.11,'Rime',U=X,W=Z,n=100)
    for i in range(48):
        t=tau*i/48
        a=cos(t)*X + sin(t)*Z
        if i%4==0:
            rim.lathe(pivot+a*3.55, [(-.24,.28,'Rime'),(.25,.27,'Glass'),(.41,.2,'Snow')],6,U=X,W=Z)
        else: rim.tube([pivot+a*3.37-Y*.26,pivot+a*3.61-Y*.26],.044,'Snow',5,Y)
    rim.gem(pivot+Z*4.09,.67,1.48,'Rime')
    rim.finish('Tropic',pivot)
    for name,r,theta,angle in [('Ecliptic',3.02,24,15),('Equator',2.58,64,-35),('Orbit',2.14,132,54)]:
        ring=Form()
        u=cos(radians(angle))*X + sin(radians(angle))*Z
        v=(Z*cos(radians(angle))-X*sin(radians(angle)))*sin(radians(theta))+Y*cos(radians(theta))
        ring.band(pivot,r,.17,.19,'Rime',U=u,W=v,n=76)
        ring.band(pivot,r-.13,.07,.08,'Snow',U=u,W=v,n=76)
        for j in range(2):
            center=pivot+u*r*(-1 if j else 1)
            ring.gem(center,.68,.87,'Core' if j else 'Glass',n=8)
            ring.band(center,.44,.063,.084,'Rime',n=20)
        ring.finish('Spin_'+name,pivot)
    heart=Form()
    heart.gem(pivot,2.18,3.72,'Core',n=8)
    heart.band(pivot,1.35,.18,.16,'Rime')
    heart.band(pivot+Z*.52,1.06,.1,.075,'Snow')
    for i in range(4):
        d=V((cos(i*pi/2),sin(i*pi/2),0))
        heart.gem(pivot+d*1.43,.36,.7,'Snow')
    heart.finish('Heart',pivot)


def lodestones():
    for name,side in [('RedShift',-1),('BlueShift',1),('Vale',-1),('Sound',1)]:
        # 在各冰台固定的旧旗座上升旗，旗帜不承担物理阻挡。
        points={'RedShift':(-2.66,2.62,2.4),'BlueShift':(2.65,1.55,2.7),
                'Vale':(-2.83,1.86,1.05),'Sound':(2.95,2.48,1.20)}
        x,z,h=points[name]
        p=anchor(name,x,z)
        p+=Z*h
        m=Form()
        m.lathe(p,[(-.43,.25,'Deep'),(.12,.31,'Glass'),(.25,.26,'Snow'),(1.88,.071,'Rime')],8)
        m.gem(p+Z*1.95,.23,.4,'Rime')
        m.finish('PennonPole_'+name,p)
        cloth=Form()
        start=p+Z*1.65
        for i in range(13):
            t=i/12
            u=start+X*t*1.84+Y*.155*sin(t*6)+Z*(.102*sin(t*7)-.27*t)
            s=.76*(1-t*.89)
            row=cloth.loop([u,u-Z*s*.2,u-Z*s*.85,u-Z*s])
            if i:
                cloth.skin(prev,row,lambda j: ('Snow' if j!=1 else ('Dawn' if side<0 else 'Dusk')),wrap=False)
            prev=row
        # 风旗正反两面都可读。
        back=cloth.loop([V(p)+Y*.006 for p in cloth.v])
        for j in range(len(cloth.faces)):
            cloth.face([back[v] for v in cloth.faces[j][::-1]],cloth.slots[cloth.indices[j]])
        cloth.finish('Pennon_'+name,start,open_face=True)


def build():
    chart()
    sphere()
    lodestones()
