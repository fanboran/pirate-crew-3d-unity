"""交换机的成套元件。北面读数，西面储存，东面通电，南面写回。
碰撞件是机壳实体，灯、字码、铭板与不承重的导线由另一网格承载。
"""
from machining import *
from layout import inside


class Socket:
    def __init__(self,board,dx,dz,bearing,housing,metal,paint):
        self.b = board
        self.a = bearing
        self.x = board.x+dx
        self.z = board.z+dz
        self.hull, self.ink, self.lamp = housing,metal,paint

    def p(self,u,v):
        return self.x+u*cos(self.a)-v*sin(self.a), self.z+u*sin(self.a)+v*cos(self.a)

    def block(self, u,v,y,w,d,h,top,side=HULL,r=.07,part=None):
        g = self.hull if part is None else part
        g.box(*self.p(u,v), y+self.b.h,w,d,h,top,r,self.a,side)

    def lens(self,u,v,y,w,d,color,r=.03):
        self.block(u,v,y,w,d,0,color,color,r,self.lamp)

    def pipe(self,pts,r,color,n=6):
        self.ink.tube([(*self.p(u,v),self.b.h+y) for u,v,y in pts],r,color,n)

    def foot(self,w,d):
        # 机柜不沿进出板卡的跳跃切线摆放；小锁扣嵌在正反两侧。
        assert all(inside(q,self.b.outline()) for q in rect(self.x,self.z,w,d,.18,self.a)), self.b.key
        self.block(0,0,.12,w,d,.12,JADE,INK,.14)
        self.block(0,0,.20,w-.14,d-.14,.08,INK,NICKEL,.09)
        for s in (-1,1):
            self.lens(w*.39*s,0,.208,.095,d*.53,FLUX)


def optical_head(r,mirrored):
    """夹着一条读码窗的倾斜双棱；同一薄片由外面的两瓣保护。"""
    r.foot(1.91,1.38)
    r.block(0,0,.45,1.57,1.08,.25,WALL,HULL)
    for s in (-1,1):
        h=.86 if s==mirrored else 1.11
        r.block(.56*s,0,h,.42,.88,h-.45,NICKEL,JADE)
        r.block(.56*s,0,h+.11,.37,.77,.11,FLUX,MINT)
    r.block(0,0,.53,.7,.74,.08,MINT,TRACE)
    for i in (-1,0,1):
        r.lens(i*.19,0,.56,.10,.5,MILK if i==0 else TRACE)
    r.pipe([(-.55,-.37,.62),(0,-.44,.62),(.55,-.37,.62)],.041,STREAM)


def books(r,count,step,top):
    """存储页；扇面本身就是整体轮廓，透明读条被两端的暗色夹具包在中间。"""
    r.foot(1.98,1.37)
    span=1.60/count
    for i in range(count):
        u=(i-(count-1)/2)*span
        h=top-i*step
        r.block(u,0,h,span*.83,1.04,h-.2,WALL,HULL,.045)
        r.block(u,0,h+.13,span*.89,1.09,.13,NICKEL,TRACE,.05)
        r.lens(u,0,h+.15,span*.54,.84,FLUX)
        for s in (-1,1):
            r.block(u,s*.526,h-.12,span*.52,.046,(h-.35)*.58,
                    FLUX,MINT,.01,r.ink)
    r.block(0,0,.39,1.67,1.12,.18,JADE,INK)


def memory_die(r):
    """缓存阵面：错层硅片与嵌在分立板层之间的接线柱。"""
    r.foot(1.91,1.49)
    r.block(0,0,1.43,.84,.91,1.23,INK,WALL)
    for i in range(4):
        y=.45+.30*i
        r.block(.1*(-1)**i,0,y,1.55-i*.10,1.19-i*.07,.15,WALL,NICKEL,.11)
        for j in (-1,1):
            r.block(.50*j,0,y+.16,.14,.57,.16,FLUX,MINT,.035)
    r.block(0,0,1.59,1.18,.97,.19,MINT,TRACE,.13)
    r.lens(0,0,1.61,.78,.57,MILK)


def folded_line(r):
    """回写盒：三路总线从陶瓷座中折返，接往并排金手指。"""
    r.foot(1.78,1.38)
    for j in (-1,1):
        r.block(.51*j,0,.63,.46,.94,.43,NICKEL,JADE,.045)
        r.block(.51*j,0,.71,.29,.78,.08,INK,WALL)
    for i in range(3):
        v=.26*(i-1)
        h=1.02+.18*i
        r.pipe([(-.51,v,.7),(-.51,v,h-.18),(-.35,v,h),(.35,v,h),(.51,v,h-.18),(.51,v,.7)],
               .090,MINT if i!=1 else FLUX,8)
    r.block(0,0,.55,.58,.81,.35,HULL,INK,.09)


