# Dead Valley dressing atlases (rework 2, MAP008): the flat things that lie on the street and stick to its walls.
#
#   DressCutout.png  2048x2048, 8x8 cells of 256 px, alpha-tested: leaves (16), paper and card (8), newspapers and
#                    notices (8), posters (8), broken glass (4), cigarette ends and wrappers (4)
#   DressStains.png  2048x2048, 8x8 cells, alpha-blended: blood pools (4), splatters (4), drag trails (4, two cells
#                    wide), wall smears (4), oil (4), scorch (2), mud and silt (6), cracks (4), tarmac patches (4),
#                    puddle shapes (4), leaf mulch (4)
#   PoliceTape.png   1024x64, tiling along u: blue and white bands with POLICE
#   cells.json       the name of every cell (Unity reads it)
# Printed text uses Barlow Condensed and Sedgwick Ave (both SIL OFL, already in the project); every name and notice
# is invented. Leaves, stains, glass and paper are drawn procedurally (numpy), text in a Blender render.
#
# Usage: blender -b --factory-startup -P decal_atlas.py -- <out_dir>
import bpy, os, sys, json, math, random
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(argv[0])
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FONT_B = os.path.join(ROOT, "Assets", "_Project", "Resources", "Fonts", "BarlowCondensed-Bold.ttf")
FONT_R = os.path.join(ROOT, "Assets", "_Project", "Resources", "Fonts", "BarlowCondensed-Regular.ttf")
FONT_H = os.path.join(ROOT, "SourceAssets", "Fonts", "sedgwickave_SedgwickAve-Regular.ttf")
os.makedirs(OUT, exist_ok=True)
C = 256
rng = np.random.default_rng(20261130)


