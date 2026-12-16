"""总装坞不是小浮台阵列。桔色曲柄座、暗绿检验机台、下层橙色坞舷各有连续的骨架。"""
from steel import *
from layout import decks as D
from aprons import outline


def inset(poly,amount):
    if not amount:
        return poly
    v=[Vector(p) for p in poly]
    normals=[]
    for a,b in zip(v,v[1:]+[v[0]]):
        q=b-a
        assert q.length>.01
        normals.append(Vector((-q.y,q.x)).normalized())
    def at(i):
        bisector=(normals[i]+normals[i-1]).normalized()
        return tuple(v[i]+bisector*(amount/normals[i].dot(bisector)))
    return [at(i) for i in range(len(v))]


def body(name,plan,z,colour,accent,waist=.0):
    # 一整块带内转折的巨型冲压外壳。腰线贯穿几个高度不同的工位，露出的角才包护板。
    assert sum(a[0]*b[1]-a[1]*b[0] for a,b in zip(plan,plan[1:]+[plan[0]]))>0, name
    m=surface()
    base=-.74 if not waist else waist
    depth=z-base
    profile=[(.00,.80,grey),(.12,.47,tin),(.23,.44,grey),(.29,.27,accent),
             (.38,.27,black),(.59,.34,grey),(.65,.08,tin),(.84,.0,colour),
             (.93,.0,grey),(1,.18,steel)]
    if depth<1.46:
        profile=[(.0,.5,grey),(.43,.13,accent),(.70,.0,grey),(1,.14,tin)]
    n=len(plan)
    def ring(f,d):
        return [(x,y,base+f*depth) for x,y in inset(plan,d)]
    last=None
    for f,d,col in profile:
        q=ring(f,d)
        if last is None:
            m.add(q,[tuple(reversed(range(n)))],mat=grey)
        else:
            m.add(last+q,[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)],mat=col)
        last=q
    m.add(last,[tuple(range(n))],mat=grey)
    emit(m,'Stop_Frame'+name)


def cornerbox(name,x,y,w,h,c,z,col,accent,base=.0):
    body(name,outline(x,y,w,h,c),z,col,accent,base)


def carriers():
    body('Cradle',[
        (-30.25,-10.65),(-28.20,-12.7),(-17.35,-12.7),(-15.86,-11.21),
        (-15.86,-5.18),(-13.84,-3.16),(-10.3,-3.16),(-8.25,-1.11),
        (-8.25,4.8),(-10.91,7.46),(-24.98,7.46),(-27.2,5.24),
        (-27.2,2.23),(-28.46,.97),(-28.46,-4.89),(-30.25,-8.52)],
        2.65,yellow,orange)
    body('Thrust',[
        (-26.87,6.02),(-25.11,4.26),(-9.16,4.26),(-6.81,6.61),(-6.81,15.81),
        (-10.42,19.42),(-21.7,19.42),(-24.1,17.02),(-24.1,12.8),(-26.87,10.03)],
        3.91,orange,yellow,1.02)
    cornerbox('Stator',-15.70,12.1,18.48,13.5,(3.57,1.65,3.19,2.88),1.66,grey,orange)
    cornerbox('Service',-13.69,6.91,13.28,5.11,(.93,1.35,.6,1.55),4.94,yellow,steel,3.57)
    cornerbox('DieSlot',-11.45,-1.0,6.16,4.06,(1.24,.81,.62,1.43),3.40,steel,orange,1.18)

    # 进料斗、上道和检验室共用一个带叉的机头；中间的凹口留给送检辊道。
    body('Kiln',[
        (-5.61,9.83),(-3.45,7.67),(-1.16,7.67),(.29,9.12),(.29,12.29),
        (3.13,15.13),(3.13,17.10),(5.64,19.61),(12.38,19.61),
        (14.43,21.66),(14.43,24.12),(12.42,26.13),(6.24,26.13),
        (4.39,24.28),(-4.47,24.28),(-6.93,21.82),(-6.93,17.1),(-5.61,15.78)],
        3.54,orange,green)
    cornerbox('Office',-2.48,10.46,5.54,5.9,(.84,.91,1.36,1.08),4.27,green,orange,2.50)
    cornerbox('QC',9.04,23.97,9.97,8.32,(1.95,1.37,.81,1.19),4.76,green,cream,2.71)
    body('Dispatch',[
        (13.94,3.72),(16.89,.77),(17.89,.77),(19.29,-.63),(19.29,-5.72),
        (21.08,-7.51),(24.99,-7.51),(26.28,-6.22),(26.28,-2.45),(25.01,-1.18),
        (25.01,6.95),(23.93,8.03),(23.93,14.4),(20.42,17.91),(20.42,22.68),
        (18.66,24.44),(16.74,24.44),(15.08,22.78),(15.08,13.43),(16.36,12.15),
        (16.36,9.80),(13.94,7.38)],2.32,green,orange)
    cornerbox('Winch',19.83,13.16,8.92,7.31,(1.34,2.08,1.23,.89),3.32,yellow,green,1.31)
    cornerbox('Dome',17.78,21.20,5.20,7.11,(1.12,1.30,.67,1.33),3.67,green,cream,1.92)
    cornerbox('Shipping',22.94,4.78,17.35,7.77,(1.77,1.01,1.6,1.95),2.78,blue,cream,.03)

    # 肘部的黄色减速箱不是孤岛：从两道滚床底下伸出轴套，在同一只 45° 转向壳体里收口。
    body('Elbow',[
        (5.03,-7.29),(6.08,-8.34),(15.18,-9.46),(18.23,-6.41),(18.23,-3.49),
        (15.13,-1.85),(12.53,-1.85),(10.76,-.08),(10.76,3.67),
        (9.74,4.69),(8.40,4.69),(7.32,3.61),(7.32,-2.84),(5.03,-5.13)],
        2.21,yellow,orange)
    cornerbox('Stock',-21.68,-18.69,19.00,9.88,(2.39,1.09,2.24,1.36),1.57,orange,yellow)
    cornerbox('CrossFeed',-10.63,-14.21,5.79,4.43,(1.08,1.76,1.19,1.10),1.03,steel,orange)
    body('Packing',[
        (-1.99,-16.57),(.41,-18.97),(4.37,-18.97),(5.15,-19.75),(11.54,-19.75),
        (13.04,-18.25),(13.04,-16.16),(11.55,-14.67),(6.39,-14.67),
        (3.22,-11.5),(-.64,-11.5),(-1.99,-12.85)],1.19,orange,yellow)
    cornerbox('Dock',23.72,-11.55,5.31,9.59,(.80,1.45,1.79,1.08),1.37,orange,cream)


