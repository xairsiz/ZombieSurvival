using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Rework 2 (MAP008): the street dressing for the four sections, whose streets are not Morriston's OSM roads.
    /// Each section passes its street centre lines (with carriageway width and whether shops line them); this lays
    /// the same layer Morriston gets - leaf drifts, silt and rubbish in the gutters, paper and litter on the
    /// pavements, posters on the walls, Swansea's bag piles, a quiet story now and then - but only things that never
    /// block: flat decals and props without colliders. The sections' doors and navmesh stay exactly as their
    /// builders made them. Spots with anything solid at knee height are skipped.
    /// </summary>
    public static class StreetDressing
    {
        public struct Street
        {
            public Vector2 a, b;      // world XZ
            public float width;       // carriageway
            public float pave;        // pavement width (0 = none)
            public bool shops;
        }

        static System.Random rng;
        static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static bool C(float p) => rng.NextDouble() < p;
        static T Pick<T>(IList<T> l) => l[rng.Next(l.Count)];

        static readonly RaycastHit[] hits = new RaycastHit[32];

        /// <summary>
        /// Height of the walkable surface under p: the highest upward-facing hit within 0.45 m of the lowest one
        /// (terrain, then the road or pavement on it), so the top of a bin, a car or a roof is never taken for ground.
        /// float.MinValue when there is nothing below.
        /// </summary>
        static float Ground(float x, float z)
        {
            if (baseY.HasValue)
            {
                // a section built on a raised pad (the city): the terrain under the pad is the lowest hit, so build 6
                // laid every city decal under the pavement. Take the highest floor within 0.7 m of the section's level.
                float b = baseY.Value;
                int m = Physics.RaycastNonAlloc(new Vector3(x, b + 4f, z), Vector3.down, hits, 10f, ~0, QueryTriggerInteraction.Ignore);
                float top = float.MinValue;
                for (int i = 0; i < m; i++)
                    if (hits[i].normal.y > 0.7f && Mathf.Abs(hits[i].point.y - b) < 0.7f) top = Mathf.Max(top, hits[i].point.y);
                return top;
            }
            int n = Physics.RaycastNonAlloc(new Vector3(x, 400f, z), Vector3.down, hits, 800f, ~0, QueryTriggerInteraction.Ignore);
            float low = float.MaxValue;
            for (int i = 0; i < n; i++) if (hits[i].normal.y > 0.7f) low = Mathf.Min(low, hits[i].point.y);
            if (low == float.MaxValue) return float.MinValue;
            float best = low;
            for (int i = 0; i < n; i++) if (hits[i].normal.y > 0.7f && hits[i].point.y < low + 0.45f) best = Mathf.Max(best, hits[i].point.y);
            return best;
        }

        static List<Street> all;
        static float? baseY;

        /// <summary>True when p is on another street's carriageway or pavement (a crossing): nothing goes there.</summary>
        static bool InOtherStreet(Vector2 p, Street self)
        {
            foreach (var o in all)
            {
                if (o.a == self.a && o.b == self.b) continue;
                if (OsmData.SegDist(p, o.a, o.b, out _) < o.width * 0.5f + o.pave + 0.5f) return true;
            }
            return false;
        }

        static bool Solid(Vector2 p, float r)
        {
            float g = Ground(p.x, p.y);
            return g == float.MinValue || Physics.CheckSphere(new Vector3(p.x, g + 0.75f, p.y), r, ~0, QueryTriggerInteraction.Ignore);
        }

        // where the floor decals went (build 10: the city's 8,649 decals could hardly be seen in its street photos)
        static int floorTries, floorNoGround, floorDropped;
        static float floorHeightSum;
        static readonly List<string> floorSamples = new List<string>();

        static bool Floor(string cell, Vector2 p, float w, float h, float angle, float lift)
        {
            floorTries++;
            float g = Ground(p.x, p.y);
            if (g == float.MinValue) { floorNoGround++; return false; }
            if (baseY.HasValue) floorHeightSum += g - baseY.Value;
            if (floorSamples.Count < 4 && floorTries % 500 == 1) floorSamples.Add($"({p.x:0.0}, {g:0.00}, {p.y:0.0})");
            // the city's painted street surfaces stand up to 2 cm above their colliders, which the probe reads: decals laid
            // 2 cm over the collider ended 2 mm over the paint and flickered or vanished (map audit, ninth playtest item 17)
            bool ok = DecalKit.Add(cell, new Vector3(p.x, g, p.y), Vector3.up, w, h, angle, (x, z) => { float y = Ground(x, z); return y == float.MinValue ? g : y; }, lift + 0.02f);
            if (!ok) floorDropped++;
            return ok;
        }

        static bool Wall(string cell, Vector2 from, Vector2 dir, float height, float w, float h)
        {
            float g = Ground(from.x, from.y);
            if (g == float.MinValue) return false;
            var o = new Vector3(from.x, g + height, from.y);
            if (!Physics.Raycast(o, new Vector3(dir.x, 0, dir.y), out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(hit.normal.y) > 0.2f || hit.collider.GetComponentInParent<LODGroup>()) return false;
            Vector3 n = hit.normal, t = Vector3.Cross(Vector3.up, n).normalized;
            foreach (var (a, b) in new[] { (-0.5f, -0.5f), (0.5f, -0.5f), (0.5f, 0.5f), (-0.5f, 0.5f) })
            {
                var q = hit.point + t * a * w + Vector3.up * b * h + n * 0.2f;
                if (!Physics.Raycast(q, -n, out var h2, 0.6f, ~0, QueryTriggerInteraction.Ignore) || h2.distance < 0.16f || h2.distance > 0.3f) return false;
            }
            return DecalKit.Add(cell, hit.point, n, w, h, R(-4f, 4f), null, 0.012f);
        }

        static GameObject Kit(Transform parent, string kit, Vector2 p, float yaw, string name)
        {
            float g = Ground(p.x, p.y);
            if (g == float.MinValue || !StreetKit.Has(kit)) return null;
            var go = StreetKit.Place(parent, kit, Vector3.zero, 0f, name, "none");
            if (go) go.transform.SetPositionAndRotation(new Vector3(p.x, g, p.y), Quaternion.Euler(0f, yaw, 0f));
            return go;
        }

        /// <summary>
        /// Dresses the given streets under parent; returns how many decals and props were laid. groundLevel is the
        /// section's street level when it stands on a pad above the terrain (null: the lowest floor under each spot).
        /// </summary>
        public static (int decals, int props) Dress(Transform parent, IEnumerable<Street> streets, int seed, string meshAsset, float? groundLevel = null)
        {
            rng = new System.Random(seed);
            baseY = groundLevel;
            floorTries = floorNoGround = floorDropped = 0; floorHeightSum = 0f; floorSamples.Clear();
            all = new List<Street>(streets);
            streets = all;
            Physics.SyncTransforms();
            int decalsBefore = DecalKit.Quads, props = 0;
            var root = BuildKit.Node(parent, "Dressing", Vector3.zero).transform;
            var leaves = DecalKit.Family("leaf_");
            var drifts = DecalKit.Family("leafdrift_");
            var mulch = DecalKit.Family("mulch_");
            var litter = DecalKit.Family("litter_");
            var papers = DecalKit.Family("paper_");
            var news = DecalKit.Family("news_");
            var mud = DecalKit.Family("mud_");
            var posters = new List<string>(DecalKit.Family("poster_")); posters.AddRange(DecalKit.Family("notice_")); posters.AddRange(DecalKit.Family("missing_"));
            var puddles = DecalKit.Family("puddle_");
            var patches = DecalKit.Family("patch_");
            var blood = DecalKit.Family("blood_pool_");
            var drag = DecalKit.Family("drag_");
            var glass = DecalKit.Family("glass_");
            string[] bags = { "BinBag", "BinBag", "BinBag", "BinBagGreen", "BinBagPink" };
            if (leaves.Count == 0) return (0, 0);
            foreach (var st in streets)
            {
                Vector2 d = st.b - st.a;
                float len = d.magnitude;
                if (len < 4f) continue;
                Vector2 dir = d / len;
                float yawAlong = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, half = st.width * 0.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 nrm = new Vector2(-dir.y, dir.x) * side;
                    float nextBags = R(4f, 14f), nextStory = R(12f, 35f), nextPoster = R(2f, 8f);
                    for (float s = 2f; s < len - 2f; s += 1f)
                    {
                        Vector2 p = st.a + dir * s;
                        // nothing in a crossing: the other street's carriageway and pavements stay as they are
                        if (InOtherStreet(p + nrm * half, st)) continue;
                        Vector2 gut = p + nrm * (half - R(0.15f, 0.45f));
                        if (C(0.45f))
                        {
                            if (drifts.Count > 0 && C(0.4f)) Floor(Pick(drifts), gut, R(0.7f, 1.2f), R(0.45f, 0.7f), yawAlong + 90f + R(-15f, 15f), 0.024f);
                            if (C(0.3f)) Floor(Pick(mulch), gut, R(0.7f, 1.3f), R(0.4f, 0.7f), yawAlong + R(-10f, 10f), 0.018f);
                            if (C(0.12f)) Floor(Pick(litter), gut, R(0.5f, 0.7f), R(0.5f, 0.7f), R(0f, 360f), 0.022f);
                            if (C(0.15f)) Floor(Pick(leaves), gut + dir * R(-0.5f, 0.5f), R(0.12f, 0.2f), R(0.12f, 0.2f), R(0f, 360f), 0.026f);
                        }
                        if ((int)s % 24 == 0 && C(0.5f)) Floor(Pick(puddles), gut - nrm * R(0.3f, 0.8f), R(1.4f, 2.6f), R(0.8f, 1.4f), yawAlong + 90f, 0.015f);
                        if ((int)s % 7 == 0 && side > 0 && C(0.2f)) Floor(Pick(patches), p + nrm * R(-half + 0.8f, half - 0.8f), R(1.2f, 2.4f), R(0.9f, 1.6f), yawAlong, 0.012f);
                        if (st.pave <= 0.5f) continue;
                        Vector2 pv = p + nrm * (half + R(0.5f, st.pave - 0.3f));
                        if (C(st.shops ? 0.45f : 0.25f))
                        {
                            float roll = (float)rng.NextDouble();
                            if (roll < 0.35f) Floor(Pick(litter), pv, R(0.45f, 0.7f), R(0.45f, 0.7f), R(0f, 360f), 0.02f);
                            else if (roll < 0.55f) Floor(Pick(papers), pv, R(0.22f, 0.34f), R(0.22f, 0.34f), R(0f, 360f), 0.022f);
                            else if (roll < 0.7f) Floor(Pick(news), pv, R(0.42f, 0.55f), R(0.55f, 0.7f), R(0f, 360f), 0.024f);
                            else if (roll < 0.85f) Floor(Pick(mud), pv, R(0.6f, 1.2f), R(0.6f, 1.2f), R(0f, 360f), 0.016f);
                            else if (st.shops) Floor(Pick(glass), pv, R(0.8f, 1.3f), R(0.8f, 1.3f), R(0f, 360f), 0.019f);
                            if (C(0.04f) && !Solid(pv, 0.3f) && Kit(root, C(0.5f) ? "LitterPile" : "LitterPile2", pv, R(0f, 360f), "LitterPile")) props++;
                        }
                        if (s >= nextPoster)
                        {
                            nextPoster = s + (st.shops ? R(4f, 8f) : R(14f, 26f));
                            string cell = Pick(posters);
                            float pw = R(0.4f, 0.55f);
                            Wall(cell, p + nrm * (half + 0.8f), nrm, R(1.35f, 1.8f), pw, pw * 1.38f);
                        }
                        if (!st.shops && s >= nextBags)
                        {
                            nextBags = s + R(10f, 20f);
                            Vector2 bp = p + nrm * (half + st.pave - 0.5f);
                            if (!Solid(bp, 0.45f))
                                for (int k = 0, n = rng.Next(2, 5); k < n; k++)
                                {
                                    var bag = Kit(root, Pick(bags), bp + new Vector2(R(-0.6f, 0.6f), R(-0.3f, 0.3f)), R(0f, 360f), "BinBag");
                                    if (bag) { props++; if (k > 1) bag.transform.position += Vector3.up * 0.22f; }
                                }
                        }
                        if (s >= nextStory)
                        {
                            nextStory = s + R(25f, 45f);
                            Vector2 q = p + nrm * (half + st.pave * 0.5f);
                            if (Solid(q, 0.5f)) continue;
                            float roll = (float)rng.NextDouble();
                            if (roll < 0.3f)
                            {
                                Floor(Pick(drag), q, 2.6f, 1.1f, Mathf.Atan2(nrm.x, nrm.y) * Mathf.Rad2Deg + R(-30f, 30f) - 90f, 0.03f);
                                Floor(Pick(blood), q - nrm * 1.1f, R(1.0f, 1.5f), R(1.0f, 1.5f), R(0f, 360f), 0.032f);
                            }
                            else if (roll < 0.5f)
                            {
                                Floor(Pick(blood), q, R(1.4f, 2.0f), R(1.0f, 1.4f), yawAlong, 0.03f);
                                if (Kit(root, "CoveredBody", q, yawAlong + R(-12f, 12f), "CoveredBody")) props++;
                                if (Kit(root, "Cone", q + dir * 1.7f, R(0f, 360f), "TrafficCone")) props++;
                            }
                            else if (roll < 0.75f)
                            {
                                for (int k = 0, n = rng.Next(1, 3); k < n; k++)
                                    if (Kit(root, C(0.7f) ? "Suitcase" : "CardboardBox", q + dir * R(-0.9f, 0.9f), yawAlong + R(-40f, 40f), "Luggage")) props++;
                                for (int k = 0; k < 3; k++) Floor(Pick(papers), q + dir * R(-2f, 2f) - nrm * R(0f, 1f), 0.28f, 0.28f, R(0f, 360f), 0.022f);
                            }
                            else
                            {
                                Floor(Pick(glass), q, R(1.0f, 1.5f), R(1.0f, 1.5f), R(0f, 360f), 0.03f);
                                if (C(0.5f) && Kit(root, "Mattress", q + dir * 1.5f, R(0f, 360f), "Mattress")) props++;
                            }
                        }
                    }
                }
            }
            int meshes = DecalKit.Flush(BuildKit.Node(root, "Decals", Vector3.zero).transform, meshAsset);
            Debug.Log($"[StreetDressing] {parent.name}: {DecalKit.Quads - decalsBefore} decals in {meshes} meshes, {props} props; " +
                      $"floor decals tried {floorTries}, no ground {floorNoGround}, dropped on uneven ground {floorDropped}" +
                      (baseY.HasValue && floorTries > floorNoGround ? $", mean height above street level {floorHeightSum / (floorTries - floorNoGround):0.00} m" : "") +
                      $", samples {string.Join(" ", floorSamples)}");
            return (DecalKit.Quads - decalsBefore, props);
        }
    }
}
