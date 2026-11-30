# Credits - graphics stream (Dead Valley remaster, 2026-11-30)

Every asset below was downloaded by the graphics stream into `SourceAssets/Remaster/graphics/<asset>/` (data only,
nothing executed). Unity copies: `Assets/_Project/Art/Remaster/graphics/` (sky HDRIs, generated grime map and cloud
cookie); the texture sets are packed into generated texture arrays at build time (`Editor/DetailTextures.cs`).
All are CC0 1.0 (public domain): commercial use allowed, no attribution required (credited anyway).

## Downloaded for the remaster

| Asset | Author(s) | Page | Licence | Files | Used for |
|---|---|---|---|---|---|
| White Stucco 02 | Dimitrios Savva | https://polyhaven.com/a/white_stucco_02 | CC0 | diff, nor_gl, rough, ao (2K JPG) | Layer 1: roughcast / pebbledash render on house walls |
| Rough Concrete | Dimitrios Savva | https://polyhaven.com/a/rough_concrete | CC0 | diff, nor_gl, rough, ao (2K JPG) | Layer 17: kerbs, sills, lintels, steps, concrete blocks |
| Rust Coarse 01 | Dimitrios Savva, Rico Cilliers | https://polyhaven.com/a/rust_coarse_01 | CC0 | diff, nor_gl, rough, ao (2K JPG) | Layer 16: rusty metal (skips, burnt cars, rusty floors) |
| Painted Metal Shutter | Dario Barresi, Rico Cilliers, Charlotte Baglioni | https://polyhaven.com/a/painted_metal_shutter | CC0 | diff, nor_gl, rough, ao (2K JPG) | Layer 7: painted metal (car bodies, bins, roller doors, posts) |
| Rubble | Amal Kumar | https://polyhaven.com/a/rubble | CC0 | diff, nor_gl, rough, ao (2K JPG) | Layer 11 and the terrain rubble layer |
| Red Brick 03 (AO map) | Rob Tuytel | https://polyhaven.com/a/red_brick_03 | CC0 | ao (2K JPG) | Layer 0 brick: ambient occlusion |
| Roof Slates 03 (AO map) | Rob Tuytel | https://polyhaven.com/a/roof_slates_03 | CC0 | ao | Layer 2 slate roofs |
| Asphalt 02 (AO map) | Rob Tuytel | https://polyhaven.com/a/asphalt_02 | CC0 | ao | Layer 3 roads |
| Concrete Pavement 02 (AO map) | Charlotte Baglioni | https://polyhaven.com/a/concrete_pavement_02 | CC0 | ao | Layer 4 paving slabs, terrain pavement |
| Wood Floor Worn (AO map) | Dimitrios Savva | https://polyhaven.com/a/wood_floor_worn | CC0 | ao | Layer 5 floors and furniture |
| Weathered Planks (AO map) | Dario Barresi, Dimitrios Savva | https://polyhaven.com/a/weathered_planks | CC0 | ao | Layer 6 planks, boards, pallets |
| Dirty Carpet (AO map) | Rohit Seervi | https://polyhaven.com/a/dirty_carpet | CC0 | ao | Layer 8 fabric |
| Decrepit Wallpaper (AO map) | Rob Tuytel | https://polyhaven.com/a/decrepit_wallpaper | CC0 | ao | Layer 9 wallpaper |
| Castle Wall Slates (AO map) | Rob Tuytel | https://polyhaven.com/a/castle_wall_slates | CC0 | ao | Layer 10 Welsh stone walls |
| Brown Mud Leaves 01 (AO map) | Rob Tuytel | https://polyhaven.com/a/brown_mud_leaves_01 | CC0 | ao | Layer 12 mud |
| Leafy Grass (AO map) | Charlotte Baglioni | https://polyhaven.com/a/leafy_grass | CC0 | ao | Layer 13 grass |
| Painted Plaster Wall (AO map) | Amal Kumar | https://polyhaven.com/a/painted_plaster_wall | CC0 | ao | Layer 14 interior plaster, ceilings |
| Wood Peeling Paint Weathered (AO map) | Rob Tuytel, Dimitrios Savva | https://polyhaven.com/a/wood_peeling_paint_weathered | CC0 | ao | Layer 15 painted doors, frames, fences |
| Concrete Wall 008 (AO map) | Dario Barresi, Charlotte Baglioni | https://polyhaven.com/a/concrete_wall_008 | CC0 | ao | Layer 18 concrete walls |
| Kloofendal Overcast (Pure Sky) | Greg Zaal | https://polyhaven.com/a/kloofendal_overcast_puresky | CC0 | kloofendal_overcast_puresky_4k.hdr | Day sky, ambient light, reflections |
| Kloppenheim 01 (Pure Sky) | Greg Zaal, Jarod Guest | https://polyhaven.com/a/kloppenheim_01_puresky | CC0 | kloppenheim_01_puresky_4k.hdr | Dusk sky (its glow is turned towards the setting sun) |
| Kloppenheim 07 (Pure Sky) | Greg Zaal, Jarod Guest | https://polyhaven.com/a/kloppenheim_07_puresky | CC0 | kloppenheim_07_puresky_4k.hdr | Night sky (overcast with town glow) |
| Leaking 012 A | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Leaking012A | CC0 | 2K-JPG zip (Color, Roughness, Normal, Displacement, ...) | Leak-streak mask (roughness map) in the grime map, R channel |
| Leaking 017 A | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Leaking017A | CC0 | 2K-JPG zip | Second leak-streak mask, B channel |

Download total: 155,517,731 bytes (about 148 MB).

## Already in the project and now used by the graphics stream

From `SourceAssets/Textures/PolyHaven` (downloaded 2026-11-29, ART007, CC0, see that folder's LICENCE.txt): the 2K
diff / nor_gl / rough maps of red_brick_03, roof_slates_03, asphalt_02, concrete_pavement_02, wood_floor_worn,
weathered_planks, dirty_carpet, decrepit_wallpaper, castle_wall_slates, brown_mud_leaves_01, leafy_grass,
painted_plaster_wall, wood_peeling_paint_weathered, concrete_wall_008.

## Generated (no third-party content)

- `Assets/_Project/Art/Remaster/graphics/GrimeMap.png`: leak streaks from the two ambientCG maps above plus procedural noise.
- `Assets/_Project/Art/Remaster/graphics/CloudCookie.png`: procedural cloud shadows for the sun.
- The flashlight cookie is generated at run time (`Scripts/Player/Flashlight.cs`).
