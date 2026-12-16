"""两套机械展场在这里接力：红、蓝车库停放 290 原装缩比车；291 在旁边干活。"""
import bpy
from steel import *
from layout import decks,crew
import mech_kit2 as M2


def parking(key,name,dx,dy,yaw,coat,size):
    p=decks[key]
    car=M2.part_tank(name,(p.x+dx,p.y+dy,p.top),yaw,body=coat,heavy=True,scale=size)
    # 车库地坪按原装车外接箱留位。以轮带最低点接地，过滤任何穿模或悬空的摆位。
    car.location.z-=size*min(v.co.z for v in car.data.vertices)
    bpy.context.view_layer.update()
    pts=[car.matrix_world@v.co for v in car.data.vertices]
    assert abs(min(pt.z for pt in pts)-p.top)<.0001
    for pt in pts:
        x,y=abs(pt.x-p.x),abs(pt.y-p.y)
        assert x<p.w/2 and y<p.d/2 and x+y<(p.w+p.d)/2-p.cut,(name,pt)
    for _,k,x,y in crew:
        if k==key:
            assert min(hypot(v.x-p.x-x,v.y-p.y-y) for v in pts)>1.3,(key,'挤占出生位')


def scout(name,at,paint):
    """圆下巴／黑护目镜的双环巡检豆。巡线时罩内的风扇与指示光独立工作。"""
    m=surface()
    housing(m,.67,.74,.33,[st(-.57,.28,grey),st(-.38,.09,cream),st(-.28,0,glass),
        st(.13,0,paint),st(.33,0,paint),st(.54,.22,cream)])
    for i in (-1,1):
        plate(m,(.145,.055,.22),(.175*i,-.752,-.197),.023,cyan)
        pipe(m,(.55*i,0,.08),(.85*i,0,.08),.14,steel)
        part=surface()
        collar(part,.59,.81,-.02,.31,paint,40)
        collar(part,.62,.788,.29,.055,cream,40)
        collar(part,.575,.64,.04,.095,grey,40)
        pipe(part,(-.60,0,.10),(.60,0,.10),.062,grey)
        embed(m,part,(1.49*i,0,0))
        fan=surface()
        for j in range(3):
            prism(fan,[(.06,-.09),(.51,-.067),(.53,.057),(.34,.13),(.06,.07)],
                  -.02,.04,steel,angle=tau*j/3)
        fan.cyl(.162,.144,at=(0,0,-.06),seg=20,mat=yellow)
        emit(fan,name+('W' if i<0 else 'E'),(at[0]+1.49*i,at[1],at[2]+.216))
    emit(m,name,at)


def aprons():
    parking('Stock','Stop_StockRed',1.32,-.145,0,red,1.03)
    parking('Pack','Stop_StockBlue',-.42,.21,-pi/2,blue,1.0)
    # 车位上方留空，作业飞行器沿水侧来回。红方沿进厂东线，蓝方沿临海北线。
    scout('ScoutRed',(-20.53,-22.45,6.9),red)
    scout('ScoutBlue',(27.46,4.91,7.82),blue)


def ferry():
    """飞渡号：顶面是完整可落八角客舱，四只鼓风环悬在甲板以下。装饰不能变成隐形落脚点。"""
    from aprons import Casting
    from types import SimpleNamespace
    port=(-15.3,-28.61,5.68)
    deck=surface()
    housing(deck,3.26,2.46,.79,[st(-.96,.40,grey),st(-.79,.14,black),
            st(-.65,.14,orange),st(-.45,.0,orange),st(-.23,.0,black),st(-.14,0,steel),
            st(0,.14,cream)])
    casting=Casting(deck,SimpleNamespace(key='FlyDeck'))
    landing=casting.slot(0,0,5.77,4.13,.75,tin)
    # 机首一侧为可变色指示窗；顶板的两个收口让出上客边，别在客舱里贴一个大 H。
    for s in (-1,1):
        casting.slot(0,1.62*s,3.78,.40,.14,steel,gap=.05,parent=landing)
    casting.close()
    emit(deck,'FlyDeck',port)

    cabin=surface()
    housing(cabin,2.67,2.04,.88,[st(-2.50,.89,grey),st(-2.32,.41,cream),
            st(-2.03,.13,glass),st(-1.42,.13,cream),st(-1.27,0,blue),
            st(-.96,0,tin)])
    for s in (-1,1):
        plate(cabin,(.43,.092,.32),(.51*s,-1.929,-1.90),.038,cyan)
        plate(cabin,(.39,2.66,.23),(s*1.53,.0,-2.59),.078,grey)
    for i,(s,t) in enumerate([(-1,-1),(1,-1),(-1,1),(1,1)]):
        x,y=4.18*s,2.06*t
        pipe(cabin,(2.30*s,t*1.22,-1.65),(x,y,-1.47),.302,grey,24)
        pipe(cabin,(2.72*s,t*1.34,-1.03),(3.27*s,t*1.84,-1.08),.24,steel,24)
        duct=surface()
        collar(duct,1.14,1.59,-1.72,.31,grey,56)
        collar(duct,1.14,1.59,-1.41,.62,orange,56)
        collar(duct,1.11,1.58,-.79,.24,cream,56)
        collar(duct,1.125,1.25,-.55,.09,steel,56)
        pipe(duct,(0,0,-1.48),(0,0,-.86),.269,grey)
        embed(cabin,duct,(x,y,0))
        fan=surface()
        for j in range(5):
            prism(fan,[(.16,-.083),(.98,-.19),(1.04,.08),(.76,.19),(.18,.091)],
                  -.047,.094,steel,angle=tau*j/5)
        fan.lathe([(0,-.12),(.34,-.12),(.33,.11),(.24,.21),(.0,.22)],
                  seg=28,mat=blue,smooth=True)
        emit(fan,'FlyFan'+str(i),(port[0]+x,port[1]+y,port[2]-.81))
    emit(cabin,'FlyCabin',port)
    for tag,coat in [('Go',cyan),('Last',red)]:
        lights=surface()
        for s in (-1,1):
            plate(lights,(2.28,.071,.16),(0,2.44*s,-.42),.033,coat)
            plate(lights,(.069,1.67,.16),(3.241*s,0,-.42),.033,coat)
            for t in (-1,1):
                dot(lights,s*4.18,t*3.43,-.55,.119,coat,n=16,h=.13)
        emit(lights,'Fly'+tag,port)
