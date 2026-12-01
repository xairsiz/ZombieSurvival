# How the first-person arms hold a gun, measured, and re-posed when the wrist is wrong (WPN003; seventh playtest:
# "the right hand looks odd: it holds the hand too upright").
#
# Measured on the packages' idles (2026-11-30): the pistol hand (also the revolver's and the Desert Eagle's) and the
# SMG hand stand square to the bore (the knuckle line from the index finger to the little finger at 90 degrees, while
# real grips are raked 108-122), the pistol is held 22 cm from the eye with the elbow tucked behind the shoulder, so
# the forearm runs in across the body and the wrist is cocked 43 degrees; the pump's firing wrist is bent 70 degrees
# with the forearm stacked steeply under the stock. From the game camera the fist stands upright under the gun.
# The rule (research direction note, finding 17): the back of the hand follows the grip's rake (108-122 degrees to the
# bore), the wrist bends 10 degrees or less, the forearm enters from the lower right.
#
# For every clip this script can:
#   - move the gun and both hand controllers together by one rigid offset and turn in camera space ("move", "turn";
#     "pivot": "gun" turns about the slide, a roll about the bore), so the clip's own motion is kept;
#   - turn the right hand on the grip about the gun's side axis until its knuckle line reads "rake" degrees;
#   - move a shoulder joint by turning its collar bone ("shoulders", off screen: the rig's arms are short);
#   - rebuild each arm so its wrist is as straight as the hand's place allows: the elbow goes on the point of its reach
#     circle where the forearm lines up best with the hand's neutral direction (the forearm's direction in the bind
#     pose, carried by the hand), elbows kept down, optionally at a preferred forearm slope ("forearm"); the forearm's
#     roll is shared along its twist bones.
# It reports the wrist bend, the knuckle rake, the forearm against the bore and where the hand sits on screen before
# and after, renders both from the game camera (68 degrees tall) and the side, and exports a new FBX (the original stays).
#
# Usage: blender --background --factory-startup --python Tools/Blender/fp_hold.py -- Tools/Blender/fp_hold/<gun>.json
# config: {"in": "SourceAssets/.../Armpist.fbx", "out": ".../Armpist_hold.fbx" (omit: measure only),
#          "report": "...json", "renders": "folder" (optional), "apply": true (re-pose without exporting),
#          "preview": true (only the idle's first frame), "search": true (a grid of moves and the wrist bend),
#          "idle": "FPS_Pistol_Idle", "fire": "FPS_Pistol_Fire", "body": "PBody", "slide": "Rif" (no body: arms only),
#          "clips": ["FPS_Pistol_Idle", ...] (the takes to keep; the others are dropped),
#          "move": [right, forward, up] metres, "turn": [pitch, yaw, roll] degrees, "pivot": "gun" or the right hand,
#          "rake": degrees, "shoulders": {"L": [right, forward, up]}, "forearm": {"R": {"elev": deg, "weight": w}},
#          "arms": ["R", "L"] (which arms are rebuilt; default both)}
# Relative paths are taken from the project root (two folders above this script).
import bpy, sys, json, math, os
from mathutils import Vector, Matrix, Quaternion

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
BODY, SLIDE = cfg.get("body"), cfg.get("slide")
GUN = bool(BODY and SLIDE)                                           # melee and use arms: no gun, the hand only

# camera space: the packages look down -Y with +Z up (Unity's +Z forward after the importer's turn)
B_c = Matrix((Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))).transposed()     # columns: right, forward, up


def cam_vec(v):
    return B_c @ Vector(v)


def to_cam(v):
    return B_c.transposed() @ v


def r3(v):
    return tuple(round(x, 3) for x in v)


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


def at(frame):
    sc.frame_set(frame)
    bpy.context.view_layer.update()


def P(n):
    return W @ pb[n].head


def T(n):
    return W @ pb[n].tail


def R(n):
    return (W @ pb[n].matrix).to_3x3().normalized()


