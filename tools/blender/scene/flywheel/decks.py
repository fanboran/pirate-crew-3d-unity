"""承重的是平整的甲板表壳。铆钉、护裙、链条不生成碎碰撞。"""
from steel import *
from layout import decks, STEP


def grid(m,p):
    # 2m 铆接板有真正的边界，只有检修位有浅色防滑砖。
    a,b=p.w*.5,p.d*.5
    nx=max(2,round(p.w/2))
    ny=max(2,round(p.d/2))
    for i in range(1,nx):
        x=-a+i*p.w/nx
        band(m,x,0,.002,.044,p.d-.5,grey)
        for k in range(1,ny):
            y=-b+k*p.d/ny
            dot(m,x+.145,y+.135,.003,.066,steel,n=6,h=.018)
    for i in range(1,ny):
        band(m,0,-b+i*p.d/ny,.003,p.w-.5,.041,grey)
    if p.kind in ('apron','yard','shelf'):
        n=nx-2
        if n>0:
            for i in range(1,nx-1):
                x=-a+(i+.5)*p.w/nx
                band(m,x,-b+p.d/ny*.5+.14,.021,p.w/nx-.065,p.d/ny-.32,cream,h=.018)
                band(m,x,-b+.49,.039,p.w/nx-.35,.09,tin)
                dot(m,x-.6,-b+.72,.039,.06,grey,h=.013)
        if p.kind=='yard':
            for i in range(1,ny-1):
                band(m,-a+p.w/nx*.5+.14,-b+(i+.5)*p.d/ny,.022,p.w/nx-.34,p.d/ny-.062,cream)
    if p.kind in ('engine','thermal','press'):
        strip(m,(0,-b+.32,.019),0,min(6,p.w-3),.32)


def skirt(m,p,paint):
    a,b=p.w*.5,p.d*.5
    for t,span,breadth in [(0,a,b),(pi/2,b,a),(pi,a,b),(-pi/2,b,a)]:
        # 侧裙退到承重甲板下面，分段涂装；允许靠近运动轨道的边保持净空。
        local=surface()
        n=max(1,round((span*2-1.5)/3.5))
        lip=span-p.cut-.14
        w=2*lip/n
        for i in range(n):
            x=-lip+(i+.5)*w
            plate(local,(w-.14,.085,.41),(x,-breadth-.024,-.74),.022,cream)
            band(local,x,-breadth-.074,-.641,w-.19,.033,paint,h=.115)
            for s in (-1,1):
                pipe(local,(x+s*(w*.5-.26),-breadth-.071,-.46),
                     (x+s*(w*.5-.26),-breadth-.10,-.46),.052,grey,8)
            if w>2.25:
                plate(local,(w-.5,.12,.23),(x,-breadth+.24,-1.28),.035,rubber)
                for j in range(3):
                    band(local,x+.34*(j-1),-breadth+.166,-1.23,.24,.05,cyan,h=.086)
        if span>2.5:
            marks(local,(-lip,-breadth+.06,-.236),(lip,-breadth+.06,-.236),.11,.13)
        if t==0 and span>3.5 and p.kind not in ('engine','radio'):
            M.ladder(local,(lip-.58,-breadth-.18,-1.76),h=1.78,w=.6)
        embed(m,local,yaw=t)

    # 带悬舱的工字梁，板底收成一列厚铸件。
    for i in (-1,1):
        for j in (-1,1):
            x,y=i*(a-.97),j*(b-.97)
            m.cyl(.49,.48,(x,y,-1.99),seg=16,mat=grey)
            m.cyl(.51,.17,(x,y,-2.16),seg=20,mat=steel)
            m.cyl(.31,.27,(x,y,-2.43),seg=20,r_top=.43,mat=black)
            m.cyl(.25,.05,(x,y,-2.48),seg=20,mat=cyan)
    if a>4.5:
        for s in (-1,1):
            for j in range(2):
                pipe(m,((-a+.91)*(1-j),s*(b-.88),-1.71),
                     ((a-.91)*j,s*(b-.88),-2.05),.145,grey)


def yard(p):
    m,t=surface(),surface()
    # 端盖的倾角、夹缝和甲板标高一次成形，端口用深色和冷反光分开。
    paint={'thermal':orange,'radio':green,'shelf':tin,'apron':yellow}.get(p.kind,yellow)
    housing(m,p.w*.5,p.d*.5,p.cut,[
        st(-1.76,.78,steel),st(-1.5,.49,grey),st(-1.0,.30,black),
        st(-.84,.30,steel),st(-.76,0,grey),st(-.29,0,black),st(-.24,0,grey),
        st(-.13,0,steel),st(0,.13,tin)],top_mat=tin)
    grid(t,p)
    skirt(t,p,paint)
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
    n=round(length/.55)
    for i in range(1,n):
        x=-a+i*length/n
        band(trim,x,0,.003,.032,breadth-1.18,black)
    for side in (-1,1):
        y=side*(b-.38)
        band(trim,0,y,.005,length-1.6,.43,yellow)
        for x in (-a+.88,a-.88):
            strip(trim,(x,0,.017),pi/2,breadth-1.36,.41,cream)
        # 下垂的托辊、轮毂与托臂，连续传送线只有一份几何。
        for i in range(11):
            x=(-a+1.25)+i*(length-2.5)/10
            pipe(trim,(x,y,-.81),(x,side*(b+.015),-.81),.53,grey,24)
            pipe(trim,(x,side*(b+.015),-.81),(x,side*(b+.15),-.81),.41,steel,24)
            pipe(trim,(x,side*(b+.15),-.81),(x,side*(b+.24),-.81),.245,black,20)
            pipe(trim,(x,side*(b+.24),-.81),(x,side*(b+.34),-.81),.155,orange,8)
        for i in range(-2,3):
            band(trim,i*2.8,y,.019,.7,.24,black)
            band(slats,i*2.8,y,.034,.46,.14,cyan)
        for i in range(4):
            k=(-1.5+i)*STEP*.72
            band(trim,k,y,.018,.12,.45,cream)
    for u in (-STEP,0,STEP):
        for j in (-1,1):
            c=cream if j>0 else yellow
            prism(trim,[(-.6,-1.15),(-.14,-1.15),(.63,0),(-.14,1.15),(-.6,1.15),(.17,0)],
                  .017,.025,c,at=(u+.36*j,0,0))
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
        band(t,.552*r*cos(a),.552*r*sin(a),.004,.397*r,.055,grey,a)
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
        embed(groups.setdefault(sector,surface()),details,p.origin)
    for k,m in groups.items():
        emit(m,'Outfit_'+k)
