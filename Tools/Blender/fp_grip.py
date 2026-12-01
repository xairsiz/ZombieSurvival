# A real two-hand handgun grip for the pistol rig's hands (rework 3, WPN010; ninth playtest: "the pistol's iron sight is
# still crooked and the hold looks bad; the hand covers too much of the gun, make it a realistic grip"; "the fingers
# look missing, they sit too far in").
#
# The package's hold (fp_hold.py re-posed the right hand on the grip's rake) cups the support hand under the firing
# hand: from behind, the backs of two fists and two cuffs made one featureless lump under a small slide, and the support
# hand's fingers ran inside the firing hand's. The grip wanted (thumbs-forward, as taught and as shipped first-person
# games show it):
#   - the firing hand high on the backstrap, the trigger finger on the trigger (its tip on the blade), the thumb forward
#     along the left of the frame over the support thumb;
#   - the support hand's palm on the left grip panel in the gap the firing fingertips leave, its fingers wrapped over
#     the firing fingers at the front strap, under the trigger guard, its thumb forward along the frame under the slide;
#   - the slide, its sights and ejection port clear of both hands; the fingers on the surfaces, never inside them.
# Each clip keeps its own motion: the support hand's new place is fixed to the gun (PBody) and blended in wherever the
# clip's support hand is on its idle grip (the reloads take it to the magazine and the slide: there it fades out), and
# the finger curls go with it. The arms are re-reached at run time from the body's shoulders (RiggedViewModel.SolveBody).
#
# Usage: blender -b --factory-startup -P Tools/Blender/fp_grip.py -- <config.json>
# config: {"in": ..., "out": ... (omit: measure and render only), "renders": "Logs/grip/<gun>",
#          "body": "PBody", "idle": "FPS_Pistol_Idle", "clips": [...],
#          "support": {"palm": [x, y, z] (the support palm's facing), "knuckles": [x, y, z] (index to little),
#                      "mcp": [x, y, z] (the middle knuckle's place, metres from the slide bone), "thumbTip": [x, y, z]}
#                     all in the gun's own frame (x right, y up, z forward along the bore),
#          "rightWrap": ["middle", "ring", "little"] (firing fingers re-curled until they touch),
#          "fingerRadius": 0.0085, "probe": true (print the geometry and render only)}
import bpy, sys, json, math, os
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
cfg = json.load(open(sys.argv[sys.argv.index("--") + 1]))


def path(p):
    return p if not p or os.path.isabs(p) else os.path.join(ROOT, p)


bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=path(cfg["in"]))
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
rig.data.pose_position = 'POSE'
W = rig.matrix_world.copy()
Wi = W.inverted()
pb = rig.pose.bones
for p in pb:
    p.rotation_mode = 'QUATERNION'
# Take names: every Blender round trip put one more "Armature|" before them, and past Blender's name length the
# importer shortens a name with a hash ("FPS_Pistol_7ad82e6"): the first export of this script then lost the pistol
# reloads in Unity ("no take ending in FPS_Pistol_Reload_easy"). Each action goes back to "<prefix>|<clip>", the
# hashed ones named by their frame count ("byFrames": {"80": "FPS_Pistol_Reload_easy", ...}).
BYFRAMES = cfg.get("byFrames", {})
for a in bpy.data.actions:
    parts = a.name.split("|")
    base = parts[-1]
    nfr = str(int(round(a.frame_range[1] - a.frame_range[0] + 1)))
    if nfr in BYFRAMES and base not in cfg.get("clips", []):
        base = BYFRAMES[nfr]
    a.name = f"{parts[0]}|{base}" if len(parts) > 1 else base
print("ACTIONS", [a.name for a in bpy.data.actions])
BODY = cfg.get("body", "PBody")
SLIDE = cfg.get("slide", "Rif")
B_c = Matrix((Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))).transposed()     # camera: right, forward, up


def act(sfx):
    c = sorted([a for a in bpy.data.actions if a.name.endswith(sfx) and not a.name.startswith("Camera")], key=lambda a: len(a.name))
    return c[0] if c else None