# ------------------------------------------------------------------ the arms at rest
SIDES = ("R", "L")
rb = rig.data.bones
L_up, L_fore, n_local = {}, {}, {}
for s in SIDES:
    sh, el, end = W @ rb[f"UpArm_{s}"].head_local, W @ rb[f"Forearm_{s}"].head_local, W @ rb[f"BoneTwist_01.{s}"].tail_local
    L_up[s] = (el - sh).length
    L_fore[s] = (end - el).length
    # the forearm's direction at rest, in the hand bone's own frame: a straight wrist (bind poses are neutral)
    Rh = (W @ rb[f"Hand_{s}"].matrix_local).to_3x3().normalized()
    n_local[s] = Rh.inverted() @ (end - el).normalized()
print(f"ARMS upper {L_up['R']:.3f} m, forearm {L_fore['R']:.3f} m (right)")

# the bones that carry the gun and the hands (everything at the top of the tree except the arms and the camera)
top = [b.name for b in rb if (b.parent is None or b.parent.name == "Root") and b.name not in ("Root", "Arm_L", "Arm_R", "Head_Cam")
       and not b.name.endswith("_end")]
print("MOVERS", top)

idle, fire = act(cfg["idle"]), (act(cfg["fire"]) if cfg.get("fire") else None)
use(idle)
at(int(idle.frame_range[0]))
CAM = P("Head_Cam")


def bore_now():
    """The bore: the slide's travel over the fire clip in the body bone's space (as the Unity importer measures it)."""
    use(fire)
    pts = []
    for f in range(int(fire.frame_range[0]), int(fire.frame_range[1]) + 1):
        at(f)
        pts.append((W @ pb[BODY].matrix).inverted() @ P(SLIDE))
    far = max(pts, key=lambda q: (q - pts[0]).length)
    return far - pts[0]


BORE_LOCAL = bore_now() if GUN else None
use(idle)
at(int(idle.frame_range[0]))
# the gun's up in its body bone: the bone axis that stands most upright in the idle (for the cant reading)
UP_LOCAL = max((Vector(v) * k for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1)) for k in (1, -1)), key=lambda v: (R(BODY) @ v).z) if GUN else None


def cant_now():
    """The gun's roll about the bore from upright, degrees; positive: its top leans right (clockwise from behind)."""
    b = (R(BODY) @ BORE_LOCAL).normalized()
    b = -b if b.dot(Vector((0, -1, 0))) < 0 else b
    up = (R(BODY) @ UP_LOCAL)
    up = (up - b * up.dot(b)).normalized()
    level = (Vector((0, 0, 1)) - b * b.z).normalized()
    return math.degrees(math.atan2(level.cross(up).dot(b), level.dot(up))) * -1.0


def bore_world():
    if not GUN:
        return Vector((0, -1, 0))
    b = (R(BODY) @ BORE_LOCAL).normalized()
    return -b if b.dot(Vector((0, -1, 0))) < 0 else b


def deg(a, b):
    return math.degrees(a.angle(b)) if a.length > 1e-9 and b.length > 1e-9 else 0.0


def neutral(s, Rh=None):
    return ((Rh if Rh is not None else R(f"Hand_{s}")) @ n_local[s]).normalized()


def wrist_split(s, fore):
    """The wrist's bend split by the hand's axes: extension(+)/flexion(-) about the knuckle line and deviation."""
    wr, km, ki, kp = P(f"Hand_{s}"), P(f"Bone_{s}.009"), P(f"Bone_{s}.005"), P(f"Bone_{s}.017")
    n = neutral(s)
    knl = (ki - kp).normalized()
    palm = (km - wr).normalized().cross(knl).normalized()
    a = (fore - knl * fore.dot(knl)).normalized(); b = (n - knl * n.dot(knl)).normalized()
    ext = math.degrees(math.atan2(b.cross(a).dot(knl), a.dot(b)))
    a2 = (fore - palm * fore.dot(palm)).normalized(); b2 = (n - palm * n.dot(palm)).normalized()
    dev = math.degrees(math.atan2(b2.cross(a2).dot(palm), a2.dot(b2)))
    return ext, dev


