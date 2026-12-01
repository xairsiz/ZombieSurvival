# Albedo, metal and roughness statistics of textures (the art bible's albedo range is sRGB 40-235 for dielectrics):
# for each "<diff>[:<arm>]" argument, the mean sRGB albedo overall and, with an ARM map (AO, roughness, metal), split
# into metal (B > 0.5) and non-metal texels, with their mean roughness.
# Usage: blender -b --factory-startup -P melee_tex_stats.py -- <diff.png|jpg>[:<arm.jpg>] ...
import bpy, sys
import numpy as np

for arg in sys.argv[sys.argv.index("--") + 1:]:
    parts = arg.split("|")
    dpath = parts[0]
    apath = parts[1] if len(parts) > 1 else None

    def load(p, srgb):
        im = bpy.data.images.load(p)
        im.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        a = np.array(im.pixels[:], dtype=np.float32).reshape(-1, 4)
        return a[::7]

    d = load(dpath, False)                 # raw stored values: sRGB-encoded 0..1 for colour maps
    rgb = d[:, :3] * 255.0
    lum = rgb.mean(axis=1)
    line = f"{dpath.split('/')[-1]}: mean sRGB {rgb.mean(axis=0).round(0)}, luma p10/p50/p90 {np.percentile(lum, [10, 50, 90]).round(0)}, alpha mean {d[:, 3].mean():.2f}"
    if apath:
        a = load(apath, False)
        n = min(len(a), len(d))
        metal = a[:n, 2] > 0.5
        rough = a[:n, 1]
        for name, m in (("metal", metal), ("other", ~metal)):
            if m.sum() > 0:
                line += f"; {name} {m.mean() * 100:.0f}% of texels: luma {lum[:n][m].mean():.0f}, roughness {rough[m].mean():.2f}"
    print("TEX " + line)
