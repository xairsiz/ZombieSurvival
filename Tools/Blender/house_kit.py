# Dead Valley building kit (rework 2, MAP007): the detailed pieces a Welsh terraced street, a high street, a chapel and
# a pub are made of, generated in Blender from code so a dimension change is a re-run, not a remodel.
#
# What it makes (all in metres, Blender front = -Y, which the FBX settings turn into Unity +Z):
#   windows   timber sash (1-over-1, 2-over-2, 6-over-6), white uPVC casement, broken sash, in five base sizes
#   doors     four-panel timber door, uPVC door, glazed shop door, chapel double door, door frames with fanlights
#   roof      chimney pots (three shapes), half-round ridge tile, slate-hung lead flashing
#   rainwater half-round gutter, bracket, downpipe, pipe bracket, swan neck, shoe, rainwater head
#   mouldings cornice (three profiles), shopfront console bracket, plinth cap
#   chapel    column shaft, attic base, simplified Corinthian capital, round-headed window, arch surround, octagonal
#             steeple, finial, spearhead railing panel
#   street    satellite dish, burglar alarm box, TV aerial, roller shutter, shutter box, pub sign bracket, boards
#
# Every piece is split into one object per surface ("<Piece>__<surface>", surface = paint, glass, metal, stone...):
# the game's world shader picks a photo texture per surface, and the building generator (Editor/Buildings/HouseKit.cs)
# names the parts after the surface so the mesh merge can tag them. Pieces with a far version also export
# "<Piece>_lod1__<surface>". Each object sits at the origin, unparented, with its pivot where HouseKit.cs expects it
# (documented per piece below), so Blender's "apply transform" on export cannot move anything.
#
# Usage: blender -b --factory-startup -P house_kit.py -- <out.fbx> [contact_sheet.png]
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "_Project", "Art", "Rework2", "buildings", "DV_BuildingKit.fbx"))
SHEET = argv[1] if len(argv) > 1 else None

SURFACES = ["paint", "glass", "metal", "brass", "upvc", "stone", "terracotta", "ridge", "lead", "planks", "iron", "dark", "alu", "plastic"]
PREVIEW_COL = {
    "paint": (0.82, 0.8, 0.74), "glass": (0.05, 0.07, 0.08), "metal": (0.08, 0.08, 0.09), "brass": (0.6, 0.48, 0.2),
    "upvc": (0.88, 0.88, 0.86), "stone": (0.62, 0.6, 0.56), "terracotta": (0.55, 0.28, 0.18), "ridge": (0.25, 0.25, 0.27),
    "lead": (0.32, 0.34, 0.36), "planks": (0.5, 0.4, 0.28), "iron": (0.06, 0.06, 0.065), "dark": (0.02, 0.02, 0.02),
    "alu": (0.6, 0.62, 0.64), "plastic": (0.85, 0.85, 0.83),
}
BEV = 0.005      # joinery chamfer
SBEV = 0.012     # stone chamfer


# ================================================================================================ geometry helpers
class Piece:
    """One kit piece: a bmesh per surface."""
    def __init__(self, name):
        self.name = name
        self.bms = {}

    def bm(self, surface):
        if surface not in SURFACES:
            raise ValueError(surface)
        if surface not in self.bms:
            self.bms[surface] = bmesh.new()
        return self.bms[surface]


