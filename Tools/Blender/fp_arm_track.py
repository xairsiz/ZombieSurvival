# Tracks the first-person arms frame by frame (rework 3, WPN011; ninth playtest: "the arm bugs out while walking with
# the pump"). For every frame of the given clips it reports, in the game camera's space (x right, y ahead, z up, from
# the camera bone): each elbow and wrist, how far each elbow moves from the frame before (a pose flipping between two
# answers shows as a jump), the gap between each forearm's end and its hand, and where each hand sits on the gun (its
# place in the gun's body bone, against the first frame of the idle: a support hand sliding off the fore-end).
#
# Usage: blender -b --factory-startup -P Tools/Blender/fp_arm_track.py -- <fbx> <body bone> <clip suffix> [<clip suffix> ...]
import bpy, sys, os, math
from mathutils import Vector, Matrix

args = sys.argv[sys.argv.index("--") + 1:]
fbx, BODY, clips = args[0], args[1], args[2:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
sc = bpy.context.scene
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
W = rig.matrix_world.copy()
pb = rig.pose.bones
B_c = Matrix((Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))).transposed()


def act(sfx):
    c = sorted([a for a in bpy.data.actions if a.name.endswith(sfx) and not a.name.startswith("Camera")], key=lambda a: len(a.name))
    return c[0] if c else None


def use(a):
    rig.animation_data_create()
    rig.animation_data.action = a
    try:
        rig.animation_data.action_slot = a.slots[0]
    except Exception:
        pass


def at(f):
    sc.frame_set(f)
    bpy.context.view_layer.update()


def P(n):
    return W @ pb[n].head


def T(n):
    return W @ pb[n].tail


def cam(p, c):
    return B_c.transposed() @ (p - c)


def r3(v):
    return "(" + ", ".join(f"{x:+.3f}" for x in v) + ")"


def screen(v, fov=50.0, aspect=16 / 9):
    # viewport 0..1 through a camera of this vertical field of view (the guns' viewmodel lens: 50 degrees)
    if v.y <= 1e-4:
        return None
    t = math.tan(math.radians(fov) * 0.5)
    return (0.5 + 0.5 * v.x / (v.y * t * aspect), 0.5 + 0.5 * v.z / (v.y * t))


ref = {}
for sfx in clips:
    a = act(sfx)
    if not a:
        print("NO CLIP", sfx)
        continue
    use(a)
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    last = {}
    jumps = []
    worst_gap = {"R": 0.0, "L": 0.0}
    hand_drift = {"R": 0.0, "L": 0.0}
    low_left = []
    for f in range(f0, f1 + 1):
        at(f)
        C = P("Head_Cam") if "Head_Cam" in pb else Vector()
        Mb = (W @ pb[BODY].matrix).inverted()
        line = [f"F{f:03d}"]
        for s in ("R", "L"):
            el, wr = P(f"Forearm_{s}"), P(f"Hand_{s}")
            sh = P(f"UpArm_{s}")
            end = T(f"BoneTwist_01.{s}")
            gap = (end - wr).length
            worst_gap[s] = max(worst_gap[s], gap)
            on_gun = Mb @ wr
            key = (sfx, s)
            if s not in ref:
                ref[s] = on_gun.copy()
            hand_drift[s] = max(hand_drift[s], (on_gun - ref[s]).length)
            if key in last:
                d = (el - last[key]).length
                if d > 0.015:
                    jumps.append(f"{s} elbow {d * 100:.1f} cm at frame {f}")
            last[key] = el.copy()
            e_c, w_c, s_c = cam(el, C), cam(wr, C), cam(sh, C)
            mid = cam((el + end) * 0.5, C)
            sp = screen(mid)
            if s == "L" and sp and 0 <= sp[0] <= 1 and 0 <= sp[1] <= 1:
                low_left.append(sp)
            line.append(f"{s}: sh {r3(s_c)} el {r3(e_c)} wr {r3(w_c)} gap {gap * 100:.1f}cm onGun {r3(on_gun)} foreMid@screen {('(%.2f, %.2f)' % sp) if sp else '-'}")
        if f in (f0, (f0 + f1) // 2, f1) or (f - f0) % 10 == 0:
            print("  ".join(line))
    # where the loop wraps (the last frame back to the first)
    at(f0)
    for s in ("R", "L"):
        d = (P(f"Forearm_{s}") - last[(sfx, s)]).length
        if d > 0.015:
            jumps.append(f"{s} elbow {d * 100:.1f} cm where the loop wraps")
    print(f"CLIP {sfx}: frames {f0}-{f1}; elbow jumps over 1.5 cm: {len(jumps)} {jumps[:12]}; widest arm-to-hand gap R {worst_gap['R'] * 100:.1f} L {worst_gap['L'] * 100:.1f} cm; "
          f"hand drift on the gun (vs the first clip's first frame) R {hand_drift['R'] * 100:.1f} L {hand_drift['L'] * 100:.1f} cm")
