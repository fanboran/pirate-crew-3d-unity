"""冰居群。积雪砌块、折板雪顶、冰塔与棱晶小教堂是四种不同轮廓。"""
from math import pi, tau, sin, cos, atan2, sqrt, radians
from craft import Form, X, Y, Z, V
from orrery import anchor, fitted_anchor, bearing_rectangle
from station_town import roof,deposit
from charted_ice import FLOES,coast


def walls(f,o,section,path,u,v):
    """以竖直横截面沿轴向放样。"""
    for j,(depth,k) in enumerate(path):
        cur=f.loop(o+u*x+v*depth+Z*h for x,h in section)
        if j==0: f.face(cur[::-1],k)
        else: f.skin(prev,cur,k)
        prev=cur
    f.face(cur,k)


def portal(f,o,u,n,w,h):
    """凹入的拱洞、双层冰拱与天然下垂的雪檐。"""
    r=w*.5
    a=h-r
    curve=[(-r,-.17)] + [(r*cos(i*pi/10),a+r*sin(i*pi/10)) for i in range(10,-1,-1)] + [(r,-.17)]
    walls(f,o,curve,[(-.32,'Deep'),(.04,'Keel')],u,n)
    for s in (-1,1):
        v=o+u*r*s
        f.tube([v-Z*.08,v+Z*a],[.17,.17],'Wall',8,u)
    f.band(o+Z*a,r,.32,.53,'Wall',a=0,b=180,U=u,W=Z,n=18)
    for i in range(7):
        f.band(o+Z*a+n*.025,r+.09,.19,.59,'Rime' if i in (0,6) else 'Snow',
               a=i*180/7+.55,b=(i+1)*180/7-.55,U=u,W=Z,n=4)
    # 从拱洞中透出的暖色小窗。洞口和人类尺度的窗格读作入口而非靶心。
    c=o+Z*a*.88+n*.07
    f.lathe(c,[(-.02,.23,'Amber'),(.001,.21,'Amber')],8,U=u,W=Z)
    for d in (u,Z): f.tube([c-d*.21+n*.05,c+d*.21+n*.05],.028,'Deep',5)
    f.lathe(o+n*.31,[(-.15,.68,'Wall'),(.062,.62,'Rime')],10)


