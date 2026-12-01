# Packs a downloaded glTF (a .gltf with its .bin and textures beside it, as Poly Haven ships them) into one .glb with
# the textures embedded, so Unity's glTFast importer can take it as a single file (WeaponImporter's textured melee
# path). Nothing is changed in the model: the importer orients, scales and grips it.
# Usage: blender -b --factory-startup -P melee_gltf2glb.py -- <in.gltf> <out.glb>
import bpy, sys

args = sys.argv[sys.argv.index("--") + 1:]
src, dst = args[0], args[1]
diff_override = args[2] if len(args) > 2 else None      # a colour map lifted by melee_albedo_fix.py
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
if diff_override:
    for img in bpy.data.images:
        if img.name.endswith("_diff") or "_diff" in img.name:
            img.filepath = diff_override
            img.reload()
            print(f"OVERRIDE {img.name} <- {diff_override}")
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for o in meshes:
    dims = o.dimensions
    print(f"MESH {o.name}: {len(o.data.vertices)} verts, {len(o.data.polygons)} faces, size {tuple(round(d, 3) for d in dims)} m, "
          f"materials {[m.name for m in o.data.materials]}")
for img in bpy.data.images:
    print(f"IMAGE {img.name}: {img.size[0]}x{img.size[1]} {img.colorspace_settings.name}")
# tangents written out: without them Unity's glTF importer left the normal-mapped steel and wood near black (the
# lead's "flat black blade"; the wrench, whose GLB carries tangents, read fine)
bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', export_image_format='AUTO', export_apply=True, export_tangents=True)
print(f"EXPORTED {dst}")
