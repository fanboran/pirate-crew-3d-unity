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
    parking('Stock','Stop_StockRed',-2.13,-.92,0,red,1.03)
    parking('Pack','Stop_StockBlue',2.83,.21,-pi/2,blue,1.0)
    # 车位上方留空，作业飞行器沿水侧来回。红方沿进厂东线，蓝方沿临海北线。
    scout('ScoutRed',(-20.53,-22.45,6.9),red)
    scout('ScoutBlue',(27.46,4.91,7.82),blue)
