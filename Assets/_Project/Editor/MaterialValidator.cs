using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The art bible's material checks (A8, remaster plan GL7) over the built scene: large surfaces in flat colour
    /// (merged ZS/Toon parts with no surface layer), base colours outside the albedo range (sRGB 40-235), metallic
    /// values that are neither 0 nor 1, and lit materials without a normal map. Writes Logs/material-validator.txt.
    /// Menu: Zombie Survival / Graphics / Validate Materials. Batch: -executeMethod ZS.EditorTools.MaterialValidator.Batch
    /// </summary>
    public static class MaterialValidator
    {
        [MenuItem("Zombie Survival/Graphics/Validate Materials")]
        public static void Run()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Prototype.unity")) EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
            var flat = new Dictionary<string, float>();       // part/material -> m2 of flat-colour surface
            float layeredArea = 0f, flatArea = 0f;
            var outOfRange = new HashSet<string>();
            var noNormal = new HashSet<string>();
            var halfMetal = new HashSet<string>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : null;
                if (!mesh) continue;
                var mats = r.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    var m = mats[s];
                    if (!m || !m.shader) continue;
                    string sh = m.shader.name;
                    if (sh == "ZS/Toon")
                    {
                        bool vc = m.GetFloat("_UseVertexColor") > 0.5f;
                        bool emissive = m.GetFloat("_Emission") > 0.01f;
                        if (!vc)
                        {
                            Color c = m.GetColor("_BaseColor");
                            if (!m.GetTexture("_BaseMap") && !emissive && OutOfRange(c)) outOfRange.Add($"{m.name} {(Color32)c}");
                            continue;
                        }
                        if (!mesh.isReadable) continue;
                        var cols = mesh.colors; var verts = mesh.vertices;
                        if (cols.Length != verts.Length) continue;
                        var idx = mesh.GetTriangles(s);
                        var scale = r.transform.lossyScale;
                        for (int t = 0; t + 2 < idx.Length; t += 3)
                        {
                            var a = Vector3.Scale(verts[idx[t]], scale); var b = Vector3.Scale(verts[idx[t + 1]], scale); var c = Vector3.Scale(verts[idx[t + 2]], scale);
                            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                            var col = cols[idx[t]];
                            if (col.a < 0.97f) { layeredArea += area; continue; }
                            flatArea += area;
                            if (emissive) continue;
                            string key = $"{r.transform.parent?.parent?.name}/{r.name} ({(Color32)col.gamma})";
                            flat[key] = flat.TryGetValue(key, out var v) ? v + area : area;
                        }
                    }
                    else if (sh == "Universal Render Pipeline/Lit")
                    {
                        if (!m.GetTexture("_BumpMap")) noNormal.Add(m.name);
                        float metal = m.GetFloat("_Metallic");
                        if (metal > 0.1f && metal < 0.9f && !m.GetTexture("_MetallicGlossMap")) halfMetal.Add($"{m.name} metallic {metal:0.00}");
                        if (!m.GetTexture("_BaseMap") && OutOfRange(m.GetColor("_BaseColor"))) outOfRange.Add($"{m.name} {(Color32)m.GetColor("_BaseColor")}");
                    }
                }
            }
            var sb = new StringBuilder();
            sb.AppendLine($"merged ZS/Toon surfaces: {layeredArea:N0} m2 with a surface layer, {flatArea:N0} m2 in flat colour ({100f * flatArea / Mathf.Max(1f, layeredArea + flatArea):0.0}%)");
            sb.AppendLine("largest flat-colour parts (art bible: no large surface without texture):");
            foreach (var kv in flat.OrderByDescending(k => k.Value).Take(40)) sb.AppendLine($"  {kv.Value,9:N0} m2  {kv.Key}");
            sb.AppendLine($"base colours outside sRGB 40-235 ({outOfRange.Count}):");
            foreach (var s in outOfRange.Take(60)) sb.AppendLine("  " + s);
            sb.AppendLine($"URP/Lit materials without a normal map ({noNormal.Count}):");
            foreach (var s in noNormal.Take(60)) sb.AppendLine("  " + s);
            sb.AppendLine($"metallic between 0.1 and 0.9 without a mask ({halfMetal.Count}):");
            foreach (var s in halfMetal.Take(40)) sb.AppendLine("  " + s);
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/material-validator.txt", sb.ToString());
            Debug.Log("[Validator] " + sb);
        }

        static bool OutOfRange(Color c)
        {
            var g = c;   // material colours are authored in sRGB
            float max = Mathf.Max(g.r, Mathf.Max(g.g, g.b)), min = Mathf.Min(g.r, Mathf.Min(g.g, g.b));
            return max > 235f / 255f || max < 40f / 255f && min < 40f / 255f;
        }

        public static void Batch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
