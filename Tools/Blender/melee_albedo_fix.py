# Lifts a downloaded model's colour map into the art bible's range before it is packed (rework 2, melee stream; the
# lead's review: "the blade renders as a solid black silhouette"). Poly Haven's machete and crowbar store their bare
# steel at sRGB luma 64-76: as a metal that colour IS the reflectance (about 6%), so the blade reflects almost nothing
# and reads black in the street's light. Real worn steel reflects 50-60% (sRGB about 190-200). The bat's wood sits at
# luma 37 (below the bible's floor of 40 for dielectrics).
#
# Per texel, by the ARM map's metal channel (B): metal texels are scaled (in linear light, hue kept) so their median
# luma reaches metalLuma; the others so their median reaches otherLuma (only ever lifted, never darkened); every
# dielectric texel is then kept inside sRGB 40-235. Texels of the empty atlas padding (luma under 3) are left alone.
# Usage: blender -b --factory-startup -P melee_albedo_fix.py -- <diff in> <arm in> <diff out> <metalLuma> <otherLuma>
import bpy, sys
import numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
din, ain, dout, metal_t, other_t = a[0], a[1], a[2], float(a[3]), float(a[4])


def load(p):
    im = bpy.data.images.load(p)
    im.colorspace_settings.name = "Non-Color"           # raw stored values
    w, h = im.size
    return im, np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)


def to_lin(s):
    return np.where(s <= 0.04045, s / 12.92, ((s + 0.055) / 1.055) ** 2.4)


def to_srgb(l):
    l = np.clip(l, 0.0, 1.0)
    return np.where(l <= 0.0031308, l * 12.92, 1.055 * np.power(l, 1.0 / 2.4) - 0.055)


dim, d = load(din)
_, arm = load(ain)
if arm.shape != d.shape:
    raise SystemExit(f"ARM map {arm.shape} and colour map {d.shape} differ in size")
srgb = d[..., :3]
luma = srgb.mean(axis=2) * 255.0
used = luma >= 3.0
metal = arm[..., 2]
lin = to_lin(srgb)


def gain(mask, target):
    sel = luma[mask & used]
    if sel.size == 0:
        return 1.0
    med = np.median(sel)
    if med >= target:
        return 1.0
    # the scale in linear light that takes the median's sRGB luma to the target
    return float(to_lin(np.array(target / 255.0)) / max(1e-6, to_lin(np.array(med / 255.0))))


gm = gain(metal > 0.5, metal_t) if metal_t > 0 else 1.0
go = gain(metal <= 0.5, other_t) if other_t > 0 else 1.0
w = np.clip((metal - 0.3) / 0.4, 0.0, 1.0)[..., None]   # a soft edge between painted and bare metal
scale = w * gm + (1.0 - w) * go
out = to_srgb(lin * scale)
# the bible's range for dielectrics: sRGB 40-235 (metals may be brighter)
lo, hi = 40.0 / 255.0, 235.0 / 255.0
diel = (1.0 - w)
outl = out.mean(axis=2, keepdims=True)
fix = np.where(outl < lo, lo / np.maximum(outl, 1e-4), np.where(outl > hi, hi / outl, 1.0))
out = out * (1.0 + (fix - 1.0) * diel)
out = np.where(used[..., None], np.clip(out, 0.0, 1.0), srgb)
res = d.copy()
res[..., :3] = out
dim.pixels[:] = res.ravel().tolist()
dim.filepath_raw = dout
dim.file_format = "PNG" if dout.lower().endswith(".png") else "JPEG"
dim.save()
nl = out.mean(axis=2) * 255.0
print(f"ALBEDO {din.split('/')[-1]}: metal gain x{gm:.2f}, other x{go:.2f}; metal median luma {np.median(luma[(metal > 0.5) & used]) if ((metal > 0.5) & used).any() else 0:.0f} -> "
      f"{np.median(nl[(metal > 0.5) & used]) if ((metal > 0.5) & used).any() else 0:.0f}, other {np.median(luma[(metal <= 0.5) & used]):.0f} -> {np.median(nl[(metal <= 0.5) & used]):.0f}; wrote {dout}")