def box(p, surface, c, s, bevel=BEV, rot=None, segs=1):
    """Axis box centred at c, size s, optional rotation matrix (3x3 or 4x4) about c, chamfered edges."""
    bm = p.bm(surface)
    res = bmesh.ops.create_cube(bm, size=1.0)
    vs = res["verts"]
    R = rot.to_4x4() if rot is not None else Matrix.Identity(4)
    for v in vs:
        q = Vector((v.co.x * s[0], v.co.y * s[1], v.co.z * s[2]))
        v.co = (R @ q.to_4d()).to_3d() + Vector(c)
    if bevel > 0:
        b = min(bevel, min(s) * 0.3)
        es = list({e for v in vs for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=es, offset=b, segments=segs, affect='EDGES', profile=0.5, clamp_overlap=True)
    return vs


def span(p, surface, a, b, w, d, bevel=BEV):
    """A bar of section w x d (w across in the bar's plane, d in depth along y) from point a to point b in the XZ plane."""
    a = Vector(a); b = Vector(b)
    mid = (a + b) * 0.5
    L = (b - a).length
    ang = math.atan2(b.z - a.z, b.x - a.x)
    R = Matrix.Rotation(-ang, 3, 'Y')    # rotate about Y: x axis towards (b - a) in XZ
    box(p, surface, mid, (L, d, w), bevel, R)


def lathe(p, surface, prof, segs, c=(0, 0, 0), cap_top=True, cap_bottom=True):
    """Surface of revolution about Z from a profile [(r, z), ...] (bottom to top)."""
    bm = p.bm(surface)
    rings = []
    for (r, z) in prof:
        ring = []
        for i in range(segs):
            a = 2 * math.pi * i / segs
            ring.append(bm.verts.new((c[0] + r * math.cos(a), c[1] + r * math.sin(a), c[2] + z)))
        rings.append(ring)
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(segs):
            j = (i + 1) % segs
            try:
                bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            except ValueError:
                pass
    if cap_bottom and prof[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top and prof[-1][0] > 1e-4:
        bm.faces.new(rings[-1])
    return rings


def extrude_profile(p, surface, prof, x0, x1, closed=True):
    """Prism along X from x0 to x1 with the cross-section prof [(y, z), ...] (counter-clockwise seen from +X)."""
    bm = p.bm(surface)
    a = [bm.verts.new((x0, y, z)) for (y, z) in prof]
    b = [bm.verts.new((x1, y, z)) for (y, z) in prof]
    n = len(prof)
    for i in range(n if closed else n - 1):
        j = (i + 1) % n
        bm.faces.new((a[i], a[j], b[j], b[i]))
    if closed:
        bm.faces.new(list(reversed(a)))
        bm.faces.new(b)


def cyl(p, surface, c, r, h, segs=12, axis='Z', r2=None):
    bm = p.bm(surface)
    r2 = r if r2 is None else r2
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r2, depth=h)
    M = Matrix.Identity(4)
    if axis == 'X':
        M = Matrix.Rotation(math.pi / 2, 4, 'Y')
    elif axis == 'Y':
        M = Matrix.Rotation(math.pi / 2, 4, 'X')
    for v in res["verts"]:
        v.co = (M @ v.co.to_4d()).to_3d() + Vector(c)


def arc_points(cx, cz, r, a0, a1, n):
    return [(cx + r * math.cos(a0 + (a1 - a0) * i / n), cz + r * math.sin(a0 + (a1 - a0) * i / n)) for i in range(n + 1)]


def ring_xz(p, surface, pts_outer, pts_inner, y0, y1):
    """A band between two polylines in the XZ plane (same point count), extruded from y0 to y1 (an arched frame)."""
    bm = p.bm(surface)
    n = len(pts_outer)
    of = [bm.verts.new((x, y0, z)) for (x, z) in pts_outer]
    ob = [bm.verts.new((x, y1, z)) for (x, z) in pts_outer]
    inf = [bm.verts.new((x, y0, z)) for (x, z) in pts_inner]
    inb = [bm.verts.new((x, y1, z)) for (x, z) in pts_inner]
    for i in range(n - 1):
        bm.faces.new((of[i], of[i + 1], inf[i + 1], inf[i]))      # front
        bm.faces.new((ob[i + 1], ob[i], inb[i], inb[i + 1]))      # back
        bm.faces.new((of[i + 1], of[i], ob[i], ob[i + 1]))        # outer edge
        bm.faces.new((inf[i], inf[i + 1], inb[i + 1], inb[i]))    # inner edge
    bm.faces.new((of[0], inf[0], inb[0], ob[0]))
    bm.faces.new((of[-1], ob[-1], inb[-1], inf[-1]))


def slab_poly(p, surface, pts, y0, y1):
    """A thin closed solid: the polygon pts (XZ, convex or star-shaped about its first point's fan) between y0 and y1.
    Closed so the face-normal pass can orient it (flat open faces come out at random)."""
    bm = p.bm(surface)
    f = [bm.verts.new((x, y0, z)) for (x, z) in pts]
    b = [bm.verts.new((x, y1, z)) for (x, z) in pts]
    n = len(pts)
    bm.faces.new(f)
    bm.faces.new(list(reversed(b)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((f[j], f[i], b[i], b[j]))


def fan_xz(p, surface, pts, centre, y):
    """Glass in an arch head at depth y: the polygon of pts closed through centre, 6 mm thick."""
    slab_poly(p, surface, [centre] + list(pts), y - 0.003, y + 0.003)


# ================================================================================================ windows
# Pivot: bottom-centre of the masonry opening, at the outer face of the frame; the unit runs into the wall (+Y).
WINDOW_SIZES = {"G": (0.95, 1.55), "F": (0.95, 1.35), "S": (0.75, 1.05), "W": (1.25, 1.5), "N": (0.55, 1.5)}


def sash_window(name, W, H, bars, lod, broken=False, seed=0):
    p = Piece(name)
    rnd = random.Random(seed)
    fw, fd = 0.06, 0.11
    bev = BEV if lod == 0 else 0
    # box frame: jambs, head, timber sub-sill (stone sill is the wall's)
    box(p, "paint", (-W / 2 + fw / 2, fd / 2, H / 2), (fw, fd, H), bev)
    box(p, "paint", (W / 2 - fw / 2, fd / 2, H / 2), (fw, fd, H), bev)
    box(p, "paint", (0, fd / 2, H - fw / 2), (W - 2 * fw + 0.002, fd, fw), bev)
    box(p, "paint", (0, fd / 2 - 0.015, 0.025), (W + 0.02, fd + 0.03, 0.05), bev)
    x0, x1 = -W / 2 + fw, W / 2 - fw
    z0, z1 = 0.05, H - fw
    iw = x1 - x0
    zm = (z0 + z1) / 2
    sw = 0.045 if lod == 0 else 0.05
    panes = []
    for upper in (True, False):
        y0, y1 = (0.012, 0.05) if upper else (0.056, 0.094)
        yc, yd = (y0 + y1) / 2, y1 - y0
        zb, zt = (zm - 0.017, z1) if upper else (z0, zm + 0.017)
        # the sashes are square-edged (a chamfer on members this thin is under a pixel past 2 m; the box frame keeps it)
        box(p, "paint", (x0 + sw / 2, yc, (zb + zt) / 2), (sw, yd, zt - zb), 0)
        box(p, "paint", (x1 - sw / 2, yc, (zb + zt) / 2), (sw, yd, zt - zb), 0)
        top_h = 0.045 if upper else 0.035
        bot_h = 0.035 if upper else 0.075
        box(p, "paint", (0, yc, zt - top_h / 2), (iw - 2 * sw + 0.002, yd, top_h), 0)
        box(p, "paint", (0, yc, zb + bot_h / 2), (iw - 2 * sw + 0.002, yd, bot_h), 0)
        if upper and lod == 0:
            # horns: the upper sash's stiles run on below the meeting rail, shaped
            for sx in (-1, 1):
                box(p, "paint", (sx * (iw / 2 - sw / 2), yc, zb - 0.04), (sw * 0.8, yd * 0.8, 0.08), 0)
        gx0, gx1 = x0 + sw, x1 - sw
        gz0, gz1 = zb + bot_h, zt - top_h
        cols = {1: 1, 2: 2, 3: 3}[bars]
        rows = 2 if bars == 3 else 1
        bw = 0.022
        for c in range(1, cols):
            x = gx0 + (gx1 - gx0) * c / cols
            box(p, "paint", (x, yc, (gz0 + gz1) / 2), (bw, yd * 0.7, gz1 - gz0 + 0.002), 0)
        for r in range(1, rows):
            z = gz0 + (gz1 - gz0) * r / rows
            box(p, "paint", (0, yc, z), (gx1 - gx0 + 0.002, yd * 0.7, bw), 0)
        for c in range(cols):
            for r in range(rows):
                px0 = gx0 + (gx1 - gx0) * c / cols + (bw / 2 if c > 0 else 0)
                px1 = gx0 + (gx1 - gx0) * (c + 1) / cols - (bw / 2 if c < cols - 1 else 0)
                pz0 = gz0 + (gz1 - gz0) * r / rows + (bw / 2 if r > 0 else 0)
                pz1 = gz0 + (gz1 - gz0) * (r + 1) / rows - (bw / 2 if r < rows - 1 else 0)
                panes.append((px0, px1, pz0, pz1, yc))
    for i, (px0, px1, pz0, pz1, yc) in enumerate(panes):
        if broken and rnd.random() < 0.6:
            # a shattered pane: jagged shards left in two corners
            # small jagged remnants in two corners (the first, half-pane triangles read as black wedges: lead review)
            for (cx, cz, sx, sz) in ((px0, pz1, 1, -1), (px1, pz0, -1, 1)):
                a = (px1 - px0) * rnd.uniform(0.14, 0.3)
                b = (pz1 - pz0) * rnd.uniform(0.1, 0.24)
                pts = [(cx, cz), (cx + sx * a, cz), (cx + sx * a * 0.45, cz + sz * b * 0.35), (cx + sx * a * 0.2, cz + sz * b * 0.8), (cx, cz + sz * b)]
                if sx * sz > 0:
                    pts.reverse()
                slab_poly(p, "glass", [pts[0], pts[1], pts[2]], yc - 0.003, yc + 0.003)
                slab_poly(p, "glass", [pts[0], pts[2], pts[3], pts[4]], yc - 0.003, yc + 0.003)
            continue
        box(p, "glass", ((px0 + px1) / 2, yc, (pz0 + pz1) / 2), (px1 - px0 + 0.004, 0.006, pz1 - pz0 + 0.004), 0)
    return p


def upvc_window(name, W, H, lod):
    p = Piece(name)
    fw, fd = 0.068, 0.07
    bev = 0.004 if lod == 0 else 0
    box(p, "upvc", (-W / 2 + fw / 2, fd / 2, H / 2), (fw, fd, H), bev)
    box(p, "upvc", (W / 2 - fw / 2, fd / 2, H / 2), (fw, fd, H), bev)
    box(p, "upvc", (0, fd / 2, H - fw / 2), (W - 2 * fw, fd, fw), bev)
    box(p, "upvc", (0, fd / 2, fw / 2), (W - 2 * fw, fd, fw), bev)
    zt = H * 0.72
    box(p, "upvc", (0, fd / 2, zt), (W - 2 * fw, fd, 0.06), bev)           # transom: top light above
    box(p, "upvc", (0, fd / 2, (fw + zt) / 2), (0.06, fd, zt - fw), bev)     # mullion
    # the opening casement (left): its own sash frame standing 1 cm proud
    cx0, cx1 = -W / 2 + fw, -0.03
    cz0, cz1 = fw, zt - 0.03
    sw = 0.055
    if lod == 0:
        box(p, "upvc", (cx0 + sw / 2, -0.008, (cz0 + cz1) / 2), (sw, 0.03, cz1 - cz0), bev)
        box(p, "upvc", (cx1 - sw / 2, -0.008, (cz0 + cz1) / 2), (sw, 0.03, cz1 - cz0), bev)
        box(p, "upvc", ((cx0 + cx1) / 2, -0.008, cz0 + sw / 2), (cx1 - cx0, 0.03, sw), bev)
        box(p, "upvc", ((cx0 + cx1) / 2, -0.008, cz1 - sw / 2), (cx1 - cx0, 0.03, sw), bev)
        box(p, "plastic", (cx1 - 0.04, -0.035, (cz0 + cz1) / 2), (0.025, 0.03, 0.12), 0.003)     # handle
    gy = fd * 0.5
    box(p, "glass", ((cx0 + cx1) / 2, gy, (cz0 + cz1) / 2), (cx1 - cx0 - 0.02, 0.006, cz1 - cz0 - 0.02), 0)
    box(p, "glass", ((0.03 + W / 2 - fw) / 2, gy, (fw + zt) / 2), (W / 2 - fw - 0.03, 0.006, zt - fw - 0.03), 0)
    box(p, "glass", (0, gy, (zt + H - fw) / 2), (W - 2 * fw, 0.006, H - fw - zt - 0.03), 0)
    return p


def boards(name, W, H, seed):
    """Plywood and planks nailed over an opening; pivot bottom-centre of the opening at the wall face, boards in -Y."""
    p = Piece(name)
    rnd = random.Random(seed)
    if seed % 3 == 0:
        # one sheet of ply, a little bigger than the opening, with a sprayed cross later (decals)
        box(p, "planks", (0, -0.012, H / 2), (W + 0.12, 0.018, H + 0.1), 0.004, Matrix.Rotation(math.radians(rnd.uniform(-1.5, 1.5)), 3, 'Y'))
    else:
        n = max(3, int(H / 0.26))
        for i in range(n):
            z = 0.1 + (H - 0.2) * i / (n - 1)
            ang = math.radians(rnd.uniform(-9, 9))
            box(p, "planks", (rnd.uniform(-0.03, 0.03), -0.016 - 0.004 * (i % 2), z), (W + rnd.uniform(0.15, 0.3), 0.024, rnd.uniform(0.15, 0.2)), 0.004, Matrix.Rotation(ang, 3, 'Y'))
    return p


# ================================================================================================ doors
# Leaf pivot: bottom-centre of the leaf at its outer face; leaf runs into +Y. Frames: bottom-centre of the opening.
def door_panel4(name, lod, W=0.86, H=2.04):
    p = Piece(name)
    t = 0.045
    bev = BEV if lod == 0 else 0
    st, tr, lr, br, mu = 0.11, 0.11, 0.2, 0.22, 0.1
    # stiles and rails (the frame of the leaf)
    box(p, "paint", (-W / 2 + st / 2, t / 2, H / 2), (st, t, H), bev)
    box(p, "paint", (W / 2 - st / 2, t / 2, H / 2), (st, t, H), bev)
    box(p, "paint", (0, t / 2, H - tr / 2), (W - 2 * st, t, tr), bev)
    zl = 0.98
    box(p, "paint", (0, t / 2, zl), (W - 2 * st, t, lr), bev)
    box(p, "paint", (0, t / 2, br / 2), (W - 2 * st, t, br), bev)
    box(p, "paint", (0, t / 2, (br + zl - lr / 2) / 2), (mu, t, zl - lr / 2 - br), bev)
    box(p, "paint", (0, t / 2, (zl + lr / 2 + H - tr) / 2), (mu, t, H - tr - zl - lr / 2), bev)
    # four sunk panels with raised fields
    for (z0, z1) in ((br, zl - lr / 2), (zl + lr / 2, H - tr)):
        for sx in (-1, 1):
            x0 = sx * mu / 2; x1 = sx * (W / 2 - st)
            cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
            pw, ph = abs(x1 - x0), z1 - z0
            box(p, "paint", (cx, t / 2 + 0.008, cz), (pw + 0.002, t - 0.016, ph + 0.002), 0)
            if lod == 0:
                box(p, "paint", (cx, t / 2 - 0.002, cz), (pw - 0.08, t - 0.026, ph - 0.08), 0.012)
    if lod == 0:
        box(p, "brass", (0, -0.004, zl), (0.26, 0.012, 0.065), 0.003)                       # letterbox
        cyl(p, "brass", (W / 2 - st / 2, -0.02, zl + 0.02), 0.028, 0.04, 10, 'Y')             # knob
        box(p, "brass", (W / 2 - st / 2, -0.004, zl - 0.08), (0.035, 0.01, 0.07), 0.002)      # keyhole plate
    return p


def door_upvc(name, lod, W=0.86, H=2.04):
    p = Piece(name)
    t = 0.06
    bev = 0.004 if lod == 0 else 0
    box(p, "upvc", (0, t / 2, H * 0.28), (W, t, H * 0.56), bev)
    fw = 0.1
    box(p, "upvc", (-W / 2 + fw / 2, t / 2, H * 0.78), (fw, t, H * 0.44), bev)
    box(p, "upvc", (W / 2 - fw / 2, t / 2, H * 0.78), (fw, t, H * 0.44), bev)
    box(p, "upvc", (0, t / 2, H - fw / 2), (W - 2 * fw, t, fw), bev)
    box(p, "glass", (0, t / 2, (H * 0.56 + H - fw) / 2), (W - 2 * fw + 0.004, 0.008, H - fw - H * 0.56 + 0.004), 0)
    if lod == 0:
        for z in (0.25, 0.62):     # two sunk panel lines in the plastic
            box(p, "upvc", (0, -0.002, z), (W - 0.2, 0.006, 0.28), 0.003)
        box(p, "alu", (W / 2 - 0.1, -0.035, 1.0), (0.02, 0.035, 0.18), 0.004)
        box(p, "alu", (0, -0.004, 0.8), (0.25, 0.01, 0.05), 0.002)
    return p


def door_shop(name, lod, W=0.92, H=2.1):
    p = Piece(name)
    t = 0.05
    fw = 0.07
    bev = 0.003 if lod == 0 else 0
    box(p, "alu", (-W / 2 + fw / 2, t / 2, H / 2), (fw, t, H), bev)
    box(p, "alu", (W / 2 - fw / 2, t / 2, H / 2), (fw, t, H), bev)
    box(p, "alu", (0, t / 2, H - fw / 2), (W - 2 * fw, t, fw), bev)
    box(p, "alu", (0, t / 2, 0.14), (W - 2 * fw, t, 0.28), bev)          # kick plate
    box(p, "glass", (0, t / 2, (0.28 + H - fw) / 2), (W - 2 * fw + 0.004, 0.008, H - fw - 0.28 + 0.004), 0)
    if lod == 0:
        box(p, "alu", (-W / 2 + 0.16, -0.05, 1.05), (0.025, 0.025, 0.7), 0.006)   # pull bar
    return p


def door_frame(name, W, lod, fan=0.36, H=2.04):
    """Timber lining and fanlight for an opening W wide: jambs, transom, fanlight glass, head. Pivot bottom-centre of the
    opening at the outer face of the lining (lining runs into +Y)."""
    p = Piece(name)
    fw, fd = 0.055, 0.12
    bev = BEV if lod == 0 else 0
    Ht = H + 0.07 + fan + fw
    box(p, "paint", (-W / 2 + fw / 2, fd / 2, Ht / 2), (fw, fd, Ht), bev)
    box(p, "paint", (W / 2 - fw / 2, fd / 2, Ht / 2), (fw, fd, Ht), bev)
    box(p, "paint", (0, fd / 2, Ht - fw / 2), (W - 2 * fw, fd, fw), bev)
    box(p, "paint", (0, fd / 2, H + 0.035), (W - 2 * fw, fd, 0.07), bev)         # transom
    zf0, zf1 = H + 0.07, Ht - fw
    box(p, "glass", (0, fd * 0.5, (zf0 + zf1) / 2), (W - 2 * fw + 0.004, 0.006, zf1 - zf0 + 0.004), 0)
    if lod == 0:
        # a few glazing bars in the fanlight (rectangular Victorian fanlight with margin lights)
        for x in (-(W / 2 - fw) + 0.12, (W / 2 - fw) - 0.12):
            box(p, "paint", (x, fd * 0.5, (zf0 + zf1) / 2), (0.02, 0.03, zf1 - zf0), 0.002)
    return p


def chapel_door(name, lod, W=1.9, H=2.9):
    """Pair of tall boarded-and-panelled chapel doors under a round head (pivot bottom-centre, leaves in +Y)."""
    p = Piece(name)
    t = 0.06
    bev = BEV if lod == 0 else 0
    hw = W / 2
    zs = H - hw   # springing of the semicircular head
    for sx in (-1, 1):
        x0, x1 = sx * 0.006, sx * (hw - 0.0)
        cx = (x0 + x1) / 2
        lw = abs(x1 - x0)
        box(p, "paint", (cx, t / 2, zs / 2), (lw, t, zs), bev)
        if lod == 0:
            for (z0, z1) in ((0.25, zs * 0.45), (zs * 0.5, zs - 0.15)):
                box(p, "paint", (cx, -0.006, (z0 + z1) / 2), (lw - 0.22, 0.014, z1 - z0), 0.01)
            box(p, "iron", (cx - sx * (lw / 2 - 0.12), -0.02, zs * 0.48), (0.03, 0.03, 0.3), 0.004)
    # the head: a semicircular timber fanlight with radiating bars
    n = 16 if lod == 0 else 8
    outer = arc_points(0, zs, hw, 0, math.pi, n)
    inner = arc_points(0, zs, hw - 0.07, 0, math.pi, n)
    ring_xz(p, "paint", outer, inner, 0.0, t)
    box(p, "paint", (0, t / 2, zs + 0.03), (W, t, 0.06), bev)
    fan_xz(p, "glass", inner, (0, zs + 0.06), t / 2)
    if lod == 0:
        for k in range(1, 4):
            a = math.pi * k / 4
            span(p, "paint", (0, 0, zs + 0.06), (math.cos(a) * (hw - 0.07), 0, zs + math.sin(a) * (hw - 0.07)), 0.025, t * 0.6, 0.002)
    return p


# ================================================================================================ roofs and rainwater
def chimney_pot(name, kind, lod):
    """Pivot: centre of the base. Clay pots: plain tall, short crown, and a pot with a bird guard."""
    p = Piece(name)
    segs = 16 if lod == 0 else 8
    if kind == "a":
        prof = [(0.17, 0), (0.17, 0.04), (0.15, 0.07), (0.125, 0.62), (0.14, 0.64), (0.155, 0.68), (0.15, 0.72), (0.118, 0.73)]
    elif kind == "b":
        prof = [(0.18, 0), (0.18, 0.05), (0.16, 0.08), (0.14, 0.32), (0.17, 0.36), (0.19, 0.4), (0.19, 0.45), (0.13, 0.46)]
    else:
        prof = [(0.16, 0), (0.16, 0.04), (0.14, 0.07), (0.125, 0.52), (0.14, 0.55), (0.14, 0.58), (0.11, 0.59)]
    lathe(p, "terracotta", prof, segs, cap_top=False)
    # the dark flue: a sooty disc just inside the rim stops the eye seeing through the open top
    cyl(p, "dark", (0, 0, prof[-1][1] - 0.035), prof[-1][0] + 0.004, 0.01, segs)
    if kind == "c" and lod == 0:
        # galvanised bird guard: a cage cap
        top = prof[-1][1]
        lathe(p, "metal", [(0.14, top), (0.15, top + 0.02), (0.15, top + 0.12), (0.06, top + 0.17), (0.0, top + 0.18)], 10)
    return p


def ridge_tile(name, lod, L=0.45):
    """Half-round clay ridge tile along X (pivot: centre at the ridge apex)."""
    p = Piece(name)
    segs = 7 if lod == 0 else 4
    r = 0.13
    prof = []
    for i in range(segs + 1):
        a = math.pi * i / segs
        prof.append((r * math.cos(a), r * 0.62 * math.sin(a) - 0.02))
    inner = [(y * 0.82, z * 0.82 - 0.01) for (y, z) in reversed(prof)]
    extrude_profile(p, "ridge", prof + inner, -L / 2 + 0.004, L / 2 - 0.004)
    if lod == 0:
        # mortar bed under the tile, showing at the ends
        extrude_profile(p, "stone", [(-r * 0.9, -0.035), (r * 0.9, -0.035), (r * 0.6, 0.0), (-r * 0.6, 0.0)], -L / 2, L / 2)
    return p


def gutter(name, lod, L=1.0):
    """Half-round 115 mm gutter along +X from 0 to L; pivot at its back top edge (the wall or fascia line)."""
    p = Piece(name)
    r = 0.0575
    segs = 10 if lod == 0 else 5
    prof = [(0.0, 0.0)]
    for i in range(segs + 1):
        a = math.pi * i / segs                 # back (y=0) round the bottom to the front lip (y=-2r)
        prof.append((-r + r * math.cos(a), -r * math.sin(a)))
    prof.append((-2 * r - 0.008, 0.004))         # beaded front lip
    prof.append((-2 * r + 0.006, 0.006))
    prof.append((-0.004, 0.0))
    extrude_profile(p, "metal", list(reversed(prof)), 0.0, L)
    return p


def gutter_bracket(name):
    p = Piece(name)
    r = 0.062
    pts = arc_points(-0.0575, 0.0, r, math.pi, 2 * math.pi, 4)
    inner = arc_points(-0.0575, 0.0, r - 0.006, math.pi, 2 * math.pi, 4)
    ring_xz_y = [(y, z) for (y, z) in pts]
    # build in the YZ plane: reuse ring_xz with x<->y swapped by a rotation afterwards
    q = Piece("_tmp")
    ring_xz(q, "metal", ring_xz_y, inner, -0.012, 0.012)
    bm = q.bm("metal")
    for v in bm.verts:
        x, y, z = v.co
        v.co = (y, x, z)
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    p.bms["metal"] = bm
    box(p, "metal", (0, 0.02, -0.02), (0.025, 0.04, 0.012), 0)     # strap to the fascia
    return p


def downpipe(name, lod, L=1.0):
    """68 mm round downpipe along +Z from 0 to L, centred on the axis; pivot bottom centre."""
    p = Piece(name)
    segs = 10 if lod == 0 else 6
    cyl(p, "metal", (0, 0, L / 2), 0.034, L, segs)
    if lod == 0:
        cyl(p, "metal", (0, 0, L - 0.04), 0.039, 0.08, segs)          # socket
    return p


def pipe_bracket(name):
    """Ear bracket: a ring round the pipe with two lugs against the wall (the wall is +Y of the pipe axis)."""
    p = Piece(name)
    lathe(p, "metal", [(0.04, -0.02), (0.042, -0.015), (0.042, 0.015), (0.04, 0.02)], 8, cap_top=False, cap_bottom=False)
    for sx in (-1, 1):
        box(p, "metal", (sx * 0.055, 0.03, 0), (0.035, 0.012, 0.045), 0)
    return p


def pipe_shoe(name):
    """The kick-out at the foot of the pipe: a short bend throwing water forward (-Y), pivot top centre."""
    p = Piece(name)
    bm = p.bm("metal")
    segs = 10
    steps = 5
    R = 0.1
    rings = []
    for k in range(steps + 1):
        a = (math.pi / 2) * k / steps * 0.7
        c = Vector((0, -R + R * math.cos(a), -R * math.sin(a)))
        tang = Vector((0, -math.sin(a), -math.cos(a)))
        nrm = Vector((1, 0, 0)); bin_ = tang.cross(nrm).normalized()
        ring = []
        for i in range(segs):
            t = 2 * math.pi * i / segs
            ring.append(bm.verts.new(c + (nrm * math.cos(t) + bin_ * math.sin(t)) * 0.036))
        rings.append(ring)
    for k in range(steps):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]))
    bm.faces.new(rings[-1])
    return p


