using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools
{
    /// <summary>
    /// Turns code-built models into real prefab assets (meshes and materials saved as assets),
    /// so everything can be opened, tweaked and placed with the mouse in the editor.
    /// Also renders inventory icons for every item.
    /// </summary>
    public static class PrefabBaker
    {
        public const string PrefabDir = "Assets/_Project/Prefabs";
        public const string GenDir = "Assets/_Project/Generated";

        // ------------------------------------------------------------------ saving
        public static void SaveMaterials(GameObject go)
        {
            PrototypeBuilder.EnsureFolder(GenDir + "/Materials");
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (!m || AssetDatabase.Contains(m)) continue;
                string path = $"{GenDir}/Materials/{Sanitize(m.name)}.mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing) { m.name += "_" + System.Guid.NewGuid().ToString("N").Substring(0, 6); path = $"{GenDir}/Materials/{Sanitize(m.name)}.mat"; }
                AssetDatabase.CreateAsset(m, path);
            }
        }

        public static void SaveMeshes(GameObject go, string containerPath)
        {
            var meshes = new HashSet<Mesh>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && !AssetDatabase.Contains(mf.sharedMesh)) meshes.Add(mf.sharedMesh);
            foreach (var mc in go.GetComponentsInChildren<MeshCollider>(true))
                if (mc.sharedMesh && !AssetDatabase.Contains(mc.sharedMesh)) meshes.Add(mc.sharedMesh);
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh && !AssetDatabase.Contains(smr.sharedMesh)) meshes.Add(smr.sharedMesh);
            if (meshes.Count == 0) return;
            PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(containerPath).Replace('\\', '/'));
            Mesh container = null;
            foreach (var m in meshes)
            {
                if (!container)
                {
                    container = m;
                    AssetDatabase.CreateAsset(m, containerPath);
                }
                else AssetDatabase.AddObjectToAsset(m, container);
            }
        }

        /// <summary>Saves meshes/materials then the prefab. The temporary GameObject is destroyed.</summary>
        public static GameObject Save(GameObject go, string prefabPath, bool combine)
        {
            if (combine)
            {
                if (prefabPath.Contains("/Buildings/")) BlockSolidInteriors(go.transform);
                MeshCombiner.Context = prefabPath.Contains("/Props/") ? "Props" : "Buildings";
                CombineForPrefab(go.transform);
                MeshCombiner.Context = "Buildings";
                // small props stop drawing once they're a few pixels tall (lamps and cars stay visible far away)
                if (prefabPath.Contains("/Props/")) AddCull(go, 0.012f);
                // graffiti is a separate transparent-edged decal on every other house; unreadable beyond ~100 m
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("Graffiti") && !r.GetComponentInParent<LODGroup>()) AddCull(r.gameObject, 0.02f);
            }
            PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(prefabPath).Replace('\\', '/'));
            string name = Path.GetFileNameWithoutExtension(prefabPath);
            string cat = Path.GetFileName(Path.GetDirectoryName(prefabPath));
            SaveMaterials(go);
            SaveMeshes(go, $"{GenDir}/Meshes/{cat}/{name}.asset");
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static string Sanitize(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        /// <summary>Building shell becomes a few meshes; each piece of furniture keeps its own mesh so it can be moved.</summary>
        public static void CombineForPrefab(Transform root)
        {
            var furniture = root.Find("Furniture");
            MeshCombiner.CombineExcluding(root, furniture);
            if (furniture)
                foreach (Transform piece in furniture)
                {
                    MeshCombiner.CombineExcluding(piece, null);
                    // furniture is only seen through doors and windows: skip it beyond ~50 m
                    AddCull(piece.gameObject, 0.03f);
                }
        }

        /// <summary>
        /// The navmesh baker treats a box collider as hollow (it only sees the surfaces), so the ground inside every
        /// closed house used to become walkable and zombies spawned in there. Every big above-ground solid block
        /// gets a "Not Walkable" volume covering its inside and its flat top.
        /// </summary>
        static void BlockSolidInteriors(Transform root)
        {
            foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (box.isTrigger || box.gameObject.layer != 0) continue;
                var b = new Bounds(root.InverseTransformPoint(box.bounds.center), root.InverseTransformVector(box.bounds.size));
                Vector3 size = new Vector3(Mathf.Abs(b.size.x), Mathf.Abs(b.size.y), Mathf.Abs(b.size.z));
                bool aboveGround = b.min.y > -0.6f;          // skips foundations (their top is the walkable floor)
                if (!aboveGround || size.y < 2.2f || size.x * size.z < 4f) continue;   // skips walls, furniture, garden walls
                var go = new GameObject("NoWalk (solid interior)");
                go.transform.SetParent(box.transform, false);
                go.transform.localPosition = box.center;
                var vol = go.AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
                // a little bigger downwards (ground inside) and upwards (flat top under the roof), slightly smaller sideways
                // so the pavement hugging the walls stays walkable
                Vector3 local = box.size;
                vol.size = new Vector3(Mathf.Max(0.1f, local.x - 0.3f), local.y + 1.2f, Mathf.Max(0.1f, local.z - 0.3f));
                vol.center = Vector3.zero;
                vol.area = 1; // Not Walkable
            }
        }

        /// <summary>LOD group with a single level: renderers are culled below the given screen-height fraction.</summary>
        public static void AddCull(GameObject go, float screenHeight)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            var lod = go.GetComponent<LODGroup>();
            if (!lod) lod = go.AddComponent<LODGroup>();
            lod.fadeMode = LODFadeMode.None;
            lod.SetLODs(new[] { new LOD(screenHeight, renderers) });
            lod.RecalculateBounds();
        }

        public static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float yaw)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            return inst;
        }

        // ------------------------------------------------------------------ weapons, items, zombies
        public static void BakeWeaponsAndItems(Catalog cat)
        {
            foreach (var def in cat.items.Values)
            {
                GameObject go;
                string path;
                if (def is WeaponDefinition w)
                {
                    // CC0 model when its source file is there, otherwise the procedural placeholder
                    var imported = WeaponImporter.TryBuild(w);
                    go = imported ? imported.gameObject : WeaponModelFactory.Build(w).gameObject;
                    path = $"{PrefabDir}/Weapons/{w.id}.prefab";
                }
                else
                {
                    go = ItemModelFactory.BuildProcedural(def);
                    path = $"{PrefabDir}/Items/{def.id}.prefab";
                }
                go.name = def.displayName;
                def.modelPrefab = Save(go, path, false);
                EditorUtility.SetDirty(def);
            }
            // the animated first-person arms and guns (ART001, WPN003), for the weapons that have a package
            ViewmodelImporter.BuildAll(cat.items.Values.OfType<WeaponDefinition>());
            // the arms that eat, drink and bandage (ART001)
            ViewmodelImporter.BuildUse(cat.items.Values.OfType<ConsumableDefinition>());
            AssetDatabase.SaveAssets();
        }

        public static ZombieLibrary BakeZombies()
        {
            string libPath = "Assets/_Project/Data/ZombieLibrary.asset";
            var lib = AssetDatabase.LoadAssetAtPath<ZombieLibrary>(libPath);
            if (!lib) { lib = ScriptableObject.CreateInstance<ZombieLibrary>(); AssetDatabase.CreateAsset(lib, libPath); }
            lib.walkers.Clear(); lib.runners.Clear(); lib.brutes.Clear(); lib.soldiers.Clear(); lib.police.Clear(); lib.firefighters.Clear(); lib.crawlers.Clear();
            lib.blind.Clear(); lib.giants.Clear(); lib.hounds.Clear();

            // zombified human models (Quaternius survivors, CC0) for every type; blocky procedural ones only as a fallback
            bool models = CharacterImporter.BuildAll(lib);
            void Make(ZombieVariant v, int count, List<GameObject> list)
            {
                for (int i = 0; i < count; i++)
                {
                    var z = Zombie.CreateProcedural(v, 7000 + (int)v * 100 + i * 13);
                    z.gameObject.name = $"Zombie_{v}_{i + 1}";
                    RagdollProfile.Build(z.rig);   // measure body parts for the death ragdoll before they get merged
                    RigidSkin(z.rig.transform);
                    list.Add(Save(z.gameObject, $"{PrefabDir}/Zombies/Zombie_{v}_{i + 1}.prefab", false));
                }
            }
            if (!models)
            {
                Make(ZombieVariant.Walker, 10, lib.walkers);
                Make(ZombieVariant.Runner, 4, lib.runners);
                Make(ZombieVariant.Brute, 3, lib.brutes);
                Make(ZombieVariant.Soldier, 3, lib.soldiers);
                Make(ZombieVariant.Police, 3, lib.police);
                Make(ZombieVariant.Firefighter, 2, lib.firefighters);
            }
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            return lib;
        }

        /// <summary>
        /// Merges all the body-part meshes of a procedural character into ONE skinned mesh where every vertex is
        /// 100% weighted to its original part (rigid skinning). The part transforms stay as bones, so the
        /// procedural animation still works, but the character costs 1-2 draw calls instead of ~40.
        /// </summary>
        public static void RigidSkin(Transform root)
        {
            var bones = new List<Transform>();
            var binds = new List<Matrix4x4>();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var weights = new List<BoneWeight>();
            var tris = new Dictionary<Material, List<int>>();
            var order = new List<Material>();
            var used = new List<MeshFilter>();

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                var mesh = mf.sharedMesh;
                if (!mr || !mesh || mr.sharedMaterials.Length == 0) continue;
                int bone = bones.Count;
                bones.Add(mf.transform);
                binds.Add(mf.transform.worldToLocalMatrix * root.localToWorldMatrix);
                var toRoot = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var normalM = toRoot.inverse.transpose;
                bool flip = toRoot.determinant < 0f;
                int baseV = verts.Count;
                var mv = mesh.vertices; var mn = mesh.normals; var muv = mesh.uv; var mc = mesh.colors;
                for (int i = 0; i < mv.Length; i++)
                {
                    verts.Add(toRoot.MultiplyPoint3x4(mv[i]));
                    norms.Add(mn.Length == mv.Length ? normalM.MultiplyVector(mn[i]).normalized : Vector3.up);
                    uvs.Add(muv.Length == mv.Length ? muv[i] : Vector2.zero);
                    cols.Add(Color.white);
                    weights.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
                }
                var mats = mr.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var mat = mats[Mathf.Min(s, mats.Length - 1)];
                    if (!mat) continue;
                    var vc = MeshCombiner.VertexColorTwin(mat, out var tint, out bool srcVc);
                    var target = vc ? vc : mat;
                    if (!tris.TryGetValue(target, out var list)) { tris[target] = list = new List<int>(); order.Add(target); }
                    var idx = mesh.GetTriangles(s);
                    for (int t = 0; t < idx.Length; t += 3)
                    {
                        int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                        if (flip) { int tmp = b; b = c; c = tmp; }
                        list.Add(baseV + a); list.Add(baseV + b); list.Add(baseV + c);
                    }
                    if (vc)
                    {
                        Color lin = tint.linear;
                        foreach (var k in idx)
                        { var tc = (srcVc && mc.Length == mv.Length ? mc[k] : Color.white) * lin; tc.a = 1f; cols[baseV + k] = tc; } // alpha 1 = no detail texture on characters
                    }
                }
                used.Add(mf);
            }
            if (bones.Count == 0) return;

            var skinned = new Mesh { name = root.name + "_Skinned" };
            if (verts.Count > 65000) skinned.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            skinned.SetVertices(verts);
            skinned.SetNormals(norms);
            skinned.SetUVs(0, uvs);
            skinned.SetColors(cols);
            skinned.boneWeights = weights.ToArray();
            skinned.bindposes = binds.ToArray();
            skinned.subMeshCount = order.Count;
            for (int i = 0; i < order.Count; i++) skinned.SetTriangles(tris[order[i]], i);
            skinned.RecalculateBounds();

            var go = new GameObject("Body (skinned)");
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = skinned;
            smr.bones = bones.ToArray();
            smr.rootBone = root;
            smr.sharedMaterials = order.ToArray();
            smr.quality = SkinQuality.Bone1;
            smr.updateWhenOffscreen = false;
            // generous box so stumbling, lunging and lying dead never pop out of view
            var sb = skinned.bounds;
            float extent = Mathf.Max(sb.size.x, sb.size.y, sb.size.z) * 1.25f;
            smr.localBounds = new Bounds(sb.center, Vector3.one * extent);

            foreach (var mf in used)
            {
                Object.DestroyImmediate(mf.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(mf);
            }
        }

        // ------------------------------------------------------------------ icons
        public static void BakeIcons(Catalog cat)
        {
            string dir = $"{GenDir}/Icons";
            PrototypeBuilder.EnsureFolder(dir);
            ShaderUtil.allowAsyncCompilation = false;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            var lightGo = new GameObject("IconLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            light.color = new Color(1f, 0.97f, 0.92f);
            lightGo.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            var amb = RenderSettings.ambientMode;
            var ambCol = RenderSettings.ambientLight;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.75f, 0.75f, 0.78f);
            DynamicGI.UpdateEnvironment();
            Vector3 studio = new Vector3(0, -800f, 0);
            try
            {
                Render(null, studio, 64, true); // warm-up
                foreach (var def in cat.items.Values)
                {
                    if (!def.modelPrefab) continue;
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(def.modelPrefab);
                    inst.transform.position = studio;
                    if (def is WeaponDefinition w)
                        inst.transform.rotation = w.IsMelee ? Quaternion.Euler(0, 0, -45f) : Quaternion.Euler(0, 90f, 0);
                    else
                        inst.transform.rotation = Quaternion.Euler(0, 35f, 0);
                    var tex = Render(inst, studio, 256, !(def is WeaponDefinition));
                    Object.DestroyImmediate(inst);
                    string path = $"{dir}/{def.id}.png";
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    // flat white silhouette from the alpha (clean HUD weapon readout)
                    var px = tex.GetPixels();
                    for (int k = 0; k < px.Length; k++) px[k] = new Color(1f, 1f, 1f, Mathf.Clamp01(px[k].a * 1.4f));
                    tex.SetPixels(px); tex.Apply();
                    string silPath = $"{dir}/{def.id}_sil.png";
                    File.WriteAllBytes(silPath, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    foreach (var p in new[] { path, silPath })
                    {
                        AssetDatabase.ImportAsset(p);
                        var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                        ti.alphaIsTransparency = true;
                        ti.mipmapEnabled = false;
                        ti.wrapMode = TextureWrapMode.Clamp;
                        ti.textureCompression = TextureImporterCompression.Uncompressed;
                        ti.SaveAndReimport();
                    }
                    def.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    def.silhouette = AssetDatabase.LoadAssetAtPath<Texture2D>(silPath);
                    EditorUtility.SetDirty(def);
                }
                // survivor portrait for the HUD
                var holder = new GameObject("PortraitHolder");
                holder.transform.position = studio;
                holder.transform.rotation = Quaternion.Euler(0, 180f + 20f, 0);
                var rig = CharacterModelFactory.BuildSurvivor(holder.transform, 7);
                var head = rig.head.position + Vector3.up * 0.2f;
                var ptex = RenderAt(holder, head + holder.transform.forward * 1.3f + Vector3.up * 0.05f, head, 256, 24f);
                Object.DestroyImmediate(holder);
                PrototypeBuilder.EnsureFolder("Assets/_Project/Resources/UI");
                File.WriteAllBytes("Assets/_Project/Resources/UI/Portrait.png", ptex.EncodeToPNG());
                AssetDatabase.ImportAsset("Assets/_Project/Resources/UI/Portrait.png");
                var pti = (TextureImporter)AssetImporter.GetAtPath("Assets/_Project/Resources/UI/Portrait.png");
                pti.alphaIsTransparency = true; pti.mipmapEnabled = false; pti.SaveAndReimport();
            }
            finally
            {
                Object.DestroyImmediate(lightGo);
                RenderSettings.fog = fog;
                RenderSettings.ambientMode = amb;
                RenderSettings.ambientLight = ambCol;
            }
            AssetDatabase.SaveAssets();
        }

        static Texture2D Render(GameObject target, Vector3 center, int size, bool angled)
        {
            Vector3 c = center;
            float radius = 0.3f;
            if (target)
            {
                var b = ModelBuilder.GetBounds(target);
                c = b.center;
                radius = Mathf.Max(0.05f, b.extents.magnitude);
            }
            Vector3 dir = angled ? new Vector3(-0.55f, 0.55f, -1f).normalized : new Vector3(0f, 0.18f, -1f).normalized;
            float fov = 22f;
            float dist = radius / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad) * 1.02f;
            return RenderAt(target, c + dir * dist, c, size, fov);
        }

        static Texture2D RenderAt(GameObject target, Vector3 camPos, Vector3 lookAt, int size, float fov)
        {
            var go = new GameObject("IconCamera");
            var cam = go.AddComponent<Camera>();
            go.transform.position = camPos;
            go.transform.LookAt(lookAt);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
            return tex;
        }
    }
}
