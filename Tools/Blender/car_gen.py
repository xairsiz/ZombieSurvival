# Dead Valley car generator (VEH002): British 1990s cars with separate wheels, made in Blender from code.
#
# Usage:
#   blender --background --factory-startup --python car_gen.py -- <out_dir> [preview.png] [only_name]
#
# Each car is exported as <out_dir>/Car_<Name>.fbx with this hierarchy (Unity: nose toward +Z):
#   Car_<Name>                 empty, origin on the ground midway between the axles
#     Body_LOD0/1/2            one mesh per detail level, material slots named after MATS below
#     Wheel_FL/FR/RL/RR        empties at the wheel centres (the axle is the local X axis)
#       Wheel_FL_LOD0/1        the wheel meshes, centred on the empty
#
# Built in Blender's front convention: the nose points to -Y and the car's right side is -X, which the FBX export
# (forward -Z, up Y, baked space transform) turns into Unity's +Z forward with the right side at +X.
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "SourceAssets", "Cars"))
PREVIEW = argv[1] if len(argv) > 1 else None
ONLY = argv[2] if len(argv) > 2 else None

# material slots: names are read by Unity's CarImporter (keep them in sync)
MATS = ["Paint", "Trim", "Glass", "Chrome", "Headlight", "Taillight", "Indicator", "Tyre", "Rim",
        "PlateFront", "PlateRear", "Interior", "LightBlue", "PoliceBlue", "PoliceYellow"]
M = {n: i for i, n in enumerate(MATS)}
# preview colours (linear); the game sets its own
PREVIEW_COL = {
    "Paint": (0.55, 0.06, 0.05), "Trim": (0.025, 0.025, 0.028), "Glass": (0.03, 0.05, 0.06), "Chrome": (0.6, 0.6, 0.62),
    "Headlight": (0.9, 0.88, 0.75), "Taillight": (0.6, 0.02, 0.02), "Indicator": (0.9, 0.35, 0.02), "Tyre": (0.018, 0.018, 0.018),
    "Rim": (0.35, 0.36, 0.38), "PlateFront": (0.85, 0.85, 0.82), "PlateRear": (0.9, 0.7, 0.05), "Interior": (0.05, 0.045, 0.04),
    "LightBlue": (0.02, 0.15, 0.9), "PoliceBlue": (0.02, 0.06, 0.45), "PoliceYellow": (0.85, 0.7, 0.02),
}


def lerp(a, b, t):
    return a + (b - a) * t