def use(a):
    rig.animation_data_create()
    rig.animation_data.action = a
    try:
        rig.animation_data.action_slot = a.slots[0]
    except Exception:
        pass


def at(f):
    sc.frame_set(f)
    bpy.context.view_layer.update()


def P(n):
    return W @ pb[n].head


def T(n):
    return W @ pb[n].tail


def M(n):
    return W @ pb[n].matrix


def r3(v):
    return "(" + ", ".join(f"{x:+.3f}" for x in v) + ")"


idle = act(cfg.get("idle", "FPS_Pistol_Idle"))
use(idle)
at(int(idle.frame_range[0]))

# ------------------------------------------------------------------ the gun's frame from its own geometry
# the gun's meshes: every mesh but the arms (the arms' material is "arms")
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
arms = [o for o in meshes if any(m and (m.name.lower().startswith("arms") or m.name == "Mat") for m in o.data.materials)]
guns = [o for o in meshes if o not in arms]
print("MESHES arms", [o.name for o in arms], "gun", [o.name for o in guns])


def evaluated_points(objs):
    dg = bpy.context.evaluated_depsgraph_get()
    pts, tris = [], []
    for o in objs:
        oe = o.evaluated_get(dg)
        me = oe.to_mesh()
        base = len(pts)
        mw = oe.matrix_world
        pts.extend([mw @ v.co for v in me.vertices])
        me.calc_loop_triangles()
        tris.extend([(base + t.vertices[0], base + t.vertices[1], base + t.vertices[2]) for t in me.loop_triangles])
        oe.to_mesh_clear()
    return pts, tris


# the bore: the slide bone's travel in the fire clip (as fp_hold and the Unity importer measure it), in PBody's frame
fire = act(cfg.get("fire", "FPS_Pistol_Fire"))
use(fire)
pts = []
for f in range(int(fire.frame_range[0]), int(fire.frame_range[1]) + 1):
    at(f)
    pts.append(M(BODY).inverted() @ P(SLIDE))
far = max(pts, key=lambda q: (q - pts[0]).length)
bore_local = (pts[0] - far).normalized()                  # the slide moves back: forward is the other way
use(idle)
at(int(idle.frame_range[0]))
Rb = M(BODY).to_3x3().normalized()
fwd = (Rb @ bore_local).normalized()
if fwd.dot(Vector((0, -1, 0))) < 0:
    fwd = -fwd
# up: the gun's own height direction (its points' widest spread perpendicular to the bore, near the slide bone: the
# parked reload magazine sits by the camera), towards the camera's up. The package holds the gun canted; the importer
# stands it upright in Unity, so the grip is designed in the gun's own frame.
gp, gt = evaluated_points(guns)
O0 = P(SLIDE)
near = [p for p in gp if (p - O0).length < 0.16]
lv = Vector((0, 0, 1)) - fwd * fwd.z
lv.normalize()
sd = fwd.cross(lv).normalized()
best, up0 = -1.0, lv
for k in range(-60, 61):
    t = math.radians(k)
    d = (lv * math.cos(t) + sd * math.sin(t)).normalized()
    vals = [p.dot(d) for p in near]
    sp = max(vals) - min(vals)
    if sp > best:
        best, up0 = sp, d
right = fwd.cross(up0).normalized()
print(f"CANT the gun's own up is {math.degrees(up0.angle(lv)):.1f} deg off the level up in the package's hold")
# the gun's frame: x right, y up, z forward (Unity-like), origin at the slide bone
G = Matrix((right, up0, fwd)).transposed()
O = P(SLIDE)


def to_gun(p):
    return G.transposed() @ (p - O)


