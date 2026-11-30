"""
Contact sheet of the generated trees (lesson: "render a contact sheet before importing anything generated, with a
person-sized box for scale"). Cycles, photo bark and the leaf atlas, a 1.8 m box beside every model.

    blender -b --factory-startup -P tree_sheet.py -- <trees_dir> <art_dir> <out.png> <names comma-separated> [lod]
"""
import bpy, sys, os, math

argv = sys.argv[sys.argv.index("--") + 1:]
TREES, ART, OUT, NAMES = argv[0], argv[1], argv[2], argv[3].split(",")
LOD = argv[4] if len(argv) > 4 else "0"

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 1800, 900
scene.view_settings.view_transform = 'AgX'

BARK = {"Oak": "jolcham_oak_bark_01", "Sycamore": "bark_platanus", "Ash": "bark_willow_02", "Pine": "pine_bark",
        "Spruce": "knotted_pine_bark"}


def img(path, non_color=False):
    i = bpy.data.images.load(path, check_existing=True)
    if non_color:
        i.colorspace_settings.name = 'Non-Color'
    return i


def material(name, base, nrm, alpha=False, scale=(1, 1)):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img(base)
    uvn = nt.nodes.new("ShaderNodeUVMap"); uvn.uv_map = "UVMap"
    nt.links.new(uvn.outputs["UV"], tex.inputs["Vector"])
    vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(vc.outputs["Color"], sep.inputs["Color"])
    mul = nt.nodes.new("ShaderNodeMix"); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs["Factor"].default_value = 1.0
    nt.links.new(tex.outputs["Color"], mul.inputs[6])
    nt.links.new(sep.outputs["Red"], mul.inputs[7])
    nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    nm = nt.nodes.new("ShaderNodeTexImage"); nm.image = img(nrm, True)
    nt.links.new(uvn.outputs["UV"], nm.inputs["Vector"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(nm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Roughness"].default_value = 0.6 if alpha else 0.85
    if alpha:
        nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
        bsdf.inputs["Subsurface Weight"].default_value = 0.0
        if "Transmission Weight" in bsdf.inputs:
            bsdf.inputs["Transmission Weight"].default_value = 0.0
    return m


leaves = material("Leaves", os.path.join(ART, "Foliage", "DV_LeafAtlas_Albedo.png"), os.path.join(ART, "Foliage", "DV_LeafAtlas_Normal.png"), True)
barks = {}
for sp, set_ in BARK.items():
    barks[sp] = material("Bark_" + sp, os.path.join(ART, set_, f"{set_}_diff_2k.jpg"), os.path.join(ART, set_, f"{set_}_nor_gl_2k.jpg"))
barks["Birch"] = material("Bark_Birch", os.path.join(ART, "Foliage", "DV_Bark_Birch_diff.png"), os.path.join(ART, "Foliage", "DV_Bark_Birch_nor_gl.png"))
generic = material("Bark_Generic", os.path.join(ART, "bark_brown_02", "bark_brown_02_diff_2k.jpg"), os.path.join(ART, "bark_brown_02", "bark_brown_02_nor_gl_2k.jpg"))

x = 0.0
maxh = 2.0
for entry in NAMES:
    name, lod = (entry.split("@") + [LOD])[:2]
    before = set(bpy.data.objects)
    path = os.path.join(TREES, name + ".fbx")
    try:
        bpy.ops.wm.fbx_import(filepath=path)
    except Exception:
        bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    sp = next((k for k in BARK.keys() | {"Birch"} if k in name), None)
    width = 1.0
    for o in new:
        if o.type != 'MESH':
            continue
        if ("_LOD" + lod) not in o.name:
            o.hide_render = True
            continue
        print("MESH", o.name, [u.name for u in o.data.uv_layers], {i: sum(1 for p in o.data.polygons if p.material_index == i) for i in range(3)}, [m.name if m else None for m in o.data.materials])
        bark = barks.get(sp, generic)
        for i, m in enumerate((bark, leaves)):
            if i < len(o.material_slots):
                o.material_slots[i].link = 'DATA'
                o.material_slots[i].material = m
        print("SLOTS", [(sl.link, sl.material.name if sl.material else None) for sl in o.material_slots], {i: sum(1 for p in o.data.polygons if p.material_index == i) for i in range(3)})
        dims = o.dimensions
        width = max(width, dims.x, dims.y)
        maxh = max(maxh, dims.z)
    for o in new:
        if o.parent is None:
            o.location.x += x + width / 2
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x + width + 0.6, 0, 0.9))
    box = bpy.context.object
    box.scale = (0.5, 0.3, 1.8)
    x += width + 2.0

# ground, sun, sky
bpy.ops.mesh.primitive_plane_add(size=400, location=(x / 2, 0, 0))
g = bpy.context.object
gm = bpy.data.materials.new("Ground"); gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.12, 0.13, 0.10, 1)
g.data.materials.append(gm)
bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), 0, math.radians(30)))
bpy.context.object.data.energy = 3.0
world = bpy.data.worlds.new("W"); scene.world = world; world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.6, 0.68, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8

cam_data = bpy.data.cameras.new("Cam")
cam = bpy.data.objects.new("Cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
cam_data.type = 'ORTHO'
cam_data.ortho_scale = max(x, maxh * 2.1) * 1.02
cam.location = (x / 2, -80, maxh * 0.5 + 0.5)
cam.rotation_euler = (math.radians(88), 0, 0)
scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print("SHEET ->", OUT)
