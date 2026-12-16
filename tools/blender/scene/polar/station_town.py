"""极地三个作业区。用木屋架、冷色石材、真实屋檐积雪与人的尺度辨认不同街区。"""
from math import sin,cos,pi,radians
from craft import Form,V,X,Y,Z
from orrery import anchor


def frame(yaw):
    a=radians(yaw)
    u=X*cos(a)+Y*sin(a)
    return u,-Z.cross(u)


def box(f,o,u,n,w,d,h,key,chamfer=.06):
    """真实倒角的矩形木柱、冰下石台和窗框，尺寸按米。"""
    a,b=w*.5,d*.5
    c=min(chamfer,min(a,b)*.43)
    sec=[(-a,-b+c),(-a+c,-b),(a-c,-b),(a,-b+c),
         (a,b-c),(a-c,b),(-a+c,b),(-a,b-c)]
    top=f.loop(o+u*x+n*y+Z*h for x,y in sec)
    low=f.loop(o+u*x+n*y for x,y in sec)
    f.face(low[::-1],key)
    f.skin(low,top,key)
    f.face(top,key)


def window(f,o,u,n,w,h,light=True, arch=False):
    """窗下石台与格栅向外，暖光在里面。不会把建筑本体涂成发光冰。"""
    box(f,o-n*.035,u,n,w+.09,.22,h+.11,'Mullion',.085)
    box(f,o+n*.112+Z*.13,u,n,w*.82,.062,h*.79,'Amber' if light else 'WarmInner',.044)
    box(f,o+n*.158,u,n,w+.36,.33,.15,'StonePale')
    box(f,o+n*.205+Z*.113,u,n,.064,.092,h*.76,'Mullion',.007)
    box(f,o+n*.205+Z*(h*.55),u,n,w*.81,.093,.061,'Mullion',.008)
    box(f,o+n*.23+Z*.136,u,n,w+.35,.17,.045,'LipSnow',.05)
    if arch:
        f.band(o+Z*h+n*.24,w*.48,.19,.22,'Stone',0,180,U=u,W=Z,n=24)


def entry(f,o,u,n,w):
    """1.97 米的棋子与 2.6 米的门同框，尺度由真实结构而不是楼的占屏比例证明。"""
    box(f,o,u,n,w*1.09,.29,2.75,'Mullion')
    for i in range(9):
        box(f,o+n*.192+Z*.13+u*(i-4)*w*.096,u,n,w*.091,.10,2.37,
            ['Spruce','Gable','Spruce','Oak','Oak'][i%5],.013)
    for k in (-1,1):
        box(f,o+u*k*w*.55,u,n,.24,.36,2.81,'Iron')
    box(f,o+Z*2.69+n*.02,u,n,w+.41,.41,.27,'Gable')
    for step in range(3):
        box(f,o+n*(.34+.20*step)-Z*.022,u,n,w+.48+.25*step,.36,.23-.07*step,
            'StonePale',.08)
    box(f,o+u*.27+n*.271+Z*1.35,u,n,.054,.095,.15,'Amber',.012)


def joist(f,o,u,n,w,d,eave,stone):
    box(f,o-Z*.42,u,n,w,d,.88,'Stone')
    box(f,o+Z*.43,u,n,w+.115,d+.11,.16,'StonePale')
    key='Stone' if stone else 'Spruce'
    box(f,o+Z*.56,u,n,w-.18,d-.21,eave-.52,key,.15)
    # 墙不是一块无厚度贴画，宽排板和梁柱跟着门窗分格。
    for sign in (-1,1):
        wall=o+n*sign*(d*.504)
        if not stone:
            for k in range(10):
                c=wall+Z*(.59+.321*k)
                box(f,c,u,n,w-.36,.116,.288,'Spruce' if k%4 != 2 else 'Gable',.036)
        for j,x in enumerate((-w*.474,-w*.163,w*.172,w*.478)):
            p=wall+u*x
            box(f,p,u,n,.22,.33,eave+.01,'Oak' if j in (0,3) else 'Mullion',.035)
        box(f,wall+Z*.63,u,n,w+.08,.31,.19,'Gable')
        box(f,wall+Z*(eave-.23),u,n,w+.08,.29,.27,'Iron')
    if stone:
        # 石屋基座沿旧石块排砌；雪只堆石檐、窗台和屋顶而不把材质盖成一个白块。
        for row in range(5):
            for sign in (-1,1):
                q=o+n * sign * (d*.485)
                for j in range(6):
                    x=-w*.46 + (j+.37+ .14*(row%2))*w*.163
                    st='StonePale' if (row*5+j)%7==2 else ('Brownstone' if (row+j*3)%9==0 else 'Stone')
                    box(f,q+u*x+Z*(.37+.37*row),u,n,w*.145,.20,.311,st,.051)


