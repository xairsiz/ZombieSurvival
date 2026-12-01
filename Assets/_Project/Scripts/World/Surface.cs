using UnityEngine;

namespace ZS
{
    /// <summary>
    /// What a collider is made of, for footstep and impact sounds: terrain is read from its paint layers
    /// (grass / dirt / paving), everything else from object names (cars are metal, cabinets are wood...).
    /// </summary>
    public static class Surface
    {
        public enum Kind { Concrete, Grass, Dirt, Wood, Metal, Glass }

        static readonly string[] MetalWords = { "car", "bin", "lamp", "barrier", "container", "truck", "engine", "fridge", "rail", "pole", "van", "bus", "sign", "hydrant", "postbox", "phonebox", "workshop", "dumpster", "barrel", "locker" };
        static readonly string[] WoodWords = { "cabinet", "table", "shelf", "door", "board", "plank", "counter", "crate", "pallet", "bench", "stair", "couch", "pew", "workbench", "fence", "barricade", "bookshelf", "drawer", "unit" };

        public static Kind Of(Collider c, Vector3 point)
        {
            if (!c) return Kind.Concrete;
            if (c is TerrainCollider) return TerrainKind(c.GetComponent<Terrain>(), point);
            string n = Names(c.transform);
            if (n.Contains("glass") || n.Contains("window")) return Kind.Glass;
            foreach (var w in MetalWords) if (n.Contains(w)) return Kind.Metal;
            foreach (var w in WoodWords) if (n.Contains(w)) return Kind.Wood;
            // house floors: wooden boards indoors, stone/concrete outside
            if (n.Contains("foundation") || n.Contains("floor") || n.Contains("step"))
                return Indoors(point) ? Kind.Wood : Kind.Concrete;
            return Kind.Concrete;
        }

        static string Names(Transform t)
        {
            string s = "";
            for (int i = 0; i < 3 && t; i++, t = t.parent) s += t.name.ToLowerInvariant() + "|";
            return s;
        }

        /// <summary>A roof or ceiling overhead (roofs live on the Ignore Raycast layer).</summary>
        public static bool Indoors(Vector3 p) =>
            Physics.Raycast(p + Vector3.up * 0.5f, Vector3.up, 7f, Layers.WorldMask | (1 << Layers.IgnoreRaycast), QueryTriggerInteraction.Ignore);

        static Kind TerrainKind(Terrain t, Vector3 p)
        {
            if (!t) return Kind.Grass;
            var d = t.terrainData;
            Vector3 local = p - t.transform.position;
            int x = Mathf.Clamp((int)(local.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
            int z = Mathf.Clamp((int)(local.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
            var a = d.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int l = 1; l < a.GetLength(2); l++) if (a[0, 0, l] > a[0, 0, best]) best = l;
            // layer order from the terrain builder: Grass, Dirt, Pavement, Rubble, Lawn
            switch (best)
            {
                case 1: return Kind.Dirt;
                case 2: case 3: return Kind.Concrete;
                default: return Kind.Grass;
            }
        }

        public static string StepClip(Kind k)
        {
            switch (k)
            {
                // rework 2 audio: a recorded boot step for each surface the game knows
                case Kind.Grass: return "step_grass";
                case Kind.Dirt: return "step_dirt";
                case Kind.Wood: return "step_wood";
                case Kind.Metal: return "step_metal";
                default: return "step_concrete";
            }
        }

        public static string ImpactClip(Kind k)
        {
            switch (k)
            {
                case Kind.Metal: return "impact_metal";
                case Kind.Wood: return "impact_wood";
                case Kind.Glass: return "impact_glass";
                case Kind.Grass: case Kind.Dirt: return "impact_dirt";
                default: return "impact_concrete";
            }
        }
    }
}
