# Packs PBR maps the way URP's Lit shader reads them (ART001/WPN003 viewmodels):
#   metal  <metallic> <roughness> <out>   -> RGBA: R metallic, A smoothness (1 - roughness)      (_MetallicGlossMap)
#   spec   <specular> <glossiness> <out>  -> RGBA: RGB specular colour, A glossiness            (_SpecGlossMap)
#   dxnormal <normal> <out>               -> the same normal map with green flipped (DirectX -> OpenGL, Unity's)
# Usage: blender --background --factory-startup --python pbr_pack.py -- <mode> <inputs...> <out.png>
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
mode, args = argv[0], argv[1:]


def load(path):
    img = bpy.data.images.load(os.path.abspath(path))
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(h, w, 4), (w, h)


def save(a, size, out):
    w, h = size
    img = bpy.data.images.new(os.path.basename(out), w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color'
    img.pixels.foreach_set(np.ascontiguousarray(a).ravel())
    img.filepath_raw = os.path.abspath(out)
    img.file_format = 'PNG'
    img.save()
    print("wrote", out, size)


def resize_to(a, size):
    """Nearest-neighbour resize to another map's size (sets come with mixed 2K/4K maps)."""
    h, w = a.shape[:2]
    W, H = size
    if (w, h) == (W, H):
        return a
    ys = (np.arange(H) * h // H).clip(0, h - 1)
    xs = (np.arange(W) * w // W).clip(0, w - 1)
    return a[ys][:, xs]


if mode == "metal":
    # "none" for the metallic map: a non-metal (the arms: cloth, leather, skin)
    r, rs = load(args[1])
    if args[0] == "none":
        m, size = np.zeros_like(r), rs
    else:
        m, size = load(args[0])
    r = resize_to(r, size)
    out = np.zeros_like(m)
    out[..., 0] = m[..., 0]; out[..., 1] = m[..., 0]; out[..., 2] = m[..., 0]
    out[..., 3] = 1.0 - r[..., 0]
    save(out, size, args[2])
elif mode == "spec":
    s, size = load(args[0]); g, gs = load(args[1])
    g = resize_to(g, size)
    out = s.copy()
    out[..., 3] = g[..., 0]
    save(out, size, args[2])
elif mode == "gltf":
    # glTF metallicRoughness: G roughness, B metallic
    orm, size = load(args[0])
    out = np.zeros_like(orm)
    out[..., 0] = orm[..., 2]; out[..., 1] = orm[..., 2]; out[..., 2] = orm[..., 2]
    out[..., 3] = 1.0 - orm[..., 1]
    save(out, size, args[1])
elif mode == "dxnormal":
    n, size = load(args[0])
    n[..., 1] = 1.0 - n[..., 1]
    save(n, size, args[1])
else:
    raise SystemExit("unknown mode " + mode)
