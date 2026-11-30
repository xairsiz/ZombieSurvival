# Measures how a gun's slide, bolt or pump bone moves relative to the gun body in every action (WPN003): slides,
# bolts and pumps run parallel to the bore, so their travel gives the bore direction in the body's own space,
# which a principal-axis fit of the mesh can't (a pistol's runs between the slide and the grip).
# Usage: blender --background --factory-startup --python slide_axis.py -- <file.fbx> <body bone> <slide bone>
import bpy, sys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
f, body_name, slide_name = args[0], args[1], args[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
pb = arm.pose.bones
if body_name not in pb or slide_name not in pb:
    print(f"MISSING bones: {body_name in pb} {slide_name in pb}")
    sys.exit(0)
sc = bpy.context.scene
arm.animation_data_create()
for a in bpy.data.actions:
    arm.animation_data.action = a
    try:
        arm.animation_data.action_slot = a.slots[0]
    except Exception:
        pass
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    pts = []
    for fr in range(f0, f1 + 1):
        sc.frame_set(fr)
        body = arm.matrix_world @ pb[body_name].matrix
        slide = arm.matrix_world @ pb[slide_name].matrix
        pts.append(body.inverted() @ slide.translation)   # the slide's origin in the body's space
    base = pts[0]
    far = max(pts, key=lambda p: (p - base).length)
    d = far - base
    # how straight the travel is: the farthest point from the line base->far, over the travel
    off = 0.0
    if d.length > 1e-6:
        u = d.normalized()
        off = max(((p - base) - u * (p - base).dot(u)).length for p in pts)
    print(f"ACTION {a.name}: frames {f0}-{f1}, travel {d.length * 100:.1f} cm, dir body-space ({d.x:+.3f},{d.y:+.3f},{d.z:+.3f})"
          + (f" unit ({u.x:+.3f},{u.y:+.3f},{u.z:+.3f}), off-line {off * 1000:.1f} mm" if d.length > 1e-6 else ""))
