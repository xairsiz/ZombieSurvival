using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The director's tempo in data (remaster ZD1; numbers from the AI-director research): a calm start, a
    /// build-up of at least 15 s, a peak held 3-5 s that ends at a natural break (intensity under 90% and nothing on the
    /// player for 2 s), then 30-45 s of relax with no rushes and few new zombies. Intensity is 0-100 (the research uses 0-1): damage
    /// taken as a share of health, and kills within 3-10 m; it drains fully in about 30 s once nothing is on the player.
    /// Rush and horde-night sizes are the game's own and are not changed here. Off: the old timer-only director.
    /// </summary>
    [System.Serializable]
    public class DirectorProfile
    {
        public bool enabled = true;
        [Tooltip("Seconds of calm when the game starts")] public Vector2 calmTime = new Vector2(60f, 100f);
        [Tooltip("A peak can only come from intensity after this long in the build-up")] public float minBuildUp = 15f;
        [Tooltip("Intensity (0-100) at which the fight peaks")] public float peakIntensity = 100f;
        [Tooltip("Seconds the peak is held")] public Vector2 peakHold = new Vector2(3f, 5f);
        [Tooltip("The peak ends below this share of the peak intensity...")] [Range(0, 1)] public float peakExitShare = 0.9f;
        [Tooltip("...once nothing has been on the player for this long")] public float peakExitQuiet = 2f;
        [Tooltip("Seconds of relax after a peak: no rushes, no specials, fewer new zombies")] public Vector2 relaxTime = new Vector2(30f, 45f);
        [Tooltip("Seconds for intensity to drain from full to nothing once nothing is on the player")] public float fullDecaySeconds = 30f;
        [Tooltip("Kills closer than this count fully, further ones less, none beyond the second number")] public Vector2 killRange = new Vector2(3f, 10f);
        [Tooltip("Intensity for a kill at close range")] public float killIntensity = 7f;
        [Tooltip("Spawner pressure during the build-up, from its start to after 90 s")] public Vector2 buildUpPressure = new Vector2(1f, 1.35f);
        [Tooltip("Spawner pressure while relaxing")] public float relaxPressure = 0.45f;
        [Tooltip("No specials for this long after a crescendo")] public Vector2 specialGraceAfterCrescendo = new Vector2(30f, 60f);
        [Tooltip("Director decisions per second")] public float tickRate = 5f;

        [Header("Noise hordes")]
        [Tooltip("Loud noise heat (about one per gunshot) at which a horde comes to see what it was")] public float noiseHeatForHorde = 12f;
        [Tooltip("Seconds for noise heat to halve")] public float noiseHeatHalfLife = 25f;
        public float noiseHordeCooldown = 120f;
        [Tooltip("Only noises at least this loud (radius, m) build heat: gunshots, horns, crashes")] public float loudNoise = 40f;

        [Header("Runner packs")]
        [Tooltip("Chance per minute, during a night build-up, of a pack of runners from behind")] [Range(0, 1)] public float runnerPackChancePerMinute = 0.18f;
        public Vector2Int runnerPackSize = new Vector2Int(4, 6);

        [Header("Crowd round the player (AttackSlotRing)")]
        [Tooltip("Off: every chaser heads straight for the player and anyone in reach swings, as before")] public bool slotRing = true;
        [Tooltip("Attack positions round the player")] public int slots = 8;
        public float slotRadius = 1.2f;
        [Tooltip("Where zombies without a slot wait their turn")] public float waitRadius = 3f;
        [Tooltip("Chasers within this range take part")] public float ringRange = 9f;
        [Tooltip("How many may be swinging at the player at once")] public int maxSwinging = 4;
        [Tooltip("Packs of three or more swing round to their own side while closing in from further out")] public bool flank = true;
    }
}
