"""承重的是平整的甲板表壳。铆钉、护裙、链条不生成碎碰撞。"""
from steel import *
from layout import decks, STEP


import aprons


def undercut(t,p):
    # 压边朝着设备接缝收住，临水的检修口才长出护舷。
    if p.key in ('Operator','Stock','Receipt','Packer','Freight','Kiln','Pack'):
        span=p.w*.5-p.cut-.18
        if span>1.27:
            for s in (-1,1):
                plate(t,(.61,.27,.73),(span*s*.79,-p.d*.5+.02,-.93),.082,rubber)
                plate(t,(.69,.31,.18),(span*s*.79,-p.d*.5+.01,-.61),.047,steel)
    if p.key in ('Stock','Gallery','Gauge'):
        M.ladder(t,(-p.w*.5+p.cut+.71,-p.d*.5-.18,-1.86),h=1.90,w=.7)
    if p.key in ('Gallery','Winch','Pack'):
        for side in (-1,1):
            x=(p.w*.5-p.cut-.58)*side
            # 托臂朝向下面共同的机架，而不是给每块台面各做四只脚。
            pipe(t,(x,-p.d*.5+.32,-.7),(x*.78,.0,-2.74),.26,steel)
            pipe(t,(x,-p.d*.5+.32,-.66),(x*.89,-p.d*.25,-1.72),.39,orange)


def yard(p):
    m,t=surface(),surface()
    paint={
        'engine':orange,'thermal':orange,'radio':green,'shelf':steel,
        'apron':yellow,'yard':steel,'shipping':orange,'press':yellow
    }[p.kind]
    if p.key in ('Sensor','Gauge','Pack'):
        paint=green
    # 工位面板只有一层上盖；其下是连续的机身，深色槽口中露出一小段侧壁。
    housing(m,p.w*.5,p.d*.5,p.cut,[
        st(-1.18,.54,grey),st(-.83,.38,black),st(-.63,.24,steel),
        st(-.58,0,grey),st(-.30,0,paint),st(-.25,0,black),
        st(-.12,0,grey),st(0,.12,steel)],top_mat=tin)
    aprons.floor(m,p)
    undercut(t,p)
    return emit(m,'Deck_'+p.key,p.origin),t


def roller(p):
    """两侧挂耳和护栏都低于带面；起跳时不蹭一排隐形小台阶。"""
    length,breadth=max(p.w,p.d),min(p.w,p.d)
    yaw=0 if p.w>p.d else pi/2
    a,b=length*.5,breadth*.5
    chassis,trim,moving,slats=surface(),surface(),surface(),surface()
    housing(chassis,a,b,.72,[
        st(-1.52,.72,grey),st(-1.2,.41,yellow),st(-.74,.41,black),
        st(-.5,.41,steel),st(-.25,0,grey),st(-.10,0,steel),st(0,.10,rubber)])
    # 动片在两头挡块下面循环。每个箭头间十节，姿态由真正的进位距离而非游戏时钟决定。
    tread=surface()
    n=int((length-2.06)/.55)
    for i in range(n):
        x=(i-n*.5)*.55
        band(tread,x,0,.003,.052,breadth-1.18,black,h=.007)
        for side in (-1,1):
            band(tread,x-.08,side*(b-.72),.011,.19,.088,grey,h=.006)
    emit(tread,'Tread_'+p.key,p.origin,yaw)
    # 基座与警示斜纹只生一次，动片在其下换相。旧版放在 side 循环内，完全相同的两层会闪。
    for x in (-a+.88,a-.88):
        strip(trim,(x,0,.021),pi/2,breadth-1.36,.41,cream)
    for side in (-1,1):
        y=side*(b-.38)
        band(trim,0,y,-.005,length-1.6,.43,yellow,h=.023)
        # 下垂的托辊、轮毂与托臂，连续传送线只有一份几何。
        for i in range(11):
            x=(-a+1.25)+i*(length-2.5)/10
            pipe(trim,(x,y,-.81),(x,side*(b+.015),-.81),.53,grey,24)
            pipe(trim,(x,side*(b+.015),-.81),(x,side*(b+.15),-.81),.41,steel,24)
            pipe(trim,(x,side*(b+.15),-.81),(x,side*(b+.24),-.81),.245,black,20)
            pipe(trim,(x,side*(b+.24),-.81),(x,side*(b+.34),-.81),.155,orange,8)
        for i in range(-2,3):
            band(trim,i*2.66,y,.018,.62,.24,black)
            band(slats,i*2.66,y,.032,.46,.14,cyan)
        for i in range(4):
            k=(-1.5+i)*STEP*.72
            band(trim,k,y,.018,.12,.41,cream)
    for u in (-STEP,0,STEP):
        for j in (-1,1):
            c=cream if j>0 else yellow
            prism(trim,[(-.6,-1.15),(-.14,-1.15),(.63,0),(-.14,1.15),(-.6,1.15),(.17,0)],
                  .020,.019,c,at=(u+.36*j,0,0))
    # 外露的链条标记在支架内作一次完整步进。引导箭头留在原位供玩家判断方向。
    for side in (-1,1):
        pipe(trim,(-a+.7,side*(b-.47),-1.56),(a-.7,side*(b-.47),-1.56),.16,grey)
        for i in range(8):
            plate(moving,(.65,.36,.16),((i-3.5)*1.65,side*(b-.51),-1.71),.056,yellow)
    t=surface()
    embed(t,trim,yaw=yaw)
    emit(moving,'Chain_'+p.key,p.origin,yaw)
    emit(slats,'Pilot_'+p.key,p.origin,yaw)
    return emit(chassis,'Deck_'+p.key,p.origin,yaw),t