def measure(tag):
    out = {"tag": tag}
    bore = bore_world()
    for s in SIDES:
        sh, el, wr = P(f"UpArm_{s}"), P(f"Forearm_{s}"), P(f"Hand_{s}")
        end = T(f"BoneTwist_01.{s}")
        fore = (end - el).normalized()
        n = neutral(s)
        ext, dev = wrist_split(s, fore)
        f = to_cam(fore)
        rec = {"wrist": r3(to_cam(wr - CAM)), "elbow": r3(to_cam(el - CAM)), "bend": round(deg(fore, n), 1), "ext": round(ext, 1), "dev": round(dev, 1),
               "foreElev": round(math.degrees(math.atan2(f.z, math.hypot(f.x, f.y))), 1), "foreYaw": round(math.degrees(math.atan2(f.x, f.y)), 1),
               "elbowAngle": round(deg(sh - el, end - el), 1), "gap": round((end - wr).length * 100, 2)}
        if s == "R":
            w = to_cam(wr - CAM)
            rec["wristOnScreen"] = (round(w.x / w.y / math.tan(math.radians(34)) / (16 / 9), 2), round(w.z / w.y / math.tan(math.radians(34)), 2))   # -1..1
            h = to_cam(P(f"Bone_{s}.009") - wr)
            rec["handTilt"] = round(math.degrees(math.atan2(-(h.x / max(w.y, 1e-3) - w.x * h.y / max(w.y, 1e-3) ** 2), h.z / max(w.y, 1e-3) - w.z * h.y / max(w.y, 1e-3) ** 2)), 1)   # on screen, from vertical
            if "GripUp_R" in pb:
                # a held handle (melee, torch): its lean from upright and its angle to the forearm (a fist round a
                # handle with a neutral wrist holds it at about 100 degrees to the forearm)
                hu = (P("GripUp_R") - P("Grip_R")).normalized()
                rec["handleFromUpright"] = round(deg(hu, Vector((0, 0, 1))), 1)
                rec["handleToForearm"] = round(deg(hu, fore), 1)
            if not GUN:
                out[s] = rec
                continue
            rec["foreToBore"] = round(deg(fore, bore), 1)
            # the grip rake as the hand shows it: the knuckle line from the index finger's knuckle down to the little
            # finger's against the bore (a raked grip 108-122 degrees; a hand standing square to the bore reads 90)
            rec["knuckleRake"] = round(deg(bore, P("Bone_R.017") - P("Bone_R.005")), 1)
            b_ = to_cam(bore)
            rec["boreYaw"] = round(math.degrees(math.atan2(-b_.x, b_.y)), 1)
            rec["boreElev"] = round(math.degrees(math.atan2(b_.z, b_.y)), 1)
            rec["cant"] = round(cant_now(), 1)
            g = to_cam(P(SLIDE) - CAM)
            rec["gunOnScreen"] = (round(g.x / g.y / math.tan(math.radians(34)) / (16 / 9), 2), round(g.z / g.y / math.tan(math.radians(34)), 2))
        out[s] = rec
    return out


# ------------------------------------------------------------------ the analytic arm
FOREARM = cfg.get("forearm", {})                                     # per side: {"elev": degrees, "weight": per degree}


PREV_ELBOW = {}                                                      # per side: the last frame's elbow (cleared per clip)


def best_elbow(s, S, Wr, n, up, prev=None):
    """The elbow on its reach circle that lines the forearm up with n best, kept below the shoulder-wrist line, and
    near the last frame's elbow: two nearly equal answers (elbow low, elbow raised) made the first export flip between
    them frame to frame, 47 times in the pistol's idle (2026-11-30)."""
    a, b = L_up[s], L_fore[s]
    d_vec = Wr - S
    d = min(d_vec.length, (a + b) * 0.995)
    u = d_vec.normalized()
    Wr = S + u * d
    x = (a * a - b * b + d * d) / (2 * d)
    r = math.sqrt(max(0.0, a * a - x * x))
    C = S + u * x
    e1 = (up - u * up.dot(u)).normalized()
    e2 = u.cross(e1)
    best = None
    for i in range(360):
        t = math.radians(i)
        E = C + r * (math.cos(t) * e1 + math.sin(t) * e2)
        fore = (Wr - E).normalized()
        cost = deg(fore, n)
        lift = (E - C).dot(e1) / max(r, 1e-6)                     # 1: the elbow straight up over the line
        cost += 60.0 * max(0.0, lift + 0.2)                        # elbows stay down
        out = (E - C).dot(cam_vec((1 if s == "R" else -1, 0, 0)))
        cost += 40.0 * max(0.0, -out / max(r, 1e-6) - 0.3)       # and not swung in across the chest
        if prev is not None:
            cost += 400.0 * (E - prev).length                       # a centimetre away costs 4 degrees of bend
        pref = FOREARM.get(s)
        if pref:
            # a long gun's firing hand: the forearm runs down and back from the grip (rises this many degrees from
            # the elbow to the wrist), a high chicken-wing elbow is not the hold wanted
            elev = math.degrees(math.asin(max(-1.0, min(1.0, fore.z))))
            cost += pref.get("weight", 0.5) * abs(elev - pref["elev"])
        if best is None or cost < best[0]:
            best = (cost, E)
    return best[1], Wr