def swan_neck(name, drop=0.32, out=0.14):
    """Offset from the gutter outlet (out in front of the wall, -Y) down to the pipe on the wall. Pivot: the pipe axis
    at the bottom of the bend; the outlet end is at (0, -out, drop)."""
    p = Piece(name)
    bm = p.bm("metal")
    segs = 10
    n = 10
    rings = []
    for k in range(n + 1):
        t = k / n
        # smooth S: y goes from -out (top) to 0 (bottom)
        s = 0.5 - 0.5 * math.cos(math.pi * t)
        c = Vector((0, -out * (1 - s), drop * (1 - t)))
        dy = -out * (-0.5 * math.pi * math.sin(math.pi * t)) * -1
        tang = Vector((0, out * 0.5 * math.pi * math.sin(math.pi * t), -drop)).normalized()
        side = Vector((1, 0, 0))
        b = tang.cross(side).normalized()
        ring = [bm.verts.new(c + (side * math.cos(2 * math.pi * i / segs) + b * math.sin(2 * math.pi * i / segs)) * 0.034) for i in range(segs)]
        rings.append(ring)
    for k in range(n):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((rings[k][j], rings[k][i], rings[k + 1][i], rings[k + 1][j]))
    return p


def hopper(name):
    """Cast-iron rainwater head (hopper) on the wall, pivot at the back bottom centre (wall face, +Y is the wall)."""
    p = Piece(name)
    bm = p.bm("metal")
    # a flared box: bottom 0.12 x 0.1, top 0.3 x 0.2, 0.28 tall, open top shows dark inside
    b0 = [(-0.06, -0.1, 0.0), (0.06, -0.1, 0.0), (0.06, 0.0, 0.0), (-0.06, 0.0, 0.0)]
    b1 = [(-0.15, -0.2, 0.22), (0.15, -0.2, 0.22), (0.15, 0.0, 0.22), (-0.15, 0.0, 0.22)]
    b2 = [(-0.16, -0.21, 0.28), (0.16, -0.21, 0.28), (0.16, 0.0, 0.28), (-0.16, 0.0, 0.28)]
    rings = [[bm.verts.new(v) for v in r] for r in (b0, b1, b2)]
    for k in range(2):
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[2])
    return p