# ------------------------------------------------------------------------------------------------ helpers
def fbm(n, octaves=5, base=4, seed=0):
    """Value-noise fBm on an n x n grid, 0..1."""
    r = np.random.default_rng(seed)
    out = np.zeros((n, n), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        g = base * (2 ** o)
        grid = r.random((g + 1, g + 1)).astype(np.float32)
        x = np.linspace(0, g, n, endpoint=False)
        i = x.astype(int)
        f = x - i
        f = f * f * (3 - 2 * f)
        a = grid[i][:, i]
        b = grid[i][:, i + 1]
        c = grid[i + 1][:, i]
        d = grid[i + 1][:, i + 1]
        fx = f[None, :]
        fy = f[:, None]
        out += amp * ((a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy)
        tot += amp
        amp *= 0.5
    return out / tot


def coords(n=C):
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    return (x + 0.5) / n * 2 - 1, (y + 0.5) / n * 2 - 1


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def rgba(col, alpha):
    out = np.zeros(alpha.shape + (4,), np.float32)
    col = np.asarray(col, np.float32)
    if col.ndim == 1:
        out[..., :3] = col
    else:
        out[..., :3] = col
    out[..., 3] = alpha
    return out


class Atlas:
    def __init__(self, name, n=2048):
        self.name, self.n = name, n
        self.img = np.zeros((n, n, 4), np.float32)
        self.cells = {}

    def put(self, key, tile, cx, cy, w=1, h=1):
        """tile: (h*C, w*C, 4) with row 0 at the TOP; cell (cx, cy) counted from the top-left."""
        y0 = cy * C
        x0 = cx * C
        self.img[y0:y0 + tile.shape[0], x0:x0 + tile.shape[1]] = tile
        # uv rect for Unity: bottom-left origin
        self.cells[key] = [x0 / self.n, 1 - (y0 + tile.shape[0]) / self.n, tile.shape[1] / self.n, tile.shape[0] / self.n]

    def save(self):
        save(self.img, os.path.join(OUT, self.name + ".png"))


def save(arr, path):
    """arr row 0 = top. Blender images are bottom-up."""
    h, w = arr.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True)
    img.colorspace_settings.name = "sRGB"
    img.pixels = np.clip(arr[::-1], 0, 1).ravel()
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    print("saved", path)


def pad_colour(tile):
    """Bleed colour into transparent texels so mipmaps don't fringe dark."""
    a = tile[..., 3:4]
    if a.max() <= 0:
        return tile
    mean = (tile[..., :3] * a).sum((0, 1)) / max(1e-4, a.sum())
    out = tile.copy()
    out[..., :3] = np.where(a > 0.02, tile[..., :3], mean)
    return out


# ------------------------------------------------------------------------------------------------ cutout items
LEAF_COLS = [(0.42, 0.25, 0.08), (0.55, 0.38, 0.1), (0.33, 0.2, 0.09), (0.5, 0.45, 0.15), (0.3, 0.32, 0.12), (0.62, 0.3, 0.08)]


def leaf(kind, col, seed):
    x, y = coords()
    r = np.random.default_rng(seed)
    ang = r.uniform(0, np.pi)
    ca, sa = np.cos(ang), np.sin(ang)
    u = x * ca + y * sa
    v = -x * sa + y * ca
    th = np.arctan2(v, u)
    rad = np.sqrt(u * u + v * v)
    if kind == 0:      # oak: lobed oblong
        R = 0.42 * (1 + 0.13 * np.sin(7 * th)) * (0.55 + 0.45 * np.abs(np.cos(th)))
    elif kind == 1:    # sycamore/maple: five points
        R = 0.5 * (0.55 + 0.45 * np.abs(np.cos(2.5 * th)) ** 2)
    elif kind == 2:    # lime/birch: heart-ish oval with fine teeth
        R = 0.44 * (0.6 + 0.4 * np.abs(np.cos(th))) * (1 + 0.03 * np.sin(40 * th))
    else:              # willow/ash leaflet: narrow
        R = 0.48 * (0.25 + 0.75 * np.abs(np.cos(th)) ** 3)
    n = fbm(C, 4, 6, seed)
    a = smooth(0.0, 0.03, R - rad + (n - 0.5) * 0.03)
    # curled edges shade darker, veins
    vein = np.exp(-(v / 0.012) ** 2) * (np.abs(u) < 0.45)
    side = np.exp(-((np.abs(v) - np.abs(u - np.sign(u) * 0.0) * 0.6) % 0.12 / 0.01) ** 2) * 0.0
    base = np.asarray(col, np.float32) * (0.75 + 0.5 * n)[..., None]
    rot = smooth(0.4, 0.9, fbm(C, 4, 3, seed + 9))[..., None] * 0.45
    base = base * (1 - rot) + np.array([0.12, 0.08, 0.04]) * rot
    base = base * (1 - 0.35 * vein[..., None]) + 0.0 * side[..., None]
    edge = smooth(0.0, 0.08, R - rad)[..., None]
    base = base * (0.7 + 0.3 * edge)
    stem = (np.abs(v) < 0.012) & (u < -0.3) & (u > -0.62)
    a = np.maximum(a, stem * 1.0)
    return pad_colour(rgba(base, a))


def leaf_drift(seed):
    """A drift of 10-16 fallen leaves, longer than wide, the kind that collects against a kerb."""
    r = np.random.default_rng(seed)
    out = np.zeros((C, C, 4), np.float32)
    for k in range(int(r.integers(10, 17))):
        lf = leaf(int(r.integers(0, 4)), LEAF_COLS[int(r.integers(0, len(LEAF_COLS)))], seed * 100 + k)
        f = int(r.integers(3, 5))
        small = lf[::f, ::f]
        h, w = small.shape[:2]
        cx = int(np.clip(r.normal(C / 2, C * 0.22), w / 2, C - w / 2))
        cy = int(np.clip(r.normal(C / 2, C * 0.12), h / 2, C - h / 2))
        y0, x0 = cy - h // 2, cx - w // 2
        dst = out[y0:y0 + h, x0:x0 + w]
        a = small[..., 3:4]
        dst[..., :3] = small[..., :3] * a + dst[..., :3] * (1 - a)
        dst[..., 3:4] = np.maximum(dst[..., 3:4], a)
    return pad_colour(out)


def paper(seed, tint=(0.74, 0.73, 0.68), card=False):
    x, y = coords()
    r = np.random.default_rng(seed)
    ang = r.uniform(0, np.pi)
    ca, sa = np.cos(ang), np.sin(ang)
    u = x * ca + y * sa
    v = -x * sa + y * ca
    w, h = r.uniform(0.5, 0.8), r.uniform(0.6, 0.85)
    n = fbm(C, 5, 4, seed)
    edge = np.minimum(w - np.abs(u), h - np.abs(v)) + (n - 0.5) * (0.06 if card else 0.03)
    a = smooth(0.0, 0.015, edge)
    # creases: a few straight folds and crumple shading
    shade = 0.85 + 0.3 * fbm(C, 5, 8, seed + 1)
    for k in range(3):
        d = np.cos(r.uniform(0, np.pi)) * u + np.sin(r.uniform(0, np.pi)) * v - r.uniform(-0.3, 0.3)
        shade -= 0.12 * np.exp(-(d / 0.02) ** 2) * (d > 0)
    col = np.asarray(tint, np.float32)[None, None, :] * shade[..., None]
    if card:
        col *= 0.9
        corr = (np.sin(u * 140) * 0.5 + 0.5) * 0.06
        col -= corr[..., None]
    dirt = smooth(0.55, 0.85, fbm(C, 4, 3, seed + 5))[..., None] * 0.35
    col = col * (1 - dirt) + np.array([0.3, 0.26, 0.2]) * dirt
    return pad_colour(rgba(col, a))


def glass(seed):
    """A scatter of broken glass: bright-edged shards, mostly small, on a transparent ground."""
    r = np.random.default_rng(seed)
    x, y = coords()
    a = np.zeros((C, C), np.float32)
    col = np.zeros((C, C, 3), np.float32)
    for k in range(90):
        cx, cy = r.normal(0, 0.38, 2)
        s = r.uniform(0.01, 0.07) * (1.8 if k < 6 else 1)
        pts = [(cx + s * np.cos(t), cy + s * np.sin(t)) for t in sorted(r.uniform(0, 2 * np.pi, 3 + (k % 2)))]
        inside = np.ones((C, C), bool)
        m = len(pts)
        for i in range(m):
            (x0, y0), (x1, y1) = pts[i], pts[(i + 1) % m]
            inside &= ((x1 - x0) * (y - y0) - (y1 - y0) * (x - x0)) >= 0
        a = np.maximum(a, inside * r.uniform(0.55, 0.9))
        col[inside] = np.array([0.62, 0.7, 0.68]) * r.uniform(0.7, 1.2)
    return pad_colour(rgba(col, a))


def butts(seed):
    """Cigarette ends, a crisp packet, sweet wrappers: tiny bright litter."""
    r = np.random.default_rng(seed)
    x, y = coords()
    a = np.zeros((C, C), np.float32)
    col = np.zeros((C, C, 3), np.float32)
    for k in range(int(r.integers(8, 14))):
        cx, cy = r.uniform(-0.7, 0.7, 2)
        ang = r.uniform(0, np.pi)
        u = (x - cx) * np.cos(ang) + (y - cy) * np.sin(ang)
        v = -(x - cx) * np.sin(ang) + (y - cy) * np.cos(ang)
        if k % 4 == 3:
            m = (np.abs(u) < 0.09) & (np.abs(v) < 0.06)
            c = r.choice([[0.7, 0.1, 0.08], [0.1, 0.25, 0.6], [0.85, 0.7, 0.1], [0.15, 0.5, 0.2]])
        else:
            m = (np.abs(u) < 0.06) & (np.abs(v) < 0.012)
            c = [0.85, 0.82, 0.75] if u.mean() >= 0 else [0.8, 0.55, 0.25]
        a = np.maximum(a, m * 1.0)
        col[m] = np.asarray(c) * r.uniform(0.7, 1.0)
        tip = m & (u > 0.035) & (k % 4 != 3)
        col[tip] = [0.8, 0.55, 0.25]
    return pad_colour(rgba(col, a))


# ------------------------------------------------------------------------------------------------ stains
BLOOD_FRESH = np.array([0.36, 0.03, 0.02])
BLOOD_DRY = np.array([0.17, 0.035, 0.025])


def blood_pool(seed, w=1, h=1):
    n = C
    x, y = coords(n)
    r = np.random.default_rng(seed)
    nz = fbm(n, 6, 3, seed)
    d = np.sqrt((x * r.uniform(0.9, 1.3)) ** 2 + (y * r.uniform(0.9, 1.3)) ** 2)
    shape = 0.62 - d + (nz - 0.5) * 0.55
    a = smooth(0.0, 0.05, shape)
    # droplets round the rim
    for k in range(25):
        cx, cy = r.normal(0, 0.45, 2)
        rr = r.uniform(0.01, 0.035)
        a = np.maximum(a, smooth(0, 0.01, rr - np.sqrt((x - cx) ** 2 + (y - cy) ** 2)))
    dry = smooth(0.0, 0.35, shape)[..., None]
    col = BLOOD_DRY * (1 - dry) + BLOOD_FRESH * dry
    col = col * (0.8 + 0.4 * fbm(n, 4, 8, seed + 3))[..., None]
    return rgba(col, a * 0.95)


def splatter(seed):
    x, y = coords()
    r = np.random.default_rng(seed)
    a = np.zeros((C, C), np.float32)
    dirn = r.uniform(0, 2 * np.pi)
    core = smooth(0, 0.04, 0.22 - np.sqrt(x ** 2 + y ** 2) + (fbm(C, 5, 4, seed) - 0.5) * 0.25)
    a = np.maximum(a, core)
    for k in range(60):
        t = dirn + r.normal(0, 0.7)
        dist = r.uniform(0.15, 0.9)
        cx, cy = np.cos(t) * dist, np.sin(t) * dist
        rr = r.uniform(0.006, 0.03) * (1.2 - dist)
        # droplets are elongated along their flight
        u = (x - cx) * np.cos(t) + (y - cy) * np.sin(t)
        v = -(x - cx) * np.sin(t) + (y - cy) * np.cos(t)
        a = np.maximum(a, smooth(0, 0.008, rr - np.sqrt((u * 0.5) ** 2 + v ** 2)))
    col = BLOOD_FRESH * (0.75 + 0.3 * fbm(C, 4, 8, seed + 2))[..., None]
    return rgba(col, a * 0.92)


def drag_trail(seed):
    """Two cells wide (512 x 256): a body dragged left to right, smeared with striations."""
    W, H = 2 * C, C
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)
    u = x / W
    v = (y / H) * 2 - 1
    r = np.random.default_rng(seed)
    nz = fbm(W, 5, 4, seed)[:H, :W]
    wob = np.sin(u * 6.0 + r.uniform(0, 6)) * 0.12
    width = 0.35 + 0.25 * np.sin(u * 3.1 + 1.0) * (1 - u) + (nz - 0.5) * 0.3
    core = smooth(0.0, 0.08, width - np.abs(v - wob))
    # cloth drags blood into uneven streaks: a few soft lanes, broken up along the length
    lanes = fbm(W, 3, 2, seed + 11)[:H, :W]
    stria = 0.55 + 0.45 * smooth(0.3, 0.7, np.sin(v * 18 + lanes * 9 + nz * 4) * 0.5 + 0.5)
    fade = smooth(0.0, 0.12, u) * smooth(1.0, 0.75, u)
    a = core * stria * (0.55 + 0.45 * nz) * fade
    col = BLOOD_DRY * (1 - core[..., None] * 0.5) + BLOOD_FRESH * core[..., None] * 0.5
    return rgba(col, np.clip(a, 0, 1) * 0.9)


