# The fists (WPN009, eighth playtest: "my right wrist bends crooked: make proper fists like CS:GO Danger Zone, models
# and animations"). Authored on the gloved FPS arms with straight wrists on every frame (melee_rig.py):
#   Idle    8 s loop: a guard, both fists low in the corners, breathing (4 s) and a slow drift (8 s)
#   Walk    1 s loop: the guard bobbing with two steps
#   Run     0.67 s loop: the sprint, fists dropped and pumping
#   Jab     the left lead hand straight to the middle, turning palm down, the shoulder behind it (game: PunchL)
#   Cross   the right hand across to the middle with the shoulder turning in, the left hand back to the chin (PunchR)
#   Inspect 4 s: the right hand turns its back then its palm to the eye and clenches, then the left, then the guard
# Usage: blender -b --factory-startup -P fists_arms.py -- Tools/Blender/fists/fists.json
import bpy, sys, os, json, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import melee_rig as M
from melee_rig import V, nrm, Track

_args = sys.argv[sys.argv.index("--") + 1:]
cfg = json.load(open(M.absp(_args[0])))
for _a in _args[1:]:                       # review runs: only=Idle,Jab (those clips) and noexport
    if _a.startswith("only="):
        cfg["only"] = _a[5:].split(",")
    if _a == "noexport":
        cfg["out"] = None
rig = M.Rig(cfg["rig"])
P = cfg.get("poses", {})


def fist(center, d, palm, out=0.6):
    d = nrm(d)
    return {"wrist": V(center) - d * cfg.get("fistReach", 0.10), "dir": d, "palm": nrm(palm), "out": out}


def mix(a, b, t):
    """Blends two fist targets (positions linearly, directions normalised)."""
    return {"wrist": a["wrist"].lerp(b["wrist"], t), "dir": nrm(a["dir"].lerp(b["dir"], t)), "palm": nrm(a["palm"].lerp(b["palm"], t)), "out": a["out"]}


def offset(p, dv, rot_up=0.0):
    q = dict(p)
    q["wrist"] = p["wrist"] + V(dv)
    if rot_up:
        q["dir"] = nrm(p["dir"] + V((0, 0, rot_up)))
    return q


G = {s: fist(*P["guard"][s]) for s in ("R", "L")}

# ------------------------------------------------------------------ Idle: breathing on the guard (8 s, seamless)
IDLE_N = 240


def idle(f, amp=1.0):
    t = f / M.FPS
    out = {}
    for s, ph in (("R", 0.0), ("L", 0.9)):
        br = math.sin(2 * math.pi * t / 4.0 + ph * 0.3)          # breath, 4 s
        dr = math.sin(2 * math.pi * t / 8.0 + ph)                # a slow drift, 8 s
        jt = math.sin(2 * math.pi * t / (8.0 / 3.0) + ph * 2.0)  # a small settle, 2.67 s
        dv = V((0.004 * dr * (1 if s == "R" else -1), 0.003 * br + 0.002 * jt, 0.006 * br + 0.0015 * jt)) * amp
        out[s] = offset(G[s], dv, rot_up=0.03 * br * amp)
    out["shoulder"] = {"R": (0, 0, 0.004 * math.sin(2 * math.pi * t / 4.0)), "L": (0, 0, 0.004 * math.sin(2 * math.pi * t / 4.0))}
    return out


# ------------------------------------------------------------------ Walk: two steps a second
WALK_N = 30


def walk(f):
    t = f / WALK_N                                               # one loop = two steps
    out = {}
    for s, sgn in (("R", 1), ("L", -1)):
        step = abs(math.sin(2 * math.pi * t))                    # down on each footfall
        sway = math.sin(2 * math.pi * t)
        dv = V((0.008 * sway, 0.006 * math.sin(2 * math.pi * t + (0 if s == "R" else math.pi)), -0.014 * step + 0.004))
        out[s] = offset(G[s], dv)
    return out


# ------------------------------------------------------------------ Run: the sprint, fists down and pumping
RUN_N = 20
RUN = {s: fist(*P["run"][s], out=0.9) for s in ("R", "L")}


def run(f):
    t = f / RUN_N
    out = {}
    for s, ph in (("R", 0.0), ("L", math.pi)):
        a = math.sin(2 * math.pi * t + ph)
        dv = V((0.0, 0.07 * a, 0.035 * a - 0.02 * abs(math.cos(2 * math.pi * t + ph))))
        out[s] = offset(RUN[s], dv, rot_up=0.25 * a)
    return out


# ------------------------------------------------------------------ the punches
def punch_track(side, keys, up=1.0):
    """keys: [(frame, target, ease)] for the punching hand -> a function of the frame. up: how much a raised elbow
    is penalised (a hook lifts it on purpose)."""
    pos = Track([(k[0], k[1]["wrist"], k[2]) for k in keys])
    dr = Track([(k[0], k[1]["dir"], k[2]) for k in keys])
    pa = Track([(k[0], k[1]["palm"], k[2]) for k in keys])
    return lambda f: {"wrist": pos.at(f), "dir": nrm(dr.at(f)), "palm": nrm(pa.at(f)), "out": keys[0][1]["out"], "up": up}


