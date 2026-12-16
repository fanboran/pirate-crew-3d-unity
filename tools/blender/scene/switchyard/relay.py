"""背板的零位计与换向显示。沿镜头方向倾斜的光瞳和空心拨盘不参与落地。"""
from machining import *


def mount(u,z,y):
    return (u,26.85+z*.9205+y*.3907,7.51-z*.3907+y*.9205)


def hoop(g,r,w,a,b,depth,mat,n=44):
    g.tube([mount(r*cos(t),depth,r*sin(t)) for t in (a+(b-a)*i/n for i in range(n+1))],w,mat,8)


def screen(g,r,z,mat,n=48):
    g.face([mount(r*cos(tau*i/n),z,r*sin(tau*i/n)) for i in range(n)],mat)


def mainframe():
    g=Part("Halo")
    eye=Part("Eye")
    rotor=Part("Rotor")
    hoop(g,3.60,.56,0,tau,.37,HULL,64)
    hoop(g,3.81,.18,0,tau,-.20,MINT,64)
    hoop(g,3.19,.28,0,tau,-.12,TRACE,64)
    screen(g,3.22,.10,INK)
    screen(g,2.91,.01,FACE)
    for j in range(4):
        a=pi*.5*j
        hoop(rotor,3.28,.156,a+.09,a+1.20,-.33,FLUX,18)
    for s in (-1,1):
        for j in (-1,1):
            g.tube([mount(s*1.63,-.24,j*.94),mount(s*2.46,-.24,0)],.158,MINT,6)
        g.tube([mount(s*4.12,.15,0),mount(s*5.22,.15,0)],.36,WALL,12)
        # 两组相互咬合的绿色发光棒给出清晰的钟架剪影。
        for j,h in enumerate((7.45,6.41)):
            x = s*(5.25+1.68*j)
            z = 26.78
            g.box(x,z,h,1.58,2.05,h+1.16,WALL,.23,0,HULL)
            g.box(x,z,h+.21,1.58,2.05,.72,NICKEL,.21,0,TRACE)
            g.box(x,z,h+.32,1.18,1.63,.14,MINT,.15)
            g.box(x,z-1.03,h-.91,.91,.12,3.08,FLUX,.04)
        g.curve([(s*6.34,26.7,3.68),(s*5.9,26.7,.10),(s*2.9,25.20,.18),(s*2.75,22.42,1.92)],
                .23,JADE,10)
    for w,h,c,y in [(2.01,3.39,TRACE,-.10),(1.82,3.27,MINT,-.16),(.86,1.98,INK,-.23)]:
        eye.face([mount(a,y,b) for a,b in rect(0,0,w,h,.32)],c)
    for x,y,l in [(-.47,.95,.51),(.19,.53,.23)]:
        eye.face([mount(a,-.29,b) for a,b in rect(x,y,l,l)],MILK)
    return [g,eye,rotor]


def matrix():
    rain=Part('Rain')
    rain.face([(-21,-21,-10),(21,-21,-10),(21,21,-10),(-21,21,-10)],INK,
              uv=[(0,0),(1,0),(1,1),(0,1)])
    return rain


def signal():
    return mainframe()+[matrix()]
