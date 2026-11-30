# Dead Valley street kit (rework 2, MAP008): UK street furniture and set dressing as real game assets.
#
# Every prop is modelled from code at true size (metres) with bevelled edges, then given ONE unique texture set
# baked in Cycles from CC0 photo materials (Poly Haven) plus a shared weathering layer: chipped paint, rust in the
# crevices, dirt splashed up from the ground, rain streaks, sun-faded tops. The same weathering goes onto the
# downloaded Poly Haven models, so everything on the street reads as one style.
#
# Output, per prop, in <out>/<Name>/:
#   <Name>.fbx            empty "Kit_<Name>" with <Name>_LOD0 / <Name>_LOD1 meshes; front toward Unity +Z
#   <Name>_albedo.png     base colour (sRGB) with a little ambient occlusion folded in
#   <Name>_normal.png     tangent-space normal (OpenGL, Unity's convention)
#   <Name>_mask.png       URP mask: R metallic, G occlusion, B 0, A smoothness
# and <out>/kit.json listing every prop: material slots, size, triangle counts, collider kind.
# Material slots: "Body" (the baked set) plus optional "Glass", "Light", "Sign" (non-baked, set up in Unity).
#
# Usage: blender -b --factory-startup -P street_kit.py -- <out_dir> [only=Name,Name] [preview=<png>] [res=0.5]
import bpy, bmesh, math, os, sys, json, random, time
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(argv[0]) if argv else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "SourceAssets", "Rework2", "world", "StreetKit"))
OPTS = dict(a.split("=", 1) for a in argv[1:] if "=" in a)
ONLY = set(OPTS["only"].split(",")) if "only" in OPTS else None
PREVIEW = OPTS.get("preview")
RES_SCALE = float(OPTS.get("res", "1"))
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX = os.path.join(ROOT, "SourceAssets", "Rework2", "world", "textures")
PH = os.path.join(ROOT, "SourceAssets", "Rework2", "world", "polyhaven")
os.makedirs(OUT, exist_ok=True)


def srgb(r, g, b):
    """sRGB 0-255 to linear 0-1 (Blender colours are linear)."""
    def f(c):
        c /= 255.0
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (f(r), f(g), f(b), 1.0)


# ================================================================================================ geometry
class Geo:
    """A bmesh being built, with named surfaces (each surface becomes a material slot)."""

    def __init__(self):
        self.bm = bmesh.new()
        self.surfs = []

    def s(self, name):
        if name not in self.surfs:
            self.surfs.append(name)
        return self.surfs.index(name)

    def _set(self, faces, surf):
        i = self.s(surf)
        for f in faces:
            f.material_index = i

    def box(self, c, size, surf, rot=(0, 0, 0), bevel=0.0, segs=1, xf=None):
        """A box centred at c; xf (a Matrix) moves it afterwards, before the bevel (bevelling replaces the verts)."""
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        vs = res["verts"]
        R = Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X')
        for v in vs:
            v.co = R @ Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2])) + Vector(c)
            if xf is not None:
                v.co = xf @ v.co
        faces = list({f for v in vs for f in v.link_faces})
        self._set(faces, surf)
        if bevel > 0:
            es = list({e for v in vs for e in v.link_edges})
            r = bmesh.ops.bevel(self.bm, geom=es, offset=bevel, segments=segs, affect='EDGES', profile=0.5, clamp_overlap=True)
            self._set(r["faces"], surf)
        return vs

    def lathe(self, prof, surf, segs=32, c=(0, 0, 0), cap_top=True, cap_bot=False, rot=None, start=0.0, sweep=2 * math.pi):
        """Surface of revolution about local Z through c from a profile [(radius, z), ...] (bottom to top)."""
        bm = self.bm
        full = abs(sweep - 2 * math.pi) < 1e-6
        n = segs if full else segs + 1
        M = rot if rot is not None else Matrix.Identity(4)
        rings = []
        for (r, z) in prof:
            ring = []
            for k in range(n):
                a = start + sweep * k / segs
                p = M @ Vector((r * math.cos(a), r * math.sin(a), z))
                ring.append(bm.verts.new(p + Vector(c)))
            rings.append(ring)
        faces = []
        for i in range(len(rings) - 1):
            for k in range(segs):
                k2 = (k + 1) % n if full else k + 1
                a, b, cc, d = rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]
                if (a.co - d.co).length < 1e-7 and (b.co - cc.co).length < 1e-7:
                    continue
                try:
                    faces.append(bm.faces.new((a, b, cc, d)))
                except ValueError:
                    pass
        if full and cap_top and prof[-1][0] > 1e-4:
            faces.append(bm.faces.new(rings[-1]))
        if full and cap_bot and prof[0][0] > 1e-4:
            faces.append(bm.faces.new(list(reversed(rings[0]))))
        self._set(faces, surf)
        return rings

    def cyl(self, c, r, h, surf, segs=16, axis='Z', r2=None, cap=True):
        r2 = r if r2 is None else r2
        rot = Matrix.Identity(4)
        if axis == 'X':
            rot = Matrix.Rotation(math.pi / 2, 4, 'Y')
        elif axis == 'Y':
            rot = Matrix.Rotation(-math.pi / 2, 4, 'X')
        return self.lathe([(r, -h / 2), (r2, h / 2)], surf, segs, c=c, cap_top=cap, cap_bot=cap, rot=rot)

    def tube(self, pts, r, surf, segs=8, cap=True):
        """A round bar along a polyline (railings, handles, hoses)."""
        bm = self.bm
        pts = [Vector(p) for p in pts]
        rings = []
        for i, p in enumerate(pts):
            if i == 0:
                t = (pts[1] - pts[0]).normalized()
            elif i == len(pts) - 1:
                t = (pts[-1] - pts[-2]).normalized()
            else:
                t = ((pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()).normalized()
            up = Vector((0, 0, 1)) if abs(t.z) < 0.95 else Vector((1, 0, 0))
            u = t.cross(up).normalized()
            v = t.cross(u).normalized()
            rings.append([bm.verts.new(p + (u * math.cos(2 * math.pi * k / segs) + v * math.sin(2 * math.pi * k / segs)) * r) for k in range(segs)])
        faces = []
        for i in range(len(rings) - 1):
            for k in range(segs):
                k2 = (k + 1) % segs
                faces.append(bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k])))
        if cap:
            faces.append(bm.faces.new(list(reversed(rings[0]))))
            faces.append(bm.faces.new(rings[-1]))
        self._set(faces, surf)

    def ngon(self, pts, surf):
        f = self.bm.faces.new([self.bm.verts.new(Vector(p)) for p in pts])
        self._set([f], surf)
        return f

    def quad(self, pts, surf):
        f = self.bm.faces.new([self.bm.verts.new(Vector(p)) for p in pts])
        self._set([f], surf)
        return f

    def panel(self, c, size, surf, thick=0.004, rot=(0, 0, 0)):
        return self.box(c, (size[0], thick, size[1]), surf, rot=rot)

    def finish(self, name):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        for p in me.polygons:
            p.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))
        ob["surfs"] = list(self.surfs)
        return ob


# ================================================================================================ materials
_img_cache = {}


def tex_image(set_id, kind):
    """A Poly Haven texture map (diff / nor_gl / arm) from SourceAssets/Rework2/world/textures."""
    d = os.path.join(TEX, set_id)
    for f in os.listdir(d):
        if f"_{kind}_" in f:
            p = os.path.join(d, f)
            if p not in _img_cache:
                img = bpy.data.images.load(p, check_existing=True)
                img.colorspace_settings.name = "sRGB" if kind == "diff" else "Non-Color"
                _img_cache[p] = img
            return _img_cache[p]
    raise FileNotFoundError(f"{set_id} {kind}")


class NT:
    """Small node-tree builder."""

    def __init__(self, mat):
        self.nt = mat.node_tree
        self.n = self.nt.nodes
        self.l = self.nt.links
        for x in list(self.n):
            self.n.remove(x)

    def node(self, kind, **props):
        nd = self.n.new(kind)
        for k, v in props.items():
            setattr(nd, k, v)
        return nd

    def link(self, a, b):
        self.l.new(a, b)

    def val(self, v):
        nd = self.node("ShaderNodeValue")
        nd.outputs[0].default_value = v
        return nd.outputs[0]

    def rgb(self, c):
        nd = self.node("ShaderNodeRGB")
        nd.outputs[0].default_value = c
        return nd.outputs[0]

    def math(self, op, a, b=None, clamp=False):
        nd = self.node("ShaderNodeMath", operation=op, use_clamp=clamp)
        for i, x in enumerate((a, b)):
            if x is None:
                continue
            if isinstance(x, (int, float)):
                nd.inputs[i].default_value = x
            else:
                self.link(x, nd.inputs[i])
        return nd.outputs[0]

    def mix(self, fac, a, b, blend='MIX'):
        nd = self.node("ShaderNodeMix", data_type='RGBA', blend_type=blend, clamp_factor=True)
        ins = {s.identifier: s for s in nd.inputs}
        for key, x in (("Factor_Float", fac), ("A_Color", a), ("B_Color", b)):
            if isinstance(x, (int, float)):
                ins[key].default_value = x
            elif isinstance(x, tuple):
                ins[key].default_value = x
            else:
                self.link(x, ins[key])
        return {s.identifier: s for s in nd.outputs}["Result_Color"]

    def mixf(self, fac, a, b):
        nd = self.node("ShaderNodeMix", data_type='FLOAT', clamp_factor=True)
        ins = {s.identifier: s for s in nd.inputs}
        for key, x in (("Factor_Float", fac), ("A_Float", a), ("B_Float", b)):
            if isinstance(x, (int, float)):
                ins[key].default_value = x
            else:
                self.link(x, ins[key])
        return {s.identifier: s for s in nd.outputs}["Result_Float"]

    def ramp(self, x, lo, hi):
        """Smooth 0..1 step of x between lo and hi."""
        nd = self.node("ShaderNodeMapRange", interpolation_type='SMOOTHSTEP', clamp=True)
        self.link(x, nd.inputs["Value"])
        nd.inputs["From Min"].default_value = lo
        nd.inputs["From Max"].default_value = hi
        return nd.outputs["Result"]

    def noise(self, vec, scale, detail=6.0, rough=0.55, dist=0.0, stretch=None):
        v = vec
        if stretch:
            mp = self.node("ShaderNodeMapping")
            mp.inputs["Scale"].default_value = stretch
            self.link(vec, mp.inputs["Vector"])
            v = mp.outputs[0]
        nd = self.node("ShaderNodeTexNoise")
        nd.inputs["Scale"].default_value = scale
        nd.inputs["Detail"].default_value = detail
        nd.inputs["Roughness"].default_value = rough
        nd.inputs["Distortion"].default_value = dist
        self.link(v, nd.inputs["Vector"])
        return nd.outputs["Fac"]

    def image(self, img, vec, box=True):
        nd = self.node("ShaderNodeTexImage", image=img)
        if box:
            nd.projection = 'BOX'
            nd.projection_blend = 0.25
        self.link(vec, nd.inputs["Vector"])
        return nd.outputs["Color"]

    def sep(self, col):
        nd = self.node("ShaderNodeSeparateColor")
        self.link(col, nd.inputs[0])
        return nd.outputs


# surface library: kind and look of every material a kit prop can use
SURF = {
    # paints over steel or cast iron
    "post_red": dict(kind="paint", color=srgb(158, 20, 24), rough=0.34, chip=0.55, rust=0.5, dirt=0.75),
    "paint_black": dict(kind="paint", color=srgb(26, 26, 27), rough=0.42, chip=0.55, rust=0.6, dirt=0.6),
    "paint_black_gloss": dict(kind="paint", color=srgb(20, 20, 21), rough=0.3, chip=0.4, rust=0.4, dirt=0.55),
    "paint_gold": dict(kind="paint", color=srgb(176, 138, 58), rough=0.4, chip=0.5, rust=0.3, dirt=0.5),
    "paint_white": dict(kind="paint", color=srgb(214, 214, 206), rough=0.42, chip=0.5, rust=0.45, dirt=0.85),
    "paint_yellow": dict(kind="paint", color=srgb(206, 160, 28), rough=0.48, chip=0.9, rust=0.9, dirt=0.9),
    "paint_green": dict(kind="paint", color=srgb(38, 64, 48), rough=0.45, chip=0.5, rust=0.5, dirt=0.7),
    "paint_grey": dict(kind="paint", color=srgb(84, 88, 92), rough=0.45, chip=0.4, rust=0.4, dirt=0.7),
    "powder_dark": dict(kind="paint", color=srgb(44, 47, 50), rough=0.5, chip=0.25, rust=0.25, dirt=0.6),
    "paint_blue": dict(kind="paint", color=srgb(32, 58, 120), rough=0.4, chip=0.4, rust=0.4, dirt=0.6),
    # bare metals
    "galv": dict(kind="galv", color=srgb(150, 152, 150), rough=0.5, dirt=0.7),
    "steel": dict(kind="galv", color=srgb(120, 122, 124), rough=0.38, dirt=0.4),
    "alu": dict(kind="galv", color=srgb(170, 172, 175), rough=0.32, dirt=0.5),
    "rust": dict(kind="tex", tex="rusty_metal_02", tile=1.0, tint=(1, 1, 1, 1), dirt=0.3),
    # plastics and rubber
    "plastic_black": dict(kind="plastic", color=srgb(32, 33, 34), rough=0.55, dirt=0.8),
    "plastic_grey": dict(kind="plastic", color=srgb(78, 80, 80), rough=0.55, dirt=0.8),
    "plastic_green": dict(kind="plastic", color=srgb(38, 72, 44), rough=0.55, dirt=0.8),
    "plastic_blue": dict(kind="plastic", color=srgb(30, 62, 122), rough=0.5, dirt=0.8),
    "plastic_brown": dict(kind="plastic", color=srgb(84, 56, 36), rough=0.55, dirt=0.8),
    "plastic_orange": dict(kind="plastic", color=srgb(214, 72, 22), rough=0.5, dirt=0.7),
    "plastic_red": dict(kind="plastic", color=srgb(176, 26, 22), rough=0.5, dirt=0.7),
    "plastic_white": dict(kind="plastic", color=srgb(210, 210, 204), rough=0.5, dirt=0.9),
    "reflective_white": dict(kind="plastic", color=srgb(226, 226, 220), rough=0.3, dirt=0.6),
    "rubber": dict(kind="plastic", color=srgb(20, 20, 20), rough=0.88, dirt=0.6),
    # masonry, timber, cloth
    "concrete": dict(kind="tex", tex="concrete_floor_02", tile=1.4, tint=(1, 1, 1, 1), dirt=0.6),
    "concrete_smooth": dict(kind="tex", tex="brushed_concrete", tile=1.2, tint=(1, 1, 1, 1), dirt=0.6),
    "wood": dict(kind="tex", tex="weathered_brown_planks", tile=1.4, tint=(1, 1, 1, 1), dirt=0.5),
    "wood_ply": dict(kind="tex", tex="plywood", tile=1.0, tint=(1, 1, 1, 1), dirt=0.5),
    "wood_pale": dict(kind="tex", tex="plywood", tile=1.4, tint=(0.82, 0.72, 0.58, 1), dirt=0.5),
    "linen": dict(kind="tex", tex="rough_linen", tile=0.5, desat=1.0, tint=(1.35, 1.3, 1.2, 1), dirt=0.6, blood=0.0),
    "linen_bloody": dict(kind="tex", tex="rough_linen", tile=0.5, desat=1.0, tint=(1.35, 1.3, 1.2, 1), dirt=0.6, blood=0.8),
    "hessian": dict(kind="tex", tex="rough_linen", tile=0.35, desat=1.0, tint=(0.95, 0.78, 0.52, 1), dirt=0.8),
    "dark_glass": dict(kind="plastic", color=srgb(14, 16, 18), rough=0.08, dirt=0.4),
    "lens_red": dict(kind="plastic", color=srgb(70, 8, 8), rough=0.12, dirt=0.3),
    "lens_amber": dict(kind="plastic", color=srgb(90, 50, 6), rough=0.12, dirt=0.3),
    "lens_green": dict(kind="plastic", color=srgb(8, 50, 34), rough=0.12, dirt=0.3),
    "wood_dark": dict(kind="tex", tex="weathered_brown_planks", tile=1.6, tint=(0.55, 0.45, 0.38, 1), dirt=0.5),
    "brick": dict(kind="tex", tex="concrete_floor_02", tile=0.8, tint=(0.95, 0.5, 0.38, 1), dirt=0.6),
}


