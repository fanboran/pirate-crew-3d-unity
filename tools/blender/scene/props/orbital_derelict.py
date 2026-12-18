"""Original volumetric orbital derelict for the board's touchdown AOE."""
import math
from pathlib import Path
import sys
import bpy
from mathutils import Vector

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)


def keep(name):
    o = bpy.context.active_object
    o.name = name
    return o


def panel(name, loc, size, bevel, rotation=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rotation)
    o = keep(name)
    o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    mod = o.modifiers.new('formed edges', 'BEVEL')
    mod.width, mod.segments = bevel, 2
    o.modifiers.new('machined normals', 'WEIGHTED_NORMAL')
    return o


def cylinder(name, center, radius, depth, count=14, rotation=(0, 0, 0)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=count, radius=radius, depth=depth,
                                       location=center, rotation=rotation)
    return keep(name)


def strut(name, a, b, radius, count=8):
    a, b = Vector(a), Vector(b)
    d = b - a
    o = cylinder(name, (a + b) * .5, radius, d.length, count)
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = d.to_track_quat('Z', 'Y')
    return o


def ring(name, loc, outer, tube, rotation=(0, 0, 0)):
    bpy.ops.mesh.primitive_torus_add(major_segments=30, minor_segments=8,
        location=loc, rotation=rotation, major_radius=outer, minor_radius=tube)
    return keep(name)


def dish(name, loc, yaw):
    v, f, n = [], [], 28
    for r, height in [(0.005, 0), (.17, .030), (.36, .100), (.58, .233), (.67, .317),
                      (.67, .349), (.57, .261), (.36, .129), (.17, .058), (.005, .028)]:
        v.extend((r * math.cos(i * math.tau / n), r * math.sin(i * math.tau / n), height)
                 for i in range(n))
    for j in range(9):
        for i in range(n):
            q = (i + 1) % n
            f.append((j*n+i, j*n+q, (j+1)*n+q, (j+1)*n+i))
    mesh = bpy.data.meshes.new(name + '_shell')
    mesh.from_pydata(v, [], f)
    mesh.update()
    o = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(o)
    o.location, o.rotation_euler = loc, (.62, -.40, yaw)
    return o


# Compact heat-shield cone, heavy conical barrel and an asymmetrical service seam.
bpy.ops.mesh.primitive_cone_add(vertices=12, radius1=.49, radius2=.80, depth=.48, location=(0, 0, .40))
keep('OrbDark_HeatShield')
cylinder('OrbHull_PressureVessel', (0, 0, 1.04), .73, .95, 12)
cylinder('OrbTrim_UpperCollar', (0, 0, 1.52), .79, .15, 12)
cylinder('OrbTrim_LowerCollar', (0, 0, .65), .81, .114, 12)
cylinder('OrbDark_ServiceCrown', (0, 0, 1.68), .52, .25, 12)
cylinder('OrbGlow_ReentryEye', (0, 0, .17), .39, .077, 12)
ring('OrbTrim_CopperEdge', (0, 0, .56), .76, .034)
ring('OrbGlow_EscapePacking', (0, 0, .68), .774, .018)
ring('OrbDark_WiringCage', (0, 0, 1.40), .75, .058)
for i in range(8):
    a = math.tau * i / 8
    rot = (0, 0, a)
    x,y = math.cos(a),math.sin(a)
    panel(f'OrbHull_Plate{i}', (x*.69, y*.69, 1.04), (.18,.325,.57), .04, rot)
    if i not in {1, 5, 6}:
        panel(f'OrbTrim_Rivet{i}', (x*.785, y*.785, 1.33), (.056,.19,.072), .017, rot)
    else:
        panel(f'OrbDark_Scorch{i}', (x*.793, y*.793, .91), (.047,.235,.22), .016, rot)
    if i in {0, 3, 6}:
        panel(f'OrbGlow_Status{i}', (x*.817, y*.817, 1.20), (.045,.16,.07), .014, rot)

# Both wings have thickness and bracing. Broken far wing exposes rods instead of symmetrical decals.
for side in (-1, 1):
    length = .91 if side > 0 else .58
    root = side * 1.04
    panel(f'OrbTrim_Hinge{side}', (root, 0, 1.1), (.52,.42,.31), .048, (0,.08,0))
    for y in (-.28,.32):
        strut(f'OrbDark_Brace{side}_{y}', (side*.62,y*.7,1.26), (side*(1.12+length),y,.93), .064)
    for i in range(3 if side > 0 else 2):
        x = side * (1.20 + i * .27)
        panel(f'OrbDark_SideFrame{side}_{i}', (x, 0, 1.12), (.24,.96,.12), .022)
        for j in range(4):
            if side < 0 and j == 3 and i == 1:
                continue
            y = -.346 + j*.231
            panel(f'OrbGlass_Cell{side}_{i}_{j}', (x,y,1.189), (.189,.191,.032), .009)
    if side < 0:
        for i in range(3):
            strut(f'OrbTrim_BrokenTrace{i}', (-1.72,-.25+i*.18,1.15),
                (-1.96-i*.11,-.29+i*.19,.93+i*.085), .025, 6)

# Open concave dish, tilted off axis, plus a fork and cable without touching the wings.
dish('OrbHull_Dish', (.38,-.15,1.79), .28)
strut('OrbTrim_DishStand', (.35,-.14,1.61), (.16,-.44,2.08), .049)
strut('OrbDark_Aerial', (-.43,.20,1.48), (-.65,.53,2.02), .037)
strut('OrbGlow_AerialTip', (-.65,.53,2.02), (-.73,.66,2.16), .023, 6)
for i in range(5):
    t = math.tau * i / 5
    x,y=math.cos(t),math.sin(t)
    strut(f'OrbTrim_Skid{i}', (x*.50,y*.50,.64), (x*.93,y*.93,.18+i*.021), .067)
    panel(f'OrbDark_SkidFoot{i}', (x*.92,y*.92,.15+i*.021), (.21,.20,.11), .024,(0,0,t))

out = Path(sys.argv[sys.argv.index('--')+1]).resolve()
bpy.ops.export_scene.fbx(filepath=str(out), use_selection=False, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, use_mesh_modifiers=True,
    add_leaf_bones=False, bake_anim=False)
world_points = [(o.matrix_world @ v.co) for o in bpy.context.scene.objects for v in o.data.vertices]
extents = [max(p[k] for p in world_points)-min(p[k] for p in world_points) for k in range(3)]
assert min(extents) > .85 and len(bpy.context.scene.objects) >= 35, extents
print('Orbital derelict extent', extents, 'parts', len(bpy.context.scene.objects))