def snowhouse(name):
    """六道交错排缝环砌的雪屋。偏心通风口顶着积雪，入口前伸。"""
    p=anchor(name,-4.54,.52)
    n=V((.67,-.743,0));u=Z.cross(n)
    f=Form()
    r=1.96
    # 落在画出来的真实站立轮廓内，不把屋基中心碰到地形当成整圈有支撑。
    outline=list(coast(FLOES[name]))
    def inside(x,z):
        state=False
        for i,(a,b) in enumerate(outline):
            c,d=outline[i-1]
            if (b>z)!=(d>z) and x < a+(z-b)*(c-a)/(d-b):
                state=not state
        return state
    if any(not inside(p.x+(r+.22)*cos(i*tau/64),p.y+(r+.22)*sin(i*tau/64)) for i in range(64)):
        raise ValueError('圆雪屋底圈超出冰檐：'+name)
    f.lathe(p,[(-.24,r*1.087,'Stone'),(-.09,r*1.082,'Stone'),(.07,r*1.055,'StonePale'),
               (.14,r*1.029,'LipSnow'),(.17,r*.977,'LipSnow')],48)
    # 冰砌内衬填缝，防止外轮廓透星。
    profile=[(-.25,r,'Wall'),(.4,r,'Wall'),(1.04,1.86,'Wall'),(1.51,1.58,'Wall'),
             (1.92,1.19,'Wall'),(2.2,.61,'Wall')]
    f.lathe(p,[(h,r,'Stone') for h,r,_ in profile],48)
    for j in range(5):
        a,ra,_=profile[j]
        b,rb,_=profile[j+1]
        number=18-j*2
        for k in range(number):
            step=tau/number
            base=step*(k+.5*(j%2))
            for i,(z,radius) in enumerate([(a+.012,ra+.061),(b-.04,rb+.082)]):
                rr=[base+.008,base+step*.5,base+step-.008]
                row=f.loop([p+(cos(t)*X+sin(t)*Y)*s +z*Z for t,s in
                            [(rr[0],radius),(rr[1],radius),(rr[2],radius),
                             (rr[2],radius-.27),(rr[1],radius-.27),(rr[0],radius-.27)]])
                if i==0: f.face(row[::-1],'Wall')
                else: f.skin(last,row,'RoofSnow' if j>2 else 'Stone' if j<2 else 'StonePale')
                last=row
            f.face(row,'RoofSnow')
    f.lathe(p,[(2.08,.98,'StonePale'),(2.28,.84,'RoofSnow'),(2.37,.33,'RoofSnow')],32)
    f.lathe(p+u*.38-n*.42,[(2.16,.26,'Deep'),(2.68,.22,'Wall'),(2.75,.33,'Rime'),
                             (2.88,.27,'Snow'),(2.91,.18,'Keel')],8)
    entry=p+n*2.2
    portal(f,entry,u,n,1.03,1.46)
    f.band(p+n*1.73+Z*.92,.59,.39,1.11,'Snow',a=0,b=180,U=u,W=Z,n=14)
    for dx in (-1,1):
        f.tube([entry+u*.58*dx+Z*.45,entry+u*.58*dx+Z*1.02],.27,'Rime',8)
        d=(u*dx+n*.69).normalized()
        offset=p+d*1.97+Z*1.12
        side=Z.cross(d)
        f.lathe(offset,[(-.14,.43,'Deep'),(.13,.38,'Wall'),(.16,.24,'Amber')],8,U=side,W=Z)
        glass=offset+d*.19
        f.band(glass,.33,.12,.115,'Deep',n=8,U=side,W=Z)
        f.band(glass,.395,.14,.17,'Snow',a=10,b=170,n=9,U=side,W=Z)
        for shaft in (Z,side):
            f.tube([glass-shaft*.27,glass+shaft*.27],.037,'Keel',5,d)
    f.finish('Bastion_SnowHouse',p)


def chalet(name):
    """不对称 A 字屋。两片弧曲的厚雪脊、外挑椽尾、带窗的小耳房。"""
    n=V((-.61,-.7924,0));u=Z.cross(n)
    footprint=bearing_rectangle(u,n,-1.68,1.66,-1.34,1.20)
    footprint+=bearing_rectangle(u,n,-.76,.76,1.2,1.71)
    p=fitted_anchor(name,2.30,2.44,footprint)
    f=Form()
    section=[(-1.66,-.12),(-1.52,.97),(-.72,2.18),(.05,3.75),(1.27,1.57),(1.64,.68),(1.6,-.12)]
    walls(f,p,section,[(-1.32,'Spruce'),(1.16,'Gable')],u,n)
    # 小屋陡屋面也使用同一离线雪深求解；坡陡处只留风扫过的薄雪。
    roof(f,p,n,u,2.80,2.85,.665,3.34,1,6.8)
    roof(f,p,n,u,2.80,2.85,.665,3.34,-1,6.8)
    deposit(p,n,u,2.80,2.85,.665,3.34,6.8)
    front=p+n*1.20
    portal(f,front,u,n,1.08,1.65)
    f.lathe(front+Z*2.25,[(.0,.39,'Deep'),(.05,.34,'Keel'),(.11,.27,'Amber')],4,U=u,W=Z)
    f.band(front+Z*2.25+n*.12,.33,.08,.12,'Snow',U=u,W=Z,n=4)
    # 折屋檐的冰纹与两侧透出琥珀色的长窗。
    for s in (-1,1):
        side = u*s
        peak = p + n*1.675
        f.tube([peak + u*(s*x)+Z*h for x,h in [(.03,3.85),(.79,2.56),(1.75,1.31),(2.27,1.16)]],
                [.09,.089,.101,.062],'Rime',6,n)
        for i in range(5):
            b=peak+u*(s*(.67+i*.25))+Z*(2.28-i*.34)
            f.lathe(b,[(-.18-.064*sin(i*5),.012,'Glass'),(.024,.079,'Rime')],5)
        w = front + side*.93 + Z*.65
        f.lathe(w,[(-.13,.25,'Keel'),(.022,.27,'Wall'),(.098,.2,'Amber')],8,U=u,W=Z)
        f.tube([w+Z*.19+n*.11,w-Z*.19+n*.11],.031,'Deep',5,n)
    chimney=p+u*.78-n*.74
    f.lathe(chimney,[(2,.29,'Stone'),(3.76,.29,'Stone'),(3.87,.42,'Iron'),
                     (4.01,.35,'RoofSnow'),(4.05,.20,'Iron')],6)
    f.finish('Bastion_SnowChalet',p)


