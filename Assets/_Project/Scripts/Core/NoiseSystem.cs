using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Gunshots, footsteps and melee hits make noise; zombies inside the radius come to investigate.
    /// Rework 2: each noise has a kind and a volume and goes through <see cref="ZombieNoise"/>, where every zombie checks
    /// it against its own hearing (Project Zomboid style). The two-argument call is unchanged for existing callers.
    /// </summary>
    public static class NoiseSystem
    {
        public static Vector3 LastNoisePosition { get; private set; }
        public static float LastNoiseRadius { get; private set; }
        public static float LastNoiseTime { get; private set; } = -10f;

        public static void Emit(Vector3 position, float radius) => Emit(position, radius, NoiseKind.Generic);

        /// <param name="volume">How attractive the noise is when two are heard together; -1 = the radius.</param>
        /// <param name="sourceIsZombie">Zombies' own noises (thumps, alert groans) recruit other zombies but don't feed the director's noise heat.</param>
        public static void Emit(Vector3 position, float radius, NoiseKind kind, float volume = -1f, bool sourceIsZombie = false)
        {
            if (radius <= 0f) return;
            radius = ZombieNoise.Broadcast(position, radius, kind, volume, sourceIsZombie);
            if (radius > 10f && !sourceIsZombie)
            {
                LastNoisePosition = position;
                LastNoiseRadius = radius;
                LastNoiseTime = Time.time;
            }
        }
    }
}
