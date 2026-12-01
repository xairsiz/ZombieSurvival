# Melee weapons with both arms (WPN008, eighth playtest: "with melee weapons you still haven't raised the left arm").
# Authored on the gloved FPS arms (melee_rig.py), one FBX per way of holding:
#   one-handed (machete, crowbar, wrench, torch): the weapon in the right fist, the left fist up in a loose guard;
#   two-handed (the bat): both hands on the handle, the left one a hand's width under the right.
# Clips: Idle (breathing), Walk, Run, PunchR (the forehand: wind-up by the right ear, a diagonal cut to the lower
# left, follow-through, recovery) and PunchL (the backhand, from the left shoulder), played by the game through the
# punch states (RiggedViewModel.Punch times them so the clip's hit lands with the game's).
#
# The right hand is authored like a fist, not by the weapon: where the wrist is, which way the forearm points, which
# way the weapon's head should point from the fist ("blade", square to the forearm in a hammer grip) and how far the
# wrist is cocked (radial deviation, + tips the head back towards the elbow for a wind-up, - snaps it through at the
# hit). The weapon then follows the hand. Authored by the weapon's direction instead, the first try bent the wrist
# 130-150 degrees mid-swing: a weapon turned freely is a wrist broken freely.
# Usage: blender -b --factory-startup -P melee_arms.py -- Tools/Blender/melee/<pack>.json [only=Idle,PunchR] [noexport]
import bpy, sys, os, json, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import melee_rig as M
from melee_rig import V, nrm, Track, frame_q
from mathutils import Matrix, Quaternion

_args = sys.argv[sys.argv.index("--") + 1:]
cfg = json.load(open(M.absp(_args[0])))
for _a in _args[1:]:
    if _a.startswith("only="):
        cfg["only"] = _a[5:].split(",")
    if _a == "noexport":
        cfg["out"] = None
if cfg.get("swingsFrom"):                  # the torch swings like the one-handed weapons: one set of swing keys
    _src = json.load(open(os.path.join(os.path.dirname(M.absp(_args[0])), cfg["swingsFrom"])))
    for _k in ("PunchR", "PunchL"):
        cfg[_k] = _src[_k]
# rework 3 (ninth playtest item 4): the handle's axis on the palm and the fingers closed round it ("wrap"), for a
# handle of this radius (metres)
rig = M.Rig(cfg["rig"], handle_radius=cfg.get("handleRadius", 0.014))
TWO = cfg.get("twoHanded", False)
SPACING = cfg.get("handSpacing", 0.095)
BASE = {s: V(cfg.get("shoulders", {}).get(s, (0, 0, 0))) for s in ("R", "L")}


S_R = rig.w2c(rig.shoulder0["R"]) + BASE["R"]


def rhand(spec):
    """[wrist, the head's direction from the fist, cock degrees] (or [wrist, forearm, head, cock]) -> a fist target
    whose palm turns the weapon's head that way. In a hammer grip the handle runs along the knuckle line, square to
    the forearm (head = forearm x palm), so the forearm is chosen square to the head, as close as it gets to the line
    from a natural elbow (down and out from the shoulder) to the wrist: the arm follows the weapon without a bent
    wrist; the cock then tips it."""
    # (Authored as a fist turned by its palm, the blade came out wherever the solved forearm put it: the hit's blade
    # pointed down instead of ahead. Now the weapon is placed exactly and the edge, the fist's forward, lies along the
    # natural forearm, so the elbow solve finds a near-straight wrist for it.)
    # (And the fist's own geometry decides the handle's angle to the forearm: the pistol grip the markers came from
    # holds it at about 100 degrees. Assuming the edge ran along the forearm left 40-70 degree bends at the wind-up.)
    # The hand is built from the forearm and the handle: its straight-wrist line on the forearm, its handle as close
    # to the asked direction as that allows; then the cock turns it about the palm's normal.
    w = V(spec[0])
    if len(spec) == 4:
        x, u, cock = nrm(spec[1]), nrm(spec[2]), float(spec[3])
    else:
        u, cock = nrm(spec[1]), float(spec[2])
        x = nrm(w - (S_R + V((0.07, 0.02, -0.17))))
    Rl = frame_q(rig.n_local["R"], rig.Lm["R"].col[0]).to_matrix()       # the hand's own: straight line, handle
    Rh = frame_q(x, u).to_matrix() @ Rl.inverted()                          # hand-local -> camera
    P = Rh @ rig.palm_local["R"]
    U0 = Rh @ rig.Lm["R"].col[0]
    sgn = 1.0 if (Matrix.Rotation(math.radians(5), 3, P) @ U0).dot(-x) > U0.dot(-x) else -1.0
    Rh = Matrix.Rotation(math.radians(cock) * sgn, 3, P) @ Rh
    return {"grip": w, "q": (Rh @ Rl).to_quaternion(), "forearm": x}


