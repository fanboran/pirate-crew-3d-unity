"""在风的上游造帆、下游筑仓。金线只出现在授时、称量和携带货物的器物上。"""
from random import Random
from math import cos, sin, pi
from carve import Carving, TAU
from yardang import arch

rng = Random(226)


def solar():
    x,y,z = 4.6,25.6,14.2
    sun=Carving()
    sun.ring(x,y,z,4.94,.19,"Gold",True)
    sun.ring(x,y,z,4.54,.28,"Turquoise",True)
    sun.ring(x,y-.28,z,4.32,.12,"Gold",True)
    sun.ring(x,y,z,2.48,.09,"Gold",True)
    sun.rod((x,y-.4,z),(x,y+.4,z),1.79,"Gold",n=64)
    sun.rod((x,y-.68,z),(x,y-.38,z),1.48,"Sun",1.65,64)
    for i in range(24):
        t=TAU*i/24
        def radial(r,offset=0):
            return (x+r*cos(t+offset),y-.25,z+r*sin(t+offset))
        for a,b in [(1.67,3.75 if i%3==0 else 2.7),(4.23,5.65 if i%3==0 else 5.02)]:
            sun.rod(radial(a),radial(b),.23 if i%3==0 else .11,"Gold",.035,6)
        if i%3==0:
            sun.rod(radial(2.46,.18),radial(3.75),.07,"Gold")
            sun.rod(radial(2.46,-.18),radial(3.75),.07,"Gold")
    sun.ring(x,y-.71,z,1.39,.073,"Linen",True)
    sun.rod((x,y-.73,z),(x,y-.69,z),1.17,"Linen",1.17,64)
    for j in range(12):
        t=TAU*j/12
        sun.rod((x+cos(t)*.87,y-.75,z+sin(t)*.87),
                (x+cos(t)*1.12,y-.75,z+sin(t)*1.12),.055,"Sun",.015)
    sun.emit("Gnomon",(x,y,z))
    frame=Carving()
    for side in (-1,1):
        frame.rod((x,y+.4,z),(x+side*8.2,y+.4,z+2),.21,"Shadow")
        frame.rod((x+side*6.2,y+.4,z+1.6),(x+side*6.2,y+.4,z-3.3),.045,"Gold")
        frame.rod((x+side*6.2,y+.4,z-3.3),(x+side*6.2,y+.4,z-4.55),.38,"Gold",.05)
    frame.emit("Backdrop_Spindle")


def sail(g,x,y,z,w,h):
    g.rod((x,y,z),(x,y,z+h+.75),.20,"Wood",.11)
    for height,width in [(.36,.6),(.93,1)]:
        a,b=x-.67*w*width,x+.33*w*width
        g.rod((a,y,z+h*height),(b,y,z+h*height),.11,"Wood")
    strips=[]
    for i in range(27):
        t=i/26
        s=.6+.4*t
        line=[]
        for j in range(24):
            u=j/23
            line.append((x+(u-.67)*s*w-sin(pi*t)*w*.17,
                         y-.08-sin(pi*t)*w*(.24+.08*sin(pi*u)),
                         z+h*(.36+.57*t)-.2*sin(u*pi)))
        slot="Linen" if i in (2,3,23,24) else "Turquoise"
        strips.append((slot,line+[(a,b+.07,c) for a,b,c in line[::-1]]))
    g.loft(strips)
    # 把日轮的八道刻线绣进帆里。图案的深度取自同一张鼓起的曲面。
    def on(u,t):
        s=.6+.4*t
        return (x+(u-.67)*s*w-sin(pi*t)*w*.17,
                y-.158-sin(pi*t)*w*(.24+.08*sin(pi*u)),
                z+h*(.36+.57*t)-.2*sin(u*pi))
    for i in range(32):
        t=i*TAU/32
        a=on(.5+.128*cos(t),.47+.153*sin(t))
        tip=on(.5+.128*cos(t+TAU/32),.47+.153*sin(t+TAU/32))
        g.rod(a,tip,.011*w,"Linen",n=6)
        if i%4==0:
            g.rod(on(.5+.153*cos(t),.47+.185*sin(t)),
                  on(.5+.218*cos(t),.47+.253*sin(t)),.019*w,"Sun",.012,6)
    g.rod((x,y,z+h+.72),(x-w*.55,y,z+h+.27),.25,"Red",.02)


