# Measures how the right hand holds a melee handle (rework 3, WPN012; ninth playtest item 4: "the bat is not held in
# the hand, it sits in front of the fingers; the same for every melee weapon"). For each finger pose it reports, in
# the hand's own frame, where the handle's axis (the Grip_R/GripUp_R markers the game parents the weapon to) runs
# against the palm, each finger's joints and tip, and the skinned glove mesh:
#   - radial distance of every finger joint from the handle's axis, and its angle round the axis from the palm;
#   - the nearest palm vertex to the axis, how many glove vertices sit inside the handle, and how much of the circle
#     round the handle the hand covers (a real power grip closes round most of it).
# Also renders close-ups of the hand with a grey cylinder for the handle.
# Usage: blender -b --factory-startup -P melee_grip_probe.py -- <out folder> [radius=0.014] [modes=grip,fist:80]
import bpy, sys, os, math, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import melee_rig as M
from melee_rig import V, nrm
from mathutils import Matrix, Vector

_args = sys.argv[sys.argv.index("--") + 1:]
OUT = M.absp(_args[0])
R = 0.014
MODES = ["grip", "fist:80"]
for a in _args[1:]:
    if a.startswith("radius="):
        R = float(a[7:])
    if a.startswith("modes="):
        MODES = a[6:].split(",")
    if a.startswith("fist="):                     # fist=<mcp x4>/<pip x4>/<dip x4>, comma-separated
        FIST = [tuple(float(v) for v in part.split(",")) for part in a[5:].split("/")]
os.makedirs(OUT, exist_ok=True)
rig = M.Rig("SourceAssets/Sketchfab/ccransh_Pistol_fbx/source/Armpist.fbx", handle_radius=R if "wrap" in MODES else None)
pb = rig.pb
if "FIST" in globals():
    rig.fist_spec = {"mcp": FIST[0], "pip": FIST[1], "dip": FIST[2]}
rig.rig.animation_data.action = None
for p in pb:
    p.matrix_basis = rig.idle_basis.get(p.name, Matrix.Identity(4))
# the left arm shrunk away: in the pistol idle both hands sit on the grip and the left one filled the close-ups
for n in ("Arm_L", "IK_Hand_Cntrl_L"):
    pb[n].matrix_basis = pb[n].matrix_basis @ Matrix.Diagonal((0.001, 0.001, 0.001, 1.0))
rig.update()

FING = {"index": (5, 6, 7), "middle": (9, 10, 11), "ring": (13, 14, 15), "little": (17, 18, 19), "thumb": (20, 21, 22)}


def tip_of(side, num):
    b = rig.pb[f"Bone_{side}.{num:03d}"]
    return rig.W @ b.tail


def joint(side, num):
    return rig.wpos(f"Bone_{side}.{num:03d}")


# which bones each vertex follows most
arms = rig.arms
gi = {g.index: g.name for g in arms.vertex_groups}
dom = {}
for v in arms.data.vertices:
    best = None
    for g in v.groups:
        n = gi.get(g.group)
        if n and (best is None or g.weight > best[1]):
            best = (n, g.weight)
    dom[v.index] = best[0] if best else None
RIGHT = {n for n in set(dom.values()) if n and (n == "Hand_R" or n.startswith("Bone_R."))}


def palm_w_now():
    return (rig.W @ pb["Hand_R"].matrix).to_3x3().normalized() @ rig.palm_local["R"]


