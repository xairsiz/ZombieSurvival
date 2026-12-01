using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The rework-2 street kit (MAP008): UK street furniture and set dressing made by Tools/Blender/street_kit.py,
    /// each a real model with its own baked texture set (albedo, normal, URP mask) and two detail levels. This class
    /// copies the kit into Assets/_Project/Art/Rework2/world/StreetKit, makes one URP/Lit material per prop and places
    /// instances with a LOD group and a collider that follows the research's rule: under 0.4 m nothing (players and
    /// zombies walk over litter), up to 1.2 m one box, taller ones block with their own shape.
    /// </summary>
    public static class StreetKit
    {
        public const string SourceDir = "SourceAssets/Rework2/world/StreetKit";
        public const string ArtDir = "Assets/_Project/Art/Rework2/world/StreetKit";

        [Serializable]
        public class Entry
        {
            public string name;
            public string[] slots;
            public int[] tris;
            public string collider;
            public float[] min, max;
            public Vector3 Min => new Vector3(min[0], min[1], min[2]);
            public Vector3 Max => new Vector3(max[0], max[1], max[2]);
            public Vector3 Size => Max - Min;
        }

        [Serializable] class Manifest { public Entry[] props; }

        static Dictionary<string, Entry> manifest;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        public static int Placed, Missing;

        public static void Reset()
        {
            manifest = null;
            mats.Clear();
            models.Clear();
            Placed = Missing = 0;
        }

        static Dictionary<string, Entry> Load()
        {
            if (manifest != null) return manifest;
            manifest = new Dictionary<string, Entry>();
            string path = Path.Combine(SourceDir, "kit.json");
            if (!File.Exists(path)) { Debug.LogError("[StreetKit] no kit.json: run Tools/Blender/street_kit.py"); return manifest; }
            var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(path));
            if (m?.props != null) foreach (var e in m.props) manifest[e.name] = e;
            Debug.Log($"[StreetKit] {manifest.Count} kit props in the manifest");
            return manifest;
        }

        public static bool Has(string name) => Load().ContainsKey(name) && File.Exists(Path.Combine(SourceDir, name, name + ".fbx"));
        public static Entry Info(string name) => Load().TryGetValue(name, out var e) ? e : null;

        // ------------------------------------------------------------------ import
        static bool CopyIfChanged(string from, string to)
        {
            if (!File.Exists(from)) return false;
            if (File.Exists(to) && new FileInfo(from).Length == new FileInfo(to).Length && File.GetLastWriteTimeUtc(from) <= File.GetLastWriteTimeUtc(to)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to, true);
            return true;
        }

        static Texture2D Tex(string name, string map, bool normal, bool srgb)
        {
            string to = $"{ArtDir}/{name}/{name}_{map}.png";
            bool changed = CopyIfChanged(Path.Combine(SourceDir, name, $"{name}_{map}.png"), to);
            if (changed) AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(to) as TextureImporter;
            if (!ti) return null;
            var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != want || ti.sRGBTexture != srgb || ti.alphaIsTransparency || ti.mipmapEnabled == false || ti.anisoLevel < 4)
            {
                ti.textureType = want;
                ti.sRGBTexture = srgb;
                ti.alphaIsTransparency = false;
                ti.alphaSource = map == "mask" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        static GameObject Model(string name)
        {
            if (models.TryGetValue(name, out var cached) && cached) return cached;
            string to = $"{ArtDir}/{name}/{name}.fbx";
            if (CopyIfChanged(Path.Combine(SourceDir, name, name + ".fbx"), to))
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var mi = AssetImporter.GetAtPath(to) as ModelImporter;
            if (!mi) return null;
            if (mi.importNormals != ModelImporterNormals.Import || mi.materialImportMode != ModelImporterMaterialImportMode.ImportStandard || mi.importAnimation || mi.isReadable)
            {
                mi.globalScale = 1f; mi.useFileScale = true;
                mi.importNormals = ModelImporterNormals.Import;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importAnimation = false; mi.isReadable = false; mi.importCameras = false; mi.importLights = false;
                mi.SaveAndReimport();
            }
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(to);
            models[name] = go;
            return go;
        }

        // ------------------------------------------------------------------ materials
        static Shader lit;
        static Shader Lit => lit ? lit : lit = Shader.Find("Universal Render Pipeline/Lit");

        public static Material BodyMaterial(string name)
        {
            string key = "Body_" + name;
            if (mats.TryGetValue(key, out var m) && m) return m;
            m = new Material(Lit) { name = "Kit_" + name, enableInstancing = true };
            var a = Tex(name, "albedo", false, true);
            var n = Tex(name, "normal", true, false);
            var k = Tex(name, "mask", false, false);
            if (a) m.SetTexture("_BaseMap", a);
            m.SetColor("_BaseColor", Color.white);
            if (n) { m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (k)
            {
                m.SetTexture("_MetallicGlossMap", k);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetFloat("_Smoothness", 1f);
                m.SetTexture("_OcclusionMap", k);
                m.EnableKeyword("_OCCLUSIONMAP");
                m.SetFloat("_OcclusionStrength", 1f);
            }
            m.SetFloat("_EnvironmentReflections", 1f);
            m.SetFloat("_SpecularHighlights", 1f);
            if (!a) { Missing++; Debug.LogError($"[StreetKit] {name}: albedo missing"); }
            mats[key] = m;
            return m;
        }

        /// <summary>Shared non-baked slot materials: glass, the LED diffusers, posters.</summary>
        public static Material SlotMaterial(string slot)
        {
            if (mats.TryGetValue(slot, out var m) && m) return m;
            m = new Material(Lit) { name = "Kit_" + slot, enableInstancing = true };
            switch (slot)
            {
                case "Glass":
                    // toughened glass, dirty and a little green at its edges: blended so the bus shelter reads as glass
                    m.SetColor("_BaseColor", new Color(0.42f, 0.5f, 0.5f, 0.28f));
                    m.SetFloat("_Smoothness", 0.9f);
                    m.SetFloat("_Metallic", 0f);
                    MakeTransparent(m, true);   // glass keeps its reflections at any opacity
                    break;
                case "Light":
                    // the power is off almost everywhere: a pale diffuser with a faint glow, not a beacon
                    m.SetColor("_BaseColor", new Color(0.75f, 0.74f, 0.7f));
                    m.SetFloat("_Smoothness", 0.7f);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", new Color(1f, 0.93f, 0.82f) * 0.6f);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    break;
                default:
                    // poster and sign faces: an atlas from the decal kit when it exists
                    var tex = DecalKit.SignTexture(slot);
                    if (tex) m.SetTexture("_BaseMap", tex);
                    m.SetColor("_BaseColor", tex ? Color.white : new Color(0.8f, 0.8f, 0.78f));
                    m.SetFloat("_Smoothness", 0.45f);
                    break;
            }
            mats[slot] = m;
            return m;
        }

        public static void MakeTransparent(Material m, bool preserveSpecular = false)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            // specular and reflections fade with alpha too: with URP's "preserve specular" on, every decal's whole
            // quad showed as a lighter rectangle on the road and the pavement (build 10's shots)
            m.SetFloat("_BlendModePreserveSpecular", preserveSpecular ? 1f : 0f);
            m.SetFloat("_EnvironmentReflections", 1f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        // ------------------------------------------------------------------ placing
        /// <summary>
        /// Puts kit prop <paramref name="name"/> under parent. Returns null (and logs an error) when it is missing, so
        /// callers can fall back. The object is called <paramref name="objectName"/> (or the kit name).
        /// </summary>
        public static GameObject Place(Transform parent, string name, Vector3 localPos, float yaw, string objectName = null, string colliderOverride = null)
        {
            var e = Info(name);
            var asset = e != null ? Model(name) : null;
            if (!asset) { Missing++; Debug.LogError($"[StreetKit] kit prop {name} is missing"); return null; }
            var go = (GameObject)UnityEngine.Object.Instantiate(asset);
            go.name = objectName ?? name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            // (the kit models a prop's front facing Blender -Y, which the FBX export brings in as Unity +Z, the
            // convention every caller uses: a lamp's arm, a sign's face and a bench's seat all point along +Z)
            var r0 = new List<Renderer>();
            var r1 = new List<Renderer>();
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    string slot = ms[i] ? ms[i].name.Replace(" (Instance)", "") : "Body";
                    ms[i] = slot.StartsWith("Body") ? BodyMaterial(name) : SlotMaterial(slot);
                }
                r.sharedMaterials = ms;
                bool far = r.name.EndsWith("_LOD1");
                (far ? r1 : r0).Add(r);
                r.shadowCastingMode = far ? ShadowCastingMode.Off : ShadowCastingMode.On;
                // small props never cast long shadows anyway; no light probes needed in the open street
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
            var size = e.Size;
            // big props stay drawn further away; litter and cones go early
            float h = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            float cull = h > 3f ? 0.006f : h > 1.2f ? 0.012f : 0.02f;
            var lg = go.GetComponent<LODGroup>();
            if (!lg) lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(h > 3f ? 0.1f : 0.16f, r0.ToArray()), new LOD(cull, r1.ToArray()) });
            // ninth playtest item 17 ("textures glitch while walking"): a hard switch to the decimated far model, and
            // the cull after it, popped visibly at walking pace. Dithered cross-fade (URP's LOD cross-fade is on in
            // PC_RPAsset; the kit's materials are URP/Lit) blends each switch over half a second.
            lg.fadeMode = LODFadeMode.CrossFade;
            lg.animateCrossFading = true;
            lg.RecalculateBounds();
            AddCollider(go, e, colliderOverride ?? e.collider);
            Placed++;
            return go;
        }

        static void AddCollider(GameObject go, Entry e, string kind)
        {
            // the shape comes from the imported LOD0 mesh itself (in the prop's own space), not the manifest, so an
            // axis flip on import can't misplace it
            Vector3 mn = e.Min, mx = e.Max;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || mf.name.EndsWith("_LOD1")) continue;
                var b = mf.sharedMesh.bounds;
                mn = Vector3.positiveInfinity; mx = Vector3.negativeInfinity;
                for (int k = 0; k < 8; k++)
                {
                    var corner = new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
                    var local = go.transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    mn = Vector3.Min(mn, local); mx = Vector3.Max(mx, local);
                }
                break;
            }
            Vector3 size = mx - mn, c = (mn + mx) * 0.5f;
            // the research's rule: low clutter is walked over; it neither blocks nor carves the navmesh
            if (kind == "none" || size.y < 0.4f) return;
            if (kind == "capsule")
            {
                var cc = go.AddComponent<CapsuleCollider>();
                // a capsule kit is a post (lamp column, sign, bollard, pole): it stands on the post, whose foot is the
                // model's origin. The box centre put the lamp column's capsule 0.7 m out under its arm, an invisible
                // post at the kerb edge (map audit, ninth playtest item 18).
                bool post = mn.x <= 0f && mx.x >= 0f && mn.z <= 0f && mx.z >= 0f;
                if (post) c = new Vector3(0f, c.y, 0f);
                cc.center = c;
                cc.height = size.y;
                cc.radius = Mathf.Max(0.05f, Mathf.Min(size.x, size.z) * 0.5f);
                return;
            }
            if (kind == "mesh")
            {
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.name.EndsWith("_LOD1") && mf.sharedMesh) { go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; return; }
            }
            var bc = go.AddComponent<BoxCollider>();
            bc.center = c;
            bc.size = new Vector3(Mathf.Max(0.05f, size.x), size.y, Mathf.Max(0.05f, size.z));
        }
    }
}