def vessel():
    g=Carving()
    x,y=30,25.5
    # 从龙骨、舷弦及翘首共同取样，避免用平贴的长方形拼船。
    bands=[]
    for i in range(65):
        t=i/32-1
        w=.1+3.3*(1-t*t)
        h=2.6+2.4*t**4
        sec=[]
        for u,v in [(-1,1),(-.94,.76),(-.73,.25),(-.35,0),(.35,0),(.73,.25),(.94,.76),(1,1)]:
            sec.append((x+t*(10+v*1.5),y+w*u,-.84+h*v))
        bands.append(("Wood" if i%7 else "Shadow",sec))
        if i:
            for j in (0,-1):
                g.rod(bands[i-1][1][j],sec[j],.13,"Gold")
    g.loft(bands)
    sail(g,x-2,y,1.66,9.4,13.2)
    # 后桅的小三角帆顶角向前倾，不是主帆等比复制。
    g.rod((x+5,y,1.73),(x+5,y,9.45),.16,"Wood",.07)
    g.loft([("Linen",[(x+5,y-.09,3.74),(x+5,y-.09,9.22),(x+9.9,y-.09,4.52)]),
            ("Linen",[(x+5,y+.04,3.74),(x+5,y+.04,9.22),(x+9.9,y+.04,4.52)])])
    g.rod((x+5,y-.1,3.74),(x+9.9,y-.1,4.52),.156,"Turquoise")
    g.rod((x+5,y-.1,9.22),(x+9.9,y-.1,4.52),.126,"Turquoise")
    for u in (-10.5,10.5):
        g.rod((x+u,y,3.4),(x-2,y,14),.053,"Wood")
    for i in range(-10,11):
        t=i/11
        width=.1+3.3*(1-t*t)
        deck=1.76+2.4*t**4
        g.block(x+i,y,deck-.05,.94,2*width-.06,.12,"Deck" if i%4 else "Adobe")
        g.rod((x+i,y-width,deck-.05),(x+i,y-width,deck+.81),.08,"Wood")
        if i>-10:
            g.rod(post,(x+i,y-width,deck+.78),.075,"Brass")
        post=(x+i,y-width,deck+.78)
    for j in range(3):
        g.block(x-6+j*1.44,y,1.97,1.3,1.7,1.3,"Wood",.1)
        g.block(x-6+j*1.44,y,2.11,.23,1.75,1.22,"Brass",.1)
    # 舷窗用遮檐而非黑贴片；桅杆伸出瞭望巢。
    for j in range(-7,9,2):
        t=j/11.5
        width=.1+3.3*(1-t*t)
        g.rod((x+j,y-width+.3,1.15),(x+j,y-width-.22,1.15),.31,"Brass",n=16)
        g.rod((x+j,y-width-.22,1.15),(x+j,y-width-.26,1.15),.204,"Shadow",n=16)
    g.rod((x-2,y,14.6),(x-2,y,15.35),.45,"Wood",.81,18)
    g.ring(x-2,y,15.33,.8,.071,"Brass")
    g.rod((x-2,y,14.87),(x-2,y,16.58),.116,"Wood",.061)
    g.rod((x+5,y,9.32),(x+5,y,10.23),.078,"Wood",.06)
    for j in range(8):
        xx=x+5+j*.55
        zz=10.2-j*.58
        g.rod((xx,y,zz),(xx-.44,y,zz-.49),.143,"Red" if j%2 else "Brass",.014,6)
    g.rod((x+5,y,10.2),(x+9.4,y,5.56),.025,"Wood")
    g.emit("Backdrop_Ship")
    booms=Carving()
    for u in (32,34.5):
        booms.rod((u,y-2.68,2.54),(u-1.1,18.75,3.04),.093,"Wood")
        booms.rod((u-1.1,18.75,2.2),(u-1.1,18.75,3.23),.135,"Wood")
    booms.emit("Moorings")


