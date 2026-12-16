"""原创折光仪：曲面珐琅、黄铜俯仰座与青色光芯。平滑实际构造，像素由 Unity 决定。
blender -b --factory-startup --python-exit-code 2 -P tools/blender/scene/outline_lab/build_prism_instrument.py
可选环境变量 PC3D_PRISM_STUDIO 指定 Blender 审模输出目录（不进游戏）。
"""
import math
import os
from pathlib import Path

import bpy
from mathutils import Vector

if not bpy.app.background:
    raise RuntimeError("Run this repeatable builder from Blender background mode.")
for default in list(bpy.context.scene.objects):
    bpy.data.objects.remove(default, do_unlink=True)

TAU = math.tau
ROOT = Path(__file__).resolve().parents[4]
OUT = ROOT / "checkers-brawl/Assets/Art/Models/SceneKit/OutlineLab/PrismInstrument.fbx"
MAT = {}
PARTS = []
V = Vector
N = V((0, -.834, .552)).normalized()
U = V((1, 0, 0))
W = N.cross(U)
C = V((-.055, -.085, 1.105))

# Roles stay on the FBX. The exhibit changes primary finish and per-object outline independently.
PALETTE = {
    "Enamel": ((.047, .16, .235), .38, .08),
    "EnamelEdge": ((.083, .28, .36), .31, .17),
    "Iron": ((.048, .064, .085), .34, .57),
    "Seam": ((.017, .028, .042), .59, .10),
    "Brass": ((.69, .44, .19), .33, .73),
    "PaleBrass": ((.92, .73, .409), .26, .69),
    "DarkBrass": ((.33, .216, .10), .41, .69),
    "Ivory": ((.905, .825, .648), .48, .03),
    "Coral": ((.78, .239, .134), .39, .035),
    "Glass": ((.105, .48, .58), .18, .18),
    "GlassEdge": ((.185, .69, .755), .22, .20),
    "Optic": ((.184, .74, .755), .23, .10),
    "OpticDark": ((.039, .266, .308), .24, .23),
}
for role, (col, rough, metal) in PALETTE.items():
    m = bpy.data.materials.new("Prism_" + role)
    m.diffuse_color = (*col, 1)
    m.use_nodes = True
    p = m.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*col, 1)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    p.inputs["Coat Weight"].default_value = .30 if role.startswith(("Enamel", "Glass", "Optic")) else .06
    if role in ("GlassEdge", "Optic"):
        p.inputs["Emission Color"].default_value = (*col, 1)
        p.inputs["Emission Strength"].default_value = .12
    MAT[role] = m


