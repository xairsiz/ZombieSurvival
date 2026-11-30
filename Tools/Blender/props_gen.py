# Dead Valley prop kit generator (ART006): barricades, barriers, fences, sandbags, debris and road kit for the
# survival map, made in Blender from code at the overhaul's art direction (grounded-stylised, chunky and readable,
# a little hand-made irregularity). Each prop is exported as <out>/Prop_<Name>.fbx:
#   Prop_<Name>              empty, origin on the ground at the prop's centre, front toward Unity +Z
#     <Name>_LOD0 / _LOD1    meshes; material slots named after MATS (Unity maps them by name)
# Usage: blender --background --factory-startup --python props_gen.py -- <out_dir> [preview.png] [only]
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "SourceAssets", "Props"))
PREVIEW = argv[1] if len(argv) > 1 else None
ONLY = argv[2] if len(argv) > 2 else None

MATS = ["Wood", "WoodDark", "Nail", "Sandbag", "Metal", "MetalPaint", "Concrete", "PlasticRed", "PlasticWhite",
        "PlasticBlack", "Rubber", "BinBag", "Brick", "Rubble", "Wire", "SignWhite", "SignRed", "Hazard"]
M = {n: i for i, n in enumerate(MATS)}
PREVIEW_COL = {
    "Wood": (0.45, 0.32, 0.2), "WoodDark": (0.25, 0.17, 0.1), "Nail": (0.3, 0.3, 0.32), "Sandbag": (0.52, 0.47, 0.34),
    "Metal": (0.45, 0.46, 0.48), "MetalPaint": (0.12, 0.2, 0.14), "Concrete": (0.55, 0.55, 0.52), "PlasticRed": (0.7, 0.08, 0.05),
    "PlasticWhite": (0.85, 0.85, 0.82), "PlasticBlack": (0.04, 0.04, 0.04), "Rubber": (0.06, 0.06, 0.06), "BinBag": (0.02, 0.02, 0.025),
    "Brick": (0.5, 0.22, 0.15), "Rubble": (0.4, 0.38, 0.35), "Wire": (0.5, 0.5, 0.52), "SignWhite": (0.9, 0.9, 0.88),
    "SignRed": (0.65, 0.05, 0.05), "Hazard": (0.9, 0.7, 0.05),
}


