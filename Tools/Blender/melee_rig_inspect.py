# Prints the first-person arms rig the melee and fists clips are built on (Cransh's pistol package): the bone
# hierarchy, each arm's joints in the rig's camera space (right, forward, up from Head_Cam, metres) and lengths.
# Usage: blender -b --factory-startup -P melee_rig_inspect.py -- <rig.fbx>
import bpy, sys
from mathutils import Vector, Matrix

path = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=path)
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
W = rig.matrix_world.copy()
bones = rig.data.bones


def rp(n):
    return W @ bones[n].head_local


cam = rp("Head_Cam")
B = Matrix((Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))).transposed()


def cs(p):
    d = p - cam
    return tuple(round(x, 3) for x in (d.dot(B.col[0]), d.dot(B.col[1]), d.dot(B.col[2])))


def walk(b, depth=0):
    print("  " * depth + f"{b.name}  head {cs(W @ b.head_local)}  len {b.length:.3f}  deform {b.use_deform}")
    for c in b.children:
        walk(c, depth + 1)


for b in bones:
    if b.parent is None:
        walk(b)
print("world scale", W.to_scale())
for s in ("R", "L"):
    up, fo, ha = rp(f"UpArm_{s}"), rp(f"Forearm_{s}"), rp(f"Hand_{s}")
    tw = W @ bones[f"BoneTwist_01.{s}"].tail_local
    print(f"ARM {s}: shoulder {cs(up)} elbow {cs(fo)} wrist {cs(ha)} twist01 tail {cs(tw)}; upper {(fo - up).length:.3f} fore {(tw - fo).length:.3f} fore-to-hand {(ha - fo).length:.3f}")
print("meshes", [(o.name, [m.name for m in o.data.materials], len(o.data.vertices)) for o in bpy.data.objects if o.type == 'MESH'])
print("actions", [a.name for a in bpy.data.actions])
