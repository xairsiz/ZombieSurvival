using UnityEngine;

namespace ZS
{
    /// <summary>
    /// How the world gets harder day by day (third playtest: "harder day by day, new zombies after certain days, every
    /// 5 or 10 days a wave with hordes or bosses, different and harder each time"). Pure rules, no state: the
    /// <see cref="ZombieDirector"/> applies them. Tune here.
    /// </summary>
    public static class Progression
    {
        // ------------------------------------------------------------------ new types
        /// <summary>First day a type turns up in the open world. Uniformed zombies belong to their sites and are always there.</summary>
        public static int UnlockDay(ZombieVariant v)
        {
            switch (v)
            {
                case ZombieVariant.Blind: return 2;
                case ZombieVariant.Brute: return 3;
                case ZombieVariant.Hound: return 3;
                case ZombieVariant.Giant: return 6;
                default: return 1;
            }
        }

        public static bool Unlocked(ZombieVariant v, int day) => day >= UnlockDay(v);

        /// <summary>What the dawn announcement says on a day something new appears, or null.</summary>
        public static string NewThreats(int day)
        {
            switch (day)
            {
                case 2: return "THE BLIND ONES ARE OUT · STAY QUIET";
                case 3: return "BRUTES AND INFECTED DOGS HAVE BEEN SEEN";
                case 6: return "SOMETHING HUGE WALKS THE STREETS";
                default: return null;
            }
        }

        // ------------------------------------------------------------------ every zombie a little worse each day
        public static float HealthScale(int day) => Mathf.Min(2.2f, 1f + 0.06f * (day - 1));
        public static float DamageScale(int day) => Mathf.Min(1.8f, 1f + 0.04f * (day - 1));
        public static float SpeedScale(int day) => Mathf.Min(1.2f, 1f + 0.015f * (day - 1));

        // ------------------------------------------------------------------ horde nights
        // Rework 2 (master plan RC4): a reduced horde on night 2, then one every 4 days; the Behemoth on day 10 and then
        // every 8 (Survivor; Story 3 / 5, Hardcore 2 / 3). The first peak lands inside a new player's first two hours.
        // WorldRules.newHordeCalendar off brings back the remaster's calendar: every 5th day, a boss every second horde.
        /// <summary>The remaster's horde interval (WorldRules.newHordeCalendar off).</summary>
        public const int HordeEvery = 5;
        static bool NewCalendar => WorldRules.Active.newHordeCalendar;
        static int FirstHorde => NewCalendar ? Mathf.Max(1, WorldRules.Active.firstHordeDay) : HordeEvery;
        static int HordeGap => NewCalendar ? Mathf.Max(1, WorldRules.Active.hordeInterval) : HordeEvery;
        static int FirstBehemoth => NewCalendar ? Mathf.Max(1, WorldRules.Active.behemothFirstDay) : 2 * HordeEvery;
        static int BehemothGap => NewCalendar ? Mathf.Max(1, WorldRules.Active.behemothInterval) : 2 * HordeEvery;

        public static bool IsHordeDay(int day) => day >= FirstHorde && (day - FirstHorde) % HordeGap == 0;
        /// <summary>Horde nights that have come by this day, tonight's included (0 before the first).</summary>
        public static int HordeNumber(int day) => day < FirstHorde ? 0 : (day - FirstHorde) / HordeGap + 1;
        /// <summary>The day of horde night n.</summary>
        public static int HordeDay(int n) => FirstHorde + (Mathf.Max(1, n) - 1) * HordeGap;
        /// <summary>Days until the next horde night (0 = tonight).</summary>
        public static int DaysToHorde(int day) => day < FirstHorde ? FirstHorde - day : (HordeGap - (day - FirstHorde) % HordeGap) % HordeGap;
        /// <summary>Behemoth days that have come by this day.</summary>
        public static int BehemothsBy(int day) => day < FirstBehemoth ? 0 : (day - FirstBehemoth) / BehemothGap + 1;
        /// <summary>Horde night n ends with the Behemoth when a Behemoth day has come since the last horde night (with
        /// Survivor's numbers the Behemoth days are horde nights).</summary>
        public static bool IsBehemothNight(int n) => n >= 1 && BehemothsBy(HordeDay(n)) > (n > 1 ? BehemothsBy(HordeDay(n - 1)) : 0);