# ------------------------------------------------------------------------------------------------ helpers
def box(bm, c, s, mat, rot=(0, 0, 0), bevel=0.0, segs=1, jitter=0.0, rnd=None):
    """Box centred at c with size s, rotated by Euler rot (radians), optionally bevelled and jittered."""
    res = bmesh.ops.create_cube(bm, size=1.0)
    vs = res["verts"]
    R = Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X')
    for v in vs:
        p = Vector((v.co.x * s[0], v.co.y * s[1], v.co.z * s[2]))
        if jitter and rnd:
            p += Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * jitter
        v.co = R @ p + Vector(c)
    fs = list({f for v in vs for f in v.link_faces})
    for f in fs:
        f.material_index = mat
    if bevel > 0:
        es = list({e for v in vs for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=es, offset=bevel, segments=segs, affect='EDGES', profile=0.5, clamp_overlap=True, material=mat)
    return vs


def cyl(bm, c, r, h, mat, segs=12, axis='Z', rot=None, cap=True, r2=None):
    """Cylinder (or cone with r2) centred at c along axis."""
    r2 = r if r2 is None else r2
    res = bmesh.ops.create_cone(bm, cap_ends=cap, cap_tris=False, segments=segs, radius1=r, radius2=r2, depth=h)
    vs = res["verts"]
    M_ = Matrix.Identity(4)
    if axis == 'X':
        M_ = Matrix.Rotation(math.pi / 2, 4, 'Y')
    elif axis == 'Y':
        M_ = Matrix.Rotation(math.pi / 2, 4, 'X')
    if rot is not None:
        M_ = rot @ M_
    for v in vs:
        v.co = M_ @ v.co + Vector(c)
    for f in {f for v in vs for f in v.link_faces}:
        f.material_index = mat
    return vs


def lump(bm, c, s, mat, rnd, subdiv=2, noise=0.18, flat_bottom=True):
    """Soft, irregular blob (sandbags, bin bags): an icosphere squashed to size s (half extents), with noise,
    slightly boxy (sandbags are pillows, not balls) and flattened where it sits. (The first version subdivided a
    cube and lost track of its vertices, leaving a plain 1 m cube.)"""
    res = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    region = res["verts"]
    for v in region:
        d = v.co.normalized()
        # push toward a rounded box: blend the sphere point with its "cube" projection
        m = max(abs(d.x), abs(d.y), abs(d.z), 1e-5)
        cube = d / m
        p = d.lerp(cube, 0.45)
        p *= 1.0 + rnd.uniform(-noise, noise)
        p = Vector((p.x * s[0], p.y * s[1], p.z * s[2]))
        if flat_bottom and p.z < -s[2] * 0.55:
            p.z = -s[2] * 0.55 + (p.z + s[2] * 0.55) * 0.2
        v.co = p + Vector(c)
    for f in {f for v in region for f in v.link_faces}:
        f.material_index = mat
        f.smooth = True
    return region


# ------------------------------------------------------------------------------------------------ props
def plank_barricade(bm, lod, rnd):
    """Boards nailed across two posts, as people did to doorways and alleys."""
    for x in (-0.95, 0.95):
        box(bm, (x, 0, 0.75), (0.12, 0.12, 1.5), M["WoodDark"], rot=(0, rnd.uniform(-0.04, 0.04), 0), bevel=0.012 if lod == 0 else 0)
    zs = [0.35, 0.72, 1.08, 1.38]
    for i, z in enumerate(zs):
        tilt = rnd.uniform(-0.12, 0.12) if i % 2 else rnd.uniform(-0.05, 0.05)
        length = rnd.uniform(2.1, 2.35)
        # boards on the front (-Y, Blender's front, Unity's +Z)
        box(bm, (rnd.uniform(-0.05, 0.05), -0.08, z), (length, 0.035, rnd.uniform(0.14, 0.2)), M["Wood"],
            rot=(0, tilt, 0), bevel=0.006 if lod == 0 else 0, jitter=0.006 if lod == 0 else 0, rnd=rnd)
        if lod == 0:
            for x in (-0.95, 0.95):
                cyl(bm, (x, -0.1, z + math.tan(tilt) * -x), 0.012, 0.02, M["Nail"], segs=6, axis='Y')
    # one cross brace
    box(bm, (0, -0.12, 0.85), (2.1, 0.035, 0.16), M["Wood"], rot=(0, 0.55, 0), bevel=0.006 if lod == 0 else 0)


def sandbag_wall(bm, lod, rnd):
    """Three staggered rows of sandbags, army checkpoint style (2.4 m long)."""
    n_per_row = 5
    for row in range(3):
        off = 0.24 if row % 2 else 0.0
        for i in range(n_per_row - (row % 2)):
            x = -1.0 + off + i * 0.5
            c = (x + rnd.uniform(-0.03, 0.03), rnd.uniform(-0.03, 0.03), 0.11 + row * 0.2)
            if lod == 0:
                lump(bm, c, (0.27, 0.19, 0.12), M["Sandbag"], rnd, subdiv=2, noise=0.12)
            else:
                box(bm, c, (0.48, 0.34, 0.2), M["Sandbag"], bevel=0.04, segs=1)


def police_barrier(bm, lod, rnd):
    """Tubular steel crowd barrier with vertical bars and flat feet (2.2 m)."""
    segs = 8 if lod == 0 else 5
    L = 2.2
    for z in (0.2, 1.02):
        cyl(bm, (0, 0, z), 0.022, L, M["Metal"], segs=segs, axis='X')
    for x in (-L / 2, L / 2):
        cyl(bm, (x, 0, 0.55), 0.024, 1.1, M["Metal"], segs=segs)
        box(bm, (x, 0, 0.012), (0.08, 0.7, 0.025), M["Metal"])
    if lod == 0:
        for i in range(1, 16):
            cyl(bm, (-L / 2 + i * L / 16, 0, 0.61), 0.008, 0.82, M["Metal"], segs=5)
    else:
        box(bm, (0, 0, 0.61), (L, 0.01, 0.8), M["Metal"])
    # a POLICE plate in the middle
    box(bm, (0, -0.02, 0.86), (0.6, 0.012, 0.14), M["PlasticWhite"])
    box(bm, (0, -0.028, 0.86), (0.56, 0.006, 0.05), M["SignRed"])


def jersey_barrier(bm, lod, rnd):
    """Concrete road barrier with the classic safety-shape profile (2 m)."""
    prof = [(-0.3, 0.0), (0.3, 0.0), (0.3, 0.08), (0.2, 0.28), (0.09, 0.8), (-0.09, 0.8), (-0.2, 0.28), (-0.3, 0.08)]
    L = 2.0
    a = [bm.verts.new((-L / 2, y, z)) for y, z in prof]
    b = [bm.verts.new((L / 2, y, z)) for y, z in prof]
    n = len(prof)
    for i in range(n):
        f = bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
        f.material_index = M["Concrete"]
    for ring in (a, list(reversed(b))):
        f = bm.faces.new(ring)
        f.material_index = M["Concrete"]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    if lod == 0:
        # lifting slot and a chipped corner
        box(bm, (0, 0, 0.06), (0.5, 0.62, 0.1), M["PlasticBlack"])
        box(bm, (L / 2 - 0.05, 0.1, 0.74), (0.12, 0.12, 0.1), M["Rubble"], rot=(0.3, 0.2, 0.4))


def heras_fence(bm, lod, rnd):
    """Temporary construction fence panel (3.5 x 2 m) on two rubber feet: tube frame and a mesh infill."""
    W, H = 3.4, 2.0
    segs = 8 if lod == 0 else 5
    for x in (-W / 2, W / 2):
        cyl(bm, (x, 0, H / 2 + 0.05), 0.02, H, M["Metal"], segs=segs)
        box(bm, (x, 0, 0.07), (0.25, 0.6, 0.14), M["Rubber"], bevel=0.02 if lod == 0 else 0)
    for z in (0.05, H + 0.05):
        cyl(bm, (0, 0, z), 0.02, W, M["Metal"], segs=segs, axis='X')
    if lod == 0:
        for i in range(1, 34):
            box(bm, (-W / 2 + i * W / 34, 0, H / 2 + 0.05), (0.006, 0.006, H), M["Wire"])
        for j in range(1, 10):
            box(bm, (0, 0, 0.05 + j * H / 10), (W, 0.006, 0.006), M["Wire"])
    else:
        box(bm, (0, 0, H / 2 + 0.05), (W, 0.004, H), M["Wire"])


def bin_bags(bm, lod, rnd):
    """A heap of black bin bags, the strike-and-outbreak kind (about 1.6 m across)."""
    count = 9 if lod == 0 else 5
    for i in range(count):
        a = rnd.uniform(0, 2 * math.pi)
        r = rnd.uniform(0.0, 0.6)
        h = 0.0 if i < count * 0.7 else 0.3
        s = rnd.uniform(0.22, 0.32)
        c = (math.cos(a) * r, math.sin(a) * r, s * 0.8 + h)
        if lod == 0:
            lump(bm, c, (s, s * rnd.uniform(0.85, 1.1), s * 1.05), M["BinBag"], rnd, subdiv=2, noise=0.25)
            # the tied neck
            cyl(bm, (c[0], c[1], c[2] + s * 0.9), 0.04, 0.12, M["BinBag"], segs=6, r2=0.015)
        else:
            box(bm, c, (s * 1.7, s * 1.7, s * 1.7), M["BinBag"], bevel=0.05)


def rubble_pile(bm, lod, rnd):
    """Collapsed-wall rubble: brick chunks and broken blocks in a low mound (about 2.5 m)."""
    count = 34 if lod == 0 else 12
    for i in range(count):
        a = rnd.uniform(0, 2 * math.pi)
        r = abs(rnd.gauss(0, 0.55))
        z = max(0.0, 0.55 - r * 0.6) * rnd.uniform(0.6, 1.0)
        c = (math.cos(a) * r * 1.2, math.sin(a) * r, z + 0.05)
        rot = (rnd.uniform(0, 3), rnd.uniform(0, 3), rnd.uniform(0, 3))
        if i % 3 == 0:
            box(bm, c, (0.22, 0.11, 0.07), M["Brick"], rot=rot, bevel=0.01 if lod == 0 else 0)
        else:
            s = rnd.uniform(0.12, 0.32)
            box(bm, c, (s, s * rnd.uniform(0.6, 1), s * rnd.uniform(0.4, 0.8)), M["Rubble"], rot=rot, jitter=s * 0.12, rnd=rnd)
    # a few planks and a bent pipe sticking out
    box(bm, (0.3, 0.1, 0.35), (1.4, 0.04, 0.14), M["WoodDark"], rot=(0.4, 0.3, 0.6))
    cyl(bm, (-0.4, -0.2, 0.4), 0.025, 1.2, M["Metal"], segs=6, axis='X', rot=Matrix.Rotation(0.5, 4, 'Y'))


def pallet_stack(bm, lod, rnd):
    """Wooden pallets stacked unevenly (1.2 x 1.0 m)."""
    n = 4
    for k in range(n):
        z0 = k * 0.15
        dx, dy, rz = rnd.uniform(-0.05, 0.05), rnd.uniform(-0.05, 0.05), rnd.uniform(-0.08, 0.08)
        for i in range(3):
            box(bm, (dx, dy - 0.45 + i * 0.45, z0 + 0.05), (1.2, 0.1, 0.09), M["Wood"], rot=(0, 0, rz), bevel=0.005 if lod == 0 else 0)
        for j in range(5 if lod == 0 else 3):
            x = -0.55 + j * (1.1 / (4 if lod == 0 else 2))
            box(bm, (dx + x, dy, z0 + 0.12), (0.1, 1.0, 0.022), M["Wood"], rot=(0, 0, rz))


def traffic_cone(bm, lod, rnd):
    """UK road cone with a white reflective band (0.75 m)."""
    segs = 16 if lod == 0 else 8
    box(bm, (0, 0, 0.02), (0.38, 0.38, 0.04), M["PlasticBlack"], bevel=0.02 if lod == 0 else 0)
    cyl(bm, (0, 0, 0.4), 0.15, 0.72, M["PlasticRed"], segs=segs, r2=0.03)
    cyl(bm, (0, 0, 0.5), 0.118, 0.13, M["PlasticWhite"], segs=segs, r2=0.098)


def road_sign(bm, lod, rnd):
    """Temporary 'ROAD CLOSED' sign on a frame, and a red warning triangle (UK style)."""
    box(bm, (0, 0, 0.75), (1.05, 0.03, 0.55), M["SignWhite"], bevel=0.01 if lod == 0 else 0)
    box(bm, (0, -0.017, 0.75), (1.0, 0.004, 0.5), M["SignRed"])
    box(bm, (0, -0.02, 0.75), (0.85, 0.004, 0.32), M["SignWhite"])
    for x in (-0.48, 0.48):
        box(bm, (x, 0, 0.25), (0.04, 0.04, 0.5), M["Metal"])
        box(bm, (x, 0, 0.02), (0.06, 0.5, 0.04), M["Metal"])
    # warning triangle on top
    tri = [bm.verts.new(p) for p in ((-0.28, 0.0, 1.06), (0.28, 0.0, 1.06), (0.0, 0.0, 1.5))]
    f = bm.faces.new(tri); f.material_index = M["SignRed"]
    tri2 = [bm.verts.new(p) for p in ((0.0, -0.005, 1.5), (0.28, -0.005, 1.06), (-0.28, -0.005, 1.06))]
    f = bm.faces.new(tri2); f.material_index = M["SignRed"]


def razor_wire(bm, lod, rnd):
    """A coil of razor wire on the ground (2.5 m), the army checkpoint's outer line."""
    turns, L, R = 14, 2.5, 0.42
    pts = 12 if lod == 0 else 6
    prev = None
    for t in range(turns * pts + 1):
        a = 2 * math.pi * t / pts
        x = -L / 2 + L * t / (turns * pts)
        p = Vector((x, math.cos(a) * R, R + math.sin(a) * R))
        if prev is not None:
            mid = (p + prev) * 0.5
            d = p - prev
            length = d.length
            # a thin bar along the segment
            rot = d.to_track_quat('X', 'Z').to_euler()
            box(bm, mid, (length, 0.012, 0.012), M["Wire"], rot=(rot.x, rot.y, rot.z))
        prev = p


def phone_box_k6(bm, lod, rnd):
    """The red K6 telephone kiosk: domed roof, glazing bars, TELEPHONE signs (0.9 m square, 2.5 m tall)."""
    w, h = 0.92, 2.42
    box(bm, (0, 0, 0.06), (w + 0.08, w + 0.08, 0.12), M["SignRed"], bevel=0.01 if lod == 0 else 0)          # plinth
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(bm, (sx * (w / 2 - 0.04), sy * (w / 2 - 0.04), h / 2), (0.08, 0.08, h - 0.1), M["SignRed"])  # corner posts
    # glazed sides: a dark glass sheet behind a red grid of small panes (8 rows x 3 columns)
    for side in range(4):
        ang = side * math.pi / 2
        R = Matrix.Rotation(ang, 4, 'Z')
        def put(c, s, mat):
            vs = box(bm, (0, 0, 0), s, mat)
            for v in vs:
                v.co = R @ (v.co + Vector(c))
        put((0, -w / 2 + 0.01, 1.2), (w - 0.1, 0.01, 1.6), M["PlasticBlack"])
        if lod == 0:
            for k in range(9):
                put((0, -w / 2 - 0.004, 0.4 + k * 0.2), (w - 0.1, 0.02, 0.025), M["SignRed"])
            for k in range(2):
                put((-0.14 + k * 0.28, -w / 2 - 0.004, 1.2), (0.025, 0.02, 1.6), M["SignRed"])
        put((0, -w / 2 + 0.01, 0.2), (w - 0.1, 0.03, 0.36), M["SignRed"])                    # solid bottom panel
        put((0, -w / 2 - 0.01, 2.1), (w - 0.18, 0.02, 0.14), M["SignWhite"])                   # TELEPHONE sign
    # the domed roof with its crowns
    box(bm, (0, 0, h + 0.02), (w + 0.04, w + 0.04, 0.08), M["SignRed"])
    cyl(bm, (0, 0, h + 0.1), w * 0.5, 0.12, M["SignRed"], segs=16 if lod == 0 else 8, r2=w * 0.32)


def pillar_box(bm, lod, rnd):
    """Royal Mail pillar box: a red cylinder with a domed cap, slot and black base (1.6 m)."""
    segs = 20 if lod == 0 else 10
    cyl(bm, (0, 0, 0.06), 0.28, 0.12, M["PlasticBlack"], segs=segs)
    cyl(bm, (0, 0, 0.72), 0.24, 1.2, M["SignRed"], segs=segs)
    cyl(bm, (0, 0, 1.36), 0.27, 0.08, M["SignRed"], segs=segs)
    cyl(bm, (0, 0, 1.47), 0.26, 0.16, M["SignRed"], segs=segs, r2=0.12)
    box(bm, (0, -0.235, 1.18), (0.26, 0.03, 0.04), M["PlasticBlack"])          # posting slot
    box(bm, (0, -0.24, 0.95), (0.16, 0.02, 0.12), M["SignWhite"])              # collection plate


def builders_skip(bm, lod, rnd):
    """A yellow builder's skip with sloped ends, half full of rubble and boards (3.4 m)."""
    L, W, H = 3.2, 1.7, 1.2
    prof = [(-L / 2 + 0.5, 0.0), (L / 2 - 0.5, 0.0), (L / 2, H), (-L / 2, H)]
    for x0 in (0,):
        pass
    a = [bm.verts.new((x, -W / 2, z)) for x, z in prof]
    b = [bm.verts.new((x, W / 2, z)) for x, z in prof]
    n = len(prof)
    for i in range(n):
        f = bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])); f.material_index = M["Hazard"]
    for ring in (a, list(reversed(b))):
        f = bm.faces.new(ring); f.material_index = M["Hazard"]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    # dark inside (a lid of rubble set a little below the rim) and lifting lugs
    box(bm, (0, 0, H - 0.25), (L - 0.3, W - 0.12, 0.06), M["Rubble"])
    if lod == 0:
        for i in range(10):
            box(bm, (rnd.uniform(-1.2, 1.2), rnd.uniform(-0.6, 0.6), H - 0.15 + rnd.uniform(0, 0.25)),
                (rnd.uniform(0.2, 0.6), rnd.uniform(0.1, 0.3), rnd.uniform(0.05, 0.15)),
                M["Rubble"] if i % 3 else M["Wood"], rot=(rnd.uniform(0, 0.6), rnd.uniform(0, 0.6), rnd.uniform(0, 3)))
        for sx in (-1, 1):
            cyl(bm, (sx * (L / 2 - 0.25), -W / 2 - 0.05, H - 0.2), 0.06, 0.1, M["Metal"], segs=8, axis='Y')
            cyl(bm, (sx * (L / 2 - 0.25), W / 2 + 0.05, H - 0.2), 0.06, 0.1, M["Metal"], segs=8, axis='Y')


