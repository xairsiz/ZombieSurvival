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
    /// Counts what the camera at the street spawn actually has to draw (inside the view, not culled by distance),
    /// grouped by prefab and part, so a frame-rate drop can be traced to the objects that caused it.
    /// Menu: Zombie Survival → Performance → Render Census. Batch: -executeMethod ZS.EditorTools.PerfCensus.Batch
    /// Writes Logs/render-census.txt.
    /// </summary>
    public static class PerfCensus
    {
        class Row { public int drawn, inSphere, noLod, shadows, transparent, materials; public long tris; }

        [MenuItem("Zombie Survival/Performance/Render Census")]
        public static void Run()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Prototype.unity")) scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Prototype.unity");
            var gm = Object.FindFirstObjectByType<GameManager>();
            Transform spawn = gm && gm.spawnPoints != null && gm.spawnPoints.Length > 1 ? gm.spawnPoints[1] : gm ? gm.firstSpawn : null;
            if (!spawn) { Debug.LogError("[Census] no spawn point"); return; }
            var playerCam = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(c => c.CompareTag("MainCamera")) ?? Object.FindFirstObjectByType<Camera>();
            float fov = playerCam ? playerCam.fieldOfView : 70f, far = playerCam ? playerCam.farClipPlane : 175f;

            var go = new GameObject("CensusCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.farClipPlane = far; cam.nearClipPlane = 0.05f; cam.aspect = 16f / 9f;
            go.transform.position = spawn.position + Vector3.up * 1.66f;
            go.transform.rotation = Quaternion.Euler(0f, spawn.eulerAngles.y, 0f);
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            Vector3 eye = go.transform.position;
            float halfTan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);

            // which renderers a LOD group culls at their distance from the eye
            var culledByLod = new HashSet<Renderer>();
            var hasLod = new HashSet<Renderer>();
            foreach (var lg in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                var lods = lg.GetLODs();
                if (lods.Length == 0) continue;
                Vector3 c = lg.transform.TransformPoint(lg.localReferencePoint);
                float scale = Mathf.Max(Mathf.Abs(lg.transform.lossyScale.x), Mathf.Abs(lg.transform.lossyScale.y), Mathf.Abs(lg.transform.lossyScale.z));
                float rel = lg.size * scale / (2f * Mathf.Max(0.01f, Vector3.Distance(eye, c)) * halfTan) * QualitySettings.lodBias;
                bool culled = rel < lods[lods.Length - 1].screenRelativeTransitionHeight;
                foreach (var l in lods) foreach (var r in l.renderers) if (r) { hasLod.Add(r); if (culled) culledByLod.Add(r); }
            }

            var rows = new Dictionary<string, Row>();
            int total = 0, drawnTotal = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer) continue;
                total++;
                if ((r.bounds.ClosestPoint(eye) - eye).sqrMagnitude > far * far) continue;
                string key = Key(r);
                if (!rows.TryGetValue(key, out var row)) rows[key] = row = new Row();
                row.inSphere++;
                if (!GeometryUtility.TestPlanesAABB(planes, r.bounds) || culledByLod.Contains(r)) continue;
                drawnTotal++;
                row.drawn++;
                if (!hasLod.Contains(r)) row.noLod++;
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) row.shadows++;
                row.materials += r.sharedMaterials.Length;
                if (r.sharedMaterials.Any(m => m && m.renderQueue >= 3000)) row.transparent++;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) row.tris += mf.sharedMesh.triangles.Length / 3;
            }
            Object.DestroyImmediate(go);

            var sb = new StringBuilder();
            sb.AppendLine($"spawn view at {spawn.position} yaw {spawn.eulerAngles.y:0}, fov {fov:0}, far {far:0} m, lodBias {QualitySettings.lodBias}");
            sb.AppendLine($"renderers in scene {total}; drawn in this view {drawnTotal} (material slots {rows.Values.Sum(x => x.materials)}, triangles {rows.Values.Sum(x => x.tris):N0})");
            sb.AppendLine();
            sb.AppendLine($"{"prefab / part",-58} {"drawn",6} {"noLOD",6} {"shadow",6} {"transp",6} {"mats",6} {"tris",9}");
            foreach (var kv in rows.OrderByDescending(k => k.Value.materials).Take(60))
                sb.AppendLine($"{kv.Key,-58} {kv.Value.drawn,6} {kv.Value.noLod,6} {kv.Value.shadows,6} {kv.Value.transparent,6} {kv.Value.materials,6} {kv.Value.tris,9:N0}");
            // by prefab only
            sb.AppendLine();
            sb.AppendLine("by prefab:");
            foreach (var g in rows.GroupBy(k => k.Key.Split('/')[0]).Select(g => (g.Key, drawn: g.Sum(x => x.Value.drawn), mats: g.Sum(x => x.Value.materials), noLod: g.Sum(x => x.Value.noLod))).OrderByDescending(x => x.mats).Take(30))
                sb.AppendLine($"  {g.Key,-40} drawn {g.drawn,5}  material slots {g.mats,5}  without LOD {g.noLod,5}");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/render-census.txt", sb.ToString());
            Debug.Log("[Census] " + sb);
        }

        static string Key(Renderer r)
        {
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            string prefab;
            if (root)
            {
                var src = PrefabUtility.GetCorrespondingObjectFromSource(root);
                prefab = src ? src.name : root.name;
            }
            else
            {
                var t = r.transform; while (t.parent && t.parent.parent) t = t.parent;
                prefab = "(scene) " + t.name;
            }
            prefab = System.Text.RegularExpressions.Regex.Replace(prefab, @"[_ ]?\d+$", "");
            string part = System.Text.RegularExpressions.Regex.Replace(r.gameObject.name, @"[_ ]?\(?\d+\)?$", "");
            return prefab + "/" + part;
        }

        public static void Batch()
        {
            Run();
            Houses();
            EditorApplication.Exit(0);
        }

        /// <summary>Triangles and draw pieces per building prefab, appended to Logs/render-census.txt.</summary>
        [MenuItem("Zombie Survival/Performance/Building Triangle Counts")]
        public static void Houses()
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine("building prefabs: renderers / triangles in renderers outside 'Furniture' (shell) / furniture triangles");
            foreach (var path in Directory.GetFiles("Assets/_Project/Prefabs/Buildings", "*.prefab", SearchOption.AllDirectories).OrderBy(p => p))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                if (!go) continue;
                int shellR = 0; long shellT = 0, furnT = 0, shellV = 0;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh) continue;
                    bool furniture = false;
                    for (var t = mf.transform; t; t = t.parent) if (t.name == "Furniture") { furniture = true; break; }
                    long tris = 0; for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += mf.sharedMesh.GetIndexCount(s) / 3;
                    if (furniture) furnT += tris; else { shellR++; shellT += tris; shellV += mf.sharedMesh.vertexCount; }
                }
                sb.AppendLine($"  {Path.GetFileNameWithoutExtension(path),-34} shell renderers {shellR,3}  shell tris {shellT,7:N0}  verts {shellV,7:N0}  furniture tris {furnT,7:N0}");
            }
            File.AppendAllText("Logs/render-census.txt", sb.ToString());
            Debug.Log("[Census] " + sb);
        }
    }
}
