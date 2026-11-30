# Measures every Mixamo animation (ZOM002, research A7 speed matching): duration, how far the hips travel over the
# ground per second (the speed the clip was authored for, before Unity bakes it in place), the turn over the clip and
# the hips' lowest and highest height. Writes SourceAssets/Mixamo/clip_speeds.json, which the Unity importer reads to
# set blend-tree thresholds so a zombie's feet match the ground speed the NavMeshAgent gives it.
# Usage: blender --background --factory-startup --python clip_speeds.py -- <Animations dir> <out.json>
import bpy, sys, os, json, math

argv = sys.argv[sys.argv.index("--") + 1:]
root, out = os.path.abspath(argv[0]), os.path.abspath(argv[1])
result = {}
for folder, _, files in os.walk(root):
    for f in sorted(files):
        if not f.lower().endswith(".fbx") or f.lower().startswith("x bot"):
            continue
        path = os.path.join(folder, f)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        scene.render.fps, scene.render.fps_base = 30, 1.0     # Mixamo exports at 30 fps; frames == seconds * 30
        bpy.ops.import_scene.fbx(filepath=path)
        arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
        if not arm or not arm.animation_data or not arm.animation_data.action:
            print("SKIP", f)
            continue
        act = arm.animation_data.action
        f0, f1 = (int(round(v)) for v in act.frame_range)
        hips = next((pb for pb in arm.pose.bones if pb.name.endswith("Hips")), None)
        hands = [pb for pb in arm.pose.bones if pb.name.endswith("LeftHand") or pb.name.endswith("RightHand")]
        head = next((pb for pb in arm.pose.bones if pb.name.endswith(":Head")), None)
        pts, fwd, reach, headReach = [], [], [], []
        for fr in range(f0, f1 + 1):
            scene.frame_set(fr)
            m = arm.matrix_world @ hips.matrix
            pts.append(m.translation.copy())
            fwd.append(math.degrees(math.atan2(m.col[2].x, m.col[2].y)))   # hips' up/forward axis heading
            # attack timing: the frame where a hand (or the head, for bites) is furthest from the hips over the ground
            hp = m.translation
            reach.append(max(math.hypot(*((arm.matrix_world @ h.head) - hp).xy) for h in hands) if hands else 0)
            headReach.append(math.hypot(*((arm.matrix_world @ head.head) - hp).xy) if head else 0)
        dur = max((f1 - f0) / 30.0, 1e-3)
        d = pts[-1] - pts[0]
        horiz = math.hypot(d.x, d.y)
        turn = (fwd[-1] - fwd[0] + 180) % 360 - 180
        zs = [p.z for p in pts]
        rel = os.path.relpath(path, root).replace("\\", "/")
        result[rel] = {"duration": round(dur, 3), "speed": round(horiz / dur, 3), "travel": round(horiz, 3),
                       "turn": round(turn, 1), "hipsMin": round(min(zs), 3), "hipsMax": round(max(zs), 3),
                       "frames": f1 - f0 + 1,
                       "handReachTime": round(reach.index(max(reach)) / 30.0, 3), "handReach": round(max(reach), 3),
                       "headReachTime": round(headReach.index(max(headReach)) / 30.0, 3), "headReach": round(max(headReach), 3)}
        print(f"CLIP {rel}: {dur:.2f}s speed {horiz / dur:.2f} m/s travel {horiz:.2f} m turn {turn:.0f} hips {min(zs):.2f}-{max(zs):.2f}"
              f" hand {max(reach):.2f} m at {reach.index(max(reach)) / 30.0:.2f}s head {max(headReach):.2f} m at {headReach.index(max(headReach)) / 30.0:.2f}s")
with open(out, "w") as fh:
    json.dump(result, fh, indent=1, sort_keys=True)
print("wrote", out, len(result))
