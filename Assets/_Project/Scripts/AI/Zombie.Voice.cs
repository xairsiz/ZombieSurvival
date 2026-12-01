using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Rework 2 (roster research ZR3): who gets to speak. Only zombies within 40 m speak (a runner's shriek 60 m), and at
    /// most 12 voices at once: a 60-zombie rush is a crowd bed and a dozen voices, not 60 sources fighting for the mix.
    /// Deaths, attacks and shrieks may take the slot ending soonest. The voice itself (which recorded bank, which pitch)
    /// is ZombieVoice, the audio stream's.
    /// </summary>
    public partial class Zombie
    {
        /// <summary>Most zombie voices at once (ZR3).</summary>
        public const int MaxVoices = 12;
        static readonly float[] voiceEnds = new float[MaxVoices];
        /// <summary>Voices that wanted to speak but had no slot (tests, debug).</summary>
        public static int VoicesDropped { get; private set; }
        public static int VoicesNow { get { int n = 0; for (int i = 0; i < MaxVoices; i++) if (voiceEnds[i] > Time.time) n++; return n; } }

        /// <summary>Speaks if it is near enough and a voice is free.</summary>
        void Voice(string clip, float volume)
        {
            bool shriek = clip == "zombie_screech";
            float range = shriek ? 60f : 40f;
            if (player && (player.position - transform.position).sqrMagnitude > range * range) return;
            if (!TakeVoice(clip == "zombie_die" || clip == "zombie_attack" || shriek)) return;
            ZombieVoice(clip, volume);
        }

        /// <summary>A free voice slot for about 1.6 s; an important sound may take the slot ending soonest.</summary>
        static bool TakeVoice(bool important)
        {
            int soonest = 0;
            for (int i = 0; i < MaxVoices; i++)
            {
                if (voiceEnds[i] <= Time.time) { voiceEnds[i] = Time.time + 1.6f; return true; }
                if (voiceEnds[i] < voiceEnds[soonest]) soonest = i;
            }
            if (!important) { VoicesDropped++; return false; }
            voiceEnds[soonest] = Time.time + 1.6f;
            return true;
        }
    }
}
