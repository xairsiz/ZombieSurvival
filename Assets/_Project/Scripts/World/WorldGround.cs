using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The open world has nine terrain tiles; <c>Terrain.activeTerrain</c> is only one of them. These helpers find the
    /// tile under a point, so spawners and the director put zombies on the right ground anywhere in the world.
    /// </summary>
    public static class WorldGround
    {
        /// <summary>The terrain whose square contains the point (x,z), or null.</summary>
        public static Terrain TerrainAt(Vector3 p)
        {
            var all = Terrain.activeTerrains;
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (!t || !t.terrainData) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t;
            }
            return Terrain.activeTerrain;
        }

        /// <summary>
        /// The camera's far plane follows the global fog: it stops where the fog is about 97% thick (no point drawing
        /// what the fog hides), never under the old 175 m, never over 3 km; times the view-distance setting. When the
        /// fog is thinned for the open world, the view opens up by itself.
        /// </summary>
        public static float FarClip(float viewScale)
        {
            float d = 175f;
            if (RenderSettings.fog)
            {
                float k = RenderSettings.fogDensity;
                if (RenderSettings.fogMode == FogMode.ExponentialSquared) { if (k > 0f) d = 1.87f / k; }
                else if (RenderSettings.fogMode == FogMode.Exponential) { if (k > 0f) d = 3.5f / k; }
                else d = RenderSettings.fogEndDistance;
            }
            else d = 3000f;
            return Mathf.Clamp(d, 175f, 3000f) * viewScale;
        }

        /// <summary>Ground height at (x,z), or the given fallback when there is no terrain there.</summary>
        public static float Height(Vector3 p, float fallback)
        {
            var t = TerrainAt(p);
            return t ? t.SampleHeight(p) + t.transform.position.y : fallback;
        }
    }
}
