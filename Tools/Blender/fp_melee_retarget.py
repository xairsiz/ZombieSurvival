# Melee and fist clips for the first-person gloved arms (ART001): Mixamo clips retargeted onto Cransh's FPS pistol
# rig (the same arms the guns use), exported as one FBX per weapon kind.
#
#   1. The pistol rig is loaded and its gun meshes removed. Its idle pose gives the finger grips and, from where the
#      pistol's magazine sits in the right fist, the handle axis: bones Grip_R, GripUp_R (along the handle, towards
#      the weapon's head) and GripFwd_R (the way the fist points) are added under Hand_R, so Unity can put a bat or a
#      machete in the fist without knowing any bone axes.
#   2. Each Mixamo clip is read frame by frame in the character's eye space (eye = between the head bone and the top
#      of the head, a little forward; axes = the character's facing, level, fixed for the clip). Each wrist's position
#      (scaled by the ratio of arm lengths) and orientation go to the same place in the rig's camera space. The
#      orientation is carried over through an anatomical hand frame (wrist -> middle knuckle, index -> little-finger
#      knuckles), so the two skeletons' bone axes don't matter.
#   3. The rig's arms reach the wrists by IK (chain to the shoulder, twist bones locked to their length), the elbows
#      aimed at the Mixamo elbows. Fingers hold a fixed pose per hand: the pistol grip, or a curl of a given angle.
#   4. Every clip becomes an action; the FBX export samples the posed bones (constraints included).
#
# Usage: blender --background --factory-startup --python fp_melee_retarget.py -- <config.json>
# config: {"rig": "...Armpist.fbx", "out": "...ArmMelee1H.fbx", "fingers": {"R": "grip", "L": "curl:40"},
#          "clips": [{"name": "Idle", "file": "...fbx", "start": 1, "end": 56}, ...],
#          "report": "...json", "renders": "folder (optional): a few frames of each clip from the camera"}
import bpy, sys, json, math, os, re
from mathutils import Vector, Matrix, Quaternion

cfg = json.load(open(sys.argv[sys.argv.index("--") + 1]))
# paths in a config may be relative to the project root (two folders above this script): the configs once named the
# main checkout, so running them from another checkout (a git worktree) wrote into the wrong project (2026-11-30)
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))


def _abs(p):
    return p if not p or os.path.isabs(p) else os.path.join(ROOT, p)


for _k in ("rig", "out", "report", "renders", "reference"):
    if cfg.get(_k):
        cfg[_k] = _abs(cfg[_k])
for _c in cfg.get("clips", []):
    for _k in ("file", "leftFrom"):
        if _c.get(_k):
            _c[_k] = _abs(_c[_k])
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = 30

# ------------------------------------------------------------------ the rig
bpy.ops.import_scene.fbx(filepath=cfg["rig"])
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
arms_mesh = next(o for o in bpy.data.objects if o.type == 'MESH' and any(m and m.name.startswith("arms") for m in o.data.materials))
rig.data.pose_position = 'POSE'
pb = rig.pose.bones
W = rig.matrix_world.copy()
Wr = W.to_3x3().normalized()
for p in pb:
    p.rotation_mode = 'QUATERNION'


def use_action(obj, act):
    obj.animation_data_create()
    obj.animation_data.action = act
    try:
        obj.animation_data.action_slot = act.slots[0]
    except Exception:
        pass


def wpos(b):            # world position of a pose bone's head
    return W @ pb[b].head


def rest_pos(b):
    return W @ rig.data.bones[b].head_local


# the idle pose: the finger grips, the arm chain to start IK from, the grip axis from the magazine
idle = next(a for a in bpy.data.actions if a.name.endswith("FPS_Pistol_Idle"))
use_action(rig, idle)
sc.frame_set(1)
bpy.context.view_layer.update()
FINGERS = [b.name for b in rig.data.bones if re.match(r"Bone_[LR]\.0(0[4-9]|1[0-9]|2[0-2])$", b.name)]
idle_basis = {p.name: p.matrix_basis.copy() for p in pb}

dg = bpy.context.evaluated_depsgraph_get()
mag = next(o for o in bpy.data.objects if o.type == 'MESH' and o.name.endswith(".002"))
ev = mag.evaluated_get(dg)
me = ev.to_mesh()
mp = [mag.matrix_world @ v.co for v in me.vertices]
ev.to_mesh_clear()
c = sum(mp, Vector()) / len(mp)
cov = Matrix(((0, 0, 0), (0, 0, 0), (0, 0, 0)))
for q in mp:
    d = q - c
    for i in range(3):
        for j in range(3):
            cov[i][j] += d[i] * d[j]
axis = Vector((0, 0, 1))
for _ in range(50):
    axis = (cov @ axis).normalized()
if axis.z < 0:
    axis = -axis                                                    # up the handle, towards the slide
