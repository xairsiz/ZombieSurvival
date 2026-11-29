"""
Dead Valley tree generator (fourth playtest, ticket MAP002: "make the trees bigger and proper").

Run headless:
    blender --background --factory-startup --python tree_gen.py -- <out_dir>

Writes one FBX per tree variant: an empty <Name> with three meshes <Name>_LOD0/1/2 (Unity builds the LOD group from
the _LODn names). Metres, Z up in Blender (exported Y up). Vertex coloured: bark along the branches, leaf clumps
darker inside and low in the crown, lighter at the outer top, so the toon shader needs no textures.

Each tree's skeleton (trunk, limbs, branches, leaf spots) is generated once as data from a seed, then meshed three
times at falling detail, so the LODs are the same tree.
"""
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.join(os.path.dirname(os.path.abspath(__file__)), "out")
os.makedirs(OUT, exist_ok=True)

# ---------------------------------------------------------------------------------------------- species
BROADLEAF = {
    # height range m, trunk radius m, limbs, branches per limb, branch angle deg, upward pull, droop, length ratio,
    # gnarl, where limbs start on the trunk, clump radius m, leaf rgb, bark rgb (+ dark marks for birch)
    "Oak":      dict(height=(10.5, 13.0), trunk=0.50, kids=(5, 7), kids2=(3, 5), spread=(55, 80), up=0.08, droop=0.05, ratio=0.66, gnarl=0.6, crown=0.38, clump=(1.35, 1.85), leaf=(0.20, 0.33, 0.12), bark=(0.30, 0.24, 0.19), marks=None),
    "Sycamore": dict(height=(12.5, 15.0), trunk=0.44, kids=(4, 6), kids2=(3, 4), spread=(35, 55), up=0.28, droop=0.0, ratio=0.62, gnarl=0.3, crown=0.33, clump=(1.5, 2.0), leaf=(0.24, 0.39, 0.14), bark=(0.42, 0.38, 0.31), marks=None),
    "Ash":      dict(height=(13.0, 16.0), trunk=0.40, kids=(4, 5), kids2=(2, 4), spread=(28, 45), up=0.35, droop=0.0, ratio=0.56, gnarl=0.25, crown=0.42, clump=(1.2, 1.6), leaf=(0.32, 0.44, 0.17), bark=(0.47, 0.46, 0.41), marks=None),
    "Birch":    dict(height=(12.0, 14.5), trunk=0.28, kids=(5, 7), kids2=(3, 4), spread=(28, 42), up=0.18, droop=0.32, ratio=0.6, gnarl=0.25, crown=0.36, clump=(0.85, 1.15), leaf=(0.40, 0.52, 0.20), bark=(0.86, 0.84, 0.80), marks=(0.17, 0.16, 0.15)),
}
AUTUMN = {"Oak": (0.62, 0.42, 0.16), "Sycamore": (0.70, 0.46, 0.14)}
CONIFER = {
    # whorl spacing, where branches start, branch length bottom->top, droop, clump shape
    "Spruce": dict(height=(13.0, 17.0), trunk=0.36, whorl=0.62, start=0.08, branch=(3.4, 0.5), droop=0.32, rise=0.0, needles=(0.17, 0.28, 0.19), bark=(0.29, 0.21, 0.16)),
    "Pine":   dict(height=(14.0, 18.0), trunk=0.38, whorl=1.1, start=0.58, branch=(2.8, 1.7), droop=0.0, rise=0.3, needles=(0.16, 0.29, 0.15), bark=(0.46, 0.30, 0.20), tuft=True),
}


