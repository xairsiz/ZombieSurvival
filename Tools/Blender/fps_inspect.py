# Prints the structure of an FPS arms+gun FBX (ART001/WPN003): scene fps, bones as a tree (with which meshes they
# move), actions with frame ranges, meshes with materials and triangle counts.
# Usage: blender --background --factory-startup --python fps_inspect.py -- <file.fbx>
import bpy, sys

f = sys.argv[sys.argv.index("--") + 1:][0]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f)
sc = bpy.context.scene
print(f"FILE {f}\nFPS {sc.render.fps}/{sc.render.fps_base}")
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
users = {}
for o in meshes:
    for g in o.vertex_groups:
        users.setdefault(g.name, []).append(o.name)


def walk(b, depth):
    u = users.get(b.name)
    h = arm.matrix_world @ b.head_local
    print(f"BONE {'  ' * depth}{b.name}  head({h.x:.3f},{h.y:.3f},{h.z:.3f})" + (f"  <- {','.join(sorted(set(u)))}" if u else ""))
    for c in b.children:
        walk(c, depth + 1)


for b in arm.data.bones:
    if b.parent is None:
        walk(b, 0)
for a in bpy.data.actions:
    print(f"ACTION {a.name}: frames {a.frame_range[0]:.0f}-{a.frame_range[1]:.0f}")
for o in meshes:
    t = sum(len(p.vertices) - 2 for p in o.data.polygons)
    mats = [m.name for m in o.data.materials if m]
    print(f"MESH {o.name}: {t} tris, materials {mats}, parent {o.parent.name if o.parent else None}, groups {len(o.vertex_groups)}")
others = [o for o in bpy.data.objects if o.type not in ('MESH', 'ARMATURE')]
print("OTHER", [(o.name, o.type) for o in others])