body = W @ pb["PBody"].matrix
bore = (body.to_3x3() @ Vector((0.015, 0.277, 0.961))).normalized()   # the slide's recoil, measured: forward is against it
fwd_g = (bore - axis * bore.dot(axis)).normalized()
# the magazine's centre sits low in the grip; the fist closes round the upper middle of the grip
top = max(mp, key=lambda q: (q - c).dot(axis))
grip_c = c + axis * ((top - c).dot(axis) * 0.35)
hand_m = W @ pb["Hand_R"].matrix
grip_local = {n: hand_m.inverted() @ p for n, p in (("Grip_R", grip_c), ("GripUp_R", grip_c + axis * 0.10), ("GripFwd_R", grip_c + fwd_g * 0.10))}
print(f"GRIP centre {tuple(round(x, 3) for x in grip_c)}, handle axis {tuple(round(x, 3) for x in axis)}, forward {tuple(round(x, 3) for x in fwd_g)}")

# rest-space hand frames (anatomical) and arm length
def anat(wrist, k_index, k_middle, k_pinky):
    x = (k_middle - wrist).normalized()
    y = (k_index - k_pinky)
    y = (y - x * y.dot(x)).normalized()
    z = x.cross(y)
    return Matrix((x, y, z)).transposed()


CR = {"index": "005", "middle": "009", "pinky": "017"}
off_c, arm_len_c = {}, {}
for s in ("R", "L"):
    A = anat(rest_pos(f"Hand_{s}"), rest_pos(f"Bone_{s}.{CR['index']}"), rest_pos(f"Bone_{s}.{CR['middle']}"), rest_pos(f"Bone_{s}.{CR['pinky']}"))
    Rb = (W @ rig.data.bones[f"Hand_{s}"].matrix_local).to_3x3().normalized()
    off_c[s] = Rb.inverted() @ A
    tw1 = rig.data.bones[f"BoneTwist_01.{s}"]
    arm_len_c[s] = (rest_pos(f"UpArm_{s}") - rest_pos(f"Forearm_{s}")).length + (rest_pos(f"BoneTwist_03.{s}") - W @ tw1.tail_local).length

# the rig's camera: Head_Cam at rest, looking down -Y, up +Z (the packages' forward; Unity's +Z)
cam_c = rest_pos("Head_Cam")
B_c = Matrix((Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))).transposed()     # columns: right, forward, up
shoulder_c = {s: rest_pos(f"UpArm_{s}") for s in ("R", "L")}

# remove the pistol (its meshes and actions) and add the grip markers
for o in [o for o in bpy.data.objects if o.type == 'MESH' and o is not arms_mesh]:
    bpy.data.objects.remove(o, do_unlink=True)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='EDIT')
eb = rig.data.edit_bones
hand_rest = eb["Hand_R"].matrix.copy()
for n, local in grip_local.items():
    b = eb.new(n)
    p = hand_rest @ local                                          # armature space, rest
    b.head = p
    b.tail = p + Vector((0, 0, 0.02))
    b.parent = eb["Hand_R"]
    b.use_deform = False
bpy.ops.object.mode_set(mode='POSE')
pb = rig.pose.bones
for p in pb:
    p.rotation_mode = 'QUATERNION'

# IK on both arms: the last twist bone's tail reaches the hand controller. The twist bones are locked out of the IK
# (they lie in line, so the upper arm and the elbow do the reaching) and take the forearm's roll instead, set by
# distribute_twist: the hand turned on an unturned forearm pinched the left wrist to a stalk (sixth playtest)
for s in ("R", "L"):
    for t in ("BoneTwist_01", "BoneTwist_02", "BoneTwist_03"):
        b = pb[f"{t}.{s}"]
        b.lock_ik_x = b.lock_ik_y = b.lock_ik_z = True
    ik = pb[f"BoneTwist_01.{s}"].constraints.new('IK')
    ik.target = rig
    ik.subtarget = f"IK_Hand_Cntrl_{s}"
    ik.use_tail = True
    ik.chain_count = 5
    ik.pole_target = rig
    ik.pole_subtarget = f"IK_PoleTrgt_{s}"

# pole angle: the one that rebuilds the idle's own elbows from the idle's controllers and poles
use_action(rig, idle)
sc.frame_set(1)
for s in ("R", "L"):
    pb[f"BoneTwist_01.{s}"].constraints[0].mute = True
bpy.context.view_layer.update()
elbow_true = {s: wpos(f"Forearm_{s}") for s in ("R", "L")}
for s in ("R", "L"):
    ik = pb[f"BoneTwist_01.{s}"].constraints[0]
    ik.mute = False
    best = None
    for deg in range(-180, 180, 5):
        ik.pole_angle = math.radians(deg)
        bpy.context.view_layer.update()
        err = (wpos(f"Forearm_{s}") - elbow_true[s]).length
        if best is None or err < best[1]:
            best = (deg, err)
    ik.pole_angle = math.radians(best[0])
    print(f"POLE {s}: {best[0]} deg, elbow {best[1] * 100:.1f} cm from the idle's")

# the hand's rest turn against the last twist bone, per side (armature space)
TW_REST = {s: rig.data.bones[f"BoneTwist_01.{s}"].matrix_local.to_3x3().normalized().inverted()
              @ rig.data.bones[f"Hand_{s}"].matrix_local.to_3x3().normalized() for s in ("R", "L")}
twist_seen = {"R": 0.0, "L": 0.0}


