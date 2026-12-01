# Hip framing search for a handgun in the first-person hands (rework 3b, WPN010; tenth playtest: "the pistol grips
# are still unnatural", "one big glove covers the revolver at the hip").
#
# Places a camera against the held gun the way ViewmodelImporter places the gun against the game camera at the hip
# (the right wrist at (x, y, z) in the view's space, right/up/ahead in metres; the bore turned yaw degrees to the
# right and pitch degrees up; the gun upright, never canted), through the guns' 50-degree viewmodel lens at 16:9, and
# renders flat-colour masks: the gun alone, and the gun with the gloves (the arms mesh cut to the hand bones; the
# sleeves are re-reached at run time from the body's shoulders). For each pose of a grid it reports:
#   - hid: the share of the gun's own pixels the gloves cover (target 35% or less);
#   - gloves: the gloves' share of the screen;
#   - inside: whether the whole gun is on screen; low right: the gun's centre in the lower right quarter;
#   - aim: how far the bore's line passes from the screen's middle (pixels at 1920), the muzzle "at the crosshair".
# and renders the best poses shaded for review.
#
# Usage: blender -b --factory-startup -P Tools/Blender/vm_frame_search.py -- <fbx> <out folder> [x,y,z,yaw,pitch ...]
import bpy, sys, os, math, json, itertools
from mathutils import Vector, Matrix
import numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
fbx, out = a[0], a[1]
fixed = [tuple(float(v) for v in s.split(",")) for s in a[2:]]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
sc = bpy.context.scene
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
W = rig.matrix_world.copy()
pb = rig.pose.bones


def act(sfx):
    c = sorted([x for x in bpy.data.actions if x.name.endswith(sfx)], key=lambda x: len(x.name))
    return c[0] if c else None


def use(x):
    rig.animation_data_create()
    rig.animation_data.action = x
    try:
        rig.animation_data.action_slot = x.slots[0]
    except Exception:
        pass


def at(f):
    sc.frame_set(f)
    bpy.context.view_layer.update()


P = lambda n: W @ pb[n].head
fire, idle = act("FPS_Pistol_Fire"), act("FPS_Pistol_Idle")
use(fire)
pts = []
for f in range(int(fire.frame_range[0]), int(fire.frame_range[1]) + 1):
    at(f)
    pts.append((W @ pb["PBody"].matrix).inverted() @ P("Rif"))
far = max(pts, key=lambda q: (q - pts[0]).length)
bl = (pts[0] - far).normalized()
use(idle)
at(int(idle.frame_range[0]))
fwd = ((W @ pb["PBody"].matrix).to_3x3().normalized() @ bl).normalized()
if fwd.dot(Vector((0, -1, 0))) < 0:
    fwd = -fwd
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
arms = [o for o in meshes if any(m and m.name.lower().startswith("arms") for m in o.data.materials)]
guns = [o for o in meshes if o not in arms]
dg = bpy.context.evaluated_depsgraph_get()
gp = []
for o in guns:
    oe = o.evaluated_get(dg)
    me = oe.to_mesh()
    gp += [oe.matrix_world @ v.co for v in me.vertices]
    oe.to_mesh_clear()
O = P("Rif")
near = [p for p in gp if (p - O).length < 0.3]
lv = (Vector((0, 0, 1)) - fwd * fwd.z).normalized()
sd = fwd.cross(lv).normalized()
best, up = -1, lv
for k in range(-60, 61):
    t = math.radians(k)
    d = (lv * math.cos(t) + sd * math.sin(t)).normalized()
    v = [p.dot(d) for p in near]
    s = max(v) - min(v)
    if s > best:
        best, up = s, d
right = fwd.cross(up).normalized()
muzzle = max(near, key=lambda p: p.dot(fwd))
mz = O + fwd * (muzzle - O).dot(fwd)
trig_h = ((W @ pb['Trigger'].tail) - O).dot(up) if 'Trigger' in pb else -0.08
top_part = [p for p in near if (p - O).dot(up) > trig_h - 0.012]                         # the muzzle's point on the bore through the slide bone
Fw = Matrix((right, up, fwd)).transposed()
wrist = P("Hand_R")

