using UnityEngine;

namespace ZS
{
    /// <summary>Gunshots, footsteps and melee hits make noise; zombies inside the radius come to investigate.</summary>
    public static class NoiseSystem
    {
        public static Vector3 LastNoisePosition { get; private set; }
        public static float LastNoiseRadius { get; private set; }
        public static float LastNoiseTime { get; private set; } = -10f;

        public static void Emit(Vector3 position, float radius)
        {
            if (radius <= 0f) return;
            if (radius > 10f)
            {
                LastNoisePosition = position;
                LastNoiseRadius = radius;
                LastNoiseTime = Time.time;
            }
            var all = Zombie.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var z = all[i];
                if (z) z.Hear(position, radius);
            }
        }
    }
}