def cheek(m,at,length,height,paint,angle=0,slots=4):
    """长边横向咬合到机架上，叠一道非对称通风口。局部 +X 横向，开口朝 -Y。"""
    local=surface()
    a=length*.5
    h=height
    pts=[(-a,.56*h),(-a+.47*h,.09*h),(a-.37*h,.09*h),
         (a,.46*h),(a,.91*h),(-a,.91*h)]
    p=surface()
    prism(p,pts,0,.22,paint)
    pts=[(-a+.46*h,.67*h),(-a+.78*h,.36*h),(a-.77*h,.36*h),
         (a-.44*h,.68*h),(a-.44*h,.75*h),(-a+.46*h,.75*h)]
    prism(p,pts,.22,.064,black)
    for j in range(slots):
        x=-a+.94*h+(length-1.94*h)*(j+.5)/slots
        prism(p,[(x-.19,.36*h),(x-.02,.36*h),(x+.19,.75*h),(x+.02,.75*h)],.276,.09,tin)
    embed(local,p,pitch=pi/2)
    for s in (-1,1):
        pipe(local,(s*(a-.21*h),-.18,.69*h),(s*(a-.21*h),-.28,.69*h),.085,grey,8)
    embed(m,local,at,yaw=angle)


def yoke(m,a,b,wide,tall,paint,contact=None):
    """从两个高度/方向不同的插座长出同一根 I 型长梁，腹内有一条嵌色。"""
    u,v=Vector(a),Vector(b)
    length=(v-u).length
    right=(v-u).normalized().cross(Vector((0,0,1))).normalized()
    up=right.cross((v-u).normalized()).normalized()
    w=wide*.5
    for x0,x1,y0,y1,col in [
            (-w,w,-.5,-.28,grey),(-.77*w,.77*w,-.28,.30,paint),
            (-w,w,.30,.45,steel),(-.94*w,.94*w,.45,.50,grey)]:
        xyz=[tuple(p+right*x+up*(y*tall)) for p in (u,v) for x,y in
             [(x0,y0),(x1,y0),(x1,y1),(x0,y1)]]
        mesh=contact if contact is not None and y1==.50 else m
        mesh.add(xyz,[(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0),(0,1,2,3),(4,7,6,5)],mat=col)
    if length>3.1 and wide>1:
        # 折肩止口的深槽只出现在需要伸缩的梁轴上；中间留开，便于从远处读出机构朝向。
        def inlay(path,z,colour):
            xyz=[tuple(u.lerp(v,t)+right*k+up*(.5*tall+z)) for t,k in path]
            m.add(xyz,[tuple(reversed(range(len(xyz))))],mat=colour)
        rim=w*.51
        for sign in (-1,1):
            a0,a1=(.23,.78) if sign<0 else (.19,.68)
            t=.32/length
            path=[(a0,0),(a0+t,rim*sign),(a1-t,rim*sign),(a1,0)]
            inlay(path if sign<0 else path[::-1],.013,black)
            k=w*sign*.72
            q=min(.069,w*.12)
            inlay([(.19,k-q),(.82,k-q),(.82,k+q),(.19,k+q)],.023,steel)
        for i in range(4):
            t=.47+i*.284/length
            q=.128/length
            inlay([(t,-rim*.78),(t+q,-rim*.78),(t+q+.23/length,rim*.78),
                   (t+.23/length,rim*.78)],.025,paint if i==0 else tin)
    if length>3.1:
        for s in (-1,1):
            offset=right*s*w*.792
            cable(m,[u+offset,v+offset],min(.088,tall*.105),black,False)


