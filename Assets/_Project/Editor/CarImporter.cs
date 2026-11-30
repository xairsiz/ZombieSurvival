using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace ZS.EditorTools
{
    /// <summary>
    /// Car prefabs from GGBot's "PSX Style Cars" (CC0, OBJ + 128 px textures): boxy 1980s European cars.
    /// Every body style is baked in several states:
    ///   Good   - clean paint, runs (needs fuel).            Drivable: has a <see cref="Vehicle"/> component.
    ///   Worn   - dirty and rusting, needs Engine Parts.      Drivable once repaired.
    ///   Wreck  - rusted through, on flat tyres, tilted.      Scenery (some have a searchable boot).
    ///   Burnt  - the pack's burnt-out shell.                 Scenery.
    /// The rusty textures are generated from the originals. Source: SourceAssets/Models/GGBotPsxCars/x.
    /// </summary>
    public static class CarImporter
    {
        const string SourceDir = "SourceAssets/Models/GGBotPsxCars/x";
        const string ArtDir = "Assets/_Project/Art/Cars";

        public class Spec
        {
            public string folder, obj, name;
            public string[] textures;
            public float length;
            public bool flip;
            public float maxSpeed = 15f;
            public Spec(string folder, string obj, string name, float length, params string[] textures) { this.folder = folder; this.obj = obj; this.name = name; this.length = length; this.textures = textures; }
        }

        public static readonly Spec[] Specs =
        {
            new Spec("Car 01", "Car.obj", "Estate", 4.65f, "car.png", "car_blue.png", "car_gray.png", "car_red.png"),
            new Spec("Car 02", "Car2.obj", "Saloon", 4.4f, "car2.png", "car2_black.png", "car2_red.png"),
            new Spec("Car 03", "Car3.obj", "Hatchback", 3.9f, "car3.png", "car3_red.png", "car3_yellow.png") { maxSpeed = 14f },
            new Spec("Car 04", "Car4.obj", "Minivan", 4.6f, "car4.png", "car4_grey.png", "car4_lightgrey.png", "car4_lightorange.png") { maxSpeed = 13.5f },
            new Spec("Car 05", "Car5.obj", "Sedan", 4.6f, "car5.png", "car5_green.png", "car5_grey.png"),
            new Spec("Car 07", "Car7.obj", "Vintage Car", 4.1f, "car7.png", "car7_black.png", "car7_brown.png", "car7_green.png", "car7_grey.png", "car7_red.png") { maxSpeed = 11f },
            new Spec("Car 08", "Car8.obj", "Van", 5.6f, "Car8.png", "Car8_grey.png", "Car8_mail.png", "Car8_purple.png") { maxSpeed = 12f },
        };
        static readonly Spec Police = new Spec("Car 05", "Car5_Police.obj", "PoliceCar", 4.6f, "car5_police.png") { maxSpeed = 18f };
        static readonly Spec Burnt = new Spec("Car 06", "Car6.obj", "BurntCar", 4.4f, "car6.png");

        public static bool Available => File.Exists(Path.Combine(SourceDir, Specs[0].folder, Specs[0].obj));

        static string Asset(Spec s, string file) => $"{ArtDir}/{s.folder.Replace(" ", "")}_{file}";

        static void Import(Spec s)
        {
            PrototypeBuilder.EnsureFolder(ArtDir);
            foreach (var f in s.textures.Append(s.obj))
            {
                string from = Path.Combine(SourceDir, s.folder, f), to = Asset(s, f);
                if (!File.Exists(from)) { Debug.LogWarning("[Cars] missing " + from); continue; }
                if (!File.Exists(to)) { File.Copy(from, to); AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport); }
                if (f.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) Crisp(to);
            }
        }

        /// <summary>PS1 look: point filtered, uncompressed (the textures are tiny).</summary>
        static void Crisp(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti || (ti.filterMode == FilterMode.Point && ti.textureCompression == TextureImporterCompression.Uncompressed)) return;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.SaveAndReimport();
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 974634293);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        static float Noise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(xi, yi, seed), Hash(xi + 1, yi, seed), fx), Mathf.Lerp(Hash(xi, yi + 1, seed), Hash(xi + 1, yi + 1, seed), fx), fy);
        }

        /// <summary>Rusted, filthy copy of a car texture. amount 0.35 = neglected, 0.8 = wreck.</summary>
        static Texture2D Rusted(Texture2D src, float amount, int seed, string path)
        {
            var readable = WeaponImporter.Readable(src);
            int w = readable.width, h = readable.height;
            var px = readable.GetPixels();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = px[y * w + x];
                float n = Noise(x / 11f, y / 11f, seed) * 0.65f + Noise(x / 4f, y / 4f, seed + 7) * 0.35f;
                float mask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f - amount * 0.55f, 0.86f - amount * 0.4f, n));
                Color.RGBToHSV(c, out float hh, out float ss, out float vv);
                Color dull = Color.HSVToRGB(hh, ss * Mathf.Lerp(0.8f, 0.45f, amount), vv * Mathf.Lerp(0.85f, 0.6f, amount));
                float speck = Hash(x, y, seed + 3);
                Color rust = new Color(0.36f, 0.19f, 0.09f) * Mathf.Lerp(0.6f, 1.15f, speck);
                Color o = Color.Lerp(dull, rust, mask * Mathf.Lerp(0.75f, 0.95f, amount));
                o.a = 1f;
                px[y * w + x] = o;
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Crisp(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material CarMaterial(Texture tex, string name, float spec)
        {
            var m = new Material(MaterialLibrary.Toon(Color.white, 0.6f, spec)) { name = name };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetColor(MaterialLibrary.OutlineColorId, new Color(0.06f, 0.06f, 0.07f));
            return m;
        }

        public enum State { Good, Worn, Wreck, Burnt }

        /// <summary>Builds one car (not saved). Wheels on y = 0, nose toward +Z.</summary>
        public static GameObject BuildCar(BuildCtx ctx, Spec s, int textureIndex, State state, string name, bool boot, string genDir)
        {
            Import(s);
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(Asset(s, s.obj));
            var mf = src ? src.GetComponentInChildren<MeshFilter>() : null;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Asset(s, s.textures[Mathf.Min(textureIndex, s.textures.Length - 1)]));
            if (!mf || !mf.sharedMesh || !tex) { Debug.LogWarning($"[Cars] could not load {s.obj}"); return null; }
            var mesh = mf.sharedMesh;
            bool drivable = state == State.Good || state == State.Worn;

            var root = new GameObject(name) { layer = drivable ? Layers.Vehicle : Layers.Default };
            var model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            // scale to a real length and stand it on its wheels, centred
            var b = mesh.bounds;
            float k = s.length / Mathf.Max(0.01f, b.size.z);
            model.transform.localRotation = Quaternion.Euler(0f, s.flip ? 180f : 0f, 0f);
            model.transform.localScale = Vector3.one * k;
            Vector3 centre = model.transform.localRotation * (b.center * k);
            model.transform.localPosition = new Vector3(-centre.x, -b.min.y * k, -centre.z);
            Vector3 half = b.extents * k;
            float height = b.size.y * k;

            Texture use = tex;
            if (state == State.Worn || state == State.Wreck)
            {
                PrototypeBuilder.EnsureFolder(genDir + "/Cars");
                use = Rusted(tex, state == State.Wreck ? 0.85f : 0.22f, ctx.Ri(1, 9999), $"{genDir}/Cars/{name}.png");
            }
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = model.AddComponent<MeshRenderer>();
            mr.sharedMaterial = CarMaterial(use, name, state == State.Good ? 0.45f : 0.1f);
            model.layer = root.layer;

            if (state == State.Wreck || state == State.Burnt)
            {
                // on its rims, leaning
                model.transform.localPosition += Vector3.down * 0.07f;
                model.transform.localRotation = Quaternion.Euler(ctx.R(-2.5f, 2.5f), 0f, ctx.R(-4f, 4f)) * model.transform.localRotation;
            }

            var bc = root.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, height * 0.5f + 0.1f, 0f);
            bc.size = new Vector3(half.x * 2f * 0.94f, height - 0.2f, half.z * 2f * 0.97f);

            if (drivable)
            {
                var v = root.AddComponent<Vehicle>();
                v.displayName = s.name == "PoliceCar" ? "Police Car" : s.name;
                v.halfExtents = new Vector3(half.x, height * 0.5f, half.z);
                v.maxSpeed = s.maxSpeed;
                // the drivetrain (Vehicle.Drive.cs) gets its character from the old top speed: vans and the vintage
                // car pull weakly and weigh more, the police car is quick
                v.peakTorque = 165f * Mathf.Pow(s.maxSpeed / 15f, 1.5f);
                v.mass = s.name == "Van" || s.name == "Minivan" ? 1600f : 1150f;
                v.partsNeeded = state == State.Worn ? 2 : 0;
                v.condition = state == State.Worn ? 0.5f : 0.9f;
                v.fuel = state == State.Worn ? 0.1f : 0.3f;
                var rb = root.AddComponent<Rigidbody>();
                rb.isKinematic = true; rb.useGravity = false;
                // not baked into the navmesh (it can drive away): carve a hole wherever it is parked instead
                var ob = root.AddComponent<NavMeshObstacle>();
                ob.shape = NavMeshObstacleShape.Box;
                ob.center = bc.center; ob.size = bc.size;
                ob.carving = true; ob.carveOnlyStationary = true;
            }
            if (boot)
            {
                // the boot is its own little target at the back, so "search" and "drive" never fight over the E key
                var bootGo = new GameObject("Boot") { layer = Layers.Interactable };
                bootGo.transform.SetParent(root.transform, false);
                bootGo.transform.localPosition = new Vector3(0f, height * 0.45f, -half.z - 0.12f);
                var tc = bootGo.AddComponent<BoxCollider>();
                tc.isTrigger = true;
                tc.size = new Vector3(half.x * 1.7f, height * 0.6f, 0.5f);
                BuildKit.Container(ctx, bootGo, s.name == "PoliceCar" ? "lt_police" : "lt_car", s.name == "PoliceCar" ? "Police Car Boot" : "Car Boot", 1, 2, null, 0.25f);
            }
            return root;
        }

        // ------------------------------------------------------------------ Blender cars (VEH002)
        // British 1990s cars made by Tools/Blender/car_gen.py: separate wheels (they spin and steer, Vehicle.Visuals.cs),
        // body on a pivot that leans, three detail levels, material slots by name. They replace the PSX pack, which
        // stays only as a fallback when the FBX files are missing.
        const string BlenderSrc = "SourceAssets/Cars";
        const string BlenderArt = "Assets/_Project/Art/Cars/Blender";

        public class Model
        {
            public string style; public float maxSpeed, mass; public Color[] colours;
            public Model(string style, float maxSpeed, float mass, params Color[] colours) { this.style = style; this.maxSpeed = maxSpeed; this.mass = mass; this.colours = colours; }
        }
        static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        // 1990s British paint: maroons, navy, racing green, beige, Post Office red, silver and plenty of white
        public static readonly Model[] Models =
        {
            new Model("Hatchback", 14f, 950f, C(150, 30, 24), C(214, 212, 204), C(22, 34, 70), C(140, 144, 150)),
            new Model("Saloon", 15f, 1150f, C(88, 18, 24), C(22, 64, 40), C(150, 152, 156), C(20, 20, 22)),
            new Model("Estate", 15f, 1250f, C(168, 150, 112), C(26, 44, 82), C(214, 212, 204), C(34, 92, 94)),
            new Model("Van", 12f, 1600f, C(220, 220, 214), C(176, 24, 20), C(104, 108, 112), C(40, 80, 150)),
        };
        static readonly Model PoliceModel = new Model("Police", 18f, 1250f, C(232, 232, 228));

        public static bool BlenderAvailable => File.Exists(Path.Combine(BlenderSrc, "Car_Hatchback.fbx"));

        static GameObject ImportBlender(string style)
        {
            PrototypeBuilder.EnsureFolder(BlenderArt);
            return ImportFbx(Path.Combine(BlenderSrc, $"Car_{style}.fbx"), $"{BlenderArt}/Car_{style}.fbx");
        }

        /// <summary>Copies a car FBX in (when it changed) and keeps its import settings: file scale, the file's own
        /// normals, material slots by name, nothing readable or animated.</summary>
        static GameObject ImportFbx(string from, string to)
        {
            if (!File.Exists(from)) { Debug.LogWarning("[Cars] missing " + from); return null; }
            bool copy = !File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length
                        || File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to);
            if (copy)
            {
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var mi = AssetImporter.GetAtPath(to) as ModelImporter;
            if (mi && (mi.globalScale != 1f || mi.importNormals != ModelImporterNormals.Import || mi.materialImportMode != ModelImporterMaterialImportMode.ImportStandard
                       || mi.importAnimation || mi.isReadable || mi.meshCompression != ModelImporterMeshCompression.Off))
            {
                mi.globalScale = 1f; mi.useFileScale = true;
                mi.importNormals = ModelImporterNormals.Import;
                // standard import keeps Blender's slot names on the materials; they are swapped for game materials by name
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importAnimation = false; mi.isReadable = false; mi.importCameras = false; mi.importLights = false;
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(to);
        }

        // ------------------------------------------------------------------ real cars (VEH004)
        // Unbadged lookalikes of real 1990s and 2000s cars (owner, 2026-11-29: "araba modelleri gercek araba olsun").
        // Sketchfab models (CC BY 4.0, SourceAssets/Sketchfab/CREDITS.md) prepared by Tools/Blender/car_prep.py into
        // the Blender cars' layout (Body_LOD0-2, Wheel_XX with _LOD0/1), so BuildBlenderCar builds them the same way.
        // Their look comes from the model itself: Car_<style>.materials.json lists every material (colour, metal,
        // roughness, textures, glass, paint) and here each becomes a URP Lit material, in four wear states, the paint
        // in the car's period colours. In-game names are made up.
        const string RealArt = "Assets/_Project/Art/Cars/Real";

        public class RealCar : Model
        {
            public string displayName;
            /// <summary>The real engine's peak torque in N·m (the Blender set derives one from its top speed).</summary>
            public float torque;
            /// <summary>Wears its own (rusty) paint and is never found in good order: worn or wrecked only.</summary>
            public bool abandoned;
            /// <summary>A diesel engine: its own recorded idle, driving and cranking sounds.</summary>
            public bool diesel;
            public RealCar(string style, string displayName, float maxSpeed, float mass, float torque, params Color[] colours) : base(style, maxSpeed, mass, colours) { this.displayName = displayName; this.torque = torque; }
        }

        public static readonly RealCar[] RealCars =
        {
            // a 1990s German coupe (a 3.0 straight six): astral silver, black, signal red, blue-black
            new RealCar("W124", "Kessler 300 Coupe", 17f, 1450f, 260f, C(168, 170, 170), C(18, 18, 20), C(140, 18, 20), C(26, 30, 46)),
            // a late-1990s German saloon (2.5 straight six): orient blue, titan silver, black sapphire, racing green
            new RealCar("E39", "Brenner 525i", 17.5f, 1550f, 245f, C(28, 38, 70), C(158, 162, 166), C(16, 16, 20), C(18, 50, 34)),
            // a 2010s German executive saloon (3.5 V6): obsidian black, iridium silver, tenorite grey, arctic white
            new RealCar("W212", "Kessler 350 Executive", 18.5f, 1700f, 350f, C(20, 20, 22), C(166, 168, 170), C(70, 74, 78), C(228, 228, 224)),
            // an abandoned 1980s diesel taxi, slow and rusty (its own paint; the colours are only a count of variants)
            new RealCar("W123", "Kessler 240 Diesel", 13f, 1400f, 137f, Color.white, Color.white, Color.white) { abandoned = true, diesel = true },
        };

        static bool RealAvailable(RealCar c) => File.Exists(Path.Combine(BlenderSrc, $"Car_{c.style}.fbx")) && File.Exists(Path.Combine(BlenderSrc, $"Car_{c.style}.materials.json"));

#pragma warning disable 0649   // filled by JsonUtility
        [System.Serializable] class RealMat { public string name, role, alphaMode, baseMap, normalMap, msMap; public float[] baseColor; public float metallic, roughness, alpha = 1f; public bool transparent; }
        [System.Serializable] class RealDial { public string kind; public float[] centre, normal; public float radius; }
        [System.Serializable] class RealCockpit { public float[] steerHub, steerAxis, eye, pedals, lever; public float steerRadius; public RealDial[] dials; public string drive; }
        [System.Serializable] class RealData { public string name; public float length, wheelRadius; public bool interior, hasCockpit; public RealCockpit cockpit; public RealMat[] materials; }
#pragma warning restore 0649

        static GameObject ImportReal(RealCar car, out RealData data)
        {
            data = null;
            string json = Path.Combine(BlenderSrc, $"Car_{car.style}.materials.json");
            if (!File.Exists(json)) { Debug.LogWarning("[Cars] missing " + json); return null; }
            data = JsonUtility.FromJson<RealData>(File.ReadAllText(json));
            PrototypeBuilder.EnsureFolder(RealArt);
            // copies of textures the Blender step no longer writes (renamed or dropped) are removed
            string copies = $"{RealArt}/{car.style}", made = Path.Combine(BlenderSrc, "Real", car.style);
            if (AssetDatabase.IsValidFolder(copies))
                foreach (var f in Directory.GetFiles(copies))
                    if (!f.EndsWith(".meta") && !File.Exists(Path.Combine(made, Path.GetFileName(f))))
                        AssetDatabase.DeleteAsset($"{copies}/{Path.GetFileName(f)}");
            return ImportFbx(Path.Combine(BlenderSrc, $"Car_{car.style}.fbx"), $"{RealArt}/Car_{car.style}.fbx");
        }

        /// <summary>One of a real car's textures (path relative to SourceAssets/Cars), copied in when it changed.
        /// 1K is plenty for a car seen from the street and keeps a car's 50-odd maps near 60 MB.</summary>
        static Texture2D RealTex(string rel, bool srgb, bool normal)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string from = Path.Combine(BlenderSrc, rel), to = $"{ArtDir}/{rel}";
            if (!File.Exists(from)) { Debug.LogWarning("[Cars] missing texture " + from); return null; }
            PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(to).Replace('\\', '/'));
            if (!File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length || File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to))
            {
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var ti = AssetImporter.GetAtPath(to) as TextureImporter;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti && (ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 1024))
            {
                ti.textureType = type;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = 1024;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", "[^A-Za-z0-9]", "");

        // Blender's colours are linear; Unity's material colour API takes sRGB values in a linear project
        static Color Srgb(float[] c) => c != null && c.Length >= 3 ? new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f).gamma : new Color(0.4f, 0.4f, 0.4f);

        static readonly Dictionary<string, Material> realMats = new Dictionary<string, Material>();

        /// <summary>The URP Lit material for one slot of a real car in one state (and, for the paint, one colour),
        /// saved under Art/Cars/Real/Materials and shared by every prefab that uses it.</summary>
        static Material RealMaterial(RealCar car, RealData data, string slot, Color paint, int colourIndex, State st)
        {
            var rm = data.materials.FirstOrDefault(x => x.name == slot) ?? data.materials.FirstOrDefault(x => Clean(x.name) == Clean(slot));
            if (rm == null)
            {
                Debug.LogWarning($"[Cars] {car.style}: no material record for the slot '{slot}'");
                rm = new RealMat { name = slot, role = "other", baseColor = new[] { 0.2f, 0.2f, 0.2f, 1f }, roughness = 0.6f, alphaMode = "opaque" };
            }
            string role = rm.role ?? "other";
            bool isPaint = role == "paint", isGlass = role == "glass";
            string key = $"{car.style}_{Clean(rm.name)}_{st}" + (isPaint ? $"_{colourIndex}" : "");
            if (realMats.TryGetValue(key, out var have) && have) return have;

            string dir = $"{RealArt}/Materials", path = $"{dir}/{key}.mat";
            PrototypeBuilder.EnsureFolder(dir);
            // an existing asset is reset and refilled in place, so its GUID (and every prefab's link to it) stays
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = !mat;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (fresh) mat = new Material(lit);
            mat.shader = lit;
            mat.shaderKeywords = new string[0];
            foreach (var t in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" }) mat.SetTexture(t, null);
            mat.name = key;
            mat.enableInstancing = true;

            Color rust = new Color(0.33f, 0.17f, 0.085f), soot = new Color(0.07f, 0.064f, 0.058f);
            bool worn = st == State.Worn, wreck = st == State.Wreck, burnt = st == State.Burnt;
            float gloss = burnt ? 0.08f : wreck ? 0.35f : worn ? 0.7f : 1f;      // grime takes the shine off everything
            Color col; float metal, smooth, alpha = 1f;
            Texture2D baseMap = null, ms = null, nrm = burnt ? null : RealTex(rm.normalMap, false, true);
            bool transparent = false;
            if (isPaint)
            {
                col = burnt ? soot : wreck ? Color.Lerp(Dull(paint, 0.85f), rust, 0.42f) : worn ? Color.Lerp(Dull(paint, 0.45f), rust, 0.1f) : paint;
                metal = burnt ? 0f : 0.3f;
                smooth = burnt ? 0.05f : wreck ? 0.22f : worn ? 0.5f : 0.86f;     // clean paint is glossy; neglect dulls it
            }
            else if (isGlass)
            {
                // lamp lenses stay clear and keep their texture; windows are tinted, and near opaque on a car with no
                // modelled cabin (it would show an empty shell). Wrecks have filthy glass; burnt-out cars have none.
                bool lamp = System.Text.RegularExpressions.Regex.IsMatch(rm.name, "light|lamp|head|tail|indicat|red|orange|amber|signal|turn", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                Color tint = Srgb(rm.baseColor);
                if (lamp) { col = tint; baseMap = RealTex(rm.baseMap, true, false); alpha = rm.alpha < 0.95f ? rm.alpha : 0.3f; }
                else if (data.interior) { col = Color.Lerp(tint, new Color(0.1f, 0.12f, 0.13f), 0.6f); alpha = rm.alpha < 0.95f ? Mathf.Max(rm.alpha, 0.25f) : 0.35f; }
                else { col = new Color(0.05f, 0.06f, 0.07f); alpha = 0.9f; }
                if (wreck) { col = Color.Lerp(col, new Color(0.18f, 0.16f, 0.13f), 0.5f); alpha = Mathf.Max(alpha, 0.75f); }
                // burnt: the glass is gone, unless the model has no cabin to see: then the windows stay as black,
                // smoke-stained panes (an empty shell with a floating roof looked wrong in the probe)
                if (burnt) { if (data.interior || lamp) alpha = 0f; else { col = soot * 0.5f; alpha = 0.94f; } }
                metal = 0f;
                smooth = wreck ? 0.5f : 0.95f;
                transparent = true;
            }
            else
            {
                col = Srgb(rm.baseColor);
                baseMap = RealTex(rm.baseMap, true, false);
                ms = burnt ? null : RealTex(rm.msMap, false, false);
                metal = rm.metallic;
                smooth = Mathf.Min(0.9f, 1f - rm.roughness);                    // no perfect mirrors from a missing map
                if (worn) col *= 0.85f;
                if (wreck) { col = Color.Lerp(col * 0.8f, rust, 0.35f); metal *= 0.5f; }
                if (burnt) { col = soot; metal = 0f; }
                smooth *= gloss;
                transparent = rm.alphaMode == "blend";
                alpha = rm.alpha;
            }
            col.a = alpha;
            mat.SetFloat("_WorkflowMode", 1f);
            mat.SetColor("_BaseColor", col);
            if (baseMap) mat.SetTexture("_BaseMap", baseMap);
            if (nrm) { mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
            if (ms)
            {
                mat.SetTexture("_MetallicGlossMap", ms);                          // metal in RGB, smoothness in alpha
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Smoothness", gloss);
                mat.SetFloat("_SmoothnessTextureChannel", 0f);
            }
            else { mat.SetFloat("_Metallic", metal); mat.SetFloat("_Smoothness", smooth); }
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            if (transparent)
            {
                // premultiplied: the base colour fades with alpha but reflections stay, which is what glass does.
                // Glass that is gone (a burnt-out car) blends plainly, or the sky's reflection still hangs in the
                // empty frames as a white sheet (first probe, 2026-11-29).
                bool gone = alpha <= 0.01f;
                mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", gone ? 0f : 1f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetFloat("_SrcBlend", (float)(gone ? BlendMode.SrcAlpha : BlendMode.One)); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (!gone) mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                if (gone) { mat.SetFloat("_Smoothness", 0f); mat.SetFloat("_EnvironmentReflections", 0f); mat.SetFloat("_SpecularHighlights", 0f); mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetShaderPassEnabled("ShadowCaster", false);
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.SetFloat("_SrcBlend", (float)BlendMode.One); mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); mat.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f);
                mat.SetShaderPassEnabled("ShadowCaster", true);
                bool clip = rm.alphaMode == "clip";
                mat.SetFloat("_AlphaClip", clip ? 1f : 0f);
                mat.SetFloat("_Cutoff", 0.5f);
                if (clip) mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = clip ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            }
            if (fresh) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            realMats[key] = mat;
            return mat;
        }

        static Vector3 V3(float[] a) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;

        // 5x7 pixel glyphs for the dial faces (rows top to bottom)
        static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['0'] = new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
            ['1'] = new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
            ['2'] = new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" },
            ['3'] = new[] { "11110", "00001", "00001", "01110", "00001", "00001", "11110" },
            ['4'] = new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" },
            ['5'] = new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" },
            ['6'] = new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" },
            ['7'] = new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" },
            ['8'] = new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" },
            ['9'] = new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" },
            ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
            ['F'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" },
            ['C'] = new[] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" },
            ['H'] = new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" },
        };

        /// <summary>A dial face drawn in pixels: black, a grey bezel, white ticks (red past the redline) and numbers
        /// over the same sweep the needle uses. Saved as a texture and an emissive-tinted Lit material, so it reads in a
        /// dim cabin as a backlit dial does.</summary>
        static Material DialFaceMaterial(string kind)
        {
            string key = "Cockpit_Dial_" + kind;
            if (realMats.TryGetValue(key, out var have) && have) return have;
            const int N = 512;
            var px = new Color32[N * N];
            float half = N * 0.5f;
            var faceCol = new Color32(9, 9, 11, 255);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    px[y * N + x] = d > 1f ? new Color32(0, 0, 0, 0) : d > 0.95f ? new Color32(70, 70, 74, 255) : faceCol;
                }
            void Dot(float fx, float fy, float r, Color32 c)
            {
                int x0 = Mathf.FloorToInt(fx - r), x1 = Mathf.CeilToInt(fx + r), y0 = Mathf.FloorToInt(fy - r), y1 = Mathf.CeilToInt(fy + r);
                for (int y = Mathf.Max(0, y0); y <= Mathf.Min(N - 1, y1); y++)
                    for (int x = Mathf.Max(0, x0); x <= Mathf.Min(N - 1, x1); x++)
                        if ((x - fx) * (x - fx) + (y - fy) * (y - fy) <= r * r) px[y * N + x] = c;
            }
            void Tick(float deg, float r0, float r1, float width, Color32 c)
            {
                float a = deg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));                // clockwise from twelve; texture y up
                for (float r = r0; r <= r1; r += 0.5f / half) Dot(half + dir.x * r * half, half + dir.y * r * half, width, c);
            }
            void Text(string s, float deg, float r, float cell, Color32 c)
            {
                float a = deg * Mathf.Deg2Rad;
                float cx = half + Mathf.Sin(a) * r * half, cy = half + Mathf.Cos(a) * r * half;
                float w = s.Length * 6f * cell - cell, h = 7f * cell;
                for (int i = 0; i < s.Length; i++)
                {
                    if (!Glyphs.TryGetValue(s[i], out var g)) continue;
                    for (int row = 0; row < 7; row++)
                        for (int col = 0; col < 5; col++)
                            if (g[row][col] == '1')
                                for (int py = 0; py < Mathf.CeilToInt(cell); py++)
                                    for (int pxx = 0; pxx < Mathf.CeilToInt(cell); pxx++)
                                    {
                                        int x = Mathf.RoundToInt(cx - w * 0.5f + (i * 6 + col) * cell + pxx);
                                        int y = Mathf.RoundToInt(cy + h * 0.5f - (row + 1) * cell + py);
                                        if (x >= 0 && x < N && y >= 0 && y < N) px[y * N + x] = c;
                                    }
                }
            }
            var white = new Color32(235, 235, 230, 255);
            var red = new Color32(225, 40, 30, 255);
            bool big = kind == "speed" || kind == "rpm";
            float from = big ? -130f : -50f, to = big ? 130f : 50f;
            if (kind == "speed")
            {
                for (int i = 0; i <= 32; i++)                                          // 0..160 mph: ticks every 5, numbers every 20
                {
                    float deg = Mathf.Lerp(from, to, i / 32f);
                    bool major = i % 4 == 0, mid = i % 2 == 0;
                    Tick(deg, major ? 0.76f : mid ? 0.83f : 0.87f, 0.93f, major ? 4f : 2f, white);
                    if (major) Text((i * 5).ToString(), deg, 0.6f, i * 5 >= 100 ? 6f : 7f, white);
                }
            }
            else if (kind == "rpm")
            {
                for (int i = 0; i <= 14; i++)                                          // 0..7 x1000, red from 6
                {
                    float deg = Mathf.Lerp(from, to, i / 14f);
                    bool major = i % 2 == 0;
                    var col = i >= 12 ? red : white;
                    Tick(deg, major ? 0.76f : 0.85f, 0.93f, major ? 4f : 2f, col);
                    if (major) Text((i / 2).ToString(), deg, 0.6f, 8f, col);
                }
            }
            else
            {
                for (int i = 0; i <= 4; i++) Tick(Mathf.Lerp(from, to, i / 4f), i % 2 == 0 ? 0.7f : 0.8f, 0.93f, i % 2 == 0 ? 5f : 3f, kind == "fuel" && i == 0 || kind == "temp" && i == 4 ? red : white);
                Text(kind == "fuel" ? "E" : "C", from, 0.52f, 9f, white);
                Text(kind == "fuel" ? "F" : "H", to, 0.52f, 9f, kind == "temp" ? red : white);
            }

            string dir = $"{RealArt}/Dials", path = $"{dir}/dial_{kind}.png";
            PrototypeBuilder.EnsureFolder(dir);
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            tex.SetPixels32(px);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes))
            {
                File.WriteAllBytes(path, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var face = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var mat = CockpitMat("Dial_" + kind, Color.white, 0f, 0.55f, new Color(0.55f, 0.55f, 0.55f));
            mat.SetTexture("_BaseMap", face);
            mat.SetTexture("_EmissionMap", face);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>A plain URP Lit material for the cockpit's own parts, saved beside the car materials.</summary>
        static Material CockpitMat(string name, Color col, float metal, float smooth, Color emission = default)
        {
            string key = "Cockpit_" + name;
            if (realMats.TryGetValue(key, out var have) && have) return have;
            string dir = $"{RealArt}/Materials", path = $"{dir}/{key}.mat";
            PrototypeBuilder.EnsureFolder(dir);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = !mat;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (fresh) mat = new Material(lit);
            mat.shader = lit;
            mat.shaderKeywords = new string[0];
            mat.name = key;
            mat.enableInstancing = true;
            mat.SetColor("_BaseColor", col);
            mat.SetFloat("_Metallic", metal);
            mat.SetFloat("_Smoothness", smooth);
            if (emission.maxColorComponent > 0f)
            {
                mat.SetColor("_EmissionColor", emission);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (fresh) AssetDatabase.CreateAsset(mat, path); else EditorUtility.SetDirty(mat);
            realMats[key] = mat;
            return mat;
        }

        /// <summary>
        /// A real car's cockpit (VEH005) from the Blender step's data (car coordinates): the steering wheel on a pivot at
        /// its hub, the driver's eyes, a needle on every dial, clutch, brake and gas pedals in the footwell, a gear
        /// lever with its boot and knob on the console, the key in the column. Drivable cars get the Cockpit component
        /// that moves them. Returns the renderers, for the near detail level.
        /// </summary>
        static List<Renderer> BuildCockpit(GameObject root, Transform body, Transform steerMesh, RealCockpit ck, bool drivable)
        {
            var rs = new List<Renderer>();
            var car = root.transform;
            Transform Node(Transform parent, string n, Vector3 carPos, Quaternion carRot)
            {
                var t = new GameObject(n).transform;
                t.SetParent(parent, false);
                t.SetPositionAndRotation(car.TransformPoint(carPos), car.rotation * carRot);
                return t;
            }
            GameObject Piece(Transform parent, string n, Mesh mesh, Material mat, Vector3 localPos, Vector3 euler, Vector3 scale)
            {
                var go = ModelBuilder.Part(parent, n, mesh, mat, localPos, euler, scale, false);
                go.layer = root.layer;
                var r = go.GetComponent<Renderer>();
                if (r) { r.shadowCastingMode = ShadowCastingMode.Off; rs.Add(r); }
                return go;
            }
            Mesh cube = MeshFactory.Primitive(PrimitiveType.Cube), cyl = MeshFactory.Cylinder, sphere = MeshFactory.Sphere;
            var needleMat = CockpitMat("Needle", new Color(1f, 0.38f, 0.12f), 0f, 0.5f, new Color(1f, 0.32f, 0.08f) * 1.6f);
            var capMat = CockpitMat("NeedleCap", new Color(0.03f, 0.03f, 0.035f), 0.2f, 0.6f);
            var rubber = CockpitMat("Rubber", new Color(0.03f, 0.03f, 0.03f), 0f, 0.25f);
            var steel = CockpitMat("Steel", new Color(0.45f, 0.45f, 0.47f), 0.9f, 0.55f);
            var leather = CockpitMat("Leather", new Color(0.025f, 0.023f, 0.022f), 0f, 0.35f);
            var knobMat = CockpitMat("Knob", new Color(0.02f, 0.02f, 0.022f), 0.1f, 0.75f);

            Vector3 hub = V3(ck.steerHub), axis = V3(ck.steerAxis).normalized;
            bool rhd = ck.drive == "right";
            float side = rhd ? 1f : -1f;                          // towards the driver's door

            // steering wheel: turned about the column through its hub
            Transform steerPivot = null;
            if (steerMesh)
            {
                steerPivot = Node(body, "SteerPivot", hub, Quaternion.identity);
                steerMesh.SetParent(steerPivot, true);
            }
            var eye = Node(body, "Eye", V3(ck.eye), Quaternion.identity);

            // each dial: a face (black, white ticks and numbers, lightly backlit) over the model's plain one, and a
            // needle from the hub to 85% of the dial, pointing at twelve at rest, with a cap over the hub. Both stand
            // well clear of the model's face: its faces are tilted, and needles 4 mm off the centre sank into them.
            var needles = new List<Cockpit.Needle>();
            foreach (var d in drivable && ck.dials != null ? ck.dials : new RealDial[0])   // lit dials only in a car that runs
            {
                Vector3 c = V3(d.centre), n = V3(d.normal).normalized;
                if (n.sqrMagnitude < 0.5f) n = -Vector3.forward;
                var up12 = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
                var face = Node(body, "Face_" + d.kind, c + n * 0.008f, Quaternion.LookRotation(-n, up12));
                Piece(face, "Dial", MeshFactory.Quad, DialFaceMaterial(d.kind), Vector3.zero, Vector3.zero, new Vector3(d.radius * 2.05f, d.radius * 2.05f, 1f));
                var t = Node(body, "Needle_" + d.kind, c + n * 0.012f, Quaternion.LookRotation(-n, up12));
                float r = d.radius, w = Mathf.Max(0.0022f, r * 0.05f);
                Piece(t, "Stick", cube, needleMat, new Vector3(0f, r * 0.33f, 0f), Vector3.zero, new Vector3(w, r * 0.95f, 0.0015f));
                Piece(t, "Cap", cyl, capMat, new Vector3(0f, 0f, -0.0012f), new Vector3(90f, 0f, 0f), new Vector3(r * 0.18f, 0.0012f, r * 0.18f));
                bool big = d.kind == "speed" || d.kind == "rpm";
                needles.Add(new Cockpit.Needle { kind = d.kind, t = t, axis = body.InverseTransformDirection(n), rest = t.localRotation, from = big ? -130f : -50f, to = big ? 130f : 50f });
            }

            // pedals: clutch, brake, gas from left to right; each hangs from a pivot and swings forward
            var pedals = new Transform[3];
            Vector3 box = V3(ck.pedals);
            float[] across = { -0.105f, 0f, 0.105f };
            for (int i = 0; i < 3; i++)
            {
                var p = Node(body, new[] { "Pedal_Clutch", "Pedal_Brake", "Pedal_Gas" }[i], box + new Vector3(across[i], 0.17f, 0.06f), Quaternion.identity);
                Piece(p, "Arm", cube, steel, new Vector3(0f, -0.09f, 0f), Vector3.zero, new Vector3(0.012f, 0.18f, 0.012f));
                Vector3 pad = i == 2 ? new Vector3(0.038f, 0.085f, 0.012f) : new Vector3(0.055f, 0.06f, 0.014f);
                Piece(p, "Pad", cube, rubber, new Vector3(0f, -0.18f, -0.012f), new Vector3(25f, 0f, 0f), pad);
                pedals[i] = p;
            }

            // gear lever: a leather boot, the stick, a knob the hand closes round
            var lever = Node(body, "Lever", V3(ck.lever), Quaternion.identity);
            Piece(lever, "Boot", sphere, leather, Vector3.zero, Vector3.zero, new Vector3(0.09f, 0.035f, 0.11f));
            Piece(lever, "Stick", cyl, steel, new Vector3(0f, 0.075f, 0f), Vector3.zero, new Vector3(0.013f, 0.075f, 0.013f));
            var knob = Piece(lever, "Knob", sphere, knobMat, new Vector3(0f, 0.16f, 0f), Vector3.zero, Vector3.one * 0.045f).transform;

            // the key: in the column on the door side, a little ahead of the wheel; it turns about the car's forward
            Vector3 keyPos = hub - axis * 0.12f + Vector3.right * side * 0.13f - Vector3.up * 0.05f;
            var key = Node(body, "Key", keyPos, Quaternion.identity);
            Piece(key, "Blade", cube, steel, new Vector3(0f, 0f, 0.008f), Vector3.zero, new Vector3(0.006f, 0.016f, 0.02f));
            Piece(key, "Head", cube, knobMat, new Vector3(0f, 0f, -0.012f), Vector3.zero, new Vector3(0.028f, 0.024f, 0.006f));

            if (drivable)
            {
                // a soft fill above the console for the first-person view (the cabin read nearly black in the roof's
                // shadow); the Cockpit turns it on only in that view and fades it with the daylight
                // (first try 1.6 at roof height burnt a white spot into the headlining: lower, softer)
                var lightT = Node(body, "CabinLight", (V3(ck.eye) + new Vector3(-V3(ck.eye).x * 0.6f, -0.08f, 0.3f)), Quaternion.identity);
                var cabin = lightT.gameObject.AddComponent<Light>();
                cabin.type = LightType.Point; cabin.range = 2.2f; cabin.intensity = 0.9f; cabin.shadows = LightShadows.None;
                cabin.color = new Color(1f, 0.96f, 0.9f);
                cabin.enabled = false;

                var c = root.AddComponent<Cockpit>();
                c.cabinLight = cabin;
                c.eye = eye;
                c.steer = steerPivot;
                c.steerAxis = steerPivot ? body.InverseTransformDirection(axis) : Vector3.back;
                c.steerRadius = ck.steerRadius > 0.05f ? ck.steerRadius : 0.19f;
                c.lever = lever; c.knob = knob; c.key = key;
                c.pedals = pedals;
                c.needles = needles.ToArray();
                c.rightHandDrive = rhd;
            }
            return rs;
        }

        static Color Dull(Color c, float a)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            return Color.HSVToRGB(h, s * Mathf.Lerp(1f, 0.5f, a), v * Mathf.Lerp(1f, 0.68f, a));
        }

        /// <summary>Game material for one of car_gen.py's slots. No outlines (art direction, ART002).</summary>
        static Material SlotMaterial(string slot, Color paint, State st)
        {
            Color rust = new Color(0.33f, 0.17f, 0.085f);
            bool worn = st == State.Worn, wreck = st == State.Wreck, burnt = st == State.Burnt;
            Color soot = new Color(0.07f, 0.064f, 0.058f);
            switch (slot)
            {
                case "Paint":
                    if (burnt) return MaterialLibrary.Toon(soot, 0f, 0.05f);
                    if (wreck) return MaterialLibrary.Toon(Color.Lerp(Dull(paint, 0.85f), rust, 0.42f), 0f, 0.08f);
                    if (worn) return MaterialLibrary.Toon(Color.Lerp(Dull(paint, 0.45f), rust, 0.1f), 0f, 0.22f);
                    return MaterialLibrary.Toon(paint, 0f, 0.55f);
                case "Trim": return MaterialLibrary.Toon(burnt ? soot * 0.8f : new Color(0.05f, 0.05f, 0.055f), 0f, 0.1f);
                case "Glass": return MaterialLibrary.Toon(burnt ? new Color(0.02f, 0.02f, 0.02f) : wreck ? new Color(0.05f, 0.06f, 0.065f) : new Color(0.09f, 0.12f, 0.14f), 0f, burnt ? 0f : 0.75f);
                case "Chrome": return MaterialLibrary.Toon(burnt ? soot : wreck ? Color.Lerp(new Color(0.5f, 0.5f, 0.52f), rust, 0.5f) : new Color(0.62f, 0.62f, 0.64f), 0f, 0.8f);
                case "Headlight": return MaterialLibrary.Toon(burnt ? soot : new Color(0.93f, 0.91f, 0.8f), 0f, 0.7f, wreck || burnt ? 0f : 0.15f);
                case "Taillight": return MaterialLibrary.Toon(burnt ? soot : new Color(0.5f, 0.04f, 0.03f), 0f, 0.5f);
                case "Indicator": return MaterialLibrary.Toon(burnt ? soot : new Color(0.92f, 0.48f, 0.08f), 0f, 0.5f);
                case "Tyre": return MaterialLibrary.Toon(burnt ? new Color(0.035f, 0.03f, 0.028f) : new Color(0.045f, 0.045f, 0.045f), 0f, 0.04f);
                case "Rim": return MaterialLibrary.Toon(burnt || wreck ? Color.Lerp(new Color(0.4f, 0.4f, 0.42f), rust, burnt ? 0.8f : 0.45f) : new Color(0.46f, 0.47f, 0.49f), 0f, 0.4f);
                case "PlateFront": return MaterialLibrary.Toon(burnt ? soot : new Color(0.86f, 0.86f, 0.83f), 0f, 0.2f);
                case "PlateRear": return MaterialLibrary.Toon(burnt ? soot : new Color(0.93f, 0.74f, 0.1f), 0f, 0.2f);
                case "Interior": return MaterialLibrary.Toon(burnt ? soot * 0.6f : new Color(0.075f, 0.068f, 0.062f), 0f, 0f);
                case "LightBlue": return MaterialLibrary.Toon(new Color(0.12f, 0.3f, 1f), 0f, 0.6f, wreck ? 0f : 0.5f);
                case "PoliceBlue": return MaterialLibrary.Toon(burnt ? soot : Color.Lerp(new Color(0.05f, 0.1f, 0.5f), rust, wreck ? 0.3f : 0f), 0f, 0.4f);
                case "PoliceYellow": return MaterialLibrary.Toon(burnt ? soot : Color.Lerp(new Color(0.95f, 0.8f, 0.1f), rust, wreck ? 0.3f : 0f), 0f, 0.4f);
            }
            return MaterialLibrary.Toon(paint, 0f, 0.3f);
        }

        /// <summary>One car from the Blender set (not saved). Wheels on y = 0, nose toward +Z.</summary>
        public static GameObject BuildBlenderCar(BuildCtx ctx, Model m, int colourIndex, State state, string name, bool boot)
        {
            var real = m as RealCar;
            RealData data = null;
            var asset = real != null ? ImportReal(real, out data) : ImportBlender(m.style);
            if (!asset) return null;
            // Driven only from a driver's seat: a car with no interior to sit in stays parked (the W124 model has none,
            // the W123's is one baked mesh, the van and the police car are low-poly shells). Sixth playtest: "some cars
            // drive in first person, others only in third"; every car you can drive now has its cockpit.
            bool hasCockpit = real != null && data != null && data.hasCockpit && data.cockpit != null && data.cockpit.eye != null && data.cockpit.eye.Length == 3;
            bool drivable = (state == State.Good || state == State.Worn) && hasCockpit;
            var root = new GameObject(name) { layer = drivable ? Layers.Vehicle : Layers.Default };
            var model = (GameObject)Object.Instantiate(asset);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;

            // found by name at any depth: the FBX importer may or may not keep the exported root empty
            Transform Deep(string n) => model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
            Transform W(string k) => Deep("Wheel_" + k);
            Transform fl = W("FL"), fr = W("FR"), rl = W("RL"), rr = W("RR");
            if (!fl || !fr || !rl || !rr) { Debug.LogWarning($"[Cars] {m.style}: wheels missing in the FBX"); Object.DestroyImmediate(root); return null; }
            // the export should put the nose toward +Z and the left wheels at -X; check it rather than trust it
            Vector3 fwd = (fl.position + fr.position - rl.position - rr.position) * 0.5f;
            if (Vector3.Dot(fwd, Vector3.forward) < 0f)
            {
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                Debug.LogWarning($"[Cars] {m.style}: nose pointed -Z after import; turned 180");
            }
            if (fl.position.x > 0f) Debug.LogError($"[Cars] {m.style}: Wheel_FL is on the right (x {fl.position.x:0.00}); the export axes are wrong");

            // pivots with the car's own axes: the wheels spin about local X and steer about Y; the body leans
            float radius = 0.3f;
            var wheelPivots = new Transform[4];
            var wheels = new[] { fl, fr, rl, rr };
            string[] keys = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                var piv = new GameObject("WheelPivot_" + keys[i]).transform;
                piv.SetParent(root.transform, false);
                piv.position = wheels[i].position;
                piv.rotation = root.transform.rotation;
                wheels[i].SetParent(piv, true);
                wheelPivots[i] = piv;
                // The exporter's "apply transform" moves meshes parented to an off-origin empty: the wheel meshes
                // came in about 1.8 m away from their empties, so parked cars had wheels floating in the cabin and
                // driven ones swung them round the axle (QA 2026-11-29). The empty marks the true wheel centre, so
                // each wheel mesh is moved onto it.
                foreach (var r in wheels[i].GetComponentsInChildren<MeshRenderer>(true))
                {
                    Vector3 off = piv.position - r.bounds.center;
                    if (off.sqrMagnitude > 0.0004f)
                    {
                        r.transform.position += off;
                        if (i == 0 && r.name.EndsWith("_LOD0")) Debug.Log($"[Cars] {m.style}: wheel meshes re-centred on their axles (were {off.magnitude:0.00} m off)");
                    }
                }
                var wr = wheels[i].GetComponentInChildren<MeshRenderer>();
                if (wr) radius = wr.bounds.extents.y;
            }
            var body = new GameObject("BodyPivot").transform;
            body.SetParent(root.transform, false);
            body.localPosition = new Vector3(0f, radius, 0f);      // leans about the axle line
            var steerT = Deep("Steer");                            // a real car's steering wheel (VEH005)
            if (steerT) steerT.SetParent(body, true);
            for (int lod = 0; lod < 3; lod++)
            {
                var b = Deep("Body_LOD" + lod);
                if (b) b.SetParent(body, true);
            }

            // game materials by slot name: the toon slots for the Blender set, the model's own look for the real cars
            Color paint = m.colours[Mathf.Clamp(colourIndex, 0, m.colours.Length - 1)];
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string slot = mats[i] ? mats[i].name.Replace(" (Instance)", "") : "Paint";
                    mats[i] = real != null ? RealMaterial(real, data, slot, paint, colourIndex, state) : SlotMaterial(slot, paint, state);
                }
                r.sharedMaterials = mats;
                r.gameObject.layer = root.layer;
            }

            // the cockpit (after the material swap: its parts have their own materials)
            var near = new List<Renderer>();
            if (steerT) near.AddRange(steerT.GetComponentsInChildren<Renderer>());
            if (real != null && data.hasCockpit && data.cockpit != null && data.cockpit.eye != null && data.cockpit.eye.Length == 3)
                near.AddRange(BuildCockpit(root, body, steerT, data.cockpit, drivable));

            // detail levels: near (full body and wheels), mid, far (the far body keeps the mid wheels)
            var lg = root.AddComponent<LODGroup>();
            Renderer[] Rs(string bodyName, string wheelSuffix)
            {
                var list = new List<Renderer>();
                var bodyT = body.Find(bodyName);
                if (bodyT) list.AddRange(bodyT.GetComponentsInChildren<Renderer>());
                foreach (var w in wheels) { var t = w.Find(w.name + wheelSuffix); if (t) list.AddRange(t.GetComponentsInChildren<Renderer>()); }
                return list.ToArray();
            }
            var far = Rs("Body_LOD2", "_LOD1");
            foreach (var r in far) r.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var w in wheels) { var t = w.Find(w.name + "_LOD1"); if (t) foreach (var r in t.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On; }
            lg.SetLODs(new[]
            {
                new LOD(0.30f, Rs("Body_LOD0", "_LOD0").Concat(near).ToArray()),
                new LOD(0.10f, Rs("Body_LOD1", "_LOD1")),
                new LOD(0.012f, far),
            });
            lg.fadeMode = LODFadeMode.None;

            // size from the near body
            var nearBody = body.Find("Body_LOD0");
            var bounds = nearBody ? nearBody.GetComponent<Renderer>().bounds : new Bounds(Vector3.up, new Vector3(1.7f, 1.4f, 4.4f));
            Vector3 half = bounds.extents;
            float height = bounds.max.y;
            // a car lying on its side or nose-up means the export axes are wrong: say so loudly
            if (bounds.size.z < bounds.size.y || bounds.size.z < bounds.size.x || bounds.min.y < -0.05f)
                Debug.LogError($"[Cars] {m.style}: odd body bounds {bounds.size} (min y {bounds.min.y:0.00}); check the FBX axes");

            if (state == State.Wreck || state == State.Burnt)
            {
                // flat or gone tyres, the body sagging and leaning
                body.localPosition += Vector3.down * (state == State.Burnt ? 0.12f : 0.07f);
                body.localRotation = Quaternion.Euler(ctx.R(-2f, 2f), 0f, ctx.R(-3.5f, 3.5f));
                for (int i = 0; i < 4; i++)
                {
                    wheelPivots[i].localScale = new Vector3(1f, state == State.Burnt ? 0.8f : 0.86f, 1f);
                    wheelPivots[i].localPosition += Vector3.down * radius * (state == State.Burnt ? 0.2f : 0.14f);
                    wheelPivots[i].localRotation = Quaternion.Euler(0f, i < 2 ? ctx.R(-20f, 20f) : 0f, 0f);
                }
                if (state == State.Burnt || ctx.Chance(0.35f))
                {
                    // one wheel missing: the corner drops onto the hub
                    int gone = ctx.Ri(0, 4);
                    wheelPivots[gone].gameObject.SetActive(false);
                    body.localRotation *= Quaternion.Euler(gone < 2 ? 2.5f : -2.5f, 0f, gone % 2 == 0 ? 2.5f : -2.5f);
                }
            }

            var bc = root.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, height * 0.5f + 0.1f, bounds.center.z);
            bc.size = new Vector3(half.x * 2f * 0.94f, height - 0.2f, half.z * 2f * 0.97f);

            if (drivable)
            {
                var v = root.AddComponent<Vehicle>();
                v.displayName = real != null ? real.displayName : m.style == "Police" ? "Police Car" : m.style;
                v.halfExtents = new Vector3(half.x, height * 0.5f, half.z);
                v.maxSpeed = m.maxSpeed;
                v.peakTorque = real != null && real.torque > 0f ? real.torque : 165f * Mathf.Pow(m.maxSpeed / 15f, 1.5f);
                v.diesel = real != null && real.diesel;
                v.mass = m.mass;
                v.wheelRadius = radius;
                v.wheelVisualRadius = radius;
                v.wheelbase = Mathf.Abs(wheelPivots[0].localPosition.z - wheelPivots[2].localPosition.z);
                v.wheelFL = wheelPivots[0]; v.wheelFR = wheelPivots[1]; v.wheelRL = wheelPivots[2]; v.wheelRR = wheelPivots[3];
                v.bodyPivot = body;
                v.partsNeeded = state == State.Worn ? 2 : 0;
                v.condition = state == State.Worn ? 0.5f : 0.9f;
                v.fuel = state == State.Worn ? 0.1f : 0.3f;
                var rb = root.AddComponent<Rigidbody>();
                rb.isKinematic = true; rb.useGravity = false;
                var ob = root.AddComponent<NavMeshObstacle>();
                ob.shape = NavMeshObstacleShape.Box;
                ob.center = bc.center; ob.size = bc.size;
                ob.carving = true; ob.carveOnlyStationary = true;
            }
            if (boot)
            {
                var bootGo = new GameObject("Boot") { layer = Layers.Interactable };
                bootGo.transform.SetParent(root.transform, false);
                bootGo.transform.localPosition = new Vector3(0f, height * 0.45f, bounds.min.z - 0.12f);
                var tc = bootGo.AddComponent<BoxCollider>();
                tc.isTrigger = true;
                tc.size = new Vector3(half.x * 1.7f, height * 0.6f, 0.5f);
                BuildKit.Container(ctx, bootGo, m.style == "Police" ? "lt_police" : "lt_car", m.style == "Police" ? "Police Car Boot" : "Car Boot", 1, 2, null, 0.25f);
            }
            // the imported holder is empty now (bodies and wheels moved under their pivots)
            if (model.GetComponentsInChildren<Renderer>(true).Length == 0) Object.DestroyImmediate(model);
            return root;
        }

        static bool BuildAllBlender(BuildCtx ctx, System.Func<GameObject, GameObject> save, System.Action<string, GameObject, string> register)
        {
            int n = 0, made = 0;
            realMats.Clear();
            var reals = RealCars.Where(RealAvailable).ToArray();
            foreach (var rc in RealCars.Except(reals)) Debug.LogWarning($"[Cars] real car {rc.style} skipped: Car_{rc.style}.fbx or its materials JSON is missing (Tools/Blender/car_prep.py)");
            // With three real models or more, the low-poly saloon, estate and hatchback leave the streets: next to the
            // real cars they looked like toys (in-game shots, 2026-11-29). The van and the police car stay until real
            // ones replace them.
            var blender = reals.Length >= 3 ? Models.Where(m => m.style == "Van").ToArray() : Models;
            var all = blender.Concat(reals).ToArray();
            foreach (var m in all)
            {
                for (int t = 0; t < m.colours.Length; t++)
                {
                    // one colour runs, the rest alternate between "fixable" and "wreck"; an abandoned car never runs
                    bool abandoned = m is RealCar ab && ab.abandoned;
                    State st = t == 0 ? (abandoned ? State.Worn : State.Good) : t % 2 == 1 ? State.Worn : State.Wreck;
                    string name = $"Car_{m.style}_{t + 1}_{st}";
                    var p = save(BuildBlenderCar(ctx, m, t, st, name, n++ % 3 != 2));
                    if (p) { register(name, p, st == State.Good ? "carGood" : st == State.Worn ? "carWorn" : "carWreck"); made++; }
                }
                string wn = $"Car_{m.style}_Wreck";
                var w = save(BuildBlenderCar(ctx, m, ctx.Ri(0, m.colours.Length), State.Wreck, wn, true));
                if (w) { register(wn, w, "carWreck"); made++; }
            }
            int blenderBurnt = reals.Length >= 3 ? 0 : 3;                  // burnt-out shells: the real ones once there are enough
            for (int i = 0; i < blenderBurnt; i++)
            {
                var m = Models[i % Models.Length];
                string bn = $"Car_Burnt_{i + 1}";
                var b = save(BuildBlenderCar(ctx, m, 0, State.Burnt, bn, false));
                if (b) { register(bn, b, "burnt"); made++; }
            }
            foreach (var rc in reals)
            {
                string bn = $"Car_Burnt_{rc.style}";
                var b = save(BuildBlenderCar(ctx, rc, 0, State.Burnt, bn, false));
                if (b) { register(bn, b, "burnt"); made++; }
            }
            var pc = save(BuildBlenderCar(ctx, PoliceModel, 0, State.Good, "PoliceCar", true));
            if (pc) { register("PoliceCar", pc, "police"); made++; }
            var pw = save(BuildBlenderCar(ctx, PoliceModel, 0, State.Wreck, "PoliceCar_Wrecked", true));
            if (pw) { register("PoliceCar_Wrecked", pw, "police"); made++; }
            int expected = all.Sum(m => m.colours.Length + 1) + blenderBurnt + reals.Length + 2;
            if (made < expected)
                Debug.LogError($"[Cars] only {made} of {expected} car prefabs were built (a part name in an FBX did not match?)");
            else Debug.Log($"[Cars] {made} car prefabs from {all.Length} models ({string.Join(", ", all.Select(m => m.style))}), {realMats.Count} real-car materials");
            return made > 0;
        }

        /// <summary>Bakes every car prefab and hands each to <paramref name="register"/> with the list it belongs to ("carGood", "carWorn", "carWreck", "burnt", "police").</summary>
        public static bool BuildAll(BuildCtx ctx, string genDir, System.Action<string, GameObject, string> register)
        {
            GameObject SaveCar(GameObject go)
            {
                if (!go) return null;
                if (!go.GetComponent<Vehicle>())
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (t.name != "Boot") GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                return PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Props/Cars/{go.name}.prefab", false);
            }
            if (BlenderAvailable && BuildAllBlender(ctx, SaveCar, register)) return true;
            if (!Available) { Debug.LogWarning("[Cars] PSX car pack missing: keeping the block cars"); return false; }
            GameObject Save(GameObject go)
            {
                if (!go) return null;
                // wrecks never move: let them batch and occlude like the rest of the scenery
                if (!go.GetComponent<Vehicle>())
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (t.name != "Boot") GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                return PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Props/Cars/{go.name}.prefab", false);
            }
            int n = 0;
            foreach (var s in Specs)
            {
                for (int t = 0; t < s.textures.Length; t++)
                {
                    // one colour runs, the rest alternate between "fixable" and "wreck"
                    State st = t == 0 ? State.Good : t % 2 == 1 ? State.Worn : State.Wreck;
                    string name = $"Car_{s.name.Replace(" ", "")}_{t + 1}_{st}";
                    var p = Save(BuildCar(ctx, s, t, st, name, n++ % 3 != 2, genDir));
                    if (p) register(name, p, st == State.Good ? "carGood" : st == State.Worn ? "carWorn" : "carWreck");
                }
                // and a wreck of the first colour, so every style shows up dead somewhere
                string wn = $"Car_{s.name.Replace(" ", "")}_Wreck";
                var w = Save(BuildCar(ctx, s, 0, State.Wreck, wn, true, genDir));
                if (w) register(wn, w, "carWreck");
            }
            for (int i = 0; i < 3; i++)
            {
                string bn = $"Car_Burnt_{i + 1}";
                var b = Save(BuildCar(ctx, Burnt, 0, State.Burnt, bn, false, genDir));
                if (b) register(bn, b, "burnt");
            }
            var pc = Save(BuildCar(ctx, Police, 0, State.Good, "PoliceCar", true, genDir));
            if (pc) register("PoliceCar", pc, "police");
            var pw = Save(BuildCar(ctx, Police, 0, State.Wreck, "PoliceCar_Wrecked", true, genDir));
            if (pw) register("PoliceCar_Wrecked", pw, "police");
            return true;
        }

        // ------------------------------------------------------------------ probe (batch: -executeMethod ZS.EditorTools.CarImporter.BatchProbe)
        public static void BatchProbe()
        {
            try { Probe(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ------------------------------------------------------------------ real-car probe (batch: -executeMethod ZS.EditorTools.CarImporter.BatchProbeReal)
        public static void BatchProbeReal()
        {
            try { ProbeReal(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>Builds every real car in its four states, lit by a sun and a sky (the paint and glass need something
        /// to reflect), and saves Logs/Shots/cars/real_cars.png: a three-quarter view of each, then close-ups of the
        /// first car's front wheel and its cabin through the side window.</summary>
        [MenuItem("Zombie Survival/Cars/Probe Real Cars", priority = 83)]
        public static void ProbeReal()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots/cars"));
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MaterialLibrary.ClearCache();
            realMats.Clear();
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.4f; sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(42f, 140f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.skybox = new Material(Shader.Find("Skybox/Procedural"));
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            DynamicGI.UpdateEnvironment();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(40f, 1f, 4f);
            ground.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.42f, 0.42f, 0.41f) };
            var ctx = new BuildCtx { cat = ItemCatalogBuilder.Build(false) };
            var tiles = new List<Texture2D>();
            int k = 0;
            GameObject first = null;
            // a throwaway frame first: the first render comes out with a black ground and dark chrome (the sky
            // reflection isn't ready yet), which made the first car look different from run to run
            Object.DestroyImmediate(WeaponImporter.Render(new Vector3(0f, 1f, -5f), Vector3.forward, Vector3.up, 0f, 40f, 64, 36));
            foreach (var rc in RealCars.Where(RealAvailable))
                foreach (var st in new[] { State.Good, State.Worn, State.Wreck, State.Burnt })
                {
                    var go = BuildBlenderCar(ctx, rc, st == State.Good ? 0 : 1, st, $"probe_{rc.style}_{st}", false);
                    if (!go) continue;
                    go.transform.position = new Vector3(k++ * 12f - 100f, 0f, 0f);
                    if (!first) first = go;
                    var c = go.transform.position + Vector3.up * 0.7f;
                    var d = new Vector3(-0.8f, -0.25f, -1f).normalized;              // from ahead and to the car's right
                    tiles.Add(WeaponImporter.Render(c - d * 7.2f, d, Vector3.up, 0f, 40f, 640, 360));
                    var v = go.GetComponent<Vehicle>();
                    Debug.Log($"[Cars] probe {go.name}: {go.GetComponentsInChildren<Renderer>().Length} renderers, " +
                              (v ? $"{v.displayName}, half {v.halfExtents}, wheel radius {v.wheelRadius:0.000}, wheelbase {v.wheelbase:0.00}" : "scenery"));
                }
            // the cockpits from the driver's eyes: ahead, then down at the lever and the pedals
            var cockpitTiles = new List<Texture2D>();
            foreach (var c in Object.FindObjectsByType<Cockpit>(FindObjectsSortMode.None))
            {
                if (!c.gameObject.name.EndsWith("_Good") || !c.eye) continue;
                if (c.cabinLight) c.cabinLight.enabled = true;                     // as in the first-person view
                var fwd = c.transform.forward;
                cockpitTiles.Add(WeaponImporter.Render(c.eye.position, (fwd - c.transform.up * 0.17f).normalized, Vector3.up, 0f, 70f, 640, 360));
                var down = (fwd * 0.65f - c.transform.up * 0.75f + c.transform.right * (c.rightHandDrive ? -0.35f : 0.35f)).normalized;
                cockpitTiles.Add(WeaponImporter.Render(c.eye.position, down, Vector3.up, 0f, 70f, 640, 360));
                var dial = c.needles.Length > 0 ? c.needles[0].t : null;          // the dials up close, through the wheel
                if (dial) cockpitTiles.Add(WeaponImporter.Render(c.eye.position, (dial.position - c.eye.position).normalized, Vector3.up, 0f, 24f, 640, 360));
                if (c.cabinLight) c.cabinLight.enabled = false;
                Debug.Log($"[Cars] cockpit {c.gameObject.name}: {(c.rightHandDrive ? "right" : "left")}-hand drive, {c.needles.Length} needles, wheel radius {c.steerRadius:0.000}, eye {c.eye.position.y - c.transform.position.y:0.00} m up");
            }
            if (cockpitTiles.Count > 0) WeaponImporter.SaveSheetTo(Path.Combine(dir, "real_cockpits.png"), cockpitTiles, 3);
            if (first)
            {
                var fr = first.transform.Find("WheelPivot_FR");
                if (fr) tiles.Add(WeaponImporter.Render(fr.position + new Vector3(1.6f, 0.25f, 0.9f), (fr.position - (fr.position + new Vector3(1.6f, 0.25f, 0.9f))).normalized, Vector3.up, 0f, 40f, 640, 360));
                var eye = first.transform.position + new Vector3(1.7f, 1.25f, 0.2f);
                tiles.Add(WeaponImporter.Render(eye, (first.transform.position + new Vector3(0f, 0.85f, 0.2f) - eye).normalized, Vector3.up, 0f, 55f, 640, 360));
            }
            WeaponImporter.SaveSheetTo(Path.Combine(dir, "real_cars.png"), tiles, 4);
            AssetDatabase.SaveAssets();
            Debug.Log("[Cars] real-car probe done → " + dir);
        }

        [MenuItem("Zombie Survival/Cars/Probe Car Models", priority = 82)]
        public static void Probe()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots/cars"));
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MaterialLibrary.ClearCache();
            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.1f;
            lightGo.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);
            var ctx = new BuildCtx { cat = ItemCatalogBuilder.Build(false) };
            string gen = "Assets/_Project/Art/Cars/ProbeGen";
            PrototypeBuilder.EnsureFolder(gen);
            var tiles = new List<Texture2D>();
            var all = Specs.Concat(new[] { Police, Burnt }).ToArray();
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                var state = s == Burnt ? State.Burnt : i % 3 == 0 ? State.Good : i % 3 == 1 ? State.Worn : State.Wreck;
                var go = BuildCar(ctx, s, 0, state, "probe_" + s.name, false, gen);
                if (!go) continue;
                go.transform.position = new Vector3(i * 40f, 0f, i * 40f);
                var c = go.transform.position + Vector3.up * 0.9f;
                // side on (nose should point right), then a three-quarter view from the front
                tiles.Add(WeaponImporter.Render(c, Vector3.left, Vector3.up, 2.2f, 0f, 560, 300));
                tiles.Add(WeaponImporter.Render(c, new Vector3(-0.7f, -0.35f, -1f).normalized, Vector3.up, 2.6f, 0f, 560, 300));
                var v = go.GetComponent<Vehicle>();
                Debug.Log($"[Cars] {s.name}: {state}, half {(v ? v.halfExtents.ToString() : go.GetComponent<BoxCollider>().size.ToString())}");
            }
            WeaponImporter.SaveSheetTo(Path.Combine(dir, "cars.png"), tiles, 4);
            AssetDatabase.DeleteAsset(gen);
            Debug.Log("[Cars] probe done → " + dir);
        }
    }
}
