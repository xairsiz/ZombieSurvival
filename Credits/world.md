# Credits: world stream (remaster, 2026-11-30)

Terrain ground layers for the eight countryside and section tiles around Morriston. Raw files in
`SourceAssets/Remaster/world/<asset>/`; Unity copies (albedo, OpenGL normal, packed mask map) in
`Assets/_Project/Art/Remaster/world/Terrain/`. All CC0 (public domain): no attribution required, credited anyway.

| Asset | Used as | Author | Page | Licence | Files |
|---|---|---|---|---|---|
| Brown Mud 02 | `Mud` layer (field gateways, ploughed fields, river banks, forest floor) | Rob Tuytel (Poly Haven) | https://polyhaven.com/a/brown_mud_02 | CC0 | `brown_mud_02_diff_2k.jpg`, `_nor_gl_2k.jpg`, `_arm_2k.jpg`, `_disp_2k.jpg` |
| Rock Face 03 | `Rock` layer (steep slopes, tors, the quarry faces) | Dario Barresi (photography), Rico Cilliers (processing), Poly Haven | https://polyhaven.com/a/rock_face_03 | CC0 | `rock_face_03_diff_2k.jpg`, `_nor_gl_2k.jpg`, `_arm_2k.jpg`, `_disp_2k.jpg` |
| Damp Beach Sand | `Sand` layer (Swansea Bay beaches, the river mouth) | Dimitrios Savva (Poly Haven) | https://polyhaven.com/a/damp_beach_sand | CC0 | `damp_beach_sand_diff_2k.jpg`, `_nor_gl_2k.jpg`, `_arm_2k.jpg`, `_disp_2k.jpg` |
| Gravel Ground 01 | `Gravel` layer (verges, lay-bys, quarry floor, farmyard, docks) | Rob Tuytel (Poly Haven) | https://polyhaven.com/a/gravel_ground_01 | CC0 | `gravel_ground_01_diff_2k.jpg`, `_nor_gl_2k.jpg`, `_arm_2k.jpg`, `_disp_2k.jpg` |
| Grass 004 | `Meadow` layer (hay meadows, field margins) and the far skirt's texture | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Grass004 | CC0 | `Grass004_2K-JPG_Color.jpg`, `_NormalGL.jpg`, `_Roughness.jpg`, `_AmbientOcclusion.jpg`, `_Displacement.jpg`, `Grass004.png` (preview) |
| Ground 037 | `Moor` layer (moorland, stubble, rough grazing, the bog margins) | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Ground037 | CC0 | `Ground037_2K-JPG_Color.jpg`, `_NormalGL.jpg`, `_Roughness.jpg`, `_AmbientOcclusion.jpg`, `_Displacement.jpg`, `Ground037.png` (preview) |

Generated in code (no download): the water ripple normal map (`Art/Remaster/world/Water/WaterNormal_v2.png`) and the
chain-link fence texture (`Art/Remaster/world/Fence/ChainLink.png`).

The grass and paving layers next to Morriston reuse Morriston's own terrain layers (Poly Haven `leafy_grass` and
`concrete_pavement_02`, credited in `SourceAssets/CREDITS.md`), so the town's border shows no seam.

Download total: 6 texture sets, about 94 MB on disk after unpacking (two ambientCG zips of ~38 MB each were unpacked
and removed; the unused DirectX normals and Blender/USD files were removed).