        public struct HordePlan
        {
            public int number, waves, waveSize, bossWave, bossNumber;
            public float interval, runner, brute, hound, blind, giant;
            public bool boss;

            public ZombieVariant Pick()
            {
                float r = Random.value;
                if ((r -= runner) < 0) return ZombieVariant.Runner;
                if ((r -= brute) < 0) return ZombieVariant.Brute;
                if ((r -= hound) < 0) return ZombieVariant.Hound;
                if ((r -= blind) < 0) return ZombieVariant.Blind;
                if ((r -= giant) < 0) return ZombieVariant.Giant;
                return ZombieVariant.Walker;
            }
        }

        /// <summary>
        /// Horde night n (day <see cref="HordeDay"/>). Each one has more and bigger waves and a nastier mix; a Behemoth
        /// night ends with a boss that is stronger each time. Under the rework 2 calendar the first night is a reduced
        /// one (3 waves of 10 walkers) and night n hits as hard as the remaster's night n - 1, so the steps come sooner
        /// but no step is steeper.
        /// </summary>
        public static HordePlan Plan(int n)
        {
            n = Mathf.Max(1, n);
            int s = NewCalendar ? n - 1 : n;
            var p = new HordePlan
            {
                number = n,
                boss = IsBehemothNight(n),
                bossNumber = Mathf.Max(1, BehemothsBy(HordeDay(n))),
            };
            if (s <= 0)
            {
                p.waves = 3;
                p.waveSize = 10;
                p.interval = 95f;
            }
            else
            {
                p.waves = Mathf.Min(9, 3 + s);
                p.waveSize = Mathf.Min(34, 9 + 4 * s);
                p.interval = Mathf.Max(60f, 95f - 5f * s);
                p.runner = Mathf.Min(0.35f, 0.10f + 0.05f * s);
                p.brute = Mathf.Min(0.20f, 0.03f + 0.03f * s);
                p.hound = s >= 2 ? Mathf.Min(0.20f, 0.05f * s) : 0f;
                p.blind = s >= 3 ? 0.08f : 0f;
                p.giant = s >= 3 ? Mathf.Min(0.06f, 0.015f * (s - 2)) : 0f;
            }
            p.bossWave = Mathf.Max(1, p.waves - 1);
            return p;
        }

        // ------------------------------------------------------------------ experience
        public static int KillXp(Zombie z)
        {
            if (!z) return 0;
            if (z.isBoss) return 400 * Mathf.Max(1, z.bossNumber);
            switch (z.variant)
            {
                case ZombieVariant.Runner: case ZombieVariant.Blind: return 14;
                case ZombieVariant.Hound: return 12;
                case ZombieVariant.Brute: return 30;
                case ZombieVariant.Giant: return 70;
                case ZombieVariant.Police: case ZombieVariant.Soldier: case ZombieVariant.Firefighter: return 16;
                default: return 8;
            }
        }

        /// <summary>Search XP is 1, first search only (rework 2, master plan RC15: it was 3 on every search, which paid
        /// for farming refills).</summary>
        public static int SearchXp => WorldRules.Active.searchXp;
        public const int CraftXp = 6, RepairXp = 4, CarRepairXp = 20;
        /// <summary>Mechanics trade XP for fixing a car (rework 2; Vehicle.cs calls PlayerSkills.Local.Practice with it at integration).</summary>
        public const int CarRepairPracticeXp = 60;
        public static int HordeSurvivedXp(int n) => 150 * Mathf.Max(1, n);
    }
}