ext = [to_gun(p) for p in near]
lo = Vector((min(e.x for e in ext), min(e.y for e in ext), min(e.z for e in ext)))
hi = Vector((max(e.x for e in ext), max(e.y for e in ext), max(e.z for e in ext)))
print(f"GUN frame at the slide bone: fwd {r3(fwd)} up {r3(up0)}; extent x {lo.x:+.3f}..{hi.x:+.3f} y {lo.y:+.3f}..{hi.y:+.3f} z {lo.z:+.3f}..{hi.z:+.3f}")
# the gun's outline by height: per 1 cm slice, its x and z ranges (the grip, the trigger guard, the slide)
for yy in [hi.y - 0.01 * i for i in range(0, int((hi.y - lo.y) / 0.01) + 1)]:
    sl = [e for e in ext if yy - 0.01 < e.y <= yy]
    if sl:
        print(f"  SLICE y {yy:+.3f}: x {min(e.x for e in sl):+.3f}..{max(e.x for e in sl):+.3f}  z {min(e.z for e in sl):+.3f}..{max(e.z for e in sl):+.3f}  ({len(sl)} pts)")
GRIP_X = (lo.x + hi.x) * 0.5
for s in ("R", "L"):
    print(f"HAND {s}: wrist {r3(to_gun(P('Hand_' + s)))}; knuckles index {r3(to_gun(P('Bone_' + s + '.005')))} middle {r3(to_gun(P('Bone_' + s + '.009')))} "
          f"little {r3(to_gun(P('Bone_' + s + '.017')))}; tips index {r3(to_gun(T('Bone_' + s + '.007')))} middle {r3(to_gun(T('Bone_' + s + '.011')))} "
          f"little {r3(to_gun(T('Bone_' + s + '.019')))}; thumb base {r3(to_gun(P('Bone_' + s + '.020')))} tip {r3(to_gun(T('Bone_' + s + '.022')))}")
if "Trigger" in pb:
    print(f"TRIGGER {r3(to_gun(P('Trigger')))} .. {r3(to_gun(T('Trigger')))}")


def hand_axes(s):
    """The hand's frame in the world: fingers (wrist to the middle knuckle), knuckle line (index to little), palm side."""
    wr, mi, ix, li = P(f"Hand_{s}"), P(f"Bone_{s}.009"), P(f"Bone_{s}.005"), P(f"Bone_{s}.017")
    f = (mi - wr).normalized()
    k = (li - ix)
    k = (k - f * k.dot(f)).normalized()
    n = f.cross(k).normalized()
    # the palm side: where the curled middle finger's tip goes
    tip = T(f"Bone_{s}.011") - mi
    if n.dot(tip) < 0:
        n = -n
    return f, k, n


for s in ("R", "L"):
    f, k, n = hand_axes(s)
    print(f"AXES {s}: fingers {r3(G.transposed() @ f)} knuckles {r3(G.transposed() @ k)} palm {r3(G.transposed() @ n)}")

# the gun's surface for the fingers (inside tests by ray parity, nearest distances)
bvh = BVHTree.FromPolygons([tuple(p) for p in gp], gt)


RAYS = [Vector(v).normalized() for v in ((1, 0.01, 0.02), (-1, 0.02, 0.01), (0.01, 1, 0.02), (0.02, -1, 0.01), (0.01, 0.02, 1), (0.02, 0.01, -1))]


def inside_depth(p):
    """How far a point lies inside the gun (metres; 0 outside). The gun's meshes are not closed, so one ray's parity read
    points in the open air ahead of the trigger guard as inside, and the nearest face's side misses deep points: a
    point is inside when it is behind its nearest face and at least four of six rays cross the gun an odd number of times."""
    loc, nrm, idx, dist = bvh.find_nearest(p)
    if loc is None or (p - loc).dot(nrm) >= 0.0:
        return 0.0
    odd = 0
    for d in RAYS:
        hits, o = 0, p.copy()
        while hits < 30:
            h = bvh.ray_cast(o, d, 1.0)
            if h[0] is None:
                break
            hits += 1
            o = h[0] + d * 1e-5
        odd += hits % 2
    return dist if odd >= 4 else 0.0


FINGERS = {"thumb": (20, 21, 22), "index": (5, 6, 7), "middle": (9, 10, 11), "ring": (13, 14, 15), "little": (17, 18, 19)}


def finger_report(tag):
    out = []
    for s in ("R", "L"):
        for nm, bones in FINGERS.items():
            worst = 0.0
            for b in bones:
                n = f"Bone_{s}.{b:03d}"
                for q in (P(n), (P(n) + T(n)) * 0.5, T(n)):
                    worst = max(worst, inside_depth(q))
            if worst > 0.001:
                out.append(f"{s} {nm} {worst * 1000:.0f} mm")
    print(f"INSIDE {tag}: " + (", ".join(out) if out else "no finger inside the gun"))


