"""大色块印刷的地址环。可站面和遮挡物各自使用真实的外壳碰撞。"""
from math import radians, hypot
from machining import *
from layout import BOARDS, GATES, START, inside
from switchgear import mount_devices


def print_bus(foil,b):
    """三根直通母线连接插座、分支与过孔。每个区印一种版式，不另加散点。"""
    y = b.h
    w,d = b.width*.5,b.depth*.5
    a=radians(b.turn)*b.side
    region = b.key[:-1]
    spawn = region in {s[0] for s in START}
    phase = .21*b.x-.18*b.z
    def strip(points,z,width,color,offset=0,via=False):
        pts=[b.xy(u,v) for u,v in points]
        if not all(inside(p,b.outline(.14)) for p in pts):
            return
        foil.line(pts,y+z,width,color,phase+offset)
        if via:
            foil.box(*pts[-1],y+z+.006,.17,.17,0,FLUX,.025,a)
            foil.box(*pts[-1],y+z+.012,.071,.071,0,JADE,.015,a)
    # 互补的阴刻板缝把走线和两块平整的阻焊膜分开。
    for s in (-1,1):
        shift=.54 if region in ('Power','Write','Buffer','Eject') else .22
        for edge in (1,-1):
            strip([(s*u,s*v) for u,v in [(1.12*edge,d-.23),(1.12*edge,1.54),
                   (1.42*edge,1.24),((w-.23)*edge,1.24)]],.021,.06,INK)
        for k in range(3):
            v=(k-1)*.186
            turn=(1.08 if s<0 else 1.42)+v*.46
            strip([(s*u,s*m) for u,m in [(.66,v),(turn,v),(turn+shift,v+shift),(w-.23,v+shift)]],
                 .028,.11 if k!=1 else .075,STREAM if k!=1 else MINT,k*.12)
        spread=3 if region in ('Cache','Power','Bus','Read') else 2
        for j in range(spread):
            x=.22+j*.19
            reach=d-.39 if j==0 else d-.40-(j*.21)
            f=.29 if s>0 else -.69
            strip([(s*u,s*v) for u,v in [(x,.69),(x,1.10+j*.11),(x+f,1.1+j*.11+abs(f)),(x+f,reach)]],
                  .031,.065,STREAM if j else TRACE,j*.11,True)
        for j in range(2):
            x=w-.65-.31*j
            strip([(s*u,s*v) for u,v in [(1.31,-.18),(1.69,-.56),(x,-.56),(x,-1.02-j*.33)]],
                  .041,.055,TRACE if j else STREAM,j*.15,True)
    # 三种落点。内口有带方向的插脚，外圈出生点是连地金属片，退避卡是双镂空排针。
    if region in ('Eject','Retry'):
        for s in (-1,1):
            for j in (-1,0,1):
                foil.box(*b.xy(s*.61,j*.37),y+.054,.64,.25,0,FLUX if j==0 else TRACE,.035,a)
        foil.box(b.x,b.z,y+.047,.48,1.58,0,NICKEL,.09,a)
        foil.box(b.x,b.z,y+.054,.23,1.36,0,INK,.03,a)
    elif region in ('Input','Output'):
        foil.box(b.x,b.z,y+.049,1.76,1.76,0,INK,.11,a)
        foil.box(b.x,b.z,y+.055,1.46,1.46,0,NICKEL,.09,a)
        foil.box(b.x,b.z,y+.064,1.18,1.18,0,JADE,.09,a)
        for s in (-1,1):
            for i in range(4):
                foil.box(*b.xy(s*.92,(i-1.5)*.26),y+.069,.44,.12,0,FLUX,.014,a)
    else:
        foil.box(b.x,b.z,y+.048,1.75,1.68,0,INK,.11,a)
        foil.box(b.x,b.z,y+.055,1.62,1.56,0,NICKEL if spawn else MINT,.07,a)
        foil.box(b.x,b.z,y+.062,1.51,1.43,0,WALL if spawn else DECK,.05,a)
        for u in (-.79,.79):
            for v in (-.74,.74):
                foil.box(*b.xy(u,v),y+.073,.24,.19,0,FLUX,.03,a)
        if not spawn:
            for j in (-1,0,1):
                foil.box(*b.xy(.29*j,0),y+.068,.17,.73 if j else 1.,0,STREAM,.02,a)


def substrate(b,plate):
    # 上面板、浅绿色陶瓷反边、悬空的阴槽、底座和小一圈的接地层全部采用实形。
    h=b.h
    plate.slab(b.outline(.16),h,.27,DECK,HULL)
    plate.slab(b.outline(.16),h-.27,.11,JADE,NICKEL)
    plate.slab(b.outline(.23),h-.38,.09,INK,INK)
    plate.slab(b.outline(),h-.47,.092,NICKEL,MINT)
    plate.slab(b.outline(.03),h-.562,.52,WALL,HULL)
    plate.slab(b.outline(.07),h-1.082,.093,NICKEL,JADE)
    plate.slab(b.outline(.58),h-1.175,.32,JADE,INK)


def corners(foil,b):
    # 不是每个切角都发光：浅色端子成对卡住四角，实体板边仍然可辨。
    a,bnd=b.outline(.16),b.outline(.25)
    foil.trim(a,bnd,b.h+.009,INK)
    for i,(p,q) in enumerate(zip(a,a[1:]+a[:1])):
        if hypot(q[0]-p[0],q[1]-p[1])>2.2:
            continue
        pts = [p,q,bnd[(i+1)%len(a)],bnd[i]]
        foil.face([(*j,b.h+.018) for j in pts],NICKEL)
        foil.face([(*p,b.h-.27),(*q,b.h-.27),(*q,b.h),(*p,b.h)],JADE)


def switch(b):
    """可切换触点。合闸是完整的白绿大圆盘；断开只在虚空边缘保留四个断开的角。"""
    plate=Part('Deck_'+b.key)
    lit=Part('Plug_'+b.key)
    wait=Part('Sleep_'+b.key)
    lock=Part('Lock_'+b.key)
    x,z,h=b.x,b.z,b.h
    substrate(b,plate)
    lit.disc(x,z,h+.017,2.30,0,FLUX,24)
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
        substrate(b,deck)
        corners(foil,b)
        print_bus(foil,b)
        mount_devices(b,cover,frame,foil)
    return parts
