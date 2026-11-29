# Dead Valley (working title): Morriston

Unturned-style co-op zombie survival set in **Morriston, Swansea**. Unity 6.5 (6000.5.7f1), URP, single-player for now.
The goal is to find out whether the **weapon mastery** idea is fun before building the real (networked) game.
The working title is set in one place: `GameInfo.Title` in `Scripts/Core/GameSettings.cs`.

## Open it
1. Unity Hub (the 4.0.2 one) → **Add** → `C:\Users\basla\ZombieSurvival`
2. Open `Assets/_Project/Scenes/Prototype.unity` and press Play. The title screen comes up first. You start in the safehouse.

Or run the built game: `Builds/Windows/ZombieSurvival.exe` (add `-skipmenu` to jump straight in).

## Controls
| Key | Action |
|---|---|
| WASD / Shift / Space | move / sprint / jump |
| Ctrl or C | crouch (quieter, zombies see you at 60% range) |
| LMB / RMB | shoot or swing / aim down sights |
| R | reload, or clear a jam |
| 1-5, mouse wheel, Q | hotbar, cycle weapons, holster |
| E / hold E | pick up / open / use; hold to search cabinets, car boots, bins, bodies |
| F | flashlight (needs a Flashlight in your hand, or a Weapon Light on your gun) |
| E at a car | repair / refuel / drive. In the car: W/S, A/D, Space brake, H horn, E get out |
| Tab or I | inventory with Item / Crafting / Mastery tabs (drag to move, right-click to use) |
| Esc / F1 | pause and settings / controls |

**Debug keys:**

| Key | Effect |
|---|---|
| F2 | +1 mastery level |
| F3 | spawn zombies (every type) |
| F4 | test kit |
| F5 | god mode |
| F6 | refill stats |
| F7 | FPS |
| F8 | +2 hours |
| F9 | reset mastery |
| F10 | force a horde |
| F11 | noclip (fly through walls; zombies ignore you) |

## What's in it
**The start**
- A barricaded **safehouse** on Woodfield Street with a supply crate (flashlight, bandages, water, food). You wake up there again after dying.

**The town**
- **Morriston, about 1 km × 1 km**, built from real OpenStreetMap streets and buildings, with real elevation (hills scaled to 40%).
- Real places: Woodfield Street shops, the Tabernacle, St John's on Morriston Cross (police roadblock), the fire station, and an army checkpoint in the Clase Road car park.
- Welsh terraced streets in the centre (about 25% of houses can be entered, in four interior styles), bungalows on the hill.
- Shops have a staff back room; the big stores have a staff room, stock room and an office with a safe.
- New places: a **petrol station**, a **trading estate** with warehouses, a **scrapyard**, **allotments**, and a playground in the park.
- Spray-painted graffiti, wheelie bins, litter bins and skips (many searchable).

**Look**
- Buildings, roads and props have real surface textures: brick, pebbledash render, Welsh stone, slate, asphalt, paving slabs, wood, rusty metal and fabric.
- The textures are CC0 photos turned into detail layers by the toon shader, so it stays one draw call per building.
- Swaying grass grows out of lawns, verges and the park, with a dry and green overgrown mix. It never grows on paving or inside houses.

**Day and night**
- A 48-minute day, starting at 08:30; nights pass a little faster than days.
- Night is dark and blue. Zombies can't see you as well in the dark, but they notice your flashlight.
- Night brings more zombies and **hordes** that form out of sight and come for you.
- Each new day is a bit harder.

**Pace**
- Deliberately slow: you walk at 3.3 m/s and sprint at 5.3 on a short stamina bar. Ordinary zombies shamble slower than you walk.
- They are dangerous anyway: they lunge at close range, hit hard, and every hit slows you so the others catch up.

**Zombies**
- Ten types: walkers, rare **runners**, infected **dogs** (fast and weak), **crawlers**, **blind** ones that only hear you, **brutes**, a very rare **giant**, and uniformed police, soldiers and firefighters.
- The models are the Quaternius kit's human survivors (CC0), reshaped to normal proportions and repainted as corpses. `CharacterImporter.cs` builds them; **Zombie Survival → Zombies → Probe Zombie Models** renders the line-up.
- They trickle in over time rather than all spawning at once.
- On death they go **ragdoll**. Big hits tear off heads and limbs: high-calibre headshots, shotgun blasts and the machete.

