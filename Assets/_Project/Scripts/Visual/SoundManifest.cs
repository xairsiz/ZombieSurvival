using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Every sound key the game plays, its real recordings and how it is played (rework 2, AUD1/AUD2/AUD4).
    /// Built by SoundImporter from Assets/_Project/Audio/Rework2/sound_manifest.json (itself made from the sourcing
    /// manifests by Tools/Audio/build_manifest.js). Each clip names the real subject recorded, its source and licence;
    /// Freesound previews carry the preview flag. Nothing here is synthesized: a key with no clip is an error.
    /// </summary>
    public class SoundManifest : ScriptableObject
    {
        /// <summary>Mix buses (AUD4). Each has its own gain, duck and voice budget in AudioFX.</summary>
        public enum Bus { PlayerWeapons, PlayerFoley, PlayerHurt, PlayerVoice, Impacts, Gore, Vehicles, ZombieVocals, ZombieFoley, AmbienceBeds, AmbienceSpots, Music, UI }

        [Serializable]
        public class ClipInfo
        {
            public string file;        // the asset path (Assets/...), for the ledger and the loudness tests
            public string subject;     // the real thing recorded, in plain words
            public string source;      // URL or Sonniss path
            public string author;
            public string licence;
            public bool preview;       // a lossy Freesound preview standing in for the original (X31)
            public float rpm;          // engine loops: the revs measured from the firing frequency
        }

        [Serializable]
        public class Layer
        {
            public string key;
            [Range(0, 1)] public float chance = 1f;
            public float delay;        // seconds after the parent
            public float volume = 1f;  // linear, relative to the parent's call
        }

        [Serializable]
        public class Entry
        {
            public string key;
            public Bus bus;
            public float volume = 1f;          // linear gain of the key (from the key map's dB)
            public float pitchVar = 0.04f;     // +- fraction
            public float volumeVar = 0.1f;     // +- fraction
            public int maxVoices = 4;          // simultaneous voices of this key
            public float minDistance = 1.5f, maxDistance = 40f;
            public bool ignoreCallerPitch;     // the recording's own pitch, whatever the caller asks
            public string context;             // "firearm": plays only while a firearm is held
            public float duckDepth = 1f, duckRelease;  // ducks the world when played (1 = no duck)
            public bool loop;
            public List<AudioClip> clips = new List<AudioClip>();
            public List<ClipInfo> info = new List<ClipInfo>();
            public List<Layer> layers = new List<Layer>();
            public string note;                // stand-ins and gaps, in words
        }

        public List<Entry> entries = new List<Entry>();
        Dictionary<string, Entry> map;

        public Entry Find(string key)
        {
            if (map == null || map.Count != entries.Count)
            {
                map = new Dictionary<string, Entry>();
                foreach (var e in entries) if (e != null && !string.IsNullOrEmpty(e.key)) map[e.key] = e;
            }
            return key != null && map.TryGetValue(key, out var x) ? x : null;
        }

        public bool Has(string key) => Find(key) != null;
    }
}
