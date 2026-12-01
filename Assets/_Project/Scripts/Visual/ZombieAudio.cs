using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Which recorded voice bank a zombie speaks with (rework 2, AUD9). Each type has its own bank where one exists:
    /// a brute's deep human roars, a hound's real dog snarls, the blind one's rasping keen, a runner's shrieks; the
    /// rest share the common bank of human performers. Pitch stays within a few semitones of the recording (AUD19):
    /// the old code pitched one bank from 0.45x to 1.75x to fake every type, which turned voices into cartoons.
    /// </summary>
    public static class ZombieAudio
    {
        /// <summary>The key for a vocal ("zombie_idle", "zombie_attack", "zombie_hurt", "zombie_die") for this type,
        /// and the pitch to play it at.</summary>
        public static string VoiceKey(string clip, ZombieVariant v, out float pitch)
        {
            pitch = 1f;
            string cat = clip == "zombie_hurt" ? "pain" : clip == "zombie_die" ? "death" : clip.StartsWith("zombie_") ? clip.Substring(7) : clip;
            string bank = null;
            switch (v)
            {
                case ZombieVariant.Brute: bank = "brute"; break;
                case ZombieVariant.Giant: bank = "brute"; pitch = 0.84f; break;      // three semitones under the brute
                case ZombieVariant.Hound: bank = "hound"; break;
                case ZombieVariant.Blind: bank = "blind"; break;
                case ZombieVariant.Runner: bank = "runner"; break;
            }
            var fx = AudioFX.Ensure();
            if (bank != null && fx && fx.Manifest)
            {
                // the type's own take for this moment, else its nearest (an attack for a pain, an alert for a chase)
                foreach (var c in Fallbacks(cat))
                    if (fx.Manifest.Has(bank + "_" + c)) return bank + "_" + c;
                if (v == ZombieVariant.Hound) { pitch = 1f; return "hound_idle"; }
            }
            if (v == ZombieVariant.Giant) pitch = 0.84f;
            else if (v == ZombieVariant.Brute) pitch = 0.89f;
            else if (v == ZombieVariant.Runner) pitch = 1.06f;
            string common = "zombie_" + cat;
            return fx && fx.Manifest && fx.Manifest.Has(common) ? common : clip;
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
                default: return new[] { cat };
            }
        }

        /// <summary>A special's call before it is seen (brute roar, hound snarl, blind keen, runner shriek).</summary>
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