def aim_bone(name, target_world):
    """Turns a pose bone (minimal turn) so its Y axis points at a world point."""
    pbn = pb[name]
    M = W @ pbn.matrix
    head = M.translation
    y = (M.to_3x3().normalized() @ Vector((0, 1, 0)))
    want = (target_world - head).normalized()
    q = y.rotation_difference(want)
    R3 = q.to_matrix() @ M.to_3x3().normalized()
    newM = Matrix.Translation(head) @ R3.to_4x4() @ Matrix.Diagonal(M.to_scale()).to_4x4()
    pbn.matrix = Wi @ newM
    bpy.context.view_layer.update()


TW_REST = {s: rb[f"BoneTwist_01.{s}"].matrix_local.to_3x3().normalized().inverted() @ rb[f"Hand_{s}"].matrix_local.to_3x3().normalized() for s in SIDES}


def share_twist(s, base):
    """The hand's roll about the forearm, against its rest turn, a quarter on each twist bone (as fp_melee_retarget)."""
    for i in (1, 2, 3):
        pb[f"BoneTwist_0{i}.{s}"].matrix_basis = base[f"BoneTwist_0{i}.{s}"]
    bpy.context.view_layer.update()
    t1 = pb[f"BoneTwist_01.{s}"].matrix.to_3x3().normalized()
    h = pb[f"Hand_{s}"].matrix.to_3x3().normalized()
    q = (t1.inverted() @ h @ TW_REST[s].inverted()).to_quaternion()
    ang = 2.0 * math.atan2(q.y, q.w)
    ang = (ang + math.pi) % (2.0 * math.pi) - math.pi
    for i in (3, 2, 1):
        n = f"BoneTwist_0{i}.{s}"
        pb[n].matrix_basis = base[n] @ Quaternion((0.0, 1.0, 0.0), ang * 0.25).to_matrix().to_4x4()
    bpy.context.view_layer.update()
    return math.degrees(ang)


def rebuild_arm(s):
    """The arm reaches the hand it should meet with the straightest wrist it can (twist bones kept in line)."""
    S, Wr = P(f"UpArm_{s}"), P(f"Hand_{s}")
    E, _ = best_elbow(s, S, Wr, neutral(s), Vector((0, 0, 1)), PREV_ELBOW.get(s))
    PREV_ELBOW[s] = E.copy()
    aim_bone(f"UpArm_{s}", E)
    if cfg.get("debug") and (P(f"Forearm_{s}") - E).length > 0.01:
        print(f"DEBUG {s} frame {sc.frame_current}: elbow asked {r3(to_cam(E - CAM))}, got {r3(to_cam(P(f'Forearm_{s}') - CAM))}")
    aim_bone(f"Forearm_{s}", P(f"Hand_{s}"))


# ------------------------------------------------------------------ search: how far out must the hand go?
move = Vector(cfg.get("move", [0, 0, 0]))
turn = cfg.get("turn", [0, 0, 0])
SHOULDERS = {s: v for s, v in cfg.get("shoulders", {}).items() if any(v)}   # per side: the shoulder moved (right, forward, up)
# turned about the right hand, or about the gun: the roll then runs about the bore through the slide, so a cant swings
# the grip and the hand round under a gun that stays where it is
on_gun = cfg.get("pivot") == "gun" and GUN
pivot = P(SLIDE) if on_gun else P("Hand_R")
roll_axis = bore_world() if on_gun else cam_vec((0, 1, 0))
Rturn = (Matrix.Rotation(math.radians(turn[2]), 3, roll_axis) @ Matrix.Rotation(math.radians(turn[1]), 3, cam_vec((0, 0, 1)))
         @ Matrix.Rotation(math.radians(turn[0]), 3, cam_vec((1, 0, 0))))
