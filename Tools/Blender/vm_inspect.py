# Inspects a gun model for the first-person viewmodel (rework 2, WPN006): per mesh its triangles, materials and how
# they blend, its open edges (holes in the surface), and faces whose normals point into the solid (drawn inside out:
# Unity culls back faces, Blender and Sketchfab draw both sides). Renders close-ups with back faces culled, as Unity
# draws them, so a see-through part shows here before it shows in the game.
# Usage: blender -b --factory-startup -P vm_inspect.py -- <model.glb|fbx> <out_dir> [part filter] [view=front,rear,left,right,top,q1]
import bpy, bmesh, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, out_dir = argv[0], argv[1]
part = argv[2] if len(argv) > 2 and not argv[2].startswith("view=") else ""
views = next((a[5:].split(",") for a in argv if a.startswith("view=")), ["front", "rear", "left", "q1", "q2"])
os.makedirs(out_dir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
if src.lower().endswith(".fbx"):
    bpy.ops.import_scene.fbx(filepath=src)
else:
    bpy.ops.import_scene.gltf(filepath=src)
bpy.context.view_layer.update()
deps = bpy.context.evaluated_depsgraph_get()
meshes = [o for o in bpy.data.objects if o.type == 'MESH']

for o in meshes:
    me = o.data
    bm = bmesh.new()
    bm.from_mesh(me)
    open_edges = sum(1 for e in bm.edges if e.is_boundary)
    nonman = sum(1 for e in bm.edges if not e.is_manifold)
    # faces pointing into the part: the ray from the face along its normal hits the same part again close by,
    # while along the reverse it escapes. A cheap test: compare with the part's centre (good for convex-ish parts)
    c = sum((v.co for v in bm.verts), Vector()) / max(1, len(bm.verts))
    inward = sum(1 for f in bm.faces if (f.calc_center_median() - c).dot(f.normal) < 0)
    mats = []
    for m in me.materials:
        if not m:
            continue
        method = getattr(m, "surface_render_method", "?")
        alpha_linked = False
        if m.use_nodes:
            for n in m.node_tree.nodes:
                if n.type == 'BSDF_PRINCIPLED' and n.inputs["Alpha"].is_linked:
                    alpha_linked = True
        mats.append(f"{m.name}(render {method}, alpha linked {alpha_linked}, backface cull {m.use_backface_culling})")
    print(f"MESH {o.name}: {len(bm.faces)} faces, {len(bm.verts)} verts, open edges {open_edges}, non-manifold {nonman}, "
          f"faces facing the part's centre {inward}/{len(bm.faces)}, dims {tuple(round(d, 4) for d in o.dimensions)}, mats {mats}")
    bm.free()

# close-ups with back faces culled (Unity's view)
for m in bpy.data.materials:
    m.use_backface_culling = True
scene = bpy.context.scene
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 900, 900
w = bpy.data.worlds.new("w"); w.use_nodes = True
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.45, 0.47, 1)
w.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
scene.world = w
# a magenta backdrop behind the part (it moves with each view): anything see-through shows it
bd_mat = bpy.data.materials.new("backdrop"); bd_mat.use_nodes = True
nt = bd_mat.node_tree
nt.nodes.clear()
em = nt.nodes.new("ShaderNodeEmission"); em.inputs["Color"].default_value = (1.0, 0.0, 0.8, 1); em.inputs["Strength"].default_value = 1.0
outn = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(em.outputs[0], outn.inputs[0])
bpy.ops.mesh.primitive_plane_add(size=1.0)
backdrop = bpy.context.active_object
backdrop.data.materials.append(bd_mat)
backdrop.visible_shadow = False
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
sun.data.energy = 4.0
sun.rotation_euler = (math.radians(40), 0, math.radians(30))
scene.collection.objects.link(sun)
focus = [o for o in meshes if part.lower() in o.name.lower()] if part else meshes
if "solo" in argv:                     # only the part, the rest hidden
    for o in meshes:
        if o not in focus:
            o.hide_render = True
pts = [o.matrix_world @ Vector(c) for o in focus for c in o.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
mid = (lo + hi) / 2
size = max((hi - lo).length, 0.01)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.lens = 50
cam.data.clip_start = size * 0.01
scene.collection.objects.link(cam)
scene.camera = cam
dirs = {"front": Vector((0, -1, 0)), "rear": Vector((0, 1, 0)), "left": Vector((-1, 0, 0)), "right": Vector((1, 0, 0)),
        "top": Vector((0, 0, 1)), "q1": Vector((-1, -1, 0.6)), "q2": Vector((1, 1, 0.6)), "q3": Vector((-0.6, 1, 0.4)),
        "xf": Vector((1, 0, 0)), "xr": Vector((-1, 0, 0)), "zf": Vector((0, 0, 1)), "zr": Vector((0, 0, -1)),
        "yf": Vector((0, 1, 0)), "yr": Vector((0, -1, 0))}
for v in views:
    d = dirs[v].normalized()
    cam.location = mid + d * size * 1.6
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    backdrop.location = mid - d * size * 1.2
    backdrop.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
    backdrop.scale = (size * 8, size * 8, 1)
    scene.render.filepath = os.path.join(out_dir, f"inspect_{os.path.splitext(os.path.basename(src))[0]}_{part or 'all'}_{v}.png")
    bpy.ops.render.render(write_still=True)
    print("render", scene.render.filepath)
