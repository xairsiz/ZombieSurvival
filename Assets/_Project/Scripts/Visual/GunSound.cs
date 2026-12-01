using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Every gun's sound comes from its own profile of real recordings (rework 2, AUD5). Each shot plays the
    /// recorded report of that kind of gun (its own close mic, its own short tail), the gun's mechanism a few
    /// milliseconds later (slide, bolt, hammer), and a recorded tail chosen by the surroundings: a range recording's
    /// echo outdoors, a shot recorded in a room indoors. Nothing is generated or shared between guns: the old chain
    /// (a sine thump, a saturated "body" and Schroeder-reverb tails made at import) made every gun sound alike and
    /// is gone, as is the synthesized fallback that played "the old sounds" whenever a key was missing.
    /// </summary>
    public static class GunSound
    {
        public struct Profile
        {
            public string key;        // context: shot_, mech_, tail_out_, tail_in_ + key
            public float gain;        // loudness rank (pump 1.0 ... machine pistol lowest), applied in the manifest
            public float mechDelay;   // seconds from the report to the mechanism (the slide or bolt cycling)
            public float mechGain;
            public bool automatic;
        }

        public static Profile For(WeaponDefinition w)
        {
            switch (w ? w.model : WeaponModelKind.Glock)
            {
                case WeaponModelKind.PumpShotgun: return new Profile { key = "shotgun", gain = 1.00f, mechDelay = 0f, mechGain = 0f };
                case WeaponModelKind.Deagle: return new Profile { key = "deagle", gain = 0.94f, mechDelay = 0.03f, mechGain = 0.35f };
                case WeaponModelKind.Revolver: return new Profile { key = "revolver", gain = 0.84f, mechDelay = 0f, mechGain = 0.3f };
                case WeaponModelKind.AK47: return new Profile { key = "rifle", gain = 0.75f, mechDelay = 0.025f, mechGain = 0.3f, automatic = true };
                case WeaponModelKind.Uzi: return new Profile { key = "smg", gain = 0.56f, mechDelay = 0.015f, mechGain = 0.3f, automatic = true };
                default: return new Profile { key = "pistol", gain = 0.63f, mechDelay = 0.02f, mechGain = 0.3f };
            }
        }

        static AudioSource[] tails = new AudioSource[2];
        static int tailIndex;
        static float lastShotAt = -9f;
        static int streak;

        /// <summary>The player's own shot, heard from the gun (2D).</summary>
        public static void Fire(WeaponDefinition w, bool suppressed, Vector3 head)
        {
            var fx = AudioFX.Ensure();
            if (!fx) return;
            var p = For(w);
            bool inside = Indoors(head);
            // sustained fire builds up a little over the first ten shots (+1.5 dB)
            streak = Time.time - lastShotAt < 0.25f ? streak + 1 : 0;
            lastShotAt = Time.time;
            float build = Mathf.Lerp(1f, 1.19f, Mathf.Min(streak, 10) / 10f);
            string ctx = p.key;
            if (suppressed)
            {
                Shot(fx, "shot_suppressed", ctx, 1f);
                Mech(fx, p, ctx, 1.6f);                                   // the action is most of what you hear
                PlayTail((inside ? "tail_in_" : "tail_out_") + ctx, 0.12f, ctx);
                AudioFX.Duck(0.9f, 0.2f);
                return;
            }
            Shot(fx, "shot_" + ctx, ctx, build);
            Mech(fx, p, ctx, 1f);
            PlayTail((inside ? "tail_in_" : "tail_out_") + ctx, (inside ? 0.8f : 0.6f) * build, ctx);
            // the world steps back for a moment: zombies, ambience and distant sounds dip, the gun never does
            AudioFX.Duck(Mathf.Lerp(0.63f, 0.5f, p.gain), 0.32f);
        }

        static void Shot(AudioFX fx, string key, string ctx, float volume)
        {
            fx.PlayKey(key, Vector3.zero, true, volume, 1f, -1f, 0f);
        }

        static void Mech(AudioFX fx, Profile p, string ctx, float scale)
        {
            if (p.mechGain <= 0f) return;
            string key = "mech_" + ctx;
            if (p.mechDelay <= 0.001f) fx.PlayKey(key, Vector3.zero, true, p.mechGain * scale, 1f, -1f, 0f);
            else fx.StartCoroutine(Later(fx, key, p.mechDelay, p.mechGain * scale));
        }

        static System.Collections.IEnumerator Later(AudioFX fx, string key, float delay, float volume)
        {
            float until = Time.time + delay;
            while (Time.time < until) yield return null;
            if (fx) fx.PlayKey(key, Vector3.zero, true, volume, 1f, -1f, 0f);
        }

        /// <summary>
        /// Tails ring for seconds; one voice per shot of a machine pistol would need dozens. Two sources alternate:
        /// each shot starts its tail on the other one, the next crack hides the cut, and after the last shot the whole
        /// tail rings out.
        /// </summary>
        static void PlayTail(string key, float volume, string ctx)
        {
            var fx = AudioFX.Ensure();
            if (!fx) return;
            var e = fx.EntryFor(key, ctx);
            if (e == null || e.clips.Count == 0) { fx.Resolve(key, out _); return; }
            tailIndex = 1 - tailIndex;
            var s = tails[tailIndex];
            if (!s)
            {
                var go = new GameObject("GunTail" + tailIndex);
                go.transform.SetParent(fx.transform, false);
                s = tails[tailIndex] = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.priority = 6;
                s.reverbZoneMix = 0f;      // the tail is the recorded room already
            }
            s.outputAudioMixerGroup = fx.GroupFor(SoundManifest.Bus.PlayerWeapons);
            var other = tails[1 - tailIndex];
            if (other && other.isPlaying) other.volume *= 0.5f;     // the older tail steps back under the new one
            var c = fx.Pick(e);
            s.clip = c;
            s.volume = Mathf.Clamp01(volume * e.volume * fx.masterVolume);
            s.pitch = Random.Range(0.985f, 1.015f);
            s.Play();
            AudioFX.Log.Add(e.key + "|" + c.name);
        }

        /// <summary>A spent case or hull landing: its own recording per surface and case type (AUD11). Quieter on later
        /// bounces, silent under 0.4 m/s.</summary>
        public static void Casing(Vector3 pos, Collider surface, bool hull, float speed, int bounce)
        {
            if (speed < 0.4f) return;
            var kind = Surface.Of(surface, pos);
            string s = kind == Surface.Kind.Wood ? "wood" : kind == Surface.Kind.Metal ? "metal" : kind == Surface.Kind.Grass || kind == Surface.Kind.Dirt ? "dirt" : "concrete";
            if (hull && s == "metal") s = "concrete";
            float gain = Mathf.Clamp((speed - 0.4f) / 2f, 0.2f, 1f) * (bounce > 1 ? 0.4f : 1f);
            AudioFX.Play((hull ? "hull_" : "casing_") + s, pos, gain, 1f, -1f, 14f);
        }

        static float checkedAt = -10f;
        static Vector3 checkedFrom;
        static bool indoors;

        /// <summary>A roof overhead and walls close on most sides. Cached for a moment (automatic fire).</summary>
        public static bool Indoors(Vector3 head)
        {
            if (Time.time - checkedAt < 0.3f && (head - checkedFrom).sqrMagnitude < 1f) return indoors;
            checkedAt = Time.time;
            checkedFrom = head;
            bool roof = Physics.Raycast(head, Vector3.up, 12f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            int walls = 0;
            if (roof)
                for (int i = 0; i < 8; i++)
                    if (Physics.Raycast(head, Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward, 7f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) walls++;
            indoors = roof && walls >= 5;
            return indoors;
        }
    }
}
