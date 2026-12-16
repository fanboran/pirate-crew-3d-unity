"""Build a fantasy glow critter and a dye flask for the board game."""
from pathlib import Path
import sys
import bpy

out = Path(sys.argv[sys.argv.index('--') + 1])
variant = sys.argv[sys.argv.index('--') + 2]
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)

def blob(name, at, sizes, segments=12, rings=6):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=1, location=at)
    obj = bpy.context.object
    obj.name = name
    obj.scale = sizes
    return obj

def drum(name, at, w, h, verts=10):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=w, depth=h, location=at)
    obj = bpy.context.object
    obj.name = name
    return obj

if variant == 'glow':
    blob('FieldShell_Critter', (0, 0, .42), (.39, .35, .39))
    blob('FieldAccent_Hood', (0, .025, .62), (.355, .31, .19))
    for s in (-1, 1):
        wing = blob(f'FieldAccent_Lug{s}', (.31*s, .015, .58), (.155, .135, .16))
        wing.rotation_euler.y = s * .6
        for side in (-1, 1):
            blob(f'FieldInk_Eyes{s}_{side}', (.137*s, .302*side, .49), (.075, .053, .097))
            blob(f'FieldLight_EyeGlint{s}_{side}', (.143*s, .349*side, .529), (.028, .018, .027))
            blob(f'FieldLight_Cheek{s}_{side}', (.237*s, .276*side, .38), (.058, .028, .031))
    blob('FieldLight_LanternDot', (0, .04, .858), (.095, .09, .095))
    stem = drum('FieldInk_Sprout', (0, .04, .759), .033, .16, 8)
elif variant == 'dye':
    blob('FieldShell_Dye', (0, 0, .39), (.36, .32, .39))
    blob('FieldAccent_Lip', (0, .025, .65), (.225, .205, .15))
    drum('FieldInk_Stopper', (0, .025, .792), .148, .173, 9)
    drum('FieldLight_WrappedRim', (0, .025, .718), .177, .045, 9)
    for side in (-1, 1):
        blob(f'FieldLight_Label{side}', (0, .306*side, .43), (.172, .046, .135))
        blob(f'FieldAccent_Stroke{side}', (0, .349*side, .43), (.08, .021, .073))

else:
    from math import cos, sin, pi
    blob('FieldShell_ToyBell', (0, 0, .24), (.24, .23, .26))
    drum('FieldInk_BellBand', (0, 0, .13), .255, .066, 10)
    blob('FieldLight_BellBead', (0, 0, .054), (.096, .087, .065))
    drum('FieldInk_Stem', (0, 0, .52), .039, .57, 8)
    for side in (-1, 1):
        blob(f'FieldInk_BellEye{side}', (.087*side, -.197, .28), (.039, .035, .067))
        blob(f'FieldLight_BellSpark{side}', (.087*side, -.226, .30), (.014, .013, .022))
    for parity in (0, 1):
        verts, faces = [], []
        for wedge in range(parity, 10, 2):
            a, b = wedge * .2 * pi, (wedge + 1) * .2 * pi
            start = len(verts)
            verts.extend([(0, 0, .98), (.36*cos(a),.36*sin(a),.90), (.62*cos(a),.62*sin(a),.71),
                          (.62*cos(b),.62*sin(b),.71), (.36*cos(b),.36*sin(b),.90),
                          (.567*cos((a+b)/2), .567*sin((a+b)/2), .635)])
            faces.extend([(start, start+1, start+4), (start+1,start+2,start+5,start+4),
                          (start+4,start+5,start+3)])
        name = f'FieldAccent_CanopyPetals{parity}' if parity == 0 else 'FieldLight_CanopyPetals1'
        mesh = bpy.data.meshes.new(name + '_mesh')
        # Both sides of the paper-colored canopy are visible.
        mesh.from_pydata(verts, [], faces + [tuple(reversed(f)) for f in faces])
        mesh.update()
        ob = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(ob)

out.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(out), object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_unit_scale=True, use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
print('FIELD ITEM', variant, out)
