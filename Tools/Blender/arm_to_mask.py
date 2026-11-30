# Poly Haven ARM maps (R ambient occlusion, G roughness, B metallic) to URP Lit mask maps
# (R metallic, G occlusion, B 0, A smoothness), one <set>_mask.png beside each set's other maps.
# Usage: blender -b --factory-startup -P arm_to_mask.py -- <textures_dir> <set> [<set> ...]
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
root, sets = argv[0], argv[1:]
for s in sets:
    d = os.path.join(root, s)
    arm = [f for f in os.listdir(d) if "_arm_" in f][0]
    img = bpy.data.images.load(os.path.join(d, arm))
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)
    m = np.zeros_like(a)
    m[..., 0] = a[..., 2]
    m[..., 1] = a[..., 0]
    m[..., 3] = 1.0 - a[..., 1]
    out = bpy.data.images.new(s + "_mask", w, h, alpha=True, float_buffer=False)
    out.colorspace_settings.name = 'Non-Color'
    out.pixels.foreach_set(np.ascontiguousarray(m).ravel())
    out.filepath_raw = os.path.join(d, s + "_mask.png")
    out.file_format = 'PNG'
    out.save()
    print("mask", s, w, h)
