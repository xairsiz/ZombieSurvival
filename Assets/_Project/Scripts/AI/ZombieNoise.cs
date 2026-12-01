using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>What made a noise (rework 2): zombies weigh footsteps, guns, thumps and voices differently.</summary>
    public enum NoiseKind { Generic, Footstep, FootstepSneak, Gunshot, Melee, Voice, Thump, Vehicle, Alarm, Impact, Lure }

    /// <summary>
    /// One noise as the zombies hear it (rework 2; research "Project Zomboid zombie AI, senses and hordes" §1):
    /// a radius (how far it carries) and a volume (how attractive it is, used to rank two sounds heard together),
    /// separate from the audio clip that plays. The audio stream should give each sound an audible range close to its
    /// radius ("what you hear is what they hear").
    /// </summary>
    public struct NoiseEvent
    {
        public Vector3 position;
        public float radius;
        public float volume;
        public NoiseKind kind;
        public bool sourceIsZombie;
        public bool indoors;
        public float time;
    }

    /// <summary>
    /// The zombies' side of <see cref="NoiseSystem"/> (rework 2):
    ///  - every noise goes to every zombie, which checks it against its own hearing (profile, distance, rolls);
    ///  - loud noises made indoors carry less far (×0.7), as in Project Zomboid;
    ///  - repeated loud noise heats the map in 32 m cells; the heat fades with a 90 s half-life. Idle zombies far
    ///    beyond a noise's radius drift towards hot cells, so gunfire in one street slowly pulls the neighbourhood's
    ///    dead there (Project Zomboid's virtual zombies follow sounds up to 100 tiles; horde drift).
    /// </summary>
    public static class ZombieNoise
    {
        public const float CellSize = 32f;
        public const float HeatHalfLife = 90f;
        /// <summary>Multiplier on every noise radius (Project Zomboid's firearm multiplier runs 0.2-2).</summary>
        public static float NoiseScale = 1f;
        /// <summary>The last noise a zombie could act on (tests, debug overlay).</summary>
        public static NoiseEvent Last;
        public static int Events { get; private set; }

        struct Cell { public float heat, time; public Vector3 centre; }
        static readonly Dictionary<long, Cell> heat = new Dictionary<long, Cell>(64);
        static readonly List<long> stale = new List<long>(16);
        static float nextSweep;

        static long Key(Vector3 p) => ((long)Mathf.FloorToInt(p.x / CellSize) << 32) ^ (uint)Mathf.FloorToInt(p.z / CellSize);

        /// <summary>Sends a noise to every zombie. Returns the radius after indoor muffling.</summary>
        public static float Broadcast(Vector3 position, float radius, NoiseKind kind, float volume, bool sourceIsZombie)
        {
            radius *= NoiseScale;
            if (kind == NoiseKind.Generic && radius >= 40f) kind = NoiseKind.Gunshot;          // loud and sudden: the weapons code's shots
            bool indoors = false;
            if (!sourceIsZombie && radius >= 20f && (kind == NoiseKind.Gunshot || kind == NoiseKind.Generic || kind == NoiseKind.Impact) && Indoors(position))
            {
                indoors = true;
                radius *= 0.7f;
            }
            if (volume < 0f) volume = radius;
            var ev = new NoiseEvent { position = position, radius = radius, volume = volume, kind = kind, sourceIsZombie = sourceIsZombie, indoors = indoors, time = Time.time };
            Events++;
            if (!sourceIsZombie && volume >= 25f) AddHeat(position, volume);
            var all = Zombie.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var z = all[i];
                if (z && z.Hear(in ev)) Last = ev;
            }
            return radius;
        }

        static readonly RaycastHit[] probe = new RaycastHit[1];

        /// <summary>A roof overhead and walls on at least three sides within 10 m.</summary>
        public static bool Indoors(Vector3 p)
        {
            Vector3 o = p + Vector3.up * 1.3f;
            if (Physics.RaycastNonAlloc(o, Vector3.up, probe, 8f, Layers.WorldMask, QueryTriggerInteraction.Ignore) == 0) return false;
            int walls = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 90f + 45f, 0f) * Vector3.forward;
                if (Physics.RaycastNonAlloc(o, d, probe, 10f, Layers.WorldMask, QueryTriggerInteraction.Ignore) > 0) walls++;
            }
            return walls >= 3;
        }

        // ------------------------------------------------------------------ heat map (horde drift)
        static void AddHeat(Vector3 p, float volume)
        {
            long k = Key(p);
            heat.TryGetValue(k, out var c);
            float h = Now(c);
            float add = Mathf.Clamp(volume / 50f, 0.25f, 4f);          // a pistol shot 2, a rifle 3, a shotgun 4
            // the cell remembers where in it the noise was (a running mean weighted by heat)
            c.centre = h > 0.01f ? Vector3.Lerp(c.centre, p, add / (h + add)) : p;
            c.heat = Mathf.Min(h + add, 40f);
            c.time = Time.time;
            heat[k] = c;
        }

        /// <summary>A cell's heat now (it halves every <see cref="HeatHalfLife"/> seconds).</summary>
        static float Now(in Cell c) => c.heat <= 0f ? 0f : c.heat * Mathf.Pow(0.5f, Mathf.Max(0f, Time.time - c.time) / HeatHalfLife);

        /// <summary>How hot the map is at a point (sum of repeated loud noise there, fading).</summary>
        public static float HeatAt(Vector3 p) => heat.TryGetValue(Key(p), out var c) ? Now(c) : 0f;

        /// <summary>
        /// The hottest place a zombie at <paramref name="from"/> would drift to: heat at least <paramref name="min"/>,
        /// within a reach that grows with the heat (about 130 m after three pistol shots, up to 240 m for a long firefight).
        /// </summary>
        public static bool HotSpot(Vector3 from, float min, out Vector3 spot, out float best)
        {
            spot = from; best = 0f;
            bool found = false;
            float bestScore = 0f;
            bool sweep = Time.time >= nextSweep;
            if (sweep) { nextSweep = Time.time + 10f; stale.Clear(); }
            foreach (var kv in heat)
            {
                float h = Now(kv.Value);
                if (h < 0.2f) { if (sweep) stale.Add(kv.Key); continue; }
                if (h < min) continue;
                Vector3 at = kv.Value.centre;
                float reach = HeatReach(h);
                float dx = at.x - from.x, dz = at.z - from.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > reach) continue;
                float score = h / (1f + d / 80f);
                if (score > bestScore) { bestScore = score; spot = at; best = h; found = true; }
            }
            if (sweep) foreach (var k in stale) heat.Remove(k);
            return found;
        }

        /// <summary>How far away idle zombies still drift towards a cell of this heat (metres).</summary>
        public static float HeatReach(float h) => Mathf.Min(240f, 60f + h * 15f);

        /// <summary>Forgets all heat (tests, new game).</summary>
        public static void ClearHeat() => heat.Clear();
    }
}
