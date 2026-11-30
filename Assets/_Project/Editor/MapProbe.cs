using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools
{
    /// <summary>
    /// Map diagnostics (MAP006, fifth playtest: "the car goes under the road"). Finds every place where the road
    /// surface stands well above the ground beside it (a car can drop off there), lists the worst, reports the terrain
    /// paint at each, and renders them from above and from the road.
    /// Batch: -executeMethod ZS.EditorTools.MapProbe.BatchRoadEdges  (writes Logs/map-probe.txt and Logs/Shots/mapprobe_*.png)
    /// </summary>
    public static class MapProbe
    {
        public static void BatchRoadEdges()
        {
            try { RoadEdges(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static readonly string[] LayerNames = { "Grass", "Dirt", "Pavement", "Rubble", "Lawn" };

        static string Paint(Terrain t, Vector3 w)
        {
            var d = t.terrainData;
            Vector3 local = w - t.transform.position;
            int x = Mathf.Clamp((int)(local.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
            int z = Mathf.Clamp((int)(local.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
            var a = d.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int i = 1; i < a.GetLength(2); i++) if (a[0, 0, i] > a[0, 0, best]) best = i;
            return $"{(best < LayerNames.Length ? LayerNames[best] : best.ToString())} {a[0, 0, best]:0.00}";
        }

        public static void RoadEdges()
        {
            EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
            var terrain = Object.FindFirstObjectByType<Terrain>();
            var roads = GameObject.Find("Roads");
            var sb = new StringBuilder();
            if (!terrain || !roads) { Debug.LogError("[MapProbe] no terrain or no Roads object"); return; }
            float Ground(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

            // every road vertex standing more than a metre over the ground under it
            var hits = new List<(float drop, Vector3 at, string road)>();
            int checkedVerts = 0;
            foreach (var mf in roads.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (!m || !m.isReadable) continue;
                var tr = mf.transform;
                foreach (var v in m.vertices)
                {
                    var w = tr.TransformPoint(v);
                    checkedVerts++;
                    float drop = w.y - Ground(w);
                    if (drop > 1f) hits.Add((drop, w, mf.name));
                }
            }
            // one entry per 20 m cell, the worst in it
            var worst = hits.GroupBy(h => (Mathf.FloorToInt(h.at.x / 20f), Mathf.FloorToInt(h.at.z / 20f)))
                            .Select(g => g.OrderByDescending(h => h.drop).First())
                            .OrderByDescending(h => h.drop).ToList();
            sb.AppendLine($"road vertices checked: {checkedVerts}; over the ground by more than 1 m: {hits.Count} in {worst.Count} places (20 m cells)");
            foreach (var h in worst.Take(40))
                sb.AppendLine($"  drop {h.drop:0.0} m at ({h.at.x:0}, {h.at.y:0.0}, {h.at.z:0}) on {h.road}; ground paint {Paint(terrain, h.at)}");

            // how much of the map is painted mostly pavement, and where the big flat grey areas are
            var d = terrain.terrainData;
            var all = d.GetAlphamaps(0, 0, d.alphamapWidth, d.alphamapHeight);
            int pave = 0, cells = 0;
            var paveCells = new List<Vector2Int>();
            for (int z = 0; z < d.alphamapHeight; z += 4)
            for (int x = 0; x < d.alphamapWidth; x += 4)
            {
                cells++;
                if (all[z, x, 2] > 0.6f) { pave++; paveCells.Add(new Vector2Int(x, z)); }
            }
            sb.AppendLine($"terrain mostly pavement: {100f * pave / cells:0.0}% of the map");
            var big = paveCells.GroupBy(c => (c.x / 64, c.y / 64)).Where(g => g.Count() > 120).Select(g => g.Key).ToList();
            foreach (var (bx, bz) in big)
            {
                Vector3 w = terrain.transform.position + new Vector3((bx * 64 + 32) / (float)d.alphamapWidth * d.size.x, 0, (bz * 64 + 32) / (float)d.alphamapHeight * d.size.z);
                sb.AppendLine($"  large pavement area around ({w.x:0}, {w.z:0})");
            }

            // pictures of the four worst places: from above, and from the road at driver height
            string dir = "Logs/Shots";
            Directory.CreateDirectory(dir);
            for (int i = 0; i < Mathf.Min(4, worst.Count); i++)
            {
                var at = worst[i].at;
                Save(Render(at + Vector3.up * 150f, Vector3.down, Vector3.forward, 45f, 0f), $"{dir}/mapprobe_{i}_above.png");
                Vector3 from = at + new Vector3(14f, 0f, 14f);
                from.y = Mathf.Max(Ground(from), at.y) + 3f;
                Save(Render(from, (at - from).normalized, Vector3.up, 0f, 70f), $"{dir}/mapprobe_{i}_view.png");
            }
            File.WriteAllText("Logs/map-probe.txt", sb.ToString());
            Debug.Log("[MapProbe]\n" + sb);
        }

        static void Save(Texture2D t, string path) { File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t); }

        static Texture2D Render(Vector3 pos, Vector3 dir, Vector3 up, float orthoHalf, float fov)
        {
            var go = new GameObject("ProbeCam");
            var cam = go.AddComponent<Camera>();
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, up));
            cam.orthographic = fov <= 0f;
            cam.orthographicSize = orthoHalf;
            if (fov > 0f) cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.Skybox;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 2 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
            return tex;
        }
    }
}
