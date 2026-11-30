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
if cfg.get("fix_normals"):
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

# ------------------------------------------------------------------ nose to -Y
turn = {"-Y": 0, "+Y": 180, "-X": 90, "+X": -90}[cfg.get("nose", "-Y")]     # degrees about Z that bring the nose to -Y
# every move of the model from here on is also kept in one matrix: the cockpit points in the config are given in the
# GLB's own coordinates and follow the model through it
chain = Matrix.Identity(4)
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
tyres = [o for o in scene.objects if matches(o, cfg["tyre"])]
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
wheel_c = {k: sum((c for c, s in v), Vector()) / len(v) for k, v in corners.items()}
wheel_r = {k: max(max(s.y, s.z) for c, s in v) / 2 for k, v in corners.items()}

# ------------------------------------------------------------------ scale to the real length, tyres on the ground
mn_all, mx_all = bbox(list(scene.objects))
k = cfg["length"] / (mx_all.y - mn_all.y)
S = Matrix.Scale(k, 4)
for o in scene.objects:
    o.data.transform(S)
wheel_c = {kk: v * k for kk, v in wheel_c.items()}
wheel_r = {kk: v * k for kk, v in wheel_r.items()}
ground = min(wheel_c[w].z - wheel_r[w] for w in wheel_c)
mid = Vector(((wheel_c["FL"].x + wheel_c["FR"].x) / 2, (wheel_c["FL"].y + wheel_c["RL"].y) / 2, ground))
T = Matrix.Translation(-mid)
for o in scene.objects:
    o.data.transform(T)
wheel_c = {kk: v - mid for kk, v in wheel_c.items()}
chain = T @ S @ chain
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
    steer = join(steer_parts, "Steer")
    steer.data.transform(Matrix.Translation(-hub))
    steer.location = hub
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
    for d in cockpit.get("dials", []):
        c = P(d["centre"])
        dials.append({"kind": d["kind"], "centre": to_unity(c), "radius": d["radius"] * k,
                      "normal": to_unity((eye - c).normalized())})
    side = "right" if hub.x < 0 else "left"     # Blender's right is -X
    cockpit_out = {"steerHub": to_unity(hub), "steerAxis": to_unity(axis), "steerRadius": radius, "eye": to_unity(eye),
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


def material_class(m):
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


def merge_materials(objs, props, tol, mr_tol=0.2, make_new=False):
    reps, remap = [], {}
    for o in objs:
        for m in o.data.materials:
            if not m or m in remap:
                continue
            cls = material_class(m)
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
n_far = merge_materials([b for b in body_lods if b.name.endswith("LOD2")], far_props, 0.15, mr_tol=1.01, make_new=True)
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


for mat_name, rp in cfg.get("sidewall", {}).items():
    if mats.get(mat_name, {}).get("baseMap"):
        m = bpy.data.materials[mat_name]
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        repaint_sidewall(os.path.join(out_dir, mats[mat_name]["baseMap"]), rp["centre"], rp["tyre"], rp["r"],
                         socket_image(bsdf.inputs["Base Color"])[0])
# a list, not a map: Unity's JsonUtility reads arrays of records but not dictionaries
json.dump({"name": name, "length": cfg["length"], "wheelRadius": sum(wheel_r.values()) / 4,
           "interior": cfg.get("interior", True), "hasCockpit": cockpit_out is not None, "cockpit": cockpit_out or {},
           "materials": sorted(mats.values(), key=lambda r: r["name"])},
          open(os.path.join(out_dir, f"Car_{name}.materials.json"), "w"), indent=1)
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
    fl = wheel_c["FL"]
    bmn, bmx = bbox([body_lods[0]])
    # the nose and tail close-ups are where badges hide (grille stars, boot lettering)
    for tag, loc, at in (("front", (4.2, -6.0, 1.8), (0, 0, 0.6)), ("side", (8.0, 0.0, 1.2), (0, 0, 0.6)),
                         ("rear", (-4.2, 6.0, 1.8), (0, 0, 0.6)),
                         ("wheel", (fl.x + 1.6, fl.y - 0.6, 0.55), (fl.x, fl.y, fl.z)),
                         ("nose", (0.6, bmn.y - 1.7, 1.15), (0, bmn.y, 0.7)),
                         ("tail", (-0.6, bmx.y + 1.7, 1.25), (0, bmx.y, 0.8))):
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