def house(f,o,u,n,w,d,eave,crest,seed,stone=False,door_center=0.):
    joist(f,o,u,n,w,d,eave,stone)
    front=o+n*d*.517
    rear=o-n*d*.513
    for side in (-1,1):
        for t in ( -.35,.31 ):
            window(f,(front if side>0 else rear)+u*(w*t)+Z*1.53,u,n*side,
                   min(1.18,w*.175),1.39, light=(side>0 or t<0),arch=stone)
        side_wall=o+u*(side*(w*.505))+n*(-d*.16)
        window(f,side_wall+Z*1.6,n,u*side,min(1.15,d*.27),1.43,light=(side>0))
    entry(f,front+u*door_center,u,n,min(1.45,w*.25))
    for side in (-1,1):
        # 前后两个屋脊墙，向内弯的松木桁架不离开主梁。
        sec=[(-d*.5,eave-.11),(-d*.36,eave+.46),(-d*.16,eave+crest*.7),
             (0,eave+crest-.05),(d*.15,eave+crest*.7),(d*.39,eave+.43),(d*.5,eave-.11)]
        wall=[o+u*(side*w*.498)+n*z+Z*y for z,y in sec]
        f.face(f.loop(wall),'Gable' if not stone else 'Stone')
        f.tube(wall,.082,'Mullion',10,n)
        window(f,o+u*(side*w*.502)+Z*(eave+.58),n,u*side, .64,.73,light=False,arch=True)

    for sign in (-1,1):
        roof(f,o,u,n,w,d,eave,crest,sign,seed)


def surface(o,u,n,w,d,h,crest,side,t,r):
    # 屋檐轻轻翘起来，边翘处有积雪结舌，不是两块电脑生成的白板。
    shell=h+crest*(max(0,1-r)**1.11)+.21 * r*r
    shell+= .282*(abs(2*t-1)**4)*r - .079*sin(t*2*pi)*r*r
    return o+u*((t-.5)*(w+.96)) + n*(side*(d*.54+.41)*r+.12*sin(t*pi)) + Z*shell


def roof(f,o,u,n,w,d,h,crest,side,seed):
    def skin(mark, base, weathered):
        for i in range(25):
            t=i/24
            row=f.loop(base(t,j/20,k) for k,j in [(0,j) for j in range(21)]+[(1,j) for j in range(20,-1,-1)])
            if not i:f.face(row[::-1],mark)
            else:f.skin(prev,row,weathered)
            prev=row
        f.face(row,mark)
    def bare(t,r,k):
        q=surface(o,u,n,w,d,h,crest,side,t,r)
        return q-Z*(.235*k)
    skin('Slate',bare,lambda j:'Slate' if j<20 else 'Gable')
    # 一侧薄雪、另一侧厚堆；沿瓦自上而下压落，在风口留下深色屋顶。两种材料都有连续曲线。
    def drift(t,r,k):
        rough=.067*sin(17*t+seed) + .024*sin(37*t+side) + .014*sin(73*t+seed*1.6)
        start=.047+.17*sin(3.5*t + seed)**2 if side>0 else .33+.14*sin(t*7.8+seed)
        stop=1.025+rough*.38 if side>0 else .91 + .11*sin(t*8+seed)+rough*.64
        at=start+(stop-start)*r
        q=surface(o,u,n,w,d,h,crest,side,t*.984+.008,at)
        bump=(.09+.26*sin(r*pi*.92))*(.82 + .18 *sin(t*11.2+seed)) + .039*sin(t*19.4+side*r*7)
        return q+Z*(bump if not k else -.081)
    skin('RoofSnow',drift,lambda j:'RoofSnow' if j<20 else 'LipSnow')
    # 暴露的瓦行只保留薄层，不把描边细线密铺到整座白屋上。
    for p in (.18,.37,.54,.69,.81,.93):
        if side>0 and p>.22:continue
        pts=[surface(o,u,n,w,d,h,crest,side,t/24,p)+Z*.018 for t in range(1,24)]
        f.tube(pts,.029,'Mullion',7,Z)
    rim=[surface(o,u,n,w,d,h,crest,side,t/24,1)-Z*.15 for t in range(25)]
    f.tube(rim,.14,'Gable',10,n)

