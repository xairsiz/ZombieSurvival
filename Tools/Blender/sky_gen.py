# Dead Valley sky generator (ART004): a damp, overcast British sky with a brighter patch where the sun breaks through,
# rendered by Cycles as an equirectangular panorama for Unity's Skybox/Panoramic shader (also the reflection source).
# Made entirely in Blender: a world shader of layered noise clouds over a grey-blue gradient. No downloads, no AI.
#
# Usage: blender --background --factory-startup --python sky_gen.py -- <out.png> [width] [seed]
import bpy, sys, math

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0]
W = int(argv[1]) if len(argv) > 1 else 4096
SEED = float(argv[2]) if len(argv) > 2 else 3.0

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 24
scene.cycles.use_denoising = False
scene.render.resolution_x, scene.render.resolution_y = W, W // 2
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_depth = '16'
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'

world = bpy.data.worlds.new("Sky")
scene.world = world
world.use_nodes = True
nt = world.node_tree
nt.nodes.clear()
N = nt.nodes.new
L = nt.links.new

out = N("ShaderNodeOutputWorld")
bg = N("ShaderNodeBackground")
L(bg.outputs[0], out.inputs[0])

# view direction
coord = N("ShaderNodeTexCoord")
sep = N("ShaderNodeSeparateXYZ")
L(coord.outputs["Generated"], sep.inputs[0])      # world background: Generated = direction
dirn = N("ShaderNodeVectorMath"); dirn.operation = 'NORMALIZE'
L(coord.outputs["Generated"], dirn.inputs[0])
sepd = N("ShaderNodeSeparateXYZ"); L(dirn.outputs[0], sepd.inputs[0])

# elevation 0 (horizon) .. 1 (zenith)
elev = N("ShaderNodeMath"); elev.operation = 'MAXIMUM'; elev.inputs[1].default_value = 0.0
L(sepd.outputs[2], elev.inputs[0])

# base gradient: pale grey haze at the horizon, cool slate grey overhead
grad = N("ShaderNodeValToRGB")
grad.color_ramp.elements[0].position = 0.0
grad.color_ramp.elements[0].color = (0.50, 0.53, 0.55, 1)
grad.color_ramp.elements[1].position = 0.55
grad.color_ramp.elements[1].color = (0.24, 0.29, 0.36, 1)
L(elev.outputs[0], grad.inputs[0])

# clouds: project the direction onto a flat cloud deck (x/z, y/z) so they shrink toward the horizon
den = N("ShaderNodeMath"); den.operation = 'ADD'; den.inputs[1].default_value = 0.08
L(sepd.outputs[2], den.inputs[0])
px = N("ShaderNodeMath"); px.operation = 'DIVIDE'; L(sepd.outputs[0], px.inputs[0]); L(den.outputs[0], px.inputs[1])
py = N("ShaderNodeMath"); py.operation = 'DIVIDE'; L(sepd.outputs[1], py.inputs[0]); L(den.outputs[0], py.inputs[1])
comb = N("ShaderNodeCombineXYZ"); L(px.outputs[0], comb.inputs[0]); L(py.outputs[0], comb.inputs[1])
comb.inputs[2].default_value = SEED

def noise(scale, detail, rough, dist=0.0):
    n = N("ShaderNodeTexNoise")
    n.noise_dimensions = '3D'
    n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail
    n.inputs["Roughness"].default_value = rough
    if "Distortion" in n.inputs:
        n.inputs["Distortion"].default_value = dist
    L(comb.outputs[0], n.inputs["Vector"])
    return n

big = noise(0.9, 6.0, 0.55, 0.5)        # banks of cloud
fine = noise(3.0, 8.0, 0.62, 0.25)      # breakup
mix = N("ShaderNodeMath"); mix.operation = 'MULTIPLY_ADD'
L(fine.outputs["Fac"], mix.inputs[0]); mix.inputs[1].default_value = 0.35; L(big.outputs["Fac"], mix.inputs[2])

