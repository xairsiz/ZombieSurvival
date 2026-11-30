# Loads a revolver's cylinder with cartridges (rework 2, WPN006; eighth playtest: "the revolver's chambers look
# transparent, like shit").
#
# The Colt Python model's six chambers are bored straight through the cylinder and empty: from behind the gun, at the
# hip, the street showed through them. A loaded revolver shows brass case heads with primers at the back and bullet
# noses a few millimetres inside the chamber mouths at the front.
#
# How the chambers are found: rays along the cylinder's axis on a 0.25 mm grid across its face; the points where a ray
# passes straight through are holes, grouped into connected patches. A patch 3.5-6.5 mm in radius is a chamber (the
# centre pin's hole is smaller). The faces' depth along the axis is read per chamber with rays just outside its mouth.
#
# Each chamber gets one cartridge built as a surface of revolution (no seams to the cylinder): a rim that sits on the
# rear face with a primer in its middle, the case inside the chamber, the bullet's nose ending 1.5 mm short of the
# front face, and a dark machined chamfer ring round each chamber's front mouth. One mesh, "rounds_low", one material
# "Cartridge" on a small colour atlas (brass, primer nickel, lead, dark steel) with a metallic/smoothness mask for URP.
#
# Used by vm_assemble.py (argument rounds=<cylinder part>), or on its own for close-up renders:
#   blender -b --factory-startup -P vm_rounds.py -- <gun.glb> <out dir> <cylinder part> <barrel part>
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

# .357 Magnum, SAAMI: rim 11.18 mm, case 9.63 mm, case length 33.0 mm, bullet 9.07 mm
SPEC = {"rim_r": 0.00559, "rim_t": 0.0015, "case_r": 0.00475, "case_len": 0.0330, "bullet_r": 0.00450, "tip_gap": 0.0012}

# atlas cells (4 x 4, 64 px each in a 256 px image): sRGB colour, metallic, smoothness
CELLS = {
    "brass": ((0.74, 0.60, 0.38), 1.0, 0.60),
    "head": ((0.66, 0.53, 0.33), 1.0, 0.48),       # the case head: a little darker, handled
    "primer": ((0.72, 0.71, 0.68), 1.0, 0.62),     # nickel primer cup
    "lead": ((0.55, 0.55, 0.56), 0.3, 0.32),       # the soft point's exposed lead
    "copper": ((0.70, 0.43, 0.30), 1.0, 0.55),     # the bullet's jacket
    "steel": ((0.07, 0.07, 0.08), 1.0, 0.48),      # the chamber's machined chamfer, blued
    "ring": ((0.42, 0.33, 0.20), 1.0, 0.35),       # the dark line where the primer is seated
}
ORDER = list(CELLS)


