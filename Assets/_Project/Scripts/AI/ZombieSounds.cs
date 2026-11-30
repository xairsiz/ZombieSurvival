using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Named zombie sound events (rework 2). The audio stream owns every clip and maps these names in the SoundBank;
    /// until a name is mapped, the call plays an existing fallback sound so nothing goes silent. The names:
    ///  - thumps: zombie_thump_door, zombie_thump_window, zombie_thump_barricade, zombie_thump_metal, zombie_thump_fence;
    ///  - breaks: zombie_break_door, zombie_break_window, zombie_break_barricade, zombie_break_plank;
    ///  - grabs: zombie_lunge (the vocal swing), zombie_grab (cloth and body), zombie_bite (wet tear), player_shove
    ///    (the player pushing one off), player_dragdown (several pulling the player down);
    ///  - movement: zombie_vault (a body going over a fence), zombie_land_fall (falling flat on the far side),
    ///    zombie_trip (a leg giving way: limping, a knee hitting the ground);
    ///  - gore: zombie_leg_sever (a leg taken off, the body dropping to crawl).
    /// </summary>
    public static class ZombieSounds
    {
        public static void Play(string name, string fallback, Vector3 at, float volume = 1f, float pitch = 1f, float maxDistance = 45f)
        {
            if (!AudioFX.I) { AudioFX.Play(fallback, at, volume, pitch, 0.06f, maxDistance); return; }
            AudioFX.Play(Has(name) ? name : fallback, at, volume, pitch, 0.06f, maxDistance);
        }

        public static void Play2D(string name, string fallback, float volume = 1f, float pitch = 1f)
        {
            AudioFX.Play2D(AudioFX.I && Has(name) ? name : fallback, volume, pitch);
        }

        static readonly System.Collections.Generic.Dictionary<string, bool> known = new System.Collections.Generic.Dictionary<string, bool>();

        /// <summary>Does the sound bank (or the synthesizer) know this name?</summary>
        public static bool Has(string name)
        {
            if (known.TryGetValue(name, out bool k)) return k;
            k = AudioFX.I && AudioFX.I.Resolve(name, out _) != null;
            known[name] = k;
            return k;
        }
    }
}