def lodge(g,x,y,h,w,t):
    g.block(x,y,h,w,w,t,"Adobe",taper=.84)
    g.block(x,y,h+t-.36,.96*w,.96*w,.32,"Light")
    g.block(x,y,h+t-.04,.87*w,.87*w,.4,"Adobe")
    for s in (-1,1):
        g.block(x+s*w*.39,y,h+t,.12*w,.96*w,.8,"Warm")
        for j in (-1,0,1):
            g.block(x+j*w*.21,y-w*.457,h+t*.59,w*.075,.14,.2*t,"Shadow")
            g.rod((x+j*w*.23,y-w*.52,h+t-.44),(x+j*w*.23,y,h+t-.44),.09,"Wood")
    g.block(x,y-w*.49,h,w*.28,.27,.4*t,"Shadow")
    # 外挑窗套、门额与木狗托住檐口，向窗下投影。
    g.block(x,y-w*.5,h+.42*t,w*.41,.34,.08*t,"Wood")
    g.block(x,y-w*.49,h+.014,w*.5,.49,.08,"Light")
    for side in (-1,1):
        g.block(x+w*side*.16, y-w*.494,h,w*.061,.24,t*.43,"Light",taper=.76)
        g.block(x+w*side*.36, y-w*.47,h+t*.34,.055*w,.19,t*.51,"Light",taper=.54)
    for j in range(5):
        g.block(x+(j-2)*w*.16,y-w*.45,h+t-.24,w*.1,.14,.156,"Turquoise" if j%2 else "Linen")
    if w<3 and t>4.5:
        g.block(x,y,h+t+.39,w*1.09,w*1.09,.31,"Brass",taper=.9)
        g.rod((x,y,h+t+.68),(x,y,h+t+2.34),w*.43,"Adobe",w*.33,12)
        g.rod((x,y,h+t+2.34),(x,y,h+t+2.72),w*.41,"Brass",w*.35,12)
        g.rod((x,y,h+t+2.72),(x,y,h+t+4.04),w*.34,"Turquoise",.08,16)
    elif w>4.8 and t>5.75:
        g.rod((x,y,h+t+.28),(x,y,h+t+1.38),w*.31,"Turquoise",w*.22,32)
        g.rod((x,y,h+t+1.38),(x,y,h+t+2.1),w*.22,"Turquoise",.18,32)
        g.rod((x,y,h+t+1.8),(x,y,h+t+3.1),.12,"Gold",.06)


