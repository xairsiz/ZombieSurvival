# Real cars for Dead Valley (VEH004): downloaded car models (Sketchfab, CC BY) turned into the game's car layout,
# the same one Tools/Blender/car_gen.py makes, so CarImporter treats them alike:
#   Car_<Name>                 empty, origin on the ground midway between the axles
#     Body_LOD0/1/2            the body, decimated per level, the model's own material slots
#     Wheel_FL/FR/RL/RR        empties at the wheel centres (the axle along X)
#       Wheel_FL_LOD0/1        the wheel meshes, centred on the empty
# Nose toward -Y, the car's left side at +X (Unity: nose +Z, left at -X after the FBX export).
#
# Steps: import the GLB; bake every object's transform into its own mesh; delete the parts the config names (badges
# and emblems: the game uses unbadged lookalikes, no brand marks; scenery like a diorama base; duplicate parts);
# find the wheels from the tyres (four clusters at the corners), take every small part around a wheel as that wheel
# (rims, bolts, brakes); turn the nose to -Y; scale to the real car's length; stand the tyres on z = 0; join and
# decimate the body to three detail levels and each wheel to two. The materials go out as a JSON beside the FBX
# (colour, metal, roughness, textures saved as PNG, transparency, the paint slots), so Unity builds URP Lit
# materials from the model's own look instead of the toon slots.
#
# Usage: blender --background --factory-startup --python car_prep.py -- <config.json>
# config: {"src": "...glb", "name": "W124", "out_dir": ".../SourceAssets/Cars", "length": 4.74, "nose": "-Y|+Y|-X|+X",
#          "delete": ["Emblems"], "tyre": ["Tire"], "fixed": ["Caliper"], "paint": ["CarPaint"], "glass": ["Windshield"],
#          "lod": [200000, 30000, 6000], "wheel_lod": [8000, 1500], "interior": true,
#          "sidewall": {"<tyre material>": {"centre": [x, y], "tyre": [rx, ry], "r": [from, to]}},
#          "override": {"<material>": {"baseColor": [r, g, b, a], "baseMap": null}}, "preview": "...png (optional)"}
# Out: SourceAssets/Cars/Car_<Name>.fbx, Car_<Name>.materials.json, textures in SourceAssets/Cars/Real/<Name>/.
# Names in "delete", "tyre" and "fixed" match parts of object or material names, any case. "fixed" parts sit by a
# wheel but stay on the body (brake calipers: they don't spin).
# Remaster additions (2026-11-30), all optional, absent = the old behaviour:
#   "rotate": [rx, ry, rz]   degrees, applied first (a model exported lying on its nose: the ambulance)
#   "split": [keys]          objects broken into their loose pieces first (four wheels baked into one mesh)
#   "extract": [{"object": key, "box": [min xyz, max xyz], "name": "SteerRim"}]  loose pieces of an object lying
#                            wholly inside a box (GLB coordinates) moved into their own object (a steering wheel
#                            modelled into the dashboard mesh); its name can then go in "cockpit"/"steer" as "=SteerRim"
#   "static": true           parked scenery (bus, fire engine, army truck): no wheels, no cockpit; nose to -Y, scaled
#                            to "length", lowest point on z = 0, origin at the footprint centre
#   "cockpit": {"dials": "auto"}  a speed and an rpm dial placed behind the steering wheel's top and snapped onto the
#                            first dashboard surface along the line from the eye
#   "lamps": {"head"|"tail"|"indicator"|"reverse": [material keys]}  lamp materials: each record gets "lamp": kind and
#                            the JSON gets "lights": one entry per kind and side (Unity car coordinates)
#   "lights": [{"kind": .., "pos": [GLB xyz], "size": r}]  lamps placed by hand (lamps painted into a texture atlas);
#                            each is mirrored to the other side of the car
import bpy, bmesh, sys, os, json, math, re
from mathutils import Vector, Matrix

cfg = json.load(open(sys.argv[sys.argv.index("--") + 1]))
name = cfg["name"]
out_dir = cfg["out_dir"]
tex_dir = os.path.join(out_dir, "Real", name)
if os.path.isdir(tex_dir):                              # this script's own output: start clean, no stale textures
    import shutil
    shutil.rmtree(tex_dir)
os.makedirs(tex_dir, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=cfg["src"])
scene = bpy.context.scene


def bsdf_of(m):
    return next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None) if m and m.use_nodes else None


def set_input(m, b, socket, value):
    """A shader input set to a plain value, cutting whatever texture fed it."""
    for link in list(b.inputs[socket].links):
        m.node_tree.links.remove(link)
    b.inputs[socket].default_value = value


# ------------------------------------------------------------------ colours fixed on the materials themselves, first:
# everything after (the material merge, the JSON, the previews) then sees the corrected look.
# "tint": rules for models whose materials came without colours (every one left at Blender's default white) but whose
# names say what they are; the first rule whose regex finds the name sets colour (linear), metal and roughness;
# "only_default": only for a material still at the default white. "override": one material's colour, metal or
# roughness by name ("baseMap": null cuts its colour texture), e.g. a toy-blue coil spring painted black.
for m in bpy.data.materials:
    b = bsdf_of(m)
    if not b:
        continue
    for rule in cfg.get("tint", []):
        if re.search(rule["match"], m.name, re.I):
            is_default = not b.inputs["Base Color"].is_linked and all(abs(v - 0.8) < 0.01 for v in b.inputs["Base Color"].default_value[:3])
            if rule.get("only_default") and not is_default:
                continue
            set_input(m, b, "Base Color", list(rule["color"]) + [1.0])
            set_input(m, b, "Metallic", rule.get("metal", 0.0))
            set_input(m, b, "Roughness", rule.get("rough", 0.5))
            break
    ov = cfg.get("override", {}).get(m.name)
    if ov:
        if "baseColor" in ov or ov.get("baseMap", "keep") is None:
            col = ov.get("baseColor") or list(b.inputs["Base Color"].default_value)
            set_input(m, b, "Base Color", col)
        if "metallic" in ov:
            set_input(m, b, "Metallic", ov["metallic"])
        if "roughness" in ov:
            set_input(m, b, "Roughness", ov["roughness"])


def matches(o, keys):
    """Any key found in the object's name or one of its materials' (any case). A key starting with "=" must equal
    the object's name: for models whose parts are only numbered (Object_511 must not catch Object_5110)."""
    names = [o.name.lower()] + [m.name.lower() for m in o.data.materials if m]
    return any(o.name == k[1:] if k.startswith("=") else any(k.lower() in n for n in names) for k in keys)


# ------------------------------------------------------------------ bake transforms, one mesh per object
meshes = [o for o in scene.objects if o.type == 'MESH']
world = {o.name: o.matrix_world.copy() for o in meshes}     # all read before any parent changes
for o in meshes:
    mw = world[o.name]
    o.data = o.data.copy()                              # instanced meshes (four wheels on one mesh) get their own
    o.parent = None
    o.data.transform(mw)
    if mw.determinant() < 0:                            # a mirrored copy (the other side's wheel): turn its faces back out
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.to_mesh(o.data)
        bm.free()
    o.matrix_world = Matrix.Identity(4)
def clear_custom_normals(o):
    if o.data.has_custom_normals:
        with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o], selected_editable_objects=[o]):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()