# ================================================================================================ mouldings
def cornice(name, kind, L=1.0):
    """Moulding along +X from 0 to L. Pivot: the wall face (y = 0) at the moulding's bottom. Front = -Y."""
    p = Piece(name)
    if kind == "big":       # classical cornice: bed mould, corona with drip, cyma recta, weathered top
        prof = [(0, 0), (-0.03, 0.0), (-0.03, 0.04), (-0.06, 0.06), (-0.09, 0.1), (-0.1, 0.12), (-0.24, 0.13), (-0.25, 0.14),
                (-0.25, 0.22), (-0.26, 0.23), (-0.3, 0.27), (-0.32, 0.3), (-0.33, 0.31), (-0.33, 0.33), (-0.31, 0.345), (0, 0.38)]
        surface = "stone"
    elif kind == "shop":    # shopfront cornice over the fascia, lead-flashed top
        prof = [(0, 0), (-0.02, 0.0), (-0.04, 0.02), (-0.06, 0.05), (-0.13, 0.06), (-0.13, 0.11), (-0.15, 0.13), (-0.15, 0.15), (0, 0.17)]
        surface = "paint"
    elif kind == "string":  # string course / sill band
        prof = [(0, 0), (-0.05, 0.0), (-0.06, 0.02), (-0.06, 0.07), (-0.04, 0.1), (0, 0.11)]
        surface = "stone"
    else:                   # eaves bed: small dentil-less eaves cornice of a better terrace
        prof = [(0, 0), (-0.03, 0.01), (-0.06, 0.05), (-0.1, 0.08), (-0.12, 0.12), (0, 0.15)]
        surface = "stone"
    # profile goes counter-clockwise seen from +X: (y, z) from the wall bottom round the front and back on top
    extrude_profile(p, surface, prof, 0.0, L)
    return p