def build_material(name, spec):
    """A Cycles material for baking: the photo material plus the shared weathering layer."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = NT(m)
    out = t.node("ShaderNodeOutputMaterial")
    bsdf = t.node("ShaderNodeBsdfPrincipled")
    t.link(bsdf.outputs[0], out.inputs["Surface"])
    tc = t.node("ShaderNodeTexCoord")
    obj = tc.outputs["Object"]
    sepz = t.node("ShaderNodeSeparateXYZ")
    t.link(obj, sepz.inputs[0])
    z = sepz.outputs["Z"]
    geo = t.node("ShaderNodeNewGeometry")
    nz = t.node("ShaderNodeSeparateXYZ")
    t.link(geo.outputs["Normal"], nz.inputs[0])
    upness = nz.outputs["Z"]

    # weathering masks shared by every kind
    ao = t.node("ShaderNodeAmbientOcclusion", samples=8, only_local=True)
    ao.inputs["Distance"].default_value = 0.12
    cavity = t.math('SUBTRACT', 1.0, ao.outputs["AO"], clamp=True)
    # two bevel nodes: one rounds the shading normal (its input is the surface normal, which itself depends on the
    # rust mask), one only finds the edges. Sharing one made a cycle (edge -> chip -> rust -> normal -> bevel) and
    # Cycles shaded the whole paint material black.
    bev = t.node("ShaderNodeBevel", samples=4)
    bev.inputs["Radius"].default_value = 0.008
    bev_edge = t.node("ShaderNodeBevel", samples=4)
    bev_edge.inputs["Radius"].default_value = 0.012
    dot = t.node("ShaderNodeVectorMath", operation='DOT_PRODUCT')
    t.link(bev_edge.outputs[0], dot.inputs[0])
    t.link(geo.outputs["Normal"], dot.inputs[1])
    edge = t.ramp(t.math('SUBTRACT', 1.0, dot.outputs["Value"]), 0.004, 0.05)
    big = t.noise(obj, 2.2, 6, 0.6)
    fine = t.noise(obj, 28.0, 8, 0.65)
    streak = t.noise(obj, 6.0, 4, 0.5, stretch=(6.0, 6.0, 0.35))
    ground = t.math('SUBTRACT', 1.0, t.ramp(z, 0.0, 0.45), clamp=True)
    dirt_amt = spec.get("dirt", 0.6)
    dirt = t.math('MULTIPLY',
                  t.math('ADD', t.math('ADD', t.math('MULTIPLY', ground, t.ramp(big, 0.35, 0.65)),
                                       t.math('MULTIPLY', cavity, 0.9)),
                         t.math('MULTIPLY', t.ramp(streak, 0.55, 0.75), t.math('SUBTRACT', 1.0, t.ramp(upness, 0.3, 0.8), clamp=True))),
                  dirt_amt, clamp=True)
    dirt_col = srgb(70, 62, 50)

    kind = spec["kind"]
    if kind == "paint":
        mvec = t.node("ShaderNodeMapping")
        mvec.inputs["Scale"].default_value = (1.0, 1.0, 1.0)
        t.link(obj, mvec.inputs["Vector"])
        bare = t.image(tex_image("metal_plate", "diff"), mvec.outputs[0])
        rust = t.image(tex_image("rusty_metal_02", "diff"), mvec.outputs[0])
        rust_n = t.image(tex_image("rusty_metal_02", "nor_gl"), mvec.outputs[0])
        # chips mostly on edges; away from them only where the fine noise peaks (a few, not a leopard's coat)
        chip = t.math('MULTIPLY', t.ramp(t.math('ADD', t.math('MULTIPLY', edge, 1.3), t.math('MULTIPLY', fine, 0.7)), 1.12, 1.3), spec.get("chip", 0.5), clamp=True)
        rustm = t.math('MULTIPLY', t.ramp(t.math('ADD', t.math('MULTIPLY', cavity, 1.2), t.math('MULTIPLY', t.math('MULTIPLY', big, fine), 1.4)), 0.75, 1.0),
                       spec.get("rust", 0.5), clamp=True)
        rustm = t.math('MAXIMUM', rustm, t.math('MULTIPLY', chip, 0.6))
        paint = t.mix(t.math('MULTIPLY', big, 0.18), spec["color"], t.mix(0.5, spec["color"], (0.5, 0.5, 0.5, 1), 'MULTIPLY'))
        # sun-faded tops
        paint = t.mix(t.math('MULTIPLY', t.ramp(upness, 0.6, 0.98), 0.12), paint, (0.75, 0.73, 0.7, 1), 'SCREEN')
        col = t.mix(chip, paint, bare)
        col = t.mix(rustm, col, rust)
        rough = t.mixf(chip, t.math('ADD', spec["rough"], t.math('MULTIPLY', fine, 0.12)), 0.45)
        rough = t.mixf(rustm, rough, 0.88)
        metal = t.math('MULTIPLY', chip, t.math('SUBTRACT', 1.0, rustm, clamp=True))
        nmap = t.node("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.9
        t.link(rust_n, nmap.inputs["Color"])
        bump = t.node("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.08
        bump.inputs["Distance"].default_value = 0.002
        t.link(fine, bump.inputs["Height"])
        nsel = t.node("ShaderNodeMix", data_type='VECTOR', clamp_factor=True)
        ins = {s.identifier: s for s in nsel.inputs}
        t.link(rustm, ins["Factor_Float"])
        t.link(bump.outputs[0], ins["A_Vector"])
        t.link(nmap.outputs[0], ins["B_Vector"])
        normal_in = {s.identifier: s for s in nsel.outputs}["Result_Vector"]
    elif kind == "galv":
        bare = t.image(tex_image("metal_plate", "diff"), obj)
        spang = t.node("ShaderNodeTexVoronoi")
        spang.inputs["Scale"].default_value = 60.0
        t.link(obj, spang.inputs["Vector"])
        g = t.mix(0.65, bare, spec["color"])
        g = t.mix(t.math('MULTIPLY', spang.outputs["Distance"], 0.25), g, (0.85, 0.86, 0.86, 1), 'SCREEN')
        white = t.math('MULTIPLY', t.ramp(t.math('ADD', cavity, t.math('MULTIPLY', big, 0.6)), 0.7, 1.0), 0.6)
        col = t.mix(white, g, srgb(196, 196, 188))
        rough = t.mixf(white, t.math('ADD', spec["rough"], t.math('MULTIPLY', spang.outputs["Distance"], 0.15)), 0.8)
        metal = t.math('SUBTRACT', 1.0, white, clamp=True)
        bump = t.node("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.05
        t.link(fine, bump.inputs["Height"])
        normal_in = bump.outputs[0]
    elif kind == "plastic":
        c = t.mix(t.math('MULTIPLY', big, 0.16), spec["color"], t.mix(0.5, spec["color"], (0.4, 0.4, 0.4, 1), 'MULTIPLY'))
        c = t.mix(t.math('MULTIPLY', t.ramp(upness, 0.6, 0.98), 0.14), c, (0.7, 0.7, 0.68, 1), 'SCREEN')
        scr = t.noise(obj, 40.0, 2, 0.5, stretch=(1.0, 14.0, 1.0))
        scratches = t.math('MULTIPLY', t.ramp(scr, 0.7, 0.74), 0.12)
        col = t.mix(scratches, c, (0.55, 0.55, 0.55, 1), 'SCREEN')
        rough = t.math('ADD', spec["rough"], t.math('ADD', t.math('MULTIPLY', fine, 0.1), t.math('MULTIPLY', scratches, 0.3)))
        metal = t.val(0.0)
        bump = t.node("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.06
        t.link(fine, bump.inputs["Height"])
        normal_in = bump.outputs[0]
    else:  # photo texture: wood, concrete, cloth, rust
        mv = t.node("ShaderNodeMapping")
        mv.inputs["Scale"].default_value = (1.0 / spec["tile"],) * 3
        t.link(obj, mv.inputs["Vector"])
        d = t.image(tex_image(spec["tex"], "diff"), mv.outputs[0])
        arm = t.sep(t.image(tex_image(spec["tex"], "arm"), mv.outputs[0]))
        n = t.image(tex_image(spec["tex"], "nor_gl"), mv.outputs[0])
        if spec.get("desat"):
            bw = t.node("ShaderNodeRGBToBW")
            t.link(d, bw.inputs[0])
            d = t.mix(spec["desat"], d, bw.outputs[0])
        col = t.mix(1.0, d, spec.get("tint", (1, 1, 1, 1)), 'MULTIPLY')
        col = t.mix(arm[0], (0.4, 0.4, 0.4, 1), col)  # fold the photo's own AO in
        rough = arm[1]
        metal = arm[2]
        nmap = t.node("ShaderNodeNormalMap")
        t.link(n, nmap.inputs["Color"])
        normal_in = nmap.outputs[0]
        if spec.get("blood", 0) > 0:
            bl = t.math('MULTIPLY', t.ramp(t.noise(obj, 1.6, 8, 0.7, 0.4), 0.62, 0.7), spec["blood"])
            col = t.mix(bl, col, srgb(70, 8, 8))
            rough = t.mixf(bl, rough, 0.35)

    col = t.mix(dirt, col, t.mix(0.6, dirt_col, col, 'MULTIPLY'))
    rough = t.mixf(dirt, rough, 0.92)
    t.link(normal_in, bev.inputs["Normal"])
    t.link(col, bsdf.inputs["Base Color"])
    t.link(rough, bsdf.inputs["Roughness"])
    t.link(metal, bsdf.inputs["Metallic"])
    t.link(bev.outputs[0], bsdf.inputs["Normal"])
    # emission paths for the bakes Cycles can't do directly: metallic, and the base colour (a DIFFUSE colour bake
    # is base x (1 - metallic), so bare metal came out black)
    em = t.node("ShaderNodeEmission")
    em.name = "BakeEmit"
    t.link(metal, em.inputs["Color"])
    ec = t.node("ShaderNodeEmission")
    ec.name = "BakeEmitColor"
    t.link(col, ec.inputs["Color"])
    m["bsdf"] = bsdf.name
    m["out"] = out.name
    return m


# ================================================================================================ bake + export
def setup_cycles():
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    try:
        if OPTS.get("device", "gpu") == "cpu":
            raise RuntimeError("CPU asked for")
        prefs = bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type = 'OPTIX'
        prefs.refresh_devices()
        for d in prefs.devices:
            d.use = d.type in ('OPTIX',)
        sc.cycles.device = 'GPU'
    except Exception as e:
        print("GPU unavailable, CPU bake:", e)
        sc.cycles.device = 'CPU'
    sc.cycles.samples = 8
    sc.cycles.use_denoising = False
    sc.render.bake.margin = 6
    sc.render.bake.use_clear = True
    w = bpy.data.worlds.new("bakeworld")
    w.use_nodes = True
    sc.world = w


def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.curves):
        for x in list(coll):
            if x.users == 0:
                coll.remove(x)
    for im in list(bpy.data.images):
        if im.users == 0 and im.filepath not in _img_cache:
            bpy.data.images.remove(im)


def new_image(name, res, colour):
    img = bpy.data.images.new(name, res, res, alpha=True, float_buffer=False)
    img.colorspace_settings.name = colour
    return img


def bake_pass(ob, img, kind, samples, pass_filter=None):
    for slot in ob.material_slots:
        nt = slot.material.node_tree
        nd = nt.nodes.get("BakeTarget")
        if nd is None:
            nd = nt.nodes.new("ShaderNodeTexImage")
            nd.name = "BakeTarget"
        nd.image = img
        nt.nodes.active = nd
    bpy.context.scene.cycles.samples = samples
    kw = dict(type=kind, margin=6, use_clear=True)
    if pass_filter:
        kw["pass_filter"] = pass_filter
    bpy.ops.object.bake(**kw)


def set_emit(ob, on, node="BakeEmit"):
    """Switch every material to output one of its emission bake paths (metallic or base colour), or back."""
    for slot in ob.material_slots:
        nt = slot.material.node_tree
        out = nt.nodes[slot.material["out"]]
        for l in list(out.inputs["Surface"].links):
            nt.links.remove(l)
        src = nt.nodes[node] if on else nt.nodes[slot.material["bsdf"]]
        nt.links.new(src.outputs[0], out.inputs["Surface"])


def pixels(img):
    w, h = img.size
    return np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)


def save_png(arr, path, colour):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = colour
    img.pixels = np.clip(arr, 0, 1).ravel()
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def bake_set(ob, name, res, d):
    """Bakes albedo, roughness, metallic, normal and AO of ob onto its UVs and writes the three Unity maps."""
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    t0 = time.time()
    alb = new_image(name + "_alb", res, "sRGB")
    set_emit(ob, True, "BakeEmitColor")
    bake_pass(ob, alb, 'EMIT', 4)
    set_emit(ob, False)
    rough = new_image(name + "_rough", res, "Non-Color")
    bake_pass(ob, rough, 'ROUGHNESS', 4)
    nrm = new_image(name + "_nrm", res, "Non-Color")
    bake_pass(ob, nrm, 'NORMAL', 8)
    ao = new_image(name + "_ao", res, "Non-Color")
    bpy.context.scene.world.light_settings.distance = 0.35
    bake_pass(ob, ao, 'AO', 24)
    set_emit(ob, True)
    met = new_image(name + "_met", res, "Non-Color")
    bake_pass(ob, met, 'EMIT', 2)
    set_emit(ob, False)
    A, R, N, O, M = pixels(alb), pixels(rough), pixels(nrm), pixels(ao), pixels(met)
    print("  means: albedo %s rough %.3f normal %s ao %.3f metal %.3f" % (
        np.round(A[..., :3].reshape(-1, 3).mean(0), 3), R[..., 0].mean(), np.round(N[..., :3].reshape(-1, 3).mean(0), 3), O[..., 0].mean(), M[..., 0].mean()))
    occ = O[..., 0:1]
    albedo = A.copy()
    albedo[..., :3] = A[..., :3] * (0.55 + 0.45 * occ)
    albedo[..., 3] = 1.0
    mask = np.zeros_like(A)
    mask[..., 0] = M[..., 0]
    mask[..., 1] = occ[..., 0]
    mask[..., 2] = 0.0
    mask[..., 3] = 1.0 - R[..., 0]
    N[..., 3] = 1.0
    save_png(albedo, os.path.join(d, f"{name}_albedo.png"), "sRGB")
    save_png(N, os.path.join(d, f"{name}_normal.png"), "Non-Color")
    save_png(mask, os.path.join(d, f"{name}_mask.png"), "Non-Color")
    for im in (alb, rough, nrm, ao, met):
        bpy.data.images.remove(im)
    print(f"  baked {name} at {res}px in {time.time() - t0:.1f}s")


def preview_material(name, d, slot_name="Body"):
    """The final in-game look (baked maps on a plain principled shader) for the preview render."""
    m = bpy.data.materials.new(f"{name}_final")
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    def img(f, cs):
        im = bpy.data.images.load(os.path.join(d, f))
        im.colorspace_settings.name = cs
        nd = nt.nodes.new("ShaderNodeTexImage")
        nd.image = im
        return nd
    a = img(f"{name}_albedo.png", "sRGB")
    nt.links.new(a.outputs["Color"], b.inputs["Base Color"])
    mk = img(f"{name}_mask.png", "Non-Color")
    sp = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(mk.outputs["Color"], sp.inputs[0])
    nt.links.new(sp.outputs[0], b.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = 'SUBTRACT'
    inv.inputs[0].default_value = 1.0
    nt.links.new(mk.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], b.inputs["Roughness"])
    n = img(f"{name}_normal.png", "Non-Color")
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(n.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs[0], b.inputs["Normal"])
    return m


def slot_material(slot):
    """Non-baked slot materials: named after the slot, Unity sets them up."""
    if slot in bpy.data.materials:
        return bpy.data.materials[slot]
    m = bpy.data.materials.new(slot)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    if slot == "Glass":
        b.inputs["Base Color"].default_value = (0.6, 0.7, 0.72, 1)
        b.inputs["Roughness"].default_value = 0.05
        b.inputs["Alpha"].default_value = 0.25
    elif slot == "Light":
        b.inputs["Emission Color"].default_value = (1.0, 0.92, 0.8, 1)
        b.inputs["Emission Strength"].default_value = 2.0
    elif slot.startswith("Sign"):
        b.inputs["Base Color"].default_value = (0.9, 0.9, 0.9, 1)
    return m


MANIFEST = {}


def make_prop(name, body, extras=None, res=1024, lod1=0.4, collider="box", variants=None):
    """body(lod) -> Geo of the baked part; extras(lod) -> {slot: Geo} of glass/light/sign parts.
    Variants: {suffix: {surf_old: surf_new}} rebake the same geometry with other surfaces (colour versions)."""
    t0 = time.time()
    res = int(res * RES_SCALE)
    names = [name] + [name + s for s in (variants or {})]
    for vi, vname in enumerate(names):
        if ONLY and vname not in ONLY and name not in ONLY:
            continue
        clear_scene()
        swap = (variants or {}).get(vname[len(name):], {}) if vi > 0 else {}
        g = body(0)
        ob = g.finish(vname + "_bake")
        mats = []
        for sname in ob["surfs"]:
            sname2 = swap.get(sname, sname)
            mats.append(build_material(f"{vname}_{sname2}", SURF[sname2]))
        for mm in mats:
            ob.data.materials.append(mm)
        if getattr(body, "cloth", None):
            # a simulated sheet joins the body before the UVs and the bake
            sheet = covered_body_mesh()
            lm = build_material(f"{vname}_{body.cloth}", SURF[body.cloth])
            sheet.data.materials.append(lm)
            for p in sheet.data.polygons:
                p.use_smooth = True
            bpy.ops.object.select_all(action='DESELECT')
            sheet.select_set(True)
            ob.select_set(True)
            bpy.context.view_layer.objects.active = ob
            bpy.ops.object.join()
        # UVs for the bake: every face gets its share of the texture by area
        bpy.context.view_layer.objects.active = ob
        ob.select_set(True)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.006, area_weight=0.0, scale_to_bounds=False)
        bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
        bpy.ops.object.mode_set(mode='OBJECT')
        d = os.path.join(OUT, vname)
        os.makedirs(d, exist_ok=True)
        if "debugrender" in OPTS:
            debug_render(ob, OPTS["debugrender"])
        bake_set(ob, vname, res, d)
        final = preview_material(vname, d)
        ob.data.materials.clear()
        ob.data.materials.append(final)
        final.name = "Body"
        # non-baked parts (glass, lamp diffusers, sign faces) join the body as extra material slots
        if extras:
            for slot, eg in extras(0).items():
                eo = eg.finish(f"{vname}_{slot}")
                eo.data.materials.append(slot_material(slot))
                for uvl in (eo.data.uv_layers if eo.data.uv_layers else []):
                    pass
                if not eo.data.uv_layers:
                    eo.data.uv_layers.new(name="UVMap")
                bpy.ops.object.select_all(action='DESELECT')
                eo.select_set(True)
                bpy.context.view_layer.objects.active = eo
                if slot.startswith("Sign"):
                    if getattr(eg, "sign", None):
                        sign_face_uv(eo, *eg.sign)
                    else:
                        sign_uv(eo, getattr(eg, "rect", None))
                ob.select_set(True)
                bpy.context.view_layer.objects.active = ob
                bpy.ops.object.join()
        finish_prop(ob, vname, d, lod1, collider, t0)


def finish_prop(ob, vname, d, lod1, collider, t0):
    """LOD1 by decimation (same UVs, same textures), the FBX, and the manifest entry."""
    if True:
        ob.name = vname + "_LOD0"
        ob.data.name = vname + "_LOD0"
        lod = ob.copy()
        lod.data = ob.data.copy()
        bpy.context.scene.collection.objects.link(lod)
        lod.name = vname + "_LOD1"
        lod.data.name = vname + "_LOD1"
        dec = lod.modifiers.new("dec", 'DECIMATE')
        dec.ratio = lod1
        dec.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = lod
        bpy.ops.object.select_all(action='DESELECT')
        lod.select_set(True)
        bpy.ops.object.modifier_apply(modifier="dec")
        lod.data.set_sharp_from_angle(angle=math.radians(35))
        root = bpy.data.objects.new("Kit_" + vname, None)
        bpy.context.scene.collection.objects.link(root)
        ob.parent = root
        lod.parent = root
        tris = [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (ob, lod)]
        bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
        mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
        mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        export(root, os.path.join(d, f"{vname}.fbx"))
        slots = [s.material.name.split(".")[0] for s in ob.material_slots]
        # Unity axes: x = Blender x, y = Blender z, z = -Blender y (front)
        MANIFEST[vname] = dict(slots=slots, tris=tris, collider=collider,
                               min=[mn.x, mn.z, -mx.y], max=[mx.x, mx.z, -mn.y])
        print(f"PROP {vname}: tris {tris[0]} / {tris[1]}, slots {slots}, size {mx - mn}, {time.time() - t0:.1f}s")
        if PREVIEW:
            PREVIEW_OBJS.setdefault(vname, os.path.join(d, f"{vname}.fbx"))


PREVIEW_OBJS = {}


def ph_prop(name, ph_id, res=1024, lod1=0.4, collider="box", budget=6000, tint=None, yaw=0.0, scale=1.0):
    """A Poly Haven CC0 model brought into the kit: joined, set on the ground at its centre, cut down to the
    triangle budget, then re-baked into the kit's own texture layout so it gets the same AO and maps as the rest."""
    if ONLY and name not in ONLY:
        return
    t0 = time.time()
    clear_scene()
    src = os.path.join(PH, ph_id)
    gl = [f for f in os.listdir(src) if f.endswith(".gltf")][0]
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, gl))
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(obs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    for o in list(bpy.context.scene.objects):
        if o != ob:
            bpy.data.objects.remove(o, do_unlink=True)
    me = ob.data
    if scale != 1.0 or yaw:
        me.transform(Matrix.Rotation(math.radians(yaw), 4, 'Z') @ Matrix.Scale(scale, 4))
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    me.transform(Matrix.Translation((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs))))
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    if tris > budget:
        dec = ob.modifiers.new("dec", 'DECIMATE')
        dec.ratio = budget / tris
        dec.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier="dec")
    orig = me.uv_layers[0].name
    for m in me.materials:
        nt = m.node_tree
        bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
        out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
        # textures read the model's own UVs explicitly; the bake writes into a fresh layout
        for n in list(nt.nodes):
            if n.type == 'TEX_IMAGE' and not n.inputs["Vector"].is_linked:
                uvn = nt.nodes.new("ShaderNodeUVMap")
                uvn.uv_map = orig
                nt.links.new(uvn.outputs[0], n.inputs["Vector"])
        if tint:
            for l in list(bsdf.inputs["Base Color"].links):
                src_col = l.from_socket
                nt.links.remove(l)
                bw = nt.nodes.new("ShaderNodeRGBToBW")
                nt.links.new(src_col, bw.inputs[0])
                mul = nt.nodes.new("ShaderNodeMix")
                mul.data_type = 'RGBA'
                mul.blend_type = 'MULTIPLY'
                ins = {s.identifier: s for s in mul.inputs}
                ins["Factor_Float"].default_value = 1.0
                # lift the (black) photo to mid grey so the bag colour shows, keep its creases
                lift = nt.nodes.new("ShaderNodeMath")
                lift.operation = 'MULTIPLY_ADD'
                lift.inputs[1].default_value = 2.5
                lift.inputs[2].default_value = 0.35
                nt.links.new(bw.outputs[0], lift.inputs[0])
                nt.links.new(lift.outputs[0], ins["A_Color"])
                ins["B_Color"].default_value = tint
                nt.links.new({s.identifier: s for s in mul.outputs}["Result_Color"], bsdf.inputs["Base Color"])
            if not bsdf.inputs["Base Color"].is_linked:
                bsdf.inputs["Base Color"].default_value = tint
        em = nt.nodes.new("ShaderNodeEmission")
        em.name = "BakeEmit"
        mi = bsdf.inputs["Metallic"]
        if mi.is_linked:
            nt.links.new(mi.links[0].from_socket, em.inputs["Color"])
        else:
            v = mi.default_value
            em.inputs["Color"].default_value = (v, v, v, 1)
        ec = nt.nodes.new("ShaderNodeEmission")
        ec.name = "BakeEmitColor"
        bc = bsdf.inputs["Base Color"]
        if bc.is_linked:
            nt.links.new(bc.links[0].from_socket, ec.inputs["Color"])
        else:
            ec.inputs["Color"].default_value = bc.default_value
        m["bsdf"] = bsdf.name
        m["out"] = out.name
    bake_uv = me.uv_layers.new(name="BakeUV")
    me.uv_layers.active = bake_uv
    bake_uv.active_render = True
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.006, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    d = os.path.join(OUT, name)
    os.makedirs(d, exist_ok=True)
    bake_set(ob, name, int(res * RES_SCALE), d)
    # only the bake layout goes to the game
    me.uv_layers.remove(me.uv_layers[orig])
    final = preview_material(name, d)
    me.materials.clear()
    me.materials.append(final)
    final.name = "Body"
    for p in me.polygons:
        p.use_smooth = True
    finish_prop(ob, name, d, lod1, collider, t0)