def sh_track(keys):
    t = Track([(k[0], V(k[1]), k[2]) for k in keys])
    return lambda f: tuple(t.at(f))


J = P["jab"]
JAB_N, JAB_HIT = J["frames"], J["hit"]
jab_L = punch_track("L", [(0, G["L"], "smooth"), (J["load"], offset(G["L"], J["loadOffset"]), "out2"),
                          (JAB_HIT, fist(*J["L"]), "in2"), (JAB_HIT + 1, offset(fist(*J["L"]), (0, -0.01, 0)), "out2"),
                          (J["back"], offset(G["L"], (0, 0.01, 0.005)), "out"), (JAB_N - 1, G["L"], "smooth")])
jab_R = punch_track("R", [(0, G["R"], "smooth"), (JAB_HIT, fist(*J["R"]), "smooth"), (JAB_N - 1, G["R"], "smooth")])
jab_sh = {"L": sh_track([(0, (0, 0, 0), "smooth"), (JAB_HIT, J["shoulderL"], "in2"), (J["back"], (0, 0, 0), "out")]),
          "R": sh_track([(0, (0, 0, 0), "smooth"), (JAB_HIT, J["shoulderR"], "smooth"), (JAB_N - 1, (0, 0, 0), "smooth")])}


def jab(f):
    return {"L": jab_L(f), "R": jab_R(f), "shoulder": {"L": jab_sh["L"](f), "R": jab_sh["R"](f)}}


C = P["cross"]
CROSS_N, CROSS_HIT = C["frames"], C["hit"]
cross_R = punch_track("R", [(0, G["R"], "smooth"), (C["load"], offset(G["R"], C["loadOffset"]), "out2"),
                            (CROSS_HIT, fist(*C["R"]), "in2"), (CROSS_HIT + 1, offset(fist(*C["R"]), (0, -0.01, 0)), "out2"),
                            (C["back"], offset(G["R"], (0, 0.01, 0.005)), "out"), (CROSS_N - 1, G["R"], "smooth")])
cross_L = punch_track("L", [(0, G["L"], "smooth"), (CROSS_HIT, fist(*C["L"]), "smooth"), (C["back"], fist(*C["L"]), "smooth"), (CROSS_N - 1, G["L"], "smooth")])
cross_sh = {"R": sh_track([(0, (0, 0, 0), "smooth"), (C["load"], C["shoulderLoad"], "out2"), (CROSS_HIT, C["shoulderR"], "in2"), (C["back"], (0, 0, 0), "out")]),
            "L": sh_track([(0, (0, 0, 0), "smooth"), (CROSS_HIT, C["shoulderL"], "smooth"), (CROSS_N - 1, (0, 0, 0), "smooth")])}


def cross(f):
    return {"R": cross_R(f), "L": cross_L(f), "shoulder": {"R": cross_sh["R"](f), "L": cross_sh["L"](f)}}


# ------------------------------------------------------------------ Hook (the heavy punch, right mouse button)
# The master plan's FST_HookR: 0.85 s; wind-up to 0.18 s (back 4, down 3, out 5 cm); a horizontal arc with the elbow
# raised and bent near 90 degrees; contact at 0.30 s, the fist palm down; follow-through to about 10 degrees left of
# the middle by 0.40 s; back to the guard by 0.85 s. The left fist stays up guarding the chin (moves under 3 cm).
H = P["hook"]
HOOK_N, HOOK_HIT = H["frames"], H["hit"]
hook_R = punch_track("R", [(0, G["R"], "smooth"), (H["load"], fist(*H["windup"]), "out2"),
                           (H["mid"], fist(*H["arc"]), "in2"), (HOOK_HIT, fist(*H["R"]), "in2"),
                           (H["follow"], fist(*H["through"]), "out2"), (H["back"], offset(G["R"], (0, 0.01, 0.0)), "out"),
                           (HOOK_N - 1, G["R"], "smooth")], up=H.get("elbowUp", 0.15))
hook_L = punch_track("L", [(0, G["L"], "smooth"), (HOOK_HIT, fist(*H["L"]), "smooth"), (HOOK_N - 1, G["L"], "smooth")])
hook_sh = {"R": sh_track([(0, (0, 0, 0), "smooth"), (H["load"], H["shoulderLoad"], "out2"), (HOOK_HIT, H["shoulderR"], "in2"),
                          (H["follow"], H["shoulderR"], "smooth"), (H["back"], (0, 0, 0), "out")]),
           "L": sh_track([(0, (0, 0, 0), "smooth"), (HOOK_HIT, H["shoulderL"], "smooth"), (HOOK_N - 1, (0, 0, 0), "smooth")])}


