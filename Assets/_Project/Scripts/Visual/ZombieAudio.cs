using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Which recorded voice bank a zombie speaks with (rework 2, AUD9; rework 3, AUD006). Each type has its own bank:
    /// a brute's guttural roars, a hound's real dog snarls, the blind one's rasping hiss, a runner's ragged shrieks; the
    /// rest share the common bank of zombie performers. Pitch stays within a few semitones of the recording (AUD19).
    ///
    /// Rework 3 (ninth playtest item 19, "female zombies sometimes have male voices"): the bank was chosen by the
    /// zombie's type alone. Nothing asked the body: the Mixamo walkers 1-3 and runner 9 wear the "Zombiegirl" body
    /// (MixamoZombies roster: 3 of 8 walkers, 1 of 2 runners), and all of them spoke the common male bank; the female
    /// banks (zombie_f_*) were recorded and never played. Now the body's sex is read from the character model under
    /// the zombie (<see cref="SexOf"/>), once per zombie, and a female body only ever gets a female bank.
    /// </summary>
    public static class ZombieAudio
    {
        public enum Sex { Male, Female, Neutral, Animal }

        // the Mixamo characters under each zombie prefab's "Model" (Editor/MixamoZombies.cs roster)
        static readonly Dictionary<string, Sex> Characters = new Dictionary<string, Sex>
        {
            ["zombiegirl"] = Sex.Female,
            ["romero"] = Sex.Male,
            ["prisoner"] = Sex.Male,
            ["copzombie"] = Sex.Male,
            ["warzombie"] = Sex.Male,
            ["parasite"] = Sex.Male,
            ["skeletonzombie"] = Sex.Neutral,
        };
        static readonly string[] FemaleWords = { "girl", "woman", "female", "lady", "nurse", "mother", "bride" };
        static readonly Dictionary<Zombie, Sex> cache = new Dictionary<Zombie, Sex>();

        /// <summary>The sex of the body this zombie wears: the character model's name under it (Zombiegirl, Romero...),
        /// else a female word in a model or mesh name; hounds are animals and the skinless blind are neutral; the old
        /// procedural box bodies are male.</summary>
        public static Sex SexOf(Zombie z)
        {
            if (!z) return Sex.Male;
            var id = z;
            if (cache.TryGetValue(id, out var s)) return s;
            s = Find(z);
            cache[id] = s;
            return s;
        }

        static Sex Find(Zombie z)
        {
            if (z.variant == ZombieVariant.Hound) return Sex.Animal;
            foreach (var t in z.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("mixamorig")) continue;
                string n = t.name.ToLowerInvariant();
                if (Characters.TryGetValue(n, out var known)) return known;
            }
            foreach (var r in z.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant() + "|" + (r is SkinnedMeshRenderer smr && smr.sharedMesh ? smr.sharedMesh.name.ToLowerInvariant() : "");
                foreach (var w in FemaleWords) if (n.Contains(w)) return Sex.Female;
            }
            if (z.variant == ZombieVariant.Blind) return Sex.Neutral;
            return Sex.Male;
        }

        /// <summary>The key for a vocal ("zombie_idle", "zombie_alert", "zombie_chase", "zombie_attack", "zombie_hurt",
        /// "zombie_die", a runner's "zombie_screech") for this zombie's type and body, and the pitch to play it at.</summary>
        public static string VoiceKey(string clip, Zombie z, out float pitch) => VoiceKey(clip, z ? z.variant : ZombieVariant.Walker, SexOf(z), out pitch);

        /// <summary>Kept for callers without a zombie: a male (or the type's own) bank.</summary>
        public static string VoiceKey(string clip, ZombieVariant v, out float pitch) => VoiceKey(clip, v, v == ZombieVariant.Hound ? Sex.Animal : v == ZombieVariant.Blind ? Sex.Neutral : Sex.Male, out pitch);

        public static string VoiceKey(string clip, ZombieVariant v, Sex sex, out float pitch)
        {
            pitch = 1f;
            string cat = clip == "zombie_hurt" ? "pain" : clip == "zombie_die" ? "death" : clip.StartsWith("zombie_") ? clip.Substring(7) : clip;
            // a zombie's own shriek is its bank's alert (the runner's call); the horde screech is the director's
            if (cat == "screech") cat = "alert";
            bool female = sex == Sex.Female;
            string bank = null;
            switch (v)
            {
                case ZombieVariant.Brute: bank = female ? "zombie_f" : "brute"; break;
                case ZombieVariant.Giant: bank = female ? "zombie_f" : "brute"; pitch = 0.84f; break;      // three semitones under the brute
                case ZombieVariant.Hound: bank = "hound"; break;
                case ZombieVariant.Blind: bank = "blind"; break;
                case ZombieVariant.Runner: bank = female ? "runner_f" : "runner"; break;
                default: bank = female ? "zombie_f" : null; break;
            }
            var fx = AudioFX.Ensure();
            var m = fx ? fx.Manifest : null;
            if (bank != null && m)
            {
                // the type's own take for this moment, else its nearest (an attack for a pain, an alert for a chase)
                foreach (var c in Fallbacks(cat))
                    if (m.Has(bank + "_" + c)) return bank + "_" + c;
                if (v == ZombieVariant.Hound) { pitch = 1f; return "hound_idle"; }
            }
            if (female && m)
            {
                // a female body never falls back to a male bank: her own runner or walker takes, nearest first
                foreach (var c in Fallbacks(cat))
                    if (m.Has("zombie_f_" + c)) return "zombie_f_" + c;
                return "zombie_f_idle";
            }
            if (v == ZombieVariant.Giant) pitch = 0.84f;
            else if (v == ZombieVariant.Brute) pitch = 0.89f;
            else if (v == ZombieVariant.Runner) pitch = 1.06f;
            if (m)
                foreach (var c in Fallbacks(cat))
                    if (m.Has("zombie_" + c)) return "zombie_" + c;
            return "zombie_" + cat;
        }

        /// <summary>Which bank sex a voice key belongs to (tests): zombie_f_* and runner_f_* are female.</summary>
        public static Sex SexOfKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return Sex.Male;
            if (key.StartsWith("zombie_f_") || key.StartsWith("runner_f_")) return Sex.Female;
            if (key.StartsWith("hound_")) return Sex.Animal;
            if (key.StartsWith("blind_")) return Sex.Neutral;
            return Sex.Male;
        }

        static string[] Fallbacks(string cat)
        {
            switch (cat)
            {
                case "pain": return new[] { "pain", "attack" };
                case "death": return new[] { "death", "pain", "attack" };
                case "chase": return new[] { "chase", "alert", "attack" };
                case "alert": return new[] { "alert", "chase", "attack" };
                case "attack": return new[] { "attack", "alert" };
                case "idle": return new[] { "idle" };
                default: return new[] { cat };
            }
        }

        /// <summary>A special's call before it is seen (brute roar, hound snarl, blind hiss, runner shriek).</summary>
        public static string CueKey(Zombie z, out float pitch)
        {
            if (z && z.variant == ZombieVariant.Runner && SexOf(z) == Sex.Female)
            {
                pitch = 1f;
                var fx = AudioFX.Ensure();
                return fx && fx.Manifest && fx.Manifest.Has("runner_f_alert") ? "runner_f_alert" : "zombie_f_chase";
            }
            return CueKey(z ? z.variant : ZombieVariant.Walker, out pitch);
        }

        public static string CueKey(ZombieVariant v, out float pitch)
        {
            pitch = 1f;
            switch (v)
            {
                case ZombieVariant.Brute: return "brute_alert";
                case ZombieVariant.Giant: pitch = 0.84f; return "brute_alert";
                case ZombieVariant.Hound: return "hound_alert";
                case ZombieVariant.Blind: return "blind_alert";
                case ZombieVariant.Runner: return "runner_alert";
            }
            return "zombie_screech";
        }
    }
}
