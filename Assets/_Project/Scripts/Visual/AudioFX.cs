using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Pooled one-shot audio. Looks the name up in the SoundBank (real recordings, random variant)
    /// and falls back to the synthesized ProceduralAudio clips.
    /// </summary>
    public class AudioFX : MonoBehaviour
    {
        public static AudioFX I { get; private set; }
        readonly List<AudioSource> pool = new List<AudioSource>();
        public float masterVolume = 0.8f;
        SoundBank bank;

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
            bank = Resources.Load<SoundBank>("SoundBank");
            ProceduralAudio.Ensure();
        }

        /// <summary>Random clip for a sound name (bank first, then synthesized).</summary>
        public AudioClip Resolve(string name, out float volume)
        {
            volume = 1f;
            var g = bank ? bank.Find(name) : null;
            if (g != null)
            {
                volume = g.volume;
                return g.clips[Random.Range(0, g.clips.Count)];
            }
            var c = ProceduralAudio.Get(name);
            if (c) return c;
            // surface-specific groups fall back to the generic one when a pack is missing
            if (name.StartsWith("step_")) return Resolve("step", out volume);
            if (name.StartsWith("ui_")) return Resolve("ui", out volume);
            if (name == "zombie_screech") return Resolve("zombie_alert", out volume);
            // synthesized fallbacks for the zombie voice groups
            switch (name)
            {
                case "zombie_idle":
                case "zombie_chase":
                case "zombie_alert": return ProceduralAudio.Get("groan" + Random.Range(0, 4));
                case "step": return ProceduralAudio.Get("step" + Random.Range(0, 3));
                case "reload_pistol":
                case "reload_rifle":
                case "reload_shotgun": return ProceduralAudio.Get("mag_out");
                case "bullet_flesh":
                case "slash": return ProceduralAudio.Get("hit_flesh");
            }
            return null;
        }

        // ------------------------------------------------------------------ voices
        const int PoolSize = 64;

        /// <summary>
        /// A free source, or the least important playing one (highest priority number, then the one nearest its end).
        /// It used to steal the oldest, so a 60-zombie rush could cut the player's own gunshot (audio research:
        /// "steal the lowest priority, then the quietest").
        /// </summary>
        AudioSource Get(int priority)
        {
            foreach (var s in pool) if (s && !s.isPlaying) return s;
            if (pool.Count >= PoolSize)
            {
                AudioSource victim = null;
                float bestLeft = float.MaxValue;
                int worst = -1;
                foreach (var s in pool)
                {
                    if (!s) continue;
                    float left = s.clip ? s.clip.length - s.time : 0f;
                    if (s.priority > worst || (s.priority == worst && left < bestLeft)) { worst = s.priority; bestLeft = left; victim = s; }
                }
                // never cut something more important than what is asking
                if (victim && worst >= priority) return victim;
                return null;
            }
            var go = new GameObject("Sfx");
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            pool.Add(src);
            return src;
        }

        /// <summary>Unity voice priority by what the sound is (0 = most important): the player's gun first.</summary>
        static int PriorityOf(string clip, bool twoD)
        {
            if (clip.StartsWith("shot_") || clip.StartsWith("thump_") || clip.StartsWith("body_") || clip.StartsWith("mech_") || clip.StartsWith("tail_")) return 4;
            if (clip.StartsWith("rl_") || clip == "rack" || clip == "dry" || clip.StartsWith("hitmarker")) return 16;
            if (twoD) return 32;                                   // the player's own foley and UI
            if (clip.StartsWith("zombie_")) return 96;
            if (clip.StartsWith("step")) return 180;
            return 128;
        }

        // ------------------------------------------------------------------ contrast duck
        /// <summary>
        /// The world steps back for a moment when the player fires (audio research: the cheap "HDR" trick; the gun
        /// feels louder without a louder peak). Applies to 3D world sounds and the ambience, never to the player's
        /// own 2D sounds.
        /// </summary>
        public static float DuckGain { get; private set; } = 1f;
        static float duckRecover = 2f;
        readonly Dictionary<AudioSource, float> duckable = new Dictionary<AudioSource, float>();

        /// <summary>Dip world sounds to <paramref name="depth"/> (linear gain) at once, recovering over <paramref name="release"/> seconds.</summary>
        public static void Duck(float depth, float release)
        {
            DuckGain = Mathf.Min(DuckGain, Mathf.Clamp01(depth));
            duckRecover = (1f - depth) / Mathf.Max(0.05f, release);
        }

        void Update()
        {
            if (DuckGain < 1f) DuckGain = Mathf.MoveTowards(DuckGain, 1f, duckRecover * Time.unscaledDeltaTime);
            foreach (var kv in duckable)
                if (kv.Key && kv.Key.isPlaying) kv.Key.volume = kv.Value * DuckGain;
        }

        public static void Play(string clip, Vector3 pos, float volume = 1f, float pitch = 1f, float pitchVar = 0.06f, float maxDistance = 45f)
        {
            if (!Ensure()) return;
            var c = I.Resolve(clip, out float gv);
            if (!c) return;
            int prio = PriorityOf(clip, false);
            var s = I.Get(prio);
            if (!s) return;
            s.transform.position = pos;
            s.clip = c;
            s.ignoreListenerPause = false;
            s.spatialBlend = 1f;
            s.minDistance = 1.5f;
            s.maxDistance = maxDistance;
            s.priority = prio;
            float v = volume * gv * I.masterVolume;
            I.duckable[s] = v;
            s.volume = v * DuckGain;
            s.pitch = pitch * Random.Range(1f - pitchVar, 1f + pitchVar);
            s.Play();
        }

        /// <summary>Same as Play; name kept for groups with many variants (zombie voices etc.).</summary>
        public static void PlayVariant(string clip, Vector3 pos, float volume = 1f, float pitch = 1f, float pitchVar = 0.08f, float maxDistance = 45f)
            => Play(clip, pos, volume, pitch, pitchVar, maxDistance);

        public static void Play2D(string clip, float volume = 1f, float pitch = 1f, float pitchVar = 0.04f)
        {
            if (!Ensure()) return;
            var c = I.Resolve(clip, out float gv);
            if (!c) return;
            int prio = PriorityOf(clip, true);
            var s = I.Get(prio);
            if (!s) return;
            I.duckable.Remove(s);        // the player's own sounds are never ducked
            s.priority = prio;
            s.clip = c;
            s.spatialBlend = 0f;
            s.ignoreListenerPause = clip.StartsWith("ui"); // menu clicks still play while the world is paused
            s.volume = volume * gv * I.masterVolume;
            s.pitch = pitch * Random.Range(1f - pitchVar, 1f + pitchVar);
            s.Play();
        }
    }
}
