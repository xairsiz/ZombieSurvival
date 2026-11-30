# Credits - zombies stream (remaster, 2026-11-30)

No assets were downloaded for the zombies stream. Everything new is made from what the project already had:

| What | Made from | Where |
|---|---|---|
| Three looks per zombie body (fresh, gored, rotten) | The seven Mixamo zombie characters' own colour maps (SourceAssets/Zombies, private use, see SourceAssets/Mixamo/README.md), repainted in the editor by `Assets/_Project/Editor/ZombieSkins.cs` | `Assets/_Project/Generated/ZombieSkins/` (rebuilt by the build, not committed) |
| Knockdown, get-up and feeding clips | Mixamo clips already in the project: "Zombie Death", "Zombie Stand Up (2)" (and the other stand-ups, measured), "Zombie Biting (2)" | `SourceAssets/Mixamo/Animations/` |
| Gore textures (pool, drop, mist) and materials | Generated in code (`ZombieGore.SplatTexture`, `DropTexture`, `SoftTexture`) | `Assets/_Project/Generated/ZombieGore/` |
| Sounds for special cues, knockdowns, feeding and wall banging | The existing SoundBank groups (zombie_screech, zombie_idle, body_fall, melee_wood, door, gore_dismember, bone_break, horde) at new pitches | `Assets/_Project/Resources/SoundBank.asset` (unchanged) |

Downloads: 0 files, 0 MB.
