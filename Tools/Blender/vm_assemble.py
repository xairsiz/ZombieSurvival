# Puts another handgun into an animated FPS pistol rig (ART001/WPN003): the revolver and the Desert Eagle are held
# by Cransh's pistol arms and use its clips.
#   1. the pistol rig (original FBX) is imported and its own gun meshes are removed
#   2. the new gun (GLB) is turned using its own named parts: barrel -> forward (-Y, the rig's forward), grip -> down
#   3. it is moved so its rear-top (hammer or slide back) sits where the old slide's rear-top was: the grip then falls
#      into the hand, as both are pistols held the same way
#   4. its parts are parented to the gun's body bone (PBody), so every pistol clip carries it
#   5. the result is exported as FBX with all the rig's actions; the gun's textures are saved as files
# Usage: blender --background --factory-startup --python vm_assemble.py -- <pistol.fbx> <gun.glb> <out.fbx> <tex dir>
#        <barrel part> <grip part> <top part> [scale]
import bpy, sys, os, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
# drop=a,b: parts to leave out (the Desert Eagle model shows a loose cartridge beside the gun)
drop = [k for a in argv if a.startswith("drop=") for k in a[5:].split(",") if k]
# rounds=<cylinder part>: load a revolver's chambers with cartridges (vm_rounds.py; rework 2: the Colt Python's chambers
# were empty bores the street showed through, eighth playtest)
rounds_key = next((a[7:] for a in argv if a.startswith("rounds=")), None)
argv = [a for a in argv if not a.startswith("drop=") and not a.startswith("rounds=")]
pistol, gun, out, texdir, barrel_key, grip_key, top_key = argv[:7]
scale = float(argv[7]) if len(argv) > 7 else 1.0
texdir = os.path.abspath(texdir); out = os.path.abspath(out)
os.makedirs(texdir, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=pistol)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
arm.data.pose_position = 'REST'
bpy.context.view_layer.update()
deps = bpy.context.evaluated_depsgraph_get()


def world_verts(objs):
    pts = []
    for o in objs:
        ev = o.evaluated_get(deps)
        me = ev.to_mesh()
        pts += [o.matrix_world @ v.co for v in me.vertices]
        ev.to_mesh_clear()
    return pts


old_gun = [o for o in bpy.data.objects if o.type == 'MESH' and not any(m and m.name.startswith("arms") for m in o.data.materials)]
slide = max(old_gun, key=lambda o: max((o.matrix_world @ Vector(c)).z for c in o.bound_box))   # the highest part: the slide
sp = world_verts([slide])
anchor_old = Vector((sum(p.x for p in sp) / len(sp), max(p.y for p in sp), max(p.z for p in sp)))   # rear (+Y) top
gp = world_verts(old_gun)
old_len = max(p.y for p in gp) - min(p.y for p in gp)
print(f"OLD gun parts {[o.name for o in old_gun]}, length {old_len:.3f} m, rear-top {tuple(round(v, 3) for v in anchor_old)}")
for o in old_gun:
    bpy.data.objects.remove(o, do_unlink=True)

before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=gun)
new = [o for o in bpy.data.objects if o not in before]
for o in [o for o in new if o.type == 'MESH' and any(o.name.startswith(k) for k in drop)]:
    print(f"DROP {o.name}")
    new.remove(o)
    bpy.data.objects.remove(o, do_unlink=True)
parts = [o for o in new if o.type == 'MESH']
roots = [o for o in new if o.parent is None]
bpy.context.view_layer.update()


def centroid(objs):
    p = world_verts(objs)
    return sum(p, Vector()) / len(p)


def pick(key):
    sel = [o for o in parts if key.lower() in o.name.lower()]
    if not sel:
        raise SystemExit(f"no part named like '{key}' in {[o.name for o in parts]}")
    return sel


AXES = [Vector(v) for v in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]


def snap(v, exclude=None):
    """The model's own axis nearest to v. Guns are modelled along their axes; the part centroids only say which
    way round. Centroid directions alone are off: the barrel sits above the grip-heavy centre, so 'centre to barrel'
    tilted the Desert Eagle 18 degrees and the revolver 8 degrees nose-down in the hand (2026-11-29)."""
    cands = [a for a in AXES if exclude is None or abs(a.dot(exclude)) < 0.5]
    return max(cands, key=lambda a: a.dot(v))


c_all = centroid(parts)
fwd_raw = (centroid(pick(barrel_key)) - c_all).normalized()
fwd = snap(fwd_raw)
up_raw = (centroid(pick(top_key)) - centroid(pick(grip_key)))
up = snap(up_raw, exclude=fwd)
print(f"AXES centre-to-barrel {tuple(round(x, 3) for x in fwd_raw)} -> {tuple(fwd)} ({math.degrees(fwd_raw.angle(fwd)):.1f} deg); up -> {tuple(up)}")

