"""甲板是同一张带分色的网，不用浮在碰撞面上的贴片。每个压槽必须完全容纳自己的嵌件。"""
from steel import *
from mathutils.geometry import delaunay_2d_cdt


def outline(x,y,w,h,c):
    a,b=w/2,h/2
    tl,tr,br,bl=(c,)*4 if isinstance(c,(int,float)) else c
    assert max(tl+tr,bl+br)<w and max(tl+bl,tr+br)<h
    return [(x-a+bl,y-b),(x+a-br,y-b),(x+a,y-b+br),(x+a,y+b-tr),
            (x+a-tr,y+b),(x-a+tl,y+b),(x-a,y+b-tl),(x-a,y-b+bl)]


def area(pts):
    return sum(a[0]*b[1]-b[0]*a[1] for a,b in zip(pts,pts[1:]+pts[:1]))*.5


class Casting:
    """每个分区只能位于显式父区内，不准让两套图形互相遮盖。切完后整张甲板恰好覆盖一次。"""
    def __init__(self,m,p):
        self.key=p.key
        self.m=m
        caps=[i for i,f in enumerate(m.faces)
              if len(f)==8 and all(abs(m.verts[j][2])<.00001 for j in f)]
        assert len(caps)==1,p.key
        i=caps[0]
        self.rim=m.faces.pop(i)
        m.face_smooth.pop(i)
        self.parts=[([m.verts[j][:2] for j in self.rim],m.face_mat.pop(i),{})]

    def add(self,path,mat,parent=0):
        order=len(self.parts)
        self.parts.append((path,mat,{parent}|set(self.parts[parent][2])))
        return order

    def slot(self,x,y,w,h,c,coat=steel,gap=.10,parent=0):
        idx=self.add(outline(x,y,w,h,c),grey,parent)
        if coat==grey:
            return idx
        return self.add(outline(x,y,w-2*gap,h-2*gap,c),coat,idx)

    def ring(self,x,y,r,mat):
        def shape(radius):
            return [(x+radius*cos(k*tau/32),y+radius*sin(k*tau/32)) for k in range(32)]
        i=self.add(shape(r),grey)
        return self.add(shape(r-.22),mat,i)

    def close(self):
        m=self.m
        points,paths=[],[]
        for path,col,_ in self.parts:
            assert area(path)>0,(self.key,path)
            m._slot(col)
            paths.append(tuple(range(len(points),len(points)+len(path))))
            points.extend(Vector(p) for p in path)
        pos,_,tri,src,_,owners=delaunay_2d_cdt(points,[],paths,1,1.e-5,True)
        ix=[]
        for i,q in enumerate(pos):
            assert len(src[i])==1,(self.key,'轮廓交叉或重合',q,src[i])
            j=src[i][0]
            if j<len(self.rim):
                ix.append(self.rim[j])
            else:
                ix.append(len(m.verts))
                m.verts.append((q.x,q.y,0.))
                m.vert_aux.append(0.)
        total=0
        for f,ids in zip(tri,owners):
            assert 0 in ids,(self.key,'嵌板越界',ids,[tuple(pos[j]) for j in f])
            i=max(ids)
            assert set(ids)-{i}==set(self.parts[i][2]),(self.key,'饰面互叠',ids)
            sz=area([pos[j] for j in f])
            assert sz>1.e-8,(self.key,f)
            total+=sz
            m.faces.append(tuple(ix[j] for j in f))
            m.face_mat.append(self.parts[i][1])
            m.face_smooth.append(False)
        assert abs(total-area(self.parts[0][0]))<.0001,(self.key,total)


# 图案以接口而不是扩容后的几何中心定位。扩出去的部分是真货位，不能拉伸旧车道。
DATUM={'Stock':(-18.4,-18),'Pack':(19.7,4.7),'Elbow':(13.4,-4.6),'Gauge':(9,23),
       'Operator':(-21.2,-10.2),'Dies':(-11.5,-1.2),'Packer':(1.65,-14),'Receipt':(9.7,-16.5)}