def park_bench(bm, lod, rnd):
    """Park bench: cast-iron ends, wooden slats (1.8 m)."""
    for x in (-0.8, 0.8):
        box(bm, (x, 0.0, 0.22), (0.06, 0.5, 0.44), M["MetalPaint"], bevel=0.01 if lod == 0 else 0)
        box(bm, (x, 0.2, 0.62), (0.06, 0.08, 0.5), M["MetalPaint"], rot=(-0.25, 0, 0))
        box(bm, (x, -0.1, 0.5), (0.06, 0.4, 0.05), M["MetalPaint"])
    for k in range(4):
        box(bm, (0, -0.22 + k * 0.12, 0.46), (1.8, 0.1, 0.04), M["Wood"], bevel=0.008 if lod == 0 else 0)
    for k in range(3):
        box(bm, (0, 0.24 + k * 0.03, 0.62 + k * 0.13), (1.8, 0.035, 0.1), M["Wood"], rot=(-0.25, 0, 0))


PROPS = {
    "Barricade_Planks": plank_barricade,
    "Sandbag_Wall": sandbag_wall,
    "Barrier_Police": police_barrier,
    "Barrier_Jersey": jersey_barrier,
    "Fence_Heras": heras_fence,
    "BinBags": bin_bags,
    "Rubble_Pile": rubble_pile,
    "Pallet_Stack": pallet_stack,
    "Traffic_Cone": traffic_cone,
    "Sign_RoadClosed": road_sign,
    "Razor_Wire": razor_wire,
    "PhoneBox_K6": phone_box_k6,
    "PostBox_Pillar": pillar_box,
    "Skip": builders_skip,
    "Bench_Park": park_bench,
}


