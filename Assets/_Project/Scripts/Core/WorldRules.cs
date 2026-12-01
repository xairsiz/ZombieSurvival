using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Every switch and number of the rework 2 loop in one asset (master plan SUR1, rule R27): each rule change ships
    /// behind a field here and a row in the vault's "Design - Rework 2 rule-change register". Chosen at New Game by
    /// preset (Story / Survivor / Hardcore, or Custom to keep the asset's own values). Lives at Resources/WorldRules
    /// (made by ItemCatalogBuilder); the game plays on a copy, so play-mode changes never write the asset.
    /// Fields marked "read by" belong to another stream's system and are only stored here.
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/World Rules", fileName = "WorldRules")]
    public class WorldRules : ScriptableObject
    {
        public SurvivalPreset preset = SurvivalPreset.Survivor;

        [Header("RC1 clock (read by the day/night cycle)")]
        [Tooltip("Real minutes per in-game day: 90 / 60 / 60")] public float minutesPerDay = 60f;

        [Header("RC2-RC3 needs and healing")]
        public float hungerPerHour = 2.5f;
        public float thirstPerHour = 3.0f;
        [Tooltip("Needs x 0.6 / 1.0 / 1.25")] public float needsMultiplier = 1f;
        [Tooltip("Natural healing per in-game hour at need level 0")] public float regenPerHour = 4f;
        [Tooltip("Empty needs never take health below this (Story 10)")] public float starvationFloorHp;

        [Header("RC4 horde calendar")]
        [Tooltip("Off: the remaster's calendar (every 5th day, a boss every second horde)")] public bool newHordeCalendar = true;
        public int firstHordeDay = 2;
        public int hordeInterval = 4;
        public int behemothFirstDay = 10;
        public int behemothInterval = 8;

        [Header("RC5-RC6 zombie supply (read by the zombies stream)")]
        public float populationMultiplier = 1f;
        public float zombieRespawnPerDay = 0.05f;
        public float zombieUnseenHours = 48f;
        public float firstRushMinute = 15f;

        [Header("RC8 encumbrance (kg)")]
        public bool encumbranceOn = true;
        public float freeLoadKg = 8f;
        public float staminaPerKg = 0.0175f;
        public float noSprintKg = 30f;
        public float slowKg = 40f;
        public float refuseKg = 50f;

        [Header("RC9 looting time (read by the UI's transfer queue)")]
        public bool timedTransfers;

        [Header("RC10-RC11 loot")]
        [Tooltip("Off: every container refills on its own authored timer, as in the remaster")] public bool lootRestockOn = true;
        public float restockDays = 7f;
        public float restockShare = 0.3f;
        [Tooltip("Items per search x 1.5 / 1.0 / 0.6")] public float lootMultiplier = 1f;
        [Tooltip("Mean fill of a found gun's magazine: 0.5 / 0.25 / 0.15 (5% are full)")] public float gunMagazineFill = 0.25f;
        public bool regionLootOn = true;
        [Tooltip("Rarity dial per item category, sandbox style: None 0, Very rare 0.2, Rare 0.6, Normal 1, " +
                 "Common 2, Abundant 3, or any value. A category not listed is Normal.")]
        public List<LootDial> lootDials = new List<LootDial>();

        [Serializable]
        public class LootDial
        {
            public ItemCategory category;
            [Min(0f)] public float multiplier = 1f;
        }

        /// <summary>The rarity dial for a category (1 when none is set).</summary>
        public float LootDialFor(ItemCategory c)
        {
            foreach (var d in lootDials) if (d != null && d.category == c) return Mathf.Max(0f, d.multiplier);
            return 1f;
        }

        public void SetLootDial(ItemCategory c, float multiplier)
        {
            foreach (var d in lootDials) if (d != null && d.category == c) { d.multiplier = Mathf.Max(0f, multiplier); return; }
            lootDials.Add(new LootDial { category = c, multiplier = Mathf.Max(0f, multiplier) });
        }

        [Header("RC12-RC13 wounds and infection")]
        [Tooltip("Wound healing x 1 / 1 / 0.5")] public float woundHealMultiplier = 1f;
        public bool fracturesOn = true;
        public bool woundSepsisOn = true;
        public bool infectionOn = true;
        public float infectScratch = 0.07f;
        public float infectLaceration = 0.25f;
        public float infectBite = 1f;
        [Tooltip("Infection lifespan x 1.5 / 1 / 1")] public float infectionTimeline = 1f;

        [Header("RC14 death")]
        public DeathRule deathRule = DeathRule.CorpseRun;
        [Tooltip("In-game days your body stays; 0 = for good (Story)")] public float bodyPersistDays = 3f;
        public float respawnHealth = 60f;
        public float respawnNeedsMax = 70f;
        [Tooltip("On: dying costs 10% of every weapon's mastery XP, as in the remaster")] public bool masteryLossOnDeath;

        [Header("RC15-RC19 progression, crafting and wear")]
        public int searchXp = 1;
        [Tooltip("Player XP x 1.5 / 1.0 / 0.75")] public float xpMultiplier = 1f;
        [Tooltip("Off: trades earn no XP")] public bool tradesOn = true;
        public bool blueprintGatesOn = true;
        public bool tradeGatesOn = true;
        public bool upgradesOn = true;
        [Tooltip("Metres a station's tools reach (it was 3.5)")] public float stationReach = 8f;
        [Tooltip("Best condition lost per repair")] public float repairWear = 0.10f;
        public float repairFloor = 0.40f;
        public float fieldTape = 0.20f;
        public float fieldParts = 0.35f;
        public float meleeWornMultiplier = 0.85f;

        [Header("RC30, RC34 utilities (planned)")]
        public int waterOffDayMin = 5, waterOffDayMax = 9;
        public int powerOffDayMin = 7, powerOffDayMax = 12;
        [Tooltip("Water left in a house after the mains fail (lead decision 14: off)")] public bool houseWaterOn;

        [Header("S1, S5 body")]
        [Tooltip("Tiredness and sleep need (off / off / on)")] public bool fatigueOn;
        public bool wetColdOn;
        public bool sleepOn = true;

        /// <summary>Sets every preset-dependent field (master plan SUR1). Custom keeps the asset's values.</summary>
        public void ApplyPreset(SurvivalPreset p)
        {
            preset = p;
            if (p == SurvivalPreset.Custom) return;
            bool story = p == SurvivalPreset.Story, hard = p == SurvivalPreset.Hardcore;
            minutesPerDay = story ? 90f : 60f;
            needsMultiplier = story ? 0.6f : hard ? 1.25f : 1f;
            firstHordeDay = story ? 3 : 2;
            hordeInterval = story ? 5 : hard ? 3 : 4;
            populationMultiplier = story ? 0.6f : hard ? 1.5f : 1f;
            zombieRespawnPerDay = story ? 0f : hard ? 0.10f : 0.05f;
            zombieUnseenHours = hard ? 24f : 48f;
            lootMultiplier = story ? 1.5f : hard ? 0.6f : 1f;
            gunMagazineFill = story ? 0.5f : hard ? 0.15f : 0.25f;
            deathRule = story ? DeathRule.CorpseRunKeepHotbar : hard ? DeathRule.OneLife : DeathRule.CorpseRun;
            bodyPersistDays = story ? 0f : hard ? 7f : 3f;
            waterOffDayMin = story ? 14 : hard ? 2 : 5; waterOffDayMax = story ? 21 : hard ? 4 : 9;
            powerOffDayMin = story ? 21 : hard ? 3 : 7; powerOffDayMax = story ? 28 : hard ? 6 : 12;
            xpMultiplier = story ? 1.5f : hard ? 0.75f : 1f;
            starvationFloorHp = story ? 10f : 0f;
            infectScratch = story ? 0f : 0.07f;
            infectLaceration = story ? 0.10f : 0.25f;
            infectBite = 1f;
            infectionTimeline = story ? 1.5f : 1f;
            woundHealMultiplier = hard ? 0.5f : 1f;
            fatigueOn = hard;
            wetColdOn = hard;
        }

        // ------------------------------------------------------------------ the rules in play
        const string PresetKey = "zs.survival.preset";
        static WorldRules active;

        /// <summary>The rules in play: a copy of Resources/WorldRules with the saved preset applied (Survivor defaults
        /// when the asset is missing).</summary>
        public static WorldRules Active
        {
            get
            {
                if (active) return active;
                var asset = Resources.Load<WorldRules>("WorldRules");
                active = asset ? Instantiate(asset) : CreateInstance<WorldRules>();
                active.name = "WorldRules (in play)";
                active.hideFlags = HideFlags.DontSave;
                var saved = (SurvivalPreset)Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, (int)active.preset), 0, 3);
                active.ApplyPreset(saved);
                return active;
            }
        }

        /// <summary>Chooses a preset for this and later games (the New Game screen).</summary>
        public static void ChoosePreset(SurvivalPreset p)
        {
            Active.ApplyPreset(p);
            PlayerPrefs.SetInt(PresetKey, (int)p);
        }

        /// <summary>Tests and tools: plays on fresh rules with this preset, nothing saved.</summary>
        public static void UseForTests(SurvivalPreset p)
        {
            active = null;
            var asset = Resources.Load<WorldRules>("WorldRules");
            active = asset ? Instantiate(asset) : CreateInstance<WorldRules>();
            active.hideFlags = HideFlags.DontSave;
            active.ApplyPreset(p);
        }
    }
}