# "fix_normals": a model built with faces pointing inward (the W123's bonnet: 99% of its faces) looks right on
# Sketchfab and in Blender, which draw both sides, and see-through in Unity, which draws only the front. Every
# connected piece is turned to face out, and its normals rebuilt (smooth, edges over 35 degrees hard).
if cfg.get("fix_normals") == "objects":
    # "objects": whole parts built inside-out are turned round, nothing else. Models drawn double-sided (every face
    # twice, back to back: half their area faces in) must keep both layers: recalculating them per connected piece
    # made both layers face out and z-fight (the police car's camo pattern, remaster 2026-11-30). A part is turned
    # when more than 75% of its area faces the car's centre.
    allpts = [v.co for o in scene.objects if o.type == 'MESH' for v in o.data.vertices]
    ctr = Vector((sum(p.x for p in allpts), sum(p.y for p in allpts), sum(p.z for p in allpts))) / max(1, len(allpts))
    mn = Vector((min(p.x for p in allpts), min(p.y for p in allpts), min(p.z for p in allpts)))
    mx = Vector((max(p.x for p in allpts), max(p.y for p in allpts), max(p.z for p in allpts)))
    ctr = (mn + mx) / 2
    turned = 0
    for o in [o for o in scene.objects if o.type == 'MESH']:
        a_in = a_all = 0.0
        for f in o.data.polygons:
            a_all += f.area
            if f.normal.dot(f.center - ctr) < 0:
                a_in += f.area
        if a_all > 0 and a_in / a_all > 0.75:
            bm = bmesh.new()
            bm.from_mesh(o.data)
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
            bm.to_mesh(o.data)
            bm.free()
            clear_custom_normals(o)
            o.data.shade_smooth()
            o.data.set_sharp_from_angle(angle=math.radians(35))
            turned += 1
    print(f"NORMALS turned {turned} inside-out parts round (double-sided parts kept)")
elif cfg.get("fix_normals"):
    flipped = 0
    for o in [o for o in scene.objects if o.type == 'MESH']:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        before = [f.normal.copy() for f in bm.faces]
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        flipped += sum(1 for f, n in zip(bm.faces, before) if f.normal.dot(n) < 0)
        bm.to_mesh(o.data)
        bm.free()
        clear_custom_normals(o)
        o.data.shade_smooth()
        o.data.set_sharp_from_angle(angle=math.radians(35))
    print(f"NORMALS turned {flipped} faces to face out; normals rebuilt by angle")
for o in [o for o in scene.objects if o.type != 'MESH']:
    bpy.data.objects.remove(o, do_unlink=True)
static = bool(cfg.get("static"))


def split_loose(o):
    """o broken into one object per loose piece (Blender's own "separate by loose parts")."""
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE')
    bpy.ops.object.mode_set(mode='OBJECT')


for key in cfg.get("split", []):
    for o in [o for o in scene.objects if o.type == 'MESH' and (o.name == key[1:] if key.startswith("=") else
                                                                   any(key.lower() in n.lower() for n in [o.name] + [m.name for m in o.data.materials if m]))]:
        before = len(scene.objects)
        split_loose(o)
        print(f"SPLIT {o.name}: {len(scene.objects) - before + 1} pieces")


def bbox(objs):
    pts = [v.co for o in objs for v in o.data.vertices]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return mn, mx


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


# ------------------------------------------------------------------ delete badges, scenery and duplicates
deleted = []
for o in list(scene.objects):
    if cfg.get("delete") and matches(o, cfg["delete"]):
        deleted.append(o.name)
        bpy.data.objects.remove(o, do_unlink=True)
# Duplicates: the same part twice in one place (one model carries a second set of front wheels, each copy with its
# own material name, and copies a few mm apart). Same triangle count, centre and size within 0.2% of the car.
seen = {}
mn_all, mx_all = bbox(list(scene.objects))
tol = max(mx_all - mn_all) * 0.002
for o in sorted(scene.objects, key=lambda o: o.name):
    mn, mx = bbox([o])
    key = (tris(o), tuple(round(v / tol) for v in (mn + mx) / 2), tuple(round(v / tol) for v in mx - mn))
    if key in seen:
        deleted.append(o.name + " (duplicate)")
        bpy.data.objects.remove(o, do_unlink=True)
    else:
        seen[key] = o
print(f"DELETED {len(deleted)}: {', '.join(deleted[:30])}")


def cut_pieces(o, box):
    """Deletes the loose pieces of o lying wholly inside box (min xyz, max xyz; the GLB's own coordinates): a badge
    modelled into a bigger object (the W123's bonnet star is 16 pieces of its chrome trim). A piece reaching out of
    the box (the grille frame under the star) stays whole."""
    lo, hi = Vector(box[:3]), Vector(box[3:])
    bm = bmesh.new()
    bm.from_mesh(o.data)
    seen, doomed, pieces = set(), [], 0
    for f in bm.faces:
        if f in seen:
            continue
        island, stack = [], [f]
        seen.add(f)
        while stack:
            g = stack.pop()
            island.append(g)
            for v in g.verts:
                for h in v.link_faces:
                    if h not in seen:
                        seen.add(h)
                        stack.append(h)
        if all(lo.x <= v.co.x <= hi.x and lo.y <= v.co.y <= hi.y and lo.z <= v.co.z <= hi.z for g in island for v in g.verts):
            doomed += island
            pieces += 1
    if doomed:
        bmesh.ops.delete(bm, geom=doomed, context='FACES')
    bm.to_mesh(o.data)
    bm.free()
    print(f"CUT {o.name}: {pieces} pieces ({len(doomed)} faces) inside {box}")


for c in cfg.get("cut", []):
    if c["object"] in bpy.data.objects:
        cut_pieces(bpy.data.objects[c["object"]], c["box"])
    else:
        print(f"CUT: no object named {c['object']}")


def extract_pieces(o, box, new_name):
    """The loose pieces of o lying wholly inside box (GLB coordinates) moved into a new object new_name (a steering
    wheel modelled into one dashboard mesh): the copy keeps only those faces, the original loses them."""
    lo, hi = Vector(box[:3]), Vector(box[3:])
    inside = lambda v: lo.x <= v.co.x <= hi.x and lo.y <= v.co.y <= hi.y and lo.z <= v.co.z <= hi.z
    def islands(bm):
        seen, out = set(), []
        for f in bm.faces:
            if f in seen:
                continue
            isl, stack = [], [f]
            seen.add(f)
            while stack:
                g = stack.pop()
                isl.append(g)
                for v in g.verts:
                    for h in v.link_faces:
                        if h not in seen:
                            seen.add(h)
                            stack.append(h)
            out.append(isl)
        return out
    copy = o.copy()
    copy.data = o.data.copy()
    copy.name = copy.data.name = new_name
    scene.collection.objects.link(copy)
    n = 0
    for ob, keep_inside in ((copy, True), (o, False)):
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        doomed = []
        for isl in islands(bm):
            inside_all = all(inside(v) for g in isl for v in g.verts)
            if inside_all != keep_inside:
                doomed += isl
            elif keep_inside:
                n += len(isl)
        if doomed:
            bmesh.ops.delete(bm, geom=doomed, context='FACES')
        bm.to_mesh(ob.data)
        bm.free()
    print(f"EXTRACT {o.name} -> {new_name}: {n} faces inside {box}")
    return copy