# ------------------------------------------------------------------------------------------------ assembly
def ensure_materials():
    for name in MATS:
        if name in bpy.data.materials:
            continue
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        col = PREVIEW_COL[name]
        if b:
            b.inputs["Base Color"].default_value = (*col, 1)
            b.inputs["Roughness"].default_value = {"Metal": 0.4, "Wire": 0.35, "BinBag": 0.35, "PlasticRed": 0.45}.get(name, 0.8)
            if name in ("Metal", "Wire", "Nail"):
                b.inputs["Metallic"].default_value = 0.8
        m.diffuse_color = (*col, 1)


def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)


def build_prop(name, fn, offset_x=0.0):
    root = bpy.data.objects.new("Prop_" + name, None)
    bpy.context.scene.collection.objects.link(root)
    tris = []
    for lod in range(2):
        rnd = random.Random(hash(name) & 0xffff)      # same shape at both detail levels
        bm = bmesh.new()
        fn(bm, lod, rnd)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        # Blender front is -Y: the props are modelled facing -Y already (their "front" side)
        me = bpy.data.meshes.new(f"{name}_LOD{lod}")
        bm.to_mesh(me)
        bm.free()
        for mn in MATS:
            me.materials.append(bpy.data.materials[mn])
        for p in me.polygons:
            p.use_smooth = True
        try:
            me.set_sharp_from_angle(angle=math.radians(40))
        except AttributeError:
            pass
        ob = bpy.data.objects.new(f"{name}_LOD{lod}", me)
        bpy.context.scene.collection.objects.link(ob)
        ob.parent = root
        tris.append(sum(len(p.vertices) - 2 for p in me.polygons))
    root.location.x = offset_x
    print(f"PROP {name}: tris LOD0 {tris[0]}, LOD1 {tris[1]}")
    return root


