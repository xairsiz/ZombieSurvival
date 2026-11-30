# Blood textures for the hit effects (remaster, weapons stream; the lead's review: "the blood looks like flat, bright red,
# low-poly paper cut-outs"). Made here, procedurally, so they are our own (no licence to track):
#   BloodSplatAtlas.png   1024 x 1024, four splatters (2 x 2): a dark arterial red (#4a0806 at the thick middle to
#                         #7a1210 at the thin edges), a ragged main stain, satellite droplets, streaks flung outwards;
#                         alpha is the stain
#   BloodSplatNormal.png  the same atlas as a tangent-space normal map (OpenGL, +Y up): a raised, glossy-looking rim
#   BloodMist.png         128 x 128 soft, uneven puff for the spray particles (white: the particle colour tints it)
#   BloodDrop.png         64 x 64 soft round drop (the particle renderer stretches it along its speed)
# Usage: blender --background --factory-startup --python Tools/Blender/fx_blood.py -- <output folder>
import bpy, sys, os, math
import numpy as np

out = sys.argv[sys.argv.index("--") + 1]
os.makedirs(out, exist_ok=True)
rng = np.random.default_rng(1130)


def save(name, rgba):
    h, w, _ = rgba.shape
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels = np.clip(rgba[::-1], 0, 1).astype(np.float32).ravel()    # Blender's rows run bottom-up
    img.filepath_raw = os.path.join(out, name + ".png")
    img.file_format = 'PNG'
    img.save()
    print("SAVED", img.filepath_raw)


def noise2(n, scale, octaves=4):
    """Value noise in 0..1 on an n x n grid."""
    acc = np.zeros((n, n))
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        cells = int(scale * 2 ** o) + 1
        g = rng.random((cells + 1, cells + 1))
        y, x = np.mgrid[0:n, 0:n] / n * cells
        x0, y0 = x.astype(int), y.astype(int)
        fx, fy = x - x0, y - y0
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        a = g[y0, x0] * (1 - fx) + g[y0, x0 + 1] * fx
        b = g[y0 + 1, x0] * (1 - fx) + g[y0 + 1, x0 + 1] * fx
        acc += (a * (1 - fy) + b * fy) * amp
        tot += amp
        amp *= 0.5
    return acc / tot


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def splat(n, seed_r):
    """One splatter, n x n: thickness 0..1 (0 = no blood)."""
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1
    r = np.hypot(x, y)
    ang = np.arctan2(y, x)
    nz = noise2(n, 5)
    fine = noise2(n, 22, 3)
    # the main stain: a ragged blob, a little lobed, frayed at the edge (strong harmonics read as a cartoon flower)
    lobes = sum(rng.uniform(0.01, 0.035) * np.cos(k * ang + rng.uniform(0, 6.28)) for k in (2, 3, 5, 7, 11))
    edge = seed_r + lobes + (nz - 0.5) * 0.32 + (fine - 0.5) * 0.08
    thick = smooth(edge + 0.02, edge - 0.06, r) * (0.75 + 0.25 * smooth(edge, 0, r))
    # streaks flung outwards from the middle, thinning to a point
    for _ in range(rng.integers(5, 10)):
        a0 = rng.uniform(-math.pi, math.pi)
        length = rng.uniform(seed_r + 0.12, 0.92)
        width = rng.uniform(0.018, 0.045)
        d_ang = np.angle(np.exp(1j * (ang - a0)))
        across = np.abs(d_ang) * r
        along = r / length
        w = width * (1 - np.clip(along, 0, 1)) + 0.004
        thick = np.maximum(thick, smooth(w, w * 0.4, across) * (along < 1) * (r > seed_r * 0.6) * 0.8)
    # satellite droplets, small and round, more of them further out
    for _ in range(rng.integers(25, 45)):
        rr = rng.uniform(seed_r + 0.05, 0.93)
        aa = rng.uniform(-math.pi, math.pi)
        cx, cy = rr * math.cos(aa), rr * math.sin(aa)
        s = rng.uniform(0.008, 0.035) * (1.2 - rr * 0.6)
        d = np.hypot(x - cx, y - cy)
        thick = np.maximum(thick, smooth(s, s * 0.5, d) * 0.9)
    thick *= smooth(0.99, 0.9, r)                                  # never touch the tile's edge
    return np.clip(thick, 0, 1)


def blood_rgba(thick):
    nz = noise2(thick.shape[0], 16, 3)
    thin = np.array([0x7a, 0x12, 0x10]) / 255.0                   # the lead's range: #7a1210 at the thin edges ...
    deep = np.array([0x4a, 0x08, 0x06]) / 255.0                   # ... to darker where it pooled (never pure red)
    k = smooth(0.2, 0.9, thick)[..., None]
    col = thin * (1 - k) + deep * k
    col = col * (0.88 + 0.24 * nz[..., None])
    alpha = smooth(0.02, 0.25, thick) * 0.96
    return np.dstack([col, alpha])


def normal_from(height, strength):
    gy, gx = np.gradient(height)
    nx, ny, nz = -gx * strength, gy * strength, np.ones_like(height)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.dstack([nx / l * 0.5 + 0.5, ny / l * 0.5 + 0.5, nz / l * 0.5 + 0.5, np.ones_like(height)])


T = 512
atlas = np.zeros((T * 2, T * 2, 4))
height = np.zeros((T * 2, T * 2))
for i, r0 in enumerate((0.42, 0.33, 0.5, 0.28)):
    th = splat(T, r0)
    oy, ox = (i // 2) * T, (i % 2) * T
    atlas[oy:oy + T, ox:ox + T] = blood_rgba(th)
    height[oy:oy + T, ox:ox + T] = smooth(0.0, 0.5, th)            # a raised rim where the stain begins, flat on top
save("BloodSplatAtlas", atlas)
save("BloodSplatNormal", normal_from(height, 6.0))

# the spray's puff: soft and uneven, white
n = 128
y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1
r = np.hypot(x, y)
puff = smooth(1.0, 0.15, r + (noise2(n, 3) - 0.5) * 0.45)
save("BloodMist", np.dstack([np.ones((n, n, 3)), puff * 0.9]))
n = 64
y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1
drop = smooth(1.0, 0.55, np.hypot(x, y))
save("BloodDrop", np.dstack([np.ones((n, n, 3)), drop]))
