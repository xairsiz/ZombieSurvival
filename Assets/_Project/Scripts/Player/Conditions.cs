using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>One active condition of the player, as the HUD's status strip shows it.</summary>
    public struct ConditionInfo
    {
        /// <summary>Stable id (see <see cref="Conditions"/>).</summary>
        public string id;
        /// <summary>0 = not shown, 1-4 = how bad (or, for a positive condition, 1 = on).</summary>
        public int severity;
        /// <summary>Short state words for the plate, e.g. "Hungry".</summary>
        public string label;
        /// <summary>One line on what it does and what helps.</summary>
        public string tooltip;
        /// <summary>Glyph id for the UI's icon set.</summary>
        public string icon;
        public bool positive;
        /// <summary>Sort order among equal severities (lower first).</summary>
        public int priority;
    }

    /// <summary>
    /// Runtime registry of the player's active conditions (rework 2), filled four times a second by
    /// <see cref="PlayerStats"/>. The survival stream owns the rules; the UI stream's status strip reads this
    /// (bridged at integration). One shape for every condition, Project Zomboid's: a value, four levels, one glyph.
    /// Levels drop only once the value is a margin past the threshold, so plates don't flicker.
    ///
    /// Ids, icon ids and levels:
    /// - hunger (icon hunger): Could eat, Hungry, Weak with hunger, Starving (need 15 / 25 / 45 / 70, i.e. food left 85 / 75 / 55 / 30)
    /// - thirst (thirst): Dry mouth, Thirsty, Dehydrating, Severely dehydrated (need 12 / 25 / 70 / 84, water left 88 / 75 / 30 / 16)
    /// - fatigue (tired): Tired, Weary, Exhausted, Falling asleep (tiredness 60 / 70 / 80 / 90; Hardcore only)
    /// - stamina (stamina): Short of breath, Breathing hard, Winded, Spent (75 / 50 / 25 / 10% of full)
    /// - injured (health): Hurt, Injured, Badly hurt, Critical (health below 80 / 60 / 40 / 25)
    /// - bleeding (bleeding): 1-4 bleeding wounds; a bleeding neck is 4 at once
    /// - pain (pain): Sore, Hurting, Severe pain, Agony (pain 10 / 20 / 50 / 75)
    /// - sick (sick): Queasy, Nauseous, Feverish, Burning up (the zombie infection's stages; never named as such)
    /// - wound_infection (wound_infected): 1-2 septic wounds
    /// - fracture (fracture): 2 splinted, 3 broken
    /// - encumbered (overloaded): Burdened, Heavy load, Overloaded, Barely moving (over 20 / 30 / 40 kg, at 50 kg)
    /// - well_fed (well_fed), positive: after a big meal
    /// - painkillers (pills), positive: pain dulled
    /// </summary>
    public static class Conditions
    {
        public const string Hunger = "hunger", Thirst = "thirst", Fatigue = "fatigue", Stamina = "stamina", Injured = "injured",
            Bleeding = "bleeding", Pain = "pain", Sick = "sick", WoundInfection = "wound_infection", Fracture = "fracture",
            Encumbered = "encumbered", WellFed = "well_fed", Painkillers = "painkillers";

        /// <summary>Every id this registry can report, in priority order.</summary>
        public static readonly string[] AllIds = { Bleeding, Sick, Thirst, Hunger, Pain, Injured, Fracture, WoundInfection, Encumbered, Fatigue, Stamina, WellFed, Painkillers };

        static readonly List<ConditionInfo> active = new List<ConditionInfo>();
        static readonly Dictionary<string, int> levels = new Dictionary<string, int>();
        static readonly List<ConditionInfo> scratch = new List<ConditionInfo>();
        static readonly float[] loadKg = new float[4];

        /// <summary>Active conditions, worst first.</summary>
        public static IReadOnlyList<ConditionInfo> Active => active;
        /// <summary>Raised when a condition appears, goes or changes level.</summary>
        public static event Action Changed;
        /// <summary>Counts changes, for UIs that poll.</summary>
        public static int Version { get; private set; }

        public static int Severity(string id) => levels.TryGetValue(id, out int l) ? l : 0;

        public static bool TryGet(string id, out ConditionInfo info)
        {
            foreach (var c in active) if (c.id == id) { info = c; return true; }
            info = default;
            return false;
        }

        public static void Clear()
        {
            if (active.Count == 0 && levels.Count == 0) return;
            active.Clear();
            levels.Clear();
            Version++;
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ evaluation
        /// <summary>Re-reads the player's state. Cheap; PlayerStats calls it at 4 Hz and after any treatment.</summary>
        public static void Refresh(PlayerStats s)
        {
            if (!s) { Clear(); return; }
            scratch.Clear();
            if (!s.IsDead)
            {
                Falling(Hunger, s.hunger, SurvivalRules.HungerLevels, 2f);
                Falling(Thirst, s.thirst, SurvivalRules.ThirstLevels, 2f);
                if (SurvivalRules.FatigueOn) Rising(Fatigue, s.fatigue, SurvivalRules.FatigueLevels, 2f);
                Falling(Injured, s.health, SurvivalRules.InjuredLevels, 2f);
                Rising(Pain, s.Pain, SurvivalRules.PainLevels, 2f);
                // load levels over 20 / 30 / 40 kg and at 50 (WorldRules RC8), reused array: no allocation at 4 Hz
                loadKg[0] = 20.001f; loadKg[1] = SurvivalRules.NoSprintKg + 0.001f; loadKg[2] = SurvivalRules.SlowKg + 0.001f; loadKg[3] = SurvivalRules.RefuseKg;
                Rising(Encumbered, s.EffectiveLoad, loadKg, 0.5f);
                // stamina against its full size, so a heavy load or hunger shows as less breath
                float st = s.maxStamina > 0f ? s.stamina / s.maxStamina : 1f;
                int stl = SurvivalRules.LevelBelow(st, SurvivalRules.StaminaLevels);
                if (s.Exhausted) stl = Mathf.Max(stl, 3);
                Add(Stamina, stl);
                int bleed = 0;
                foreach (var w in s.Wounds) if (w.bleeding) bleed += w.region == BodyRegion.Head ? 4 : 1;
                Add(Bleeding, Mathf.Min(4, bleed));
                Add(Sick, s.InfectionLevel);
                Add(WoundInfection, Mathf.Min(2, s.SepticWounds));
                Add(Fracture, s.HasFracture(true) || s.HasFracture(false) ? (s.LegBroken || Unsplinted(s) ? 3 : 2) : 0);
                Add(WellFed, s.WellFed ? 1 : 0);
                Add(Painkillers, s.PainkillerHours > 0f ? 1 : 0);
            }
            scratch.Sort((a, b) =>
            {
                if (a.positive != b.positive) return a.positive ? 1 : -1;
                int d = b.severity.CompareTo(a.severity);
                return d != 0 ? d : a.priority.CompareTo(b.priority);
            });
            bool changed = scratch.Count != active.Count;
            for (int i = 0; !changed && i < scratch.Count; i++)
                changed = scratch[i].id != active[i].id || scratch[i].severity != active[i].severity;
            if (!changed) return;
            active.Clear();
            active.AddRange(scratch);
            levels.Clear();
            foreach (var c in active) levels[c.id] = c.severity;
            Version++;
            Changed?.Invoke();
        }

        static bool Unsplinted(PlayerStats s)
        {
            foreach (var w in s.Wounds) if (w.type == WoundType.Fracture && !w.splinted) return true;
            return false;
        }

        /// <summary>A need that is worse the lower it gets. The level only drops once the value is a margin back above.</summary>
        static void Falling(string id, float value, float[] thresholds, float margin)
        {
            int raw = SurvivalRules.LevelBelow(value, thresholds);
            int prev = Severity(id);
            if (raw < prev) raw = Mathf.Max(raw, Mathf.Min(prev, SurvivalRules.LevelBelow(value - margin, thresholds)));
            Add(id, raw);
        }

        /// <summary>A value that is worse the higher it gets.</summary>
        static void Rising(string id, float value, float[] thresholds, float margin)
        {
            int raw = SurvivalRules.LevelAbove(value, thresholds);
            int prev = Severity(id);
            if (raw < prev) raw = Mathf.Max(raw, Mathf.Min(prev, SurvivalRules.LevelAbove(value + margin, thresholds)));
            Add(id, raw);
        }

        static void Add(string id, int severity)
        {
            if (severity <= 0) return;
            severity = Mathf.Clamp(severity, 1, 4);
            scratch.Add(new ConditionInfo
            {
                id = id,
                severity = severity,
                label = Label(id, severity),
                tooltip = Tooltip(id, severity),
                icon = Icon(id),
                positive = id == WellFed || id == Painkillers,
                priority = Array.IndexOf(AllIds, id),
            });
        }

        // ------------------------------------------------------------------ words (original wording)
        public static string Icon(string id)
        {
            switch (id)
            {
                case Fatigue: return "tired";
                case Injured: return "health";
                case WoundInfection: return "wound_infected";
                case Encumbered: return "overloaded";
                case Painkillers: return "pills";
                default: return id;
            }
        }

        static readonly Dictionary<string, string[]> labels = new Dictionary<string, string[]>
        {
            { Hunger, new[] { "Could eat", "Hungry", "Weak with hunger", "Starving" } },
            { Thirst, new[] { "Dry mouth", "Thirsty", "Dehydrating", "Severely dehydrated" } },
            { Fatigue, new[] { "Tired", "Weary", "Exhausted", "Falling asleep" } },
            { Stamina, new[] { "Short of breath", "Breathing hard", "Winded", "Spent" } },
            { Injured, new[] { "Hurt", "Injured", "Badly hurt", "Critical" } },
            { Bleeding, new[] { "Bleeding", "Bleeding heavily", "Losing a lot of blood", "Bleeding out" } },
            { Pain, new[] { "Sore", "Hurting", "Severe pain", "Agony" } },
            { Sick, new[] { "Queasy", "Nauseous", "Feverish", "Burning up" } },
            { WoundInfection, new[] { "Infected wound", "Infected wounds", "Infected wounds", "Infected wounds" } },
            { Fracture, new[] { "Splinted", "Splinted", "Broken bone", "Broken bone" } },
            { Encumbered, new[] { "Burdened", "Heavy load", "Overloaded", "Barely moving" } },
            { WellFed, new[] { "Well fed", "Well fed", "Well fed", "Well fed" } },
            { Painkillers, new[] { "Painkillers", "Painkillers", "Painkillers", "Painkillers" } },
        };

        public static string Label(string id, int severity) => labels.TryGetValue(id, out var l) ? l[Mathf.Clamp(severity, 1, 4) - 1] : id;

        public static string Tooltip(string id, int severity)
        {
            switch (id)
            {
                case Hunger: return severity >= 4 ? "Starving: no healing, weak swings, and you are losing health. Eat now." : severity >= 3 ? "No healing, less stamina, weaker swings. Eat something." : severity >= 2 ? "Healing at half speed, a little less stamina." : "Healing a little slower. You could eat.";
                case Thirst: return severity >= 4 ? "Severely dehydrated: you are losing health. Drink now." : severity >= 3 ? "No healing, less stamina, weaker swings. Drink something." : severity >= 2 ? "Healing at half speed, a little less stamina." : "Healing a little slower. You could drink.";
                case Fatigue: return severity >= 4 ? "No sprinting, slow healing. Sleep, or find coffee." : severity >= 3 ? "Stamina comes back slowly and swings are weaker. Sleep soon." : severity >= 2 ? "Stamina comes back slower. Sleep in a car or a sleeping bag." : "You will need sleep before long.";
                case Stamina: return severity >= 3 ? "Out of breath: stop and recover before you sprint again." : "Stop running to catch your breath. Carrying less helps.";
                case Injured: return severity >= 4 ? "You will die from the next few hits. Get somewhere safe." : "Health comes back slowly when you are fed, watered and not bleeding.";
                case Bleeding: return severity >= 4 ? "Bleeding badly: bandage it now." : "You are losing health. A bandage stops one wound.";
                case Pain: return severity >= 4 ? "Agony: no sprinting, slower moves. Take painkillers." : severity >= 2 ? "Too much pain to sleep. Painkillers help for a few hours." : "Your wounds hurt.";
                case Sick: return severity >= 3 ? "Fever. You can't heal past a point. Something is very wrong." : "You feel unwell. It might pass.";
                case WoundInfection: return "A wound has gone bad: it hurts and won't heal. Clean it with antiseptic or take antibiotics.";
                case Fracture: return severity >= 3 ? "A broken bone: slow, no sprinting with a broken leg, weak swings with a broken arm. Splint it." : "Splinted: it will knit in about a day.";
                // the kg follow WorldRules (whole numbers, so the culture never adds a separator)
                case Encumbered: return severity >= 4 ? $"{SurvivalRules.RefuseKg:0} kg: you can't pick up anything more. Drop something." : severity >= 3 ? $"Over {SurvivalRules.SlowKg:0} kg: you walk slower and tire fast." : severity >= 2 ? $"Over {SurvivalRules.NoSprintKg:0} kg: too heavy to sprint." : "Over 20 kg: less stamina for every kilo.";
                case WellFed: return "A good meal: you heal and get your breath back faster.";
                case Painkillers: return "Pain dulled for a few hours.";
                default: return "";
            }
        }

        /// <summary>One line per active condition, for logs and tests.</summary>
        public static string Describe()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in active) sb.Append(c.id).Append(':').Append(c.severity).Append(' ');
            return sb.ToString().TrimEnd();
        }
    }
}