def floor(m,p):
    k=p.key
    g=Casting(m,p)
    dx,dy=DATUM.get(k,(p.x,p.y))
    dx-=p.x
    dy-=p.y
    def poly(path,col,parent=0):
        q=[(x+dx,y+dy) for x,y in path]
        return g.add(q if area(q)>0 else q[::-1],col,parent)
    def slot(x,y,w,h,c=.25,paint=steel,gap=.10,parent=0):
        return g.slot(x+dx,y+dy,w,h,c,paint,gap,parent)
    def rect(x,y,w,h,col,parent=0):
        a,b=w*.5,h*.5
        return poly([(x-a,y-b),(x+a,y-b),(x+a,y+b),(x-a,y+b)],col,parent)
    def row(x,y,n,span,width,vertical=False):
        # 排风口整块嵌进板材，鳍片与黑槽共边。
        def piece(u,l,w,col,owner):
            return (rect(x,y+u,w,l,col,owner) if vertical else rect(x+u,y,l,w,col,owner))
        outer=piece(0,span,width,grey,0)
        inner=piece(0,span-.13,width-.12,black,outer)
        for i in range(n):
            step=(span-.18)/n
            piece(step*(i-(n-1)/2),.43*step,width-.18,tin,inner)
    def tread(x,y,w,h,n):
        pitch=w/n
        for j in range(n):
            u=x+(j-(n-1)*.5)*pitch
            t=slot(u,y,pitch-.052,h,(.31 if j==0 else .09,.09,.31 if j==n-1 else .09,.09),cream,.055)
            if j==0 or j==n-1:
                for i in range(3):
                    q=(.5*pitch-.35-.185*i)*(-1 if j==0 else 1)
                    rect(u+q,y,.081,h*.44,grey if i==0 else tin,t)
    def run(path,w,paint,parent=0,offset=0):
        seq=[Vector(a) for a in path]
        normals=[]
        for a,b in zip(seq,seq[1:]):
            q=b-a
            normals.append(Vector((-q.y,q.x)).normalized())
        left,right=[],[]
        for i,p0 in enumerate(seq):
            a,b=normals[max(0,i-1)],normals[min(i,len(normals)-1)]
            n=(a+b).normalized()
            n=n/n.dot(b)
            left.append(tuple(p0+n*(offset-w/2)))
            right.append(tuple(p0+n*(offset+w/2)))
        return poly(left+right[::-1],paint,parent)
    def shorten(path,delta):
        v=[Vector(q) for q in path]
        v[0]+=delta*(v[1]-v[0]).normalized()
        v[-1]+=delta*(v[-2]-v[-1]).normalized()
        return v
    def gutter(path,coat=orange):
        q=run(path,.47,grey)
        e=run(shorten(path,.063),.30,black,q)
        run(shorten(path,.15),.13,coat,e)
    def tracks(x,y,length,width,vertical=False,parent=0):
        def bar(a,b,w,h,col,owner):
            if vertical:
                return rect(x+b,y+a,h,w,col,owner)
            return rect(x+a,y+b,w,h,col,owner)
        for s in (-1,1):
            v=width*s*.5
            channel=bar(0,v,length,.365,grey,parent)
            rail=bar(0,v,length-.17,.186,steel,channel)
            bar(0,v+s*.037,length-.26,.055,cream,rail)
            stop=bar(.5*length+.17,v,.25,.58,black,parent)
            bar(.5*length+.17,v,.12,.44,yellow,stop)
    def moor(x,y,r,vertical=False):
        for s in (-1,1):
            u,v=(x,y+s*r) if vertical else (x+s*r,y)
            q=g.ring(u+dx,v+dy,.345,black)
            rect(u,v,.18,.060,steel,q)
            for i in (0,1):
                t=s*(r-.55-.31*i)
                if vertical: rect(x,y+t,.41,.17,cream)
                else: rect(x+t,y,.17,.41,cream)
    def ring(x,y,r,n,coat):
        a=g.ring(x+dx,y+dy,r,coat)
        b=poly([(x+(r-.32)*cos(k*tau/40),y+(r-.32)*sin(k*tau/40)) for k in range(40)],grey,a)
        for j in range(n):
            angle=tau*j/n
            u=x+(r-.108)*cos(angle)
            v=y+(r-.108)*sin(angle)
            poly([(u+.062*cos(i*tau/8),v+.062*sin(i*tau/8)) for i in range(8)],steel,a-1)
    def hazard(x,y,length,breadth,vertical=False):
        def pt(u,v):
            return (x-v,y+u) if vertical else (x+u,y+v)
        base=rect(x,y,breadth if vertical else length,length if vertical else breadth,black)
        n=round(length/.52)
        for i in range(n):
            u=length*((i+.5)/n-.5)
            d=length/n*.227
            h=breadth*.433
            poly([pt(u-d*.05,-h),pt(u+d*1.84,-h),pt(u+d*.05,h),pt(u-d*1.84,h)],yellow,base)

    if k=='Bed':
        from plant import SKEW
        for side in (-1,1):
            for x,y,w,h in [(6.62*side,0,2.39,3.45),(4.28*side,1.96,3.34,2.22)]:
                path=outline(x,y,w,h,.41)
                if abs(x)<5:
                    x-=side*.37
                    path=outline(x,y,3.02,h,.41)
                pts=[(u*cos(SKEW)-v*sin(SKEW),u*sin(SKEW)+v*cos(SKEW)) for u,v in path]
                poly(pts,grey)
        slot(.30,-1.50,5.87,2.38,.52,grey)
        row(3.72,-3.89,19,5.03,.45)
    elif k=='Gallery':
        slot(-4.49,1.10,4.06,3.02,(.68,.21,.24,.78))
        slot(3.61,1.06,5.03,3.14,(.27,1.10,.28,.83))
        gutter([(-6.26,-.48),(-5.79,-.95),(-2.59,-.95),(-1.68,-.04),
                (-1.68,1.52),(-.76,2.44),(.50,2.44)])
        tread(1.67,-1.97,9.32,1.32,4)
        row(6.58,.09,11,2.98,.43,True)
    elif k=='Hammer':
        slot(0,.26,9.64,7.61,.74,grey)
        row(-.47,-4.18,17,4.92,.50)
        for s in (-1,1):
            hazard(s*3.84,-4.17,1.65,.5)
            gutter([(s*5.61,-.36),(s*5.61,-2.71),(s*4.89,-3.43)])
    elif k=='Operator':
        tread(1.84,-.83,6.59,2.0,3)
        slot(-4.00,-.21,3.01,3.84,(.47,.74,.41,.26))
        tracks(-7.21,-.31,2.92,1.72,True)
        gutter([(-1.73,.23),(-1.73,.66),(-.96,1.43),(3.69,1.43),(4.42,.70)])
        row(1.15,2.06,16,4.8,.35)
    elif k=='Hoist':
        ring(-.06,.81,1.91,10,orange)
        gutter([(2.3,.67),(2.30,-1.26),(1.42,-2.14),(.04,-2.14)])
        row(0,-3.11,14,3.81,.53)
    elif k=='Dies':
        slot(-3.27,.0,2.13,3.89,(.57,.30,.22,.37))
        tracks(-.02,-.35,3.89,1.77)
        gutter([(.87,1.77),(2.15,1.77),(3.16,.76),(3.16,-.36)],tin)
    elif k=='Sensor':
        slot(-.49,1.01,4.66,3.10,(.99,.69,.31,.31),grey)
        tread(-.33,-1.68,2.26,1.69,2)
        gutter([(2.28,.81),(2.28,-.81),(1.53,-1.56),(1.12,-1.56)],tin)
        row(-2.08,-1.36,5,1.16,.42,True)
    elif k=='Kiln':
        slot(-.41,.23,7.62,8.69,.84,grey)
        for x in (-2,1.42):
            row(x,-4.72,10,2.97,.64)
        gutter([(4.37,3.04),(4.37,-2.85),(3.26,-3.96),(2.96,-3.96)])
        hazard(-4.51,.04,5.18,.40,True)
    elif k=='Gauge':
        slot(-3.04,1.35,3.55,3.18,(.35,.21,1.11,.33))
        tread(2.12,.55,5.43,1.62,3)
        tracks(0,-1.98,2.06,2.25,True)
        gutter([(-4.33,-.68),(-3.29,-1.72),(-2.14,-1.72)],tin)
        row(1.23,2.27,18,4.83,.63)
    elif k=='Scanner':
        slot(0,.16,5.29,5.53,.97,grey)
        row(-.19,-3.04,12,3.20,.43)
    elif k=='Winch':
        for s in (-1,1):
            slot(3.58*s,.22,1.93,5.70,.33,grey)
            slot(2.06*s,.26,.84,5.32,.25,steel)
        tracks(-.04,.03,5.82,2.19,True)
        moor(0,-3.14,2.71)
    elif k=='Elbow':
        bend=[(-3.38,-1.90),(-1.76,-1.90),(-.17,-.31),(-.17,.95),(-2.35,3.13)]
        i=run(bend,2.61,grey)
        j=run(shorten(bend,.052),2.41,tin,i)
        for sign in (-1,1):
            a=run(shorten(bend,.106),.26,black,j,sign)
            run(shorten(bend,.16),.102,steel,a,sign)
        for q in (-2.37,-1.91,-1.45):
            rect(-2.70,q,.19,.31,cream,j)
        slot(3.39,1.04,2.28,5.90,(.27,.21,.47,.59))
        row(.34,-4.53,14,3.92,.59)
    elif k=='Pack':
        i=slot(2.83,.17,4.69,7.13,(.92,.43,.57,.33),blue)
        slot(2.83,.0,4.08,6.05,.44,tin,parent=i)
        slot(9.33,-1.26,4.41,4.42,(.61,.55,.88,.48))
        slot(7.78,2.81,4.15,2.19,(.26,.22,.23,.51))
        tracks(-1.56,1.53,3.77,2.15,True)
        tracks(-2.03,-1.75,4.01,1.53)
        row(-4.92,.19,15,4.23,.63,True)
        moor(-1.86,-3.59,2.37)
    elif k=='Chiller':
        ring(.99,.49,2.19,12,orange)
        gutter([(-1.15,1.83),(-1.86,1.83),(-2.57,1.12),(-2.57,-1.05),(-1.65,-1.97),(-.12,-1.97)])
        row(.61,-2.54,10,2.69,.49)
    elif k=='Stock':
        i=slot(-2.00,-.91,7.77,5.27,(.47,1.02,.47,.66),red)
        slot(-2.14,-.92,6.84,4.53,.49,tin,parent=i)
        slot(-10.66,-1.52,4.72,5.36,(1,.26,.50,.43))
        slot(-10.63,2.44,4.11,2.04,.29)
        slot(3.87,-3.66,3.87,2.26,(.24,.85,.17,.55))
        tracks(3.88,1.16,3.31,1.89)
        tracks(-7.05,-.27,6.41,1.15,True)
        moor(-.21,-4.87,1.82)
    elif k=='Outrigger':
        slot(-.11,1.43,2.40,2.12,(.47,.44,.31,.32))
        tracks(0,-1.44,2.84,1.70,True)
        hazard(0,2.83,1.50,.38)
    elif k=='Packer':
        slot(.77,1.41,4.99,2.31,(.28,.46,.14,.87))
        tracks(.04,-1.36,6.84,1.57)
        hazard(-2.98,1.01,1.47,.49,True)
        row(.13,-4.70,15,4.00,.61)
    elif k=='Receipt':
        tracks(.0,.53,5.87,1.5)
        row(2.12,-2.04,7,2.17,.46,True)
        slot(-2.17,-2.13,2.09,1.94,.26)
    elif k=='Freight':
        slot(.50,-1.27,4.11,4.57,(.55,.44,.98,.43),grey)
        tracks(.14,2.14,2.13,2.57,True)
        moor(-2.23,-.12,1.85,True)
    else:
        raise AssertionError('未设计工位地面：'+k)
    g.close()