def distribute_twist():
    """The forearm rolls with the hand, as a real one does (radius over ulna): the hand's turn about the forearm's
    axis, against its rest turn, is shared out a quarter to each twist bone (they are chained Forearm -> 03 -> 02 ->
    01), leaving a quarter at the wrist. Without it the controller turned the hand up to 150 degrees on a forearm that
    stayed put, and the skin between them twisted to a thin stalk: "my left wrist is almost gone" (sixth playtest).
    Rolls move no joint, so the IK result stays as it is. Call with the controllers set; key ARM_CHAIN after."""
    for s in ("R", "L"):
        for i in (1, 2, 3):
            n = f"BoneTwist_0{i}.{s}"
            pb[n].matrix_basis = idle_basis[n]
    bpy.context.view_layer.update()
    for s in ("R", "L"):
        t1 = pb[f"BoneTwist_01.{s}"].matrix.to_3x3().normalized()
        h = pb[f"Hand_{s}"].matrix.to_3x3().normalized()
        q = (t1.inverted() @ h @ TW_REST[s].inverted()).to_quaternion()
        ang = 2.0 * math.atan2(q.y, q.w)
        ang = (ang + math.pi) % (2.0 * math.pi) - math.pi
        twist_seen[s] = max(twist_seen[s], abs(math.degrees(ang)))
        for i in (3, 2, 1):
            n = f"BoneTwist_0{i}.{s}"
            pb[n].matrix_basis = idle_basis[n] @ Quaternion((0.0, 1.0, 0.0), ang * 0.25).to_matrix().to_4x4()
    bpy.context.view_layer.update()


# finger poses
def curl(name, deg):
    q = idle_basis[name].to_quaternion()
    ang = 2 * math.acos(max(-1.0, min(1.0, abs(q.w))))
    if ang < math.radians(3):
        return idle_basis[name]
    ax = Vector((q.x, q.y, q.z)).normalized() * (1 if q.w >= 0 else -1)
    return Quaternion(ax, math.radians(deg)).to_matrix().to_4x4()


def flex(side, name, deg):
    """A finger joint bent by deg about its true flexion axis: the hand's knuckle line (index to little finger),
    square to the bone, turned so the finger closes towards the palm (the side the thumb sits on). The first fist
    turned the fingers about the axis of their small bend in the pistol grip, which carries twist and spread as
    well, and the fingers ended up straight and pointing up instead of closed (2026-11-29)."""
    b = rig.data.bones[name]
    head = rest_pos(name)
    child = b.children[0] if b.children else None
    tip = (W @ child.head_local) if child else (W @ b.tail_local)
    d = (tip - head).normalized()
    L = rest_pos(f"Bone_{side}.005") - rest_pos(f"Bone_{side}.017")          # index knuckle -> little-finger knuckle
    a = (L - d * L.dot(d)).normalized()
    knuckles = (rest_pos(f"Bone_{side}.005") + rest_pos(f"Bone_{side}.017")) * 0.5
    palm = rest_pos(f"Bone_{side}.021") - knuckles                           # the thumb's base sits on the palm side
    palm = palm - d * palm.dot(d) - a * palm.dot(a)
    if a.cross(d).dot(palm) < 0:                                             # turning by +deg must move the tip to the palm
        a = -a
    a_local = (W.to_3x3().normalized() @ b.matrix_local.to_3x3().normalized()).inverted() @ a
    return Matrix.Rotation(math.radians(deg), 4, a_local.normalized())


def thumb_fold(side, name, deg):
    """The thumb folds across the fingers: about the hand's length axis (wrist to middle knuckle), square to the
    thumb bone, towards the little finger. Bent about the knuckle line like the fingers it stuck out sideways."""
    b = rig.data.bones[name]
    head = rest_pos(name)
    child = b.children[0] if b.children else None
    tip = (W @ child.head_local) if child else (W @ b.tail_local)
    d = (tip - head).normalized()
    x = (rest_pos(f"Bone_{side}.009") - rest_pos(f"Hand_{side}")).normalized()
    a = (x - d * x.dot(d)).normalized()
    to_pinky = rest_pos(f"Bone_{side}.017") - rest_pos(f"Bone_{side}.005")
    if a.cross(d).dot(to_pinky) < 0:
        a = -a
    a_local = (W.to_3x3().normalized() @ b.matrix_local.to_3x3().normalized()).inverted() @ a
    return Matrix.Rotation(math.radians(deg), 4, a_local.normalized())


def finger_pose(side, mode):
    out = {}
    for n in [f for f in FINGERS if f.startswith(f"Bone_{side}.")]:
        num = int(n.split(".")[1])
        meta = num in (4, 8, 12, 16)
        thumb = num >= 20
        if mode.startswith("fist:"):
            # a closed fist: knuckles, middle and end joints well bent, the metacarpals a little, the thumb across
            k = float(mode[5:]) / 90.0
            if thumb:
                out[n] = thumb_fold(side, n, {20: 30, 21: 40, 22: 35}[num] * k)
            elif meta:
                out[n] = flex(side, n, 8 * k)
            else:
                joint = (num - 4) % 4                                           # .005 knuckle 1, .006 middle 2, .007 end 3
                out[n] = flex(side, n, {1: 85, 2: 95, 3: 60}[joint] * k)
        elif mode == "grip" or meta or thumb:
            out[n] = idle_basis[n]
        elif mode.startswith("curl:"):
            out[n] = curl(n, float(mode[5:]))
        else:
            out[n] = idle_basis[n]
    return out


