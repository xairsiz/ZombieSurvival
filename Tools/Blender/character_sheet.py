# Imports character FBX files (Mixamo, T-pose), prints triangles, height, materials and bone count for each, and
# renders them side by side with a 1.8 m reference box.
# Usage: blender --background --factory-startup --python character_sheet.py -- <out.png> [lod=N] <a.fbx> [b.fbx ...]
# lod=N shows only the meshes named Body_LODN (game files from zombie_prep.py)
import bpy, sys, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out, files = argv[0], argv[1:]
lod = None
if files and files[0].startswith("lod="):
    lod, files = "Body_LOD" + files[0][4:], files[1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
x = 0.0
for f in files:
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=f, use_image_search=True)
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == 'MESH']
    if lod and any(o.name.startswith(lod) for o in meshes):     # source files without LODs are shown whole
        for o in meshes:
            if not o.name.startswith(lod):
                o.hide_render = True
        meshes = [o for o in meshes if o.name.startswith(lod)]
    arm = next((o for o in new if o.type == 'ARMATURE'), None)
    roots = [o for o in new if o.parent is None]
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    if not pts:
        print("CHAR", f, "no meshes")
        continue
    minx = min(p.x for p in pts); maxx = max(p.x for p in pts); minz = min(p.z for p in pts); maxz = max(p.z for p in pts)
    for r in roots:
        r.location.x += x - minx
        r.location.z -= minz
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    mats = sorted({m.name for o in meshes for m in o.data.materials if m})
    bones = len(arm.data.bones) if arm else 0
    name = f.replace("\\", "/").split("/")[-1]
    print(f"CHAR {name}: height {maxz - minz:.2f} m, tris {tris}, meshes {len(meshes)}, materials {len(mats)} {mats[:4]}, bones {bones}")
    x += (maxx - minx) + 0.8

bpy.ops.mesh.primitive_cube_add(size=1, location=(-0.6, 0, 0.9))
bpy.context.active_object.scale = (0.3, 0.3, 1.8)
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
sun.data.energy = 3.0
sun.rotation_euler = (math.radians(55), 0, math.radians(-30))
scene.collection.objects.link(sun)
w = bpy.data.worlds.new("w"); w.use_nodes = True
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.4, 0.42, 0.45, 1)
scene.world = w
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 2400, 1000
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.type = 'ORTHO'
cam.data.ortho_scale = x + 1.6                   # covers the whole row (the width is the larger side)
scene.collection.objects.link(cam); scene.camera = cam
cam.location = (x / 2 - 0.9, -12, 1.0)
cam.rotation_euler = (math.radians(90), 0, 0)
scene.render.filepath = out
bpy.ops.render.render(write_still=True)
print("sheet", out)
