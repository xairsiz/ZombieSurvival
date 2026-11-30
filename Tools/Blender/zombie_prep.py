# Dead Valley zombie preparation (ZOM003): takes a Mixamo character (T-pose, skinned, FBX for Unity) and writes a
# game-ready FBX with three detail levels on the same skeleton:
#   <Name>            armature (mixamorig bones kept, so Unity's Humanoid mapping and every Mixamo clip work)
#     Body_LOD0/1/2   skinned meshes, decimated to about 9k / 3k / 1k triangles (collapse decimation keeps weights)
# Textures stay embedded. Height is reported, not changed (Unity scales each type).
# Bones are renamed to the plain "mixamorig:" prefix (Romero ships with "mixamorig5:"), so every character has the
# same bone names as the animation files.
# Optional texture swaps (zombie_retexture.py output): base=<png> replaces the base colour, normal=<png> the normal map.
# Usage: blender --background --factory-startup --python zombie_prep.py -- <out_dir> <in.fbx> <Name> [base=..] [normal=..]
import bpy, sys, os, re

argv = sys.argv[sys.argv.index("--") + 1:]
swaps = dict(a.split("=", 1) for a in argv if "=" in a)
argv = [a for a in argv if "=" not in a]
out_dir, src, name = argv[0], argv[1], argv[2]
targets = [int(v) for v in argv[3:6]] if len(argv) >= 6 else [9000, 3000, 1000]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src, use_image_search=True)
arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
if not arm or not meshes:
    raise SystemExit(f"{src}: no armature or no mesh")

renamed = 0
for b in arm.data.bones:
    plain = re.sub(r"^mixamorig\d+:", "mixamorig:", b.name)
    if plain != b.name:
        b.name = plain                     # the RNA rename also renames the meshes' vertex groups
        renamed += 1
if renamed:
    print(f"renamed {renamed} bones to the mixamorig: prefix")
    for o in meshes:
        bad = [g.name for g in o.vertex_groups if re.match(r"^mixamorig\d+:", g.name)]
        if bad:
            raise SystemExit(f"vertex groups not renamed: {bad[:3]}")

socket_for = {"base": "Base Color", "normal": "Color"}
for key, path in swaps.items():
    img = bpy.data.images.load(os.path.abspath(path))
    hit = 0
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        for n in m.node_tree.nodes:
            if n.type == 'TEX_IMAGE' and n.image and any(l.to_socket.name == socket_for[key] for l in n.outputs[0].links):
                if key == "normal":
                    img.colorspace_settings.name = n.image.colorspace_settings.name
                n.image = img
                hit += 1
    print(f"texture {key} -> {os.path.basename(path)} on {hit} node(s)")
    if not hit:
        raise SystemExit(f"no {key} texture to replace")


def tri_count(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)


src_tris = tri_count(meshes)
arm.name = name
# join the character's meshes into one (one skinned renderer per zombie: research P6)
bpy.ops.object.select_all(action='DESELECT')
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
base = bpy.context.view_layer.objects.active
base.name = "Body_LOD0"
base.data.name = "Body_LOD0"

# Unity builds a humanoid avatar only from bones that move some vertex (they are the skin clusters in the FBX).
# The prisoner has lost his right forearm: nothing follows RightForeArm or RightHand, so his avatar had no right
# lower arm and was invalid (2026-11-29). A bone like that gets a 2% hold on the vertex nearest to it.
REQUIRED = ["Hips", "Spine", "Spine1", "Spine2", "Neck", "Head",
            "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand",
            "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"]
group_names = {g.index: g.name for g in base.vertex_groups}
used = {group_names[g.group] for v in base.data.vertices for g in v.groups if g.weight > 0}
mw = base.matrix_world
verts = [mw @ v.co for v in base.data.vertices]
for short in REQUIRED:
    bn = "mixamorig:" + short
    if bn not in arm.data.bones or bn in used:
        continue
    head = arm.matrix_world @ arm.data.bones[bn].head_local
    vi = min(range(len(verts)), key=lambda i: (verts[i] - head).length)
    vg = base.vertex_groups.get(bn) or base.vertex_groups.new(name=bn)
    vg.add([vi], 0.02, 'REPLACE')
    print(f"SKINNED {name}: {bn} moved no vertex; gave it 2% of vertex {vi} ({(verts[vi] - head).length:.2f} m away)")

