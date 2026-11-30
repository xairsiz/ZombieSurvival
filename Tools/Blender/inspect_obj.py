# Renders OBJ models side by side (side and three-quarter views) to look at their geometry.
# Usage: blender --background --factory-startup --python inspect_obj.py -- <out.png> <file.obj> [file.obj ...]
import bpy, sys, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out, files = argv[0], argv[1:]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
x = 0.0
for f in files:
    before = set(bpy.data.objects)
    bpy.ops.wm.obj_import(filepath=f)
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        # each model normalised to 4.5 m long, placed in a row
        dims = o.dimensions
        k = 4.5 / max(dims.x, dims.y, dims.z, 0.001)
        o.scale = (k, k, k)
        bpy.context.view_layer.update()
        bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
        minx = min(v.x for v in bb); minz = min(v.z for v in bb); cy = sum(v.y for v in bb) / 8
        o.location.x += x - minx
        o.location.z -= minz
        o.location.y -= cy
        bpy.context.view_layer.update()
        bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
        x = max(v.x for v in bb) + 1.5

scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'
scene.display.shading.color_type = 'TEXTURE'
scene.display.shading.show_cavity = True
scene.render.resolution_x, scene.render.resolution_y = 1600, 700
cam_data = bpy.data.cameras.new("cam"); cam_data.type = 'ORTHO'; cam_data.ortho_scale = max(x, 6.0) * 0.55
cam = bpy.data.objects.new("cam", cam_data); scene.collection.objects.link(cam); scene.camera = cam
cam.location = (x / 2, -14, 4.5); cam.rotation_euler = (math.radians(75), 0, math.radians(-12))
scene.render.filepath = out
bpy.ops.render.render(write_still=True)
print("rendered", out)