def console(name, lod):
    """Shopfront console bracket (scroll), pivot at the back bottom centre on the wall; 0.62 tall, 0.24 deep."""
    p = Piece(name)
    w = 0.16
    pts = [(0, 0), (-0.06, 0.0), (-0.08, 0.04), (-0.07, 0.12), (-0.09, 0.2), (-0.13, 0.32), (-0.18, 0.42), (-0.22, 0.5), (-0.24, 0.56), (-0.24, 0.62), (0, 0.62)]
    q = Piece("_tmp")
    extrude_profile(q, "paint", pts, -w / 2, w / 2)
    p.bms["paint"] = q.bms["paint"]
    if lod == 0:
        # the scroll's eye and a small drop at the bottom
        cyl(p, "paint", (0, -0.17, 0.47), 0.045, w + 0.02, 10, 'X')
        cyl(p, "paint", (0, -0.06, 0.03), 0.03, w + 0.01, 8, 'X')
        box(p, "paint", (0, -0.13, 0.64), (w + 0.04, 0.27, 0.04), BEV)
    return p


# ================================================================================================ chapel
def column_shaft(name, lod):
    """Unfluted shaft, radius 0.5 at the foot tapering to 0.43 (entasis), 1 m tall; scaled by the generator."""
    p = Piece(name)
    segs = 24 if lod == 0 else 10
    prof = []
    for i in range(9):
        z = i / 8
        r = 0.5 - 0.07 * max(0.0, (z - 0.33) / 0.67) ** 1.6
        prof.append((r, z))
    lathe(p, "stone", prof, segs)
    return p