**Crafting**
- Progression: **hands → Workbench → Gunsmith Workshop**.
- Hands make bandages, grip wraps, a **Weapon Light** (flashlight + duct tape) and a **Workbench Kit**.
- The workbench makes medkits, nails for your bat, machetes, weapon parts and the **Workshop Kit**.
- The workshop reloads ammo and builds gun mods.
- Kits are placed in the world wherever you like. No crafting stations are pre-placed: you build your own.

**Weapons**
- Modelled weapons (CC0: CreativeTrio, Pichuliru, Rafael) on the same toon shading as the world.
- Magazines drop out on reload, slides and the AK bolt cycle on each shot, and the shotgun pump racks.
- The **.357 Revolver** (6 rounds, hits nearly as hard as the Deagle, never jams, slow reload) swings its cylinder out to reload and turns it one chamber per shot. Its .357 ammo turns up in houses, police stations and farms, or is reloaded at the Gunsmith Workshop.
- The nails mod shows the bat's real modelled nails.
- Tweak a weapon's placement (grip, muzzle, sights, left hand, moving parts) in the table at the top of `Editor/WeaponImporter.cs`; **Zombie Survival → Weapons → Probe Weapon Models** renders every weapon side-on and in first person to `Logs/Shots/weapons`.

- Strong rounds (.357, .50 AE, 7.62) pass through a zombie into the one behind it.

**Cars**
- Textured 1980s cars (GGBot, CC0) in four states: running, repairable, wrecked and burnt out.
- Repair with **Engine Parts**, fuel with a **Jerry Can**, then drive. The engine is loud: zombies hear it from up to 75 m.
- Running zombies down works, but every hit and crash wears the car out.

**Weapon mastery** (per weapon, 1-10)
- Each level brings less recoil, tighter spread, and faster reloads and aiming.
- Lv 4 unlocks repair, Lv 7 mods, Lv 10 master perks.

**Looting**
- Search cabinets, fridges, car boots and bins; a storage tab opens next to your inventory.
- Searches sometimes turn up weapon parts.
- Dead zombies can be searched for cloth.

**Sound**
- Footsteps per surface, and impacts per material.
- Doors, fridges, car boots and bins each have their own sound.
- Gore and bone breaks.
- A quiet soundscape: wind, crickets at night, the odd distant noise, and a heartbeat at low health. No drone, no in-game music. Everything pauses with the game.

**UI**
- A title screen and a settings menu covering volume, ambience, sensitivity, FOV, grass, view distance, shadows, v-sync, frame limit and fullscreen.
- A clean HUD. The bottom-right ammo readout follows modern shooter practice, and the full mastery breakdown moved into the inventory.

## Editing the map with the mouse
The map is a normal scene. Nothing gets regenerated unless you ask for it.
- **Terrain** (`World/Terrain`) is a Unity Terrain. Use **Sculpt** and **Paint Texture**, and **Paint Details** for the grass.
- **Buildings, cars, props and trees** are **prefab instances**: move, rotate, duplicate (Ctrl+D) or delete them.
- **To add more**, drag prefabs from `Assets/_Project/Prefabs/`. The folders are `Buildings/...` (Terraces, Shops, Bungalows, Industrial, Landmarks), `Props` (including `Props/Cars`, `Workbench` and `GunsmithWorkshop`), `Nature`, `Zombies`, `Weapons` and `Items`.
- **Building shells are merged into one or two meshes**, with colours and surfaces baked in. You can move or delete whole buildings, but not individual walls.
- **Furniture** sits under each building's `Furniture` child. Every piece can be moved, and every cabinet unit is its own container.
- **Zombies:**
  - Tweak stats on the `Zombie` component of a prefab in `Prefabs/Zombies`.
  - Add prefabs to `Data/ZombieLibrary.asset`.
  - Model zombies are built from `SourceAssets/Models/QuaterniusZombieKit` by `CharacterImporter.cs`.
