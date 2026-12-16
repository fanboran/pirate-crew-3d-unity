"""Author a fantasy relay prism. Blender: -b -t 1 --python <script> -- <output.fbx>"""
from pathlib import Path
import sys
import math
import bpy

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)


def ring(w, z, bevel):
    return [(x, y, z) for x, y in [
        (-w+bevel, -w), (w-bevel, -w), (w, -w+bevel), (w, w-bevel),
        (w-bevel, w), (-w+bevel, w), (-w, w-bevel), (-w, -w+bevel)]]


def band(name, rows):
    coords = sum([ring(*r) for r in rows], [])
    faces = [tuple(reversed(tuple(range(8))))]
    for j in range(len(rows) - 1):
        for i in range(8):
            a, b = j * 8 + i, j * 8 + (i + 1) % 8
            faces.append((a, b, b+8, a+8))
    faces.append(tuple(range(len(coords)-8, len(coords))))
    mesh = bpy.data.meshes.new(name + '_mesh')
    mesh.from_pydata(coords, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


band('PrismBase_Seat', [(.44, 0, .09), (.49, .07, .105), (.49, .20, .105), (.43, .26, .09)])
band('PrismRay_Edge', [(.405, .265, .095), (.415, .29, .10), (.408, .315, .10)])
band('PrismGlass_Core', [(.37, .315, .077), (.36, .65, .10), (.27, .88, .075), (.21, .94, .061)])
band('PrismCap_Focus', [(.18, .941, .055), (.16, .965, .055)])

for index in range(4):
    angle = math.pi * index / 2
    obj = band(f'PrismCap_Marker{index}', [(.056, 0, .012), (.069, .018, .014), (.041, .038, .011)])
    for v in obj.data.vertices:
        v.co.y -= .39
        v.co.z += .53
    obj.rotation_euler.z = angle
    bpy.context.view_layer.update()

out = Path(sys.argv[sys.argv.index('--') + 1])
out.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(out), use_selection=False, object_types={'MESH'},
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
                         use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
print('PRISM RELAY:', out)
