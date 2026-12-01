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


# ---------------------------------------------------------------------------------------------- rework 2: cards
# Rework 2 (ART008): the crown is no longer faceted vertex-coloured clumps but alpha-cut leaf cards from the leaf
# atlas (Tools/Blender/leaf_atlas.py, 4 x 4 cells of photo-leaf twig sprays), and the bark is a tube with real UVs
# for the Poly Haven bark photos. Per vertex:
#   UV0   bark: metres around / along over the bark tile; leaves: the atlas cell
#   UV1   wind: x = trunk sway weight ((height / tree height)^1.5), y = flutter (leaf card tips 1, bark ~0)
#   COLOR r = ambient occlusion inside the crown, g = hue jitter (0.5 neutral), b = wind phase, a = 1
# Submesh 0 is bark, submesh 1 leaves (material slots "Bark", "Leaves").
CELLS = {
    "Oak": (0, 1), "Sycamore": (2, 3), "Ash": (4, 5), "Birch": (6,), "Pine": (7,), "Spruce": (15,),
    "Laurel": (10,), "Privet": (11,), "Hawthorn": (12,), "Rhododendron": (13,), "Gorse": (14,),
}
AUTUMN_CELLS = {"Oak": (8,), "Sycamore": (9,)}
CARD = {   # LOD0 card size (m): one atlas cell = one twig spray this big
    "Oak": 1.3, "Sycamore": 1.4, "Ash": 1.35, "Birch": 1.0, "Pine": 1.4, "Spruce": 1.5,
    "Laurel": 0.85, "Privet": 0.72, "Hawthorn": 0.76, "Rhododendron": 0.88, "Gorse": 0.7,
}
BARK_TILE = {   # bark photo size in metres (around, along): Poly Haven's measured dimensions
    "Oak": (1.0, 2.0), "Sycamore": (1.5, 1.5), "Ash": (1.4, 1.4), "Birch": (1.2, 1.2), "Pine": (2.0, 2.0),
    "Spruce": (1.7, 1.7),
}


def cell_uv(cell):
    col, row = cell % 4, cell // 4
    e = 2.0 / 2048.0
    return col / 4 + e, 1 - (row + 1) / 4 + e, (col + 1) / 4 - e, 1 - row / 4 - e


class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.wind = self.bm.loops.layers.uv.new("Wind")
        self.col = self.bm.loops.layers.float_color.new("Col")
        self.normals = {}   # card vertices -> crown-blended normal (bark keeps its smooth normal)

    def face(self, verts, uvs, winds, cols, mat):
        f = self.bm.faces.new(verts)
        f.material_index = mat
        for l, uv, w, c in zip(f.loops, uvs, winds, cols):
            l[self.uv].uv = uv
            l[self.wind].uv = w
            l[self.col] = c
        return f

    def tube(self, pts, radii, ring, tile, H, level, phase, flare=False):
        if flare:
            radii = list(radii)
            radii[0] *= 1.45
            if len(radii) > 2:
                radii[1] *= 1.12
        rings = []
        x_prev = None
        rep = max(1, round(2 * math.pi * sum(radii) / len(radii) / tile[0]))
        vlen = [0.0]
        for i in range(1, len(pts)):
            vlen.append(vlen[-1] + (pts[i] - pts[i - 1]).length)
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if x_prev is None:
                ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
                x = d.cross(ref).normalized()
            else:
                x = (x_prev - d * x_prev.dot(d)).normalized()
            y = d.cross(x)
            x_prev = x
            # ring + 1 vertices: the last repeats the first with u = rep (a clean UV seam)
            rings.append([self.bm.verts.new(p + (x * math.cos(2 * math.pi * k / ring) + y * math.sin(2 * math.pi * k / ring)) * radii[i]) for k in range(ring)])
        n = len(pts)
        for i in range(n - 1):
            for k in range(ring):
                vs = (rings[i][k], rings[i][(k + 1) % ring], rings[i + 1][(k + 1) % ring], rings[i + 1][k])
                us = (k / ring * rep, (k + 1) / ring * rep, (k + 1) / ring * rep, k / ring * rep)
                vv = (vlen[i] / tile[1], vlen[i] / tile[1], vlen[i + 1] / tile[1], vlen[i + 1] / tile[1])
                ws, cs = [], []
                for j, vert in enumerate(vs):
                    z = vert.co.z
                    sway = clamp(z / max(1.0, H), 0, 1) ** 1.5
                    t = (i + (1 if j >= 2 else 0)) / max(1, n - 1)
                    flex = (0.0, 0.04, 0.14)[min(level, 2)] * t
                    ws.append((sway, flex))
                    ao = clamp(0.62 + 0.38 * clamp(z / 1.6, 0, 1), 0, 1) if level == 0 else 0.85
                    cs.append((ao, 0.5, phase, 1.0))
                self.face(vs, [(us[j], vv[j]) for j in range(4)], ws, cs, 0)

    def card(self, base, up, side, size, cell, mirror, crown_c, H, ao, hue, phase, flutter_base=0.3):
        """one leaf card: its bottom edge (the twig's base in the atlas cell) at base, growing along up."""
        u0, v0, u1, v1 = cell_uv(cell)
        if mirror:
            u0, u1 = u1, u0
        hs = side * (size * 0.5)
        bl, br = base - hs, base + hs
        tl, tr = bl + up * size, br + up * size
        vs = [self.bm.verts.new(p) for p in (bl, br, tr, tl)]
        n_card = side.cross(up).normalized()
        out = (base + up * size * 0.5) - crown_c
        if out.length > 1e-4 and n_card.dot(out) < 0:
            n_card = -n_card
        for v in vs:
            cn = v.co - crown_c
            cn = cn.normalized() if cn.length > 1e-4 else Vector((0, 0, 1))
            self.normals[v] = (cn * 0.7 + n_card * 0.3).normalized()
        ws = []
        for j, v in enumerate(vs):
            sway = clamp(v.co.z / max(1.0, H), 0, 1) ** 1.5
            ws.append((sway, 1.0 if j >= 2 else flutter_base))
        cs = [(ao, hue, phase, 1.0)] * 4
        self.face(vs, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], ws, cs, 1)