def export(root, path):
    bad = [o.name for o in [root] + list(root.children_recursive) if "." in o.name]
    if bad:
        raise RuntimeError(f"{root.name}: renamed parts {bad}")
    bpy.ops.object.select_all(action='DESELECT')
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    keep = root.location.x
    root.location.x = 0.0
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             bake_space_transform=True, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False)
    root.location.x = keep


def preview(roots, path):
    scene = bpy.context.scene
    for r in roots:
        for o in r.children_recursive:
            if "LOD1" in o.name:
                o.hide_render = True
    xs = [r.location.x for r in roots]; ys = [r.location.y for r in roots]
    mid = (min(xs) + max(xs)) * 0.5
    midy = (min(ys) + max(ys)) * 0.5
    bpy.ops.mesh.primitive_plane_add(size=80, location=(mid, midy, 0))
    g = bpy.context.active_object
    gm = bpy.data.materials.new("Ground"); gm.diffuse_color = (0.25, 0.25, 0.24, 1)
    gm.use_nodes = True; gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.22, 0.22, 0.21, 1)
    g.data.materials.append(gm)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(roots[0].location.x - 2.0, 0.8, 0.9))
    bpy.context.active_object.scale = (0.45, 0.3, 1.8)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.5; sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
    scene.collection.objects.link(sun)
    w = bpy.data.worlds.new("w"); w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.42, 0.45, 0.5, 1)
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
    scene.world = w
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 2200, 1300
    span = max(xs) - min(xs) + 4
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); cam.data.lens = 30
    scene.collection.objects.link(cam); scene.camera = cam
    cam.location = (mid + 2.0, midy - span * 0.95 - 2, span * 0.62)
    target = Vector((mid, midy, 0.4))
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("preview", path)


bpy.ops.wm.read_factory_settings(use_empty=True)
ensure_materials()
os.makedirs(OUT, exist_ok=True)
for name, fn in PROPS.items():
    if ONLY and name != ONLY:
        continue
    clear_scene()
    r = build_prop(name, fn)
    export(r, os.path.join(OUT, f"Prop_{name}.fbx"))
if PREVIEW:
    clear_scene()
    roots = []
    for i, (name, fn) in enumerate(PROPS.items()):
        if ONLY and name != ONLY:
            continue
        r = build_prop(name, fn)
        # a grid, 4 across, rows going back, so everything fits one picture
        r.location = ((len(roots) % 4) * 4.2, (len(roots) // 4) * 3.6, 0)
        roots.append(r)
    preview(roots, PREVIEW)
