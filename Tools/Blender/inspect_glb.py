# Inspects downloaded GLB models (WPN003, ART001): armatures and finger bones, animations (actions) with their
# lengths, meshes, triangles, materials and texture sizes, then renders a contact sheet of all of them.
# Usage: blender --background --factory-startup --python inspect_glb.py -- <out.png> <a.glb> [b.glb ...]
import bpy, sys, math, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out, files = argv[0], argv[1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
x = 0.0
for f in files:
    before = set(bpy.data.objects)
    acts_before = set(bpy.data.actions)
    bpy.ops.import_scene.gltf(filepath=f)
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == 'MESH']
    arms = [o for o in new if o.type == 'ARMATURE']
    acts = [a for a in bpy.data.actions if a not in acts_before]
    name = os.path.basename(f)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    mats = sorted({m.name for o in meshes for m in o.data.materials if m})
    texs = sorted({(i.name, tuple(i.size)) for m in bpy.data.materials if m.use_nodes for n in m.node_tree.nodes
                   if n.type == 'TEX_IMAGE' and n.image and m.name in mats for i in [n.image]})
    print(f"GLB {name}: {len(meshes)} meshes, {tris} tris, {len(arms)} armatures, {len(acts)} actions, materials {mats}")
    for a in arms:
        bones = [b.name for b in a.data.bones]
        fingers = [b for b in bones if any(k in b.lower() for k in ("finger", "thumb", "index", "middle", "ring", "pinky", "little"))]
        print(f"  ARM {a.name}: {len(bones)} bones, {len(fingers)} finger bones; first bones {bones[:12]}")
    for act in acts:
        fr = act.frame_range
        print(f"  ACTION {act.name}: frames {fr[0]:.0f}-{fr[1]:.0f} ({(fr[1] - fr[0]) / 24:.2f} s at 24 fps)")
    for o in meshes:
        t = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print(f"  MESH {o.name}: {t} tris, parent {o.parent.name if o.parent else None}, skinned {any(m.type == 'ARMATURE' for m in o.modifiers)}")
    print(f"  TEXTURES {[(n, s) for n, s in texs][:10]}")
    # lay out side by side for the sheet
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    if not pts:
        continue
    minx = min(p.x for p in pts); maxx = max(p.x for p in pts); minz = min(p.z for p in pts); maxz = max(p.z for p in pts)
    span = max(maxx - minx, maxz - minz, 0.01)
    s = 0.6 / span                                   # every model fitted to about 0.6 m for the sheet
    miny = min(p.y for p in pts); maxy = max(p.y for p in pts)
    span = max(maxy - miny, maxz - minz, 0.01)          # FPS rigs and guns point along Y: fit their side view
    s = 0.6 / span
    roots = [o for o in new if o.parent is None]
    for r in roots:
        r.scale = r.scale * s
        r.location = (r.location - Vector(((minx + maxx) / 2, miny, minz))) * s + Vector((0, x, 0))
    x += 0.8

sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
sun.data.energy = 3.0
sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
scene.collection.objects.link(sun)
w = bpy.data.worlds.new("w"); w.use_nodes = True
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.35, 0.37, 0.4, 1)
w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
scene.world = w
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 2400, 600
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.type = 'ORTHO'
cam.data.ortho_scale = x + 0.2
scene.collection.objects.link(cam); scene.camera = cam
cam.location = (6, x / 2 - 0.1, 0.3)                   # from the side (+X), the row runs along Y
cam.rotation_euler = (math.radians(90), 0, math.radians(90))
scene.frame_set(1)
scene.render.filepath = out
bpy.ops.render.render(write_still=True)
print("sheet", out)
