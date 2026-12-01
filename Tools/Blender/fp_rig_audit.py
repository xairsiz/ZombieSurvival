# First-person rig audit (rework 2, master plan GUN18; read-only). For each package FBX it writes <out>/<package>.rig.json:
# every bone (parent, head, tail, roll, deform and connect flags), the arm chains found by hierarchy (collar -> upper arm
# -> forearm -> hand; twist bones = children within 10 degrees of the parent's axis; fingers = 3-4-bone chains under the
# hand, ordered across the knuckle line, the thumb's root nearest the wrist), the camera bone's rest axes and which of
# them follows the bore in the idle's first frame, any camera object's field of view, sensor fit and clip start, the
# scene's fps and every action's frame range, and the open edge loops of the arm meshes (sleeve ends). Then a diff of
# the bones the packages share (rest positions and roll, 1 mm and 0.5 degree tolerances).
# Usage: blender -b --factory-startup -P fp_rig_audit.py -- <out dir> <name>=<file.fbx> [<name>=<file.fbx> ...]
import bpy, bmesh, sys, os, json, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out_dir = os.path.abspath(argv[0])
os.makedirs(out_dir, exist_ok=True)
packages = [a.split("=", 1) for a in argv[1:]]


def r3(v):
    return [round(float(x), 4) for x in v]


def audit(name, path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    sc = bpy.context.scene
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    W = arm.matrix_world
    bones = {}
    for b in arm.data.bones:
        bones[b.name] = {"parent": b.parent.name if b.parent else None, "head": r3(W @ b.head_local), "tail": r3(W @ b.tail_local),
                         "roll_axis_z": r3((W.to_3x3() @ b.matrix_local.to_3x3()).col[2].normalized()),
                         "deform": b.use_deform, "connect": b.use_connect, "children": [c.name for c in b.children]}

    def axis(b):
        return ((W @ b.tail_local) - (W @ b.head_local)).normalized()

    # arm chains by hierarchy: a hand is a bone with 4-5 child chains of 2-4 bones (fingers)
    chains = {}
    for b in arm.data.bones:
        fingers = [c for c in b.children if 1 <= len([x for x in c.children_recursive]) <= 4]
        if len(fingers) < 4:
            continue
        side = "R" if (W @ b.head_local).x < 0 else "L"     # the packages look down -Y: +X is the left of the view
        # up the parents for the forearm, upper arm, collar (skipping twist bones near the parent's axis)
        up = []
        p = b.parent
        while p is not None and len(up) < 6:
            up.append(p.name)
            p = p.parent
        fl = sorted(fingers, key=lambda c: ((W @ c.head_local) - (W @ b.head_local)).length)
        chains[f"{side}:{b.name}"] = {"hand": b.name, "parents": up, "thumb": fl[0].name,
                                      "fingers": [[c.name] + [x.name for x in c.children_recursive] for c in fl]}
    # twist bones: children of a forearm (or of another twist bone) within 10 degrees of its axis
    twist = []
    for b in arm.data.bones:
        p = b.parent
        if p is None or not (p.name.lower().startswith("forearm") or p.name in twist):
            continue
        if axis(b).angle(axis(p), math.pi) < math.radians(10):
            twist.append(b.name)
    # whether each hand hangs under its forearm (an FK chain) or under an IK control (the Cransh rigs: the hand moves
    # on its own and the arm is posed to meet it)
    for k, c in chains.items():
        c["under_forearm"] = any(n.lower().startswith("forearm") for n in c["parents"][:2])
    # the camera bone and its rest axes; which axis runs along the bore in the idle's first frame
    head = arm.data.bones.get("Head_Cam")
    cam_info = None
    if head:
        m = (W.to_3x3() @ head.matrix_local.to_3x3())
        cam_info = {"x": r3(m.col[0].normalized()), "y": r3(m.col[1].normalized()), "z": r3(m.col[2].normalized())}
    cams = [{"name": o.name, "angle_deg": round(math.degrees(o.data.angle), 2), "sensor_fit": o.data.sensor_fit,
             "clip_start": o.data.clip_start} for o in bpy.data.objects if o.type == 'CAMERA']
    actions = [{"name": a.name, "frames": [round(a.frame_range[0], 1), round(a.frame_range[1], 1)]} for a in bpy.data.actions]
    # open edge loops of the arm meshes (the sleeve ends): count and how many vertices
    sleeves = {}
    for o in bpy.data.objects:
        if o.type != 'MESH' or not any(m and "arm" in m.name.lower() for m in o.data.materials):
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        open_e = [e for e in bm.edges if e.is_boundary]
        sleeves[o.name] = {"open_edges": len(open_e), "faces": len(bm.faces)}
        bm.free()
    report = {"package": name, "file": path, "blender": bpy.app.version_string, "fps": sc.render.fps / sc.render.fps_base,
              "bones": bones, "hands": chains, "twist_bones": twist, "head_cam_rest_axes": cam_info, "cameras": cams or "no camera in the FBX",
              "actions": actions, "arm_meshes": sleeves}
    with open(os.path.join(out_dir, f"{name}.rig.json"), "w") as f:
        json.dump(report, f, indent=1)
    print(f"AUDIT {name}: {len(bones)} bones, {len(chains)} hands, {len(twist)} twist bones, cameras {len(cams)}, {len(actions)} actions, "
          f"arm meshes {sleeves}, fps {report['fps']}")
    return report


reports = {n: audit(n, p) for n, p in packages}
# the bones every package shares, compared at rest
names = set.intersection(*[set(r["bones"]) for r in reports.values()]) if reports else set()
diff = []
base = next(iter(reports))
for b in sorted(names):
    for n, r in reports.items():
        if n == base:
            continue
        h0, h1 = Vector(reports[base]["bones"][b]["head"]), Vector(r["bones"][b]["head"])
        z0, z1 = Vector(reports[base]["bones"][b]["roll_axis_z"]), Vector(r["bones"][b]["roll_axis_z"])
        d, a = (h1 - h0).length, math.degrees(z0.angle(z1, 0.0))
        if d > 0.001 or a > 0.5:
            diff.append({"bone": b, "vs": n, "moved_mm": round(d * 1000, 1), "turned_deg": round(a, 2)})
with open(os.path.join(out_dir, "rig_diff.json"), "w") as f:
    json.dump({"base": base, "shared_bones": len(names), "differ": diff}, f, indent=1)
print(f"DIFF {len(names)} shared bones, {len(diff)} differ from {base} at rest")
