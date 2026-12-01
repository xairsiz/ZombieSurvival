using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 2 survival data (survival stream): the new treatment items, coffee, the sleeping bag, blueprints, the
    /// Heulwen collectibles, workbench upgrades and melee mods, real weights for every item, and the values that
    /// changed on existing items. Kept apart from the remaster's item lines so the UI stream's text edits there merge
    /// cleanly. Every rule change is listed in the vault note "Rework 2 - Survival rules (2026-11-30)".
    /// </summary>
    public static partial class ItemCatalogBuilder
    {
        public delegate ConsumableDefinition FoodMaker(string id, string name, ItemCategory cat, ItemShape shape, Color a, Color b, float hunger, float thirst, float health, float stamina, bool bleed, UseSound snd, int stack, string desc);
        public delegate ModDefinition ModMaker(string id, string name, ModSlot slot, ItemShape shape, Color col, string desc, WeaponDefinition[] fits, System.Action<ModDefinition> set);

        /// <summary>Real weights, kg per item (rework 2 encumbrance; the master plan SUR6 list where it names the item).
        /// Ammunition is per round.</summary>
        static readonly Dictionary<string, float> Weights = new Dictionary<string, float>
        {
            // ammunition, per round
            { "ammo_9mm", 0.012f }, { "ammo_50ae", 0.03f }, { "ammo_762", 0.016f }, { "ammo_12g", 0.04f }, { "ammo_357", 0.016f },
            // weapons
            { "fists", 0.001f }, { "baseball_bat", 1.0f }, { "wrench", 1.5f }, { "crowbar", 2.6f }, { "machete", 0.6f }, { "flashlight", 1.0f },
            { "glock", 0.9f }, { "revolver", 1.2f }, { "deagle", 2.0f }, { "uzi", 2.0f }, { "ak47", 3.6f }, { "pump_shotgun", 3.6f },
            // food and drink
            { "canned_beans", 0.4f }, { "canned_soup", 0.4f }, { "chips", 0.15f }, { "chocolate", 0.1f }, { "apple", 0.15f }, { "mre", 0.6f },
            { "water_bottle", 1.05f }, { "soda", 0.35f }, { "energy_drink", 0.3f }, { "coffee", 0.6f }, { "stick_of_rock", 0.1f }, { "cold_chips", 0.3f },
            // medical
            { "bandage", 0.03f }, { "medkit", 0.8f }, { "painkillers", 0.05f }, { "antiseptic", 0.3f }, { "splint", 0.8f }, { "antibiotics", 0.08f }, { "antiviral", 0.1f },
            // materials
            { "weapon_parts", 0.4f }, { "duct_tape", 0.3f }, { "scrap_metal", 0.8f }, { "cloth", 0.15f }, { "wood_planks", 2.0f }, { "nails", 0.005f },
            { "fuel_can", 5.5f }, { "engine_parts", 2.0f }, { "gunpowder", 0.2f }, { "kit_workbench", 15f }, { "kit_workshop", 20f },
            // mods
            { "mod_reddot", 0.15f }, { "mod_compensator", 0.12f }, { "mod_suppressor", 0.35f }, { "mod_extmag", 0.25f }, { "mod_light", 0.2f },
            { "mod_nails", 0.5f }, { "mod_grip", 0.1f }, { "mod_serrated", 0.3f }, { "mod_weighted", 0.6f },
            // bags and tools
            { "backpack_daypack", 0.6f }, { "backpack_hiking", 1.2f }, { "rucksack_military", 2.0f }, { "sleeping_bag", 1.8f },
        };

        /// <summary>
        /// The torch (rework 3, PLR004; ninth playtest: "make the flashlight an item you switch on rather than a melee
        /// attack"): a tool you carry; F switches it on whatever is in your hands (Flashlight.cs). It was a melee weapon
        /// at Items/Weapons/flashlight.asset; it keeps that file, its id and its GUID, so every reference made before
        /// (the loot tables, the safehouse crate, the Weapon Light recipe, the database, a scene's containers) now loads
        /// the tool. Where the file is still the old weapon, its script reference is switched in place.
        /// </summary>
        static ToolDefinition TorchTool(Catalog c, bool fresh)
        {
            const string folder = Root + "/Items/Weapons";
            ConvertScript<ToolDefinition>($"{folder}/flashlight.asset");
            var t = Asset<ToolDefinition>(folder, "flashlight", true);
            if (fresh || string.IsNullOrEmpty(t.id) || t.kind != ToolKind.Flashlight || t.category != ItemCategory.Tool)
            {
                t.id = "flashlight"; t.displayName = "Torch"; t.category = ItemCategory.Tool; t.kind = ToolKind.Flashlight; t.maxStack = 1;
                t.shape = ItemShape.ModLight; t.primaryColor = new Color(0.16f, 0.16f, 0.18f); t.secondaryColor = Color.white;
                t.description = "A heavy rubber torch with a belt clip. Carry it and F switches it on, whatever is in your hands. Lights your way, and shows the dead where you are.";
            }
            c.items["flashlight"] = t;
            return t;
        }

        /// <summary>Switches an asset's script to <typeparamref name="T"/> in its own file, keeping the asset's GUID (and
        /// so every reference to it). Fields the new type doesn't have are dropped the next time it is saved.</summary>
        static void ConvertScript<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (!existing || existing is T) return;
            var probe = ScriptableObject.CreateInstance<T>();
            var script = MonoScript.FromScriptableObject(probe);
            Object.DestroyImmediate(probe);
            string guid = script ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script)) : null;
            if (string.IsNullOrEmpty(guid)) { Debug.LogError($"[Items] no script for {typeof(T).Name}: {path} left as it was"); return; }
            string file = System.IO.Path.GetFullPath(path);
            string text = System.IO.File.ReadAllText(file);
            text = System.Text.RegularExpressions.Regex.Replace(text, @"m_Script: \{fileID: 11500000, guid: [0-9a-f]{32}, type: 3\}", $"m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"m_EditorClassIdentifier: .*", $"m_EditorClassIdentifier: ZS.Runtime::{typeof(T).FullName}");
            System.IO.File.WriteAllText(file, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[Items] {path} is a {typeof(T).Name} now (same GUID)");
        }

        /// <summary>Share of packed weight each bag takes off: none (master plan X55: everything in bags counts fully;
        /// the field stays as a data switch).</summary>
        static readonly Dictionary<string, float> BagWeightReduction = new Dictionary<string, float>
        {
            { "backpack_daypack", 0f }, { "backpack_hiking", 0f }, { "rucksack_military", 0f },
        };

        static void BuildSurvivalItems(Catalog c, bool fresh, FoodMaker food, ModMaker mod, WeaponDefinition[] melee, WeaponDefinition[] allWeapons)
        {
            // ---------------------------------------------------------------- treatment
            ConsumableDefinition Med(string id, string name, ItemShape shape, Color a, Color b, Treatment t, UseSound snd, float seconds, int stack, string desc)
            {
                var m = food(id, name, ItemCategory.Medical, shape, a, b, 0, 0, 0, 0, false, snd, stack, desc);
                if (fresh || m.treatment == Treatment.None) { m.treatment = t; m.useSeconds = seconds; m.treatsAllWounds = false; m.fatigue = 0f; }
                return m;
            }
            Med("antiseptic", "Antiseptic", ItemShape.Bottle, new Color(0.45f, 0.22f, 0.1f), new Color(0.92f, 0.9f, 0.84f), Treatment.Disinfect, UseSound.Bandage, 2.5f, 3,
                "A brown bottle of iodine from a bathroom cabinet. Cleans every wound you have and keeps infection out for half a day. Stings like nothing else.");
            Med("splint", "Splint", ItemShape.Planks, new Color(0.7f, 0.55f, 0.36f), new Color(0.85f, 0.85f, 0.82f), Treatment.Splint, UseSound.Bandage, 6f, 2,
                "Two straight slats and a roll of tape. Sets a broken bone so it knits in a day instead of three.");
            Med("antibiotics", "Antibiotics", ItemShape.Pills, new Color(0.95f, 0.95f, 0.93f), new Color(0.2f, 0.55f, 0.35f), Treatment.Antibiotic, UseSound.Pills, 0f, 3,
                "A half-finished course with somebody else's name on the label. Clears a wound that has gone bad and keeps it clean for two days.");
            Med("antiviral", "Trial Antiviral", ItemShape.Pills, new Color(0.85f, 0.86f, 0.9f), new Color(0.75f, 0.12f, 0.12f), Treatment.Antiviral, UseSound.Pills, 0f, 1,
                "An unmarked autoinjector from a hospital trial, one line on the label: 'Delays onset.' It does not say of what, or for how long. It does not say cure.");

            // ---------------------------------------------------------------- caffeine and seaside food
            var coffee = food("coffee", "Flask of Coffee", ItemCategory.Drink, ItemShape.Bottle, new Color(0.25f, 0.27f, 0.3f), new Color(0.55f, 0.35f, 0.2f), 0, 10, 0, 10, false, UseSound.Drink, 2,
                "Stewed, sweet and barely warm. Keeps your eyes open for a few more hours.");
            if (fresh || coffee.fatigue <= 0f) coffee.fatigue = 30f;
            food("stick_of_rock", "Stick of Rock", ItemCategory.Food, ItemShape.Bar, new Color(0.95f, 0.55f, 0.7f), new Color(0.98f, 0.96f, 0.94f), 8, -2, 0, 20, false, UseSound.Eat, 6,
                "Pink peppermint with HEULWEN running all the way through it. Pure sugar. The dentist is not coming.");
            food("cold_chips", "Chip Shop Chips", ItemCategory.Food, ItemShape.ChipsBag, new Color(0.92f, 0.9f, 0.82f), new Color(0.85f, 0.7f, 0.3f), 25, -8, 0, 0, false, UseSound.Eat, 2,
                "Bought for the walk along the prom and never eaten. Vinegar-soaked and stone cold. Still the best thing on the seafront.");

            // ---------------------------------------------------------------- the sleeping bag
            var bag = Asset<ToolDefinition>($"{Root}/Items/Tools", "sleeping_bag", true);
            if (fresh || string.IsNullOrEmpty(bag.id))
            {
                bag.id = "sleeping_bag"; bag.displayName = "Sleeping Bag"; bag.category = ItemCategory.Tool; bag.kind = ToolKind.SleepingBag; bag.maxStack = 1;
                bag.shape = ItemShape.Roll; bag.primaryColor = new Color(0.2f, 0.33f, 0.28f); bag.secondaryColor = new Color(0.12f, 0.12f, 0.13f);
                bag.description = "A rolled-up sleeping bag that smells of somebody's tent. Sleep anywhere nothing is hunting you, and wake there if you die.";
            }
            c.items["sleeping_bag"] = bag;

            // ---------------------------------------------------------------- blueprints (filled with recipes in FillBlueprints)
            void Blueprint(string id, string name, Color col, string desc)
            {
                var b = Asset<BlueprintDefinition>($"{Root}/Items/Blueprints", id, true);
                if (fresh || string.IsNullOrEmpty(b.id))
                {
                    b.id = id; b.displayName = name; b.category = ItemCategory.Paper; b.maxStack = 1; b.shape = ItemShape.Paper;
                    b.primaryColor = col; b.secondaryColor = new Color(0.93f, 0.92f, 0.86f); b.description = desc;
                }
                c.items[id] = b;
            }
            var blueprint = new Color(0.2f, 0.36f, 0.6f);
            Blueprint("bp_spiked", "Valley Workshop Monthly: Hard Edges", blueprint, "Pages torn from a DIY magazine, oil on the corners: a nail bat and a serrated edge, step by step. 'Wear gloves.' Read it to learn both.");
            Blueprint("bp_weighted", "Valley Workshop Monthly: Heavy Heads", blueprint, "A how-to for weighting a wrench or a crowbar with scrap and nails. Somebody has drawn a smiley face on the finished one.");
            Blueprint("bp_gunmods", "Practical Gunsmith: Muzzle and Magazine", new Color(0.3f, 0.33f, 0.3f), "A photocopied workshop sheet: a compensator from scrap, a longer magazine from two short ones. Needs a Gunsmith Workshop.");
            Blueprint("bp_optics", "Practical Gunsmith: Red Dot", new Color(0.3f, 0.33f, 0.3f), "Wiring diagram and lens mount for a home-made red dot sight. Needs a steady hand and a Gunsmith Workshop.");
            Blueprint("bp_suppressor", "Practical Gunsmith: The Quiet One", new Color(0.3f, 0.33f, 0.3f), "Baffle drawings in a soldier's handwriting. 'Not legal. Not that it matters now.' Needs a Gunsmith Workshop.");
            Blueprint("bp_reloading", "Reloading Manual", new Color(0.55f, 0.18f, 0.14f), "A dog-eared hand-loading manual: charges and seating depths for every calibre in the valley. Read it to load your own rounds at a Gunsmith Workshop.");

            // ---------------------------------------------------------------- Heulwen collectibles (paper trails of the outbreak, made local)
            void Note(string id, string name, string collection, ItemShape shape, Color a, Color b, string desc, string body)
            {
                var n = Asset<NoteDefinition>($"{Root}/Items/Notes", id, true);
                if (fresh || string.IsNullOrEmpty(n.id))
                {
                    n.id = id; n.displayName = name; n.category = ItemCategory.Paper; n.maxStack = 1; n.shape = shape;
                    n.primaryColor = a; n.secondaryColor = b; n.collection = collection; n.description = desc; n.body = body;
                }
                c.items[id] = n;
            }
            var paper = new Color(0.94f, 0.92f, 0.84f);
            var ink = new Color(0.85f, 0.6f, 0.2f);
            const string Radio = "Radio Heulwen";
            const string RadioDesc = "A typed transcript from the holiday park's own radio booth, the announcer's script for the day.";
            Note("radio_heulwen_1", "Radio Heulwen: Saturday, 9 am", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "Bore da, campers! Sun's out, tide's out, and the bingo in the ballroom starts at ten sharp. The first aid hut asks guests to stop bringing in dogs that bite from the beach. Have a lovely day!");
            Note("radio_heulwen_2", "Radio Heulwen: Saturday, noon", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "The big wheel is fully booked until four. Guests with bite marks are kindly asked to see Sister Price in the first aid hut, and not to queue for the dodgems. Thank you!");
            Note("radio_heulwen_3", "Radio Heulwen: Saturday, 3 pm", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "Change of plan, campers: the knobbly knees contest is postponed. Please keep your chalet doors shut and your children close. The ice cream van will not be coming round today.");
            Note("radio_heulwen_4", "Radio Heulwen: Saturday, 6 pm", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "If you can hear this, stay in your caravan. Do not open the door to anyone, including family. Especially family. The police say help is on its way from Swansea.");
            Note("radio_heulwen_5", "Radio Heulwen: Saturday, 9 pm", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "Help is not on its way from Swansea. Swansea is having the same evening. The lifeguard station has bandages and a door that locks. Good luck, campers.");
            Note("radio_heulwen_6", "Radio Heulwen: Sunday, 7 am", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "Bore da. It's Gwyn. I've been in the booth all night. The bingo caller is outside the window and he's still calling numbers, just not ones I know. Tea's gone cold.");
            Note("radio_heulwen_7", "Radio Heulwen: Sunday, noon", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "To whoever is in chalet fourteen: I can see you on the camera. Out the back, over the fence, down to the pier. They don't like the water. Or they're slower in it, anyway.");
            Note("radio_heulwen_8", "Radio Heulwen: the last tape", Radio, ItemShape.Paper, paper, ink, RadioDesc,
                "This is the last tape. If you find the booth, I left the first aid hut stocked. Take what you need. Weather tomorrow: sunny spells, light winds. Lovely day for it.");

            const string Badges = "Camp badges";
            const string BadgeDesc = "A little enamel sun on a blue ground with HEULWEN HOLIDAY CAMP round the rim: every guest got one, and it was the way back in at the gate.";
            var enamel = new Color(0.15f, 0.35f, 0.7f);
            var gold = new Color(0.95f, 0.75f, 0.2f);
            Note("badge_dilys", "Camp Badge: Dilys, 1958", Badges, ItemShape.Badge, enamel, gold, BadgeDesc, "Scratched on the back: Dilys, 1958. Somebody kept it in a purse for sixty-odd years and came back for one last week.");
            Note("badge_emlyn", "Camp Badge: Emlyn, 1962", Badges, ItemShape.Badge, enamel, gold, BadgeDesc, "Emlyn, 1962, and underneath in newer scratches: 'won the knobbly knees'. Twice, by the look of it.");
            Note("badge_glenys", "Camp Badge: Glenys, 1964", Badges, ItemShape.Badge, enamel, gold, BadgeDesc, "Glenys, 1964. The pin is bent from being worn on a cardigan every summer since.");
            Note("badge_huw", "Camp Badge: Huw, 1966", Badges, ItemShape.Badge, enamel, gold, BadgeDesc, "Huw, 1966. On the back someone has added 'and Mair', in a different hand.");
            Note("badge_megan", "Camp Badge: Megan, 1959", Badges, ItemShape.Badge, enamel, gold, BadgeDesc, "Megan, 1959. The enamel is chipped where a child once tried to eat it.");
            Note("badge_ieuan", "Camp Badge: Ieuan, 1967", Badges, ItemShape.Badge, enamel, gold, BadgeDesc, "Ieuan, 1967: the last year they made them. He was proud of that, apparently.");

            // ---------------------------------------------------------------- melee mods and workbench upgrades
            mod("mod_serrated", "Serrated Edge", ModSlot.MeleeHead, ItemShape.Scrap, new Color(0.55f, 0.56f, 0.58f), "A saw-tooth edge filed into a strip of scrap and riveted on. Cuts deeper, tires you a little more.",
                new[] { melee[3] }, m => { m.damageMultiplier = 1.2f; m.staminaMultiplier = 1.05f; m.namePrefix = "Serrated"; });
            mod("mod_weighted", "Weighted Head", ModSlot.MeleeHead, ItemShape.Parts, new Color(0.35f, 0.36f, 0.38f), "Scrap lashed to the business end with nails and tape. Hits like a car door, swings a touch slower.",
                new[] { melee[0], melee[1], melee[2] }, m => { m.damageMultiplier = 1.15f; m.swingSpeedMultiplier = 0.92f; m.namePrefix = "Weighted"; });
            var upgradeable = new List<WeaponDefinition>();
            foreach (var w in allWeapons) if (w && w.id != "fists") upgradeable.Add(w);
            for (int tier = 1; tier <= 3; tier++)
            {
                int t = tier;
                var u = mod("upgrade_" + t, "Reinforced " + new string('I', t), ModSlot.Upgrade, ItemShape.Parts, new Color(0.4f, 0.4f, 0.42f),
                    $"Workbench upgrade tier {t}: {10 * t}% more damage, {15 * t}% longer life. Done at a bench, not an item you fit.", upgradeable.ToArray(),
                    m => { m.damageMultiplier = 1f + 0.1f * t; m.upgradeTier = t; });
                if (fresh) { u.upgradeTier = t; EditorUtility.SetDirty(u); }
            }

            // ---------------------------------------------------------------- rule changes on existing items (rework 2)
            if (fresh)
            {
                // painkillers dull pain for three in-game hours instead of healing 20
                if (c.I<ConsumableDefinition>("painkillers") is ConsumableDefinition pk) { pk.health = 5f; pk.treatment = Treatment.Painkiller; }
                // the first aid kit dresses and cleans every wound, and heals 40 (was 55)
                if (c.I<ConsumableDefinition>("medkit") is ConsumableDefinition kit) { kit.health = 40f; kit.treatment = Treatment.Bandage | Treatment.Disinfect; kit.treatsAllWounds = true; kit.useSeconds = 5f; }
                if (c.I<ConsumableDefinition>("bandage") is ConsumableDefinition band) { band.treatment = Treatment.Bandage; band.treatsAllWounds = false; }
                // caffeine and sugar keep you awake
                if (c.I<ConsumableDefinition>("energy_drink") is ConsumableDefinition ed) ed.fatigue = 20f;
                if (c.I<ConsumableDefinition>("soda") is ConsumableDefinition pop) pop.fatigue = 5f;
                // melee weapons wear by hits to broken, from the melee research (fewer drops here, so about 3x the
                // reference): bat 100 (was 111), pipe wrench 140 (was 167), crowbar 160 (was 200), machete 100 (was 111)
                melee[0].durabilityPerUse = 1f / 100f;
                melee[1].durabilityPerUse = 1f / 140f;
                melee[2].durabilityPerUse = 1f / 160f;
                melee[3].durabilityPerUse = 1f / 100f;
            }
            foreach (var kv in Weights)
                if (c.items.TryGetValue(kv.Key, out var d) && (fresh || d.weight <= 0f)) d.weight = kv.Value;
            foreach (var kv in BagWeightReduction)
                if (c.items.TryGetValue(kv.Key, out var d) && d is BackpackDefinition bp && fresh) bp.weightReduction = kv.Value;
        }

        /// <summary>Resources/RegionLoot: the funfair's extra finds (25% of searches there add one).</summary>
        static void BuildRegionLoot(Catalog c, bool fresh)
        {
            EnsureFolder("Assets/_Project/Resources");
            var rl = Asset<RegionLoot>("Assets/_Project/Resources", "RegionLoot", true);
            if (fresh || rl.rules.Count == 0)
            {
                rl.rules = new List<RegionLoot.Rule>
                {
                    new RegionLoot.Rule
                    {
                        name = "Heulwen (funfair section)",
                        regionWords = new List<string> { "Heulwen", "Promenade", "Pier", "Sands", "Olwyn", "Ddraig", "Ysbryd", "Amusements", "Lifeguard", "Showmen", "Seafront" },
                        table = c.L("lt_resort"),
                        chance = 0.25f,
                    },
                };
            }
            EditorUtility.SetDirty(rl);
        }

        /// <summary>Resources/WorldRules: every rework 2 rule switch and number (master plan SUR1, R27), Survivor by
        /// default. A rebuild with overwrite resets it to the plan's Survivor values; otherwise hand edits stay.</summary>
        static void BuildWorldRules(bool fresh)
        {
            EnsureFolder("Assets/_Project/Resources");
            bool existed = AssetDatabase.LoadAssetAtPath<WorldRules>("Assets/_Project/Resources/WorldRules.asset");
            var wr = Asset<WorldRules>("Assets/_Project/Resources", "WorldRules", true);
            if (fresh || !existed)
            {
                var defaults = ScriptableObject.CreateInstance<WorldRules>();
                EditorUtility.CopySerialized(defaults, wr);
                UnityEngine.Object.DestroyImmediate(defaults);
                wr.name = "WorldRules";
                wr.ApplyPreset(SurvivalPreset.Survivor);
            }
            EditorUtility.SetDirty(wr);
        }

        /// <summary>Which recipes need a found blueprint and which a level of their trade (rework 2; the trade is
        /// PlayerSkills.TradeOf: melee work Carpentry, gun mods and ammunition Gunsmithing).</summary>
        static void GateRecipes(List<RecipeDefinition> recipes, bool fresh)
        {
            var gates = new Dictionary<string, (bool blueprint, int level)>
            {
                { "r_nails_mod", (true, 0) }, { "r_serrated", (true, 1) }, { "r_weighted", (true, 1) },
                { "r_compensator", (true, 2) }, { "r_extmag", (true, 2) }, { "r_reddot", (true, 2) }, { "r_suppressor", (true, 3) },
                { "r_ammo_9mm", (true, 1) }, { "r_ammo_762", (true, 1) }, { "r_ammo_12g", (true, 1) }, { "r_ammo_357", (true, 1) }, { "r_ammo_50ae", (true, 1) },
                { "r_machete", (false, 1) }, { "r_kit_workshop", (false, 1) },
            };
            foreach (var r in recipes)
            {
                if (!r || !(fresh || (!r.needsBlueprint && r.requiredSkill == 0))) continue;
                if (gates.TryGetValue(r.id, out var g)) { r.needsBlueprint = g.blueprint; r.requiredSkill = g.level; }
                else { r.needsBlueprint = false; r.requiredSkill = 0; }
                EditorUtility.SetDirty(r);
            }
        }

        static void FillBlueprints(Catalog c, List<RecipeDefinition> recipes, bool fresh)
        {
            RecipeDefinition Find(string id) { foreach (var r in recipes) if (r && r.id == id) return r; return null; }
            void Fill(string bpId, params string[] recipeIds)
            {
                if (!(c.I<BlueprintDefinition>(bpId) is BlueprintDefinition bp)) return;
                if (!fresh && bp.teaches.Count > 0) return;
                bp.teaches = new List<RecipeDefinition>();
                foreach (var id in recipeIds) { var r = Find(id); if (r) bp.teaches.Add(r); else Debug.LogError($"[Catalog] blueprint {bpId}: no recipe {id}"); }
                EditorUtility.SetDirty(bp);
            }
            Fill("bp_spiked", "r_nails_mod", "r_serrated");
            Fill("bp_weighted", "r_weighted");
            Fill("bp_gunmods", "r_compensator", "r_extmag");
            Fill("bp_optics", "r_reddot");
            Fill("bp_suppressor", "r_suppressor");
            Fill("bp_reloading", "r_ammo_9mm", "r_ammo_762", "r_ammo_12g", "r_ammo_357", "r_ammo_50ae");
        }
    }
}
