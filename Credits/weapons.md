# Credits: weapons stream (rework 2, 2026-11-30)

No new downloads in this stream. Two models already in the project (`SourceAssets/Sketchfab/CREDITS.md`) were changed further, as their **CC BY 4.0** licence (https://creativecommons.org/licenses/by/4.0/) asks to state:

| In-game use | Original title | Author | Page | Source files | Changes made in rework 2 |
|---|---|---|---|---|---|
| .357 revolver (first person) | GameReady: Colt Python Revolver | HYQQM (@HYQQM) | https://sketchfab.com/3d-models/3def6e3980e64dfa832f298004ce1b94 | `SourceAssets/Sketchfab/HYQQM_ColtPython.glb` -> `SourceAssets/Sketchfab/vm_revolver/source/ArmRevolver*.fbx` | Six cartridges and a chamfer round each chamber mouth added to the cylinder (`Tools/Blender/vm_rounds.py`, our own geometry and colour atlas `vm_revolver/textures/Cartridge_Base.png`, `vm_revolver/packed/Cartridge_MetalSmooth.png`); fitted into the Cransh pistol rig as before |
| .50 hand cannon (first person) | Desert Eagle | ELIZION (@ELIZION) | https://sketchfab.com/3d-models/cabde59f5cf24effaf80536e35d04e95 | `SourceAssets/Sketchfab/vm_deagle/textures/MainBody_Image_3-5.png`, `Slide_Image_0-2.png`, `packed/MainBody_MetalSmooth.png`, `packed/Slide_MetalSmooth.png` | The maker's roll marks on the slide, the eagle medallions on the grips and the frame's serial number painted out from clean texture of the same parts (`Tools/Blender/vm_debrand.py`, configs in `Tools/Blender/vm_debrand/`) |

Made by us (nothing to credit): the muzzle flash and smoke atlases (`Assets/_Project/Art/Rework2/weapons/MuzzleFlash/`, drawn from noise by `Assets/_Project/Editor/WeaponFxAssets.cs`).