SHRUB = {
    # garden and park shrubs of South Wales; flowers = (colour, share of clumps in flower)
    "Laurel":       dict(height=(1.7, 2.3), radius=(1.1, 1.5), clump=(0.45, 0.6), leaf=(0.13, 0.26, 0.10), bark=(0.28, 0.22, 0.16)),
    "Privet":       dict(height=(1.2, 1.6), radius=(0.8, 1.1), clump=(0.36, 0.48), leaf=(0.24, 0.38, 0.14), bark=(0.30, 0.24, 0.18)),
    "Hawthorn":     dict(height=(1.6, 2.2), radius=(1.0, 1.3), clump=(0.4, 0.55), leaf=(0.25, 0.39, 0.15), bark=(0.30, 0.24, 0.18), flowers=((0.93, 0.91, 0.86), 0.22)),
    "Rhododendron": dict(height=(1.6, 2.1), radius=(1.1, 1.5), clump=(0.45, 0.6), leaf=(0.14, 0.29, 0.13), bark=(0.28, 0.22, 0.16), flowers=((0.84, 0.44, 0.62), 0.25)),
    "Gorse":        dict(height=(1.0, 1.4), radius=(0.9, 1.2), clump=(0.36, 0.48), leaf=(0.19, 0.29, 0.12), bark=(0.30, 0.24, 0.18), flowers=((0.95, 0.80, 0.20), 0.35)),
}


def clamp(x, a, b):
    return max(a, min(b, x))


def perp(d, az):
    ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    a = d.cross(ref).normalized()
    b = d.cross(a)
    return (a * math.cos(az) + b * math.sin(az)).normalized()


# ---------------------------------------------------------------------------------------------- skeleton
class Skeleton:
    def __init__(self):
        self.branches = []   # (pts, radii, level)
        self.spots = []      # (pos, dir, radius, kind) kind: 'leaf' or 'needle'
        self.height = 1.0


def grow(sk, sp, rnd, start, d, length, r0, level, max_level):
    n = max(2, int(length / (0.45 if level == 0 else 0.6)))
    pts = [start.copy()]
    dd = d.normalized()
    for i in range(1, n + 1):
        j = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * sp['gnarl'] * 0.16
        dd = (dd + j + Vector((0, 0, sp['up'] * 0.1)) - Vector((0, 0, sp['droop'] * 0.09 * level))).normalized()
        pts.append(pts[-1] + dd * (length / n))
    radii = [max(0.018, r0 * (1.0 - 0.72 * i / n)) for i in range(n + 1)]
    sk.branches.append((pts, radii, level))
    if level < max_level:
        count = rnd.randint(*sp['kids']) if level == 0 else rnd.randint(*sp['kids2'])
        for c in range(count):
            t = rnd.uniform(sp['crown'], 0.9) if level == 0 else rnd.uniform(0.3, 0.92)
            idx = min(n - 1, max(1, int(t * n)))
            p = pts[idx]
            pd = (pts[idx + 1] - pts[idx]).normalized()
            az = c * 2.39996 + rnd.uniform(-0.4, 0.4) + level * 1.3
            ang = math.radians(rnd.uniform(*sp['spread']))
            cd = (pd * math.cos(ang) + perp(pd, az) * math.sin(ang)).normalized()
            cl = length * sp['ratio'] * rnd.uniform(0.78, 1.05) * ((1.0 - 0.3 * t) if level == 0 else 1.0)
            grow(sk, sp, rnd, p, cd, cl, radii[idx] * 0.62, level + 1, max_level)
        if level == 0:
            # the leader carries on above the limbs
            grow(sk, sp, rnd, pts[-1], dd, length * 0.38, radii[-1] * 1.4, 1, max_level)
    else:
        # leaves: at the tip and along the outer half of each last branch
        # (none below 3 m: the player has to see under a tree, and the crown must not swallow the camera)
        for f in (1.0, 0.55):
            k = min(n, int(f * n))
            if pts[k].z < 3.0:
                continue
            sk.spots.append((pts[k], dd, rnd.uniform(*sp['clump']) * (1.12 if f == 1.0 else 0.95), 'leaf'))


def broadleaf(name, sp, seed):
    rnd = random.Random(seed)
    sk = Skeleton()
    H = rnd.uniform(*sp['height'])
    lean = Vector((rnd.uniform(-0.06, 0.06), rnd.uniform(-0.06, 0.06), 1.0)).normalized()
    grow(sk, sp, rnd, Vector((0, 0, -0.3)), lean, H * 0.6, sp['trunk'] * rnd.uniform(0.9, 1.1), 0, 2)
    sk.height = max(p.z for b in sk.branches for p in b[0]) + 1.0
    return sk


