using System;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The player's body (rework 2: Project Zomboid's depth at Unturned's pace; numbers settled by the master plan,
    /// SUR3-SUR8). Health, hunger, thirst, tiredness and stamina here; wounds, pain and infection in
    /// PlayerStats.Wounds.cs; carried weight in PlayerStats.Load.cs; sleep in PlayerStats.Sleep.cs; every number in
    /// <see cref="SurvivalRules"/>. Needs and healing run on in-game hours. <see cref="Tick"/> is the whole simulation
    /// step, so tests and sleeping can run hours of it at once. The state the HUD shows is published to
    /// <see cref="Conditions"/> four times a second.
    /// </summary>
    public partial class PlayerStats : MonoBehaviour
    {
        public float maxHealth = 100f;
        public float health = 100f;
        [Tooltip("Food left: 100 = sated, 0 = starving (the HUD shows it as the reserve)")] [Range(0, 100)] public float hunger = 100f;
        [Tooltip("Water left: 100 = quenched, 0 = dehydrated")] [Range(0, 100)] public float thirst = 100f;
        [Tooltip("0 = rested, 100 = falling asleep on your feet (Hardcore only)")] [Range(0, 100)] public float fatigue;
        public float maxStamina = 100f;
        public float stamina = 100f;

        [Header("Stamina")]
        public float staminaRegenPerSecond = 20f;
        public float sprintStaminaPerSecond = 10f;   // 10 s of sprinting from full

        public bool IsDead { get; private set; }
        public bool GodMode { get; set; }
        public float HurtFlash { get; private set; }
        public Vector3 LastDamageFrom { get; private set; }
        /// <summary>What the last hit was (decides its wound).</summary>
        public HurtSource LastHurtSource { get; private set; }
        /// <summary>Short words for the death screen: "a walker", "blood loss", "a fall", "the infection"...</summary>
        public string CauseOfDeath { get; private set; } = "";
        /// <summary>Died of the zombie infection: the body rises as one of them.</summary>
        public bool Turned { get; private set; }
        public event Action Died;

        /// <summary>Hours left of the "well fed" lift after a big meal.</summary>
        public float WellFedHours { get; private set; }
        public bool WellFed => WellFedHours > 0f;

        float staminaDelay, exertUntil, conditionTimer;
        bool exhausted, sprintedThisFrame;
        float lastClockHour = -1f;
        PlayerController controller;

        // ------------------------------------------------------------------ levels (0 = fine, 4 = worst)
        public int HungerLevel => SurvivalRules.LevelBelow(hunger, SurvivalRules.HungerLevels);
        public int ThirstLevel => SurvivalRules.LevelBelow(thirst, SurvivalRules.ThirstLevels);
        public int FatigueLevel => SurvivalRules.FatigueOn ? SurvivalRules.LevelAbove(fatigue, SurvivalRules.FatigueLevels) : 0;
        int WorstNeed => Mathf.Max(HungerLevel, ThirstLevel);

        /// <summary>Stamina you can actually use: hunger, thirst and the weight you carry eat into it.</summary>
        public float StaminaCap => maxStamina * SurvivalRules.NeedStaminaCap[WorstNeed] * LoadStaminaCap;

        /// <summary>Highest health the zombie infection lets you heal to.</summary>
        public float HealthCap => maxHealth * SurvivalRules.InfectionHealthCap[InfectionLevel];

        public bool CanSprint => !exhausted && stamina > 1f && CarriedWeight <= SurvivalRules.NoSprintKg && !LegBroken && PainLevel < 4 && FatigueLevel < 4;
        public bool CanJump => CarriedWeight < SurvivalRules.RefuseKg && !LegBroken;
        public bool Exhausted => exhausted;

        /// <summary>Walking and running speed from load, broken legs, pain, bad health and dressing a wound on the move
        /// (PlayerController reads it).</summary>
        public float MoveSpeedMultiplier
        {
            get
            {
                float m = CarriedWeight > SurvivalRules.SlowKg ? SurvivalRules.SlowMove : 1f;
                m *= LegFractureMove;
                if (PainLevel >= 4) m *= 0.9f; else if (PainLevel >= 3) m *= 0.95f;
                if (health < 25f) m *= 0.85f;   // badly hurt (kept from the remaster)
                var user = ItemUser.Local;
                if (user && user.Busy && user.Current && user.Current.Treats != Treatment.None) m *= SurvivalRules.TreatingMove;
                return m;
            }
        }

        /// <summary>Extra on top of <see cref="MoveSpeedMultiplier"/> while sprinting: each cut or bite on a leg costs 10%.</summary>
        public float SprintSpeedMultiplier
        {
            get
            {
                float m = 1f;
                foreach (var w in wounds)
                    if (SurvivalRules.IsLeg(w.region) && (w.type == WoundType.Laceration || w.type == WoundType.Bite)) m *= SurvivalRules.LegWoundSprint;
                return m;
            }
        }

        /// <summary>Melee damage from hunger, thirst, tiredness and a broken arm (folded into PlayerSkills.MeleeMultiplier).</summary>
        public float MeleeConditionMultiplier => SurvivalRules.NeedMelee[WorstNeed] * SurvivalRules.FatigueMelee[FatigueLevel] * ArmFractureMelee;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            if (!SurvivalRules.FatigueOn) fatigue = 0f;
            AwakeLoad();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            HurtFlash = Mathf.MoveTowards(HurtFlash, 0f, dt * 1.6f);
            if (IsDead) { sprintedThisFrame = false; return; }
            Tick(dt, ClockHours(dt), false);
            sprintedThisFrame = false;
            conditionTimer -= dt;
            if (conditionTimer <= 0f)
            {
                conditionTimer = 0.25f;
                Conditions.Refresh(this);
            }
        }

        /// <summary>In-game hours that passed this frame, read from the day/night clock (jumps from debug keys or
        /// sleeping are skipped: sleeping simulates its own hours).</summary>
        float ClockHours(float dt)
        {
            var clock = DayNightCycle.I;
            if (!clock) return dt * SurvivalRules.FallbackHoursPerSecond;
            float h = clock.Hour;
            if (lastClockHour < 0f) { lastClockHour = h; return dt * SurvivalRules.FallbackHoursPerSecond; }
            float d = h - lastClockHour;
            if (d < 0f) d += 24f;
            lastClockHour = h;
            return d > SurvivalRules.MaxHoursPerFrame ? 0f : d;
        }

        /// <summary>
        /// One step of the body: <paramref name="dt"/> real seconds (bleeding, stamina, starving) and
        /// <paramref name="hours"/> in-game hours (needs, healing, infection). <paramref name="asleep"/> slows the
        /// needs and rests you.
        /// </summary>
        public void Tick(float dt, float hours, bool asleep)
        {
            if (IsDead) return;
            var skills = PlayerSkills.Local;
            float needs = skills ? skills.NeedsMultiplier : 1f;

            // ---------------------------------------------------------- needs
            float hm = 1f, tm = 1f, fm = 1f;
            if (asleep) { hm = SurvivalRules.SleepHungerMult; tm = SurvivalRules.SleepThirstMult; }
            else if (sprintedThisFrame) { hm = SurvivalRules.SprintHungerMult; tm = SurvivalRules.SprintThirstMult; fm = SurvivalRules.FatigueExertMult; }
            else if (Time.time < exertUntil) { hm = SurvivalRules.ExertHungerMult; tm = SurvivalRules.ExertThirstMult; fm = SurvivalRules.FatigueExertMult; }
            hunger = Mathf.Max(0f, hunger - SurvivalRules.HungerPerHour * needs * hm * hours);
            thirst = Mathf.Max(0f, thirst - SurvivalRules.ThirstPerHour * needs * tm * hours);
            if (asleep) fatigue = Mathf.Max(0f, fatigue - SurvivalRules.SleepRecoveryPerHour * hours);
            else if (SurvivalRules.FatigueOn) fatigue = Mathf.Min(100f, fatigue + SurvivalRules.FatiguePerHour * fm * hours);
            WellFedHours = Mathf.Max(0f, WellFedHours - hours);

            // ---------------------------------------------------------- body
            float bleed = TickWounds(dt, hours);
            TickInfection(hours);
            if (IsDead) return;

            float needDmg = 0f;
            if (HungerLevel >= 4) needDmg += SurvivalRules.StarvingPerMinute / 60f;
            if (ThirstLevel >= 4) needDmg += SurvivalRules.DehydratedPerMinute / 60f;
            if (needDmg > 0f && health <= SurvivalRules.NeedsFloorHealth) needDmg = 0f;
            float dmg = bleed + needDmg;
            if (dmg > 0f && !GodMode)
            {
                health -= dmg * dt;
                if (health <= 0f)
                {
                    Die(bleed >= needDmg ? (Septic && !Bleeding ? "infected wounds" : "blood loss") : HungerLevel >= 4 && ThirstLevel < 4 ? "starvation" : "thirst");
                    return;
                }
            }
            // natural healing: 4 HP an in-game hour when fed and watered, none while bleeding or starving
            if (!Bleeding && dmg <= 0f && health < HealthCap)
            {
                float regen = SurvivalRules.RegenPerHour * Mathf.Min(SurvivalRules.NeedRegen[HungerLevel], SurvivalRules.NeedRegen[ThirstLevel]);
                if (WellFed) regen *= SurvivalRules.WellFedRegen;
                regen *= SurvivalRules.FatigueRegen[FatigueLevel];
                health = Mathf.Min(HealthCap, health + regen * hours);
            }
            // the infection pulls health down to its cap, slowly
            if (health > HealthCap) health = Mathf.MoveTowards(health, HealthCap, 0.5f * dt);

            // ---------------------------------------------------------- stamina
            float cap = StaminaCap;
            staminaDelay -= dt;
            if (staminaDelay <= 0f && !asleep)
            {
                float regen = staminaRegenPerSecond * SurvivalRules.NeedStaminaRegen[WorstNeed] * SurvivalRules.FatigueStaminaRegen[FatigueLevel];
                if (WellFed) regen *= SurvivalRules.WellFedStaminaRegen;
                if (PainLevel >= 3) regen *= 0.85f;
                stamina = Mathf.Min(cap, stamina + regen * dt);
            }
            if (asleep) stamina = cap;
            if (stamina > cap) stamina = cap;
            if (exhausted && stamina > Mathf.Min(25f, cap * 0.5f)) exhausted = false;
        }

        public void DrainSprint(float dt)
        {
            sprintedThisFrame = true;
            if (GodMode) return;
            stamina = Mathf.Max(0f, stamina - sprintStaminaPerSecond * dt);
            staminaDelay = 0.9f;
            if (stamina <= 0.5f) exhausted = true;
        }

        public bool TrySpendStamina(float amount)
        {
            exertUntil = Time.time + SurvivalRules.ExertSeconds;
            if (GodMode) return true;
            if (stamina < amount * 0.5f) return false;
            stamina = Mathf.Max(0f, stamina - amount);
            staminaDelay = 1f;
            if (stamina <= 0.5f) exhausted = true;
            return true;
        }

        /// <summary>
        /// Every hit on the player comes through here (zombies, falls, crashes). The signature is the remaster's, so
        /// zombie, car and controller code is unchanged: what hurt you is worked out from where the hit came from,
        /// and the hit can leave a wound (<see cref="AddWoundFromHit"/>).
        /// </summary>
        public void TakeDamage(float amount, Vector3 from, float bleedChance)
        {
            if (IsDead || GodMode || amount <= 0f) return;
            var src = Classify(from, bleedChance, out Zombie attacker);
            LastHurtSource = src;
            if (PlayerSkills.Local) amount *= PlayerSkills.Local.DamageTakenMultiplier;
            health -= amount;
            HurtFlash = Mathf.Clamp01(HurtFlash + 0.35f + amount / 40f);
            LastDamageFrom = from;
            AudioFX.Play2D("hurt", 0.8f);
            if (controller) { controller.Punch(UnityEngine.Random.Range(-4f, 4f)); controller.Slow(0.7f, 0.55f); }
            AddWoundFromHit(src, amount, bleedChance, attacker);
            if (health <= 0f) Die(src == HurtSource.Zombie ? (attacker ? $"a {attacker.variant.ToString().ToLowerInvariant()}" : "a zombie") : src == HurtSource.Fall ? "a fall" : src == HurtSource.Crash ? "a crash" : "your wounds");
        }

        HurtSource Classify(Vector3 from, float bleedChance, out Zombie attacker)
        {
            attacker = null;
            if (Vehicle.Driven) return HurtSource.Crash;
            if ((from - (transform.position + Vector3.down)).sqrMagnitude < 0.01f && bleedChance <= 0f) return HurtSource.Fall;
            // zombies hit from their own position (Zombie.UpdateAttack passes transform.position)
            var all = Zombie.All;
            for (int i = 0; i < all.Count; i++)
            {
                var z = all[i];
                if (z && !z.IsDead && (z.transform.position - from).sqrMagnitude < 0.04f) { attacker = z; return HurtSource.Zombie; }
            }
            return HurtSource.Other;
        }

        public void Consume(ConsumableDefinition c)
        {
            float before = hunger;
            hunger = Mathf.Clamp(hunger + c.hunger, 0f, 100f);
            thirst = Mathf.Clamp(thirst + c.thirst, 0f, 100f);
            float heal = c.health * (c.health > 0f && PlayerSkills.Local ? PlayerSkills.Local.HealMultiplier : 1f);
            health = Mathf.Clamp(health + heal, 0f, Mathf.Max(HealthCap, Mathf.Min(health, maxHealth)));
            stamina = Mathf.Clamp(stamina + c.stamina, 0f, StaminaCap);
            fatigue = Mathf.Clamp(fatigue - c.fatigue, 0f, 100f);
            if (c.hunger >= SurvivalRules.WellFedMinMeal && hunger >= SurvivalRules.WellFedAt && before < hunger)
            {
                if (!WellFed) GameManager.NotifyThrottled("Well fed. You'll heal and recover faster for a while.", UIStyles.Green);
                WellFedHours = SurvivalRules.WellFedHours;
            }
            ApplyTreatment(c);
            Conditions.Refresh(this);
        }

        public void ResetStats()
        {
            health = maxHealth;
            hunger = 85f;
            thirst = 85f;
            fatigue = SurvivalRules.FatigueOn ? SurvivalRules.FatigueStart : 0f;
            stamina = maxStamina;
            exhausted = false;
            IsDead = false;
            Turned = false;
            CauseOfDeath = "";
            HurtFlash = 0f;
            WellFedHours = 0f;
            ResetWounds();
            Conditions.Refresh(this);
        }

        /// <summary>Waking after a death (SUR8): weak, hungry and thirsty, but clean.</summary>
        public void ResetForRespawn()
        {
            ResetStats();
            health = SurvivalRules.RespawnHealth;
            hunger = Mathf.Min(hunger, SurvivalRules.RespawnNeedsMax);
            thirst = Mathf.Min(thirst, SurvivalRules.RespawnNeedsMax);
            Conditions.Refresh(this);
        }

        void Die(string cause)
        {
            if (IsDead) return;
            health = 0f;
            IsDead = true;
            CauseOfDeath = cause;
            Turned = cause == InfectionDeathCause;
            StopAllBleeding();
            Conditions.Refresh(this);
            Died?.Invoke();
        }
    }
}