def smooth01(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def curve(points, y):
    """Piecewise-linear value of [(y, v), ...] at y."""
    if y <= points[0][0]:
        return points[0][1]
    for (y0, v0), (y1, v1) in zip(points, points[1:]):
        if y <= y1:
            return lerp(v0, v1, (y - y0) / max(1e-6, y1 - y0))
    return points[-1][1]


def in_ranges(y, ranges, pad=0.0):
    return any(a + pad <= y <= b - pad for a, b in ranges)


# ------------------------------------------------------------------------------------------------ car specs
# Distances in metres from the front of the car. top = roof/bonnet/boot height, belt = the shoulder (waist) line.
CARS = {
    "Hatchback": dict(
        L=3.80, W=1.62, ax_f=0.74, WB=2.45, R=0.28, tw=0.17, roof=0.80,
        top=[(0, 0.70), (0.05, 0.78), (0.30, 0.83), (0.92, 0.88), (1.55, 1.36), (1.70, 1.40), (2.95, 1.40),
             (3.22, 1.36), (3.70, 0.99), (3.80, 0.92)],
        belt=[(0, 0.68), (0.30, 0.80), (0.92, 0.88), (3.40, 0.93), (3.80, 0.90)],
        screens=[(0.95, 1.52), (3.25, 3.62)], sides=[(1.64, 2.30), (2.38, 3.04)]),
    "Saloon": dict(
        L=4.45, W=1.70, ax_f=0.86, WB=2.68, R=0.30, tw=0.18, roof=0.80,
        top=[(0, 0.72), (0.05, 0.80), (0.35, 0.86), (1.05, 0.93), (1.70, 1.38), (1.86, 1.42), (3.00, 1.41),
             (3.20, 1.36), (3.72, 1.01), (4.35, 0.99), (4.45, 0.92)],
        belt=[(0, 0.70), (0.35, 0.83), (1.05, 0.93), (3.72, 0.99), (4.45, 0.93)],
        screens=[(1.08, 1.66), (3.23, 3.68)], sides=[(1.80, 2.50), (2.58, 3.14)]),
    "Estate": dict(
        L=4.75, W=1.75, ax_f=0.90, WB=2.77, R=0.31, tw=0.19, roof=0.82,
        top=[(0, 0.74), (0.05, 0.82), (0.30, 0.89), (1.10, 0.96), (1.72, 1.42), (1.86, 1.46), (4.48, 1.46),
             (4.62, 1.41), (4.69, 1.02), (4.75, 0.96)],
        belt=[(0, 0.72), (0.30, 0.86), (1.10, 0.96), (4.75, 0.99)],
        screens=[(1.13, 1.69), (4.62, 4.69)], sides=[(1.82, 2.55), (2.63, 3.40), (3.48, 4.40)]),
    "Van": dict(
        L=4.95, W=1.90, ax_f=0.80, WB=2.84, R=0.32, tw=0.20, roof=0.92,
        top=[(0, 0.80), (0.05, 0.90), (0.35, 0.99), (0.66, 1.10), (1.16, 1.86), (1.32, 1.98), (4.86, 2.02),
             (4.95, 1.96)],
        belt=[(0, 0.78), (0.35, 0.96), (0.66, 1.07), (1.20, 1.09), (4.95, 1.11)],
        screens=[(0.69, 1.13)], sides=[(1.22, 1.92)], van=True),
}
CARS["Police"] = dict(CARS["Estate"], police=True)


# ------------------------------------------------------------------------------------------------ geometry helpers
def section(spec, y):
    """Half cross-section at y (8 points from bottom centre up to the roof centre) and the cabin factor 0..1."""
    L, W = spec["L"], spec["W"]
    end = min(y, L - y)
    w = W * 0.5 * lerp(0.93, 1.0, smooth01(end / 0.30))
    zb = lerp(0.31, 0.21, smooth01(end / 0.40))
    zt = curve(spec["top"], y)
    zs = min(curve(spec["belt"], y), zt)
    c = smooth01((zt - zs - 0.08) / 0.25)                    # 0 = bonnet/boot deck, 1 = full cabin
    rw = W * 0.5 * spec["roof"]
    roof_edge_x = lerp(w - 0.06, rw, c)
    pts = [
        (0.0, zb),
        (w - 0.10, zb),
        (w, zb + 0.10),
        (w, zs - 0.07),
        (w - 0.015, zs),                                       # shoulder crease
        (roof_edge_x, lerp(zs + 0.03, zt - 0.06, c)),         # glasshouse side / deck edge
        (roof_edge_x - lerp(0.07, 0.06, c), zt),              # roof (or bonnet) edge radius
        (0.0, zt + lerp(0.01, 0.025, c)),                     # crown
    ]
    return pts, c


def ring(pts):
    """Full closed ring from a half section: right side up, left side back down."""
    right = [(-x, z) for x, z in pts]            # the car's right side is -X (nose toward -Y)
    left = [(x, z) for x, z in reversed(pts[1:-1])]
    return right + left


def band_of(k):
    return k if k <= 6 else 13 - k


def stations(spec, step):
    L = spec["L"]
    ys = [i * step for i in range(int(L / step) + 1)] + [L]
    keys = [p[0] for p in spec["top"]] + [p[0] for p in spec["belt"]]
    for a, b in spec["screens"] + spec["sides"]:
        keys += [a, b]
    keys += [0.04, L - 0.04]
    ys = sorted(set(round(y, 4) for y in ys + keys if 0 <= y <= L))
    out = []
    for y in ys:                                   # drop slivers
        if not out or y - out[-1] > 0.025 or y in keys:
            if out and y - out[-1] <= 0.025:
                out[-1] = y
            else:
                out.append(y)
    return out


def add_box(bm, centre, size, mat, bevel=0.0, segs=1):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    cx, cy, cz = centre
    for v in verts:
        v.co = Vector((v.co.x * size[0] + cx, v.co.y * size[1] + cy, v.co.z * size[2] + cz))
    faces = list({f for v in verts for f in v.link_faces})
    for f in faces:
        f.material_index = mat
    if bevel > 0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segs, affect='EDGES', profile=0.5,
                        clamp_overlap=True, material=mat)
    return verts