def conifer(name, sp, seed):
    rnd = random.Random(seed)
    sk = Skeleton()
    H = rnd.uniform(*sp['height'])
    n = int(H / 0.5)
    lean = Vector((rnd.uniform(-0.03, 0.03), rnd.uniform(-0.03, 0.03), 1.0)).normalized()
    pts = [Vector((0, 0, -0.3)) + lean * (H * i / n) for i in range(n + 1)]
    radii = [max(0.03, sp['trunk'] * (1.0 - 0.92 * i / n)) for i in range(n + 1)]
    sk.branches.append((pts, radii, 0))
    z = H * sp['start']
    w = 0
    while z < H * 0.96:
        frac = clamp((z - H * sp['start']) / (H * (1 - sp['start'])), 0, 1)
        L = sp['branch'][0] * (1 - frac) + sp['branch'][1] * frac
        whorl = rnd.randint(4, 6) if sp['start'] < 0.3 else rnd.randint(3, 5)
        for b in range(whorl):
            # golden-angle turn per whorl and a loose spread: no visible spiral or stacked rings
            az = w * 2.39996 + b * 2 * math.pi / whorl + rnd.uniform(-0.5, 0.5)
            d = Vector((math.cos(az), math.sin(az), sp['rise'] - sp['droop'] * 0.5)).normalized()
            base = Vector((0, 0, -0.3)) + lean * z
            bl = L * rnd.uniform(0.8, 1.1)
            bn = max(2, int(bl / 1.0))
            bpts = [base]
            bd = d.copy()
            for i in range(1, bn + 1):
                bd = (bd - Vector((0, 0, sp['droop'] * 0.12))).normalized()
                bpts.append(bpts[-1] + bd * (bl / bn))
            sk.branches.append((bpts, [max(0.02, 0.07 * (L / 3.0) * (1 - 0.7 * i / bn)) for i in range(bn + 1)], 1))
            if sp.get('tuft'):
                # Scots pine: puffy needle tufts at the branch ends, an open crown you can see sky through
                sk.spots.append((bpts[-1], bd, max(1.1, bl * 0.55), 'tuft'))
            else:
                for f in (0.45, 1.0):
                    k = min(bn, int(f * bn))
                    sk.spots.append((bpts[k], bd, max(0.55, bl * 0.38), 'needle'))
        z += sp['whorl'] * rnd.uniform(0.7, 1.3)
        w += 1
    sk.spots.append((pts[-1] + Vector((0, 0, 0.2)), Vector((0, 0, 1)), 1.1 if sp.get('tuft') else 0.7, 'tuft' if sp.get('tuft') else 'needle'))
    sk.height = H
    return sk


def shrub(name, sp, seed):
    """A few short stems under a squashed dome of leaf clumps (no leaves near the ground on the inside)."""
    rnd = random.Random(seed)
    sk = Skeleton()
    H = rnd.uniform(*sp['height'])
    R = rnd.uniform(*sp['radius'])
    for s in range(rnd.randint(3, 5)):
        az = s * 2.39996 + rnd.uniform(-0.3, 0.3)
        top = Vector((math.cos(az) * R * 0.45, math.sin(az) * R * 0.45, H * 0.65))
        pts = [Vector((math.cos(az) * 0.08, math.sin(az) * 0.08, -0.1)), top * 0.5, top]
        sk.branches.append((pts, [0.05, 0.035, 0.02], 1))
    count = rnd.randint(14, 19)
    for i in range(count):
        z = rnd.uniform(0.0, 1.0) ** 0.8
        ang = i * 2.39996 + rnd.uniform(-0.2, 0.2)
        rr = R * math.sqrt(max(0.0, 1.0 - (z * 0.9) ** 2)) * rnd.uniform(0.6, 1.0)
        pos = Vector((math.cos(ang) * rr, math.sin(ang) * rr, H * (0.1 + 0.62 * z)))
        d = (pos - Vector((0, 0, H * 0.3))).normalized()
        sk.spots.append((pos, d, rnd.uniform(*sp['clump']), 'leaf'))
    sk.height = H
    return sk