fingers = {s: finger_pose(s, cfg["fingers"][s]) for s in ("R", "L")}

# ------------------------------------------------------------------ the clips
bpy.ops.object.mode_set(mode='OBJECT')                              # the FBX importer needs object mode
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
report = []
offset = cfg.get("offset", [0.0, 0.0, 0.0])                         # out, forward, up from the shoulder hold, metres
space = cfg.get("space", "eye")                                     # "eye": torso turns move the hands; "chest": they don't
mixamo_actions = {}
ARM_CHAIN = [f"{b}_{s}" for s in ("R", "L") for b in ("UpArm", "Forearm")] + [f"BoneTwist_0{i}.{s}" for s in ("R", "L") for i in (1, 2, 3)]
hand_rest_rel = {s: rig.data.bones[f"IK_Hand_Cntrl_{s}"].matrix_local.inverted() @ rig.data.bones[f"Hand_{s}"].matrix_local for s in ("R", "L")}

def cam_vec(v):                                                      # (right, forward, up) from the camera -> world
    return B_c @ Vector(v)


grip_pos_local = {n: v.copy() for n, v in grip_local.items()}       # in Hand_R's frame (the pose bone's armature frame)


def posed_clip(clip):
    """Held poses, authored: the right fist placed by its grip (where the handle sits), the handle's direction and
    the fist's forward, in camera space; the left wrist parked (out of view for one-handed weapons) or placed with its
    own knuckles and across directions. The right hand's turn comes from the grip frame measured on the pistol, so a
    weapon or an item lies along the handle axis. "pose": one pose held over "frames"; "keys": a list of poses at
    frames, played through (eating, drinking, bandaging an arm)."""
    keys = clip.get("keys")
    if not keys:
        n_frames = int(clip.get("frames", 30))
        keys = [dict(clip["pose"], frame=1), dict(clip["pose"], frame=n_frames)]
    n_frames = max(int(k["frame"]) for k in keys)
    act = bpy.data.actions.new(clip["name"])
    use_action(rig, act)
    for p in pb:
        p.matrix_basis = Matrix.Identity(4)
    for n in ARM_CHAIN:
        pb[n].matrix_basis = idle_basis[n]
    # the hand's frame from the grip markers, in the hand bone's own space
    u_l = (grip_pos_local["GripUp_R"] - grip_pos_local["Grip_R"]).normalized()
    f_l = (grip_pos_local["GripFwd_R"] - grip_pos_local["Grip_R"])
    f_l = (f_l - u_l * f_l.dot(u_l)).normalized()
    Lm = Matrix((u_l, f_l, u_l.cross(f_l))).transposed()

    def key_targets(pose):
        U = cam_vec(pose["R"]["up"]).normalized()
        F = cam_vec(pose["R"]["fwd"])
        F = (F - U * F.dot(U)).normalized()
        Rh_world = Matrix((U, F, U.cross(F))).transposed() @ Lm.inverted()      # hand bone rotation, world
        grip_w = cam_c + cam_vec(pose["R"]["grip"])
        t = {"R": (grip_w - Rh_world @ (grip_pos_local["Grip_R"] * W.to_scale()[0]), Wr.inverted() @ Rh_world)}
        lp = pose["L"]
        lw = cam_c + cam_vec(lp["wrist"])
        if "knuckles" in lp:
            # the anatomical frame (wrist to middle knuckle, index to little finger), as the punches carry it over
            x = cam_vec(lp["knuckles"]).normalized()
            y = cam_vec(lp["across"])
            y = (y - x * y.dot(x)).normalized()
            Rb = Matrix((x, y, x.cross(y))).transposed() @ off_c["L"].inverted()
            t["L"] = (lw, Wr.inverted() @ Rb)
        else:
            t["L"] = (lw, Wr.inverted() @ (W @ rig.data.bones["Hand_L"].matrix_local).to_3x3().normalized())
        return t, grip_w

    grip_world = None
    for key in keys:
        k = int(key["frame"])
        targets, gw = key_targets(key)
        if grip_world is None:
            grip_world = gw
        for s in ("R", "L"):
            w_, R_ = targets[s]
            reach = w_ - shoulder_c[s]
            if reach.length > arm_len_c[s] * 0.97:
                print(f"POSE {clip['name']} frame {k} {s}: wrist {reach.length:.2f} m from the shoulder, past the reach; pulled in")
                w_ = shoulder_c[s] + reach.normalized() * arm_len_c[s] * 0.97
            hand_arm = Matrix.Translation(W.inverted() @ w_) @ R_.to_4x4()
            pb[f"IK_Hand_Cntrl_{s}"].matrix = hand_arm @ hand_rest_rel[s].inverted()
            elbow = (shoulder_c[s] + w_) * 0.5 + cam_vec([0.12 if s == "R" else -0.12, 0.0, -0.18])   # elbows out and down
            pc = pb[f"IK_PoleTrgt_{s}"]
            pc.matrix = Matrix.Translation(W.inverted() @ elbow) @ pc.matrix.to_3x3().to_4x4()
            bpy.context.view_layer.update()
            for b in (f"IK_Hand_Cntrl_{s}", f"IK_PoleTrgt_{s}"):
                pb[b].keyframe_insert("location", frame=k)
                pb[b].keyframe_insert("rotation_quaternion", frame=k)
            pb[f"Hand_{s}"].matrix_basis = Matrix.Identity(4)
            pb[f"Hand_{s}"].keyframe_insert("rotation_quaternion", frame=k)
            for n2, m in fingers[s].items():
                pb[n2].matrix_basis = m
                pb[n2].keyframe_insert("rotation_quaternion", frame=k)
        distribute_twist()
        for n2 in ARM_CHAIN:
            pb[n2].keyframe_insert("rotation_quaternion", frame=k)
    sc.frame_set(1)
    bpy.context.view_layer.update()
    g = W @ pb["Grip_R"].head
    print(f"POSE {clip['name']}: grip lands {(g - grip_world).length * 100:.1f} cm from where it was asked; arm gap {(W @ pb['BoneTwist_01.R'].tail - wpos('Hand_R')).length * 100:.1f} cm")
    # the moment the item reaches the mouth (or the bandage first goes round the arm): the key marked "hit"
    hit_k = next((int(kk["frame"]) for kk in keys if kk.get("hit")), 1)
    rec = {"name": clip["name"], "file": "authored pose", "frames": n_frames, "length": (n_frames - 1) / 30.0, "hand": "R",
           "hitFrame": hit_k, "hitTime": (hit_k - 1) / 30.0, "peakSpeed": 0.0, "rightHandInView": 1.0, "leftHandInView": 0.0, "reachGapCm": 0.0, "scale": 1.0}
    report.append(rec)