def lathe(bm, profile, segs, mat, centre, closed=True, flip=False):
    """Revolves [(radius, x), ...] around the X axis through centre. flip mirrors x (wheels on the other side)."""
    cx, cy, cz = centre
    rings = []
    for r, x in profile:
        xx = cx + (-x if flip else x)
        if r < 1e-5:
            rings.append([bm.verts.new((xx, cy, cz))])
        else:
            rings.append([bm.verts.new((xx, cy + r * math.cos(2 * math.pi * s / segs), cz + r * math.sin(2 * math.pi * s / segs)))
                          for s in range(segs)])
    pairs = list(zip(rings, rings[1:])) + ([(rings[-1], rings[0])] if closed else [])
    for a, b in pairs:
        for s in range(segs):
            s2 = (s + 1) % segs
            if len(a) == 1:
                f = bm.faces.new((a[0], b[s], b[s2]) if not flip else (a[0], b[s2], b[s]))
            elif len(b) == 1:
                f = bm.faces.new((a[s], b[0], a[s2]) if not flip else (a[s2], b[0], a[s]))
            else:
                quad = (a[s], b[s], b[s2], a[s2])
                f = bm.faces.new(quad if not flip else tuple(reversed(quad)))
            f.material_index = mat


# ------------------------------------------------------------------------------------------------ the body
def build_body(spec, lod):
    step = (0.10, 0.22, 0.55)[lod]
    bm = bmesh.new()
    ys = stations(spec, step)
    rings, cabin = [], []
    for y in ys:
        pts, c = section(spec, y)
        rings.append([bm.verts.new((x, y, z)) for x, z in ring(pts)])
        cabin.append(c)
    n = len(rings[0])
    glass = []
    for i in range(len(rings) - 1):
        ym = (ys[i] + ys[i + 1]) * 0.5
        cm = (cabin[i] + cabin[i + 1]) * 0.5
        for k in range(n):
            a, b = rings[i], rings[i + 1]
            k2 = (k + 1) % n
            f = bm.faces.new((a[k], b[k], b[k2], a[k2]))
            band = band_of(k)
            mat = M["Paint"]
            if band == 0:
                mat = M["Trim"]
            elif band in (5, 6) and in_ranges(ym, spec["screens"]):
                mat = M["Glass"]
            elif band == 4 and cm > 0.7 and in_ranges(ym, spec["sides"]):
                mat = M["Glass"]
            f.material_index = mat
            if mat == M["Glass"]:
                glass.append(f)
    front = bm.faces.new(list(reversed(rings[0])))
    rear = bm.faces.new(rings[-1])
    front.material_index = rear.material_index = M["Paint"]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])

    # recessed glass in a rubber frame
    if lod == 0 and glass:
        remaining = set(glass)
        while remaining:
            seed = remaining.pop()
            region, stack = {seed}, [seed]
            while stack:
                f = stack.pop()
                for e in f.edges:
                    for g in e.link_faces:
                        if g in remaining:
                            remaining.discard(g)
                            region.add(g)
                            stack.append(g)
            res = bmesh.ops.inset_region(bm, faces=list(region), thickness=0.022, depth=-0.014, use_even_offset=True)
            for f in res["faces"]:
                f.material_index = M["Trim"]
    return bm


def wheel_centres(spec):
    x = spec["W"] * 0.5 - spec["tw"] * 0.5 - 0.035
    yf, yr = spec["ax_f"], spec["ax_f"] + spec["WB"]
    R = spec["R"]
    # the car's left side is +X (nose toward -Y)
    return {"FL": (x, yf, R), "FR": (-x, yf, R), "RL": (x, yr, R), "RR": (-x, yr, R)}