def column_base(name, lod):
    """Attic base for a shaft of radius 0.5: square plinth, torus, scotia, torus. Pivot at the bottom centre."""
    p = Piece(name)
    segs = 24 if lod == 0 else 10
    box(p, "stone", (0, 0, 0.09), (1.36, 1.36, 0.18), SBEV)
    prof = [(0.64, 0.18), (0.66, 0.22), (0.64, 0.27), (0.58, 0.29), (0.55, 0.33), (0.58, 0.36), (0.57, 0.4), (0.52, 0.42), (0.5, 0.44)]
    lathe(p, "stone", prof, segs, cap_bottom=False)
    return p


def column_capital(name, lod):
    """Simplified Corinthian capital for a shaft of radius 0.43 at the top: a bell wrapped in two rows of leaves,
    corner volutes and a square abacus. Pivot at the bottom centre (top of the shaft)."""
    p = Piece(name)
    segs = 16 if lod == 0 else 10
    lathe(p, "stone", [(0.45, 0.0), (0.47, 0.04), (0.45, 0.06), (0.46, 0.3), (0.52, 0.6), (0.58, 0.72)], segs)
    if lod == 0:
        # two rows of eight leaves (square-edged: the capital is 9 m up), curling out at the tips
        for row, (zb, h, out) in enumerate(((0.06, 0.3, 0.07), (0.22, 0.32, 0.1))):
            n = 8
            for i in range(n):
                a = 2 * math.pi * (i + 0.5 * row) / n
                rr = 0.46 + out * 0.5
                c = Vector((math.cos(a) * rr, math.sin(a) * rr, zb + h / 2))
                R = Matrix.Rotation(a, 3, 'Z') @ Matrix.Rotation(math.radians(-14), 3, 'Y')
                box(p, "stone", c, (0.06, 0.16, h), 0, R)
                tip = Vector((math.cos(a) * (rr + 0.06), math.sin(a) * (rr + 0.06), zb + h - 0.02))
                box(p, "stone", tip, (0.08, 0.1, 0.06), 0, Matrix.Rotation(a, 3, 'Z'))
        for i in range(4):
            a = math.pi / 4 + i * math.pi / 2
            cyl(p, "stone", (math.cos(a) * 0.62, math.sin(a) * 0.62, 0.66), 0.07, 0.12, 8, 'Z')
    # abacus with concave-looking chamfered corners
    box(p, "stone", (0, 0, 0.79), (1.42, 1.42, 0.14), SBEV * 2)
    return p


def arch_window(name, lod, W=1.3, H=3.3):
    """Round-headed chapel window: timber frame and small-pane glazing. Pivot bottom-centre of the opening at the frame's
    outer face; the semicircular head springs at H - W/2."""
    p = Piece(name)
    hw = W / 2
    zs = H - hw
    fw, fd = 0.07, 0.1
    bev = BEV if lod == 0 else 0
    n = 18 if lod == 0 else 8
    box(p, "paint", (-hw + fw / 2, fd / 2, zs / 2), (fw, fd, zs), bev)
    box(p, "paint", (hw - fw / 2, fd / 2, zs / 2), (fw, fd, zs), bev)
    box(p, "paint", (0, fd / 2, fw / 2), (W, fd + 0.02, fw), bev)
    outer = arc_points(0, zs, hw, 0, math.pi, n)
    inner = arc_points(0, zs, hw - fw, 0, math.pi, n)
    ring_xz(p, "paint", outer, inner, 0.0, fd)
    gy = fd * 0.5
    box(p, "glass", (0, gy, (fw + zs) / 2), (W - 2 * fw + 0.004, 0.006, zs - fw + 0.004), 0)
    fan_xz(p, "glass", inner, (0, zs), gy)
    if lod == 0:
        cols, rows = 3, 7
        x0, x1 = -hw + fw, hw - fw
        for c in range(1, cols):
            x = x0 + (x1 - x0) * c / cols
            zt = zs + math.sqrt(max(0.0, (hw - fw) ** 2 - x * x))
            box(p, "paint", (x, gy, (fw + zt) / 2), (0.022, 0.035, zt - fw), 0.002)
        for r in range(1, rows + 1):
            z = fw + (zs - fw) * r / rows
            box(p, "paint", (0, gy, z), (x1 - x0, 0.035, 0.022), 0.002)
        for k in range(1, 4):
            a = math.pi * k / 4
            span(p, "paint", (0, 0, zs), (math.cos(a) * (hw - fw), 0, zs + math.sin(a) * (hw - fw)), 0.022, 0.035, 0.002)
    return p


def arch_surround(name, lod, W=1.3, H=3.3, band=0.2):
    """Dressed-stone architrave round a round-headed opening: jamb blocks, an arch of voussoirs and a keystone.
    Pivot bottom-centre of the opening at the wall face; it stands proud of the wall by 0.06 (-Y)."""
    p = Piece(name)
    hw = W / 2
    zs = H - hw
    n = 13 if lod == 0 else 7
    d = 0.06
    # jambs in alternating block sizes
    z = 0.0
    k = 0
    while z < zs - 0.05:
        h = min(0.34, zs - z)
        wid = band if k % 2 == 0 else band * 0.7
        for sx in (-1, 1):
            box(p, "stone", (sx * (hw + wid / 2), -d / 2, z + h / 2), (wid, d, h - 0.012), 0)
        z += h; k += 1
    for i in range(n):
        a0 = math.pi * i / n; a1 = math.pi * (i + 1) / n
        o = arc_points(0, zs, hw + band, a0, a1, 2)
        inn = arc_points(0, zs, hw, a0, a1, 2)
        q = Piece("_tmp")
        ring_xz(q, "stone", [o[0], o[1], o[2]], [inn[0], inn[1], inn[2]], -d, 0.0)
        bm = q.bms["stone"]
        # shrink each voussoir a little about its centre so the joints read
        cen = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
        for v in bm.verts:
            v.co = cen + (v.co - cen) * Vector((0.97, 1.0, 0.97))
        p_bm = p.bm("stone")
        me = bpy.data.meshes.new("_t"); bm.to_mesh(me); p_bm.from_mesh(me); bpy.data.meshes.remove(me)
    box(p, "stone", (0, -d / 2 - 0.01, zs + hw + band * 0.45), (0.22, d + 0.02, band * 1.25), SBEV if lod == 0 else 0)   # keystone
    return p


def steeple(name, lod):
    """Octagonal spire, base circumradius 1, height 1 (scaled by the generator), pivot at the base centre; slate."""
    p = Piece(name)
    bm = p.bm("lead")
    n = 8
    base = [bm.verts.new((math.cos(2 * math.pi * (i + 0.5) / n), math.sin(2 * math.pi * (i + 0.5) / n), 0)) for i in range(n)]
    apex = bm.verts.new((0, 0, 1))
    for i in range(n):
        bm.faces.new((base[i], base[(i + 1) % n], apex))
    bm.faces.new(list(reversed(base)))
    return p