# the gloves: the arms mesh cut to the vertices weighted mostly to the hands and fingers
arm = arms[0]
gl = arm.copy()
gl.data = arm.data.copy()
sc.collection.objects.link(gl)
vg = {g.index: g.name for g in arm.vertex_groups}
handish = lambda n: n.startswith("Hand_") or n.startswith("Bone_")
import bmesh
bm = bmesh.new()
bm.from_mesh(gl.data)
dl = bm.verts.layers.deform.active
kill = []
for v in bm.verts:
    w = v[dl] if dl else {}
    if not w:
        kill.append(v)
        continue
    g = max(w.items(), key=lambda kv: kv[1])[0]
    if not handish(vg.get(g, "")):
        kill.append(v)
bmesh.ops.delete(bm, geom=kill, context='VERTS')
# GUN12 trial: slimmer gloves, each vertex drawn towards its own bone's axis (SLIM=0.8: 20% thinner fingers and palm)
SLIM = float(os.environ.get("SLIM", "1.0"))
if SLIM < 0.999:
    bpy.context.view_layer.update()
    mw = gl.matrix_world
    for v in bm.verts:
        w = v[dl] if dl else {}
        if not w:
            continue
        g = max(w.items(), key=lambda kv: kv[1])[0]
        bn = vg.get(g, "")
        if bn not in pb:
            continue
        h, t = W @ pb[bn].head, W @ pb[bn].tail
        p = mw @ v.co
        ax = (t - h)
        L = ax.length
        if L < 1e-6:
            continue
        ax /= L
        s = max(0.0, min(L, (p - h).dot(ax)))
        q = h + ax * s
        v.co = mw.inverted() @ (q + (p - q) * SLIM)
bm.to_mesh(gl.data)
bm.free()
arm.hide_render = True


def flat(objs, rgb):
    m = bpy.data.materials.new("flat_" + str(rgb))
    m.diffuse_color = (*rgb, 1)
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(m)
        for poly in o.data.polygons:
            poly.material_index = 0


# keep the shaded look for the review renders: render masks with copies
shade_mats = {o.name: [m for m in o.data.materials] for o in guns + [gl]}
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
sc.collection.objects.link(cam)
sc.camera = cam
cam.data.sensor_fit = 'VERTICAL'
cam.data.angle = math.radians(50.0)
cam.data.clip_start = 0.01
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = 'FLAT'
sc.display.shading.color_type = 'MATERIAL'
sc.display.render_aa = 'OFF'
sc.world = bpy.data.worlds.new("w")
sc.world.color = (0, 0, 0)
RX, RY = 640, 360
sc.render.resolution_x, sc.render.resolution_y = RX, RY
sc.render.image_settings.file_format = 'PNG'


def place(x, y, z, yaw, pitch):
    b = Vector((math.sin(math.radians(yaw)) * math.cos(math.radians(pitch)), math.sin(math.radians(pitch)), -math.cos(math.radians(yaw)) * math.cos(math.radians(pitch))))
    u = (Vector((0, 1, 0)) - b * b.y).normalized()
    r = b.cross(u).normalized()
    Fc = Matrix((r, u, b)).transposed()
    Q = Fw @ Fc.transposed()
    C = wrist - Q @ Vector((x, y, -z))
    cam.matrix_world = Matrix.Translation(C) @ Q.to_4x4()
    bpy.context.view_layer.update()
    return Q, C


def render_mask(path):
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(RY, RX, 4)
    bpy.data.images.remove(img)
    return px


def project(p, Q, C):
    v = Q.transposed() @ (p - C)                               # camera space: x right, y up, z back
    if v.z >= -1e-4:
        return None
    t = math.tan(math.radians(25.0))
    return (0.5 + 0.5 * v.x / (-v.z * t * RX / RY), 0.5 + 0.5 * v.y / (-v.z * t))