def measure(mode, tag, render=True):
    for n, m in rig.fingers("R", mode).items():
        pb[n].matrix_basis = m
    rig.update()
    g, gu, gf = rig.wpos("Grip_R"), rig.wpos("GripUp_R"), rig.wpos("GripFwd_R")
    u = (gu - g).normalized()

    def radial(p):
        d = p - g
        s = d.dot(u)
        rv = d - u * s
        return s, rv

    meta = (rig.wpos("Hand_R") + (joint("R", 5) + joint("R", 17)) * 0.5) * 0.5
    _, e0 = radial(meta)
    e0 = e0.normalized()

    def ang(p):
        _, rv = radial(p)
        rn = rv.normalized()
        return math.degrees(math.atan2(e0.cross(rn).dot(u), e0.dot(rn))), rv.length

    rep = {"mode": mode, "radius": R, "fingers": {}}
    lines = [f"== {tag}: fingers '{mode}', handle radius {R * 100:.1f} cm; metacarpal centre {ang(meta)[1] * 100:.1f} cm from the axis"]
    for fname, nums in FING.items():
        pts = [("base", joint("R", nums[0])), ("mid", joint("R", nums[1])), ("end", joint("R", nums[2])), ("tip", tip_of("R", nums[2]))]
        row = []
        for lab, p in pts:
            a, d = ang(p)
            s, _ = radial(p)
            row.append({"at": lab, "deg": round(a, 1), "cm": round(d * 100, 2), "along": round(s * 100, 2)})
        rep["fingers"][fname] = row
        lines.append(f"  {fname:6s} " + "  ".join(f"{r['at']} {r['deg']:7.1f} deg {r['cm']:5.2f} cm (along {r['along']:5.1f})" for r in row))
    # the skinned glove
    dg = bpy.context.evaluated_depsgraph_get()
    ev = arms.evaluated_get(dg)
    me = ev.to_mesh()
    Mw = arms.matrix_world
    inside, palm_near, bins, ib = 0, 9.0, set(), {}
    for v in me.vertices:
        if dom.get(v.index) not in RIGHT:
            continue
        p = Mw @ v.co
        s, rv = radial(p)
        if abs(s) > 0.045:
            continue
        d = rv.length
        if d < R - 0.002:
            inside += 1
            ib[dom.get(v.index)] = ib.get(dom.get(v.index), 0) + 1
        if dom.get(v.index) == "Hand_R":
            palm_near = min(palm_near, d)
        if d < R + 0.03:
            a, _ = ang(p)
            bins.add(int((a + 180) // 10) % 36)
    # how far each finger's middle and end segments stay off the palm (the glove's radius round the bone taken off;
    # below 0 the finger sinks into the palm)
    geo = rig.hand_geo("R")
    hand_now = rig.W @ pb["Hand_R"].matrix
    hand_rest = rig.W @ rig.bones["Hand_R"].matrix_local
    palm_now = [hand_now @ (hand_rest.inverted() @ q) for q in geo["palm"][::2]]
    clear = {}
    for fname, nums in FING.items():
        if fname == "thumb":
            continue
        worst = 9.0
        for k in (1, 2):
            a = joint("R", nums[k])
            b = tip_of("R", nums[k]) if k == 2 else joint("R", nums[k + 1])
            rr = geo["rad"].get(f"Bone_R.{nums[k]:03d}", 0.008)
            for q in palm_now:
                worst = min(worst, M.seg_point_dist(a, b, q) - rr)
        clear[fname] = round(worst * 100, 2)
    rep["palmClearCm"] = clear
    # the fist's measures the Unity test repeats on bones alone: each fingertip's height off the metacarpal plane
    # (wrist, index and little knuckles; + towards the palm), and the thumb's end segment's distance from the index
    # and middle fingers' middle segments (bone lines)
    h0, k5, k17 = rig.wpos("Hand_R"), joint("R", 5), joint("R", 17)
    pn = (k5 - h0).cross(k17 - h0).normalized()
    if pn.dot(palm_w_now()) < 0:
        pn = -pn
    tips = {f: round((tip_of("R", n[2]) - h0).dot(pn) * 100, 2) for f, n in FING.items() if f != "thumb"}
    hs = sorted((q - h0).dot(pn) for q in [hand_now @ (hand_rest.inverted() @ q) for q in geo["palmar"]])
    lines.append(f"  the palm's face off the metacarpal plane (cm): median {hs[len(hs) // 2] * 100:.2f}, 90% {hs[int(len(hs) * 0.9)] * 100:.2f}, max {hs[-1] * 100:.2f}")
    t0, t1 = joint("R", 22), tip_of("R", 22)
    th = {f: round(M.seg_seg_dist(t0, t1, joint("R", n[1]), joint("R", n[2])) * 100, 2) for f, n in (("index", FING["index"]), ("middle", FING["middle"]))}
    rep["tipHeightCm"], rep["thumbToMiddleSegCm"] = tips, th
    # the joints' bends as the Unity test reads them: angles between the bone lines (metacarpal head - knuckle,
    # knuckle - middle joint, middle - end joint, end joint - tip), which include the rest pose's own curl
    geo_ang = {}
    for f, n in FING.items():
        if f == "thumb":
            continue
        mh = joint("R", n[0] - 1)
        pts = [mh, joint("R", n[0]), joint("R", n[1]), joint("R", n[2]), tip_of("R", n[2])]
        geo_ang[f] = [round(math.degrees((pts[i + 1] - pts[i]).angle(pts[i + 2] - pts[i + 1])), 1) for i in range(3)]
    rep["unityAngles"] = geo_ang
    lines.append(f"  bends as the Unity test reads them (knuckle/middle/end): {geo_ang}")
    lines.append(f"  fingertips off the metacarpal plane (cm, + palm side): {tips}; thumb end to the middle segments (cm): {th}")
    lines.append(f"  palm clearance of the middle and end segments (cm, below 0 = into the palm): {clear}")
    ev.to_mesh_clear()
    rep.update({"inside": inside, "palmNearestCm": round(palm_near * 100, 2), "coverDeg": len(bins) * 10})
    lines.append(f"  inside the handle by bone: {ib}")
    lines.append(f"  glove: {inside} vertices inside the handle; nearest palm vertex {palm_near * 100:.2f} cm from the axis; "
                 f"the hand covers {len(bins) * 10} of 360 deg round the handle (within {R * 100 + 3:.1f} cm, +-4.5 cm along it)")
    print("\n".join(lines))
    if render:
        close_ups(tag, g, u, (gf - g).normalized())
    return rep


_scene_ready = {}


def close_ups(tag, g, u, f):
    sc = rig.sc
    if not _scene_ready:
        m = bpy.data.materials.new("glove")
        m.use_nodes = True
        nt = m.node_tree
        bsdf = nt.nodes["Principled BSDF"]
        tex_dir = M.absp("SourceAssets/Sketchfab/ccransh_Pistol_fbx/textures")
        col = nt.nodes.new("ShaderNodeTexImage")
        col.image = bpy.data.images.load(os.path.join(tex_dir, "armColor.png"))
        nt.links.new(col.outputs["Color"], bsdf.inputs["Base Color"])
        nm = nt.nodes.new("ShaderNodeTexImage")
        nm.image = bpy.data.images.load(os.path.join(tex_dir, "armNormal.png"))
        nm.image.colorspace_settings.name = "Non-Color"
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nt.links.new(nm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
        arms.data.materials.clear()
        arms.data.materials.append(m)
        bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=1.0, depth=1.0)
        cyl = bpy.context.active_object
        cm = bpy.data.materials.new("handle")
        cm.use_nodes = True
        cm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.55, 0.35, 0.18, 1)
        cyl.data.materials.append(cm)
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
        cam.data.lens = 50
        cam.data.clip_start = 0.005
        sc.collection.objects.link(cam)
        sc.camera = cam
        sc.render.engine = 'BLENDER_EEVEE'
        w = bpy.data.worlds.new("w")
        sc.world = w
        w.use_nodes = True
        w.node_tree.nodes["Background"].inputs[0].default_value = (0.6, 0.62, 0.66, 1)
        w.node_tree.nodes["Background"].inputs[1].default_value = 1.0
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
        sun.data.energy = 3.0
        sun.rotation_euler = (math.radians(40), math.radians(-25), math.radians(20))
        sc.collection.objects.link(sun)
        sc.render.resolution_x, sc.render.resolution_y = 640, 640
        _scene_ready.update(cyl=cyl, cam=cam)
    cyl, cam = _scene_ready["cyl"], _scene_ready["cam"]
    cyl.hide_render = R <= 0 or not tag.startswith(("wrap", "grip", "fist80"))
    z = u
    x = f - z * f.dot(z)
    x.normalize()
    y = z.cross(x)
    cyl.matrix_world = Matrix.Translation(g) @ Matrix((x, y, z)).transposed().to_4x4() @ Matrix.Diagonal((R, R, 0.30, 1.0))
    hand = rig.wpos("Hand_R")
    knuck = (rig.wpos("Bone_R.005") + rig.wpos("Bone_R.017")) * 0.5
    centre = (hand + knuck) * 0.5 * 0.4 + knuck * 0.6
    x = (knuck - hand).normalized()
    side = rig.wpos("Bone_R.017") - rig.wpos("Bone_R.005")
    side = (side - x * side.dot(x)).normalized()
    palm_w = (rig.W @ pb["Hand_R"].matrix).to_3x3().normalized() @ rig.palm_local["R"]
    palm_w = (palm_w - x * palm_w.dot(x) - side * palm_w.dot(side)).normalized()
    # the reference photo's three views (palm side, thumb side, the knuckles from the front), the back and the
    # little finger's side
    views = {"palm": (palm_w + x * 0.15), "thumbside": (-side + x * 0.1), "front": (x + palm_w * 0.15),
             "back": (-palm_w + x * 0.3 - side * 0.2), "littleside": (side + palm_w * 0.2)}
    for vn, d in views.items():
        cam.location = centre + d.normalized() * 0.32
        cam.rotation_euler = (centre - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(OUT, f"{tag}_{vn}.png")
        bpy.ops.render.render(write_still=True)


# finger bones of the right hand, rest positions against the hand
for fname, nums in FING.items():
    print("BONES", fname, [f"Bone_R.{n:03d} {rig.bones[f'Bone_R.{n:03d}'].length * 100:.1f} cm" for n in nums])
reports = [measure(m, m.replace(":", "")) for m in MODES]
json.dump(reports, open(os.path.join(OUT, "grip_probe.json"), "w"), indent=1)
print("PROBE DONE", OUT)