# Poly Haven models (CC0) in the kit: name, asset id, texture size, LOD1 ratio, collider, triangle budget, extras
PH_PROPS = [
    ("BinBag", "trashbag", 512, 0.45, "none", 2500, {}),
    ("BinBagGreen", "trashbag", 512, 0.45, "none", 2500, {"tint": srgb(60, 120, 64)}),
    ("BinBagPink", "trashbag", 512, 0.45, "none", 2500, {"tint": srgb(214, 110, 150)}),
    ("CardboardBox", "cardboard_box_01", 512, 0.4, "box", 3000, {}),
    ("Suitcase", "vintage_suitcase", 1024, 0.4, "none", 4000, {}),
    ("ConcreteBarrier", "concrete_road_barrier", 1024, 0.35, "box", 5000, {}),
    ("Crate", "wooden_crate_01", 512, 0.4, "box", 3000, {}),
    ("ParkBench", "painted_wooden_bench", 1024, 0.5, "box", 3000, {}),
    ("CoveredCar", "covered_car", 1024, 0.4, "box", 6000, {}),
    ("CabinetGreen", "utility_box_02", 1024, 0.5, "box", 4000, {}),
    ("CabinetGrey", "utility_box_01", 1024, 0.5, "box", 4000, {}),
    ("Manhole", "water_manhole_cover", 512, 0.5, "none", 2000, {}),
    ("Barrel", "Barrel_01", 512, 0.5, "capsule", 2500, {}),
    ("Tyre", "old_tyre", 512, 0.5, "none", 2000, {}),
    ("CementBag", "cement_bag", 512, 0.5, "none", 1000, {}),
    ("Wheelchair", "wheelchair_01", 1024, 0.4, "box", 6000, {}),
    ("WetFloorSign", "WetFloorSign_01", 512, 0.5, "none", 500, {}),
    ("Jerrycan", "metal_jerrycan", 512, 0.4, "none", 3000, {}),
    ("GardenGnome", "garden_gnome", 512, 0.4, "none", 3000, {}),
    ("MedicalBox", "medical_box", 512, 0.5, "none", 2000, {}),
    ("Dustbin", "metal_trash_can", 1024, 0.4, "capsule", 5000, {}),
    ("LampHeritage", "street_lamp_01", 1024, 0.4, "capsule", 6000, {}),
    ("IronGate", "large_iron_gate", 1024, 0.4, "box", 8000, {}),
]


