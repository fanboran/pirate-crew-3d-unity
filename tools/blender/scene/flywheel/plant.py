"""飞轮、连杆、导槽、转盘与出货桁车。轮面在局部 XY 建模，再把轴竖起。"""
from math import sqrt
from steel import *
from layout import decks

SKEW=.245
BEARING=7.25
THROW=1.72
ROD=4.36
PIN_DEPTH=1.83


def wheel(m,r,teeth):
    """刹车鼓、开窗轮辐、轮唇和一圈齿；齿外径即给定半径。"""
    face=.08*r
    collar(m,.735*r,.91*r,-face,face*2,grey,112)
    collar(m,.753*r,.868*r,face,.039*r,yellow,112)
    collar(m,.868*r,.902*r,face,.024*r,steel,112)
    collar(m,.709*r,.748*r,-face,.19*r,steel,112)
    for i in range(teeth):
        a=tau*i/teeth
        w=r*.60*pi/teeth
        prism(m,[(.90*r,-w),(.979*r,-w*.81),(r,-w*.55),(r,w*.55),(.979*r,w*.81),(.90*r,w)],
              -face*.82,1.64*face,steel,angle=a)
        if not i%2:
            dot(m,.811*r*cos(a),.811*r*sin(a),face+.039*r,r*.022,grey,h=.043)
    # 略弯的内轮辐，近轮毂处加宽。每一道筋延伸到银色轮圈下。
    for i in range(7):
        a=i*tau/7
        points=[(.15,-.132),(.38,-.090),(.65,-.07),(.728,-.088),
                (.727,.088),(.61,.062),(.33,.076),(.17,.14)]
        prism(m,[(x*r,y*r) for x,y in points],-.053*r,.117*r,yellow,angle=a)
        pts=[(.28,-.053),(.63,-.023),(.67,0),(.63,.025),(.29,.039),(.245,0)]
        prism(m,[(x*r,y*r) for x,y in pts],.064*r,.009*r,orange,angle=a)
    m.cyl(.242*r,.23*r,(0,0,-.115*r),seg=64,mat=grey)
    collar(m,.122*r,.226*r,.115*r,.041*r,steel)
    bolt_ring(m,8,.18*r,.156*r,.018*r,cream)
    m.cyl(.122*r,.061*r,(0,0,.115*r),seg=32,mat=orange)
    dot(m,0,0,.176*r,.076*r,steel,h=.045)


def flywheel():
    base=decks['Bed']
    def loc(x,y,h):
        return (base.x+x*cos(SKEW)-y*sin(SKEW),base.y+x*sin(SKEW)+y*cos(SKEW),base.top+h)

    rim=surface()
    wheel(rim,6.65,32)
    # 用偏心拐臂将主轮和轴向错开的连杆联起来。
    plate(rim,(1.01,THROW+1.2,.235),(0,THROW*.5,1.27),.112,orange)
    rim.cyl(.39,.56,(0,THROW,1.48),seg=32,mat=steel)
    drum=surface()
    embed(drum,rim,pitch=pi/2)
    emit(drum,'FlywheelDrive',loc(0,0,BEARING),SKEW)

    # 两端的孔轴和拐臂转动时要准确重合。原点是一根销，另一端随滑块走。
    arm=surface()
    plate(arm,(.70,ROD,.40),(0,-ROD/2,-.2),.126,cream)
    plate(arm,(.43,ROD-1.05,.065),(0,-ROD/2,.20),.03,grey)
    for y in (0,-ROD):
        arm.cyl(.59,.52,(0,y,-.26),seg=32,mat=grey)
        arm.cyl(.455,.13,(0,y,.26),seg=32,mat=steel)
        arm.cyl(.27,.11,(0,y,.39),seg=12,mat=orange)
    piv=surface()
    embed(piv,arm,pitch=pi/2)
    emit(piv,'FlywheelLink',loc(0,-PIN_DEPTH,BEARING+THROW),SKEW)

    block=surface()
    box(block,(2.47,.73,1.03),(0,.69,-.52),.13,.12,.11,yellow,steel,cream)
    pipe(block,(0,.70,0),(0,.255,0),.31,steel)
    for s in (-1,1):
        plate(block,(.4,.97,1.24),(s*1.115,.99,-.62),.08,tin)
    emit(block,'FlywheelSlide',loc(0,-PIN_DEPTH,BEARING+THROW-ROD),SKEW)

    frame=surface()
    # 背轴支承在两只斜张的支脚上。正面留出能看到摇杆行程的窗口。
    for side in (-1,1):
        brace=surface()
        prism(brace,[(-5.65,0),(-3.0,0),(.05,7.1),(-1.13,7.74)],0,1.45,orange)
        prism(brace,[(-4.72,.64),(-3.68,.64),(-1.00,6.45),(-1.33,6.57)],1.45,.16,grey)
        embed(frame,brace,(0,2.74 if side<0 else 1.29,0),0 if side<0 else pi,pi/2)
        box(frame,(3.16,2.14,.76),(side*4.35,2.0,0),.37,.22,.08,grey,steel,cream)
        pipe(frame,(side*5.0,1.09,.74),(side*2.19,1.09,5.9),.24,steel)
        # 滑道在物理轮的最前缘以外，只有背面的滑块沿着它往复。
        plate(frame,(.56,.63,5.56),(side*1.625,-1.02,0),.144,steel)
        plate(frame,(.3,.14,5.11),(side*1.625,-1.334,.13),.055,grey)
        plate(frame,(.78,.88,.64),(side*1.625,-1.03,0),.1,orange)
        # 两只带散热鳍和指示灯的机座。
        x=side*6.62
        housing(frame,.96,1.45,.40,[st(0,.13,tin),st(.13,0,orange),st(1.50,0,black),
            st(1.68,.0,steel),st(1.96,.28,cream)],(x,0,0))
        M.vent_panel(frame,1.34,.80,(x,-1.45,.86),(0,-1,0),slats=4)
        for k in (-1,0,1):
            dot(frame,x+.35*k,0,1.96,.114,cyan if k else red,h=.08)
    pipe(frame,(0,3.08,BEARING),(0,.85,BEARING),1.24,steel,48)
    pipe(frame,(0,2.77,BEARING),(0,1.23,BEARING),1.66,grey,48)
    box(frame,(4.8,2.01,.54),(0,-1.52,0),.34,.14,.08,orange,steel,grey)
    M.hazard_plate_oriented(frame,3.62,.32,(0,-2.53,.26),(0,-1,0),stripe=.42)
    emit(frame,'Stop_CrankBed',loc(0,0,0),SKEW)

    for i in range(257):
        a=tau*i/256
        x=THROW*sin(a)
        y=BEARING+THROW*cos(a)
        slide=y-sqrt(ROD**2-x*x)
        assert .54 < slide-.62 and slide+.62 < 5.56, (a,slide)
        assert abs(hypot(x,y-slide)-ROD)<1e-6 and PIN_DEPTH-.26>6.65*.19


