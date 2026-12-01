using UnityEngine;

namespace ZS
{
    /// <summary>Where you last slept: you wake there after dying (rework 2, Unturned's bed claim; a car is a field camp).</summary>
    public struct RestPoint
    {
        public bool set;
        public Vector3 position;
        public float yaw;
        /// <summary>Slept in a car: you wake beside it, wherever it is now.</summary>
        public Vehicle car;
    }

    /// <summary>
    /// Sleeping (rework 2). Tiredness only goes away with sleep or caffeine. Sleep needs nothing hunting you within
    /// 25 m, no bleeding, pain below "hurting" and no horde tonight; then the clock skips ahead while the body rests,
    /// heals, gets hungry and thirsty (at half and a third of the waking rate) and the infection, if any, carries on.
    /// Sleep from a sleeping bag anywhere, or in a car.
    /// </summary>
    public partial class PlayerStats
    {
        public RestPoint LastRest { get; private set; }

        public void ClearRestPoint() => LastRest = default;

        /// <summary>Why you can't sleep now, or null.</summary>
        public string WhyCantSleep()
        {
            if (IsDead) return "You're dead.";
            if (!SurvivalRules.SleepOn) return "Sleeping is switched off in these world rules.";
            if (!SleepyHour && fatigue < SurvivalRules.SleepMinFatigue) return "You're not tired enough to sleep.";
            if (Bleeding) return "Stop the bleeding first.";
            if (PainLevel >= 2) return "You're in too much pain to sleep.";
            var director = ZombieDirector.I;
            if (director && director.HordeNightActive) return "Not with the horde out there.";
            var clock = DayNightCycle.I;
            if (clock && Progression.IsHordeDay(clock.Day) && clock.Hour >= 18f) return "The horde comes tonight. Stay awake.";
            foreach (var z in Zombie.All)
                if (z && !z.IsDead && (z.transform.position - transform.position).sqrMagnitude < SurvivalRules.SleepSafeRadius * SurvivalRules.SleepSafeRadius)
                    return "Not with the dead this close.";
            return null;
        }

        /// <summary>Night-time: sleeping is allowed from 20:00 to dawn even when not tired (SUR16).</summary>
        static bool SleepyHour
        {
            get
            {
                var clock = DayNightCycle.I;
                return clock && (clock.Hour >= SurvivalRules.SleepFromHour || clock.Hour < SurvivalRules.WakeHour);
            }
        }

        /// <summary>Hours a sleep would last now: until rested when tired, else until 06:00; one to ten hours.</summary>
        public float SleepHours
        {
            get
            {
                float h = Mathf.Ceil(fatigue / SurvivalRules.SleepRecoveryPerHour);
                var clock = DayNightCycle.I;
                if (clock && SleepyHour)
                {
                    float toDawn = SurvivalRules.WakeHour - clock.Hour;
                    if (toDawn <= 0f) toDawn += 24f;
                    h = Mathf.Max(h, Mathf.Ceil(toDawn * 4f) / 4f);
                }
                return Mathf.Clamp(h, 1f, SurvivalRules.SleepMaxHours);
            }
        }

        /// <summary>Sleeps until rested (or nine hours). Returns the hours slept, 0 if you couldn't.</summary>
        public float Sleep()
        {
            string why = WhyCantSleep();
            if (why != null) { GameManager.NotifyThrottled(why, UIStyles.Muted); return 0f; }
            float hours = SleepHours;
            const float step = 0.25f;
            for (float done = 0f; done < hours - 0.001f && !IsDead; done += step)
                Tick(step * SurvivalRules.RealSecondsPerHour, step, true);    // the real seconds of an in-game quarter hour
            var clock = DayNightCycle.I;
            if (clock)
            {
                clock.SetHour(clock.Hour + hours);
                lastClockHour = clock.Hour;
            }
            var car = Vehicle.Driven;
            LastRest = new RestPoint { set = true, position = transform.position, yaw = transform.eulerAngles.y, car = car };
            if (!IsDead)
            {
                AudioFX.Play2D("ui_click", 0.4f);
                GameManager.Notify($"You slept {hours:0} hours{(car ? " in the car" : "")}. You'll wake here if you die.", UIStyles.Muted);
            }
            Conditions.Refresh(this);
            return hours;
        }
    }
}
