# Contact sheet: tiles images into one PNG with their file names, for reviewing many renders or screenshots at once.
# Usage: blender -b --factory-startup -P contact_sheet.py -- <out.png> <cols> <cell_px> <img1> [img2 ...]
# (A directory argument adds every .png/.jpg in it, sorted.)
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
out, cols, cell = argv[0], int(argv[1]), int(argv[2])
paths = []
for a in argv[3:]:
    if os.path.isdir(a):
        paths += [os.path.join(a, f) for f in sorted(os.listdir(a)) if f.lower().endswith((".png", ".jpg", ".jpeg"))]
    else:
        paths.append(a)
rows = (len(paths) + cols - 1) // cols
W, H = cols * cell, rows * cell
sheet = np.full((H, W, 4), 0.12, dtype=np.float32)
sheet[..., 3] = 1.0

def load(p):
    img = bpy.data.images.load(p, check_existing=False)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, img.channels)
    if img.channels == 3:
        px = np.concatenate([px, np.ones((h, w, 1), np.float32)], axis=2)
    bpy.data.images.remove(img)
    return px

for i, p in enumerate(paths):
    try:
        px = load(p)
    except Exception as e:
        print("skip", p, e)
        continue
    h, w = px.shape[:2]
    s = min(cell / w, cell / h)
    nw, nh = max(1, int(w * s)), max(1, int(h * s))
    ys = (np.arange(nh) / s).astype(int).clip(0, h - 1)
    xs = (np.arange(nw) / s).astype(int).clip(0, w - 1)
    small = px[ys][:, xs]
    r, c = i // cols, i % cols
    # blender images are bottom-up: row 0 goes to the top of the sheet
    y0 = H - (r + 1) * cell + (cell - nh) // 2
    x0 = c * cell + (cell - nw) // 2
    sheet[y0:y0 + nh, x0:x0 + nw] = small
    print(f"{i}: {os.path.basename(p)} -> row {r} col {c}")

img = bpy.data.images.new("sheet", W, H, alpha=False)
img.pixels = sheet.ravel()
img.filepath_raw = out
img.file_format = 'PNG'
img.save()
print("sheet", out, W, H)
