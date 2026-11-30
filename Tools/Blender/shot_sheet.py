# Contact sheet of in-game photos (16:9 or any shape): each shrunk to a tile_w x tile_h tile, in a grid, row by row.
# Usage: blender --background --factory-startup --python shot_sheet.py -- <out.png> <tile_w> <tile_h> <columns> <img> [img ...]
import bpy, sys
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
out, tw, th, cols, files = argv[0], int(argv[1]), int(argv[2]), int(argv[3]), argv[4:]
rows = (len(files) + cols - 1) // cols
gap = 4
W, H = cols * tw + (cols - 1) * gap, rows * th + (rows - 1) * gap
sheet = np.zeros((H, W, 4), dtype=np.float32)
sheet[..., 3] = 1.0
for i, f in enumerate(files):
    img = bpy.data.images.load(f)
    img.scale(tw, th)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(th, tw, img.channels)
    if img.channels == 3:
        px = np.concatenate([px, np.ones((th, tw, 1), np.float32)], axis=2)
    r, c = i // cols, i % cols
    y0 = H - (r + 1) * th - r * gap          # Blender images are stored bottom-up
    x0 = c * (tw + gap)
    sheet[y0:y0 + th, x0:x0 + tw, :] = px[:, :, :4]
    bpy.data.images.remove(img)
res = bpy.data.images.new("sheet", W, H, alpha=False)
res.pixels = sheet.ravel()
res.filepath_raw = out
res.file_format = 'PNG'
res.save()
print(f"SHEET {out} {W}x{H}, {len(files)} images")
