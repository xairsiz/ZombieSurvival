using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// Rework 2 survival rules (PLR003, master plan SUR3-SUR14): wounds and bandages, the infection timeline,
    /// encumbrance, blueprints and crafting, durability and repair, loot tiers, the conditions registry, sleep and the
    /// corpse run, trades and save compatibility. Each test loads the real scene like GameplayTests and drives the rules
    /// through the calls the game uses; timelines run through PlayerStats.Tick so in-game hours take no real time.
    /// </summary>
    public class SurvivalTests
    {
        GameManager gm;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SurvivalRules.Override(SurvivalPreset.Survivor, DeathRule.CorpseRun);
            LootRules.ResetMultipliers();
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            gm = GameManager.I;
            Assert.IsNotNull(gm, "GameManager missing");
            gm.Mastery.saveToDisk = false;
            gm.Mastery.ResetAll();
            gm.Skills.saveToDisk = false;
            gm.Skills.ResetAll();
            if (DayNightCycle.I) DayNightCycle.I.SetDay(1);
            gm.Stats.GodMode = true;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None)) s.enabled = false;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            SurvivalRules.Override(SurvivalPreset.Survivor, DeathRule.CorpseRun);
            if (gm && gm.Stats) gm.Stats.GodMode = true;
            yield return null;
        }

        ItemStack Give(string id, int amount = 1)
        {
            var def = gm.database.Get(id);
            Assert.IsNotNull(def, "missing item " + id);
            var s = new ItemStack(def, amount) { durability = 1f };
            if (def is WeaponDefinition w && w.IsFirearm) s.ammo = w.magSize;
            Assert.AreEqual(0, gm.Inventory.TryAdd(s), "no room for " + id);
            for (int i = gm.Inventory.Capacity - 1; i >= 0; i--)
                if (gm.Inventory.Get(i)?.def == def) return gm.Inventory.Get(i);
            Assert.Fail("item not found in inventory after adding");
            return null;
        }

        void ClearInventory()
        {
            gm.Weapons.Equip(-1);
            gm.Inventory.TakeAll();
            gm.Inventory.NotifyChanged();
        }

        GameObject BenchHere(StationTier tier)
        {
            var go = new GameObject("TestBench");
            go.transform.position = gm.Player.transform.position;
            var st = go.AddComponent<CraftingStation>();
            st.tier = tier;
            st.stationName = tier == StationTier.Workshop ? "Gunsmith Workshop" : "Workbench";
            return go;
        }

        /// <summary>Somewhere on the navmesh with no crafting station in reach.</summary>
        void StandAwayFromBenches()
        {
            var spots = new List<Transform>();
            if (gm.StreetSpawn) spots.Add(gm.StreetSpawn);
            if (gm.spawnPoints != null) spots.AddRange(gm.spawnPoints.Where(t => t));
            if (gm.firstSpawn) spots.Add(gm.firstSpawn);
            foreach (var t in spots)
            {
                gm.Player.Teleport(t.position, t.eulerAngles.y);
                if (CraftingStation.BestTierNear(t.position, out _) == StationTier.Hands) return;
            }
            Assert.Fail("no spot away from crafting stations");
        }

        RecipeDefinition Recipe(string id)
        {
            var r = CraftingSystem.I.Recipes.FirstOrDefault(x => x && x.id == id);
            Assert.IsNotNull(r, "missing recipe " + id);
            return r;
        }

        // ------------------------------------------------------------------ wounds and bleeding
        [UnityTest]
        public IEnumerator Bleeding_LacerationBleedsAtItsRate_AndABandageStopsIt()
        {
            var s = gm.Stats;
            s.ResetStats();
            s.GodMode = false;
            s.hunger = s.thirst = 100f;
            s.health = 90f;
            var w = s.AddWound(WoundType.Laceration, BodyRegion.LeftArm, false);
            Assert.IsTrue(s.Bleeding, "a deep cut bleeds");
            Conditions.Refresh(s);
            Assert.AreEqual(1, Conditions.Severity(Conditions.Bleeding), "one bleeding wound is level 1");
            float h0 = s.health;
            s.Tick(10f, 0f, false);
            Assert.AreEqual(1.2f, h0 - s.health, 0.05f, "a laceration bleeds 0.12 HP a second (7.2 a minute)");

            // the live loop bleeds at the same rate
            float h1 = s.health, t0 = Time.time;
            yield return new WaitForSeconds(1.5f);
            float secs = Time.time - t0;
            Assert.AreEqual(0.12f * secs, h1 - s.health, 0.06f, $"live bleeding over {secs:0.00} s");

            // a bandage, used the way the player does (with its first-person use time)
            var bandage = Give("bandage");
            Assert.AreEqual(3.0f, ((ConsumableDefinition)bandage.def).UseTime, 0.01f, "bandaging takes 3 s");
            ItemActions.Use(gm.Inventory.IndexOf(bandage));
            float t1 = Time.time;
            while (ItemUser.Local && ItemUser.Local.Busy && Time.time - t1 < 8f) yield return null;
            Assert.IsFalse(s.Bleeding, "the bandage should stop the bleeding");
            Assert.IsTrue(w.dressed, "the cut is dressed");
            Conditions.Refresh(s);
            Assert.AreEqual(0, Conditions.Severity(Conditions.Bleeding));
            float h2 = s.health;
            s.Tick(10f, 0f, false);
            Assert.GreaterOrEqual(s.health, h2, "no blood loss once it is dressed");

            // a scratch stops by itself after a minute; a dressed cut heals over in-game hours
            var sc = s.AddWound(WoundType.Scratch, BodyRegion.RightArm, false);
            s.Tick(61f, 0f, false);
            Assert.IsFalse(sc.bleeding, "a scratch stops bleeding on its own");
            s.Tick(0f, 25f, false);
            Assert.IsFalse(s.Wounds.Contains(w), "a dressed laceration heals within 24 in-game hours");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ZombieHits_LeaveScratchesCutsAndBites_InTheRightShares()
        {
            var s = gm.Stats;
            ClearInventory();
            s.ResetStats();
            s.GodMode = false;
            Assert.IsTrue(NavMesh.SamplePosition(gm.Player.transform.position + gm.Player.transform.forward * 3f, out var hit, 6f, NavMesh.AllAreas));
            var z = Zombie.Spawn(ZombieVariant.Walker, hit.position, Quaternion.identity, null);
            Assert.IsNotNull(z);
            yield return null;
            // the wound table itself: bite under 10%, laceration to 45%, scratch above
            Assert.AreEqual(WoundType.Bite, PlayerStats.WoundForRoll(0f));
            Assert.AreEqual(WoundType.Bite, PlayerStats.WoundForRoll(0.0999f));
            Assert.AreEqual(WoundType.Laceration, PlayerStats.WoundForRoll(0.10f));
            Assert.AreEqual(WoundType.Laceration, PlayerStats.WoundForRoll(0.449f));
            Assert.AreEqual(WoundType.Scratch, PlayerStats.WoundForRoll(0.45f));
            Assert.AreEqual(WoundType.Scratch, PlayerStats.WoundForRoll(0.9999f));

            // and the dice through real hits: the body's own stream, seeded, so nothing else drawing random numbers in
            // between (zombie AI, audio) can tilt the shares
            PlayerStats.SeedInjuryRolls(2026);
            const int hits = 1000;
            int scratch = 0, cut = 0, bite = 0;
            for (int i = 0; i < hits; i++)
            {
                int before = s.Wounds.Count;
                s.health = 100f;
                s.TakeDamage(0.01f, z.transform.position, 1f);          // every hit breaks the skin at bleedChance 1
                Assert.AreEqual(HurtSource.Zombie, s.LastHurtSource, "a hit from a zombie's position is a zombie hit");
                if (s.Wounds.Count == before) continue;
                var w = s.Wounds[s.Wounds.Count - 1];
                if (w.type == WoundType.Scratch) scratch++; else if (w.type == WoundType.Laceration) cut++; else if (w.type == WoundType.Bite) bite++;
            }
            Debug.Log($"[Test] {hits} zombie hits: {scratch} scratches, {cut} cuts, {bite} bites");
            Assert.AreEqual(hits, scratch + cut + bite);
            Assert.AreEqual(SurvivalRules.BiteShare, bite / (float)hits, 0.03f, "bites (10%)");
            Assert.AreEqual(SurvivalRules.LacerationShare, cut / (float)hits, 0.03f, "lacerations (35%)");
            Assert.IsTrue(s.Infected, "with bites among them, the infection has started");
            z.Despawn();
            s.ResetStats();

            // a hit that doesn't come from a zombie (a hard landing) breaks a leg instead
            s.TakeDamage(25f, gm.Player.transform.position + Vector3.down, 0f);
            Assert.AreEqual(HurtSource.Fall, s.LastHurtSource);
            Assert.IsTrue(s.HasFracture(true), "a hard landing (25 damage) always breaks a leg");
            Assert.IsFalse(s.CanSprint, "no sprinting on a broken leg");
            Assert.IsFalse(s.CanJump, "no jumping either");
            float pain = s.PainLevel >= 4 ? 0.9f : s.PainLevel >= 3 ? 0.95f : 1f;
            Assert.AreEqual(SurvivalRules.LegFractureMove * pain, s.MoveSpeedMultiplier, 0.01f, "walking at 70% (and pain)");
            var splint = Give("splint");
            s.Consume((ConsumableDefinition)splint.def);
            pain = s.PainLevel >= 4 ? 0.9f : s.PainLevel >= 3 ? 0.95f : 1f;
            Assert.AreEqual(SurvivalRules.SplintedLegMove * pain, s.MoveSpeedMultiplier, 0.01f, "a splint gets you walking better");
            s.Tick(0f, 25f, false);
            Assert.IsFalse(s.HasFracture(true), "a splinted fracture knits in about a day");

            // a cut on the leg costs sprint speed
            s.AddWound(WoundType.Laceration, BodyRegion.LeftLeg, false);
            Assert.AreEqual(SurvivalRules.LegWoundSprint, s.SprintSpeedMultiplier, 0.001f, "-10% sprint per leg wound");
            yield return null;
        }

        // ------------------------------------------------------------------ the zombie infection
        [UnityTest]
        public IEnumerator Infection_BiteFollowsItsTimeline_AndTheBodyRises()
        {
            var s = gm.Stats;
            s.ResetStats();
            s.GodMode = false;
            s.AddWound(WoundType.Bite, BodyRegion.RightArm, true);
            Assert.IsTrue(s.Infected, "a bite always carries the infection");
            Assert.That(s.InfectionLifespanHours, Is.InRange(48f, 72f), "two to three in-game days");
            s.bleeding = false;
            Give("water_bottle");

            void StepTo(float progress)
            {
                int guard = 0;
                while (s.InfectionProgress < progress && !s.IsDead && guard++ < 2000)
                {
                    s.hunger = s.thirst = 100f;
                    s.Tick(0f, 0.25f, false);
                }
            }
            StepTo(0.24f);
            Conditions.Refresh(s);
            Assert.AreEqual(0, Conditions.Severity(Conditions.Sick), "no symptoms in the first quarter");
            // the age when the first symptom shows, read on the tick it shows (a quarter-hour step). Reading it after
            // stepping on to 26% added 1% of the lifespan: a 72-hour infection read 18.7 h and failed about one run
            // in fifteen (18.5 h, integration, 2026-12-01).
            int steps = 0;
            Conditions.Refresh(s);
            while (Conditions.Severity(Conditions.Sick) < 1 && !s.IsDead && steps++ < 400)
            {
                s.hunger = s.thirst = 100f;
                s.Tick(0f, 0.25f, false);
                Conditions.Refresh(s);
            }
            Assert.AreEqual(1, Conditions.Severity(Conditions.Sick), "queasy from 25%");
            Assert.That(s.InfectionProgress, Is.InRange(0.25f, 0.26f), "the first symptom shows at a quarter of the lifespan");
            Assert.That(s.InfectionAgeHours, Is.InRange(12f, 18f + 0.3f), "the first symptom shows 12-18 in-game hours after the bite");
            StepTo(0.51f);
            Conditions.Refresh(s);
            Assert.AreEqual(2, Conditions.Severity(Conditions.Sick), "nauseous from 50%");
            Assert.AreEqual(90f, s.HealthCap, 0.01f);

            // the antiviral holds it for twelve hours, and never says whether it did
            float p = s.InfectionProgress;
            s.Consume(gm.database.Get<ConsumableDefinition>("antiviral"));
            for (int i = 0; i < 40; i++) s.Tick(0f, 0.25f, false);
            Assert.AreEqual(p, s.InfectionProgress, 0.0001f, "paused for 12 in-game hours");

            StepTo(0.76f);
            s.health = 100f;
            s.Tick(80f, 0f, false);
            Assert.LessOrEqual(s.health, 70.01f, "feverish: health held at 70%");
            StepTo(0.91f);
            Conditions.Refresh(s);
            Assert.AreEqual(4, Conditions.Severity(Conditions.Sick));
            Assert.AreEqual(40f, s.HealthCap, 0.01f);

            int deaths = gm.Deaths;
            float scheduled = s.InfectionLifespanHours;
            StepTo(1.01f);
            Assert.IsTrue(s.IsDead, "the infection kills at the end of its lifespan");
            Assert.AreEqual(scheduled, s.InfectionAgeHours, 0.26f, "on the scheduled hour");
            Assert.IsTrue(s.Turned, "and the body will rise");
            Assert.AreEqual(PlayerStats.InfectionDeathCause, s.CauseOfDeath);
            Assert.AreEqual(deaths + 1, gm.Deaths);
            Assert.IsNotNull(gm.LastStash, "corpse run: your things are in one bag where you fell");
            Assert.Greater(gm.LastStash.items.Count, 0);
            Assert.AreEqual(0, gm.Inventory.Count(gm.database.Get("water_bottle")));
            gm.Respawn();
            Assert.IsFalse(s.IsDead);
            Assert.IsFalse(s.Infected, "a new body is clean");
            Assert.AreEqual(SurvivalRules.RespawnHealth, s.health, 0.01f, "you wake weak (60 HP)");
            Assert.LessOrEqual(s.hunger, SurvivalRules.RespawnNeedsMax);
            yield return null;
        }

        // ------------------------------------------------------------------ encumbrance
        [UnityTest]
        public IEnumerator Encumbrance_WeightDrainsStamina_SlowsAndStopsPickups()
        {
            var s = gm.Stats;
            var inv = gm.Inventory;
            var pc = gm.Player;
            s.ResetStats();
            ClearInventory();
            yield return null;
            yield return null;
            Assert.AreEqual(0, s.LoadLevel);
            Assert.AreEqual(s.maxStamina, s.StaminaCap, 0.01f, "an empty pack costs no stamina");
            float free = pc.SpeedLimit;
            Assert.Greater(free, 1f, "the controller reports its walking speed");

            var planks = gm.database.Get("wood_planks");
            Assert.AreEqual(2f, planks.Weight, 0.001f);
            void Add(int n) => Assert.AreEqual(0, inv.TryAdd(new ItemStack(planks, n)));

            Add(12);                                   // 24 kg
            yield return null;
            yield return null;
            Assert.AreEqual(24f, s.CarriedWeight, 0.01f);
            Assert.AreEqual(1, s.LoadLevel, "over 20 kg");
            Assert.AreEqual(s.maxStamina * (1f - 0.0175f * 16f), s.StaminaCap, 0.05f, "1.75% stamina for every kg over 8");
            Assert.IsTrue(s.CanSprint, "24 kg can still sprint");
            Assert.AreEqual(free, pc.SpeedLimit, 0.05f, "and walks at full speed");

            Add(4);                                    // 32 kg
            yield return null;
            yield return null;
            Assert.AreEqual(2, s.LoadLevel);
            Assert.IsFalse(s.CanSprint, "over 30 kg: no sprinting");

            Add(5);                                    // 42 kg
            yield return null;
            yield return null;
            Assert.AreEqual(3, s.LoadLevel);
            Assert.AreEqual(free * SurvivalRules.SlowMove, pc.SpeedLimit, 0.05f, "over 40 kg: walking at 85%");
            Conditions.Refresh(s);
            Assert.AreEqual(3, Conditions.Severity(Conditions.Encumbered));

            Add(4);                                    // 50 kg
            yield return null;
            Assert.AreEqual(4, s.LoadLevel);
            Assert.AreEqual(s.maxStamina * SurvivalRules.LoadStaminaFloor, s.StaminaCap, 0.05f, "never below 30% stamina");
            var water = gm.database.Get("water_bottle");
            var pickup = WorldItem.Spawn(new ItemStack(water, 1), pc.transform.position + pc.transform.forward, Quaternion.identity);
            pickup.Interact(gm.Interactor);
            Assert.AreEqual(0, inv.Count(water), "at 50 kg nothing more is picked up");
            Assert.IsTrue(pickup, "the item stays on the ground");
            Object.Destroy(pickup.gameObject);

            ClearInventory();
            yield return null;
            yield return null;
            Assert.AreEqual(0, s.LoadLevel);
            Assert.AreEqual(free, pc.SpeedLimit, 0.05f, "back to full speed once it is dropped");
        }

        // ------------------------------------------------------------------ blueprints and crafting
        [UnityTest]
        public IEnumerator Blueprint_TeachesItsRecipe_AndTheBenchCraftsIt()
        {
            var cs = CraftingSystem.I;
            var inv = gm.Inventory;
            var nailBat = Recipe("r_nails_mod");
            Assert.IsTrue(nailBat.needsBlueprint, "the nail bat is a found blueprint now");
            var bench = BenchHere(StationTier.Workbench);
            yield return null;
            var nails = Give("nails", 12);
            StringAssert.Contains("blueprint", cs.Blocker(nailBat));
            Assert.IsFalse(cs.Begin(nailBat), "can't craft it without the blueprint");

            var bp = Give("bp_spiked");
            ItemActions.Use(inv.IndexOf(bp));
            Assert.AreEqual(0, inv.Count(gm.database.Get("bp_spiked")), "a read blueprint is used up");
            Assert.IsTrue(gm.Skills.KnowsBlueprintFor(nailBat));
            Assert.IsTrue(gm.Skills.KnowsBlueprintFor(Recipe("r_serrated")), "the same pages teach the serrated edge");
            Assert.IsNull(cs.Blocker(nailBat), "learned, at a workbench, with the nails");

            int xp0 = gm.Skills.PracticeXp(PracticeSkill.Carpentry);
            Assert.IsTrue(cs.Begin(nailBat));
            Assert.AreEqual(0, inv.Count(nails.def), "ingredients go in when the work starts");
            float t0 = Time.time;
            while (cs.Active && Time.time - t0 < nailBat.craftSeconds + 3f) yield return null;
            Assert.AreEqual(1, inv.Count(gm.database.Get("mod_nails")), "the nail mod is made");
            Assert.AreEqual(xp0 + nailBat.PracticeXp, gm.Skills.PracticeXp(PracticeSkill.Carpentry), "bench work trains Carpentry");

            // a recipe that needs Gunsmithing 3 stays locked with its blueprint
            var supp = Recipe("r_suppressor");
            gm.Skills.LearnRecipe(supp);
            StringAssert.Contains("Gunsmithing 3", cs.Blocker(supp));

            // knowledge survives death
            gm.Skills.OnDied();
            Assert.IsTrue(gm.Skills.KnowsBlueprintFor(nailBat), "blueprints stay learned after dying");

            // hands recipes need no bench: a splint from a plank and rags
            Object.Destroy(bench);
            yield return null;
            Give("wood_planks", 1);
            Give("cloth", 2);
            var splint = Recipe("r_splint");
            Assert.IsTrue(cs.Begin(splint), cs.Blocker(splint));
            t0 = Time.time;
            while (cs.Active && Time.time - t0 < splint.craftSeconds + 3f) yield return null;
            Assert.AreEqual(1, inv.Count(gm.database.Get("splint")));
        }

        // ------------------------------------------------------------------ durability and repair
        [UnityTest]
        public IEnumerator Durability_FieldAndBenchRepairs_UpgradesAndScrap()
        {
            var inv = gm.Inventory;
            StandAwayFromBenches();
            ClearInventory();
            yield return null;
            var bar = Give("crowbar");
            bar.durability = 0.5f;
            Give("duct_tape", 3);
            Assert.IsTrue(ItemActions.CanRepair(bar, out string why), why);
            ItemActions.Repair(inv.IndexOf(bar));
            Assert.AreEqual(0.70f, bar.durability, 0.001f, "duct tape restores 20%");
            Assert.AreEqual(0.90f, bar.maxDurability, 0.001f, "every repair takes 10 off its best condition");
            ItemActions.Repair(inv.IndexOf(bar));
            Assert.AreEqual(0.80f, bar.durability, 0.001f, "capped by its new best (80%)");
            Assert.AreEqual(2, bar.fieldRepairs);
            bar.durability = 0.5f;
            Assert.IsFalse(ItemActions.CanRepair(bar, out why), "a third field patch is refused");
            StringAssert.Contains("twice", why);
            var bat = Give("baseball_bat");
            bat.durability = 0f;
            Assert.IsFalse(ItemActions.CanRepair(bat, out why));
            StringAssert.Contains("workbench", why, "a broken weapon needs a bench");
            var rev = Give("revolver");
            rev.durability = 0.3f;
            Give("weapon_parts", 1);
            ItemActions.Repair(inv.IndexOf(rev));
            Assert.AreEqual(0.65f, rev.durability, 0.001f, "weapon parts restore 35% to a gun");

            // durability matters: a broken gun does not fire
            var glock = Give("glock");
            glock.durability = 0f;
            int ammo = glock.ammo;
            gm.Weapons.Equip(inv.IndexOf(glock));
            Assert.AreSame(glock, gm.Weapons.EquippedStack);
            yield return new WaitForSeconds(0.6f);
            gm.Weapons.Fire();
            Assert.AreEqual(ammo, glock.ammo, "a broken gun does not fire");
            gm.Weapons.Equip(-1);

            // at a bench: back to its best for scrap
            var bench = BenchHere(StationTier.Workbench);
            yield return null;
            var scrap = gm.database.Get("scrap_metal");
            Give("scrap_metal", 10);
            Assert.AreEqual(2, WeaponCare.BenchCost(bar), "30% missing costs two scrap");
            ItemActions.Repair(inv.IndexOf(bar));
            Assert.AreEqual(0.70f, bar.maxDurability, 0.001f);
            Assert.AreEqual(0.70f, bar.durability, 0.001f, "back to its (lowered) best");
            Assert.AreEqual(0, bar.fieldRepairs, "the bench resets the field patches");
            Assert.AreEqual(8, inv.Count(scrap));
            Assert.AreEqual(10, WeaponCare.BenchCost(bat), "badly worn costs double (5 x 2)");

            // upgrades: mastery 3, 2 scrap and tape; +10% damage, 15% longer life
            Assert.IsFalse(ItemActions.CanUpgrade(bar, out why));
            StringAssert.Contains("mastery 3", why);
            gm.Mastery.SetLevel(bar.Weapon, 3);
            Assert.IsTrue(ItemActions.CanUpgrade(bar, out why), why);
            ItemActions.Upgrade(inv.IndexOf(bar));
            Assert.AreEqual(1, bar.UpgradeTier);
            Assert.AreEqual(1.1f, bar.ModMult(m => m.damageMultiplier), 0.001f);
            StringAssert.EndsWith("+1", bar.DisplayName);
            Assert.AreEqual(1f / 1.15f, WeaponCare.WearMultiplier(bar), 0.001f);
            Assert.IsFalse(ItemActions.CanUpgrade(bar, out why));
            StringAssert.Contains("mastery 5", why);

            // scrap it: half the upgrade's parts back, plus one
            int before = inv.Count(scrap);
            Assert.AreEqual(2, WeaponCare.ScrapReturn(bar));
            ItemActions.Scrap(inv.IndexOf(bar));
            Assert.AreEqual(-1, inv.IndexOf(bar), "the weapon is gone");
            Assert.AreEqual(before + 2, inv.Count(scrap));
            Object.Destroy(bench);
        }

        // ------------------------------------------------------------------ loot
        [UnityTest]
        public IEnumerator Loot_TiersByPlace_MakeTheTripWorthIt()
        {
            yield return null;
            var tables = new Dictionary<string, LootTable>();
            foreach (var c in Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None))
                if (c.table && !tables.ContainsKey(c.table.name)) tables[c.table.name] = c.table;
            foreach (var id in new[] { "lt_house", "lt_police", "lt_clinic", "lt_military", "lt_hardware" })
                Assert.IsTrue(tables.ContainsKey(id), "no container uses " + id);
            var house = tables["lt_house"]; var police = tables["lt_police"]; var clinic = tables["lt_clinic"]; var mil = tables["lt_military"];
            Assert.AreEqual(LootTier.Residential, house.tier);
            Assert.AreEqual(LootTier.Emergency, police.tier);
            Assert.AreEqual(LootTier.Military, mil.tier);
            float Guns(LootTable t) => gm.database.items.OfType<WeaponDefinition>().Where(w => w.IsFirearm).Sum(w => t.ChanceOf(w));
            Debug.Log($"[Test] firearm chance per roll: house {Guns(house):P2}, police {Guns(police):P1}, army {Guns(mil):P1}");
            Assert.Less(Guns(house), 0.005f, "a pistol in about one house in 40");
            Assert.Greater(Guns(police), Guns(house) * 20f, "guns are a police find");
            Assert.Greater(Guns(mil), Guns(house) * 10f);
            Assert.AreEqual(0f, house.ChanceOf(gm.database.Get("ak47")), "no rifles in houses");
            var antibiotics = gm.database.Get("antibiotics");
            var antiviral = gm.database.Get("antiviral");
            Assert.Greater(clinic.ChanceOf(antibiotics), house.ChanceOf(antibiotics) * 5f, "real medicine is at the clinic");
            Assert.AreEqual(0f, house.ChanceOf(antiviral));
            Assert.Greater(clinic.ChanceOf(antiviral), 0f, "the antiviral is a hospital or army find");
            Assert.Greater(mil.ChanceOf(antiviral), 0f);

            // homes never restock; shops and stations do, after a week
            Assert.IsFalse(LootRules.Restocks(LootTier.Residential));
            Assert.IsTrue(LootRules.Restocks(LootTier.Commercial));
            Assert.AreEqual(7f * 24f * SurvivalRules.RealSecondsPerHour, LootRules.RestockSeconds, 1f);

            // condition 10-90% (10% perfect); a found gun's magazine a quarter full on average, full 5% of the time
            Random.InitState(1234);
            var ak = new LootTable.Entry { item = gm.database.Get("ak47") };
            float cond = 0f, fill = 0f;
            int full = 0;
            const int n = 4000;
            for (int i = 0; i < n; i++)
            {
                var a = LootTable.CreateStack(ak, LootTier.Military);
                cond += a.durability;
                fill += a.ammo / (float)a.MagSize;
                if (a.ammo >= a.MagSize) full++;
            }
            Debug.Log($"[Test] found AK: condition {cond / n:0.00}, magazine {fill * 100f / n:0.0}% full on average, full {full * 100f / n:0.0}%");
            Assert.AreEqual(0.55f, cond / n, 0.02f);
            Assert.AreEqual(0.25f, fill / n, 0.02f, "a quarter of a magazine on average");
            Assert.AreEqual(0.05f, full / (float)n, 0.015f, "a full magazine 5% of the time");

            // the funfair adds its own finds
            var rl = RegionLoot.Instance;
            Assert.IsNotNull(rl, "Resources/RegionLoot missing");
            var heulwen = gm.regions.FirstOrDefault(r => r && r.regionName == "Heulwen Pleasure Beach");
            Assert.IsNotNull(heulwen, "the funfair region is on the map");
            var rule = rl.RuleAt(heulwen.transform.position);
            Assert.IsNotNull(rule, "Heulwen has its own loot");
            Assert.AreEqual(8, rule.table.entries.Count(e => e.item is NoteDefinition nd && nd.collection == "Radio Heulwen"));
            Assert.AreEqual(6, rule.table.entries.Count(e => e.item is NoteDefinition nd && nd.collection == "Camp badges"));
            var woodfield = gm.regions.FirstOrDefault(r => r && r.regionName == "Woodfield Street");
            if (woodfield) Assert.IsNull(rl.RuleAt(woodfield.transform.position), "Morriston has none");
        }

        // ------------------------------------------------------------------ the conditions registry
        [UnityTest]
        public IEnumerator Conditions_ReportLevelsLabelsAndIcons_WithoutFlicker()
        {
            var s = gm.Stats;
            ClearInventory();
            s.ResetStats();
            s.hunger = s.thirst = 100f; s.health = 100f;
            Conditions.Refresh(s);
            Assert.AreEqual(0, Conditions.Severity(Conditions.Hunger));
            s.hunger = 84f; Conditions.Refresh(s);
            Assert.AreEqual(1, Conditions.Severity(Conditions.Hunger), "need 15: level 1");
            s.hunger = 74f; Conditions.Refresh(s);
            Assert.AreEqual(2, Conditions.Severity(Conditions.Hunger), "need 25: level 2");
            s.hunger = 76f; Conditions.Refresh(s);
            Assert.AreEqual(2, Conditions.Severity(Conditions.Hunger), "no flicker just above the threshold");
            s.hunger = 78f; Conditions.Refresh(s);
            Assert.AreEqual(1, Conditions.Severity(Conditions.Hunger), "drops once clearly above it");
            s.thirst = 25f; Conditions.Refresh(s);
            Assert.AreEqual(3, Conditions.Severity(Conditions.Thirst), "thirst need 75: level 3");
            Assert.AreEqual(Conditions.Thirst, Conditions.Active[0].id, "worst first");
            Assert.AreEqual(0, Conditions.Severity(Conditions.Fatigue), "no tiredness outside Hardcore");

            // a big meal: well fed, a positive condition, listed after the bad ones
            s.hunger = 70f;
            s.Consume(gm.database.Get<ConsumableDefinition>("mre"));
            Assert.IsTrue(s.WellFed);
            Assert.AreEqual(1, Conditions.Severity(Conditions.WellFed));
            Assert.IsTrue(Conditions.Active[Conditions.Active.Count - 1].positive);

            s.AddWound(WoundType.Fracture, BodyRegion.LeftLeg, false);
            s.AddWound(WoundType.Laceration, BodyRegion.Head, false);
            Conditions.Refresh(s);
            Assert.AreEqual(3, Conditions.Severity(Conditions.Fracture));
            Assert.AreEqual(4, Conditions.Severity(Conditions.Bleeding), "a bleeding neck is level 4 at once");
            Assert.Greater(Conditions.Severity(Conditions.Pain), 0);

            // every active condition carries words and a glyph id, with no emoji anywhere
            foreach (var c in Conditions.Active)
            {
                Assert.IsFalse(string.IsNullOrEmpty(c.label), c.id + " label");
                Assert.IsFalse(string.IsNullOrEmpty(c.tooltip), c.id + " tooltip");
                Assert.IsFalse(string.IsNullOrEmpty(c.icon), c.id + " icon");
            }
            foreach (var id in Conditions.AllIds)
                for (int l = 1; l <= 4; l++)
                    foreach (var text in new[] { Conditions.Label(id, l), Conditions.Tooltip(id, l) })
                        foreach (char ch in text)
                            Assert.IsFalse(char.IsSurrogate(ch) || (ch >= 0x2600 && ch <= 0x27BF), $"{id}: no emoji in \"{text}\"");

            // Hardcore turns tiredness on
            SurvivalRules.Override(SurvivalPreset.Hardcore, DeathRule.OneLife);
            s.fatigue = 75f;
            Conditions.Refresh(s);
            Assert.AreEqual(2, Conditions.Severity(Conditions.Fatigue), "Hardcore: weary at 70");
            yield return null;
        }

        // ------------------------------------------------------------------ sleep and the corpse run
        [UnityTest]
        public IEnumerator Sleep_SkipsTheNight_AndYouWakeThereAfterDying()
        {
            var s = gm.Stats;
            var inv = gm.Inventory;
            s.ResetStats();
            ClearInventory();
            StandAwayFromBenches();
            var clock = DayNightCycle.I;
            Assert.IsNotNull(clock);
            var bag = Give("sleeping_bag");
            clock.SetHour(12f);
            yield return null;
            StringAssert.Contains("not tired", s.WhyCantSleep(), "no sleeping at noon");

            clock.SetHour(22f);
            int day = clock.Day;
            yield return null;
            float hunger = s.hunger;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            Assert.IsNull(s.WhyCantSleep());
            ItemActions.Use(inv.IndexOf(bag));
            Assert.AreEqual(day + 1, clock.Day, "slept past midnight");
            Assert.AreEqual(6f, clock.Hour, 0.1f, "woke at dawn");
            Assert.AreEqual(hunger - SurvivalRules.HungerPerHour * SurvivalRules.SleepHungerMult * 8f, s.hunger, 0.6f, "hunger at half rate asleep");
            Assert.AreEqual(1, inv.Count(bag.def), "the sleeping bag is kept");
            Assert.IsTrue(s.LastRest.set);
            Vector3 rest = s.LastRest.position;

            // no sleep with the dead close by (on a quiet night: under RC4 day 2 is the first horde night)
            int quiet = clock.Day;
            while (Progression.IsHordeDay(quiet)) quiet++;
            clock.SetDay(quiet);
            clock.SetHour(22f);
            yield return null;
            Assert.IsFalse(ZombieDirector.I && ZombieDirector.I.HordeNightActive, "a quiet night");
            Assert.IsTrue(NavMesh.SamplePosition(gm.Player.transform.position + gm.Player.transform.forward * 8f, out var hit, 6f, NavMesh.AllAreas));
            var z1 = Zombie.Spawn(ZombieVariant.Walker, hit.position, Quaternion.identity, null);
            yield return null;
            StringAssert.Contains("close", s.WhyCantSleep());
            z1.Despawn();

            // die somewhere else: the gear stays in one bag there, and you wake where you slept
            gm.Player.Teleport(gm.firstSpawn.position, 0f);
            yield return null;
            Give("water_bottle");
            s.GodMode = false;
            s.TakeDamage(500f, gm.Player.transform.position + Vector3.forward * 2f, 0f);
            Assert.IsTrue(s.IsDead);
            var stash = gm.LastStash;
            Assert.IsNotNull(stash);
            Assert.Less(Vector3.Distance(stash.transform.position, gm.firstSpawn.position), 3f, "the bag lies where you fell");
            Assert.IsTrue(stash.items.Any(x => x.def == bag.def), "the sleeping bag is in it");
            Assert.AreEqual(0, inv.Count(bag.def));
            gm.Respawn();
            Assert.Less(Vector3.Distance(gm.Player.transform.position, rest), 2f, "you wake where you last slept");
            Assert.Less(stash.AgeHours, SurvivalRules.BodyPersistHours, "the body is still there");
        }

        // ------------------------------------------------------------------ trades and saves
        [UnityTest]
        public IEnumerator Trades_GrowByUse_NeverLostOnDeath_AndOldSavesMigrate()
        {
            var sk = gm.Skills;
            var s = gm.Stats;
            yield return null;
            // searching pays 1 XP, the first time only
            var box = Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None)
                .Where(c => !(c is CorpseLoot) && !(c is DeathStash) && c.table && !c.Searched).OrderBy(c => c.name).ThenBy(c => c.transform.position.x).First();
            int xp0 = sk.Xp;
            box.Generate();
            Assert.AreEqual(xp0 + Progression.SearchXp, sk.Xp);
            Assert.AreEqual(1, Progression.SearchXp);

            // treating a wound trains First Aid; a level makes it quicker and medicine stronger
            s.ResetStats();
            s.AddWound(WoundType.Laceration, BodyRegion.LeftArm, false);
            var bandage = gm.database.Get<ConsumableDefinition>("bandage");
            s.Consume(bandage);
            Assert.Greater(sk.PracticeXp(PracticeSkill.FirstAid), 0, "dressing a wound trains First Aid");
            sk.Practice(PracticeSkill.FirstAid, 100);
            Assert.AreEqual(1, sk.PracticeLevel(PracticeSkill.FirstAid));
            Assert.AreEqual(2.7f, bandage.UseTime, 0.01f, "0.3 s quicker a level");
            Assert.AreEqual(1.1f, sk.HealMultiplier, 0.001f, "medicine heals 10% more a level");

            // Gunsmithing 2: an extra round a batch; Mechanics 2: one engine part fewer
            sk.Practice(PracticeSkill.Gunsmithing, 350);
            Assert.AreEqual(2, sk.PracticeLevel(PracticeSkill.Gunsmithing));
            Assert.AreEqual(1, sk.AmmoBonus);
            sk.Practice(PracticeSkill.Mechanics, 350);
            Assert.AreEqual(1, sk.CarPartsDiscount);
            Assert.AreEqual(PracticeSkill.Gunsmithing, PlayerSkills.TradeOf(Recipe("r_ammo_9mm")));
            Assert.AreEqual(PracticeSkill.Carpentry, PlayerSkills.TradeOf(Recipe("r_machete")));
            Assert.AreEqual(PracticeSkill.FirstAid, PlayerSkills.TradeOf(Recipe("r_splint")));
            Assert.AreEqual(PracticeSkill.Mechanics, PlayerSkills.TradeOf(Recipe("r_engine_parts")));

            // dying costs a quarter of the level progress, never a trade or mastery
            int fa = sk.PracticeXp(PracticeSkill.FirstAid);
            var bat = gm.database.Get<WeaponDefinition>("baseball_bat");
            gm.Mastery.AddXp(bat, 400, "Test");
            int mastery = gm.Mastery.GetXp(bat);
            s.GodMode = false;
            s.TakeDamage(500f, gm.Player.transform.position + Vector3.forward * 2f, 0f);
            Assert.IsTrue(s.IsDead);
            Assert.AreEqual(fa, sk.PracticeXp(PracticeSkill.FirstAid), "trades are never lost");
            Assert.AreEqual(mastery, gm.Mastery.GetXp(bat), "mastery is never lost");
            gm.Respawn();

            // a remaster skills.json (version 1) still loads; a retired perk's ranks come back as points
            const string v1 = "{\"level\":4,\"xp\":37,\"points\":2,\"ranks\":[{\"id\":\"Camel\",\"rank\":2},{\"id\":\"Tinkerer\",\"rank\":3}]}";
            Assert.IsTrue(sk.LoadFromText(v1));
            Assert.AreEqual(4, sk.Level);
            Assert.AreEqual(5, sk.Points, "2 unspent + 3 from Tinkerer");
            Assert.AreEqual(2, sk.Rank(SkillId.Camel));
            Assert.AreEqual(0, sk.Rank(SkillId.Tinkerer));
            Assert.IsNull(PlayerSkills.Def(SkillId.Tinkerer), "Tinkerer is retired");
            Assert.AreEqual(10, PlayerSkills.All.Length, "ten perks");
            Assert.AreEqual(0, sk.PracticeXp(PracticeSkill.FirstAid), "no trades in an old save");
            Assert.AreEqual(0, sk.KnownBlueprints);
            Assert.IsFalse(sk.LoadFromText("{\"version\":99,\"level\":9}"), "a save from a newer build is not loaded");
            Assert.AreEqual(4, sk.Level);

            // crash-proof writes: a torn save falls back to its backup
            string path = Path.Combine(Application.temporaryCachePath, "survival-savefile-test.json");
            foreach (var f in new[] { path, path + ".bak", path + ".tmp" }) if (File.Exists(f)) File.Delete(f);
            SaveFile.WriteText(path, "{\"a\":1}");
            SaveFile.WriteText(path, "{\"a\":2}");
            Assert.IsTrue(File.Exists(path + ".bak"), "the old save is kept as .bak");
            Assert.AreEqual("{\"a\":2}", SaveFile.ReadText(path));
            File.WriteAllText(path, "{\"a\":");
            Assert.AreEqual("{\"a\":1}", SaveFile.ReadText(path), "a torn save loads the backup");
            foreach (var f in new[] { path, path + ".bak", path + ".tmp" }) if (File.Exists(f)) File.Delete(f);
            sk.ResetAll();
        }

        // ------------------------------------------------------------------ the world rules (R27)
        [UnityTest]
        public IEnumerator WorldRules_PresetsSetTheNumbers_AndEverySwitchTurnsItsRuleOff()
        {
            var s = gm.Stats;
            var sk = gm.Skills;
            yield return null;

            // Survivor is the plan's default, read straight from the asset
            var w = WorldRules.Active;
            Assert.AreEqual(SurvivalPreset.Survivor, w.preset);
            Assert.AreEqual(2.5f, SurvivalRules.HungerPerHour, 0.001f);
            Assert.AreEqual(1f, SurvivalRules.InfectChance(WoundType.Bite), 0.001f, "RC13: a bite always infects");
            Assert.AreEqual(72f, SurvivalRules.BodyPersistHours, 0.01f, "RC14: the body stays 3 in-game days");
            Assert.AreEqual(8f, w.stationReach, 0.001f, "RC17: a station's tools reach 8 m");
            Assert.IsFalse(w.houseWaterOn, "RC34 is off (lead decision 14)");
            Assert.IsTrue(Progression.IsHordeDay(2) && Progression.IsHordeDay(6) && !Progression.IsHordeDay(5), "RC4: night 2, then every 4 days");
            Assert.IsTrue(Progression.IsBehemothNight(Progression.HordeNumber(10)) && Progression.IsBehemothNight(Progression.HordeNumber(18)), "the Behemoth on day 10, then every 8");
            Assert.IsFalse(Progression.IsBehemothNight(Progression.HordeNumber(14)));
            var intro = Progression.Plan(1);
            Assert.AreEqual(3, intro.waves);
            Assert.AreEqual(0f, intro.runner + intro.brute + intro.hound + intro.blind + intro.giant, 0.0001f, "the first horde is walkers only");

            // Story: gentler numbers, the body stays, and the bite rule is the plan's
            WorldRules.UseForTests(SurvivalPreset.Story);
            w = WorldRules.Active;
            Assert.AreEqual(0.6f * 2.5f, SurvivalRules.HungerPerHour, 0.001f);
            Assert.AreEqual(0f, SurvivalRules.InfectChance(WoundType.Scratch), 0.001f, "no infection from a scratch in Story");
            Assert.AreEqual(0.10f, SurvivalRules.InfectChance(WoundType.Laceration), 0.001f);
            Assert.AreEqual(1f, SurvivalRules.InfectChance(WoundType.Bite), 0.001f);
            Assert.AreEqual(72f * 1.5f, SurvivalRules.InfectionLifespan.y, 0.01f, "a slower infection");
            Assert.IsTrue(float.IsPositiveInfinity(SurvivalRules.BodyPersistHours), "the body stays for good");
            Assert.AreEqual(DeathRule.CorpseRunKeepHotbar, w.deathRule);
            Assert.IsTrue(Progression.IsHordeDay(3) && Progression.IsHordeDay(8) && !Progression.IsHordeDay(2));
            int xp0 = sk.Xp;
            sk.AddXp(10);
            Assert.AreEqual(xp0 + 15, sk.Xp, "Story: XP x 1.5");

            // Hardcore: hungrier, one life, slower healing, tiredness on
            WorldRules.UseForTests(SurvivalPreset.Hardcore);
            w = WorldRules.Active;
            Assert.AreEqual(1.25f * 3.0f, SurvivalRules.ThirstPerHour, 0.001f);
            Assert.AreEqual(DeathRule.OneLife, w.deathRule);
            Assert.AreEqual(0.5f, SurvivalRules.WoundHealMult, 0.001f);
            Assert.IsTrue(SurvivalRules.FatigueOn);

            // every switch off, one at a time, on Survivor
            WorldRules.UseForTests(SurvivalPreset.Survivor);
            w = WorldRules.Active;

            // the rarity dials per category are world rules too (SUR7)
            var table = Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None).Select(c => c.table)
                .Where(t => t && t.ChanceOf(ItemCategory.Medical) > 0f && t.ChanceOf(ItemCategory.Medical) < 0.9f).OrderBy(t => t.name).First();
            float med = table.ChanceOf(ItemCategory.Medical);
            LootRules.SetMultiplier(ItemCategory.Medical, 0f);
            Assert.AreEqual(0f, table.ChanceOf(ItemCategory.Medical), 1e-5f, "a dial at None takes the category out");
            Assert.AreEqual(0f, w.LootDialFor(ItemCategory.Medical), 1e-5f);
            LootRules.SetMultiplier(ItemCategory.Medical, 3f);
            Assert.Greater(table.ChanceOf(ItemCategory.Medical), med, "Abundant makes it likelier");
            LootRules.ResetMultipliers();
            Assert.AreEqual(med, table.ChanceOf(ItemCategory.Medical), 1e-5f, "back to as authored");
            ClearInventory();
            s.ResetStats();
            var planks = gm.database.Get("wood_planks");
            Assert.AreEqual(0, gm.Inventory.TryAdd(new ItemStack(planks, 21)));      // 42 kg
            Assert.AreEqual(3, s.LoadLevel);
            w.encumbranceOn = false;
            Assert.AreEqual(0, s.LoadLevel, "encumbrance off: weight costs nothing");
            Assert.IsTrue(s.CanSprint);
            Assert.AreEqual(s.maxStamina, s.StaminaCap, 0.01f);
            ClearInventory();

            w.infectionOn = false;
            s.ResetStats();
            s.AddWound(WoundType.Bite, BodyRegion.LeftArm, true);
            Assert.IsFalse(s.Infected, "infection off: a bite is only a wound");
            s.ResetStats();

            w.lootRestockOn = false;
            Assert.IsTrue(LootRules.Restocks(LootTier.Residential), "restock rules off: homes refill again");
            Assert.AreEqual(420f, LootRules.RestockDelay(420f), 0.001f, "on their own authored timers");
            Assert.AreEqual(1f, LootRules.RestockShare, 0.001f);

            var nailBat = Recipe("r_nails_mod");
            Assert.IsFalse(CraftingSystem.HasBlueprint(nailBat));
            w.blueprintGatesOn = false;
            Assert.IsTrue(CraftingSystem.HasBlueprint(nailBat), "blueprint gates off");
            var supp = Recipe("r_suppressor");
            Assert.IsFalse(CraftingSystem.HasSkill(supp));
            w.tradeGatesOn = false;
            Assert.IsTrue(CraftingSystem.HasSkill(supp), "trade gates off");

            var bat = Give("baseball_bat");
            w.upgradesOn = false;
            StringAssert.Contains("switched off", WeaponCare.UpgradeBlocker(bat, out _, out _));

            w.tradesOn = false;
            int fa = sk.PracticeXp(PracticeSkill.FirstAid);
            sk.Practice(PracticeSkill.FirstAid, 50);
            Assert.AreEqual(fa, sk.PracticeXp(PracticeSkill.FirstAid), "trades off: no practice XP");

            w.searchXp = 3;
            Assert.AreEqual(3, Progression.SearchXp, "search XP is a world rule");

            w.newHordeCalendar = false;
            Assert.IsTrue(Progression.IsHordeDay(5) && Progression.IsHordeDay(10) && !Progression.IsHordeDay(2), "the remaster's calendar: every 5th day");
            Assert.AreEqual(2, Progression.HordeNumber(10));
            Assert.AreEqual(3, Progression.DaysToHorde(7));
            Assert.IsFalse(Progression.Plan(1).boss);
            Assert.IsTrue(Progression.Plan(2).boss, "a boss every second horde");

            ClearInventory();
            WorldRules.UseForTests(SurvivalPreset.Survivor);
            Assert.IsTrue(WorldRules.Active.encumbranceOn && WorldRules.Active.infectionOn && WorldRules.Active.newHordeCalendar, "fresh rules for the next test");
        }
    }
}