def spool(p):
    m,t=surface(),surface()
    r=p.w*.5
    main=p.kind=='jig'
    coat=yellow if main else orange
    # 盘面平整，边缘真实收肩；线盘的绕线可从侧视读出层层起伏。
    m.lathe([(r*.54,-1.93),(r-.26,-1.69),(r-.10,-1.58),(r-.10,-1.41),
             (r*.71,-1.32),(r*.71,-.42),(r-.19,-.36),(r,-.22),(r,-.10),(r-.12,0)],
            seg=72,smooth=False,mat=tin)
    for i in range(4):
        t.torus(.71*r+.094,.109,seg=72,sides=10,at=(0,0,-.56-.207*i),mat=steel if main else rubber)
    collar(t,r-.07,r+.033,-.21,.12,coat)
    collar(t,.84*r,r-.14,.003,.043,coat)
    collar(t,r*.755,r*.832,.003,.042,grey)
    collar(t,.26*r,.335*r,.003,.043,cream)
    collar(t,.18*r,.257*r,.005,.041,grey)
    dot(t,0,0,.004,r*.17,steel,24,h=.044)
    bolt_ring(t,8,.295*r,.046,.055,steel,.5)
    for i in range(12):
        a=i*tau/12
        # 四个实心键位的槽到键边截止，二者不再互穿。
        r1=.3535*r
        r2=.628*r-.31 if not i%3 else .7505*r
        mid=(r1+r2)*.5
        band(t,mid*cos(a),mid*sin(a),0.,r2-r1,.055,grey,a)
        dot(t,.79*r*cos(a),.79*r*sin(a),.047,.078,steel)
        if i%3==0:
            band(t,.63*r*cos(a),.63*r*sin(a),.006,.55,.55,cream,a)
    if main:
        race=surface()
        collar(race,r-.34,r-.03,-1.34,.64,grey)
        for j in range(24):
            a=j*tau/24
            box(race,(.5,.65,.48),(r*cos(a),r*sin(a),-1.28),
                .08,.08,.06,orange,steel,yellow,rz=a)
        emit(race,'IndexRing',p.origin)
    return emit(m,'Deck_'+p.key,p.origin),t


def make():
    groups={}
    for p in decks.values():
        factory=roller if p.kind=='belt' else spool if p.kind in ('jig','reel') else yard
        _,details=factory(p)
        sector=str(int((p.x+30)//16))+str(int((p.y+30)//16))
        if details.verts:
            embed(groups.setdefault(sector,surface()),details,p.origin)
    for k,m in groups.items():
        emit(m,'Outfit_'+k)