TW = Matrix.Translation(cam_vec(move)) @ Matrix.Translation(pivot) @ Rturn.to_4x4() @ Matrix.Translation(-pivot)

# the right hand turned on the grip so the back of the hand follows the grip's rake: the knuckle line from the index
# finger down to the little finger at "rake" degrees to the bore (the packages' pistol and SMG hands stand square to
# the bore, 90 degrees, while their grips are raked; that is the hand "held too upright", seventh playtest). It turns
# about the gun's side axis through the middle of the fist (the knuckles and the middle finger joints round the grip).
RAKE = cfg.get("rake")
rake_turn = None
if RAKE and GUN:
    bw = bore_world()
    upw = R(BODY) @ UP_LOCAL
    sidew = bw.cross((upw - bw * upw.dot(bw)).normalized()).normalized()
    side_local = R(BODY).inverted() @ sidew
    joints = ["Bone_R.005", "Bone_R.017", "Bone_R.006", "Bone_R.010", "Bone_R.014", "Bone_R.018"]
    piv_w = sum((P(j) for j in joints), Vector()) / len(joints)
    piv_local = (W @ pb["Hand_R"].matrix).inverted() @ piv_w
    kv = P("Bone_R.017") - P("Bone_R.005")
    now = deg(bw, kv)
    alpha = math.radians(RAKE - now)
    sign = min((1, -1), key=lambda sg: abs(deg(bw, Matrix.Rotation(sg * alpha, 3, sidew) @ kv) - RAKE))
    rake_turn = (side_local, piv_local, sign * alpha)
    print(f"RAKE the hand's knuckle line reads {now:.1f} deg to the bore; turned {math.degrees(sign * alpha):+.1f} deg on the grip to {RAKE}")


def turn_hand_on_grip():
    if not rake_turn:
        return
    side_local, piv_local, ang = rake_turn
    piv = (W @ pb["Hand_R"].matrix) @ piv_local
    axis = (R(BODY) @ side_local).normalized()
    Rm = Matrix.Translation(piv) @ Matrix.Rotation(ang, 4, axis) @ Matrix.Translation(-piv)
    pb["IK_Hand_Cntrl_R"].matrix = Wi @ (Rm @ (W @ pb["IK_Hand_Cntrl_R"].matrix))
    bpy.context.view_layer.update()

if cfg.get("search"):
    S0, Wr0, Rh0 = P("UpArm_R"), P("Hand_R"), R("Hand_R")
    print("SEARCH right wrist bend (deg) by the move (right, forward, up), turn as given:")
    for up_ in (-0.04, -0.02, 0.0, 0.02, 0.04):
        row = []
        for fw in (0.0, 0.06, 0.12, 0.18, 0.24):
            for rt in (0.0, 0.04, 0.08):
                Tm = Matrix.Translation(cam_vec((rt, fw, up_))) @ Matrix.Translation(pivot) @ Rturn.to_4x4() @ Matrix.Translation(-pivot)
                Hm = Tm @ (W @ pb["Hand_R"].matrix)
                if rake_turn:
                    piv_ = Hm @ rake_turn[1]
                    ax_ = (Tm.to_3x3() @ R(BODY) @ rake_turn[0]).normalized()
                    Hm = Matrix.Translation(piv_) @ Matrix.Rotation(rake_turn[2], 4, ax_) @ Matrix.Translation(-piv_) @ Hm
                Wr = Hm.translation
                Rh = Hm.to_3x3().normalized()
                n = neutral("R", Rh)
                E, Wc = best_elbow("R", S0, Wr, n, Vector((0, 0, 1)))
                row.append(f"r{rt:+.2f} f{fw:.2f}:{deg((Wc - E).normalized(), n):4.0f}")
        print(f"  up {up_:+.2f}: " + "  ".join(row))

# ------------------------------------------------------------------ renders
renders = path(cfg.get("renders"))


