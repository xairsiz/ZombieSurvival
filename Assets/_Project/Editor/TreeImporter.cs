using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Real-sized UK trees (fourth playtest: "make the trees bigger and proper", ticket MAP002). The models come from
    /// Tools/Blender/tree_gen.py: oak, sycamore, ash, birch, Norway spruce and Scots pine, 9-17 m tall, three LODs each,
    /// vertex coloured, with "foliage normals" that point out of the whole crown so the toon light wraps it as one soft
    /// shape. Source FBX files: SourceAssets/Trees, copied to Assets/_Project/Art/Trees.
    ///
    /// Each prefab: the three LOD meshes under one LODGroup, a capsule round the trunk (leaves never block the player,
    /// bullets or the camera), no static batching (900 trees x 5k vertices would be ~200 MB of batched copies; the
    /// SRP batcher draws them cheaply as they are).
    /// </summary>
    public static class TreeImporter
    {
        const string SourceDir = "SourceAssets/Trees";
        const string ArtDir = "Assets/_Project/Art/Trees";

        /// <summary>Placement list for each species (MorristonBuilder picks from these by area).</summary>
        public static string ListFor(string name)
        {
            if (name.StartsWith("Shrub_")) return name.Contains("Gorse") ? "gorse" : "shrub";
            if (name.Contains("Spruce")) return "spruce";
            if (name.Contains("Pine")) return "scotsPine";
            if (name.Contains("Autumn")) return "autumn";
            if (name.Contains("Birch")) return "birch";
            return "broadleaf";
        }

        public static bool Available => Directory.Exists(SourceDir) && Directory.GetFiles(SourceDir, "Tree_*.fbx").Length > 0;

        static IEnumerable<string> Sources()
        {
            foreach (var f in Directory.GetFiles(SourceDir, "Tree_*.fbx")) yield return f;
            foreach (var f in Directory.GetFiles(SourceDir, "Shrub_*.fbx")) yield return f;
        }

        /// <summary>Imports every tree and bakes its prefab; report(name, prefab, list) registers it with the map builder.</summary>
        public static int BuildAll(string prefabDir, string genDir, System.Action<string, GameObject, string> report)
        {
            if (!Available) return 0;
            PrototypeBuilder.EnsureFolder(ArtDir);
            var near = new Material(MaterialLibrary.VertexColorToon(0.5f)) { name = "TreeVC_Near" };
            var far = new Material(MaterialLibrary.VertexColorToon(0f)) { name = "TreeVC_Far" };
            // no rim light: the shader adds it on top of the colour, and on dark foliage whose normals face sideways it
            // turned whole spruce mats grey (first in-game photo)
            near.SetFloat(MaterialLibrary.RimId, 0f);
            far.SetFloat(MaterialLibrary.RimId, 0f);
            near = SaveMaterial(near, genDir);
            far = SaveMaterial(far, genDir);

            int count = 0;
            foreach (var src in Sources())
            {
                string name = Path.GetFileNameWithoutExtension(src);
                string asset = $"{ArtDir}/{name}.fbx";
                // always refresh the copy: the generator is re-run when the trees are retuned
                if (!File.Exists(asset) || File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(asset))
                {
                    File.Copy(src, asset, true);
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                Configure(asset);
                var prefab = Bake(name, asset, near, far, prefabDir, genDir);
                if (!prefab) continue;
                report(name, prefab, ListFor(name));
                count++;
            }
            Debug.Log($"[Trees] {count} tree and shrub prefabs");
            return count;
        }

        static Material SaveMaterial(Material m, string genDir)
        {
            PrototypeBuilder.EnsureFolder(genDir + "/Materials");
            string path = $"{genDir}/Materials/{m.name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!old) { AssetDatabase.CreateAsset(m, path); return m; }
            old.shader = m.shader;
            old.CopyPropertiesFromMaterial(m);
            EditorUtility.SetDirty(old);
            return old;
        }

        static void Configure(string asset)
        {
            var mi = AssetImporter.GetAtPath(asset) as ModelImporter;
            if (!mi) return;
            bool dirty = false;
            void Set<T>(T now, T want, System.Action<T> apply) { if (!EqualityComparer<T>.Default.Equals(now, want)) { apply(want); dirty = true; } }
            Set(mi.importNormals, ModelImporterNormals.Import, v => mi.importNormals = v);       // keep the foliage normals
            Set(mi.materialImportMode, ModelImporterMaterialImportMode.None, v => mi.materialImportMode = v);
            Set(mi.importAnimation, false, v => mi.importAnimation = v);
            Set(mi.importBlendShapes, false, v => mi.importBlendShapes = v);
            Set(mi.isReadable, true, v => mi.isReadable = v);
            Set(mi.meshCompression, ModelImporterMeshCompression.Off, v => mi.meshCompression = v);
            Set(mi.useFileScale, true, v => mi.useFileScale = v);
            Set(mi.globalScale, 1f, v => mi.globalScale = v);
            if (dirty) mi.SaveAndReimport();
        }

        static GameObject Bake(string name, string asset, Material near, Material far, string prefabDir, string genDir)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
            if (!src) { Debug.LogWarning("[Trees] could not load " + asset); return null; }
            var lodMeshes = new Mesh[3];
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
                for (int l = 0; l < 3; l++)
                    if (mf.name.EndsWith("_LOD" + l)) lodMeshes[l] = Linearised(mf.sharedMesh, $"{name}_LOD{l}", mf.transform);
            if (!lodMeshes[0] || !lodMeshes[1] || !lodMeshes[2]) { Debug.LogWarning($"[Trees] {name}: missing an LOD"); return null; }
            var b = lodMeshes[0].bounds;
            Debug.Log($"[Trees] {name}: {b.size.y:0.0} m tall, crown {b.size.x:0.0} x {b.size.z:0.0} m, base {b.min.y:0.00}, {lodMeshes[0].triangles.Length / 3}/{lodMeshes[1].triangles.Length / 3}/{lodMeshes[2].triangles.Length / 3} tris");

            bool shrub = name.StartsWith("Shrub_");
            var root = new GameObject(name);
            var renderers = new Renderer[3];
            for (int l = 0; l < 3; l++)
            {
                var go = new GameObject($"{name}_LOD{l}");
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = lodMeshes[l];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = l < 2 ? near : far;
                // the crowns are big: their shadows are what make a park read as a park. A shrub's shadow only
                // matters up close.
                // The far tree level starts at about 75 m and shadows stop at 90 m: its shadow is never worth drawing
                // (research M2: no tree shadows far out).
                bool casts = shrub ? l == 0 : l < 2;
                mr.shadowCastingMode = casts ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[l] = mr;
            }
            // switch points for an 11 m tree at 60 deg FOV: LOD1 from ~30 m, LOD2 from ~75 m, gone beyond ~450 m
            var group = root.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            // a 1.6 m shrub: LOD1 from ~10 m, LOD2 from ~25 m, gone beyond ~80 m (as the old bushes)
            group.SetLODs(shrub
                ? new[] { new LOD(0.14f, new[] { renderers[0] }), new LOD(0.055f, new[] { renderers[1] }), new LOD(0.015f, new[] { renderers[2] }) }
                : new[] { new LOD(0.3f, new[] { renderers[0] }), new LOD(0.12f, new[] { renderers[1] }), new LOD(0.02f, new[] { renderers[2] }) });
            group.RecalculateBounds();
            if (shrub)
            {
                // you push through a shrub: no collider at all
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.OccludeeStatic);
                return PrefabBaker.Save(root, $"{prefabDir}/Trees/{name}.prefab", false);
            }

            // the trunk: radius measured between 1 and 2 m up (above the root flare)
            var verts = lodMeshes[0].vertices;
            float radius = 0f;
            foreach (var v in verts)
                if (v.y > 1f && v.y < 2f && new Vector2(v.x, v.z).magnitude < 1.2f) radius = Mathf.Max(radius, new Vector2(v.x, v.z).magnitude);
            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = Mathf.Clamp(radius, 0.18f, 0.7f);
            cap.height = 4.5f;
            cap.center = new Vector3(0f, 2.0f, 0f);

            // trees are not occluders (you see between leaves) and are not static batched (see the class comment)
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.OccludeeStatic);
            return PrefabBaker.Save(root, $"{prefabDir}/Trees/{name}.prefab", false);
        }

        /// <summary>
        /// A copy of the imported mesh in the tree's own space with the vertex colours turned linear: the toon shader
        /// reads vertex colours as linear (as the combined props and characters write them), the FBX stores sRGB.
        /// </summary>
        static Mesh Linearised(Mesh m, string name, Transform part)
        {
            // the imported asset sits at the origin, so its world matrix is the part's full transform in tree space
            var toRoot = part.localToWorldMatrix;
            var nM = toRoot.inverse.transpose;
            var v = m.vertices; var n = m.normals; var c = m.colors;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = toRoot.MultiplyPoint3x4(v[i]);
                if (i < n.Length) n[i] = nM.MultiplyVector(n[i]).normalized;
                if (i < c.Length) { var lin = c[i].linear; lin.a = 1f; c[i] = lin; }
            }
            var mesh = new Mesh { name = name };
            if (v.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            if (n.Length == v.Length) mesh.SetNormals(n); else mesh.RecalculateNormals();
            if (c.Length == v.Length) mesh.SetColors(c);
            mesh.subMeshCount = 1;
            var tris = new List<int>();
            for (int s = 0; s < m.subMeshCount; s++) tris.AddRange(m.GetTriangles(s));
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
