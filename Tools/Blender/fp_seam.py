# Closes the loop seam a re-held clip got from fp_hold.py's shoulder move (rework 3, WPN011; ninth playtest: "the arm
# bugs out while walking with the pump").
#
# Cause: fp_hold.py turns a collar bone towards "its end + the offset" frame by frame and keys it. From the second frame
# on, the clip it reads back is already the keyed one (the new key on the frame before, interpolated towards the next
# original key), so the offset went on twice; the first and last frames carry it once. Measured on the pump's hold
# (fp_arm_track.py): the right shoulder sits 7 cm apart between frame 1 and frame 2 of every clip, and the right elbow
# jumps 4.1 cm (walk), 4.2 cm (idle) and 8.2 cm (shot) at each loop or start: the right sleeve flicks once a second
# while walking.
#
# Fix, keeping the hold the owner likes (frames 2 to N-1 untouched): the arm chain of the given side on the first and
# last frame of each clip takes the pose of its neighbour frame (the steady shoulder), and the forearm is re-aimed at
# that frame's hand. The take names are kept as they were.
#
# Usage: blender -b --factory-startup -P Tools/Blender/fp_seam.py -- <in.fbx> <out.fbx> <side R|L> <clip suffix> [...]
import bpy, sys, os
from mathutils import Vector, Matrix

args = sys.argv[sys.argv.index("--") + 1:]
src, dst, side, clips = args[0], args[1], args[2], args[3:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
sc = bpy.context.scene
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
rig.data.pose_position = 'POSE'
W = rig.matrix_world.copy()
Wi = W.inverted()
pb = rig.pose.bones
for p in pb:
    p.rotation_mode = 'QUATERNION'
names = {a.name: a.name for a in bpy.data.actions}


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


def aim_bone(name, target_world):
    pbn = pb[name]
    M = W @ pbn.matrix
    head = M.translation
    y = (M.to_3x3().normalized() @ Vector((0, 1, 0)))
    want = (target_world - head).normalized()
    q = y.rotation_difference(want)
    R3 = q.to_matrix() @ M.to_3x3().normalized()
    pbn.matrix = Wi @ (Matrix.Translation(head) @ R3.to_4x4() @ Matrix.Diagonal(M.to_scale()).to_4x4())
    bpy.context.view_layer.update()


chain = [f"Arm_{side}", f"UpArm_{side}", f"Forearm_{side}"] + [f"BoneTwist_0{i}.{side}" for i in (1, 2, 3)]
keep = []
PIN = None
for sfx in clips:
    a = act(sfx)
    if not a:
        print("NO CLIP", sfx)
        continue
    keep.append(a)
    use(a)
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    # The collar is pinned for the whole clip to the idle's steady pose (its third frame): fp_hold's compounding
    # offset also ramps the shoulder 1 cm over each clip's last 20 frames, so a seam fix alone left a 2.8 cm elbow jump
    # where the loop wraps (rework 3 test, in game). The arm then re-reaches each frame's hand with the elbow nearest
    # the frame before (the first frame: nearest the clip's own elbow), so the loop closes as the hand's does.
    if PIN is None:
        ref = act(clips[0])
        use(ref)
        at(int(ref.frame_range[0]) + 2)
        PIN = (pb[f"Arm_{side}"].location.copy(), pb[f"Arm_{side}"].rotation_quaternion.copy())
        use(a)
    prev_el = None
    worst = 0.0
    for f in range(f0, f1 + 1):
        at(f)
        el_before = (W @ pb[f"Forearm_{side}"].head).copy() if prev_el is None else prev_el
        sh0 = (W @ pb[f"UpArm_{side}"].head).copy()
        pb[f"Arm_{side}"].location, pb[f"Arm_{side}"].rotation_quaternion = PIN
        bpy.context.view_layer.update()
        nb = f - 1
        # the arm re-reaches this frame's own hand from the steady shoulder (the shot's hand kicks 6 cm between frames 1
        # and 2): two bones, the elbow on its circle at the point nearest the neighbour frame's elbow
        S, H = W @ pb[f"UpArm_{side}"].head, W @ pb[f"Hand_{side}"].head
        la = ((W @ pb[f"Forearm_{side}"].head) - S).length
        lb = ((W @ pb[f"BoneTwist_01.{side}"].tail) - (W @ pb[f"Forearm_{side}"].head)).length
        d = min((H - S).length, (la + lb) * 0.999)
        u = (H - S).normalized()
        x = (la * la - lb * lb + d * d) / (2 * d)
        r = max(0.0, la * la - x * x) ** 0.5
        C = S + u * x
        side_dir = (el_before - C) - u * (el_before - C).dot(u)
        E = C + side_dir.normalized() * r if side_dir.length > 1e-6 else C
        aim_bone(f"UpArm_{side}", E)
        aim_bone(f"Forearm_{side}", H)
        for n in chain:
            pb[n].keyframe_insert("location", frame=f)
            pb[n].keyframe_insert("rotation_quaternion", frame=f)
        gap = ((W @ pb[f"BoneTwist_01.{side}"].tail) - (W @ pb[f"Hand_{side}"].head)).length
        moved = ((W @ pb[f'UpArm_{side}'].head) - sh0).length
        worst = max(worst, gap) if prev_el is not None else gap
        if f in (f0, f0 + 1, f1 - 1, f1) or moved > 0.03:
            print(f"SEAM {a.name.split('|')[-1]} frame {f}: the {side} shoulder moved {moved * 100:.1f} cm to the pinned place; "
                  f"elbow {((W @ pb[f'Forearm_{side}'].head) - el_before).length * 100:.1f} cm from the frame before's; arm-to-hand gap {gap * 100:.2f} cm")
        prev_el = (W @ pb[f"Forearm_{side}"].head).copy()
    print(f"PINNED {a.name.split('|')[-1]}: frames {f0}-{f1}, widest arm-to-hand gap {worst * 100:.2f} cm")

if dst:
    # every take the file had stays (only the seams changed); the names as they were imported, less the extra prefix
    # Blender adds on import ("Armature|"), so Unity sees the same take names as before
    for a in bpy.data.actions:
        if a.name.startswith("Armature|Armature|"):
            a.name = a.name[len("Armature|"):]
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.data.objects:
        o.select_set(o.type in ('ARMATURE', 'MESH'))
    use(keep[0] if keep else bpy.data.actions[0])
    bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                             path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
    print("EXPORTED", dst)
