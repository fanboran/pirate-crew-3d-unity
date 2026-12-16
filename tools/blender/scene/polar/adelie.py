"""0.64–0.72 米的成体阿德利企鹅，停留于背风碎石/搁冰，不是可站平台。
形态参考澳大利亚南极项目：短喙、白眼环、乌黑背颈和可觅食的真实体态。
https://www.antarctica.gov.au/about-antarctica/animals/penguins/adelie-penguin/
"""
from math import cos,sin,pi,tau,radians
from craft import Form,V,X,Y,Z
from random import Random


def oval(f,o,a,b,rx,ry,rz,key,lean=0.,segments=25):
    for j in range(15):
        t=((j/14)-.5)*(pi-.035)
        sr=cos(t)
        p=o+Z*(rz*sin(t))+a*(lean*sin(t))
        row=f.loop(p + (a*rx*cos(k*tau/segments)+b*ry*sin(k*tau/segments))*sr for k in range(segments))
        if j==0: f.face(row[::-1],key)
        else: f.skin(prev,row,key)
        prev=row
    f.face(row,key)


def bird(i,o,yaw,size,pose):
    theta=radians(yaw)
    n=X*sin(theta)+Y*cos(theta)
    u=Z.cross(n)
    f=Form()
    for j,(h,w,d,forward) in enumerate([
        (.041,.056,.071,-.026),(.058,.075,.082,-.029),(.102,.102,.096,-.027),
        (.154,.122,.113,-.006),(.205,.137,.123,.014),(.260,.144,.125,.027),
        (.317,.139,.117,.033),(.359,.134,.107,.041),(.397,.124,.104,.047),
        (.437,.104,.093,.052),(.477,.088,.083,.065),(.505,.066,.073,.079),
        (.540,.060,.064,.081),(.562,.047,.051,.087)]):
        m=40
        shift=n*(forward+pose*h*.13)*size
        row=f.loop(o+Z*(h*size)+shift+(u*cos(k*tau/m)*w+n*sin(k*tau/m)*d)*size for k in range(m))
        if j==0: f.face(row[::-1],'PenguinBack')
        else:
            # 羽区分界随胸和下巴收窄。一排连续黑白区，不用散点给它画斑点。
            threshold=-.27+.59*max(0,j-9)/4 + .16*max(0,3-j)/3
            f.skin(prev,row,lambda k:'PenguinBreast' if sin((k+.5)*tau/m)>threshold and j>1 else 'PenguinBack')
        prev=row
    f.face(row,'PenguinBack')
    for sign in (-1,1):
        # 两鳍沿身体自然下垂，尾扇短。身体比例不是顶大头的玩偶。
        at=o+(u*.121*sign+n*.009+Z*.309)*size
        for j,(h,w,d,fwd) in enumerate([(.097,.013,.014,.019),(.06,.064,.026,.003),
            (.009,.069,.028,-.017),(-.08,.050,.024,-.037),(-.18,.034,.017,-.063),(-.235,.015,.011,-.095)]):
            q=at+(Z*h+n*fwd+u*sign*(.018-j*.008))*size
            row=f.loop(q+(u*cos(k*tau/16)*d+n*sin(k*tau/16)*w)*size for k in range(16))
            if j==0:f.face(row[::-1],'PenguinBack')
            else:f.skin(prev,row,'PenguinBack')
            prev=row
        f.face(row,'PenguinBack')
        foot=o + (u*sign*.065 -n*.014+Z*.029)*size
        oval(f,foot,u,n,.052*size,.077*size,.026*size,'PenguinFeet',segments=18)
        for a in (-.026,0,.026):
            q=foot+n*.064*size+u*a*size
            f.tube([q,q+n*.018*size],.008*size,'PenguinBack',5)
    tail=o + (Z*.055-n*.13)*size
    f.tube([tail+Z*.059*size,tail-n*.078*size],[.057*size,.012*size],'PenguinBack',11,n)
    f.finish('PenguinBody_'+str(i),o,smooth=True)
    head=Form()
    pivot=o+(Z*.527+n*(.081+.067*pose))*size
    p=pivot+Z*.063*size
    oval(head,p,u,n,.077*size,.086*size,.089*size,'PenguinBack',lean=.005)
    beak=p+n*.076*size-Z*.017*size
    head.lathe(beak,[(-.009,.031,'PenguinBack'),(.023,.027,'PenguinBeak'),
                         (.052,.014,'PenguinBeak'),(.068,.004,'PenguinBack')],14,U=u,W=-Z)
    for s in (-1,1):
        look=(u*s*.84+n*.54).normalized()
        q=p+look*.073*size+Z*.019*size
        tangent=Z.cross(look)
        # 真比例的窄白眼圈；不放面向镜头的大白眼。
        head.band(q,.0155*size,.0052*size,.0047*size,'PenguinBreast',U=tangent,W=Z,n=20)
        head.lathe(q,[(.002,.011,'PenguinBack'),(.009,.009,'PenguinEye')],14,U=tangent,W=Z)
    head.finish('PenguinHead_'+str(i),pivot,smooth=True)


def bank(o,span,seed):
    """冰壁背风处露出一段灰石搁冰；海拔低于战斗落水线，不进碰撞表。"""
    f=Form()
    for i,(z,s,k) in enumerate([(-1,.54,'FarNight'),(-.52,.81,'FarCold'),
                                 (-.14,1.02,'FarBlue'),(0,1,'FarCold')]):
        sec=[]
        for j in range(46):
            a=j*tau/46
            r=1+.083*sin(3*a+seed)+.059*cos(7*a+seed*.71)
            sec.append(o+(X*span*cos(a)+Y*span*.56*sin(a))*r*s+Z*(z-.04*sin(4*a+seed)))
        row=f.loop(sec)
        if i==0: f.face(row[::-1],k)
        else: f.skin(prev,row,k)
        prev=row
    f.face(row,'FarLip')
    rnd=Random(seed)
    for j in range(18):
        a=rnd.random()*tau
        r=rnd.uniform(.47,.91)
        p=o+(X*cos(a)+Y*.5*sin(a))*r*span+Z*.024
        w=rnd.uniform(.07,.18)
        oval(f,p,X,Y,w,w*1.25,w*.49,'FarCold' if j%2 else 'FarBlue',segments=14)
    f.finish('LeeIce_'+str(seed),o,smooth=True)


def build():
    p=V((-25.5,-12.32,-2.78))
    bank(p,2.06,219)
    bird(0,p+V((-.53,.18,.04)),37,1.04,.4)
    bird(1,p+V((.31,-.23,.04)),107,.96,-.3)
    bird(2,p+V((.86,.26,.04)),132,.92,.81)
    q=V((5.75,-15.3,-2.5))
    bank(q,1.93,631)
    bird(3,q+V((.51,-.14,.04)),-15,.95,.2)
    bird(4,q+V((-.46,.26,.04)),58,1.03,-.4)