for clip in cfg["clips"]:
    if clip.get("pose") or clip.get("keys"):
        posed_clip(clip)
        continue
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=clip["file"])
    new = [o for o in bpy.data.objects if o not in before]
    mx = next(o for o in new if o.type == 'ARMATURE')
    mact = mx.animation_data.action
    # the left hand may come from another clip of the same length or longer (a one-handed ready pose: the right
    # hand raised with the weapon, the left one down out of view)
    lx, lact = mx, mact
    if clip.get("leftFrom"):
        before2 = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=clip["leftFrom"])
        new2 = [o for o in bpy.data.objects if o not in before2]
        lx = next(o for o in new2 if o.type == 'ARMATURE')
        lact = lx.animation_data.action
        new += new2
    pre = next(n for n in (b.name for b in mx.pose.bones) if n.endswith("Hips")).replace("Hips", "")
    mb = mx.pose.bones
    MW = lambda n: mx.matrix_world @ mb[pre + n].matrix
    MP = lambda n: mx.matrix_world @ mb[pre + n].head
    MWL = lambda n: lx.matrix_world @ lx.pose.bones[pre + n].matrix
    MPL = lambda n: lx.matrix_world @ lx.pose.bones[pre + n].head
    f0 = int(clip.get("start", mact.frame_range[0]))
    f1 = int(clip.get("end", mact.frame_range[1]))

    sc.frame_set(f0)
    up = Vector((0, 0, 1))
    side = MP("RightArm") - MP("LeftArm")
    fwd = up.cross(side).normalized()
    right = fwd.cross(up).normalized()
    B_m = Matrix((right, fwd, up)).transposed()
    to_c = B_c @ B_m.inverted()                                     # Mixamo eye space -> rig camera space
    arm_len_m = (MP("RightArm") - MP("RightForeArm")).length + (MP("RightForeArm") - MP("RightHand")).length
    scale = arm_len_c["R"] / arm_len_m
    off_m = {}
    for s, n in (("R", "Right"), ("L", "Left")):
        P_, M_ = (MPL, MWL) if s == "L" else (MP, MW)
        A = anat(P_(f"{n}Hand"), P_(f"{n}HandIndex1"), P_(f"{n}HandMiddle1"), P_(f"{n}HandPinky1"))
        off_m[s] = M_(f"{n}Hand").to_3x3().normalized().inverted() @ A
    # Hands are carried relative to where each shoulder sat (in eye space) at the clip's start, onto the rig's
    # shoulder. A first-person rig keeps its shoulders 5 cm under the camera so the arms are seen; a body's are
    # 25 cm under the eyes, and carried relative to the eye the boxing guard sat 66 degrees below the view (first
    # try, 2026-11-29). Through the eye the body's steps cancel out; the torso's twist still adds to the reach.
    head0, top0 = MP("Head"), MP("HeadTop_End")
    eye0 = head0 + (top0 - head0) * 0.45 + fwd * 0.09
    sh_eye = {"R": MP("RightArm") - eye0, "L": MP("LeftArm") - eye0}

    act = bpy.data.actions.new(clip["name"])
    use_action(rig, act)
    use_action(mx, mact)
    for p in pb:
        p.matrix_basis = Matrix.Identity(4)
    for n in ARM_CHAIN:
        pb[n].matrix_basis = idle_basis[n]

    def targets_at(fr):
        """Each wrist, elbow and hand turn at a frame of the clip, in the rig's camera space (before the calming,
        the pull to the middle and the reach limit)."""
        use_action(mx, mact)
        sc.frame_set(fr)
        head, top_m = MP("Head"), MP("HeadTop_End")
        eye = head + (top_m - head) * 0.45 + fwd * 0.09
        out = {}
        for s, n in (("R", "Right"), ("L", "Left")):
            # the view offset: a first-person hold sits further out and lower than the body's (out to each side)
            o = Vector((offset[0] * (1 if s == "R" else -1), offset[1], offset[2]))
            if space == "chest":
                # relative to this frame's shoulders, in this frame's chest axes: the torso's turn drops out, so a
                # swing passes in front of the view as an arm movement (in eye space a horizontal axe swing went
                # behind the camera with the torso's 90-degree turn, 2026-11-29)
                P_, M_ = (MPL, MWL) if s == "L" else (MP, MW)
                sideF = P_("RightArm") - P_("LeftArm")
                fwdF = up.cross(sideF).normalized()
                B_f = Matrix((fwdF.cross(up).normalized(), fwdF, up)).transposed()
                to_f = B_c @ B_f.inverted()
                shF = P_(f"{n}Arm")
                wrist = shoulder_c[s] + to_f @ ((P_(f"{n}Hand") - shF) * scale) + B_c @ o
                elbow = shoulder_c[s] + to_f @ ((P_(f"{n}ForeArm") - shF) * scale) + B_c @ (o * 0.5)
                A_t = to_f @ (M_(f"{n}Hand").to_3x3().normalized() @ off_m[s])
            else:
                wrist = shoulder_c[s] + to_c @ ((MP(f"{n}Hand") - eye - sh_eye[s]) * scale) + B_c @ o
                elbow = shoulder_c[s] + to_c @ ((MP(f"{n}ForeArm") - eye - sh_eye[s]) * scale) + B_c @ (o * 0.5)
                A_t = to_c @ (MW(f"{n}Hand").to_3x3().normalized() @ off_m[s])
            out[s] = (wrist, elbow, A_t)
        return out

    # calm: a clip's motion kept to a fraction around its average (the boxer's bouncing guard read as running on
    # the spot, hands pumping fast, while the player stood still: sixth playtest)
    calm = clip.get("calm")
    if calm:
        frames_t = [targets_at(fr) for fr in range(f0, f1 + 1)]
        avg = {s: (sum((t_[s][0] for t_ in frames_t), Vector()) / len(frames_t),
                   sum((t_[s][1] for t_ in frames_t), Vector()) / len(frames_t),
                   frames_t[0][s][2].to_quaternion()) for s in ("R", "L")}

    track = {"R": [], "L": []}
    for fr in range(f0, f1 + 1):
        k = fr - f0 + 1                                             # every action starts at frame 1
        tg = targets_at(fr)
        for s, n in (("R", "Right"), ("L", "Left")):
            wrist, elbow, A_t = tg[s]
            if calm:
                keep = calm["keep"]
                mw_, me_, mq_ = avg[s]
                wrist = mw_ + (wrist - mw_) * keep
                elbow = me_ + (elbow - me_) * keep
                A_t = mq_.slerp(A_t.to_quaternion(), keep).to_matrix()
            # punches go to the middle of the view: as a hand reaches past the guard, it is drawn towards the camera's
            # line and lifted a little. Seen from the boxer's eye a jab stays in front of its own shoulder, which in a
            # first-person view is the screen's lower-left corner (34 degrees left at the hit, 2026-11-29)
            conv = cfg.get("converge")
            if conv:
                d = wrist - cam_c
                r_, f_, u_ = d.dot(B_c.col[0]), d.dot(B_c.col[1]), d.dot(B_c.col[2])
                t = max(0.0, min(1.0, (f_ - conv["from"]) / conv["over"]))
                wrist = cam_c + B_c @ Vector((r_ * (1.0 - conv["lateral"] * t), f_, u_ + conv["lift"] * t))
                # and the fist turned to strike knuckles first, palm down: the boxer's wrist, seen through the first
                # person's shoulder, bent the jab's fist down at the hit like a hook (sixth playtest review)
                if conv.get("fist"):
                    xk = B_c @ Vector((0.0, 1.0, -0.12)).normalized()                     # knuckles: ahead, a little down
                    yk = B_c @ Vector((1.0 if s == "L" else -1.0, 0.0, 0.0))             # index to little finger
                    yk = (yk - xk * yk.dot(xk)).normalized()
                    A_punch = Matrix((xk, yk, xk.cross(yk))).transposed()
                    A_t = A_t.to_quaternion().slerp(A_punch.to_quaternion(), conv["fist"] * t).to_matrix()
            # never past the arm's reach: the hand would leave the wrist (10 cm on the jab, first try)
            reach = (wrist - shoulder_c[s])
            if reach.length > arm_len_c[s] * 0.97:
                wrist = shoulder_c[s] + reach.normalized() * arm_len_c[s] * 0.97
            Rb = A_t @ off_c[s].inverted()                          # world rotation of the rig's hand bone
            hand_arm = Matrix.Translation(W.inverted() @ wrist) @ (Wr.inverted() @ Rb).to_4x4()
            pb[f"IK_Hand_Cntrl_{s}"].matrix = hand_arm @ hand_rest_rel[s].inverted()
            mid = (shoulder_c[s] + wrist) * 0.5
            pole = elbow + (elbow - mid).normalized() * 0.3
            pc = pb[f"IK_PoleTrgt_{s}"]
            pc.matrix = Matrix.Translation(W.inverted() @ pole) @ pc.matrix.to_3x3().to_4x4()
            bpy.context.view_layer.update()
            for b in (f"IK_Hand_Cntrl_{s}", f"IK_PoleTrgt_{s}"):
                pb[b].keyframe_insert("location", frame=k)
                pb[b].keyframe_insert("rotation_quaternion", frame=k)
            track[s].append(wrist.copy())
        distribute_twist()
        if fr in (f0, f1):
            for s in ("R", "L"):
                pb[f"Hand_{s}"].matrix_basis = Matrix.Identity(4)
                pb[f"Hand_{s}"].keyframe_insert("rotation_quaternion", frame=k)
                pb[f"Hand_{s}"].keyframe_insert("location", frame=k)
                for n2, m in fingers[s].items():
                    pb[n2].matrix_basis = m
                    pb[n2].keyframe_insert("rotation_quaternion", frame=k)
                    pb[n2].keyframe_insert("location", frame=k)
            for n2 in ARM_CHAIN:
                pb[n2].keyframe_insert("rotation_quaternion", frame=k)

    print(f"TWIST {clip['name']}: the hand turns up to {twist_seen['R']:.0f} (right) and {twist_seen['L']:.0f} (left) deg on the forearm, "
          f"now shared along it")
    twist_seen["R"] = twist_seen["L"] = 0.0
    # the hit: the frame the striking hand moves fastest (swings) or reaches farthest forward (punches)
    def speed(t, i):
        return (t[min(i + 1, len(t) - 1)] - t[max(i - 1, 0)]).length * 15.0     # m/s at 30 fps
    hand = clip.get("hand") or max(("R", "L"), key=lambda s: sum((track[s][i + 1] - track[s][i]).length for i in range(len(track[s]) - 1)))
    t = track[hand]
    if clip.get("hit") == "reach":
        hit = max(range(len(t)), key=lambda i: (t[i] - cam_c).dot(Vector((0, -1, 0))))
    else:
        hit = max(range(len(t)), key=lambda i: speed(t, i))
    def in_view(w):                                                  # inside the game's view: 68 degrees tall, 16:9
        d = w - cam_c
        f, r, u = d.dot(Vector((0, -1, 0))), d.dot(Vector((-1, 0, 0))), d.dot(Vector((0, 0, 1)))
        return f > 0.05 and abs(r) / f < 1.19 and abs(u) / f < 0.67
    vis = [in_view(w) for w in track["R"]]
    # can the arms reach? the IK chain's end against the hand it should meet, over the clip
    gap = 0.0
    for k in range(1, f1 - f0 + 2, 3):
        sc.frame_set(k)
        bpy.context.view_layer.update()
        for s in ("R", "L"):
            end = W @ pb[f"BoneTwist_01.{s}"].tail
            gap = max(gap, (end - wpos(f"Hand_{s}")).length)
    cam_pts = lambda w: tuple(round(x, 2) for x in ((w - cam_c).dot(Vector((-1, 0, 0))), (w - cam_c).dot(Vector((0, -1, 0))), (w - cam_c).dot(Vector((0, 0, 1)))))
    if cfg.get("trace"):
        th = track[hand]
        print(f"TRACE {clip['name']} {hand}: " + " ".join(f"{i + 1}:{cam_pts(th[i])}" for i in range(0, len(th), 3)))
    print(f"TRACK {clip['name']}: R start {cam_pts(track['R'][0])} hit {cam_pts(track['R'][min(len(track['R']) - 1, max(0, len(track['R']) // 2))])}; "
          f"L start {cam_pts(track['L'][0])}; arm reach gap up to {gap * 100:.1f} cm (right, forward, up from the camera)")
    rec = {"name": clip["name"], "file": os.path.basename(clip["file"]), "frames": f1 - f0 + 1, "length": (f1 - f0) / 30.0,
           "hand": hand, "hitFrame": hit + 1, "hitTime": hit / 30.0, "peakSpeed": round(max(speed(t, i) for i in range(len(t))), 2),
           "rightHandInView": round(sum(vis) / len(vis), 2), "leftHandInView": round(sum(in_view(w) for w in track["L"]) / len(track["L"]), 2),
           "reachGapCm": round(gap * 100, 1), "scale": round(scale, 3)}
    report.append(rec)
    print("CLIP", json.dumps(rec))

    for o in new:
        bpy.data.objects.remove(o, do_unlink=True)
    mact.name = "MIXAMO_" + clip["name"]
    if lact is not mact:
        lact.name = "MIXAMO_L_" + clip["name"]
    mixamo_actions[clip["name"]] = (mact, f0)