def debug_render(ob, path):
    """Cycles render of the bake materials themselves (before baking), to check the look at the source."""
    sc = bpy.context.scene
    sun = bpy.data.objects.new("dbg_sun", bpy.data.lights.new("dbg_sun", 'SUN'))
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(50), 0, math.radians(-30))
    sc.collection.objects.link(sun)
    sc.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.52, 0.55, 1)
    cam = bpy.data.objects.new("dbg_cam", bpy.data.cameras.new("dbg_cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    ctr = sum(bb, Vector()) / 8
    size = max((bb[6] - bb[0]).length, 0.5)
    cam.location = ctr + Vector((size * 0.6, -size * 1.4, size * 0.4))
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.resolution_x = sc.render.resolution_y = 640
    sc.cycles.samples = 32
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(sun)
    bpy.data.objects.remove(cam)


def sign_face_uv(eo, cell, S, cx, cz):
    """Maps a sign face (in the XZ plane, facing -Y) onto its cell of the 4 x 4 sign atlas: S metres = one cell."""
    me = eo.data
    uv = me.uv_layers.active.data
    u0, v0 = (cell % 4) / 4.0, 1.0 - (cell // 4 + 1) / 4.0
    for p in me.polygons:
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv[li].uv = (u0 + (0.5 + (co.x - cx) / S) * 0.25, v0 + (0.5 + (co.z - cz) / S) * 0.25)


def sign_uv(eo, rect=None):
    """Sign faces map their front onto a rect of the image (planar; the face's widest horizontal axis and Z)."""
    me = eo.data
    uv = me.uv_layers.active.data
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    use_y = (max(ys) - min(ys)) > (max(xs) - min(xs))
    hs = ys if use_y else xs
    h0, h1, z0, z1 = min(hs), max(hs), min(zs), max(zs)
    u0, v0, du, dv = rect if rect else (0.0, 0.0, 1.0, 1.0)
    for p in me.polygons:
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            h = co.y if use_y else co.x
            uv[li].uv = (u0 + du * (h - h0) / max(1e-4, h1 - h0), v0 + dv * (co.z - z0) / max(1e-4, z1 - z0))


def export(root, path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'EMPTY', 'MESH'},
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             bake_space_transform=True, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False,
                             use_tspace=True, path_mode='STRIP')


# ================================================================================================ the props
# Conventions: metres, origin on the ground at the footprint centre, the prop's front faces Blender -Y
# (Unity +Z). Every lod argument is 0 (the LOD1 copy is decimated from LOD0 so the UVs match).

def pillar_box(lod):
    """A cast-iron pillar box (Type A proportions, 1.6 m, 0.52 m wide), painted red with a black base band.
    No royal cypher, no ROYAL MAIL lettering (IP); a blank collection plate."""
    g = Geo()
    S = 48
    # base band and body (black base, red above)
    g.lathe([(0.275, -0.05), (0.275, 0.02), (0.262, 0.05), (0.262, 0.16)], "paint_black", S, cap_top=False)
    g.lathe([(0.262, 0.16), (0.255, 0.18), (0.255, 1.32), (0.262, 1.34), (0.272, 1.36), (0.272, 1.40)], "post_red", S, cap_top=False)
    # cap: overhanging rim, then a dome
    prof = [(0.272, 1.40), (0.292, 1.41), (0.292, 1.44), (0.27, 1.45)]
    for i in range(1, 9):
        a = i / 8 * math.pi / 2
        prof.append((0.27 * math.cos(a) + 0.0001, 1.45 + 0.15 * math.sin(a)))
    g.lathe(prof, "post_red", S)
    # finial knob
    g.lathe([(0.03, 1.598), (0.04, 1.61), (0.03, 1.635), (0.001, 1.64)], "post_red", 16, cap_top=False)
    # aperture: a hood over a dark slot on the front (-Y), at 1.22 m
    g.box((0, -0.262, 1.27), (0.30, 0.05, 0.022), "post_red", bevel=0.006, segs=2)
    g.box((0, -0.248, 1.225), (0.25, 0.03, 0.05), "paint_black", bevel=0.004)
    g.box((0, -0.256, 1.195), (0.30, 0.03, 0.018), "post_red", bevel=0.005, segs=2)
    # collection plate (blank) and the door outline as raised beads
    g.box((0, -0.258, 1.08), (0.17, 0.012, 0.11), "paint_white", bevel=0.003)
    for zz in (0.30, 1.0):
        g.box((0, -0.255, zz), (0.36, 0.016, 0.014), "post_red", bevel=0.004)
    for xx in (-0.18, 0.18):
        g.box((xx, -0.248, 0.65), (0.014, 0.016, 0.7), "post_red", rot=(0, 0, math.copysign(0.6, xx)), bevel=0.004)
    g.cyl((0.12, -0.262, 0.62), 0.018, 0.02, "paint_gold", 12, axis='Y')
    return g


def wheelie_bin(lod, lid_open=0.0):
    """A 240 litre wheelie bin: tapered moulded body, ribs, hinged lid, rear handle, two wheels."""
    g = Geo()
    # body as a loft of rounded rectangles
    levels = [(0.05, 0.50, 0.56), (0.12, 0.52, 0.60), (0.92, 0.58, 0.70), (0.98, 0.60, 0.72)]
    bm = g.bm
    rings = []
    for z, w, dd in levels:
        ring = []
        r = 0.06
        for k in range(32):
            a = 2 * math.pi * k / 32
            cx, cy = math.cos(a), math.sin(a)
            # squircle
            px = math.copysign(abs(cx) ** 0.35, cx) * w / 2
            py = math.copysign(abs(cy) ** 0.35, cy) * dd / 2
            ring.append(bm.verts.new((px, py + 0.02, z)))
        rings.append(ring)
    faces = []
    for i in range(len(rings) - 1):
        for k in range(32):
            faces.append(bm.faces.new((rings[i][k], rings[i][(k + 1) % 32], rings[i + 1][(k + 1) % 32], rings[i + 1][k])))
    faces.append(bm.faces.new(list(reversed(rings[0]))))
    g._set(faces, "body")
    # top lip
    g.box((0, 0.02, 0.985), (0.62, 0.74, 0.03), "body", bevel=0.01, segs=2)
    # lid, hinged at the back (+Y); the front lip overhangs
    hinge = Vector((0, 0.39, 1.0))
    H = Matrix.Translation(hinge) @ Matrix.Rotation(-lid_open, 4, 'X') @ Matrix.Translation(-hinge)
    g.box((0, 0.02, 1.02), (0.63, 0.78, 0.035), "lid", bevel=0.012, segs=2, xf=H)
    g.box((0, -0.36, 1.0), (0.4, 0.04, 0.05), "lid", bevel=0.008, segs=2, xf=H)
    # ribs on the front and the sides
    for x in (-0.18, 0.0, 0.18):
        g.box((x, -0.31, 0.55), (0.03, 0.03, 0.62), "body", rot=(math.radians(-3), 0, 0), bevel=0.008)
    # rear handle bar and its mouldings
    g.tube([(-0.27, 0.43, 0.98), (0.27, 0.43, 0.98)], 0.017, "body", 10)
    for x in (-0.25, 0.25):
        g.box((x, 0.41, 0.95), (0.05, 0.06, 0.08), "body", bevel=0.01)
    # wheels on an axle at the back bottom
    for x in (-0.27, 0.27):
        g.cyl((x, 0.33, 0.1), 0.1, 0.055, "rubber", 20, axis='X')
        g.cyl((math.copysign(0.3, x), 0.33, 0.1), 0.045, 0.012, "plastic_grey", 14, axis='X')
    g.cyl((0, 0.33, 0.1), 0.012, 0.6, "steel", 8, axis='X')
    g.box((0, 0.3, 0.14), (0.5, 0.08, 0.07), "body", bevel=0.01)
    # front foot
    g.box((0, -0.24, 0.025), (0.3, 0.06, 0.05), "body", bevel=0.01)
    return g


def litter_bin(lod):
    """A traditional council litter bin: fluted black body, gold band, domed hood with two apertures."""
    g = Geo()
    S = 40
    g.lathe([(0.29, 0.0), (0.29, 0.06), (0.27, 0.08)], "paint_black", S, cap_top=False)
    # fluted body: the radius ripples round the ring
    bm = g.bm
    rings = []
    for z in (0.08, 0.72):
        ring = []
        for k in range(S * 2):
            a = 2 * math.pi * k / (S * 2)
            r = 0.255 + (0.008 if k % 2 == 0 else -0.004)
            ring.append(bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
        rings.append(ring)
    fs = [bm.faces.new((rings[0][k], rings[0][(k + 1) % (S * 2)], rings[1][(k + 1) % (S * 2)], rings[1][k])) for k in range(S * 2)]
    g._set(fs, "paint_black")
    g.lathe([(0.262, 0.72), (0.27, 0.73), (0.27, 0.80), (0.262, 0.81)], "paint_gold", S, cap_top=False)
    # hood with two apertures front and back (dark openings)
    g.lathe([(0.262, 0.81), (0.262, 0.98), (0.285, 1.0), (0.285, 1.03)], "paint_black", S, cap_top=False)
    prof = [(0.285, 1.03)]
    for i in range(1, 7):
        a = i / 6 * math.pi / 2
        prof.append((0.285 * math.cos(a) + 0.0001, 1.03 + 0.09 * math.sin(a)))
    g.lathe(prof, "paint_black", S)
    for y in (-0.262, 0.262):
        g.box((0, y * 1.005, 0.895), (0.24, 0.02, 0.13), "plastic_black", bevel=0.01)
    # liner rim visible through the opening
    g.lathe([(0.23, 0.86), (0.23, 0.93)], "steel", S, cap_top=False)
    return g


def bollard_cannon(lod):
    """A cast-iron 'cannon' bollard, 0.95 m above the pavement, black with a white reflective ring."""
    g = Geo()
    prof = [(0.13, -0.05), (0.13, 0.04), (0.115, 0.07), (0.105, 0.12), (0.11, 0.6), (0.118, 0.76), (0.124, 0.79),
            (0.135, 0.8), (0.135, 0.84), (0.112, 0.85), (0.1, 0.86)]
    for i in range(1, 8):
        a = i / 7 * math.pi / 2
        prof.append((0.1 * math.cos(a) + 0.0001, 0.86 + 0.09 * math.sin(a)))
    g.lathe(prof, "paint_black", 36)
    g.lathe([(0.1115, 0.64), (0.1135, 0.65), (0.1155, 0.72), (0.1135, 0.73)], "reflective_white", 36, cap_top=False)
    return g


def bollard_steel(lod):
    """A modern steel bollard: 168 mm tube with a domed cap and a reflective band."""
    g = Geo()
    prof = [(0.084, -0.05), (0.084, 0.88)]
    for i in range(1, 6):
        a = i / 5 * math.pi / 2
        prof.append((0.084 * math.cos(a) + 0.0001, 0.88 + 0.04 * math.sin(a)))
    g.lathe(prof, "powder_dark", 32)
    g.lathe([(0.0855, 0.7), (0.0855, 0.78)], "reflective_white", 32, cap_top=False)
    return g


def lamp_column(lod):
    """A UK residential LED street light: 6 m galvanised column, a short bracket and a flat LED lantern over the
    road (front, Blender -Y / Unity +Z). The base door and the ID plate sit on the pavement side."""
    g = Geo()
    S = 20
    g.lathe([(0.095, -0.3), (0.095, 0.02), (0.088, 0.05), (0.085, 1.2), (0.07, 4.0), (0.06, 5.85), (0.055, 5.9)], "galv", S)
    # base door (pavement side, +Y) and an ID plate
    g.box((0, 0.084, 0.75), (0.07, 0.014, 0.35), "galv", bevel=0.004)
    g.box((0, 0.074, 2.4), (0.09, 0.012, 0.16), "paint_yellow", bevel=0.003)
    # bracket: up, then out over the road with a slight rise
    pts = [(0, 0, 5.75), (0, -0.05, 5.92), (0, -0.25, 6.02), (0, -0.7, 6.06), (0, -0.95, 6.08)]
    g.tube(pts, 0.032, "galv", 10)
    # lantern: a slim, slightly tapered housing with a flat diffuser below (the diffuser is the Light slot)
    g.box((0, -1.22, 6.06), (0.26, 0.6, 0.07), "powder_dark", rot=(math.radians(-4), 0, 0), bevel=0.02, segs=3)
    g.box((0, -0.92, 6.08), (0.08, 0.08, 0.06), "powder_dark", bevel=0.01)
    return g


def lamp_light(lod):
    g = Geo()
    g.box((0, -1.24, 6.02), (0.2, 0.44, 0.012), "Light", rot=(math.radians(-4), 0, 0))
    return {"Light": g}


def bus_shelter(lod):
    """A glass and steel bus shelter (3.6 x 1.4 x 2.5 m) with an advert panel at one end and a perch seat.
    Open toward the kerb (front, Blender -Y). No operator branding."""
    g = Geo()
    W, D, H = 3.6, 1.4, 2.45
    posts = [(-W / 2, D / 2), (W / 2, D / 2), (-W / 2, -D / 2 + 0.25), (W / 2, -D / 2 + 0.25), (-0.6, D / 2), (0.6, D / 2)]
    for (x, y) in posts:
        g.box((x, y, H / 2), (0.08, 0.08, H), "powder_dark", bevel=0.008)
    # roof: a shallow tray with a fascia, slightly overhanging
    g.box((0, 0, H + 0.05), (W + 0.2, D + 0.25, 0.1), "powder_dark", bevel=0.01, segs=2)
    g.box((0, 0, H + 0.105), (W + 0.1, D + 0.15, 0.01), "galv")
    # glazing rails top and bottom on the back and the ends
    for z in (0.18, H - 0.1):
        g.box((0, D / 2, z), (W, 0.05, 0.05), "powder_dark", bevel=0.006)
        for x in (-W / 2, W / 2):
            g.box((x, 0.12, z), (0.05, D - 0.3, 0.05), "powder_dark", bevel=0.006)
    # advert panel at the +X end: a deep lightbox frame (the poster face is a Sign slot)
    g.box((W / 2 + 0.02, 0.12, 1.25), (0.16, 1.2, 1.85), "powder_dark", bevel=0.012, segs=2)
    # perch seat on the back frame
    g.box((0, D / 2 - 0.2, 0.72), (1.6, 0.18, 0.05), "steel", bevel=0.01, segs=2)
    for x in (-0.7, 0.7):
        g.box((x, D / 2 - 0.1, 0.7), (0.05, 0.2, 0.05), "powder_dark", bevel=0.006)
    # timetable case on the left end post
    g.box((-W / 2 + 0.06, -D / 2 + 0.25, 1.5), (0.03, 0.4, 0.55), "powder_dark", bevel=0.006)
    # kerb-side flag pole with a blank stop flag
    g.box((-W / 2 - 0.5, -D / 2 - 0.1, 1.5), (0.07, 0.07, 3.0), "galv", bevel=0.006)
    g.box((-W / 2 - 0.5, -D / 2 - 0.1, 2.75), (0.45, 0.03, 0.4), "paint_white", bevel=0.006)
    return g


def bus_shelter_extras(lod):
    W, D, H = 3.6, 1.4, 2.45
    glass = Geo()
    glass.box((-1.2, D / 2, 1.2), (1.1, 0.01, 1.9), "Glass")
    glass.box((1.2, D / 2, 1.2), (1.1, 0.01, 1.9), "Glass")
    glass.box((0, D / 2, 1.2), (1.1, 0.01, 1.9), "Glass")
    glass.box((-W / 2, 0.12, 1.2), (0.01, D - 0.35, 1.9), "Glass")
    poster = Geo()
    poster.box((W / 2 + 0.105, 0.12, 1.25), (0.005, 1.08, 1.7), "SignPoster")
    # the poster face shows one poster cell of the dressing atlas (DressCutout, bottom-left cell)
    poster.rect = (0.0, 0.0, 0.125, 0.125)
    return {"Glass": glass, "SignPoster": poster}


def skip(lod, rubble=True):
    """A builder's skip (chain-lift type): sloped ends, ribbed sides, lifting lugs; yellow paint gone rusty."""
    g = Geo()
    L0, L1, W, H = 2.6, 3.6, 1.7, 1.2
    # body as a trapezoid prism
    bm = g.bm
    vs = [bm.verts.new(p) for p in [(-W / 2, -L0 / 2, 0.06), (W / 2, -L0 / 2, 0.06), (W / 2, L0 / 2, 0.06), (-W / 2, L0 / 2, 0.06),
                                     (-W / 2 - 0.05, -L1 / 2, H), (W / 2 + 0.05, -L1 / 2, H), (W / 2 + 0.05, L1 / 2, H), (-W / 2 - 0.05, L1 / 2, H)]]
    faces = [bm.faces.new((vs[0], vs[3], vs[2], vs[1])), bm.faces.new((vs[0], vs[1], vs[5], vs[4])),
             bm.faces.new((vs[1], vs[2], vs[6], vs[5])), bm.faces.new((vs[2], vs[3], vs[7], vs[6])),
             bm.faces.new((vs[3], vs[0], vs[4], vs[7]))]
    g._set(faces, "paint_yellow")
    r = bmesh.ops.solidify(bm, geom=faces, thickness=0.04)
    g._set([f for f in r["geom"] if isinstance(f, bmesh.types.BMFace)], "paint_yellow")
    # top rim and side ribs
    for y in (-L1 / 2, L1 / 2):
        g.box((0, y, H - 0.04), (W + 0.16, 0.08, 0.08), "paint_yellow", bevel=0.01)
    for x in (-W / 2 - 0.06, W / 2 + 0.06):
        g.box((x, 0, H - 0.04), (0.08, L1, 0.08), "paint_yellow", bevel=0.01)
        for k in range(5):
            y = -1.2 + k * 0.6
            g.box((x * 0.985, y * (0.8 + 0.2 * 0.5), H * 0.55), (0.06, 0.07, H * 0.85), "paint_yellow", bevel=0.008)
        # lifting lugs
        g.cyl((x * 1.03, -0.9, H - 0.2), 0.05, 0.08, "paint_yellow", 12, axis='X')
        g.cyl((x * 1.03, 0.9, H - 0.2), 0.05, 0.08, "paint_yellow", 12, axis='X')
    # skids
    for x in (-0.55, 0.55):
        g.box((x, 0, 0.03), (0.12, L0 + 0.1, 0.06), "rust", bevel=0.006)
    if rubble:
        rnd = random.Random(7)
        for i in range(34):
            s = (rnd.uniform(0.2, 0.55), rnd.uniform(0.15, 0.4), rnd.uniform(0.08, 0.25))
            # a mound: higher in the middle, standing proud of the rim
            yy = rnd.uniform(-1.2, 1.2)
            c = (rnd.uniform(-0.6, 0.6), yy, rnd.uniform(0.7, 1.0) + 0.25 * (1 - abs(yy) / 1.2))
            g.box(c, s, rnd.choice(["concrete", "concrete", "wood", "wood_ply"]), rot=(rnd.uniform(-0.5, 0.5), rnd.uniform(-0.5, 0.5), rnd.uniform(0, 3)), bevel=0.01)
        for i in range(6):
            c = (rnd.uniform(-0.5, 0.5), rnd.uniform(-1.0, 1.0), rnd.uniform(0.9, 1.15))
            g.box(c, (0.1, 1.4, 0.025), "wood", rot=(rnd.uniform(-0.3, 0.3), rnd.uniform(-0.2, 0.2), rnd.uniform(0, 3.1)), bevel=0.004)
    return g


def pallet(lod):
    """A Euro pallet, 1.2 x 0.8 x 0.144 m."""
    g = Geo()
    rnd = random.Random(3)
    # bottom boards along the length, nine blocks, three cross boards, five deck boards
    for y in (-0.3275, 0, 0.3275):
        g.box((0, y, 0.011), (1.2, 0.145 if y else 0.1, 0.022), "wood_pale", rot=(0, 0, rnd.uniform(-0.004, 0.004)), bevel=0.003)
    for x in (-0.5275, 0, 0.5275):
        for y in (-0.3275, 0, 0.3275):
            g.box((x, y, 0.061), (0.145, 0.145 if y else 0.1, 0.078), "wood_pale", bevel=0.004)
        g.box((x, 0, 0.111), (0.145, 0.8, 0.022), "wood_pale", bevel=0.003)
    for y in (-0.3275, -0.165, 0.0, 0.165, 0.3275):
        g.box((0, y, 0.133), (1.2, 0.145 if abs(y) > 0.3 else 0.1, 0.022), "wood_pale", rot=(0, 0, rnd.uniform(-0.006, 0.006)), bevel=0.003)
    return g


def cone(lod):
    """A UK road cone (750 mm): red-orange body with two white reflective sleeves, square black base."""
    g = Geo()
    g.box((0, 0, 0.02), (0.38, 0.38, 0.04), "rubber", bevel=0.02, segs=2)
    prof = [(0.15, 0.04), (0.14, 0.12)]
    g.lathe(prof, "plastic_orange", 28, cap_top=False)
    # body: alternating bands
    zs = [0.12, 0.3, 0.42, 0.5, 0.62, 0.73]
    surf = ["plastic_orange", "reflective_white", "plastic_orange", "reflective_white", "plastic_orange"]
    for i in range(len(zs) - 1):
        r0 = 0.14 - (zs[i] - 0.12) * 0.17
        r1 = 0.14 - (zs[i + 1] - 0.12) * 0.17
        g.lathe([(r0 + 0.002, zs[i]), (r1 + 0.002, zs[i + 1])], surf[i], 28, cap_top=(i == len(zs) - 2))
    return g


def gully(lod):
    """A road gully grate in its frame, flush with the carriageway at the kerb (0.45 x 0.36 m)."""
    g = Geo()
    g.box((0, 0, -0.02), (0.52, 0.42, 0.04), "paint_black", bevel=0.006)
    for k in range(9):
        y = -0.15 + k * 0.0375
        g.box((0, y, 0.003), (0.42, 0.018, 0.012), "rust", bevel=0.003)
    for x in (-0.2, 0.2):
        g.box((x, 0, 0.003), (0.03, 0.34, 0.014), "rust", bevel=0.003)
    return g


def bench_uk(lod):
    """A council street bench: two black cast-iron ends with arms, five timber seat slats and three back slats."""
    g = Geo()
    L = 1.8
    for x in (-L / 2 + 0.06, L / 2 - 0.06):
        # cast end: front leg, back leg rising into the back support, a seat rail and an arm
        g.tube([(x, -0.26, 0.0), (x, -0.24, 0.42)], 0.028, "paint_black", 10)
        g.tube([(x, 0.2, 0.0), (x, 0.17, 0.42), (x, 0.24, 0.82)], 0.028, "paint_black", 10)
        g.tube([(x, -0.27, 0.42), (x, 0.2, 0.42)], 0.024, "paint_black", 10)
        g.tube([(x, -0.3, 0.64), (x, -0.08, 0.66), (x, 0.2, 0.62)], 0.022, "paint_black", 10)
        g.tube([(x, -0.24, 0.42), (x, -0.27, 0.64)], 0.02, "paint_black", 8)
        g.box((x, -0.26, 0.015), (0.08, 0.09, 0.03), "paint_black", bevel=0.008)
        g.box((x, 0.2, 0.015), (0.08, 0.09, 0.03), "paint_black", bevel=0.008)
    for k in range(5):
        y = -0.24 + k * 0.105
        g.box((0, y, 0.45 + k * 0.004), (L, 0.085, 0.032), "wood", bevel=0.006, segs=2)
    for k in range(3):
        z = 0.56 + k * 0.1
        y = 0.19 + k * 0.022
        g.box((0, y, z), (L, 0.03, 0.08), "wood", rot=(math.radians(-14), 0, 0), bevel=0.006, segs=2)
    return g


def kiosk(lod):
    """A generic modern phone kiosk (no BT design, no marks): brushed aluminium frame, glass on three sides, a steel
    back with the phone unit, a blank dark header band. Open toward the street (front, Blender -Y)."""
    g = Geo()
    W, D, H = 1.0, 0.95, 2.3
    g.box((0, 0, 0.05), (W + 0.1, D + 0.1, 0.1), "concrete_smooth", bevel=0.01)
    for (x, y) in [(-W / 2, -D / 2), (W / 2, -D / 2), (-W / 2, D / 2), (W / 2, D / 2)]:
        g.box((x, y, H / 2 + 0.1), (0.06, 0.06, H), "alu", bevel=0.008, segs=2)
    g.box((0, 0, H + 0.16), (W + 0.12, D + 0.12, 0.12), "alu", bevel=0.012, segs=2)
    g.box((0, -D / 2 - 0.055, H + 0.16), (W + 0.06, 0.012, 0.1), "paint_blue", bevel=0.003)
    for x in (-W / 2, W / 2):
        for z in (0.35, 1.25):
            g.box((x, 0, z), (0.04, D - 0.06, 0.04), "alu", bevel=0.005)
    g.box((0, D / 2, H / 2 + 0.1), (W - 0.06, 0.03, H), "steel", bevel=0.005)
    # the phone unit and its handset on the back wall
    g.box((0, D / 2 - 0.1, 1.35), (0.36, 0.16, 0.55), "powder_dark", bevel=0.015, segs=2)
    g.box((0.13, D / 2 - 0.2, 1.38), (0.07, 0.06, 0.24), "plastic_black", bevel=0.012, segs=2)
    g.box((-0.05, D / 2 - 0.185, 1.42), (0.14, 0.012, 0.16), "steel", bevel=0.004)
    g.box((0, D / 2 - 0.15, 0.95), (0.5, 0.25, 0.04), "steel", bevel=0.006)
    return g


def kiosk_extras(lod):
    W, D, H = 1.0, 0.95, 2.3
    glass = Geo()
    for x in (-W / 2, W / 2):
        glass.box((x, 0, 1.55), (0.01, D - 0.08, 1.6), "Glass")
    return {"Glass": glass}


def covered_body_mesh():
    """A body under a sheet: a lying figure of capsules with a linen sheet dropped on it by a cloth simulation.
    Returns (sheet object, shoe Geo); the figure itself is deleted, only a shoe pokes out at the foot end."""
    sc = bpy.context.scene
    def capsule(c, r, length, axis='X'):
        bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=length, location=c, rotation=(0, math.pi / 2, 0) if axis == 'X' else (0, 0, 0))
        a = bpy.context.active_object
        bpy.ops.object.modifier_add(type='BEVEL')
        a.modifiers[-1].width = r * 0.9
        a.modifiers[-1].segments = 4
        bpy.ops.object.modifier_apply(modifier=a.modifiers[-1].name)
        return a
    parts = [capsule((0.25, 0, 0.13), 0.16, 0.6), capsule((-0.5, 0.1, 0.09), 0.08, 0.85), capsule((-0.5, -0.11, 0.09), 0.08, 0.85),
             capsule((0.3, 0.27, 0.07), 0.055, 0.6), capsule((0.25, -0.28, 0.07), 0.055, 0.62)]
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.11, location=(0.7, 0.02, 0.11))
    parts.append(bpy.context.active_object)
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    ground = bpy.context.active_object
    for o in parts + [ground]:
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_add(type='COLLISION')
        o.collision.thickness_outer = 0.01
    bpy.ops.mesh.primitive_grid_add(x_subdivisions=34, y_subdivisions=58, size=1, location=(0.05, 0, 0.55))
    sheet = bpy.context.active_object
    sheet.scale = (2.05, 1.15, 1)
    sheet.rotation_euler = (0, 0, math.pi / 2)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    # the grid lies along Y after the turn; the body lies along X: turn it back
    sheet.rotation_euler = (0, 0, -math.pi / 2)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    cl = sheet.modifiers.new("cloth", 'CLOTH')
    cl.settings.quality = 6
    cl.settings.mass = 0.25
    cl.settings.tension_stiffness = 8
    cl.settings.bending_stiffness = 0.3
    cl.collision_settings.distance_min = 0.006
    cl.collision_settings.use_self_collision = False
    cl.point_cache.frame_end = 60
    for f in range(1, 46):
        sc.frame_set(f)
    bpy.context.view_layer.objects.active = sheet
    bpy.ops.object.modifier_apply(modifier="cloth")
    sol = sheet.modifiers.new("sol", 'SOLIDIFY')
    sol.thickness = 0.004
    bpy.ops.object.modifier_apply(modifier="sol")
    for o in parts + [ground]:
        bpy.data.objects.remove(o, do_unlink=True)
    sc.frame_set(1)
    return sheet


def covered_body(lod):
    g = Geo()
    # one shoe sticks out past the sheet's foot end, toe up
    g.box((-1.02, 0.1, 0.07), (0.11, 0.1, 0.12), "plastic_black", rot=(0, math.radians(-20), 0), bevel=0.03, segs=3)
    g.box((-1.0, 0.1, 0.02), (0.14, 0.11, 0.04), "rubber", bevel=0.01, segs=2)
    return g


covered_body.cloth = "linen_bloody"


# ------------------------------------------------------------------------------------------------ signs and poles
SIGN_CELLS = {"speed20": 0, "speed30": 1, "noentry": 2, "giveway": 3, "roadclosed": 4, "slow": 5, "nothrough": 6,
              "oneway": 7, "street_high": 8, "street_chapel": 9, "street_park": 10, "diversion": 11, "danger": 12,
              "chevrons": 13, "busstop": 14, "noparking": 15}
# the shape of each sign in cell units (a cell spans -0.5..0.5): ("disc", r) / ("tri", pts) / ("rect", w, h, y)
SIGN_SHAPES = {"disc": ("disc", 0.48), "giveway": ("tri", [(0, -0.44), (0.45, 0.34), (-0.45, 0.34)]),
               "roadclosed": ("rect", 0.96, 0.62, 0), "slow": ("rect", 0.96, 0.6, 0), "nothrough": ("rect", 0.9, 0.9, 0),
               "oneway": ("rect", 0.96, 0.5, 0), "street": ("rect", 0.98, 0.42, 0), "diversion": ("rect", 0.96, 0.5, 0),
               "danger": ("rect", 0.96, 0.62, 0), "chevrons": ("rect", 0.96, 0.3, 0), "busstop": ("rect", 0.8, 0.8, 0)}


def sign_shape(name):
    if name in ("speed20", "speed30", "noentry", "noparking"):
        return SIGN_SHAPES["disc"]
    if name.startswith("street"):
        return SIGN_SHAPES["street"]
    return SIGN_SHAPES[name]


def sign_outline(name, S, segs=48):
    """The sign's outline in metres (x, z) about its centre."""
    sh = sign_shape(name)
    if sh[0] == "disc":
        return [(sh[1] * S * math.cos(2 * math.pi * k / segs), sh[1] * S * math.sin(2 * math.pi * k / segs)) for k in range(segs)]
    if sh[0] == "tri":
        return [(x * S, y * S) for (x, y) in sh[1]]
    w, h, y = sh[1] * S, sh[2] * S, sh[3] * S
    return [(-w / 2, y - h / 2), (w / 2, y - h / 2), (w / 2, y + h / 2), (-w / 2, y + h / 2)]


def sign_plate(body, face, name, S, c, post_side=False):
    """A sign at centre c (x, y, z): an aluminium plate with a rolled edge (baked) and its printed face (Sign slot)."""
    out = sign_outline(name, S)
    cx, cy, cz = c
    # face, a hair in front of the plate
    face.ngon([(cx + x, cy - 0.006, cz + z) for (x, z) in reversed(out)], "SignFace")
    face.sign = (SIGN_CELLS[name], S, cx, cz)
    # the plate: the outline extruded 8 mm, its back galvanised grey
    bm = body.bm
    front = [bm.verts.new((cx + x, cy - 0.004, cz + z)) for (x, z) in out]
    back = [bm.verts.new((cx + x * 1.01, cy + 0.006, cz + z * 1.01)) for (x, z) in out]
    fs = [bm.faces.new(front), bm.faces.new(list(reversed(back)))]
    n = len(out)
    for k in range(n):
        fs.append(bm.faces.new((front[k], front[(k + 1) % n], back[(k + 1) % n], back[k])))
    body._set(fs, "galv")


def sign_post(lod, name="speed30", S=0.62, height=2.3, two=False):
    """A UK sign on a grey galvanised post (76 mm), the plate's bottom edge about 2.1 m up."""
    g, f = Geo(), Geo()
    cz = height
    if two:
        for x in (-0.55, 0.55):
            g.cyl((x, 0.04, cz * 0.5), 0.038, cz + 0.2, "galv", 16)
            g.lathe([(0.04, cz + 0.1), (0.001, cz + 0.13)], "galv", 16, c=(x, 0.04, 0), cap_top=False)
    else:
        g.cyl((0, 0.04, (cz + 0.35) * 0.5 - 0.05), 0.038, cz + 0.35, "galv", 16)
        g.lathe([(0.042, cz + 0.29), (0.042, cz + 0.31), (0.001, cz + 0.33)], "paint_black", 16, cap_top=False)
        for dz in (-0.18, 0.18):
            g.box((0, 0.025, cz + dz * S / 0.62), (0.1, 0.03, 0.04), "steel", bevel=0.005)
    sign_plate(g, f, name, S, (0, 0, cz))
    sign_post.last_face = f
    return g


def sign_extras_factory(name, S, height, two=False):
    def body(lod):
        return sign_post(lod, name, S, height, two)
    def extras(lod):
        return {"SignFace": sign_post.last_face}
    return body, extras


def road_closed_board(lod):
    """A temporary 'Ffordd ar gau / Road closed' board on a folding steel stand with sandbag feet."""
    g, f = Geo(), Geo()
    S = 1.15
    sign_plate(g, f, "roadclosed", S, (0, 0, 0.95))
    for x in (-0.45, 0.45):
        g.tube([(x, 0.0, 0.0), (x, 0.01, 1.3)], 0.016, "paint_white", 8)
        g.tube([(x, 0.05, 1.25), (x, 0.55, 0.0)], 0.014, "paint_white", 8)
    for (x, y) in ((-0.45, 0.0), (0.45, 0.0)):
        g.box((x, y, 0.06), (0.4, 0.22, 0.12), "hessian", bevel=0.04, segs=2)
    road_closed_board.last_face = f
    return g


def telegraph_pole(lod):
    """A creosoted timber telegraph pole (9 m) with steps, a top ring of drop-wire brackets and a DP box."""
    g = Geo()
    g.lathe([(0.12, -0.5), (0.115, 2.0), (0.095, 8.6), (0.09, 9.0)], "wood_dark", 18)
    g.lathe([(0.09, 9.0), (0.06, 9.06), (0.001, 9.08)], "wood_dark", 18, cap_top=False)
    rnd = random.Random(5)
    for k in range(14):
        z = 2.6 + k * 0.42
        a = (k % 2) * math.pi + rnd.uniform(-0.2, 0.2)
        g.tube([(0.1 * math.cos(a), 0.1 * math.sin(a), z), (0.27 * math.cos(a), 0.27 * math.sin(a), z + 0.02)], 0.011, "steel", 6)
    # top: an iron band with radial brackets for the drop wires
    g.lathe([(0.1, 8.62), (0.1, 8.72)], "steel", 18, cap_top=False)
    for k in range(8):
        a = 2 * math.pi * k / 8
        g.box((0.17 * math.cos(a), 0.17 * math.sin(a), 8.66), (0.16, 0.03, 0.02), "steel", rot=(0, 0, a))
    # distribution point box and its cable down the pole
    g.box((0, -0.15, 7.6), (0.16, 0.1, 0.24), "plastic_grey", bevel=0.01, segs=2)
    g.tube([(0, -0.11, 7.48), (0, -0.115, 4.0), (0, -0.12, 0.2)], 0.008, "plastic_black", 6)
    return g


def traffic_light(lod):
    """A UK signal: 3.4 m pole, a three-aspect head with hoods on a black backing board with a white border, the
    push-button box on the pole. The lenses are dark: the power is off."""
    g = Geo()
    g.cyl((0, 0, 1.65), 0.057, 3.6, "paint_grey", 20)
    g.lathe([(0.065, -0.1), (0.065, 0.25), (0.057, 0.3)], "paint_black", 20, cap_top=False)
    z0 = 2.75
    g.box((0, -0.1, z0), (0.56, 0.02, 1.05), "paint_white", bevel=0.01, segs=2)
    g.box((0, -0.108, z0), (0.5, 0.02, 0.99), "paint_black", bevel=0.01, segs=2)
    g.box((0, -0.25, z0), (0.3, 0.26, 0.92), "paint_black", bevel=0.02, segs=2)
    for k, surf in enumerate(["lens_red", "lens_amber", "lens_green"]):
        z = z0 + 0.29 - k * 0.29
        g.cyl((0, -0.385, z), 0.1, 0.02, surf, 32, axis='Y')
        g.lathe([(0.115, -0.0), (0.12, 0.2)], "paint_black", 24, c=(0, -0.39, z), rot=Matrix.Rotation(math.radians(90), 4, 'X'), start=math.radians(0), sweep=math.pi, cap_top=False)
    for z in (z0 - 0.3, z0 + 0.3):
        g.box((0, -0.05, z), (0.12, 0.1, 0.06), "paint_black", bevel=0.01)
    # push-button unit facing the pavement
    g.box((0, -0.11, 1.1), (0.16, 0.12, 0.3), "paint_yellow", bevel=0.02, segs=2)
    g.box((0, -0.175, 1.16), (0.1, 0.012, 0.08), "plastic_black", bevel=0.004)
    return g


def petrol_pump(lod):
    """A forecourt dispenser in invented colours: steel cabinet, dark display, a nozzle and hose on each side."""
    g = Geo()
    g.box((0, 0, 0.1), (1.3, 0.75, 0.2), "concrete_smooth", bevel=0.02, segs=2)
    g.box((0, 0, 0.75), (1.0, 0.5, 1.1), "paint_white", bevel=0.02, segs=2)
    g.box((0, 0, 1.55), (1.04, 0.52, 0.5), "paint_green", bevel=0.02, segs=2)
    g.box((0, 0, 1.92), (1.08, 0.56, 0.22), "paint_white", bevel=0.02, segs=2)
    for y in (-0.262, 0.262):
        g.box((0, y, 1.55), (0.62, 0.01, 0.3), "dark_glass", bevel=0.004)
        g.box((0, y * 1.01, 1.12), (0.5, 0.012, 0.14), "steel", bevel=0.004)
    for x in (-0.52, 0.52):
        # holster, nozzle, hose loop to the cabinet top
        g.box((x, 0, 1.05), (0.05, 0.2, 0.28), "plastic_black", bevel=0.01)
        g.box((x * 1.06, 0, 1.12), (0.05, 0.06, 0.2), "plastic_green", bevel=0.012, segs=2)
        sgn = 1 if x > 0 else -1
        pts = [(x * 1.06, 0, 1.0), (x * 1.18, 0, 0.75), (x * 1.22, 0, 0.5), (x * 1.18, 0, 0.32), (x * 1.08, 0, 0.5), (x * 1.02, 0, 1.4), (x * 0.98, 0, 1.75)]
        g.tube(pts, 0.016, "rubber", 8, cap=True)
    return g


def scaffold_bay(lod):
    """One bay of tube-and-fitting scaffold (2.4 m x 1.3 m, two lifts of 2 m) on sole boards, boarded at each lift
    with toe boards and guard rails, a diagonal brace across the face."""
    g = Geo()
    L, W = 2.4, 1.3
    xs, ys = (-L / 2, L / 2), (-W / 2, W / 2)
    for x in xs:
        for y in ys:
            g.cyl((x, y, 2.6), 0.024, 5.2, "galv", 10)
            g.box((x, y, 0.005), (0.15, 0.15, 0.01), "steel")
        g.box((x, 0, 0.02), (0.25, 1.6, 0.038), "wood_pale", bevel=0.004)
    for z in (2.0, 4.0):
        for y in ys:
            g.cyl((0, y, z), 0.024, L + 0.3, "galv", 10, axis='X')
            g.cyl((0, y, z + 1.0), 0.024, L + 0.3, "galv", 10, axis='X')   # guard rail
        for x in xs:
            g.cyl((x, 0, z - 0.03), 0.024, W + 0.3, "galv", 10, axis='Y')
        for k in range(5):
            y = -W / 2 + 0.13 + k * 0.26
            g.box((0, y, z + 0.04), (L + 0.2, 0.225, 0.038), "wood_pale", bevel=0.004)
        g.box((0, -W / 2 - 0.03, z + 0.13), (L + 0.2, 0.038, 0.15), "wood_pale", bevel=0.004)
    g.tube([(-L / 2, -W / 2 - 0.05, 0.2), (L / 2, -W / 2 - 0.05, 4.0)], 0.024, "galv", 10)
    for z in (1.0,):
        for y in ys:
            g.cyl((0, y, z), 0.024, L + 0.3, "galv", 10, axis='X')
    return g


def railing_panel(lod):
    """2 m of spearhead railings (1.1 m): black cast-iron bars with finials between two rails, end posts."""
    g = Geo()
    L = 2.0
    for z in (0.12, 0.92):
        g.box((0, 0, z), (L, 0.03, 0.03), "paint_black", bevel=0.005)
    n = 16
    for k in range(n):
        x = -L / 2 + 0.06 + k * (L - 0.12) / (n - 1)
        g.cyl((x, 0, 0.53), 0.009, 1.06, "paint_black", 8)
        g.lathe([(0.016, 1.06), (0.02, 1.08), (0.001, 1.16)], "paint_black", 8, c=(x, 0, 0), cap_top=False)
    for x in (-L / 2, L / 2):
        g.box((x, 0, 0.58), (0.05, 0.05, 1.16), "paint_black", bevel=0.006)
        g.lathe([(0.03, 1.16), (0.035, 1.19), (0.001, 1.24)], "paint_black", 12, c=(x, 0, 0), cap_top=False)
    return g


def closeboard_fence(lod):
    """A UK close-board fence panel (1.83 x 1.8 m) between slotted concrete posts, on a concrete gravel board."""
    g = Geo()
    L, H = 1.83, 1.8
    for x in (-L / 2 - 0.05, L / 2 + 0.05):
        g.box((x, 0, H / 2 - 0.05), (0.1, 0.1, H + 0.1), "concrete", bevel=0.01)
    g.box((0, 0, 0.075), (L, 0.05, 0.15), "concrete", bevel=0.006)
    for z in (0.4, 1.0, 1.6):
        g.box((0, 0.04, z), (L, 0.05, 0.08), "wood", bevel=0.006)
    rnd = random.Random(9)
    k, x = 0, -L / 2 + 0.05
    while x < L / 2 - 0.04:
        g.box((x, -0.01 + (k % 2) * 0.006, 0.15 + (H - 0.18) / 2), (0.1, 0.016, H - 0.18 + rnd.uniform(-0.01, 0.01)), "wood", rot=(0, rnd.uniform(-0.004, 0.004), 0), bevel=0.003)
        x += 0.085
        k += 1
    g.box((0, -0.02, H - 0.02), (L, 0.06, 0.04), "wood", bevel=0.006)
    return g


def crowd_barrier(lod):
    """A galvanised steel crowd-control barrier (2.3 m): tube frame, vertical bars, flat feet."""
    g = Geo()
    L = 2.3
    g.tube([(-L / 2, 0, 0.12), (-L / 2, 0, 1.1), (L / 2, 0, 1.1), (L / 2, 0, 0.12)], 0.021, "galv", 10, cap=True)
    g.cyl((0, 0, 0.2), 0.016, L, "galv", 8, axis='X')
    for k in range(14):
        x = -L / 2 + 0.15 + k * (L - 0.3) / 13
        g.cyl((x, 0, 0.65), 0.009, 0.9, "galv", 6)
    for x in (-L / 2 + 0.15, L / 2 - 0.15):
        g.box((x, 0, 0.02), (0.08, 0.7, 0.04), "galv", bevel=0.006)
        g.tube([(x, 0, 0.12), (x, 0, 0.04)], 0.016, "galv", 8)
    return g


def chapter8_barrier(lod):
    """A red and white plastic pedestrian barrier (2 m) on two feet: the kind roadworks leave behind."""
    g = Geo()
    L = 2.0
    for z in (0.35, 0.9):
        g.box((0, 0, z), (L, 0.06, 0.16), "plastic_red", bevel=0.02, segs=2)
        for k in range(5):
            g.box((-L / 2 + 0.25 + k * 0.38, -0.032, z), (0.17, 0.004, 0.15), "reflective_white")
    for x in (-L / 2 + 0.06, L / 2 - 0.06):
        g.box((x, 0, 0.5), (0.06, 0.06, 1.0), "plastic_red", bevel=0.02, segs=2)
        g.box((x, 0, 0.04), (0.14, 0.6, 0.08), "plastic_black", bevel=0.02, segs=2)
    return g


def heras_panel(lod):
    """A temporary site fence panel (3.5 x 2 m): galvanised frame and welded mesh, standing in rubber feet."""
    g = Geo()
    L, H = 3.45, 2.0
    g.tube([(-L / 2, 0, 0.12), (-L / 2, 0, H), (L / 2, 0, H), (L / 2, 0, 0.12)], 0.02, "galv", 8, cap=True)
    g.cyl((0, 0, 0.12), 0.02, L, "galv", 8, axis='X')
    for k in range(1, 69):
        x = -L / 2 + k * L / 69
        g.box((x, 0, 0.12 + (H - 0.12) / 2), (0.004, 0.004, H - 0.12), "galv")
    for k in range(1, 10):
        z = 0.12 + k * (H - 0.12) / 10
        g.box((0, 0.004, z), (L, 0.004, 0.004), "galv")
    for x in (-L / 2, L / 2):
        g.box((x, 0, 0.07), (0.7, 0.22, 0.14), "plastic_black", bevel=0.03, segs=2)
    return g


def sandbag_wall(lod):
    """Hessian sandbags laid in three courses (2.4 m)."""
    g = Geo()
    rnd = random.Random(11)
    bm = g.bm
    for layer in range(3):
        for k in range(4):
            x = -0.9 + k * 0.6 + (layer % 2) * 0.3 - 0.15
            if abs(x) > 1.05:
                continue
            res = bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
            for v in res["verts"]:
                d = v.co.normalized()
                m = max(abs(d.x), abs(d.y), abs(d.z), 1e-5)
                p = d.lerp(d / m, 0.5) * (1 + rnd.uniform(-0.04, 0.04))
                v.co = Vector((p.x * 0.3 + x, p.y * 0.2, p.z * 0.12 + 0.12 + layer * 0.22))
            g._set(list({f for v in res["verts"] for f in v.link_faces}), "hessian")
    return g


def plank_barricade(lod):
    """Boards nailed across two posts at angles: someone's barricade (2.6 m)."""
    g = Geo()
    rnd = random.Random(13)
    for x in (-1.1, 1.1):
        g.box((x, 0.05, 0.6), (0.1, 0.1, 1.2), "wood", rot=(0, rnd.uniform(-0.05, 0.05), 0), bevel=0.008)
    for k in range(5):
        z = 0.25 + k * 0.22
        g.box((rnd.uniform(-0.1, 0.1), -0.03, z), (2.6, 0.03, 0.18), "wood" if k % 2 else "wood_ply", rot=(0, rnd.uniform(-0.12, 0.12), 0), bevel=0.004)
    for k in range(10):
        g.cyl((rnd.choice([-1.1, 1.1]), -0.05, 0.25 + rnd.randint(0, 4) * 0.22), 0.007, 0.02, "steel", 6, axis='Y')
    return g


def rubble_pile(lod):
    """A heap of brick and block rubble with a few broken boards."""
    g = Geo()
    rnd = random.Random(17)
    for i in range(40):
        r = rnd.uniform(0, 1.1)
        a = rnd.uniform(0, 2 * math.pi)
        h = max(0.04, 0.55 * (1 - r / 1.2))
        s = (rnd.uniform(0.15, 0.3), rnd.uniform(0.08, 0.15), rnd.uniform(0.06, 0.12))
        surf = rnd.choice(["brick", "brick", "concrete", "concrete_smooth"])
        g.box((r * math.cos(a), r * math.sin(a), rnd.uniform(0.0, h)), s, surf, rot=(rnd.uniform(-0.6, 0.6), rnd.uniform(-0.6, 0.6), rnd.uniform(0, 3)), bevel=0.01)
    for i in range(4):
        g.box((rnd.uniform(-0.5, 0.5), rnd.uniform(-0.5, 0.5), rnd.uniform(0.2, 0.4)), (1.2, 0.12, 0.02), "wood", rot=(rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3), rnd.uniform(0, 3)), bevel=0.003)
    return g


