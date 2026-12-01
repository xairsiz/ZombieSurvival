# Rework 3 (VEH009): what is drawn inside a real car's steering wheel, and which object owns it.
# The ninth playtest found the E39's spokes standing still while its rim and hub turned: the config named only the
# rim and the hub as the steering wheel, so every other part of the wheel stayed in the body.
# This probe loads a car config's GLB the way car_prep.py does (transforms baked, the config's deletions, extract and
# make_steer), measures the rim (the first "cockpit"/"steer" entry) for its hub, column and radius, and lists every loose
# piece of every other object that lies in the wheel's disc (inside 1.02 x the rim radius, within the depth window
# along the column). It renders the wheel from both sides along the column: the configured steering parts red, the
# pieces in the disc green, everything else grey.
# Usage: blender -b --factory-startup -P car_steer_probe.py -- <config.json> <out_dir> [depth_in_rim_radii]
import bpy, bmesh, sys, os, json, math
from mathutils import Vector, Matrix
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
cfg = json.load(open(argv[0]))
out_dir = argv[1]
depth = float(argv[2]) if len(argv) > 2 else 0.6
os.makedirs(out_dir, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=cfg["src"])
scene = bpy.context.scene


def matches(o, keys):
    names = [o.name.lower()] + [m.name.lower() for m in o.data.materials if m]
    return any(o.name == k[1:] if k.startswith("=") else any(k.lower() in n for n in names) for k in keys)


meshes = [o for o in scene.objects if o.type == 'MESH']
world = {o.name: o.matrix_world.copy() for o in meshes}
for o in meshes:
    o.data = o.data.copy()
    o.parent = None
    o.data.transform(world[o.name])
    o.matrix_world = Matrix.Identity(4)
for o in [o for o in scene.objects if o.type != 'MESH']:
    bpy.data.objects.remove(o, do_unlink=True)
if cfg.get("rotate"):
    R = (Matrix.Rotation(math.radians(cfg["rotate"][2]), 4, 'Z') @ Matrix.Rotation(math.radians(cfg["rotate"][1]), 4, 'Y')
         @ Matrix.Rotation(math.radians(cfg["rotate"][0]), 4, 'X'))
    for o in scene.objects:
        o.data.transform(R)
for o in list(scene.objects):
    if cfg.get("delete") and matches(o, cfg["delete"]):
        bpy.data.objects.remove(o, do_unlink=True)

# the same helpers car_prep.py uses for a wheel modelled into the dashboard, or one it has to make
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "car_prep.py")).read()
exec(compile(_src[_src.index("def extract_pieces("):_src.index('\nif cfg.get("make_steer"):')], "car_prep helpers", "exec"))
if cfg.get("make_steer"):
    make_steer(cfg["make_steer"])
for e in cfg.get("extract", []):
    src = next((o for o in scene.objects if o.type == 'MESH' and (o.name == e["object"][1:] if e["object"].startswith("=") else e["object"].lower() in o.name.lower())), None)
    if src:
        extract_pieces(src, e["box"], e["name"])

ck = cfg.get("cockpit") or {}
steer_parts = []
for key in ck.get("steer", []):
    steer_parts += [o for o in scene.objects if o not in steer_parts and matches(o, [key])]
if not steer_parts:
    raise SystemExit("no steering parts matched")
rim = steer_parts[0]
pts = np.array([tuple(v.co) for v in rim.data.vertices], dtype=np.float64)
mn, mx = pts.min(axis=0), pts.max(axis=0)
hub = Vector(((mn + mx) / 2).tolist())
evals, evecs = np.linalg.eigh(np.cov((pts - pts.mean(axis=0)).T))
axis = Vector(evecs[:, 0]).normalized()
rel = pts - np.array(hub)
ax = np.array(axis)
a_rim = rel @ ax
radial = np.linalg.norm(rel - np.outer(a_rim, ax), axis=1)
Rr = float(radial.max())
print(f"PROBE {cfg['name']}: rim '{rim.name}' hub {tuple(round(v, 4) for v in hub)} axis {tuple(round(v, 3) for v in axis)} "
      f"radius {Rr:.4f} (GLB units), rim depth {a_rim.min():.4f}..{a_rim.max():.4f}")
for p in steer_parts:
    q = np.array([tuple(v.co) for v in p.data.vertices]) - np.array(hub)
    a = q @ ax
    r = np.linalg.norm(q - np.outer(a, ax), axis=1)
    print(f"  STEER part '{p.name}' mats {[m.name for m in p.data.materials if m]}: {len(q)} verts, r {r.min():.3f}..{r.max():.3f}, a {a.min():.3f}..{a.max():.3f}")

