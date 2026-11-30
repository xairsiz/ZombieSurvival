# Sketchfab models in Dead Valley

All CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/): commercial use allowed, credit required, changes must
be stated. Downloaded 2026-11-29 with the owner's Sketchfab account. Every model below is modified for the game
(scale, pivots, materials, detail levels, animation clips cut and renamed). In-game names are generic (no trademarks).

| File | Title | Author | Link |
|---|---|---|---|
| ccransh_AK74m_fbx | FPS AK-74m animations (AK-74m by creationwasteland, arms by DJMaesen) | Cransh (@ccransh) | https://sketchfab.com/3d-models/94be8385c402474cacd39bc096c6ca14 |
| ccransh_Pistol_fbx | FPS pistol animations | Cransh (@ccransh) | https://sketchfab.com/3d-models/0d7a343dcb6f401197a73c91aee93f6d |
| ccransh_SMG_fbx | SMG FPS Animations | Cransh (@ccransh) | https://sketchfab.com/3d-models/ca37ea9148dc4fcc9cc632175d311b23 |
| ccransh_Remington_fbx | FPS Arms remington (shotgun) | Cransh (@ccransh) | https://sketchfab.com/3d-models/e68ef617fe8a48cca8610d016ffd5881 |
| HYQQM_ColtPython.glb | GameReady: Colt Python Revolver | HYQQM (@HYQQM) | https://sketchfab.com/3d-models/3def6e3980e64dfa832f298004ce1b94 |
| ELIZION_DesertEagle.glb | Desert Eagle | ELIZION (@ELIZION) | https://sketchfab.com/3d-models/cabde59f5cf24effaf80536e35d04e95 |

The first-person arms in the ccransh packages are "FP-ARMS" by DJMaesen (@bumstrum), CC BY 4.0.

## Melee weapons (WPN003)
Kept as the models' own textured materials (`WeaponImporter`, `pbr` spec), oriented and scaled from the mesh.

| File | Title | Author | Licence | Link |
|---|---|---|---|---|
| holgcool_PipeWrench.glb | Pipe Wrench | holgcool (@holgcool) | CC BY 4.0 | https://sketchfab.com/3d-models/pipe-wrench-4ed30f2b71a34027a39ed02872d0caff |

## Cars (`Cars/`, VEH004)
Prepared by `Tools/Blender/car_prep.py` (one config per car in `Tools/Blender/cars/`): brand badges, wheel-cap logos
and tyre-wall lettering removed, wheels split off, scaled to the real car's length, cut to three detail levels;
in-game names are made up. The title, author and licence below are read from each GLB's own header.

| File | Title | Author | Link |
|---|---|---|---|
| SanDro_W124.glb | Mercedes-Benz E-class W124 (unfinished) | OverLord (@San.Dro) | https://sketchfab.com/3d-models/mercedes-benz-e-class-w124-unfinished-4b468dbe4b6d4ca994bc7066b90781e2 |
| BlackSnow_E39.glb | BMW E39 Free | Black Snow (@BlackSnow02) | https://sketchfab.com/3d-models/bmw-e39-free-531a5a93da5d493d9918eb36f011c20d |
| Savelliy_W212.glb | Mercedes-Benz E-Class (W212) | Savelliy 07 (@savelliy07) | https://sketchfab.com/3d-models/mercedes-benz-e-class-w212-9b70707fd2304f578175158564719c5d |
| Robinmikart_W123Taxi.glb | Abandoned Mercedes Benz Moroccan Taxi | Libau Media (@robinmikart) | https://sketchfab.com/3d-models/abandoned-mercedes-benz-moroccan-taxi-badd01911fb84d1fb8ec146a9c5752d3 |

Note: Sketchfab's converted glTF/GLB of the ccransh packages has broken skin binding (arms 100 m long); use the
original FBX in each folder's `source/`.