def arches(f,o,u,n,w,d,h,key='Stone'):
    """实心石拱和半层筑雪，开口是空间，不是黑色装饰贴纸。"""
    r=w*.5
    trough=h-r
    f.band(o+Z*trough,r,.64,d,key,0,180,U=u,W=Z,n=34)
    for j in range(11):
        a=14+j*13.4
        f.band(o+Z*trough+n*d*.51,r,.66,.14,'StonePale' if j in (1,4,8) else 'Stone',
               a,a+11.9,U=u,W=Z,n=4)
    f.band(o+Z*trough,r+.3,.16,d+.16,'LipSnow',36,148,U=u,W=Z,n=22)
    for s in (-1,1):
        q=o+u*s*r
        box(f,q,u,n,.65,d,trough+ .095,key,.085)
        box(f,q-Z*.15,u,n,.87,d+.19,.43,'StonePale',.10)


def chimney(f,o,u,n,w,h):
    box(f,o,u,n,w,w*.85,h,'Stone',.09)
    box(f,o+Z*(h-.15),u,n,w+.22,w+.02,.2,'Iron',.06)
    box(f,o+Z*(h+.06),u,n,w+.27,w+.05,.19,'RoofSnow',.09)
    box(f,o+Z*(h+.24),u,n,w*.68,w*.59,.04,'Iron')


def station():
    """北脊整栋铺设仪器的档案室、外露木屋架和测星小廊；南面无遮挡。"""
    f=Form()
    o=anchor('NorthPost',.05,4.54)
    u,n=frame(-8)
    house(f,o,u,n,8.1,4.4,3.86,2.8,3.4,stone=True)
    chimney(f,o+u*2.78-n*.84+Z*3.48,u,n,.73,2.62)
    chimney(f,o-u*2.72-n*.54+Z*3.41,u,n,.61,2.61)
    # 山墙窗口上的横梁开着试风孔，标明它是测星站而不是重复一栋住宅。
    for x in (-1.88,0,1.88):
        q=o+u*x+n*2.38+Z*3.36
        window(f,q,u,n,.66,.85,light=(x==0))
    terrace=o+u*3.95+n*.46
    box(f,terrace,u,n,2.43,3.67,.22,'StonePale',.19)
    for x in (.34,1.10):
        for d in (-1.59,1.57):
            q=terrace+u*x+n*d
            box(f,q,u,n,.31,.29,2.68,'Oak',.045)
    tr=terrace+u*.57+Z*2.65
    roof(f,tr,n,u,3.75,1.92,0,.61,1,2.1)
    roof(f,tr,n,u,3.75,1.92,0,.61,-1,2.1)
    # 北面的屋顶露出台站风筒与一座密闭的圆顶望远室，轮廓不是另一座员工宿舍。
    rot=o+u*1.14-n*1.81+Z*3.80
    f.lathe(rot,[(-.32,1.34,'Stone'),(.72,1.46,'StonePale'),
                 (1.21,1.42,'Stone'),(2.21,1.38,'Gable'),(2.52,1.48,'Slate')],30)
    for k in range(24):
        a=k*pi/12
        e=(cos(a)*u+sin(a)*n)
        q=rot+e*1.40+Z*2.20
        f.tube([q-Z*.19,q+Z*.13],.055,'Iron',6)
    cup=rot+Z*2.48
    f.lathe(cup,[(0,1.48,'Iron'),(.18,1.45,'Slate'),(.36,1.39,'Slate'),(.62,1.26,'Slate'),
                 (.92,1.06,'Gable'),(1.11,.81,'LipSnow'),(1.26,.65,'RoofSnow'),
                 (1.39,.37,'RoofSnow'),(1.43,.16,'RoofSnow')],42)
    # 圆顶前的一缕铸铁开缝是实际刻在面上的环线。
    f.band(cup,1.482,.062,.10,'Iron',20,277,U=u,W=n,n=48)
    f.finish('Bastion_StationArchive',o)


