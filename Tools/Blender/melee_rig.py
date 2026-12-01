# Shared rig code for the rework-2 melee and fists clips (WPN008, WPN009): Cransh's gloved FPS pistol arms (the same
# arms the guns use, CC BY 4.0), posed frame by frame from authored targets in the rig's camera space and baked to FBX.
#
# Every frame of every clip is solved here, not interpolated by Blender, so the rules hold on every frame:
#   - a bare fist keeps its wrist straight: the hand is turned so its own axis lies along the forearm (the wrist bend
#     Unity's importer measures, the bind pose's forearm carried by the hand, reads 0), only its roll is free;
#   - a hand round a handle takes its turn from the weapon (handle and edge directions), and its elbow goes to the
#     point of its reach circle where the forearm lines up best with that hand (the wrist as straight as it can be);
#   - elbows stay down and out, and move smoothly from frame to frame (no flips between two solutions);
#   - the forearm's roll is shared along its twist bones (a hand turned on an unturned forearm twists the skin to a stalk).
# Camera space: (right, forward, up) from the rig's Head_Cam, metres; the game's view is 68 degrees tall.
import bpy, math, os, re
from mathutils import Vector, Matrix, Quaternion

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FPS = 30
SIDES = ("R", "L")


def absp(p):
    return p if not p or os.path.isabs(p) else os.path.join(ROOT, p)


def V(x):
    return Vector(x)


def nrm(v):
    v = Vector(v)
    return v.normalized() if v.length > 1e-9 else v


def use_action(obj, act):
    obj.animation_data_create()
    obj.animation_data.action = act
    try:
        obj.animation_data.action_slot = act.slots[0]
    except Exception:
        pass


# ------------------------------------------------------------------ easing and keyed tracks
def ease(kind, t):
    t = max(0.0, min(1.0, t))
    if kind == "lin":
        return t
    if kind == "in":                      # accelerates (a blow driving into its target)
        return t * t * t
    if kind == "in2":
        return t * t
    if kind == "out":                     # decelerates (a recovery settling)
        return 1.0 - (1.0 - t) ** 3
    if kind == "out2":
        return 1.0 - (1.0 - t) ** 2
    return t * t * (3.0 - 2.0 * t)        # smooth in and out


class Track:
    """Keys (frame, value, ease into this key). Values: Vector or Quaternion or float. Positions use Catmull-Rom
    through the keys (eased per segment), rotations slerp."""

    def __init__(self, keys, loop_len=None):
        self.keys = sorted(keys, key=lambda k: k[0])
        self.loop = loop_len

    def at(self, f):
        ks = self.keys
        if self.loop:
            f = f % self.loop
        if f <= ks[0][0] and not self.loop:
            return ks[0][1]
        if f >= ks[-1][0] and not self.loop:
            return ks[-1][1]
        n = len(ks)
        for i in range(n):
            a = ks[i]
            b = ks[(i + 1) % n] if self.loop else ks[min(i + 1, n - 1)]
            fa, fb = a[0], b[0]
            if self.loop and i == n - 1:
                fb = ks[0][0] + self.loop
            if fa <= f <= fb or (self.loop and i == n - 1 and f >= fa):
                t = (f - fa) / max(1e-6, fb - fa)
                t = ease(b[2] if len(b) > 2 else "smooth", t)
                va, vb = a[1], b[1]
                if isinstance(va, Quaternion):
                    return va.slerp(vb, t)
                if isinstance(va, (int, float)):
                    return va + (vb - va) * t
                # Catmull-Rom tangents from the neighbours, softened (0.5: no overshoot on short segments)
                p0 = ks[(i - 1) % n][1] if (self.loop or i > 0) else va
                p3 = ks[(i + 2) % n][1] if (self.loop or i + 2 < n) else vb
                m1 = (vb - p0) * 0.5 * 0.6
                m2 = (p3 - va) * 0.5 * 0.6
                t2, t3 = t * t, t * t * t
                return (2 * t3 - 3 * t2 + 1) * va + (t3 - 2 * t2 + t) * m1 + (-2 * t3 + 3 * t2) * vb + (t3 - t2) * m2
        return ks[-1][1]


def seg_line_dist(a, b, p, u, n=8):
    """The least distance from the segment a-b to the line through p along unit u (sampled along the segment)."""
    best = 9.0
    for k in range(n + 1):
        q = a.lerp(b, k / n) - p
        best = min(best, (q - u * q.dot(u)).length)
    return best


def seg_point_dist(a, b, q):
    ab = b - a
    t = max(0.0, min(1.0, (q - a).dot(ab) / max(1e-12, ab.dot(ab))))
    return (a + ab * t - q).length


def seg_seg_dist(a, b, c, d, n=6):
    """The least distance between two segments (sampled along the first)."""
    return min(seg_point_dist(c, d, a.lerp(b, k / n)) for k in range(n + 1))


def frame_q(x, z):
    """A rotation whose columns are x, (z x x), z: x the main axis, z the second (made square to x)."""
    x = nrm(x)
    z = nrm(V(z) - x * x.dot(V(z)))
    y = z.cross(x)
    return Matrix((x, y, z)).transposed().to_quaternion()