def finial(name):
    """Ball and weathervane rod for a spire tip (pivot at the bottom), 1.6 m tall."""
    p = Piece(name)
    cyl(p, "iron", (0, 0, 0.6), 0.025, 1.2, 8)
    lathe(p, "iron", [(0.0, 0.25), (0.08, 0.27), (0.12, 0.35), (0.08, 0.43), (0.0, 0.45)], 12)
    box(p, "iron", (0, 0, 1.1), (0.5, 0.01, 0.02), 0.002)
    box(p, "iron", (0.18, 0, 1.15), (0.14, 0.01, 0.1), 0.002)   # the vane
    return p


def railing(name, lod, L=1.0, H=1.1):
    """Spearhead iron railing panel along +X centred at 0, with top and bottom rails; pivot bottom centre."""
    p = Piece(name)
    box(p, "iron", (0, 0, 0.12), (L, 0.025, 0.04), 0.004)
    box(p, "iron", (0, 0, H - 0.14), (L, 0.025, 0.04), 0.004)
    n = int(L / 0.125)
    for i in range(n):
        x = -L / 2 + L * (i + 0.5) / n
        cyl(p, "iron", (x, 0, H / 2 - 0.02), 0.009, H - 0.04, 6)
        if lod == 0:
            bm = p.bm("iron")
            # spearhead: a flattened diamond
            a = bm.verts.new((x, 0, H + 0.08)); b = bm.verts.new((x - 0.022, 0, H - 0.0)); c = bm.verts.new((x + 0.022, 0, H - 0.0))
            f1 = bm.verts.new((x, -0.008, H - 0.01)); f2 = bm.verts.new((x, 0.008, H - 0.01))
            bm.faces.new((a, b, f1)); bm.faces.new((a, f1, c)); bm.faces.new((a, c, f2)); bm.faces.new((a, f2, b))
    return p


# ================================================================================================ street pieces
def sat_dish(name):
    """Satellite dish on a wall arm; pivot at the wall bracket (wall = +Y)."""
    p = Piece(name)
    box(p, "metal", (0, -0.02, 0), (0.12, 0.04, 0.16), 0.004)
    span_pts = [(0, -0.02, 0), (0, -0.4, 0.05)]
    box(p, "alu", (0, -0.22, 0.02), (0.03, 0.4, 0.03), 0.003)
    bm = p.bm("plastic")
    segs, rings = 16, 4
    R = 0.3
    vs = []
    for k in range(rings + 1):
        rr = R * k / rings
        dz = rr * rr * 0.55
        ring = [bm.verts.new((rr * math.cos(2 * math.pi * i / segs), -0.45 - dz * 0.0 - 0.0 + dz, 0.08 + rr * math.sin(2 * math.pi * i / segs))) for i in range(segs)]
        vs.append(ring)
    for k in range(rings):
        for i in range(segs):
            j = (i + 1) % segs
            try:
                bm.faces.new((vs[k][i], vs[k][j], vs[k + 1][j], vs[k + 1][i]))
            except ValueError:
                pass
    # thickness: back faces of the dish
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.012)
    box(p, "alu", (0, -0.62, 0.0), (0.02, 0.3, 0.02), 0.002)      # LNB arm
    box(p, "plastic", (0, -0.76, -0.02), (0.05, 0.06, 0.05), 0.006)
    return p


def alarm_box(name):
    """Burglar alarm sounder box (blank, no brand), pivot at its back centre on the wall."""
    p = Piece(name)
    box(p, "plastic", (0, -0.05, 0), (0.28, 0.1, 0.36), 0.03)
    box(p, "lead", (0, -0.105, 0.06), (0.2, 0.01, 0.12), 0.004)
    return p


def aerial(name):
    """TV aerial on a pole, clamped to a chimney stack; pivot at the bottom of the pole."""
    p = Piece(name)
    cyl(p, "alu", (0, 0, 0.9), 0.016, 1.8, 6)
    box(p, "alu", (0, 0.35, 1.75), (0.02, 0.9, 0.02), 0.0)
    for i in range(8):
        y = -0.05 + i * 0.11
        w = 0.42 - i * 0.03
        box(p, "alu", (0, y, 1.75), (w, 0.012, 0.012), 0.0)
    return p


def roller_shutter(name, lod):
    """Roller shutter curtain 1 m wide x 1 m tall (scaled), hanging from its top; pivot at the top centre, face at y=0."""
    p = Piece(name)
    n = 14 if lod == 0 else 1
    if lod == 0:
        for i in range(n):
            z = -(i + 0.5) / n
            prof = [(0.0, 0.032), (-0.014, 0.022), (-0.016, -0.022), (0.0, -0.034)]
            extrude_profile(p, "metal", [(y, z + dz) for (y, dz) in prof], -0.5, 0.5)
    else:
        box(p, "metal", (0, -0.008, -0.5), (1.0, 0.016, 1.0), 0)
    box(p, "metal", (0, -0.02, -1.0 + 0.03), (1.0, 0.04, 0.06), 0.004)   # bottom bar
    return p


def shutter_box(name):
    """Shutter housing 1 m long along X (scaled), pivot at the back bottom centre; 0.3 x 0.3."""
    p = Piece(name)
    box(p, "metal", (0, -0.15, 0.15), (1.0, 0.3, 0.3), 0.01)
    return p


def pub_bracket(name):
    """Wrought-iron hanging sign bracket with a blank board; pivot at the wall plate (wall = +Y), arm out along -Y."""
    p = Piece(name)
    box(p, "iron", (0, -0.01, 0), (0.1, 0.02, 0.5), 0.003)
    box(p, "iron", (0, -0.5, 0.2), (0.03, 1.0, 0.03), 0.003)
    span(p, "iron", (0, 0, -0.2), (0, 0, 0.2), 0.02, 0.02)
    bm = p.bm("iron")
    # diagonal stay
    q = Piece("_tmp")
    box(q, "iron", (0, -0.35, 0.0), (0.02, 0.75, 0.02), 0.0, Matrix.Rotation(math.radians(-32), 3, 'X'))
    me = bpy.data.meshes.new("_t"); q.bms["iron"].to_mesh(me); bm.from_mesh(me); bpy.data.meshes.remove(me)
    for y in (-0.25, -0.85):
        cyl(p, "iron", (0, y, 0.08), 0.008, 0.24, 6)
    box(p, "paint", (0, -0.55, -0.28), (0.06, 0.8, 0.62), 0.008)       # the board (painted later by decal)
    return p


def plinth_cap(name, L=1.0):
    """Bull-nosed coping for front-garden walls along X (pivot: centre bottom), 0.34 wide."""
    p = Piece(name)
    prof = [(-0.17, 0.0), (0.17, 0.0), (0.17, 0.05)]
    for i in range(9):
        a = math.pi * i / 8
        prof.append((0.17 * math.cos(a), 0.05 + 0.06 * math.sin(a)))
    prof.append((-0.17, 0.05))
    extrude_profile(p, "stone", list(reversed(prof)), -L / 2, L / 2)
    return p


