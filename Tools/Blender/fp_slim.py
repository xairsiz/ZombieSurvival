# GUN12: a slimmer glove and sleeve for the first-person arms (rework 3b, WPN010; tenth playtest: "one big glove covers
# the revolver"). Measured on the pistol package's arms (Tools/Blender/vm_arm_size.py, about each bone's own section
# centre): the gloved fingers 1.51 cm in radius (a man's finger in a work glove about 1.0-1.1 cm), the sleeve at the
# forearm 6.0 cm (a jacket sleeve 5-6 cm). The Remington package's own arms read 1.24 and 4.2.
#
# Each vertex of the arms mesh moves towards its bones' section centre lines in the rest pose, by the factor of each
# bone it is weighted to (blended by its weights, so joints and the cuff stay smooth): finger phalanges 0.74, the thumb
# 0.80, the palm and metacarpals 0.86, the forearm and its twist bones 0.88, the upper arm 0.92. Bones, weights, UVs and
# every clip are untouched. Run before fp_grip.py, whose finger curls then rest the thinner fingers on the gun.
#
# One arm set everywhere (the lead, rework 3b): the machine pistol's and the rifle's packages carry the same arms mesh
# (the same factors); the pump's own arms are already slimmer (fingers 1.24 cm, forearm 4.2) and only its gloves come
# down to the handguns' new fingers (1.16 cm): SLIMF="phal=0.94,thumb=0.95,palm=0.95,fore=1,up=1".
# Camera takes (the rifle package animates a camera too) are dropped: re-exported onto the armature they would come
# back as "Rig|Camera.001|...", which the importer's "not Camera..." filter no longer recognises.
#
# Usage: [SLIMF=...] blender -b --factory-startup -P Tools/Blender/fp_slim.py -- <in.fbx> <out.fbx>
import bpy, sys, os
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
src, dst = a[0], a[1]
F = dict(phal=0.74, thumb=0.80, palm=0.86, fore=0.88, up=0.92)
for kv in filter(None, os.environ.get("SLIMF", "").split(",")):
    k, v = kv.split("=")
    F[k.strip()] = float(v)
print("SLIM factors", F)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
for act in list(bpy.data.actions):
    if "Camera" in act.name:
        print("DROP camera take", act.name)
        bpy.data.actions.remove(act)
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
arms = [o for o in bpy.data.objects if o.type == 'MESH' and any(m and (m.name.lower().startswith("arms") or m.name == "Mat") for m in o.data.materials)]
rb = rig.data.bones


def factor(n):
    if not (n.startswith("Bone_") or n.startswith("Hand_") or n.startswith("Forearm_") or n.startswith("BoneTwist_") or n.startswith("UpArm_")):
        return 1.0
    if n.startswith("Bone_"):
        i = int(n.split(".")[-1][:3])
        if i >= 20:
            return F["thumb"]                                   # the thumb
        if i in (4, 8, 12, 16):
            return F["palm"]                                    # metacarpals (the palm)
        return F["phal"]                                        # phalanges
    if n.startswith("Hand_"):
        return F["palm"]
    if n.startswith("UpArm_"):
        return F["up"]
    return F["fore"]                                            # the forearm and its twist bones


for arm in arms:
    me = arm.data
    vg = {g.index: g.name for g in arm.vertex_groups}
    # mesh space <- armature space (rest)
    M = arm.matrix_world.inverted() @ rig.matrix_world
    # each bone's rest axis in mesh space, and its section centre offset (the mean perpendicular offset of the vertices
    # mostly weighted to it: the bones sit off the skin's centre line)
    axes = {}
    for b in rb:
        h, t = M @ b.head_local, M @ b.tail_local
        if (t - h).length > 1e-6:
            axes[b.name] = (h, (t - h).normalized(), (t - h).length)
    offs = {}
    for v in me.vertices:
        if not v.groups:
            continue
        g = max(v.groups, key=lambda x: x.weight)
        n = vg.get(g.group, "")
        if n not in axes:
            continue
        h, ax, L = axes[n]
        s = max(0.0, min(L, (v.co - h).dot(ax)))
        offs.setdefault(n, []).append(v.co - (h + ax * s))
    centre = {n: sum(o, Vector()) / len(o) for n, o in offs.items()}
    moved = 0
    new = []
    for v in me.vertices:
        tot, acc = 0.0, Vector()
        for g in v.groups:
            n = vg.get(g.group, "")
            if n not in axes or g.weight <= 0.0:
                continue
            h, ax, L = axes[n]
            s = max(0.0, min(L, (v.co - h).dot(ax)))
            c = h + ax * s + centre.get(n, Vector())
            f = factor(n)
            acc += (c + (v.co - c) * f) * g.weight
            tot += g.weight
        new.append(acc / tot if tot > 1e-6 else v.co.copy())
    for v, p in zip(me.vertices, new):
        if (v.co - p).length > 1e-7:
            moved += 1
        v.co = p
    me.update()
    print(f"SLIM {arm.name}: {moved} of {len(me.vertices)} vertices moved")

# each round trip adds the object's name to the take names ("Armature|Armature|..."), and past the importer's limit it
# shortens them with a hash ("Armature|...|F_567995e"): the actions go out under their clip names alone
for act in bpy.data.actions:
    act.name = act.name.split("|")[-1]
bpy.ops.object.select_all(action='DESELECT')
for o in bpy.data.objects:
    o.select_set(o.type in ('ARMATURE', 'MESH'))
idle = next((x for x in bpy.data.actions), None)
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                         path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
print("EXPORTED", dst)
