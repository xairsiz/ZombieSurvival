using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Real-sized UK trees and shrubs (MAP002), rebuilt for rework 2 (ART008, owner: "the models around still look like
    /// silly Unity polys ... follow ONE style"). The models come from Tools/Blender/tree_gen.py: the same skeletons as
    /// before (oak, sycamore, ash, birch, Norway spruce, Scots pine, 9-17 m; laurel, privet, hawthorn, rhododendron,
    /// gorse), now with photo bark (Poly Haven, UV-mapped in metres) and alpha-cut leaf cards from a photo leaf atlas
    /// (Tools/Blender/leaf_atlas.py from the ambientCG Leaf001 scan). Source FBX: SourceAssets/Rework2/art/Trees,
    /// copied to Assets/_Project/Art/Rework2/art/Trees. The old vertex-coloured models are retired (R12).
    ///
    /// Each prefab: three LOD meshes (bark submesh 0, leaves submesh 1) under one LODGroup with cross-fade, the DV/Foliage
    /// shader (wind sway, leaf flutter, translucency), a capsule round the trunk only (leaves never block the player,
    /// bullets or the camera), no static batching (the GPU Resident Drawer instances them).
    /// </summary>
    public static class TreeImporter
    {
        // the vertex-coloured blob trees (SourceAssets/Trees, Art/Trees) are retired (master plan R12): there is no
        // fallback to them; without these sources the builder logs an error and plants nothing
        const string SourceDir = "SourceAssets/Rework2/art/Trees";
        const string TexSource = "SourceAssets/Rework2/art";
        const string ArtDir = "Assets/_Project/Art/Rework2/art/Trees";
        const string TexDir = "Assets/_Project/Art/Rework2/art/Foliage";

        /// <summary>Poly Haven bark set per species (shrub stems take the generic brown bark).</summary>
        static readonly Dictionary<string, string> Bark = new Dictionary<string, string>
        {
            { "Oak", "jolcham_oak_bark_01" }, { "Sycamore", "bark_platanus" }, { "Ash", "bark_willow_02" },
            { "Pine", "pine_bark" }, { "Spruce", "knotted_pine_bark" }, { "Birch", "birch" }, { "Shrub", "bark_brown_02" },
        };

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
            if (!Available) { Debug.LogError("[Trees] SourceAssets/Rework2/art/Trees is missing (Tools/Blender/tree_gen.py): no trees"); return 0; }
            PrototypeBuilder.EnsureFolder(ArtDir);
            var barks = new Dictionary<string, Material>();
            var leaves = FoliageMaterials(genDir, barks);
            if (!leaves) { Debug.LogError("[Trees] DV/Foliage or the leaf atlas is missing: the trees cannot be built"); return 0; }

            int count = 0;
            foreach (var src in Sources())
            {
                string name = Path.GetFileNameWithoutExtension(src);
                string asset = $"{ArtDir}/{name}.fbx";
                // always refresh the copy: the generator is re-run when the trees are retuned
                if (!File.Exists(asset) || File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(asset) || new FileInfo(src).Length != new FileInfo(asset).Length)
                {
                    File.Copy(src, asset, true);
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                Configure(asset);
                string sp = name.StartsWith("Shrub_") ? "Shrub" : name.Split('_')[1];
                if (!barks.TryGetValue(sp, out var bark)) bark = barks["Shrub"];
                var prefab = Bake(name, asset, new[] { bark, leaves }, prefabDir);
                if (!prefab) continue;
                report(name, prefab, ListFor(name));
                count++;
            }
            Debug.Log($"[Trees] {count} tree and shrub prefabs (rework 2: photo bark and leaf cards)");
            return count;
        }

        // ------------------------------------------------------------------ textures and materials
        static string CopyTex(string src, string dstName, bool normal, bool srgb, int maxSize, bool leafAlpha = false)
        {
            if (!File.Exists(src)) { Debug.LogError("[Trees] texture missing: " + src); return null; }
            PrototypeBuilder.EnsureFolder(TexDir);
            string dst = $"{TexDir}/{dstName}{Path.GetExtension(src)}";
            if (!File.Exists(dst) || new FileInfo(dst).Length != new FileInfo(src).Length || File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(dst))
            {
                File.Copy(src, dst, true);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool dirty = ti.textureType != want || ti.sRGBTexture != srgb || ti.maxTextureSize != maxSize || ti.mipmapEnabled != true
                         || (leafAlpha && (!ti.alphaIsTransparency || !ti.mipMapsPreserveCoverage)) || ti.textureCompression != TextureImporterCompression.CompressedHQ;
            if (dirty)
            {
                ti.textureType = want;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = maxSize;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.anisoLevel = 4;
                if (leafAlpha)
                {
                    // the cards keep their coverage in the small mips, so far crowns do not thin out to nothing
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    ti.alphaIsTransparency = true;
                    ti.mipMapsPreserveCoverage = true;
                    ti.alphaTestReferenceValue = 0.45f;
                    ti.wrapMode = TextureWrapMode.Clamp;
                }
                ti.SaveAndReimport();
            }
            return dst;
        }

        /// <summary>The shared leaf material and one bark material per species (DV/Foliage), saved under genDir.</summary>
        static Material FoliageMaterials(string genDir, Dictionary<string, Material> barks)
        {
            var sh = Shader.Find("DV/Foliage");
            if (!sh) return null;
            string atlas = CopyTex($"{TexSource}/Foliage/DV_LeafAtlas_Albedo.png", "DV_LeafAtlas_Albedo", false, true, 2048, true);
            string atlasN = CopyTex($"{TexSource}/Foliage/DV_LeafAtlas_Normal.png", "DV_LeafAtlas_Normal", true, false, 2048);
            if (atlas == null) return null;
            var leaves = new Material(sh) { name = "DV_Leaves", enableInstancing = true };
            leaves.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(atlas));
            if (atlasN != null) leaves.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(atlasN));
            leaves.SetFloat("_Leaves", 1f);
            leaves.SetFloat("_Cull", 0f);                 // two-sided cards
            leaves.SetFloat("_Cutoff", 0.45f);
            leaves.SetFloat("_Smoothness", 0.32f);
            leaves.SetFloat("_BumpScale", 0.8f);
            leaves.SetFloat("_Translucency", 0.7f);
            leaves.SetFloat("_WindSway", 0.2f);
            leaves.SetFloat("_WindFlutter", 0.035f);
            leaves.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            leaves = SaveMaterial(leaves, genDir);

            foreach (var kv in Bark)
            {
                string set = kv.Value;
                string diff, nrm, rough;
                if (set == "birch")
                {
                    diff = CopyTex($"{TexSource}/Foliage/DV_Bark_Birch_diff.png", "DV_Bark_Birch_diff", false, true, 1024);
                    nrm = CopyTex($"{TexSource}/Foliage/DV_Bark_Birch_nor_gl.png", "DV_Bark_Birch_nor_gl", true, false, 1024);
                    rough = CopyTex($"{TexSource}/Foliage/DV_Bark_Birch_rough.png", "DV_Bark_Birch_rough", false, false, 512);
                }
                else
                {
                    diff = CopyTex($"{TexSource}/{set}/{set}_diff_2k.jpg", set + "_diff", false, true, 1024);
                    nrm = CopyTex($"{TexSource}/{set}/{set}_nor_gl_2k.jpg", set + "_nor_gl", true, false, 1024);
                    rough = CopyTex($"{TexSource}/{set}/{set}_rough_2k.jpg", set + "_rough", false, false, 512);
                }
                var m = new Material(sh) { name = "DV_Bark_" + kv.Key, enableInstancing = true };
                if (diff != null) m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(diff));
                if (nrm != null) m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nrm));
                if (rough != null) { m.SetTexture("_RoughMap", AssetDatabase.LoadAssetAtPath<Texture2D>(rough)); m.SetFloat("_HasRoughMap", 1f); }
                m.SetFloat("_Leaves", 0f);
                m.SetFloat("_Cull", 2f);
                m.SetFloat("_BumpScale", 1.2f);
                m.SetFloat("_WindSway", 0.2f);
                m.SetFloat("_WindFlutter", 0.035f);
                // bark photos are lit; keep them in the calibrated range (Poly Haven bark is 0.1-0.25 linear)
                m.SetColor("_BaseColor", kv.Key == "Birch" ? new Color(0.9f, 0.9f, 0.88f) : new Color(0.95f, 0.95f, 0.95f));
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                barks[kv.Key] = SaveMaterial(m, genDir);
            }
            return leaves;
        }

        static Material SaveMaterial(Material m, string genDir)
        {
            PrototypeBuilder.EnsureFolder(genDir + "/Materials");
            string path = $"{genDir}/Materials/{m.name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!old) { AssetDatabase.CreateAsset(m, path); return m; }
            old.shader = m.shader;
            old.CopyPropertiesFromMaterial(m);
            old.renderQueue = m.renderQueue;
            EditorUtility.SetDirty(old);
            return old;
        }

        static void Configure(string asset)
        {
            var mi = AssetImporter.GetAtPath(asset) as ModelImporter;
            if (!mi) return;
            bool dirty = false;
            void Set<T>(T now, T want, System.Action<T> apply) { if (!EqualityComparer<T>.Default.Equals(now, want)) { apply(want); dirty = true; } }
            Set(mi.importNormals, ModelImporterNormals.Import, v => mi.importNormals = v);       // keep the crown normals
            Set(mi.importTangents, ModelImporterTangents.CalculateMikk, v => mi.importTangents = v);
            Set(mi.materialImportMode, ModelImporterMaterialImportMode.None, v => mi.materialImportMode = v);
            Set(mi.importAnimation, false, v => mi.importAnimation = v);
            Set(mi.importBlendShapes, false, v => mi.importBlendShapes = v);
            Set(mi.isReadable, true, v => mi.isReadable = v);
            Set(mi.meshCompression, ModelImporterMeshCompression.Off, v => mi.meshCompression = v);
            Set(mi.useFileScale, true, v => mi.useFileScale = v);
            Set(mi.globalScale, 1f, v => mi.globalScale = v);
            if (dirty) mi.SaveAndReimport();
        }

        static GameObject Bake(string name, string asset, Material[] mats, string prefabDir)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
            if (!src) { Debug.LogError("[Trees] could not load " + asset); return null; }
            var lodMeshes = new Mesh[3];
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
                for (int l = 0; l < 3; l++)
                    if (mf.name.EndsWith("_LOD" + l)) lodMeshes[l] = InTreeSpace(mf.sharedMesh, $"{name}_LOD{l}", mf.transform);
            if (!lodMeshes[0] || !lodMeshes[1] || !lodMeshes[2]) { Debug.LogError($"[Trees] {name}: missing an LOD"); return null; }
            var b = lodMeshes[0].bounds;
            Debug.Log($"[Trees] {name}: {b.size.y:0.0} m tall, crown {b.size.x:0.0} x {b.size.z:0.0} m, base {b.min.y:0.00}, {Tris(lodMeshes[0])}/{Tris(lodMeshes[1])}/{Tris(lodMeshes[2])} tris, {lodMeshes[0].subMeshCount} submeshes");

            bool shrub = name.StartsWith("Shrub_");
            var root = new GameObject(name);
            var renderers = new Renderer[3];
            for (int l = 0; l < 3; l++)
            {
                var go = new GameObject($"{name}_LOD{l}");
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = lodMeshes[l];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = lodMeshes[l].subMeshCount > 1 ? mats : new[] { mats[0] };
                // the crowns' shadows are what make a park read as a park; a shrub's shadow only matters up close.
                // The far level starts at about 75 m and shadows stop at 120 m: not worth drawing (research M2).
                bool casts = shrub ? l == 0 : l < 2;
                mr.shadowCastingMode = casts ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[l] = mr;
            }
            // switch points for an 11 m tree at 60 deg FOV: LOD1 from ~30 m, LOD2 from ~75 m, gone beyond ~450 m;
            // a 1.6 m shrub: LOD1 from ~10 m, LOD2 from ~25 m, gone beyond ~80 m. Cross-faded (dithered), so a tree
            // never pops from one level to the next (research S5).
            var group = root.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = true;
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

            // the trunk: radius measured between 1 and 2 m up (above the root flare), bark vertices only
            var verts = lodMeshes[0].vertices;
            var barkIdx = lodMeshes[0].GetTriangles(0);
            float radius = 0f;
            foreach (int i in barkIdx)
            {
                var v = verts[i];
                if (v.y > 1f && v.y < 2f && new Vector2(v.x, v.z).magnitude < 1.2f) radius = Mathf.Max(radius, new Vector2(v.x, v.z).magnitude);
            }
            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = Mathf.Clamp(radius, 0.18f, 0.7f);
            cap.height = 4.5f;
            cap.center = new Vector3(0f, 2.0f, 0f);

            // trees are not occluders (you see between leaves) and are not static batched (see the class comment)
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.OccludeeStatic);
            return PrefabBaker.Save(root, $"{prefabDir}/Trees/{name}.prefab", false);
        }

        static int Tris(Mesh m) { int n = 0; for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3; return n; }

        /// <summary>
        /// Rework 2: a copy of the imported LOD mesh in the tree's own space with both submeshes (bark, leaves), the
        /// atlas UVs, the wind channel (UV1) and the raw vertex data (AO, hue jitter, wind phase; written linear by
        /// the generator), tangents for the normal maps, and bounds grown by the sway so wind never culls a crown.
        /// </summary>
        static Mesh InTreeSpace(Mesh m, string name, Transform part)
        {
            var toRoot = part.localToWorldMatrix;
            var nM = toRoot.inverse.transpose;
            var v = m.vertices; var n = m.normals;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = toRoot.MultiplyPoint3x4(v[i]);
                if (i < n.Length) n[i] = nM.MultiplyVector(n[i]).normalized;
            }
            var mesh = new Mesh { name = name };
            if (v.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            if (n.Length == v.Length) mesh.SetNormals(n); else mesh.RecalculateNormals();
            var uv0 = new List<Vector2>(); m.GetUVs(0, uv0); if (uv0.Count == v.Length) mesh.SetUVs(0, uv0);
            var uv1 = new List<Vector2>(); m.GetUVs(1, uv1); if (uv1.Count == v.Length) mesh.SetUVs(1, uv1);
            var c = m.colors; if (c.Length == v.Length) mesh.SetColors(c);
            mesh.subMeshCount = m.subMeshCount;
            for (int s = 0; s < m.subMeshCount; s++) mesh.SetTriangles(m.GetTriangles(s), s);
            mesh.RecalculateBounds();
            if (uv0.Count == v.Length) mesh.RecalculateTangents();
            var bb = mesh.bounds; bb.Expand(new Vector3(0.6f, 0.2f, 0.6f)); mesh.bounds = bb;
            if (uv1.Count != v.Length) Debug.LogError($"[Trees] {name}: no wind channel (UV1): the tree will not move");
            return mesh;
        }
    }
}