- **Cars:** fuel, condition and repair cost are on each car's `Vehicle` component; handling is on the prefabs in `Prefabs/Props/Cars`.
- **Graffiti:** the phrases are a list at the top of `Editor/GraffitiKit.cs`.

**Zombie Survival → Rebuild Prototype Scene** regenerates everything and **overwrites your map edits and prefabs**.

## Where to tweak numbers
| What | Where |
|---|---|
| Weapon / item stats | `Data/Items/...` |
| **Crafting recipes** | `Data/Recipes/*.asset` (Create → Zombie Survival → Recipe for new ones, then add them to `Resources/RecipeBook`) |
| Loot chances | `Data/Loot/*.asset` |
| Mastery curve, XP, unlocks | `Data/MasteryConfig.asset` |
| Day length, night look | `DayNightCycle` on the GameManager object |
| Zombie numbers, night caps, hordes | `ZombieDirector` on the GameManager object |
| Zombie type stats | `Zombie.ApplyVariantDefaults` (or per prefab in `Prefabs/Zombies`) |
| Player speed, stamina | `PlayerController` and `PlayerStats` on the Player |
| Bullet penetration | `penetration` on each weapon in `Data/Items/Weapons` |
| Ambience and music volume | `Ambience` on the GameManager object |
| Sounds | `Resources/SoundBank.asset` |

## Performance
- Buildings and props are merged into vertex-coloured meshes, and furniture and small props cull when tiny.
- Zombies are single skinned meshes, and ragdolls freeze once they settle.
- Grass is GPU-instanced and has a quality setting.
- D3D11 is used.
- URP's **GPU Resident Drawer** draws the town with GPU instancing (set up in `ProjectSetup.Apply`). Any new custom shader must support DOTS instancing like `Shaders/Toon.shader` does (include `DOTS.hlsl` in every pass and declare a `UNITY_DOTS_INSTANCING_START` block), or it falls back to the slow path. Check the player log for "GPU Resident Drawer created".
- Loot items lying in the world stop drawing when they are a few pixels tall (`WorldItem.CullScreenHeight`).
- Check the frame time with **F7**, or run the built game with `-perfprobe` (writes `Shots/perf_breakdown.txt` next to the exe: CPU/GPU split, 1% lows, a view-distance × FOV matrix, and what each kind of object costs). **Zombie Survival → Performance** in the editor counts what the spawn view draws.
- The frame rate is capped at 60 by default for steady pacing (Settings → Frame limit).
- **Known: about 70-85 FPS uncapped on an RTX 2060 isn't good enough for a low-spec target yet.** Next steps (occlusion culling, cheaper outlines, fewer shadow casters) are in the project notes.

## Credits
- Map data © OpenStreetMap contributors (ODbL). Elevation: EU-DEM via OpenTopoData.
- Sounds: `SoundSources/CREDITS.md` and `SourceAssets/CREDITS.md`. Everything is CC0 except **"Fleshy Fight Sounds" by will_leamon (OGA-BY 3.0, credit required)**.
- Zombies: Quaternius (CC0). Weapons: CreativeTrio, Pichuliru, Rafael (CC0). Cars and car sounds: GGBot (CC0). Textures: Poly Haven (CC0).
- Fonts: Barlow Condensed (UI), Sedgwick Ave and Rubik Spray Paint (graffiti), all SIL OFL 1.1.
- Real shop and brand names on signs come from the map data, and the guns use real trademarked names (Glock, Desert Eagle, Uzi). **Rename both before any public release.**
- Check "Dead Valley" (or whatever final name you choose) for existing trademarks and Steam titles before you commit to it.

## Before going multiplayer
Single-player on purpose, so you can iterate on feel quickly. State changes go through single methods:
- `Inventory.TryAdd/Remove`
- `LootContainer.Add/TakeAt`
- `CraftingSystem.Begin`
- `Zombie.TakeDamage`
- `WeaponHandler.Fire`
- `ItemActions.*`

That's where Mirror's server authority will slot in.
