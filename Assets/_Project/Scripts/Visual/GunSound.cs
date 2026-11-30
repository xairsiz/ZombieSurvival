using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Layered gunfire (third playtest: "all of them sound the same"). Each shot plays four layers: the recorded crack,
    /// a low thump sized to the calibre, the mechanical action (slide, bolt, cylinder), and a tail picked by the
    /// surroundings: a rolling slap-back echo outdoors, a short boomy room indoors. Loudness follows the gun: shotgun
    /// and Desert Eagle loudest, Uzi lightest. SoundImporter makes the thump and tail clips from the range recordings.
    /// </summary>
    public static class GunSound
    {
        public struct Profile
        {
            public string key;        // clip groups: shot_, thump_, tail_out_, tail_in_ + key
            public float gain;        // overall loudness of this gun
            public float pitch;       // crack pitch
            public float thump;       // low-end layer, relative
            public float tail;        // tail, relative
            public string mech;       // mechanical layer group (null for none)
            public float mechGain, mechPitch;
        }

        public static Profile For(WeaponDefinition w)
        {
            switch (w ? w.model : WeaponModelKind.Glock)
            {
                case WeaponModelKind.PumpShotgun: return new Profile { key = "shotgun", gain = 1.00f, pitch = 0.97f, thump = 1.00f, tail = 1.00f, mech = null };
                // (sixth playtest: real .44 and .357 recordings, played at their own pitch)
                case WeaponModelKind.Deagle: return new Profile { key = "deagle", gain = 1.00f, pitch = 1.00f, thump = 0.95f, tail = 0.90f, mech = "mech_slide", mechGain = 0.34f, mechPitch = 0.85f };
                case WeaponModelKind.Revolver: return new Profile { key = "revolver", gain = 0.95f, pitch = 1.00f, thump = 0.80f, tail = 0.85f, mech = "mech_cylinder", mechGain = 0.30f, mechPitch = 1.1f };
                case WeaponModelKind.AK47: return new Profile { key = "rifle", gain = 0.93f, pitch = 1.00f, thump = 0.70f, tail = 0.95f, mech = "mech_bolt", mechGain = 0.26f, mechPitch = 1f };
                case WeaponModelKind.Uzi: return new Profile { key = "smg", gain = 0.72f, pitch = 1.06f, thump = 0.35f, tail = 0.60f, mech = "mech_bolt", mechGain = 0.20f, mechPitch = 1.25f };
                default: return new Profile { key = "pistol", gain = 0.80f, pitch = 1.00f, thump = 0.45f, tail = 0.70f, mech = "mech_slide", mechGain = 0.28f, mechPitch = 1.05f };
            }
        }

        static AudioSource tailSource;

        /// <summary>The player's own shot, heard from the gun (2D).</summary>
        static float lastShotAt = -9f;
        static int streak;

        /// <summary>The player's own shot, heard from the gun (2D).</summary>
        public static void Fire(WeaponDefinition w, bool suppressed, Vector3 head)
        {
            var p = For(w);
            bool inside = Indoors(head);
            string tail = (inside ? "tail_in_" : "tail_out_") + p.key;
            // sustained fire builds up the room over the first shots (research: CoD WWII's bunker sound)
            streak = Time.time - lastShotAt < 0.2f ? streak + 1 : 0;
            lastShotAt = Time.time;
            float build = 1f + 0.05f * Mathf.Min(streak, 8);
            if (suppressed)
            {
                AudioFX.Play2D("shot_suppressed", 0.55f, 1f, 0.05f);
                if (p.mech != null) AudioFX.Play2D(p.mech, p.mechGain * 1.4f, p.mechPitch, 0.06f);   // the action is most of what you hear
                PlayTail(tail, p.tail * 0.15f);
                AudioFX.Duck(0.88f, 0.2f);
                return;
            }
            // Sixth playtest: "the gun sounds are still the same". The real recording leads now, with its own outdoor
            // tail; the synthesized sine thump is gone, the body (the shot's own low end) and the made-up room are
            // kept low, indoors more than out (the recordings are outdoors, a room needs its reflections).
            AudioFX.Play2D("shot_" + p.key, 1.0f * p.gain, p.pitch, 0.025f);
            AudioFX.Play2D("body_" + p.key, 0.22f * p.gain * Mathf.Lerp(0.7f, 1f, p.thump), 1f, 0.03f);
            if (p.mech != null) AudioFX.Play2D(p.mech, p.mechGain, p.mechPitch, 0.06f);
            PlayTail(tail, p.tail * p.gain * (inside ? 0.55f : 0.3f) * build);
            // the world steps back for a moment: zombies, ambience and distant sounds dip, the gun never does
            AudioFX.Duck(Mathf.Lerp(0.62f, 0.5f, p.gain), 0.32f);
        }

        /// <summary>
        /// Tails ring for seconds; one per shot of an Uzi would need dozens of voices. One source restarts with every
        /// shot instead: the next crack hides the cut, and after the last shot the whole tail rings out.
        /// </summary>
        static void PlayTail(string group, float volume)
        {
            var fx = AudioFX.Ensure();
            if (!fx) return;
            var clip = fx.Resolve(group, out float gv);
            if (!clip) return;
            if (!tailSource)
            {
                var go = new GameObject("GunTail");
                go.transform.SetParent(fx.transform, false);
                tailSource = go.AddComponent<AudioSource>();
                tailSource.playOnAwake = false;
                tailSource.spatialBlend = 0f;
                tailSource.priority = 64;
            }
            tailSource.clip = clip;
            tailSource.volume = volume * gv * fx.masterVolume;
            tailSource.pitch = Random.Range(0.98f, 1.02f);
            tailSource.Play();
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
