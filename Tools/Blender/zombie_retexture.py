# Dead Valley soldier retexture (ZOM003): the Mixamo "Warzombie" wears a historic German officer's uniform, with
# national insignia on the cap and chest. Dead Valley is set in present-day Swansea, so the soldier becomes a British
# army officer in khaki service dress (peaked cap, brown leather, brass buttons; red collar tabs are British too).
#   - insignia are painted out with a feathered clone of plain cloth from elsewhere on the same texture,
#     and flattened in the normal map so no relief is left;
#   - the medal and its ribbons are recoloured (silver cross, dull ribbons), the gold cords and shoulder boards
#     become brown leather and khaki cloth;
#   - every low-saturation cloth pixel (the grey-green uniform and breeches) is tinted to khaki; skin islands are
#     excluded by rectangle so the face and hands keep their colour.
# Pixel boxes are in image coordinates of the 2048 px texture (x right, y down), measured on zoomed crops.
# Usage: blender --background --factory-startup --python zombie_retexture.py -- <in.fbx> <out_dir>
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
src, out_dir = argv[0], os.path.abspath(argv[1])     # absolute: with no .blend open, a relative save path goes nowhere
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src, use_image_search=True)


def find_image(socket_name):
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        for n in m.node_tree.nodes:
            if n.type == 'TEX_IMAGE' and n.image and any(l.to_socket.name == socket_name for l in n.outputs[0].links):
                return n.image
    raise SystemExit(f"no image on {socket_name}")


def read(img):
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(h, w, 4)[::-1].copy()          # top-left origin, like the measured boxes


def write(a, name, like):
    h, w = a.shape[:2]
    out = bpy.data.images.new(name, w, h, alpha=True)
    out.colorspace_settings.name = like.colorspace_settings.name
    out.pixels.foreach_set(np.ascontiguousarray(a[::-1]).ravel())
    path = os.path.join(out_dir, name + ".png")
    out.filepath_raw = path
    out.file_format = 'PNG'
    out.save()
    print("wrote", path)


def box_mask(shape, x0, y0, x1, y1, feather=6):
    h, w = shape[:2]
    ys, xs = np.mgrid[0:h, 0:w]
    dx = np.minimum(xs - x0, x1 - xs)
    dy = np.minimum(ys - y0, y1 - ys)
    return np.clip(np.minimum(dx, dy) / feather, 0, 1).astype(np.float32)[..., None]


def clone(a, box, dx, dy):
    """Covers box with the pixels at (x+dx, y+dy), feathered at the edges."""
    x0, y0, x1, y1 = box
    m = box_mask(a.shape, x0, y0, x1, y1)
    shifted = np.roll(np.roll(a, -dy, axis=0), -dx, axis=1)
    a[:] = a * (1 - m) + shifted * m


def box_blur(a, r):
    """Separable box blur with radius r (edge pixels repeated)."""
    k = 2 * r + 1
    p = np.pad(a, ((r, r), (r, r), (0, 0)), mode='edge')
    c = np.cumsum(p, axis=0)
    c = np.concatenate([np.zeros_like(c[:1]), c], axis=0)
    a1 = (c[k:] - c[:-k]) / k
    c = np.cumsum(a1, axis=1)
    c = np.concatenate([np.zeros_like(c[:, :1]), c], axis=1)
    return (c[:, k:] - c[:, :-k]) / k


def inpaint(a, box, dx, dy, feather=10):
    """Paints the box out: a smooth fill blended from its four edges (keeps the stripes of a band that crosses it)
    plus the fine weave of plain cloth taken from (x+dx, y+dy), so the patch is neither a smear nor a visible copy."""
    x0, y0, x1, y1 = box
    region = a[y0:y1, x0:x1, :3]
    h, w = region.shape[:2]
    left = a[y0:y1, x0 - 3:x0, :3].mean(axis=1)[:, None]          # (h,1,3)
    right = a[y0:y1, x1:x1 + 3, :3].mean(axis=1)[:, None]
    top = a[y0 - 3:y0, x0:x1, :3].mean(axis=0)[None]              # (1,w,3)
    bottom = a[y1:y1 + 3, x0:x1, :3].mean(axis=0)[None]
    tx = (np.arange(w, dtype=np.float32) / max(w - 1, 1))[None, :, None]
    ty = (np.arange(h, dtype=np.float32) / max(h - 1, 1))[:, None, None]
    horiz = left * (1 - tx) + right * tx
    vert = top * (1 - ty) + bottom * ty
    # weight the horizontal fill more: bands and stripes on this sheet run mostly sideways
    fill = horiz * 0.7 + vert * 0.3
    src = a[y0 + dy:y1 + dy, x0 + dx:x1 + dx, :3]
    detail = src - box_blur(src, 6)
    patch = np.clip(fill + detail, 0, 1)
    m = box_mask(a.shape, x0, y0, x1, y1, feather)[y0:y1, x0:x1]
    a[y0:y1, x0:x1, :3] = region * (1 - m) + patch * m


