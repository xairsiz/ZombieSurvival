# Takes makers' marks off a downloaded gun's textures (rework 2, WPN006). The research and the lessons index: real-gun
# trademarks and engravings stay out of the game (generic names; a precaution, not legal advice). The Desert Eagle model
# carries the maker's eagle medallions on its grips and its roll marks on the slide.
#
# Each patch covers a rectangle (or a circle) with texture from a clean area of the same part, row by row from a source
# band, mirrored back and forth so there is no seam, with a feathered edge; the same patch goes on the colour, normal and
# mask maps of that material (their UV layouts are the same; the sizes may differ and are scaled).
# Usage: blender -b --factory-startup -P vm_debrand.py -- <config.json>
# config: {"maps": ["textures/Slide_Image_0.png", ...] (paths from the config's "root"), "root": "SourceAssets/...",
#          "patches": [{"rect": [x, y, w, h] or "circle": [cx, cy, r], "from": [x, y, w, h], "feather": px}],
#          "size": 4096 (the pixel space the patches are written in)}
# Pixel coordinates are from the image's top-left, as an image viewer shows them.
import bpy, sys, os, json
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
cfg = json.load(open(sys.argv[sys.argv.index("--") + 1]))
root = os.path.join(ROOT, cfg["root"])
space = float(cfg.get("size", 4096))


def patch(px, w, h, p):
    s = w / space
    fx, fy, fw, fh = [int(round(v * s)) for v in p["from"]]
    feather = max(1, int(round(p.get("feather", 12) * s)))
    if "rect" in p:
        x, y, rw, rh = [int(round(v * s)) for v in p["rect"]]
        mask = np.zeros((rh, rw), np.float32)
        yy, xx = np.mgrid[0:rh, 0:rw]
        d = np.minimum(np.minimum(xx, rw - 1 - xx), np.minimum(yy, rh - 1 - yy)).astype(np.float32)
        mask = np.clip(d / feather, 0.0, 1.0)
    else:
        cx, cy, r = [int(round(v * s)) for v in p["circle"]]
        x, y, rw, rh = cx - r - feather, cy - r - feather, 2 * (r + feather), 2 * (r + feather)
        yy, xx = np.mgrid[0:rh, 0:rw]
        dist = np.sqrt((xx - rw / 2.0) ** 2 + (yy - rh / 2.0) ** 2)
        mask = np.clip((r + feather - dist) / feather, 0.0, 1.0).astype(np.float32)
    # the source band, mirrored back and forth to fill the target's height (and width)
    src = px[fy:fy + fh, fx:fx + fw]
    ry = np.arange(rh) % (2 * fh)
    ry = np.where(ry < fh, ry, 2 * fh - 1 - ry)
    rx = np.arange(rw) % (2 * fw)
    rx = np.where(rx < fw, rx, 2 * fw - 1 - rx)
    fill = src[ry][:, rx]
    dst = px[y:y + rh, x:x + rw]
    m = mask[..., None]
    px[y:y + rh, x:x + rw] = dst * (1.0 - m) + fill * m


for rel in cfg["maps"]:
    path = os.path.join(root, rel)
    img = bpy.data.images.load(path)
    img.colorspace_settings.name = 'Non-Color'          # write back exactly what was read
    w, h = img.size
    c = img.channels
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, c)[::-1]   # top row first, as a viewer shows it
    for p in cfg["patches"]:
        patch(px, w, h, p)
    img.pixels[:] = px[::-1].reshape(-1)
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    print(f"DEBRAND {rel}: {len(cfg['patches'])} patches, {w}x{h}")
