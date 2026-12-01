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

        static void Audit(string label, List<Transform> roots, int sample)
        {
            var t0 = DateTime.Now;
            var rep = BuildingAudit.Run(roots, sample, 80);
            Debug.Log($"[Audit] {label} ({roots.Count} roots, {(DateTime.Now - t0).TotalSeconds:0.0} s): {rep.Summary()}");
            Debug.Log($"[Audit] {label} flat faces by holder:{rep.FlatList()}");
            Debug.Log($"[Audit] {label} floating boards by holder:{rep.FloatingList()}");
            foreach (var n in rep.notes) Debug.Log($"[Audit] {label}: {n}");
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
