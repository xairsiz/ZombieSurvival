using UnityEngine;

namespace ZS
{
    public enum ReloadStyle { Magazine, Revolver, Shells }

    /// <summary>One sound in a reload, at a fraction of the full (empty-gun) reload time.</summary>
    public struct ReloadEvent
    {
        public float t;
        public string sound;
        public float volume;
        public bool emptyOnly;   // the slide, bolt or charging handle: only when the gun ran dry
        public ReloadEvent(float t, string sound, float volume = 0.7f, bool emptyOnly = false)
        {
            this.t = t; this.sound = sound; this.volume = volume; this.emptyOnly = emptyOnly;
        }
    }

    /// <summary>
    /// How one gun reloads (third playtest: "accurate reload animations"). Times are fractions of the full reload,
    /// the one from empty; a reload with rounds still in skips the slide or bolt and ends at tacticalFactor.
    /// Magazine guns: release, the old magazine drops away, the hand fetches a new one, seats it, then (from empty)
    /// racks the slide or pulls the bolt. The revolver swings its cylinder out, tips the empties out muzzle up,
    /// pushes in a speedloader and flicks it shut. The shotgun loads one shell at a time and firing stops it.
    /// </summary>
    public class ReloadPlan
    {
        public ReloadStyle style;
        public ReloadEvent[] events = new ReloadEvent[0];
        public float tacticalFactor = 0.78f;
        // magazine phases: release, magazine gone from view, new one in the hand below, seated, action from/to
        public float magOut = 0.14f, magGone = 0.3f, magFetched = 0.42f, magIn = 0.6f, actionStart = 0.68f, actionEnd = 0.84f;
        public bool rockMag;            // AK: the magazine rocks forward out of the well and rocks back in
        public Vector3 turn;            // how the gun is turned while reloading (pitch, yaw, roll in degrees)
        public Vector3 actionTurn;      // extra turn while working the slide or bolt
        public Vector3 offset = new Vector3(-0.04f, 0.015f, -0.02f);
        public float slideTravel = 0.03f;
        public float lead = 0.35f;      // shells: turning the gun and reaching for the first shell (seconds)
        public float ReleaseT => actionStart + 0.7f * (actionEnd - actionStart);
    }

    public static class ReloadPlans
    {
        public static ReloadPlan For(WeaponModelKind kind)
        {
            switch (kind)
            {
                case WeaponModelKind.Glock:
                case WeaponModelKind.Deagle:
                {
                    var p = new ReloadPlan { style = ReloadStyle.Magazine, turn = new Vector3(-12f, 12f, -20f), actionTurn = new Vector3(-6f, -8f, 14f), offset = new Vector3(-0.07f, 0.1f, -0.02f) };
                    p.slideTravel = kind == WeaponModelKind.Deagle ? 0.04f : 0.03f;
                    p.events = new[]
                    {
                        new ReloadEvent(p.magOut - 0.02f, "rl_click", 0.6f),
                        new ReloadEvent(p.magOut + 0.02f, "rl_mag_out", 0.55f),
                        new ReloadEvent(p.magIn, "rl_mag_in", 0.8f),
                        new ReloadEvent(p.ReleaseT, "rl_slide", 0.8f, true),
                    };
                    return p;
                }
                case WeaponModelKind.Uzi:
                {
                    // (rework 3b) 7 cm up, from 9: the left wrist peaked at 63-65% of the view's height in the reloads, on
                    // the lens test's 65% line (it failed in two runs of three)
                    var p = new ReloadPlan { style = ReloadStyle.Magazine, turn = new Vector3(-10f, 14f, -18f), actionTurn = new Vector3(-8f, 0f, 16f), offset = new Vector3(-0.07f, 0.07f, -0.03f) };
                    p.events = new[]
                    {
                        new ReloadEvent(p.magOut - 0.02f, "rl_click", 0.6f),
                        new ReloadEvent(p.magOut + 0.02f, "rl_mag_out", 0.55f),
                        new ReloadEvent(p.magIn, "rl_mag_in", 0.8f),
                        new ReloadEvent(p.ReleaseT, "rl_bolt", 0.8f, true),
                    };
                    return p;
                }
                case WeaponModelKind.AK47:
                {
                    var p = new ReloadPlan { style = ReloadStyle.Magazine, rockMag = true, turn = new Vector3(-6f, 14f, -22f), actionTurn = new Vector3(-4f, -6f, 40f), offset = new Vector3(-0.06f, 0.07f, -0.04f) };
                    p.slideTravel = 0.08f;
                    p.magOut = 0.16f; p.magGone = 0.33f; p.magFetched = 0.44f; p.magIn = 0.62f; p.actionStart = 0.7f; p.actionEnd = 0.86f;
                    p.events = new[]
                    {
                        new ReloadEvent(p.magOut - 0.02f, "rl_click", 0.6f),
                        new ReloadEvent(p.magOut + 0.03f, "rl_mag_out", 0.6f),
                        new ReloadEvent(p.magIn, "rl_mag_in", 0.85f),
                        new ReloadEvent(p.ReleaseT, "rl_bolt", 0.85f, true),
                    };
                    return p;
                }
                case WeaponModelKind.Revolver:
                {
                    // (rework 3b, tenth playtest: "the revolver reload is awful, the arms cover my eyes again") the gun came
                    // 8 cm up and 2 back to the eye, then 5 up and 3 back more to dump the empties, and the arms followed it
                    // over the eye. Now it comes 14 cm left from the low-right hip carry, across to the chest and a little
                    // forward: the cylinder swings out low and left where the eye looks down at it (9 cm left and 7 down
                    // left it low in the middle, the cylinder cut by the bottom edge; 19 left and 1 down, in the bottom
                    // left corner; 4 up brought the barrel's top, muzzle up at the dump, right to the 45% line, and 2 up,
                    // with the support hand raised on the grip, its glove to the central circle's edge)
                    var p = new ReloadPlan { style = ReloadStyle.Revolver, tacticalFactor = 1f, turn = new Vector3(8f, 10f, -28f), offset = new Vector3(-0.14f, 0f, 0.03f) };
                    p.events = new[]
                    {
                        new ReloadEvent(0.07f, "rl_click", 0.6f),
                        new ReloadEvent(0.24f, "rl_eject", 0.5f),
                        new ReloadEvent(0.27f, "rl_eject", 0.4f),
                        new ReloadEvent(0.31f, "rl_eject", 0.35f),
                        new ReloadEvent(0.55f, "rl_round", 0.75f),
                        new ReloadEvent(0.6f, "rl_round", 0.5f),
                        new ReloadEvent(0.82f, "rl_cyl_close", 0.8f),
                    };
                    return p;
                }
                case WeaponModelKind.PumpShotgun:
                    return new ReloadPlan { style = ReloadStyle.Shells, tacticalFactor = 1f, turn = new Vector3(-8f, 10f, -40f), offset = new Vector3(-0.06f, 0.05f, 0.03f) };   // nose down would lever the stock into the camera
                default:
                    return new ReloadPlan { style = ReloadStyle.Magazine, turn = new Vector3(-8f, 8f, 20f), events = new[] { new ReloadEvent(0.6f, "rl_mag_in") } };
            }
        }

        /// <summary>The sounds a reload plays, in order (tests compare this with what was heard).</summary>
        public static string[] Expected(WeaponModelKind kind, bool fromEmpty)
        {
            var p = For(kind);
            var list = new System.Collections.Generic.List<string>();
            foreach (var e in p.events) if (fromEmpty || !e.emptyOnly) list.Add(e.sound);
            return list.ToArray();
        }
    }
}
