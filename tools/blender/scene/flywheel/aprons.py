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


def floor(m,p):
    k=p.key
    g=Casting(m,p)
    if k=='Bed':
        # 机脚的斜率直接取自飞轮装配角，不沿外轮廓多画一圈。
        from plant import SKEW
        for side in (-1,1):
            for w,h,c,tint in [(2.39,3.65,.46,grey),(2.13,3.39,.46,red)]:
                pts=[(x*cos(SKEW)-y*sin(SKEW),x*sin(SKEW)+y*cos(SKEW))
                     for x,y in outline(6.62*side,0,w,h,c)]
                slot=g.add(pts,tint,0 if tint==grey else slot)
    elif k=='Gallery':
        # 飞轮沿长廊后方：后肩收拢在机床脚下，前部沿斜坡投影开口，廊心留白。
        g.slot(-2.61,1.50,7.93,2.10,(.42,.34,1.17,.40),grey)
        g.slot(3.59,1.50,4.10,2.10,(.45,1.00,.44,.64),grey)
        g.slot(1.76,-1.52,3.31,2.26,(.63,.63,.23,.23))
    elif k=='Hammer':
        g.slot(0,.30,10.92,7.75,.89,grey)
    elif k=='Operator':
        g.slot(-3.96,-.02,3.07,3.99,(.40,.91,.29,.54),grey)
        g.slot(.61,1.13,3.83,2.08,(.21,.21,.83,.83))
    elif k=='Hoist':
        g.ring(-.06,.81,2.15,grey)
    elif k=='Dies':
        g.slot(-.34,.43,3.15,3.27,(.21,.21,.82,.82))
    elif k=='Sensor':
        # 窗墙围住一侧，踏步的宽度、中心跟门洞一致。
        g.slot(-.49,1.01,4.66,3.10,(.99,.69,.31,.31),grey)
        g.slot(-.55,-1.69,2.45,1.91,(.21,.21,.59,.59))
    elif k=='Kiln':
        g.slot(-.78,.75,7.78,8.09,(.71,1.38,.79,.69),grey)
    elif k=='Gauge':
        g.slot(0,-1.15,3.04,3.61,(.80,.80,.21,.21))
        g.slot(-3.30,.17,2.99,5.06,(.87,.36,.80,.35),grey)
    elif k=='Scanner':
        g.slot(0,0,5.30,5.69,.98,grey)
    elif k=='Winch':
        for s in (-1,1):
            g.slot(3.58*s,0,1.93,5.91,.33,grey)
        g.slot(0,-1.98,2.97,2.81,(.75,.75,.21,.21))
    elif k=='Elbow':
        # 梯形肩从送出带直接折向回传带；上、下端都是接口，不再在通路上堆箱。
        bend=[(-3.33,-3.33),(-1.30,-3.33),(1.16,-.87),(1.16,1.38),
              (-1.29,3.83),(-3.04,2.08),(-1.37,.41),(-1.37,.12),(-2.14,-.65),(-3.33,-.65)]
        q=g.add(bend,grey)
        g.add([(-3.18,-3.18),(-1.37,-3.18),(1.01,-.80),(1.01,1.31),
               (-1.29,3.61),(-2.82,2.08),(-1.22,.48),(-1.22,.05),(-2.07,-.80),(-3.18,-.80)],steel,q)
    elif k=='Pack':
        i=g.slot(2.83,.17,4.69,7.13,(.92,.43,.57,.33),blue)
        g.slot(2.83,.0,4.08,6.05,.44,tin,parent=i)
        g.slot(-2.16,2.35,4.37,2.85,(.32,.27,.87,.40))
    elif k=='Chiller':
        g.ring(.99,.49,2.37,grey)
    elif k=='Stock':
        i=g.slot(-2.00,-.91,7.77,5.27,(.47,1.02,.47,.66),red)
        g.slot(-2.14,-.92,6.84,4.53,.49,tin,parent=i)
        g.slot(4.00,1.61,3.85,2.36,(.55,.48,.24,1.00))
    elif k=='Outrigger':
        g.slot(0,-.85,2.96,3.45,(.76,.76,.23,.23))
    elif k=='Packer':
        g.slot(1.47,-.23,3.95,4.44,(.48,.95,1.20,.57),grey)
    elif k=='Receipt':
        g.slot(-1.59,.29,3.30,2.28,(.31,.69,.69,.31))
    elif k=='Freight':
        g.slot(.46,-1.14,4.25,4.32,(.55,.44,.94,.42),grey)
    else:
        raise AssertionError('未设计工位地面：'+k)
    g.close()
