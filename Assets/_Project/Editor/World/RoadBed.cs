using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The last step of the world build (MAP009, ninth playtest item 17): the terrain is lowered under every road and
    /// pavement mesh to at least <see cref="Clear"/> below its surface. Roads were built over the ground of their
    /// own moment; sections shaped the ground near their pads afterwards, the terrain's triangles differ from the
    /// bilinear height the roads read, and the Morriston border was sealed separately. The map audit found the terrain
    /// above the asphalt in 751 spots on the world roads (up to 0.57 m at the town's north exit) and within 3 cm of
    /// it on slopes, where the terrain's level of detail moves it by centimetres as you walk: grass and mud patches
    /// that come and go on the road ("textures glitch while walking").
    /// It reads the finished meshes (a ray on each road's own collider at every terrain sample under it), so it
    /// holds for every road builder, and it only ever lowers the terrain.
    /// </summary>
    public static class RoadBed
    {
        public const float Clear = 0.12f;

        public static void Seal()
        {
            var terrains = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude);
            var cols = new List<MeshCollider>();
            foreach (var mc in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude))
            {
                if (!mc.enabled || mc.isTrigger || !mc.sharedMesh || !mc.GetComponent<MeshRenderer>()) continue;
                if (!UnderRoads(mc.transform)) continue;
                cols.Add(mc);
            }
            int lowered = 0, samples = 0;
            float worst = 0f;
            foreach (var t in terrains)
            {
                var d = t.terrainData;
                if (!d) continue;
                int res = d.heightmapResolution;
                Vector3 tp = t.transform.position, size = d.size;
                float[,] h = null;
                bool dirty = false;
                foreach (var c in cols)
                {
                    var b = c.bounds;
                    if (b.max.x < tp.x || b.min.x > tp.x + size.x || b.max.z < tp.z || b.min.z > tp.z + size.z) continue;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt((b.min.x - tp.x) / size.x * (res - 1)), 0, res - 1);
                    int x1 = Mathf.Clamp(Mathf.CeilToInt((b.max.x - tp.x) / size.x * (res - 1)), 0, res - 1);
                    int z0 = Mathf.Clamp(Mathf.FloorToInt((b.min.z - tp.z) / size.z * (res - 1)), 0, res - 1);
                    int z1 = Mathf.Clamp(Mathf.CeilToInt((b.max.z - tp.z) / size.z * (res - 1)), 0, res - 1);
                    if (h == null) h = d.GetHeights(0, 0, res, res);
                    for (int iz = z0; iz <= z1; iz++)
                        for (int ix = x0; ix <= x1; ix++)
                        {
                            float x = tp.x + ix / (float)(res - 1) * size.x, z = tp.z + iz / (float)(res - 1) * size.z;
                            var ray = new Ray(new Vector3(x, b.max.y + 1f, z), Vector3.down);
                            if (!c.Raycast(ray, out var hit, b.size.y + 2f) || hit.normal.y < 0.5f) continue;
                            samples++;
                            float want = (hit.point.y - Clear - tp.y) / size.y;
                            if (h[iz, ix] <= want) continue;
                            worst = Mathf.Max(worst, (h[iz, ix] - want) * size.y);
                            h[iz, ix] = Mathf.Max(0f, want);
                            lowered++;
                            dirty = true;
                        }
                }
                if (dirty) d.SetHeights(0, 0, h);
            }
            Physics.SyncTransforms();
            SettleTrees(terrains);
            Debug.Log($"[RoadBed] {cols.Count} road and pavement colliders, {samples} terrain samples under them, {lowered} lowered to {Clear:0.00} m under the surface (the most by {worst:0.00} m)");
        }

        /// <summary>
        /// The open world's trees were planted on the height function before the border, the skirt and the sections
        /// shaped the ground round them; the map audit found 1,600 of them standing on nothing (up to 2.7 m at the
        /// west edge). Every one now stands on the finished terrain, its trunk sunk 8 cm into the lowest ground round
        /// its foot (lesson: anything placed before the ground is final must be checked against the final ground).
        /// </summary>
        static void SettleTrees(Terrain[] terrains)
        {
            int moved = 0, n = 0; float most = 0f;
            foreach (var veg in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (veg.name != "WorldVegetation") continue;
                foreach (var lg in veg.GetComponentsInChildren<LODGroup>())
                {
                    var t = lg.transform; var p = t.position;
                    float ground = float.PositiveInfinity;
                    foreach (var o in new[] { Vector2.zero, new Vector2(0.4f, 0f), new Vector2(-0.4f, 0f), new Vector2(0f, 0.4f), new Vector2(0f, -0.4f) })
                    {
                        float x = p.x + o.x, z = p.z + o.y;
                        foreach (var tr in terrains)
                        {
                            var d = tr.terrainData; var tp = tr.transform.position;
                            if (!d || x < tp.x || z < tp.z || x > tp.x + d.size.x || z > tp.z + d.size.z) continue;
                            ground = Mathf.Min(ground, tr.SampleHeight(new Vector3(x, 0f, z)) + tp.y);
                            break;
                        }
                    }
                    if (float.IsPositiveInfinity(ground)) continue;
                    n++;
                    float want = ground - 0.08f * t.lossyScale.y;
                    if (Mathf.Abs(want - p.y) < 0.03f) continue;
                    most = Mathf.Max(most, Mathf.Abs(want - p.y));
                    t.position = new Vector3(p.x, want, p.z);
                    moved++;
                }
            }
            Debug.Log($"[RoadBed] trees: {moved} of {n} re-seated on the finished terrain (the most by {most:0.00} m)");
        }

        static bool UnderRoads(Transform t)
        {
            for (var p = t; p; p = p.parent)
            {
                string n = p.name;
                if (n == "Roads" || n == "Streets") return true;
                if (n.StartsWith("Bridge")) return false;   // a deck stands over the ground on purpose
            }
            return false;
        }
    }
}