# ---------------------------------------------------------------------------------------------- meshing
class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.color.new("Col")
        self.normals = {}   # leaf vertices -> foliage normal (bark keeps its smooth normal)

    def paint(self, faces, c):
        for f in faces:
            for l in f.loops:
                l[self.col] = c

    def tube(self, pts, radii, ring, color_at, flare=False):
        if flare:
            # root flare: the trunk widens where it meets the ground
            radii = list(radii)
            radii[0] *= 1.45
            if len(radii) > 2:
                radii[1] *= 1.12
        rings = []
        x_prev = None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if x_prev is None:
                ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
                x = d.cross(ref).normalized()
            else:
                x = (x_prev - d * x_prev.dot(d)).normalized()   # carry the frame along so the tube doesn't twist
            y = d.cross(x)
            x_prev = x
            rings.append([self.bm.verts.new(p + (x * math.cos(2 * math.pi * k / ring) + y * math.sin(2 * math.pi * k / ring)) * radii[i]) for k in range(ring)])
        for i in range(len(rings) - 1):
            c = color_at(i, len(rings))
            for k in range(ring):
                f = self.bm.faces.new((rings[i][k], rings[i][(k + 1) % ring], rings[i + 1][(k + 1) % ring], rings[i + 1][k]))
                self.paint([f], c)

    def blob(self, centre, radius, scale, rot, colour, jitter, rnd, subdiv, crown, speck=None):
        m = Matrix.Translation(centre) @ rot @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
        res = bmesh.ops.create_icosphere(self.bm, subdivisions=subdiv, radius=radius, matrix=m)
        verts = res['verts']
        for v in verts:
            off = v.co - centre
            if off.length > 1e-4:
                v.co += off.normalized() * rnd.uniform(-jitter, jitter) * radius
        # foliage normals: mostly pointing out from the whole crown, a little from the clump, so the light wraps the
        # crown as one soft shape instead of lighting every clump's facets on their own
        for v in verts:
            a = v.co - centre
            b = v.co - crown(v.co)
            n = (a.normalized() if a.length > 1e-4 else Vector((0, 0, 1))) * 0.4 + (b.normalized() if b.length > 1e-4 else Vector((0, 0, 1))) * 0.6
            self.normals[v] = n.normalized()
        faces = sorted({f for v in verts for f in v.link_faces}, key=lambda f: tuple(f.calc_center_median()))
        self.paint(faces, colour)
        if speck:
            col, share, r = speck
            self.paint([f for f in faces if r.random() < share], col)


def bark_colour(sp, rnd):
    base = sp['bark']
    marks = sp.get('marks')

    def at(i, n):
        if marks and rnd.random() < 0.18:
            c = marks
        else:
            k = rnd.uniform(0.88, 1.08) * (0.8 + 0.2 * i / max(1, n))
            c = (base[0] * k, base[1] * k, base[2] * k)
        return (clamp(c[0], 0, 1), clamp(c[1], 0, 1), clamp(c[2], 0, 1), 1.0)
    return at


def leaf_colour(sp, leaf, pos, sk, rnd):
    h = clamp(pos.z / max(1.0, sk.height), 0, 1)
    out = clamp(Vector((pos.x, pos.y)).length / max(1.0, sk.height * 0.45), 0, 1)
    k = (0.5 + 0.38 * h + 0.22 * out) * rnd.uniform(0.9, 1.1)
    return (clamp(leaf[0] * k, 0, 1), clamp(leaf[1] * k, 0, 1), clamp(leaf[2] * k, 0, 1), 1.0)


