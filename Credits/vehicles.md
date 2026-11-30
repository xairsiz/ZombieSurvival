# Credits: vehicles stream (remaster, 2026-11-30)

All models below are licensed **CC BY 4.0** (https://creativecommons.org/licenses/by/4.0/): commercial use allowed, credit required, changes must be stated. Title, author and licence were read from each GLB's own header (`asset.extras`, written by Sketchfab), not typed by hand. Downloaded through the owner's signed-in Sketchfab session in the app's built-in browser.

Changes made to every model (stated as the licence asks): converted with `Tools/Blender/car_prep.py` (config per model in `Tools/Blender/cars/<Name>.json`): rescaled to the real vehicle's size, turned nose-forward, mirrored to right-hand drive where noted, brand badges, maker emblems and registration plates removed (deleted parts, cut pieces or painted-over texture spots), materials merged, three detail levels made by decimation, wheels separated, a game steering wheel added where noted; given made-up in-game names.

| In-game use (output name) | Original title | Author | Page | Source file (SourceAssets/Remaster/vehicles/) | Changes beyond the common ones |
|---|---|---|---|---|---|
| UK police car, parked (FocusPolice) | Ford Focus British Police Car, UK | David_Holiday | https://sketchfab.com/3d-models/ford-focus-british-police-car-uk-9936a4c775f442549005a6cf83d1de21 | FocusPolice/ford_focus_british_police_car_uk.glb | Ford ovals (front, rear) and the "ST" badge deleted; 184 duplicate parts dropped |
| 4x4, drivable (Defender90) | Land Rover Defender 90 Lowpoly | kekis69 (page user kekomag) | https://sketchfab.com/3d-models/land-rover-defender-90-lowpoly-88e5f30687ec4d508cebafa876e014d6 | Defender90/land_rover_defender_90_lowpoly.glb | grille and tail lettering and badge ovals deleted; steering wheel separated from the dashboard mesh |
| Van / minibus, drivable (Transit) | 2016 Ford Transit with Interior | asian3dmodel (nguyenhoanglam20100609) | https://sketchfab.com/3d-models/2016-ford-transit-with-interior-52f919aedaa1497a9c0395ec0ac63af1 | Transit/2016_ford_transit_with_interior.glb | operator livery texture removed (plain paint); mirrored to right-hand drive; a game-made steering wheel rim added round the model's hub |
| Ambulance, parked prop (Ambulance) | Ambulance | silaspaige1998 | https://sketchfab.com/3d-models/ambulance-41574a23a9ae4c9d990ffe672af6281e | Ambulance/ambulance.glb | grille emblem pieces cut and its texture spots painted over (colour, normal and metal maps); stood upright (the export lies on its nose) |
| Hatchback, drivable (FiestaMk5) | Ford Fiesta Mk5 | 🇷🇴シRuletăシ🇷🇴 (romanian_guy_0069) | https://sketchfab.com/3d-models/ford-fiesta-mk5-f3a9d5d1fc9142d297f8d3c4d9b91431 | FiestaMk5/ford_fiesta_mk5.glb | number plates, Ford ovals and tailgate lettering cut; collision box deleted; mirrored to right-hand drive |
| Estate, parked (Wagon) | Generic USA/EU Station wagon | Anserkon | https://sketchfab.com/3d-models/generic-usaeu-station-wagon-c14f271c9d414b8e8d25e7cec3bb44f5 | Wagon/generic_usaeu_station_wagon.glb | wheels split out of one merged mesh |
| Single-decker bus, prop (BusSingle) | Single Decker Bus (Free Download) | rhcreations | https://sketchfab.com/3d-models/single-decker-bus-free-download-df477a79824345bf9ac352502ae0f5aa | BusSingle/single_decker_bus_free_download.glb | front badge deleted |
| Army truck, prop (ArmyTruck) | Military Truck 1/2 Ton | Arion Digital (andrewswihart) | https://sketchfab.com/3d-models/military-truck-12-ton-5d19c751b12849eeb390d637b2b686a1 | MilitaryTruck/military_truck_12_ton.glb | none |
| Fire engine, prop (FireEngine) | Fire Truck | amongus (holedonutdriveout) | https://sketchfab.com/3d-models/fire-truck-4a0d8c5bfca643d2aaa9b113ff752c26 | FireTruck/fire_truck.glb | none |

Prepared outputs: `SourceAssets/Cars/Car_<Name>.fbx`, `SourceAssets/Cars/Car_<Name>.materials.json`, textures in `SourceAssets/Cars/Real/<Name>/`.

## Web sources
- Sketchfab Data API v3 search (public, no sign-in): `https://api.sketchfab.com/v3/search?type=models&downloadable=true&q=<term>` and `https://api.sketchfab.com/v3/models/<uid>`. Used to find downloadable CC BY / CC0 candidates, compare triangle counts, archive sizes and licences, and fetch thumbnails for a contact sheet before choosing.
- The four earlier real cars (W124, E39, W212, W123) are credited in `SourceAssets/Sketchfab/CREDITS.md`; this stream only re-ran them through `car_prep.py` to add lamp data.