def hook(f):
    return {"R": hook_R(f), "L": hook_L(f), "shoulder": {"R": hook_sh["R"](f), "L": hook_sh["L"](f)}}


# ------------------------------------------------------------------ Inspect
I = P["inspect"]
INSPECT_N = I["frames"]


def keyed(side, keys):
    return punch_track(side, [(k[0], fist(*k[1]) if isinstance(k[1], list) else k[1], k[2]) for k in keys])


insp = {s: keyed(s, [(k[0], G[s] if k[1] == "guard" else k[1], k[2]) for k in I[s]]) for s in ("R", "L")}
insp_fing = {s: Track([(k[0], float(k[1]), k[2]) for k in I["fingers" + s]]) for s in ("R", "L")}


def inspect(f):
    out = {s: insp[s](f) for s in ("R", "L")}
    # the guard's breathing carries on underneath
    br = idle(f, amp=0.6)
    for s in ("R", "L"):
        out[s]["wrist"] = out[s]["wrist"] + (br[s]["wrist"] - G[s]["wrist"])
    return out


# ------------------------------------------------------------------ bake
def fixed(m):
    return lambda f: {"R": m, "L": m}


BASE = {s: V(P.get("shoulders", {}).get(s, (0, 0, 0))) for s in ("R", "L")}


def based(fn, extra=None):
    """The shoulders' resting place (lowered, so the elbows can sit under the fists) under every clip's own moves."""
    def g(f):
        out = fn(f)
        sh = out.get("shoulder", {})
        out["shoulder"] = {s: tuple(BASE[s] + V(sh.get(s, (0, 0, 0))) + (V(extra[s]) if extra else V((0, 0, 0)))) for s in ("R", "L")}
        return out
    return g


# Rework 3 (ninth playtest item 2: "the hands look as if they have no fingers, the fingers sit too far in"): the fist
# is set by its anatomical joint angles (melee_rig 'fist': knuckles 80-89, middle joints 98-104, end joints 45-50,
# fistAngles in the config) with the thumb solved across the index and middle fingers' middle segments. The old
# 'fist:92' bent every joint by one scale (95, 102, 64 degrees plus 8 at the knuckle base): the fingers folded into
# the palm and the fist read as a mitt.
if cfg.get("fistAngles"):
    rig.fist_spec = cfg["fistAngles"]
TIGHT = "fist"


def looser(k):
    """The old 0-95 fist scale (92 = closed) as a share of the new fist."""
    return f"fist2:{min(100, max(0, round(float(k) / 92.0 * 20.0) * 5)):.0f}"


clips = [("Idle", IDLE_N, based(idle), fixed(TIGHT), None, True),
         ("Walk", WALK_N, based(walk), fixed(TIGHT), None, True),
         ("Run", RUN_N, based(run, P.get("runShoulders")), fixed(looser(cfg.get('runFist', 80))), None, True),
         ("Jab", JAB_N, based(jab), fixed(TIGHT), JAB_HIT + 1, False),
         ("Cross", CROSS_N, based(cross), fixed(TIGHT), CROSS_HIT + 1, False),
         ("Hook", HOOK_N, based(hook), fixed(TIGHT), HOOK_HIT + 1, False),
         ("Inspect", INSPECT_N, based(inspect), lambda f: {s: (TIGHT if insp_fing[s].at(f) >= 90 else looser(insp_fing[s].at(f))) for s in ("R", "L")}, None, False)]
only = cfg.get("only")
report = []
for name, n, pose, fing, hit, loop in clips:
    if only and name not in only:
        continue
    report.append(rig.bake(name, n, pose, fing, hit_frame=hit, loop=loop))

if cfg.get("renders"):
    def frames(rep):
        n = rep["frames"]
        if rep["name"] in ("Jab", "Cross", "Hook"):
            h = rep["hitFrame"]
            return sorted({1, max(1, h - 3), max(1, h - 1), h, min(n, h + 3), min(n, h + 7), n})
        return sorted({1, n // 4, n // 2, 3 * n // 4, n} if rep["name"] != "Inspect" else set(range(1, n + 1, 10)))
    rig.renders(M.absp(cfg["renders"]), [(r["name"], frames(r)) for r in report])
    if cfg.get("renderAim"):
        # the right fist magnified from the same eye (judged at the size the player sees it)
        rig.renders(M.absp(cfg["renders"] + "_zoom"), [(r["name"], frames(r)[:2]) for r in report], fov=cfg.get("renderFov", 24.0), aim=cfg["renderAim"])

if cfg.get("out"):
    rig.export(cfg["out"], report[0]["name"])
    json.dump({"clips": report, "hands": getattr(rig, "solves", {})}, open(M.absp(cfg["report"]), "w"), indent=1)
    print(f"REPORT {M.absp(cfg['report'])}")