def make_steer(spec):
    """A steering wheel for a model whose cabin has only the hub (GLB coordinates): a rim (torus) round the hub in the
    plane across the column, with three spokes (three, nine and six o'clock), in one of the model's dark materials.
    Its name ("SteerRim") goes in "cockpit"/"steer" as "=SteerRim"."""
    hub, axis = Vector(spec["hub"]), Vector(spec["axis"]).normalized()
    r, t = spec["radius"], spec.get("thick", spec["radius"] * 0.09)
    bm = bmesh.new()
    rot = axis.to_track_quat('Z', 'Y').to_matrix().to_4x4()          # local Z = the column
    # sweep a small circle round the rim: a torus made by hand (bmesh has no torus primitive); 12 sides so the tube
    # stays smooth under the 35-degree sharp-edge rule below
    seg, sides = 48, 12
    rows = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        c, s = math.cos(a), math.sin(a)
        rows.append([bm.verts.new(((r + t * math.cos(2 * math.pi * j / sides)) * c, (r + t * math.cos(2 * math.pi * j / sides)) * s,
                                   t * math.sin(2 * math.pi * j / sides))) for j in range(sides)])
    for i in range(seg):
        for j in range(sides):
            bm.faces.new((rows[i][j], rows[(i + 1) % seg][j], rows[(i + 1) % seg][(j + 1) % sides], rows[i][(j + 1) % sides]))
    # spokes at six, three and nine o'clock as the driver sees them. Rework 3: the local frame's +Y is not "up" (for the
    # van's column it pointed down), so the third spoke stood at twelve, across the dials; six o'clock is now found
    # from the world's down, projected across the column
    down_l = rot.to_3x3().inverted() @ Vector((0, 0, -1))
    base = math.atan2(down_l.y, down_l.x) if math.hypot(down_l.x, down_l.y) > 1e-6 else -math.pi / 2
    for ang in (base, base + math.pi / 2, base - math.pi / 2):
        res = bmesh.ops.create_cube(bm, size=1.0)
        L = r * 0.78
        bmesh.ops.transform(bm, matrix=Matrix.Rotation(ang, 4, 'Z') @ Matrix.Translation((r * 0.22 + L / 2, 0, 0))
                            @ Matrix.Diagonal((L, t * 2.2, t * 1.2, 1)), verts=res["verts"])
    # rework 3: a boss where the spokes meet (the first wheel had none: three spokes ending round a hole, the column
    # showing through it). A turned profile, chamfered both sides: 0.3 x the rim radius, 3.8 x the rim's tube deep.
    prof = [(0.0, -1.9 * t), (0.22 * r, -1.9 * t), (0.3 * r, -1.1 * t), (0.3 * r, 1.1 * t), (0.22 * r, 1.9 * t), (0.0, 1.9 * t)]
    segs = 32
    ring = [[bm.verts.new((pr * math.cos(2 * math.pi * k / segs), pr * math.sin(2 * math.pi * k / segs), pz)) if pr > 0 else None
             for k in range(segs)] for pr, pz in prof]
    caps = [bm.verts.new((0.0, 0.0, prof[0][1])), bm.verts.new((0.0, 0.0, prof[-1][1]))]
    for k in range(segs):
        k2 = (k + 1) % segs
        bm.faces.new((caps[0], ring[1][k2], ring[1][k]))
        bm.faces.new((caps[1], ring[-2][k], ring[-2][k2]))
        for i in range(1, len(prof) - 2):
            bm.faces.new((ring[i][k], ring[i][k2], ring[i + 1][k2], ring[i + 1][k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("SteerRim")
    bm.to_mesh(me)
    bm.free()
    me.transform(Matrix.Translation(hub + axis * spec.get("offset", 0.0)) @ rot)
    o = bpy.data.objects.new("SteerRim", me)
    scene.collection.objects.link(o)
    mat = bpy.data.materials.get(spec.get("material", ""))
    if mat:
        me.materials.append(mat)
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(35))          # rework 3: the boss's chamfers and the spokes' edges stay crisp
    print(f"STEER made: rim r {r} at {tuple(round(v, 3) for v in hub)} column {tuple(round(v, 3) for v in axis)}, material {mat.name if mat else None}")
    return o


if cfg.get("make_steer"):
    make_steer(cfg["make_steer"])

for e in cfg.get("extract", []):
    src = next((o for o in scene.objects if o.type == 'MESH' and (o.name == e["object"][1:] if e["object"].startswith("=") else e["object"].lower() in o.name.lower())), None)
    if src:
        extract_pieces(src, e["box"], e["name"])
    else:
        print(f"EXTRACT: no object matching {e['object']}")

# ------------------------------------------------------------------ nose to -Y
turn = {"-Y": 0, "+Y": 180, "-X": 90, "+X": -90}[cfg.get("nose", "-Y")]     # degrees about Z that bring the nose to -Y
# every move of the model from here on is also kept in one matrix: the cockpit points in the config are given in the
# GLB's own coordinates and follow the model through it
chain = Matrix.Identity(4)
if cfg.get("rotate"):
    rx, ry, rz = (math.radians(a) for a in cfg["rotate"])
    R0 = Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(ry, 4, 'Y') @ Matrix.Rotation(rx, 4, 'X')
    for o in scene.objects:
        o.data.transform(R0)
    chain = R0 @ chain
if turn:
    R = Matrix.Rotation(math.radians(turn), 4, 'Z')
    for o in scene.objects:
        o.data.transform(R)
    chain = R @ chain

# "mirror": left to right. Morriston is in Wales, where cars are right-hand drive; the downloaded saloons are
# left-hand drive. A car's outside is symmetric, so the mirror only moves the steering wheel and the dials across.
if cfg.get("mirror"):
    M = Matrix.Scale(-1, 4, (1, 0, 0))
    for o in scene.objects:
        o.data.transform(M)
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)                    # a mirror turns faces inside out
        bm.to_mesh(o.data)
        bm.free()
    chain = M @ chain
    print("MIRRORED to right-hand drive")

# ------------------------------------------------------------------ wheels from the tyres
def find_wheels():
    tyres = [o for o in scene.objects if matches(o, cfg["tyre"])]
    # "tyre_max": the largest a tyre can be (model units): a rubber-coloured material shared with the seats
    tyres = [o for o in tyres if max(bbox([o])[1] - bbox([o])[0]) <= cfg.get("tyre_max", 1e9)]
    # a tyre is round seen from the side (Y/Z) and about as big as the biggest match: a rubber material name also
    # covers mirror seals and window rubbers (the W212's "gum")
    def _yz(o):
        mn, mx = bbox([o])
        return mx.y - mn.y, mx.z - mn.z
    big = max(max(_yz(o)) for o in tyres) if tyres else 0
    tyres = [o for o in tyres if max(_yz(o)) >= 0.6 * big and abs(_yz(o)[0] - _yz(o)[1]) <= 0.15 * max(_yz(o))]
    if len(tyres) < 4:
        raise SystemExit(f"only {len(tyres)} tyre parts matched {cfg['tyre']}")
    mn_all, mx_all = bbox(list(scene.objects))
    centre_all = (mn_all + mx_all) / 2
    # road wheels sit at the car's sides; a spare in the boot sits near the middle and must not join a corner
    # (the W212's did, and pulled the rear axle 0.5 m forward)
    side = {o: abs((bbox([o])[0].x + bbox([o])[1].x) / 2 - centre_all.x) for o in tyres}
    spare = [o for o in tyres if side[o] < 0.6 * max(side.values())]
    if spare:
        print(f"SPARE {len(spare)} tyre parts near the middle left out of the wheels: {', '.join(o.name for o in spare)}")
    tyres = [o for o in tyres if o not in spare]
    corners = {}
    for o in tyres:
        mn, mx = bbox([o])
        c = (mn + mx) / 2
        key = ("F" if c.y < centre_all.y else "R") + ("L" if c.x > centre_all.x else "R")     # nose -Y, left +X
        corners.setdefault(key, []).append((c, mx - mn))
    if sorted(corners) != ["FL", "FR", "RL", "RR"]:
        raise SystemExit(f"tyres don't sit at four corners: {sorted(corners)}")
    for k, v in sorted(corners.items()):
        print(f"TYRES {k}: " + "; ".join(f"({c.x:.2f}, {c.y:.2f}, {c.z:.2f}) size ({s.x:.2f}, {s.y:.2f}, {s.z:.2f})" for c, s in v))
    return ({k: sum((c for c, s in v), Vector()) / len(v) for k, v in corners.items()},
            {k: max(max(s.y, s.z) for c, s in v) / 2 for k, v in corners.items()})


# parked scenery ("static") has no wheels to find: it stands on its lowest point, centred on its footprint
wheel_c, wheel_r = find_wheels() if not static else ({}, {})

# ------------------------------------------------------------------ scale to the real length, tyres on the ground
mn_all, mx_all = bbox(list(scene.objects))
k = cfg["length"] / (mx_all.y - mn_all.y)
S = Matrix.Scale(k, 4)
for o in scene.objects:
    o.data.transform(S)
wheel_c = {kk: v * k for kk, v in wheel_c.items()}
wheel_r = {kk: v * k for kk, v in wheel_r.items()}
if static:
    mid = Vector(((mn_all.x + mx_all.x) / 2 * k, (mn_all.y + mx_all.y) / 2 * k, mn_all.z * k))
else:
    ground = min(wheel_c[w].z - wheel_r[w] for w in wheel_c)
    mid = Vector(((wheel_c["FL"].x + wheel_c["FR"].x) / 2, (wheel_c["FL"].y + wheel_c["RL"].y) / 2, ground))
T = Matrix.Translation(-mid)
for o in scene.objects:
    o.data.transform(T)
wheel_c = {kk: v - mid for kk, v in wheel_c.items()}
chain = T @ S @ chain
if static:
    smn, smx = bbox(list(scene.objects))
    print(f"SCALE {k:.5f}; static: size {smx.x - smn.x:.2f} x {smx.y - smn.y:.2f} x {smx.z - smn.z:.2f} m")
else:
    print(f"SCALE {k:.5f}; wheelbase {abs(wheel_c['FL'].y - wheel_c['RL'].y):.2f} m, track {abs(wheel_c['FL'].x - wheel_c['FR'].x):.2f} m, "
          f"tyre radius {sum(wheel_r.values()) / 4:.3f} m")

# ------------------------------------------------------------------ parts of each wheel
wheel_parts = {w: [] for w in wheel_c}
body_parts = []
# the steering wheel stays its own object: it turns with the steering in first-person driving (VEH005)
cockpit = cfg.get("cockpit")
# in the config's order: the first is the rim, measured for the hub, the column and the radius (scene order put the
# E39's hub first and gave a 7.6 cm wheel)
steer_parts = []
for key in (cockpit["steer"] if cockpit else []):
    steer_parts += [o for o in scene.objects if o not in steer_parts and matches(o, [key])]


def rim_measure(rim):
    """The rim's hub (bounding-box centre), column (the direction it is thinnest along) and radius, as the cockpit
    section below measures them."""
    import numpy as np
    rmn, rmx = bbox([rim])
    hub = (rmn + rmx) / 2
    pts = np.array([tuple(v.co) for v in rim.data.vertices], dtype=np.float64)
    evals, evecs = np.linalg.eigh(np.cov((pts - pts.mean(axis=0)).T))
    axis = Vector(evecs[:, 0]).normalized()
    if axis.y < 0:
        axis = -axis
    rel = [Vector(p) - hub for p in pts]
    return hub, axis, max((r - axis * r.dot(axis)).length for r in rel)


def gather_pieces(o, hub, axis, radius, depth, new_name):
    """Rework 3 (VEH009): the loose pieces of o lying wholly inside the steering wheel (within 1.02 x the rim's radius of
    the column, and depth[0]..depth[1] rim radii along it, + towards the driver) moved into a new object new_name.
    A model's wheel is often several parts spread over bigger objects (the E39's spokes, buttons and badge plate):
    left in the body they stood still while the rim and the hub turned (ninth playtest)."""
    lo, hi = depth[0] * radius, depth[1] * radius
    def inside(v):
        d = v.co - hub
        a = d.dot(axis)
        return lo <= a <= hi and (d - axis * a).length <= radius * 1.02
    copy = o.copy()
    copy.data = o.data.copy()
    copy.name = copy.data.name = new_name
    scene.collection.objects.link(copy)
    n = 0
    for ob, keep_inside in ((copy, True), (o, False)):
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        seen, doomed = set(), []
        for f in bm.faces:
            if f in seen:
                continue
            isl, stack = [], [f]
            seen.add(f)
            while stack:
                g = stack.pop()
                isl.append(g)
                for v in g.verts:
                    for h in v.link_faces:
                        if h not in seen:
                            seen.add(h)
                            stack.append(h)
            inside_all = all(inside(v) for g in isl for v in g.verts)
            if inside_all != keep_inside:
                doomed += isl
            elif keep_inside:
                n += len(isl)
        if doomed:
            bmesh.ops.delete(bm, geom=doomed, context='FACES')
        bm.to_mesh(ob.data)
        bm.free()
    print(f"STEER GATHER {o.name} -> {new_name}: {n} faces inside the wheel")
    if n == 0:
        bpy.data.objects.remove(copy, do_unlink=True)
        return None
    return copy


# "cockpit": {"gather": [keys], "gather_depth": [-0.45, 0.45]}: the wheel's other parts, taken piece by piece from the
# objects named (never whole objects: the same object holds dashboard, door and stalk pieces)
if cockpit and steer_parts and cockpit.get("gather"):
    g_hub, g_axis, g_r = rim_measure(steer_parts[0])
    g_depth = cockpit.get("gather_depth", [-0.45, 0.45])
    for gi, key in enumerate(cockpit["gather"]):
        for o in [o for o in scene.objects if o not in steer_parts and o.type == 'MESH' and matches(o, [key])]:
            got = gather_pieces(o, g_hub, g_axis, g_r, g_depth, f"SteerGather_{gi}_{o.name}")
            if got:
                steer_parts.append(got)
            if len(o.data.polygons) == 0:
                bpy.data.objects.remove(o, do_unlink=True)

for o in scene.objects:
    if o in steer_parts:
        continue
    mn, mx = bbox([o])
    c, s = (mn + mx) / 2, mx - mn
    owner = None
    if cfg.get("fixed") and matches(o, cfg["fixed"]):   # calipers and the like stay on the body: they don't spin
        body_parts.append(o)
        continue
    for w, wc in wheel_c.items():
        r = wheel_r[w]
        near = math.hypot(c.y - wc.y, c.z - wc.z) < r * 0.8 and abs(c.x - wc.x) < 0.3
        small = s.y <= r * 2.3 and s.z <= r * 2.3
        if (near and small) or matches(o, cfg["tyre"]) and near:
            owner = w
            break
    (wheel_parts[owner] if owner else body_parts).append(o)
print("WHEELS " + ", ".join(f"{w}: {len(p)} parts" for w, p in wheel_parts.items()) + f"; body {len(body_parts)} parts")
if any(not p for p in wheel_parts.values()):
    raise SystemExit("a wheel found no parts around its axle: check the tyre names and the nose direction")


def join(objs, new_name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    j = bpy.context.view_layer.objects.active
    j.name = new_name
    j.data.name = new_name
    return j


def decimated(src, target, new_name):
    """A copy of src cut down to about target triangles. The model's own normals don't survive a collapse (they are
    kept per corner and the corners move): on a car's panels that shows as pale smears. So a cut-down copy gets its
    normals rebuilt: smooth, with edges sharper than 35 degrees kept hard."""
    o = src.copy()
    o.data = src.data.copy()
    o.name = new_name
    o.data.name = new_name
    scene.collection.objects.link(o)
    n = tris(src)
    if n > target:
        m = o.modifiers.new("dec", 'DECIMATE')
        m.ratio = max(0.01, target / n)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_apply(modifier="dec")
        clear_custom_normals(o)
        o.data.shade_smooth()
        o.data.set_sharp_from_angle(angle=math.radians(35))
    return o


root = bpy.data.objects.new(f"Car_{name}", None)
scene.collection.objects.link(root)
body_full = join(body_parts, "BodyFull")
# Each level: the config's cap, and never more than 35% / 10% of the full model for LOD1 / LOD2 (a light model like
# the W124's 21k body otherwise kept 70% at LOD1). LOD0 stays the model as made unless it is over its cap.
lods = cfg.get("lod", [200000, 30000, 6000])
fracs = (1.0, 0.35, 0.10)
n_body = tris(body_full)
body_lods = [decimated(body_full, min(lods[i], int(fracs[i] * n_body)), f"Body_LOD{i}") for i in range(3)]
for b in body_lods:
    b.parent = root
bpy.data.objects.remove(body_full, do_unlink=True)
wlods = cfg.get("wheel_lod", [8000, 1500])
wheel_tris = 0
for w, parts in wheel_parts.items():
    full = join(parts, f"WheelFull_{w}")
    # Across the car, the pivot goes to the middle of the whole wheel (the brake disc sits inboard of the tyre):
    # Unity's importer re-centres each wheel mesh on its pivot by its bounds. Height and length stay the tyre's axle.
    wmn, wmx = bbox([full])
    wheel_c[w] = Vector(((wmn.x + wmx.x) / 2, wheel_c[w].y, wheel_c[w].z))
    full.data.transform(Matrix.Translation(-wheel_c[w]))          # centred on the axle
    holder = bpy.data.objects.new(f"Wheel_{w}", None)
    scene.collection.objects.link(holder)
    holder.parent = root
    holder.location = wheel_c[w]
    for i in range(2):
        wo = decimated(full, min(wlods[i], int((1.0, 0.25)[i] * tris(full))), f"Wheel_{w}_LOD{i}")
        wo.parent = holder
        wo.matrix_parent_inverse = Matrix.Identity(4)
        wo.location = (0, 0, 0)
        if i == 0:
            wheel_tris = tris(wo)
    bpy.data.objects.remove(full, do_unlink=True)
print(f"CAR {name}: body tris " + ", ".join(str(tris(b)) for b in body_lods) + f"; wheel {wheel_tris} x4")

# ------------------------------------------------------------------ the cockpit (VEH005)
# "cockpit": {"steer": [rim first, then hub and spokes], "dials": [{"kind": "speed|rpm|fuel|temp", "centre": [..],
#   "radius": r}], "lever": [..], optional "eye" and "pedals"}; points and radii in the GLB's own coordinates.
# The steering wheel goes out as "Steer", its origin on the hub; the rest goes into the JSON in Unity's car
# coordinates (x right, y up, z forward): where the driver's eyes are, the column's axis, the dials, the pedal box
# and the gear lever. Unity builds the needles, pedals and lever itself.
import numpy as np


def to_unity(v):
    return [-v.x, v.z, -v.y]                    # Blender (nose -Y, right -X) -> Unity (nose +Z, right +X)


cockpit_out = None
if cockpit:
    if not steer_parts:
        raise SystemExit(f"cockpit: no steering wheel parts matched {cockpit['steer']}")
    rim = steer_parts[0]
    rmn, rmx = bbox([rim])
    hub = (rmn + rmx) / 2
    pts = np.array([tuple(v.co) for v in rim.data.vertices], dtype=np.float64)
    evals, evecs = np.linalg.eigh(np.cov((pts - pts.mean(axis=0)).T))
    axis = Vector(evecs[:, 0]).normalized()     # the rim is thinnest along the column
    if axis.y < 0:
        axis = -axis                            # pointing back at the driver (the nose is -Y)
    rel = [Vector(p) - hub for p in pts]
    radius = max((r - axis * r.dot(axis)).length for r in rel)
    # rework 3 (VEH009): the wheel turns about its own centre, and the hands hold its tube. The hub above is the rim
    # object's box centre: when the object carries the wheel's back cover (the E39's reaches 12 cm behind the rim) and
    # the column is tilted, that box centre is off the ring's centre, so the wheel swung round the column instead of
    # turning in place ("only the middle and the rim move"); and the radius is the rim's OUTER edge, so the fists were
    # sent to a circle outside the tube and behind it. Measured here: the ring's centre from a circle fitted to the
    # outer edge (the farthest vertex in each 10-degree sector, refitted four times), the rim's plane (the median
    # along the column of the vertices within 12 mm of the outer edge), and the tube's width (per sector, in that
    # plane, outer minus inner edge; the median skips the spokes).
    pa = np.array([tuple(r) for r in rel])
    ax_np = np.array(tuple(axis))
    a_all = pa @ ax_np
    ref_v = (Vector((0, 0, 1)) - axis * axis.z).normalized()
    side_v = axis.cross(ref_v).normalized()
    px, py = pa @ np.array(tuple(ref_v)), pa @ np.array(tuple(side_v))
    cx = cy = 0.0
    r_out = radius
    for _ in range(4):
        dx, dy = px - cx, py - cy
        rr, ang = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
        ex, ey = [], []
        for s in range(36):
            sel = (ang >= -180 + s * 10) & (ang < -170 + s * 10)
            if sel.any():
                i = int(np.argmax(np.where(sel, rr, -1.0)))
                ex.append(px[i]); ey.append(py[i])
        ex, ey = np.array(ex), np.array(ey)
        D, E, F = np.linalg.lstsq(np.column_stack([ex, ey, np.ones_like(ex)]), -(ex ** 2 + ey ** 2), rcond=None)[0]
        cx, cy = -D / 2, -E / 2
        r_out = math.sqrt(max(1e-6, cx * cx + cy * cy - F))
    fit_err = float(np.abs(np.hypot(ex - cx, ey - cy) - r_out).max())
    dx, dy = px - cx, py - cy
    rr, ang = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
    band = rr > r_out - 0.012
    a_c = float(np.median(a_all[band]))
    widths = []
    for s in range(36):
        sel = (ang >= -180 + s * 10) & (ang < -170 + s * 10) & (np.abs(a_all - a_c) < 0.02) & (rr > r_out * 0.6)
        if sel.sum() >= 3:
            widths.append(float(rr[sel].max() - rr[sel].min()))
    tube = float(np.clip(np.median(widths) * 0.5 if widths else 0.015, 0.008, 0.025))
    if cockpit.get("rim_tube"):
        # a rim whose back carries a dish or cover inside the ring reads too wide here (the supermini's 2.5 cm, the cap):
        # the tube as seen from the seat, measured by rays in VehicleTests (1.5 cm), is given instead
        print(f"RIM tube {tube * 100:.1f} cm measured, {cockpit['rim_tube'] * 100:.1f} cm from the config")
        tube = float(cockpit["rim_tube"])
    pivot = hub + ref_v * cx + side_v * cy                 # on the column through the ring's centre, at the old depth
    rim_centre = pivot + axis * a_c
    rim_radius = r_out - tube
    print(f"RIM centre {math.hypot(cx, cy) * 1000:.1f} mm across the column from the box centre (circle fit to the outer edge, "
          f"worst sector {fit_err * 1000:.1f} mm off it); outer radius {r_out:.3f} m (was {radius:.3f}), tube {tube * 100:.1f} cm, "
          f"centre line {rim_radius:.3f} m, plane {a_c * 100:+.1f} cm along the column; {len(widths)} sectors measured")
    radius = r_out
    steer = join(steer_parts, "Steer")
    if cockpit.get("smooth_steer"):
        # rework 3: a wheel modelled flat-shaded (the W212's: every facet of its rim and hub showed in the cockpit, the
        # closest thing to the driver's eyes) gets smooth normals, edges sharper than 35 degrees kept hard
        clear_custom_normals(steer)
        steer.data.shade_smooth()
        ang = float(cockpit.get("smooth_steer_angle", 35))
        steer.data.set_sharp_from_angle(angle=math.radians(ang))
        print(f"STEER smooth-shaded (edges over {ang:.0f} degrees kept hard)")
    steer.data.transform(Matrix.Translation(-pivot))         # the origin (Unity's pivot) on the ring's own centre
    steer.location = pivot
    steer.parent = root
    steer.matrix_parent_inverse = Matrix.Identity(4)

    def P(v):
        return chain @ Vector(v)

    # behind and above the hub: 0.47 m back (a driver's eyes sit about there; at 0.6 m the probe looked down onto the
    # driver's own seat cushion), 0.31 m up
    eye = P(cockpit["eye"]) if "eye" in cockpit else hub + Vector((0.0, 0.47, 0.31))
    pedals = P(cockpit["pedals"]) if "pedals" in cockpit else hub + Vector((0.0, -0.42, -0.55))
    lever = P(cockpit["lever"]) if "lever" in cockpit else hub + Vector((-0.36 if hub.x > 0 else 0.36, 0.15, -0.30))
    dials = []
    if cockpit.get("dials") == "auto":
        # no dial faces of its own (or none worth finding): a speed and an rpm dial seen through the top of the
        # wheel, 0.16 m ahead of the hub along the column, 0.13 m up, 0.07 m either side; each snapped onto the first
        # dashboard surface along the line from the eye (1 cm in front of it), so a face never sinks into the dash
        # nor floats in front of it
        from mathutils.bvhtree import BVHTree
        tree = BVHTree.FromObject(body_lods[0], bpy.context.evaluated_depsgraph_get())
        upc = (Vector((0, 0, 1)) - axis * axis.z).normalized()
        across = axis.cross(upc).normalized()
        for kind, s in (("speed", 1.0), ("rpm", -1.0)):
            c = hub - axis * 0.16 + upc * 0.13 + across * 0.07 * s
            d = (c - eye).normalized()
            hit, nrm, idx, dist = tree.ray_cast(eye, d, (c - eye).length + 0.4)
            if hit is not None:
                c = hit - d * 0.01
            print(f"DIAL auto {kind}: {'on the dash' if hit is not None else 'free (nothing behind it)'} at {tuple(round(v, 3) for v in c)}")
            dials.append({"kind": kind, "centre": to_unity(c), "radius": 0.045, "normal": to_unity((eye - c).normalized())})
    for d in (cockpit.get("dials", []) if isinstance(cockpit.get("dials"), list) else []):
        c = P(d["centre"])
        dials.append({"kind": d["kind"], "centre": to_unity(c), "radius": d["radius"] * k,
                      "normal": to_unity((eye - c).normalized())})
    side = "right" if hub.x < 0 else "left"     # Blender's right is -X
    # steerHub is the steering wheel's pivot (rework 3: the ring's centre); the eye, pedals, lever and dials above keep
    # the old box-centre reference, so the cockpit's framing does not move
    cockpit_out = {"steerHub": to_unity(pivot), "steerAxis": to_unity(axis), "steerRadius": radius,
                   "rimCentre": to_unity(rim_centre), "rimRadius": rim_radius, "rimTube": tube, "eye": to_unity(eye),
                   "pedals": to_unity(pedals), "lever": to_unity(lever), "dials": dials, "drive": side}
    print(f"COCKPIT {side}-hand drive: wheel radius {radius:.3f} m at {tuple(round(v, 2) for v in hub)}, column "
          f"{tuple(round(v, 2) for v in axis)}; eye {tuple(round(v, 2) for v in eye)} ({eye.z:.2f} m up); "
          f"lever {tuple(round(v, 2) for v in lever)}; {len(dials)} dials")

# ------------------------------------------------------------------ materials as data
def socket_image(sock, seen=None):
    """The image feeding a socket, through normal-map and separate-colour nodes; and which channel."""
    if not sock.is_linked:
        return None, None
    n = sock.links[0].from_node
    ch = sock.links[0].from_socket.name
    if n.type == 'TEX_IMAGE':
        return n.image, None
    if n.type in ('NORMAL_MAP',):
        return socket_image(n.inputs['Color'])[0], None
    if n.type in ('SEPARATE_COLOR', 'SEPRGB', 'SEPARATE_RGB'):
        img, _ = socket_image(n.inputs[0])
        return img, ch
    for i in n.inputs:
        if i.is_linked:
            img, c = socket_image(i)
            if img:
                return img, c
    return None, None


def save_image(img):
    """The texture's own bytes as they came in the GLB (no re-encoding, no colour conversion)."""
    if not img:
        return None
    if img.packed_file:
        data = bytes(img.packed_file.data)
    elif img.filepath and os.path.exists(bpy.path.abspath(img.filepath)):
        data = open(bpy.path.abspath(img.filepath), "rb").read()
    else:
        print(f"TEXTURE {img.name}: no data")
        return None
    ext = ".png" if data[:4] == b"\x89PNG" else ".jpg" if data[:2] == b"\xff\xd8" else None
    if not ext:
        print(f"TEXTURE {img.name}: unknown format {data[:8]!r}")
        return None
    fn = re.sub(r"[^A-Za-z0-9_-]", "_", os.path.splitext(img.name)[0]) + ext
    path = os.path.join(tex_dir, fn)
    if not os.path.exists(path) or open(path, "rb").read() != data:
        open(path, "wb").write(data)
    return os.path.relpath(path, out_dir).replace("\\", "/")


# ------------------------------------------------------------------ fewer materials (each one is a draw call in Unity)
# The E39 came with 54 materials and its cut-down levels kept every one: 93 parked real cars would cost thousands of
# draw calls. Untextured materials that look the same (colour within 0.04, metal and roughness within 0.2, same role)
# become one at every level; the far level gets a handful of flat colours, each texture averaged in.
import numpy as np
LAMP = re.compile(r"light|lamp|head|tail|indicat|red|orange|amber|signal|turn", re.I)   # as CarImporter's lamp test


def lamp_kind(m):
    """The lamp kind a material is named for in the config's "lamps" (None when it isn't a lamp)."""
    for kind, keys in cfg.get("lamps", {}).items():
        if m and any(m.name == key[1:] if key.startswith("=") else key.lower() in m.name.lower() for key in keys):
            return kind
    return None


def material_class(m, lamp_split=True):
    if lamp_split and lamp_kind(m):
        return "lamp_" + lamp_kind(m)            # a lamp never merges with anything but the same kind of lamp
    if cfg.get("paint") and any(p.lower() in m.name.lower() for p in cfg["paint"]):
        return "paint"
    if getattr(m, "surface_render_method", "DITHERED") == 'BLENDED' or (cfg.get("glass") and any(g.lower() in m.name.lower() for g in cfg["glass"])):
        return "lamp" if LAMP.search(m.name) else "glass"
    return "other"


def flat_props(m):
    """(colour, metal, rough) of an untextured material; None for a textured one (kept as it is)."""
    b = bsdf_of(m)
    if not b or any(b.inputs[s].is_linked for s in ("Base Color", "Normal", "Roughness", "Metallic", "Alpha")):
        return None
    return list(b.inputs["Base Color"].default_value), b.inputs["Metallic"].default_value, b.inputs["Roughness"].default_value


def channel_factor(sock):
    """How a metallic or roughness input is fed: (from the texture?, factor or plain value). glTF's factors come in
    as a multiply node between the texture's channel and the shader (the W123's metal: blue x 0)."""
    if not sock.is_linked:
        return False, float(sock.default_value)
    n = sock.links[0].from_node
    if n.type == 'MATH' and n.operation == 'MULTIPLY':
        free = [i for i in n.inputs if not i.is_linked]
        return True, float(free[0].default_value) if free else 1.0
    return True, 1.0


_avg = {}


def far_props(m):
    """What a material looks like from far away: its colour with the base texture averaged in (linear)."""
    b = bsdf_of(m)
    if not b:
        return [0.2, 0.2, 0.2, 1.0], 0.0, 0.6
    col = list(b.inputs["Base Color"].default_value)
    img, _ = socket_image(b.inputs["Base Color"])
    if img is not None and img.size[0] > 0:
        if img.name not in _avg:
            px = np.empty(img.size[0] * img.size[1] * 4, dtype=np.float32)
            img.pixels.foreach_get(px)
            mean = px.reshape(-1, 4)[::31, :3].mean(axis=0)
            if img.colorspace_settings.name.lower().startswith("srgb"):          # stored sRGB: to linear
                mean = np.where(mean <= 0.04045, mean / 12.92, ((mean + 0.055) / 1.055) ** 2.4)
            _avg[img.name] = [float(v) for v in mean]
        col = _avg[img.name] + [col[3]]
    m_tex, m_val = channel_factor(b.inputs["Metallic"])           # a texture's channel: about half its factor
    r_tex, r_val = channel_factor(b.inputs["Roughness"])
    return col, m_val * 0.5 if m_tex else m_val, r_val * 0.6 if r_tex else r_val


def flat_material(label, cls, col, metal, rough):
    kind = {"glass": "Glass", "lamp": "Lamp"}.get(cls, "")      # the names keep the glass and lamp roles in Unity
    m = bpy.data.materials.new(f"Far{kind}{label}")
    m.use_nodes = True
    b = bsdf_of(m)
    b.inputs["Base Color"].default_value = col
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if cls in ("glass", "lamp"):
        m.surface_render_method = 'BLENDED'
        b.inputs["Alpha"].default_value = 0.6
    return m


def compact_slots(o, remap):
    """Every slot swapped through remap, then each material kept in one slot only (faces moved to it)."""
    me = o.data
    old = [remap.get(m, m) for m in me.materials]
    order = []
    for m in old:
        if m not in order:
            order.append(m)
    idx = np.array([order.index(m) for m in old] or [0], dtype=np.int32)
    mi = np.empty(len(me.polygons), dtype=np.int32)
    me.polygons.foreach_get("material_index", mi)
    mi = idx[np.clip(mi, 0, len(idx) - 1)]
    me.materials.clear()
    for m in order:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", mi)


def merge_materials(objs, props, tol, mr_tol=0.2, make_new=False, lamp_split=True):
    reps, remap = [], {}
    for o in objs:
        for m in o.data.materials:
            if not m or m in remap:
                continue
            cls = material_class(m, lamp_split)
            p = props(m)
            if p is None:
                remap[m] = m
                continue
            col, metal, rough = p
            hit = next((r for r in reps if r[0] == cls and max(abs(a - c) for a, c in zip(r[1][:3], col[:3])) < tol
                        and abs(r[2] - metal) < mr_tol and abs(r[3] - rough) < mr_tol), None)
            if hit:
                remap[m] = hit[4]
                continue
            # paint keeps its own material (Unity recolours it by its name); the rest get new flat ones when asked
            nm = flat_material(f"_{len(reps)}", cls, col, metal, rough) if make_new and cls != "paint" else m
            reps.append((cls, col, metal, rough, nm))
            remap[m] = nm
    for o in objs:
        compact_slots(o, remap)
    return len({m for o in objs for m in o.data.materials})


before = len({m for o in root.children_recursive if o.type == 'MESH' for m in o.data.materials})
near = [o for o in root.children_recursive if o.type == 'MESH' and not o.name.endswith("LOD2")]
n_near = merge_materials(near, flat_props, 0.04)
# past ~40 m only the broad colours read: coarse steps, shine ignored
n_far = merge_materials([b for b in body_lods if b.name.endswith("LOD2")], far_props, 0.15, mr_tol=1.01, make_new=True, lamp_split=False)
print(f"MERGED materials: {before} -> {n_near} near and mid, {n_far} on the far body")


def metal_smooth_map(rel, metal, rough):
    """glTF's metallic-roughness map (G roughness, B metal) rewritten the way URP Lit reads it: metal in RGB,
    smoothness (1 - roughness) in alpha, each channel times its factor, or the plain value when the shader input
    isn't wired to the texture. Written beside the original as <name>_MS<n>.png."""
    src = os.path.join(out_dir, rel)
    dst = os.path.splitext(src)[0] + f"_MS{len(ms_done)}.png"
    img = bpy.data.images.load(src)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    out = np.empty_like(px)
    m_tex, m_val = metal
    r_tex, r_val = rough
    mval = px[:, :, 2] * m_val if m_tex else np.full((h, w), m_val, dtype=np.float32)
    out[:, :, 0] = out[:, :, 1] = out[:, :, 2] = np.clip(mval, 0, 1)
    out[:, :, 3] = 1.0 - np.clip(px[:, :, 1] * r_val if r_tex else np.full((h, w), r_val, dtype=np.float32), 0, 1)
    ms = bpy.data.images.new(os.path.basename(dst), w, h, alpha=True)
    ms.pixels[:] = out.ravel()
    ms.filepath_raw = dst
    ms.file_format = 'PNG'
    ms.save()
    bpy.data.images.remove(ms)
    bpy.data.images.remove(img)
    return os.path.relpath(dst, out_dir).replace("\\", "/")


used = {m for o in root.children_recursive if o.type == 'MESH' for m in o.data.materials if m}
mats = {}
ms_done = {}
for m in used:
    rec = {"name": m.name, "baseColor": [0.8, 0.8, 0.8, 1.0], "metallic": 0.0, "roughness": 0.5, "alpha": 1.0,
           "role": "other", "baseMap": None, "normalMap": None, "msMap": None}
    bsdf = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None) if m.use_nodes else None
    if bsdf:
        rec["baseColor"] = list(bsdf.inputs["Base Color"].default_value)
        rec["metallic"] = float(bsdf.inputs["Metallic"].default_value)
        rec["roughness"] = float(bsdf.inputs["Roughness"].default_value)
        rec["alpha"] = float(bsdf.inputs["Alpha"].default_value)
        img, _ = socket_image(bsdf.inputs["Base Color"])
        rec["baseMap"] = save_image(img)
        img, _ = socket_image(bsdf.inputs["Normal"])
        rec["normalMap"] = save_image(img)
        img, ch = socket_image(bsdf.inputs["Roughness"])
        orm = save_image(img)                            # glTF metallic-roughness: G roughness, B metal
        if orm:
            metal, rough = channel_factor(bsdf.inputs["Metallic"]), channel_factor(bsdf.inputs["Roughness"])
            key = (orm, metal, rough)
            if key not in ms_done:
                ms_done[key] = metal_smooth_map(orm, metal, rough)
            rec["msMap"] = ms_done[key]
        em = bsdf.inputs.get("Emission Color") or bsdf.inputs.get("Emission")
        if em and bsdf.inputs.get("Emission Strength") and bsdf.inputs["Emission Strength"].default_value > 0 and max(em.default_value[:3]) > 0.01:
            rec["emission"] = list(em.default_value[:3])
    # glTF alpha modes as Blender's importer sets them: BLEND -> a blended surface; MASK -> alpha wired to the shader
    # on a dithered one. (blend_method is not read: in Blender 4.2+ it reports HASHED for every opaque material.)
    alpha_linked = bool(bsdf and bsdf.inputs["Alpha"].is_linked)
    rec["alphaMode"] = ("blend" if getattr(m, "surface_render_method", "DITHERED") == 'BLENDED'
                        else "clip" if alpha_linked else "opaque")
    rec["transparent"] = rec["alphaMode"] == "blend" or rec.get("alpha", 1.0) < 0.95
    if cfg.get("paint") and any(p.lower() in m.name.lower() for p in cfg["paint"]):
        rec["role"] = "paint"
    elif rec["transparent"] or cfg.get("glass") and any(g.lower() in m.name.lower() for g in cfg["glass"]):
        rec["role"] = "glass"
        rec["transparent"] = True
    if lamp_kind(m):
        rec["lamp"] = lamp_kind(m)
    mats[m.name] = rec


def repaint_sidewall(path, centre, tyre, radii, live=None):
    """Brand lettering on a tyre photo's sidewall replaced by plain rubber: the ring between the rim and the shoulder
    tread is refilled with the ring's own median tone, a slight shading across it and two moulded ridges.
    centre: the tyre's centre (fractions of the image, y from the top); tyre: its outer radii across and up (fractions
    of the width and height: photos are often slightly oval); radii: the ring, as fractions of the tyre's radius."""
    import numpy as np
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    ys, xs = np.mgrid[0:h, 0:w]                          # Blender's rows run from the bottom
    r = np.hypot((xs + 0.5 - centre[0] * w) / (tyre[0] * w), (ys + 0.5 - (1 - centre[1]) * h) / (tyre[1] * h))
    r0, r1 = radii
    ppu = tyre[0] * w                                    # pixels per unit of r, for the feather below
    band = (r >= r0) & (r <= r1)
    tone = np.median(px[band][:, :3], axis=0)
    t = np.clip((r - r0) / (r1 - r0), 0, 1)
    shade = 0.9 + 0.2 * t                                                              # a touch lighter outwards
    ridge = 1 + 0.35 * np.exp(-((t - 0.12) / 0.025) ** 2) + 0.25 * np.exp(-((t - 0.9) / 0.03) ** 2)
    fill = tone[None, None, :] * (shade * ridge)[:, :, None]
    edge = np.clip(np.minimum(r - r0, r1 - r) * ppu / 3.0, 0, 1)[:, :, None]        # 3 px feather into the photo
    px[:, :, :3] = np.where(band[:, :, None], px[:, :, :3] * (1 - edge) + fill * edge, px[:, :, :3])
    img.pixels[:] = px.ravel()
    img.filepath_raw = path
    img.file_format = 'PNG' if path.lower().endswith(".png") else 'JPEG'
    img.save()
    bpy.data.images.remove(img)
    if live is not None and tuple(live.size) == (w, h):                              # the preview shows it too
        live.pixels[:] = px.ravel()
    print(f"SIDEWALL {os.path.basename(path)}: ring {r0:.3f}-{r1:.3f} refilled with tone {np.round(tone, 3).tolist()}")


def patch_circles(path, circles, live=None, mode="color"):
    """Badges painted into a texture filled with the colour just around them: each circle (centre x, y as fractions
    of the image, y from the top; radius as a fraction of the width) takes the median of the ring 1.0-1.35 radii
    out, feathered over 2 px. For made-up maker emblems that read as real ones from a distance."""
    import numpy as np
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    ys, xs = np.mgrid[0:h, 0:w]
    for cx, cy, r in circles:
        d = np.hypot(xs + 0.5 - cx * w, ys + 0.5 - (1 - cy) * h) / (r * w)
        ring = (d >= 1.0) & (d <= 1.35)
        ch = 4 if mode == "rgba" else 3                   # a metal/smoothness map keeps the emblem in its alpha
        tone = np.array([0.5, 0.5, 1.0], dtype=np.float32) if mode == "normal" else np.median(px[ring][:, :ch], axis=0)
        edge = np.clip((1.0 - d) * r * w / 2.0, 0, 1)[:, :, None]
        px[:, :, :ch] = px[:, :, :ch] * (1 - edge) + tone[None, None, :] * edge
        print(f"PATCH {os.path.basename(path)}: circle ({cx:.3f}, {cy:.3f}) r {r:.3f} filled with {np.round(tone, 3).tolist()}")
    img.pixels[:] = px.ravel()
    img.filepath_raw = path
    img.file_format = 'PNG' if path.lower().endswith(".png") else 'JPEG'
    img.save()
    bpy.data.images.remove(img)
    if live is not None and tuple(live.size) == (w, h):
        live.pixels[:] = px.ravel()


for mat_name, circles in cfg.get("patch", {}).items():
    if mats.get(mat_name, {}).get("baseMap"):
        m = bpy.data.materials[mat_name]
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        patch_circles(os.path.join(out_dir, mats[mat_name]["baseMap"]), circles, socket_image(bsdf.inputs["Base Color"])[0])
        # the emblem is embossed in the normal map and shines in the metal map too: flatten those the same way
        for key, mode in (("normalMap", "normal"), ("msMap", "rgba")):
            if mats[mat_name].get(key):
                patch_circles(os.path.join(out_dir, mats[mat_name][key]), circles, mode=mode)
for mat_name, rp in cfg.get("sidewall", {}).items():
    if mats.get(mat_name, {}).get("baseMap"):
        m = bpy.data.materials[mat_name]
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        repaint_sidewall(os.path.join(out_dir, mats[mat_name]["baseMap"]), rp["centre"], rp["tyre"], rp["r"],
                         socket_image(bsdf.inputs["Base Color"])[0])
# ------------------------------------------------------------------ the lamps as points (headlights, brake lights...)
# Each lamp kind's faces on the near body, one cluster per side (by the sign of x), area-weighted centre and the
# radius of a disc of the same area, in Unity car coordinates; plus lamps placed by hand ("lights"), mirrored.
lights_out = []
if cfg.get("lamps") or cfg.get("lights"):
    body0 = body_lods[0]
    acc = {}
    for p in body0.data.polygons:
        m = body0.data.materials[p.material_index] if p.material_index < len(body0.data.materials) else None
        kind = lamp_kind(m)
        if not kind:
            continue
        c = p.center
        key = (kind, 1 if c.x >= 0 else -1, 1 if c.y < 0 else -1)      # side, and front (nose -Y) or back
        a = p.area
        s = acc.setdefault(key, [Vector(), 0.0])
        s[0] += c * a
        s[1] += a
    for (kind, sgn, end), (sum_c, area) in sorted(acc.items()):
        if area <= 1e-6:
            continue
        c = sum_c / area
        if kind == "head" and end < 0:
            kind = "reverse"                     # clear lamp glass at the back: the reversing lights
        elif kind == "tail" and end > 0:
            kind = "indicator"                   # a lamp atlas shared front and back: the front ones are indicators
        lights_out.append({"kind": kind, "pos": [round(v, 4) for v in to_unity(c)], "size": round(math.sqrt(area / math.pi), 4)})
    for hand in cfg.get("lights", []):
        if hand.get("unity"):                    # given in Unity car coordinates and metres already
            u = Vector(hand["pos"])
            c = Vector((-u.x, -u.z, u.y))
        else:
            c = chain @ Vector(hand["pos"])
        for sgn in (1, -1):
            cc = Vector((abs(c.x) * sgn, c.y, c.z))
            size = hand.get("size", 0.08) * (1.0 if hand.get("unity") else k)
            lights_out.append({"kind": hand["kind"], "pos": [round(v, 4) for v in to_unity(cc)], "size": round(size, 4)})
    for l in lights_out:
        print(f"LIGHT {l['kind']}: at {l['pos']} size {l['size']}")
    missing = [kd for kd in ("head", "tail") if not any(l["kind"] == kd for l in lights_out)]
    if missing:
        print(f"LIGHT none found for {missing}")

# a list, not a map: Unity's JsonUtility reads arrays of records but not dictionaries
out_json = {"name": name, "length": cfg["length"], "wheelRadius": sum(wheel_r.values()) / 4 if wheel_r else 0.0,
            "interior": cfg.get("interior", True), "hasCockpit": cockpit_out is not None, "cockpit": cockpit_out or {},
            "materials": sorted(mats.values(), key=lambda r: r["name"])}
if static:
    out_json["static"] = True
if cfg.get("lamps") or cfg.get("lights"):
    out_json["lights"] = lights_out
json.dump(out_json, open(os.path.join(out_dir, f"Car_{name}.materials.json"), "w"), indent=1)
print(f"MATERIALS {len(mats)}: paint {[n for n, r in mats.items() if r['role'] == 'paint']}, glass {[n for n, r in mats.items() if r['role'] == 'glass']}")

# ------------------------------------------------------------------ export
bpy.ops.object.select_all(action='DESELECT')
for o in [root] + list(root.children_recursive):
    o.select_set(True)
out = os.path.join(out_dir, f"Car_{name}.fbx")
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'EMPTY', 'MESH'},
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         bake_space_transform=True, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False,
                         path_mode='STRIP', embed_textures=False)
