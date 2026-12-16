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
else:
    blob('FieldShell_Dye', (0, 0, .39), (.36, .32, .39))
    blob('FieldAccent_Lip', (0, .025, .65), (.225, .205, .15))
    drum('FieldInk_Stopper', (0, .025, .792), .148, .173, 9)
    drum('FieldLight_WrappedRim', (0, .025, .718), .177, .045, 9)
    for side in (-1, 1):
        blob(f'FieldLight_Label{side}', (0, .306*side, .43), (.172, .046, .135))
        blob(f'FieldAccent_Stroke{side}', (0, .349*side, .43), (.08, .021, .073))

out.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(out), object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_unit_scale=True, use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
print('FIELD ITEM', variant, out)
