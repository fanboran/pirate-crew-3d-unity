"""连仓的商道经风口落到崖下。棚、石槽、铺面与木作沿各自实际的坡脚装配。"""
from random import Random
from math import cos, sin, pi
from carve import Carving, TAU
from yardang import arch

rng = Random(226)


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


def escarpment_stop():
    """崖壁和驿舍共用一块层岩；屋顶贴着岸走，而不在沙海上单独竖一个地标。"""
    from plates import Platform
    from yardang import terrace_body
    g = Carving()
    terrace_body(g, Platform("Stop", 8.6, [
        (20.0,23.7),(22.5,25.1),(26.9,25),(30.2,27.7),(34.4,28.4),
        (38.7,28),(41.1,25.7),(39.8,23.95),(36.8,24.09),(32.9,24.7),
        (30.3,24.4),(27.8,23.73),(24.9,23.45),(22.4,22.85)
    ]))
    terrace_body(g, Platform("Apron", 2.48, [
        (20.8,20),(24.9,20),(27.9,19.5),(31.3,20.1),(34.8,21.2),
        (38.4,21.1),(39,24.6),(34.5,25.1),(28,24.8),(22.4,22.7)
    ]))
    # 从前方能看见廊下是路，不是将黑色窗片贴在沙面上。后墙嵌在母岩里。
    for x,y,z,w,h in [(25.35,22.21,2.36,3.93,3.94),(32.83,23.33,2.36,6.55,4.22),(38,22.4,2.35,2.45,3.69)]:
        front=y-1.3
        g.block(x,y,z,w,2.9,h,"Adobe",taper=.89)
        g.block(x,front+.015,z+h-.45,w+.64,1.27,.27,"Light",taper=.86)
        g.block(x,y-.37,z+h-.14,w+.16,1.9,.23,"Warm",taper=.82)
        g.block(x,front-.28,z-.04,w+.65,.94,.15,"Light")
        for j in range(1 if w<4 else 2):
            u=x+((j+.5)/(1 if w<4 else 2)-.5)*w*.95
            g.block(u,front-.33,z+.11,1.38,.28,1.87,"Shadow")
            g.block(u,front-.54,z+1.94,1.74,.31,.19,"Wood")
            g.block(u,front-.68,z+.45,1.23,.1,.12,"Warm")
            for k in (-1,1):
                g.block(u+k*.75,front-.45,z,.19,.53,2.13,"Light",taper=.82)
            g.block(u,front-.26,z+2.69,.53,.21,.33,"Shadow")
        for k in (-1,1):
            g.rod((x+k*w*.43,front-.72,z+h-.22),(x+k*w*.43,y+.6,z+h-.33),.12,"Wood",.09)
    # 异形檐不是帆：低跨、顺驿道，与临岩屋身相接。
    bands = []
    for i in range(46):
        t=i/45
        u=29.45+7.05*t
        v=19.72+.5*t
        z=4.6+.52*t-.24*sin(pi*t)
        bands.append(("Red" if 8<i<12 or 31<i<34 else "LinenSand",
                      [(u,v,z),(u,v+2.35,z+.55),(u,v+2.35,z+.46),(u,v,z-.075)]))
    g.loft(bands)
    for x,v,top in [(29.45,19.72,4.6),(33.0,19.98,4.62),(36.5,20.25,5.12)]:
        g.rod((x,v,2.42),(x,v,top+.1),.088,"Wood",.076)
        g.rod((x,v,top-.63),(x,v+.54,top+.1),.062,"Wood")
    g.emit("Backdrop_EscarpmentStop")


def rift_approaches():
    """两岸旧铺面在缝边戛然而止。正面只留截断的材料方向，不给无碰撞的沙沟画落脚点。"""
    from layout import SHORES
    from plates import LAND
    from math import atan2, hypot
    guides = Carving()
    banks={p.name:p for p in LAND}

    def contains(x,y,ring):
        inside=False
        a,b=ring[-1]
        for c,d in ring:
            if (b>y)!=(d>y) and x<(c-a)*(y-b)/(d-b)+a:
                inside=not inside
            a,b=c,d
        return inside

    for name,u,v,tgt,phase in [
        ("Post",-8,9,"Star",0), ("Fork",8,2,"Star",1),
        ("Bell",-13,-3,"Moon",2), ("Well",6,-8,"Moon",3)]:
        t=banks[tgt]
        ring=banks[name].ring
        h=banks[name].height
        dx,dy=t.u-u,t.v-v
        q=hypot(dx,dy)
        f,g=dx/q,dy/q
        # 由当前承重面找走向槽口的第一个边缘，不能凭俯视印象摆到轮廓外。
        edge=0
        for n in range(int(q*24)):
            w=n/24
            if not contains(u+f*w,v+g*w,ring): break
            edge=w
        yaw=atan2(g,f)
        for j in range(5):
            w=edge-.56-j*.515
            for k in (-1,1):
                side=k*(.34+phase*.043)
                x,y=u+f*w-g*side,v+g*w+f*side
                length=.43 if (j+phase)%3 else .31
                width=.23 if (j+k+phase)%3 else .29
                if all(contains(x+f*d-g*e,y+g*d+f*e,ring)
                       for d in (-length*.6,length*.6) for e in (-width*.65,width*.65)):
                    guides.block(x,y,h-.063,length,width,.078,
                                 "Amber" if (j+k)%3 else "LinenSand",yaw,.83)
    guides.emit("RiftPavement")

    # 低一层固定断槽随地形弯折；落脚板消失仍留一处明确的空槽，
    # 槽口是裸露在沙海的层岩而非可跳的第三块台面。
    for b in [p for p in SHORES if p.scale]:
        bed=Carving()
        bands=[]
        side=1 if b.name=="Star" else -1
        for h,rad,col in [(-.55,1.24,"Warm"),(.03,1.18,"Warm"),
                          (.41,1.10,"Light"),(.69,1.07,"Warm"),(.76,.98,"Light")]:
            line=[]
            for j in range(42):
                t=TAU*j/42
                # 窄的槽背和泄沙面不互相复制。
                x,y=b.point(t,rad+.094*sin(t*3+side))
                line.append((x+.47*h*side,y+.51*h,.46*h+.11*sin(t+side)*max(h,0)))
            bands.append((col,line))
        bed.loft(bands)
        bed.emit("RiftSocket_"+b.name)


def objects():
    # 山口两侧保留驿道、岩槽、耕植和装卸件的相对尺度。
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
    # 担架、包裹、绳索与并排的滑轨围出卸货区。仓中整箱，岸上拆包，低岸是成捆的行李。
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
    # 低岸旗头只报风向。放在行进线之外，放开 Tail 到 Slip / Steps 的肩部。
    staff=Carving()
    staff.rod((26.12,-10.14,1.4),(26.36,-10.14,4.36),.125,"Wood",.059)
    staff.rod((26.36,-10.14,4.36),(24.65,-10.21,4.17),.23,"Red",.019,6)
    staff.emit("Cover_WindStaff")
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
    town()
    escarpment_stop()
    objects()
    rift_approaches()