# ================================================================================================ registry
def all_pieces():
    out = []
    for key, (W, H) in WINDOW_SIZES.items():
        for lod in (0, 1):
            sfx = "" if lod == 0 else "_lod1"
            out.append(sash_window(f"WinSash22_{key}{sfx}", W, H, 2, lod))
            out.append(sash_window(f"WinSash11_{key}{sfx}", W, H, 1, lod))
            out.append(upvc_window(f"WinUpvc_{key}{sfx}", W, H, lod))
        out.append(sash_window(f"WinSash66_{key}", W, H, 3, 0))
        out.append(sash_window(f"WinBroken_{key}", W, H, 2, 0, True, seed=len(out)))
        for k in range(2):
            out.append(boards(f"Boards{k}_{key}", W, H, seed=k * 7 + len(key) + int(W * 100)))
    for lod in (0, 1):
        sfx = "" if lod == 0 else "_lod1"
        out.append(door_panel4("DoorPanel4" + sfx, lod))
        out.append(door_upvc("DoorUpvc" + sfx, lod))
        out.append(door_shop("DoorShop" + sfx, lod))
        out.append(chapel_door("DoorChapel" + sfx, lod))
        out.append(door_frame("DoorFrame100" + sfx, 1.0, lod))
        out.append(door_frame("DoorFrame135" + sfx, 1.35, lod))
        for k in "abc":
            out.append(chimney_pot(f"Pot_{k}{sfx}", k, lod))
        out.append(ridge_tile("RidgeTile" + sfx, lod))
        out.append(gutter("Gutter" + sfx, lod))
        out.append(downpipe("Downpipe" + sfx, lod))
        out.append(column_shaft("ColShaft" + sfx, lod))
        out.append(column_base("ColBase" + sfx, lod))
        out.append(column_capital("ColCap" + sfx, lod))
        out.append(arch_window("WinArch" + sfx, lod))
        out.append(arch_surround("ArchSurround" + sfx, lod))
        out.append(roller_shutter("Shutter" + sfx, lod))
        out.append(console("Console" + sfx, lod))
    out.append(steeple("Steeple", 0))
    out.append(finial("Finial"))
    out.append(railing("Railing", 0))
    out.append(gutter_bracket("GutterBracket"))
    out.append(pipe_bracket("PipeBracket"))
    out.append(pipe_shoe("PipeShoe"))
    out.append(swan_neck("SwanNeck"))
    out.append(hopper("Hopper"))
    for k in ("big", "shop", "string", "eaves"):
        out.append(cornice("Cornice_" + k, k))
    out.append(sat_dish("SatDish"))
    out.append(alarm_box("AlarmBox"))
    out.append(aerial("Aerial"))
    out.append(shutter_box("ShutterBox"))
    out.append(pub_bracket("PubBracket"))
    out.append(plinth_cap("Coping"))
    return out


# ================================================================================================ scene, export, preview
def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)


def ensure_materials():
    for name in SURFACES:
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.use_nodes = True
        col = PREVIEW_COL[name]
        b = m.node_tree.nodes.get("Principled BSDF")
        if b:
            b.inputs["Base Color"].default_value = (*col, 1)
            b.inputs["Roughness"].default_value = 0.15 if name == "glass" else 0.6
            b.inputs["Metallic"].default_value = 0.8 if name in ("alu", "brass") else 0.0
        m.diffuse_color = (*col, 1)


def box_uv(me):
    """Simple box-projected UVs in metres (the world shader is triplanar; these are for anything that is not)."""
    uv = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        n = poly.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            if ax == 0:
                uv.data[li].uv = (co.y, co.z)
            elif ax == 1:
                uv.data[li].uv = (co.x, co.z)
            else:
                uv.data[li].uv = (co.x, co.y)


def make_objects(pieces):
    objs = []
    names = set()
    total = {}
    for pc in pieces:
        tris = 0
        for surface, bm in pc.bms.items():
            if len(bm.faces) == 0:
                bm.free(); continue
            bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.0002)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
            n = f"{pc.name}__{surface}"
            if n in names or "." in n:
                raise RuntimeError("duplicate or renamed piece " + n)
            names.add(n)
            me = bpy.data.meshes.new(n)
            bm.to_mesh(me)
            bm.free()
            me.materials.append(bpy.data.materials[surface])
            for poly in me.polygons:
                poly.use_smooth = True
            me.set_sharp_from_angle(angle=math.radians(32))
            box_uv(me)
            ob = bpy.data.objects.new(n, me)
            bpy.context.scene.collection.objects.link(ob)
            objs.append(ob)
            tris += sum(len(pl.vertices) - 2 for pl in me.polygons)
        total[pc.name] = tris
    return objs, total


def export(objs, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bad = [o.name for o in objs if "." in o.name or o.data.name != o.name]
    if bad:
        raise RuntimeError(f"renamed parts {bad[:5]}")
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             bake_space_transform=True, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False,
                             use_mesh_modifiers=True)
    print("EXPORTED", path, len(objs), "objects")


def contact_sheet(objs, path):
    """Lays the LOD0 pieces out in rows next to a 1.8 m figure and renders them (judge the shapes before Unity)."""
    groups = {}
    only = argv[2].split(",") if len(argv) > 2 else None
    for o in objs:
        pc = o.name.split("__")[0]
        if pc.endswith("_lod1") or pc.startswith("Boards"):
            continue
        if only and not any(pc.startswith(k) for k in only):
            continue
        groups.setdefault(pc, []).append(o)
    shown = {o for os_ in groups.values() for o in os_}
    for o in objs:
        o.hide_render = o not in shown
    x = 0.0; y = 0.0; row_h = 0.0
    width_limit = 16.0 if not only else 6.0
    for pc, os_ in groups.items():
        # bounds
        mn = Vector((1e9, 1e9, 1e9)); mx = Vector((-1e9, -1e9, -1e9))
        for o in os_:
            for v in o.data.vertices:
                mn = Vector((min(mn.x, v.co.x), min(mn.y, v.co.y), min(mn.z, v.co.z)))
                mx = Vector((max(mx.x, v.co.x), max(mx.y, v.co.y), max(mx.z, v.co.z)))
        size = mx - mn
        if x + size.x > width_limit:
            x = 0.0; y += row_h + 0.8; row_h = 0.0
        for o in os_:
            o.location = (x - mn.x, y - mn.y, -mn.z)
        x += size.x + 0.5
        row_h = max(row_h, size.y)
    scene = bpy.context.scene
    bpy.ops.mesh.primitive_cube_add(size=1, location=(-1.2, 0.3, 0.9))
    fig = bpy.context.active_object; fig.scale = (0.45, 0.3, 1.8)
    bpy.ops.mesh.primitive_plane_add(size=200, location=(8, y / 2, 0))
    g = bpy.context.active_object
    gm = bpy.data.materials.new("Ground"); gm.diffuse_color = (0.3, 0.3, 0.3, 1)
    g.data.materials.append(gm)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.0; sun.rotation_euler = (math.radians(48), math.radians(8), math.radians(-30))
    scene.collection.objects.link(sun)
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 2400, 1500
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); cam.data.lens = 28
    scene.collection.objects.link(cam); scene.camera = cam
    cx, cy = width_limit / 2, (y + row_h) / 2
    extent = max(width_limit * 0.62, y + row_h)
    cam.location = (cx, cy - extent * 0.95 - 2.0, extent * 0.55 + 1.5)
    target = Vector((cx, cy, 0.6))
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("SHEET", path)


def main():
    clear_scene()
    ensure_materials()
    pieces = all_pieces()
    objs, total = make_objects(pieces)
    for k in sorted(total):
        print(f"PIECE {k}: {total[k]} tris")
    print(f"KIT {len(total)} pieces, {len(objs)} objects, {sum(total.values())} tris")
    export(objs, OUT)
    if SHEET:
        contact_sheet(objs, SHEET)


main()