def cell_uv(name):
    i = ORDER.index(name)
    return Vector((((i % 4) + 0.5) / 4.0, 1.0 - ((i // 4) + 0.5) / 4.0))


def make_textures(texdir, packdir):
    os.makedirs(texdir, exist_ok=True)
    os.makedirs(packdir, exist_ok=True)
    n = 256
    base = [0.0] * (n * n * 4)
    mask = [0.0] * (n * n * 4)
    import random
    rnd = random.Random(7)
    for y in range(n):
        for x in range(n):
            i = (y * n + x) * 4
            cx, cy = x // 64, 3 - (y // 64)                   # image rows run bottom-up
            k = cy * 4 + cx
            if k < len(ORDER):
                col, met, smo = CELLS[ORDER[k]]
            else:
                col, met, smo = CELLS["steel"]
            j = 1.0 + (rnd.random() - 0.5) * 0.06               # a little grain so the brass isn't a flat fill
            base[i:i + 4] = [min(1.0, col[0] * j), min(1.0, col[1] * j), min(1.0, col[2] * j), 1.0]
            mask[i:i + 4] = [met, met, met, smo * (1.0 + (rnd.random() - 0.5) * 0.08)]
    paths = []
    for name, px, d in (("Cartridge_Base.png", base, texdir), ("Cartridge_MetalSmooth.png", mask, packdir)):
        img = bpy.data.images.new(name, n, n, alpha=True)
        img.pixels = px
        img.filepath_raw = os.path.join(d, name)
        img.file_format = 'PNG'
        img.save()
        paths.append(img)
    return paths


def world_points(o):
    deps = bpy.context.evaluated_depsgraph_get()
    ev = o.evaluated_get(deps)
    me = ev.to_mesh()
    pts = [o.matrix_world @ v.co for v in me.vertices]
    polys = [tuple(p.vertices) for p in me.polygons]
    ev.to_mesh_clear()
    return pts, polys


def find_chambers(cyl_objs, axis):
    """Chambers of the cylinder as (centre on the rear face, centre on the front face, radius); axis points forward."""
    verts, polys = [], []
    for o in cyl_objs:
        p, f = world_points(o)
        off = len(verts)
        verts += p
        polys += [tuple(i + off for i in q) for q in f]
    bvh = BVHTree.FromPolygons(verts, polys)
    axis = axis.normalized()
    u = axis.orthogonal().normalized()
    v = axis.cross(u).normalized()
    centre = sum(verts, Vector()) / len(verts)
    along = [(q - centre).dot(axis) for q in verts]
    back, front = min(along), max(along)
    radius = max(((q - centre) - axis * (q - centre).dot(axis)).length for q in verts)
    step = 0.00025
    n = int(radius / step) + 1
    holes = set()
    for i in range(-n, n + 1):
        for j in range(-n, n + 1):
            a, b = i * step, j * step
            if a * a + b * b > (radius * 0.98) ** 2:
                continue
            o = centre + u * a + v * b + axis * (back - 0.01)
            hit = bvh.ray_cast(o, axis, (front - back) + 0.02)
            if hit[0] is None:
                holes.add((i, j))
    # connected patches of holes
    seen, patches = set(), []
    for c in holes:
        if c in seen:
            continue
        stack, patch = [c], []
        seen.add(c)
        while stack:
            k = stack.pop()
            patch.append(k)
            for d in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                m = (k[0] + d[0], k[1] + d[1])
                if m in holes and m not in seen:
                    seen.add(m)
                    stack.append(m)
        patches.append(patch)
    chambers = []
    for patch in patches:
        r = math.sqrt(len(patch) * step * step / math.pi)
        ci = sum(k[0] for k in patch) / len(patch) * step
        cj = sum(k[1] for k in patch) / len(patch) * step
        c2 = centre + u * ci + v * cj
        from_axis = math.hypot(ci, cj)
        spread = max(math.hypot(k[0] * step - ci, k[1] * step - cj) for k in patch)
        # a chamber: the right size, round (a flute's crescent at the rim is not), off the axis (the centre pin's hole)
        if not (0.0035 <= r <= 0.0065) or spread > r * 1.3 + step or from_axis < 0.005 or from_axis > radius - r * 0.9:
            print(f"ROUNDS a hole {r * 1000:.2f} mm in radius (spread {spread * 1000:.2f} mm) at {from_axis * 1000:.1f} mm from the axis: not a chamber")
            continue
        # the faces just outside this chamber's mouth (the cylinder's ends are not flat across its whole face)
        out = (c2 - centre) - axis * (c2 - centre).dot(axis)
        side = out.normalized() if out.length > 1e-6 else u
        probe = c2 + side * (r + 0.0008)
        hb = bvh.ray_cast(probe - axis * 0.05 + axis * (back - (probe - centre).dot(axis)), axis, 0.2)
        hf = bvh.ray_cast(probe + axis * 0.05 + axis * (front - (probe - centre).dot(axis)), -axis, 0.2)
        rear = (hb[0] - centre).dot(axis) if hb[0] is not None else back
        fore = (hf[0] - centre).dot(axis) if hf[0] is not None else front
        base = c2 - axis * (c2 - centre).dot(axis)
        chambers.append((base + axis * rear, base + axis * fore, r))
    print(f"ROUNDS {len(chambers)} chambers, radii {[round(c[2] * 1000, 2) for c in chambers]} mm, "
          f"length {[round((c[1] - c[0]).length * 1000, 1) for c in chambers]} mm")
    return chambers


def lathe(bm, uvl, rear, axis, profile, segs=24):
    """A closed surface of revolution: profile is a list of (z from the rear face, radius, cell); z runs forward."""
    axis = axis.normalized()
    u = axis.orthogonal().normalized()
    v = axis.cross(u)
    rings = []
    for z, r, cell in profile:
        if r <= 1e-7:
            rings.append(([bm.verts.new(rear + axis * z)], cell))
            continue
        rings.append(([bm.verts.new(rear + axis * z + (u * math.cos(t) + v * math.sin(t)) * r)
                       for t in [2 * math.pi * k / segs for k in range(segs)]], cell))
    for (a, _), (b, cell) in zip(rings, rings[1:]):
        uv = cell_uv(cell)
        for k in range(segs):
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                q = [a[0], b[(k + 1) % segs], b[k]]
            elif len(b) == 1:
                q = [a[k], a[(k + 1) % segs], b[0]]
            else:
                q = [a[k], a[(k + 1) % segs], b[(k + 1) % segs], b[k]]
            try:
                f = bm.faces.new(q)
            except ValueError:
                continue
            for loop in f.loops:
                loop[uvl].uv = uv


def add_rounds(cyl_objs, axis, texdir, packdir, name="rounds_low"):
    """Builds the cartridges and chamber chamfers for these cylinder parts; axis points to the muzzle. Returns the object."""
    chambers = find_chambers(cyl_objs, axis)
    if len(chambers) < 5:
        raise SystemExit(f"ROUNDS only {len(chambers)} chambers found; check the cylinder part")
    S = SPEC
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    # rims as wide as the model's chamber spacing allows (neighbouring rims must not overlap)
    gap = min((a[0] - b[0]).length for i, a in enumerate(chambers) for b in chambers[i + 1:])
    for rear_c, front_c, r in chambers:
        ax = (front_c - rear_c)
        L = ax.length
        ax.normalize()
        # the model's chambers are a little wider than a real .357's (11 mm): the cartridge is fitted to the bore
        case_r = r - 0.0002
        bul_r = case_r - 0.00022
        rim_r = min(case_r * S["rim_r"] / S["case_r"], gap / 2 - 0.0002)
        mouth = min(S["case_len"], L - 0.0065)
        tip = L - S["tip_gap"]
        rim_back = -S["rim_t"] + 0.0004              # the rim stands 0.4 mm proud of the rear face
        # from the primer's middle out over the head and rim, along the case, over the bullet's nose to its point
        primer = case_r * 0.46
        profile = [
            (rim_back - 0.00005, 0.0, "primer"),
            (rim_back - 0.00005, primer, "primer"),
            (rim_back, primer + 0.0002, "ring"),
            (rim_back, rim_r - 0.0003, "head"),
            (rim_back + 0.00025, rim_r, "head"),
            (0.0004 - 0.00025, rim_r, "brass"),
            (0.0004, rim_r - 0.0003, "brass"),
            (0.0004, case_r, "brass"),
            (mouth, case_r, "brass"),
            (mouth, bul_r, "copper"),
            # a jacketed soft point: copper sides, the lead nose showing at the front of each chamber
            (mouth + (tip - mouth) * 0.45, bul_r, "copper"),
            (mouth + (tip - mouth) * 0.70, bul_r * 0.88, "copper"),
            (mouth + (tip - mouth) * 0.82, bul_r * 0.74, "copper"),
            (mouth + (tip - mouth) * 0.84, bul_r * 0.62, "lead"),
            (tip - 0.0002, bul_r * 0.48, "lead"),
            (tip, 0.0, "lead"),
        ]
        lathe(bm, uvl, rear_c, ax, profile)
        # the chamfer at the front mouth: a thin dark cone from the bore out onto the face, 0.5 mm deep
        lathe(bm, uvl, front_c, ax, [(-0.0006, r, "steel"), (-0.00005, r + 0.00055, "steel"), (0.00002, r + 0.0006, "steel")])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    base_img, mask_img = make_textures(texdir, packdir)
    mat = bpy.data.materials.new("Cartridge")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = base_img
    tex.interpolation = 'Closest'
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.9
    bsdf.inputs["Roughness"].default_value = 0.4
    me.materials.append(mat)
    print(f"ROUNDS {name}: {len(me.polygons)} faces in {len(chambers)} chambers")
    return o


if __name__ == "__main__" and "--" in sys.argv:
    argv = sys.argv[sys.argv.index("--") + 1:]
    glb, out_dir, cyl_key, barrel_key = argv[:4]
    out_dir = os.path.abspath(out_dir)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb)
    bpy.context.view_layer.update()
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    cyl = [o for o in meshes if cyl_key.lower() in o.name.lower() and "pan" not in o.name.lower() and "rot" not in o.name.lower()]
    barrel = [o for o in meshes if barrel_key.lower() in o.name.lower()]

    def centroid(objs):
        p = [q for o in objs for q in world_points(o)[0]]
        return sum(p, Vector()) / len(p)

    cc = centroid(cyl)
    # the cylinder's axis: the box axis it is longest along, pointing at the barrel
    pts = [q for o in cyl for q in world_points(o)[0]]
    ext = [max(q[i] for q in pts) - min(q[i] for q in pts) for i in range(3)]
    bc = centroid(barrel)
    best = None
    for i in range(3):
        a = Vector([1.0 if k == i else 0.0 for k in range(3)])
        s = abs((bc - cc).dot(a))
        if best is None or s > best[0]:
            best = (s, a if (bc - cc).dot(a) > 0 else -a)
    axis = best[1]
    print(f"ROUNDS cylinder {[o.name for o in cyl]}, axis {tuple(axis)}")
    add_rounds(cyl, axis, out_dir, out_dir)
    for m in bpy.data.materials:
        m.use_backface_culling = True
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    scene.render.resolution_x = scene.render.resolution_y = 900
    w = bpy.data.worlds.new("w"); w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.45, 0.47, 1)
    scene.world = w
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 4.0
    sun.rotation_euler = (math.radians(40), 0, math.radians(30))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 50
    cam.data.clip_start = 0.005
    scene.collection.objects.link(cam)
    scene.camera = cam
    u = axis.orthogonal().normalized()
    for nm, d in (("rear", -axis), ("front", axis), ("rear_q", (-axis + u * 0.8).normalized()), ("front_q", (axis + u * 0.8).normalized())):
        cam.location = cc + d * 0.13
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(out_dir, f"rounds_{nm}.png")
        bpy.ops.render.render(write_still=True)
        print("render", scene.render.filepath)