def mesh(name, vertices, faces, face_roles, smooth=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(vertices, [], faces)
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    roles = list(dict.fromkeys(face_roles))
    for role in roles:
        me.materials.append(MAT[role])
    for p, role in zip(me.polygons, face_roles):
        p.material_index = roles.index(role)
        p.use_smooth = smooth is True or (isinstance(smooth, set) and p.index in smooth)
    PARTS.append(ob)
    return ob


def edge_box(name, p, size, role, bevel=.045, rotation=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=p)
    ob = bpy.context.object
    ob.name = name
    ob.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if rotation:
        ob.rotation_euler = rotation
    mod = ob.modifiers.new("Cast edge", 'BEVEL')
    mod.width = bevel
    mod.segments = 4
    mod.affect = 'EDGES'
    mod.harden_normals = True
    wn = ob.modifiers.new("Retain machined planes", 'WEIGHTED_NORMAL')
    wn.keep_sharp = True
    wn.weight = 50
    ob.data.materials.append(MAT[role])
    PARTS.append(ob)
    return ob


def ellipse(theta, power):
    c, s = math.cos(theta), math.sin(theta)
    return (math.copysign(abs(c)**power, c), math.copysign(abs(s)**power, s))


def shell(name, rings, seg=88):
    """Continuous rounded housing, no stacked overlapping surfacing. Roles per height band."""
    vertices, faces, roles = [], [], []
    for z, x, y, dy, power, _ in rings:
        for k in range(seg):
            a, b = ellipse(TAU*k/seg, power)
            vertices.append((x*a, y*b+dy, z))
    for j in range(len(rings)-1):
        for k in range(seg):
            n = (k+1)%seg
            faces.append((j*seg+k, j*seg+n, (j+1)*seg+n, (j+1)*seg+k))
            roles.append(rings[j][-1])
    side = set(range(len(faces)))
    faces += [tuple(reversed(range(seg))), tuple((len(rings)-1)*seg+k for k in range(seg))]
    roles += [rings[0][-1], rings[-1][-1]]
    return mesh(name, vertices, faces, roles, side)


def ring(name, center, basis, profile, seg=80):
    """Closed turned part with authored chamfer profile (radius, forward-distance, role)."""
    ax, ay, az = basis
    vertices, faces, roles = [], [], []
    center = V(center)
    for radius, depth, _ in profile:
        for k in range(seg):
            t=TAU*k/seg
            vertices.append(center + az*depth + radius*(ax*math.cos(t)+ay*math.sin(t)))
    for j, (_, _, role) in enumerate(profile):
        q=(j+1)%len(profile)
        for k in range(seg):
            n=(k+1)%seg
            faces.append((j*seg+k,j*seg+n,q*seg+n,q*seg+k))
            roles.append(role)
    return mesh(name, vertices, faces, roles)


def sweep(name, points, radii, role, sides=14, per=10):
    """Tapered cast member with proper curved silhouette and one continuous skin."""
    pp = [V(p) for p in points]
    vertices, faces, smooth = [], [], set()
    for j in range((len(pp)-1)*per+1):
        i=min(len(pp)-2,j//per)
        t=(j-i*per)/per
        p0=pp[max(0,i-1)]; p1=pp[i]; p2=pp[i+1]; p3=pp[min(len(pp)-1,i+2)]
        p=(2*p1 + (-p0+p2)*t + (2*p0-5*p1+4*p2-p3)*t*t + (-p0+3*p1-3*p2+p3)*t*t*t)*.5
        tang=((-p0+p2)+2*(2*p0-5*p1+4*p2-p3)*t+3*(-p0+3*p1-3*p2+p3)*t*t).normalized()
        x=tang.cross(V((0,1,0))).normalized()
        y=tang.cross(x).normalized()
        w=(1-t)*radii[i][0]+t*radii[i+1][0]
        h=(1-t)*radii[i][1]+t*radii[i+1][1]
        for k in range(sides):
            theta=TAU*k/sides
            vertices.append(p + w*math.cos(theta)*x + h*math.sin(theta)*y)
    levels=len(vertices)//sides
    for j in range(levels-1):
        for i in range(sides):
            n=(i+1)%sides
            smooth.add(len(faces))
            faces.append((j*sides+i,j*sides+n,(j+1)*sides+n,(j+1)*sides+i))
    faces.extend((tuple(reversed(range(sides))),tuple((levels-1)*sides+i for i in range(sides))))
    return mesh(name,vertices,faces,[role]*len(faces),smooth)


def rivet(name, p, axis, diameter, length, role, wide=.012, seg=32):
    d=V(axis).normalized()
    x=V((0,0,1)).cross(d)
    if x.length<.01: x=V((1,0,0))
    x.normalize()
    y=d.cross(x)
    r=diameter*.5
    e=min(wide, r*.36, length*.26)
    # Nearly zero central shaft is hidden, keeping the profiles closed with proper finite vertices.
    return ring(name,p,(x,y,d),[
        (.001,0,role),(r-e,0,role),(r,e,role),(r,length-e,role),
        (r-e,length,role),(.001,length,role)
    ],seg)


def local(x=0,y=0,z=0):
    return C+x*U+y*W+z*N


def dial_tick(angle, length, r, thickness, role, depth):
    rad=math.radians(angle)
    d=U*math.sin(rad)+W*math.cos(rad)
    s=U*math.cos(rad)-W*math.sin(rad)
    p=C+d*r+N*depth
    a=p-d*length*.5-s*thickness*.5
    b=p-d*length*.5+s*thickness*.5
    c=p+d*length*.5+s*thickness*.5
    d1=p+d*length*.5-s*thickness*.5
    t=N*.009
    return mesh("Scale witness", [a,b,c,d1,a+t,b+t,c+t,d1+t],
           [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],[role]*6,False)


def build():
    # Outer shape first. A low continuous enamel housing supports an open tilted yoke.
    shell("Die-cast enamel shell", [
        (.062, .97, .617,.004,.71,"Seam"),
        (.081, 1.048,.685,.004,.68,"Iron"),
        (.115, 1.092,.725,.007,.66,"Iron"),
        (.151, 1.110,.736,.010,.66,"Enamel"),
        (.198, 1.116,.740,.012,.66,"Enamel"),
        (.344, 1.105,.720,.018,.67,"Enamel"),
        (.409, 1.053,.678,.030,.69,"EnamelEdge"),
        (.468, .947,.600,.048,.73,"EnamelEdge"),
        (.504, .847,.539,.067,.76,"Enamel"),
        (.513, .778,.502,.070,.79,"Enamel"),
    ])
    for x in (-.74,.74):
        for y in (-.46,.48):
            edge_box("Vibration foot",(x,y,.061),(.30,.24,.122),"Seam",.048)
    shell("Inset saddle and fasteners", [
        (.486,.66,.467,.106,.80,"Iron"),
        (.516,.745,.455,.107,.82,"Iron"),
        (.555,.735,.417,.110,.85,"DarkBrass"),
        (.574,.671,.389,.111,.87,"Brass"),
        (.581,.610,.368,.114,.90,"Iron")
    ])
    # Curved cast yoke follows the supported ring and has a clear window behind the optic.
    sweep("Calibrated tilt yoke", [
        (-.67,.04,1.148),(-.76,.092,.984),(-.72,.125,.755),(-.53,.148,.592),
        (-.265,.163,.555),(.110,.167,.55),(.477,.147,.574),(.714,.090,.729),
        (.775,.040,.967),(.68,.036,1.16)
    ], [(.086,.101),(.101,.100),(.119,.096),(.124,.084),(.121,.080),(.121,.080),
        (.119,.083),(.114,.095),(.106,.10),(.094,.104)], "Brass",20)
    for x in (-.56,.56):
        rivet("Pad retaining pin",(x,.23,.567),(0,0,1),.152,.036,"Iron")
        rivet("Recessed head",(x,.23,.599),(0,0,1),.099,.025,"PaleBrass")

    ring("Turned rib - dark optical barrel",C,(U,W,N),[
        (.477,-.275,"Iron"),(.539,-.275,"Iron"),(.577,-.253,"Enamel"),
        (.601,-.198,"Enamel"),(.618,-.106,"Enamel"),(.622,-.010,"EnamelEdge"),
        (.642,.082,"DarkBrass"),(.633,.140,"Brass"),(.583,.163,"Iron"),(.493,.15,"Iron")
    ],96)
    ring("Optic bezel - stepped satin brass",C,(U,W,N),[
        (.476,.117,"Iron"),(.534,.108,"DarkBrass"),(.618,.105,"Brass"),
        (.646,.120,"Brass"),(.652,.150,"PaleBrass"),(.644,.174,"Brass"),
        (.620,.193,"Brass"),(.548,.202,"PaleBrass"),(.522,.214,"Iron"),
        (.503,.203,"DarkBrass"),(.486,.190,"Iron")
    ],96)
    ring("Series seal",C,(U,W,N),[
        (.581,-.165,"Iron"),(.614,-.171,"DarkBrass"),(.621,-.155,"Brass"),
        (.617,-.137,"Brass"),(.578,-.135,"Iron")
    ],96)
    ring("Rear black objective shield",C,(U,W,N),[
        (.284,-.322,"Iron"),(.331,-.355,"Iron"),(.382,-.343,"Brass"),
        (.433,-.315,"Iron"),(.485,-.288,"Enamel"),(.461,-.257,"Iron"),(.291,-.263,"Iron")
    ],80)

    # Two layers are physically separate. The outer coating has a convex shoulder; under it a separate prism reads.
    ring("Convex blue optical skin",C,(U,W,N),[
        (.002,.108,"Glass"),(.451,.108,"Glass"),(.482,.137,"Glass"),
        (.494,.169,"GlassEdge"),(.484,.198,"Glass"),(.436,.219,"Glass"),
        (.354,.236,"Glass"),(.252,.250,"Glass"),(.142,.257,"Glass"),
        (.058,.261,"Glass"),(.002,.262,"Glass")
    ],96)
    lens_prism()
    for i in range(13):
        a=-90+i*15
        dial_tick(a,.050 if i%3==0 else .031,.573,.023 if i%3==0 else .013,
                  "Ivory" if i%3==0 else "DarkBrass",.205)

    # One asymmetric calibration control, opposite a quieter captive pivot cap.
    for sign in (-1,1):
        axis=(sign,0,0)
        p=(sign*.584,.036,1.125)
        rivet("Yoke pivot",p,axis,.290,.178,"Iron",.022)
        rivet("Bronze bearing", (sign*.711,.036,1.125),axis,.300,.097,"DarkBrass",.014)
        rivet("Bearing face",(sign*.781,.036,1.125),axis,.244,.058,"Brass",.012)
    xaxis=(V((0,1,0)),V((0,0,1)),V((1,0,0)))
    knob=V((.864,.036,1.125))
    ring("Pitch dial with bevels",knob,xaxis,[
        (.004,-.040,"Iron"),(.117,-.040,"Iron"),(.151,-.018,"Ivory"),
        (.164,.008,"Ivory"),(.164,.072,"Ivory"),(.143,.106,"Ivory"),
        (.119,.124,"PaleBrass"),(.058,.131,"Iron"),(.004,.131,"Iron")
    ],56)
    for i in range(16):
        a=TAU*i/16
        pivot=knob+xaxis[2]*.037+xaxis[0]*(.161*math.cos(a))+xaxis[1]*(.161*math.sin(a))
        edge_box("Machined thumb grip",pivot,(.058,.035,.032),"Brass",.009,(a,0,0))
    rivet("Dial lock indicator",tuple(knob+V((.131,.055,.044))),(1,0,0),.042,.014,"Coral",.005,20)

    # Front controls are cut into the panel hierarchy; rear vents read as a single service rail.
    edge_box("Recessed front control liner",(0,-.703,.277),(1.275,.073,.219),"Seam",.060,(math.radians(-8),0,0))
    edge_box("Ivory scale face",(0,-.744,.275),(.76,.022,.122),"Ivory",.034,(math.radians(-8),0,0))
    for i in range(5):
        w=(.074 if i in (0,2,4) else .043)
        edge_box("Etched scale dash",(-.239+i*.118,-.758,.272),(w,.009,.031),"DarkBrass",.005)
    edge_box("Power latch",(-.503,-.746,.272),(.156,.047,.092),"Coral",.026)
    edge_box("Calibrated release",(.503,-.746,.272),(.144,.047,.080),"Brass",.023)
    edge_box("Service gasket",(0,.718,.294),(1.31,.075,.225),"Seam",.036)
    rear=edge_box("Rear service plate",(0,.740,.294),(1.27,.109,.219),"Iron",.051)
    bpy.context.view_layer.objects.active=rear
    for modifier in list(rear.modifiers):
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    # Negative recesses, not lines printed over the enclosing case. The cavity floor is dark.
    for i in range(6):
        x=.158*(i-2.5)
        bpy.ops.mesh.primitive_cube_add(size=1,location=(x,.797,.301))
        cutter=bpy.context.object
        cutter.dimensions=(.101,.088,.085)
        bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
        mod=cutter.modifiers.new("Rounded louver corners","BEVEL")
        mod.width=.015
        mod.segments=3
        bpy.ops.object.modifier_apply(modifier=mod.name)
        cut=rear.modifiers.new("Milled service aperture","BOOLEAN")
        cut.operation='DIFFERENCE'
        cut.solver='EXACT'
        cut.object=cutter
        bpy.context.view_layer.objects.active=rear
        bpy.ops.object.modifier_apply(modifier=cut.name)
        bpy.data.objects.remove(cutter,do_unlink=True)
        edge_box("Recess baffle",(x,.756,.301),(.095,.010,.075),"Seam",.012)
    for s in (-1,1):
        for y in (-.25,.23):
            rivet("Side captive screw",(s*1.063,y,.289),(s,0,0),.067,.040,"PaleBrass",.006,20)
    rivet("Saddle cable gland",(.53,.338,.552),(0,0,1),.129,.056,"DarkBrass",.014,28)
    rivet("Rear cable gland",(.756,.675,.328),(0,1,0),.121,.066,"Iron",.015,28)
    sweep("Shrouded winding return", [(.53,.338,.603),(.55,.379,.657),(.654,.464,.614),
          (.792,.638,.489),(.788,.768,.379),(.756,.739,.328)], [(.028,.028)]*6,"Iron",16,10)


def lens_prism():
    # A visible triple-lobed internal beam splitter under the primary glass, not a glow pasted on top.
    deeps = [(.055, .128),(.274,.137),(.405,.153),(.33,.178),(.044,.198)]
    verts, faces, roles = [], [], []
    for j,(r,depth) in enumerate(deeps):
        for k in range(48):
            a=TAU*k/48
            lobes=1.0+.09*math.cos(a*3+.70) if j in (1,2,3) else 1.0
            p=local(r*lobes*math.cos(a), r*lobes*math.sin(a),depth+.013*math.cos(a*3))
            verts.append(p)
    for i in range(4):
        for k in range(48):
            n=(k+1)%48
            faces.append((i*48+k,i*48+n,(i+1)*48+n,(i+1)*48+k))
            roles.append("Optic" if ((k+3*i)//8)%3!=2 else "OpticDark")
    faces.append(tuple(4*48+k for k in range(48)))
    roles.append("Optic")
    mesh("Internal three-sector beam splitter",verts,faces,roles)


build()
bpy.ops.object.select_all(action='DESELECT')
for obj in PARTS:
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.select_set(False)
for obj in PARTS:
    obj.select_set(True)
bpy.context.view_layer.objects.active=PARTS[0]
bpy.ops.object.join()
form=bpy.context.object
form.name="PrismInstrument"
form.data.name="Cast instrument with authored material slots"
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
marker=bpy.data.objects.new("PrismFront",None)
bpy.context.collection.objects.link(marker)
marker.parent=form
marker.location=C+N*.69
marker.empty_display_size=.09
marker.select_set(True)
OUT.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(OUT),use_selection=True,object_types={'MESH','EMPTY'},
    apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',
    add_leaf_bones=False,bake_anim=False,mesh_smooth_type='OFF',use_custom_props=False)
print(f"PRISM_BUILD vertices={len(form.data.vertices)} faces={len(form.data.polygons)} path={OUT}")

def studio(directory):
    scene=bpy.context.scene
    directory=Path(directory).resolve()
    directory.mkdir(parents=True,exist_ok=True)
    # Stage cannot affect exported model; it is built after the FBX.
    stage=bpy.data.materials.new("Studio neutral")
    stage.use_nodes=True
    p=stage.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value=(.032,.042,.059,1)
    p.inputs["Roughness"].default_value=.57
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0,0,-.011))
    bpy.context.object.data.materials.append(stage)
    for role,alpha in (("Glass",.64),("GlassEdge",.86)):
        p=MAT[role].node_tree.nodes.get("Principled BSDF")
        p.inputs["Alpha"].default_value=alpha
        MAT[role].surface_render_method='DITHERED'
    def light(name,location,energy,color,size):
        data=bpy.data.lights.new(name,'AREA')
        data.energy=energy
        data.color=color
        data.shape='DISK'
        data.size=size
        ob=bpy.data.objects.new(name,data)
        scene.collection.objects.link(ob)
        ob.location=location
        ob.rotation_euler=(V((0,0,.68))-ob.location).to_track_quat('-Z','Y').to_euler()
    light("Warm key",(2.2,-3.6,5.3),515,(1,.862,.697),4.5)
    light("Soft blue fill",(-3.6,-1.65,2.55),262,(.60,.77,1),3.9)
    light("Edge window",(1.1,3.5,3.95),510,(.68,.87,1),3.55)
    light("Glass witness",(-.55,-1.9,2.75),55,(.70,.95,1),1.0)
    cam=bpy.data.cameras.new("Instrument study")
    view=bpy.data.objects.new("Instrument study",cam)
    scene.collection.objects.link(view)
    scene.camera=view
    cam.type='ORTHO'
    cam.ortho_scale=3.52
    scene.world.color=(.13,.17,.23)
    engines=scene.render.bl_rna.properties["engine"].enum_items.keys()
    scene.render.engine='BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x=1056
    scene.render.resolution_y=800
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG'
    scene.view_settings.view_transform='AgX'
    for name,from_p,target in (
        ("studio-front.png",(2.85,-5.5,3.75),(0,0,.81)),
        ("studio-rear.png",(-3.1,5.2,3.25),(0,0,.83)),
    ):
        view.location=from_p
        view.rotation_euler=(V(target)-view.location).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath=str(directory/name)
        bpy.ops.render.render(write_still=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(directory/"PrismInstrument-review.blend"))

if os.environ.get("PC3D_PRISM_STUDIO"):
    studio(os.environ["PC3D_PRISM_STUDIO"])
