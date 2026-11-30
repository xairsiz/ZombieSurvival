"""
Dead Valley leaf-card atlas (rework 2, ART008: "realistic British trees ... leaf cards from photos").

Run headless:
    blender -b --factory-startup -P leaf_atlas.py -- <source_dir> <out_dir>

<source_dir> holds ambientCG Leaf001 (CC0 scan of a serrated ovate leaf: colour, opacity, OpenGL normal) and the
Poly Haven bark sets. Writes into <out_dir>:
    DV_LeafAtlas_Albedo.png   2048 x 2048 RGBA (sRGB colour, alpha = leaf coverage), 4 x 4 cells of 512 px
    DV_LeafAtlas_Normal.png   2048 x 2048 RGB tangent-space normal (OpenGL, +Y up)
    DV_Bark_Birch_{diff,nor_gl,rough}.png   birch bark (white with dark lenticels; Poly Haven has no birch)
    DV_LeafAtlas_Preview.png  the atlas over a grey checker, for review

Each cell is one twig spray seen from above, made by stamping the leaf scan along drawn shoots: the scan gives
the photo surface (veins, colour detail, normal); a species outline (oak lobes, sycamore palm, ash leaflets,
birch, laurel, privet, hawthorn, rhododendron, gorse spines, spruce and pine needles) cuts its shape. Leaves
further back are darker (self-shadowing inside the spray). Cells (row-major):
     0 oak A        1 oak B          2 sycamore A      3 sycamore B
     4 ash A        5 ash B          6 birch           7 Scots pine tuft
     8 oak autumn   9 sycamore autumn 10 laurel        11 privet / hedge
    12 hawthorn     13 rhododendron  14 gorse          15 Norway spruce spray
No game's art is copied: every shape is drawn here from simple botany rules.
"""
import bpy, math, random, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
SRC = argv[0] if argv else "."
OUT = argv[1] if len(argv) > 1 else os.path.join(SRC, "Foliage")
os.makedirs(OUT, exist_ok=True)
N, C = 2048, 512


def load(path):
    img = bpy.data.images.load(path)
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    bpy.data.images.remove(img)
    return a.reshape(h, w, 4)[::-1].copy()   # top-left origin


