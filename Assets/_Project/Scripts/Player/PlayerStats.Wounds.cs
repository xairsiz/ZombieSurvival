using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>One injury on one part of the body (rework 2, Project Zomboid's wounds cut to six regions).</summary>
    [Serializable]
    public class Wound
    {
        public WoundType type;
        public BodyRegion region;
        public bool bleeding;
        /// <summary>Real seconds it has bled (a scratch stops by itself after a minute).</summary>
        public float bleedSeconds;
        public bool dressed;
        /// <summary>In-game hours since it was dressed: an old dressing lets infection in again.</summary>
        public float dressingAge;
        public bool splinted;
        /// <summary>Bacterial wound infection: hurts, stops healing, cured by antiseptic or antibiotics.</summary>
        public bool septic;
        /// <summary>In-game hours of healing it needs, and has had.</summary>
        public float healHours, healed;

        public float Remaining => healHours > 0f ? Mathf.Clamp01(1f - healed / healHours) : 0f;
        public bool Open => type != WoundType.Fracture && !dressed;
        public string Describe => $"{SurvivalRules.WoundName(type)} on the {SurvivalRules.RegionName(region)}";
    }

    public partial class PlayerStats
    {
        public const string InfectionDeathCause = "the infection";

        readonly List<Wound> wounds = new List<Wound>();
        public IReadOnlyList<Wound> Wounds => wounds;

        /// <summary>Hours of protection left from antiseptic or antibiotics.</summary>
        public float WoundProtectionHours { get; private set; }
        public float PainkillerHours { get; private set; }

        // zombie infection: hidden from the HUD as such; it shows only as sickness (Project Zomboid's doubt)
        public bool Infected { get; private set; }
        public float InfectionLifespanHours { get; private set; }
        public float InfectionAgeHours { get; private set; }
        public float AntiviralPauseHours { get; private set; }
        public int AntiviralDoses { get; private set; }
        public float InfectionProgress => Infected && InfectionLifespanHours > 0f ? Mathf.Clamp01(InfectionAgeHours / InfectionLifespanHours) : 0f;
        public int InfectionLevel => Infected ? SurvivalRules.LevelAbove(InfectionProgress, SurvivalRules.InfectionLevels) : 0;

        // ------------------------------------------------------------------ read-outs
        /// <summary>True while any wound bleeds. Setting it true opens a cut on the torso (old callers and tests);
        /// setting it false dresses every bleeding wound.</summary>
        public bool bleeding
        {
            get => Bleeding;
            set
            {
                if (value) { if (!Bleeding) AddWound(WoundType.Laceration, BodyRegion.Torso, false); }
                else StopAllBleeding();
            }
        }

        public bool Bleeding { get { foreach (var w in wounds) if (w.bleeding) return true; return false; } }
        public int BleedingWounds { get { int n = 0; foreach (var w in wounds) if (w.bleeding) n++; return n; } }
        public bool HasOpenWound { get { foreach (var w in wounds) if (w.Open) return true; return false; } }
        public bool Septic { get { foreach (var w in wounds) if (w.septic) return true; return false; } }
        public int SepticWounds { get { int n = 0; foreach (var w in wounds) if (w.septic) n++; return n; } }

        public bool HasFracture(bool legs) { foreach (var w in wounds) if (w.type == WoundType.Fracture && SurvivalRules.IsLeg(w.region) == legs) return true; return false; }
        Wound Fracture(bool legs) { foreach (var w in wounds) if (w.type == WoundType.Fracture && SurvivalRules.IsLeg(w.region) == legs) return w; return null; }

        /// <summary>A broken leg without a splint: no sprinting or jumping.</summary>
        public bool LegBroken => Fracture(true) is Wound w && !w.splinted;
        float LegFractureMove => Fracture(true) is Wound w ? (w.splinted ? SurvivalRules.SplintedLegMove : SurvivalRules.LegFractureMove) : 1f;
        float ArmFractureMelee => Fracture(false) is Wound w ? (w.splinted ? SurvivalRules.SplintedArmMelee : SurvivalRules.ArmFractureMelee) : 1f;

        public float Pain
        {
            get
            {
                float p = 0f;
                foreach (var w in wounds)
                {
                    float wp = SurvivalRules.WoundPain(w.type) * Mathf.Max(0.25f, w.Remaining);
                    if (w.type == WoundType.Fracture && w.splinted) wp *= SurvivalRules.SplintedPainMult;
                    if (w.septic) wp += SurvivalRules.InfectedWoundPain;
                    p += wp;
                }
                if (PainkillerHours > 0f) p -= SurvivalRules.PainkillerRelief;
                return Mathf.Clamp(p, 0f, 100f);
            }
        }

        public int PainLevel => SurvivalRules.LevelAbove(Pain, SurvivalRules.PainLevels);

        // ------------------------------------------------------------------ getting hurt
        // The body's own dice: wound, region, infection and fracture rolls come from one stream nothing else draws from,
        // so a seed replays a fight exactly (tests; co-op later) and the shares never depend on what audio or the
        // camera drew in between.
        static System.Random rolls = new System.Random();
        /// <summary>Tests: makes the injury rolls repeatable.</summary>
        public static void SeedInjuryRolls(int seed) => rolls = new System.Random(seed);
        static float Roll() => (float)rolls.NextDouble();
        static float Roll(float min, float max) => min + (max - min) * Roll();

        /// <summary>The wound a hit that breaks the skin leaves, for a roll in [0, 1): bite 10%, laceration 35%, scratch 55% (SUR5).</summary>
        public static WoundType WoundForRoll(float r) => r < SurvivalRules.BiteShare ? WoundType.Bite : r < SurvivalRules.BiteShare + SurvivalRules.LacerationShare ? WoundType.Laceration : WoundType.Scratch;

        /// <summary>Adds a wound. <paramref name="mayInfect"/> rolls the zombie infection for its type.</summary>
        public Wound AddWound(WoundType type, BodyRegion region, bool mayInfect)
        {
            var hh = SurvivalRules.HealHours(type);
            var w = new Wound
            {
                type = type,
                region = region,
                bleeding = type != WoundType.Fracture,
                healHours = type == WoundType.Fracture ? SurvivalRules.UnsplintedFractureHours : Roll(hh.x, hh.y),
            };
            // one broken bone per limb kind is enough to track
            if (type == WoundType.Fracture && Fracture(SurvivalRules.IsLeg(region)) is Wound old) { old.healed = 0f; old.splinted = false; return old; }
            wounds.Add(w);
            if (mayInfect && !Infected && Roll() < SurvivalRules.InfectChance(type)) Infect();
            return w;
        }

        /// <summary>Starts the zombie infection (a bite always does). Nothing on screen says so yet.</summary>
        public void Infect()
        {
            if (Infected) return;
            var life = SurvivalRules.InfectionLifespan;
            Infected = true;
            InfectionLifespanHours = Roll(life.x, life.y);
            InfectionAgeHours = 0f;
            AntiviralPauseHours = 0f;
            AntiviralDoses = 0;
        }

        void AddWoundFromHit(HurtSource src, float amount, float bleedChance, Zombie attacker)
        {
            switch (src)
            {
                case HurtSource.Zombie:
                {
                    if (Roll() >= bleedChance) return;     // a bruise, no broken skin
                    var type = WoundForRoll(Roll());
                    var region = HitRegion(attacker && attacker.variant == ZombieVariant.Crawler);
                    var w = AddWound(type, region, true);
                    GameManager.Notify(type == WoundType.Bite ? $"Bitten on the {SurvivalRules.RegionName(region)}." : $"A {w.Describe}. You're bleeding.", type == WoundType.Scratch ? UIStyles.Orange : UIStyles.Red);
                    break;
                }
                case HurtSource.Fall:
                    if (SurvivalRules.FracturesOn && Roll() < Mathf.Clamp01(amount / SurvivalRules.FallFractureDamage))
                    {
                        var leg = Roll() < 0.5f ? BodyRegion.LeftLeg : BodyRegion.RightLeg;
                        AddWound(WoundType.Fracture, leg, false);
                        GameManager.Notify($"You landed badly. Your {SurvivalRules.RegionName(leg)} is broken: splint it.", UIStyles.Red);
                    }
                    break;
                case HurtSource.Crash:
                    if (SurvivalRules.FracturesOn && amount >= SurvivalRules.CrashFractureMinDamage && Roll() < SurvivalRules.CrashFractureChance)
                    {
                        var limb = Roll() < 0.7f ? (Roll() < 0.5f ? BodyRegion.LeftLeg : BodyRegion.RightLeg) : (Roll() < 0.5f ? BodyRegion.LeftArm : BodyRegion.RightArm);
                        AddWound(WoundType.Fracture, limb, false);
                        GameManager.Notify($"The crash broke your {SurvivalRules.RegionName(limb)}.", UIStyles.Red);
                    }
                    if (Roll() < bleedChance) AddWound(WoundType.Laceration, BodyRegion.Head, false);
                    break;
                default:
                    if (Roll() < bleedChance)
                    {
                        AddWound(WoundType.Laceration, BodyRegion.Torso, false);
                        GameManager.Notify("You are bleeding! Use a bandage.", UIStyles.Red);
                    }
                    break;
            }
        }

        /// <summary>Where a zombie's hit lands: mostly arms and torso; crawlers go for the legs.</summary>
        static BodyRegion HitRegion(bool crawler)
        {
            float r = Roll();
            if (crawler) return r < 0.9f ? (r < 0.45f ? BodyRegion.LeftLeg : BodyRegion.RightLeg) : BodyRegion.Torso;
            if (r < 0.10f) return BodyRegion.Head;
            if (r < 0.20f) return r < 0.15f ? BodyRegion.LeftLeg : BodyRegion.RightLeg;
            if (r < 0.50f) return BodyRegion.Torso;
            return r < 0.75f ? BodyRegion.LeftArm : BodyRegion.RightArm;
        }

        // ------------------------------------------------------------------ simulation
        /// <summary>Bleeding, healing and wound infection. Returns the health lost per second from wounds.</summary>
        float TickWounds(float dt, float hours)
        {
            if (PainkillerHours > 0f) PainkillerHours = Mathf.Max(0f, PainkillerHours - hours);
            if (WoundProtectionHours > 0f) WoundProtectionHours = Mathf.Max(0f, WoundProtectionHours - hours);
            if (wounds.Count == 0) return 0f;
            float healMult = SurvivalRules.WoundHealMult;
            float loss = 0f;
            for (int i = wounds.Count - 1; i >= 0; i--)
            {
                var w = wounds[i];
                if (w.bleeding)
                {
                    w.bleedSeconds += dt;
                    loss += SurvivalRules.BleedRate(w.type);
                    if (w.type == WoundType.Scratch && w.bleedSeconds >= SurvivalRules.ScratchSelfStopSeconds) w.bleeding = false;
                }
                if (w.dressed) w.dressingAge += hours;
                if (w.septic) loss += SurvivalRules.InfectedWoundDamage;
                // septic or still bleeding: no healing
                if (!w.septic && !w.bleeding)
                {
                    float rate = w.type == WoundType.Fracture ? (w.splinted ? SurvivalRules.UnsplintedFractureHours / SurvivalRules.HealHours(WoundType.Fracture).x : 1f)
                               : w.dressed ? 1f : SurvivalRules.UntreatedHealMult;
                    w.healed += hours * rate * healMult;
                }
                // open wounds, and dressings left on too long, can turn septic
                if (SurvivalRules.SepsisOn && !w.septic && w.type != WoundType.Fracture && WoundProtectionHours <= 0f && (!w.dressed || w.dressingAge > SurvivalRules.DressingCleanHours)
                    && Roll() < SurvivalRules.WoundSepsisPerHour * hours)
                {
                    w.septic = true;
                    GameManager.Notify($"The {w.Describe} looks angry and hot. Clean it.", UIStyles.Orange);
                }
                if (w.healed >= w.healHours)
                {
                    wounds.RemoveAt(i);
                    GameManager.NotifyThrottled($"The {w.Describe} has healed.", UIStyles.Green);
                }
            }
            return loss;
        }

        void TickInfection(float hours)
        {
            if (!Infected || hours <= 0f) return;
            if (AntiviralPauseHours > 0f) { AntiviralPauseHours = Mathf.Max(0f, AntiviralPauseHours - hours); return; }
            InfectionAgeHours += hours;
            if (InfectionAgeHours >= InfectionLifespanHours && !GodMode) Die(InfectionDeathCause);
        }

        // ------------------------------------------------------------------ treatment
        /// <summary>Why using this item now would do nothing (null = it would help). The antiviral never says, so it
        /// cannot be used to test for the infection.</summary>
        public string WhyNotUse(ConsumableDefinition c)
        {
            var t = c.Treats;
            if (t == Treatment.None || c.hunger > 0f || c.thirst > 0f || c.fatigue > 0f) return null;
            if ((t & Treatment.Antiviral) != 0 || (t & Treatment.Painkiller) != 0) return null;
            if (c.health > 0f && health < maxHealth - 0.5f) return null;
            if ((t & Treatment.Bandage) != 0 && wounds.Exists(w => w.Open || w.bleeding)) return null;
            if ((t & (Treatment.Disinfect | Treatment.Antibiotic)) != 0 && wounds.Exists(w => w.type != WoundType.Fracture)) return null;
            if ((t & Treatment.Splint) != 0 && wounds.Exists(w => w.type == WoundType.Fracture && !w.splinted)) return null;
            if ((t & Treatment.Splint) != 0) return "Nothing is broken.";
            if ((t & Treatment.Bandage) != 0 && (t & Treatment.Disinfect) == 0) return "You are not bleeding.";
            return "You have no wounds to treat.";
        }

        void ApplyTreatment(ConsumableDefinition c)
        {
            var t = c.Treats;
            if (t == Treatment.None) return;
            var skills = PlayerSkills.Local;
            int xp = 0;
            if ((t & Treatment.Bandage) != 0)
            {
                if (c.treatsAllWounds) { foreach (var w in wounds) Dress(w); xp += 10; }
                else if (WorstUndressed() is Wound w) { Dress(w); xp += 10; }
            }
            if ((t & Treatment.Disinfect) != 0 && wounds.Count > 0)
            {
                foreach (var w in wounds) w.septic = false;
                WoundProtectionHours = Mathf.Max(WoundProtectionHours, SurvivalRules.DisinfectProtectHours);
                xp += 8;
            }
            if ((t & Treatment.Antibiotic) != 0)
            {
                foreach (var w in wounds) w.septic = false;
                WoundProtectionHours = Mathf.Max(WoundProtectionHours, SurvivalRules.AntibioticProtectHours);
                xp += 5;
            }
            if ((t & Treatment.Splint) != 0)
            {
                Wound f = null;
                foreach (var w in wounds) if (w.type == WoundType.Fracture && !w.splinted) { f = w; if (SurvivalRules.IsLeg(w.region)) break; }
                if (f != null) { f.splinted = true; xp += 20; GameManager.Notify($"Splinted your {SurvivalRules.RegionName(f.region)}.", UIStyles.Green); }
            }
            if ((t & Treatment.Antiviral) != 0)
            {
                // works only on the infection, says nothing either way
                if (Infected && AntiviralDoses < SurvivalRules.AntiviralMaxDoses)
                {
                    AntiviralDoses++;
                    AntiviralPauseHours = Mathf.Max(AntiviralPauseHours, SurvivalRules.AntiviralPauseHours);
                }
                xp += 5;
            }
            if ((t & Treatment.Painkiller) != 0) PainkillerHours = SurvivalRules.PainkillerHours;
            if (skills && xp > 0) skills.Practice(PracticeSkill.FirstAid, xp);
        }

        static void Dress(Wound w)
        {
            if (w.type == WoundType.Fracture) return;
            w.bleeding = false;
            w.dressed = true;
            w.dressingAge = 0f;
        }

        /// <summary>The wound a single bandage goes on: the worst bleeding one, else the worst open one.</summary>
        Wound WorstUndressed()
        {
            Wound best = null;
            float bestScore = -1f;
            foreach (var w in wounds)
            {
                if (w.type == WoundType.Fracture || (w.dressed && !w.bleeding && w.dressingAge <= SurvivalRules.DressingCleanHours)) continue;
                float s = (w.bleeding ? 10f : 0f) + SurvivalRules.BleedRate(w.type) * 10f + (w.region == BodyRegion.Head ? 5f : 0f);
                if (s > bestScore) { bestScore = s; best = w; }
            }
            return best;
        }

        void StopAllBleeding() { foreach (var w in wounds) if (w.bleeding) Dress(w); }

        void ResetWounds()
        {
            wounds.Clear();
            Infected = false;
            InfectionAgeHours = InfectionLifespanHours = AntiviralPauseHours = 0f;
            AntiviralDoses = 0;
            WoundProtectionHours = PainkillerHours = 0f;
        }
    }
}