def drum(r):
    """分流线圈：反相半环包住一块发光磁芯。"""
    r.foot(1.82,1.48)
    x,z=r.p(0,0)
    y=r.b.h
    r.hull.disc(x,z,y+.40,.68,.20,NICKEL,16,HULL)
    r.hull.disc(x,z,y+1.27,.37,.87,MILK,16,MINT)
    for k in range(3):
        h=.58+k*.25
        r.pipe([(.53*cos(t),.53*sin(t),h+.08*t/tau)
                for t in (i*pi/12+k*1.7 for i in range(20))],.102,JADE if k==1 else FLUX,6)
    r.hull.disc(x,z,y+1.46,.56,.16,WALL,16,NICKEL)
    r.lamp.ring(x,z,y+1.49,.4,.105,STREAM,16)
    r.lamp.disc(x,z,y+1.50,.18,0,FLUX,12)


def electrolytes(r):
    """三相电容。高、低、矮柱共用白绿母线，远看以三片分级发光面辨认。"""
    r.foot(1.91,1.49)
    for i,(u,v,h,w) in enumerate([(-.43,-.18,1.04,.55),(.37,-.18,.80,.62),(.03,.31,1.45,.51)]):
        r.block(u,v,h-.19,w,.45,h-.39,WALL,HULL)
        r.block(u,v,h,w+.02,.48,.19,FLUX,MINT)
        r.block(u,v,h-.35,w+.04,.50,.065,NICKEL,TRACE)
        r.lens(u,v,h+.015,w-.22,.22,MILK)


def print_head(r):
    """写入头的栅格印口与正露出一半的三股数据带。"""
    r.foot(1.9,1.31)
    r.block(0,.08,.72,1.5,.89,.52,WALL,HULL,.14)
    r.block(0,0,.88,1.33,.69,.16,NICKEL,JADE,.09)
    r.lens(0,0,.90,.87,.33,INK)
    for s in (-1,0,1):
        r.lens(.26*s,-.016,.92,.15,.21,FLUX)
        r.block(.26*s,-.404,.52,.19,.2,.29,MINT,TRACE,.02,r.ink)
    r.block(0,-.415,.32,1.06,.35,.09,FLUX,JADE)


def port(r):
    """分线盘：四枚转角脚和内嵌的暗玻璃检查孔。"""
    r.foot(1.49,1.32)
    r.block(0,0,.43,1.19,1.03,.23,JADE,HULL,.15)
    r.lens(0,0,.45,.87,.83,INK,.1)
    r.lens(0,0,.47,.53,.53,MINT,.09)
    r.lens(0,0,.49,.32,.32,MILK,.05)
    for s in (-1,1):
        for j in (-1,1):
            r.block(s*.48,j*.4,.57,.22,.2,.14,NICKEL,TRACE,.04)


def mount_devices(b,body,metal,paint):
    angle = b.turn*pi/180*b.side
    kind=b.key[:-1]
    if b.key in ('Clock','Reset'):
        for s in (-1,1):
            r=Socket(b,s*1.89,1.96 if b.z>0 else -1.96,0,body,metal,paint)
            if b.key=='Clock': books(r,3,.26,1.36)
            else: print_head(r)
        return
    if kind in ('Input','Output','Retry','Eject'):
        return
    # 径向布置，把跳向下一块卡的两条切线完全留出来。
    # 退避口在外侧，换向对接网在内侧；这两块特意把机件放到内侧以放开两个分岔。
    radius = 1.78 if kind!='Swap' else -1.93
    dx,dz=radius*b.x/hypot(b.x,b.z),radius*b.z/hypot(b.x,b.z)
    if kind=='Swap': angle=pi*.5
    r=Socket(b,dx,dz,angle,body,metal,paint)
    if kind=='Read': optical_head(r,b.side)
    elif kind=='Write': print_head(r)
    elif b.key=='CacheW': memory_die(r)
    elif b.key=='CacheE': drum(r)
    elif b.key=='PowerW': books(r,4,.19,1.36)
    elif b.key=='PowerE': electrolytes(r)
    elif b.key=='SwapW': books(r,4,.27,1.82)
    elif b.key=='SwapE': drum(r)
    elif b.key=='BufferW': memory_die(r)
    elif b.key=='BufferE': folded_line(r)
    elif b.key=='BusW': port(r)
    elif b.key=='BusE': electrolytes(r)