def mesh_lod(sk, sp, lod, seed, leaf):
    rnd = random.Random(seed * 31 + lod)
    B = Builder()
    bark = bark_colour(sp, rnd)
    kind0 = sk.spots[0][3] if sk.spots else 'leaf'
    spruce = kind0 == 'needle'
    for pts, radii, level in sk.branches:
        if lod == 2 and level > 1:
            continue
        if level >= 2 and max(p.z for p in pts) < 3.2:
            continue   # a twig below the crown with its leaves stripped reads as a dead stick at knee height
        if lod == 1 and level > 1 and rnd.random() < 0.5:
            continue
        if spruce and level >= 1 and (lod > 0 or rnd.random() < 0.35):
            continue   # spruce branches hide inside the needle mats: only some at close range, none further out
        ring = [10, 6, 5][min(level, 2)] if lod == 0 else [6, 4, 3][min(level, 2)]
        if lod == 2:
            ring = 5 if level == 0 else 3
        if spruce and level >= 1:
            ring = 3
        B.tube(pts, radii, ring, bark, flare=(level == 0))

    # the point a crown's normals radiate from: the middle of the leaves for broadleaves, the trunk for conifers
    if kind0 == 'leaf':
        c = Vector((0, 0, 0))
        for pos, _, _, _ in sk.spots:
            c += pos
        c /= max(1, len(sk.spots))
        c.z -= min(0.8, sk.height * 0.12)
        crown = lambda p, c=c: c
    else:
        lift = 0.6 if spruce else 1.0
        crown = lambda p, lift=lift: Vector((0, 0, p.z - lift))

    if lod < 2:
        for i, (pos, d, r, kind) in enumerate(sk.spots):
            small = sk.height < 3.0   # a shrub has too few clumps to lose half of them
            if lod == 1 and i % 2 == 1 and not small:
                continue
            rr = r * (1.0 if lod == 0 else 1.05 if small else 1.22)
            c = leaf_colour(sp, leaf, pos, sk, rnd)
            fl = sp.get('flowers')
            # blossom: up close, small tufts of flower colour sitting on the clump; further out (LOD1) a tint, which is
            # how blossom reads at a distance anyway. The same clumps bloom at every level (own random stream).
            bloom = bool(fl) and pos.z > sk.height * 0.25 and random.Random(seed * 7 + i).random() < min(1.0, fl[1] * 2.5)
            if bloom and lod > 0:
                c = tuple(c[k] * 0.82 + fl[0][k] * 0.18 for k in range(3)) + (1.0,)
            if kind == 'needle':
                # a flattened, drooping needle mat along the branch
                # its outer end droops, and each mat differs a little in size and tilt (flat equal plates read as a pagoda)
                rot = Matrix.Rotation(math.atan2(d.y, d.x), 4, 'Z') @ Matrix.Rotation(rnd.uniform(0.2, 0.45), 4, 'Y') @ Matrix.Rotation(rnd.uniform(-0.25, 0.25), 4, 'X')
                rr *= rnd.uniform(0.85, 1.2)
                B.blob(pos - d * rr * 0.2, rr, (1.0, 0.8, 0.5), rot, c, 0.2, rnd, 1, crown)
            elif kind == 'tuft':
                rot = Matrix.Rotation(rnd.uniform(0, 6.283), 4, 'Z')
                B.blob(pos + Vector((0, 0, rr * 0.15)), rr, (1.0, 0.9, 0.7), rot, c, 0.12, rnd, 2 if lod == 0 else 1, crown)
            else:
                rot = Matrix.Rotation(rnd.uniform(0, 6.283), 4, 'Z') @ Matrix.Rotation(rnd.uniform(-0.3, 0.3), 4, 'X')
                centre = pos + d * rr * 0.25
                B.blob(centre, rr, (1.0, 1.0, 0.8), rot, c, 0.1, rnd, 2 if lod == 0 else 1, crown)
                if bloom and lod == 0:
                    fr = random.Random(seed * 13 + i)
                    for _ in range(6 if fl[1] > 0.3 else 4):
                        out = (d + Vector((fr.uniform(-0.8, 0.8), fr.uniform(-0.8, 0.8), fr.uniform(0.0, 0.9)))).normalized()
                        k = fr.uniform(0.9, 1.05)
                        fc = (clamp(fl[0][0] * k, 0, 1), clamp(fl[0][1] * k, 0, 1), clamp(fl[0][2] * k, 0, 1), 1.0)
                        spot = centre + Vector((out.x, out.y, out.z * 0.8)) * rr * 0.9
                        B.blob(spot, rr * 0.2, (1.0, 1.0, 0.7), Matrix.Rotation(fr.uniform(0, 6.283), 4, 'Z'), fc, 0.05, fr, 1, crown)
    elif spruce:
        # far away a spruce is its silhouette: a stack of wide discs round the trunk, narrowing to the top
        bands = {}
        for pos, d, r, kind in sk.spots:
            bands.setdefault(int(pos.z / 2.2), []).append((pos, r))
        for band, items in sorted(bands.items()):
            z = sum(p.z for p, _ in items) / len(items)
            reach = max(Vector((p.x, p.y)).length + r * 0.6 for p, r in items)
            col = leaf_colour(sp, leaf, Vector((reach * 0.6, 0, z)), sk, rnd)
            B.blob(Vector((0, 0, z)), reach, (1.0, 1.0, 0.5), Matrix.Rotation(rnd.uniform(0, 6.283), 4, 'Z'), col, 0.1, rnd, 1, crown)
    else:
        # far away: the crown as a handful of big clumps where the small ones were
        groups = {}
        for pos, d, r, kind in sk.spots:
            key = (round(pos.x / 4.5), round(pos.y / 4.5), round(pos.z / 4.5))
            groups.setdefault(key, []).append((pos, r))
        for items in groups.values():
            c = Vector((0, 0, 0))
            for p, r in items:
                c += p
            c /= len(items)
            spread = max((p - c).length + r for p, r in items)
            col = leaf_colour(sp, leaf, c, sk, rnd)
            shape = (1.0, 0.9, 0.55) if kind0 == 'tuft' else (1.0, 1.0, 0.8)
            B.blob(c, min(spread, 4.0), shape, Matrix.Rotation(rnd.uniform(0, 6.283), 4, 'Z'), col, 0.1, rnd, 1, crown)
    return B