def save(arr, path, alpha=True):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=alpha, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color'
    rgba = np.ones((h, w, 4), np.float32)
    rgba[..., :arr.shape[2]] = arr
    img.pixels.foreach_set(np.ascontiguousarray(rgba[::-1]).ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def box_down(a, f):
    h, w = a.shape[0] // f * f, a.shape[1] // f * f
    a = a[:h, :w]
    return a.reshape(h // f, f, w // f, f, -1).mean(axis=(1, 3))


# ---------------------------------------------------------------------------------------------- the leaf scan
leaf_dir = os.path.join(SRC, "Leaf001")
col = load(os.path.join(leaf_dir, "Leaf001_2K-PNG_Color.png"))
opa = load(os.path.join(leaf_dir, "Leaf001_2K-PNG_Opacity.png"))[..., 0]
nrm = load(os.path.join(leaf_dir, "Leaf001_2K-PNG_NormalGL.png"))
# the left of the two leaves (the upper side): its bounding box
half = opa.shape[1] // 2
ys, xs = np.nonzero(opa[:, :half] > 0.5)
y0, y1, x0, x1 = ys.min(), ys.max(), xs.min(), xs.max()
scan_col = col[y0:y1 + 1, x0:x1 + 1, :3]
scan_a = opa[y0:y1 + 1, x0:x1 + 1]
scan_n = nrm[y0:y1 + 1, x0:x1 + 1, :3] * 2.0 - 1.0
# down to about 384 px long (area filter), so a 60-120 px stamp does not alias
f = max(1, int((y1 - y0) / 384))
scan_col = box_down(scan_col, f); scan_a = box_down(scan_a[..., None], f)[..., 0]; scan_n = box_down(scan_n, f)
SH, SW = scan_a.shape
luma = scan_col @ np.array([0.2126, 0.7152, 0.0722], np.float32)
inside = scan_a > 0.6
scan_detail = np.where(inside, luma / max(1e-3, luma[inside].mean()), 1.0).astype(np.float32)
scan_detail = np.clip(scan_detail, 0.55, 1.45)
# the scan's midrib: per row, the middle of the opaque span (the leaf is not perfectly straight)
mid = np.array([np.nonzero(r > 0.5)[0].mean() if (r > 0.5).any() else SW / 2 for r in scan_a], np.float32)
halfw = np.array([(np.ptp(np.nonzero(r > 0.5)[0]) / 2 if (r > 0.5).sum() > 1 else 1.0) for r in scan_a], np.float32)
HALF_MAX = float(halfw.max()) * 1.02
print(f"LEAF scan {SW}x{SH}, mean luma {luma[inside].mean():.3f}")


def sample_scan(u, v):
    """u across the leaf -1..1, v base 0 -> tip 1 (arrays). Returns detail, scan alpha, normal xyz (leaf frame)."""
    row = np.clip((1.0 - v) * (SH - 1), 0, SH - 1)
    ri = row.astype(np.int32)
    col_ = mid[ri] + u * halfw[ri] * 0.92
    ci = np.clip(col_, 0, SW - 1).astype(np.int32)
    # the outline itself is read with one fixed width (the scan's widest row), so the leaf keeps its own shape
    co = np.clip(SW / 2 + u * HALF_MAX, 0, SW - 1).astype(np.int32)
    return scan_detail[ri, ci], scan_a[ri, co], scan_n[ri, ci]


# ---------------------------------------------------------------------------------------------- canvas
albedo = np.zeros((N, N, 3), np.float32)
alpha = np.zeros((N, N), np.float32)
normal = np.zeros((N, N, 3), np.float32); normal[..., 2] = 1.0


def srgb(c):
    return np.array(c, np.float32)


def blend(x0, y0, m, rgb, nxyz):
    """alpha-over into the canvas window at (x0, y0); m (h, w) coverage, rgb (h, w, 3), nxyz (h, w, 3)."""
    h, w = m.shape
    sl = (slice(y0, y0 + h), slice(x0, x0 + w))
    mm = m[..., None]
    albedo[sl] = albedo[sl] * (1 - mm) + rgb * mm
    normal[sl] = normal[sl] * (1 - mm) + nxyz * mm
    alpha[sl] = np.maximum(alpha[sl], m)


def window(cell, cx, cy, r):
    """pixel grid around (cx, cy) inside the cell, clipped; returns x0, y0, X, Y (absolute pixel centres)."""
    ox, oy = (cell % 4) * C, (cell // 4) * C
    xa, xb = int(max(ox + 1, cx - r)), int(min(ox + C - 1, cx + r + 1))
    ya, yb = int(max(oy + 1, cy - r)), int(min(oy + C - 1, cy + r + 1))
    if xb <= xa or yb <= ya:
        return None
    X, Y = np.meshgrid(np.arange(xa, xb, dtype=np.float32) + 0.5, np.arange(ya, yb, dtype=np.float32) + 0.5)
    return xa, ya, X, Y


def stroke(cell, a, b, r0, r1, rgb):
    """a tapered twig from a to b (absolute px): a cylinder in colour and normal."""
    a = np.array(a, np.float32); b = np.array(b, np.float32)
    rr = max(r0, r1) + 2
    lo = np.minimum(a, b) - rr; hi = np.maximum(a, b) + rr
    ox, oy = (cell % 4) * C, (cell // 4) * C
    xa, xb = int(max(ox + 1, lo[0])), int(min(ox + C - 1, hi[0]))
    ya, yb = int(max(oy + 1, lo[1])), int(min(oy + C - 1, hi[1]))
    if xb <= xa or yb <= ya:
        return
    X, Y = np.meshgrid(np.arange(xa, xb, dtype=np.float32) + 0.5, np.arange(ya, yb, dtype=np.float32) + 0.5)
    d = b - a; L2 = max(1e-4, float(d @ d))
    t = np.clip(((X - a[0]) * d[0] + (Y - a[1]) * d[1]) / L2, 0, 1)
    px, py = a[0] + d[0] * t, a[1] + d[1] * t
    dx, dy = X - px, Y - py
    dist = np.sqrt(dx * dx + dy * dy)
    r = r0 + (r1 - r0) * t
    m = np.clip(r - dist + 0.5, 0, 1)
    s = np.clip(dist / np.maximum(r, 0.5), 0, 1)
    nx, ny = dx / np.maximum(dist, 1e-3) * s, dy / np.maximum(dist, 1e-3) * s
    nz = np.sqrt(np.clip(1 - s * s, 0, 1))
    shade = (0.75 + 0.25 * nz)[..., None]
    blend(xa, ya, m, np.broadcast_to(srgb(rgb), m.shape + (3,)) * shade, np.stack([nx, ny, nz], -1))


# ---------------------------------------------------------------------------------------------- leaf outlines
def outline(shape, u, v, rnd):
    """inside-ness (signed, > 0 inside, in units of half-width) of a leaf shape at (u, v)."""
    au = np.abs(u)
    if shape == "ovate":          # birch, privet: the scan's own outline
        return None
    if shape == "oak":            # oblong with 4-5 rounded lobes a side, narrow at the base
        env = np.maximum(0, np.sin(np.pi * np.clip(v, 0, 1) ** 0.85)) * (0.55 + 0.45 * np.clip(v * 1.6, 0, 1))
        lobes = 0.55 + 0.45 * np.abs(np.sin(v * np.pi * 4.6 + 0.4))
        return env * lobes - au
    if shape == "laurel":         # long ellipse, smooth edge
        return np.maximum(0, np.sin(np.pi * np.clip(v, 0, 1))) ** 0.7 * 0.95 - au
    if shape == "elliptic":       # privet, rhododendron: ellipse
        return np.maximum(0, np.sin(np.pi * np.clip(v, 0, 1))) ** 0.8 - au
    if shape == "hawthorn":       # wedge base, 3-5 deep lobes at the top
        env = np.clip(v * 1.4, 0, 1) * np.maximum(0, np.sin(np.pi * np.clip(v, 0, 1) ** 0.7))
        lobes = 0.35 + 0.65 * np.abs(np.sin(v * np.pi * 2.6))
        return env * lobes - au
    if shape == "sycamore":       # palm with five pointed lobes around (0, 0.42)
        x = u * 1.0; y = (v - 0.42) * 2.0
        r = np.sqrt(x * x + y * y)
        phi = np.arctan2(x, y)
        R = (0.34 + 0.66 * np.maximum(0, np.cos(5.0 * phi)) ** 1.4) * (1 - 0.5 * (np.abs(phi) / np.pi) ** 2)
        return R * 1.05 - r
    return None


def leaf(cell, base, ang, length, width, shape, rgb, depth, rnd, fold=0.35):
    """one leaf from its petiole base (absolute px), pointing at angle ang (radians, 0 = up, clockwise)."""
    d = np.array([math.sin(ang), -math.cos(ang)], np.float32)
    p = np.array([math.cos(ang), math.sin(ang)], np.float32)
    cx, cy = base[0] + d[0] * length * 0.5, base[1] + d[1] * length * 0.5
    win = window(cell, cx, cy, max(length, width) * 0.6 + 2)
    if not win:
        return
    xa, ya, X, Y = win
    rx, ry = X - base[0], Y - base[1]
    v = (rx * d[0] + ry * d[1]) / length
    u = (rx * p[0] + ry * p[1]) / (width * 0.5)
    det, sa, sn = sample_scan(np.clip(u, -1, 1), np.clip(v, 0, 1))
    o = outline(shape, u, v, rnd)
    if o is None:
        m = np.where((v >= 0) & (v <= 1) & (np.abs(u) <= 1), sa, 0.0)
    else:
        m = np.clip(o * width * 0.5 + 0.5, 0, 1) * ((v >= 0) & (v <= 1))
        sn = np.where((sa > 0.5)[..., None], sn, np.array([0, 0, 1], np.float32))
        det = np.where(sa > 0.5, det, 1.0)
    if not m.any():
        return
    # colour: species colour x the scan's detail x depth inside the spray, a little lighter toward the tip
    k = (det * (0.88 + 0.16 * v) * depth)[..., None]
    c = np.clip(srgb(rgb) * k, 0, 1)
    # normal: the scan's, turned into the leaf's direction, folded along the midrib, tilted a little
    nx_l = sn[..., 0] - u * fold
    ny_l = sn[..., 1]
    tilt = (rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25))
    # leaf frame: +x_l = p (across), +y_l = towards the tip = d; the canvas normal has y down
    nx = nx_l * p[0] + ny_l * d[0] + tilt[0]
    ny = nx_l * p[1] + ny_l * d[1] + tilt[1]
    nz = sn[..., 2]
    n = np.stack([nx, ny, nz], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True) + 1e-6
    blend(xa, ya, m, c, n)
    # the petiole
    stroke(cell, (base[0] - d[0] * length * 0.12, base[1] - d[1] * length * 0.12), (base[0] + d[0] * length * 0.05, base[1] + d[1] * length * 0.05),
           max(0.8, width * 0.035), max(0.6, width * 0.025), np.array(rgb) * 0.8)


def blossom(cell, at, radius, petal_rgb, centre_rgb, rnd, petals=5):
    """a small five-petal flower (hawthorn, gorse, rhododendron trusses); only where the spray already has leaves."""
    if alpha[int(min(N - 1, max(0, at[1]))), int(min(N - 1, max(0, at[0])))] < 0.5:
        return
    for k in range(petals):
        a = k * 2 * math.pi / petals + rnd.uniform(-0.2, 0.2)
        leaf(cell, at, a, radius, radius * 0.9, "elliptic", petal_rgb * rnd.uniform(0.92, 1.05), 1.0, rnd, fold=0.0)
    stroke(cell, at, (at[0] + 0.1, at[1] + 0.1), radius * 0.22, radius * 0.2, centre_rgb)


def needles(cell, a, b, count, nlen, spread, rgb, rnd, both=True, thick=1.3):
    """needles along a shoot from a to b, each a thin dark line angled forward."""
    a = np.array(a, np.float32); b = np.array(b, np.float32)
    d = b - a; L = float(np.linalg.norm(d)); d /= max(L, 1e-3)
    p = np.array([-d[1], d[0]], np.float32)
    for i in range(count):
        t = rnd.uniform(0.02, 1.0)
        base = a + d * L * t
        for side in ((-1, 1) if both else (rnd.choice((-1, 1)),)):
            ang = math.radians(rnd.uniform(*spread))
            dirn = d * math.cos(ang) + p * side * math.sin(ang)
            ln = nlen * rnd.uniform(0.8, 1.15) * (0.75 + 0.25 * (1 - t))
            shade = rnd.uniform(0.75, 1.1)
            stroke(cell, base, base + dirn * ln, thick, thick * 0.6, np.array(rgb) * shade)


# ---------------------------------------------------------------------------------------------- sprays
BARK = (0.33, 0.27, 0.21)


def shoot_tree(cell, rnd, n_shoots, curve, main_len=0.72):
    """a main twig from the bottom middle, curving up, with alternating side shoots. Returns shoots (a, b, depth)."""
    ox, oy = (cell % 4) * C, (cell // 4) * C
    pts = []
    x, y = ox + C * 0.5 + rnd.uniform(-20, 20), oy + C * 0.97
    ang = rnd.uniform(-0.15, 0.15)
    segs = 8
    for i in range(segs + 1):
        pts.append((x, y))
        ang += rnd.uniform(-curve, curve)
        x += math.sin(ang) * C * main_len / segs
        y -= math.cos(ang) * C * main_len / segs
    shoots = []
    for i in range(segs):
        stroke(cell, pts[i], pts[i + 1], 4.2 - 2.6 * i / segs, 4.2 - 2.6 * (i + 1) / segs, BARK)
    for k in range(n_shoots):
        t = 0.18 + 0.78 * k / max(1, n_shoots - 1)
        i = min(segs - 1, int(t * segs))
        a = pts[i]
        side = 1 if k % 2 == 0 else -1
        base_ang = math.atan2(pts[i + 1][0] - pts[i][0], -(pts[i + 1][1] - pts[i][1]))
        sa = base_ang + side * math.radians(rnd.uniform(35, 65))
        ln = C * rnd.uniform(0.18, 0.29) * (1.15 - 0.45 * t)
        b = (a[0] + math.sin(sa) * ln, a[1] - math.cos(sa) * ln)
        stroke(cell, a, b, 2.4, 1.1, BARK)
        shoots.append((a, b, sa, rnd.uniform(0.62, 1.0)))
    shoots.append((pts[-2], pts[-1], ang, 1.0))
    return shoots


def broadleaf(cell, seed, shape, rgb, size, per_shoot, n_shoots, curve=0.2, width_k=0.62, hue_jit=0.06, tip=4):
    """leaves along each shoot (per_shoot, alternate sides) and a rosette of 'tip' leaves at its end (oak, birch)."""
    rnd = random.Random(seed)
    items = []
    for a, b, sa, depth in shoot_tree(cell, rnd, n_shoots, curve):
        for j in range(per_shoot):
            t = rnd.uniform(0.2, 0.9)
            base = (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
            ang = sa + (1 if j % 2 else -1) * math.radians(rnd.uniform(35, 80))
            L = size * rnd.uniform(0.72, 1.0)
            items.append((rnd.random() * 0.6 + (1 - depth) * 0.4, base, ang, L, depth))
        for j in range(tip):
            ang = sa + math.radians((j - (tip - 1) / 2) * (110 / max(1, tip - 1)) + rnd.uniform(-12, 12)) if tip > 1 else sa
            L = size * rnd.uniform(0.85, 1.12)
            items.append((rnd.random() * 0.5 + (1 - depth) * 0.4, b, ang, L, depth))
    # back to front: the deepest first, darker
    for z, base, ang, L, depth in sorted(items, key=lambda t: -t[0]):
        c = np.array(rgb) * (1 + rnd.uniform(-hue_jit, hue_jit)) * np.array([1 + rnd.uniform(-0.04, 0.04), 1, 1 + rnd.uniform(-0.05, 0.05)])
        leaf(cell, base, ang, L, L * width_k, shape, c, 0.62 + 0.38 * (1 - z) * depth, rnd)


def ash(cell, seed, rgb, leaflet, pairs, n_leaves):
    """pinnate: each leaf a rachis with opposite pairs of narrow leaflets and one at the tip."""
    rnd = random.Random(seed)
    for a, b, sa, depth in shoot_tree(cell, rnd, n_leaves, 0.15, 0.7):
        L = leaflet * pairs * 0.62
        tip = (b[0] + math.sin(sa) * L, b[1] - math.cos(sa) * L)
        stroke(cell, b, tip, 1.5, 0.8, (0.36, 0.40, 0.22))
        for k in range(pairs):
            t = (k + 0.6) / (pairs + 0.3)
            at = (b[0] + (tip[0] - b[0]) * t, b[1] + (tip[1] - b[1]) * t)
            for side in (-1, 1):
                ang = sa + side * math.radians(rnd.uniform(50, 70))
                c = np.array(rgb) * rnd.uniform(0.92, 1.08)
                leaf(cell, at, ang, leaflet * rnd.uniform(0.85, 1.05), leaflet * 0.36, "ovate", c, (0.7 + 0.3 * rnd.random()) * depth, rnd)
        leaf(cell, tip, sa, leaflet, leaflet * 0.36, "ovate", np.array(rgb), depth, rnd)


def conifer(cell, seed, rgb, nlen, count, tuft=False):
    rnd = random.Random(seed)
    ox, oy = (cell % 4) * C, (cell // 4) * C
    if tuft:
        # Scots pine: a few shoots fanning out, each ending in a brush of long paired needles
        base = (ox + C * 0.5, oy + C * 0.98)
        for k in range(7):
            ang = math.radians(-60 + k * 20 + rnd.uniform(-8, 8))
            tip = (base[0] + math.sin(ang) * C * 0.55, base[1] - math.cos(ang) * C * 0.55)
            stroke(cell, base, tip, 3.2, 1.6, (0.42, 0.30, 0.22))
            needles(cell, ((base[0] + tip[0]) / 2, (base[1] + tip[1]) / 2), tip, count, nlen, (25, 55), rgb, rnd, thick=1.4)
    else:
        # Norway spruce: a flat spray, side shoots carrying short dense needles on both sides
        for a, b, sa, depth in shoot_tree(cell, rnd, 13, 0.12, 0.9):
            needles(cell, a, b, count, nlen, (40, 80), np.array(rgb) * (0.8 + 0.2 * depth), rnd, thick=1.2)


# species colours (sRGB): mid greens in Unity's Foliage band (green 89-124), autumn hue change, not luminance
OAK = (0.36, 0.43, 0.20); SYC = (0.38, 0.46, 0.20); ASH = (0.42, 0.48, 0.22); BIRCH = (0.44, 0.50, 0.23)
broadleaf(0, 11, "oak", OAK, 78, 4, 11, tip=5)
broadleaf(1, 12, "oak", (0.34, 0.41, 0.19), 74, 4, 12, tip=5)
broadleaf(2, 21, "sycamore", SYC, 118, 2, 9, width_k=1.0, tip=3)
broadleaf(3, 22, "sycamore", (0.36, 0.44, 0.19), 112, 2, 10, width_k=1.0, tip=3)
ash(4, 31, ASH, 50, 5, 11)
ash(5, 32, (0.40, 0.46, 0.21), 48, 5, 12)
broadleaf(6, 41, "ovate", BIRCH, 50, 7, 13, curve=0.35, width_k=0.72, tip=3)
conifer(7, 51, (0.26, 0.35, 0.22), 80, 40, tuft=True)
broadleaf(8, 61, "oak", (0.55, 0.38, 0.16), 76, 4, 11, hue_jit=0.12, tip=5)
broadleaf(9, 62, "sycamore", (0.60, 0.42, 0.15), 114, 2, 9, width_k=1.0, hue_jit=0.12, tip=3)
broadleaf(10, 71, "laurel", (0.20, 0.32, 0.14), 104, 4, 10, width_k=0.42, tip=4)
broadleaf(11, 72, "elliptic", (0.30, 0.40, 0.17), 40, 10, 15, curve=0.3, width_k=0.5, tip=4)
broadleaf(12, 81, "hawthorn", (0.32, 0.42, 0.18), 42, 9, 14, curve=0.3, width_k=0.8, tip=4)
broadleaf(13, 82, "elliptic", (0.22, 0.34, 0.16), 88, 3, 9, width_k=0.36, tip=6)
conifer(14, 83, (0.24, 0.33, 0.18), 24, 60)               # gorse: dense short spines
conifer(15, 91, (0.20, 0.30, 0.22), 26, 70)               # Norway spruce

# blossom on hawthorn (white), rhododendron (pink trusses) and gorse (yellow pea flowers)
rnd = random.Random(7)
for _ in range(70):
    blossom(12, ((12 % 4) * C + rnd.uniform(40, C - 40), (12 // 4) * C + rnd.uniform(30, C * 0.8)), rnd.uniform(5, 7), np.array((0.90, 0.88, 0.82)), np.array((0.55, 0.50, 0.30)), rnd)
for _ in range(5):
    cx, cy = (13 % 4) * C + rnd.uniform(90, C - 90), (13 // 4) * C + rnd.uniform(70, C * 0.6)
    for k in range(9):
        blossom(13, (cx + rnd.uniform(-26, 26), cy + rnd.uniform(-22, 22)), rnd.uniform(10, 14), np.array((0.80, 0.42, 0.58)), np.array((0.45, 0.20, 0.25)), rnd)
for _ in range(110):
    blossom(14, ((14 % 4) * C + rnd.uniform(40, C - 40), (14 // 4) * C + rnd.uniform(30, C * 0.9)), rnd.uniform(4, 6), np.array((0.93, 0.76, 0.16)), np.array((0.80, 0.55, 0.10)), rnd)

# a soft 8 px fade at every cell border: a leaf cut by the border must not leave a straight edge on the card
yy_, xx_ = np.indices((N, N))
edge = np.minimum(np.minimum(xx_ % C, C - 1 - xx_ % C), np.minimum(yy_ % C, C - 1 - yy_ % C)).astype(np.float32)
alpha *= np.clip((edge - 3) / 8, 0, 1)

# transparent texels take their cell's mean leaf colour (no dark or white fringes in the mips)
for cell in range(16):
    ox, oy = (cell % 4) * C, (cell // 4) * C
    sl = (slice(oy, oy + C), slice(ox, ox + C))
    a = alpha[sl]
    if a.sum() > 0:
        mean = (albedo[sl] * a[..., None]).sum((0, 1)) / a.sum()
        albedo[sl] = np.where(a[..., None] > 0.02, albedo[sl], mean)
    print(f"CELL {cell}: coverage {100 * float((a > 0.5).mean()):.0f}%")

nrm_out = np.clip(np.stack([normal[..., 0] * 0.5 + 0.5, -normal[..., 1] * 0.5 + 0.5, normal[..., 2] * 0.5 + 0.5], -1), 0, 1)
nrm_out = np.where(alpha[..., None] > 0.02, nrm_out, np.array([0.5, 0.5, 1.0], np.float32))
save(np.concatenate([np.clip(albedo, 0, 1), alpha[..., None]], -1), os.path.join(OUT, "DV_LeafAtlas_Albedo.png"))
save(nrm_out, os.path.join(OUT, "DV_LeafAtlas_Normal.png"), alpha=False)
chk = ((np.indices((N, N)).sum(0) // 32) % 2).astype(np.float32)[..., None] * 0.15 + 0.4
save(albedo * alpha[..., None] + chk * (1 - alpha[..., None]), os.path.join(OUT, "DV_LeafAtlas_Preview.png"), alpha=False)

# ---------------------------------------------------------------------------------------------- birch bark
# white, slightly warm, with dark horizontal lenticels and black diamond scars; the plane bark's normal for relief
pl = os.path.join(SRC, "bark_platanus")
bn = load(os.path.join(pl, "bark_platanus_nor_gl_2k.jpg"))[..., :3]
br = load(os.path.join(pl, "bark_platanus_rough_2k.jpg"))[..., 0]
H, W = bn.shape[:2]
rnd = np.random.default_rng(5)
base = np.ones((H, W, 3), np.float32) * np.array([0.80, 0.78, 0.73], np.float32)
yy, xx = np.indices((H, W)).astype(np.float32)
noise = (np.sin(xx * 0.013 + np.sin(yy * 0.004) * 3) * 0.5 + 0.5) * 0.06
base *= (1 - noise)[..., None]
for _ in range(260):
    cy, cx = rnd.uniform(0, H), rnd.uniform(0, W)
    lw, lh = rnd.uniform(40, 220), rnd.uniform(3, 9)
    m = np.clip(1 - (np.abs(xx - cx) / lw) ** 2 - (np.abs(yy - cy) / lh) ** 2, 0, 1) ** 0.5
    base *= (1 - m * rnd.uniform(0.55, 0.8))[..., None]
for _ in range(14):
    cy, cx = rnd.uniform(0, H), rnd.uniform(0, W)
    r = rnd.uniform(25, 60)
    m = np.clip(1 - (np.abs(xx - cx) + np.abs(yy - cy) * 1.6) / r, 0, 1) ** 0.4
    base = base * (1 - m[..., None]) + np.array([0.09, 0.08, 0.08], np.float32) * m[..., None]
save(np.clip(base, 0, 1), os.path.join(OUT, "DV_Bark_Birch_diff.png"), alpha=False)
save(bn * 0.5 + 0.5 if bn.min() < 0 else bn, os.path.join(OUT, "DV_Bark_Birch_nor_gl.png"), alpha=False)
save(np.clip(br * 0.8 + 0.15, 0, 1)[..., None].repeat(3, -1), os.path.join(OUT, "DV_Bark_Birch_rough.png"), alpha=False)
print("ATLAS DONE ->", OUT)