def details(bm, spec, lod):
    """Bumpers, grille, lights, plates, mirrors, handles, interior, police kit."""
    L, W = spec["L"], spec["W"]
    hw = W * 0.5
    van = spec.get("van", False)
    zl = curve(spec["top"], 0.0)                               # top of the front face
    # bumpers
    add_box(bm, (0, -0.035, 0.37), (W * 0.985, 0.16, 0.18), M["Trim"], bevel=0.035 if lod == 0 else 0, segs=2)
    add_box(bm, (0, L + 0.035, 0.40), (W * 0.985, 0.16, 0.18), M["Trim"], bevel=0.035 if lod == 0 else 0, segs=2)
    # grille and headlights on the front face
    zg = min(zl - 0.10, 0.62)
    add_box(bm, (0, -0.008, zg), (W * 0.36, 0.03, 0.11), M["Trim"])
    for s in (-1, 1):
        add_box(bm, (s * (hw - 0.24), -0.012, zg), (0.30, 0.035, 0.11), M["Headlight"], bevel=0.012 if lod == 0 else 0)
        add_box(bm, (s * (hw - 0.065), 0.0, zg), (0.07, 0.03, 0.09), M["Indicator"])
        # rear lights: tall clusters at the corners
        add_box(bm, (s * (hw - 0.16), L + 0.008, (0.80 if not van else 0.95)), (0.22, 0.03, 0.22 if not van else 0.42), M["Taillight"])
    # number plates (white front, yellow rear, as in the UK)
    add_box(bm, (0, -0.12, 0.36), (0.52, 0.015, 0.11), M["PlateFront"])
    add_box(bm, (0, L + 0.012, 0.62 if not van else 0.66), (0.52, 0.015, 0.11), M["PlateRear"])
    if lod > 0:
        return
    # door mirrors at the foot of the windscreen pillar, just behind the windscreen's lower edge
    ym = spec["sides"][0][0] + 0.06
    zm = curve(spec["belt"], ym) + 0.08
    for s in (-1, 1):
        add_box(bm, (s * (hw + 0.035), ym, zm - 0.02), (0.07, 0.05, 0.05), M["Trim"])          # arm
        add_box(bm, (s * (hw + 0.10), ym + 0.02, zm), (0.12, 0.06, 0.11), M["Trim"], bevel=0.015)
    # door handles under each side window
    for a, b in spec["sides"]:
        yh = b - 0.20
        zh = curve(spec["belt"], yh) - 0.08
        for s in (-1, 1):
            add_box(bm, (s * (hw + 0.004), yh, zh), (0.012, 0.13, 0.025), M["Chrome"])
    R, yf, yr = spec["R"], spec["ax_f"], spec["ax_f"] + spec["WB"]
    zb = 0.21
    for s in (-1, 1):
        xs = s * (hw + 0.006)
        # door shut lines: thin dark gaps at the front and back of each door, sill to belt
        for a, b in (spec["sides"] if not van else [spec["sides"][0]]):
            for yl in (a - 0.07, b + 0.05):
                zt = curve(spec["belt"], yl)
                add_box(bm, (xs, yl, (zb + 0.12 + zt) * 0.5), (0.004, 0.010, zt - zb - 0.14), M["Trim"])
        # rubbing strip along the doors (very 1990s) and a dark sill between the arches
        y0, y1 = yf + R + 0.14, yr - R - 0.14
        zr = (curve(spec["belt"], (y0 + y1) / 2) + zb) * 0.5 + 0.02
        add_box(bm, (s * (hw + 0.014), (y0 + y1) / 2, zr), (0.028, y1 - y0, 0.055), M["Trim"], bevel=0.008)
        add_box(bm, (s * (hw - 0.01), (y0 + y1) / 2, zb + 0.05), (0.03, y1 - y0 + 0.1, 0.09), M["Trim"])
        # wheel-arch lips: a dark plastic arc round each arch
        for ya in (yf, yr):
            for i in range(9):
                a0 = math.radians(i * 180 / 9)
                a1 = math.radians((i + 1) * 180 / 9)
                am = (a0 + a1) * 0.5
                rr = R + 0.085
                yc, zc = ya + rr * math.cos(am), R + 0.035 + rr * math.sin(am)
                seg = 2 * rr * math.sin((a1 - a0) / 2) + 0.01
                verts = add_box(bm, (0, 0, 0), (0.035, seg, 0.045), M["Trim"])
                # tangent to the arch: a box lying along Y turned by (angle - 90 degrees) about X
                rot = Matrix.Rotation(am - math.pi / 2, 4, 'X')
                for v in verts:
                    v.co = rot @ v.co
                    v.co += Vector((s * (hw + 0.012), yc, zc))
        # the pillar between the side windows in black
        for (a, b), (c, d) in zip(spec["sides"], spec["sides"][1:]):
            ym2 = (b + c) * 0.5
            zt2 = curve(spec["top"], ym2)
            zs2 = curve(spec["belt"], ym2)
            pts, _ = section(spec, ym2)
            xp = pts[5][0] * 0.5 + pts[4][0] * 0.5 + 0.008
            add_box(bm, (s * xp, ym2, (zs2 + zt2) * 0.5 - 0.02), (0.012, c - b + 0.02, zt2 - zs2 - 0.10), M["Trim"])
    # wipers resting at the foot of the windscreen
    ys0 = spec["screens"][0][0] + 0.06
    zw = curve(spec["top"], ys0) + 0.015
    for s in (-1, 1):
        add_box(bm, (s * 0.25, ys0, zw), (0.45, 0.02, 0.015), M["Trim"])
    # bonnet shut line just ahead of the windscreen, and the boot lid line on a three-box saloon
    yb = spec["screens"][0][0] - 0.06
    add_box(bm, (0, yb, curve(spec["top"], yb) + 0.012), (W * 0.80, 0.010, 0.006), M["Trim"])
    if not van and len(spec["screens"]) > 1:
        yt = spec["screens"][1][1] + 0.06
        if yt < L - 0.15:
            add_box(bm, (0, yt, curve(spec["top"], yt) + 0.012), (W * 0.80, 0.010, 0.006), M["Trim"])
    # a chrome strip over the grille
    add_box(bm, (0, -0.015, zg + 0.065), (W * 0.40, 0.02, 0.015), M["Chrome"])
    if van:
        # rear doors: two small windows and a centre seam
        for s in (-1, 1):
            add_box(bm, (s * 0.42, L + 0.006, 1.55), (0.58, 0.02, 0.45), M["Glass"])
        add_box(bm, (0, L + 0.008, 1.05), (0.012, 0.02, 1.7), M["Trim"])
    # a dark interior so the cabin never looks hollow through the glass
    y0, y1 = spec["screens"][0][1] - 0.1, spec["sides"][-1][1] if not van else spec["sides"][0][1] + 0.3
    zi = curve(spec["belt"], (y0 + y1) / 2)
    add_box(bm, (0, (y0 + y1) / 2, zi - 0.05), (W * 0.82, y1 - y0, 0.55), M["Interior"])
    for yseat in ([y0 + 0.65] if van else [y0 + 0.7, y0 + 1.45]):
        if yseat < y1 - 0.2:
            roof = curve(spec["top"], yseat)
            top = min(zi + 0.55, roof - 0.12)               # seat backs stay well under the roof
            for s in (-1, 1):
                add_box(bm, (s * 0.38, yseat, (zi + top) * 0.5), (0.48, 0.12, top - zi), M["Interior"], bevel=0.04)
    # exhaust at the back
    add_box(bm, (-hw * 0.55, L - 0.05, 0.26), (0.07, 0.25, 0.07), M["Trim"])
    if spec.get("police"):
        yr = (spec["top"][5][0] + 1.0)
        zr = curve(spec["top"], yr) + 0.025
        add_box(bm, (0, yr, zr + 0.06), (1.20, 0.28, 0.10), M["Trim"], bevel=0.02)
        for s in (-1, 1):
            add_box(bm, (s * 0.38, yr, zr + 0.12), (0.40, 0.24, 0.08), M["LightBlue"], bevel=0.015)
        # Battenburg livery: alternating blue and yellow blocks along both flanks
        y, i = 0.45, 0
        while y < L - 0.45:
            yb = min(y + 0.42, L - 0.45)
            for s in (-1, 1):
                zc = curve(spec["belt"], (y + yb) / 2) - 0.21
                add_box(bm, (s * (hw + 0.006), (y + yb) / 2, zc), (0.006, yb - y, 0.20),
                        M["PoliceBlue"] if i % 2 == 0 else M["PoliceYellow"])
            y, i = yb, i + 1


