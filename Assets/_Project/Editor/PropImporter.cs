using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools
{
    /// <summary>
    /// Street and survival props made in Blender by Tools/Blender/props_gen.py (ART006): barricades, barriers, fences,
    /// sandbags, bin bags, rubble, pallets, cones, signs, razor wire. Each FBX has two detail levels and material
    /// slots named after the generator's MATS list; every slot gets a game material here, with a surface layer from
    /// the detail array (wood, fabric, concrete, brick...) through ZS/Toon's per-material _DetailLayer.
    /// </summary>
    public static class PropImporter
    {
        const string SourceDir = "SourceAssets/Props";
        const string ArtDir = "Assets/_Project/Art/Props/Blender";

        /// <summary>
        /// Rework 2 (MAP008): the old ART002 props are superseded by the street kit's real models (research WLD3:
        /// "retire the chunky props; replace the Royal Mail plate and the K6 kiosk"). Every caller - Morriston and
        /// the four sections - asks for the old names and gets the kit model when it exists.
        /// </summary>
        static readonly Dictionary<string, string> KitFor = new Dictionary<string, string>
        {
            { "Traffic_Cone", "Cone" }, { "PostBox_Pillar", "PillarBox" }, { "PhoneBox_K6", "Kiosk" }, { "Bench_Park", "BenchUK" },
            { "Skip", "Skip" }, { "BinBags", "BinBag" }, { "Barrier_Jersey", "ConcreteBarrier" }, { "Barricade_Planks", "PlankBarricade" },
            { "Barrier_Police", "CrowdBarrier" }, { "Fence_Heras", "HerasPanel" }, { "Sandbag_Wall", "SandbagWall" },
            { "Rubble_Pile", "RubblePile" }, { "Sign_RoadClosed", "RoadClosedBoard" }, { "Pallet_Stack", "Pallet" },
        };

        public static bool Available(string name) =>
            (KitFor.TryGetValue(name, out var kit) && World.StreetKit.Has(kit)) || File.Exists(Path.Combine(SourceDir, $"Prop_{name}.fbx"));

        static GameObject Import(string name)
        {
            PrototypeBuilder.EnsureFolder(ArtDir);
            string from = Path.Combine(SourceDir, $"Prop_{name}.fbx"), to = $"{ArtDir}/Prop_{name}.fbx";
            if (!File.Exists(from)) return null;
            bool copy = !File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length
                        || File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to);
            if (copy)
            {
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var mi = AssetImporter.GetAtPath(to) as ModelImporter;
            if (mi && (mi.importNormals != ModelImporterNormals.Import || mi.materialImportMode != ModelImporterMaterialImportMode.ImportStandard || mi.importAnimation))
            {
                mi.globalScale = 1f; mi.useFileScale = true;
                mi.importNormals = ModelImporterNormals.Import;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importAnimation = false; mi.isReadable = false; mi.importCameras = false; mi.importLights = false;
                mi.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(to);
        }

        // slot -> colour, specular, detail layer (DetailRules indices; -1 = none)
        static readonly Dictionary<string, (Color c, float spec, int layer)> Slots = new Dictionary<string, (Color, float, int)>
        {
            { "Wood", (new Color(0.48f, 0.36f, 0.24f), 0.05f, DetailRules.Planks) },
            { "WoodDark", (new Color(0.28f, 0.2f, 0.13f), 0.05f, DetailRules.Wood) },
            { "Nail", (new Color(0.32f, 0.3f, 0.28f), 0.4f, -1) },
            { "Sandbag", (new Color(0.58f, 0.52f, 0.38f), 0f, DetailRules.Fabric) },
            { "Metal", (new Color(0.5f, 0.51f, 0.52f), 0.55f, DetailRules.Metal) },
            { "MetalPaint", (new Color(0.13f, 0.21f, 0.15f), 0.3f, DetailRules.Metal) },
            { "Concrete", (new Color(0.6f, 0.6f, 0.57f), 0.05f, DetailRules.Concrete) },
            { "PlasticRed", (new Color(0.78f, 0.12f, 0.06f), 0.45f, -1) },
            { "PlasticWhite", (new Color(0.86f, 0.86f, 0.83f), 0.35f, -1) },
            { "PlasticBlack", (new Color(0.05f, 0.05f, 0.05f), 0.2f, -1) },
            { "Rubber", (new Color(0.07f, 0.07f, 0.07f), 0.05f, -1) },
            { "BinBag", (new Color(0.03f, 0.03f, 0.035f), 0.75f, -1) },
            { "Brick", (new Color(0.52f, 0.25f, 0.17f), 0.02f, DetailRules.Brick) },
            { "Rubble", (new Color(0.46f, 0.44f, 0.41f), 0.02f, DetailRules.Rubble) },
            { "Wire", (new Color(0.55f, 0.55f, 0.57f), 0.7f, -1) },
            { "SignWhite", (new Color(0.9f, 0.9f, 0.88f), 0.3f, -1) },
            { "SignRed", (new Color(0.7f, 0.06f, 0.05f), 0.3f, -1) },
            { "Hazard", (new Color(0.92f, 0.72f, 0.06f), 0.3f, -1) },
        };

        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        public static void ClearCache() => cache.Clear();

        static Material SlotMaterial(string slot)
        {
            if (cache.TryGetValue(slot, out var m) && m) return m;
            // the type is spelled out: with "var", the unnamed fallback tuple dropped the field names (CS1061)
            (Color c, float spec, int layer) s = Slots.TryGetValue(slot, out var v) ? v : (Color.gray, 0.1f, -1);
            m = new Material(MaterialLibrary.Toon(s.c, 0f, s.spec)) { name = "Prop_" + slot };
            if (s.layer >= 0 && MeshCombiner.DetailArray)
            {
                m.SetTexture("_DetailArray", MeshCombiner.DetailArray);
                m.SetFloat("_HasDetail", 1f);
                if (MeshCombiner.DetailNormalArray)
                {
                    m.SetTexture("_DetailNormalArray", MeshCombiner.DetailNormalArray);
                    m.SetFloat("_HasDetailNormal", 1f);
                }
            }
            m.SetFloat("_DetailLayer", s.layer);
            cache[slot] = m;
            return m;
        }

        /// <summary>
        /// Puts one Blender prop under parent at local position and yaw. Returns false (and places nothing) when
        /// its FBX is missing, so callers can fall back to the old box-built prop.
        /// </summary>
        public static bool Place(Transform parent, string name, Vector3 pos, float yaw, bool collider = true)
        {
            if (KitFor.TryGetValue(name, out var kit) && World.StreetKit.Has(kit))
            {
                // a pallet stack stays a stack; everything else is one kit model in the old one's place
                if (name == "Pallet_Stack")
                {
                    var stack = new GameObject(name).transform;
                    stack.SetParent(parent, false);
                    stack.localPosition = pos;
                    stack.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    for (int i = 0; i < 4; i++) World.StreetKit.Place(stack, kit, new Vector3(0f, 0.145f * i, 0f), (i * 37) % 9 - 4, kit, "none");
                    if (collider)
                    {
                        var bc = stack.gameObject.AddComponent<BoxCollider>();
                        bc.center = new Vector3(0f, 0.29f, 0f);
                        bc.size = new Vector3(1.2f, 0.58f, 0.8f);
                    }
                    return true;
                }
                return World.StreetKit.Place(parent, kit, pos, yaw, name, collider ? null : "none") != null;
            }
            var asset = Import(name);
            if (!asset) return false;
            var go = (GameObject)Object.Instantiate(asset);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var r0 = new List<Renderer>(); var r1 = new List<Renderer>();
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = SlotMaterial(mats[i] ? mats[i].name.Replace(" (Instance)", "") : "Wood");
                r.sharedMaterials = mats;
                (r.name.EndsWith("_LOD1") ? r1 : r0).Add(r);
                if (r.name.EndsWith("_LOD1")) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            // the model importer already adds a LODGroup when meshes end in _LOD0/_LOD1; a second AddComponent
            // returns null (QA 2026-11-29), so reuse it and only replace its thresholds
            var lg = go.GetComponent<LODGroup>();
            if (!lg) lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.12f, r0.ToArray()), new LOD(0.015f, r1.ToArray()) });
            lg.fadeMode = LODFadeMode.None;
            if (collider && r0.Count > 0)
            {
                var b = r0[0].bounds;
                foreach (var r in r0) b.Encapsulate(r.bounds);
                var bc = go.AddComponent<BoxCollider>();
                bc.center = go.transform.InverseTransformPoint(b.center);
                var size = go.transform.InverseTransformVector(b.size);
                bc.size = new Vector3(Mathf.Max(0.1f, Mathf.Abs(size.x)), Mathf.Abs(size.y), Mathf.Max(0.1f, Mathf.Abs(size.z)));
            }
            return true;
        }
    }
}