def gripped(h):
    """The hand's turn (camera space, as built above: columns straight line, handle) -> the weapon's grip frame."""
    Rh = h["q"].to_matrix() @ frame_q(rig.n_local["R"], rig.Lm["R"].col[0]).to_matrix().inverted()
    u, f = Rh @ rig.Lm["R"].col[0], Rh @ rig.Lm["R"].col[1]
    out = {"grip": tuple(h["grip"]), "up": tuple(u), "fwd": tuple(f)}
    if "forearm" in h:
        out["forearm"] = tuple(h["forearm"])
    return out


def lfist(spec, reach=0.10):
    d = nrm(spec[1])
    return {"wrist": V(spec[0]) - d * reach, "dir": d, "palm": nrm(spec[2])}


def hands(r, lf=None, sh=None):
    out = {"R": dict(gripped(r), out=0.7)}
    # the left elbow of a two-handed hold comes in across the body: no penalty for an elbow inside the shoulder
    out["L"] = {"follow": SPACING, "out": cfg.get("followOut", 0.0), "rollStick": cfg.get("rollStick", 0.2)} if TWO else dict(lf, out=0.6)
    out["shoulder"] = {s: tuple(BASE[s] + V((sh or {}).get(s, (0, 0, 0)))) for s in ("R", "L")}
    return out


IDLE = cfg["idle"]
IR = rhand(IDLE["R"])
IL = None if TWO else lfist(IDLE["L"])


def moved(h, dv, tilt=0.0):
    """A target moved by dv; a fist tilted up by tilt, a held weapon nodded back by tilt (radians about the view's
    right)."""
    q = dict(h)
    if "grip" in h:
        q["grip"] = V(h["grip"]) + V(dv)
        if tilt:
            q["q"] = Quaternion(V((1, 0, 0)), tilt) @ h["q"]
        return q
    q["wrist"] = h["wrist"] + V(dv)
    if tilt:
        q["dir"] = nrm(h["dir"] + V((0, 0, tilt)))
    return q


# ------------------------------------------------------------------ idle, walk, run
IDLE_N = 240


def idle(f, amp=1.0, extra=V((0, 0, 0))):
    t = f / M.FPS
    br, dr, jt = math.sin(2 * math.pi * t / 4.0), math.sin(2 * math.pi * t / 8.0), math.sin(2 * math.pi * t / (8.0 / 3.0))
    r = moved(IR, V((0.004 * dr, 0.003 * br, 0.006 * br + 0.0015 * jt)) * amp + extra, 0.03 * br * amp)
    lf = None if TWO else moved(IL, V((-0.004 * dr, 0.003 * br, 0.006 * br - 0.0015 * jt)) * amp + extra * 0.7, 0.03 * br * amp)
    return hands(r, lf, {"R": (0, 0, 0.004 * br), "L": (0, 0, 0.004 * br)})


WALK_N = 30


def walk(f):
    t = f / WALK_N
    step, sway = abs(math.sin(2 * math.pi * t)), math.sin(2 * math.pi * t)
    return idle(f, 0.5, V((0.009 * sway, 0.0, -0.016 * step + 0.005)))


RUN_N = 20
RR = rhand(cfg["run"]["R"])
RL = None if TWO else lfist(cfg["run"]["L"])


def run(f):
    a = math.sin(2 * math.pi * f / RUN_N)
    bob = -0.015 * abs(math.cos(2 * math.pi * f / RUN_N))
    r = moved(RR, (0.0, 0.05 * a, 0.03 * a + bob), 0.15 * a)
    lf = None if TWO else moved(RL, (0.0, -0.07 * a, -0.035 * a + bob), -0.25 * a)
    return hands(r, lf)