def town():
    g=Carving()
    for x,y,z,w,h in [(-39.7,25,10.65,5,6.3),(-34.4,22,7.5,4.7,5.3),
                      (-31.6,25.1,-.55,3.4,9.5),(-25.5,26,-.6,6,8.45),
                      (-20.6,25,-.6,2.7,4.3),(-30.5,21,-.5,2.5,4.24)]:
        lodge(g,x,y,z,w,h)
    for x,y,z,w,n in [(-34.45,21.8,12.8,3.35,4),(-25.5,26,8,4.8,6)]:
        for j in range(n):
            g.block(x-w*.5+j*w/(n-1),y-w*.48,z+.22,w/n*.68,.74,.83,"Adobe",taper=.86)
    # 从瞭望台到仓窗间架起悬壁货廊，侧面看也有完整的背面与承重梁。
    for a,b,k in [((-39,24,12.97),(-34,22,10.2),13),((-34,22,9.8),(-29,23,7.8),14)]:
        for i in range(k):
            t=i/k
            x,y,z=(u+t*(v-u) for u,v in zip(a,b))
            g.block(x,y,z,.49,1.07,.2,"Deck",-.25)
        for j in (-1,1):
            g.rod((a[0],a[1]+j*.42,a[2]-.23),(b[0],b[1]+j*.42,b[2]-.23),.19,"Wood")
    # 高仓盲墙沿城垛收出半露天茶棚，绷紧的边索与布料共点。
    for j in range(2):
        x=-27.3+j*1.85
        g.rod((x,22.68,7.38),(x,17.2,6.75),.058,"Wood")
        g.rod((x,17.2,4.88),(x,17.2,7.32),.093,"Wood")
    panels=[]
    for i in range(19):
        t=i/18
        y=22.68-5.48*t
        z=7.38-.63*t-.42*sin(pi*t)
        panels.append(("Linen" if i in (1,4,16,18) else "Red",
                       [(-27.3,y,z),(-25.45,y,z),(-25.45,y,z-.062),(-27.3,y,z-.062)]))
    g.loft(panels)
    g.emit("Backdrop_Granary")
    for x,y,z,w,h in [(-36,7,4,2.6,3.1),(-27.85,15.5,5.5,2.27,4.8)]:
        house=Carving()
        lodge(house,x,y,z-.16,w,h)
        house.emit("Cover_Loft")
    for x,y,z,w,h in [(-29,-1.8,4,4.8,2.85)]:
        g=Carving()
        for s in (-1,1):
            g.rod((x+w*.5*s,y,z-.08),(x+w*.5*s,y,z+h+.44),.09,"Wood")
        for j in range(7):
            u=x+w*(j/7-.5)
            a=z+h-.39*sin(pi*j/7)
            b=z+h-.39*sin(pi*(j+1)/7)
            g.loft([("Red" if j%2==0 else "Linen",
                     [(q,y-.71,k),(q,y+.71,k),(q,y+.71,k-.096),(q,y-.71,k-.096)])
                    for q,k in [(u,a),(u+w/7,b)]])
        for j in range(3):
            x1=x+w*(j-1)*.245
            g.block(x1,y+.14,z-.06,w*.24,.9,.76,"Wood")
            g.block(x1,y+.14,z+.68,w*.235,.86,.13,"Light")
            for i in range(4):
                u=x1+(.24 if i%2 else -.24)
                v=y+(.33 if i>1 else -.09)
                g.rod((u,v,z+.79),(u,v,z+1.07),.22,"Red" if j else "Olive",.115)
        g.emit("Cover_Awning")


def palms(g,x,y,z,h):
    g.rod((x,y,z-.16),(x-.15*h,y,z+h),h*.063,"Wood",.098)
    for j in range(11):
        theta=j*2.4+.46*x
        prev=(x-.15*h,y,z+h)
        for i in range(1,12):
            t=i/11
            pt=(x-.15*h+h*.57*cos(theta)*t,y+h*.57*sin(theta)*t,
                z+h+h*(.25*sin(pi*t)-.11*t*(j%3)))
            tone="Sage" if j%3 else "Olive"
            g.rod(prev,pt,h*.023*sin(pi*t)+.025,tone,.025,7)
            for side in (-1,1):
                u,v,w=pt
                length=.103*h*sin(pi*t)
                g.rod(pt,(u-side*length*sin(theta)+.067*cos(theta),
                          v+side*length*cos(theta)+.067*sin(theta),w-length*.44),.087,tone,.017,5)
            prev=pt


