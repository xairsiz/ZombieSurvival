using UnityEngine;

namespace ZS
{
    public enum WoundType { Scratch, Laceration, Bite, Fracture }
    public enum BodyRegion { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg }

    /// <summary>World presets (rework 2 master plan SUR1, Project Zomboid's sandbox in three steps). Survivor is the default.</summary>
    public enum SurvivalPreset { Story, Survivor, Hardcore }

    /// <summary>What dying costs (rework 2). Corpse run is the default; one life (Project Zomboid's permadeath) is
    /// Hardcore's.</summary>
    public enum DeathRule { CorpseRun, OneLife }

    /// <summary>What hurt the player, worked out from the hit (rework 2): it decides the wound.</summary>
    public enum HurtSource { Other, Zombie, Fall, Crash }

    /// <summary>
    /// Every survival number in one place (rework 2: "a mix of Unturned and Project Zomboid"; the master plan's SUR1-SUR14
    /// settle them). Rates run on in-game hours like Project Zomboid's needs, so they hold whatever the day length.
    /// Tune here; the source of each value is in the vault note "Rework 2 - Survival rules (2026-11-30)". The master
    /// plan wants these in a WorldRules asset saved in the save header: this class is that asset's code side.
    /// </summary>
    public static class SurvivalRules
    {
        // ------------------------------------------------------------------ preset
        const string PresetKey = "zs.survival.preset", DeathKey = "zs.survival.death";
        static bool loaded;
        static SurvivalPreset preset = SurvivalPreset.Survivor;
        static int deathChoice = -1;   // -1 = the preset's own rule

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            preset = (SurvivalPreset)Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, (int)SurvivalPreset.Survivor), 0, 2);
            deathChoice = Mathf.Clamp(PlayerPrefs.GetInt(DeathKey, -1), -1, 1);
        }

        public static SurvivalPreset Preset
        {
            get { Load(); return preset; }
            set { Load(); preset = value; PlayerPrefs.SetInt(PresetKey, (int)value); }
        }

        /// <summary>The death rule: Hardcore's is one life, the others' a corpse run, unless chosen otherwise.</summary>
        public static DeathRule Death
        {
            get { Load(); return deathChoice >= 0 ? (DeathRule)deathChoice : preset == SurvivalPreset.Hardcore ? DeathRule.OneLife : DeathRule.CorpseRun; }
            set { Load(); deathChoice = (int)value; PlayerPrefs.SetInt(DeathKey, deathChoice); }
        }

        /// <summary>Tests and tools: set both without touching the saved choice.</summary>
        public static void Override(SurvivalPreset p, DeathRule d) { loaded = true; preset = p; deathChoice = (int)d; }

        // ------------------------------------------------------------------ clock
        /// <summary>In-game hours per real second when no day/night clock runs (48-minute day).</summary>
        public const float FallbackHoursPerSecond = 24f / (48f * 60f);
        /// <summary>Clock jumps bigger than this in one frame (debug keys, sleeping) are not lived through by the needs.</summary>
        public const float MaxHoursPerFrame = 0.25f;

        /// <summary>Real seconds an average in-game hour takes with the current day length.</summary>
        public static float RealSecondsPerHour => DayNightCycle.I && DayNightCycle.I.dayLengthMinutes > 0f ? DayNightCycle.I.dayLengthMinutes * 60f / 24f : 1f / FallbackHoursPerSecond;

        // ------------------------------------------------------------------ hunger and thirst (stored as 100 = sated)
        /// <summary>Needs x 0.6 / 1.0 / 1.25 by preset (SUR1).</summary>
        public static float NeedRate => Preset == SurvivalPreset.Story ? 0.6f : Preset == SurvivalPreset.Hardcore ? 1.25f : 1f;
        /// <summary>Food lost per in-game hour (SUR3: hunger +2.5; it was 2.0 a real minute).</summary>
        public static float HungerPerHour => 2.5f * NeedRate;
        /// <summary>Water lost per in-game hour (SUR3: thirst +3.0; it was 2.8 a real minute).</summary>
        public static float ThirstPerHour => 3.0f * NeedRate;
        public const float SprintHungerMult = 1.5f, SprintThirstMult = 2.0f;
        public const float ExertHungerMult = 1.3f, ExertThirstMult = 1.5f, ExertSeconds = 3f;
        public const float SleepHungerMult = 0.5f, SleepThirstMult = 0.3f;

        /// <summary>Hunger levels on the food left (100 = sated): Project Zomboid's 15 / 25 / 45 / 70 of need (SUR3).</summary>
        public static readonly float[] HungerLevels = { 85f, 75f, 55f, 30f };
        /// <summary>Thirst levels on the water left: Project Zomboid's 12 / 25 / 70 / 84 of need.</summary>
        public static readonly float[] ThirstLevels = { 88f, 75f, 30f, 16f };
        /// <summary>Health regeneration multiplier by hunger or thirst level (the worse of the two counts).</summary>
        public static readonly float[] NeedRegen = { 1f, 0.75f, 0.5f, 0f, 0f };
        /// <summary>Usable stamina by need level: -5% at L2, -15% at L3, -25% at L4.</summary>
        public static readonly float[] NeedStaminaCap = { 1f, 1f, 0.95f, 0.85f, 0.75f };
        public static readonly float[] NeedStaminaRegen = { 1f, 1f, 0.9f, 0.75f, 0.5f };
        /// <summary>Melee damage by need level: -10% at L3, -20% at L4.</summary>
        public static readonly float[] NeedMelee = { 1f, 1f, 1f, 0.9f, 0.8f };
        /// <summary>Health lost per real minute at hunger level 4 (SUR3: 0.5; it was 36 at empty).</summary>
        public const float StarvingPerMinute = 0.5f;
        /// <summary>Health lost per real minute at thirst level 4 (SUR3: 1.0; it was 47 at empty).</summary>
        public const float DehydratedPerMinute = 1.0f;
        /// <summary>Story: needs never take the last 10 health.</summary>
        public static float NeedsFloorHealth => Preset == SurvivalPreset.Story ? 10f : 0f;

        // ------------------------------------------------------------------ well fed (X54)
        public const float WellFedMinMeal = 25f, WellFedAt = 90f, WellFedHours = 6f;
        public const float WellFedRegen = 1.5f, WellFedStaminaRegen = 1.1f;

        // ------------------------------------------------------------------ fatigue (0 = rested, 100 = exhausted); Hardcore only (SUR1)
        public static bool FatigueOn => Preset == SurvivalPreset.Hardcore;
        /// <summary>Tiredness per in-game hour awake (Project Zomboid research S15: +4; Tired after about 15 hours).</summary>
        public static float FatiguePerHour => 4f;
        public const float FatigueExertMult = 1.5f, FatigueStart = 10f;
        public static readonly float[] FatigueLevels = { 60f, 70f, 80f, 90f };
        public static readonly float[] FatigueStaminaRegen = { 1f, 1f, 0.75f, 0.6f, 0.5f };
        public static readonly float[] FatigueMelee = { 1f, 1f, 1f, 0.85f, 0.85f };
        public static readonly float[] FatigueRegen = { 1f, 1f, 1f, 1f, 0.5f };
        /// <summary>Tiredness slept off per in-game hour (8 hours from exhausted to fresh).</summary>
        public const float SleepRecoveryPerHour = 12.5f;
        public const float SleepMinFatigue = 20f, SleepMaxHours = 10f;
        /// <summary>When tiredness is off, sleep is allowed from this hour to dawn (SUR16: after 20:00).</summary>
        public const float SleepFromHour = 20f, WakeHour = 6f;
        /// <summary>No sleep with a zombie this close (SUR16: any noise within 25 m wakes you).</summary>
        public const float SleepSafeRadius = 25f;

        // ------------------------------------------------------------------ health
        /// <summary>Natural healing per in-game hour at need level 0 (SUR3/X63: 4 HP; it was 0.35 HP a real second).</summary>
        public const float RegenPerHour = 4f;
        /// <summary>Injured levels: health below 80, 60, 40, 25.</summary>
        public static readonly float[] InjuredLevels = { 80f, 60f, 40f, 25f };
        /// <summary>Waking after a death (SUR8): health 60, food and water no better than 70.</summary>
        public const float RespawnHealth = 60f, RespawnNeedsMax = 70f;

        // ------------------------------------------------------------------ wounds from zombie hits (SUR5)
        /// <summary>Per hit that breaks the skin: scratch 55%, laceration 35%, bite 10%.</summary>
        public const float BiteShare = 0.10f, LacerationShare = 0.35f;
        /// <summary>Chance a wound carries the zombie infection (SUR1): Story 0 / 10 / 100%, Survivor and Hardcore
        /// Project Zomboid's 7 / 25 / 100%.</summary>
        public static float InfectChance(WoundType t)
        {
            switch (t)
            {
                case WoundType.Bite: return 1f;
                case WoundType.Laceration: return Preset == SurvivalPreset.Story ? 0.10f : 0.25f;
                case WoundType.Scratch: return Preset == SurvivalPreset.Story ? 0f : 0.07f;
                default: return 0f;
            }
        }

        /// <summary>Health lost per second while a wound bleeds (a laceration: 7.2 HP a minute). One wound bled 0.9 HP/s before.</summary>
        public static float BleedRate(WoundType t) => t == WoundType.Bite ? 0.20f : t == WoundType.Laceration ? 0.12f : t == WoundType.Scratch ? 0.05f : 0f;
        /// <summary>A scratch stops bleeding by itself after a minute.</summary>
        public const float ScratchSelfStopSeconds = 60f;

        /// <summary>In-game hours a bandaged wound takes to heal (min, max). Unbandaged wounds heal at 0.2x.</summary>
        public static Vector2 HealHours(WoundType t)
        {
            switch (t)
            {
                case WoundType.Scratch: return new Vector2(4f, 8f);
                case WoundType.Laceration: return new Vector2(12f, 24f);
                case WoundType.Bite: return new Vector2(36f, 48f);
                default: return new Vector2(24f, 24f);   // a splinted fracture; 72 h without a splint
            }
        }
        public const float UntreatedHealMult = 0.2f, UnsplintedFractureHours = 72f;
        public static float HardcoreHealMult => Preset == SurvivalPreset.Hardcore ? 0.5f : 1f;
        /// <summary>Each leg laceration or bite: -10% sprint speed (SUR5).</summary>
        public const float LegWoundSprint = 0.9f;
        /// <summary>Moving while dressing a wound (SUR5: bandaging at 50% speed).</summary>
        public const float TreatingMove = 0.5f;

        public static float WoundPain(WoundType t) => t == WoundType.Bite ? 40f : t == WoundType.Laceration ? 25f : t == WoundType.Fracture ? 50f : 10f;
        public const float InfectedWoundPain = 15f, SplintedPainMult = 0.5f;
        public static readonly float[] PainLevels = { 10f, 20f, 50f, 75f };
        public const float PainkillerRelief = 40f, PainkillerHours = 3f;

        // ------------------------------------------------------------------ wound infection (bacterial, curable; SUR17)
        /// <summary>Chance per in-game hour that an open wound, or one under an old dressing, turns septic.</summary>
        public const float WoundSepsisPerHour = 0.05f;
        /// <summary>A dressing stays clean this long; after that it counts as open for infection.</summary>
        public const float DressingCleanHours = 24f;
        public const float DisinfectProtectHours = 12f, AntibioticProtectHours = 48f;
        public const float InfectedWoundDamage = 0.02f;

        // ------------------------------------------------------------------ zombie infection (no cure; SUR5)
        /// <summary>In-game hours from infection to death: Project Zomboid's "2-3 days"; Story x1.5.</summary>
        public static Vector2 InfectionLifespan => Preset == SurvivalPreset.Story ? new Vector2(72f, 108f) : new Vector2(48f, 72f);
        /// <summary>Progress at which each symptom level starts (25 / 50 / 75 / 90%).</summary>
        public static readonly float[] InfectionLevels = { 0.25f, 0.5f, 0.75f, 0.9f };
        /// <summary>Highest health the infection allows at each level.</summary>
        public static readonly float[] InfectionHealthCap = { 1f, 1f, 0.9f, 0.7f, 0.4f };
        public const float AntiviralPauseHours = 12f;
        public const int AntiviralMaxDoses = 2;
        /// <summary>Seconds before the infected dead rise (SUR8: 30-60).</summary>
        public static float TurnSeconds => Random.Range(30f, 60f);

        // ------------------------------------------------------------------ fractures (SUR17)
        /// <summary>A fall that hurts this much always breaks a leg; less, proportionally (a 5 m drop about 55%).</summary>
        public const float FallFractureDamage = 20f;
        public const float CrashFractureMinDamage = 20f, CrashFractureChance = 0.3f;
        public const float LegFractureMove = 0.7f, SplintedLegMove = 0.85f;
        public const float ArmFractureMelee = 0.6f, SplintedArmMelee = 0.85f;

        // ------------------------------------------------------------------ encumbrance (SUR6, kg drains stamina; DayZ's model)
        /// <summary>Weight carried with no effect (+3 kg per Pack Mule rank).</summary>
        public const float FreeLoad = 8f;
        /// <summary>Each kg over the free load takes 1.75% of usable stamina, down to 30%.</summary>
        public const float StaminaPerKg = 0.0175f, LoadStaminaFloor = 0.3f;
        /// <summary>Over 30 kg no sprint; over 40 walk x0.85; at 50 nothing more is picked up.</summary>
        public const float NoSprintKg = 30f, SlowKg = 40f, RefuseKg = 50f, SlowMove = 0.85f;
        /// <summary>Overloaded levels by kg: over 20, 30, 40, at 50.</summary>
        public static readonly float[] LoadLevelsKg = { 20.001f, 30.001f, 40.001f, 50f };

        // ------------------------------------------------------------------ stamina (inverse levels 75 / 50 / 25 / 10%)
        public static readonly float[] StaminaLevels = { 0.75f, 0.5f, 0.25f, 0.1f };

        // ------------------------------------------------------------------ death (SUR8)
        /// <summary>In-game hours your body stays where you fell: 3 days (Story: for good, Hardcore: 7 days).</summary>
        public static float BodyPersistHours => Preset == SurvivalPreset.Story ? float.PositiveInfinity : Preset == SurvivalPreset.Hardcore ? 168f : 72f;

        // ------------------------------------------------------------------ helpers
        /// <summary>Level 0-4 of a value against falling thresholds (the value counts when at or below one).</summary>
        public static int LevelBelow(float value, float[] thresholds)
        {
            int l = 0;
            for (int i = 0; i < thresholds.Length; i++) if (value <= thresholds[i]) l = i + 1;
            return l;
        }

        /// <summary>Level 0-4 of a value against rising thresholds (the value counts when at or above one).</summary>
        public static int LevelAbove(float value, float[] thresholds)
        {
            int l = 0;
            for (int i = 0; i < thresholds.Length; i++) if (value >= thresholds[i]) l = i + 1;
            return l;
        }

        public static bool IsLeg(BodyRegion r) => r == BodyRegion.LeftLeg || r == BodyRegion.RightLeg;
        public static bool IsArm(BodyRegion r) => r == BodyRegion.LeftArm || r == BodyRegion.RightArm;

        public static string RegionName(BodyRegion r)
        {
            switch (r)
            {
                case BodyRegion.Head: return "neck";
                case BodyRegion.Torso: return "torso";
                case BodyRegion.LeftArm: return "left arm";
                case BodyRegion.RightArm: return "right arm";
                case BodyRegion.LeftLeg: return "left leg";
                default: return "right leg";
            }
        }

        public static string WoundName(WoundType t) => t == WoundType.Scratch ? "scratch" : t == WoundType.Laceration ? "deep cut" : t == WoundType.Bite ? "bite" : "broken bone";
    }
}
