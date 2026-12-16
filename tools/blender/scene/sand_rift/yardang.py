"""砂层不随岩层摆动：上界水平，下界、风蚀槽和坡脚按同一风向生成。"""
from math import sin, cos, pi, sqrt
from random import Random
from carve import Carving, TAU
from layout import Bank, SHORES


def strata(piece, bank, distant=False):
    n = 96 if distant else 112
    h = bank.height
    phase = .42*bank.u
    rings = []
    # 下硬层、切入暗沟、夹白层、顶帽。纵向侵蚀随每座台的层厚重新取样。
    for s, radius, slot in [
        (-.02,1.02,"Shadow"),(.05,1.015,"Warm"),(.11,.965,"Warm"),
        (.15,.935,"Shadow"),(.24,.94,"Warm"),(.29,.962,"Light"),
        (.35,.96,"Light"),(.40,.94,"Warm"),(.48,.955,"Warm"),
        (.51,.94,"Shadow"),(.56,.915,"Shadow"),(.63,.90,"Warm"),
        (.71,.908,"Warm"),(.75,.935,"Warm"),(.80,.963,"Light"),
        (.86,.97,"Light"),(.89,.962,"Warm"),(.93,.97,"Light"),
        (.958,.99,"Light"),(.978,1,"Apron"),(.99,1.003,"Sand"),(1,1,"Sand")]:
        section = []
        for i in range(n):
            t = i*TAU/n
            wave = sin(2*t+phase) + .46*cos(5*t-.47*phase) + .18*sin(9*t)
            shift = sin(pi*s)
            notch = .038*sin(t*8+s*.7) + .019*sin(15*t+.3*phase) + .01*cos(27*t)
            u, v = bank.point(t, radius + shift*notch)
            u += (1-s)*(.05*h+.08) + shift*.09*sin(phase)
            z = (h+.58)*s-.58 + shift*(.09+.035*h)*wave
            section.append((u,v,z))
        rings.append((slot,section))
    piece.loft(rings)


def arch(rock, x, y, z, a, b, radius, tilt=0):
    # 跨风眼并非规则拱券：风腰偏薄；背脊随两脚绕向内侧。
    bands = []
    for i in range(81):
        p = i*pi/80
        loop = []
        for j in range(40):
            t = j*TAU/40
            r = radius*(1+.06*cos(t*5+1.2*p)+.12*sin(t*3-.4)+.1*cos(8*p)+.25*cos(2*p))
            u = (a+r*cos(t))*cos(p) - .8*sin(p)
            v = r*.93*sin(t) + .35*sin(3*p)
            h = z+(b+r*cos(t))*sin(p) + .2*sin(5*p)
            loop.append((x+u*cos(tilt)-v*sin(tilt), y+u*sin(tilt)+v*cos(tilt), h))
        bands.append(("Light" if i in (9,10,14,15,16,61,62,63,68) else "Warm",loop))
    rock.loft(bands)


def terrace_body(rock, p):
    # 直接沿局部法线而不是中心缩放。内凹崖边和外突崖鼻可以有不同蚀入深度，
    # 岩层起伏使用同一份世界坐标场，隔着狭缝仍能读出它们曾经相连。
    ring = p.ring
    h = p.height
    bands=[]
    for t,s,m in [
            (0,.14,"Shadow"),(.09,.12,"Warm"),(.21,-.08,"Warm"),(.26,-.13,"Shadow"),
            (.31,-.18,"Shadow"),(.35,-.15,"Warm"),(.39,-.13,"Light"),(.48,-.15,"Light"),
            (.52,-.18,"Warm"),(.55,-.21,"Shadow"),(.61,-.24,"Warm"),(.67,-.22,"Warm"),
            (.695,-.15,"Light"),(.74,-.1,"Light"),(.78,-.07,"Warm"),(.85,-.055,"Warm"),
            (.91,-.036,"Light"),(.945,-.007,"Light"),(.97,.004,"Apron"),(.99,.009,"Sand"),(1,0,"Sand")]:
        row=[]
        for k,(x,y) in enumerate(ring):
            q0,q1=ring[k-1],ring[(k+1)%len(ring)]
            dx,dy=q1[0]-q0[0],q1[1]-q0[1]
            length=(dx*dx+dy*dy)**.5
            slip=sin(pi*t)
            groove=.31*sin(.67*x+y*.32)+.14*cos(1.49*y-.93*x)+.12*sin(.47*x-1.45*y)
            w=s+slip*(.08*sin(x*2+y*.7)+.06*cos(2.45*y-x*3.34)-.2*(1+sin(x*.8-y*.42))*.5)
            row.append((x+w*dy/length, y-w*dx/length, -.7+(h+.7)*t+slip*groove*(.41+.085*h)))
        bands.append((m,row))
    rock.loft(bands)