def shoot(name, frame_act, frame):
    if not renders:
        return
    os.makedirs(renders, exist_ok=True)
    use(frame_act)
    at(frame)
    cam = sc.camera

    def place(loc, x, y, z):                                         # camera axes: x screen right, y screen up, z back
        cam.matrix_world = Matrix.Translation(loc) @ Matrix((Vector(x), Vector(y), Vector(z))).transposed().to_4x4()
        bpy.context.view_layer.update()

    cam.data.type = 'PERSP'
    place(CAM, (-1, 0, 0), (0, 0, 1), (0, 1, 0))                     # the game's view: level, ahead
    sc.render.filepath = os.path.join(renders, f"{name}_view.png")
    bpy.ops.render.render(write_still=True)
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 0.9
    h = P("Hand_R")
    place(Vector((h.x - 1.5, CAM.y - 0.3, (CAM.z + h.z) * 0.5)), (0, -1, 0), (0, 0, 1), (-1, 0, 0))   # from the right
    sc.render.filepath = os.path.join(renders, f"{name}_side.png")
    bpy.ops.render.render(write_still=True)
    place(Vector((CAM.x - 0.1, CAM.y - 0.3, CAM.z + 1.5)), (-1, 0, 0), (0, -1, 0), (0, 0, 1))         # from above, ahead up
    sc.render.filepath = os.path.join(renders, f"{name}_top.png")
    bpy.ops.render.render(write_still=True)
    cam.data.ortho_scale = 0.28                                       # the grip close up, from the right
    place(Vector((h.x - 1.0, h.y - 0.04, h.z + 0.03)), (0, -1, 0), (0, 0, 1), (-1, 0, 0))
    sc.render.filepath = os.path.join(renders, f"{name}_grip.png")
    bpy.ops.render.render(write_still=True)


if renders:
    c = bpy.data.objects.new("probe_cam", bpy.data.cameras.new("probe_cam"))
    sc.collection.objects.link(c)
    sc.camera = c
    c.data.sensor_fit = 'VERTICAL'
    c.data.angle = math.radians(68)                                  # the game's camera (PlayerController.baseFov)
    c.data.clip_start = 0.01
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.color_type = 'MATERIAL'
    sc.display.shading.background_type = 'VIEWPORT'
    sc.display.shading.background_color = (0.62, 0.65, 0.7)
    sc.render.resolution_x, sc.render.resolution_y = 640, 360

keep = [act(c) for c in cfg.get("clips", [cfg["idle"]] + ([cfg["fire"]] if cfg.get("fire") else []))]
keep = [a for a in keep if a]
report = {"in": cfg["in"], "move": list(move), "turn": turn, "before": {}, "after": {}}