# cover: mostly overcast, with a few thinner gaps
cover = N("ShaderNodeValToRGB")
cover.color_ramp.elements[0].position = 0.50
cover.color_ramp.elements[0].color = (0, 0, 0, 1)
cover.color_ramp.elements[1].position = 0.66
cover.color_ramp.elements[1].color = (1, 1, 1, 1)
L(mix.outputs[0], cover.inputs[0])

# cloud colour: lit tops light grey, darker undersides where the cloud is thick
shade = N("ShaderNodeValToRGB")
shade.color_ramp.elements[0].position = 0.55
shade.color_ramp.elements[0].color = (0.66, 0.68, 0.71, 1)
shade.color_ramp.elements[1].position = 0.88
shade.color_ramp.elements[1].color = (0.22, 0.24, 0.28, 1)
L(mix.outputs[0], shade.inputs[0])

# clouds fade into the haze near the horizon
hfade = N("ShaderNodeMapRange")
hfade.inputs["From Min"].default_value = 0.0
hfade.inputs["From Max"].default_value = 0.22
L(elev.outputs[0], hfade.inputs["Value"])
amount = N("ShaderNodeMath"); amount.operation = 'MULTIPLY'
L(cover.outputs[0], amount.inputs[0]); L(hfade.outputs[0], amount.inputs[1])
sky = N("ShaderNodeMix"); sky.data_type = 'RGBA'
L(amount.outputs[0], sky.inputs[0]); L(grad.outputs[0], sky.inputs[6]); L(shade.outputs[0], sky.inputs[7])

# a soft glow where the sun breaks through (matches the sun's direction in PrototypeBuilder: 32 deg up)
sund = N("ShaderNodeVectorMath"); sund.operation = 'DOT_PRODUCT'
L(dirn.outputs[0], sund.inputs[0])
az = math.radians(180 - 55)        # roughly the light's azimuth after Unity's axes; the glow is broad anyway
el = math.radians(32)
sund.inputs[1].default_value = (math.cos(el) * math.sin(az), math.cos(el) * math.cos(az), math.sin(el))
glow = N("ShaderNodeMapRange")
glow.inputs["From Min"].default_value = 0.90
glow.inputs["From Max"].default_value = 1.0
glow.inputs["To Max"].default_value = 0.35
L(sund.outputs["Value"], glow.inputs["Value"])
gl2 = N("ShaderNodeMath"); gl2.operation = 'POWER'; gl2.inputs[1].default_value = 2.0
L(glow.outputs[0], gl2.inputs[0])
warm = N("ShaderNodeMix"); warm.data_type = 'RGBA'; warm.blend_type = 'ADD'
L(gl2.outputs[0], warm.inputs[0]); L(sky.outputs[2], warm.inputs[6]); warm.inputs[7].default_value = (1.0, 0.92, 0.78, 1)

# below the horizon: a dull ground haze (Unity never shows much of it)
below = N("ShaderNodeMath"); below.operation = 'LESS_THAN'; below.inputs[1].default_value = 0.0
L(sepd.outputs[2], below.inputs[0])
final = N("ShaderNodeMix"); final.data_type = 'RGBA'
L(below.outputs[0], final.inputs[0]); L(warm.outputs[2], final.inputs[6]); final.inputs[7].default_value = (0.42, 0.44, 0.44, 1)
L(final.outputs[2], bg.inputs["Color"])
bg.inputs["Strength"].default_value = 1.0

cam_data = bpy.data.cameras.new("pano")
cam_data.type = 'PANO'
try:
    cam_data.panorama_type = 'EQUIRECTANGULAR'
except AttributeError:
    cam_data.cycles.panorama_type = 'EQUIRECTANGULAR'
cam = bpy.data.objects.new("pano", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
cam.rotation_euler = (math.radians(90), 0, 0)     # looking at the horizon: the panorama's centre row is the horizon
scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print("sky", OUT, W, "x", W // 2)