finger_report("before")

# ------------------------------------------------------------------ renders
renders = path(cfg.get("renders"))
cam = None
if renders:
    os.makedirs(renders, exist_ok=True)
    cam = bpy.data.objects.new("grip_cam", bpy.data.cameras.new("grip_cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.sensor_fit = 'VERTICAL'
    cam.data.clip_start = 0.01
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'MATERIAL'
    sc.display.shading.show_cavity = True
    sc.display.shading.background_type = 'VIEWPORT'
    sc.display.shading.background_color = (0.62, 0.65, 0.7)
    sc.render.resolution_x, sc.render.resolution_y = 960, 540
    for o in arms:
        for m in o.data.materials:
            if m:
                m.diffuse_color = (0.30, 0.27, 0.22, 1)
    for o in guns:
        for m in o.data.materials:
            if m:
                m.diffuse_color = (0.55, 0.56, 0.58, 1)


def shoot(name):
    if not renders:
        return
    C = P("Head_Cam")
    gun_c = P(SLIDE)

    def place(loc, look_at, up=Vector((0, 0, 1)), persp=True, angle=50.0, ortho=0.25):
        f = (look_at - loc).normalized()
        r = f.cross(up).normalized()
        u = r.cross(f)
        cam.matrix_world = Matrix.Translation(loc) @ Matrix((r, u, -f)).transposed().to_4x4()
        cam.data.type = 'PERSP' if persp else 'ORTHO'
        cam.data.angle = math.radians(angle)
        cam.data.ortho_scale = ortho
        bpy.context.view_layer.update()

    views = {
        "view": (C, C + Vector((0, -1, 0)), True, 50.0),                       # the game's hip view (50 degree viewmodel lens)
        "behind": (gun_c - fwd * 0.30 + up0 * 0.02, gun_c, True, 40.0),         # aimed: from behind the slide, on the sight line
        "left": (gun_c - right * 0.35 - up0 * 0.03 + fwd * 0.0, gun_c - up0 * 0.04, False, 0.0),
        "right": (gun_c + right * 0.35 - up0 * 0.03, gun_c - up0 * 0.04, False, 0.0),
        "below": (gun_c - up0 * 0.35 + fwd * 0.05 - right * 0.08, gun_c - up0 * 0.05, False, 0.0),
    }
    for k, (loc, look, persp, ang) in views.items():
        place(loc, look, up0 if k != "view" else Vector((0, 0, 1)), persp, ang, 0.22)
        sc.render.filepath = os.path.join(renders, f"{name}_{k}.png")
        bpy.ops.render.render(write_still=True)


shoot("before")
if cfg.get("probe"):
    sys.exit(0)

# ------------------------------------------------------------------ the new grip
# The support hand is placed by its own frame in the gun's: its palm towards the grip's left panel ("palm"), its knuckle
# line down the front strap with the grip's rake ("knuckles"), its middle knuckle at "mcp" (gun frame, metres from the
# slide bone). Its thumb is aimed forward along the frame ("thumbTip"). Every finger is then straightened and curled
# until it touches the gun or the firing hand (a finger's axis kept a finger's radius off every surface): the fingers
# wrap and never sink in.
sup = cfg.get("support")


def slice_at(yy, half=0.005):
    sl = [e for e in ext if yy - half < e.y <= yy + half]
    return sl


if sup and sup.get("mcp") == "auto":
    # placed from the gun's own outline, so every handgun in these hands gets the same grip: the support knuckles just
    # under the trigger guard and ahead of the front strap, outside the firing fingers; its thumb along the frame under
    # the slide
    trig_bottom = to_gun(T("Trigger")).y if "Trigger" in pb else -0.075
    y_mcp = trig_bottom - 0.035
    sl = slice_at(y_mcp)
    front = max(e.z for e in sl)
    leftf = min(e.x for e in sl)
    top_z = max(e.z for e in slice_at(hi.y - 0.01))
    slide_bottom = next((hi.y - 0.002 * i for i in range(1, 80) if slice_at(hi.y - 0.002 * i, 0.001) and max(e.z for e in slice_at(hi.y - 0.002 * i, 0.001)) < top_z - 0.03), hi.y - 0.04)
    sl2 = slice_at(slide_bottom - 0.015)
    frame_left = min(e.x for e in sl2) if sl2 else leftf
    sup["mcp"] = [leftf - 0.035 + sup.get("mcpShift", [0, 0, 0])[0], y_mcp + sup.get("mcpShift", [0, 0, 0])[1], front + 0.010 + sup.get("mcpShift", [0, 0, 0])[2]]
    # the support thumb under the firing thumb, along the frame, pointing at the target (the slide-bottom guess above
    # misreads the Desert Eagle's and the revolver's outlines; the firing thumb is the same in all three)
    rt = to_gun(T("Bone_R.022"))
    ts = sup.get("thumbShift", [0, 0, 0])
    sup["thumbTip"] = [rt.x - 0.004 + ts[0], rt.y - 0.018 + ts[1], rt.z + 0.035 + ts[2]]
    print(f"AUTO trigger bottom {trig_bottom:+.3f}, slide bottom {slide_bottom:+.3f}, front strap {front:+.3f} and left face {leftf:+.3f} at the knuckles' height: "
          f"support middle knuckle {r3(Vector(sup['mcp']))}, thumb tip {r3(Vector(sup['thumbTip']))}")


def gv(v):
    return (G @ Vector(v)).normalized()


def gp_(v):
    return O + G @ Vector(v)


use(idle)
at(int(idle.frame_range[0]))
# (rework 3b) the firing hand moved on the gun, in the gun's frame (side, up, forward; metres), in the idle before the
# fingers are fitted and in every kept clip: with the hands at real size the revolver's little finger hung 1.7 cm under
# its short grip
FIRING_SHIFT = cfg.get("firingShift")
S_LOCAL = M(BODY).inverted().to_3x3() @ (G @ Vector(FIRING_SHIFT)) if FIRING_SHIFT else None


def shift_firing():
    nowR = M("IK_Hand_Cntrl_R")
    loc = nowR.translation + M(BODY).to_3x3() @ S_LOCAL
    pb["IK_Hand_Cntrl_R"].matrix = Wi @ (Matrix.Translation(loc) @ nowR.to_3x3().to_4x4())
    bpy.context.view_layer.update()


if FIRING_SHIFT:
    shift_firing()
    print(f"FIRING hand moved {FIRING_SHIFT} on the gun (side, up, forward)")
Mg0 = M(BODY)
L0 = Mg0.inverted() @ M("IK_Hand_Cntrl_L")                   # the support controller in PBody's frame at the idle
f, k, n = hand_axes("L")
keep_support = not sup
if keep_support:
    # no new support grip (the rifles): the support hand stays; only fingers that sink into the gun are opened
    sup = {"palm": list(G.transposed() @ n), "knuckles": list(G.transposed() @ k), "mcp": list(to_gun(P("Bone_L.009")))}
nt = gv(sup["palm"])
kt = Vector(G @ Vector(sup["knuckles"]))
kt = (kt - nt * kt.dot(nt)).normalized()
ft = nt.cross(kt).normalized()                               # (the palm side is knuckles x fingers: hand_axes flips it)
A = Matrix((f, k, n)).transposed()
B = Matrix((ft, kt, nt)).transposed()
Rm = (B @ A.transposed()).to_4x4()
mcp = P("Bone_L.009")
Mnew_w = Matrix.Translation(gp_(sup["mcp"])) @ Rm @ Matrix.Translation(-mcp) @ M("IK_Hand_Cntrl_L")
L1 = Mg0.inverted() @ Mnew_w                                  # the new place in PBody's frame
pb["IK_Hand_Cntrl_L"].matrix = Wi @ Mnew_w
bpy.context.view_layer.update()
f2, k2, n2 = hand_axes("L")
print(f"SUPPORT placed: fingers {r3(G.transposed() @ f2)} (want {r3(G.transposed() @ ft)}), knuckles {r3(G.transposed() @ k2)}, palm {r3(G.transposed() @ n2)}; middle knuckle {r3(to_gun(P('Bone_L.009')))}")

# the firing hand's surface (the arms mesh's faces weighted to the right hand) for the support fingers to rest on
arm_obj = arms[0]
vg = {g.index: g.name for g in arm_obj.vertex_groups}
right_bones = {"Hand_R"} | {f"Bone_R.{i:03d}" for i in range(4, 23)}
left_bones = {"Hand_L"} | {f"Bone_L.{i:03d}" for i in range(4, 23)}


def hand_bvh(bones):
    dg = bpy.context.evaluated_depsgraph_get()
    oe = arm_obj.evaluated_get(dg)
    me = oe.to_mesh()
    mw = oe.matrix_world
    src = arm_obj.data
    sel = set()
    for v in src.vertices:
        if v.groups:
            g = max(v.groups, key=lambda x: x.weight)
            if vg.get(g.group) in bones:
                sel.add(v.index)
    pts = [mw @ v.co for v in me.vertices]
    me.calc_loop_triangles()
    tris = [tuple(t.vertices) for t in me.loop_triangles if all(i in sel for i in t.vertices)]
    oe.to_mesh_clear()
    return BVHTree.FromPolygons([tuple(p) for p in pts], tris) if tris else None


R_BVH = hand_bvh(right_bones)
RAD = cfg.get("fingerRadius", 0.0085)


def contact(p, other=None):
    """What a finger's axis point touches: "" (nothing), "inside the gun", "the gun", "the other hand"."""
    if inside_depth(p) > 0.0005:
        return f"inside the gun at {r3(to_gun(p))}"
    q = bvh.find_nearest(p)
    if q[0] is not None and (q[0] - p).length < RAD:
        return f"the gun at {r3(to_gun(p))}"
    if other is not None:
        q = other.find_nearest(p)
        if q[0] is not None and (q[0] - p).length < RAD:
            return f"the other hand at {r3(to_gun(p))}"
    return ""


def finger_points(s, bones, skip_first=True):
    pts = []
    for i, b in enumerate(bones):
        if skip_first and i == 0:
            continue
        nm = f"Bone_{s}.{b:03d}"
        pts += [(P(nm) + T(nm)) * 0.5, T(nm)]
    return pts


def curl_axis(s, bones):
    """The local axis and sign that curl this finger towards the palm: the knuckle line (lessons: bend fingers about
    anatomical axes), in each bone's own frame; the sign tested on its first bone."""
    fa, ka, na = hand_axes(s)
    b0 = f"Bone_{s}.{bones[0]:03d}"
    q0 = pb[b0].rotation_quaternion.copy()
    tip0 = T(f"Bone_{s}.{bones[-1]:03d}").copy()
    best = None
    ax_l = ((W @ pb[b0].matrix).to_3x3().normalized().inverted() @ ka).normalized()
    for ax in (ax_l,):
        for sg in (1, -1):
            pb[b0].rotation_quaternion = q0 @ Quaternion(ax, math.radians(20 * sg))
            bpy.context.view_layer.update()
            gain = (T(f"Bone_{s}.{bones[-1]:03d}") - tip0).dot(na)
            if best is None or gain > best[0]:
                best = (gain, ax, sg)
            pb[b0].rotation_quaternion = q0
            bpy.context.view_layer.update()
    return best[1], best[2]


FINAL = {}                                                     # bone -> local rotation at the idle (the grip's pose)


def bone_axes(s, names):
    """The knuckle line in each finger bone's own frame (a turn about it keeps it, so the children's stay valid)."""
    fa, ka, na = hand_axes(s)
    return [((W @ pb[x].matrix).to_3x3().normalized().inverted() @ ka).normalized() for x in names]


def wrap(s, nm, other, start_open=True, max_deg=80, ratios=(1.0, 0.9, 0.7)):
    bones = FINGERS[nm]
    names = [f"Bone_{s}.{b:03d}" for b in bones]
    if start_open:
        for x in names:
            pb[x].rotation_quaternion = Quaternion()
        bpy.context.view_layer.update()
    rest = [pb[x].rotation_quaternion.copy() for x in names]
    axes = bone_axes(s, names)
    ax, sg = curl_axis(s, bones)
    last, why = 0, "reached its limit"
    for deg in range(0, max_deg + 1, 3):
        for x, r0, ra, a_ in zip(names, rest, ratios, axes):
            pb[x].rotation_quaternion = r0 @ Quaternion(a_, math.radians(sg * deg * ra))
        bpy.context.view_layer.update()
        hit = next((c for c in (contact(p, other) for p in finger_points(s, bones)) if c), "")
        if hit:
            why = "touched " + hit
            break
        last = deg
    for x, r0, ra, a_ in zip(names, rest, ratios, axes):
        pb[x].rotation_quaternion = r0 @ Quaternion(a_, math.radians(sg * last * ra))
        FINAL[x] = pb[x].rotation_quaternion.copy()
    bpy.context.view_layer.update()
    print(f"WRAP {s} {nm}: curled {last} deg about the knuckle line (sign {sg}), {why}")


def aim_bone(name, target_world):
    pbn = pb[name]
    Mx = W @ pbn.matrix
    head = Mx.translation
    y = (Mx.to_3x3().normalized() @ Vector((0, 1, 0)))
    want = (target_world - head).normalized()
    q = y.rotation_difference(want)
    R3 = q.to_matrix() @ Mx.to_3x3().normalized()
    pbn.matrix = Wi @ (Matrix.Translation(head) @ R3.to_4x4() @ Matrix.Diagonal(Mx.to_scale()).to_4x4())
    bpy.context.view_layer.update()


# the support thumb forward along the frame (each joint aimed at the target, so it lies straight and flat)
if sup.get("thumbTip"):
    tt = gp_(sup["thumbTip"])
    for b in ("Bone_L.020", "Bone_L.021", "Bone_L.022"):
        aim_bone(b, tt)
        FINAL[b] = pb[b].rotation_quaternion.copy()
    print(f"THUMB L tip {r3(to_gun(T('Bone_L.022')))} (want {r3(Vector(sup['thumbTip']))}); inside {inside_depth(T('Bone_L.022')) * 1000:.0f} mm")
for nm in (() if keep_support else ("index", "middle", "ring", "little")):
    # (the support index wraps the front strap under the trigger guard, where the firing index's oversized glove tip
    # pokes out of the guard: it rests on the gun only)
    wrap("L", nm, None if nm == "index" else R_BVH)


def unsink(s, nm, max_deg=30):
    """A finger that sinks into the gun opens from its own pose, a step at a time, until it no longer does."""
    bones = FINGERS[nm]
    ax, sg = curl_axis(s, bones)
    names = [f"Bone_{s}.{b:03d}" for b in bones]
    base = [pb[x].rotation_quaternion.copy() for x in names]
    axes = bone_axes(s, names)
    opened = 0
    for deg in range(0, max_deg + 1, 2):
        for x, r0, ra, a_ in zip(names, base, (1.0, 0.9, 0.7), axes):
            pb[x].rotation_quaternion = r0 @ Quaternion(a_, math.radians(-sg * deg * ra))
        bpy.context.view_layer.update()
        opened = deg
        if not any(inside_depth(p) > 0.001 for p in finger_points(s, bones, skip_first=False)):
            break
    for x in names:
        FINAL[x] = pb[x].rotation_quaternion.copy()
    print(f"UNSINK {s} {nm}: opened {opened} deg")


# the firing hand's fingers (not the trigger finger, not the thumb): opened from their own pose until none sinks in
# (the ring finger sat 5 mm inside the grip)
for nm in cfg.get("rightWrap", []) + cfg.get("unsinkR", []):
    unsink("R", nm, cfg.get("unsinkMax", 30))       # (rework 3b: 45 on the revolver's wide grip, the hands at real size)
# (rework 3b) fingers made thinner by fp_slim.py are curled again from straight until they rest on the gun
for nm in cfg.get("rightCurl", []):
    wrap("R", nm, None)
# (or from their own pose, a little further, until they touch: the package's firing grip kept, the gap closed)
for nm in cfg.get("rightTighten", []):
    wrap("R", nm, None, start_open=False, max_deg=30)
for nm in cfg.get("leftCurl", []):
    wrap("L", nm, None)
for nm in cfg.get("unsinkL", []):
    unsink("L", nm)
finger_report("idle, new grip")

# ------------------------------------------------------------------ every kept clip
# The support controller goes to its new place on the gun wherever the clip's support hand is on its idle grip (full
# within 1.5 cm, none past 5 cm: the reloads take it to the magazine and the slide), and the fingers take the grip's
# pose with the same weight.
keep = [act(c) for c in cfg.get("clips", [])]
keep = [a for a in keep if a]
weights = {}
for a in keep:
    use(a)
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    ws = []
    for fr in range(f0, f1 + 1):
        at(fr)
        if FIRING_SHIFT:
            shift_firing()
            pb["IK_Hand_Cntrl_R"].keyframe_insert("location", frame=fr)
            pb["IK_Hand_Cntrl_R"].keyframe_insert("rotation_quaternion", frame=fr)
        Mg = M(BODY)
        cur = Mg.inverted() @ M("IK_Hand_Cntrl_L")
        d = (cur.translation - L0.translation).length * Mg.to_scale().x
        wgt = 1.0 - max(0.0, min(1.0, (d - 0.015) / 0.035))
        wgt = wgt * wgt * (3 - 2 * wgt)
        ws.append(wgt)
        now = M("IK_Hand_Cntrl_L")
        if wgt > 0.0:
            tgt = Mg @ L1
            loc = now.translation.lerp(tgt.translation, wgt)
            rot = now.to_3x3().normalized().to_quaternion().slerp(tgt.to_3x3().normalized().to_quaternion(), wgt)
            pb["IK_Hand_Cntrl_L"].matrix = Wi @ (Matrix.Translation(loc) @ rot.to_matrix().to_4x4() @ Matrix.Diagonal(now.to_scale()).to_4x4())
            bpy.context.view_layer.update()
            if fr == f0 and a == keep[0]:
                print(f"PASS first frame: support middle knuckle {r3(to_gun(P('Bone_L.009')))}, controller moved {(M('IK_Hand_Cntrl_L').translation - tgt.translation).length * 100:.2f} cm off its target")
        pb["IK_Hand_Cntrl_L"].keyframe_insert("location", frame=fr)
        pb["IK_Hand_Cntrl_L"].keyframe_insert("rotation_quaternion", frame=fr)
        for x, qf in FINAL.items():
            # the firing hand's fingers hold the grip in every frame; the support's only while it holds it
            w2 = 1.0 if x.startswith("Bone_R") else wgt
            q0 = pb[x].rotation_quaternion.copy()
            pb[x].rotation_quaternion = q0.slerp(qf, w2) if w2 < 1.0 else qf.copy()
            pb[x].keyframe_insert("rotation_quaternion", frame=fr)
        bpy.context.view_layer.update()
    weights[a.name] = ws
    full = sum(1 for w in ws if w > 0.99)
    print(f"CLIP {a.name}: {f1 - f0 + 1} frames, the support hand on the grip in {full}, partly in {sum(1 for w in ws if 0.0 < w <= 0.99)}")
use(idle)
at(int(idle.frame_range[0]))
for s in ("R", "L"):
    print(f"AFTER HAND {s}: wrist {r3(to_gun(P('Hand_' + s)))}; tips index {r3(to_gun(T('Bone_' + s + '.007')))} middle {r3(to_gun(T('Bone_' + s + '.011')))} "
          f"little {r3(to_gun(T('Bone_' + s + '.019')))}; thumb tip {r3(to_gun(T('Bone_' + s + '.022')))}")
finger_report("after")
shoot("after")

if cfg.get("out"):
    if cam:
        bpy.data.objects.remove(cam, do_unlink=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.data.objects:
        o.select_set(o.type in ('ARMATURE', 'MESH'))
    use(idle)
    bpy.ops.export_scene.fbx(filepath=path(cfg["out"]), use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                             path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
    print("EXPORTED", path(cfg["out"]))
