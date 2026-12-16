"""同一种「着地—触达—触发抽卡」的三种造型。这里只造待领与触发姿态，没有抽卡玩法。"""
from math import sin,cos,pi,sqrt,tau
from prop_geometry import Sculpture,rect,tr,ring


def interpolate(nodes,steps):
    def value(a,b,c,d,t):
        return .5*((2*b)+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t)
    for i in range(len(nodes)-1):
        ends=[nodes[max(0,i-1)],nodes[i],nodes[i+1],nodes[min(len(nodes)-1,i+2)]]
        for k in range(steps):
            yield tuple(value(*nums,k/steps) for nums in zip(*ends))
    yield nodes[-1]


def leaf(g,profile,a,colors,shift,tilt,thickness=.073,curl=0.0,columns=34):
    """表皮与内釉各有曲率；外、里和真实叶缘都在模型中。厚度从宽肩向尖端收薄。"""
    profiles=list(interpolate(profile,4))
    h=len(profiles)-1
    def mesh(inner):
        rows=[]
        for j,(r,z,angular) in enumerate(profiles):
            row=[]
            for i in range(columns+1):
                s=i/columns
                angle=(2*s-1)*angular+(j/h)**2*curl
                dome=sin(s*pi)**.9
                u=r*cos(angle)+dome*.041
                v=r*sin(angle)
                height=z+dome*.037
                if inner:
                    u-=thickness*(.55+.45*sin(j/h*pi))
                    height-=thickness*.42
                # 展开向外绕低处肩带转动；根和底座不变。
                pin=profile[0][0]
                b=(u-pin)*cos(tilt)+(height-profile[0][1])*sin(tilt)
                t=-(u-pin)*sin(tilt)+(height-profile[0][1])*cos(tilt)+profile[0][1]
                x=pin+b+shift
                row.append((x*cos(a)-v*sin(a),x*sin(a)+v*cos(a),t))
            rows.append(row)
        return rows
    outside=mesh(False)
    inside=mesh(True)
    for j in range(h):
        for i in range(columns):
            w=[outside[j][i],outside[j][i+1],outside[j+1][i+1],outside[j+1][i]]
            # 只有周缘浅色是一圈釉层，不把薄片逐边描出彩虹。
            slot=colors[1] if i<3 or i>=columns-3 or j>=h-3 else colors[0]
            g.patch(w,slot,True)
            w=[inside[j][i],inside[j+1][i],inside[j+1][i+1],inside[j][i+1]]
            g.patch(w,colors[2],True)
        for i in (0,columns):
            w=[outside[j][i],outside[j+1][i],inside[j+1][i],inside[j][i]]
            g.patch(w if i==0 else w[::-1],colors[1],True)
    for j in (0,h):
        for i in range(columns):
            w=[outside[j][i],inside[j][i],inside[j][i+1],outside[j][i+1]]
            g.patch(w if j==0 else w[::-1],colors[1],True)


def tray(g, style):
    # 丝状导线与翼片不是站面；共同识别由同款圆框、底缘和触达时的姿态变化承担。
    style={
        'CloudBud': ('Ceramic','Ivory','Amber','Ocean'),
        'DataCapsule': ('Iron','Silver','Mint','Jade'),
        'GlacierClasp': ('Ocean','Cyan','Silver','Iron'),
    }[style]
    sides=(style[3],style[0],style[1],style[2],style[2])
    g.shell(0,0,[(.01,.338,.307),(.05,.408,.379),(.113,.511,.442),
                 (.147,.563,.484),(.212,.561,.478),(.25,.494,.421)],
            sides,style[3],style[3],n=60)
    return style


def iris(g,style,triggered):
    """抽卡口不陈列内容。动的是空圆框与三枚导光键，两边都没有可捡东西。"""
    h=.282 if not triggered else .410
    g.shell(0,0,[(.235,.337,.304),(.268,.347,.315),(h+.068,.315,.288)],
            [style[0],style[3]],style[3],style[0],n=56)
    outer=[tr(ring(.302,.275,56),0,0,z) for z in (h+.036,h+.09,h+.117)]
    inner=[tr(ring(.222,.202,56),0,0,z) for z in (h+.036,h+.095,h+.117)]
    g.loft(outer,[style[2],style[1]])
    g.rib(inner[-1],outer[-1],style[1],True)
    g.rib(inner[2],inner[1],style[2])
    g.rib(inner[1],inner[0],style[0])
    for i in range(3):
        a=i*tau/3
        pts=[(.218*cos(a),.203*sin(a),h+.111),(.303*cos(a),.278*sin(a),h+.126),
             (.382*cos(a),.352*sin(a),h+.044)]
        g.sweep(pts,[(.024,.014)]*3,[style[1],style[2]],style[3],style[1],12,curve=4)