# The model's own roll about the barrel. A gun is its own mirror image about its upright plane, so the roll that maps
# it best onto its mirror image is its up. Snapping alone took the model's axes on trust: the Colt Python is exported
# with every part turned 19.3 degrees about its barrel and was held 18 degrees tilted while the hip and aim checks,
# which read the rig's bone, said upright (sixth playtest, 2026-11-29). The plane runs through the barrel's centre.
from mathutils.kdtree import KDTree
allp = world_verts(parts)
kd = KDTree(len(allp))
for i, q in enumerate(allp):
    kd.insert(q, i)
kd.balance()
sample = allp[::max(1, len(allp) // 6000)]
bc = centroid(pick(barrel_key))
side0 = fwd.cross(up)


def mirror_gap(t):
    n = side0 * math.cos(t) + up * math.sin(t)
    return sum(kd.find(q - 2.0 * (q - bc).dot(n) * n)[2] for q in sample) / len(sample)


coarse = min((mirror_gap(math.radians(a)), a) for a in range(-45, 46))
fine = min((mirror_gap(math.radians(coarse[1] + a / 10.0)), coarse[1] + a / 10.0) for a in range(-10, 11))
roll = fine[1]
print(f"ROLL the gun's mirror plane is {roll:.1f} deg from its snapped axes (mirror gap {fine[0] * 1000:.2f} mm, "
      f"{mirror_gap(0.0) * 1000:.2f} mm unrolled)")
if abs(roll) > 1.0:
    n = side0 * math.cos(math.radians(roll)) + up * math.sin(math.radians(roll))
    up = n.cross(fwd).normalized()
    print(f"ROLL corrected: up -> {tuple(round(x, 4) for x in up)}")
right = fwd.cross(up)
# rotation taking the gun's (fwd, up) to the rig's (-Y, +Z)
src = Matrix((right, fwd, up)).transposed()          # columns: right, fwd, up (gun space -> world)
dst = Matrix((Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))).transposed()
rot = (dst @ src.inverted()).to_4x4()
holder = bpy.data.objects.new("GunHolder", None)
bpy.context.scene.collection.objects.link(holder)
for r in roots:
    r.parent = holder
holder.matrix_world = rot @ Matrix.Scale(scale, 4)
bpy.context.view_layer.update()
np_ = world_verts(parts)
L = max(p.y for p in np_) - min(p.y for p in np_)
rear = max(p.y for p in np_)
# the top at the back, taken from the top part (slide, top strap), not the whole gun: a cocked hammer stands above
# the slide and sank the gun a centimetre into the hand
tp = world_verts(pick(top_key))
behind = [p for p in tp if p.y > rear - L * 0.35] or [p for p in np_ if p.y > rear - L * 0.35]
anchor_new = Vector((sum(p.x for p in np_) / len(np_), rear, max(p.z for p in behind)))
holder.matrix_world = Matrix.Translation(anchor_old - anchor_new) @ holder.matrix_world
bpy.context.view_layer.update()
print(f"NEW gun {len(parts)} parts, length {L:.3f} m (old {old_len:.3f}), moved {tuple(round(v, 3) for v in (anchor_old - anchor_new))}")

if rounds_key:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import vm_rounds
    cyl = [o for o in parts if o.name.startswith(rounds_key)]
    # the rig's forward is -Y: the cylinder's axis points that way, at the barrel
    ro = vm_rounds.add_rounds(cyl, Vector((0.0, -1.0, 0.0)), texdir, os.path.join(os.path.dirname(texdir), "packed"))
    parts.append(ro)
    new.append(ro)

# parent every part to the body bone, keeping where it is
bone = arm.data.bones.get("PBody")
if not bone:
    raise SystemExit("no PBody bone")
for o in parts:
    mw = o.matrix_world.copy()
    o.parent = arm
    o.parent_type = 'BONE'
    o.parent_bone = "PBody"
    o.matrix_world = mw
for o in new:
    if o.type != 'MESH':
        bpy.data.objects.remove(o, do_unlink=True)
bpy.data.objects.remove(holder, do_unlink=True)

# textures of the new gun, as files (Unity binds them by name)
saved = []
for m in {s.material for o in parts for s in o.material_slots if s.material}:
    if m.name == "Cartridge":
        continue                       # vm_rounds.py saved its own atlas and mask
    for n in m.node_tree.nodes if m.use_nodes else []:
        if n.type == 'TEX_IMAGE' and n.image:
            role = "+".join(sorted({l.to_socket.name for l in n.outputs[0].links} | {l.to_node.type for l in n.outputs[0].links}))
            fname = f"{m.name}_{n.image.name}.png".replace(" ", "_")
            n.image.filepath_raw = os.path.join(texdir, fname)
            n.image.file_format = 'PNG'
            n.image.save()
            saved.append((fname, role))
print("TEXTURES", saved)

arm.data.pose_position = 'POSE'
bpy.ops.object.select_all(action='DESELECT')
for o in bpy.data.objects:
    if o.type in ('ARMATURE', 'MESH'):
        o.select_set(True)
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                         path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
print("exported", out, "actions", [a.name for a in bpy.data.actions])
