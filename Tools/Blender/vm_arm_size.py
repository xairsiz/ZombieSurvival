# Measures the first-person glove and sleeve against real proportions (rework 3b, GUN12): per bone of the arms mesh, the
# mean and the 90th percentile of the skin's distance from the bone's axis (a finger's radius, the hand's half
# thickness, the forearm's radius), at the idle's first frame. Real references (a man's hand, a work glove on it):
# finger radius about 1.0 cm, the hand 2.8-3.2 cm thick through the knuckles, the forearm 4.0-4.5 cm in radius near the
# wrist (a jacket sleeve over it 5-6 cm).
# Usage: blender -b --factory-startup -P Tools/Blender/vm_arm_size.py -- <fbx> <idle clip suffix>
import bpy, sys, statistics
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=a[0])
sc = bpy.context.scene
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
W = rig.matrix_world.copy()
pb = rig.pose.bones
idle = sorted([x for x in bpy.data.actions if x.name.endswith(a[1])], key=lambda x: len(x.name))[0]
rig.animation_data_create()
rig.animation_data.action = idle
try:
    rig.animation_data.action_slot = idle.slots[0]
except Exception:
    pass
sc.frame_set(int(idle.frame_range[0]))
bpy.context.view_layer.update()
arm = next(o for o in bpy.data.objects if o.type == 'MESH' and any(m and (m.name.lower().startswith("arms") or m.name == "Mat") for m in o.data.materials))
dg = bpy.context.evaluated_depsgraph_get()
oe = arm.evaluated_get(dg)
me = oe.to_mesh()
vg = {g.index: g.name for g in arm.vertex_groups}
by = {}
for v, ve in zip(arm.data.vertices, me.vertices):
    if not v.groups:
        continue
    g = max(v.groups, key=lambda x: x.weight)
    n = vg.get(g.group, "")
    if n not in pb:
        continue
    h, t = W @ pb[n].head, W @ pb[n].tail
    p = oe.matrix_world @ ve.co
    ax = t - h
    L = ax.length
    if L < 1e-6:
        continue
    ax /= L
    s = max(0.0, min(L, (p - h).dot(ax)))
    by.setdefault(n, []).append(p - (h + ax * s))
oe.to_mesh_clear()
groups = {"fingers R": [f"Bone_R.{i:03d}" for i in (5, 6, 9, 10, 13, 14, 17, 18)], "hand R": ["Hand_R"], "forearm R": ["Forearm_R", "BoneTwist_01.R", "BoneTwist_02.R", "BoneTwist_03.R"],
          "upper arm R": ["UpArm_R"]}
# radius about each bone's own cross-section centre (the bones sit off the skin's centre line)
radii = {}
for n, offs in by.items():
    c = sum(offs, Vector()) / len(offs)
    radii[n] = [(o - c).length for o in offs]
for k, names in groups.items():
    d = [x for n in names for x in radii.get(n, [])]
    if d:
        d.sort()
        print(f"SIZE {k}: {len(d)} verts, mean radius {statistics.mean(d) * 100:.2f} cm, 90th percentile {d[int(len(d) * 0.9)] * 100:.2f} cm")