def score(x, y, z, yaw, pitch, tag):
    Q, C = place(x, y, z, yaw, pitch)
    flat(guns, (1, 0, 0))
    flat([gl], (0, 1, 0))
    gl.hide_render = True
    g = render_mask(os.path.join(out, "_g.png"))
    gl.hide_render = False
    bth = render_mask(os.path.join(out, "_b.png"))
    gun = g[:, :, 0] > 0.5
    hid = gun & (bth[:, :, 1] > 0.5)
    gloves = bth[:, :, 1] > 0.5
    gp_ = gun.sum()
    hid_share = hid.sum() / max(1, gp_)
    glove_share = gloves.sum() / gun.size
    # the whole gun on screen: every gun vertex near the slide projects inside
    # (the slide or barrel, the frame and the front of the trigger guard: everything above the trigger's foot)
    inside = all((lambda q: q is not None and 0 <= q[0] <= 1 and 0 <= q[1] <= 1)(project(p, Q, C)) for p in top_part[::10])
    ys, xs = np.nonzero(gun)
    cx, cy = (xs.mean() / RX, ys.mean() / RY) if len(xs) else (0, 0)    # image rows run bottom-up: cy is the height from the bottom
    # the bore's line on screen: from the slide bone to the muzzle; its distance from the middle at 1920 x 1080
    a0, a1 = project(O, Q, C), project(mz, Q, C)
    miss = 9999.0
    if a0 and a1:
        d = Vector(((a1[0] - a0[0]) * 1920, (a1[1] - a0[1]) * 1080, 0))
        m = Vector(((0.5 - a0[0]) * 1920, (0.5 - a0[1]) * 1080, 0))
        if d.length > 1e-6:
            dn = d.normalized()
            miss = abs(m.x * dn.y - m.y * dn.x)
    return dict(x=x, y=y, z=z, yaw=yaw, pitch=pitch, hid=round(float(hid_share), 3), gloves=round(float(glove_share), 3),
                gun=round(float(gp_ / gun.size), 4), inside=inside, cx=round(float(cx), 3), cy=round(float(cy), 3), miss=round(miss, 1), tag=tag)


def shaded(x, y, z, yaw, pitch, name):
    place(x, y, z, yaw, pitch)
    for o in guns + [gl]:
        o.data.materials.clear()
        for m in shade_mats[o.name]:
            o.data.materials.append(m)
    arm.hide_render = True
    gl.hide_render = False
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.show_cavity = True
    sc.display.render_aa = '8'
    sc.world.color = (0.55, 0.57, 0.6)
    sc.render.resolution_x, sc.render.resolution_y = 1920, 1080
    sc.render.filepath = os.path.join(out, name + ".png")
    bpy.ops.render.render(write_still=True)
    sc.render.resolution_x, sc.render.resolution_y = RX, RY
    sc.display.shading.light = 'FLAT'
    sc.display.shading.show_cavity = False
    sc.display.render_aa = 'OFF'
    sc.world.color = (0, 0, 0)
    arm.hide_render = True
    gl.hide_render = False


res = []
# the grid's axes (x; y; z; yaw; pitch), or GRID="0.13,0.15;-0.23,-0.25;0.34;-11,-14;18,22" from the environment
axes = [tuple(float(v) for v in s.split(",")) for s in os.environ["GRID"].split(";")] if os.environ.get("GRID") else \
       [(0.13, 0.15, 0.17), (-0.19, -0.21, -0.23), (0.31, 0.34, 0.37), (-8, -11, -14), (10, 14, 18)]
grid = fixed or list(itertools.product(*axes))
for i, (x, y, z, yaw, pitch) in enumerate(grid):
    res.append(score(x, y, z, yaw, pitch, f"p{i}"))
ok = [r for r in res if r["inside"] and r["cx"] > 0.5 and r["cy"] < 0.5]
ok.sort(key=lambda r: (r["hid"] > 0.35, r["gloves"] > 0.18, r["hid"] + r["miss"] / 2000.0))
json.dump(res, open(os.path.join(out, "search.json"), "w"), indent=0)
print("BASELINE-LIKE", [r for r in res if abs(r["x"] - 0.10) < 1e-3 and abs(r["y"] + 0.13) < 1e-3 and abs(r["z"] - 0.30) < 1e-3][:3])
for r in ok[:15]:
    print("BEST", r)
for i, r in enumerate(ok[:4]):
    shaded(r["x"], r["y"], r["z"], r["yaw"], r["pitch"], f"best{i}_x{r['x']}_y{r['y']}_z{r['z']}_yaw{r['yaw']}_p{r['pitch']}")
if fixed:
    for r in res:
        print("FIXED", r)
        shaded(r["x"], r["y"], r["z"], r["yaw"], r["pitch"], f"fixed_x{r['x']}_y{r['y']}_z{r['z']}_yaw{r['yaw']}_p{r['pitch']}")
