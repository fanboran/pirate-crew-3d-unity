"""随装配审查堆场：车体、货箱、灯座与护栏有明确归属，不接受重叠、悬空或挤占台阶。"""
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from layout import decks,crew


def tree(obj):
    return BVHTree.FromPolygons([obj.matrix_world@v.co for v in obj.data.vertices],
                                [poly.vertices[:] for poly in obj.data.polygons])


def check(objects):
    bpy.context.view_layer.update()
    parts={o.name:o for o in objects}
    locations={
        'Stop_StockRed':'Stock','Stop_StockBlue':'Pack',
        'Stop_Inspection':'Gallery','Stop_NightShift':'Gauge',
        'Stop_Consignment':'Freight','Stop_Hydraulic':'Hoist'
    }
    for prefix,keys in [
        ('Stop_Stock','Stock Stock Stock Stock Packer Pack Pack Pack Dies Elbow'),
        ('Stop_Bin','Gallery Gallery Operator Gauge Gauge Receipt Outrigger'),
        ('Stop_Rail','Hammer Kiln Gauge Stock Pack')]:
        for i,seat in enumerate(keys.split()):
            locations[prefix+('%02d'%i)]=seat
    assert all(n in parts for n in locations),set(locations)-set(parts)
    assert all(n in parts for n in ['ScoutRed','ScoutBlue','FlyDeck','FlyCabin','FlyGo','FlyLast']+
               ['FlyFan'+str(i) for i in range(4)])
    geometry={'Stop_Couplers':tree(parts['Stop_Couplers'])}
    clear=100.
    for name,key in locations.items():
        obj=parts[name]
        p=decks[key]
        vertices=[obj.matrix_world@v.co for v in obj.data.vertices]
        z=min(v.z for v in vertices)
        assert abs(z-p.top)<.001,(name,'未落座',z,p.top)
        for v in vertices:
            if v.z>z+.082:
                continue
            x=abs(v.x-p.x)
            y=abs(v.y-p.y)
            margin=min(p.w*.5-x,p.d*.5-y,((p.w+p.d)*.5-p.cut-x-y)*.70710678)
            assert margin>.15,(name,'支脚越过切面',margin)
            clear=min(clear,margin)
        hit=tree(obj)
        for other,mesh in geometry.items():
            assert not hit.overlap(mesh),(name,'与相邻物体穿插',other)
        geometry[name]=hit
        for _,seat,x,y in crew:
            if seat==key:
                for h in (.51,1,1.49):
                    gap=hit.find_nearest(Vector((p.x+x,p.y+y,p.top+h)))[-1]
                    assert gap>.78,(name,'出生位净空不足',seat,gap)
    print('DOCKS_OK',len(locations),'checks; minimum foot clearance %.3f'%clear)
