# Asset credits (second wave, added 2026-11-28)

Raw sources used by the editor importers. The first wave of sounds is credited in `SoundSources/CREDITS.md`.
Everything here is CC0 (public domain, no attribution required). Crediting the authors is still good manners.

## Textures (`SourceAssets/Textures`)
These are processed into the detail-texture array and the terrain layers by `DetailTextures.cs`.

| Files | Source | License |
|---|---|---|
| red_brick_03, gravel_embedded_concrete, roof_slates_03, asphalt_02, concrete_pavement_02, wood_floor_worn, weathered_planks, rusty_metal_02, poly_wool_herringbone, decrepit_wallpaper, castle_wall_slates, rubble, brown_mud_leaves_01, leafy_grass | Poly Haven (polyhaven.com), 1K diffuse maps | CC0 |

## Models (`SourceAssets/Models`)
| Pack | Author | Source | License |
|---|---|---|---|
| Zombie Apocalypse Kit (the four survivors and the dog, turned into zombies by `CharacterImporter.cs`) | Quaternius | quaternius.com / poly.pizza | CC0 (poly.pizza labels a few models CC-BY 3.0, so credit Quaternius to be safe) |
| Weapons Pack 002 "In Case of Zombies" (Glock, revolver, SMG, shotgun, bat, wrench, crowbar, machete) | CreativeTrio | poly.pizza | CC0 |
| Rifle Assault (AK style), used for the AK-47 | Pichuliru | poly.pizza | CC0 |
| Desert Eagle | Rafael | poly.pizza | CC0 |
| PSX Style Cars (9 cars and their sound effects) | GGBot | opengameart.org/content/psx-style-cars | CC0 |

The weapon models are converted by `Assets/_Project/Editor/WeaponImporter.cs` (orientation, scale, moving parts, anchors, palette colours baked to vertex colours).

## Sounds (`SourceAssets/Sounds`)
| Folder | Pack | Author | License |
|---|---|---|---|
| kenney | Impact Sounds, UI Audio | Kenney (kenney.nl) | CC0 |
| rubberduck_* | 100 CC0 metal and wood SFX, 100 CC0 SFX #1 and #2, 75 breaking/falling/hit, 30 loops | rubberduck (OpenGameArt) | CC0 |
| zanelittle_bones | Deep Bone Crack | Zane Little Music (OpenGameArt) | CC0 |
| bart_heartbeat | Heartbeat sounds | bart (OpenGameArt) | CC0 |
| wolfgang_crickets | Crickets loop | Wolfgang_ (OpenGameArt) | CC0 |
| ogrebane_dark | Dark Ambiences | Ogrebane (OpenGameArt) | CC0 |
| emopreben_moans | Zombie Moans 01 | EmoPreben (OpenGameArt) | CC0 |
| starninjas_growls | 16 Monster Growls | StarNinjas (OpenGameArt) | CC0 |
| nocturnal_screech | Evil Screech 1 | Nocturnal_Vanguard (OpenGameArt) | CC0 |
| centurion_menu | Bio-Hazard Menu/Stage | Centurion_of_war (OpenGameArt) | CC0 |
| junkala_music | Post Apocalyptic Wastelands | Juhani Junkala / SubspaceAudio (OpenGameArt) | CC0 |
| qubodup_* | wet squish, splatter, wet towel body hits, bottle and drink | qubodup (OpenGameArt) | CC0. **Not used yet**: these are FLAC and Unity can't import FLAC; convert them to WAV/OGG to use them. |

## Fonts
| Font | Author | License |
|---|---|---|
| Barlow Condensed | The Barlow Project Authors (Google Fonts) | SIL Open Font License 1.1 |
| Sedgwick Ave (graffiti tags; `SourceAssets/Fonts`) | The Sedgwick Ave Project Authors (Google Fonts) | SIL Open Font License 1.1 |
| Rubik Spray Paint (stencil graffiti; `SourceAssets/Fonts`) | The Rubik Filtered Project Authors (Google Fonts) | SIL Open Font License 1.1 |
