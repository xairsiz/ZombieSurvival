"""
Contact sheet of the generated trees: every FBX in a row, LOD0 in front, the same tree's LOD1 and LOD2 behind it,
rendered with Workbench in vertex colours, plus a man-sized box for scale.

    blender --background --factory-startup --python tree_preview.py -- <fbx_dir> <out.png> [lod]
"""
import bpy, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
LOD = int(argv[2]) if len(argv) > 2 else 0
GAP = float(argv[3]) if len(argv) > 3 else 11.0   # metres between trees (3 for shrubs)
VIEW_H = 2.0 * GAP   # height of the picture in metres

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
files = sorted(f for f in os.listdir(SRC) if f.lower().endswith(".fbx"))
x = 0.0
for f in files:
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(SRC, f))
    new = [o for o in bpy.data.objects if o not in before]
    root = next(o for o in new if o.parent is None)
    for o in new:
        if o.type == 'MESH' and not o.name.endswith(f"_LOD{LOD}"):
            o.hide_render = True
    root.location = (x, 0, 0)
    x += GAP
# a 1.8 m person-sized box next to the first tree
bpy.ops.mesh.primitive_cube_add(size=1, location=(-GAP * 0.45, 0, 0.9))
bpy.context.active_object.scale = (0.5, 0.3, 1.8)

cam_data = bpy.data.cameras.new("cam")
cam_data.type = 'ORTHO'
cam_data.ortho_scale = x + GAP * 0.55
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
cam.location = (x * 0.5 - GAP * 0.55, -60, VIEW_H * 0.41)
cam.rotation_euler = (math.radians(88), 0, 0)
scene.camera = cam

scene.render.engine = 'BLENDER_WORKBENCH'
sh = scene.display.shading
sh.light = 'STUDIO'
sh.color_type = 'VERTEX'
sh.show_shadows = True
sh.show_cavity = True
sh.cavity_type = 'WORLD'
scene.render.resolution_x = 2400
scene.render.resolution_y = int(2400 * VIEW_H / (x + GAP * 0.55))
scene.render.film_transparent = False
scene.world = bpy.data.worlds.new("w")
scene.world.color = (0.62, 0.7, 0.78)
scene.display.shading.background_type = 'WORLD' if hasattr(scene.display.shading, 'background_type') else scene.display.shading.background_type
scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print("PREVIEW", OUT, len(files))
