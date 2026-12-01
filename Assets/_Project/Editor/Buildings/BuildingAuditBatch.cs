using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ZS.EditorTools.World;

namespace ZS.EditorTools
{
    /// <summary>
    /// Batch entry points for the building audit (MAP010):
    /// <c>-executeMethod ZS.EditorTools.BuildingAuditBatch.Run [-world] [-region bog,funfair]</c>
    /// audits the saved world scene (nothing is saved) and/or builds sections in the region sandbox, audits them and
    /// photographs their audited buildings inside and out into <c>Logs/Shots/Audit_*.png</c>.
    /// </summary>
    public static class BuildingAuditBatch
    {
        static string ShotDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));

        public static void Run()
        {
            try
            {
                Directory.CreateDirectory(ShotDir);
                var args = Environment.GetCommandLineArgs();
                if (Array.IndexOf(args, "-world") >= 0)
                {
                    EditorSceneManager.OpenScene("Assets/_Project/Scenes/Prototype.unity", OpenSceneMode.Single);
                    LegacyMarkers();
                    Audit("world", WorldRoots(), 0);
                }
                int i = Array.IndexOf(args, "-region");
                if (i >= 0 && i + 1 < args.Length)
                    foreach (var id in args[i + 1].Split(','))
                    {
                        RegionSandbox.Build(id, false);
                        var roots = WorldRoots();
                        Audit("sandbox " + id, roots, 0);
                        Photos(id);
                    }
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Rework 3b (tenth playtest, the yellow panel in a shop's staff room): audits the saved world (built before the
        /// fix) and photographs a shop's staff room in it, then builds the kit sandbox with the fix, audits it and
        /// photographs the same room there: <c>-executeMethod ZS.EditorTools.BuildingAuditBatch.Rework3b</c>.
        /// </summary>
        public static void Rework3b()
        {
            try
            {
                Directory.CreateDirectory(ShotDir);
                EditorSceneManager.OpenScene("Assets/_Project/Scenes/Prototype.unity", OpenSceneMode.Single);
                PanelShots("before_world", Audit("world before", WorldRoots(), 0));
                StaffRoomShots("before_world");
                string type = OwnerShots("before_world", null);
                KitSandbox.Build();
                var roots = new List<Transform>();
                foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) roots.Add(go.transform);
                PanelShots("after_sandbox", Audit("sandbox after", roots, 0));
                StaffRoomShots("after_sandbox");
                OwnerShots("after_sandbox", type);
                // the safehouse's map board and supply crate (flat in the owner's world: "map" and "crate" had no surface)
                var sh = KitSandbox.Safehouse;
                if (sh)
                {
                    Screenshots.Shot("Audit_3b_after_sandbox_safehouse_map", sh.TransformPoint(new Vector3(1.2f, 1.6f, 2.0f)), sh.TransformPoint(new Vector3(-2.7f, 1.45f, 2.7f)), 72f, 1920, 1080);
                    Screenshots.Shot("Audit_3b_after_sandbox_safehouse_crate", sh.TransformPoint(new Vector3(-0.5f, 1.6f, 2.6f)), sh.TransformPoint(new Vector3(2.08f, 0.5f, 0.75f)), 72f, 1920, 1080);
                }
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>The first three sheets the wall-panel check flagged, each from its room (1920 x 1080).</summary>
        static void PanelShots(string tag, BuildingAudit.Report rep)
        {
            for (int i = 0; i < rep.panelSpots.Count && i < 3; i++)
            {
                var (at, room, free) = rep.panelSpots[i];
                var flat = new Vector3(room.x, 0f, room.z).normalized;
                var cam = at + flat * Mathf.Clamp(free - 0.3f, 0.6f, 2.2f) + Vector3.up * 0.05f;
                Screenshots.Shot($"Audit_3b_{tag}_panel{i}", cam, at, 72f, 1920, 1080);
                Debug.Log($"[Audit] {tag}: panel photo {i} at {at}");
            }
        }

        // the owner's camera in the tenth playtest's frame (2026-12-01, 280 s), fitted to the old notice's four corners and
        // the back door's jamb (7.7 px rms): shop-local, z from the back (-hd), 81.3 degrees vertical
        static readonly Vector3 OwnerCam = new Vector3(0.948f, 1.692f, 2.517f), OwnerAt = new Vector3(-1.397f, 0.834f, -0.609f);
        const float OwnerFov = 81.3f;

        /// <summary>The mean vertex colour of a shop's first locker (the kit bakes each part's colour into its merged mesh).</summary>
        static Color LockerTint(Transform shop)
        {
            var fur = shop.Find("Furniture");
            if (fur)
                foreach (Transform p in fur)
                {
                    if (p.name != "Locker") continue;
                    foreach (var mf in p.GetComponentsInChildren<MeshFilter>())
                    {
                        var m = mf.sharedMesh;
                        if (!m || !m.isReadable) continue;
                        var c = m.colors;
                        if (c == null || c.Length == 0) continue;
                        Color s = Color.clear;
                        foreach (var x in c) s += x;
                        return s / c.Length;
                    }
                }
            return Color.clear;
        }

        /// <summary>The owner's frame in a shop's staff room: the window on the left, the back door, the lockers on the
        /// right. The world's first shop with green lockers (the owner's), or in the sandbox the same kind of shop and the
        /// first with green lockers. Returns the kind photographed.</summary>
        static string OwnerShots(string tag, string kind)
        {
            var shops = new List<Transform>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("Shop_") && t.GetComponent<LODGroup>() && t.Find("Furniture")) shops.Add(t);
            shops.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            float hd = UrbanKit.ShopDepth * 0.5f;
            Transform same = null, firstGreen = null;
            var seen = new HashSet<string>();
            foreach (var s in shops)
            {
                string k = s.name.Split(' ')[0];
                var c = LockerTint(s);
                // linear: the kit's green locker (0.35, 0.45, 0.35) is (0.12, 0.16, 0.14)
                bool green = c.g > c.r + 0.025f && c.g > c.b + 0.015f;
                if (seen.Add(k)) Debug.Log($"[Audit] {tag}: {s.name} lockers {c}{(green ? " (green)" : "")}");
                if (kind != null && !same && k == kind) same = s;
                if (green && !firstGreen && k != kind) firstGreen = s;
            }
            var picks = new List<Transform>();
            if (same) picks.Add(same);
            if (firstGreen) picks.Add(firstGreen);
            if (picks.Count == 0 && shops.Count > 0) picks.Add(shops[0]);
            for (int i = 0; i < picks.Count; i++)
            {
                var s = picks[i];
                var cam = s.TransformPoint(new Vector3(OwnerCam.x, OwnerCam.y, -hd + OwnerCam.z));
                var at = s.TransformPoint(new Vector3(OwnerAt.x, OwnerAt.y, -hd + OwnerAt.z));
                Screenshots.Shot($"Audit_3b_{tag}_owner{i}", cam, at, OwnerFov, 1920, 1080);
                Debug.Log($"[Audit] {tag}: owner's frame photo {i} in {s.name} at {cam}");
            }
            return picks.Count > 0 ? picks[0].name.Split(' ')[0] : null;
        }

        /// <summary>The owner's view of a shop's staff room: from the room's front, the back wall with its window on the
        /// left, the back door and the lockers on the right (1920 x 1080, 72 degrees).</summary>
        static void StaffRoomShots(string tag)
        {
            var shops = new List<Transform>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("Shop_") && t.GetComponent<LODGroup>() && t.Find("Furniture")) shops.Add(t);
            if (shops.Count == 0) { Debug.LogError($"[Audit] {tag}: no kit shop with an interior to photograph"); return; }
            shops.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            float hd = UrbanKit.ShopDepth * 0.5f;
            Screenshots.Shot("Audit_warmup", shops[0].TransformPoint(new Vector3(0.35f, 1.65f, -hd + 3.2f)), shops[0].TransformPoint(new Vector3(0.1f, 1.25f, -hd)), 72f);
            for (int i = 0; i < shops.Count && i < 2; i++)
            {
                var s = shops[i];
                var cam = s.TransformPoint(new Vector3(0.35f, 1.65f, -hd + 3.2f));
                var at = s.TransformPoint(new Vector3(0.1f, 1.25f, -hd));
                Screenshots.Shot($"Audit_3b_{tag}_staffroom{i}", cam, at, 72f, 1920, 1080);
                Debug.Log($"[Audit] {tag}: staff room photo {i} in {s.name} at {cam}");
            }
        }

        /// <summary>Rework 3b: the saved world's audit only (no photos, no sandbox):
        /// <c>-executeMethod ZS.EditorTools.BuildingAuditBatch.WorldAudit</c>.</summary>
        public static void WorldAudit()
        {
            try
            {
                EditorSceneManager.OpenScene("Assets/_Project/Scenes/Prototype.unity", OpenSceneMode.Single);
                Audit("world", WorldRoots(), 0);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// One job for the whole before/after (the shared queue waited 10-20 minutes per job):
        /// <c>-executeMethod ZS.EditorTools.BuildingAuditBatch.Full</c> audits the saved world (the build the owner
        /// played), rebuilds the world exactly as <c>PrototypeBuilder.BatchBuild</c> does (saving the scene), audits it
        /// again, photographs the audited buildings in the real world and takes the usual world photos.
        /// </summary>
        public static void Full()
        {
            try
            {
                Directory.CreateDirectory(ShotDir);
                // (job full2 crashed in GraffitiKit's font import when the saved world had been opened first: the build
                // deletes Generated, then re-imports a font the open scene still held. The build now runs first; the
                // owner's world was audited by full2 before the crash.)
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-before") >= 0)
                {
                    EditorSceneManager.OpenScene("Assets/_Project/Scenes/Prototype.unity", OpenSceneMode.Single);
                    LegacyMarkers();
                    Audit("world before", WorldRoots(), 0);
                }
                PrototypeBuilder.Build(true);
                int fade = 0, pop = 0;
                foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                    if (lg.transform.Find("LOD0")) { if (lg.fadeMode == LODFadeMode.CrossFade && lg.animateCrossFading) fade++; else pop++; }
                Debug.Log($"[Audit] kit LOD groups: {fade} cross-fade (animated), {pop} hard switches");
                Audit("world after", WorldRoots(), 0);
                Photos("world");
                LodPhotos();
                Screenshots.CaptureAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Item 17 (the lead's request): a terraced street photographed from where its first house switches from its
        /// near to its middle detail level and from the middle to the far one, just inside and just outside each switch
        /// (the cross-fade animates over half a second in the game; a still shows the two levels it blends).
        /// </summary>
        static void LodPhotos()
        {
            var groups = new List<LODGroup>();
            foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                if (lg.transform.Find("LOD0") && lg.name.StartsWith("Terrace_0") && !lg.name.Contains("Open")) groups.Add(lg);
            if (groups.Count == 0) { Debug.LogError("[Audit] no kit terrace for the LOD photos"); return; }
            groups.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            var g = groups[0];
            var lods = g.GetLODs();
            float size = g.size * Mathf.Max(g.transform.lossyScale.x, g.transform.lossyScale.y, g.transform.lossyScale.z);
            const float fov = 60f;
            float k = 2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            var centre = g.transform.TransformPoint(g.localReferencePoint);
            Vector3 fwd = g.transform.forward, side = g.transform.right;
            for (int i = 0; i < lods.Length - 1; i++)
            {
                float d = size * QualitySettings.lodBias / (k * lods[i].screenRelativeTransitionHeight);
                foreach (var (tag, f) in new[] { ("inside", 0.92f), ("outside", 1.08f) })
                {
                    // standing on the street, looking along the row at the house
                    var cam = centre + fwd * 6f + side * (d * f) + Vector3.up * 1.7f;
                    cam.y = Mathf.Max(cam.y, centre.y + 1.0f);
                    Screenshots.Shot($"Audit_lod_switch{i}{i + 1}_{tag}_{(d * f):0}m", cam, centre + Vector3.up * 1.5f, fov);
                }
            }
            Debug.Log($"[Audit] LOD photos of {g.name}: size {size:0.0} m, fade {g.fadeMode}, animated {g.animateCrossFading}");
        }

        /// <summary>
        /// A world built before the audit markers existed (the owner's ninth-playtest build) gets the reserve centre's
        /// markers from its known layout, found from its spawn point (fm * (-1.5, 0.05, -7.2), frame yaw 0): the shell
        /// (12.2 x 3.2 x 20 m), the front door (x -6, 1.8 m), the veranda door (x +6, z -4, 1.0 m) and the office door
        /// (x 2.4, z -4, 0.95 m). Only in memory: the scene is never saved.
        /// </summary>
        static void LegacyMarkers()
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("AuditBuilding")) return;
            var spawn = GameObject.Find("SafehouseSpawn_Bog");
            var region = GameObject.Find("Region_bog");
            if (!spawn || !region) { Debug.LogWarning("[Audit] no bog spawn: no legacy reserve-centre markers"); return; }
            var floor = spawn.transform.position - new Vector3(-1.5f, 0.05f, -7.2f);
            void Mark(string name, Vector3 local, Vector3 fwd, Vector3 scale)
            {
                var go = new GameObject(name);
                go.transform.SetParent(region.transform, false);
                go.transform.SetPositionAndRotation(floor + local, Quaternion.LookRotation(fwd, Vector3.up));
                go.transform.localScale = scale;
            }
            Mark("AuditBuilding ReserveCentre ReserveCentre", Vector3.zero, Vector3.forward, new Vector3(12.2f, 3.2f, 20f));
            Mark("AuditDoor ReserveCentre front (legacy)", new Vector3(-6f, 0f, 0f), Vector3.left, new Vector3(1.8f, 2.2f, 0.2f));
            Mark("AuditDoor ReserveCentre veranda (legacy)", new Vector3(6f, 0f, -4f), Vector3.right, new Vector3(1.0f, 2.1f, 0.2f));
            Mark("AuditDoor ReserveCentre office (legacy)", new Vector3(2.4f, 0f, -4f), Vector3.back, new Vector3(0.95f, 2.1f, 0.12f));
            Debug.Log($"[Audit] legacy reserve-centre markers at floor {floor}");
        }

        /// <summary>The Morriston building group and every section root.</summary>
        public static List<Transform> WorldRoots()
        {
            var roots = new List<Transform>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if ((t.name == "Buildings" || t.name.StartsWith("Region_")) && !roots.Contains(t)) roots.Add(t);
            roots.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return roots;
        }

        static BuildingAudit.Report Audit(string label, List<Transform> roots, int sample)
        {
            var t0 = DateTime.Now;
            var rep = BuildingAudit.Run(roots, sample, 80);
            Debug.Log($"[Audit] {label} ({roots.Count} roots, {(DateTime.Now - t0).TotalSeconds:0.0} s): {rep.Summary()}");
            Debug.Log($"[Audit] {label} flat faces on buildings by part:{rep.FlatKinds()}");
            Debug.Log($"[Audit] {label} flat faces by holder:{rep.FlatList()}");
            // the holders the top-40 list leaves out: every building one under 10 faces
            foreach (var kv in rep.flatBy)
                if (kv.Value < 10 && !kv.Key.StartsWith("(not a building)")) Debug.Log($"[Audit] {label} small flat holder: {kv.Value} x {kv.Key}");
            Debug.Log($"[Audit] {label} floating boards by holder:{rep.FloatingList()}");
            Debug.Log($"[Audit] {label} unreadable meshes skipped by the flat-face check:{rep.UnreadableList()}");
            foreach (var n in rep.notes) Debug.Log($"[Audit] {label}: {n}");
            return rep;
        }

        /// <summary>Every audited section building from four sides and inside; the reserve centre as in the owner's frames.</summary>
        static void Photos(string id)
        {
            var spots = new List<(string, Vector3, Vector3)>();
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("AuditBuilding")) continue;
                var s = t.lossyScale;
                Vector3 P(float x, float y, float z) => t.position + t.right * x + Vector3.up * y + t.forward * z;
                string n = t.name.Substring("AuditBuilding ".Length).Replace(' ', '_');
                float hw = s.x * 0.5f, hd = s.z * 0.5f;
                if (n.EndsWith("ReserveCentre"))
                {
                    // the owner's frame: inside the hall, looking at the front door (west wall, local -x)
                    spots.Add(($"{n}_in_front_door", P(1.5f, 1.65f, 0.4f), P(-hw, 1.35f, 0f)));
                    spots.Add(($"{n}_in_east_windows", P(-3.5f, 1.65f, 0.5f), P(hw, 1.3f, 2f)));
                    spots.Add(($"{n}_in_office", P(-1.0f, 1.65f, -5.0f), P(2.5f, 0.8f, -9f)));
                    spots.Add(($"{n}_out_veranda", P(hw + 5.5f, 1.65f, -6f), P(hw, 1.4f, 1f)));
                    spots.Add(($"{n}_out_veranda_side", P(hw + 1.6f, 1.65f, -9.5f), P(hw, 1.3f, 4f)));
                    spots.Add(($"{n}_out_front", P(-hw - 8f, 1.8f, -4f), P(-hw, 1.5f, 0f)));
                }
                else
                {
                    spots.Add(($"{n}_out_front", P(0.6f, 1.65f, hd + 5f), P(0f, 1.2f, 0f)));
                    spots.Add(($"{n}_out_back", P(-0.6f, 1.65f, -hd - 5f), P(0f, 1.2f, 0f)));
                    spots.Add(($"{n}_in", P(0f, 1.6f, -hd + 0.6f), P(0f, 1.1f, hd)));
                }
            }
            // every audited doorway of a section without registered shells, from outside and from inside (up to 8)
            int doorShots = 0;
            var kinds = new HashSet<string>();
            var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
            Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var t in all)
            {
                if (!t.name.StartsWith("AuditDoor") || t.name.Contains("ReserveCentre") || t.name.Contains("HIDE") || doorShots >= 10) continue;
                string n = t.name.Substring("AuditDoor ".Length).Replace(' ', '_').Replace('(', '_').Replace(')', '_').Replace('&', '_');
                if (!kinds.Add(n.Split('_')[0])) continue;   // one doorway per kind of building
                var c = t.position + Vector3.up * 1.1f;
                spots.Add(($"door{doorShots}_{n}_out", c + t.forward * 3.2f + t.right * 0.4f + Vector3.up * 0.5f, c));
                spots.Add(($"door{doorShots}_{n}_in", c - t.forward * 2.6f - t.right * 0.3f + Vector3.up * 0.5f, c));
                doorShots++;
            }
            // one front door of each enterable kit building type, from the street and from the hall
            var kitKinds = new HashSet<string>();
            foreach (var t in all)
            {
                if (t.name != "DoorMarker" || !t.parent) continue;
                string hn = t.parent.name;
                string kind = hn.StartsWith("Safehouse") ? "Safehouse" : hn.StartsWith("Terrace_Open") ? "TerraceOpen" : hn.StartsWith("Shop_") ? "Shop" : hn.StartsWith("Bungalow") ? "Bungalow" : null;
                if (kind == null || !kitKinds.Add(kind)) continue;
                Vector3 f = t.parent.forward, r = t.parent.right, c = t.position + Vector3.up * 1.1f;
                spots.Add(($"kit_{kind}_door_out", c + f * 4f + r * 0.6f + Vector3.up * 0.5f, c));
                spots.Add(($"kit_{kind}_door_in", c - f * 2.8f - r * 0.4f + Vector3.up * 0.4f, c - f * 0.2f));
            }
            if (spots.Count == 0) { Debug.LogError($"[Audit] {id}: no AuditBuilding or AuditDoor markers to photograph"); return; }
            // the first render after the build has stale lighting and fog: throw one away
            Screenshots.Shot("Audit_warmup", spots[0].Item2, spots[0].Item3, 60);
            foreach (var (n, cam, target) in spots) Screenshots.Shot($"Audit_{id}_{n}", cam, target, 68);
        }
    }
}
