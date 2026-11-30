using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 2 style validator (ART008, owner: "everything has a different graphic style, follow ONE style").
    /// Scans the built scene (every renderer, its materials and meshes) and every material asset in the project,
    /// and checks them against one style contract (research: "One coherent art style from mixed-source assets",
    /// spec S2; the art-direction note, P0-1; master plan ART2):
    ///   FLAT     a big surface with no albedo and no normal texture (a flat colour)
    ///   ALBEDO   base colour x texture outside the calibrated range (linear 0.010-0.90 error, sRGB 40-235 warning),
    ///            metals darker than linear 0.50
    ///   PBR      metallic between 0.1 and 0.9 without a mask, glossy dielectrics, dark metals
    ///   TEXEL    texel density outliers (px per metre against the category target)
    ///   PRIM     Unity's built-in cube / cylinder / sphere / capsule / plane / quad drawn as a prop
    ///   SHADER   shaders outside the one-look whitelist (Standard, Simple Lit, Unlit on world meshes, errors)
    ///   SOURCE   meshes or materials from stylised packs (Quaternius, Kenney, PSX, LowPoly, CreativeTrio)
    ///   VC       vertex-colour-only surfaces on non-merged meshes (the old blob trees)
    /// Every finding is one line: severity, rule, scene path or asset path, detail. The summary says PASS or FAIL
    /// (FAIL = any error). Writes Logs/style-audit.txt and Logs/style-audit.json.
    /// Menu: Zombie Survival / Graphics / Style Audit. Batch: -executeMethod ZS.EditorTools.StyleAudit.Batch
    /// (add -styleAuditStrict to exit 1 on FAIL, for integration gates).
    /// </summary>
    public static class StyleAudit
    {
        // ------------------------------------------------------------------ the contract (one place for the numbers)
        /// <summary>Linear albedo luminance: error outside these (Unity Rendering Debugger defaults).</summary>
        public const float AlbedoMinError = 0.010f, AlbedoMaxError = 0.90f;
        /// <summary>Linear albedo luminance: warning outside these (art bible sRGB 40-235).</summary>
        public const float AlbedoMinWarn = 0.021f, AlbedoMaxWarn = 0.83f;
        /// <summary>Metals reflect at least this much (linear, sRGB 186).</summary>
        public const float MetalAlbedoMin = 0.50f;
        /// <summary>A flat-colour surface bigger than this (m2) is an error; above FlatWarnArea a warning.</summary>
        public const float FlatErrorArea = 6f, FlatWarnArea = 1.5f;
        /// <summary>Texel density targets, px per metre (research finding 8: 512 world, 1,024 close range).</summary>
        public const float TexelWorld = 512f, TexelLowError = 96f, TexelLowWarn = 200f, TexelHighWarn = 4096f;

        public static readonly string[] AllowedShaders =
        {
            "ZS/Toon", "DV/Foliage", "ZS/Grass", "ZS/SkyBlend", "ZS/Decal", "Hidden/ZS/HeightFog",
            "Universal Render Pipeline/Lit", "Universal Render Pipeline/Terrain/Lit",
            "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Particles/Lit",
            "Universal Render Pipeline/Particles/Simple Lit", "Shader Graphs/Decal", "Universal Render Pipeline/Decal",
            "TextMeshPro/Distance Field", "TextMeshPro/Mobile/Distance Field", "UI/Default", "Sprites/Default",
        };
        /// <summary>Allowed only for small or glowing things (lamps, eyes, signs, beams), never for a big world surface.</summary>
        public static readonly string[] SmallOnlyShaders = { "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Simple Lit" };
        public static readonly string[] BannedSources = { "quaternius", "kenney", "psx", "creativetrio", "lowpoly", "low_poly", "polygon_" };
        static readonly string[] PrimitiveNames = { "Cube", "Cylinder", "Sphere", "Capsule", "Plane", "Quad" };
        /// <summary>
        /// Name words that may be flat: glass, light sources, decals, effects, eyes, UI, water, collision helpers.
        /// Matched against whole words of the object, material and asset names (camel case and separators split), so
        /// "pane" never exempts a car door "Panel" and "ui" never exempts a "Building". The map skirt and border are
        /// not exempt: the player sees them at the edges.
        /// </summary>
        static readonly HashSet<string> FlatExempt = new HashSet<string>
        {
            "glass", "window", "windows", "pane", "panes", "windscreen", "windshield", "lamp", "lamps", "light", "lights", "bulb",
            "glow", "emissive", "emission", "neon", "sign", "signs", "decal", "decals", "blood", "water", "sea", "river", "sky",
            "eye", "eyes", "teeth", "tooth", "beam", "flash", "muzzle", "smoke", "fire", "flame", "flames", "spark", "sparks",
            "particle", "particles", "tracer", "ui", "hud", "crosshair", "mirror", "screen", "shadow", "collider", "trigger",
            "proxy", "occluder", "letter", "letters", "text", "puddle", "graffiti", "poster", "posters", "pool", "lens", "cookie",
        };

        public enum Sev { Error, Warn, Info }

        public struct Finding
        {
            public Sev sev; public string rule, path, detail; public float weight;
            public override string ToString() => $"{(sev == Sev.Error ? "ERROR" : sev == Sev.Warn ? "WARN " : "INFO ")} {rule,-6} {path} :: {detail}";
        }

        static readonly List<Finding> findings = new List<Finding>();
        static readonly Dictionary<Texture, float> texLum = new Dictionary<Texture, float>();
        static readonly Dictionary<(Mesh, int), Vector2> meshArea = new Dictionary<(Mesh, int), Vector2>();   // x = world-area scale 1, y = uv area

        static void Add(Sev s, string rule, string path, string detail, float weight = 0f) =>
            findings.Add(new Finding { sev = s, rule = rule, path = path, detail = detail, weight = weight });

        [MenuItem("Zombie Survival/Graphics/Style Audit")]
        public static void MenuRun()
        {
            var r = Run();
            EditorUtility.DisplayDialog("Style audit", r + "\n\nFull list: Logs/style-audit.txt", "OK");
        }

        public static void Batch()
        {
            try
            {
                if (!EditorSceneManager.GetActiveScene().path.EndsWith("Prototype.unity")) EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
                string summary = Run();
                bool strict = Array.IndexOf(Environment.GetCommandLineArgs(), "-styleAuditStrict") >= 0;
                EditorApplication.Exit(strict && summary.StartsWith("FAIL") ? 1 : 0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>Runs every check on the open scene and the project's materials; returns the one-line summary.</summary>
        public static string Run()
        {
            findings.Clear(); texLum.Clear(); meshArea.Clear();
            var t0 = DateTime.Now;
            var sceneMats = new HashSet<Material>();
            int renderers = 0;
            var shaderUse = new Dictionary<string, int>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || r is SpriteRenderer) continue;
                // (never "?." on a Unity component: a missing one is a fake null, and TextMesh renderers have no filter)
                var mf = r.GetComponent<MeshFilter>();
                Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                renderers++;
                string path = PathOf(r.transform);
                string cat = Category(r, path);
                var mats = r.sharedMaterials;
                CheckMesh(r, mesh, path, cat);
                for (int s = 0; s < mats.Length; s++)
                {
                    var m = mats[s];
                    if (!m) { Add(Sev.Warn, "SHADER", path, $"submesh {s} has no material"); continue; }
                    sceneMats.Add(m);
                    string sh = m.shader ? m.shader.name : "<none>";
                    shaderUse[sh] = shaderUse.TryGetValue(sh, out var n) ? n + 1 : 1;
                    CheckRendererMaterial(r, mesh, Mathf.Min(s, mesh.subMeshCount - 1), m, path, cat);
                }
            }
            // every material asset in the project (the ones the scene does not use as well: they are what other
            // streams will place next)
            int assetMats = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project", "Assets/Settings" }))
            {
                string ap = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(ap);
                if (!m) continue;
                assetMats++;
                if (sceneMats.Contains(m)) continue;
                CheckMaterialAsset(m, ap);
            }

            // ---- report
            int errors = findings.Count(f => f.sev == Sev.Error), warns = findings.Count(f => f.sev == Sev.Warn);
            string verdict = errors == 0 ? "PASS" : "FAIL";
            var rules = new[] { "FLAT", "ALBEDO", "PBR", "TEXEL", "PRIM", "SHADER", "SOURCE", "VC" };
            var sb = new StringBuilder();
            string summary = $"{verdict}: {errors} errors, {warns} warnings over {renderers} renderers, {sceneMats.Count} scene materials and {assetMats} material assets";
            sb.AppendLine("Dead Valley style audit (ART008) - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("scene: " + EditorSceneManager.GetActiveScene().path);
            sb.AppendLine(summary);
            sb.AppendLine();
            sb.AppendLine("rule     errors  warnings  what it checks");
            foreach (var rule in rules)
                sb.AppendLine($"{rule,-8} {findings.Count(f => f.rule == rule && f.sev == Sev.Error),6}  {findings.Count(f => f.rule == rule && f.sev == Sev.Warn),8}  {RuleText(rule)}");
            sb.AppendLine();
            sb.AppendLine("shaders drawn in the scene (submesh count):");
            foreach (var kv in shaderUse.OrderByDescending(k => k.Value)) sb.AppendLine($"  {kv.Value,7}  {kv.Key}{(Allowed(kv.Key) ? "" : SmallOnlyShaders.Contains(kv.Key) ? "   (small/glowing only)" : "   (NOT in the whitelist)")}");
            foreach (var rule in rules)
            {
                var list = findings.Where(f => f.rule == rule).OrderBy(f => f.sev).ThenByDescending(f => f.weight).ToList();
                if (list.Count == 0) continue;
                sb.AppendLine();
                sb.AppendLine($"== {rule}: {RuleText(rule)} ({list.Count})");
                // which families of objects the findings come from (who has to fix what), largest first
                sb.AppendLine("  by family (errors / warnings, family = the object name without numbers):");
                foreach (var fam in list.GroupBy(f => Family(f.path)).OrderByDescending(g => g.Count(f => f.sev == Sev.Error)).ThenByDescending(g => g.Count()).Take(25))
                    sb.AppendLine($"  {fam.Count(f => f.sev == Sev.Error),7} / {fam.Count(f => f.sev == Sev.Warn),-7} {fam.Key}");
                // the same finding on many instances (900 trees) is one line with a count; numbers in the detail
                // (areas, densities) do not split a group
                foreach (var g in list.GroupBy(f => (f.sev, Key(f.path), System.Text.RegularExpressions.Regex.Replace(f.detail, @"[0-9]+([.,][0-9]+)?", "#"))).Take(400))
                {
                    var f = g.First();
                    sb.AppendLine(g.Count() > 1 ? $"{f} (x{g.Count()}, e.g. {f.path})".Replace(f.path + " ::", Key(f.path) + " ::") : f.ToString());
                }
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/style-audit.txt", sb.ToString());
            var json = new StringBuilder("{\n  \"verdict\": \"" + verdict + "\", \"errors\": " + errors + ", \"warnings\": " + warns + ",\n  \"findings\": [\n");
            for (int i = 0; i < findings.Count; i++)
            {
                var f = findings[i];
                json.Append($"    {{\"sev\": \"{f.sev}\", \"rule\": \"{f.rule}\", \"path\": \"{Esc(f.path)}\", \"detail\": \"{Esc(f.detail)}\"}}{(i + 1 < findings.Count ? "," : "")}\n");
            }
            json.Append("  ]\n}\n");
            File.WriteAllText("Logs/style-audit.json", json.ToString());
            Debug.Log($"[StyleAudit] {summary} in {(DateTime.Now - t0).TotalSeconds:0.0}s -> Logs/style-audit.txt\n" + string.Join("\n", sb.ToString().Split('\n').Take(40)));
            return summary;
        }

        static string Esc(string s) => (s ?? "").Replace("\\", "/").Replace("\"", "'");

        /// <summary>Groups instances of the same thing: strips (Clone), numbers and the last path parts.</summary>
        static string Key(string path)
        {
            var parts = path.Split('/');
            string last = parts[parts.Length - 1];
            string parent = parts.Length > 1 ? parts[parts.Length - 2] : "";
            string Strip(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"[ _]?\(?\d+\)?$", "");
            return Strip(parent) + "/" + Strip(last);
        }

        static string RuleText(string rule)
        {
            switch (rule)
            {
                case "FLAT": return "big surfaces with no albedo or normal texture (flat colour)";
                case "ALBEDO": return "albedo outside linear 0.010-0.90 (error) or sRGB 40-235 (warning); metals below 0.50";
                case "PBR": return "metallic 0.1-0.9 without a mask, glossy dielectrics, dark metals";
                case "TEXEL": return $"texel density outliers (target {TexelWorld} px/m; error below {TexelLowError}, warning below {TexelLowWarn} or above {TexelHighWarn})";
                case "PRIM": return "Unity primitive meshes (cube, cylinder, sphere...) drawn as props";
                case "SHADER": return "shaders outside the one-look whitelist";
                case "SOURCE": return "assets from stylised packs (Quaternius, Kenney, PSX, LowPoly)";
                case "VC": return "vertex-colour-only surfaces on non-merged meshes (stylised low-poly look)";
            }
            return rule;
        }

        static bool Allowed(string shader) => AllowedShaders.Contains(shader) || shader.StartsWith("Hidden/ZS") || shader.StartsWith("DV/");

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (int i = 0; t && i < 6; i++, t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string Category(Renderer r, string path)
        {
            string p = path.ToLowerInvariant();
            if (r.GetComponentInParent<Camera>() || p.Contains("viewmodel") || p.Contains("fp_") || p.Contains("arms")) return "viewmodel";
            if (r is SkinnedMeshRenderer || p.Contains("zombie")) return "character";
            if (p.Contains("tree_") || p.Contains("shrub_") || p.Contains("vegetation") || p.Contains("hedge")) return "vegetation";
            if (r.GetComponentInParent<Vehicle>()) return "vehicle";
            return "world";
        }

        static bool Exempt(string s)
        {
            // whole words: split camel case ("CarPanel" -> car, panel), separators and digits
            foreach (var w in System.Text.RegularExpressions.Regex.Split(s ?? "", @"(?<=[a-z])(?=[A-Z])|[^A-Za-z]+"))
                if (w.Length > 1 && FlatExempt.Contains(w.ToLowerInvariant())) return true;
            return false;
        }

        /// <summary>The object family a finding belongs to: the top-level group and the object's name without numbers.</summary>
        static string Family(string path)
        {
            var parts = (path ?? "").Split(new[] { " [" }, StringSplitOptions.None)[0].Split('/');
            string Strip(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"[ _]?\(?[0-9]+\)?", "").Trim('_', ' ');
            string top = parts.Length > 2 ? parts[1] : parts[0];
            string obj = parts.Length > 1 ? parts[parts.Length - 2] : parts[0];
            return Strip(top) + " / " + Strip(obj);
        }

        // ------------------------------------------------------------------ meshes
        static void CheckMesh(Renderer r, Mesh mesh, string path, string cat)
        {
            string mp = AssetDatabase.GetAssetPath(mesh);
            if (mp == "Library/unity default resources" && PrimitiveNames.Contains(mesh.name))
            {
                var b = r.bounds.size;
                // a primitive under 30 cm (a gear-lever knob, a dial face) is a warning; a primitive prop is an error
                bool tiny = Mathf.Max(b.x, Mathf.Max(b.y, b.z)) < 0.3f;
                if (!Exempt(path)) Add(tiny ? Sev.Warn : Sev.Error, "PRIM", path, $"Unity {mesh.name} as a visible prop, {b.x:0.00} x {b.y:0.00} x {b.z:0.00} m", b.magnitude);
            }
            string src = (mp + "|" + path).ToLowerInvariant();
            foreach (var k in BannedSources)
                if (src.Contains(k)) { Add(Sev.Error, "SOURCE", path, $"mesh '{mesh.name}' from a stylised pack ({mp})"); break; }
        }

        /// <summary>World-space area (m2) of one submesh, by the renderer's matrix; bounds-based when not readable.</summary>
        static float SubmeshArea(Renderer r, Mesh mesh, int sub, out bool exact)
        {
            exact = false;
            var m = r.transform.localToWorldMatrix;
            if (r is SkinnedMeshRenderer || !mesh.isReadable)
            {
                var b = r.bounds.size;
                float total = (b.x * b.y + b.y * b.z + b.x * b.z);   // half the box surface: what can be seen
                return mesh.subMeshCount > 1 ? total / mesh.subMeshCount : total;
            }
            exact = true;
            var v = mesh.vertices;
            var idx = mesh.GetTriangles(sub);
            float area = 0f;
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                var a = m.MultiplyPoint3x4(v[idx[t]]); var b = m.MultiplyPoint3x4(v[idx[t + 1]]); var c = m.MultiplyPoint3x4(v[idx[t + 2]]);
                area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            }
            return area;
        }

        // ------------------------------------------------------------------ materials on renderers
        static void CheckRendererMaterial(Renderer r, Mesh mesh, int sub, Material m, string path, string cat)
        {
            string sh = m.shader ? m.shader.name : "<none>";
            string mpath = AssetDatabase.GetAssetPath(m);
            string where = $"{path} [{m.name}]";
            string names = m.name + "|" + path + "|" + mpath;   // original case: Exempt splits camel case into words
            string lower = names.ToLowerInvariant();

            foreach (var k in BannedSources)
                if (lower.Contains(k)) { Add(Sev.Error, "SOURCE", where, $"material from a stylised pack ({mpath})"); break; }

            if (sh == "Hidden/InternalErrorShader" || !m.shader || !m.shader.isSupported)
            { Add(Sev.Error, "SHADER", where, $"broken shader '{sh}' (draws pink)"); return; }
            var size = r.bounds.size;
            float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            if (!Allowed(sh))
            {
                if (SmallOnlyShaders.Contains(sh))
                {
                    if (extent > 1.0f && !Exempt(names) && !IsEmissive(m))
                        Add(Sev.Warn, "SHADER", where, $"'{sh}' on a {extent:0.0} m {cat} object (one look: ZS/Toon or URP Lit)", extent);
                }
                else Add(sh.StartsWith("Standard") || sh.StartsWith("Legacy") || sh.StartsWith("Autodesk") ? Sev.Error : Sev.Warn,
                         "SHADER", where, $"'{sh}' is not in the one-look whitelist", extent);
            }

            // ---- textures and flat colour
            bool vc = m.HasProperty("_UseVertexColor") && m.GetFloat("_UseVertexColor") > 0.5f;
            bool merged = vc && m.HasProperty("_HasDetail") && m.GetFloat("_HasDetail") > 0.5f;
            Texture albedo = MainTex(m);
            bool normal = HasNormal(m);
            bool layer = m.HasProperty("_DetailLayer") && m.GetFloat("_DetailLayer") >= 0f && m.HasProperty("_HasDetail") && m.GetFloat("_HasDetail") > 0.5f;
            bool emissive = IsEmissive(m);
            bool exempt = Exempt(names) || emissive;

            if (merged && mesh.isReadable)
            {
                // merged town meshes: per triangle, vertex alpha < 0.97 picks a photo surface layer, else flat colour
                var cols = mesh.colors;
                if (cols.Length == mesh.vertexCount)
                {
                    var mtx = r.transform.localToWorldMatrix;
                    var v = mesh.vertices;
                    var idx = mesh.GetTriangles(sub);
                    var flatBy = new Dictionary<string, float>();
                    for (int t = 0; t + 2 < idx.Length; t += 3)
                    {
                        var col = cols[idx[t]];
                        if (col.a < 0.97f) continue;
                        var a = mtx.MultiplyPoint3x4(v[idx[t]]); var b = mtx.MultiplyPoint3x4(v[idx[t + 1]]); var c = mtx.MultiplyPoint3x4(v[idx[t + 2]]);
                        float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                        string key = ((Color32)col.gamma).ToString();
                        flatBy[key] = flatBy.TryGetValue(key, out var x) ? x + area : area;
                    }
                    foreach (var kv in flatBy)
                    {
                        if (kv.Value < FlatWarnArea || exempt) continue;
                        Add(kv.Value >= FlatErrorArea ? Sev.Error : Sev.Warn, "FLAT", where, $"{kv.Value:0} m2 of merged surface in flat colour {kv.Key} (no surface layer)", kv.Value);
                    }
                }
            }
            else if (!albedo && !normal && !layer && sh != "ZS/SkyBlend" && sh != "ZS/Grass" && !sh.Contains("Particles"))
            {
                float area = SubmeshArea(r, mesh, sub, out bool exact);
                if (!exempt && area >= FlatWarnArea)
                    Add(area >= FlatErrorArea ? Sev.Error : Sev.Warn, "FLAT", where, $"{area:0.0} m2{(exact ? "" : " (est.)")} in flat colour {(Color32)BaseColor(m)}, no albedo or normal map ({sh})", area);
                if (vc && !merged && cat != "character" && !exempt)
                    Add(cat == "vegetation" ? Sev.Error : Sev.Warn, "VC", where, $"vertex-colour-only surface ({mesh.vertexCount} verts): stylised low-poly look", area);
            }

            CheckValues(m, where, albedo, exempt, merged || layer);

            // ---- texel density (UV-mapped textures only; the triplanar layers are sized in DetailTextures). Only the
            // nearest level of a LOD group: the far levels are seen from 30 m and more, where low density is right.
            if (albedo && !(r is SkinnedMeshRenderer && cat == "viewmodel") && !FarLod(r))
            {
                float metric = UvMetric(mesh, sub);
                if (metric > 0f)
                {
                    var ls = r.transform.lossyScale;
                    var s3 = new[] { Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z) }.OrderByDescending(x => x).ToArray();
                    var st = m.HasProperty("_BaseMap_ST") ? m.GetVector("_BaseMap_ST") : new Vector4(1, 1, 0, 0);
                    float density = Mathf.Sqrt(albedo.width * albedo.height * Mathf.Abs(st.x * st.y) / (metric * s3[0] * s3[1]));
                    float low = cat == "viewmodel" ? 1024f : TexelLowWarn;
                    if (extent > 0.6f && !exempt)
                    {
                        if (density < TexelLowError && cat != "viewmodel") Add(Sev.Error, "TEXEL", where, $"{density:0} px/m (target {TexelWorld}): blurry from a step away; {albedo.width}x{albedo.height}", extent);
                        else if (density < low) Add(Sev.Warn, "TEXEL", where, $"{density:0} px/m (target {(cat == "viewmodel" ? 2048 : TexelWorld)}); {albedo.width}x{albedo.height}", extent);
                        else if (density > TexelHighWarn && cat == "world") Add(Sev.Warn, "TEXEL", where, $"{density:0} px/m: wasted texture memory on a world object; {albedo.width}x{albedo.height}", extent);
                    }
                }
            }
        }

        /// <summary>True for a renderer that only draws in a LOD group's second level or beyond.</summary>
        static bool FarLod(Renderer r)
        {
            var g = r.GetComponentInParent<LODGroup>();
            if (!g) return false;
            var lods = g.GetLODs();
            return lods.Length > 1 && System.Array.IndexOf(lods[0].renderers, r) < 0;
        }

        /// <summary>world area per unit UV area for a submesh (cached per mesh and submesh); 0 when unknown.</summary>
        static float UvMetric(Mesh mesh, int sub)
        {
            var key = (mesh, sub);
            if (meshArea.TryGetValue(key, out var a)) return a.y > 1e-8f ? a.x / a.y : 0f;
            Vector2 res = Vector2.zero;
            if (mesh.isReadable && mesh.uv != null && mesh.uv.Length == mesh.vertexCount)
            {
                var v = mesh.vertices; var uv = mesh.uv; var idx = mesh.GetTriangles(sub);
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    res.x += Vector3.Cross(v[idx[t + 1]] - v[idx[t]], v[idx[t + 2]] - v[idx[t]]).magnitude * 0.5f;
                    var e1 = uv[idx[t + 1]] - uv[idx[t]]; var e2 = uv[idx[t + 2]] - uv[idx[t]];
                    res.y += Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5f;
                }
            }
            else
            {
                float m = mesh.GetUVDistributionMetric(0);
                if (m > 0f && !float.IsInfinity(m)) res = new Vector2(m, 1f);
            }
            meshArea[key] = res;
            return res.y > 1e-8f ? res.x / res.y : 0f;
        }

        static Texture MainTex(Material m)
        {
            foreach (var p in new[] { "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_LeafMap", "_BarkMap" })
                if (m.HasProperty(p) && m.GetTexture(p) is Texture t && t && t.name != "UnityWhite" && t.width > 4) return t;
            return null;
        }

        static bool HasNormal(Material m)
        {
            foreach (var p in new[] { "_BumpMap", "_NormalMap", "_DetailNormalArray" })
                if (m.HasProperty(p) && m.GetTexture(p))
                {
                    if (p == "_BumpMap" && m.HasProperty("_HasBumpMap") && m.shader.name == "ZS/Toon" && m.GetFloat("_HasBumpMap") < 0.5f) continue;
                    if (p == "_DetailNormalArray" && !(m.HasProperty("_DetailLayer") && m.GetFloat("_DetailLayer") >= 0f)) continue;
                    return true;
                }
            return false;
        }

        static bool IsEmissive(Material m)
        {
            if (m.HasProperty("_Emission") && m.GetFloat("_Emission") > 0.01f) return true;
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > 0.05f) return true;
            return false;
        }

        static Color BaseColor(Material m) =>
            m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;

        static float Lum(Color linear) => linear.r * 0.2126f + linear.g * 0.7152f + linear.b * 0.0722f;

        // ------------------------------------------------------------------ albedo, metallic, smoothness
        static void CheckValues(Material m, string where, Texture albedo, bool exempt, bool layered)
        {
            string sh = m.shader ? m.shader.name : "";
            if (sh.Contains("Particles") || sh.StartsWith("UI") || sh.StartsWith("TextMesh") || sh.StartsWith("Sprites") || sh == "ZS/SkyBlend" || sh.Contains("Decal") || sh.Contains("HeightFog")) return;
            Color bc = BaseColor(m);
            bool vc = m.HasProperty("_UseVertexColor") && m.GetFloat("_UseVertexColor") > 0.5f;
            float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
            bool metalMask = m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap");
            // albedo: (texture mean) x base colour, linear. Vertex-coloured and layered surfaces are tinted per vertex.
            if (!vc && !exempt && !layered)
            {
                float lum = Lum(bc.linear) * (albedo ? TextureLum(albedo) : 1f);
                if (lum < AlbedoMinError || lum > AlbedoMaxError)
                    Add(Sev.Error, "ALBEDO", where, $"linear albedo {lum:0.000} (sRGB {Mathf.LinearToGammaSpace(lum) * 255f:0}) outside {AlbedoMinError}-{AlbedoMaxError}{(albedo ? " incl. texture " + albedo.name : "")}");
                else if (lum < AlbedoMinWarn || lum > AlbedoMaxWarn)
                    Add(Sev.Warn, "ALBEDO", where, $"linear albedo {lum:0.000} (sRGB {Mathf.LinearToGammaSpace(lum) * 255f:0}) outside sRGB 40-235{(albedo ? " incl. texture " + albedo.name : "")}");
                if (metal > 0.9f && !metalMask && lum < MetalAlbedoMin)
                    Add(Sev.Warn, "PBR", where, $"metal with linear albedo {lum:0.00} (metals reflect >= {MetalAlbedoMin}): reads as black plastic");
            }
            if (metal > 0.1f && metal < 0.9f && !metalMask)
                Add(Sev.Warn, "PBR", where, $"metallic {metal:0.00} without a mask (a surface is metal or not: 0 or 1)");
            float smooth = Smoothness(m);
            string lower = m.name.ToLowerInvariant();
            bool glossyOk = lower.Contains("glass") || lower.Contains("paint") || lower.Contains("chrome") || lower.Contains("wet") || lower.Contains("water") || lower.Contains("blood") || lower.Contains("eye") || lower.Contains("puddle") || lower.Contains("tile") || exempt;
            if (smooth > 0.82f && metal < 0.5f && !glossyOk)
                Add(Sev.Warn, "PBR", where, $"smoothness {smooth:0.00} on a dry dielectric: plastic look (dry world surfaces 0.1-0.6)");
        }

        static float Smoothness(Material m)
        {
            if (m.HasProperty("_Smoothness") && m.shader.name != "ZS/Toon") return m.GetFloat("_Smoothness");
            if (m.shader.name == "ZS/Toon")
            {
                float s = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : -1f;
                if (s >= 0f) return s;
                float spec = m.HasProperty("_SpecStrength") ? m.GetFloat("_SpecStrength") : 0f;
                return Mathf.Lerp(0.2f, 0.92f, spec);
            }
            return m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.5f;
        }

        /// <summary>Mean linear luminance of a texture (any import settings): blitted to 32x32 on the GPU and read back.</summary>
        static float TextureLum(Texture t)
        {
            if (texLum.TryGetValue(t, out var v)) return v;
            var rt = RenderTexture.GetTemporary(32, 32, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(32, 32, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(0, 0, 32, 32), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            double sum = 0; int n = 0;
            foreach (var c in tex.GetPixels())
            {
                if (c.a < 0.3f) continue;   // cut-out leaves: only the opaque part
                sum += Lum(c); n++;
            }
            Object.DestroyImmediate(tex);
            v = n > 0 ? (float)(sum / n) : 0.5f;
            texLum[t] = v;
            return v;
        }

        // ------------------------------------------------------------------ material assets the scene does not use
        static void CheckMaterialAsset(Material m, string ap)
        {
            string sh = m.shader ? m.shader.name : "<none>";
            string lower = (ap + "|" + m.name).ToLowerInvariant();
            if (lower.Contains("/ui/") || lower.Contains("/fonts/") || lower.Contains("textmesh")) return;
            foreach (var k in BannedSources)
                if (lower.Contains(k)) { Add(Sev.Warn, "SOURCE", ap, "material asset from a stylised pack (unused in the scene)"); break; }
            if (sh == "Hidden/InternalErrorShader") { Add(Sev.Warn, "SHADER", ap, "broken shader (unused in the scene)"); return; }
            if (!Allowed(sh) && !SmallOnlyShaders.Contains(sh)) Add(Sev.Warn, "SHADER", ap, $"'{sh}' not in the whitelist (unused in the scene)");
            bool exempt = Exempt(ap + "|" + m.name) || IsEmissive(m);
            bool layer = m.HasProperty("_DetailLayer") && m.GetFloat("_DetailLayer") >= 0f;
            int before = findings.Count;
            CheckValues(m, ap + " (asset)", MainTex(m), exempt, layer);
            // asset-only findings are advice: the scene check above is the gate
            for (int i = before; i < findings.Count; i++) { var f = findings[i]; if (f.sev == Sev.Error) { f.sev = Sev.Warn; findings[i] = f; } }
        }

        // ------------------------------------------------------------------ photo histograms (research P0-3)
        /// <summary>
        /// Value structure of every PNG in a folder: mean display luma, share of darks (&lt; 0.10, &lt; 0.15), mids
        /// (0.40-0.60), lights (&gt; 0.70, &gt; 0.85) and mean saturation. Writes values.txt next to the photos.
        /// Research P0-3 day targets: >= 8% below 0.15, >= 2% above 0.85, saturation 0.10-0.20; night >= 60% below 0.10.
        /// </summary>
        public static void Histograms(string dir)
        {
            if (!Directory.Exists(dir)) return;
            var sb = new StringBuilder();
            sb.AppendLine("photo                               mean   <0.10  <0.15  0.4-0.6  >0.70  >0.85   sat   verdict (P0-3)");
            foreach (var file in Directory.GetFiles(dir, "*.png").OrderBy(f => f))
            {
                var tex = new Texture2D(2, 2);
                if (!tex.LoadImage(File.ReadAllBytes(file))) { Object.DestroyImmediate(tex); continue; }
                var px = tex.GetPixels32();
                int step = Mathf.Max(1, px.Length / 200000);
                double sum = 0, sat = 0; int n = 0, d10 = 0, d15 = 0, mid = 0, l70 = 0, l85 = 0;
                for (int i = 0; i < px.Length; i += step)
                {
                    var c = px[i];
                    float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
                    float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    float mx = Mathf.Max(r, Mathf.Max(g, b)), mn = Mathf.Min(r, Mathf.Min(g, b));
                    sum += y; sat += mx > 1e-4f ? (mx - mn) / mx : 0f; n++;
                    if (y < 0.10f) d10++;
                    if (y < 0.15f) d15++;
                    if (y >= 0.40f && y <= 0.60f) mid++;
                    if (y > 0.70f) l70++;
                    if (y > 0.85f) l85++;
                }
                Object.DestroyImmediate(tex);
                if (n == 0) continue;
                string name = Path.GetFileNameWithoutExtension(file);
                bool night = name.Contains("night");
                float p15 = 100f * d15 / n, p85 = 100f * l85 / n, p10 = 100f * d10 / n, ms = (float)(sat / n);
                string verdict = night ? (p10 >= 60f ? "ok" : "night too light") :
                    (p15 >= 8f ? "" : "few darks; ") + (p85 >= 2f ? "" : "no lights; ") + (ms >= 0.10f && ms <= 0.20f ? "" : ms < 0.10f ? "grey; " : "saturated; ");
                if (!night && verdict == "") verdict = "ok";
                sb.AppendLine($"{name,-35} {sum / n,5:0.00}  {p10,5:0}% {p15,5:0}%  {100f * mid / n,6:0}%  {100f * l70 / n,4:0}%  {p85,4:0}%  {ms,5:0.00}   {verdict}");
            }
            File.WriteAllText(Path.Combine(dir, "values.txt"), sb.ToString());
            Debug.Log("[StyleAudit] photo values -> " + Path.Combine(dir, "values.txt"));
        }
    }
}
