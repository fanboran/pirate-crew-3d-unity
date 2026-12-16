"""载板、插针、走线、接口；可站面和遮挡器各自有真实体积。"""
import math
from math import radians
from machining import *
from layout import BOARDS, BY_ID, START, inside

ACCENT = {'clock':AMBER,'hub':MINT,'io':MINT,'power':AQUA,'reset':AQUA,'bus':LIME,'bit':AMBER}


def busbar(part, b, phase):
    """端点坐焊盘；直角处以 45 度斜切，不跨板边。"""
    bottom, ceiling = -b.depth*.5, b.depth*.5
    limit = b.outline(.37)
    h = b.h
    for sign in (-1,1):
        for j in range(4):
            pitch = .17*j
            p = .82+pitch
            stop = .61+pitch
            tip = b.width*.5-.54
            v = (j-1.5)*.19
            if b.cut=='drum':
                p += .72
                stop += .72
            bend = min(tip-.22,p+.72)
            chain = [(p-.20,v), (bend,v), (min(tip,bend+.42),v+.42), (tip,v+.42)]
            if j==0:
                chain = [(.56,-.52),(.56,-.82),(.99,-1.25),(tip-.28,-1.25)]
            if j==3:
                chain = [(1.05,.46),(1.05,.75),(1.60,1.30),(1.60,ceiling-.50)]
            if b.cut == 'drum':
                chain = [(stop,v),(2.50,v),(2.97,v+.47),(3.64,v+.47)]
            route = [b.xy(sign*x,sign*z) for x,z in chain]
            if not all(inside(pt,limit) for pt in route):
                continue
            part.line(route,h+.013,.13,INK)
            part.line(route,h+.021,.064,STREAM if j in (0,2) else TRACE,phase+.4*j)
            for x,z in (route[0],route[-1]):
                part.disc(x,z,h+.026,.105,0,NICKEL if j%2 else MINT,8)
                part.disc(x,z,h+.032,.051,0,INK,8)
    if b.lane in ('bit','hub'):
        return
    # 不打断主干的分支和贴片阵列。
    for mul in (-1,1):
        for j in range(3):
            p = [(-.85+.19*j,.70),(-.85+.19*j,1.06),(-1.26+.19*j,1.47),
                 (-1.26+.19*j,ceiling-.44-.25*(j%2))]
            pts = [b.xy(mul*x,mul*z) for x,z in p]
            if not all(inside(pt,limit) for pt in pts):
                continue
            part.line(pts,h+.016,.063,TRACE if j else STREAM,phase)
            part.disc(*pts[-1],h+.022,.105,0,BRASS if j%2 else VIA,8)


def board(part, ink, b, index):
    acc = ACCENT[b.lane]
    top = b.h
    rim = b.outline()
    # 所有层都缩在可站轮廓内。上层实心光阻板直接挂碰撞。
    deck = Part('Deck_'+b.key)
    deck.slab(rim,top,.72,DECK if b.lane!='clock' else JADE,HULL)
    part.slab(b.outline(.05),top-.10,.085,NICKEL)
    ink.trim(rim,b.outline(.155),top+.010,NICKEL)
    ink.trim(b.outline(.155),b.outline(.245),top+.012,INK)
    ink.trim(b.outline(.25),b.outline(.30),top+.013,TRACE)
    part.slab(b.outline(.13),top-.72,.12,acc)
    part.slab(b.outline(.02),top-.84,.21,WALL,INK)
    part.slab(b.outline(.33),top-1.05,.21,INK,HULL)
    part.slab(b.outline(.54),top-1.26,.17,WALL,INK)
    if b.lane != 'bit':
        busbar(ink,b,index*.78)
    # 侧边铣槽，沿长边收排针，短边有色键。
    for i, (a,c) in enumerate(zip(rim,rim[1:]+rim[:1])):
        length = math.dist(a,c)
        if length < 1.25:
            continue
        dx,dz = (c[0]-a[0])/length,(c[1]-a[1])/length
        theta = atan2(dz,dx)
        def edge(t,inset=0):
            return a[0]+dx*t-dz*inset,a[1]+dz*t+dx*inset
        if length > 2.0:
            l = min(2.7, length*.52)
            part.box(*edge(length*.5,.015),top-.13,l+.16,.15,.44,INK,.02,theta)
            if (i+index)%3==0:
                for k in range(6):
                    x,z = edge(length*.5+l*(k-2.5)/6.0,-.052)
                    part.box(x,z,top-.16,l*.11,.068,.36,BRASS,.01,theta, COPPER)
            else:
                part.box(*edge(length*.5,-.058),top-.22,l-.16,.048,.16,acc,0,theta)
            for t in (.38,length-.38):
                part.box(*edge(t,.01),top-.04,.24,.18,.79,WALL,.035,theta,HULL)
                part.box(*edge(t,-.084),top-.12,.16,.035,.20,NICKEL,0,theta)
            if length>=3.5:
                for k in range(-2,3):
                    ink.box(*edge(length*.50+k*.21,.405),top+.023,.118,.235,0,acc if k==-2 else NICKEL,0,theta)
        else:
            part.box(*edge(length*.5,-.012),top-.12,.58,.052,.12,NICKEL,0,theta)
    # 集成电路复位靶与小容量缓存，只画金手指，不伪装成可交互道具。
    if b.key == 'Switch':
        for radius,width,color in [(1.84,.15,INK),(1.65,.085,MINT),(1.48,.42,HULL),(1.03,.065,AMBER)]:
            ink.ring(b.x,b.z,top+.028,radius,width,color,48)
        for k in range(20):
            a=tau*k/20
            ink.box(b.x+1.29*cos(a),b.z+1.29*sin(a),top+.034,.31,.15,0,FLUX if k%5 else MILK,0,a)
        ink.box(b.x,b.z,top+.028,1.23,1.23,0,JADE,.17,pi*.25)
        ink.box(b.x,b.z,top+.034,.82,.82,0,VIA,.12,pi*.25)
        ink.box(b.x,b.z,top+.040,.44,.44,0,MILK,.06,pi*.25)
    elif b.lane=='bit':
        scale=min(b.width,b.depth)
        ink.ring(b.x,b.z,top+.019,scale*.264,.15,AMBER,8)
        ink.box(b.x,b.z,top+.020,.67,.67,0,BRASS,.04,pi*.25)
        for j in (-1,1):
            ink.box(*b.xy(0,scale*.30*j),top+.025,.26,.40,0,INK,.025,radians(b.turn)*b.side)
    else:
        base = next(((u,v) for nm,u,v in START if b.key.startswith(nm)),(0,0))
        x,z = b.xy(*base)
        angle = radians(b.turn)*b.side
        ink.box(x,z,top+.032,1.78,1.78,0,INK,.19,angle)
        ink.box(x,z,top+.038,1.63,1.63,0,WALL,.15,angle)
        ink.box(x,z,top+.040,1.39,1.39,0,JADE,.10,angle)
        for u in (-.68,.68):
            for v in (-.68,.68):
                ink.disc(*b.xy(base[0]+u,base[1]+v),top+.045,.082,0,acc,8)
    return deck


