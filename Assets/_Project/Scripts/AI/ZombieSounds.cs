using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Zombie sound events (rework 2) played as keys of the audio stream's sound manifest (recorded clips only, no
    /// synthesis). The voices (idle, alert, chase, attack, pain, death) go through Zombie.ZombieVoice and the audio
    /// stream's ZombieAudio banks; this table covers the rest. The dedicated keys were added by the audio stream
    /// (rw2-audio de23f05); thumps are mixed to carry about 25 m, the thump noise radius. Nothing is probed at run time
    /// (a missing key is logged as an error by AudioFX).
    /// </summary>
    public static class ZombieSounds
    {
        /// <summary>event: manifest key</summary>
        static readonly Dictionary<string, string> keys = new Dictionary<string, string>
        {
            // thumping (one per material, Project Zomboid's lesson: players hear the wrong surface)
            ["zombie_thump_door"] = "zombie_thump_door",
            ["zombie_thump_window"] = "zombie_thump_window",
            ["zombie_thump_barricade"] = "zombie_thump_planks",
            ["zombie_thump_metal"] = "zombie_thump_metal",
            ["zombie_thump_fence"] = "zombie_thump_chainlink",
            ["zombie_thump_car"] = "car_body_thump",
            // giving way
            ["zombie_break_door"] = "zombie_break_door",
            ["zombie_break_window"] = "zombie_break_window",
            ["zombie_break_barricade"] = "zombie_break_planks",
            ["zombie_break_plank"] = "zombie_break_plank",
            // grabs
            ["zombie_grab"] = "zombie_grab",
            ["zombie_bite"] = "zombie_bite",
            ["player_shove"] = "player_shove",
            ["player_dragdown"] = "player_dragdown",
            // movement and gore
            ["zombie_vault"] = "zombie_vault",
            ["zombie_land_fall"] = "body_fall",
            ["zombie_trip"] = "zombie_trip",
            ["zombie_leg_sever"] = "gore_dismember",
        };

        /// <summary>The manifest key an event plays.</summary>
        public static string Key(string evt) => keys.TryGetValue(evt, out var k) ? k : evt;

        /// <summary>The events and the manifest keys they play.</summary>
        public static IEnumerable<KeyValuePair<string, string>> Table => keys;

        /// <summary>Plays an event at a point. <paramref name="fallback"/> is only used for an event the table doesn't know.</summary>
        public static void Play(string evt, string fallback, Vector3 at, float volume = 1f, float pitch = 1f, float maxDistance = 45f)
        {
            string key = keys.TryGetValue(evt, out var k) ? k : fallback;
            AudioFX.Play(key, at, volume, pitch, maxDistance: maxDistance);
        }

        public static void Play2D(string evt, string fallback, float volume = 1f, float pitch = 1f)
        {
            string key = keys.TryGetValue(evt, out var k) ? k : fallback;
            AudioFX.Play2D(key, volume, pitch);
        }
    }
}