def euro_bin(lod):
    """An 1100 litre four-wheel commercial bin (behind shops): galvanised body, domed plastic lid, castors."""
    g = Geo()
    g.box((0, 0, 0.72), (1.24, 0.98, 0.95), "galv", bevel=0.04, segs=3)
    g.box((0, 0, 1.22), (1.3, 1.05, 0.06), "galv", bevel=0.01)
    g.box((0, 0, 1.3), (1.28, 1.02, 0.12), "plastic_green", bevel=0.05, segs=3)
    for x in (-0.66, 0.66):
        g.tube([(x, -0.35, 1.05), (x * 1.06, -0.35, 1.05), (x * 1.06, 0.35, 1.05), (x, 0.35, 1.05)], 0.014, "galv", 8)
    for x in (-0.5, 0.5):
        for y in (-0.38, 0.38):
            g.box((x, y, 0.2), (0.08, 0.08, 0.1), "steel", bevel=0.01)
            g.cyl((x, y, 0.09), 0.08, 0.05, "rubber", 16, axis='X')
    return g


def litter_pile(lod, seed=21):
    """A gutter's worth of rubbish in 3D: crushed drink cans, plastic bottles, a coffee cup, crisp packets."""
    g = Geo()
    rnd = random.Random(seed)
    cols = ["plastic_red", "plastic_blue", "plastic_green", "plastic_white", "plastic_orange"]
    for i in range(rnd.randint(7, 11)):
        x, y = rnd.uniform(-0.45, 0.45), rnd.uniform(-0.3, 0.3)
        kind = rnd.random()
        a = rnd.uniform(0, 2 * math.pi)
        R = Matrix.Rotation(a, 4, 'Z')
        if kind < 0.35:   # a can on its side, squashed in the middle
            surf = rnd.choice(["alu", "plastic_red", "plastic_blue"])
            rings = g.lathe([(0.026, -0.058), (0.033, -0.05), (0.033, -0.01), (0.022, 0.0), (0.033, 0.01), (0.033, 0.05), (0.026, 0.058)], surf, 12,
                            rot=R @ Matrix.Rotation(math.pi / 2, 4, 'Y'), c=(x, y, 0.03), cap_top=True, cap_bot=True)
        elif kind < 0.6:  # a plastic bottle
            g.lathe([(0.03, -0.1), (0.034, -0.08), (0.034, 0.04), (0.012, 0.08), (0.012, 0.1)], "dark_glass" if rnd.random() < 0.3 else "plastic_white", 12,
                    rot=R @ Matrix.Rotation(math.pi / 2, 4, 'Y'), c=(x, y, 0.034), cap_top=True, cap_bot=True)
        elif kind < 0.75:  # a takeaway cup on its side
            g.lathe([(0.03, -0.06), (0.042, 0.06)], "plastic_white", 12, rot=R @ Matrix.Rotation(math.pi / 2, 4, 'Y'), c=(x, y, 0.038), cap_top=False, cap_bot=True)
        else:              # a crisp packet: a flattened pillow
            g.box((x, y, 0.012), (0.16, 0.11, 0.02), rnd.choice(cols), rot=(rnd.uniform(-0.2, 0.2), rnd.uniform(-0.2, 0.2), a), bevel=0.008, segs=2)
    return g