def cable(m,points,r,col,ends=True):
    v=[Vector(p) for p in points]
    m.tube(v,r,seg=12,mat=col,smooth=True)
    if ends:
        for a,b in ((v[0],v[1]),(v[-1],v[-2])):
            d=(b-a).normalized()
            pipe(m,a-d*r,a+d*(2.06*r),r*1.46,grey,12)
            pipe(m,a+d*(1.37*r),a+d*(1.77*r),r*1.57,steel,12)


def loop(m,a,b,sag,col,r=.15):
    u,v=Vector(a),Vector(b)
    cord=[u.lerp(v,k/14)+Vector((0,0,-4*sag*(k/14)*(1-k/14))) for k in range(15)]
    cable(m,cord,r,col)


def transfer():
    # 过渡板是实际地形。可站板单独承担碰撞；下层斜梁、软管、外侧罩作为低于板底的结构。
    body=surface()
    trim=surface()
    def link(a,b,breadth,paint,ribs=0):
        u,v=Vector(a),Vector(b)
        d=(v-u).normalized()
        side=Vector((d.y,-d.x,0)).normalized()
        up=side.cross(d).normalized()
        assert up.z>0
        w=breadth/2
        def plank(lo,hi,l,r,z,thick,mat,solid=False):
            pts=[tuple(u.lerp(v,t)+side*x+up*y)
                for y in (z-thick,z) for t,x in ((lo,-l),(lo,r),(hi,r),(hi,-l))]
            (body if solid else trim).add(pts,[(0,3,2,1),(4,5,6,7),(0,1,5,4),
                (1,2,6,5),(2,3,7,6),(3,0,4,7)],mat=mat)
        plank(0,1,w,w,.0,.29,grey,True)
        plank(.04,.96,w-.1,w-.1,.009,.019,tin)
        for j in range(ribs):
            q=(j+.5)/ribs
            plank(q-.21/ribs,q+.21/ribs,w-.26,w-.26,.032,.024,steel)
        for s in (-1,1):
            low,high=(w-.21,w-.025) if s>0 else (-w+.025,-w+.21)
            plank(.06,.94,-low,high,.038,.019,paint)
            pos=side*(w-.23)*s
            yoke(trim,u+pos-up*.51,v+pos-up*.51,.53,.62,paint)
    # 冲床和飞轮采用不同过渡：换模槽是宽斜面，近侧是短铰接翻板。
    link((-11.84,1.18,4.232),(-11.84,3.69,5.738),3.11,yellow,6)
    link((-20.59,-7.67,3.737),(-20.59,-7.28,3.488),3.73,orange)
    link((-24.30,2.1,3.485),(-24.30,2.73,4.733),2.18,orange,3)
    link((-9.67,9.70,5.73),(-9.67,10.44,4.73),2.36,yellow,3)
    link((9.08,-6.50,3.225),(9.99,-6.5,2.977),2.88,yellow,2)
    # 七级扇形铰梯：起点沿下层 135° 切面，上端咬合直线带头。每级只有一个平面。
    # 过去整块斜桥穿进了高处滚床，撤掉重复顶面；台阶以下是同一块连续的可落斜楔。
    def elbow():
        def span(t):
            left=Vector((9.823,-1.148,2.98)).lerp(Vector((7.80,.814,3.98)),t)
            right=Vector((11.047,.077,2.98)).lerp(Vector((10.29,.814,3.98)),t)
            return left,right
        for i in range(7):
            a,b=span(i/7)
            c,d=span((i+1)/7)
            q=[a,b,d,c]
            pts=[tuple(v+Vector((0,0,h))) for h in (-.31,-.006) for v in q]
            body.add(pts,[(4,5,6),(4,6,7),(0,3,2,1),(0,1,5,4),
                          (1,2,6,5),(2,3,7,6),(3,0,4,7)],mat=grey)
            for u,v,col in [(0,.081,yellow),(.081,.919,steel),(.919,1,yellow)]:
                # 铰梯端部与中段共边，不用一整片覆盖再贴两条黄色贴花。
                corners=[a.lerp(b,u),a.lerp(b,v),c.lerp(d,v),c.lerp(d,u)]
                prism(trim,[(p.x,p.y) for p in corners],a.z-.009,d.z-a.z+.009,col)
    elbow()
    link((9.0,18.37,3.986),(9.0,19.66,5.477),3.04,green,4)
    link((-2.19,13.37,4.976),(-2.19,14.62,4.236),2.31,green,4)
    link((19.8,8.912,3.482),(19.8,9.41,3.978),2.85,yellow,2)
    link((17.8,16.779,3.985),(17.8,17.91,4.236),2.20,green,3)
    link((24.13,-9.076,2.238),(24.13,-8.028,2.738),2.65,orange,3)
    link((-12.09,-14.91,2.48),(-11.24,-14.91,1.99),1.84,orange,2)
    link((5.40,-15.47,2.16),(6.27,-15.88,1.944),2.10,orange,3)
    emit(body,'Stop_Couplers')
    emit(trim,'JointTrim')


