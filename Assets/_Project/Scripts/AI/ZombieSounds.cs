using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Zombie sound events (rework 2) played as keys of the audio stream's sound manifest (recorded clips only, no
    /// synthesis). The voices (idle, alert, chase, attack, pain, death) go through Zombie.ZombieVoice and the audio
    /// stream's ZombieAudio banks; this table covers the rest. Each event plays an existing manifest key today; the
    /// "wanted" keys are the dedicated recordings the audio stream is asked to add, and the table switches to them by
    /// editing one line each. Nothing is probed at run time (a missing key is logged as an error by AudioFX).
    /// </summary>
    public static class ZombieSounds
    {
        /// <summary>event: (key played now, the dedicated key wanted from the audio stream)</summary>
        static readonly Dictionary<string, (string now, string wanted)> keys = new Dictionary<string, (string, string)>
        {
            // thumping (one per material, Project Zomboid's lesson: players hear the wrong surface)
            ["zombie_thump_door"] = ("impact_wood", "zombie_thump_door"),
            ["zombie_thump_window"] = ("impact_glass", "zombie_thump_window"),
            ["zombie_thump_barricade"] = ("melee_wood", "zombie_thump_planks"),
            ["zombie_thump_metal"] = ("impact_metal", "zombie_thump_metal"),
            ["zombie_thump_fence"] = ("melee_metal", "zombie_thump_chainlink"),
            ["zombie_thump_car"] = ("car_body_thump", "car_body_thump"),
            // giving way
            ["zombie_break_door"] = ("melee_wood", "zombie_break_door"),
            ["zombie_break_window"] = ("car_glass_break", "zombie_break_window"),
            ["zombie_break_barricade"] = ("melee_wood", "zombie_break_planks"),
            ["zombie_break_plank"] = ("impact_wood", "zombie_break_plank"),
            // grabs
            ["zombie_grab"] = ("zhit_attack", "zombie_grab"),
            ["zombie_bite"] = ("punch_wet", "zombie_bite"),
            ["player_shove"] = ("punch", "player_shove"),
            ["player_dragdown"] = ("player_pain_heavy", "player_dragdown"),
            // movement and gore
            ["zombie_vault"] = ("zombie_step_heavy", "zombie_vault"),
            ["zombie_land_fall"] = ("body_fall", "body_fall"),
            ["zombie_trip"] = ("body_fall", "zombie_trip"),
            ["zombie_leg_sever"] = ("gore_dismember", "gore_dismember"),
        };

        /// <summary>The manifest key an event plays now.</summary>
        public static string Key(string evt) => keys.TryGetValue(evt, out var k) ? k.now : evt;

        /// <summary>The events and the dedicated keys wanted for them (the handback lists these for the audio stream).</summary>
        public static IEnumerable<KeyValuePair<string, (string now, string wanted)>> Table => keys;

        /// <summary>Plays an event at a point. <paramref name="fallback"/> is only used for an event the table doesn't know.</summary>
        public static void Play(string evt, string fallback, Vector3 at, float volume = 1f, float pitch = 1f, float maxDistance = 45f)
        {
            string key = keys.TryGetValue(evt, out var k) ? k.now : fallback;
            AudioFX.Play(key, at, volume, pitch, maxDistance: maxDistance);
        }

        public static void Play2D(string evt, string fallback, float volume = 1f, float pitch = 1f)
        {
            string key = keys.TryGetValue(evt, out var k) ? k.now : fallback;
            AudioFX.Play2D(key, volume, pitch);
        }
    }
}