lo_a, hi_a = -depth * Rr, depth * Rr
found = []
islands_in = {}
for o in scene.objects:
    if o in steer_parts or o.type != 'MESH' or len(o.data.vertices) == 0:
        continue
    q = np.array([tuple(v.co) for v in o.data.vertices]) - np.array(hub)
    a = q @ ax
    r = np.linalg.norm(q - np.outer(a, ax), axis=1)
    inside = (r <= Rr * 1.02) & (a >= lo_a) & (a <= hi_a)
    if not inside.any():
        continue
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.verts.ensure_lookup_table()
    seen = set()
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
        idx = sorted({v.index for g in isl for v in g.verts})
        ins = inside[idx]
        if not ins.any():
            continue
        frac = ins.mean()
        if frac > 0.999:
            islands_in.setdefault(o.name, []).extend(g.index for g in isl)
        mats = sorted({o.data.materials[g.material_index].name for g in isl if o.data.materials and g.material_index < len(o.data.materials) and o.data.materials[g.material_index]})
        found.append((o.name, len(idx), frac, r[idx].min() / Rr, r[idx].max() / Rr, a[idx].min() / Rr, a[idx].max() / Rr, mats, len(isl)))
    bm.free()
objs = {}
for f in found:
    e = objs.setdefault(f[0], {"whole": 0, "wv": 0, "part": 0, "pv": 0, "r": [9, -9], "a": [9, -9], "mats": set(), "pr": [9, -9], "pa": [9, -9]})
    k = "whole" if f[2] > 0.999 else "part"
    e[k] += 1
    e["wv" if k == "whole" else "pv"] += f[1]
    rr, aa = (e["r"], e["a"]) if k == "whole" else (e["pr"], e["pa"])
    rr[0] = min(rr[0], f[3]); rr[1] = max(rr[1], f[4]); aa[0] = min(aa[0], f[5]); aa[1] = max(aa[1], f[6])
    e["mats"].update(f[7])
for name, e in sorted(objs.items(), key=lambda kv: -kv[1]["wv"]):
    print(f"  IN DISC '{name}' mats {sorted(e['mats'])}: {e['whole']} pieces wholly inside ({e['wv']} verts; r {e['r'][0]:.2f}..{e['r'][1]:.2f} R, "
          f"a {e['a'][0]:+.2f}..{e['a'][1]:+.2f} R); {e['part']} pieces partly inside ({e['pv']} verts; r {e['pr'][0]:.2f}..{e['pr'][1]:.2f} R, a {e['pa'][0]:+.2f}..{e['pa'][1]:+.2f} R)")

# render: the configured steering parts red; each other object's pieces wholly in the disc in its own colour; the rest
# hidden ("_ctx" renders keep the rest in grey for context)
palette = [(0.1, 0.8, 0.2), (0.15, 0.4, 0.95), (0.95, 0.8, 0.1), (0.8, 0.2, 0.9), (0.1, 0.85, 0.85), (1.0, 0.5, 0.1),
           (0.6, 0.35, 0.15), (0.95, 0.95, 0.95), (0.4, 0.9, 0.5), (0.3, 0.3, 0.6)]
pieces = []
for i, (name, faces) in enumerate(sorted(islands_in.items())):
    src = bpy.data.objects[name]
    cp = src.copy()
    cp.data = src.data.copy()
    cp.name = "IN_" + name
    scene.collection.objects.link(cp)
    bm = bmesh.new()
    bm.from_mesh(cp.data)
    bm.faces.ensure_lookup_table()
    keep = set(faces)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index not in keep], context='FACES')
    bm.to_mesh(cp.data)
    bm.free()
    col = palette[i % len(palette)]
    cp.color = col + (1,)
    pieces.append(cp)
    print(f"  COLOUR {col} = '{name}'")
for o in scene.objects:
    if o in steer_parts:
        o.color = (0.9, 0.1, 0.1, 1)
    elif o not in pieces:
        o.color = (0.5, 0.5, 0.5, 1)
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.color_type = 'OBJECT'
scene.display.shading.light = 'STUDIO'
scene.render.resolution_x, scene.render.resolution_y = 900, 900
cam_data = bpy.data.cameras.new("cam")
cam_data.lens_unit = 'FOV'
cam_data.angle = math.radians(40)
cam_data.clip_start = Rr * 0.05
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
side = axis.cross(Vector((0, 0, 1)) if abs(axis.z) < 0.9 else Vector((1, 0, 0))).normalized()
others = [o for o in scene.objects if o.type == 'MESH' and o not in steer_parts and o not in pieces]
for ctx in (False, True):
    for o in others:
        o.hide_render = not ctx
    for vec, tag in ((axis, "back"), (-axis, "front"), (side, "side")):
        cam.location = hub + vec * Rr * 3.2
        d = (hub - cam.location).normalized()
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()     # the camera's own +Y up (('-Z', 'Z') rendered upside down)
        scene.render.filepath = os.path.join(out_dir, f"steer_{cfg['name']}_{tag}{'_ctx' if ctx else ''}.png")
        bpy.ops.render.render(write_still=True)
print("PROBE done")
