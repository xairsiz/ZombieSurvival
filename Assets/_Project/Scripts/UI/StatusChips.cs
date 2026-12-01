using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Status chips (the master plan's condition chips, UI3), rework 2 (UI006). A generic board of conditions that any
    /// system can raise: <c>StatusChips.Set("thirst", 3, "Parched", "Stamina comes back at half speed.")</c>, then
    /// <c>StatusChips.Clear("thirst")</c> when it passes. Only conditions that are not fine show, ranked by level.
    ///
    /// Levels run 1 (mild) to 4 (dire). The HUD draws each as a dark plate with the condition's glyph in ink; the level
    /// shows by the frame's colour (ink, amber, red, red with a red fill and a pulse at 4) and by 1-4 pips, never by
    /// colour alone. Positive conditions (<see cref="SetPositive"/>) get a round plate with a blue frame.
    ///
    /// The glyph is looked up by id: the built-in set is in <see cref="Glyphs"/> (hunger, thirst, stamina, health,
    /// bleeding, injured, pain, infected, tired, cold, hot, wet, heavy, panic, torch, noise); a new id can bring its
    /// own texture with <see cref="RegisterIcon"/>, or borrow one with <see cref="Alias"/>.
    ///
    /// The HUD feeds hunger, thirst, stamina, health and bleeding from PlayerStats itself (StatusFeed). As soon as
    /// another system calls Set or Clear for one of those ids, it owns it and the built-in feed leaves it alone;
    /// <see cref="Release"/> hands it back.
    /// </summary>
    public static class StatusChips
    {
        public const int MaxLevel = 4;

        public class Entry
        {
            public string id;
            public int level;
            public string label;
            public string tooltip;
            public bool positive;
            /// <summary>Unscaled time the entry appeared or changed level (the HUD shakes it and names it for 3 s).</summary>
            public float changedAt;
            public int rise;   // +1 when the level went up at changedAt, -1 down, 0 new
            /// <summary>How fast the stat behind it moves: -3..3 chevrons, minus = falling (research S7, trend arrows).</summary>
            public int trend;
        }

        /// <summary>Trend chevrons for a condition: -3..3, negative when its stat is falling. 0 hides them.</summary>
        public static void SetTrend(string id, int trend)
        {
            if (id != null && active.TryGetValue(id, out var e)) e.trend = Mathf.Clamp(trend, -3, 3);
        }

        static readonly Dictionary<string, Entry> active = new Dictionary<string, Entry>();
        static readonly List<Entry> sorted = new List<Entry>();
        static readonly HashSet<string> external = new HashSet<string>();
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, string> aliases = new Dictionary<string, string>();
        static bool dirty;

        /// <summary>Glyph names other systems use, mapped onto this set (the survival stream's Conditions use these).</summary>
        static readonly Dictionary<string, string> builtInAliases = new Dictionary<string, string>
        {
            ["fatigue"] = "tired", ["injured_health"] = "health", ["sick"] = "infected", ["wound_infected"] = "infected",
            ["wound_infection"] = "infected", ["fracture"] = "injured", ["overloaded"] = "heavy", ["encumbered"] = "heavy",
            ["well_fed"] = "hunger", ["painkillers"] = "pills", ["hypothermia"] = "cold", ["hyperthermia"] = "hot",
        };

        // ------------------------------------------------------------------ mirroring another registry
        static readonly HashSet<string> mirrored = new HashSet<string>(), mirroredNow = new HashSet<string>();

        /// <summary>
        /// Mirrors a whole external status registry each tick, e.g. the survival stream's Conditions:
        /// <code>StatusChips.BeginMirror(); foreach (var c in Conditions.Active) StatusChips.Mirror(c.id, c.severity, c.label, c.tooltip, c.icon, c.positive, c.priority); StatusChips.EndMirror();</code>
        /// Ids that were mirrored last time but not this time are cleared. Turn the HUD's own feed off with
        /// <see cref="StatusFeed.Enabled"/> = false when the registry covers hunger, thirst, stamina, health and bleeding.
        /// </summary>
        public static void BeginMirror() => mirroredNow.Clear();

        public static void Mirror(string id, int level, string label, string tooltip, string glyph = null, bool positive = false, int order = -1)
        {
            if (string.IsNullOrEmpty(id)) return;
            mirroredNow.Add(id);
            if (!string.IsNullOrEmpty(glyph) && glyph != id) Alias(id, glyph);
            if (order >= 0 && (!priority.TryGetValue(id, out int p) || p != order)) SetPriority(id, order);
            if (positive) SetPositive(id, label, tooltip); else Set(id, level, label, tooltip);
        }

        public static void EndMirror()
        {
            foreach (var id in mirrored) if (!mirroredNow.Contains(id)) Clear(id);
            mirrored.Clear();
            foreach (var id in mirroredNow) mirrored.Add(id);
        }

        /// <summary>Draw order between equal levels: lower comes first. Unknown ids sort after these.</summary>
        static readonly Dictionary<string, int> priority = new Dictionary<string, int>
        {
            // the master plan's order (UI3): Bleeding > Infection/Sick > Thirst > Hunger > Pain > Panic > Injured > Overloaded > Winded
            ["bleeding"] = 0, ["infected"] = 1, ["sick"] = 1, ["thirst"] = 2, ["hunger"] = 3, ["pain"] = 4, ["panic"] = 5,
            ["health"] = 6, ["injured"] = 6, ["fracture"] = 6, ["heavy"] = 7, ["overloaded"] = 7, ["encumbered"] = 7, ["stamina"] = 8,
            ["cold"] = 9, ["hot"] = 10, ["wet"] = 11, ["tired"] = 12, ["fatigue"] = 12,
        };

        /// <summary>Raised whenever a condition appears, changes level or goes (the HUD plays a soft tick on a rise).</summary>
        public static event System.Action<Entry> Changed;

        // play mode may start without a domain reload: start every session with an empty board
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active.Clear(); sorted.Clear(); external.Clear(); icons.Clear(); aliases.Clear(); mirrored.Clear(); mirroredNow.Clear();
            dirty = false;
            Changed = null;
        }

        /// <summary>Raises or updates a condition. level 1..4; 0 or less clears it.</summary>
        public static void Set(string id, int level, string label, string tooltip)
        {
            if (string.IsNullOrEmpty(id)) return;
            external.Add(id);
            Apply(id, level, label, tooltip, false);
        }

        /// <summary>A good condition (well fed, torch on): round plate, blue frame, no level.</summary>
        public static void SetPositive(string id, string label, string tooltip)
        {
            if (string.IsNullOrEmpty(id)) return;
            external.Add(id);
            Apply(id, 1, label, tooltip, true);
        }

        public static void Clear(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            external.Add(id);
            Remove(id);
        }

        /// <summary>Gives a built-in id (hunger, thirst, stamina, health, bleeding, torch) back to the HUD's own feed.</summary>
        public static void Release(string id) => external.Remove(id);

        /// <summary>True once some system other than the built-in feed has set or cleared this id.</summary>
        public static bool IsExternal(string id) => external.Contains(id);

        public static void ClearAll()
        {
            active.Clear();
            sorted.Clear();
            dirty = false;
        }

        /// <summary>A texture for a new id (white glyph on clear, square; drawn tinted).</summary>
        public static void RegisterIcon(string id, Texture2D icon)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (icon) icons[id] = icon; else icons.Remove(id);
        }

        /// <summary>Use another id's glyph for this one ("hypothermia" -> "cold").</summary>
        public static void Alias(string id, string glyphId)
        {
            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(glyphId)) aliases[id] = glyphId;
        }

        /// <summary>Order among conditions of the same level (lower first).</summary>
        public static void SetPriority(string id, int value) { if (!string.IsNullOrEmpty(id)) { priority[id] = value; dirty = true; } }

        public static Texture2D Icon(string id)
        {
            if (id != null && icons.TryGetValue(id, out var t) && t) return t;
            // An alias set with Alias() (or by Mirror) wins even over a glyph of the same name: the survival stream's
            // "injured" asks for the heart, while this set's own "injured" glyph is the cracked bone. Built-in
            // aliases only fill in names that are not glyphs. An alias may lead to a registered texture, a glyph or
            // another alias ("painkillers" -> "pills").
            // Explicit aliases chain (up to three hops); a built-in alias is one final hop to a glyph, so "fracture"
            // stays the cracked bone even when "injured" has been pointed at the heart.
            for (int hop = 0; hop < 3 && id != null; hop++)
            {
                if (!aliases.TryGetValue(id, out var a) || a == id) break;
                id = a;
                if (icons.TryGetValue(id, out t) && t) return t;
            }
            if (id != null && !Glyphs.Has(id) && builtInAliases.TryGetValue(id, out var b)) id = b;
            return Glyphs.Get(Glyphs.Has(id) ? id : "generic");
        }

        public static int Level(string id) => id != null && active.TryGetValue(id, out var e) ? e.level : 0;
        public static bool TryGet(string id, out Entry e) => active.TryGetValue(id ?? "", out e);
        public static int Count => active.Count;

        /// <summary>Active conditions: negatives by level (highest first), then priority, then positives.</summary>
        public static IReadOnlyList<Entry> Active
        {
            get
            {
                if (dirty)
                {
                    sorted.Clear();
                    sorted.AddRange(active.Values);
                    sorted.Sort(Compare);
                    dirty = false;
                }
                return sorted;
            }
        }

        static int Compare(Entry a, Entry b)
        {
            if (a.positive != b.positive) return a.positive ? 1 : -1;
            if (a.level != b.level) return b.level.CompareTo(a.level);
            int pa = priority.TryGetValue(a.id, out int x) ? x : 50, pb = priority.TryGetValue(b.id, out int y) ? y : 50;
            if (pa != pb) return pa.CompareTo(pb);
            return string.CompareOrdinal(a.id, b.id);
        }

        /// <summary>The built-in feed's way in: does nothing for an id another system owns.</summary>
        internal static void Feed(string id, int level, string label, string tooltip, bool positive = false)
        {
            if (external.Contains(id)) return;
            if (level <= 0) Remove(id);
            else Apply(id, level, label, tooltip, positive);
        }

        static void Apply(string id, int level, string label, string tooltip, bool positive)
        {
            if (level <= 0) { Remove(id); return; }
            level = Mathf.Clamp(level, 1, MaxLevel);
            if (active.TryGetValue(id, out var e))
            {
                bool levelChanged = e.level != level;
                if (levelChanged) { e.rise = level > e.level ? 1 : -1; e.changedAt = Time.unscaledTime; }
                e.level = level; e.label = label; e.tooltip = tooltip; e.positive = positive;
                if (levelChanged) { dirty = true; Changed?.Invoke(e); }
                return;
            }
            e = new Entry { id = id, level = level, label = label, tooltip = tooltip, positive = positive, changedAt = Time.unscaledTime, rise = 0 };
            active[id] = e;
            dirty = true;
            Changed?.Invoke(e);
        }

        static void Remove(string id)
        {
            if (!active.TryGetValue(id, out var e)) return;
            active.Remove(id);
            dirty = true;
            e.level = 0;
            Changed?.Invoke(e);
        }
    }

    /// <summary>
    /// The HUD's own feed into <see cref="StatusChips"/> from PlayerStats (4 times a second). The levels re-express the
    /// rules that are already in PlayerStats, so each step means something happens: health stops coming back when
    /// food or water drop to 60 or below, stamina comes back at half speed under 20, and at 0 you lose health.
    /// </summary>
    public static class StatusFeed
    {
        // thresholds on 0..100 (100 = full); level n applies at or below T[n-1]
        public static readonly float[] NeedSteps = { 60f, 35f, 20f, 0.001f };
        public static readonly float[] HealthSteps = { 75f, 50f, 25f, 10f };

        static readonly string[] hungerNames = { "Peckish", "Hungry", "Famished", "Starving" };
        static readonly string[] thirstNames = { "Dry", "Thirsty", "Parched", "Dehydrated" };
        static readonly string[] healthNames = { "Hurt", "Injured", "Badly hurt", "Critical" };

        public static int NeedLevel(float v)
        {
            int lvl = 0;
            for (int i = 0; i < NeedSteps.Length; i++) if (v <= NeedSteps[i]) lvl = i + 1;
            return lvl;
        }

        public static int HealthLevel(float hp, float max)
        {
            float pct = hp / Mathf.Max(1f, max) * 100f;
            int lvl = 0;
            for (int i = 0; i < HealthSteps.Length; i++) if (pct <= HealthSteps[i]) lvl = i + 1;
            return lvl;
        }

        /// <summary>Turn the built-in feed off when another registry (the survival stream's Conditions) mirrors
        /// everything into <see cref="StatusChips"/> instead.</summary>
        public static bool Enabled = true;

        static float lastAt = -1f, lastHealth, healthRate;

        public static void FromStats(PlayerStats s)
        {
            if (!s || !Enabled) return;
            if (s.IsDead) { StatusChips.ClearAll(); return; }

            int h = NeedLevel(s.hunger);
            StatusChips.Feed("hunger", h, h > 0 ? hungerNames[h - 1] : null, h switch
            {
                1 => "Your wounds stop healing on their own until you eat.",
                2 => "Your wounds will not heal until you eat.",
                3 => "Stamina comes back at half speed. Eat something soon.",
                4 => "Starving: you are losing health until you eat.",
                _ => null
            });

            int t = NeedLevel(s.thirst);
            StatusChips.Feed("thirst", t, t > 0 ? thirstNames[t - 1] : null, t switch
            {
                1 => "Your wounds stop healing on their own until you drink.",
                2 => "Your wounds will not heal until you drink.",
                3 => "Stamina comes back at half speed. Drink something soon.",
                4 => "Dehydrated: you are losing health until you drink.",
                _ => null
            });

            float st = s.stamina / Mathf.Max(1f, s.maxStamina);
            int w = !s.CanSprint ? 3 : st < 0.25f ? 2 : st < 0.5f ? 1 : 0;
            StatusChips.Feed("stamina", w, w == 3 ? "Spent" : w == 2 ? "Winded" : "Breathing hard", w switch
            {
                1 => "Breathing hard. Stamina comes back once you stop running.",
                2 => "Winded: little stamina left for sprinting or swinging.",
                3 => "Spent: you cannot sprint until you get your breath back.",
                _ => null
            });

            // health's trend: an exponential average of its rate over about 2 s; 1 chevron at 0.2 HP/s, 2 at 1, 3 at 3
            float now = Time.time, dt = Mathf.Max(0.01f, now - lastAt);
            if (lastAt > 0f && dt < 2f) healthRate += ((s.health - lastHealth) / dt - healthRate) * (1f - Mathf.Exp(-dt / 2f));
            lastAt = now; lastHealth = s.health;
            float ar = Mathf.Abs(healthRate);
            int hpTrend = (ar >= 3f ? 3 : ar >= 1f ? 2 : ar >= 0.2f ? 1 : 0) * (healthRate < 0f ? -1 : 1);

            int hp = HealthLevel(s.health, s.maxHealth);
            StatusChips.Feed("health", hp, hp > 0 ? healthNames[hp - 1] : null, hp switch
            {
                1 => "Health comes back slowly while you are fed, watered and not bleeding.",
                2 => "Injured. Rest fed and watered, or use painkillers or a first-aid kit.",
                3 => "Badly hurt. Use a first-aid kit and keep out of fights.",
                4 => "Critical. One more hit could finish you.",
                _ => null
            });
            if (!StatusChips.IsExternal("health")) StatusChips.SetTrend("health", hpTrend);

            StatusChips.Feed("bleeding", s.bleeding ? 3 : 0, "Bleeding", "You are losing health. Use a bandage or a first-aid kit.");

            var fl = Flashlight.I;
            bool torch = fl && fl.On;
            StatusChips.Feed("torch", torch ? 1 : 0, "Torch on", "Lights your way, and lets the dead see you from further off at night.", true);
        }
    }
}
