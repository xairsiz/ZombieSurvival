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


def frame_q(x, z):
    """A rotation whose columns are x, (z x x), z: x the main axis, z the second (made square to x)."""
    x = nrm(x)
    z = nrm(V(z) - x * x.dot(V(z)))
    y = z.cross(x)
    return Matrix((x, y, z)).transposed().to_quaternion()


# ------------------------------------------------------------------ the rig
class Rig:
    def __init__(self, rig_path):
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
        self._idle_and_grip()
        self._remove_gun_and_add_markers()
        self._ik()
        self._rest_frames()
        self.fingers_cache = {}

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
        """'grip' (the pistol's grip, round a handle), 'fist:<k>' (k 90 = a tight fist, 0 = flat), 'relaxed'."""
        key = (side, mode)
        if key in self.fingers_cache:
            return self.fingers_cache[key]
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
    def renders(self, folder, clips, props=None, every=None):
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
        cam.data.angle = math.radians(68)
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
        cam.rotation_euler = V((0, -1, 0)).to_track_quat('-Z', 'Y').to_euler()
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
