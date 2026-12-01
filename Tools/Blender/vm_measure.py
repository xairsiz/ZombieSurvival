# Measures a first-person package's gun against its hands (rework 3, WPN010): the gun's length along its bore, its height
# and the slide's length, against the firing hand's knuckle span (index to little finger knuckles) and its back's length
# (wrist to the middle knuckle), at the idle's first frame. Real references: a gloved man's knuckle span about 7.5 cm,
# the back of the hand about 10 cm; an XD 3.3 is 16.5 cm long, 11.5 cm tall; a Desert Eagle 27 cm long, 15 cm tall;
# a 4 inch Python 24 cm long, 14 cm tall.
# Usage: blender -b --factory-startup -P Tools/Blender/vm_measure.py -- <fbx> <idle suffix> <body bone> <slide bone> [<fire suffix>]
import bpy, sys
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
fbx, idle_sfx, BODY, SLIDE = a[0], a[1], a[2], a[3]
fire_sfx = a[4] if len(a) > 4 else None
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
sc = bpy.context.scene
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
W = rig.matrix_world.copy()
pb = rig.pose.bones


def act(sfx):
    c = sorted([x for x in bpy.data.actions if x.name.endswith(sfx) and not x.name.startswith("Camera")], key=lambda x: len(x.name))
    return c[0] if c else None


def use(x):
    rig.animation_data_create()
    rig.animation_data.action = x
    try:
        rig.animation_data.action_slot = x.slots[0]
    except Exception:
        pass


def at(f):
    sc.frame_set(f)
    bpy.context.view_layer.update()


def P(n):
    return W @ pb[n].head


fire = act(fire_sfx) if fire_sfx else None
fwd = None
if fire:
    use(fire)
    pts = []
    for f in range(int(fire.frame_range[0]), int(fire.frame_range[1]) + 1):
        at(f)
        pts.append((W @ pb[BODY].matrix).inverted() @ P(SLIDE))
    far = max(pts, key=lambda q: (q - pts[0]).length)
    bl = (pts[0] - far).normalized()
idle = act(idle_sfx)
use(idle)
at(int(idle.frame_range[0]))
if fire:
    fwd = ((W @ pb[BODY].matrix).to_3x3().normalized() @ bl).normalized()
    if fwd.dot(Vector((0, -1, 0))) < 0:
        fwd = -fwd
dg = bpy.context.evaluated_depsgraph_get()
O = P(SLIDE)
gun = []
for o in bpy.data.objects:
    if o.type != 'MESH' or any(m and (m.name.lower().startswith("arms") or m.name == "Mat") for m in o.data.materials):
        continue
    oe = o.evaluated_get(dg)
    me = oe.to_mesh()
    gun += [oe.matrix_world @ v.co for v in me.vertices]
    oe.to_mesh_clear()
near = [p for p in gun if (p - O).length < 0.30]
up = Vector((0, 0, 1)) - fwd * fwd.z
up.normalize()
# the gun's height direction: the largest spread perpendicular to the bore
import math
best, bdir = -1, up
for k in range(180):
    t = math.radians(k)
    side = fwd.cross(up).normalized()
    d = (up * math.cos(t) + side * math.sin(t))
    vals = [p.dot(d) for p in near]
    s = max(vals) - min(vals)
    if s > best:
        best, bdir = s, d
along = [p.dot(fwd) for p in near]
print(f"GUN {len(near)} verts within 30 cm of the slide bone: length {(max(along) - min(along)) * 100:.1f} cm, height {best * 100:.1f} cm (its up {tuple(round(x, 3) for x in bdir)} against the level up {tuple(round(x, 3) for x in up)}: "
      f"{math.degrees(bdir.angle(up)):.1f} deg)")
for s in ("R", "L"):
    span = (P(f"Bone_{s}.005") - P(f"Bone_{s}.017")).length
    back = (P(f"Bone_{s}.009") - P(f"Hand_{s}")).length
    print(f"HAND {s}: knuckle span {span * 100:.1f} cm, wrist to middle knuckle {back * 100:.1f} cm")
