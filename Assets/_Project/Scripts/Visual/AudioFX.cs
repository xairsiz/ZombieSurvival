using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace ZS
{
    /// <summary>
    /// Pooled one-shot audio over the sound manifest (rework 2). Every key resolves to real recordings in
    /// Resources/SoundManifest; there is no synthesized fallback any more (eighth playtest: the old fallback to
    /// ProceduralAudio is how guns "sometimes still played the old sounds"). A missing key is logged as an error
    /// once and plays nothing.
    ///
    /// Keys can depend on what the player holds: "rl_mag_out" plays "rl_mag_out@rifle" while the rifle is out, and
    /// "swing" plays "swing@fists" bare-handed. A key can carry layers (other keys with a chance and a delay), a
    /// voice cap, a bus (its priority and whether the player's shots duck it) and a duck of its own.
    /// </summary>
    public class AudioFX : MonoBehaviour
    {
        public static AudioFX I { get; private set; }
        readonly List<AudioSource> pool = new List<AudioSource>();
        public float masterVolume = 0.8f;
        SoundManifest manifest;
        public SoundManifest Manifest => manifest;

        /// <summary>The last plays, newest last ("key|clip"), for tests and the development overlay.</summary>
        public static readonly List<string> Log = new List<string>();
        /// <summary>Keys asked for that have no clips (should stay 0: R14).</summary>
        public static int Missing { get; private set; }
        static readonly HashSet<string> missingLogged = new HashSet<string>();

        public static AudioFX Ensure()
        {
            if (I) return I;
            var go = new GameObject("AudioFX");
            I = go.AddComponent<AudioFX>();
            return I;
        }

        void Awake()
        {
            if (I && I != this) { Destroy(gameObject); return; }
            I = this;
            manifest = Resources.Load<SoundManifest>("SoundManifest");
            if (!manifest) Debug.LogError("[Audio] Resources/SoundManifest is missing: run Zombie Survival > Import Sounds");
            mixer = Resources.Load<AudioMixer>("DV_World");
        }

        // ------------------------------------------------------------------ context
        /// <summary>What the player holds, as the sound keys know it: pistol, deagle, revolver, smg, rifle, shotgun,
        /// fists, blade, blunt or metal (null with nothing known).</summary>
        public static string HeldContext
        {
            get
            {
                var gm = GameManager.I;
                var w = gm && gm.Weapons ? gm.Weapons.Current : null;
                return w ? ContextOf(w) : null;
            }
        }

        public static string ContextOf(WeaponDefinition w)
        {
            if (!w) return null;
            switch (w.model)
            {
                case WeaponModelKind.Glock: return "pistol";
                case WeaponModelKind.Deagle: return "deagle";
                case WeaponModelKind.Revolver: return "revolver";
                case WeaponModelKind.Uzi: return "smg";
                case WeaponModelKind.AK47: return "rifle";
                case WeaponModelKind.PumpShotgun: return "shotgun";
                case WeaponModelKind.Fists: return "fists";
                case WeaponModelKind.Machete: return "blade";
                case WeaponModelKind.Crowbar: case WeaponModelKind.Wrench: return "metal";
                case WeaponModelKind.BaseballBat: case WeaponModelKind.Flashlight: return "blunt";
            }
            return w.IsFirearm ? "pistol" : "blunt";
        }

        /// <summary>The manifest entry a key plays right now: its held-item variant first ("key@context").</summary>
        public SoundManifest.Entry EntryFor(string key, string context = null)
        {
            if (!manifest || string.IsNullOrEmpty(key)) return null;
            context = context ?? HeldContext;
            if (context != null)
            {
                var v = manifest.Find(key + "@" + context);
                if (v != null) return v;
            }
            return manifest.Find(key);
        }

        readonly Dictionary<SoundManifest.Entry, List<int>> recent = new Dictionary<SoundManifest.Entry, List<int>>();

        /// <summary>A clip of the entry, never one of the last few played (Avoid Repeating Last = min(3, n - 1)).</summary>
        public AudioClip Pick(SoundManifest.Entry e)
        {
            if (e == null || e.clips.Count == 0) return null;
            int n = e.clips.Count;
            if (n == 1) return e.clips[0];
            if (!recent.TryGetValue(e, out var last)) recent[e] = last = new List<int>();
            int avoid = Mathf.Min(3, n - 1), pick = 0;
            for (int tries = 0; tries < 12; tries++)
            {
                pick = Random.Range(0, n);
                if (!last.Contains(pick)) break;
            }
            last.Add(pick);
            while (last.Count > avoid) last.RemoveAt(0);
            return e.clips[pick];
        }

        /// <summary>A clip for a key (held-item variant first) and the key's gain. Null, logged once, when the key has
        /// no recording: there is no synthesized stand-in.</summary>
        public AudioClip Resolve(string name, out float volume)
        {
            volume = 1f;
            var e = EntryFor(name);
            if (e == null || e.clips.Count == 0)
            {
                NoteMissing(name);
                return null;
            }
            volume = e.volume;
            return Pick(e);
        }

        static void NoteMissing(string key)
        {
            Missing++;
            if (missingLogged.Add(key ?? "(null)")) Debug.LogError($"[Audio] no recording for sound key '{key}'");
        }

        // ------------------------------------------------------------------ voices
        const int PoolSize = 64;

        /// <summary>Unity priority per bus (0 = most important; AUD4 ZB6): the player's gun and hurt first.</summary>
        static int PriorityOf(SoundManifest.Bus b)
        {
            switch (b)
            {
                case SoundManifest.Bus.PlayerWeapons: return 4;
                case SoundManifest.Bus.PlayerHurt: return 6;
                case SoundManifest.Bus.PlayerVoice: return 8;
                case SoundManifest.Bus.PlayerFoley: return 16;
                case SoundManifest.Bus.UI: return 20;
                case SoundManifest.Bus.Vehicles: return 24;
                case SoundManifest.Bus.Music: return 28;
                case SoundManifest.Bus.Impacts: return 32;
                case SoundManifest.Bus.ZombieVocals: return 48;
                case SoundManifest.Bus.AmbienceSpots: return 64;
                case SoundManifest.Bus.Gore: return 100;
                case SoundManifest.Bus.ZombieFoley: return 120;
                default: return 128;
            }
        }

        /// <summary>Voices a whole bus may hold at once (AUD4: vocals 8, bullets 8, gore 4, footsteps 8).</summary>
        static int BusCap(SoundManifest.Bus b)
        {
            switch (b)
            {
                case SoundManifest.Bus.ZombieVocals: return 8;
                case SoundManifest.Bus.Impacts: return 10;
                case SoundManifest.Bus.Gore: return 4;
                case SoundManifest.Bus.ZombieFoley: return 8;
                case SoundManifest.Bus.AmbienceSpots: return 6;
                default: return 64;
            }
        }

        /// <summary>The player's shots dip these (contrast duck); never the player's own sounds.</summary>
        static bool Duckable(SoundManifest.Bus b) =>
            b == SoundManifest.Bus.AmbienceBeds || b == SoundManifest.Bus.AmbienceSpots || b == SoundManifest.Bus.ZombieVocals ||
            b == SoundManifest.Bus.ZombieFoley || b == SoundManifest.Bus.Vehicles;

        class Voice { public AudioSource src; public SoundManifest.Entry entry; public float startedAt; public float baseVolume; public bool duck; }
        readonly List<Voice> voices = new List<Voice>();

        Voice GetVoice(SoundManifest.Entry e, int priority)
        {
            // the key's own cap and its bus's: steal the oldest of the same key or bus before anything else
            int sameKey = 0, sameBus = 0; Voice oldestKey = null, oldestBus = null;
            foreach (var v in voices)
            {
                if (!v.src || !v.src.isPlaying) continue;
                if (v.entry == e) { sameKey++; if (oldestKey == null || v.startedAt < oldestKey.startedAt) oldestKey = v; }
                if (v.entry != null && v.entry.bus == e.bus) { sameBus++; if (oldestBus == null || v.startedAt < oldestBus.startedAt) oldestBus = v; }
            }
            if (sameKey >= Mathf.Max(1, e.maxVoices)) return oldestKey;
            if (sameBus >= BusCap(e.bus)) return oldestBus;
            foreach (var v in voices) if (v.src && !v.src.isPlaying) return v;
            if (voices.Count < PoolSize)
            {
                var go = new GameObject("Sfx");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.dopplerLevel = 0f;
                src.rolloffMode = AudioRolloffMode.Linear;
                var nv = new Voice { src = src };
                voices.Add(nv);
                return nv;
            }
            // full: the least important playing voice (highest priority number, then nearest its end), never one more
            // important than the asker
            Voice victim = null; float bestLeft = float.MaxValue; int worst = -1;
            foreach (var v in voices)
            {
                if (!v.src) continue;
                float left = v.src.clip ? v.src.clip.length - v.src.time : 0f;
                if (v.src.priority > worst || (v.src.priority == worst && left < bestLeft)) { worst = v.src.priority; bestLeft = left; victim = v; }
            }
            return victim != null && worst >= priority ? victim : null;
        }

        // ------------------------------------------------------------------ mixer
        AudioMixer mixer;
        readonly Dictionary<SoundManifest.Bus, AudioMixerGroup> groups = new Dictionary<SoundManifest.Bus, AudioMixerGroup>();

        /// <summary>The mixer group for a bus when a DV_World mixer with groups of the bus names exists in Resources
        /// (made in the Audio Mixer window; there is no public API to build one), else null (direct to the listener).</summary>
        public AudioMixerGroup GroupFor(SoundManifest.Bus b)
        {
            if (!mixer) return null;
            if (!groups.TryGetValue(b, out var g))
            {
                var found = mixer.FindMatchingGroups(b.ToString());
                g = found != null && found.Length > 0 ? found[0] : null;
                groups[b] = g;
            }
            return g;
        }

        // ------------------------------------------------------------------ contrast duck
        /// <summary>
        /// The world steps back for a moment when the player fires or is hit (the cheap "HDR" trick; the gun feels
        /// louder without a louder peak). Applies to ambience, zombies and vehicles, never to the player's own sounds.
        /// </summary>
        public static float DuckGain { get; private set; } = 1f;
        static float duckRecover = 2f;

        /// <summary>Dip world sounds to <paramref name="depth"/> (linear gain) at once, recovering over <paramref name="release"/> seconds.</summary>
        public static void Duck(float depth, float release)
        {
            depth = Mathf.Clamp01(depth);
            if (depth <= DuckGain) duckRecover = (1f - depth) / Mathf.Max(0.05f, release);
            DuckGain = Mathf.Min(DuckGain, depth);
        }

        struct Pending { public float at; public string key; public Vector3 pos; public bool twoD; public float volume, pitch, maxDistance; }
        readonly List<Pending> pending = new List<Pending>();

        void Update()
        {
            if (DuckGain < 1f) DuckGain = Mathf.MoveTowards(DuckGain, 1f, duckRecover * Time.unscaledDeltaTime);
            foreach (var v in voices)
                if (v.duck && v.src && v.src.isPlaying) v.src.volume = v.baseVolume * DuckGain;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i];
                if (Time.time < p.at) continue;
                pending.RemoveAt(i);
                PlayKey(p.key, p.pos, p.twoD, p.volume, p.pitch, -1f, p.maxDistance, 1);
            }
        }

        // ------------------------------------------------------------------ playing
        /// <summary>
        /// Plays a key. Returns the source that plays its main clip (null if nothing played). Layers follow with their
        /// chance and delay. <paramref name="pitchVar"/> &lt; 0 uses the key's own variance.
        /// </summary>
        public AudioSource PlayKey(string key, Vector3 pos, bool twoD, float volume, float pitch, float pitchVar, float maxDistance, int depth = 0)
            => PlayKey(key, pos, twoD, volume, pitch, pitchVar, maxDistance, depth, null);

        /// <summary>As above; <paramref name="force"/> plays that clip of the key instead of a random one (rework 3: a
        /// report's own low-end layer, take for take).</summary>
        public AudioSource PlayKey(string key, Vector3 pos, bool twoD, float volume, float pitch, float pitchVar, float maxDistance, int depth, AudioClip force)
        {
            var e = EntryFor(key);
            if (e == null || (e.clips.Count == 0 && e.layers.Count == 0)) { NoteMissing(key); return null; }
            if (e.context == "firearm")
            {
                var gm = GameManager.I;
                var w = gm && gm.Weapons ? gm.Weapons.Current : null;
                if (w && !w.IsFirearm) return null;      // melee hits never play the gun's hit confirm (AUD7)
            }
            AudioSource played = null;
            if (e.clips.Count > 0)
            {
                var c = force && e.clips.Contains(force) ? force : Pick(e);
                // the same clip twice within 30 ms (a shotgun's pellets, a crowd): lift the first voice instead
                foreach (var v in voices)
                    if (v.src && v.src.isPlaying && v.src.clip == c && Time.time - v.startedAt < 0.03f)
                    {
                        v.baseVolume = Mathf.Min(v.baseVolume * 1.41f, 1f);
                        v.src.volume = v.baseVolume * (v.duck ? DuckGain : 1f);
                        c = null;
                        break;
                    }
                if (c)
                {
                    int prio = PriorityOf(e.bus);
                    var voice = GetVoice(e, prio);
                    if (voice != null)
                    {
                        var s = voice.src;
                        s.Stop();
                        s.transform.position = pos;
                        s.clip = c;
                        s.loop = false;
                        s.priority = prio;
                        s.outputAudioMixerGroup = GroupFor(e.bus);
                        s.ignoreListenerPause = e.bus == SoundManifest.Bus.UI;
                        // the room's reverb (Ambience's indoor reverb zone) colours world sounds, never the player's
                        // own gun (its recorded tails are the room), the UI or the music
                        s.reverbZoneMix = e.bus == SoundManifest.Bus.PlayerWeapons || e.bus == SoundManifest.Bus.UI || e.bus == SoundManifest.Bus.Music ? 0f : 1f;
                        s.spatialBlend = twoD ? 0f : 1f;
                        s.minDistance = e.minDistance;
                        s.maxDistance = twoD ? 500f : (maxDistance > 0f ? maxDistance : e.maxDistance);
                        float pv = pitchVar >= 0f ? Mathf.Max(pitchVar, e.pitchVar * 0.5f) : e.pitchVar;
                        float p = (e.ignoreCallerPitch ? 1f : pitch) * Random.Range(1f - pv, 1f + pv);
                        s.pitch = Mathf.Clamp(p, 0.5f, 2f);
                        float vol = volume * e.volume * masterVolume * Random.Range(1f - e.volumeVar, 1f + e.volumeVar * 0.3f);
                        voice.entry = e;
                        voice.startedAt = Time.time;
                        voice.baseVolume = Mathf.Clamp01(vol);
                        voice.duck = !twoD && Duckable(e.bus);
                        s.volume = voice.baseVolume * (voice.duck ? DuckGain : 1f);
                        s.Play();
                        played = s;
                        Log.Add(e.key + "|" + c.name);
                        if (Log.Count > 256) Log.RemoveAt(0);
                    }
                }
            }
            if (e.duckDepth < 1f) Duck(e.duckDepth, Mathf.Max(0.05f, e.duckRelease));
            if (depth < 2)
                foreach (var l in e.layers)
                {
                    if (l == null || string.IsNullOrEmpty(l.key) || Random.value > l.chance) continue;
                    if (l.delay <= 0.001f) PlayKey(l.key, pos, twoD, volume * l.volume, pitch, -1f, maxDistance, depth + 1);
                    else pending.Add(new Pending { at = Time.time + l.delay, key = l.key, pos = pos, twoD = twoD, volume = volume * l.volume, pitch = pitch, maxDistance = maxDistance });
                }
            return played;
        }

        public static void Play(string clip, Vector3 pos, float volume = 1f, float pitch = 1f, float pitchVar = -1f, float maxDistance = 0f)
        {
            if (!Ensure()) return;
            I.PlayKey(clip, pos, false, volume, pitch, pitchVar, maxDistance);
        }

        /// <summary>Same as Play; kept for callers that play groups with many variants (zombie voices).</summary>
        public static void PlayVariant(string clip, Vector3 pos, float volume = 1f, float pitch = 1f, float pitchVar = -1f, float maxDistance = 0f)
            => Play(clip, pos, volume, pitch, pitchVar, maxDistance);

        public static void Play2D(string clip, float volume = 1f, float pitch = 1f, float pitchVar = -1f)
        {
            if (!Ensure()) return;
            I.PlayKey(clip, Vector3.zero, true, volume, pitch, pitchVar, 0f);
        }

        /// <summary>A looping source for a key on <paramref name="host"/> (engines, beds, alarms), set up with the key's
        /// distances and bus; the caller drives its volume and pitch.</summary>
        public static AudioSource MakeLoop(GameObject host, string key, float spatialBlend, out SoundManifest.Entry entry)
        {
            entry = Ensure() ? I.EntryFor(key, "") : null;
            if (entry == null || entry.clips.Count == 0) { NoteMissing(key); return null; }
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.clip = I.Pick(entry);
            s.spatialBlend = spatialBlend;
            s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = entry.minDistance;
            s.maxDistance = entry.maxDistance;
            s.priority = PriorityOf(entry.bus);
            s.outputAudioMixerGroup = I.GroupFor(entry.bus);
            s.reverbZoneMix = entry.bus == SoundManifest.Bus.AmbienceBeds || entry.bus == SoundManifest.Bus.Music ? 0f : 1f;
            s.volume = 0f;
            return s;
        }
    }
}