def mattress(lod):
    """A dumped mattress, sagging, stained (fly-tipping is part of every Welsh back lane)."""
    g = Geo()
    vs = g.box((0, 0, 0.11), (1.9, 1.35, 0.2), "linen_bloody", bevel=0.05, segs=3)
    rnd = random.Random(4)
    for v in list(g.bm.verts):
        v.co.z += -0.05 * math.cos(v.co.x * 1.4) * math.cos(v.co.y * 1.6) + rnd.uniform(-0.006, 0.006) - 0.02
        v.co.z = max(v.co.z, 0.0)
    return g


def shopping_trolley(lod):
    """A supermarket trolley (no brand): wire basket on a tubular frame, castors, a plastic handle."""
    g = Geo()
    L, W, H = 0.9, 0.55, 0.45
    z0 = 0.5
    # basket wire: longitudinal and vertical wires on the sides and bottom
    for k in range(7):
        y = -W / 2 + k * W / 6
        g.box((0, y, z0), (L, 0.006, 0.006), "steel")
    for k in range(10):
        x = -L / 2 + k * L / 9
        for y in (-W / 2, W / 2):
            g.box((x, y, z0 + H / 2), (0.006, 0.006, H), "steel")
        g.box((x, 0, z0), (0.006, W, 0.006), "steel")
    for z in (z0 + H * 0.5, z0 + H):
        for y in (-W / 2, W / 2):
            g.box((0, y, z), (L, 0.008, 0.008), "steel")
    g.box((L / 2, 0, z0 + H / 2), (0.008, W, H), "steel")
    g.tube([(-L / 2 - 0.12, -W / 2, z0 + H + 0.1), (-L / 2 - 0.12, W / 2, z0 + H + 0.1)], 0.018, "plastic_red", 10)
    for y in (-W / 2, W / 2):
        g.tube([(-L / 2 - 0.12, y, z0 + H + 0.1), (-L / 2, y, z0 + H), (-L / 2, y, 0.12), (L / 2, y * 0.8, 0.12)], 0.012, "steel", 8, cap=True)
    for x in (-L / 2 + 0.05, L / 2 - 0.05):
        for y in (-W / 2 + 0.03, W / 2 - 0.03):
            g.cyl((x, y, 0.05), 0.05, 0.03, "plastic_grey", 14, axis='Y')
    return g