# ------------------------------------------------------------------ the rig
class Rig:
    def __init__(self, rig_path, handle_radius=None):
        """handle_radius (metres): rework 3 power grip. The handle's axis is moved from the pistol grip's middle to
        where a hand closes round a round handle of this radius (against the palm, the fingers wrapped round it)."""
        self.handle_radius = handle_radius
        bpy.ops.wm.read_factory_settings(use_empty=True)
        sc = bpy.context.scene
        sc.render.fps = FPS
        bpy.ops.import_scene.fbx(filepath=absp(rig_path))
        # the FBX importer takes the file's frame rate (the package is 60): the first export came out at half length
        # in Unity (an 8 s idle read 3.98 s and every hit time was off by two)
        sc.render.fps, sc.render.fps_base = FPS, 1.0
        self.sc = sc
        self.rig = rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
        self.arms = next(o for o in bpy.data.objects if o.type == 'MESH' and any(m and m.name.startswith("arms") for m in o.data.materials))
        rig.data.pose_position = 'POSE'
        self.W = rig.matrix_world.copy()
        self.Wr = self.W.to_3x3().normalized()
        self.pb = rig.pose.bones
        for p in self.pb:
            p.rotation_mode = 'QUATERNION'
        self.bones = rig.data.bones
        self.cam = self.rest("Head_Cam")
        self.B = Matrix((V((-1, 0, 0)), V((0, -1, 0)), V((0, 0, 1)))).transposed()   # columns: right, forward, up
        self.fingers_cache = {}
        self._idle_and_grip()
        if handle_radius:
            self._regrip(handle_radius)
        self._remove_gun_and_add_markers()
        self._ik()
        self._rest_frames()

    # -- spaces
    def rest(self, n):
        return self.W @ self.bones[n].head_local

    def wpos(self, n):
        return self.W @ self.pb[n].head

    def c2w(self, v):            # camera vector -> world vector
        return self.B @ V(v)

    def cpt(self, v):            # camera point -> world point
        return self.cam + self.B @ V(v)

    def w2c(self, p):            # world point -> camera point
        d = p - self.cam
        return V((d.dot(self.B.col[0]), d.dot(self.B.col[1]), d.dot(self.B.col[2])))

    def update(self):
        bpy.context.view_layer.update()

    # -- the pistol idle: finger grips and the handle's axis from the magazine (as fp_melee_retarget measured it)
    def _idle_and_grip(self):
        rig, pb, sc = self.rig, self.pb, self.sc
        idle = next(a for a in bpy.data.actions if a.name.endswith("FPS_Pistol_Idle"))
        use_action(rig, idle)
        sc.frame_set(1)
        self.update()
        self.FINGERS = [b.name for b in self.bones if re.match(r"Bone_[LR]\.0(0[4-9]|1[0-9]|2[0-2])$", b.name)]
        self.idle_basis = {p.name: p.matrix_basis.copy() for p in pb}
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
        axis = V((0, 0, 1))
        for _ in range(50):
            axis = (cov @ axis).normalized()
        if axis.z < 0:
            axis = -axis
        body = self.W @ pb["PBody"].matrix
        bore = (body.to_3x3() @ V((0.015, 0.277, 0.961))).normalized()
        fwd_g = (bore - axis * bore.dot(axis)).normalized()
        top = max(mp, key=lambda q: (q - c).dot(axis))
        grip_c = c + axis * ((top - c).dot(axis) * 0.35)
        hand_m = self.W @ pb["Hand_R"].matrix
        self.grip_local = {"R": {n: hand_m.inverted() @ p for n, p in (("Grip", grip_c), ("GripUp", grip_c + axis * 0.10), ("GripFwd", grip_c + fwd_g * 0.10))}}

    def _remove_gun_and_add_markers(self):
        for o in [o for o in bpy.data.objects if o.type == 'MESH' and o is not self.arms]:
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.context.view_layer.objects.active = self.rig
        bpy.ops.object.mode_set(mode='EDIT')
        eb = self.rig.data.edit_bones
        Wi = self.W.inverted()
        rest_R = eb["Hand_R"].matrix.copy()
        rest_L = eb["Hand_L"].matrix.copy()
        mirror_x = self.cam.x
        self.grip_local["L"] = {}
        for n, local in self.grip_local["R"].items():
            p = rest_R @ local                                    # armature space, rest
            b = eb.new(f"{n}_R")
            b.head, b.tail, b.parent, b.use_deform = p, p + V((0, 0, 0.02)), eb["Hand_R"], False
            # the left hand's markers: the right ones mirrored across the rig's middle (the rest arms are mirror images)
            pw = self.W @ p
            pm = Wi @ V((2 * mirror_x - pw.x, pw.y, pw.z))
            self.grip_local["L"][n] = rest_L.inverted() @ pm
            b = eb.new(f"{n}_L")
            b.head, b.tail, b.parent, b.use_deform = pm, pm + V((0, 0, 0.02)), eb["Hand_L"], False
        bpy.ops.object.mode_set(mode='POSE')
        self.pb = self.rig.pose.bones
        for p in self.pb:
            p.rotation_mode = 'QUATERNION'

    def _ik(self):
        pb = self.pb
        for s in SIDES:
            for t in ("BoneTwist_01", "BoneTwist_02", "BoneTwist_03"):
                b = pb[f"{t}.{s}"]
                b.lock_ik_x = b.lock_ik_y = b.lock_ik_z = True
            ik = pb[f"BoneTwist_01.{s}"].constraints.new('IK')
            ik.target = self.rig
            ik.subtarget = f"IK_Hand_Cntrl_{s}"
            ik.use_tail = True
            ik.chain_count = 5
            ik.pole_target = self.rig
            ik.pole_subtarget = f"IK_PoleTrgt_{s}"
        idle = next(a for a in bpy.data.actions if a.name.endswith("FPS_Pistol_Idle"))
        use_action(self.rig, idle)
        self.sc.frame_set(1)
        for s in SIDES:
            pb[f"BoneTwist_01.{s}"].constraints[0].mute = True
        self.update()
        elbow_true = {s: self.wpos(f"Forearm_{s}") for s in SIDES}
        for s in SIDES:
            ik = pb[f"BoneTwist_01.{s}"].constraints[0]
            ik.mute = False
            best = None
            for deg in range(-180, 180, 2):
                ik.pole_angle = math.radians(deg)
                self.update()
                err = (self.wpos(f"Forearm_{s}") - elbow_true[s]).length
                if best is None or err < best[1]:
                    best = (deg, err)
            ik.pole_angle = math.radians(best[0])
            print(f"POLE {s}: {best[0]} deg, elbow {best[1] * 100:.1f} cm from the idle's")
        self.idle_act = idle

    def _rest_frames(self):
        b = self.bones
        W3 = self.Wr
        self.TW_REST = {s: b[f"BoneTwist_01.{s}"].matrix_local.to_3x3().normalized().inverted() @ b[f"Hand_{s}"].matrix_local.to_3x3().normalized() for s in SIDES}
        self.hand_rest_rel = {s: b[f"IK_Hand_Cntrl_{s}"].matrix_local.inverted() @ b[f"Hand_{s}"].matrix_local for s in SIDES}
        self.n_local, self.palm_local, self.len_up, self.len_fore, self.shoulder0 = {}, {}, {}, {}, {}
        for s in SIDES:
            Rh = (W3 @ b[f"Hand_{s}"].matrix_local.to_3x3().normalized())
            hand, fore = self.rest(f"Hand_{s}"), self.rest(f"Forearm_{s}")
            n_w = (hand - fore).normalized()                       # the bind pose's forearm: a straight wrist
            self.n_local[s] = Rh.inverted() @ n_w
            # the palm: square to the hand's axis, on the thumb's side of the knuckle line
            x = (self.rest(f"Bone_{s}.009") - hand).normalized()
            y = self.rest(f"Bone_{s}.005") - self.rest(f"Bone_{s}.017")
            y = (y - x * y.dot(x)).normalized()
            z = x.cross(y)
            knuck = (self.rest(f"Bone_{s}.005") + self.rest(f"Bone_{s}.017")) * 0.5
            if z.dot(self.rest(f"Bone_{s}.021") - knuck) < 0:
                z = -z
            self.palm_local[s] = Rh.inverted() @ z
            self.len_up[s] = (self.rest(f"Forearm_{s}") - self.rest(f"UpArm_{s}")).length
            self.len_fore[s] = (self.W @ b[f"BoneTwist_01.{s}"].tail_local - self.rest(f"Forearm_{s}")).length
            self.shoulder0[s] = self.rest(f"UpArm_{s}")
            print(f"ARM {s}: upper {self.len_up[s]:.3f} m, forearm {self.len_fore[s]:.3f} m, shoulder at {tuple(round(v, 3) for v in self.w2c(self.shoulder0[s]))}")
        # grip frames in each hand's own space (hand bone armature frame)
        self.Lm = {}
        for s in SIDES:
            g = self.grip_local[s]
            u = (g["GripUp"] - g["Grip"]).normalized()
            f = g["GripFwd"] - g["Grip"]
            f = (f - u * f.dot(u)).normalized()
            self.Lm[s] = Matrix((u, f, u.cross(f))).transposed()

    # ------------------------------------------------------------------ fingers
    def _flex(self, side, name, deg):
        b = self.bones[name]
        head = self.rest(name)
        child = b.children[0] if b.children else None
        tip = (self.W @ child.head_local) if child else (self.W @ b.tail_local)
        d = (tip - head).normalized()
        L = self.rest(f"Bone_{side}.005") - self.rest(f"Bone_{side}.017")
        a = (L - d * L.dot(d)).normalized()
        knuckles = (self.rest(f"Bone_{side}.005") + self.rest(f"Bone_{side}.017")) * 0.5
        palm = self.rest(f"Bone_{side}.021") - knuckles
        palm = palm - d * palm.dot(d) - a * palm.dot(a)
        if a.cross(d).dot(palm) < 0:
            a = -a
        a_local = (self.Wr @ b.matrix_local.to_3x3().normalized()).inverted() @ a
        return Matrix.Rotation(math.radians(deg), 4, a_local.normalized())

    def _thumb(self, side, name, deg):
        b = self.bones[name]
        head = self.rest(name)
        child = b.children[0] if b.children else None
        tip = (self.W @ child.head_local) if child else (self.W @ b.tail_local)
        d = (tip - head).normalized()
        x = (self.rest(f"Bone_{side}.009") - self.rest(f"Hand_{side}")).normalized()
        a = (x - d * x.dot(d)).normalized()
        to_pinky = self.rest(f"Bone_{side}.017") - self.rest(f"Bone_{side}.005")
        if a.cross(d).dot(to_pinky) < 0:
            a = -a
        a_local = (self.Wr @ b.matrix_local.to_3x3().normalized()).inverted() @ a
        return Matrix.Rotation(math.radians(deg), 4, a_local.normalized())

    def fingers(self, side, mode):
        """'grip' (the pistol's grip, round a handle), 'fist:<k>' (k 90 = a tight fist, 0 = flat), 'relaxed',
        'wrap' (rework 3: closed round the handle the Grip markers carry, solved against the glove's own geometry),
        'fist' (rework 3: an anatomical fist solved against the palm, the thumb across the index and middle fingers)."""
        key = (side, mode)
        if key in self.fingers_cache:
            return self.fingers_cache[key]
        if mode in ("wrap", "fist") or mode.startswith("fist2:"):
            out = self.solved_fingers(side, mode)
            self.fingers_cache[key] = out
            return out
        out = {}
        for n in [f for f in self.FINGERS if f.startswith(f"Bone_{side}.")]:
            num = int(n.split(".")[1])
            meta, thumb = num in (4, 8, 12, 16), num >= 20
            if mode == "grip":
                out[n] = self.idle_basis[n]
                continue
            k = float(mode.split(":")[1]) / 90.0 if ":" in mode else 0.25
            if thumb:
                out[n] = self._thumb(side, n, {20: 30, 21: 40, 22: 35}[num] * k)
            elif meta:
                out[n] = self._flex(side, n, 8 * k)
            else:
                joint = (num - 4) % 4
                # the little and ring fingers curl a little more than the index (a real fist's cascade)
                extra = {1: 1.0, 2: 1.03, 3: 1.06, 4: 1.1}[(num - 4) // 4 + 1] if num < 20 else 1.0
                out[n] = self._flex(side, n, {1: 85, 2: 95, 3: 60}[joint] * k * extra)
        self.fingers_cache[key] = out
        return out

    # ------------------------------------------------------------------ the hand's own geometry (rework 3, WPN012)
    # Ninth playtest: "the bat is not held in the hand, it sits in front of the fingers (every melee weapon)" and "the
    # hands look as if they have no fingers, the fingers sit too far in". Both were finger poses set by angle alone
    # (a closed fist of fixed degrees) with nothing to stop a finger: round a handle the fingers closed through it, and
    # in a fist they sank into the palm. Here every finger closes as a real one does, until it meets something: the
    # handle (a cylinder on the Grip markers' axis) or the palm (the glove's own vertices), each finger bone carrying
    # the glove's measured radius round it.
    FINGER_CHAINS = (("index", (4, 5, 6, 7)), ("middle", (8, 9, 10, 11)), ("ring", (12, 13, 14, 15)), ("little", (16, 17, 18, 19)))
    THUMB = (20, 21, 22)
    # how much of a finger's measured palmar glove a grip presses flat (the measure takes the glove's 92nd percentile,
    # its seams and the webbing; at 0.9 the fingers stopped a centimetre short and the hand read as half open)
    GLOVE_K = 0.7

    def hand_geo(self, s):
        """The glove's rest geometry of one hand: the palm's points (vertices that follow the hand or a metacarpal
        bone most) and each finger bone's radius (the median distance of its own vertices from its line)."""
        key = ("geo", s)
        if key in self.fingers_cache:
            return self.fingers_cache[key]
        arms = self.arms
        gi = {g.index: g.name for g in arms.vertex_groups}
        Mw = arms.matrix_world
        metas = {f"Bone_{s}.{m:03d}" for m in (4, 8, 12, 16)}
        palm, per = [], {}
        for v in arms.data.vertices:
            best = None
            for g in v.groups:
                n = gi.get(g.group)
                if n and (best is None or g.weight > best[1]):
                    best = (n, g.weight)
            if not best:
                continue
            p = Mw @ v.co
            if best[0] == f"Hand_{s}" or best[0] in metas:
                palm.append(p)
            elif best[0].startswith(f"Bone_{s}."):
                per.setdefault(best[0], []).append(p)
        # the palm's normal (as _rest_frames: square to the hand's axis, on the thumb's side of the knuckle line)
        hand = self.rest(f"Hand_{s}")
        x = (self.rest(f"Bone_{s}.009") - hand).normalized()
        y = self.rest(f"Bone_{s}.005") - self.rest(f"Bone_{s}.017")
        y = (y - x * y.dot(x)).normalized()
        z = x.cross(y)
        knuck = (self.rest(f"Bone_{s}.005") + self.rest(f"Bone_{s}.017")) * 0.5
        if z.dot(self.rest(f"Bone_{s}.021") - knuck) < 0:
            z = -z
        # each finger bone's glove: how far its palmar surface lies from the bone's line (the side that meets a handle
        # or the palm), measured on its middle stretch. The median distance all round read 1.7-2.0 cm: the bones run
        # near the back of the glove's fingers, so a round radius stopped every finger a centimetre short.
        rad, thick = {}, {}
        for n, pts in per.items():
            a, b = self.rest(n), self.W @ self.bones[n].tail_local
            d = (b - a).normalized()
            L = (b - a).length
            # the bone's own palmar side: where its bend (about its anatomical axis, signed towards the palm) moves
            # it (the rest pose's fingers are curled, so the palm's normal is not the finger's palmar side)
            num = int(n.split(".")[1])
            if num >= 20:
                ax = (x - d * x.dot(d)).normalized()
                if ax.cross(d).dot(self.rest(f"Bone_{s}.017") - self.rest(f"Bone_{s}.005")) < 0:
                    ax = -ax
            else:
                Lk = self.rest(f"Bone_{s}.005") - self.rest(f"Bone_{s}.017")
                ax = (Lk - d * Lk.dot(d)).normalized()
                pal0 = self.rest(f"Bone_{s}.021") - knuck
                pal0 = pal0 - d * pal0.dot(d) - ax * pal0.dot(ax)
                if ax.cross(d).dot(pal0) < 0:
                    ax = -ax
            zb = ax.cross(d).normalized()
            pal, dor, lat = [], [], []
            for p in pts:
                t = (p - a).dot(d)
                if not (0.15 * L <= t <= 0.85 * L):
                    continue
                o = (p - a) - d * t
                pal.append(o.dot(zb))
                dor.append(-o.dot(zb))
                lat.append(abs(o.dot(ax)))
            if len(pal) < 4:
                ds = sorted(seg_point_dist(a, b, p) for p in pts)
                rad[n] = ds[len(ds) // 2] if ds else 0.009
                thick[n] = (rad[n], rad[n], rad[n])
                continue
            q = lambda arr: sorted(arr)[int(len(arr) * 0.92)]
            thick[n] = (q(pal), q(dor), q(lat))
            rad[n] = q(pal)
        # the palm's own face (not the knuckles' tops): palm points on the palm's side of the line wrist - knuckles
        palmar = [p for p in palm if ((p - hand) - x * (p - hand).dot(x)).dot(z) > 0.0]
        geo = {"palm": palm, "palmar": palmar, "rad": rad, "thick": thick, "palmN": z}
        self.fingers_cache[key] = geo
        print(f"HAND {s}: {len(palm)} palm vertices; finger glove off the bone (palmar/dorsal/side cm) " +
              ", ".join(f"{n[-3:]} {t[0] * 100:.2f}/{t[1] * 100:.2f}/{t[2] * 100:.2f}" for n, t in sorted(thick.items())))
        return geo

    def chain_points(self, s, names, bases):
        """Rest-pose world points of a chain of bones (each the child of the one before; the first's parent at rest)
        turned by the basis matrices: every bone's head, then the last one's tip."""
        b = self.bones
        Mp = b[names[0]].parent.matrix_local.copy()
        pts = []
        for n, B in zip(names, bases):
            bone = b[n]
            Mp = Mp @ (bone.parent.matrix_local.inverted() @ bone.matrix_local) @ B
            pts.append(self.W @ Mp.translation)
        pts.append(self.W @ (Mp @ V((0, b[names[-1]].length, 0))))
        return pts

    def _thumb2(self, s, name, flex, abd):
        """The thumb turned across the palm (flex, as _thumb) and along it (abd, + towards the fingertips)."""
        F = self._thumb(s, name, flex)
        if not abd:
            return F
        b = self.bones[name]
        head = self.rest(name)
        child = b.children[0] if b.children else None
        tip = (self.W @ child.head_local) if child else (self.W @ b.tail_local)
        d = (tip - head).normalized()
        x = (self.rest(f"Bone_{s}.009") - self.rest(f"Hand_{s}")).normalized()
        a = (x - d * x.dot(d)).normalized()
        e = d.cross(a).normalized()
        if (Matrix.Rotation(0.1, 3, e) @ d).dot(x) < d.dot(x):
            e = -e
        e_local = (self.Wr @ b.matrix_local.to_3x3().normalized()).inverted() @ e
        return F @ Matrix.Rotation(math.radians(abd), 4, e_local.normalized())

    def _finger_names(self, s, nums):
        return [f"Bone_{s}.{n:03d}" for n in nums]

    def close_fingers(self, s, touches, meta=(0.0, 0.0, 3.0, 6.0), start=(0.0, 0.0, 0.0), vel=(1.0, 1.1, 0.8),
                      amax=(95.0, 110.0, 85.0)):
        """Closes each finger as a hand closes on something: the knuckle, middle and end joints turn together (vel
        degrees a step) and once a segment touches (touches(link index, a, b, glove radius) is True) the joints
        before it stop for good. Returns {finger: [mcp, pip, dip, started clear]}."""
        geo = self.hand_geo(s)
        out = {}
        for k, (fname, nums) in enumerate(self.FINGER_CHAINS):
            names = self._finger_names(s, nums)
            mb = self._flex(s, names[0], meta[k])
            rads = [geo["rad"].get(n, 0.008) for n in names[1:]]

            def hit(a):
                pts = self.chain_points(s, names, [mb] + [self._flex(s, names[j + 1], a[j]) for j in range(3)])
                for j in range(3):
                    if touches(j, pts[j + 1], pts[j + 2], rads[j]):
                        return j
                return None
            ang = list(start)
            clear = hit(ang) is None
            frozen = [False, False, False]
            for _ in range(500):
                if all(frozen):
                    break
                trial = [min(amax[j], ang[j] + (0.0 if frozen[j] else vel[j])) for j in range(3)]
                if trial == ang:
                    break
                h = hit(trial)
                if h is None:
                    ang = trial
                    continue
                for j in range(h + 1):
                    frozen[j] = True
            out[fname] = [round(ang[0], 1), round(ang[1], 1), round(ang[2], 1), clear]
        return out

    def finger_points(self, s, angles, meta=(0.0, 0.0, 3.0, 6.0)):
        """{finger: [meta head, MCP, PIP, DIP, tip]} for the given angles (rest-pose world)."""
        out = {}
        for k, (fname, nums) in enumerate(self.FINGER_CHAINS):
            names = self._finger_names(s, nums)
            a = angles[fname]
            out[fname] = self.chain_points(s, names, [self._flex(s, names[0], meta[k])] + [self._flex(s, names[j + 1], a[j]) for j in range(3)])
        return out

    def place_thumb(self, s, fpts, obstacle=None, handle=None):
        """The thumb closed over the index and middle fingers' middle segments (a fist's and a power grip's thumb):
        searched over its two base turns and two bends for its end segment to lie on the outside of those segments,
        touching them, without passing into any finger, the palm or the handle (obstacle(a, b, radius) -> depth)."""
        geo = self.hand_geo(s)
        names = self._finger_names(s, self.THUMB)
        tt = geo["thick"].get(names[2], (0.009, 0.009, 0.009))
        rt = (tt[0] + tt[1]) * 0.5
        segs = []
        for fname, pts in fpts.items():
            for j in range(1, 4):
                ft = geo["thick"].get(self._finger_names(s, dict(self.FINGER_CHAINS)[fname])[j], (0.008, 0.008, 0.008))
                # the thumb meets a finger's back (dorsal) or side; both measures carry seams and webbing, so a
                # contact is taken at 80% of them (at 100% the thumb could never reach its spot over the fingers)
                segs.append((pts[j], pts[j + 1], max(ft[1], ft[2] * 0.7) * 0.8, fname, j))
        hand_c = (self.rest(f"Hand_{s}") + (self.rest(f"Bone_{s}.005") + self.rest(f"Bone_{s}.017")) * 0.5) * 0.5
        mids = [(fpts[f][2] + fpts[f][3]) * 0.5 for f in ("index", "middle")]
        C = (mids[0] * 0.6 + mids[1] * 0.4)
        out_dir = (C - hand_c).normalized()
        rf = geo["thick"].get(f"Bone_{s}.010", (0.008, 0.008, 0.008))[1]
        T = C + out_dir * (rf + rt) * 0.85
        if handle is not None:
            # round a handle the fingers' middle segments lie on its far side, out of the thumb's reach (aimed at
            # them the search left the thumb straight, 6.6 cm short; aimed at the index's middle joint, 8.3 cm short):
            # the thumb closes over the handle the other way round from the fingers, its pad on the handle a quarter
            # turn round from the palm, level with the index finger's knuckle (a hammer grip's thumb)
            hp, hu, hr = handle
            meta = (self.rest(f"Hand_{s}") + (self.rest(f"Bone_{s}.005") + self.rest(f"Bone_{s}.017")) * 0.5) * 0.5
            d = meta - hp
            e0 = (d - hu * d.dot(hu)).normalized()
            k1 = fpts["index"][1] - hp
            k2 = fpts["index"][2] - hp
            # the fingers go round one way (from the knuckle to the middle joint); the thumb comes the other way
            sgn = 1.0 if (k1 - hu * k1.dot(hu)).cross(k2 - hu * k2.dot(hu)).dot(hu) > 0 else -1.0
            out_dir = Quaternion(hu, -sgn * math.radians(100)) @ e0
            T = hp + hu * k1.dot(hu) + out_dir * (hr + rt * 0.85)
        palm = geo["palm"][::4]

        def cost(q):
            pts = self.chain_points(s, names, [self._thumb2(s, names[0], q[0], q[1]), self._thumb2(s, names[1], q[2], q[3]), self._thumb(s, names[2], q[4])])
            pad = (pts[2] + pts[3]) * 0.5
            c = (pad - T).length * 100.0                                    # cm from the spot over the fingers
            c += 0.01 * abs(q[3]) + 0.005 * abs(q[1])                       # the least sideways turn that does it
            for j in (1, 2):
                a, b = pts[j], pts[j + 1]
                for (c0, c1, rr, _, _) in segs:
                    d = seg_seg_dist(a, b, c0, c1, 4)
                    if d < rr + rt * 0.75:
                        c += (rr + rt * 0.75 - d) * 100.0 * 40.0           # into a finger: 40 a cm
                if obstacle is not None:
                    c += obstacle(a, b, rt) * 100.0 * 40.0
            a, b = pts[2], pts[3]
            for p in palm:
                d = seg_point_dist(a, b, p)
                if d < rt * 0.8:
                    c += (rt * 0.8 - d) * 100.0 * 40.0
            return c, pts
        import random
        rnd = random.Random(7)
        lo, hi = (-20, -45, -10, -30, 0), (90, 45, 80, 30, 80)
        best = None
        for start in range(36):
            q = [rnd.uniform(lo[i], hi[i]) for i in range(5)] if start else [20.0, 0.0, 30.0, 0.0, 30.0]
            cur = (cost(q)[0], tuple(q))
            for step in (10.0, 5.0, 2.5, 1.0):
                improved = True
                while improved:
                    improved = False
                    for i in range(5):
                        for dlt in (-step, step):
                            q2 = list(cur[1])
                            q2[i] = max(lo[i], min(hi[i], q2[i] + dlt))
                            c2 = cost(q2)[0]
                            if c2 < cur[0] - 1e-6:
                                cur = (c2, tuple(q2))
                                improved = True
            if best is None or cur[0] < best[0]:
                best = cur
        c, pts = cost(best[1])
        pad = (pts[2] + pts[3]) * 0.5
        q = best[1]
        print(f"THUMB {s}: base {q[0]:.0f}/{q[1]:.0f}, middle {q[2]:.0f}/{q[3]:.0f}, end {q[4]:.0f} deg; its end segment {(pad - T).length * 100:.2f} cm from the spot over the index and middle fingers; cost {c:.2f}")
        return q

    def _regrip(self, r):
        """Moves the handle's axis (kept parallel to the pistol grip's) to where a power grip holds a round handle of
        radius r. The pistol grip's own axis ran through the middle of a 3 x 5 cm grip, 2.5 cm off the palm; a closed
        hand put round it curled its fingers through a round handle (ninth playtest: "the handle sits in front of the
        fingers"). Candidates touch the palm (no glove vertex inside the handle); each is scored by closing the fingers
        round it: the farther every finger wraps round the handle, with its tip back on the handle, the better. Along
        the handle, the grip point goes to the middle of the hand (between the index and little fingers' knuckles)."""
        s = "R"
        Mh = self.W @ self.bones["Hand_R"].matrix_local
        g = self.grip_local["R"]
        P0 = Mh @ g["Grip"]
        U = (Mh @ g["GripUp"] - P0).normalized()
        F = Mh @ g["GripFwd"] - P0
        F = (F - U * F.dot(U)).normalized()
        e2 = U.cross(F)
        palm = self.hand_geo(s)["palm"]
        rad = self.hand_geo(s)["rad"]

        def palm_min(p):
            best = 9.0
            for q in palm:
                d = q - p
                best = min(best, (d - U * d.dot(U)).length)
            return best
        # the knuckle line's middle, along the handle: the grip point's height on it
        k_mid = (self.rest("Bone_R.005") + self.rest("Bone_R.017")) * 0.5
        along = (k_mid - P0).dot(U)
        cands = []
        for i in range(-20, 21):
            for j in range(-20, 21):
                p = P0 + F * (i * 0.0025) + e2 * (j * 0.0025)
                d = palm_min(p)
                if r + 0.0005 <= d <= r + 0.0035:
                    cands.append(p)
        print(f"REGRIP: {len(cands)} axis places touch the palm (handle radius {r * 100:.1f} cm)")
        best = None
        for p in cands:
            def touches(j, a, b, rr, p=p):
                return seg_line_dist(a, b, p, U) < r + rr * self.GLOVE_K
            ang = self.close_fingers(s, touches)
            if not all(v[3] for v in ang.values()):
                continue
            pts = self.finger_points(s, ang)
            score, rep = 0.0, []
            for fname, pp in pts.items():
                # how far round the handle the finger goes, knuckle to tip, and how far its tip stays off the handle
                sweep, prev = 0.0, None
                for q in pp[1:]:
                    d = q - p
                    rv = (d - U * d.dot(U)).normalized()
                    if prev is not None:
                        sweep += math.degrees(math.atan2(prev.cross(rv).dot(U), prev.dot(rv)))
                    prev = rv
                d = pp[4] - p
                gap = (d - U * d.dot(U)).length - r - rad.get(f"Bone_R.{dict(self.FINGER_CHAINS)[fname][3]:03d}", 0.008)
                rep.append((fname, round(sweep), round(gap * 100, 2), ang[fname][:3]))
                score += min(abs(sweep), 270.0) - 40.0 * max(0.0, gap * 100.0)
            if best is None or score > best[0]:
                best = (score, p, rep)
        if best is None:
            print("REGRIP: no place lets every finger start clear of the handle; the pistol's axis is kept")
            return
        p = best[1] + U * along
        moved = (p - P0)
        print(f"REGRIP: the handle's axis moved {moved.length * 100:.2f} cm (along the handle {along * 100:.1f} cm to the knuckles' middle); "
              f"score {best[0]:.0f}; per finger (sweep deg, tip gap cm, angles): {best[2]}")
        Mi = Mh.inverted()
        for n in ("Grip", "GripUp", "GripFwd"):
            g[n] = Mi @ ((Mh @ g[n]) + moved)
        self.grip_axis_rest = (p, U, F, r)

    def solved_fingers(self, side, mode):
        """'wrap': the fingers closed round the handle on the Grip markers (radius from the rig's handle_radius),
        the thumb over the index and middle fingers. 'fist' / 'fist2:<mcp>': a fist, the knuckles bent mcp degrees
        (88 by default), the middle and end joints closed until the fingertips meet the palm, the thumb across the
        index and middle fingers' middle segments. The angles are solved on the right hand and used on both (the arms
        are mirror images, and every axis is signed the same way on both sides)."""
        s0 = "R"
        meta = (0.0, 0.0, 3.0, 6.0)
        if mode == "wrap":
            p, U, F, r = self.grip_axis_rest

            def touches(j, a, b, rr):
                return seg_line_dist(a, b, p, U) < r + rr * self.GLOVE_K

            def obstacle(a, b, rr):
                return max(0.0, r + rr * self.GLOVE_K - seg_line_dist(a, b, p, U, 6))
            ang = self.close_fingers(s0, touches, meta=meta)
        else:
            # an anatomical fist by its joint angles (a closing solve against the palm stopped every finger at once:
            # the glove's knuckle pads already touch the palm's points when the knuckles bend 90 degrees). Knuckles
            # (MCP) a little more towards the little finger (a fist's knuckle line curves), the middle joints past
            # square, the end joints curled so the pads rest on the palm, not inside it. Scaled by 'fist2:<k>'
            # (k percent: the sprint's looser fist).
            # turns about each joint's axis from the rest pose, whose fingers are already curled (17-26 degrees at the
            # knuckle, 12-38 at the middle joint, 28-40 at the end joint, measured between the bone lines). These give
            # bone-line bends of 88-95 / 102-107 / 62-66, a real fist's; the rework 2 fist (95, 99-109, 62-68 turned
            # on top of the rest curl) read 105-122 / 109-140 / 89-105: 300-354 degrees of curl in all against a real
            # fist's 255-265, the fingers folded into the palm (Tools/Blender/melee_grip_probe.py, unityAngles).
            fs = getattr(self, "fist_spec", None) or {"mcp": (69, 73, 75, 69), "pip": (90, 80, 68, 77), "dip": (37, 35, 26, 33)}
            k = float(mode.split(":")[1]) / 100.0 if ":" in mode else 1.0
            ang = {fname: [fs["mcp"][i] * k, fs["pip"][i] * k, fs["dip"][i] * k, True] for i, (fname, _) in enumerate(self.FINGER_CHAINS)}
            obstacle = None
            if k != 1.0:
                # a looser fist (the sprint, the inspect opening the hand): the full fist's thumb, scaled the same
                full = self.fingers(side, "fist")
                th = tuple(v * k for v in self.fist_thumb)
                return self._pose_out(side, mode, ang, th, meta)
        fpts = self.finger_points(s0, ang, meta)
        th = self.place_thumb(s0, fpts, obstacle, handle=(self.grip_axis_rest[0], self.grip_axis_rest[1], self.grip_axis_rest[3]) if mode == "wrap" else None)
        if mode == "fist":
            self.fist_thumb = th
        print(f"FINGERS {mode}: " + ", ".join(f"{f} {v[0]:.0f}/{v[1]:.0f}/{v[2]:.0f}" for f, v in ang.items()))
        self.solves = getattr(self, "solves", {})
        self.solves[mode] = {"fingers": {f: [round(x, 1) for x in v[:3]] for f, v in ang.items()}, "thumb": [round(x, 1) for x in th]}
        return self._pose_out(side, mode, ang, th, meta)

    def _pose_out(self, side, mode, ang, th, meta):
        """Basis matrices of both hands' fingers for solved angles; returns the asked side's and caches the other's."""
        per = {}
        for sd in SIDES:
            out = {}
            for k, (fname, nums) in enumerate(self.FINGER_CHAINS):
                names = self._finger_names(sd, nums)
                out[names[0]] = self._flex(sd, names[0], meta[k])
                for j in range(3):
                    out[names[j + 1]] = self._flex(sd, names[j + 1], ang[fname][j])
            tn = self._finger_names(sd, self.THUMB)
            out[tn[0]] = self._thumb2(sd, tn[0], th[0], th[1])
            out[tn[1]] = self._thumb2(sd, tn[1], th[2], th[3])
            out[tn[2]] = self._thumb(sd, tn[2], th[4])
            per[sd] = out
        # fingers() returns the requested side's bones; the other side's go straight into its cache
        other = "L" if side == "R" else "R"
        self.fingers_cache[(other, mode)] = per[other]
        return per[side]

    # ------------------------------------------------------------------ solving one frame
    def set_shoulder(self, s, delta_cam):
        """Moves the shoulder by delta (camera space) by moving its collar (not connected to the root, so it moves the
        whole arm). A body's shoulders sit 20 cm under its eyes; the rig's sit 5 cm under the camera so its arms are
        seen, which leaves no room to drop an elbow under a raised fist."""
        arm = self.pb[f"Arm_{s}"]
        arm.matrix_basis = self.idle_basis[f"Arm_{s}"]
        self.update()
        if V(delta_cam).length < 1e-6:
            return
        M = arm.matrix.copy()
        d_arm = self.W.inverted().to_3x3() @ self.c2w(delta_cam)
        arm.matrix = Matrix.Translation(M.translation + d_arm) @ M.to_3x3().to_4x4()
        self.update()

    def cocked(self, s, Rh, fdir, cock):
        """The straight hand turned about its palm's normal by cock degrees (radial deviation, positive: the head of
        a held weapon tips back towards the elbow, as in a wind-up; negative: it snaps through, as at the hit)."""
        if not cock:
            return Rh
        P = Rh @ self.palm_local[s]
        U0 = Rh @ self.Lm[s].col[0]
        sgn = 1.0
        if (Matrix.Rotation(math.radians(5), 3, P) @ U0).dot(-fdir) < U0.dot(-fdir):
            sgn = -1.0
        return Matrix.Rotation(math.radians(cock) * sgn, 3, P) @ Rh

    def straighten(self, s, palm_c, cock=0.0):
        """Second pass for a bare fist: the IK's elbow lands a little off the one asked for, so the hand is turned
        again onto the forearm the IK really made (the controller's turn doesn't move the IK)."""
        fdir = (self.wpos(f"Hand_{s}") - self.wpos(f"Forearm_{s}")).normalized()
        T = frame_q(fdir, self.c2w(palm_c)).to_matrix()
        Q = frame_q(self.n_local[s], self.palm_local[s]).to_matrix()
        Rh = self.cocked(s, T @ Q.inverted(), fdir, cock)
        Wp = self.wpos(f"Hand_{s}")
        hand_arm = Matrix.Translation(self.W.inverted() @ Wp) @ (self.Wr.inverted() @ Rh).to_4x4()
        self.pb[f"IK_Hand_Cntrl_{s}"].matrix = hand_arm @ self.hand_rest_rel[s].inverted()

    def elbow_circle(self, S, Wp, a, b):
        d = Wp - S
        dist = max(abs(a - b) + 1e-3, min(d.length, (a + b) * 0.999))
        u = d.normalized()
        x = (a * a - b * b + dist * dist) / (2 * dist)
        r = math.sqrt(max(0.0, a * a - x * x))
        c = S + u * x
        e1 = (self.c2w((0, 0, -1)) - u * self.c2w((0, 0, -1)).dot(u))
        if e1.length < 1e-6:
            e1 = self.c2w((1, 0, 0)) - u * self.c2w((1, 0, 0)).dot(u)
        e1 = e1.normalized()
        e2 = u.cross(e1)
        return c, r, e1, e2

    def lens_report(self):
        """The master plan's lens keep-out (GUN2) on the drawn mesh: the arms' evaluated vertices in camera space; the
        nearest one to the eye inside the 50-degree view widened by 0.02 m, and how many sit at 0 < depth < 0.10 m in
        it. Returns (nearest metres, count)."""
        dg = bpy.context.evaluated_depsgraph_get()
        ev = self.arms.evaluated_get(dg)
        me = ev.to_mesh()
        M = self.arms.matrix_world
        near, bad = 9.0, 0
        for v in me.vertices:
            d = self.w2c(M @ v.co)
            z = d.y
            if z <= 0.0:
                continue
            if abs(d.x) <= 0.829 * z + 0.02 and abs(d.z) <= 0.4663 * z + 0.02:
                near = min(near, d.length)
                if z < 0.10:
                    bad += 1
        ev.to_mesh_clear()
        return near, bad

    def solve_side(self, s, wrist_c, hand_dir_c=None, palm_c=None, grip=None, prev_theta=None, elbow_out=0.6, forearm_c=None, elbow_up=1.0, dry=False):
        """Places one arm. Fist: wrist_c (camera point), hand_dir_c (where the fist should point; the wrist is made
        straight, so the forearm's direction is used, chosen as close to it as the reach circle allows) and palm_c
        (which way the palm faces). Grip: grip = (point, handle up, edge forward) in camera space; the hand turns with
        the weapon and the elbow is put where the wrist is straightest. Returns the elbow angle on its circle."""
        pb = self.pb
        S = self.wpos(f"UpArm_{s}")
        a, b = self.len_up[s], self.len_fore[s]
        side_out = self.c2w((1, 0, 0) if s == "R" else (-1, 0, 0))
        down = self.c2w((0, 0, -1))
        if grip is not None:
            gp, gu, gf = grip
            U = nrm(self.c2w(gu))
            F = self.c2w(gf)
            F = nrm(F - U * F.dot(U))
            Rh = Matrix((U, F, U.cross(F))).transposed() @ self.Lm[s].inverted()       # hand bone rotation, world
            gl = self.grip_local[s]["Grip"]
            Wp = self.cpt(gp) - Rh @ (gl * self.W.to_scale()[0])
        else:
            Wp = self.cpt(wrist_c)
            Rh = None
        reach = Wp - S
        pulled = 0.0
        if reach.length > (a + b) * 0.97:
            pulled = reach.length - (a + b) * 0.97
            Wp = S + reach.normalized() * (a + b) * 0.97
        c, r, e1, e2 = self.elbow_circle(S, Wp, a, b)
        # where the forearm should point: a held weapon's own straight-wrist line, unless the clip asks for the elbow
        # of an uncocked wrist (the cock then shows as the wrist's bend)
        if forearm_c is not None:
            want = nrm(self.c2w(forearm_c))
        else:
            want = (Rh @ self.n_local[s]) if Rh is not None else nrm(self.c2w(hand_dir_c))
        best = None
        for i in range(180):
            th = i * 2 * math.pi / 180
            E = c + r * (math.cos(th) * e1 + math.sin(th) * e2)
            fdir = (Wp - E).normalized()
            bend = math.degrees(fdir.angle(want))
            # elbows down and out: a raised or tucked-in elbow is penalised, and so is a jump from the last frame
            up_pen = max(0.0, (E - S).dot(-down) + 0.02) * 400.0 * elbow_up     # a hook lifts the elbow on purpose
            in_pen = max(0.0, -(E - S).dot(side_out) * elbow_out) * 300.0
            cont = 0.0
            if prev_theta is not None:
                dth = abs((th - prev_theta + math.pi) % (2 * math.pi) - math.pi)
                cont = math.degrees(dth) * 0.35
            cost = bend + up_pen + in_pen + cont
            if best is None or cost < best[0]:
                best = (cost, th, E, fdir)
        if dry:                                            # only scoring a candidate grip (the bat's left hand)
            return best[0] + pulled * 2000.0, math.degrees(best[3].angle(want))
        _, th, E, fdir = best
        if Rh is None:
            # a straight wrist: the hand's own axis along the forearm, its palm turned towards palm_c
            P = self.c2w(palm_c)
            T = frame_q(fdir, P).to_matrix()
            Q = frame_q(self.n_local[s], self.palm_local[s]).to_matrix()
            Rh = T @ Q.inverted()
        hand_arm = Matrix.Translation(self.W.inverted() @ Wp) @ (self.Wr.inverted() @ Rh).to_4x4()
        pb[f"IK_Hand_Cntrl_{s}"].matrix = hand_arm @ self.hand_rest_rel[s].inverted()
        mid = (S + Wp) * 0.5
        pole = E + (E - mid).normalized() * 0.3
        pc = pb[f"IK_PoleTrgt_{s}"]
        pc.matrix = Matrix.Translation(self.W.inverted() @ pole) @ pc.matrix.to_3x3().to_4x4()
        pb[f"Hand_{s}"].matrix_basis = Matrix.Identity(4)
        self._want_elbow = getattr(self, "_want_elbow", {})
        self._want_elbow[s] = E
        self._pulled = getattr(self, "_pulled", {})
        self._pulled[s] = pulled
        return th

    def distribute_twist(self):
        pb = self.pb
        for s in SIDES:
            for i in (1, 2, 3):
                n = f"BoneTwist_0{i}.{s}"
                pb[n].matrix_basis = self.idle_basis[n]
        self.update()
        for s in SIDES:
            t1 = pb[f"BoneTwist_01.{s}"].matrix.to_3x3().normalized()
            h = pb[f"Hand_{s}"].matrix.to_3x3().normalized()
            q = (t1.inverted() @ h @ self.TW_REST[s].inverted()).to_quaternion()
            ang = 2.0 * math.atan2(q.y, q.w)
            ang = (ang + math.pi) % (2.0 * math.pi) - math.pi
            self.twist_max = getattr(self, "twist_max", {"R": 0.0, "L": 0.0})
            self.twist_max[s] = max(self.twist_max[s], abs(math.degrees(ang)))
            # chained, so 30% each puts 90% of the roll into the forearm and leaves 10% at the wrist (a quarter
            # each still pinched the glove's cuff when the inspect turned the hand 90 degrees)
            for i in (3, 2, 1):
                n = f"BoneTwist_0{i}.{s}"
                pb[n].matrix_basis = self.idle_basis[n] @ Quaternion((0.0, 1.0, 0.0), ang * 0.30).to_matrix().to_4x4()
        self.update()

    def wrist_bend(self, s):
        """The wrist's bend from straight, degrees, as Unity's importer measures it."""
        hand_rot = (self.W @ self.pb[f"Hand_{s}"].matrix).to_3x3().normalized()
        neutral = hand_rot @ self.n_local[s]
        actual = (self.wpos(f"Hand_{s}") - self.wpos(f"Forearm_{s}")).normalized()
        return math.degrees(neutral.angle(actual))

    def in_view(self, p_world, margin=0.0):
        d = self.w2c(p_world)
        f = d.y
        return f > 0.05 and abs(d.x) / f < 1.199 * (1 - margin) and abs(d.z) / f < 0.6745 * (1 - margin)

    def arm_near_lens(self, s):
        """The closest the arm's middle line comes to the camera inside the view's cone (metres; 9 when never inside)."""
        pts = [self.wpos(f"UpArm_{s}"), self.wpos(f"Forearm_{s}"), self.wpos(f"Hand_{s}")]
        best = 9.0
        for i in range(2):
            for k in range(11):
                p = pts[i].lerp(pts[i + 1], k / 10)
                d = self.w2c(p)
                if d.y > 0.02 and abs(d.x) / d.y < 1.3 and abs(d.z) / d.y < 0.8:
                    best = min(best, d.length)
        return best

    # ------------------------------------------------------------------ baking clips
    ARM = None

    def arm_chain(self):
        return [f"{b}_{s}" for s in SIDES for b in ("UpArm", "Forearm")] + [f"BoneTwist_0{i}.{s}" for s in SIDES for i in (1, 2, 3)]

    def bake(self, name, n_frames, pose_at, fingers_at, hit_frame=None, loop=False):
        """Bakes a clip: pose_at(f) -> {"R": {...}, "L": {...}, "shoulder": {"R": d, "L": d}} for frames 1..n_frames;
        fingers_at(f) -> {"R": mode, "L": mode}. Every frame is solved and keyed. Returns the clip's report."""
        rig, pb = self.rig, self.pb
        act = bpy.data.actions.new(name)
        use_action(rig, act)
        for p in pb:
            p.matrix_basis = Matrix.Identity(4)
        chain = self.arm_chain()
        for n in chain + ["Arm_R", "Arm_L"]:
            pb[n].matrix_basis = self.idle_basis[n]
        prev = {"R": None, "L": None}
        self._follow_roll = {}
        rep = {"name": name, "frames": n_frames, "length": (n_frames - (0 if loop else 1)) / FPS, "loop": loop,
               "hitFrame": hit_frame or 1, "hitTime": ((hit_frame or 1) - 1) / FPS,
               "wristR": [], "wristL": [], "elbowErr": 0.0, "pulled": 0.0, "nearLens": 9.0, "rightInView": 0, "leftInView": 0}
        for f in range(1, n_frames + 1):
            self.sc.frame_set(f)
            pose = pose_at(f - 1)
            sh = pose.get("shoulder", {})
            for s in SIDES:
                self.set_shoulder(s, sh.get(s, (0, 0, 0)))
            for s in SIDES:
                ps = pose[s]
                if "follow" in ps:
                    continue                                   # placed once the right hand's weapon is known
                if "grip" in ps:
                    prev[s] = self.solve_side(s, None, grip=(ps["grip"], ps["up"], ps["fwd"]), prev_theta=prev[s], elbow_out=ps.get("out", 0.6), forearm_c=ps.get("forearm"))
                else:
                    prev[s] = self.solve_side(s, ps["wrist"], hand_dir_c=ps["dir"], palm_c=ps["palm"], prev_theta=prev[s], elbow_out=ps.get("out", 0.6), elbow_up=ps.get("up", 1.0))
            self.update()
            for s in SIDES:
                if "grip" not in pose[s] and "follow" not in pose[s]:
                    self.straighten(s, pose[s]["palm"], pose[s].get("cock", 0.0))
            self.update()
            for s in SIDES:
                ps = pose[s]
                if "follow" in ps:
                    # the other hand on the same handle, this far further down it (the bat's two-handed grip)
                    g, gu, gf = self.wpos("Grip_R"), self.wpos("GripUp_R"), self.wpos("GripFwd_R")
                    U = (gu - g).normalized()
                    F = gf - g
                    F = (F - U * F.dot(U)).normalized()
                    to_c = lambda v: V((v.dot(self.B.col[0]), v.dot(self.B.col[1]), v.dot(self.B.col[2])))
                    # A hand can hold a round handle at any turn about it, with the palm either side, and a little
                    # higher or lower on it: the hold that leaves the straightest wrist is used (holding it exactly
                    # like the right hand bent the left wrist 80-100 degrees), kept close to the last frame's so the
                    # hand doesn't spin or slide on the handle.
                    pr = getattr(self, "_follow_roll", {}).get(s)
                    best = None
                    sp0 = ps["follow"]
                    for sp in (sp0 * 0.85, sp0, sp0 * 1.2):
                        gp = self.w2c(g - U * sp)
                        for flip in (1.0, -1.0):
                            for k in range(24):
                                ang = math.radians(k * 15.0)
                                F2 = Quaternion(U, ang) @ (F * flip)
                                cost, bend = self.solve_side(s, None, grip=(gp, to_c(U), to_c(F2)), prev_theta=prev[s], elbow_out=ps.get("out", 0.5), dry=True)
                                if pr is not None:
                                    d = abs((ang - pr[1] + math.pi) % (2 * math.pi) - math.pi)
                                    cost += math.degrees(d) * ps.get("rollStick", 0.2) + (0.0 if flip == pr[0] else 25.0) + abs(sp - pr[2]) * 300.0
                                if best is None or cost < best[0]:
                                    best = (cost, flip, ang, F2, bend, sp, gp)
                    self._follow_roll = getattr(self, "_follow_roll", {})
                    self._follow_roll[s] = (best[1], best[2], best[5])
                    prev[s] = self.solve_side(s, None, grip=(best[6], to_c(U), to_c(best[3])), prev_theta=prev[s], elbow_out=ps.get("out", 0.5))
                    self.update()
            for s, m in fingers_at(f - 1).items():
                for n2, mat in self.fingers(s, m).items():
                    pb[n2].matrix_basis = mat
            self.distribute_twist()
            for s in SIDES:
                rep["wrist" + s].append(round(self.wrist_bend(s), 2))
                rep["elbowErr"] = max(rep["elbowErr"], (self.wpos(f"Forearm_{s}") - self._want_elbow[s]).length)
                rep["pulled"] = max(rep["pulled"], self._pulled[s])
                rep["nearLens"] = min(rep["nearLens"], self.arm_near_lens(s))
            # the hand counts as seen when its middle knuckle is (the wrist joint sits 15 cm behind it, often under the frame)
            if f % 2 == 1:
                ln, lb = self.lens_report()
                rep["lensNearest"] = round(min(rep.get("lensNearest", 9.0), ln), 3)
                rep["lensTooClose"] = rep.get("lensTooClose", 0) + lb
            rep["rightInView"] += 1 if self.in_view(self.wpos("Bone_R.009")) else 0
            rep["leftInView"] += 1 if self.in_view(self.wpos("Bone_L.009")) else 0
            for s in SIDES:
                for bn in (f"IK_Hand_Cntrl_{s}", f"IK_PoleTrgt_{s}"):
                    pb[bn].keyframe_insert("location", frame=f)
                    pb[bn].keyframe_insert("rotation_quaternion", frame=f)
                pb[f"Hand_{s}"].keyframe_insert("rotation_quaternion", frame=f)
                pb[f"Arm_{s}"].keyframe_insert("rotation_quaternion", frame=f)
                pb[f"Arm_{s}"].keyframe_insert("location", frame=f)
            for n2 in self.FINGERS:
                pb[n2].keyframe_insert("rotation_quaternion", frame=f)
            for n2 in chain:
                pb[n2].keyframe_insert("rotation_quaternion", frame=f)
        rep["twistR"], rep["twistL"] = round(self.twist_max["R"], 1), round(self.twist_max["L"], 1)
        self.twist_max = {"R": 0.0, "L": 0.0}
        print(f"TWIST {name}: the hand rolls up to {rep['twistR']} (R) and {rep['twistL']} (L) deg against the rest pose's forearm")
        rep["rightInView"] = round(rep["rightInView"] / n_frames, 2)
        rep["leftInView"] = round(rep["leftInView"] / n_frames, 2)
        rep["wristMaxR"], rep["wristMaxL"] = max(rep["wristR"]), max(rep["wristL"])
        rep["elbowErr"] = round(rep["elbowErr"] * 100, 2)
        rep["pulled"] = round(rep["pulled"] * 100, 1)
        rep["nearLens"] = round(rep["nearLens"], 3)
        if n_frames <= 40:
            print(f"WRISTS {name}: R {[round(b) for b in rep['wristR']]} L {[round(b) for b in rep['wristL']]}")
        print(f"LENS {name}: nearest arm vertex in the widened 50-degree view {rep.get('lensNearest', 9.0)} m; vertices at depth under 0.10 m in it: {rep.get('lensTooClose', 0)}")
        print(f"CLIP {name}: {n_frames} frames; wrist bend max R {rep['wristMaxR']:.1f} L {rep['wristMaxL']:.1f} deg; elbow error up to {rep['elbowErr']} cm; "
              f"pulled in up to {rep['pulled']} cm; arm nearest the lens in view {rep['nearLens']} m; hands in view R {rep['rightInView']:.0%} L {rep['leftInView']:.0%}")
        return rep

    # ------------------------------------------------------------------ review renders and export
    def renders(self, folder, clips, props=None, every=None, fov=68.0, aim=None):
        """aim (camera-space point) with a narrow fov: the same eye, looking at one hand, magnified (rework 3: the
        hands are judged at the size the owner sees them on a 1080p screen, not in a 960-pixel frame)."""
        """Grey workbench renders through the game's 68-degree camera at the listed frames of each clip."""
        os.makedirs(folder, exist_ok=True)
        sc = self.sc
        own = list(self.arms.data.materials)
        tex_dir = absp("SourceAssets/Sketchfab/ccransh_Pistol_fbx/textures")
        m = bpy.data.materials.new("glove")
        m.use_nodes = True
        nt = m.node_tree
        bsdf = nt.nodes["Principled BSDF"]
        if os.path.exists(os.path.join(tex_dir, "armColor.png")):
            # the glove as the game shows it: its colour and normal maps (EEVEE, a sun and a grey sky)
            col = nt.nodes.new("ShaderNodeTexImage")
            col.image = bpy.data.images.load(os.path.join(tex_dir, "armColor.png"))
            nt.links.new(col.outputs["Color"], bsdf.inputs["Base Color"])
            nm = nt.nodes.new("ShaderNodeTexImage")
            nm.image = bpy.data.images.load(os.path.join(tex_dir, "armNormal.png"))
            nm.image.colorspace_settings.name = "Non-Color"
            nmap = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(nm.outputs["Color"], nmap.inputs["Color"])
            nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
            bsdf.inputs["Roughness"].default_value = 0.55
        self.arms.data.materials.clear()
        self.arms.data.materials.append(m)
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
        cam.data.lens_unit = 'FOV'
        cam.data.sensor_fit = 'VERTICAL'
        cam.data.angle = math.radians(fov)
        cam.data.clip_start = 0.01
        sc.collection.objects.link(cam)
        sc.camera = cam
        sc.render.engine = 'BLENDER_EEVEE'
        world = bpy.data.worlds.new("w")
        sc.world = world
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.58, 0.63, 1)
        world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
        sun.data.energy = 2.5
        sun.rotation_euler = (math.radians(40), math.radians(-25), math.radians(20))
        sc.collection.objects.link(sun)
        sc.render.resolution_x, sc.render.resolution_y = 960, 540
        cam.location = self.cam
        look = self.c2w(aim).normalized() if aim else V((0, -1, 0))
        cam.rotation_euler = look.to_track_quat('-Z', 'Y').to_euler()
        made = []
        for name, frames in clips:
            act = bpy.data.actions[name]
            use_action(self.rig, act)
            for fr in frames:
                sc.frame_set(fr)
                if props:
                    props(fr)
                path = os.path.join(folder, f"{name}_f{fr:03d}.png")
                sc.render.filepath = path
                bpy.ops.render.render(write_still=True)
                made.append(path)
        self.arms.data.materials.clear()
        for mat in own:
            self.arms.data.materials.append(mat)
        bpy.data.objects.remove(cam, do_unlink=True)
        return made

    def export(self, out, first_clip):
        if bpy.context.object and bpy.context.object.mode != 'OBJECT':
            bpy.ops.object.mode_set(mode='OBJECT')
        for a in [a for a in bpy.data.actions if a.name.startswith("Armature|")]:
            bpy.data.actions.remove(a)
        for o in bpy.data.objects:
            o.select_set(o in (self.rig, self.arms))
        for o in [o for o in bpy.data.objects if o.type == 'MESH' and o is not self.arms]:
            bpy.data.objects.remove(o, do_unlink=True)
        use_action(self.rig, bpy.data.actions[first_clip])
        self.sc.render.fps, self.sc.render.fps_base = FPS, 1.0
        print(f"FPS {self.sc.render.fps / self.sc.render.fps_base}")
        os.makedirs(os.path.dirname(absp(out)), exist_ok=True)
        bpy.ops.export_scene.fbx(filepath=absp(out), use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                                 bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                                 bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                                 path_mode='STRIP', embed_textures=False, use_armature_deform_only=False)
        print(f"EXPORTED {absp(out)}")