print("EXPORTED", out)

# ------------------------------------------------------------------ preview: three views with a 1.8 m person box
if cfg.get("preview"):
    for o in root.children_recursive:
        if "LOD1" in o.name or "LOD2" in o.name:
            o.hide_render = True
    bpy.ops.mesh.primitive_cube_add(size=1, location=(1.5, -3.2, 0.9))      # a 1.8 m person ahead of the left headlight
    bpy.context.active_object.scale = (0.45, 0.3, 1.8)
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 40
    scene.collection.objects.link(cam)
    scene.camera = cam
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(sun)
    w = bpy.data.worlds.new("w"); w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.6, 0.65, 0.7, 1)
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
    scene.world = w
    eng = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in eng else "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 640, 360
    base = os.path.splitext(cfg["preview"])[0]
    fl = wheel_c["FL"] if wheel_c else Vector((0.9, -1.5, 0.35))
    bmn, bmx = bbox([body_lods[0]])
    g = max(1.0, cfg["length"] / 4.6)                   # big vehicles: the cameras stand back
    zc = (bmx.z * 0.4) if static else 0.6
    # the nose and tail close-ups are where badges hide (grille stars, boot lettering)
    shots = [("front", (4.2 * g, -6.0 * g, 1.8 * g), (0, 0, zc)), ("side", (8.0 * g, 0.0, 1.2 * g), (0, 0, zc)),
             ("rear", (-4.2 * g, 6.0 * g, 1.8 * g), (0, 0, zc)),
             ("nose", (0.6, bmn.y - 1.7 * g, 1.15 * g), (0, bmn.y, 0.7 * g)),
             ("tail", (-0.6, bmx.y + 1.7 * g, 1.25 * g), (0, bmx.y, 0.8 * g))]
    if not static:
        shots.insert(3, ("wheel", (fl.x + 1.6, fl.y - 0.6, 0.55), (fl.x, fl.y, fl.z)))
    for tag, loc, at in shots:
        cam.data.lens = 40
        cam.location = loc
        cam.rotation_euler = (Vector(at) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = f"{base}_{tag}.png"
        bpy.ops.render.render(write_still=True)
    if cockpit_out:
        # the driver's view: from the eye, ahead and a little down, a wide lens as in the game
        cam.data.lens = 16
        cam.location = eye
        cam.rotation_euler = (Vector((0.0, -1.0, -0.17))).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = f"{base}_cockpit.png"
        bpy.ops.render.render(write_still=True)