# ---------------------------------------------------------------------------------------------- export
def export(name, builders):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    root = bpy.data.objects.new(name, None)
    scene.collection.objects.link(root)
    tris = []
    for lod, B in enumerate(builders):
        bm = B.bm
        bm.normal_update()
        for f in bm.faces:
            f.smooth = True
        bm.verts.index_update()
        normals = [B.normals.get(v) or v.normal.copy() for v in bm.verts]
        me = bpy.data.meshes.new(f"{name}_LOD{lod}")
        bm.to_mesh(me)
        bm.free()
        me.normals_split_custom_set_from_vertices(normals)
        if "Col" in me.color_attributes:
            me.color_attributes.active_color = me.color_attributes["Col"]
            me.color_attributes.render_color_index = me.color_attributes.active_color_index
        tris.append(sum(len(p.vertices) - 2 for p in me.polygons))
        ob = bpy.data.objects.new(f"{name}_LOD{lod}", me)
        scene.collection.objects.link(ob)
        ob.parent = root
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             bake_space_transform=True, mesh_smooth_type='OFF', colors_type='SRGB',
                             add_leaf_bones=False, bake_anim=False)
    print(f"TREE {name}: height {current_height:.1f} m, tris LOD0 {tris[0]}, LOD1 {tris[1]}, LOD2 {tris[2]} -> {path}")


MODE = argv[1] if len(argv) > 1 else "all"   # trees | shrubs | all
variants = []
for name, n in (("Oak", 3), ("Sycamore", 2), ("Ash", 2), ("Birch", 2)):
    for i in range(n):
        variants.append((f"Tree_{name}_{i + 1}", name, BROADLEAF[name], BROADLEAF[name]['leaf'], 1000 + len(variants) * 17, False))
for name, n in (("Oak", 1), ("Sycamore", 1)):
    variants.append((f"Tree_{name}_Autumn", name, BROADLEAF[name], AUTUMN[name], 5000 + len(variants) * 13, False))
for name, n in (("Spruce", 2), ("Pine", 2)):
    for i in range(n):
        variants.append((f"Tree_{name}_{i + 1}", name, CONIFER[name], CONIFER[name]['needles'], 3000 + len(variants) * 23, True))

if MODE == "shrubs":
    variants = []
for name, n in (("Laurel", 2), ("Privet", 2), ("Hawthorn", 1), ("Rhododendron", 1), ("Gorse", 1)):
    if MODE == "trees":
        break
    for i in range(n):
        variants.append((f"Shrub_{name}_{i + 1}", name, SHRUB[name], SHRUB[name]['leaf'], 7000 + len(variants) * 29, "shrub"))

for vname, species, sp, leaf, seed, kind in variants:
    sk = shrub(vname, sp, seed) if kind == "shrub" else conifer(vname, sp, seed) if kind else broadleaf(vname, sp, seed)
    current_height = sk.height
    export(vname, [mesh_lod(sk, sp, lod, seed, leaf) for lod in range(3)])
print("TREES DONE", len(variants))
