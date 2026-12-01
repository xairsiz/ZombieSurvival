# How far each hand's little finger hangs under a handgun's grip (rework 3b, WPN010; the lead's check of the aimed grip:
# "the little finger must still wrap the grip and hang no more than 1 cm below the grip's base or the magazine's floor
# plate"). At the idle's first frame, in the gun's own frame (the bore from the slide's travel in the fire clip, the up
# as the gun's widest spread across it, as Tools/Blender/vm_frame_search.py): the gun's lowest point near the slide bone
# against the lowest skin point of the vertices weighted mostly to each little finger (and to any finger), in cm, +
# under the gun. Aimed, RiggedViewModel.HandsDown slides both hands down the grip on top of this.
# Usage: blender -b --factory-startup -P Tools/Blender/vm_grip_hang.py -- <fbx> [<more fbx> ...]
import bpy, sys, math
from mathutils import Vector

for fbx in sys.argv[sys.argv.index("--") + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx)
    sc = bpy.context.scene
    rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    W = rig.matrix_world.copy()
    pb = rig.pose.bones

    def act(sfx):
        c = sorted([x for x in bpy.data.actions if x.name.endswith(sfx)], key=lambda x: len(x.name))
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

    fire, idle = act("FPS_Pistol_Fire"), act("FPS_Pistol_Idle")
    use(fire)
    pts = []
    for f in range(int(fire.frame_range[0]), int(fire.frame_range[1]) + 1):
        at(f)
        pts.append((W @ pb["PBody"].matrix).inverted() @ (W @ pb["Rif"].head))
    far = max(pts, key=lambda q: (q - pts[0]).length)
    bl = (pts[0] - far).normalized()
    use(idle)
    at(int(idle.frame_range[0]))
    fwd = ((W @ pb["PBody"].matrix).to_3x3().normalized() @ bl).normalized()
    if fwd.dot(Vector((0, -1, 0))) < 0:
        fwd = -fwd
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    arms = [o for o in meshes if any(m and m.name.lower().startswith("arms") for m in o.data.materials)]
    guns = [o for o in meshes if o not in arms]
    dg = bpy.context.evaluated_depsgraph_get()
    gp = []
    for o in guns:
        oe = o.evaluated_get(dg)
        me = oe.to_mesh()
        gp += [oe.matrix_world @ v.co for v in me.vertices]
        oe.to_mesh_clear()
    O = W @ pb["Rif"].head
    near = [p for p in gp if (p - O).length < 0.3]
    lv = (Vector((0, 0, 1)) - fwd * fwd.z).normalized()
    sd = fwd.cross(lv).normalized()
    best, up = -1, lv
    for k in range(-60, 61):
        t = math.radians(k)
        d = (lv * math.cos(t) + sd * math.sin(t)).normalized()
        v = [p.dot(d) for p in near]
        s = max(v) - min(v)
        if s > best:
            best, up = s, d
    # the up points from the grip to the slide: the slide bone sits nearer the top than the bottom
    hs = [(p - O).dot(up) for p in near]
    if max(hs) > -min(hs):
        up = -up
    gun_low = min((p - O).dot(up) for p in near)
    arm = arms[0]
    oe = arm.evaluated_get(dg)
    me = oe.to_mesh()
    vg = {g.index: g.name for g in arm.vertex_groups}
    out = []
    for s in ("R", "L"):
        little = {f"Bone_{s}.{i:03d}" for i in (17, 18, 19)} | {f"Bone_{s}.019_end"}
        fingers = {f"Bone_{s}.{i:03d}" for i in range(5, 23)}
        lo_little, lo_any = 9.0, 9.0
        for v0, ve in zip(arm.data.vertices, me.vertices):
            if not v0.groups:
                continue
            g = max(v0.groups, key=lambda x: x.weight)
            n = vg.get(g.group, "")
            h = (oe.matrix_world @ ve.co - O).dot(up)
            if n in little:
                lo_little = min(lo_little, h)
            if n in fingers:
                lo_any = min(lo_any, h)
        out.append(f"{s}: little finger {(gun_low - lo_little) * 100:+.1f} cm, lowest finger {(gun_low - lo_any) * 100:+.1f} cm")
    oe.to_mesh_clear()
    print(f"HANG {fbx.split(chr(92))[-1].split('/')[-1]}: grip base {-gun_low * 100:.1f} cm under the slide bone; " + "; ".join(out))