def web():
    m=surface()
    caps=surface()
    # 一个斜贯检修口的剖切面。台下只在有缺口的方向追出管线。
    for at,length,h,paint,angle,n in [
        ((-19.98,-12.72,.16),5.17,1.69,orange,0,7),((-15.86,-8.38,.28),4.61,1.8,yellow,pi/2,5),
        ((-13.15,4.33,2.2),7.2,1.40,yellow,0,10),((-13.6,4.28,3.98),6.99,1.06,grey,0,8),
        ((-25.12,-23.64,.0),7.38,1.12,orange,0,8),((-.18,24.32,.43),4.34,1.67,orange,pi,5),
        ((-2.46,7.64,2.06),3.15,1.37,green,0,3),((5.9,19.78,2.17),3.55,1.33,green,0,4),
        ((-15.88,-23.65,.0),3.81,1.1,red,0,5),((27.8,.94,.39),4.26,1.66,blue,0,6),
        ((31.58,4.63,.22),4.75,1.71,blue,pi/2,7),((19.91,9.48,2.41),5.55,1.03,yellow,0,9),
        ((2.33,-18.94,.12),3.16,1.01,orange,0,4),((8.35,-19.71,.02),4.35,1.03,steel,0,6),
        ((26.34,-11.69,.09),5.01,1.03,orange,pi/2,7)]:
        cheek(m,at,length,h,paint,angle,n)
    # 沿水的下斜叉臂、下盘和高架轨道。连续的暗色内骨架让三只圆台成为同一座机构的一部分。
    for a,b,w,h,c in [
        ((-19,-4,2.13),(-11,-6.5,1.71),2.6,1.48,yellow),
        ((-18,-13.5,.71),(-10.32,-5.50,1.14),1.66,1.16,orange),
        ((-28,-17.4,.79),(-28,-11.48,1.62),1.57,1.02,red),
        ((24.37,1.49,1.55),(28.04,4.43,1.86),1.50,.92,blue),
        ((-11,-15.77,.43),(-6.5,-20.8,.41),1.62,.85,orange),
        ((-6.5,-20.8,.40),(1.49,-15.18,.57),1.77,1.04,orange),
        ((-9.55,-12.4,.79),(-9.55,-6.50,1.33),1.43,1.04,orange),
        ((.34,-13.34,.63),(.34,-5.92,1.30),1.53,1.21,yellow),
        ((8.59,-15.55,.49),(13.58,-6.72,1.63),1.93,1.19,orange),
        ((14.49,-4.20,1.41),(19.81,4.52,1.59),2.11,1.28,yellow),
        ((12.68,-16.52,.49),(17.3,-13.60,.48),1.68,.88,orange),
        ((17.30,-13.6,.46),(23.26,-12.36,.63),1.47,.82,orange),
        ((-10.24,-.29,2.11),(-.60,2.10,1.54),2.34,1.14,yellow),
        ((-.60,2.10,1.54),(9.0,4.23,1.49),2.39,1.29,yellow),
        ((-.60,2.10,1.54),(-.6,-6.50,1.15),1.58,1.12,yellow),
        ((-.60,2.10,1.55),(-2.52,10.03,2.28),1.95,1.27,green),
        ((-8.62,15.72,2.51),(-3.64,19.82,2.48),1.84,1.23,orange),
        ((-.23,10.29,3.14),(9.01,10.29,1.80),1.81,1.23,green),
        ((9.0,13.68,1.91),(16.41,13.68,2.26),1.73,1.07,yellow),
        ((11.48,22.57,3.20),(17.9,22.57,2.26),2.48,1.28,green),
        ((23.54,3.46,1.27),(23.54,-10.10,.49),1.70,1.24,orange)]:
        yoke(m,a,b,w,h,c,caps)
    for a,b,col in [((-10.8,-6.5,1.15),(10,-6.5,1.15),yellow),
                    ((9.,.7,1.81),(9.,19.60,1.81),green)]:
        yoke(m,a,b,2.80,.99,col,caps)
    emit(caps,"Stop_BraceTops")
    # 回转盘中心的轴套；剖开的侧面能看到供给线和限位刻度。
    p=D['Turntable']
    axis=surface()
    axis.lathe([(1.97,-.79),(2.76,-.14),(2.76,.29),(2.34,.55),(2.34,1.21),
             (1.92,1.43),(1.92,2.12)],seg=64,mat=grey,smooth=False)
    embed(m,axis,(p.x,p.y,0))
    for z,r,col in ((.26,2.53,orange),(.78,2.23,yellow),(1.68,1.86,steel)):
        m.torus(r,.152,seg=56,sides=8,at=(p.x,p.y,z),mat=col)
    emit(m,'Spine')


