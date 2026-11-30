# Credits - bog stream (Crymlyn Bog section, remaster 2026-11-30)

Every asset below is **CC0 1.0** (public domain) from **Poly Haven** (licence: https://polyhaven.com/license). Attribution is not required; it is given anyway.

- Downloaded sources: `SourceAssets/Remaster/bog/<asset>/`
- Unity copies: `Assets/_Project/Art/Remaster/bog/Textures/<asset>/` (texture sets, 2K JPG: diffuse, OpenGL normal, ARM, displacement) and `Assets/_Project/Art/Remaster/bog/Models/<asset>/` (glTF 1K, imported by glTFast).
- `<asset>_mask.png` next to each texture set is made by `BogRegion.PackedMask` from the set's ARM and displacement maps (URP Lit metallic/smoothness/occlusion + terrain mask layout). It is a derived file of the same CC0 asset.
- Generated in code (no external source): the water scum/oil-sheen and ripple-normal textures, the chain-link alpha texture, the mist puff texture, the reed/sedge/rush/grass meshes, the bare alder/willow trees, every building, boat, pylon, tank and wagon.

## Textures

| Asset | Author(s) | Page | Licence | Files | Used for |
|---|---|---|---|---|---|
| Mud Forest | eye-candy.xyz | https://polyhaven.com/a/mud_forest | CC0 | mud_forest_{diff,nor_gl,arm,disp}_2k.jpg | Terrain layer Bog_Mud (wet black mud, shores, canal bed), drained lock floor |
| Withered Grass | Charlotte Baglioni | https://polyhaven.com/a/withered_grass | CC0 | withered_grass_{diff,nor_gl,arm,disp}_2k.jpg | Terrain layer Bog_Fen (the fen's dead winter grass) |
| Forest Leaves 02 | Rob Tuytel | https://polyhaven.com/a/forest_leaves_02 | CC0 | forest_leaves_02_*_2k.jpg | First carr-floor layer; replaced by Forest Ground 04 in the polish pass (kept, unused) |
| Gravel Road | Amal Kumar | https://polyhaven.com/a/gravel_road | CC0 | gravel_road_*_2k.jpg | Geo "Gravel" material (the first terrain gravel; replaced on the terrain by recoloured Rocky Gravel) |
| Sparse Grass | Amal Kumar | https://polyhaven.com/a/sparse_grass | CC0 | sparse_grass_*_2k.jpg | First dry-ground layer; replaced (red earth in game light), kept, unused |
| Brown Mud 02 | Rob Tuytel | https://polyhaven.com/a/brown_mud_02 | CC0 | brown_mud_02_*_2k.jpg | Terrain layer Bog_SoftMud (mud patches in the fen) |
| Worn Asphalt | Amal Kumar | https://polyhaven.com/a/worn_asphalt | CC0 | worn_asphalt_*_2k.jpg | Access road and car park |
| Weathered Brown Planks | Dimitrios Savva, Rico Cilliers | https://polyhaven.com/a/weathered_brown_planks | CC0 | weathered_brown_planks_*_2k.jpg | Boardwalk planks, posts, rails, lock gates, interiors |
| Weathered Plank Siding | Dimitrios Savva | https://polyhaven.com/a/weathered_plank_siding | CC0 | weathered_plank_siding_*_2k.jpg | Reserve centre and bird hide cladding |
| Rusty Metal 02 | Rob Tuytel | https://polyhaven.com/a/rusty_metal_02 | CC0 | rusty_metal_02_*_2k.jpg | Pipes, rails, ladders, girders, the sunk barge, pump castings |
| Rusty Painted Metal | Amal Kumar | https://polyhaven.com/a/rusty_painted_metal | CC0 | rusty_painted_metal_*_2k.jpg | Storage tanks, column, tank wagons, narrowboat paint, tractor |
| Rusty Corrugated Iron | Charlotte Baglioni | https://polyhaven.com/a/rusty_corrugated_iron | CC0 | rusty_corrugated_iron_*_2k.jpg | Roofs, the anglers' hut |
| Green Metal Rust | Rob Tuytel | https://polyhaven.com/a/green_metal_rust | CC0 | green_metal_rust_*_2k.jpg | Green narrowboats |
| Factory Brick | Rob Tuytel | https://polyhaven.com/a/factory_brick | CC0 | factory_brick_*_2k.jpg | Pumping station |
| Concrete Moss | Rob Tuytel | https://polyhaven.com/a/concrete_moss | CC0 | concrete_moss_*_2k.jpg | Canal coping, bund walls, outfalls, lock paving |
| Dirty Concrete | Rob Tuytel | https://polyhaven.com/a/dirty_concrete | CC0 | dirty_concrete_*_2k.jpg | Plinths, footings, sleepers, refinery road and hut |
| Mossy Stone Wall | Amal Kumar | https://polyhaven.com/a/mossy_stone_wall | CC0 | mossy_stone_wall_*_2k.jpg | Canal walls, lock chamber, railway abutments |
| Bark Willow | Dario Barresi, Dimitrios Savva | https://polyhaven.com/a/bark_willow | CC0 | bark_willow_*_2k.jpg | Bare alder and willow carr, drowned snags |
| Rocky Gravel | Dario Barresi, Dimitrios Savva | https://polyhaven.com/a/rocky_gravel | CC0 | rocky_gravel_*_2k.jpg (+ generated `_diff_grey.png`) | Railway ballast, towpath and path gravel (recoloured grey) |
| Metal Plate | Rob Tuytel | https://polyhaven.com/a/metal_plate | CC0 | metal_plate_*_2k.jpg | Pylons (galvanised, on the skyline shader), steelwork, landing mat, painted metal variants |
| Hessian 230 | colormass, Rico Cilliers | https://polyhaven.com/a/hessian_230 | CC0 | hessian_230_*_2k.jpg | Army tents and sandbags, the fisherman's brolly (tinted olive) |
| Forest Ground 04 | Rob Tuytel, Rico Cilliers | https://polyhaven.com/a/forest_ground_04 | CC0 | forest_ground_04_*_2k.jpg (+ generated `_diff_carr.png`) | Terrain layer Bog_Litter (carr islands' peaty floor), replacing Forest Leaves 02 |

Recoloured copies made by `BogRegion.Recoloured` (derived from the same CC0 sets): `rocky_gravel_diff_grey.png` (grey limestone for paths and ballast; the original is orange quarry stone) and `forest_ground_04_diff_carr.png` (darker, less saturated carr floor).

## Models (glTF, 1K textures)

| Asset | Author(s) | Page | Licence | Files | Used for |
|---|---|---|---|---|---|
| Tree Stump 01 | Rob Tuytel | https://polyhaven.com/a/tree_stump_01 | CC0 | tree_stump_01.gltf/.bin, textures/*_1k.jpg | Stumps on the carr islands |
| Tree Stump 02 | Rob Tuytel | https://polyhaven.com/a/tree_stump_02 | CC0 | tree_stump_02.gltf/.bin, textures | Stumps on the carr islands |
| Dead Tree Trunk | Rob Tuytel | https://polyhaven.com/a/dead_tree_trunk | CC0 | dead_tree_trunk.gltf/.bin, textures | Fallen trunks |
| Dry Branches Medium 01 | Rico Cilliers | https://polyhaven.com/a/dry_branches_medium_01 | CC0 | gltf/bin/textures | Dead brash on the islands |
| Shrub 03 | Rico Cilliers | https://polyhaven.com/a/shrub_03 | CC0 | gltf/bin/textures | Scrub on the islands |
| Fern 02 | Rob Tuytel, Rico Cilliers | https://polyhaven.com/a/fern_02 | CC0 | gltf/bin/textures | Ferns under the carr |
| Barrel 03 | Serhii Khromov | https://polyhaven.com/a/barrel_03 | CC0 | gltf/bin/textures | Drums at the refinery and pump house, junk in the water |
| Metal Jerrycan Green | Ulan Cabanilla | https://polyhaven.com/a/metal_jerrycan_green | CC0 | gltf/bin/textures | Safehouse, refinery, evacuation stores |
| Old Tyre | MP | https://polyhaven.com/a/old_tyre | CC0 | gltf/bin/textures | Tyres dumped in the water |
| Wooden Crate 01 | James Ray Cock | https://polyhaven.com/a/wooden_crate_01 | CC0 | gltf/bin/textures | Searchable supply/tool crates |
| Old Military Crate | Jack Mava | https://polyhaven.com/a/old_military_crate | CC0 | gltf/bin/textures | Safehouse and evacuation ammo crates (searchable) |
| Lifebuoy | Hank Kaamura | https://polyhaven.com/a/lifebuoy | CC0 | gltf/bin/textures | Canal towpath |
| Metal Trash Can | GurJas Studios | https://polyhaven.com/a/metal_trash_can | CC0 | gltf/bin/textures | Anglers' tackle bin (searchable) |
| Portable Generator | James Ray Cock | https://polyhaven.com/a/portable_generator | CC0 | gltf/bin/textures | Pump-house yard, evacuation floodlight |
| Propane Tank | Slinc | https://polyhaven.com/a/propane_tank | CC0 | gltf/bin/textures | Pump-house yard |
| Rusted Wheel Rim 01 | John Hutcheson | https://polyhaven.com/a/rusted_wheel_rim_01 | CC0 | gltf/bin/textures | (downloaded, spare) |
| Utility Box 01 | James Ray Cock | https://polyhaven.com/a/utility_box_01 | CC0 | gltf/bin/textures | Pump-house transformer box |
| Security Light | Maximilian Schuster | https://polyhaven.com/a/security_light | CC0 | gltf/bin/textures | Pump-house door lamp |
| Concrete Road Barrier 02 | Amal Kumar | https://polyhaven.com/a/concrete_road_barrier_02 | CC0 | gltf/bin/textures | Roadblock on the access road |
| Wooden Lantern 01 | James Ray Cock | https://polyhaven.com/a/wooden_lantern_01 | CC0 | gltf/bin/textures | Safehouse lantern, the north hide's lamp |

## Web sources (research, no content copied)

- Wikipedia, Crymlyn Bog: https://en.wikipedia.org/wiki/Crymlyn_Bog (largest lowland fen in Wales; Tennant Canal on its southern edge; former BP Llandarcy refinery beside it)
- Natural Resources Wales, Crymlyn Bog NNR: https://naturalresources.wales/days-out/places-to-visit/south-west-wales/crymlyn-bog-nnr/ (reed and sedge beds, boardwalks, fen raft spider)
- Natural Resources Wales, Pant-y-Sais NNR: https://naturalresources.wales/pant-y-sais (boardwalk beside the Tennant Canal towpath)
- First Nature, Crymlyn Bog and Pant y Sais NNR: https://www.first-nature.com/waleswildlife/sw-nnr-crymlyn.php (canal built 1819, last traffic 1934)
