using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>Creates every item, loot table and the mastery config as ScriptableObject assets.</summary>
    public class Catalog
    {
        public ItemDatabase db;
        public MasteryConfig mastery;
        public readonly Dictionary<string, ItemDefinition> items = new Dictionary<string, ItemDefinition>();
        public readonly Dictionary<string, LootTable> loot = new Dictionary<string, LootTable>();

        public LootTable L(string id) => loot.TryGetValue(id, out var t) ? t : null;
        public T I<T>(string id) where T : ItemDefinition => items.TryGetValue(id, out var d) ? d as T : null;
    }

    public static partial class ItemCatalogBuilder
    {
        const string Root = "Assets/_Project/Data";

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        static T Asset<T>(string folder, string id, bool overwrite) where T : ScriptableObject
        {
            EnsureFolder(folder);
            string path = $"{folder}/{id}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing && !overwrite) return existing;
            if (existing) return existing; // keep the same asset (and GUID), fields get rewritten below
            var a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        public static Catalog Build(bool overwriteValues)
        {
            var c = new Catalog();
            bool fresh = overwriteValues;

            // ---------------------------------------------------------------- mastery
            c.mastery = Asset<MasteryConfig>(Root, "MasteryConfig", true);

            // ---------------------------------------------------------------- ammo
            AmmoDefinition Ammo(string id, string name, string cal, int stack, Color col)
            {
                var a = Asset<AmmoDefinition>($"{Root}/Items/Ammo", id, true);
                if (fresh || string.IsNullOrEmpty(a.id))
                {
                    a.id = id; a.displayName = name; a.caliber = cal; a.category = ItemCategory.Ammo; a.maxStack = stack;
                    a.shape = ItemShape.AmmoBox; a.primaryColor = col; a.secondaryColor = new Color(0.95f, 0.85f, 0.4f);
                    a.description = $"A cardboard box of {cal} rounds, rattling loose.";
                }
                c.items[id] = a;
                return a;
            }
            var a9 = Ammo("ammo_9mm", "9mm Rounds", "9mm", 60, new Color(0.35f, 0.45f, 0.3f));
            var a50 = Ammo("ammo_50ae", ".50 AE Rounds", ".50 AE", 28, new Color(0.55f, 0.2f, 0.18f));
            var a762 = Ammo("ammo_762", "7.62mm Rounds", "7.62x39", 60, new Color(0.3f, 0.35f, 0.25f));
            var a12 = Ammo("ammo_12g", "12 Gauge Shells", "12ga", 24, new Color(0.75f, 0.18f, 0.15f));
            var a357 = Ammo("ammo_357", ".357 Magnum Rounds", ".357", 30, new Color(0.72f, 0.58f, 0.25f));

            // ---------------------------------------------------------------- weapons
            WeaponDefinition Weapon(string id, string name, WeaponClass cls, WeaponModelKind model, string desc, System.Action<WeaponDefinition> set)
            {
                var w = Asset<WeaponDefinition>($"{Root}/Items/Weapons", id, true);
                if (fresh || string.IsNullOrEmpty(w.id))
                {
                    w.id = id; w.displayName = name; w.weaponClass = cls; w.model = model; w.description = desc;
                    w.category = ItemCategory.Weapon; w.maxStack = 1; w.shape = ItemShape.Weapon; w.primaryColor = new Color(0.4f, 0.4f, 0.42f);
                    set(w);
                }
                c.items[id] = w;
                return w;
            }

            var fists = Weapon("fists", "Fists", WeaponClass.Unarmed, WeaponModelKind.Fists, "Bare knuckles. Better than nothing, but only just. Find something heavier.", w =>
            {
                w.damage = 6; w.swingTime = 0.45f; w.hitTime = 0.17f; w.reach = 1.6f; w.hitRadius = 0.42f; w.staminaCost = 7; w.knockback = 0.35f; w.durabilityPerUse = 0f;
            });
            var bat = Weapon("baseball_bat", "Baseball Bat", WeaponClass.Melee, WeaponModelKind.BaseballBat, "Heavy and slow, but every swing sends them sprawling. Some car-boot sale's finest.", w =>
            {
                w.damage = 40; w.swingTime = 0.78f; w.hitTime = 0.3f; w.reach = 2.3f; w.hitRadius = 0.55f; w.staminaCost = 13; w.knockback = 1.4f; w.durabilityPerUse = 0.009f; w.primaryColor = new Color(0.78f, 0.56f, 0.32f);
            });
            var wrench = Weapon("wrench", "Pipe Wrench", WeaponClass.Melee, WeaponModelKind.Wrench, "Quick, one-handed and practically unbreakable. A plumber's best friend.", w =>
            {
                w.damage = 32; w.swingTime = 0.6f; w.hitTime = 0.24f; w.reach = 1.9f; w.hitRadius = 0.5f; w.staminaCost = 9; w.knockback = 0.9f; w.durabilityPerUse = 0.006f; w.twoHanded = false; w.primaryColor = new Color(0.6f, 0.62f, 0.66f);
            });
            var crowbar = Weapon("crowbar", "Crowbar", WeaponClass.Melee, WeaponModelKind.Crowbar, "Long reach and solid steel. It will outlast you.", w =>
            {
                w.damage = 36; w.swingTime = 0.66f; w.hitTime = 0.26f; w.reach = 2.15f; w.hitRadius = 0.5f; w.staminaCost = 11; w.knockback = 1.0f; w.durabilityPerUse = 0.005f; w.twoHanded = false; w.primaryColor = new Color(0.62f, 0.13f, 0.11f);
            });
            var machete = Weapon("machete", "Machete", WeaponClass.Melee, WeaponModelKind.Machete, "Cuts deep and loses its edge just as quickly.", w =>
            {
                w.damage = 50; w.swingTime = 0.62f; w.hitTime = 0.24f; w.reach = 2.0f; w.hitRadius = 0.5f; w.staminaCost = 11; w.knockback = 0.6f; w.durabilityPerUse = 0.009f; w.twoHanded = false; w.primaryColor = new Color(0.7f, 0.72f, 0.75f);
            });
            var flashlight = Weapon("flashlight", "Torch", WeaponClass.Melee, WeaponModelKind.Flashlight, "A heavy rubber torch. Lights the way while it is in your hand (F). To keep a gun up as well, tape one under the barrel: craft a Weapon Light.", w =>
            {
                w.damage = 14; w.swingTime = 0.5f; w.hitTime = 0.2f; w.reach = 1.6f; w.hitRadius = 0.45f; w.staminaCost = 6; w.knockback = 0.5f; w.durabilityPerUse = 0.002f; w.twoHanded = false; w.primaryColor = new Color(0.16f, 0.16f, 0.18f);
            });
            var glock = Weapon("glock", "Service Pistol", WeaponClass.Pistol, WeaponModelKind.Glock, "Police-issue 9mm with a generous magazine. Dependable, if unremarkable.", w =>
            {
                w.damage = 26; w.fireInterval = 0.13f; w.magSize = 17; w.reloadTime = 1.6f; w.ammo = a9; w.hipSpread = 2.0f; w.adsSpreadMultiplier = 0.3f; w.moveSpread = 2.2f;
                w.spreadPerShot = 0.55f; w.spreadRecovery = 7f; w.recoilVertical = 1.1f; w.recoilHorizontal = 0.45f; w.recoilRecovery = 7f; w.adsFov = 52f; w.adsTime = 0.14f;
                w.noiseRadius = 100f; w.range = 90f; w.durabilityPerUse = 0.0014f; w.headshotMultiplier = 2.4f;
            });
            // six shots of .357: nearly Deagle damage with less kick and great accuracy, paid for with a slow reload
            var revolver = Weapon("revolver", ".357 Revolver", WeaponClass.Pistol, WeaponModelKind.Revolver, "Six rounds of .357 Magnum. Accurate, punishing and it never jams, but reloading it is slow work.", w =>
            {
                w.damage = 48; w.fireInterval = 0.28f; w.magSize = 6; w.reloadTime = 2.6f; w.ammo = a357; w.hipSpread = 2.0f; w.adsSpreadMultiplier = 0.22f; w.moveSpread = 2.4f;
                w.spreadPerShot = 1.1f; w.spreadRecovery = 6f; w.recoilVertical = 3.0f; w.recoilHorizontal = 0.9f; w.recoilRecovery = 5.5f; w.adsFov = 50f; w.adsTime = 0.16f;
                w.noiseRadius = 120f; w.range = 110f; w.durabilityPerUse = 0.00125f; w.headshotMultiplier = 2.5f; w.penetration = 1;
            });
            var deagle = Weapon("deagle", ".50 Hand Cannon", WeaponClass.Pistol, WeaponModelKind.Deagle, "Absurd power and absurd recoil. Mastery tames it, mostly.", w =>
            {
                w.damage = 64; w.fireInterval = 0.36f; w.magSize = 7; w.reloadTime = 2.1f; w.ammo = a50; w.hipSpread = 2.6f; w.adsSpreadMultiplier = 0.3f; w.moveSpread = 3f;
                w.spreadPerShot = 1.6f; w.spreadRecovery = 5f; w.recoilVertical = 4.6f; w.recoilHorizontal = 1.4f; w.recoilRecovery = 5f; w.adsFov = 50f; w.adsTime = 0.17f;
                w.noiseRadius = 130f; w.range = 110f; w.durabilityPerUse = 0.0022f; w.headshotMultiplier = 2.5f; w.penetration = 2;
            });
            var uzi = Weapon("uzi", "Machine Pistol", WeaponClass.SMG, WeaponModelKind.Uzi, "Sprays 9mm at a frightening rate. Hard to keep on target until you know it.", w =>
            {
                w.damage = 18; w.fireInterval = 0.075f; w.automatic = true; w.magSize = 32; w.reloadTime = 2.0f; w.ammo = a9; w.hipSpread = 3.4f; w.adsSpreadMultiplier = 0.45f; w.moveSpread = 2f;
                w.spreadPerShot = 0.35f; w.spreadRecovery = 8f; w.recoilVertical = 0.75f; w.recoilHorizontal = 0.75f; w.recoilRecovery = 9f; w.adsFov = 55f; w.adsTime = 0.16f;
                w.noiseRadius = 110f; w.range = 70f; w.durabilityPerUse = 0.001f; w.headshotMultiplier = 2f;
            });
            var ak = Weapon("ak47", "Assault Rifle", WeaponClass.Rifle, WeaponModelKind.AK47, "Hits hard at any range and tells the whole valley where you are. Kicks like a mule until you master it.", w =>
            {
                w.damage = 35; w.fireInterval = 0.1f; w.automatic = true; w.magSize = 30; w.reloadTime = 2.5f; w.ammo = a762; w.hipSpread = 2.8f; w.adsSpreadMultiplier = 0.22f; w.moveSpread = 3f;
                w.spreadPerShot = 0.45f; w.spreadRecovery = 6f; w.recoilVertical = 1.45f; w.recoilHorizontal = 0.7f; w.recoilRecovery = 6f; w.adsFov = 44f; w.adsTime = 0.22f;
                w.noiseRadius = 150f; w.range = 220f; w.durabilityPerUse = 0.00075f; w.headshotMultiplier = 2.2f; w.penetration = 2;
            });
            var shotgun = Weapon("pump_shotgun", "Pump Shotgun", WeaponClass.Shotgun, WeaponModelKind.PumpShotgun, "A farmer's pump-action. Devastating across a room, useless across a street.", w =>
            {
                // reloadTime is a full tube, a shell at a time: 0.7 s a shell, an ordinary shooter's pace from a pocket
                // (0.5 s pushed the hands through the loading cycle at nearly three times its speed, sixth playtest)
                w.damage = 14; w.pellets = 9; w.fireInterval = 0.9f; w.magSize = 6; w.reloadTime = 4.2f; w.ammo = a12; w.hipSpread = 5.5f; w.adsSpreadMultiplier = 0.65f; w.moveSpread = 1.5f;
                w.spreadPerShot = 2f; w.spreadRecovery = 4f; w.recoilVertical = 5.5f; w.recoilHorizontal = 1.6f; w.recoilRecovery = 4f; w.adsFov = 55f; w.adsTime = 0.2f;
                w.noiseRadius = 200f; w.range = 40f; w.durabilityPerUse = 0.0025f; w.headshotMultiplier = 1.6f;
            });

            // ---------------------------------------------------------------- consumables
            ConsumableDefinition Food(string id, string name, ItemCategory cat, ItemShape shape, Color a, Color b, float hunger, float thirst, float health, float stamina, bool bleed, UseSound snd, int stack, string desc)
            {
                var f = Asset<ConsumableDefinition>($"{Root}/Items/Consumables", id, true);
                if (fresh || string.IsNullOrEmpty(f.id))
                {
                    f.id = id; f.displayName = name; f.category = cat; f.shape = shape; f.primaryColor = a; f.secondaryColor = b;
                    f.hunger = hunger; f.thirst = thirst; f.health = health; f.stamina = stamina; f.stopsBleeding = bleed; f.useSound = snd; f.maxStack = stack; f.description = desc;
                }
                c.items[id] = f;
                return f;
            }
            Food("canned_beans", "Tin of Beans", ItemCategory.Food, ItemShape.Can, new Color(0.9f, 0.5f, 0.2f), new Color(0.95f, 0.9f, 0.7f), 35, -2, 0, 0, false, UseSound.Eat, 4, "Cold baked beans, eaten straight from the tin. Filling, if nothing else.");
            Food("canned_soup", "Tin of Soup", ItemCategory.Food, ItemShape.Can, new Color(0.8f, 0.2f, 0.18f), Color.white, 28, 8, 0, 0, false, UseSound.Eat, 4, "Cream of tomato. A meal and a drink, after a fashion.");
            Food("chips", "Packet of Crisps", ItemCategory.Food, ItemShape.ChipsBag, new Color(0.95f, 0.8f, 0.2f), new Color(0.85f, 0.2f, 0.2f), 15, -5, 0, 0, false, UseSound.Eat, 4, "Salt and vinegar. Leaves you parched.");
            Food("chocolate", "Chocolate Bar", ItemCategory.Food, ItemShape.Bar, new Color(0.4f, 0.22f, 0.12f), new Color(0.9f, 0.75f, 0.3f), 12, 0, 0, 25, false, UseSound.Eat, 6, "A quick hit of sugar. Puts the spring back in your step.");
            Food("apple", "Apple", ItemCategory.Food, ItemShape.Fruit, new Color(0.85f, 0.2f, 0.15f), new Color(0.35f, 0.65f, 0.25f), 10, 5, 0, 0, false, UseSound.Eat, 6, "Bruised, but fresh enough. Somebody's garden tree is still fruiting.");
            Food("mre", "Army Ration Pack", ItemCategory.Food, ItemShape.Box, new Color(0.42f, 0.4f, 0.28f), new Color(0.8f, 0.78f, 0.6f), 60, 0, 5, 0, false, UseSound.Eat, 3, "A day's food in foil pouches. Heavy going, but it keeps you on your feet.");
            Food("water_bottle", "Bottled Water", ItemCategory.Drink, ItemShape.Bottle, new Color(0.55f, 0.78f, 0.92f), new Color(0.2f, 0.45f, 0.85f), 0, 40, 0, 0, false, UseSound.Drink, 4, "Still sealed. Worth more than anything in the tills now.");
            Food("soda", "Can of Pop", ItemCategory.Drink, ItemShape.Can, new Color(0.25f, 0.65f, 0.35f), Color.white, 0, 25, 0, 15, false, UseSound.Drink, 6, "Warm and flat, but it is still wet.");
            Food("energy_drink", "Energy Drink", ItemCategory.Drink, ItemShape.Can, new Color(0.5f, 0.25f, 0.7f), new Color(0.6f, 0.95f, 0.3f), 0, 15, 0, 60, false, UseSound.Drink, 4, "Tastes of batteries. Gets your legs going again.");
            Food("bandage", "Bandage", ItemCategory.Medical, ItemShape.Bandage, new Color(0.95f, 0.93f, 0.88f), Color.white, 0, 0, 8, 0, true, UseSound.Bandage, 5, "Clean gauze and a safety pin. Stops the bleeding.");
            Food("medkit", "First Aid Kit", ItemCategory.Medical, ItemShape.Medkit, new Color(0.85f, 0.2f, 0.2f), Color.white, 0, 0, 55, 0, true, UseSound.Bandage, 2, "A proper green-box kit off a works van. Patches you up and stops the bleeding.");
            Food("painkillers", "Painkillers", ItemCategory.Medical, ItemShape.Pills, new Color(0.95f, 0.95f, 0.92f), new Color(0.95f, 0.55f, 0.2f), 0, 0, 20, 0, false, UseSound.Pills, 4, "Paracetamol from a bathroom cabinet. Takes the edge off.");

            // ---------------------------------------------------------------- materials
            ItemDefinition Mat(string id, string name, ItemShape shape, Color a, Color b, int stack, string desc)
            {
                var m = Asset<ItemDefinition>($"{Root}/Items/Materials", id, true);
                if (fresh || string.IsNullOrEmpty(m.id))
                {
                    m.id = id; m.displayName = name; m.category = ItemCategory.Material; m.shape = shape; m.primaryColor = a; m.secondaryColor = b; m.maxStack = stack; m.description = desc;
                }
                c.items[id] = m;
                return m;
            }
            Mat("weapon_parts", "Weapon Parts", ItemShape.Parts, new Color(0.25f, 0.27f, 0.3f), new Color(0.55f, 0.57f, 0.6f), 5, "Springs, pins and trigger bits. Repairs firearms (weapon mastery 4).");
            Mat("duct_tape", "Duct Tape", ItemShape.Tape, new Color(0.6f, 0.62f, 0.65f), new Color(0.4f, 0.3f, 0.2f), 5, "Holds the world together. Repairs melee weapons (weapon mastery 4).");
            Mat("scrap_metal", "Scrap Metal", ItemShape.Scrap, new Color(0.5f, 0.52f, 0.55f), new Color(0.55f, 0.4f, 0.3f), 10, "Twisted offcuts. Patches up melee weapons.");
            Mat("cloth", "Cloth Rags", ItemShape.Cloth, new Color(0.7f, 0.64f, 0.52f), new Color(0.55f, 0.28f, 0.24f), 10, "Torn from curtains, and from the dead. Makes bandages and grip wraps.");
            Mat("wood_planks", "Wood Planks", ItemShape.Planks, new Color(0.62f, 0.45f, 0.28f), new Color(0.45f, 0.32f, 0.2f), 10, "Salvaged timber. Every workbench starts with a few of these.");
            Mat("nails", "Nails", ItemShape.Nails, new Color(0.62f, 0.63f, 0.66f), new Color(0.3f, 0.3f, 0.32f), 40, "A fistful of nails, some of them straight.");
            Mat("fuel_can", "Jerry Can", ItemShape.FuelCan, new Color(0.62f, 0.12f, 0.1f), new Color(0.12f, 0.12f, 0.12f), 2, "Five litres of petrol. Hold E at a car with this in your pack to fill the tank.");
            Mat("engine_parts", "Engine Parts", ItemShape.EngineParts, new Color(0.35f, 0.36f, 0.38f), new Color(0.7f, 0.45f, 0.15f), 6, "Spark plugs, a fan belt and a fistful of hose clips. Enough to get a dead car turning over again.");
            Mat("gunpowder", "Gunpowder", ItemShape.Powder, new Color(0.2f, 0.2f, 0.2f), new Color(0.75f, 0.62f, 0.32f), 10, "Scraped out of shotgun shells and bonfire-night rockets. Reloads ammunition at a Gunsmith Workshop.");

            // ---------------------------------------------------------------- placeable crafting stations (prefabs are assigned by the map builder)
            PlaceableDefinition Kit(string id, string name, Color a, Color b, string desc)
            {
                var k = Asset<PlaceableDefinition>($"{Root}/Items/Placeables", id, true);
                if (fresh || string.IsNullOrEmpty(k.id))
                {
                    k.id = id; k.displayName = name; k.category = ItemCategory.Material; k.shape = ItemShape.Kit; k.primaryColor = a; k.secondaryColor = b; k.maxStack = 1; k.description = desc;
                }
                c.items[id] = k;
                return k;
            }
            Kit("kit_workbench", "Workbench Kit", new Color(0.6f, 0.44f, 0.26f), new Color(0.35f, 0.36f, 0.38f), "A flat-packed bench and a bag of tools. Place it to unlock tier 1 crafting: melee upgrades, first aid and weapon parts.");
            Kit("kit_workshop", "Gunsmith Workshop Kit", new Color(0.32f, 0.35f, 0.32f), new Color(0.75f, 0.55f, 0.2f), "A vice, files and a reloading press. Place it to unlock tier 2 crafting: ammunition and gun mods.");

            // ---------------------------------------------------------------- mods
            ModDefinition Mod(string id, string name, ModSlot slot, ItemShape shape, Color col, string desc, WeaponDefinition[] fits, System.Action<ModDefinition> set)
            {
                var m = Asset<ModDefinition>($"{Root}/Items/Mods", id, true);
                if (fresh || string.IsNullOrEmpty(m.id))
                {
                    m.id = id; m.displayName = name; m.slot = slot; m.shape = shape; m.category = ItemCategory.Mod; m.maxStack = 1;
                    m.primaryColor = col; m.secondaryColor = Color.white; m.description = desc;
                    m.compatibleWeapons = new List<WeaponDefinition>(fits);
                    m.recoilMultiplier = m.hipSpreadMultiplier = m.adsSpreadMultiplier = m.adsSpeedMultiplier = m.noiseMultiplier = m.damageMultiplier = m.magMultiplier = m.swingSpeedMultiplier = m.staminaMultiplier = 1f;
                    m.extraAdsZoom = 0f; m.namePrefix = "";
                    set(m);
                }
                c.items[id] = m;
                return m;
            }
            var pistols = new[] { glock, revolver, deagle };
            Mod("mod_reddot", "Red Dot Sight", ModSlot.Sight, ItemShape.ModSight, new Color(0.15f, 0.15f, 0.16f), "Quicker, steadier aiming down the sights.", new[] { glock, revolver, deagle, uzi, ak, shotgun }, m => { m.adsSpreadMultiplier = 0.6f; m.adsSpeedMultiplier = 1.15f; m.extraAdsZoom = 4f; });
            Mod("mod_compensator", "Compensator", ModSlot.Muzzle, ItemShape.ModMuzzle, new Color(0.25f, 0.26f, 0.28f), "Vents the gas upwards to keep the muzzle down.", new[] { glock, deagle, uzi, ak }, m => { m.recoilMultiplier = 0.72f; m.noiseMultiplier = 1.1f; });
            Mod("mod_suppressor", "Suppressor", ModSlot.Muzzle, ItemShape.ModSuppressor, new Color(0.12f, 0.12f, 0.13f), "Turns a gunshot into a cough. The dead at the end of the street won't hear a thing.", new[] { glock, uzi, ak }, m => { m.noiseMultiplier = 0.3f; m.damageMultiplier = 0.92f; m.recoilMultiplier = 0.92f; });
            Mod("mod_extmag", "Extended Magazine", ModSlot.Magazine, ItemShape.ModMag, new Color(0.22f, 0.22f, 0.24f), "Sixty per cent more rounds in every magazine.", new[] { glock, uzi, ak }, m => { m.magMultiplier = 1.6f; });
            Mod("mod_light", "Weapon Light", ModSlot.Light, ItemShape.ModLight, new Color(0.16f, 0.16f, 0.18f), "A torch taped under the barrel. Press F with the gun in your hands. Fits any gun, no mastery needed.", new[] { glock, revolver, deagle, uzi, ak, shotgun }, m => { });
            Mod("mod_nails", "Box of Nails", ModSlot.MeleeHead, ItemShape.ModNails, new Color(0.55f, 0.35f, 0.2f), "Hammer them through a bat for a nasty upgrade.", new[] { bat }, m => { m.damageMultiplier = 1.35f; m.swingSpeedMultiplier = 0.95f; m.namePrefix = "Spiked"; });
            Mod("mod_grip", "Grip Wrap", ModSlot.MeleeGrip, ItemShape.ModGrip, new Color(0.15f, 0.45f, 0.85f), "Cloth tape wound round the handle: quicker swings for less effort.", new[] { bat, wrench, crowbar, machete }, m => { m.swingSpeedMultiplier = 1.15f; m.staminaMultiplier = 0.8f; });

            // ---------------------------------------------------------------- backpacks
            BackpackDefinition Pack(string id, string name, int slots, Color a, Color b, string desc)
            {
                var p = Asset<BackpackDefinition>($"{Root}/Items/Backpacks", id, true);
                if (fresh || string.IsNullOrEmpty(p.id))
                {
                    p.id = id; p.displayName = name; p.extraSlots = slots; p.category = ItemCategory.Backpack; p.shape = ItemShape.Backpack;
                    p.primaryColor = a; p.secondaryColor = b; p.maxStack = 1; p.description = desc;
                }
                c.items[id] = p;
                return p;
            }
            Pack("backpack_daypack", "School Bag", 6, new Color(0.25f, 0.45f, 0.75f), new Color(0.15f, 0.25f, 0.45f), "A school rucksack with a broken zip. Better than your pockets.");
            Pack("backpack_hiking", "Hiking Rucksack", 12, new Color(0.85f, 0.45f, 0.15f), new Color(0.3f, 0.4f, 0.3f), "Plenty of room. Made for a weekend in the Beacons.");
            Pack("rucksack_military", "Army Bergen", 18, new Color(0.36f, 0.4f, 0.26f), new Color(0.26f, 0.29f, 0.19f), "The biggest bag you will find. Army issue, and it shows.");

            BuildSurvivalItems(c, fresh, Food, Mod, new[] { bat, wrench, crowbar, machete }, new[] { fists, bat, wrench, crowbar, machete, flashlight, glock, revolver, deagle, uzi, ak, shotgun });

            // ---------------------------------------------------------------- database
            c.db = Asset<ItemDatabase>(Root, "ItemDatabase", true);
            c.db.items = new List<ItemDefinition>(c.items.Values);
            c.db.fists = fists;

            // ---------------------------------------------------------------- loot tables
            // Rework 2 (survival): every table has a tier (the condition of what is found in it), medicine and guns are
            // concentrated where they belong (clinic, police, army), fuel is scarcer, and blueprints sit in sheds,
            // workshops, police and army stores. The rule changes are listed in the vault note "Rework 2 - Survival rules".
            LootTable T(string id, LootTier tier, params (string item, float w, int min, int max)[] entries)
            {
                var t = Asset<LootTable>($"{Root}/Loot", id, true);
                if (fresh || t.entries.Count == 0)
                {
                    t.tier = tier;
                    t.entries = new List<LootTable.Entry>();
                    foreach (var e in entries)
                    {
                        if (!c.items.TryGetValue(e.item, out var def)) { Debug.LogWarning("Unknown loot item " + e.item); continue; }
                        t.entries.Add(new LootTable.Entry { item = def, weight = e.w, minAmount = e.min, maxAmount = e.max });
                    }
                }
                c.loot[id] = t;
                return t;
            }
            // homes: food, a bit of first aid, tools from the shed; a gun is a rare find
            T("lt_house", LootTier.Residential, ("canned_beans", 6, 1, 2), ("canned_soup", 4, 1, 2), ("chips", 5, 1, 2), ("chocolate", 4, 1, 2), ("apple", 3, 1, 3), ("water_bottle", 6, 1, 2),
                ("soda", 4, 1, 2), ("coffee", 1.5f, 1, 1), ("bandage", 4, 1, 2), ("painkillers", 2, 1, 1), ("antiseptic", 1.5f, 1, 1), ("antibiotics", 0.15f, 1, 1), ("baseball_bat", 1.5f, 1, 1), ("wrench", 1, 1, 1), ("crowbar", 0.6f, 1, 1),
                ("revolver", 0.12f, 1, 1), ("ammo_357", 0.8f, 4, 10), ("flashlight", 1.8f, 1, 1), ("glock", 0.08f, 1, 1), ("ammo_9mm", 1.0f, 6, 15), ("duct_tape", 1.5f, 1, 1), ("scrap_metal", 1.5f, 1, 2), ("backpack_daypack", 0.8f, 1, 1),
                ("energy_drink", 1, 1, 1), ("wood_planks", 2.5f, 1, 2), ("nails", 1.5f, 3, 8), ("cloth", 1.5f, 1, 2), ("sleeping_bag", 0.6f, 1, 1), ("fuel_can", 0.3f, 1, 1), ("bp_spiked", 0.25f, 1, 1));
            T("lt_kitchen", LootTier.Residential, ("canned_beans", 6, 1, 2), ("canned_soup", 5, 1, 2), ("chips", 4, 1, 2), ("apple", 4, 1, 3), ("water_bottle", 6, 1, 2), ("soda", 5, 1, 2), ("chocolate", 3, 1, 2), ("energy_drink", 1, 1, 1), ("coffee", 2, 1, 1));
            T("lt_store", LootTier.Commercial, ("flashlight", 0.8f, 1, 1), ("canned_beans", 5, 1, 3), ("canned_soup", 4, 1, 3), ("chips", 6, 1, 3), ("chocolate", 5, 1, 3), ("water_bottle", 7, 1, 3), ("soda", 6, 1, 3), ("energy_drink", 3, 1, 2),
                ("coffee", 2, 1, 2), ("apple", 3, 1, 3), ("painkillers", 1, 1, 1), ("bandage", 1, 1, 2), ("antiseptic", 0.8f, 1, 1), ("backpack_daypack", 0.5f, 1, 1));
            // sheds, DIY and trade counters: melee weapons, materials and the melee blueprints
            T("lt_hardware", LootTier.Industrial, ("flashlight", 2.5f, 1, 1), ("fuel_can", 1.0f, 1, 1), ("engine_parts", 3f, 1, 2), ("wrench", 3, 1, 1), ("crowbar", 3, 1, 1), ("machete", 1.5f, 1, 1), ("baseball_bat", 2, 1, 1), ("duct_tape", 5, 1, 2), ("scrap_metal", 5, 1, 3),
                ("weapon_parts", 1, 1, 1), ("mod_grip", 1, 1, 1), ("mod_nails", 1.5f, 1, 1), ("water_bottle", 1, 1, 1), ("wood_planks", 5, 2, 4), ("nails", 6, 6, 16), ("gunpowder", 1, 1, 2), ("kit_workbench", 0.25f, 1, 1),
                ("sleeping_bag", 0.8f, 1, 1), ("bp_spiked", 0.5f, 1, 1), ("bp_weighted", 0.5f, 1, 1));
            // police stations and patrol cars: handguns, ammunition, gun blueprints
            T("lt_police", LootTier.Emergency, ("flashlight", 2f, 1, 1), ("glock", 3, 1, 1), ("revolver", 2, 1, 1), ("deagle", 0.8f, 1, 1), ("ammo_9mm", 5, 8, 20), ("ammo_357", 2.5f, 4, 12), ("ammo_50ae", 1.5f, 4, 10), ("bandage", 2, 1, 2), ("medkit", 0.7f, 1, 1),
                ("antiseptic", 1, 1, 1), ("antibiotics", 0.4f, 1, 1), ("pump_shotgun", 0.6f, 1, 1), ("ammo_12g", 1.5f, 3, 8), ("weapon_parts", 1, 1, 1), ("mod_reddot", 0.3f, 1, 1), ("mod_extmag", 0.3f, 1, 1), ("gunpowder", 1.5f, 1, 2),
                ("bp_gunmods", 0.4f, 1, 1), ("bp_reloading", 0.3f, 1, 1), ("bp_optics", 0.2f, 1, 1));
            // clinics, the hospital and chemists: the only steady source of real medicine (the trip worth making)
            T("lt_clinic", LootTier.Emergency, ("bandage", 7, 1, 4), ("medkit", 3, 1, 1), ("painkillers", 6, 1, 3), ("antiseptic", 4, 1, 2), ("splint", 2.5f, 1, 1), ("antibiotics", 1.5f, 1, 1), ("antiviral", 0.35f, 1, 1),
                ("water_bottle", 1.5f, 1, 1), ("energy_drink", 1, 1, 1), ("coffee", 1, 1, 1));
            // garages and workshops: what keeps a car going
            T("lt_garage", LootTier.Industrial, ("engine_parts", 7f, 1, 2), ("fuel_can", 2.5f, 1, 1), ("wrench", 2.5f, 1, 1), ("duct_tape", 3, 1, 2), ("scrap_metal", 4, 1, 3), ("crowbar", 1.2f, 1, 1),
                ("flashlight", 1, 1, 1), ("weapon_parts", 0.8f, 1, 1), ("nails", 1.5f, 3, 8), ("water_bottle", 0.6f, 1, 1), ("bp_weighted", 0.3f, 1, 1));
            T("lt_gas", LootTier.Commercial, ("fuel_can", 4f, 1, 1), ("engine_parts", 2f, 1, 1), ("flashlight", 1f, 1, 1), ("chips", 4, 1, 2), ("chocolate", 4, 1, 2), ("soda", 5, 1, 2), ("water_bottle", 4, 1, 2), ("energy_drink", 3, 1, 1),
                ("coffee", 2, 1, 1), ("scrap_metal", 1, 1, 2), ("duct_tape", 1, 1, 1), ("wrench", 1, 1, 1));
            T("lt_farm", LootTier.Residential, ("fuel_can", 1.0f, 1, 1), ("engine_parts", 1f, 1, 1), ("apple", 6, 1, 4), ("canned_beans", 3, 1, 2), ("water_bottle", 3, 1, 2), ("pump_shotgun", 1.2f, 1, 1), ("ammo_12g", 3, 4, 10), ("revolver", 0.4f, 1, 1), ("ammo_357", 1f, 3, 8), ("machete", 1.5f, 1, 1), ("crowbar", 1, 1, 1),
                ("scrap_metal", 3, 1, 3), ("duct_tape", 2, 1, 1), ("backpack_hiking", 0.6f, 1, 1), ("wood_planks", 4, 1, 3), ("nails", 2, 4, 10), ("gunpowder", 1, 1, 1), ("sleeping_bag", 0.5f, 1, 1), ("antiseptic", 0.5f, 1, 1));
            // the army: rifles, real medicine, the best bags and the rarest blueprints
            T("lt_military", LootTier.Military, ("fuel_can", 1.0f, 1, 1), ("flashlight", 1f, 1, 1), ("ak47", 1.5f, 1, 1), ("uzi", 1.5f, 1, 1), ("glock", 1, 1, 1), ("ammo_762", 4, 10, 30), ("ammo_9mm", 3, 10, 25), ("mre", 3, 1, 2), ("water_bottle", 2, 1, 2), ("medkit", 2, 1, 1),
                ("bandage", 2, 1, 2), ("antibiotics", 1, 1, 1), ("antiviral", 0.25f, 1, 1), ("splint", 1, 1, 1), ("weapon_parts", 3, 1, 2), ("mod_reddot", 1, 1, 1), ("mod_compensator", 1, 1, 1), ("mod_suppressor", 0.8f, 1, 1), ("mod_extmag", 1, 1, 1),
                ("rucksack_military", 0.7f, 1, 1), ("gunpowder", 3, 1, 3), ("kit_workshop", 0.2f, 1, 1), ("sleeping_bag", 1, 1, 1), ("bp_suppressor", 0.4f, 1, 1), ("bp_reloading", 0.5f, 1, 1), ("bp_optics", 0.4f, 1, 1));
            T("lt_camp", LootTier.Residential, ("canned_beans", 3, 1, 2), ("water_bottle", 3, 1, 2), ("chocolate", 2, 1, 2), ("baseball_bat", 1, 1, 1), ("machete", 1, 1, 1), ("backpack_hiking", 0.8f, 1, 1), ("bandage", 2, 1, 2),
                ("ammo_12g", 1, 2, 6), ("pump_shotgun", 0.4f, 1, 1), ("duct_tape", 1, 1, 1), ("wood_planks", 2, 1, 2), ("nails", 1.5f, 3, 8), ("sleeping_bag", 2, 1, 1), ("coffee", 1, 1, 1), ("antiseptic", 0.5f, 1, 1));
            T("lt_car", LootTier.Commercial, ("engine_parts", 2.5f, 1, 1), ("fuel_can", 0.8f, 1, 1), ("flashlight", 0.8f, 1, 1), ("chips", 2, 1, 1), ("chocolate", 2, 1, 1), ("water_bottle", 2, 1, 1), ("soda", 2, 1, 1), ("bandage", 1.5f, 1, 1), ("painkillers", 1, 1, 1), ("ammo_9mm", 1, 3, 10), ("wrench", 1, 1, 1),
                ("duct_tape", 1.5f, 1, 1), ("scrap_metal", 1.5f, 1, 2), ("glock", 0.3f, 1, 1), ("nails", 0.8f, 2, 6), ("antiseptic", 0.5f, 1, 1), ("coffee", 0.5f, 1, 1));
            T("lt_zombie", LootTier.Residential, ("bandage", 3, 1, 1), ("chocolate", 2, 1, 1), ("water_bottle", 1.5f, 1, 1), ("ammo_9mm", 2, 3, 8), ("painkillers", 1, 1, 1), ("duct_tape", 1, 1, 1), ("scrap_metal", 1, 1, 1), ("weapon_parts", 0.6f, 1, 1), ("ammo_762", 0.6f, 4, 10), ("gunpowder", 0.4f, 1, 1),
                ("antiseptic", 0.3f, 1, 1));
            // Heulwen (the funfair section) adds these through Resources/RegionLoot: seaside food and the holiday-camp collectibles
            T("lt_resort", LootTier.Commercial, ("stick_of_rock", 4, 1, 2), ("cold_chips", 3, 1, 1), ("soda", 3, 1, 1), ("water_bottle", 2, 1, 1), ("painkillers", 1, 1, 1), ("antiseptic", 0.5f, 1, 1), ("sleeping_bag", 0.5f, 1, 1),
                ("radio_heulwen_1", 1, 1, 1), ("radio_heulwen_2", 1, 1, 1), ("radio_heulwen_3", 1, 1, 1), ("radio_heulwen_4", 1, 1, 1), ("radio_heulwen_5", 1, 1, 1), ("radio_heulwen_6", 1, 1, 1), ("radio_heulwen_7", 1, 1, 1), ("radio_heulwen_8", 1, 1, 1),
                ("badge_dilys", 0.8f, 1, 1), ("badge_emlyn", 0.8f, 1, 1), ("badge_glenys", 0.8f, 1, 1), ("badge_huw", 0.8f, 1, 1), ("badge_megan", 0.8f, 1, 1), ("badge_ieuan", 0.8f, 1, 1));
            BuildRegionLoot(c, fresh);
            BuildWorldRules(fresh);

            // ---------------------------------------------------------------- crafting recipes
            // Progression: hands -> Workbench (tier 1) -> Gunsmith Workshop (tier 2). Edit the assets in
            // Data/Recipes or add new ones (Create > Zombie Survival > Recipe) and drop them into Resources/RecipeBook.
            EnsureFolder("Assets/_Project/Resources");
            var book = Asset<RecipeBook>("Assets/_Project/Resources", "RecipeBook", true);
            var recipes = new List<RecipeDefinition>();
            void R(string id, string output, int amount, StationTier station, RecipeCategory cat, float seconds, params (string item, int n)[] ingredients)
            {
                var r = Asset<RecipeDefinition>($"{Root}/Recipes", id, true);
                if (fresh || r.output == null)
                {
                    r.id = id;
                    r.output = c.items.TryGetValue(output, out var o) ? o : null;
                    if (!r.output) Debug.LogWarning("Recipe output missing: " + output);
                    r.outputAmount = amount; r.station = station; r.category = cat; r.craftSeconds = seconds; r.requiredMastery = 0;
                    r.ingredients = new List<Ingredient>();
                    foreach (var (item, n) in ingredients)
                    {
                        if (!c.items.TryGetValue(item, out var def)) { Debug.LogWarning($"Recipe {id}: unknown ingredient {item}"); continue; }
                        r.ingredients.Add(new Ingredient { item = def, amount = n });
                    }
                    EditorUtility.SetDirty(r);
                }
                recipes.Add(r);
            }
            // tier 0: with your hands
            R("r_bandage", "bandage", 1, StationTier.Hands, RecipeCategory.Medical, 3f, ("cloth", 2));
            R("r_grip", "mod_grip", 1, StationTier.Hands, RecipeCategory.Melee, 4f, ("cloth", 2), ("duct_tape", 1));
            R("r_mod_light", "mod_light", 1, StationTier.Hands, RecipeCategory.Mods, 4f, ("flashlight", 1), ("duct_tape", 1));
            R("r_kit_workbench", "kit_workbench", 1, StationTier.Hands, RecipeCategory.Stations, 8f, ("wood_planks", 4), ("nails", 8));
            R("r_splint", "splint", 1, StationTier.Hands, RecipeCategory.Medical, 6f, ("wood_planks", 1), ("cloth", 2));
            R("r_sleeping_bag", "sleeping_bag", 1, StationTier.Hands, RecipeCategory.Survival, 10f, ("cloth", 6), ("duct_tape", 1));
            // tier 1: workbench
            R("r_medkit", "medkit", 1, StationTier.Workbench, RecipeCategory.Medical, 6f, ("bandage", 2), ("painkillers", 1), ("duct_tape", 1));
            R("r_nails_mod", "mod_nails", 1, StationTier.Workbench, RecipeCategory.Melee, 4f, ("nails", 12));
            R("r_machete", "machete", 1, StationTier.Workbench, RecipeCategory.Melee, 10f, ("scrap_metal", 4), ("duct_tape", 1), ("cloth", 1));
            R("r_engine_parts", "engine_parts", 1, StationTier.Workbench, RecipeCategory.Mods, 8f, ("scrap_metal", 3), ("duct_tape", 1));
            R("r_weapon_parts", "weapon_parts", 1, StationTier.Workbench, RecipeCategory.Mods, 6f, ("scrap_metal", 3), ("duct_tape", 1));
            R("r_kit_workshop", "kit_workshop", 1, StationTier.Workbench, RecipeCategory.Stations, 14f, ("scrap_metal", 6), ("wood_planks", 4), ("duct_tape", 2), ("weapon_parts", 2));
            R("r_serrated", "mod_serrated", 1, StationTier.Workbench, RecipeCategory.Melee, 8f, ("scrap_metal", 3), ("duct_tape", 1));
            R("r_weighted", "mod_weighted", 1, StationTier.Workbench, RecipeCategory.Melee, 8f, ("scrap_metal", 4), ("duct_tape", 1), ("nails", 4));
            // tier 2: gunsmith workshop
            R("r_ammo_9mm", "ammo_9mm", 15, StationTier.Workshop, RecipeCategory.Ammo, 5f, ("gunpowder", 1), ("scrap_metal", 1));
            R("r_ammo_762", "ammo_762", 10, StationTier.Workshop, RecipeCategory.Ammo, 6f, ("gunpowder", 2), ("scrap_metal", 2));
            R("r_ammo_12g", "ammo_12g", 6, StationTier.Workshop, RecipeCategory.Ammo, 5f, ("gunpowder", 1), ("scrap_metal", 1), ("cloth", 1));
            R("r_ammo_357", "ammo_357", 8, StationTier.Workshop, RecipeCategory.Ammo, 5.5f, ("gunpowder", 1), ("scrap_metal", 1));
            R("r_ammo_50ae", "ammo_50ae", 6, StationTier.Workshop, RecipeCategory.Ammo, 6f, ("gunpowder", 2), ("scrap_metal", 2));
            R("r_compensator", "mod_compensator", 1, StationTier.Workshop, RecipeCategory.Mods, 10f, ("scrap_metal", 3), ("weapon_parts", 2));
            R("r_extmag", "mod_extmag", 1, StationTier.Workshop, RecipeCategory.Mods, 10f, ("scrap_metal", 4), ("weapon_parts", 2));
            R("r_suppressor", "mod_suppressor", 1, StationTier.Workshop, RecipeCategory.Mods, 12f, ("scrap_metal", 4), ("weapon_parts", 3), ("duct_tape", 1));
            R("r_reddot", "mod_reddot", 1, StationTier.Workshop, RecipeCategory.Mods, 12f, ("weapon_parts", 3), ("scrap_metal", 2));
            GateRecipes(recipes, fresh);
            FillBlueprints(c, recipes, fresh);
            book.recipes = recipes;
            EditorUtility.SetDirty(book);

            foreach (var i in c.items.Values) EditorUtility.SetDirty(i);
            foreach (var t in c.loot.Values) EditorUtility.SetDirty(t);
            EditorUtility.SetDirty(c.db);
            EditorUtility.SetDirty(c.mastery);
            AssetDatabase.SaveAssets();
            return c;
        }
    }
}