def smear(seed):
    """A hand-wiped smear for walls: vertical streaks running down from a palm-wide wipe."""
    x, y = coords()
    r = np.random.default_rng(seed)
    nz = fbm(C, 5, 5, seed)
    wipe = smooth(0, 0.1, 0.25 - np.abs(x + 0.2 * np.sin(y * 3)) + (nz - 0.5) * 0.3) * smooth(0.9, 0.2, y)
    a = wipe * (0.5 + 0.5 * np.sin(x * 90 + nz * 5) ** 2)
    for k in range(6):
        cx = r.uniform(-0.25, 0.25)
        top = r.uniform(-0.2, 0.3)
        drip = smooth(0, 0.01, 0.012 - np.abs(x - cx)) * (y > top) * smooth(1.0, 0.5, (y - top) / r.uniform(0.3, 0.7))
        a = np.maximum(a, drip)
    col = BLOOD_FRESH * 0.8 + BLOOD_DRY * 0.2
    return rgba(np.broadcast_to(col, (C, C, 3)), np.clip(a, 0, 1) * 0.85)


def stain(seed, col, strength=0.8, ring=False, spread=0.6):
    x, y = coords()
    nz = fbm(C, 6, 3, seed)
    d = np.sqrt(x ** 2 + y ** 2)
    shape = spread - d + (nz - 0.5) * 0.6
    a = smooth(0.0, 0.25, shape)
    if ring:
        a = a * 0.6 + 0.6 * np.exp(-(shape / 0.04) ** 2)
    c = np.asarray(col, np.float32) * (0.8 + 0.4 * fbm(C, 4, 10, seed + 1))[..., None]
    return rgba(c, np.clip(a, 0, 1) * strength)