def bud(opened):
    """陶瓷云苞：三片胖陶瓣在上端聚成略偏的三束叶尖，近镜头能看见奶白釉转入土金内层。"""
    kind='CloudBud'
    g=Sculpture(kind+('Triggered' if opened else 'Ready'))
    style=tray(g,kind)
    iris(g,style,opened)
    for k in range(3):
        a=-pi/2+k*tau/3
        profile=[(.429,.247,.69),(.553,.380,1.005),(.601,.663,1.017),
                 (.497,.872,.934),(.304,1.054,.707),(.118,1.154,.333),(.048,1.184,.073)]
        leaf(g,profile,a,('Ceramic','Ivory','Amber'),0,.98 if opened else .0,.093,(.12 if k%2 else -.07))
        pts=[((r+.03)*cos(a),(r+.03)*sin(a),z) for r,z,_ in profile[1:5]]
        if not opened:
            g.sweep(pts,[(.021,.014)]*len(pts),['Ivory']*3,'Ivory','Ceramic',12,curve=7)
    return g


def rotor_scale(g,a,deployed):
    """导电叶片是平盘内三片旋开的逗点形厚鳍，不是鼓起来的球舱。"""
    # 截面沿半径收边。错位槽道反手拧成浅的螺旋。
    sections=list(interpolate([
        (.190,.434,.189,.110),(.290,.475,.358,.158),(.433,.489,.560,.185),
        (.591,.449,.640,.229),(.746,.370,.510,.312),(.776,.333,.313,.386),
        (.741,.314,.110,.440)],6))
    n=28
    def get(r,z,wide,turn,s,inside):
        slope=(s*2-1)
        phi=turn+slope*wide+(.17 if deployed else 0)
        r1=r+(.199 if deployed else 0)
        x,y=r1*cos(phi),r1*sin(phi)
        h=z+.064*sin(pi*s)-(.084 if inside else 0)
        if deployed:
            h += .23*(1-(r-.19)/.62)*cos(pi*s*.38)
        return (x*cos(a)-y*sin(a),x*sin(a)+y*cos(a),h)
    top=[[get(*row,i/n,False) for i in range(n+1)] for row in sections]
    bottom=[[get(*row,i/n,True) for i in range(n+1)] for row in sections]
    for j in range(len(sections)-1):
        for i in range(n):
            # 紧贴壳体的大面积浅绿长窗随叶片走，不额外叠微小发光格。
            mint=2<=i<=7 and 4<j<len(sections)-6
            edge= i in (0,n-1) or j in (0,len(sections)-2)
            g.patch([top[j][i],top[j+1][i],top[j+1][i+1],top[j][i+1]],
                    'Silver' if edge else 'Mint' if mint else 'Jade',True)
            g.patch([bottom[j][i],bottom[j][i+1],bottom[j+1][i+1],bottom[j+1][i]],'Iron',True)
        for i in (0,n):
            w=[top[j][i],bottom[j][i],bottom[j+1][i],top[j+1][i]]
            g.patch(w if i==0 else w[::-1],'Ocean',True)
    for j in (0,len(top)-1):
        for i in range(n):
            w=[top[j][i],top[j][i+1],bottom[j][i+1],bottom[j][i]]
            g.patch(w if j==0 else w[::-1],'Jade',True)


def capacitor(opened):
    """数据舱闭合像带厚导电片的环形拨盘，触发后叶片沿半径滑开，焦点保留空环。"""
    kind='DataCapsule'
    g=Sculpture(kind+('Triggered' if opened else 'Ready'))
    style=tray(g,kind)
    # 闭合轮廓比站立陶苞扁一档；三道悬在地表的外肋让它像整个换向站的零件。
    for k in range(3):
        a=pi/6+k*tau/3
        rotor_scale(g,a,opened)
        g.sweep([((.348+.091*i)*cos(a-.14*sin(i*pi/4)),
                  (.348+.091*i)*sin(a-.14*sin(i*pi/4)),.123+.012*sin(i*pi/4)) for i in range(4)],
                [(.072,.045)]*4,['Iron','Ocean','Silver'],'Iron','Mint',16,curve=4)
    iris(g,style,opened)
    return g


def glacier(opened):
    """冰颌是横向的冰壳残层，留曲面但有明确的向两端扩张的风蚀轮廓。"""
    kind='GlacierClasp'
    g=Sculpture(kind+('Triggered' if opened else 'Ready'))
    style=tray(g,kind)
    for i in (0,1):
        a=-pi*.10+i*pi
        profile=[(.410,.242,1.14),(.585,.312,1.34),(.649,.463,1.39),(.515,.594,1.415),
                 (.398,.686,1.32),(.237,.712,1.18),(.076,.700,1.08)]
        cut=len(g.vertices)
        leaf(g,profile,a,('Cyan','Ivory','Ocean'),0,.99 if opened else 0,.121,(-1)**i*.161,40)
        # 不均匀收边与叠层在两极才明显，横向弧仍连续，非水晶低模断面。
        for j in range(cut,len(g.vertices)):
            x,y,z=g.vertices[j]
            c=cos(.86*y-.71*x)
            h=.055*sin(x*7.3+y*1.8)*sin((z-.1)*4.25)+.035*cos(y*8.0-x*1.5)
            g.vertices[j]=(x*1.432+.087*sin(z*2.91),y*.92+.035*sin(x*3.1),z+h*c)
        xb,yb=.560*cos(a),.408*sin(a)
        g.block(xb,yb,.108,.29,.31,.155,.087,'Silver','Ocean',angle=a)
    iris(g,style,opened)
    g.shell(0,0,[(.247,.325,.289),(.284,.349,.320),(.304,.350,.321)],
            ['Iron','Amber'],'Amber','Iron',n=44)
    return g
