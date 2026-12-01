# Contact sheet of downloaded melee models before they go into Unity (lesson: judge downloaded art first): each GLB
# rendered textured from the side and from the front, next to a 10 cm grid, with EEVEE.
# Usage: blender -b --factory-startup -P melee_sheet.py -- <out folder> <a.glb> [<b.glb> ...]
import bpy, sys, os, math
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out, files = args[0], args[1:]
os.makedirs(out, exist_ok=True)

for f in files:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x, sc.render.resolution_y = 900, 900
    world = bpy.data.worlds.new("w")
    sc.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.45, 0.47, 0.5, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    bpy.ops.import_scene.gltf(filepath=f)
    objs = [o for o in bpy.data.objects if o.type == 'MESH']
    lo = Vector((1e9, 1e9, 1e9)); hi = -lo
    for o in objs:
        for c in o.bound_box:
            p = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, p)); hi = Vector(map(max, hi, p))
    ctr, size = (lo + hi) / 2, hi - lo
    ext = max(size) * 0.62
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(30))
    sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = ext * 2
    sc.collection.objects.link(cam)
    sc.camera = cam
    name = os.path.splitext(os.path.basename(f))[0]
    print(f"MODEL {name}: size {tuple(round(s, 3) for s in size)} m (x, y, z Blender), centre {tuple(round(c, 3) for c in ctr)}")
    for tag, d in (("x", Vector((1, 0, 0))), ("y", Vector((0, -1, 0))), ("z", Vector((0, 0, 1)))):
        cam.location = ctr + d * 3
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y' if tag != "z" else 'X').to_euler()
        sc.render.filepath = os.path.join(out, f"{name}_{tag}.png")
        bpy.ops.render.render(write_still=True)