def crane():
    """出货端桁车：卡爪吊起检验合格的轮芯，沿梁送到靠外的装卸位。"""
    base=decks['Winch']
    m=surface()
    for s in (-1,1):
        x=s*3.67
        box(m,(1.65,5.2,.55),(x,0,0),.28,.18,.11,grey,steel,tin)
        # 双腿分张，承重路径穿过一整根梁，桥下保留可见、可走的检修缺口。
        for f in (-1,1):
            pipe(m,(x,2*f,.54),(x,.45*f,6.18),.345,yellow)
            pipe(m,(x-.3,2*f,.54),(x-.3,.45*f,6.18),.11,steel)
            plate(m,(.92,.95,.81),(x,f*2,.53),.07,tin)
        plate(m,(1.1,2.35,.59),(x,0,5.92),.085,grey)
        dot(m,x,0,7.98,.26,grey,h=.13)
        dot(m,x,0,8.11,.19,cyan,h=.26)
    box(m,(9.3,2.17,1.46),(0,0,6.5),.4,.2,.18,yellow,steel,cream)
    for s in (-1,1):
        M.hazard_plate_oriented(m,2.08,.48,(s*3.0,-1.09,7.22),(0,-1,0),stripe=.31)
        plate(m,(8.76,.2,.18),(0,s*.68,6.32),.045,grey)
    M.ladder(m,(-4.12,0,.72),h=5.7,w=.7,yaw=pi/2)
    emit(m,'Stop_RailCrane',base.origin)

    # 上滑架沿梁运动，两根伸缩杆始终留在升降车的导套里。
    saddle=surface()
    box(saddle,(2.31,1.92,.31),(0,0,-.19),.14,.10,.06,grey,steel,tin)
    for s in (-1,1):
        pipe(saddle,(s*.62,0,-.12),(s*.62,0,-.68),.165,steel)
        for f in (-1,1):
            plate(saddle,(.54,.29,.46),(s*.77,f*.83,-.16),.051,yellow)
    emit(saddle,'HoistSaddle',(base.x-1.98,base.y,base.top+6.29))

    trolley=surface()
    box(trolley,(1.92,1.34,.7),(0,0,-.7),.23,.10,.12,orange,steel,tin)
    for s in (-1,1):
        pipe(trolley,(s*.62,0,-.60),(s*.62,0,-2.47),.067,grey)
    box(trolley,(2.22,.62,.46),(0,0,-2.73),.12,.10,.07,grey,steel,yellow)
    for s in (-1,1):
        pipe(trolley,(s*.80,0,-2.71),(s*.80,0,-3.31),.16,steel)
    cargo=surface()
    wheel(cargo,1.52,14)
    embed(trolley,cargo,(0,0,-3.45))
    emit(trolley,'HoistCar',(base.x-1.98,base.y,base.top+6.29))



def shipping():
    """打好箱的成品轮在低位吊带上等待起运。留下靠岸一侧的空走道。"""
    deck=decks['Freight']
    m=surface()
    box(m,(3.57,3.59,.25),(0,0,.015),.30,.1,.057,grey,steel,tin)
    for s in (-1,1):
        plate(m,(.27,3.1,.2),(s*1.51,0,.22),.048,cream)
        for f in (-1,1):
            plate(m,(.48,.48,.5),(s*1.42,f*1.42,.25),.049,orange)
            dot(m,s*1.42,f*1.42,.75,.12,grey)
    gear=surface()
    wheel(gear,1.45,14)
    embed(m,gear,(0,0,.46))
    # 筋条跨过零件而非漂浮在箱外。
    for s in (-1,1):
        plate(m,(3.3,.145,.075),(0,s*.59,.657),.014,black)
        for f in (-1,1):
            plate(m,(.096,.145,.44),(1.62*f,s*.59,.255),.017,black)
    emit(m,'Stop_Consignment',(deck.x+.55,deck.y-1.36,deck.top))