def cracks(seed):
    r = np.random.default_rng(seed)
    a = np.zeros((C, C), np.float32)
    def walk(x, y, ang, steps, width):
        nonlocal a
        for s in range(steps):
            ang += r.normal(0, 0.12)
            x += np.cos(ang) * 2.0
            y += np.sin(ang) * 2.0
            if not (2 <= x < C - 2 and 2 <= y < C - 2):
                return
            xi, yi = int(x), int(y)
            w = max(1, int(width))
            a[yi - w + 1:yi + w, xi - w + 1:xi + w] = 1.0
            if r.random() < 0.015 and width > 1.2:
                walk(x, y, ang + r.choice([-1, 1]) * r.uniform(0.5, 1.0), steps // 3, width * 0.6)
            width *= 0.996
    start_ang = r.uniform(0, 2 * np.pi)
    for k in range(2):
        walk(C / 2, C / 2, start_ang + k * np.pi + r.normal(0, 0.2), 70, 2.0)
    col = np.broadcast_to(np.array([0.05, 0.05, 0.05]), (C, C, 3))
    return rgba(col, a * 0.85)


def patch(seed):
    """A tarmac repair: a darker, smoother rectangle with a sealed (shiny black) joint round it."""
    x, y = coords()
    r = np.random.default_rng(seed)
    w, h = r.uniform(0.5, 0.85), r.uniform(0.35, 0.8)
    nz = fbm(C, 5, 6, seed)
    e = np.minimum(w - np.abs(x), h - np.abs(y)) + (nz - 0.5) * 0.04
    body = smooth(0.0, 0.01, e)
    joint = np.exp(-(e / 0.018) ** 2)
    col = np.array([0.15, 0.15, 0.145]) * (0.8 + 0.4 * fbm(C, 5, 16, seed + 1))[..., None]
    col = col * (1 - joint[..., None]) + np.array([0.025, 0.025, 0.025]) * joint[..., None]
    return rgba(col, np.clip(body * 0.85 + joint * 0.9, 0, 1))


def puddle(seed):
    x, y = coords()
    r = np.random.default_rng(seed)
    nz = fbm(C, 5, 3, seed)
    d = np.sqrt((x * r.uniform(0.7, 1.0)) ** 2 + (y * r.uniform(1.0, 1.6)) ** 2)
    a = smooth(0.0, 0.15, 0.6 - d + (nz - 0.5) * 0.5)
    return rgba(np.broadcast_to(np.array([0.05, 0.05, 0.05]), (C, C, 3)), a)


def mulch(seed):
    """Wet leaf litter and silt that collects in gutters and corners."""
    x, y = coords()
    nz = fbm(C, 6, 4, seed)
    nz2 = fbm(C, 4, 24, seed + 7)
    a = smooth(0.45, 0.6, nz) * smooth(1.0, 0.6, np.sqrt(x ** 2 + y ** 2)) * (0.6 + 0.4 * nz2)
    col = np.array([0.2, 0.14, 0.08]) * (0.7 + 0.6 * nz2)[..., None]
    return rgba(col, np.clip(a, 0, 1) * 0.9)


# ------------------------------------------------------------------------------------------------ text (Blender)
def render_sheets(items, path, cols=4, cell_px=512):
    """Renders printed/handwritten sheets with Blender text, top-down orthographic, transparent background.
    items: list of (paper rgb, [(text, font, size, rgb, y, x_align)], aspect) laid in a grid."""
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    rows = (len(items) + cols - 1) // cols
    sc.render.resolution_x, sc.render.resolution_y = cols * cell_px, rows * cell_px
    fonts = {}
    def font(p):
        if p not in fonts:
            fonts[p] = bpy.data.fonts.load(p)
        return fonts[p]
    def emit(col):
        m = bpy.data.materials.new("e")
        m.use_nodes = True
        nt = m.node_tree
        for n in list(nt.nodes):
            nt.nodes.remove(n)
        o = nt.nodes.new("ShaderNodeOutputMaterial")
        e = nt.nodes.new("ShaderNodeEmission")
        e.inputs["Color"].default_value = (*col, 1)
        nt.links.new(e.outputs[0], o.inputs[0])
        return m
    for i, (pcol, lines, aspect) in enumerate(items):
        cx = (i % cols) + 0.5
        cy = -((i // cols) + 0.5)
        w = 0.86 if aspect >= 1 else 0.86 * aspect
        h = 0.86 if aspect <= 1 else 0.86 / aspect
        bpy.ops.mesh.primitive_plane_add(size=1, location=(cx, cy, 0))
        p = bpy.context.active_object
        p.scale = (w, h, 1)
        p.data.materials.append(emit(pcol))
        for (text, fp, size, tcol, yy, xa, block) in lines:
            if block:   # a solid block (photo, band)
                bpy.ops.mesh.primitive_plane_add(size=1, location=(cx + xa * w, cy + yy * h, 0.001))
                b = bpy.context.active_object
                b.scale = (block[0] * w, block[1] * h, 1)
                b.data.materials.append(emit(tcol))
                continue
            cu = bpy.data.curves.new("t", 'FONT')
            cu.body = text
            cu.font = font(fp)
            cu.size = size
            cu.align_x = 'CENTER'
            cu.align_y = 'CENTER'
            ob = bpy.data.objects.new("t", cu)
            sc.collection.objects.link(ob)
            ob.location = (cx + xa * w, cy + yy * h, 0.002)
            cu.materials.append(emit(tcol))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = max(cols, rows)
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.location = (cols / 2, -rows / 2, 5)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    w, h = img.size
    arr = np.array(img.pixels[:], np.float32).reshape(h, w, 4)[::-1]
    bpy.data.images.remove(img)
    return arr


BLACK, RED, BLUE, WHITE = (0.03, 0.03, 0.03), (0.6, 0.04, 0.04), (0.05, 0.12, 0.35), (0.9, 0.9, 0.86)
PAPER = (0.85, 0.84, 0.78)
NEWS = (0.78, 0.77, 0.72)


def news_lines(head, sub):
    # headline, standfirst, a photo block top left, then grey lines of body text in two columns
    L = [(head, FONT_B, 0.11, BLACK, 0.31, 0.0, None), (sub, FONT_R, 0.045, BLACK, 0.21, 0.0, None),
         ("", None, 0, (0.35, 0.35, 0.34), 0.03, -0.22, (0.48, 0.26))]
    for k in range(14):
        L.append(("", None, 0, (0.42, 0.42, 0.4), 0.14 - k * 0.04, 0.25, (0.44, 0.014)))
    for k in range(8):
        L.append(("", None, 0, (0.42, 0.42, 0.4), -0.14 - k * 0.04, -0.22, (0.44, 0.014)))
    return L


SHEETS = [
    # newspapers (fictional title)
    (NEWS, [("THE VALLEY ECHO", FONT_B, 0.07, BLACK, 0.44, 0.0, None)] + news_lines("STAY INDOORS", "Council closes schools as illness spreads"), 0.75),
    (NEWS, [("THE VALLEY ECHO", FONT_B, 0.07, BLACK, 0.44, 0.0, None)] + news_lines("ROADS SEALED", "Army shuts the bridges overnight"), 0.75),
    (NEWS, [("TAWE WEEKLY", FONT_B, 0.07, BLACK, 0.44, 0.0, None)] + news_lines("HOSPITAL FULL", "Patients turned away at the doors"), 0.75),
    (NEWS, [("TAWE WEEKLY", FONT_B, 0.07, BLACK, 0.44, 0.0, None)] + news_lines("DO NOT TRAVEL", "Police set up checkpoints on A-roads"), 0.75),
    # notices (an invented agency; Welsh first, kept to common sign words)
    (WHITE, [("", None, 0, RED, 0.38, 0.0, (1.0, 0.16)), ("PERYGL  DANGER", FONT_B, 0.09, WHITE, 0.38, 0.0, None),
             ("PUBLIC HEALTH NOTICE", FONT_B, 0.075, BLACK, 0.18, 0.0, None),
             ("Residents must not leave", FONT_R, 0.05, BLACK, 0.02, 0.0, None), ("their homes after 6 pm.", FONT_R, 0.05, BLACK, -0.07, 0.0, None),
             ("Report to the Leisure Centre", FONT_R, 0.05, BLACK, -0.2, 0.0, None), ("for evacuation buses.", FONT_R, 0.05, BLACK, -0.29, 0.0, None),
             ("Civil Contingencies Office", FONT_R, 0.04, (0.3, 0.3, 0.3), -0.42, 0.0, None)], 0.72),
    (WHITE, [("", None, 0, BLUE, 0.4, 0.0, (1.0, 0.14)), ("AR GAU  CLOSED", FONT_B, 0.09, WHITE, 0.4, 0.0, None),
             ("BY ORDER", FONT_B, 0.1, BLACK, 0.15, 0.0, None), ("This building is closed", FONT_R, 0.05, BLACK, -0.05, 0.0, None),
             ("until further notice.", FONT_R, 0.05, BLACK, -0.14, 0.0, None)], 0.72),
    (PAPER, [("MISSING", FONT_B, 0.15, RED, 0.38, 0.0, None), ("", None, 0, (0.3, 0.3, 0.32), 0.05, 0.0, (0.55, 0.38)),
             ("HAVE YOU SEEN DAD?", FONT_B, 0.07, BLACK, -0.22, 0.0, None), ("Gareth, 54. Went to the shop on Tuesday.", FONT_R, 0.038, BLACK, -0.32, 0.0, None),
             ("Call 07700 900 412", FONT_R, 0.045, BLACK, -0.41, 0.0, None)], 0.72),
    (PAPER, [("MISSING", FONT_B, 0.15, BLACK, 0.38, 0.0, None), ("", None, 0, (0.38, 0.33, 0.28), 0.05, 0.0, (0.55, 0.38)),
             ("Mali the cat", FONT_H, 0.08, BLACK, -0.22, 0.0, None), ("Grey, white paws. Please knock at 14", FONT_R, 0.038, BLACK, -0.34, 0.0, None)], 0.72),
    # posters
    ((0.12, 0.1, 0.14), [("THE RUST HEARTS", FONT_B, 0.12, (0.95, 0.5, 0.12), 0.25, 0.0, None), ("LIVE  FRIDAY", FONT_B, 0.09, WHITE, 0.05, 0.0, None),
                         ("THE COPPERWORKS CLUB", FONT_R, 0.055, WHITE, -0.12, 0.0, None), ("", None, 0, (0.95, 0.5, 0.12), -0.32, 0.0, (0.8, 0.02))], 0.7),
    ((0.85, 0.75, 0.2), [("CAR BOOT", FONT_B, 0.14, BLACK, 0.25, 0.0, None), ("SALE", FONT_B, 0.16, RED, 0.05, 0.0, None),
                         ("Every Sunday, rugby club car park", FONT_R, 0.045, BLACK, -0.2, 0.0, None)], 0.7),
    ((0.15, 0.3, 0.55), [("SWIM", FONT_B, 0.17, WHITE, 0.25, 0.0, None), ("LESSONS", FONT_B, 0.11, WHITE, 0.05, 0.0, None),
                         ("Leisure Centre - all ages", FONT_R, 0.05, WHITE, -0.2, 0.0, None)], 0.7),
    ((0.92, 0.9, 0.85), [("TO LET", FONT_B, 0.2, (0.1, 0.35, 0.2), 0.12, 0.0, None), ("Tawe Lettings", FONT_R, 0.07, BLACK, -0.15, 0.0, None)], 1.3),
    # handwritten cardboard
    ((0.55, 0.42, 0.27), [("3 OF US", FONT_H, 0.13, BLACK, 0.2, 0.0, None), ("ALIVE", FONT_H, 0.13, BLACK, 0.02, 0.0, None), ("bring water", FONT_H, 0.07, BLACK, -0.2, 0.0, None)], 1.2),
    ((0.55, 0.42, 0.27), [("GONE TO", FONT_H, 0.11, BLACK, 0.18, 0.0, None), ("NAN'S", FONT_H, 0.15, BLACK, -0.02, 0.0, None), ("- Ceri x", FONT_H, 0.07, BLACK, -0.22, 0.0, None)], 1.2),
    ((0.82, 0.8, 0.74), [("DON'T", FONT_H, 0.13, RED, 0.18, 0.0, None), ("OPEN", FONT_H, 0.13, RED, 0.0, 0.0, None), ("bitten inside", FONT_H, 0.07, BLACK, -0.2, 0.0, None)], 1.0),
    ((0.82, 0.8, 0.74), [("NO FOOD", FONT_H, 0.12, BLACK, 0.1, 0.0, None), ("LEFT", FONT_H, 0.12, BLACK, -0.08, 0.0, None)], 1.0),
]


SIGN_RED, SIGN_BLUE, SIGN_YEL, SIGN_GRN = (0.62, 0.03, 0.04), (0.02, 0.18, 0.5), (0.95, 0.75, 0.05), (0.03, 0.3, 0.16)
SIGN_WHITE, SIGN_BLACK = (0.88, 0.88, 0.86), (0.02, 0.02, 0.02)
# road and street signs (UK shapes; text Welsh first where bilingual): each cell is a list of shapes drawn in order
# ("disc", r, col) ("ring" handled as two discs) ("tri", r, rot_deg, col) ("rect", w, h, col, y) ("text", s, size, col, y)
SIGNS = [
    [("disc", 0.48, SIGN_RED), ("disc", 0.38, SIGN_WHITE), ("text", "20", 0.42, SIGN_BLACK, 0.0)],
    [("disc", 0.48, SIGN_RED), ("disc", 0.38, SIGN_WHITE), ("text", "30", 0.42, SIGN_BLACK, 0.0)],
    [("disc", 0.48, SIGN_RED), ("rect", 0.7, 0.16, SIGN_WHITE, 0.0)],
    [("tri", 0.52, 180, SIGN_RED), ("tri", 0.36, 180, SIGN_WHITE), ("text", "GIVE WAY", 0.075, SIGN_BLACK, 0.1)],
    [("rect", 0.96, 0.62, SIGN_RED, 0.0), ("rect", 0.88, 0.54, SIGN_WHITE, 0.0), ("text", "Ffordd ar gau", 0.1, SIGN_BLACK, 0.1), ("text", "Road closed", 0.1, SIGN_BLACK, -0.1)],
    [("rect", 0.96, 0.6, SIGN_WHITE, 0.0), ("text", "ARAF", 0.22, SIGN_BLACK, 0.12), ("text", "SLOW", 0.22, SIGN_BLACK, -0.14)],
    [("rect", 0.9, 0.9, SIGN_BLUE, 0.0), ("rect", 0.14, 0.55, SIGN_WHITE, -0.12), ("rect", 0.5, 0.14, SIGN_RED, 0.2)],
    [("rect", 0.96, 0.5, SIGN_BLUE, 0.0), ("rect", 0.56, 0.12, SIGN_WHITE, 0.0), ("arrow", 0.2, SIGN_WHITE, 0.32)],
    [("rect", 0.98, 0.42, SIGN_BLACK, 0.0), ("rect", 0.94, 0.38, SIGN_WHITE, 0.0), ("text", "STRYD FAWR", 0.1, SIGN_BLACK, 0.08), ("text", "HIGH STREET", 0.1, SIGN_BLACK, -0.08)],
    [("rect", 0.98, 0.42, SIGN_BLACK, 0.0), ("rect", 0.94, 0.38, SIGN_WHITE, 0.0), ("text", "HEOL Y CAPEL", 0.1, SIGN_BLACK, 0.08), ("text", "CHAPEL ROAD", 0.1, SIGN_BLACK, -0.08)],
    [("rect", 0.98, 0.42, SIGN_BLACK, 0.0), ("rect", 0.94, 0.38, SIGN_WHITE, 0.0), ("text", "HEOL Y PARC", 0.1, SIGN_BLACK, 0.08), ("text", "PARK ROAD", 0.1, SIGN_BLACK, -0.08)],
    [("rect", 0.96, 0.5, SIGN_YEL, 0.0), ("text", "Dargyfeiriad", 0.1, SIGN_BLACK, 0.09), ("text", "Diversion", 0.12, SIGN_BLACK, -0.1)],
    [("rect", 0.96, 0.62, SIGN_WHITE, 0.0), ("rect", 0.96, 0.2, SIGN_RED, 0.21), ("text", "PERYGL  DANGER", 0.1, SIGN_WHITE, 0.21), ("text", "KEEP OUT", 0.13, SIGN_BLACK, -0.08)],
    [("rect", 0.96, 0.3, SIGN_WHITE, 0.0), ("chev", 0.3, SIGN_RED)],
    [("rect", 0.8, 0.8, SIGN_GRN, 0.0), ("text", "ARHOSFA BWS", 0.09, SIGN_WHITE, 0.1), ("text", "BUS STOP", 0.12, SIGN_WHITE, -0.1)],
    [("disc", 0.48, SIGN_RED), ("disc", 0.38, SIGN_BLUE), ("rect", 0.84, 0.09, SIGN_RED, 0.0, 45)],
]
SIGN_NAMES = ["speed20", "speed30", "noentry", "giveway", "roadclosed", "slow", "nothrough", "oneway",
              "street_high", "street_chapel", "street_park", "diversion", "danger", "chevrons", "busstop", "noparking"]


def render_signs(path, cell_px=256):
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x = sc.render.resolution_y = 4 * cell_px
    fb = bpy.data.fonts.load(FONT_B)
    mats = {}
    def emit(col):
        if col in mats:
            return mats[col]
        m = bpy.data.materials.new("e")
        m.use_nodes = True
        nt = m.node_tree
        for n in list(nt.nodes):
            nt.nodes.remove(n)
        o = nt.nodes.new("ShaderNodeOutputMaterial")
        e = nt.nodes.new("ShaderNodeEmission")
        e.inputs["Color"].default_value = (*col, 1)
        nt.links.new(e.outputs[0], o.inputs[0])
        mats[col] = m
        return m
    for i, shapes in enumerate(SIGNS):
        cx, cy = (i % 4) + 0.5, -((i // 4) + 0.5)
        for z, sh in enumerate(shapes):
            zz = 0.01 * z
            kind = sh[0]
            if kind == "disc":
                bpy.ops.mesh.primitive_circle_add(vertices=96, radius=sh[1], fill_type='NGON', location=(cx, cy, zz))
                col = sh[2]
            elif kind == "tri":
                bpy.ops.mesh.primitive_circle_add(vertices=3, radius=sh[1], fill_type='NGON', location=(cx, cy + (0.08 if sh[2] == 180 else -0.08), zz),
                                                  rotation=(0, 0, math.radians(sh[2])))   # first vertex up; 180 points it down
                col = sh[3]
            elif kind == "rect":
                bpy.ops.mesh.primitive_plane_add(size=1, location=(cx, cy + sh[4], zz), rotation=(0, 0, math.radians(sh[5]) if len(sh) > 5 else 0))
                bpy.context.active_object.scale = (sh[1], sh[2], 1)
                col = sh[3]
            elif kind == "arrow":
                bpy.ops.mesh.primitive_circle_add(vertices=3, radius=sh[1], fill_type='NGON', location=(cx + sh[3], cy, zz), rotation=(0, 0, math.radians(-90)))
                col = sh[2]
            elif kind == "chev":
                for k in range(3):
                    for sgn in (-1, 1):
                        bpy.ops.mesh.primitive_plane_add(size=1, location=(cx - 0.28 + k * 0.28, cy + sgn * 0.065, zz), rotation=(0, 0, math.radians(-sgn * 35)))
                        bpy.context.active_object.scale = (0.06, 0.2, 1)
                        bpy.context.active_object.data.materials.append(emit(sh[2]))
                continue
            else:  # text
                cu = bpy.data.curves.new("t", 'FONT')
                cu.body = sh[1]
                cu.font = fb
                cu.size = sh[2]
                cu.align_x = 'CENTER'
                cu.align_y = 'CENTER'
                ob = bpy.data.objects.new("t", cu)
                sc.collection.objects.link(ob)
                ob.location = (cx, cy + sh[4], zz)
                cu.materials.append(emit(sh[3]))
                continue
            bpy.context.active_object.data.materials.append(emit(col))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 4
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.location = (2, -2, 5)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("signs", path)


def road_words(path):
    """'ARAF' over 'SLOW' as white road paint (Welsh first), letters drawn 2.5 times taller than wide as the
    Traffic Signs Manual elongates them for drivers. One 512 x 256 strip, transparent around the paint."""
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = 1024, 512
    fb = bpy.data.fonts.load(FONT_B)
    m = bpy.data.materials.new("paint")
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    o = nt.nodes.new("ShaderNodeOutputMaterial")
    e = nt.nodes.new("ShaderNodeEmission")
    e.inputs["Color"].default_value = (0.86, 0.86, 0.84, 1)
    nt.links.new(e.outputs[0], o.inputs[0])
    # the decal's up points along the traffic, so the lower word is the one a driver reaches first: ARAF (Welsh first)
    for word, y in (("SLOW", 0.5), ("ARAF", -0.5)):
        cu = bpy.data.curves.new("t", 'FONT')
        cu.body = word
        cu.font = fb
        cu.size = 0.9
        cu.align_x = 'CENTER'
        cu.align_y = 'CENTER'
        ob = bpy.data.objects.new("t", cu)
        sc.collection.objects.link(ob)
        ob.location = (0, y, 0)
        ob.scale = (1.6, 0.9, 1)
        cu.materials.append(m)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 4.0
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.location = (0, 0, 5)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    w, h = img.size
    arr = np.array(img.pixels[:], np.float32).reshape(h, w, 4)[::-1]
    bpy.data.images.remove(img)
    os.remove(path)
    # crop to the paint and stretch it over the whole strip (Blender's text size left it small and off-centre)
    ys, xs = np.nonzero(arr[..., 3] > 0.05)
    y0, y1, x0, x1 = max(0, ys.min() - 6), min(h, ys.max() + 7), max(0, xs.min() - 6), min(w, xs.max() + 7)
    crop = arr[y0:y1, x0:x1]
    ry = (np.arange(256) * crop.shape[0] / 256).astype(int)
    rx = (np.arange(512) * crop.shape[1] / 512).astype(int)
    out = crop[ry][:, rx].copy()
    # paint wears: break the letters up a little where tyres ran over them
    wear = fbm(512, 5, 6, 77)[:256, :512]
    out[..., 3] *= np.clip(0.55 + wear * 0.9, 0, 1)
    out[..., :3] = 0.86
    return out


def tape():
    """Police cordon tape: 1024 x 64, blue/white diagonal bands with POLICE, tiling along u."""
    W, H = 1024, 64
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)
    band = ((x + y) // 48) % 2
    col = np.where(band[..., None] > 0, np.array([0.9, 0.9, 0.88]), np.array([0.06, 0.16, 0.5]))
    a = np.ones((H, W), np.float32)
    return rgba(col, a)


def main():
    cut = Atlas("DressCutout")
    # row 0: single leaves; row 1: drifts of leaves for the gutters
    k = 0
    for kind in range(4):
        for c in range(2):
            cut.put(f"leaf_{k}", leaf(kind, LEAF_COLS[(kind * 2 + c) % len(LEAF_COLS)], 100 + k), k, 0)
            k += 1
    for i in range(8):
        cut.put(f"leafdrift_{i}", leaf_drift(150 + i), i, 1)
    # row 2: paper sheets and card
    for i in range(6):
        cut.put(f"paper_{i}", paper(200 + i), i, 2)
    for i in range(2):
        cut.put(f"card_{i}", paper(220 + i, (0.55, 0.43, 0.28), card=True), 6 + i, 2)
    # rows 3-4 (512 px tall cells from the text render, 2 x 2 cells each)
    sheet_path = os.path.join(OUT, "_sheets_render.png")
    arr = render_sheets(SHEETS, sheet_path, cols=4, cell_px=512)
    names = ["news_0", "news_1", "news_2", "news_3", "notice_0", "notice_1", "missing_0", "missing_1",
             "poster_0", "poster_1", "poster_2", "tolet_0", "sign_0", "sign_1", "sign_2", "sign_3"]
    # the 16 sheets go 4 per atlas row of 2x2-cell tiles: rows 3-4 and 5-6 hold 8; the other 8 downsample to 1 cell
    for i, nm in enumerate(names):
        tile = arr[(i // 4) * 512:(i // 4) * 512 + 512, (i % 4) * 512:(i % 4) * 512 + 512]
        if i < 8:
            cut.put(nm, pad_colour(tile), (i % 4) * 2, 3 + (i // 4) * 2, 2, 2)
        else:
            small = tile[::2, ::2]
            cut.put(nm, pad_colour(small), (i - 8), 7)
    os.remove(sheet_path)
    cut.save()

    st = Atlas("DressStains")
    for i in range(4):
        st.put(f"blood_pool_{i}", blood_pool(300 + i), i, 0)
        st.put(f"splatter_{i}", splatter(310 + i), 4 + i, 0)
    for i in range(4):
        st.put(f"drag_{i}", drag_trail(320 + i), (i % 2) * 2, 1 + i // 2, 2, 1)
        st.put(f"smear_{i}", smear(330 + i), 4 + i, 1)
    for i in range(4):
        st.put(f"oil_{i}", stain(340 + i, (0.03, 0.03, 0.035), 0.75, ring=True), 4 + i, 2)
    for i in range(2):
        st.put(f"scorch_{i}", stain(350 + i, (0.02, 0.018, 0.016), 0.92, spread=0.7), 4 + i, 3)
    # road words (white paint), two cells wide in the free part of row 3
    st.put("roadword_araf", road_words(os.path.join(OUT, "_roadword.png")), 0, 3, 2, 1)
    for i in range(6):
        st.put(f"mud_{i}", stain(360 + i, (0.18, 0.14, 0.09), 0.7), i, 4) if i < 6 else None
    for i in range(4):
        st.put(f"crack_{i}", cracks(370 + i), i, 5)
        st.put(f"patch_{i}", patch(380 + i), 4 + i, 5)
        st.put(f"puddle_{i}", puddle(390 + i), i, 6)
        st.put(f"mulch_{i}", mulch(400 + i), 4 + i, 6)
    for i in range(4):
        st.put(f"glass_{i}", glass(410 + i), i, 7)
        st.put(f"litter_{i}", butts(420 + i), 4 + i, 7)
    st.save()
    # review copies: each atlas over a pavement grey, so alpha shapes can be judged by eye (not used by the game)
    for at in (cut, st):
        a = at.img[..., 3:4]
        bg = np.full_like(at.img[..., :3], 0.42)
        prev = np.concatenate([at.img[..., :3] * a + bg * (1 - a), np.ones_like(a)], axis=2)
        save(prev[::2, ::2], os.path.join(OUT, "_review_" + at.name + ".png"))
    save(tape(), os.path.join(OUT, "PoliceTape.png"))
    render_signs(os.path.join(OUT, "Signs.png"))
    with open(os.path.join(OUT, "cells.json"), "w", encoding="utf-8") as f:
        json.dump({"cutout": [dict(name=k, rect=v) for k, v in cut.cells.items()],
                   "stains": [dict(name=k, rect=v) for k, v in st.cells.items()]}, f, indent=1)
    print("ATLAS done", len(cut.cells), len(st.cells))


main()
