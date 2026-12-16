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
    # 半埋在冰雪里的黄铜黄道刻尺，刻度在断崖处缺口。
    dial=Form()
    for i in range(4):
        for r,w,k,d in [(3.33,.24,'Slate',.034),(3.15,.072,'Gold',.042),(2.61,.084,'Azure',.040)]:
            dial.band(p,r,w,d,k,i*90-34,i*90+32,n=18)
        for j in range(-4,5):
            a=radians(90*i+7.5*j)
            u=V((cos(a),sin(a),0))
            length=.37 if j%2==0 else .19
            dial.tube([p+u*(3.1-length),p+u*3.1],.047 if j%2==0 else .031,'Copper',5)
        a=radians(45+i*90)
        u=V((cos(a),sin(a),0))
        dial.band(p+u*3.0,.235,.085,.054,'Azure',n=12)
    dial.lathe(p,[(-.04,.56,'Slate'),(.031,.52,'Gold'),(.041,.41,'Azure')],16)
    dial.finish('Zodiac',p)
    ink=Form()
    rose(ink,p+Z*.034,2.59,0,'Azure','Deep')
    ink.fleck(p+Z*.055,.59,.43,pi/2,'Light')
    ink.fleck(p+Z*.057,.59,.26,0,'Light')
    ink.finish('Compass',p,open_face=True)
    for name,scale,b in [('Dawn',.75,.4),('Dusk',.75,-.4),('WinterStar',1.66,.0),
                          ('Transit',.73,0),('Key',.65,0)]:
        star=Form()
        p=anchor(name)
        rose(star,p+Z*.012,scale,b,'Cornice','Wall')
        star.finish('Inlay_'+name,p,open_face=True)


def capital(m,p,s=1.):
    rings=[(-.22,1,'Slate'),(.06,1,'Slate'),(.13,.92,'Gold'),(.29,.88,'Azure'),
           (.39,.74,'Slate'),(.49,.66,'Copper'),(.54,.66,'Light')]
    m.lathe(p,[(h*s,r*s,k) for h,r,k in rings],12,pi/12)


def sphere():
    base=anchor('Crown',.2,2.4)
    pivot=base+Z*4.65
    stand=Form()
    capital(stand,base,1.86)
    stand.lathe(base,[(.88,1.13,'Gold'),(1.08,.95,'Slate'),(1.33,.62,'Copper'),(1.58,.54,'Gold')],12)
    # 细长的异形偏心支臂，双侧以齿形灯座锁住黄道环。
    for side in (-1,1):
        a=X*side
        stem=[base+a*x+Z*z for x,z in [(.5,.45),(2.3,.94),(3.5,2.22),(3.95,3.65),(3.95,4.65)]]
        stand.tube(stem,[.65,.48,.32,.23,.29],'Slate',8,Y)
        stand.tube([v-Y*.31 for v in stem],[.20,.14,.11,.095,.125],'Gold',6,Y)
        stand.lathe(pivot+a*3.95,[(-.47,.36,'Copper'),(-.22,.48,'Slate'),(.27,.48,'Azure'),
                                (.38,.32,'Gold'),(.53,.23,'Core')],8,U=Z,W=X)
        stand.gem(pivot+a*3.96+Z*.85,.44,1.48)
    stand.finish('Bastion_Atlas',base)
    rim=Form()
    rim.band(pivot,3.52,.38,.5,'Slate',U=X,W=Z,n=100)
    rim.band(pivot-Y*.21,3.66,.105,.18,'Gold',U=X,W=Z,n=100)
    rim.band(pivot-Y*.24,3.32,.1,.11,'Gold',U=X,W=Z,n=100)
    for i in range(48):
        t=tau*i/48
        a=cos(t)*X + sin(t)*Z
        if i%4==0:
            rim.lathe(pivot+a*3.55, [(-.24,.28,'Gold'),(.25,.27,'Copper'),(.41,.2,'Light')],6,U=X,W=Z)
        else: rim.tube([pivot+a*3.37-Y*.26,pivot+a*3.61-Y*.26],.044,'Light',5,Y)
    rim.gem(pivot+Z*4.09,.67,1.48,'Gold')
    rim.finish('Tropic',pivot)
    for name,r,theta,angle in [('Ecliptic',3.02,24,15),('Equator',2.58,64,-35),('Orbit',2.14,132,54)]:
        ring=Form()
        u=cos(radians(angle))*X + sin(radians(angle))*Z
        v=(Z*cos(radians(angle))-X*sin(radians(angle)))*sin(radians(theta))+Y*cos(radians(theta))
        ring.band(pivot,r,.17,.19,'Gold',U=u,W=v,n=76)
        ring.band(pivot,r-.13,.07,.08,'Light',U=u,W=v,n=76)
        for j in range(2):
            center=pivot+u*r*(-1 if j else 1)
            ring.gem(center,.68,.87,'Core' if j else 'Dawn',n=8)
            ring.band(center,.44,.063,.084,'Gold',n=20)
        ring.finish('Spin_'+name,pivot)
    heart=Form()
    heart.gem(pivot,2.18,3.72,'Core',n=8)
    heart.band(pivot,1.35,.18,.16,'Gold')
    heart.band(pivot+Z*.52,1.06,.1,.075,'Light')
    for i in range(4):
        d=V((cos(i*pi/2),sin(i*pi/2),0))
        heart.gem(pivot+d*1.43,.36,.7,'Light')
    heart.finish('Heart',pivot)