def sample_frames(a):
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    return sorted({f0, (f0 + f1) // 2})


for a in keep:
    use(a)
    for f in sample_frames(a):
        at(f)
        report["before"][f"{a.name.split('|')[-1]}@{f}"] = measure("before")
shoot("before_idle", idle, int(idle.frame_range[0]))
print("BEFORE", json.dumps(report["before"].get(f"{cfg['idle']}@{int(idle.frame_range[0])}")))

# ------------------------------------------------------------------ re-pose every kept clip
if cfg.get("out") or cfg.get("apply"):
    arms = cfg.get("arms", ["R", "L"])
    chain = [f"{b}_{s}" for s in arms for b in ("UpArm", "Forearm")] + [f"BoneTwist_0{i}.{s}" for s in arms for i in (1, 2, 3)]
    twist_max = {s: 0.0 for s in arms}
    # the shoulders' source places, read before any key is written (rework 3, WPN011): reading T(n) inside the loop read
    # the keys this script had just written on the frames before, so the offset compounded; the pump's right shoulder
    # sat 3-7 cm apart between the first frame and the rest and its elbow jumped 4 cm each time the walk looped
    SRC_TAIL = {}
    for a in ([idle] if cfg.get("preview") else keep):
        use(a)
        for f in range(int(a.frame_range[0]), int(a.frame_range[1]) + 1):
            at(f)
            for s_ in SHOULDERS:
                SRC_TAIL[(a.name, f, s_)] = T(f"Arm_{s_}").copy()
    for a in ([idle] if cfg.get("preview") else keep):
        use(a)
        f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
        PREV_ELBOW.clear()
        jumps, last_el = 0, {}
        for f in (range(f0, f0 + 1) if cfg.get("preview") else range(f0, f1 + 1)):
            at(f)
            # the gun and both hands together, by the one rigid offset
            new = {n: TW @ (W @ pb[n].matrix) for n in top}
            for n in top:
                pb[n].matrix = Wi @ new[n]
            bpy.context.view_layer.update()
            turn_hand_on_grip()
            for s_, off in SHOULDERS.items():
                # a shoulder moved (off screen): the rig's arms are short (20 + 30 cm), and the left hand could not reach
                # a pistol held out at a straight right wrist from a shoulder beside the eye; first-person rigs put the
                # shoulders where the view needs them
                # the collar bone turns so its end (the shoulder joint) goes there: it is connected in some packages
                n = f"Arm_{s_}"
                aim_bone(n, SRC_TAIL[(a.name, f, s_)] + cam_vec(off))
                pb[n].keyframe_insert("rotation_quaternion", frame=f)
            for n in top:
                pb[n].keyframe_insert("location", frame=f)
                pb[n].keyframe_insert("rotation_quaternion", frame=f)
            base = {n: pb[n].matrix_basis.copy() for n in chain}
            for s in arms:
                rebuild_arm(s)
                twist_max[s] = max(twist_max[s], abs(share_twist(s, base)))
            for n in chain:
                pb[n].keyframe_insert("rotation_quaternion", frame=f)
                pb[n].keyframe_insert("location", frame=f)
            # an elbow that leaps between frames is a pose flipping between two answers (seen as a flicker in play)
            for s in arms:
                el = P(f"Forearm_{s}")
                if s in last_el and (el - last_el[s]).length > 0.03:
                    jumps += 1
                last_el[s] = el
        print(f"CLIP {a.name}: {f1 - f0 + 1} frames re-posed; elbow jumps over 3 cm between frames: {jumps}")
    print("TWIST shared along the forearm, up to", {s: round(v) for s, v in twist_max.items()})
    for a in ([idle] if cfg.get("preview") else keep):
        use(a)
        for f in ([int(a.frame_range[0])] if cfg.get("preview") else sample_frames(a)):
            at(f)
            report["after"][f"{a.name.split('|')[-1]}@{f}"] = measure("after")
    shoot("after_idle", idle, int(idle.frame_range[0]))
    if not cfg.get("preview"):
        for a in keep:
            if a is not idle:
                shoot(f"after_{a.name.split('|')[-1]}_mid", a, sum(int(x) for x in a.frame_range) // 2)
    print("AFTER", json.dumps(report["after"].get(f"{cfg['idle']}@{int(idle.frame_range[0])}")))

for k in report["before"]:
    b, a = report["before"][k], report["after"].get(k)
    line = f"  {k:32s} R bend {b['R']['bend']:5.1f} (ext {b['R']['ext']:5.1f} dev {b['R']['dev']:5.1f}) fore-bore {b['R'].get('foreToBore', 0):5.1f} wrist {b['R']['wrist']}"
    if a:
        line += f"  ->  bend {a['R']['bend']:5.1f} (ext {a['R']['ext']:5.1f} dev {a['R']['dev']:5.1f}) fore-bore {a['R'].get('foreToBore', 0):5.1f} wrist {a['R']['wrist']} gap {a['R']['gap']} cm; L bend {b['L']['bend']:.0f} -> {a['L']['bend']:.0f}"
    print("HOLD" + line)

if cfg.get("report"):
    json.dump(report, open(path(cfg["report"]), "w"), indent=1)

# ------------------------------------------------------------------ export
if cfg.get("out"):
    for a in [a for a in bpy.data.actions if a not in keep]:
        bpy.data.actions.remove(a)
    if renders and sc.camera:
        bpy.data.objects.remove(sc.camera, do_unlink=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.data.objects:
        o.select_set(o.type in ('ARMATURE', 'MESH'))
    use(idle)
    bpy.ops.export_scene.fbx(filepath=path(cfg["out"]), use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                             path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
    print("EXPORTED", path(cfg["out"]))