def steeple(name):
    """由六方柱状冰生长出的钟塔，窗口藏在棱柱中央。"""
    f=Form()
    n=V((.83,-.56,0));u=Z.cross(n)
    towers=[(-.53,-.37,2.98,.81),(.84,-.36,2.52,.73),(.02,-.34,4.19,.92)]
    footprint=[dx*u+dy*n+(cos(i*tau/16)*X+sin(i*tau/16)*Y)*r
               for dx,dy,_,r in towers for i in range(16)]
    footprint+=bearing_rectangle(u,n,-.58,.58,.55,1.18)
    p=fitted_anchor(name,-1.83,1.35,footprint)
    for dx,dy,h,r in towers:
        b=p+dx*u+dy*n
        f.lathe(b,[(-.45,r,'Stone'),(.53*h,.98*r,'Stone'),(.59*h,1.14*r,'StonePale'),
                   (.64*h,1.13*r,'LipSnow'),(.93*h,.21*r,'Slate'),(h,.036,'RoofSnow')],6)
    portal(f,p+n*.57,u,n,.78,1.33)
    f.band(p+Z*4.30,.26,.09,.14,'Cornice',n=12,U=u,W=Z)
    for sign in (-1,1):
        q=p+u*sign*.66+n*.22
        f.lathe(q+Z*1.51,[(-.28,.125,'Deep'),(.22,.17,'Deep'),(.27,.145,'Amber')],8,U=u,W=Z)
        f.tube([q+n*.3+Z*1.36,q+n*.3+Z*1.64],.024,'Deep',5,n)
    f.finish('Bastion_CrystalChapel',p)


def lantern(name):
    """露台架在六角观星塔檐上，屋顶悬一枚灯晶。"""
    n=V((-.34,-.94,0));u=Z.cross(n)
    footprint=[(cos(i*tau/24)*X+sin(i*tau/24)*Y)*1.31 for i in range(24)]
    footprint+=bearing_rectangle(u,n,-.64,.64,1.14,1.69)
    p=fitted_anchor(name,2.15,1.47,footprint)
    f=Form()
    f.lathe(p,[(-.37,1.27,'Stone'),(.20,1.32,'StonePale'),(.33,1.30,'StonePale'),(1.7,1.01,'Stone'),
               (1.88,1.55,'Slate'),(2.0,1.76,'Gable'),(2.16,1.51,'LipSnow'),(2.30,.95,'RoofSnow')],8,.41)
    portal(f,p+n*1.15,u,n,.8,1.39)
    for i in range(6):
        a=tau*i/6;d=X*cos(a)+Y*sin(a)
        f.lathe(p+d*.84,[(2.12,.17,'Wall'),(3.38,.125,'Glass'),(3.6,.21,'Wall')],6)
    f.lathe(p,[(3.39,1.19,'Slate'),(3.5,1.38,'Slate'),(3.71,1.25,'RoofSnow'),
               (3.93,.72,'RoofSnow'),(4.50,.24,'Slate'),(4.93,.046,'Iron')],8,.41)
    f.finish('Bastion_IceLookout',p)
    core=Form()
    c=p+Z*2.88
    core.lathe(c,[(-.5,.31,'Deep'),(-.43,.43,'Deep'),(.32,.39,'Amber'),
                  (.39,.5,'Deep'),(.47,.37,'Snow')],8)
    core.finish('Beacon_Lantern',c)


def build():
    snowhouse('NorthPost')
    chalet('Moonrise')
    steeple('WestSpur')
    lantern('EastSpur')
