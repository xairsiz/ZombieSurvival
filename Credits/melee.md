# Credits - melee stream (rework 2, 2026-11-30)

All four models are from Poly Haven, which publishes every asset under **CC0** (public domain, commercial use allowed, no attribution required; credited here anyway). Downloaded at 2K from the official API (`api.polyhaven.com/files/<id>`, files on `dl.polyhaven.org`), packed into one GLB each by `Tools/Blender/melee_gltf2glb.py` (no change to the model), imported by `WeaponImporter`'s textured path.

| Asset | Author | Page | Licence | Files | Used for |
|---|---|---|---|---|---|
| Machete | Ulan Cabanilla | https://polyhaven.com/a/machete | CC0 | `SourceAssets/Rework2/melee/machete/` (machete_2k.gltf, machete.bin, textures/machete_diff_2k.jpg, machete_nor_gl_2k.jpg, machete_arm_2k.jpg; machete.glb) | the machete (held and on the ground) |
| Crowbar 01 | Alexander Otterbeck | https://polyhaven.com/a/crowbar_01 | CC0 | `SourceAssets/Rework2/melee/crowbar_01/` (same set; crowbar_01.glb) | the crowbar |
| Baseball Bat | Enrique Martín | https://polyhaven.com/a/baseball_bat | CC0 | `SourceAssets/Rework2/melee/baseball_bat/` (same set; baseball_bat.glb) | the baseball bat |
| Small Plastic Torch | Abiyyu Panggalih (Abiyyu_xyz) | https://polyhaven.com/a/small_plastic_torch | CC0 | `SourceAssets/Rework2/melee/small_plastic_torch/` (same set; small_plastic_torch.glb) | the torch (flashlight item) |

Modified: the machete's, crowbar's and bat's colour maps were lifted into the art bible's range by `Tools/Blender/melee_albedo_fix.py` (bare steel from sRGB luma 62-71 to 158-168, the bat's wood from 46 to 110; the lifted maps are the `*_diff_2k_r2.png` files, the originals are kept beside them) before packing.

Not used (downloaded, judged and deleted): Poly Haven "Vintage Flashlight" (Omar M. El-Safy, CC0): a lantern with a carrying bar, not a hand torch.

The first-person arms are the existing gloved arms of Cransh's FPS pistol package (Sketchfab, CC BY 4.0, credited in `SourceAssets/Sketchfab/CREDITS.md`). The new melee and fists clips on them (`R2_Fists.fbx`, `R2_Melee1H.fbx`, `R2_Torch.fbx` in `SourceAssets/Sketchfab/ccransh_Pistol_fbx/source/`) are our own, made by `Tools/Blender/fists_arms.py` and `Tools/Blender/melee_arms.py`.

Downloads: 4 models kept (about 34 MB of source files), 1 discarded (about 4.5 MB).
