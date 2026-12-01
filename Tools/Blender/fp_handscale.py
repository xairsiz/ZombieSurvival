# GUN12 at real size (rework 3b, WPN010; the lead's review of the aimed revolver: "the knuckle span is the mass").
# The packages' gloved hands are about half as long again as a man's (Tools/Blender/vm_measure.py on the pistol rig: wrist
# to middle knuckle 15.3 cm against about 10, knuckle span 8.8-9.4 cm against about 7.5 in a glove), so from behind two
# of them under a handgun read as one big glove whatever the gun's distance. This scales both hands, the hand bone and
# every bone under it (fingers and thumb) and the vertices skinned to them, in the REST pose: no keys are added; the
# clips keep their rotations, and the baked export writes the shorter bones' translations frame by frame.
#
# Two pivots:
#   rest  about the wrist (the hand bone's head stays where it is). For rigs whose fingers are solved on the rest hand
#         afterwards (the lead's melee and fists pipeline).
#   palm  about the palm's middle (halfway from the wrist to the knuckle line): for clips baked holding a gun, the palm
#         stays on the grip (the hand bone's head moves out along the hand; the wrist bend in the hold clips is about 9
#         degrees, so the palm moves 2 mm or less there) and fp_grip.py then re-curls the shorter fingers onto the gun.
# The weights blend the scale at the wrist (a vertex half on the forearm moves half), so the glove's cuff narrows into
# the sleeve's without a step. Forearm, sleeve, upper arm, the gun and every other bone are untouched. Camera takes are
# dropped (see fp_slim.py).
#
# Usage: blender -b --factory-startup -P Tools/Blender/fp_handscale.py -- <in.fbx> <out.fbx> <scale, e.g. 0.8> [rest|palm]
import bpy, sys
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
src, dst, S = a[0], a[1], float(a[2])
# the pivot for both hands, and optionally one side's own: "palm,R=rest" (the rifle's firing hand sits behind the eye,
# never on screen; moved out with the palm pivot its sleeve ended 2.4 cm short of the glove aimed)
spec = (a[3] if len(a) > 3 else "rest").split(",")
mode = spec[0]
side_mode = {kv.split("=")[0]: kv.split("=")[1] for kv in spec[1:]}
assert mode in ("rest", "palm") and all(m in ("rest", "palm") for m in side_mode.values()), spec
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
for act in list(bpy.data.actions):
    if "Camera" in act.name:
        bpy.data.actions.remove(act)
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
arms = [o for o in bpy.data.objects if o.type == 'MESH' and any(m and (m.name.lower().startswith("arms") or m.name == "Mat") for m in o.data.materials)]
rb = rig.data.bones


def subtree(b):
    yield b
    for c in b.children:
        yield from subtree(c)


sides = {}
for side in ("R", "L"):
    hb = rb.get(f"Hand_{side}")
    if not hb:
        print(f"HANDSCALE no Hand_{side}: skipped")
        continue
    names = [b.name for b in subtree(hb)]
    wrist = hb.head_local.copy()
    # the knuckle line: the heads of the bones two below the hand (the proximal phalanges, and the thumb's second bone)
    kn = [b.head_local for b in subtree(hb) if b.parent and b.parent.parent == hb]
    knuckles = sum(kn, Vector()) / len(kn) if kn else hb.tail_local
    m = side_mode.get(side, mode)
    pivot = wrist if m == "rest" else wrist + (knuckles - wrist) * 0.5
    sides[side] = (set(names), pivot, m)
    print(f"HANDSCALE {side}: {len(names)} bones, wrist to knuckle line {(knuckles - wrist).length * 100:.1f} cm, pivot {m}")

# the bones, in the rest pose (armature space)
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for side, (names, P, m) in sides.items():
    # every new end from the original ones first: a connected child's head is its parent's tail, so setting them one
    # bone at a time scaled the finger joints twice (the first run: wrist to knuckle 10.9 cm instead of 12.2)
    ends = {n: (rig.data.edit_bones[n].head.copy(), rig.data.edit_bones[n].tail.copy()) for n in names}
    for n in names:
        if n.startswith("Hand_") and m == "palm":
            rig.data.edit_bones[n].use_connect = False          # its head moves off the forearm's end
    for n in names:
        eb = rig.data.edit_bones[n]
        h, t = ends[n]
        eb.head = P + (h - P) * S
        eb.tail = P + (t - P) * S
bpy.ops.object.mode_set(mode='OBJECT')

# the skin, blended by each vertex's weight on the scaled bones
for arm in arms:
    me = arm.data
    vg = {g.index: g.name for g in arm.vertex_groups}
    M = arm.matrix_world.inverted() @ rig.matrix_world
    moved = 0
    for v in me.vertices:
        tot = sum(g.weight for g in v.groups if g.weight > 0)
        if tot <= 1e-6:
            continue
        for side, (names, P, _m) in sides.items():
            w = sum(g.weight for g in v.groups if vg.get(g.group, "") in names) / tot
            if w <= 0:
                continue
            Pm = M @ P
            v.co = v.co.lerp(Pm + (v.co - Pm) * S, w)
            moved += 1
    me.update()
    print(f"HANDSCALE {arm.name}: {moved} of {len(me.vertices)} vertices moved")

# each round trip adds the object's name to the take names ("Armature|Armature|..."), and past the importer's limit it
# shortens them with a hash ("Armature|...|F_567995e"): the actions go out under their clip names alone
for act in bpy.data.actions:
    act.name = act.name.split("|")[-1]
bpy.ops.object.select_all(action='DESELECT')
for o in bpy.data.objects:
    o.select_set(o.type in ('ARMATURE', 'MESH'))
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                         path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
print("EXPORTED", dst)
