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

# Rework 2: street kit, set dressing and ground (MAP008, 2026-11-30)

Everything below is CC0 (public domain) from Poly Haven, downloaded through its public API without a login
(`Tools/Blender/ph_fetch.py`). No attribution is required; credited anyway. Raw files in
`SourceAssets/Rework2/world/polyhaven/<id>/` (models, 1k glTF) and `SourceAssets/Rework2/world/textures/<id>/` (2k maps).
The street kit's own models are made from code in `Tools/Blender/street_kit.py` and baked from these textures; the game
copies are in `Assets/_Project/Art/Rework2/world/`.

## Models (re-baked into the street kit; see `SourceAssets/Rework2/world/StreetKit/kit.json`)

| Asset | Kit name | Author | Page | Licence |
|---|---|---|---|---|
| Trashbag | BinBag, BinBagGreen, BinBagPink (tinted) | Benny Weimer | https://polyhaven.com/a/trashbag | CC0 |
| Cardboard Box 01 | CardboardBox | Rahul Chaudhary | https://polyhaven.com/a/cardboard_box_01 | CC0 |
| Vintage Suitcase | Suitcase | Maximilian Schuster | https://polyhaven.com/a/vintage_suitcase | CC0 |
| Concrete Road Barrier | ConcreteBarrier | Amal Kumar | https://polyhaven.com/a/concrete_road_barrier | CC0 |
| Wooden Crate 01 | Crate | James Ray Cock | https://polyhaven.com/a/wooden_crate_01 | CC0 |
| Painted Wooden Bench | ParkBench | Kirill Sannikov | https://polyhaven.com/a/painted_wooden_bench | CC0 |
| Covered Car | CoveredCar | MP | https://polyhaven.com/a/covered_car | CC0 |
| Utility Box 02 | CabinetGreen | James Ray Cock | https://polyhaven.com/a/utility_box_02 | CC0 |
| Utility Box 01 | CabinetGrey | James Ray Cock | https://polyhaven.com/a/utility_box_01 | CC0 |
| Water Manhole Cover | Manhole | Raunox | https://polyhaven.com/a/water_manhole_cover | CC0 |
| Barrel 01 | Barrel | Jorge Camacho | https://polyhaven.com/a/Barrel_01 | CC0 |
| Old Tyre | Tyre | MP | https://polyhaven.com/a/old_tyre | CC0 |
| Cement Bag | CementBag | PierreB3D | https://polyhaven.com/a/cement_bag | CC0 |
| Wheelchair 01 | Wheelchair | Garreth Dean | https://polyhaven.com/a/wheelchair_01 | CC0 |
| Wet Floor Sign 01 | WetFloorSign | Fran Calvente | https://polyhaven.com/a/WetFloorSign_01 | CC0 |
| Metal Jerrycan | Jerrycan | Sean Buckley | https://polyhaven.com/a/metal_jerrycan | CC0 |
| Garden Gnome | GardenGnome | Bhargav Kubal | https://polyhaven.com/a/garden_gnome | CC0 |
| Medical Box | MedicalBox | Ulan Cabanilla | https://polyhaven.com/a/medical_box | CC0 |
| Metal Trash Can | Dustbin | GurJas Studios | https://polyhaven.com/a/metal_trash_can | CC0 |
| Street Lamp 01 | LampHeritage | Josh Dean | https://polyhaven.com/a/street_lamp_01 | CC0 |
| Large Iron Gate | IronGate | Josh Dean | https://polyhaven.com/a/large_iron_gate | CC0 |

## Textures (baked into the kit's own props, or used as ground materials)

| Asset | Used for | Author | Page | Licence |
|---|---|---|---|---|
| Metal Plate | bare steel under chipped paint; galvanised and aluminium | Rob Tuytel | https://polyhaven.com/a/metal_plate | CC0 |
| Rusty Metal 02 | rust in the paint's crevices and chips; skids | Rob Tuytel | https://polyhaven.com/a/rusty_metal_02 | CC0 |
| Rough Linen | the sheet over covered bodies; sandbag hessian (desaturated, tinted) | colormass, Rico Cilliers | https://polyhaven.com/a/rough_linen | CC0 |
| Weathered Brown Planks | timber: bench slats, fence boards, barricades, telegraph poles | Dimitrios Savva, Rico Cilliers | https://polyhaven.com/a/weathered_brown_planks | CC0 |
| Plywood | pallets, boards, scaffold boards | Rob Tuytel | https://polyhaven.com/a/plywood | CC0 |
| Concrete Floor 02 | concrete posts, kerbs of the kiosk, rubble, brick (tinted) | Rob Tuytel | https://polyhaven.com/a/concrete_floor_02 | CC0 |
| Brushed Concrete | smooth concrete (plinths, islands) | Dario Barresi, Dimitrios Savva | https://polyhaven.com/a/brushed_concrete | CC0 |
| Concrete Pavement | concrete flag pavements (shopping streets, main roads) | Charlotte Baglioni | https://polyhaven.com/a/concrete_pavement | CC0 |
| Asphalt 03 | bitmac footways (terraced streets) | Dario Barresi, Charlotte Baglioni | https://polyhaven.com/a/asphalt_03 | CC0 |
| Brick Pavement 02 | block-paved footways (a few streets) | Charlotte Baglioni | https://polyhaven.com/a/brick_pavement_02 | CC0 |
| Granite Tile | granite kerbs | Charlotte Baglioni | https://polyhaven.com/a/granite_tile | CC0 |

## Made in code (no download)

- The street kit's own models: pillar box (no cypher, no lettering), wheelie bins, litter bin, cast-iron and steel
  bollards, LED lamp column, bus shelter (no operator branding), generic phone kiosk (no BT design), skip, pallet,
  traffic cone, road gully, covered body (cloth simulation), council bench, telegraph pole, traffic signal, petrol
  pump (invented colours), scaffold bay, railings, close-board fence, crowd barrier, pedestrian barrier, site fence,
  sandbags, plank barricade, rubble pile, four-wheel bin, food caddy, temporary road-closed board, UK road signs and
  bilingual street-name plates (Welsh first).
- The dressing atlases (`Tools/Blender/decal_atlas.py`): leaves, paper, card, newspapers, notices, posters,
  handwritten signs, blood, oil, scorch, mud, cracks, tarmac patches, puddles, leaf mulch, glass, small litter, police
  tape and the road-sign faces. Every title, name, phone number (Ofcom's drama range 07700 900xxx) and agency is
  invented. Printed text uses Barlow Condensed and handwriting uses Sedgwick Ave, both SIL Open Font License 1.1
  and already in the project (`Assets/_Project/Resources/Fonts`, `SourceAssets/Fonts`).
- Welsh on signs and notices (Perygl, Ar gau, Ffordd ar gau, Araf, Dargyfeiriad, Stryd Fawr, Heol y Capel, Heol y
  Parc, Arhosfa bws) uses standard sign wording; it still needs a fluent speaker's check before release.
