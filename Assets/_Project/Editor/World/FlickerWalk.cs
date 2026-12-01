using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Ninth playtest item 17 ("some textures glitch while walking"): walks the owner's routes in the built world at
    /// two eye heights (standing 1.7 m, driving 1.2 m) and looks for surfaces that change when they shouldn't.
    /// At every step it renders three frames from the game's camera (fov 68, near 0.03, far 175):
    ///   A  the game's settings;
    ///   B  the camera moved 3 mm forward: z-fighting (two surfaces at one depth) flips whole pixels between A and B,
    ///      while honest geometry moves far less than a pixel;
    ///   C  A's position with full terrain detail and no LOD switching: terrain showing through a road, or a prop
    ///      changing model, differs between A and C (it comes and goes as you walk).
    /// It counts the pixels that change by more than 40/255 per pair, and saves A with the changed pixels in red for
    /// the worst steps (Logs/Shots/flicker_*.png). Report: Logs/flicker-&lt;tag&gt;.txt.
    /// Batch: -executeMethod ZS.EditorTools.World.FlickerWalk.Batch -walkTag before
    /// </summary>
    public static class FlickerWalk
    {
        const int W = 960, H = 540;
        static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));

        public static void Batch()
        {
            try
            {
                EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath, OpenSceneMode.Single);
                string tag = Arg("-walkTag") ?? "walk";
                Run(tag);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        static float Ground(float x, float z)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(new Vector3(x, 400f, z), Vector3.down, 800f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                if (h.point.y > best && h.normal.y > 0.6f) best = h.point.y;
            return float.IsNegativeInfinity(best) ? WorldBuilder.GroundY(x, z) : best;
        }

        /// <summary>The owner's routes (ninth playtest videos): Morriston's high street, the bog's road and its boardwalk.</summary>
        static List<(string name, List<Vector2> pts)> Routes()
        {
            var list = new List<(string, List<Vector2>)>();
            var hs = GameObject.Find("PhotoSpot_S01_high_street");
            if (hs)
            {
                var p = hs.transform.position; var f = hs.transform.forward; f.y = 0f; f.Normalize();
                list.Add(("high_street", new List<Vector2> { new Vector2(p.x, p.z), new Vector2(p.x + f.x * 110f, p.z + f.z * 110f) }));
            }
            var bog = WorldLayout.Centres["bog"];
            Vector2 B(float x, float z) => new Vector2(bog.x + x, bog.y + z);
            list.Add(("bog_road", new List<Vector2> { B(-418f, 0.6f), B(-340f, 0.6f), B(-300f, 6.6f), B(-292f, 8.6f), B(-268f, 14f) }));
            list.Add(("bog_boardwalk", BogRegion.Boardwalks[0].Select(v => B(v.x, v.y)).ToList()));
            return list;
        }

        static IEnumerable<(Vector2 p, Vector2 d)> Walk(List<Vector2> pts, float step)
        {
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                float len = Vector2.Distance(a, b);
                var d = (b - a) / Mathf.Max(0.001f, len);
                for (float s = i == 0 ? 0f : step * 0.5f; s < len; s += step) yield return (a + d * s, d);
            }
        }

        static Camera MakeCamera()
        {
            var go = new GameObject("FlickerCamera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            cam.nearClipPlane = 0.03f;   // the player's camera (PrototypeBuilder.CreatePlayer)
            cam.farClipPlane = 175f;     // WorldGround.FarClip at the default view distance
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            // no film grain, no temporal effects: two renders of one moment must match
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            cam.targetTexture = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            return cam;
        }

        static Color32[] Grab(Camera cam, Vector3 pos, Quaternion rot)
        {
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = cam.targetTexture;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            var px = tex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(tex);
            return px;
        }

        static int Diff(Color32[] a, Color32[] b, bool[] mask)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                bool on = d > 40;
                if (mask != null) mask[i] = on;
                if (on) n++;
            }
            return n;
        }

        static void Save(string name, Color32[] a, bool[] m1, bool[] m2)
        {
            var o = new Color32[a.Length];
            for (int i = 0; i < a.Length; i++)
                o[i] = m1 != null && m1[i] ? new Color32(255, 0, 0, 255) : m2 != null && m2[i] ? new Color32(0, 120, 255, 255) : a[i];
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.SetPixels32(o); tex.Apply();
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        public static void Run(string tag)
        {
            Directory.CreateDirectory(Dir);
            ShaderUtil.allowAsyncCompilation = false;
            var cam = MakeCamera();
            var terrs = Terrain.activeTerrains;
            var pixErr = terrs.Select(t => t.heightmapPixelError).ToArray();
            float lodBias = QualitySettings.lodBias;
            var sb = new StringBuilder();
            sb.AppendLine($"[FlickerWalk] {tag}: pixels changing > 40/255 per step (A-B: 3 mm forward = z-fighting; A-C: full terrain and LOD detail = terrain through roads / LOD popping)");
            // reeds, grass and leaves sway with the editor's clock between two renders of one spot: hide them, so a
            // changed pixel means a surface that changed (the first walk counted the bog's reeds as flicker)
            var hidden = new List<Renderer>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled) continue;
                var m = r.sharedMaterial;
                string n = (r.name + " " + (m ? m.name : "") + " " + (r.transform.parent ? r.transform.parent.name : "")).ToLowerInvariant();
                if (n.Contains("reed") || n.Contains("grass") || n.Contains("leaf") || n.Contains("leaves") || n.Contains("foliage") || n.Contains("tree") || n.Contains("shrub") || n.Contains("bush") || n.Contains("twig") || n.Contains("carr") || n.Contains("forestchunk") || n.Contains("smoke") || n.Contains("water"))
                { r.enabled = false; hidden.Add(r); }
            }
            var details = terrs.Select(t => t.drawTreesAndFoliage).ToArray();
            foreach (var t in terrs) t.drawTreesAndFoliage = false;
            sb.AppendLine($"  hidden for the walk: {hidden.Count} vegetation, smoke and water renderers, terrain grass and trees");
            // warm-up render (stale globals after a domain reload)
            Grab(cam, new Vector3(0f, 50f, 0f), Quaternion.identity);
            foreach (var (name, pts) in Routes())
                foreach (float eye in new[] { 1.7f, 1.2f })
                {
                    var rows = new List<(int step, Vector3 pos, int zf, int lod, Color32[] a, bool[] mz, bool[] ml)>();
                    int step = 0;
                    foreach (var (p, d) in Walk(pts, 2f))
                    {
                        var pos = new Vector3(p.x, Ground(p.x, p.y) + eye, p.y);
                        var rot = Quaternion.LookRotation(new Vector3(d.x, -0.12f, d.y));
                        var a = Grab(cam, pos, rot);
                        var b = Grab(cam, pos + new Vector3(d.x, 0f, d.y) * 0.003f, rot);
                        foreach (var t in terrs) t.heightmapPixelError = 1f;
                        QualitySettings.lodBias = 50f;
                        var c = Grab(cam, pos, rot);
                        for (int i = 0; i < terrs.Length; i++) terrs[i].heightmapPixelError = pixErr[i];
                        QualitySettings.lodBias = lodBias;
                        var mz = new bool[a.Length]; var ml = new bool[a.Length];
                        int zf = Diff(a, b, mz), lod = Diff(a, c, ml);
                        rows.Add((step, pos, zf, lod, a, mz, ml));
                        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-14} eye {1:0.0} step {2,3} at ({3,7:0.0} {4,6:0.0} {5,7:0.0})  zfight {6,6}  lod {7,6}", name, eye, step, pos.x, pos.y, pos.z, zf, lod));
                        step++;
                    }
                    if (rows.Count == 0) continue;
                    sb.AppendLine($"  {name} eye {eye:0.0}: steps {rows.Count}, z-fight px total {rows.Sum(r => r.zf)}, max {rows.Max(r => r.zf)}; lod px total {rows.Sum(r => r.lod)}, max {rows.Max(r => r.lod)}");
                    // the first frame and the worst three of each kind
                    var keep = new HashSet<int> { 0 };
                    foreach (var r in rows.OrderByDescending(r => r.zf).Take(3)) keep.Add(r.step);
                    foreach (var r in rows.OrderByDescending(r => r.lod).Take(3)) keep.Add(r.step);
                    foreach (var r in rows.Where(r => keep.Contains(r.step)))
                        Save($"flicker_{tag}_{name}_{(eye > 1.5f ? "walk" : "car")}_{r.step:000}", r.a, r.mz, r.ml);
                }
            foreach (var r in hidden) if (r) r.enabled = true;
            for (int i = 0; i < terrs.Length; i++) terrs[i].drawTreesAndFoliage = details[i];
            UnityEngine.Object.DestroyImmediate(cam.targetTexture);
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, $"../Logs/flicker-{tag}.txt"));
            File.WriteAllText(path, sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