def saturation(rgb):
    mx, mn = rgb.max(axis=-1), rgb.min(axis=-1)
    return np.where(mx > 1e-4, (mx - mn) / np.maximum(mx, 1e-4), 0)


def luminance(rgb):
    return rgb[..., 0] * 0.2126 + rgb[..., 1] * 0.7152 + rgb[..., 2] * 0.0722


def recolour(a, box, colour, keep_detail=1.0):
    """Replaces the hue in box by colour, keeping the pixel's brightness (luminance-scaled)."""
    x0, y0, x1, y1 = box
    m = box_mask(a.shape, x0, y0, x1, y1, 3)[..., 0]
    rgb = a[..., :3]
    m = m * (luminance(rgb) > 0.004)         # leave the black space between UV islands black (no colour bleed in mips)
    c = np.array(colour, np.float32)
    lum = luminance(rgb)[..., None]
    target = lum / max(luminance(c), 1e-3) * c
    target = target * keep_detail + c * (1 - keep_detail)
    a[..., :3] = rgb * (1 - m[..., None]) + target * m[..., None]


# --- insignia boxes (x0, y0, x1, y1) and the plain cloth each is cloned from --------------------------------------
CAP_INSIGNIA = (996, 150, 1070, 226)      # eagle and skull on the cap band
CHEST_EAGLE = (1264, 472, 1364, 542)      # breast eagle on the tunic front
MEDAL_CROSS = (748, 418, 842, 542)        # neck medal (the cross shape stays: it becomes bronze)
MEDAL_ARM = (836, 458, 866, 542)          # its right arm, below the round badge
RIBBONS = (882, 448, 1022, 542)           # ribbon bars
CAP_CORDS = (1088, 108, 1270, 150)        # gold chin cords
CORD_ENDS = (1244, 14, 1330, 54)          # gold cord fittings
SHOULDER_BOARDS = (1752, 30, 2014, 252)   # braided officer shoulder boards
# islands that keep their colour: face and hair, hands, feet, toes, the eye, and the exposed ribs and muscle strips
SKIN = [(0, 0, 735, 690), (55, 1145, 725, 1575), (675, 1128, 1130, 1545), (0, 1085, 180, 1280), (1605, 140, 1745, 325),
        (405, 665, 1160, 1075)]

KHAKI = (0.50, 0.44, 0.29)                # British service dress khaki (sRGB)
LEATHER = (0.30, 0.19, 0.11)

base = find_image("Base Color")
col = read(base)
rgb_before = col[..., :3].copy()

inpaint(col, CAP_INSIGNIA, 0, 110)       # weave from the cap crown below the band
inpaint(col, CHEST_EAGLE, 432, 0)        # weave from the plain back panel

# cloth tint: low saturation pixels outside the skin islands (before the item recolours, which set their own hue)
sat = saturation(rgb_before)
w = np.clip(1 - (sat - 0.10) / 0.12, 0, 1)
for x0, y0, x1, y1 in SKIN:
    w[y0:y1, x0:x1] = 0
w *= (luminance(rgb_before) > 0.04)        # leave the black background alone
w = (w * 0.85)[..., None]
lum = luminance(col[..., :3])[..., None]
kn = np.array(KHAKI, np.float32) / luminance(np.array(KHAKI, np.float32))
col[..., :3] = col[..., :3] * (1 - w) + np.clip(lum * kn, 0, 1) * w

# the neck cross becomes bronze on a crimson ribbon, like a British gallantry cross; a dark cross with silver
# edges would still read as the original decoration
recolour(col, MEDAL_CROSS, (0.58, 0.43, 0.22), keep_detail=0.6)
recolour(col, MEDAL_ARM, (0.58, 0.43, 0.22), keep_detail=0.6)
recolour(col, RIBBONS, (0.36, 0.07, 0.09), keep_detail=0.15)
recolour(col, CAP_CORDS, LEATHER)
recolour(col, CORD_ENDS, LEATHER)
recolour(col, SHOULDER_BOARDS, KHAKI)
col = np.clip(col, 0, 1)
os.makedirs(out_dir, exist_ok=True)
write(col, "Warzombie_British_color", base)

# normal map: flatten the painted-out insignia
try:
    nrm_img = find_image("Color")             # the Normal Map node's input
    nrm = read(nrm_img)
    flat = np.array([0.5, 0.5, 1.0, 1.0], np.float32)
    for b in (CAP_INSIGNIA, CHEST_EAGLE):
        m = box_mask(nrm.shape, *b)
        nrm[:] = nrm * (1 - m) + flat * m
    write(nrm, "Warzombie_British_normal", nrm_img)
except SystemExit as e:
    print("no normal map:", e)