def harbor_beacon():
    """西驿站：工棚靠冰岸，石台有把真实落脚空间围出港口标志的灯塔。"""
    o=anchor('Harbor',-3.45,.90)
    u,n=frame(94)
    f=Form()
    house(f,o,u,n,5.8,3.85,3.43,1.9,7.1,stone=False,door_center=-.18)
    tower=o+u*3.65-n*.49
    f.lathe(tower,[(-.39,1.46,'Stone'),(.1,1.51,'Stone'),(.38,1.54,'StonePale'),
                   (.62,1.36,'Stone'),(2.72,1.15,'Brownstone'),(4.82,1.02,'Stone'),
                   (5.10,1.11,'StonePale'),(5.19,1.27,'Mullion'),(5.49,1.27,'Iron'),
                   (5.62,1.16,'StonePale')],40,.02)
    ko=tower+Z*5.57
    f.lathe(ko,[(.02,.86,'Mullion'),(.17,.91,'StonePale'),(1.0,.84,'WarmInner'),
                (1.02,.9,'Iron')],30)
    for i in range(8):
        a=pi*i/4
        r=V((cos(a),sin(a),0))
        s=Z.cross(r)
        window(f,ko+r*.84+Z*.16,s,r,.46,.68,True)
        q=ko+r*.91
        f.tube([q,q+Z*1.12],.07,'Iron',9,r)
    f.lathe(ko,[(.96,1.02,'Iron'),(1.18,1.17,'Slate'),(1.48,1.02,'LipSnow'),
                (1.81,.79,'RoofSnow'),(2.44,.28,'RoofSnow'),(2.58,.09,'Iron')],40,.02)
    box(f,tower+n*1.21,u,n,1.14,.34,2.4,'WarmInner',.06)
    arches(f,tower+n*1.31,u,n,1.21,.25,2.43)
    f.finish('Bastion_HarborGables',o)


def foundry():
    """南湾的除冰工棚，装卸门让物体体量一眼能读。廊后有冷雾压住远处外缘。"""
    f=Form()
    o=anchor('Quarter',.40,-3.51)
    u,n=frame(160)
    house(f,o,u,n,7.48,3.82,3.81,2.50,12.0,stone=False)
    chimney(f,o+u*2.36-n*.69+Z*3.9,u,n,.88,2.79)
    chimney(f,o+u*1.54-n*.83+Z*3.72,u,n,.64,2.20)
    annex=o-u*4.91+n*.85
    box(f,annex,u,n,2.53,4.06,.29,'Stone')
    roof(f,annex,u,n,3.2,4.32,3.08,.71,1,4.8)
    roof(f,annex,u,n,3.2,4.32,3.08,.71,-1,4.8)
    for s in (-1,1):
        for q in (-1.42,1.42):
            base=annex+u*(1.3*s)+n*q
            box(f,base,u,n,.24,.24,3.19,'Oak',.038)
    arches(f,annex+n*1.98,u,n,2.24,.54,3.16)
    duct=o+u*3.38-n*1.34+Z*2.56
    f.tube([duct,duct+u*.93,duct+u*1.22+Z*.27,duct+u*1.20+Z*1.33],
           [.18,.18,.18,.16],'Mullion',15,n)
    # 屋檐侧有半开的冻住木门，后面是暗间，不与雪地混成一片。
    f.finish('Bastion_WorkshopBays',o)


def build():
    station()
    harbor_beacon()
    foundry()