def food_caddy(lod):
    """A council food-waste caddy (23 l) with its locking handle."""
    g = Geo()
    g.box((0, 0, 0.2), (0.32, 0.36, 0.4), "plastic_brown", bevel=0.04, segs=3)
    g.box((0, 0, 0.415), (0.34, 0.38, 0.04), "plastic_brown", bevel=0.015, segs=2)
    g.tube([(-0.16, 0.05, 0.38), (-0.16, 0.05, 0.47), (0.16, 0.05, 0.47), (0.16, 0.05, 0.38)], 0.01, "plastic_black", 8)
    return g


# registry: name -> (body fn, extras fn, res, lod1 ratio, collider, variants)
PROPS = [
    ("PillarBox", pillar_box, None, 1024, 0.45, "capsule", None),
    ("WheelieBin", lambda l: wheelie_bin(l, 0.0), None, 1024, 0.45, "box",
     {"_Green": {"body": "plastic_green", "lid": "plastic_green"}, "_Blue": {"body": "plastic_grey", "lid": "plastic_blue"},
      "_Brown": {"body": "plastic_grey", "lid": "plastic_brown"}}),
    ("WheelieBinOpen", lambda l: wheelie_bin(l, math.radians(70)), None, 1024, 0.45, "box", None),
    ("LitterBin", litter_bin, None, 1024, 0.45, "capsule", None),
    ("BollardCannon", bollard_cannon, None, 512, 0.5, "capsule", None),
    ("BollardSteel", bollard_steel, None, 512, 0.5, "capsule", None),
    ("LampColumn", lamp_column, lamp_light, 1024, 0.5, "capsule", None),
    ("BusShelter", bus_shelter, bus_shelter_extras, 2048, 0.5, "mesh", None),
    ("Skip", skip, None, 2048, 0.45, "box", None),
    ("SkipEmpty", lambda l: skip(l, False), None, 1024, 0.45, "box", None),
    ("Pallet", pallet, None, 512, 0.5, "box", None),
    ("Cone", cone, None, 512, 0.5, "none", None),
    ("Gully", gully, None, 512, 0.6, "none", None),
    ("Kiosk", kiosk, kiosk_extras, 1024, 0.5, "box", None),
    ("BenchUK", bench_uk, None, 1024, 0.45, "box", None),
    ("CoveredBody", covered_body, None, 1024, 0.35, "none", None),
    ("TelegraphPole", telegraph_pole, None, 1024, 0.5, "capsule", None),
    ("TrafficLight", traffic_light, None, 1024, 0.5, "capsule", None),
    ("PetrolPump", petrol_pump, None, 1024, 0.45, "box", None),
    ("ScaffoldBay", scaffold_bay, None, 2048, 0.5, "mesh", None),
    ("Railing", railing_panel, None, 1024, 0.5, "box", None),
    ("FencePanel", closeboard_fence, None, 1024, 0.5, "box", None),
    ("CrowdBarrier", crowd_barrier, None, 1024, 0.5, "box", None),
    ("ChapterEight", chapter8_barrier, None, 512, 0.5, "box", None),
    ("HerasPanel", heras_panel, None, 1024, 0.6, "box", None),
    ("SandbagWall", sandbag_wall, None, 1024, 0.4, "box", None),
    ("PlankBarricade", plank_barricade, None, 1024, 0.5, "box", None),
    ("RubblePile", rubble_pile, None, 1024, 0.4, "none", None),
    ("EuroBin", euro_bin, None, 1024, 0.45, "box", None),
    ("FoodCaddy", food_caddy, None, 512, 0.5, "none", None),
    ("RoadClosedBoard", road_closed_board, lambda l: {"SignFace": road_closed_board.last_face}, 1024, 0.5, "box", None),
    ("LitterPile", lambda l: litter_pile(l, 21), None, 512, 0.5, "none", None),
    ("LitterPile2", lambda l: litter_pile(l, 33), None, 512, 0.5, "none", None),
    ("Mattress", mattress, None, 1024, 0.5, "none", None),
    ("Trolley", shopping_trolley, None, 1024, 0.4, "box", None),
]
for _nm, _sign, _S, _h, _two in [("SignSpeed30", "speed30", 0.62, 2.35, False), ("SignSpeed20", "speed20", 0.62, 2.35, False),
                                 ("SignNoEntry", "noentry", 0.62, 2.35, False), ("SignGiveWay", "giveway", 0.95, 2.4, False),
                                 ("SignSlow", "slow", 0.9, 2.3, False), ("SignNoThrough", "nothrough", 0.62, 2.35, False),
                                 ("SignNoParking", "noparking", 0.5, 2.3, False), ("SignDiversion", "diversion", 0.9, 2.2, False),
                                 ("StreetHigh", "street_high", 1.1, 0.95, True), ("StreetChapel", "street_chapel", 1.1, 0.95, True),
                                 ("StreetPark", "street_park", 1.1, 0.95, True)]:
    _b, _e = sign_extras_factory(_sign, _S, _h, _two)
    PROPS.append((_nm, _b, _e, 1024, 0.5, "capsule" if not _two else "box", None))