lods = [base]
for i in (1, 2):
    dup = base.copy()
    dup.data = base.data.copy()
    dup.name = f"Body_LOD{i}"
    dup.data.name = f"Body_LOD{i}"
    bpy.context.scene.collection.objects.link(dup)
    lods.append(dup)

for i, o in enumerate(lods):
    have = tri_count([o])
    want = targets[i]
    if have > want:
        mod = o.modifiers.new("decimate", 'DECIMATE')
        mod.decimate_type = 'COLLAPSE'
        mod.ratio = max(0.01, want / have)
        mod.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o
        # the armature modifier must stay after the decimation: move the decimate to the top
        while o.modifiers.find("decimate") > 0:
            bpy.ops.object.modifier_move_up(modifier="decimate")
        bpy.ops.object.modifier_apply(modifier="decimate")

bpy.context.view_layer.update()
mw = base.matrix_world
zs = [(mw @ v.co).z for v in base.data.vertices]
h = max(zs) - min(zs)                            # world height, armature scale and rotation included
print(f"ZOMBIE {name}: source {src_tris} tris -> LOD0 {tri_count([lods[0]])}, LOD1 {tri_count([lods[1]])}, LOD2 {tri_count([lods[2]])}; height {h:.2f} m; bones {len(arm.data.bones)}")

os.makedirs(out_dir, exist_ok=True)
path = os.path.join(out_dir, f"Zombie_{name}.fbx")
bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True)
for o in lods:
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False,
                         mesh_smooth_type='FACE', use_armature_deform_only=True, primary_bone_axis='Y', secondary_bone_axis='X')
print("exported", path)

# The textures, saved as files next to the FBX with a list of which belongs to which material slot. Unity's FBX
# materials did not pick up textures extracted from the file (every zombie came out white, 2026-11-29), and the
# embedded names ("file5", "Diffuse_tga") did not match the extracted files, so the importer binds them from here.
import json

tex_dir = os.path.abspath(os.path.join(out_dir, "Textures", name))     # absolute: relative image saves go nowhere
os.makedirs(tex_dir, exist_ok=True)
saved = {}


def save_image(img):
    if img.name in saved:
        return saved[img.name]
    fname = f"{name}_{re.sub(r'[^A-Za-z0-9]+', '_', os.path.splitext(img.name)[0]).strip('_')}.png"
    src_file = bpy.path.abspath(img.filepath) if img.filepath else ""
    if not img.packed_file and src_file.lower().endswith(".png") and os.path.exists(src_file):
        import shutil
        shutil.copyfile(src_file, os.path.join(tex_dir, fname))     # a swapped-in file (the soldier): copy as is
    else:
        img.filepath_raw = os.path.join(tex_dir, fname)
        img.file_format = 'PNG'
        img.save()
    saved[img.name] = fname
    return fname


slots = []
for i, slot in enumerate(base.material_slots):
    m = slot.material
    entry = {"slot": i, "material": m.name if m else "", "base": "", "normal": "", "alpha": False}
    if m and m.use_nodes:
        for n in m.node_tree.nodes:
            if n.type != 'TEX_IMAGE' or not n.image:
                continue
            for link in n.outputs["Color"].links:
                if link.to_socket.name == "Base Color":
                    entry["base"] = save_image(n.image)
                elif link.to_node.type == 'NORMAL_MAP':
                    entry["normal"] = save_image(n.image)
            if any(l.to_socket.name == "Alpha" for l in n.outputs["Alpha"].links):
                entry["alpha"] = True
    slots.append(entry)
with open(os.path.join(out_dir, f"Zombie_{name}.textures.json"), "w") as fh:
    json.dump({"character": name, "slots": slots}, fh, indent=1)
print("TEXTURES", name, [(s["slot"], s["material"], s["base"], s["normal"], s["alpha"]) for s in slots])