def hoses():
    m=surface()
    for a,b,sag,r,colour in [
        ((-16.39,-8.35,2.61),(-9.71,-8.16,2.14),1.49,.21,orange),
        ((-16.51,-8.77,2.55),(-9.40,-8.21,2.16),1.78,.147,black),
        ((-8.18,-11.77,1.58),(-2.12,-13.69,1.46),1.05,.15,steel),
        ((-8.08,-12.30,1.44),(-2.02,-13.99,1.22),1.39,.21,black),
        ((-7.85,-1.95,3.54),(-3.34,.51,2.68),1.82,.21,orange),
        ((-7.86,-1.39,3.53),(-3.59,.90,2.55),1.58,.16,rubber),
        ((1.78,1.64,2.71),(7.35,2.72,2.62),1.74,.22,orange),
        ((1.74,1.22,2.66),(7.44,2.33,2.53),1.88,.12,rubber),
        ((-.10,8.17,4.44),(7.24,11.07,2.97),2.47,.28,green),
        ((.05,8.57,4.41),(7.23,11.56,2.96),2.16,.16,steel),
        ((-7.19,6.15,5.11),(-5.15,7.92,4.31),1.11,.20,black),
        ((-7.47,6.47,4.96),(-5.34,8.18,4.20),1.38,.16,orange),
        ((10.88,10.84,2.98),(15.98,11.96,3.47),1.59,.13,black),
        ((10.88,11.27,2.82),(15.97,12.41,3.40),1.25,.22,yellow),
        ((11.69,-1.05,2.42),(16.65,1.12,2.65),1.41,.20,black),
        ((11.05,-1.43,2.31),(16.34,1.56,2.72),1.73,.18,yellow),
        ((15.35,-7.24,2.18),(18.47,-12.78,.94),1.21,.17,black),
        ((15.80,-7.30,2.21),(18.88,-12.85,.94),1.15,.16,orange),
        ((16.23,-5.39,2.51),(20.3,-5.21,2.15),1.25,.22,orange),
        ((16.23,-5.88,2.37),(20.1,-5.72,2.16),1.67,.23,tin),
        ((6.78,-7.69,2.03),(6.66,-15.49,1.36),1.35,.24,rubber),
        ((6.36,-7.90,2.12),(6.26,-15.45,1.43),1.22,.15,orange),
        ((-6.88,14.05,3.83),(-3.7,14.83,3.57),1.96,.21,orange)]:
        loop(m,a,b,sag,colour,r)
    # 线鼻子落在壳体或轴孔里；截断端不露在跨空处。
    for fx,fy,z,face,col in [(-.46,8.46,4.40,0,green),(-7.86,-1.6,3.51,pi/2,orange),
                            (-5.10,8.02,4.24,-pi*.25,steel),(-7.24,6.29,4.95,pi/2,orange)]:
        socket=surface()
        plate(socket,(1.05,.43,.66),(0,0,-.33),.1,grey)
        plate(socket,(1.27,.21,.22),(0,.0,.15),.05,col)
        embed(m,socket,(fx,fy,z),face)
    emit(m,'PressureLines')


def make():
    carriers()
    web()
    transfer()
    hoses()