def terraces():
    from plates import LAND
    for b in LAND:
        piece=Carving()
        if not getattr(b,"scale",False):
            terrace_body(piece,b)
            piece.emit("Bank_"+b.name)
            continue
        # 可退入槽口的风化石闸：沿折裂面走层理，整块退下去，侧面不做铜腿。
        x, y, h = b.u, b.v, b.height
        north = b.name == "Star"
        bands = []
        for f, rad, col in [
            (-.07, .91, "Shadow"), (.15, .92, "Warm"), (.27, .86, "Warm"),
            (.34, .78, "Light"), (.51, .82, "Warm"), (.59, .83, "Shadow"),
            (.69, .86, "Light"), (.74, .84, "Shadow"), (.78, .96, "Warm"),
            (.89, 1.01, "Light"), (.97, 1.013, "Apron"), (1, 1, "Sand")]:
            ring=[]
            for j in range(72):
                t = TAU*j/72
                u,v = b.point(t, rad)
                q = max(0, sin(pi*f))
                ring.append((u+.17*(1-f), v-.24*(1-f),
                             h*f+q*(.093*sin(t*4)+.05*cos(t*7))))
            bands.append((col,ring))
        piece.loft(bands)
        # 青色只留在能判断启用状态的铜榫。不同缺口仍共享同一机制颜色。
        for i,t in enumerate((.02,1.02,2.91,4.13,5.6) if north else (.39,1.75,2.49,3.69,5.28)):
            edge=[b.point(t+dt,r) for dt,r in [(-.093,.92),(.093,.92),(.069,.68),(-.069,.68)]]
            piece.loft([("Brass", [(u,v,h+.002) for u,v in edge]),
                        ("Turquoise", [(u,v,h+.028) for u,v in edge])],False)
        piece.emit("Bank_"+b.name,(x,y,0))


def range_behind():
    sea = Carving()
    sea.block(0,0,-1.5,285,285,1.15,"Sea")
    sea.emit("DuneSea")
    # 同一条层岩被掏成强弱两个风口，朝驿道方向逐渐降下。
    gate = Carving()
    for u,v,h,a,b in [(-4,26,14,4.2,3.8),(13.3,26,12,4.4,4),
                        (-7,28,17,1.9,2.8),(-1.7,26,10,2.35,2.1),
                        (16,28,14.6,2.7,2.2),(12,23,7.9,2.4,2.4)]:
        strata(gate,Bank("",u,v,h,a,b,.2),True)
    arch(gate,4.8,26,7.75,8.6,10.2,1.85,.035)
    # 风眼并非柱头托拱。由最薄的风口向两端逐层靠紧，右手岩壁被冲出第二个破口。
    strata(gate,Bank("",-6.2,26,14.9,2.1,3.8,-.4),True)
    strata(gate,Bank("",15.25,24.5,10.8,2.2,2.4,.43),True)
    arch(gate,17,24.5,1.2,2.73,6.83,.91,-.55)
    strata(gate,Bank("",19.25,23.12,3.7,1.12,1.26,.7),True)
    gate.emit("Backdrop_Eye")
    rng=Random(330)
    for i,(x,y,h,a,b) in enumerate([
        (-34,22,8,5,5),(-40,25,11,4,4),(-44,13,6,3,4),
        (-25,33,3,6,2.4),(-18,36,3.3,4,3),
        (27,41,3,6,2),(47,28,6,4.2,5),(44,24,2,3,2),
        (45,-2,4.5,3.1,4),(40,-7,2,2.5,2),
        (-41,-10,4,3,5),(-39,-19,1.1,1.5,1.1)]):
        g=Carving()
        strata(g,Bank("",x,y,h,a,b,-.32),True)
        for j in range(1+i%3):
            strata(g,Bank("",x+a*.7+rng.uniform(-.65,.65), y+(j-1)*b*.86,
                          h*rng.uniform(.25,.85),a*.48,b*.5,.32), True)
        g.emit("Backdrop_Fin_%02d"%i)