# ------------------------------------------------------------------ swings
def swing_fn(sw):
    keys = []
    for k in sw["keys"]:
        r = IR if k[1] == "idle" else rhand(k[1])
        lf = None if TWO else (IL if k[2] == "idle" else lfist(k[2]))
        keys.append((k[0], r, lf, k[3] if len(k) > 3 else {}, k[4] if len(k) > 4 else "smooth"))
    tg = Track([(k[0], V(k[1]["grip"]), k[4]) for k in keys])
    tq = Track([(k[0], k[1]["q"], k[4]) for k in keys])
    tf = Track([(k[0], V(k[1]["forearm"]), k[4]) for k in keys])
    tl = None if TWO else [Track([(k[0], k[2][n], k[4]) for k in keys]) for n in ("wrist", "dir", "palm")]
    tsh = {s: Track([(k[0], V(k[3].get(s, (0, 0, 0))), k[4]) for k in keys]) for s in ("R", "L")}

    def pose(f):
        r = {"grip": tg.at(f), "q": tq.at(f), "forearm": nrm(tf.at(f))}
        lf = None if TWO else {"wrist": tl[0].at(f), "dir": nrm(tl[1].at(f)), "palm": nrm(tl[2].at(f))}
        return hands(r, lf, {s: tuple(tsh[s].at(f)) for s in ("R", "L")})
    return pose, sw["frames"], sw["hit"]


clips = [("Idle", IDLE_N, idle, None, True), ("Walk", WALK_N, walk, None, True), ("Run", RUN_N, run, None, True)]
for name in ("PunchR", "PunchL"):
    if name in cfg:
        pose, n, hit = swing_fn(cfg[name])
        clips.append((name, n, pose, hit + 1, False))

LF = cfg.get("leftFingers", "fist2:90")
# the right hand round the handle. Rework 2 closed it into a fixed 80-degree fist with the handle left on the pistol
# grip's axis: the fingers curled through the handle and it showed in front of them (ninth playtest item 4). Now the
# fingers close round the handle until they meet it ("wrap", melee_rig.close_fingers), the thumb over it.
RF = cfg.get("rightFingers", "wrap")
fing = (lambda f: {"R": RF, "L": RF}) if TWO else (lambda f: {"R": RF, "L": LF})
report = []
for name, n, pose, hit, loop in clips:
    if cfg.get("only") and name not in cfg["only"]:
        continue
    report.append(rig.bake(name, n, pose, fing, hit_frame=hit, loop=loop))

# the weapon's head direction against the forearm per clip (how a viewer reads the swing), for the log
if cfg.get("renders"):
    L = cfg.get("weaponLength", 0.6)
    bpy.ops.mesh.primitive_cube_add(size=1.0)
    stick = bpy.context.active_object
    stick.scale = (0.012, 0.05, L)
    bpy.ops.object.transform_apply(scale=True)
    for v in stick.data.vertices:
        v.co.z += L * 0.5 - 0.10
    sm = bpy.data.materials.new("steel")
    sm.diffuse_color = (0.75, 0.75, 0.78, 1)
    stick.data.materials.append(sm)

    def props(fr):
        pb, W = rig.pb, rig.W
        g, gu, gf = W @ pb["Grip_R"].head, W @ pb["GripUp_R"].head, W @ pb["GripFwd_R"].head
        U = (gu - g).normalized()
        F = (gf - g)
        F = (F - U * F.dot(U)).normalized()
        R = Matrix((F.cross(U), F, U)).transposed()          # x across the blade, y the edge, z up the handle
        stick.matrix_world = Matrix.Translation(g) @ R.to_4x4()

    def frames(rep):
        n = rep["frames"]
        if rep["name"].startswith("Punch"):
            h = rep["hitFrame"]
            return sorted({1, max(1, h - 4), max(1, h - 2), h, min(n, h + 3), min(n, h + 7), n})
        return [1, n // 2]
    rig.renders(M.absp(cfg["renders"]), [(r["name"], frames(r)) for r in report], props=props)
    bpy.data.objects.remove(stick, do_unlink=True)

if cfg.get("out"):
    rig.export(cfg["out"], report[0]["name"])
    json.dump({"clips": report, "hands": getattr(rig, "solves", {})}, open(M.absp(cfg["report"]), "w"), indent=1)
    print(f"REPORT {M.absp(cfg['report'])}")