# ------------------------------------------------------------------ review renders
if cfg.get("renders"):
    os.makedirs(cfg["renders"], exist_ok=True)
    m = bpy.data.materials.new("glove")
    m.diffuse_color = (0.45, 0.45, 0.5, 1)
    own_mats = list(arms_mesh.data.materials)                       # put back before the export: Unity binds the textures by name
    arms_mesh.data.materials.clear()
    arms_mesh.data.materials.append(m)
    stick = None
    if cfg.get("stick", True):
        # a stick in the right fist along the handle, to judge the weapon's line
        bpy.ops.mesh.primitive_cylinder_add(radius=0.018, depth=0.6)
        stick = bpy.context.active_object
        sm = bpy.data.materials.new("stick")
        sm.diffuse_color = (0.75, 0.5, 0.2, 1)
        stick.data.materials.append(sm)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens_unit = 'FOV'
    cam.data.sensor_fit = 'VERTICAL'
    cam.data.angle = math.radians(68)                               # the game's camera (PlayerController.baseFov)
    cam.data.clip_start = 0.01
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.color_type = 'MATERIAL'
    sc.display.shading.background_type = 'VIEWPORT'
    sc.display.shading.background_color = (0.62, 0.65, 0.7)
    sc.render.resolution_x, sc.render.resolution_y = 480, 270

    # the reference: Mixamo's own character through the same clip, seen from its own eye
    xbot = None
    if cfg.get("reference"):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=cfg["reference"])
        xnew = [o for o in bpy.data.objects if o not in before]
        xbot = next(o for o in xnew if o.type == 'ARMATURE')
        for o in xnew:
            if o.type == 'MESH':
                o.data.materials.clear()
                o.data.materials.append(m)
        xpre = next(b.name for b in xbot.pose.bones if b.name.endswith("Hips")).replace("Hips", "")

    def shoot(path):
        sc.render.filepath = path
        bpy.ops.render.render(write_still=True)

    for a in [a for a in bpy.data.actions if a.name in {c["name"] for c in cfg["clips"]}]:
        use_action(rig, a)
        n = int(a.frame_range[1])
        rec = next(r for r in report if r["name"] == a.name)
        frames = sorted({1, max(1, rec["hitFrame"] - 6), rec["hitFrame"], min(n, rec["hitFrame"] + 6), n})
        for i, fr in enumerate(frames):
            if xbot:
                xbot.hide_render = True
            arms_mesh.hide_render = False
            sc.frame_set(fr)
            cam.location = cam_c
            cam.rotation_euler = Vector((0, -1, 0)).to_track_quat('-Z', 'Y').to_euler()
            if stick:
                stick.hide_render = False
                g, gu = W @ pb["Grip_R"].head, W @ pb["GripUp_R"].head
                stick.matrix_world = Matrix.Translation(g + (gu - g).normalized() * 0.25) @ (gu - g).to_track_quat('Z', 'Y').to_matrix().to_4x4()
            shoot(os.path.join(cfg["renders"], f"{a.name}_{i}a_f{fr:03d}.png"))
            if xbot:
                mact, f0 = mixamo_actions[a.name]
                use_action(xbot, mact)
                xbot.hide_render = False
                arms_mesh.hide_render = True
                if stick:
                    stick.hide_render = True
                XP = lambda nm: xbot.matrix_world @ xbot.pose.bones[xpre + nm].head
                sc.frame_set(f0)                                    # facing fixed for the clip, as in the retarget
                fw = Vector((0, 0, 1)).cross(XP("RightArm") - XP("LeftArm")).normalized()
                sc.frame_set(f0 + fr - 1)
                cam.location = XP("Head") + (XP("HeadTop_End") - XP("Head")) * 0.45 + fw * 0.09
                cam.rotation_euler = fw.to_track_quat('-Z', 'Y').to_euler()
                cam.data.clip_start = 0.12                          # past the inside of its own head
                shoot(os.path.join(cfg["renders"], f"{a.name}_{i}b_f{fr:03d}.png"))
                cam.data.clip_start = 0.01
    if xbot:
        for o in [o for o in bpy.data.objects if o.parent == xbot or o == xbot]:
            bpy.data.objects.remove(o, do_unlink=True)
    arms_mesh.data.materials.clear()
    for mat in own_mats:
        arms_mesh.data.materials.append(mat)

# ------------------------------------------------------------------ export
for a in [a for a in bpy.data.actions if a.name.startswith("MIXAMO_")]:
    bpy.data.actions.remove(a)
if bpy.context.object and bpy.context.object.mode != 'OBJECT':
    bpy.ops.object.mode_set(mode='OBJECT')
for o in bpy.data.objects:
    o.select_set(o in (rig, arms_mesh))
for o in [o for o in bpy.data.objects if o.type == 'MESH' and o is not arms_mesh]:
    bpy.data.objects.remove(o, do_unlink=True)
use_action(rig, bpy.data.actions[cfg["clips"][0]["name"]])
bpy.ops.export_scene.fbx(filepath=cfg["out"], use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                         path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
json.dump({"grip": "Grip_R/GripUp_R/GripFwd_R under Hand_R", "clips": report}, open(cfg["report"], "w"), indent=1)
print(f"EXPORTED {cfg['out']} with {len(report)} clips")