def objects():
    # 在东风下，船、驿道、流沙巨骨和秤各有自己的尺度。没有按台面数配给道具。
    from plates import LAND
    def top(name):
        return next(p.height for p in LAND if p.name == name)
    g=Carving()
    # 西城外连廊半陷入砂中；底脚直接扎进同一片高地。
    arch(g,-7.25,15.8,6.8,2.37,3.9,.74,.27)
    g.emit("Cover_WindDoor")
    small=Carving()
    for j in range(3):
        x=-10.07+j*.27
        small.rod((x,14.08,6.95),(x+.1,14.08,7.42+j*.29),.34,"Warm",.25)
    small.emit("Cover_Sill")
    # 东缘只露出沉船的一侧肋骨。由深至浅，肋板的方向接续残留龙骨。
    rib=Carving()
    roots=[]
    for j in range(7):
        q=j/6
        u,v=20.4+2.2*sin(q*pi*.68),-21.5+8.1*q
        roots.append((u,v,1.53))
        a=.47+sin(pi*q)*1.2
        prev=(u,v,1.22)
        for i in range(7):
            t=(i+1)/7
            pt=(u+a*(1-cos(t*1.5)),v-.28*t,1.4+a*1.31*sin(t*1.5))
            rib.rod(prev,pt,.13-.055*t,"Wood",.094-.04*t,10)
            prev=pt
    rib.emit("Cover_Hulk")
    # 几根圣柱指示高路的断口；只留一座完整帽尖。
    for j,(x,y,z,h,r) in enumerate([(-4,16.4,7,3.3,.7),(-6,18.4,7,1.55,.59),
                                   (3.62,11.3,5.5,1.85,.67),(5,14,5.5,1,.89)]):
        s=Carving()
        s.block(x,y,z-.1,r*1.6,r*1.5,.41,"Warm",.52,.82)
        s.block(x,y,z+.27,r,r,h,"Light",.52,.76)
        s.block(x,y,z+h+.24,r*.98,r*.97,.18,"Brass",.52)
        if j==0:
            s.block(x,y,z+h+.42,r*.9,r*.89,.85,"Turquoise",.52,.075)
        s.emit("Cover_SunLintel_%d"%j)
    # 斜坡接驿站。脚下埋入的石板有明确终点，而不是散在每块地面上。
    for name, pts in [
        ("Silo",[(-34,6),(-32,3),(-28,2),(-26,2),(-24,3)]),
        ("Cistern",[(-28,13),(-25,13),(-21,15),(-17,15)]),
        ("Prow",[(28,17),(31,17),(33,18),(34,18)]),
        ("Post",[(-9,20),(-8,17),(-8,13),(-8,9)])]:
        road=Carving()
        for (a,b),(c,d) in zip(pts,pts[1:]):
            n=round(((a-c)**2+(b-d)**2)**.5/.71)
            from math import atan2
            yaw=atan2(d-b,c-a)
            for j in range(n):
                t=(j+.5)/n
                for k in (-1,1):
                    if rng.random()<.19: continue
                    road.block(a+(c-a)*t+k*.31*sin(yaw),b+(d-b)*t-k*.31*cos(yaw),
                               top(name)-.07,.64,.57,.095+rng.uniform(-.012,.012),
                               "Amber" if rng.random()<.4 else "LinenSand",yaw+.083*rng.random(),.91)
        road.emit("Track_"+name)
    # 绿意只长在背风蓄水地。最前沿的枝叶低到不盖住起手棋子。
    grove=Carving()
    for x,y,z,h in [(-34,-3.2,4,4.4),(-33.3,-4.3,4,2.99),(-31.6,-5.55,4,3.61),
                    (14.55,-5.27,3,2.62),(16.9,-5.44,3,3.42)]:
        palms(grove,x,y,z,h)
    grove.emit("Orchard")
    # 担架、包裹、绳索与并排的滑轨围出卸货区。仓中整箱，岸上拆包，滩边只剩残船。
    for j,(x,y,h,w,c) in enumerate([(26,8,2,2.8,3),(36,16,2.5,1.7,2),(25,-10.7,1.5,2.3,1)]):
        g=Carving()
        g.block(x,y,h-.03,w,1.7,.22,"Deck")
        for i in range(c):
            a=x+w*((i+.5)/c-.5)
            if j==1:
                g.rod((a,y,h+.17),(a,y,h+.97),.33,"Wood",.4)
                g.ring(a,y,h+.67,.383,.058,"Brass")
            else:
                g.block(a,y,h+.17,w/c-.05,1.18,.9+.16*i,"Wood" if j==0 else "Linen")
                for s in (-1,1):
                    g.block(a,y+s*.38,h+.14,w/c,.083,.97+.16*i,"Brass" if j==0 else "Red")
        g.emit("Cover_Wharf_%d"%j)
    # 损毁船骨向岸上延续一条斜向龙骨，桅头的信号结也被风拽向左。
    keel=Carving()
    for a,b in zip(roots,roots[1:]):
        keel.rod(a,b,.17,"Wood",.161,10)
    keel.rod((26.12,-10.14,1.4),(26.36,-10.14,4.36),.125,"Wood",.059)
    keel.rod((26.36,-10.14,4.36),(24.65,-10.21,4.17),.23,"Red",.019,6)
    keel.emit("Cover_Tiller")
    # 靠外的石头已经散为一列风蚀残柱，所有小开口均落在坡脚，不占站面中心。
    for j,(x,y,h,rad,tilt) in enumerate([(-36,-13,2.3,2,.1),(-39,-13,4.3,1.76,.38),
                                        (33,-12,2.06,2.5,-.61),(35.88,-11,3.66,1.49,.7),
                                        (-11,-9,1.69,.98,.26),(-12.3,-9,1.1,.61,-.41)]):
        from yardang import strata
        from layout import Bank
        toe=Carving()
        strata(toe,Bank("",x,y,h,rad,.81*rad,tilt),True)
        toe.emit("Cover_Erosion_%d"%j)
    # 稀疏耐旱植物和砾石总在一侧形成小尾巴。略过门廊和棋子出生点。
    g=Carving()
    for x,y,z in [(-28,-4.8,4),(-31.6,7.3,4),(-26.2,1.3,4),(-22,16,5.5),
                  (-15.5,7,5.5),(-10.4,11,7),(-.1,16.3,7),(9.1,10,5.5),
                  (12,11.4,5.5),(35.8,14,2.5),(24.6,16,2.5),(18.9,3.6,4),
                  (9.6,4,4),(11,-5.3,3),(6.7,-10,3),(7.8,-17.6,2),(-4.95,-14.2,2),
                  (-14.45,-5.4,3.5),(-20,-17.2,1.5),(21.2,-11.9,1.5)]:
        for _ in range(rng.randint(5,12)):
            a=rng.random()*TAU
            r=rng.random()*.55
            g.rod((x,y,z-.07),(x+r*cos(a)-.17,y+r*sin(a),z+rng.uniform(.22,.72)),
                  .108,"Sage" if rng.random()<.47 else "Olive",.018,6)
        for j in range(4):
            u=x-.45-j*.19
            g.rod((u,y,z-.057),(u,y,z+.22/(j+1)),.19/(1+j*.4),"Warm",.074,7)
    g.emit("Grass")
    # 夕照下旧盐车道的车辙斜入，离城越远，破碎路基越少。
    trail=Carving()
    for i in range(11):
        x=-28+i*1.32
        y=-15.9+.62*sin(i*.41)
        for k in [-1,1]:
            trail.rod((x,y+k*.48,1.499),(x+.83,y+k*.48+.16*cos(i*.41),1.49),
                      .052,"Amber",.027)
    trail.emit("Ruts")
    # 风口下面的戈壁不是新的战术台，而是被掩埋的旧日晷，刻度还在沙里探出一角。
    relic=Carving()
    for j in range(11):
        a=.10+.235*j
        r=4.7
        h=-.38+1.66*sin(a)
        x,y=-17+r*cos(a),-26+r*sin(a)
        relic.block(x,y,-.57,.86,1.16,h+.72,"Light",a,.78)
        if j%3==0:
            relic.block(x,y,h+.14,.41,.75,.09,"Brass",a)
    relic.emit("Cover_Calendar")



def terrace_work():
    solar()
    town()
    vessel()
    objects()
