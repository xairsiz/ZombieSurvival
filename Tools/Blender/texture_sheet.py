# Contact sheet of texture images: each image shrunk to a tile, laid out in a grid, labelled by order.
# Usage: blender --background --factory-startup --python texture_sheet.py -- <out.png> <tile_px> <columns> <img> [img ...]
import bpy, sys
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
out, tile, cols, files = argv[0], int(argv[1]), int(argv[2]), argv[3:]
rows = (len(files) + cols - 1) // cols
sheet = np.zeros((rows * tile, cols * tile, 4), dtype=np.float32)
sheet[..., 3] = 1.0
for i, f in enumerate(files):
    img = bpy.data.images.load(f)
    img.scale(tile, tile)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(tile, tile, img.channels)
    if img.channels == 3:
        px = np.concatenate([px, np.ones((tile, tile, 1), np.float32)], axis=2)
    r, c = i // cols, i % cols
    # Blender images are stored bottom-up; rows are laid out top to bottom in the sheet
    y0 = (rows - 1 - r) * tile
    sheet[y0:y0 + tile, c * tile:(c + 1) * tile, :] = px[:, :, :4]
    bpy.data.images.remove(img)
res = bpy.data.images.new("sheet", cols * tile, rows * tile, alpha=False)
res.pixels = sheet.ravel()
res.filepath_raw = out
res.file_format = 'PNG'
res.save()
print("sheet", out, len(files), "images")