def peripheral(frame, ink, cover, b, kind, u, v):
    x,z = b.xy(u,v)
    y = b.h
    angle = radians(b.turn)*b.side
    acc = ACCENT[b.lane]
    if kind == 'fins':
        w,d,h=2.15,1.45,1.47
    elif kind == 'stack':
        w,d,h=1.45,1.50,2.18
    elif kind == 'cell':
        w,d,h=1.42,1.42,1.05
    else:
        w,d,h=2.38,1.17,.65
    assert all(inside(q,b.outline(.01)) for q in rect(x,z,w,d,.16,angle)),(b.key,kind)
    # 封闭的外壳既是主造型，也是确切的阻挡体，细小散热片和发光点不参与物理。
    if kind=='cell':
        cover.disc(x,z,y+h,.67,h,WALL,16,HULL)
        frame.disc(x,z,y+.20,.75,.18,INK,16)
        frame.disc(x,z,y+h-.19,.70,.11,acc,16)
        ink.ring(x,z,y+h+.012,.53,.14,NICKEL,16)
        ink.disc(x,z,y+h+.018,.29,0,acc,16)
    else:
        cover.box(x,z,y+h,w,d,h,WALL,.15,angle,INK)
        frame.box(x,z,y+.17,w+.09,d+.09,.14,HULL,.13,angle)
        frame.box(x,z,y+h-.08,w+.08,d+.08,.11,NICKEL,.13,angle,HULL)
        if kind=='stack':
            for j in range(5):
                frame.box(x,z,y+.45+.29*j,w+.035,d+.035,.14,WALL,.13,angle,HULL)
                frame.box(*b.xy(u-.27,v-d*.5-.02),y+.52+.29*j,.45,.08,.10,acc if j!=3 else MINT,.01,angle)
            ink.box(x,z,y+h+.016,w-.26,d-.26,0,INK,.10,angle)
            ink.box(x,z,y+h+.021,w-.52,d-.52,0,acc,.05,angle)
            ink.box(x,z,y+h+.025,w-.72,d-.72,0,JADE,.035,angle)
        else:
            for j in range(7):
                a=u+.264*(j-3)
                frame.box(*b.xy(a,v),y+h-.10,.102,d+.12,h-.31,NICKEL,.018,angle,HULL)
                ink.box(*b.xy(a,v),y+h+.018,.112,d-.29,0,NICKEL if j%3 else acc,.008,angle)


def make_panels():
    groups=[]
    for field,criteria in [('Clock',('clock',)),('Cross',('hub','io','power')),('Return',('bus','reset','bit'))]:
        frame,ink,cover=Part('Case_'+field),Part('Etch_'+field),Part('Stop_'+field)
        for i,b in enumerate(BOARDS):
            if b.lane not in criteria:
                continue
            groups.append(board(frame,ink,b,i))
            design = {
                'Cache': ('stack',2.16,1.57),
                'Register': ('cell',1.87,1.01),
                'Power': ('fins',1.00,2.16),
                'Input': ('chip',1.24,1.17),
                'Buffer': ('cell',1.62,.67),
                'Bus': ('chip',1.5,.66),
                'Port': ('cell',1.73,.60),
            }
            if b.key[:-1] in design:
                peripheral(frame,ink,cover,b,*design[b.key[:-1]])
            if b.key=='Clock':
                for u in (-3.31,3.31):
                    peripheral(frame,ink,cover,b,'cell',u,.84)
            if b.key=='Switch':
                for u in (-2.23,2.23):
                    peripheral(frame,ink,cover,b,'cell',u,1.56)
            if b.key=='Reset':
                for u in (-2.87,2.87):
                    peripheral(frame,ink,cover,b,'chip',u,-.54)
        groups.extend([frame,ink,cover])
    return groups
