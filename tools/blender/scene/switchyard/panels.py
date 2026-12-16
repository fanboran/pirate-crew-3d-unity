"""大色块印刷的地址环。可站面和遮挡物各自使用真实的外壳碰撞。"""
from math import radians, hypot
from machining import *
from layout import BOARDS, GATES, START, inside


def print_bus(foil,b):
    """沿长轴的双轨直通母线与从芯片触点扇出的折线。版图信号保留大片连续亮色。"""
    y = b.h
    w,d = b.width*.5,b.depth*.5
    for side in (-1,1):
        for k in range(3):
            v=(k-1)*.28
            pts=[b.xy(side*u,side*z) for u,z in [
                (.71,v),(w*.53,v),(w*.53+.37,v+.37),(w-.23,v+.37)]]
            foil.line(pts,y+.026,.156 if k==1 else .090,STREAM if k!=1 else MINT,k*.45)
        for j in range(2):
            x=.35+j*.31
            chain=[(x,.75),(x,1.05),(x+.34,1.39),(x+.34,d-.52)]
            pts=[b.xy(side*u,side*v) for u,v in chain]
            if not all(inside(p,b.outline(.31)) for p in pts):
                continue
            foil.line(pts,y+.027,.094,STREAM if j else TRACE)
            foil.box(*pts[-1],y+.034,.23,.23,0,MILK if j else MINT,.03,radians(b.turn)*b.side)
    # 大面积的方焊盘，没有额外的格线贴花。
    a = radians(b.turn)*b.side
    foil.box(b.x,b.z,y+.042,1.94,1.94,0,MINT,.10,a)
    foil.box(b.x,b.z,y+.054,1.67,1.67,0,WALL if b.key[:-1] in {s[0] for s in START} else TRACE,.04,a)
    for u in (-.88,.88):
        for v in (-.88,.88):
            foil.box(*b.xy(u,v),y+.061,.22,.22,0,MILK,0,a)


def cartridge(frame,foil,cover,b):
    """高机柜让开从中心进入的两条切线，底座触地。"""
    t = radians(b.turn)
    r = 1.91 / hypot(b.x,b.z)
    u = (abs(b.x)*cos(t)+b.z*sin(t))*r
    v = (-abs(b.x)*sin(t)+b.z*cos(t))*r
    angle=radians(b.turn)*b.side
    x,z = b.xy(u,v)
    y = b.h
    height = 1.56 if b.key.startswith('Cache') else .97
    radius = 1.17
    assert all(inside(q,b.outline()) for q in rect(x,z,radius,radius,.18,angle)),b.key
    cover.box(x,z,y+height,radius,radius,height,WALL,.13,angle,HULL)
    frame.box(x,z,y+.18,1.37,1.37,.18,JADE,.17,angle,INK)
    if height>1.4:
        for h in [.42,.91]:
            frame.box(x,z,y+h,1.27,1.27,.13,MINT,.13,angle)
    frame.box(x,z,y+height-.06,1.30,1.30,.22,NICKEL,.12,angle,TRACE)
    foil.box(x,z,y+height+.014,1.02,1.02,0,MINT,.10,angle)
    foil.box(x,z,y+height+.027,.68,.68,0,MILK,.07,angle)


def substrate(b,plate):
    # 玻纤基板、浅绿铜层、内收的接地背板。站面边界就是可碰撞模型的外边，外面没有假唇。
    ring=b.outline()
    h=b.h
    plate.slab(ring,h,.45,DECK,JADE)
    plate.slab(b.outline(.06),h-.45,.13,NICKEL,MINT)
    plate.slab(b.outline(.16),h-.58,.43,WALL,HULL)
    plate.slab(b.outline(.31),h-1.01,.18,TRACE,JADE)


def switch(b):
    """可切换触点。合闸是完整的白绿大圆盘；断开只在虚空边缘保留四个断开的角。"""
    plate=Part('Deck_'+b.key)
    lit=Part('Plug_'+b.key)
    wait=Part('Sleep_'+b.key)
    lock=Part('Lock_'+b.key)
    x,z,h=b.x,b.z,b.h
    substrate(b,plate)
    lit.disc(x,z,h+.017,2.36,0,FLUX,24)
    lit.disc(x,z,h+.033,2.04,0,TRACE,24)
    lit.disc(x,z,h+.049,1.80,0,JADE,24)
    angle=0 if b.key in ('GateN','GateS') else pi/2
    # 电缆属于自己的跳板，留人时与跳板一起保留，不会在空插孔之间留下假桥。
    for side in (-1,1):
        lit.curve([(x+side*u*cos(angle),z+side*u*sin(angle),level) for u,level in
                   [(1.90,.71),(3.40,-.23),(6.33,-.21),(7.83,.65)]],.128,STREAM,8,0,10)
    # 双向插头的轴向就是可直跳的一对地标。
    for s in (-1,1):
        for j in (-1,1):
            pts=[(x+p*cos(angle)-q*sin(angle),z+p*sin(angle)+q*cos(angle))
                 for p,q in [(s*.52,.75*j),(s*1.25,0)]]
            lit.line(pts,h+.065,.27,MILK)
        lit.box(x+s*.17*cos(angle),z+s*.17*sin(angle),h+.065,.15,1.53,0,MINT,.02,angle)
        for j in (-1,1):
            pts=[(x+s*.95,z+j*1.86),(x+s*1.65,z+j*1.65),(x+s*1.86,z+j*.95)]
            wait.line(pts,h-.25,.17,TRACE)
            lock.line(pts,h+.083,.31,MILK)
    return [plate,lit,wait,lock]


def make_panels():
    frame=Part('Backing')
    foil=Part('Etch')
    cover=Part('Stop_Racks')
    parts=[frame,foil,cover]
    for b in BOARDS:
        if b.key in GATES:
            parts.extend(switch(b))
            continue
        deck=Part('Deck_'+b.key)
        parts.append(deck)
        # 碰撞只挂最上层。下方凹槽轮廓属于同一块板，侧面和脚下都由真实网格阻挡。
        substrate(b,deck)
        h=b.h
        foil.trim(b.outline(),b.outline(.095),h+.010,NICKEL)
        foil.trim(b.outline(.095),b.outline(.18),h+.015,INK)
        print_bus(foil,b)
        if b.key[:-1] in ('Cache','Bus','Read','Write','Power','Buffer'):
            cartridge(frame,foil,cover,b)
        elif b.key in ('Clock','Reset'):
            for side in (-1,1):
                u=b.x+side*1.55
                v=b.z+(1.91 if b.z>0 else -1.91)
                cover.box(u,v,h+.73,1.19,1.33,.73,NICKEL,.11,0,HULL)
                frame.box(u,v,h+.49,1.24,1.38,.11,MINT,.13)
                foil.box(u,v,h+.75,.82,.89,0,FLUX,.08)
    return parts
