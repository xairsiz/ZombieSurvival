using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ZS.EditorTools.World;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 2 (MAP008): the set dressing of Morriston's streets at high density, telling the outbreak's
    /// story. The numbers come from the research notes (per 10 m of street, per side):
    /// - the gutter: leaves, silt and litter in a continuous line, a drain gully every 20-28 m with a puddle at half of
    ///   them; patched and cracked tarmac, oil where cars stood;
    /// - the pavement: paper, newspapers, card, cigarette ends; posters and notices on the walls (shop streets every
    ///   ~5 m, houses every ~20 m); Swansea's black, green and pink bags by the house fronts (6-12 per 100 m), not
    ///   wheelie bins; bollards at the kerb on the shopping streets;
    /// - a story every 25-40 m: a drag trail of blood to a door, a covered body with cones and tape, suitcases left
    ///   by an evacuation, a burnt patch, a smashed shop window, a cordon;
    /// - rest stretches: about one 8-12 m stretch in 50 m keeps only the gutter.
    /// Every prop stays out of the door lanes and buildings; litter and decals under 0.4 m have no collider, so the
    /// navmesh and the walking line stay as they were. The dressing has its own random stream, so nothing placed
    /// after it moves.
    /// </summary>
    public static partial class MorristonBuilder
    {
        static System.Random drng;
        static float DR(float a, float b) => a + (float)drng.NextDouble() * (b - a);
        static bool DC(float p) => drng.NextDouble() < p;
        static T DPick<T>(IList<T> l) => l[drng.Next(l.Count)];
        static readonly Dictionary<string, int> dressCount = new Dictionary<string, int>();
        static readonly HashSet<Vector2Int> treeCells = new HashSet<Vector2Int>();

        static void Count(string what, int n = 1) { dressCount.TryGetValue(what, out int c); dressCount[what] = c + n; }

        // spots already taken by the dressing (4 m cells), so a bag pile never lands on a covered body and a pole
        // never stands in a cordon (the first build had bags piled on top of a body)
        static readonly Dictionary<Vector2Int, List<(Vector2 p, float r)>> taken = new Dictionary<Vector2Int, List<(Vector2, float)>>();

        static Vector2Int Cell4(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x / 4f), Mathf.FloorToInt(p.y / 4f));

        /// <summary>True if nothing of the dressing is within r of p and no prop or wall collider is at knee to chest height there.</summary>
        static bool Clear(Vector2 p, float r)
        {
            var c = Cell4(p);
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (taken.TryGetValue(new Vector2Int(c.x + dx, c.y + dz), out var l))
                    foreach (var (q, rq) in l)
                        if ((q - p).sqrMagnitude < (r + rq) * (r + rq)) return false;
            // lamps, bins, skips and cars placed before the dressing, and walls
            return !Physics.CheckSphere(new Vector3(p.x, SurfaceY(p) + 0.75f, p.y), Mathf.Min(r, 0.4f), ~0, QueryTriggerInteraction.Ignore);
        }

        static void Take(Vector2 p, float r)
        {
            var c = Cell4(p);
            if (!taken.TryGetValue(c, out var l)) taken[c] = l = new List<(Vector2, float)>();
            l.Add((p, r));
        }

        static bool Claim(Vector2 p, float r)
        {
            if (!Clear(p, r)) return false;
            Take(p, r);
            return true;
        }

        // street-level photo spots for the review shots (Screenshots.cs photographs every "PhotoSpot_*" marker)
        static readonly Dictionary<string, (Vector3 eye, Vector3 target)> photoSpots = new Dictionary<string, (Vector3, Vector3)>();

        static void Spot(string name, Vector2 eyeXZ, Vector2 lookXZ, float lookHeight = 1.2f, float eyeHeight = 1.7f)
        {
            if (photoSpots.ContainsKey(name) || Mathf.Abs(eyeXZ.x) > Limit - 20f || Mathf.Abs(eyeXZ.y) > Limit - 20f) return;
            photoSpots[name] = (new Vector3(eyeXZ.x, SurfaceY(eyeXZ) + eyeHeight, eyeXZ.y), new Vector3(lookXZ.x, SurfaceY(lookXZ) + lookHeight, lookXZ.y));
        }

        static void SaveSpots(Transform root)
        {
            var holder = BuildKit.Node(root, "PhotoSpots", Vector3.zero).transform;
            foreach (var kv in photoSpots)
            {
                var t = new GameObject("PhotoSpot_" + kv.Key).transform;
                t.SetParent(holder, false);
                t.position = kv.Value.eye;
                t.LookAt(kv.Value.target);
            }
        }

        static float Ground(float x, float z) => SurfaceY(new Vector2(x, z));

        static GameObject Kit(Transform parent, string kit, Vector2 p, float yaw, string name = null)
        {
            if (!StreetKit.Has(kit)) return null;
            // anything solid never stands in a door lane (the first build left a wheelchair, a trolley and a concrete
            // barrier from the stories in front of three doors): the last check before every dressing prop
            var info = StreetKit.Info(kit);
            if (info != null && info.collider != "none" && info.Size.y >= 0.4f && BlocksDoor(p, Mathf.Max(info.Size.x, info.Size.z) * 0.5f)) return null;
            // nor in a carriageway (ninth playtest item 18): furniture placed from its own street's edge (a sign at a
            // junction mouth, a pole at a bend) can land on the next street's asphalt. It moves to the nearest clear
            // verge within 2.5 m, or is dropped; both are counted in the build log.
            if (info != null && info.Size.y >= 0.3f && !RoadUse(kit) && !kit.StartsWith("BinBag") && !kit.StartsWith("Litter"))
            {
                float r = Mathf.Max(0.15f, Mathf.Min(info.Size.x, info.Size.z) * 0.5f) + 0.1f;
                if (rb.OnAnyCarriageway(p, r))
                {
                    if (!OffCarriageway(ref p, r)) { Count("dropped (in a carriageway)"); return null; }
                    Count("moved off a carriageway");
                }
            }
            var go = StreetKit.Place(parent, kit, new Vector3(p.x, SurfaceY(p), p.y), yaw, name ?? kit);
            if (go) Count(kit);
            return go;
        }

        /// <summary>Kits made to stand in a road (roadworks, closures, cordons): the carriageway rule lets them be.</summary>
        static bool RoadUse(string kit)
        {
            string k = kit.ToLowerInvariant();
            return k.Contains("cone") || k.Contains("barrier") || k.Contains("heras") || k.Contains("roadclosed") || k.Contains("roadworks")
                || k.Contains("sandbag") || k.Contains("chaptereight") || k.Contains("trolley") || k.Contains("wheelchair") || k.Contains("skip") || k.Contains("barricade") || k.Contains("diversion") || k.Contains("tape");
        }

        /// <summary>
        /// Moves a solid prop of radius r standing on a carriageway to the nearest spot within 2.5 m that is clear of
        /// every carriageway, door lane and building. Ninth playtest item 18: furniture placed from its own street's
        /// edge (a sign at a junction mouth, a pole at a bend) landed on the next street's asphalt.
        /// </summary>
        static bool OffCarriageway(ref Vector2 p, float r)
        {
            if (!rb.OnAnyCarriageway(p, r)) return true;
            for (float d = 0.5f; d <= 2.5f; d += 0.5f)
                for (int k = 0; k < 12; k++)
                {
                    float a = k * Mathf.PI / 6f;
                    var q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                    if (!rb.OnAnyCarriageway(q, r) && !BlocksDoor(q, r) && !InBuilding(q, 0.2f)) { p = q; return true; }
                }
            return false;
        }

        static bool FloorDecal(string cell, Vector2 p, float w, float h, float angle, float lift = 0.02f)
        {
            var c = new Vector3(p.x, Ground(p.x, p.y), p.y);
            bool ok = DecalKit.Add(cell, c, Vector3.up, w, h, angle, Ground, lift);
            if (ok) Count("decal");
            return ok;
        }

        /// <summary>A poster or smear on the wall the ray from the pavement meets (only on buildings, never doors).</summary>
        static bool WallDecal(string cell, Vector2 from, Vector2 dir, float height, float w, float h)
        {
            var o = new Vector3(from.x, SurfaceY(from) + height, from.y);
            if (!Physics.Raycast(o, new Vector3(dir.x, 0, dir.y), out var hit, 3.2f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!ctx.buildings || !hit.collider.transform.IsChildOf(ctx.buildings) || Mathf.Abs(hit.normal.y) > 0.2f) return false;
            if (BlocksDoor(new Vector2(hit.point.x, hit.point.z), w * 0.5f)) return false;
            // the poster must have wall behind every corner, at most 10 cm behind the plane it is stuck to (the first
            // build allowed 6 cm either way and only 233 posters in the whole town passed: quoins and sills stood
            // proud of the wall; a corner over air is never allowed)
            Vector3 n = hit.normal, t = Vector3.Cross(Vector3.up, n).normalized;
            int onWall = 0;
            foreach (var (a, b) in new[] { (-0.5f, -0.5f), (0.5f, -0.5f), (0.5f, 0.5f), (-0.5f, 0.5f) })
            {
                var q = hit.point + t * a * w + Vector3.up * b * h + n * 0.2f;
                if (Physics.Raycast(q, -n, out var h2, 0.6f, ~0, QueryTriggerInteraction.Ignore) && h2.distance > 0.16f && h2.distance < 0.3f) onWall++;
            }
            if (onWall < 4) return false;
            bool ok = DecalKit.Add(cell, hit.point, n, w, h, DR(-4f, 4f), null, 0.012f);
            if (ok) Count("wall decal");
            return ok;
        }

        static void DressStreets()
        {
            drng = new System.Random(20261130);
            dressCount.Clear();
            treeCells.Clear();
            photoSpots.Clear();
            taken.Clear();
            Physics.SyncTransforms();
            // the props placed before the dressing take their spots first: the old bag heaps have no collider, so the
            // sphere check never saw them and build 6 piled new bags on old ones and dropped a heap on a covered body
            if (ctx.props)
                foreach (Transform section in ctx.props)
                {
                    if (section.name == "Dressing") continue;
                    float r = section.name.Contains("Cars") ? 2.4f : 0.9f;
                    foreach (Transform t in section)
                    {
                        float rt = t.name.Contains("Skip") ? 2.0f : r;
                        Take(new Vector2(t.position.x, t.position.z), rt);
                        // set pieces are groups: their parts stand metres from the group's origin
                        foreach (Transform c in t)
                            if ((c.position - t.position).sqrMagnitude > 1.5f * 1.5f) Take(new Vector2(c.position.x, c.position.z), 0.9f);
                    }
                }
            if (ctx.vegetation)
                foreach (Transform t in ctx.vegetation)
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        treeCells.Add(new Vector2Int(Mathf.FloorToInt(t.position.x / 6f) + dx, Mathf.FloorToInt(t.position.z / 6f) + dz));
            var root = BuildKit.Node(ctx.props, "Dressing", Vector3.zero).transform;
            var kitRoot = BuildKit.Node(root, "Props", Vector3.zero).transform;
            var carsRoot = PL.ContainsKey("carWreck") ? BuildKit.Node(root, "ParkedCars", Vector3.zero).transform : null;
            var leaves = DecalKit.Family("leaf_");
            var leafDrifts = DecalKit.Family("leafdrift_");
            var papers = DecalKit.Family("paper_").Concat(DecalKit.Family("card_")).ToList();
            var news = DecalKit.Family("news_");
            var posters = DecalKit.Family("poster_").Concat(DecalKit.Family("notice_")).Concat(DecalKit.Family("missing_")).ToList();
            var signs = DecalKit.Family("sign_");
            var litter = DecalKit.Family("litter_");
            var glass = DecalKit.Family("glass_");
            var mulch = DecalKit.Family("mulch_");
            var mud = DecalKit.Family("mud_");
            var patches = DecalKit.Family("patch_");
            var cracks = DecalKit.Family("crack_");
            var puddles = DecalKit.Family("puddle_");
            var oil = DecalKit.Family("oil_");
            if (leaves.Count == 0) { Debug.LogError("[Morriston] dressing atlas missing: no street decals"); return; }

            int roadIndex = 0;
            foreach (var r in rb.roads)
            {
                if (!r.drivable || r.kind == "service") continue;
                roadIndex++;
                bool shopStreet = r.name == "Woodfield Street" || r.name == "Sway Road" || r.name == "Clase Road";
                float half = r.width * 0.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float total = 0f, nextGully = DR(4f, 20f), nextStory = DR(10f, 30f), nextBags = DR(3f, 12f), nextPoster = DR(2f, 8f);
                    float restUntil = -1f, nextRest = DR(20f, 45f);
                    float nextRow = DR(10f, 50f), nextCar = 0f, nextBench = DR(20f, 60f);
                    int rowLeft = 0;
                    for (int i = 1; i < r.pts.Count; i++)
                    {
                        Vector2 a = r.pts[i - 1], b = r.pts[i];
                        float len = Vector2.Distance(a, b);
                        if (len < 0.01f) continue;
                        Vector2 dir = (b - a) / len, nrm = new Vector2(-dir.y, dir.x) * side;
                        float yawAlong = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                        for (float s = 0f; s < len; s += 1f)
                        {
                            total += 1f;
                            Vector2 p = a + dir * s;
                            if (Mathf.Abs(p.x) > Limit - 4f || Mathf.Abs(p.y) > Limit - 4f) continue;
                            bool junction = NearJunction(p, r, 4f);
                            if (total >= nextRest) { restUntil = total + DR(8f, 12f); nextRest = total + DR(38f, 55f); }
                            bool rest = total < restUntil;
                            bool trees = treeCells.Contains(new Vector2Int(Mathf.FloorToInt(p.x / 6f), Mathf.FloorToInt(p.y / 6f)));

                            // ---- the gutter: leaves, silt, a bit of rubbish, always (even in rest stretches)
                            Vector2 gut = p + nrm * (half - DR(0.15f, 0.45f));
                            if (!junction && DC(trees ? 0.9f : 0.45f))
                            {
                                // drifts of leaves and silt along the kerb: clusters of 8-14 leaves a metre long (a
                                // single 15 cm leaf disappeared at 1080p in the first build's shots)
                                if (DC(0.35f)) FloorDecal(DPick(mulch), gut + nrm * 0.1f, DR(0.7f, 1.4f), DR(0.4f, 0.7f), yawAlong + DR(-10f, 10f), 0.018f);
                                if (leafDrifts.Count > 0 && DC(trees ? 0.85f : 0.4f))
                                    FloorDecal(DPick(leafDrifts), gut + nrm * DR(-0.05f, 0.1f), DR(0.7f, 1.2f), DR(0.45f, 0.7f), yawAlong + 90f + DR(-15f, 15f), 0.024f);
                                int nLeaves = trees ? drng.Next(1, 4) : drng.Next(0, 2);
                                for (int k = 0; k < nLeaves; k++)
                                    FloorDecal(DPick(leaves), gut + dir * DR(-0.5f, 0.5f) + nrm * DR(-0.2f, 0.25f), DR(0.12f, 0.22f), DR(0.12f, 0.22f), DR(0f, 360f), 0.026f + 0.002f * k);
                                if (DC(0.12f)) FloorDecal(DPick(litter), gut, DR(0.5f, 0.7f), DR(0.5f, 0.7f), DR(0f, 360f), 0.022f);
                                if (DC(0.05f)) FloorDecal(DPick(papers), gut, DR(0.22f, 0.32f), DR(0.22f, 0.32f), DR(0f, 360f), 0.028f);
                                if (DC(0.035f)) Kit(kitRoot, DC(0.5f) ? "LitterPile" : "LitterPile2", gut + nrm * 0.1f, yawAlong + 90f + DR(-20f, 20f), "LitterPile");
                            }
                            // ---- drains: a gully at the kerb every 20-28 m, half of them with a puddle round them
                            if (total >= nextGully && !junction)
                            {
                                nextGully = total + DR(20f, 28f);
                                Vector2 gp = p + nrm * (half - 0.24f);
                                if (P.ContainsKey("Gully") && P["Gully"])
                                {
                                    PlaceAt(P["Gully"], kitRoot, gp, yawAlong + 90f, -0.012f);
                                    Count("gully");
                                    Spot("S11_gully_and_gutter", gp - dir * 2.4f - nrm * 1.0f, gp, 0f, 1.6f);
                                }
                                if (DC(0.5f)) FloorDecal(DPick(puddles), gp - nrm * DR(0.4f, 0.8f), DR(1.4f, 2.8f), DR(0.8f, 1.5f), yawAlong + 90f + DR(-15f, 15f), 0.015f);
                            }
                            // ---- the carriageway: patches, cracks and oil
                            if ((int)total % 6 == 0 && side > 0)
                            {
                                Vector2 rp = r.pts[i - 1] + dir * s + new Vector2(-dir.y, dir.x) * DR(-half + 0.8f, half - 0.8f);
                                if (DC(0.22f)) FloorDecal(DPick(patches), rp, DR(1.2f, 2.6f), DR(0.9f, 1.8f), yawAlong + DR(-4f, 4f), 0.012f);
                                else if (DC(0.16f)) FloorDecal(DPick(cracks), rp, DR(1.4f, 2.8f), DR(1.4f, 2.8f), DR(0f, 360f), 0.014f);
                            }
                            if ((int)total % 9 == 0 && DC(0.12f))
                                FloorDecal(DPick(oil), p + nrm * (half - 1.1f), DR(0.8f, 1.5f), DR(0.8f, 1.5f), DR(0f, 360f), 0.013f);
                            if (rest || junction) continue;
                            if (total > 40f && side > 0 && !NearJunction(p, r, 25f))
                                Spot(shopStreet ? "S01_high_street" : r.major ? "S03_main_road" : "S02_terraced_street",
                                     p + nrm * (half + 1.3f), p + nrm * (half + 0.9f) + dir * 25f);

                            // ---- the pavement: paper, newspapers, card, cigarette ends, glass outside shops
                            Vector2 pv = p + nrm * (half + DR(0.6f, 2.4f));
                            // (build 6's shop pavements still read bare at eye height: 0.55 -> 0.75 a metre, piles 6 -> 9%)
                            if (!InBuilding(pv, 0.05f) && DC(shopStreet ? 0.75f : 0.28f))
                            {
                                float roll = (float)drng.NextDouble();
                                if (roll < 0.3f) FloorDecal(DPick(litter), pv, DR(0.45f, 0.7f), DR(0.45f, 0.7f), DR(0f, 360f), 0.02f);
                                else if (roll < 0.5f) FloorDecal(DPick(papers), pv, DR(0.22f, 0.34f), DR(0.22f, 0.34f), DR(0f, 360f), 0.022f);
                                else if (roll < 0.62f) FloorDecal(DPick(news), pv, DR(0.42f, 0.55f), DR(0.55f, 0.7f), DR(0f, 360f), 0.024f);
                                else if (roll < 0.8f) FloorDecal(DPick(leaves), pv, DR(0.12f, 0.2f), DR(0.12f, 0.2f), DR(0f, 360f), 0.02f);
                                else if (roll < 0.9f) FloorDecal(DPick(mud), pv, DR(0.6f, 1.2f), DR(0.6f, 1.2f), DR(0f, 360f), 0.016f);
                                else if (shopStreet) FloorDecal(DPick(glass), pv, DR(0.8f, 1.4f), DR(0.8f, 1.4f), DR(0f, 360f), 0.019f);
                                if (DC(shopStreet ? 0.09f : 0.025f) && Claim(pv, 0.5f)) Kit(kitRoot, DC(0.5f) ? "LitterPile" : "LitterPile2", pv, DR(0f, 360f), "LitterPile");
                            }
                            // ---- pavement grime: faint dirt and old stains a metre or two across, so the flags never
                            // read as clean tiles at eye height (build 6's pavements were bare between the bits of litter)
                            if (DC(0.14f))
                            {
                                Vector2 gp = p + nrm * (half + DR(0.5f, 2.6f));
                                if (!InBuilding(gp, 0.05f)) FloorDecal(DC(0.75f) ? DPick(mud) : DPick(oil), gp, DR(0.9f, 1.9f), DR(0.7f, 1.5f), DR(0f, 360f), 0.014f);
                            }
                            // ---- parked cars in rows of 2-4 along the terrace kerbs (WLD2: Swansea's terraces are lined
                            // with cars; the town's own were one every ~35 m, scattered): static write-offs, a fifth
                            // abandoned askew, one in ten burnt; never at a junction or across a doorstep
                            // (only where a parked car still leaves a 3.2 m lane: carriageways of 5 m and more)
                            if (!shopStreet && !r.major && carsRoot && r.width >= 5f)
                            {
                                if (rowLeft == 0 && total >= nextRow) { nextRow = total + DR(50f, 90f); rowLeft = DC(0.55f) ? drng.Next(2, 5) : 0; nextCar = total; }
                                if (rowLeft > 0 && total >= nextCar)
                                {
                                    nextCar = total + DR(5.6f, 6.6f);
                                    rowLeft--;
                                    Vector2 cp = p + nrm * (half - 1.15f);
                                    if (NearJunction(p, r, 10f) || InBuilding(cp, 1.0f) || !ParkCar(carsRoot, cp, dir, yawAlong)) rowLeft = 0;   // a gap ends the row
                                }
                            }
                            // ---- posters and notices on the walls
                            if (total >= nextPoster)
                            {
                                nextPoster = total + (shopStreet ? DR(4f, 7f) : DR(14f, 26f));
                                var cells = DC(0.15f) ? signs : posters;
                                string cell = DPick(cells);
                                float pw = cell.StartsWith("sign") ? DR(0.45f, 0.6f) : DR(0.4f, 0.55f);
                                float ph = pw * (cell.StartsWith("sign") ? 0.85f : 1.38f), py = DR(1.35f, 1.8f);
                                // a few tries along the wall: between the windows and doors there is usually room
                                foreach (float slide in new[] { 0f, 1.3f, -1.3f, 2.4f })
                                    if (WallDecal(cell, p + nrm * (half + 1.0f) + dir * slide, nrm, py, pw, ph)) break;
                            }
                            // ---- rubbish bags out by the house fronts (Swansea's black, green and pink sacks)
                            if (!shopStreet && total >= nextBags)
                            {
                                nextBags = total + DR(16f, 30f);   // (build 10's audit: 19 bags a 100 m of terrace against WLD2's 6-12)
                                Vector2 bp = p + nrm * (half + DR(1.9f, 2.4f));
                                if (!BlocksDoor(bp, 0.6f) && !InBuilding(bp, 0.15f) && Claim(bp, 0.9f)) BagPile(kitRoot, bp, yawAlong, drng.Next(2, 5));
                            }
                            // ---- benches on the shopping streets, facing the road (WLD2: 1-2 a 100 m; build 10 had none)
                            if (shopStreet && total >= nextBench)
                            {
                                Vector2 bq = p + nrm * (half + 1.3f);
                                if (!BlocksDoor(bq, 1.0f) && !InBuilding(bq, 0.5f) && !NearJunction(p, r, 8f) && Claim(bq, 1.2f))
                                {
                                    Kit(kitRoot, "BenchUK", bq, Mathf.Atan2(-nrm.x, -nrm.y) * Mathf.Rad2Deg, "Bench");
                                    nextBench = total + DR(70f, 110f);
                                }
                            }
                            // ---- bollards along the kerb of the shopping streets (every 3 m near junctions: build 10's
                            // audit had 11.7 a 100 m against WLD2's 4-8)
                            if (shopStreet && (int)total % 3 == 0 && NearJunction(p, r, 14f))
                            {
                                Vector2 bp = p + nrm * (half + 0.5f);
                                string kit = r.name == "Woodfield Street" ? "BollardCannon" : "BollardSteel";
                                if (!BlocksDoor(bp, 0.15f) && !InBuilding(bp, 0.2f) && P.ContainsKey(kit) && P[kit]) { PlaceAt(P[kit], kitRoot, bp, DR(0f, 360f)); Count(kit); }
                            }
                            // ---- a story every 25-40 m
                            if (total >= nextStory)
                            {
                                nextStory = total + DR(25f, 40f);
                                Story(kitRoot, r, p, dir, nrm, half, shopStreet, yawAlong);
                            }
                        }
                    }
                }
            }
            StreetFurniture(kitRoot);
            SaveSpots(root);
            int meshes = DecalKit.Flush(BuildKit.Node(root, "Decals", Vector3.zero).transform, PrefabBaker.GenDir + "/Meshes/Dressing/StreetDecals.asset");
            Debug.Log($"[Morriston] street dressing: {DecalKit.Quads} decals in {meshes} meshes ({DecalKit.Dropped} dropped on uneven ground), " +
                      string.Join(", ", dressCount.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")) + $"; kit props placed {StreetKit.Placed}, missing {StreetKit.Missing}");
            DensityAudit();
        }

        /// <summary>
        /// WLD2's density audit: the furniture the research gives numbers for, counted per 100 m of street for each
        /// street type (each piece goes to the nearest street within 12 m). Logged with the build.
        /// </summary>
        static void DensityAudit()
        {
            string Type(RoadBuilder.Road r) =>
                r.name == "Woodfield Street" || r.name == "Sway Road" || r.name == "Clase Road" ? "high street" : r.major ? "main road" : "terrace";
            var roads = rb.roads.Where(r => r.drivable && r.kind != "service").ToList();
            var metres = new Dictionary<string, float>();
            foreach (var r in roads)
                for (int i = 1; i < r.pts.Count; i++)
                {
                    Vector2 m = (r.pts[i - 1] + r.pts[i]) * 0.5f;
                    if (Mathf.Abs(m.x) > Limit || Mathf.Abs(m.y) > Limit) continue;
                    string ty = Type(r);
                    metres.TryGetValue(ty, out float v);
                    metres[ty] = v + Vector2.Distance(r.pts[i - 1], r.pts[i]);
                }
            string[] kinds = { "BinBag", "FoodCaddy", "CabinetGreen", "CabinetGrey", "TelegraphPole", "StreetLamp", "WheelieBin", "Bollard", "Bench", "LitterBin", "PostBox", "BusStop" };
            string KindOf(Transform t) { foreach (var k in kinds) if (t.name.StartsWith(k)) return k; return null; }
            var counts = new Dictionary<(string type, string kind), int>();
            foreach (var t in ctx.props.GetComponentsInChildren<Transform>(true))
            {
                string kind = KindOf(t);
                if (kind == null) continue;
                bool inner = false;   // count instance roots only, not their models and detail levels
                for (Transform up = t.parent; up && up != ctx.props && !inner; up = up.parent) inner = KindOf(up) != null;
                if (inner) continue;
                Vector2 p = new Vector2(t.position.x, t.position.z);
                float best = 12f; RoadBuilder.Road near = null;
                foreach (var r in roads)
                    for (int i = 0; i < r.pts.Count - 1; i++)
                    {
                        if ((r.pts[i] - p).sqrMagnitude > 3600f) continue;
                        float d = OsmData.SegDist(p, r.pts[i], r.pts[i + 1], out _) - r.width * 0.5f;
                        if (d < best) { best = d; near = r; }
                    }
                if (near == null) continue;
                var key = (Type(near), kind);
                counts.TryGetValue(key, out int c);
                counts[key] = c + 1;
            }
            foreach (var kv in metres.OrderBy(k => k.Key))
            {
                float per = 100f / Mathf.Max(1f, kv.Value);
                Debug.Log($"[Morriston] density per 100 m of street (WLD2), {kv.Key}, {kv.Value / 1000f:0.0} km: " +
                          string.Join(", ", kinds.Select(k => { counts.TryGetValue((kv.Key, k), out int n); return $"{k} {n * per:0.0}"; })));
            }
        }

        static readonly string[] BagKits = { "BinBag", "BinBag", "BinBag", "BinBagGreen", "BinBagGreen", "BinBagPink" };

        /// <summary>
        /// One parked write-off at the kerb (cp is the car's centre in the carriageway): straight, or askew as if
        /// abandoned, or burnt out. False when the spot is taken or the car would stand over a doorstep.
        /// </summary>
        static bool ParkCar(Transform parent, Vector2 cp, Vector2 along, float yawAlong)
        {
            float roll = (float)drng.NextDouble();
            bool burnt = roll < 0.1f && PL.ContainsKey("burnt"), askew = !burnt && roll < 0.3f;
            // the spot just outside every front door stays clear (the doors test looks 1.2 m out from the door): in
            // the car's own frame, no doorstep within its half length and half width plus a margin
            Vector2 across = new Vector2(-along.y, along.x);
            float reachAcross = askew ? 1.9f : 1.3f;
            foreach (var (a, b) in doorways)
            {
                Vector2 d = a + (b - a).normalized * 1.5f - cp;
                if (Mathf.Abs(Vector2.Dot(d, along)) < 2.7f && Mathf.Abs(Vector2.Dot(d, across)) < reachAcross) return false;
            }
            if (!Claim(cp, 2.4f)) return false;
            float yaw = yawAlong + (DC(0.5f) ? 0f : 180f) + (askew ? DR(12f, 28f) * (DC(0.5f) ? 1f : -1f) : DR(-3f, 3f));
            PlaceVehicle(burnt ? Pick2("burnt") : Pick2("carWreck"), parent, cp, yaw);
            Count(burnt ? "parked car, burnt" : askew ? "parked car, askew" : "parked car");
            return true;
        }

        static void BagPile(Transform parent, Vector2 p, float yaw, int n)
        {
            var laid = new List<Vector3>();
            for (int k = 0; k < n; k++)
            {
                var q = p + new Vector2(DR(-0.6f, 0.6f), DR(-0.35f, 0.35f));
                var bag = Kit(parent, DPick(BagKits), q, DR(0f, 360f), "BinBag");
                if (!bag) continue;
                // one thrown on top: onto a bag already in the pile, resting in its top (it was lifted 0.25 m
                // wherever it fell, and 272 bags floated beside the pile: map audit, ninth playtest item 13)
                if (k > 1 && DC(0.5f) && laid.Count > 0)
                {
                    var under = laid[k % laid.Count];
                    var off = (new Vector3(q.x, 0f, q.y) - new Vector3(p.x, 0f, p.y)) * 0.2f;
                    bag.transform.position = new Vector3(under.x + off.x, under.y + 0.34f, under.z + off.z);
                }
                else laid.Add(bag.transform.position);
            }
            // Swansea's kerbside food caddy beside half the piles (WLD2: 1-3 per 100 m; build 6 placed none)
            if (DC(0.5f)) Kit(parent, "FoodCaddy", p + new Vector2(DR(0.8f, 1.1f) * (DC(0.5f) ? 1f : -1f), DR(-0.2f, 0.2f)), DR(0f, 360f), "FoodCaddy");
            // a split bag: its rubbish spread round it
            if (DC(0.35f)) for (int k = 0; k < 3; k++) FloorDecal(DPick(DecalKit.Family("litter_")), p + new Vector2(DR(-1f, 1f), DR(-1f, 1f)), DR(0.5f, 0.8f), DR(0.5f, 0.8f), DR(0f, 360f), 0.021f);
            Count("bag pile");
            Spot("S12_bags", p + new Vector2(2.6f, 1.2f), p, 0.3f);
        }

        /// <summary>One environmental story beside the street, chosen at random, kept out of doors and buildings.</summary>
        static void Story(Transform parent, RoadBuilder.Road r, Vector2 p, Vector2 dir, Vector2 nrm, float half, bool shopStreet, float yawAlong)
        {
            Vector2 pv = p + nrm * (half + 1.4f);
            if (InBuilding(pv, 0.6f) || !Claim(pv, 2.4f)) return;
            // a review photo of the first story of each kind: standing on the pavement 3.5 m away, looking at it
            void Photo(string name) => Spot(name, pv - dir * 3.6f - nrm * 0.8f, pv, 0.3f);
            float roll = (float)drng.NextDouble();
            var blood = DecalKit.Family("blood_pool_");
            var drag = DecalKit.Family("drag_");
            var splat = DecalKit.Family("splatter_");
            // the mix: more of the quiet stories (luggage, cordons, roadworks) than blood, so the blood still means
            // something when you find it
            if (roll < 0.15f)
            {
                // a drag trail across the pavement toward the houses, a pool where it began
                float ang = Mathf.Atan2(nrm.x, nrm.y) * Mathf.Rad2Deg + DR(-35f, 35f);
                Vector2 start = p + nrm * (half + 0.4f);
                FloorDecal(DPick(drag), start + nrm * 1.2f, 2.6f, 1.1f, ang - 90f, 0.03f);
                FloorDecal(DPick(blood), start, DR(1.0f, 1.6f), DR(1.0f, 1.6f), DR(0f, 360f), 0.032f);
                if (DC(0.5f)) WallDecal(DPick(DecalKit.Family("smear_")), p + nrm * (half + 1.6f), nrm, DR(0.8f, 1.3f), 0.6f, 0.75f);
                Count("story: drag trail");
                Photo("S21_story_drag_trail");
            }
            else if (roll < 0.3f)
            {
                // a body under a sheet, a pool of blood, and the cones of whoever covered it
                if (BlocksDoor(pv, 1.1f)) return;
                FloorDecal(DPick(blood), pv, DR(1.4f, 2.0f), DR(1.0f, 1.4f), yawAlong, 0.03f);
                Kit(parent, "CoveredBody", pv, yawAlong + DR(-12f, 12f) + (DC(0.5f) ? 180f : 0f), "CoveredBody");
                var c1 = Kit(parent, "Cone", pv + dir * 1.6f, DR(0f, 360f), "TrafficCone");
                var c2 = Kit(parent, "Cone", pv - dir * 1.7f, DR(0f, 360f), "TrafficCone");
                if (c1 && c2 && DC(0.6f)) { DecalKit.Tape(parent, c1.transform.position + Vector3.up * 0.66f, c2.transform.position + Vector3.up * 0.66f); Count("tape"); }
                Count("story: covered body");
                Photo("S22_story_covered_body");
            }
            else if (roll < 0.5f)
            {
                // left in a hurry: suitcases and boxes against a house front, papers scattered
                Vector2 q = p + nrm * (half + 2.1f);
                if (BlocksDoor(q, 0.8f) || InBuilding(q, 0.05f)) return;
                int n = drng.Next(1, 4);
                for (int k = 0; k < n; k++) Kit(parent, DC(0.7f) ? "Suitcase" : "CardboardBox", q + dir * DR(-0.9f, 0.9f), yawAlong + DR(-40f, 40f));
                if (DC(0.15f)) Kit(parent, "Wheelchair", q + dir * 1.6f - nrm * 0.4f, yawAlong + DR(-60f, 60f));
                else if (DC(0.2f)) Kit(parent, "Trolley", q - dir * 1.7f - nrm * 0.5f, yawAlong + DR(-70f, 70f));   // loaded up and abandoned
                for (int k = 0; k < 3; k++) FloorDecal(DPick(DecalKit.Family("paper_")), q - nrm * DR(0.3f, 1.5f) + dir * DR(-2f, 2f), 0.28f, 0.28f, DR(0f, 360f), 0.022f);
                Count("story: evacuation");
                Photo("S23_story_evacuation");
            }
            else if (roll < 0.65f)
            {
                // a cordon along the kerb that didn't hold: cones in a row, tape between them, some knocked over
                int n = drng.Next(3, 6);
                GameObject prev = null;
                for (int k = 0; k < n; k++)
                {
                    Vector2 q = p + nrm * (half + 0.45f) + dir * (k * 1.6f);
                    if (BlocksDoor(q, 0.2f)) { prev = null; continue; }
                    var cone = Kit(parent, "Cone", q, DR(0f, 360f), "TrafficCone");
                    if (!cone) continue;
                    if (DC(0.25f)) { cone.transform.rotation *= Quaternion.Euler(90f, 0f, 0f); cone.transform.position += Vector3.up * 0.14f; prev = null; continue; }
                    if (prev && DC(0.8f)) { DecalKit.Tape(parent, prev.transform.position + Vector3.up * 0.66f, cone.transform.position + Vector3.up * 0.66f); Count("tape"); }
                    prev = cone;
                }
                Count("story: cordon");
                Photo("S24_story_cordon");
            }
            else if (roll < 0.76f)
            {
                // something burnt here: a scorch mark, glass, rubble
                FloorDecal(DPick(DecalKit.Family("scorch_")), pv, DR(1.8f, 3.0f), DR(1.8f, 3.0f), DR(0f, 360f), 0.028f);
                FloorDecal(DPick(DecalKit.Family("glass_")), pv + dir * DR(-1f, 1f), 1.2f, 1.2f, DR(0f, 360f), 0.031f);
                if (!BlocksDoor(pv, 1.0f) && PL.ContainsKey("rubble") && DC(0.6f)) PlaceAt(Pick2("rubble"), parent, pv + dir * 1.2f, DR(0f, 360f));
                Count("story: burnt");
                Photo("S25_story_burnt");
            }
            else if (roll < 0.86f || shopStreet)
            {
                // a smashed window: glass on the pavement under it, blood on the frame
                FloorDecal(DPick(DecalKit.Family("glass_")), p + nrm * (half + 2.2f), DR(1.0f, 1.6f), DR(1.0f, 1.6f), DR(0f, 360f), 0.03f);
                FloorDecal(DPick(DecalKit.Family("glass_")), p + nrm * (half + 1.6f) + dir * 0.7f, DR(0.8f, 1.2f), DR(0.8f, 1.2f), DR(0f, 360f), 0.031f);
                if (DC(0.6f)) WallDecal(DPick(splat), p + nrm * (half + 1.6f), nrm, DR(0.9f, 1.4f), 0.8f, 0.8f);
                Count("story: smashed window");
                Photo("S26_story_smashed_window");
            }
            else if (DC(0.5f))
            {
                // roadworks nobody came back to: pedestrian barriers round an open patch, a closed-road board
                Vector2 q = p + nrm * (half + 1.3f);
                if (BlocksDoor(q, 1.6f) || InBuilding(q, 0.3f)) return;
                FloorDecal(DPick(DecalKit.Family("patch_")), q, 2.2f, 1.2f, yawAlong, 0.02f);
                Kit(parent, "ChapterEight", q - nrm * 0.65f, yawAlong + 90f);
                Kit(parent, "ChapterEight", q + dir * 1.15f, yawAlong + DR(-5f, 5f));
                Kit(parent, "ChapterEight", q - dir * 1.15f, yawAlong + DR(-5f, 5f));
                Kit(parent, "RoadClosedBoard", q - nrm * 1.2f + dir * 2.0f, Mathf.Atan2(-nrm.x, -nrm.y) * Mathf.Rad2Deg);
                Count("story: roadworks");
                Photo("S27_story_roadworks");
            }
            else
            {
                // a pile of pallets and a barrier: someone started a barricade and gave up
                Vector2 q = p + nrm * (half + 1.8f);
                if (BlocksDoor(q, 1.2f) || InBuilding(q, 0.4f)) return;
                int n = drng.Next(2, 5);
                for (int k = 0; k < n; k++)
                {
                    var pal = Kit(parent, "Pallet", q, yawAlong + DR(-8f, 8f), "Pallet");
                    if (pal) pal.transform.position += Vector3.up * 0.145f * k;
                }
                Kit(parent, "ConcreteBarrier", q + dir * 2.0f, yawAlong + DR(-10f, 10f));
                Count("story: abandoned barricade");
                Photo("S28_story_barricade");
            }
        }

        static GameObject Pick2(string list) => PL[list][drng.Next(PL[list].Count)];

        /// <summary>
        /// The fixed furniture of a UK street (research W6/WLD2): telegraph poles with drop wires to the houses,
        /// green telecom cabinets, give-way and speed signs and street-name plates at the junction mouths, traffic
        /// signals where two main roads meet, a bus shelter every ~300 m and a pillar box every ~450 m on the main
        /// roads, scaffolding on the odd house, commercial bins in the back lanes.
        /// </summary>
        static void StreetFurniture(Transform parent)
        {
            string[] plates = { "StreetHigh", "StreetChapel", "StreetPark" };
            float busRun = 120f, postRun = 200f;
            foreach (var r in rb.roads)
            {
                if (r.pts.Count < 3) continue;
                float half = r.width * 0.5f;
                bool shopStreet = r.name == "Woodfield Street" || r.name == "Sway Road" || r.name == "Clase Road";
                if (r.kind == "service")
                {
                    // back lanes: four-wheel bins and the odd bag pile behind the shops and houses
                    float acc = 0f;
                    for (int i = 1; i < r.pts.Count; i++)
                    {
                        acc += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                        if (acc < 22f) continue;
                        acc = 0f;
                        Vector2 dir = (r.pts[i] - r.pts[i - 1]).normalized, nrm = new Vector2(-dir.y, dir.x) * (DC(0.5f) ? 1 : -1);
                        Vector2 q = r.pts[i] + nrm * (half + 0.9f);
                        if (InBuilding(q, 0.7f) || BlocksDoor(q, 0.8f) || !DC(0.55f)) continue;
                        if (!Claim(q, 1.0f)) continue;
                        float roll = (float)drng.NextDouble();
                        if (roll < 0.45f) Kit(parent, "EuroBin", q, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + DR(-10f, 10f));
                        else if (roll < 0.55f) Kit(parent, "Mattress", q, DR(0f, 360f));   // fly-tipping
                        else BagPile(parent, q, 0f, drng.Next(2, 4));
                    }
                    continue;
                }
                if (!r.drivable) continue;
                float total = 0f, nextPole = DR(8f, 30f), nextCab = DR(20f, 60f), nextScaffold = DR(30f, 90f);
                for (int i = 1; i < r.pts.Count; i++)
                {
                    Vector2 a = r.pts[i - 1], b = r.pts[i];
                    float seg = Vector2.Distance(a, b);
                    total += seg;
                    if (seg < 0.01f) continue;
                    Vector2 dir = (b - a) / seg, nrmL = new Vector2(-dir.y, dir.x);
                    float yawAlong = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    if (Mathf.Abs(b.x) > Limit - 6f || Mathf.Abs(b.y) > Limit - 6f) continue;
                    // ---- telegraph poles with drop wires to the houses either side (terraced streets)
                    if (!r.major && !shopStreet && total >= nextPole)
                    {
                        nextPole = total + DR(34f, 46f);
                        int side = DC(0.5f) ? 1 : -1;
                        Vector2 q = b + nrmL * side * (half + 0.45f);
                        if (!BlocksDoor(q, 0.25f) && !InBuilding(q, 0.3f) && !NearJunction(q, r, 5f) && Claim(q, 0.6f))
                        {
                            var pole = Kit(parent, "TelegraphPole", q, DR(0f, 360f));
                            if (pole)
                            {
                                Vector3 top = pole.transform.position + Vector3.up * 8.62f;
                                int wires = 0;
                                foreach (var h in houses)
                                {
                                    if (wires >= 6) break;
                                    if ((h.front - q).sqrMagnitude > 20f * 20f || (h.front - q).sqrMagnitude < 3f * 3f) continue;
                                    // the wire meets the front wall at bedroom-window height
                                    Vector3 wall = new Vector3(h.front.x, SurfaceY(h.front) + 5.1f, h.front.y);
                                    DecalKit.Wire(top + (wall - top).normalized * 0.18f, wall, Vector3.Distance(top, wall) * 0.025f);
                                    wires++;
                                }
                                Count("drop wire", wires);
                                if (wires >= 3) Spot("S13_pole_and_wires", q - dir * 14f - nrmL * side * 0.4f, q + dir * 4f, 6.5f);
                            }
                        }
                    }
                    // ---- green telecom cabinets at the back of the pavement
                    if (!r.major && total >= nextCab)
                    {
                        // (build 10's audit: 0.3 a 100 m against WLD2's 1-2; on a terrace nearly every kerb spot is in a
                        // door lane, so the cabinet slides along the kerb to the gap between two front doors)
                        nextCab = total + DR(45f, 70f);
                        int side = DC(0.5f) ? 1 : -1;
                        string cab = DC(0.75f) ? "CabinetGreen" : "CabinetGrey";
                        foreach (float slide in new[] { 0f, 1.2f, -1.2f, 2.4f, -2.4f, 3.6f, -3.6f })
                        {
                            Vector2 q = b + nrmL * side * (half + 0.6f) + dir * slide;
                            if (BlocksDoor(q, 0.5f) || InBuilding(q, 0.4f) || NearJunction(q, r, 6f) || !Claim(q, 0.8f)) continue;
                            Kit(parent, cab, q, Mathf.Atan2(-nrmL.x * side, -nrmL.y * side) * Mathf.Rad2Deg);
                            break;
                        }
                    }
                    // ---- scaffolding up the odd house front
                    if (!r.major && !shopStreet && total >= nextScaffold)
                    {
                        nextScaffold = total + DR(120f, 260f);
                        int side = DC(0.5f) ? 1 : -1;
                        Vector2 q = b + nrmL * side * (half + 2.15f);
                        if (!BlocksDoor(q, 1.4f) && !InBuilding(q, 0.05f) && Claim(q, 1.5f))
                        {
                            Kit(parent, "ScaffoldBay", q, yawAlong + 90f);
                            Count("scaffold");
                            Spot("S16_scaffold", q + dir * 6f - nrmL * side * 1.4f, q, 2.2f);
                        }
                    }
                    // ---- main roads: a bus shelter now and then, pillar boxes further apart
                    if (r.major || shopStreet)
                    {
                        busRun -= seg; postRun -= seg;
                        if (busRun <= 0f && r.major)
                        {
                            int side = DC(0.5f) ? 1 : -1;
                            Vector2 q = b + nrmL * side * (half + 1.0f);
                            if (!BlocksDoor(q, 1.9f) && !InBuilding(q, 0.8f) && !NearJunction(q, r, 10f) && P.ContainsKey("BusStop") && P["BusStop"] && Claim(q, 2.2f))
                            {
                                PlaceAt(P["BusStop"], parent, q, Mathf.Atan2(-nrmL.x * side, -nrmL.y * side) * Mathf.Rad2Deg);
                                busRun = DR(260f, 340f);
                                Count("bus shelter");
                                Spot("S14_bus_shelter", q + dir * 6f + nrmL * side * 0.9f, q, 1.3f);
                            }
                        }
                        if (postRun <= 0f)
                        {
                            int side = DC(0.5f) ? 1 : -1;
                            Vector2 q = b + nrmL * side * (half + 1.5f);
                            if (!BlocksDoor(q, 0.4f) && !InBuilding(q, 0.5f) && P.ContainsKey("PostBox") && P["PostBox"] && Claim(q, 0.6f))
                            {
                                PlaceAt(P["PostBox"], parent, q, Mathf.Atan2(-nrmL.x * side, -nrmL.y * side) * Mathf.Rad2Deg);
                                postRun = DR(400f, 600f);
                                Count("pillar box");
                                Spot("S15_pillar_box", q + dir * 2.4f - nrmL * side * 0.5f, q, 0.9f);
                            }
                        }
                    }
                }
                // ---- the ends of the street: give-way or signals at the mouth, a name plate on the corner
                for (int end = 0; end < 2; end++)
                {
                    int i0 = end == 0 ? 0 : r.pts.Count - 1, i1 = end == 0 ? 2 : r.pts.Count - 3;
                    Vector2 e = r.pts[i0], inward = (r.pts[i1] - e).normalized;
                    // a real junction only: OSM splits one street into several ways, and the first build put a
                    // give-way sign (117 of them) and signals (53) at every such seam
                    if (!EndIsJunction(e, r, out bool majorJoin) || Mathf.Abs(e.x) > Limit - 8f || Mathf.Abs(e.y) > Limit - 8f) continue;
                    Vector2 left = new Vector2(-inward.y, inward.x);
                    // traffic arriving at the mouth drives toward e (along -inward), keeping left: the sign stands on
                    // its left kerb and faces the drivers
                    Vector2 signPos = e + inward * 7f - left * (half + 0.5f);
                    // a kit sign's face looks along its +Z: back into the street, at the drivers coming out of it
                    float faceDrivers = Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg;
                    bool mainMeetsMain = r.major && majorJoin;
                    // ARAF / SLOW painted in the approach lane (research W5: Welsh first, 1.6 m letters) on the wider
                    // streets; the decal's up runs with the traffic, which drives toward e on the left
                    if (r.width >= 6.5f && DecalKit.Has("roadword_araf"))
                    {
                        Vector2 lane = e + inward * 26f - left * (half * 0.5f);
                        if (FloorDecal("roadword_araf", lane, Mathf.Min(2.6f, half * 0.85f), 3.6f, Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg, 0.016f))
                            Count("road word");
                    }
                    if (!BlocksDoor(signPos, 0.3f) && !InBuilding(signPos, 0.4f) && Claim(signPos, 0.4f))
                    {
                        string kit = mainMeetsMain ? "TrafficLight" : !r.major ? "SignGiveWay" : null;
                        if (kit != null && Kit(parent, kit, signPos, faceDrivers))
                            Spot(kit == "TrafficLight" ? "S18_signals" : "S17_junction_signs", e + inward * 18f - left * 1.5f, signPos, 2.0f);
                    }
                    if (!r.major && DC(0.25f))
                    {
                        Vector2 sp = e + inward * 16f - left * (half + 0.5f);
                        if (!BlocksDoor(sp, 0.3f) && !InBuilding(sp, 0.4f)) Kit(parent, DC(0.7f) ? "SignSpeed20" : "SignNoParking", sp, faceDrivers);
                    }
                    Vector2 plate = e + inward * 3.5f + left * (half + 2.2f);
                    if (!r.major && DC(0.6f) && !BlocksDoor(plate, 0.7f) && !InBuilding(plate, 0.05f))
                        Kit(parent, DPick(plates), plate, faceDrivers + 180f);   // read from the junction
                }
            }
        }

        /// <summary>
        /// Whether a street's end point is a junction: another street passes it (a T: e lies along the other's
        /// middle), or two or more other streets end there (a crossroads). One other street ending there is the same
        /// street carrying on as another OSM way, not a junction. majorJoin: a main road is part of it (not just the
        /// continuation of this one).
        /// </summary>
        static bool EndIsJunction(Vector2 e, RoadBuilder.Road self, out bool majorJoin)
        {
            majorJoin = false;
            int ends = 0;
            bool through = false;
            foreach (var o in rb.roads)
            {
                if (o == self || !o.drivable || o.kind == "service" || o.pts.Count < 2) continue;
                float best = float.MaxValue;
                for (int i = 0; i < o.pts.Count - 1; i++)
                {
                    if ((o.pts[i] - e).sqrMagnitude > 2500f) continue;
                    best = Mathf.Min(best, OsmData.SegDist(e, o.pts[i], o.pts[i + 1], out _));
                }
                if (best > o.width * 0.5f + 2.5f) continue;
                bool atEnd = (o.pts[0] - e).sqrMagnitude < 16f || (o.pts[o.pts.Count - 1] - e).sqrMagnitude < 16f;
                if (atEnd) ends++; else through = true;
                if (o.major && (!atEnd || o.name != self.name)) majorJoin = true;
            }
            return through || ends >= 2;
        }

        static bool MajorAt(Vector2 p, RoadBuilder.Road self)
        {
            foreach (var o in rb.roads)
            {
                if (o == self || !o.major) continue;
                for (int i = 0; i < o.pts.Count - 1; i++)
                    if ((o.pts[i] - p).sqrMagnitude < 900f && OsmData.SegDist(p, o.pts[i], o.pts[i + 1], out _) < o.width * 0.5f + 3f) return true;
            }
            return false;
        }
    }
}