SURF["body"] = SURF["plastic_black"]
SURF["lid"] = SURF["plastic_black"]


def test_surface(surf, path):
    """Debug: three spheres of one surface - as built, without its normal input, and with a plain base colour."""
    setup_cycles()
    clear_scene()
    cut = {0: [], 1: ["Normal"], 2: ["Roughness"], 3: ["Metallic"], 4: ["Normal", "Roughness", "Metallic", "Base Color"]}
    for i in range(5):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.4, location=((i - 2) * 0.9, 0, 0.45))
        o = bpy.context.active_object
        bpy.ops.object.shade_smooth()
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.uv.smart_project()
        bpy.ops.object.mode_set(mode='OBJECT')
        m = build_material(f"t{i}", SURF[surf])
        b = m.node_tree.nodes[m["bsdf"]]
        for inp in cut[i]:
            for l in list(b.inputs[inp].links):
                m.node_tree.links.remove(l)
        if "Base Color" in cut[i]:
            b.inputs["Base Color"].default_value = SURF[surf].get("color", (0.5, 0.5, 0.5, 1))
        print("TEST", i, "links into bsdf:", [(l.from_node.bl_idname, l.to_socket.name) for l in m.node_tree.links if l.to_node == b])
        o.data.materials.append(m)
    debug_render(bpy.data.objects[2], path)


def main():
    if "test" in OPTS:
        test_surface(OPTS["test"], OPTS["testout"])
        return
    setup_cycles()
    t0 = time.time()
    man_path = os.path.join(OUT, "kit.json")
    if "previewonly" in OPTS:
        with open(man_path, encoding="utf-8") as f:
            names = [e["name"] for e in json.load(f)["props"]]
        for n in names:
            if (not ONLY or n in ONLY) and os.path.exists(os.path.join(OUT, n, n + ".fbx")):
                PREVIEW_OBJS[n] = os.path.join(OUT, n, n + ".fbx")
        render_preview(PREVIEW)
        return
    if os.path.exists(man_path):
        with open(man_path, encoding="utf-8") as f:
            old = json.load(f)
        if "props" in old:
            MANIFEST.update({e["name"]: {k: v for k, v in e.items() if k != "name"} for e in old["props"]})
        else:
            MANIFEST.update(old)
    for (name, body, extras, res, lod1, col, variants) in PROPS:
        if ONLY and name not in ONLY and not any(o.startswith(name) for o in ONLY):
            continue
        make_prop(name, body, extras, res, lod1, col, variants)
        # written after every prop, so a later failure keeps what was made
        with open(man_path, "w", encoding="utf-8") as f:
            json.dump({"props": [dict(name=k, **v) for k, v in sorted(MANIFEST.items())]}, f, indent=1)
    if OPTS.get("ph", "1") == "1":
        for (name, pid, res, lod1, col, budget, kw) in PH_PROPS:
            try:
                ph_prop(name, pid, res, lod1, col, budget, **kw)
            except Exception as e:
                import traceback
                traceback.print_exc()
                print(f"PH FAILED {name}: {e}")
            with open(man_path, "w", encoding="utf-8") as f:
                json.dump({"props": [dict(name=k, **v) for k, v in sorted(MANIFEST.items())]}, f, indent=1)
    print(f"KIT done: {len(MANIFEST)} props in the manifest, {time.time() - t0:.0f}s")
    if PREVIEW:
        render_preview(PREVIEW)


def render_preview(path):
    """Every exported prop photographed on its own (three-quarter front view, a 1.8 m figure for scale where the
    prop is small enough), then tiled into one contact sheet at path."""
    names = sorted(PREVIEW_OBJS)
    shots = []
    for n in names:
        clear_scene()
        bpy.ops.import_scene.fbx(filepath=PREVIEW_OBJS[n])
        root = [o for o in bpy.context.selected_objects if o.type == 'EMPTY'][0]
        for o in root.children:
            if o.name.endswith("_LOD1"):
                o.hide_render = True
        l0 = [o for o in root.children if o.name.endswith("_LOD0")][0]
        d = os.path.join(OUT, n)
        for s in l0.material_slots:
            if s.material and s.material.name.startswith("Body"):
                s.material = preview_material(n, d)
        bb = [l0.matrix_world @ Vector(c) for c in l0.bound_box]
        mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
        mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        p = os.path.join(os.path.dirname(path), f"_prev_{n}.png")
        studio_shot(mn, mx, p)
        shots.append(p)
    # contact sheet
    cols, cell = 6, 400
    rows = (len(shots) + cols - 1) // cols
    sheet = np.full((rows * cell, cols * cell, 4), 1.0, np.float32)
    for i, p in enumerate(shots):
        im = bpy.data.images.load(p)
        w, h = im.size
        a = np.array(im.pixels[:], np.float32).reshape(h, w, 4)
        bpy.data.images.remove(im)
        ys = (np.arange(cell) * h / cell).astype(int)
        xs = (np.arange(cell) * w / cell).astype(int)
        r, c = i // cols, i % cols
        sheet[(rows - 1 - r) * cell:(rows - r) * cell, c * cell:(c + 1) * cell] = a[ys][:, xs]
    img = bpy.data.images.new("sheet", cols * cell, rows * cell, alpha=False)
    img.pixels = sheet.ravel()
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    print("preview", path, len(shots))


def studio_shot(mn, mx, path):
    size = max((mx - mn).length, 0.5)
    ctr = (mn + mx) / 2
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, 0))
    gm = bpy.data.materials.new("Ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.12, 0.12, 0.115, 1)
    bpy.context.active_object.data.materials.append(gm)
    if mx.z < 3.0:
        bpy.ops.mesh.primitive_cube_add(size=1, location=(mn.x - 0.45, mx.y + 0.3, 0.9))
        bpy.context.active_object.scale = (0.4, 0.25, 1.8)
    sc = bpy.context.scene
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.2
    sun.rotation_euler = (math.radians(50), math.radians(8), math.radians(-30))
    sc.collection.objects.link(sun)
    w = bpy.data.worlds.new("w")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.48, 0.52, 1)
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
    sc.world = w
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x = sc.render.resolution_y = 600
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 50
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.location = ctr + Vector((size * 0.55, -size * 1.25, size * 0.45))
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = path
    sc.view_settings.view_transform = 'AgX' if 'AgX' in [i.identifier for i in sc.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Filmic'
    bpy.ops.render.render(write_still=True)


def render_preview_old(path):
    x = 0.0
    bpy.ops.mesh.primitive_plane_add(size=200, location=(x / 2, 0, 0))
    gm = bpy.data.materials.new("Ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.12, 0.12, 0.115, 1)
    bpy.context.active_object.data.materials.append(gm)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(-0.8, 0.6, 0.9))
    bpy.context.active_object.scale = (0.45, 0.3, 1.8)
    sc = bpy.context.scene
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(50), math.radians(8), math.radians(-30))
    sc.collection.objects.link(sun)
    w = bpy.data.worlds.new("w")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.48, 0.52, 1)
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
    sc.world = w
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x, sc.render.resolution_y = 2400, 1000
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 35
    sc.collection.objects.link(cam)
    sc.camera = cam
    mid = x / 2
    cam.location = (mid, -max(6.0, x * 0.62), 2.6)
    tgt = Vector((mid, 0, 1.0))
    cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = path
    sc.view_settings.view_transform = 'AgX' if 'AgX' in [i.identifier for i in sc.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Filmic'
    bpy.ops.render.render(write_still=True)
    print("preview", path)


if OPTS.get("lib") != "1":
    main()