def rand_unit(rnd):
    while True:
        v = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1)))
        if 0.05 < v.length <= 1.0:
            return v.normalized()


def card_frame(up, rnd, face_up=0.45):
    """a side axis for a card growing along up: random roll, biased so the card face tilts toward the sky."""
    ref = Vector((0, 0, 1)) if abs(up.z) < 0.9 else Vector((1, 0, 0))
    a = up.cross(ref).normalized()
    b = up.cross(a).normalized()
    roll = rnd.uniform(-math.pi, math.pi) * (1 - face_up)
    return (a * math.cos(roll) + b * math.sin(roll)).normalized()


def mesh_lod(sk, sp, lod, seed, leaf, species, autumn=False):
    rnd = random.Random(seed * 31 + lod)
    B = Builder()
    H = sk.height
    kind0 = sk.spots[0][3] if sk.spots else 'leaf'
    spruce = kind0 == 'needle'
    shrubby = H < 3.0
    tile = BARK_TILE.get(species, (1.0, 1.0))
    for bi, (pts, radii, level) in enumerate(sk.branches):
        if lod == 2 and level > 1:
            continue
        if level >= 2 and max(p.z for p in pts) < 3.2:
            continue
        if lod == 1 and level > 1 and rnd.random() < 0.5:
            continue
        if spruce and level >= 1 and (lod > 0 or rnd.random() < 0.35):
            continue
        ring = [10, 6, 5][min(level, 2)] if lod == 0 else [7, 4, 3][min(level, 2)]
        if lod == 2:
            ring = 5 if level == 0 else 3
        if spruce and level >= 1:
            ring = 3
        B.tube(pts, radii, ring, tile, H, level, random.Random(seed * 7 + bi).random(), flare=(level == 0))

    # the point the crown's normals radiate from (as v1): the middle of the leaves, a little low; conifers the trunk
    if kind0 == 'leaf':
        c = Vector((0, 0, 0))
        for pos, _, _, _ in sk.spots:
            c += pos
        c /= max(1, len(sk.spots))
        c.z -= min(0.8, sk.height * 0.12)
        crown = lambda p, c=c: c
        crown_r = max(1.0, max((pos - c).length + r for pos, _, r, _ in sk.spots))
    else:
        lift = 0.6 if spruce else 1.0
        crown = lambda p, lift=lift: Vector((0, 0, p.z - lift))
        crown_r = max(1.0, max(Vector((pos.x, pos.y)).length + r for pos, _, r, _ in sk.spots))
    cells = AUTUMN_CELLS[species] if autumn else CELLS[species]
    size0 = CARD[species]
    min_z = 0.05 if shrubby else 0.9 if spruce else 2.7   # nothing hangs below ~3 m on a broadleaf (the player sees under it); a spruce is green to the ground

    def place(pos, d, r, count, size, spread, kind):
        cc = crown(pos)
        phase = random.Random(int(pos.x * 1000) ^ int(pos.y * 977) ^ seed).random()
        for k in range(count):
            if kind == 'needle':
                # spruce: flat drooping sprays along the branch, plus a crossed one
                base = pos + rand_unit(rnd) * r * 0.35 - d * size * rnd.uniform(0.1, 0.9)
                up = (d + Vector((rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25), -0.15))).normalized()
                side = card_frame(up, rnd, 0.85 if k % 2 == 0 else 0.2)
            elif kind == 'tuft':
                base = pos + rand_unit(rnd) * r * 0.25
                up = (rand_unit(rnd) + Vector((0, 0, 0.6)) + d * 0.4).normalized()
                side = card_frame(up, rnd, 0.3)
                base -= up * size * 0.25
            else:
                off = rand_unit(rnd) * r * spread * rnd.uniform(0.2, 1.0)
                centre = pos + off
                out = (centre - cc)
                out = out.normalized() if out.length > 1e-3 else Vector((0, 0, 1))
                up = (out * 0.65 + d * 0.35 + rand_unit(rnd) * 0.45 + Vector((0, 0, 0.15))).normalized()
                side = card_frame(up, rnd, 0.5)
                base = centre - up * size * 0.45
            lowest = min(base.z, (base + up * size).z) - size * 0.5 * abs(side.z)
            if lowest < min_z:
                continue
            dist = ((base + up * size * 0.5) - crown(pos)).length
            ao = clamp(0.48 + 0.52 * (dist / crown_r) ** 0.9 + 0.12 * clamp(base.z / H, 0, 1), 0.42, 1.0)
            B.card(base, up, side, size * rnd.uniform(0.82, 1.15), rnd.choice(cells), rnd.random() < 0.5, crown(pos), H, ao,
                   rnd.uniform(0.3, 0.7), clamp(phase + rnd.uniform(-0.08, 0.08), 0, 1))

    if lod < 2:
        for i, (pos, d, r, kind) in enumerate(sk.spots):
            if lod == 1 and not shrubby and (i % 2 == 1 if kind == 'leaf' else random.Random(seed * 3 + i).random() < 0.4):
                continue   # broadleaves keep their outer (tip) clumps; conifers thin evenly along the branch
            if kind == 'needle':
                count = 6 if lod == 0 else 3
                size = size0 * max(0.8, r / 0.9) * (1.0 if lod == 0 else 1.3)
            elif kind == 'tuft':
                count = 12 if lod == 0 else 6
                size = size0 * max(0.9, r / 1.2) * (1.0 if lod == 0 else 1.3)
            else:
                count = max(5, round(r * (15.0 if not shrubby else 24.0))) if lod == 0 else max(3, round(r * (7.5 if not shrubby else 14.0)))
                size = size0 * (1.0 if lod == 0 else 1.4 if not shrubby else 1.2)
            place(pos, d, r, count, size, 0.85, kind)
    else:
        # far: big crown cards where the clumps were (grouped by 4.5 m), the spruce as wide drooping layers
        groups = {}
        g = 2.2 if spruce else (1.6 if shrubby else 4.5)
        for pos, d, r, kind in sk.spots:
            key = (round(pos.x / g), round(pos.y / g), round(pos.z / g))
            groups.setdefault(key, []).append((pos, d, r, kind))
        for items in groups.values():
            c = Vector((0, 0, 0)); dd = Vector((0, 0, 0))
            for p, d, r, k in items:
                c += p; dd += d
            c /= len(items)
            dd = dd.normalized() if dd.length > 1e-3 else Vector((0, 0, 1))
            spread = max((p - c).length + r for p, _, r, _ in items)
            kind = items[0][3]
            n = 3 if shrubby else 7
            size = min(max(spread * 1.3, size0 * 1.6), 5.0)
            place(c, dd, spread * 0.6, n, size, 0.6, kind)
    return B


# ---------------------------------------------------------------------------------------------- export
def export(name, builders):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    root = bpy.data.objects.new(name, None)
    scene.collection.objects.link(root)
    mats = [bpy.data.materials.new("Bark"), bpy.data.materials.new("Leaves")]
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
        for m in mats:
            me.materials.append(m)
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
                             bake_space_transform=True, mesh_smooth_type='OFF', colors_type='LINEAR',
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
    export(vname, [mesh_lod(sk, sp, lod, seed, leaf, species, "Autumn" in vname) for lod in range(3)])
print("TREES DONE", len(variants))