def cut_wheel_arches(ob, spec):
    """Boolean the wheel arches out of the body; the arch walls get the dark trim material."""
    R = spec["R"]
    cutters = []
    for key, (x, y, z) in wheel_centres(spec).items():
        bm = bmesh.new()
        lathe(bm, [(0.0, -0.32), (R + 0.065, -0.32), (R + 0.065, 0.40), (0.0, 0.40)], 28, 0, (0, 0, 0), closed=False)
        me = bpy.data.meshes.new("cut")
        bm.to_mesh(me)
        bm.free()
        cut = bpy.data.objects.new("cut_" + key, me)
        bpy.context.scene.collection.objects.link(cut)
        me.materials.append(bpy.data.materials["Trim"])
        # inner face of the cylinder sits inboard of the tyre; the cutter runs outward past the body side
        side = 1 if x > 0 else -1
        cut.location = (x + side * 0.0, y, z + 0.035)
        cut.scale = (side, 1, 1)
        cutters.append(cut)
        mod = ob.modifiers.new("arch_" + key, 'BOOLEAN')
        mod.operation = 'DIFFERENCE'
        mod.solver = 'EXACT'
        mod.object = cut
        try:
            mod.material_mode = 'TRANSFER'
        except Exception:
            pass
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    new_me = bpy.data.meshes.new_from_object(ob.evaluated_get(deps))
    old = ob.data
    ob.modifiers.clear()
    ob.data = new_me
    bpy.data.meshes.remove(old)
    for c in cutters:
        bpy.data.objects.remove(c, do_unlink=True)


