using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 3 zombies stream: re-bakes only the zombie prefabs, controllers, traversal clips and gore materials (the
    /// same PrefabBaker.BakeZombies a full map build runs, at the same paths, so the scene's library keeps pointing at
    /// them), then measures where the drivable cars' windscreen blood would sit (Logs/rw3-car-blood.txt).
    /// Batch: -executeMethod ZS.EditorTools.ZombieRework3Probe.BatchBake
    /// </summary>
    public static class ZombieRework3Probe
    {
        public static void BatchBake()
        {
            try
            {
                var t0 = System.DateTime.Now;
                PrefabBaker.BakeZombies();
                AssetDatabase.SaveAssets();
                Debug.Log($"[RW3] zombies re-baked in {(System.DateTime.Now - t0).TotalSeconds:0} s");
                CarBlood();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>
        /// For every drivable car prefab: each windscreen blood anchor's distance from the driver's eye and from the
        /// nearest glass surface (the ray from the eye through the anchor, against the car's own meshes).
        /// </summary>
        [MenuItem("Zombie Survival/Zombies/Probe Car Blood Anchors", priority = 84)]
        public static void CarBlood()
        {
            var sb = new StringBuilder();
            foreach (var path in Directory.GetFiles(PrefabBaker.PrefabDir, "*.prefab", SearchOption.AllDirectories).OrderBy(p => p))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                if (!prefab || !prefab.GetComponent<VehicleDamage>()) continue;
                var go = (GameObject)Object.Instantiate(prefab);
                try
                {
                    go.transform.SetPositionAndRotation(new Vector3(0f, -500f, 0f), Quaternion.identity);
                    var dmg = go.GetComponent<VehicleDamage>();
                    var cockpit = go.GetComponentInChildren<Cockpit>(true);
                    Vector3 eye = cockpit && cockpit.eye ? cockpit.eye.position : go.transform.TransformPoint(new Vector3(0.35f, 1.2f, 0f));
                    var cam = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.ToLowerInvariant().Contains("eye") || t.name.ToLowerInvariant().Contains("seat"));
                    sb.AppendLine($"{Path.GetFileNameWithoutExtension(path)}: windscreen anchors {dmg.windscreen.Length}, front {dmg.front.Length}; eye ref {(cockpit ? "Cockpit" : "guess")} {go.transform.InverseTransformPoint(eye):0.00}{(cam ? $", '{cam.name}' at {go.transform.InverseTransformPoint(cam.position):0.00}" : "")}");
                    // the car's visible meshes as colliders, glass and body apart
                    var added = new System.Collections.Generic.List<MeshCollider>();
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!mf.sharedMesh) continue;
                        var mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        added.Add(mc);
                    }
                    Physics.SyncTransforms();
                    foreach (var a in dmg.windscreen)
                    {
                        if (!a) continue;
                        Vector3 p = a.position;
                        Vector3 d = (p - eye).normalized;
                        string first = "nothing";
                        var hits = Physics.RaycastAll(eye, d, 4f).OrderBy(h => h.distance).ToArray();
                        var sbh = new StringBuilder();
                        foreach (var h in hits.Take(4))
                        {
                            var r = h.collider.GetComponent<Renderer>();
                            string mat = r && r.sharedMaterial ? r.sharedMaterial.name : "-";
                            sbh.Append($" [{h.collider.name}/{mat} at {h.distance:0.00} m]");
                        }
                        if (hits.Length > 0) first = hits[0].collider.name;
                        sb.AppendLine($"  {a.name} local {go.transform.InverseTransformPoint(p):0.00}: {Vector3.Distance(eye, p):0.00} m from the eye; along the ray:{sbh}");
                    }
                    foreach (var mc in added) Object.DestroyImmediate(mc);
                }
                finally { Object.DestroyImmediate(go); }
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/rw3-car-blood.txt", sb.ToString());
            Debug.Log("[RW3] car blood anchors: Logs/rw3-car-blood.txt");
        }
    }
}
