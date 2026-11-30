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
        public const int HordeEvery = 5;
        public static bool IsHordeDay(int day) => day > 0 && day % HordeEvery == 0;
        public static int HordeNumber(int day) => day / HordeEvery;
        /// <summary>Days until the next horde night (0 = tonight).</summary>
        public static int DaysToHorde(int day) => (HordeEvery - day % HordeEvery) % HordeEvery;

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
        /// Horde night N (day 5N). Each one has more and bigger waves and a nastier mix; every second one (day 10, 20...)
        /// ends with a boss that is stronger each time.
        /// </summary>
        public static HordePlan Plan(int n)
        {
            n = Mathf.Max(1, n);
            var p = new HordePlan
            {
                number = n,
                waves = Mathf.Min(9, 3 + n),
                waveSize = Mathf.Min(34, 9 + 4 * n),
                interval = Mathf.Max(60f, 95f - 5f * n),
                runner = Mathf.Min(0.35f, 0.10f + 0.05f * n),
                brute = Mathf.Min(0.20f, 0.03f + 0.03f * n),
                hound = n >= 2 ? Mathf.Min(0.20f, 0.05f * n) : 0f,
                blind = n >= 3 ? 0.08f : 0f,
                giant = n >= 3 ? Mathf.Min(0.06f, 0.015f * (n - 2)) : 0f,
                boss = n % 2 == 0,
                bossNumber = n / 2,
            };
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
        public const int SearchXp = 1, CraftXp = 6, RepairXp = 4, CarRepairXp = 20;
        /// <summary>Mechanics trade XP for fixing a car (rework 2; Vehicle.cs calls PlayerSkills.Local.Practice with it at integration).</summary>
        public const int CarRepairPracticeXp = 60;
        public static int HordeSurvivedXp(int n) => 150 * Mathf.Max(1, n);
    }
}