def build_wheel(spec, lod, flip):
    R, tw = spec["R"], spec["tw"]
    rr = R * 0.62
    segs = (28, 14)[lod]
    bm = bmesh.new()
    h = tw * 0.5
    lathe(bm, [(rr, -h * 0.92), (R - 0.04, -h), (R, -h + 0.035), (R, h - 0.035), (R - 0.04, h), (rr, h * 0.92)],
          segs, M["Tyre"], (0, 0, 0), closed=True, flip=flip)
    # the hubcap on the outside, a dark disc inside
    lathe(bm, [(0.0, h * 0.80), (rr * 0.22, h * 0.84), (rr * 0.30, h * 0.74), (rr * 0.80, h * 0.80), (rr, h * 0.90)],
          segs, M["Rim"], (0, 0, 0), closed=False, flip=flip)
    lathe(bm, [(rr, -h * 0.90), (0.0, -h * 0.70)], segs, M["Trim"], (0, 0, 0), closed=False, flip=flip)
    if lod == 0:
        for i in range(4):
            a = 2 * math.pi * i / 4 + math.pi / 4
            add_box(bm, ((h * 0.86) * (-1 if flip else 1), rr * 0.42 * math.cos(a), rr * 0.42 * math.sin(a)),
                    (0.02, 0.03, 0.03), M["Chrome"])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


# ------------------------------------------------------------------------------------------------ assembly and export
def ensure_materials():
    for name in MATS:
        if name in bpy.data.materials:
            continue
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        col = PREVIEW_COL[name]
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (*col, 1)
            bsdf.inputs["Roughness"].default_value = {"Paint": 0.35, "Glass": 0.05, "Chrome": 0.15, "Tyre": 0.9}.get(name, 0.6)
            if name in ("Chrome",):
                bsdf.inputs["Metallic"].default_value = 1.0
            if name in ("Headlight", "Taillight", "Indicator", "LightBlue"):
                try:
                    bsdf.inputs["Emission Color"].default_value = (*col, 1)
                    bsdf.inputs["Emission Strength"].default_value = 0.6
                except KeyError:
                    pass
        m.diffuse_color = (*col, 1)


def mesh_object(name, bm, parent, smooth_angle=38):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for mname in MATS:
        me.materials.append(bpy.data.materials[mname])
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = parent
    for p in me.polygons:
        p.use_smooth = True
    try:
        me.set_sharp_from_angle(angle=math.radians(smooth_angle))
    except AttributeError:
        pass
    return ob


def build_car(name, spec, offset_x=0.0):
    root = bpy.data.objects.new("Car_" + name, None)
    bpy.context.scene.collection.objects.link(root)
    yc = spec["ax_f"] + spec["WB"] * 0.5            # origin midway between the axles
    tris = []
    for lod in range(3):
        # 1. the closed body shell alone, shifted so the origin is midway between the axles
        bm = build_body(spec, lod)
        bmesh.ops.translate(bm, verts=bm.verts[:], vec=Vector((0, -yc, 0)))
        ob = mesh_object(f"Body_LOD{lod}", bm, root)
        # 2. the arches are cut from the shell only: detail boxes that overlap the shell make the boolean
        #    input self-intersecting, and the exact solver then threw the whole shell away (first try)
        cut_wheel_arches(ob, dict(spec, ax_f=spec["ax_f"] - yc))
        names = [m.name for m in ob.data.materials]
        if names[:len(MATS)] != MATS:
            raise RuntimeError(f"material slots changed by the boolean: {names}")
        # 3. bumpers, lights, trim and the rest, added afterwards in the front-origin frame
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bmesh.ops.translate(bm, verts=bm.verts[:], vec=Vector((0, yc, 0)))
        details(bm, spec, lod)
        bmesh.ops.translate(bm, verts=bm.verts[:], vec=Vector((0, -yc, 0)))
        bm.to_mesh(ob.data)
        bm.free()
        for p in ob.data.polygons:
            p.use_smooth = True
        try:
            ob.data.set_sharp_from_angle(angle=math.radians(38))
        except AttributeError:
            pass
        tris.append(sum(len(p.vertices) - 2 for p in ob.data.polygons))
    centres = wheel_centres(dict(spec, ax_f=spec["ax_f"] - yc))
    wtris = 0
    for key, (x, y, z) in centres.items():
        holder = bpy.data.objects.new("Wheel_" + key, None)
        bpy.context.scene.collection.objects.link(holder)
        holder.parent = root
        holder.location = (x, y, z)
        for lod in range(2):
            wb = build_wheel(spec, lod, flip=(x < 0))
            wo = mesh_object(f"Wheel_{key}_LOD{lod}", wb, holder, smooth_angle=50)
            if lod == 0:
                wtris = sum(len(p.vertices) - 2 for p in wo.data.polygons)
    root.location.x = offset_x
    print(f"CAR {name}: body tris LOD0 {tris[0]}, LOD1 {tris[1]}, LOD2 {tris[2]}; wheel {wtris} x4")
    return root