def tower(name,hand):
    p=anchor(name,hand*1.23,1.02)
    m=Form()
    capital(m,p,1.06)
    m.lathe(p,[(.53,.67,'Slate'),(1.7,.44,'Azure'),(2.42,.51,'Slate'),
               (2.61,.74,'Copper'),(2.77,.71,'Gold'),(2.82,.52,'Light')],8)
    for k in range(4):
        a=k*pi/2+pi/4
        d=X*cos(a)+Y*sin(a)
        m.tube([p+d*.61+Z*.57,p+d*.44+Z*1.6,p+d*.54+Z*2.54],[.12,.084,.108],'Gold',6)
        m.tube([p+d*.57+Z*2.67,p+d*.82+Z*3.31,p+d*.71+Z*4.09],[.14,.105,.016],'Slate',6)
    m.finish('Bastion_'+name,p)
    c=Form()
    center=p+Z*3.82
    c.gem(center,.86,1.92)
    c.band(center,.65,.11,.1,'Gold',U=X,W=Y*.90+Z*.436,n=36)
    c.finish('Beacon_'+name,center)


def observatory(name,hand):
    """雪顶半球分瓣，沿开口伸出的镜筒带三道铜箍与斜光镜片。"""
    p=anchor(name,hand*1.70,.87)
    f=Form()
    capital(f,p,1.69)
    f.lathe(p,[(.8,1.29,'Slate'),(1.17,1.28,'Azure'),(2,1.24,'Slate'),
               (2.18,1.47,'Copper'),(2.3,1.45,'Gold')],16)
    for i in range(12):
        theta=tau*i/12
        u=cos(theta)*X+sin(theta)*Y
        v=Z.cross(u)
        o=p+u*1.265+Z*1.62
        # 折线拱窗
        arc=[o+v*x+h*Z for x,h in [(-.16,-.33),(-.16,.19),(0,.32),(.16,.19),(.16,-.33)]]
        outside=f.loop(arc)
        inside=f.loop([q-.09*u for q in arc])
        f.skin(inside,outside,'Copper')
        f.face(outside,'Light')
        f.face(inside[::-1],'Gold')
    origin=p+Z*2.3
    front=X*(-hand*.65)-Y*.76
    left=Z.cross(front)
    for sign in (-1,1):
        rows=[]
        for j in range(9):
            t=j*pi/17
            r=1.42*cos(t)
            step=pi/20
            row=f.loop(origin+front*cos(a*step)*r+left*sign*(.136+sin(a*step)*(r-.10))+Z*1.36*sin(t)
                       for a in range(21))
            if rows:
                f.skin(rows[-1],row, 'Snow' if j>=7 else ('Azure' if sign==1 else 'Deep'),wrap=False)
            rows.append(row)
        for h in (0,5,10,15,20):
            q=[V(f.v[row[h]]) for row in rows]
            f.tube(q,.065 if h in (0,20) else .042,'Gold',5,side=left)
    f.lathe(origin,[(1.28,.32,'Slate'),(1.47,.37,'Gold'),(1.65,.23,'Light')],10)
    f.gem(origin+Z*1.98,.4,.94, 'Dawn' if hand<0 else 'Dusk')
    axis=(front*.85+Z*.52).normalized()
    barrel=[(.0,.49,'Slate'),(1.1,.44,'Azure'),(1.22,.55,'Copper'),(1.4,.55,'Gold'),
            (1.49,.52,'Slate'),(2.30,.58,'Azure'),(2.38,.64,'Gold'),(2.63,.63,'Copper'),
            (2.70,.46,'Core')]
    f.lathe(origin,barrel,16,U=left,W=axis.cross(left))
    f.finish('Bastion_'+name,p)


def lodestones():
    for name,side in [('RedShift',-1),('BlueShift',1),('Vale',-1),('Sound',1)]:
        p=anchor(name,side*2.55,1.8 if 'Shift' in name else .69)
        h=2.4 if 'Shift' in name else 1.05
        p+=Z*h
        m=Form()
        m.lathe(p,[(-.43,.25,'Slate'),(.12,.31,'Copper'),(.25,.26,'Light'),(1.88,.071,'Gold')],8)
        m.gem(p+Z*1.95,.23,.4,'Gold')
        m.finish('PennonPole_'+name,p)
        cloth=Form()
        start=p+Z*1.65
        for i in range(13):
            t=i/12
            u=start+X*t*1.84+Y*.155*sin(t*6)+Z*(.102*sin(t*7)-.27*t)
            s=.76*(1-t*.89)
            row=cloth.loop([u,u-Z*s*.2,u-Z*s*.85,u-Z*s])
            if i:
                cloth.skin(prev,row,lambda j: ('Light' if j!=1 else ('Dawn' if side<0 else 'Dusk')),wrap=False)
            prev=row
        # 风旗正反两面都可读。
        back=cloth.loop([V(p)+Y*.006 for p in cloth.v])
        for j in range(len(cloth.faces)):
            cloth.face([back[v] for v in cloth.faces[j][::-1]],cloth.slots[cloth.indices[j]])
        cloth.finish('Pennon_'+name,start,open_face=True)


def build():
    chart()
    sphere()
    tower('WestSpur',-1)
    tower('EastSpur',1)
    observatory('Sunset',-1)
    observatory('Moonrise',1)
    lodestones()