def export(root, path):
    bpy.ops.object.select_all(action='DESELECT')
    stack = [root]
    while stack:
        o = stack.pop()
        o.select_set(True)
        stack.extend(o.children)
    keep = root.location.x
    root.location.x = 0.0
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             bake_space_transform=True, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False)
    root.location.x = keep
    print("exported", path)


def preview(roots, path):
    scene = bpy.context.scene
    # hide the far detail levels in the picture
    for r in roots:
        for o in r.children_recursive:
            if "LOD1" in o.name or "LOD2" in o.name:
                o.hide_render = True
    bpy.ops.mesh.primitive_plane_add(size=60, location=(roots[len(roots) // 2].location.x, 0, 0))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("Ground")
    gm.diffuse_color = (0.22, 0.22, 0.22, 1)
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.2, 0.2, 0.2, 1)
    ground.data.materials.append(gm)
    # a 1.8 m person box for scale
    bpy.ops.mesh.primitive_cube_add(size=1, location=(roots[0].location.x - 2.4, 0, 0.9))
    bpy.context.active_object.scale = (0.45, 0.3, 1.8)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
    scene.collection.objects.link(sun)
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.42, 0.45, 0.5, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
    scene.world = world
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else ("BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_WORKBENCH")
    scene.render.resolution_x, scene.render.resolution_y = 2200, 900
    span = roots[-1].location.x - roots[0].location.x
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 35
    scene.collection.objects.link(cam)
    scene.camera = cam
    mid = (roots[0].location.x + roots[-1].location.x) * 0.5
    target = Vector((mid, 0, 0.7))
    # front three-quarter, then rear three-quarter
    for suffix, loc in (("", (mid + span * 0.22, -span * 0.62 - 6, 4.2)), ("_rear", (mid - span * 0.22, span * 0.62 + 6, 4.2))):
        cam.location = loc
        cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = path.replace(".png", suffix + ".png")
        bpy.ops.render.render(write_still=True)
        print("preview", scene.render.filepath, "engine", scene.render.engine)


def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)


def check_names(root):
    """Blender renames clashing objects to Name.001; Unity looks the parts up by their exact names."""
    bad = [o.name for o in [root] + list(root.children_recursive) if "." in o.name]
    if bad:
        raise RuntimeError(f"{root.name}: renamed parts {bad} (build each car in an empty scene)")


bpy.ops.wm.read_factory_settings(use_empty=True)
ensure_materials()
os.makedirs(OUT, exist_ok=True)
# each car is built and exported in an empty scene: built side by side, the second car's parts became
# Wheel_FL.001 and so on, and the importer could not find them (2026-11-29)
for name, spec in CARS.items():
    if ONLY and name != ONLY:
        continue
    clear_scene()
    r = build_car(name, spec)
    check_names(r)
    export(r, os.path.join(OUT, f"Car_{name}.fbx"))
if PREVIEW:
    clear_scene()
    roots, x = [], 0.0
    for name, spec in CARS.items():
        if ONLY and name != ONLY:
            continue
        roots.append(build_car(name, spec, offset_x=x))
        x += spec["W"] + 1.6
    preview(roots, PREVIEW)
