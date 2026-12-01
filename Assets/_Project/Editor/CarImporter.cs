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
            /// <summary>Paint shine (1 = the usual): a low-poly body with hard-edged normals turns a glossy paint into
            /// patchy chrome (the estate in the first probe), so it gets a satin one.</summary>
            public float gloss = 1f;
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
            // remaster: the cars a Welsh street actually has. A 2000s supermini (1.4 petrol): moondust silver, colorado
            // red, panther black, aquarius blue
            new RealCar("FiestaMk5", "Corran Pippa 1.4", 16f, 1080f, 124f, C(150, 154, 158), C(150, 20, 24), C(18, 18, 20), C(34, 70, 140)),
            // a short-wheelbase farm 4x4 (2.5 diesel): coniston green, alaska white, arles blue, beige
            new RealCar("Defender90", "Rhos Ranger 90", 14.5f, 1850f, 300f, C(30, 52, 38), C(214, 214, 206), C(32, 44, 70), C(170, 156, 120)) { diesel = true },
            // a long-wheelbase builder's minibus (2.4 diesel): frozen white, moondust silver, deep navy, red
            new RealCar("Transit", "Corran Courier LWB", 14f, 2300f, 375f, C(222, 222, 216), C(150, 154, 158), C(22, 30, 58), C(140, 22, 22)) { diesel = true },
            // a 2000s family estate (no usable cabin: parked and wrecked only): silver, black, white, blue-grey
            new RealCar("Wagon", "Vassen Kombi", 16f, 1500f, 280f, C(160, 162, 164), C(18, 18, 20), C(220, 220, 216), C(64, 76, 92)) { gloss = 0.5f },
        };
        /// <summary>The real UK police car (livery in its own materials, no usable cabin): parked and wrecked only.</summary>
        static readonly RealCar PoliceReal = new RealCar("FocusPolice", "Police Car", 18f, 1400f, 250f, Color.white);

        /// <summary>Big vehicles seen only as scenery (remaster): the Blender step's "static" mode, no wheels or cabin.
        /// list = the placement list they join; key = the prefab name the map builder looks up.</summary>
        public class StaticVehicle { public string style, key, list; public StaticVehicle(string style, string key, string list) { this.style = style; this.key = key; this.list = list; } }
        public static readonly StaticVehicle[] StaticVehicles =
        {
            new StaticVehicle("Ambulance", "Ambulance", "emergency"),
            new StaticVehicle("BusSingle", "Bus", "bus"),
            new StaticVehicle("ArmyTruck", "MilitaryTruck", "military"),
            new StaticVehicle("FireEngine", "FireEngine", "emergency"),
        };

        static bool RealAvailable(RealCar c) => File.Exists(Path.Combine(BlenderSrc, $"Car_{c.style}.fbx")) && File.Exists(Path.Combine(BlenderSrc, $"Car_{c.style}.materials.json"));

#pragma warning disable 0649   // filled by JsonUtility
        [System.Serializable] class RealMat { public string name, role, alphaMode, baseMap, normalMap, msMap, lamp; public float[] baseColor; public float metallic, roughness, alpha = 1f; public bool transparent; }
        [System.Serializable] class RealDial { public string kind; public float[] centre, normal; public float radius; }
        [System.Serializable] class RealCockpit { public float[] steerHub, steerAxis, eye, pedals, lever, rimCentre; public float steerRadius, rimRadius, rimTube; public RealDial[] dials; public string drive; }
        /// <summary>A lamp from the Blender step (remaster): head, tail, indicator or reverse, in car coordinates.</summary>
        [System.Serializable] class RealLight { public string kind; public float[] pos; public float size; }
        [System.Serializable] class RealData { public string name; public float length, wheelRadius; public bool interior, hasCockpit, @static; public RealCockpit cockpit; public RealMat[] materials; public RealLight[] lights; }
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
                metal = burnt ? 0f : 0.3f * car.gloss;
                smooth = (burnt ? 0.05f : wreck ? 0.22f : worn ? 0.5f : 0.86f) * car.gloss;     // clean paint is glossy; neglect dulls it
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
            // lamps (remaster): emission is on but black; VehicleLights lights each lens per renderer (brake, reverse,
            // indicators, hazards, headlights) with a property block, so the shared material stays shared
            // (not quite black: URP's material check turns _EMISSION off on any material whose emission is black, and
            // the lit lenses then stayed dark in play; the first test run stripped it from every lamp material)
            if (!burnt && LampKind(rm) != null)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(0.002f, 0.002f, 0.002f));
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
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
            if (!burnt && LampKind(rm) != null) lampMats[mat] = LampKind(rm);
            return mat;
        }

        /// <summary>The lamp a material is (the Blender step's "lamp" field: head, tail, indicator, reverse), or null.</summary>
        static string LampKind(RealMat rm) => rm != null && !string.IsNullOrEmpty(rm.lamp) ? rm.lamp : null;
        static readonly Dictionary<Material, string> lampMats = new Dictionary<Material, string>();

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
        /// <summary>
        /// A turned part for the cockpit: a profile (radius, height) revolved about Y, squashed front to back if asked,
        /// saved once as an asset so the prefabs keep it (rework 2: the art audit found Unity's primitive spheres as
        /// the gear knob and gaiter, which the driver stares at).
        /// </summary>
        static Mesh CockpitLathe(string name, Vector2[] profile, int seg, float squashZ = 1f)
        {
            string dir = "Assets/_Project/Art/Rework2/vehicles/Meshes", path = $"{dir}/{name}.asset";
            var have = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (have) return have;
            PrototypeBuilder.EnsureFolder(dir);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int rows = profile.Length;
            for (int i = 0; i < rows; i++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = s * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * profile[i].x, profile[i].y, Mathf.Sin(a) * profile[i].x * squashZ));
                    uv.Add(new Vector2(s / (float)seg, i / (float)(rows - 1)));
                }
            for (int i = 0; i < rows - 1; i++)
                for (int s = 0; s < seg; s++)
                {
                    int a0 = i * (seg + 1) + s, a1 = a0 + 1, b0 = a0 + seg + 1, b1 = b0 + 1;
                    tri.Add(a0); tri.Add(b0); tri.Add(a1); tri.Add(a1); tri.Add(b0); tri.Add(b1);
                }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals();
            // the faces must look out: compare one face's normal with the way out from the axis, flip if needed
            int mid = (rows / 2) * (seg + 1);
            Vector3 outward = new Vector3(v[mid].x, 0f, v[mid].z);
            if (outward.sqrMagnitude > 1e-8f && Vector3.Dot(m.normals[mid], outward) < 0f)
            {
                for (int k = 0; k < tri.Count; k += 3) { int t = tri[k + 1]; tri[k + 1] = tri[k + 2]; tri[k + 2] = t; }
                m.SetTriangles(tri, 0); m.RecalculateNormals();
            }
            m.RecalculateBounds(); m.RecalculateTangents();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>A rounded block for the pedal pads, saved once as an asset (sizes in metres).</summary>
        static Mesh CockpitBlock(string name, Vector3 size, float radius)
        {
            string dir = "Assets/_Project/Art/Rework2/vehicles/Meshes", path = $"{dir}/{name}.asset";
            var have = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (have) return have;
            PrototypeBuilder.EnsureFolder(dir);
            var m = Object.Instantiate(MeshFactory.RoundedBox(size, radius, 2));
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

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
            // inside the style contract's albedo range (sRGB 40-235; metals reflect at least half the light): the
            // first set was sRGB 5-8, under the audit's error floor (rework 2)
            var capMat = CockpitMat("NeedleCap", new Color(0.17f, 0.17f, 0.18f), 0.2f, 0.6f);
            var rubber = CockpitMat("Rubber", new Color(0.17f, 0.17f, 0.17f), 0f, 0.25f);
            var steel = CockpitMat("Steel", new Color(0.74f, 0.74f, 0.76f), 0.9f, 0.55f);
            var leather = CockpitMat("Leather", new Color(0.18f, 0.165f, 0.155f), 0f, 0.35f);
            var knobMat = CockpitMat("Knob", new Color(0.17f, 0.17f, 0.18f), 0.1f, 0.75f);
            // modelled knob, gaiter and pads (no primitive spheres): a turned knob on a neck, a stitched leather
            // bellows round the lever, rubber pads with rounded edges
            var knobMesh = CockpitLathe("CockpitGearKnob", new[]
            {
                new Vector2(0.006f, 0f), new Vector2(0.009f, 0.003f), new Vector2(0.013f, 0.008f), new Vector2(0.017f, 0.015f),
                new Vector2(0.0205f, 0.023f), new Vector2(0.0215f, 0.030f), new Vector2(0.020f, 0.038f), new Vector2(0.016f, 0.045f),
                new Vector2(0.010f, 0.049f), new Vector2(0.004f, 0.0505f), new Vector2(0f, 0.051f),
            }, 24);
            var bootMesh = CockpitLathe("CockpitGaiter", new[]
            {
                new Vector2(0.050f, -0.006f), new Vector2(0.048f, 0.004f), new Vector2(0.041f, 0.009f), new Vector2(0.043f, 0.015f),
                new Vector2(0.035f, 0.021f), new Vector2(0.037f, 0.027f), new Vector2(0.028f, 0.033f), new Vector2(0.030f, 0.039f),
                new Vector2(0.021f, 0.045f), new Vector2(0.022f, 0.050f), new Vector2(0.012f, 0.057f), new Vector2(0.0075f, 0.062f),
            }, 28, 1.25f);
            var padMesh = CockpitBlock("CockpitPedalPad", new Vector3(0.055f, 0.06f, 0.014f), 0.004f);
            var gasPadMesh = CockpitBlock("CockpitGasPad", new Vector3(0.038f, 0.085f, 0.012f), 0.004f);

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
                Piece(p, "Pad", i == 2 ? gasPadMesh : padMesh, rubber, new Vector3(0f, -0.18f, -0.012f), new Vector3(25f, 0f, 0f), Vector3.one);
                pedals[i] = p;
            }

            // gear lever: a leather boot, the stick, a knob the hand closes round
            var lever = Node(body, "Lever", V3(ck.lever), Quaternion.identity);
            Piece(lever, "Boot", bootMesh, leather, Vector3.zero, Vector3.zero, Vector3.one);
            Piece(lever, "Stick", cyl, steel, new Vector3(0f, 0.08f, 0f), Vector3.zero, new Vector3(0.012f, 0.065f, 0.012f));
            // the knob's base sits on the stick; its middle (where the hand closes) stays where the old sphere's was
            Piece(lever, "KnobShape", knobMesh, knobMat, new Vector3(0f, 0.137f, 0f), Vector3.zero, Vector3.one);
            var knob = Node(lever, "Knob", car.InverseTransformPoint(lever.TransformPoint(new Vector3(0f, 0.16f, 0f))), Quaternion.Inverse(car.rotation) * lever.rotation);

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
                // rework 3 (VEH009): the rim's tube as the Blender step measured it, so the hands close round the tube
                // rather than a circle at the outer edge (and, on the E39, 6 cm behind the rim)
                if (steerPivot && ck.rimCentre != null && ck.rimCentre.Length == 3 && ck.rimRadius > 0.05f)
                {
                    c.rimCentre = steerPivot.InverseTransformPoint(car.TransformPoint(V3(ck.rimCentre)));
                    c.rimRadius = ck.rimRadius;
                    c.rimTube = ck.rimTube;
                }
                else Debug.LogError($"[Cars] {root.name}: the cockpit data has no rim measurement (rerun Tools/Blender/car_prep.py)");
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
            // remaster: lamps on every real car that isn't burnt out, damage anchors on the ones you can drive
            if (real != null && data != null && state != State.Burnt) AddLights(ctx, root, body, data, state, drivable, bounds);
            if (real != null && data != null && drivable) AddDamage(root, body, bounds, data);
            // rework 2 (VEH007): the hull zombies are kept out of, measured from the drawn body and wheels now, while
            // the meshes can be read (a player can't: it would fall back to a box)
            if (drivable)
            {
                var vzc = root.AddComponent<VehicleZombies>();
                if (!vzc.MeasureHull()) Debug.LogError($"[Cars] {root.name}: the zombie hull could not be measured");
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

        // ------------------------------------------------------------------ remaster: lamps, damage, big vehicles
        const string FxDir = "Assets/_Project/Art/Remaster/vehicles";

        static void ClearCaches() { realMats.Clear(); lampMats.Clear(); }

        /// <summary>
        /// The car's lamps (VehicleLights): two headlamp spots with the halogen cookie at the Blender step's head
        /// positions (falling back to the body's front corners), and every lens slot of the near and mid bodies by its
        /// lamp kind. Parked cars get an alarm (a working battery: all running cars, a third of the wrecks), and some
        /// abandoned ones blink their hazards.
        /// </summary>
        static void AddLights(BuildCtx ctx, GameObject root, Transform body, RealData data, State st, bool drivable, Bounds bounds)
        {
            var vl = root.AddComponent<VehicleLights>();
            var car = root.transform;
            // lens slots on the near and mid bodies
            var lenses = new List<VehicleLights.Lens>();
            foreach (var lod in new[] { "Body_LOD0", "Body_LOD1" })
            {
                var b = body.Find(lod);
                var r = b ? b.GetComponent<MeshRenderer>() : null;
                if (!r) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i] || !lampMats.TryGetValue(mats[i], out var kind)) continue;
                    var k = kind == "head" ? VehicleLights.Kind.Head : kind == "tail" ? VehicleLights.Kind.Tail : kind == "reverse" ? VehicleLights.Kind.Reverse : VehicleLights.Kind.Indicator;
                    lenses.Add(new VehicleLights.Lens { renderer = r, index = i, kind = k });
                }
            }
            // lamps painted into a texture atlas have no lens material of their own (the Fiesta, the van): a soft glow
            // at each lamp the Blender step placed, black until lit, stands in for every kind with no lens slot
            Material glow = null;
            foreach (var lt in data.lights ?? new RealLight[0])
            {
                if (lt.pos == null || lt.pos.Length != 3) continue;
                var k = lt.kind == "head" ? VehicleLights.Kind.Head : lt.kind == "tail" ? VehicleLights.Kind.Tail : lt.kind == "reverse" ? VehicleLights.Kind.Reverse : VehicleLights.Kind.Indicator;
                if (lenses.Any(x => x.kind == k && !(x.renderer && x.renderer.name == "LampGlow"))) continue;
                if (!glow) glow = FxMaterial("Glow");
                Vector3 lp = V3(lt.pos);
                Vector3 outward = k == VehicleLights.Kind.Head ? Vector3.forward : k == VehicleLights.Kind.Indicator ? (lp.z >= 0f ? Vector3.forward : Vector3.back) : Vector3.back;
                var g = new GameObject("LampGlow");
                g.transform.SetParent(body, false);
                g.transform.SetPositionAndRotation(car.TransformPoint(lp + outward * 0.02f), car.rotation * Quaternion.LookRotation(outward));
                float s = Mathf.Clamp(lt.size, 0.03f, 0.15f) * (k == VehicleLights.Kind.Head ? 2.6f : 2.2f);
                g.transform.localScale = new Vector3(s, s, 1f);
                g.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Quad;
                var gr = g.AddComponent<MeshRenderer>();
                gr.sharedMaterial = glow;
                gr.shadowCastingMode = ShadowCastingMode.Off; gr.receiveShadows = false;
                g.layer = root.layer;
                lenses.Add(new VehicleLights.Lens { renderer = gr, index = 0, kind = k });
            }
            vl.lenses = lenses.ToArray();
            // the beams: driver's side first (it carries the shadows), aimed 3 degrees down the road
            var heads = (data.lights ?? new RealLight[0]).Where(l => l.kind == "head" && l.pos != null && l.pos.Length == 3).Select(l => V3(l.pos)).ToList();
            if (heads.Count == 0)
            {
                float hy = Mathf.Clamp(bounds.size.y * 0.45f, 0.55f, 1.1f);
                heads.Add(new Vector3(-bounds.extents.x * 0.68f, hy, bounds.max.z - 0.12f));
                heads.Add(new Vector3(bounds.extents.x * 0.68f, hy, bounds.max.z - 0.12f));
            }
            heads.Sort((a, b) => b.x.CompareTo(a.x));                     // right (UK driver's side) first
            var cookieTex = CookieAsset();
            var beams = new List<Light>();
            foreach (var hp in heads.Take(2))
            {
                var t = new GameObject("HeadBeam").transform;
                t.SetParent(body, false);
                t.SetPositionAndRotation(car.TransformPoint(hp + Vector3.forward * 0.05f), car.rotation * Quaternion.Euler(3f, hp.x * 2.5f, 0f));
                var l = t.gameObject.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = 72f; l.innerSpotAngle = 38f; l.range = 55f; l.intensity = 10f;
                l.color = new Color(1f, 0.86f, 0.7f);                    // 3400 K halogen
                l.shadows = LightShadows.None; l.cookie = cookieTex; l.enabled = false;
                l.renderMode = LightRenderMode.ForcePixel;
                beams.Add(l);
            }
            vl.beams = beams.ToArray();
            // the dice come from the prefab's name, not the build's random stream: adding lamps must not move every
            // prop placed after the cars (QA lesson: one draw more reshuffles the whole bake)
            var dice = new System.Random(root.name.Aggregate(17, (h, ch) => unchecked(h * 31 + ch)));
            bool parkedAbandoned = st == State.Worn || st == State.Wreck;
            vl.hazards = !drivable && parkedAbandoned && lenses.Any(x => x.kind == VehicleLights.Kind.Indicator) && dice.NextDouble() < 0.2;
            vl.alarm = st == State.Good || st == State.Worn || dice.NextDouble() < 0.3;
            vl.beamIntensity = 10f; vl.beamRange = 55f;
        }

        /// <summary>The headlamp cookie, saved as a texture asset so the beams keep it in the prefab and the build.</summary>
        static Texture2D CookieAsset()
        {
            string path = $"{FxDir}/HeadlightCookie.png";
            if (!File.Exists(path))
            {
                PrototypeBuilder.EnsureFolder(FxDir);
                File.WriteAllBytes(path, VehicleLights.Cookie().EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (ti.textureType != TextureImporterType.Cookie || ti.wrapMode != TextureWrapMode.Clamp))
            {
                ti.textureType = TextureImporterType.Cookie;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaSource = TextureImporterAlphaSource.FromGrayScale;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// Where damage shows on a drivable car (VehicleDamage): points on the real front surface (bumper, grille,
        /// bonnet) and on the windscreen, found by casting rays at the near body through a temporary mesh collider
        /// (only that collider is tested, so nothing else in the scene can be hit), and the spot under the bonnet the
        /// steam and smoke come from.
        /// </summary>
        static void AddDamage(GameObject root, Transform body, Bounds bounds, RealData data)
        {
            var dmg = root.AddComponent<VehicleDamage>();
            dmg.bloodMat = FxMaterial("Blood"); dmg.crackMat = FxMaterial("Crack"); dmg.smokeMat = FxMaterial("Smoke"); dmg.fireMat = FxMaterial("Fire");
            var lod0 = body.Find("Body_LOD0");
            var mf = lod0 ? lod0.GetComponent<MeshFilter>() : null;
            var car = root.transform;
            var front = new List<Transform>();
            var glass = new List<Transform>();
            Transform Anchor(string n, Vector3 p, Vector3 normal)
            {
                var t = new GameObject(n).transform;
                t.SetParent(body, false);
                t.SetPositionAndRotation(p, Quaternion.LookRotation(normal, car.up));
                return t;
            }
            if (mf && mf.sharedMesh)
            {
                var mc = lod0.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                bool backfaces = Physics.queriesHitBackfaces;
                Physics.queriesHitBackfaces = true;
                Physics.SyncTransforms();
                float hx = bounds.extents.x;
                // the nose: three heights, five places across
                foreach (float y in new[] { 0.42f, 0.62f, 0.82f })
                    foreach (float fx in new[] { -0.62f, -0.3f, 0f, 0.3f, 0.62f })
                    {
                        Vector3 o = car.TransformPoint(new Vector3(fx * hx, y, bounds.max.z + 1.5f));
                        if (mc.Raycast(new Ray(o, -car.forward), out var hit, 3f))
                        {
                            Vector3 n = Vector3.Dot(hit.normal, car.forward) < 0f ? -hit.normal : hit.normal;
                            front.Add(Anchor("Dmg_Front", hit.point, n));
                        }
                    }
                // the bonnet from above, its front half
                foreach (float fz in new[] { 0.25f, 0.55f })
                    foreach (float fx in new[] { -0.4f, 0f, 0.4f })
                    {
                        Vector3 o = car.TransformPoint(new Vector3(fx * hx, bounds.max.y + 1f, bounds.max.z - fz));
                        if (mc.Raycast(new Ray(o, -car.up), out var hit, bounds.size.y + 1.5f) && hit.point.y - car.position.y < 1.35f)
                        {
                            Vector3 n = Vector3.Dot(hit.normal, car.up) < 0f ? -hit.normal : hit.normal;
                            front.Add(Anchor("Dmg_Bonnet", hit.point, n));
                        }
                    }
                // the windscreen from the driver's eyes outwards (the first surface ahead and a little down)
                var ck = data.cockpit;
                Vector3 eye = ck != null && ck.eye != null && ck.eye.Length == 3 ? V3(ck.eye) : new Vector3(0f, 1.2f, 0f);
                foreach (float fx in new[] { 0f, -0.35f, 0.35f })
                {
                    Vector3 o = car.TransformPoint(new Vector3(fx, eye.y, eye.z));
                    Vector3 d = car.TransformDirection(new Vector3(0f, -0.08f, 1f).normalized);
                    if (mc.Raycast(new Ray(o, d), out var hit, 2.5f))
                    {
                        Vector3 n = Vector3.Dot(hit.normal, d) < 0f ? -hit.normal : hit.normal;    // out of the glass
                        glass.Add(Anchor("Dmg_Windscreen", hit.point, n));
                    }
                }
                Physics.queriesHitBackfaces = backfaces;
                Object.DestroyImmediate(mc);
            }
            dmg.front = front.ToArray();
            dmg.windscreen = glass.ToArray();
            var engine = new GameObject("Dmg_Engine").transform;
            engine.SetParent(body, false);
            var bonnet = front.Where(t => t.name == "Dmg_Bonnet").OrderBy(t => Mathf.Abs(car.InverseTransformPoint(t.position).x)).FirstOrDefault();
            engine.position = bonnet ? bonnet.position : car.TransformPoint(new Vector3(0f, bounds.size.y * 0.6f, bounds.max.z - 0.6f));
            if (front.Count < 4 || glass.Count == 0)
                Debug.LogWarning($"[Cars] {root.name}: damage anchors front {front.Count}, windscreen {glass.Count}");
        }

        /// <summary>The damage effects' materials (blood, windscreen crack, smoke, fire): generated textures and
        /// transparent URP Lit materials saved under Art/Remaster/vehicles, built once and refilled in place.</summary>
        static Material FxMaterial(string kind)
        {
            string key = "VehicleFx_" + kind;
            if (realMats.TryGetValue(key, out var have) && have) return have;
            PrototypeBuilder.EnsureFolder(FxDir);
            string texPath = $"{FxDir}/{key}.png", matPath = $"{FxDir}/{key}.mat";
            var bytes = FxTexture(kind).EncodeToPNG();
            if (!File.Exists(texPath) || !File.ReadAllBytes(texPath).SequenceEqual(bytes))
            {
                File.WriteAllBytes(texPath, bytes);
                AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (ti && (ti.alphaIsTransparency != true || ti.wrapMode != TextureWrapMode.Clamp || ti.maxTextureSize != 512))
            {
                ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 512; ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool fresh = !mat;
            if (fresh) mat = new Material(lit);
            mat.shader = lit;
            mat.shaderKeywords = new string[0];
            mat.name = key;
            Color col = kind == "Blood" ? new Color(0.36f, 0.02f, 0.02f) : kind == "Crack" ? new Color(0.85f, 0.88f, 0.9f) : kind == "Fire" ? new Color(1f, 0.55f, 0.2f) : new Color(0.5f, 0.5f, 0.52f);
            mat.SetColor("_BaseColor", col);
            mat.SetTexture("_BaseMap", tex);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", kind == "Blood" ? 0.78f : kind == "Crack" ? 0.9f : 0f);
            // plain alpha blending with "preserve specular" off: with it on (URP's default) the sky's reflection stays at
            // full strength where the texture is clear, and every splat and the crack showed as a pale square (first probe)
            bool additive = kind == "Fire" || kind == "Glow";
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_BlendModePreserveSpecular", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);                                    // both sides: seen from the cabin too
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetShaderPassEnabled("ShadowCaster", false);
            if (additive)
            {
                // fire glows by itself; a lamp glow is black until VehicleLights lights it (its colour is all emission)
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", tex);
                mat.SetColor("_EmissionColor", kind == "Fire" ? new Color(1f, 0.5f, 0.15f) * 3f : new Color(0.002f, 0.002f, 0.002f));   // not black: see the lamps
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                if (kind == "Glow") mat.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
            }
            if (kind == "Smoke" || kind == "Glow" || kind == "Crack") { mat.SetFloat("_SpecularHighlights", 0f); mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); mat.SetFloat("_EnvironmentReflections", 0f); mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
            mat.renderQueue = (int)RenderQueue.Transparent + (kind == "Blood" || kind == "Crack" ? -10 : 0);
            mat.enableInstancing = true;
            if (fresh) AssetDatabase.CreateAsset(mat, matPath); else EditorUtility.SetDirty(mat);
            realMats[key] = mat;
            return mat;
        }

        /// <summary>256 px textures for the damage effects, drawn here (white, the colour comes from the material).</summary>
        static Texture2D FxTexture(string kind)
        {
            const int N = 256;
            var px = new Color[N * N];
            var rng = new System.Random(kind.GetHashCode() & 0x7fff);
            float R() => (float)rng.NextDouble();
            float half = N * 0.5f;
            if (kind == "Blood")
            {
                // a splat: a lumpy core, droplets thrown outwards, a few streaks; alpha only, a little darker in the core
                var drops = new List<Vector3>();
                for (int i = 0; i < 9; i++) { float a = R() * 6.283f, d = R() * 0.25f; drops.Add(new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.18f + R() * 0.12f)); }
                for (int i = 0; i < 26; i++) { float a = R() * 6.283f, d = 0.35f + R() * 0.55f; drops.Add(new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.015f + R() * 0.045f)); }
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float u = (x - half) / half, v = (y - half) / half, a = 0f;
                        foreach (var dr in drops) { float dd = Mathf.Sqrt((u - dr.x) * (u - dr.x) + (v - dr.y) * (v - dr.y)); a = Mathf.Max(a, Mathf.Clamp01((dr.z - dd) * 60f)); }
                        // streaks running down (texture v down = the run of the drips once on a near-vertical panel)
                        float streak = Mathf.Abs(Mathf.Sin(u * 23f + 1.3f)) > 0.985f && v < 0.1f && v > -0.85f ? 0.8f : 0f;
                        a = Mathf.Max(a, streak * Mathf.Clamp01(1f - Mathf.Abs(u) * 1.6f));
                        float shade = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.05f, y * 0.05f);
                        px[y * N + x] = new Color(shade, shade, shade, a * 0.95f);
                    }
            }
            else if (kind == "Crack")
            {
                // a star of cracks from the impact point with a few rings: thin white lines, alpha only on the lines
                for (int i = 0; i < px.Length; i++) px[i] = new Color(1f, 1f, 1f, 0f);
                // anti-aliased: each pixel near the segment gets alpha by its true distance to the line (the first
                // version stamped 3x3 dots at half-pixel steps and read as dashed white tape)
                void Line(Vector2 a, Vector2 b, float w, float alpha)
                {
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - 2)), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + 2));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - 2)), y1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + 2));
                    Vector2 ab = b - a; float len2 = Mathf.Max(1e-4f, ab.sqrMagnitude);
                    for (int yy = y0; yy <= y1; yy++)
                        for (int xx = x0; xx <= x1; xx++)
                        {
                            Vector2 p = new Vector2(xx + 0.5f, yy + 0.5f);
                            float along = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                            float d = Vector2.Distance(p, a + ab * along);
                            float k = Mathf.Clamp01(w * 0.5f + 0.5f - d) * alpha;
                            if (k <= 0f) continue;
                            var c = px[yy * N + xx]; c.a = Mathf.Max(c.a, k); px[yy * N + xx] = c;
                        }
                }
                var c0 = new Vector2(half, half);
                int rays = 13;
                var ends = new List<Vector2>();
                for (int i = 0; i < rays; i++)
                {
                    float ang = (i + R() * 0.6f) / rays * 6.283f;
                    Vector2 p = c0;
                    for (int seg = 0; seg < 6; seg++)
                    {
                        ang += (R() - 0.5f) * 0.5f;
                        var q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (10f + R() * 12f);
                        Line(p, q, 1.3f - seg * 0.13f, 0.8f - seg * 0.08f);
                        // short side cracks branching off
                        if (R() < 0.45f)
                        {
                            float side = ang + (R() < 0.5f ? 1f : -1f) * (0.5f + R() * 0.6f);
                            Line(q, q + new Vector2(Mathf.Cos(side), Mathf.Sin(side)) * (4f + R() * 7f), 0.8f, 0.5f);
                        }
                        p = q;
                    }
                    ends.Add(p);
                }
                foreach (float ring in new[] { 12f, 26f, 44f, 70f })
                    for (int i = 0; i < 36; i++)
                    {
                        if (R() < 0.4f) continue;
                        float a0 = i / 36f * 6.283f, a1 = (i + 1) / 36f * 6.283f;
                        float rr = ring * (0.92f + R() * 0.16f);
                        Line(c0 + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * rr, c0 + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * rr * (0.95f + R() * 0.1f), 0.8f, 0.45f);
                    }
                // the crushed centre: a small frosted patch
                for (int y = -6; y <= 6; y++) for (int x = -6; x <= 6; x++)
                    {
                        float d = Mathf.Sqrt(x * x + y * y);
                        if (d <= 6f) { var c = px[(int)(half + y) * N + (int)(half + x)]; c.a = Mathf.Max(c.a, Mathf.Clamp01(1f - d / 6f) * 0.75f); px[(int)(half + y) * N + (int)(half + x)] = c; }
                    }
            }
            else
            {
                // a soft round puff with a little noise (smoke) or a hot core (fire)
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float u = (x - half) / half, v = (y - half) / half, d = Mathf.Sqrt(u * u + v * v);
                        float n = Mathf.PerlinNoise(x * 0.035f + 3f, y * 0.035f + 7f);
                        float a = Mathf.Clamp01(1f - d) * (kind == "Fire" || kind == "Glow" ? 1f : 0.55f + 0.45f * n);
                        a = kind == "Glow" ? a * a : a * a * (3f - 2f * a);
                        float w = kind == "Fire" ? Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(1f - d * 1.6f)) : 1f;
                        px[y * N + x] = new Color(w, w, w, a);
                    }
            }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>A big vehicle that is only ever scenery (the Blender step's static mode): the body's three detail
        /// levels in the model's own materials (dirtied for its state), a box collider, no wheels, no cabin.</summary>
        public static GameObject BuildStaticVehicle(BuildCtx ctx, StaticVehicle sv, State state, string name)
        {
            var car = new RealCar(sv.style, sv.key, 0f, 0f, 0f, Color.white);
            var asset = ImportReal(car, out var data);
            if (!asset || data == null) return null;
            var root = new GameObject(name) { layer = Layers.Default };
            var model = (GameObject)Object.Instantiate(asset);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = RealMaterial(car, data, mats[i] ? mats[i].name.Replace(" (Instance)", "") : "Paint", Color.white, 0, state);
                r.sharedMaterials = mats;
            }
            Renderer[] Lod(string n) => model.GetComponentsInChildren<Transform>(true).Where(t => t.name == n).SelectMany(t => t.GetComponentsInChildren<Renderer>()).ToArray();
            var near = Lod("Body_LOD0");
            if (near.Length == 0) { Debug.LogError($"[Cars] {sv.style}: no Body_LOD0 in the FBX"); Object.DestroyImmediate(root); return null; }
            var lg = root.AddComponent<LODGroup>();
            var far = Lod("Body_LOD2");
            foreach (var r in far) r.shadowCastingMode = ShadowCastingMode.Off;
            lg.SetLODs(new[] { new LOD(0.25f, near), new LOD(0.08f, Lod("Body_LOD1")), new LOD(0.01f, far) });
            lg.fadeMode = LODFadeMode.None;
            var b = near[0].bounds;
            foreach (var r in near) b.Encapsulate(r.bounds);
            if (b.size.z < b.size.x) Debug.LogError($"[Cars] {sv.style}: body wider than long ({b.size}); check the FBX axes");
            var bc = root.AddComponent<BoxCollider>();
            bc.center = root.transform.InverseTransformPoint(b.center);
            bc.size = new Vector3(b.size.x * 0.96f, b.size.y * 0.97f, b.size.z * 0.98f);
            return root;
        }

        static bool BuildAllBlender(BuildCtx ctx, System.Func<GameObject, GameObject> save, System.Action<string, GameObject, string> register)
        {
            int n = 0, made = 0;
            ClearCaches();
            var reals = RealCars.Where(RealAvailable).ToArray();
            foreach (var rc in RealCars.Except(reals)) Debug.LogWarning($"[Cars] real car {rc.style} skipped: Car_{rc.style}.fbx or its materials JSON is missing (Tools/Blender/car_prep.py)");
            // With three real models or more, the low-poly saloon, estate and hatchback leave the streets: next to the
            // real cars they looked like toys (in-game shots, 2026-11-29). The van and the police car stay until real
            // ones replace them.
            // the low-poly van goes too once the real long-wheelbase van is there (remaster)
            bool realVan = reals.Any(r => r.style == "Transit");
            var blender = reals.Length >= 3 ? Models.Where(m => m.style == "Van" && !realVan).ToArray() : Models;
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
            // the police car: the real UK one (remaster) when it is there, else the low-poly shell
            Model police = RealAvailable(PoliceReal) ? PoliceReal : PoliceModel;
            var pc = save(BuildBlenderCar(ctx, police, 0, State.Good, "PoliceCar", true));
            if (pc) { register("PoliceCar", pc, "police"); made++; }
            var pw = save(BuildBlenderCar(ctx, police, 0, State.Wreck, "PoliceCar_Wrecked", true));
            if (pw) { register("PoliceCar_Wrecked", pw, "police"); made++; }
            // big vehicles, scenery only (remaster): the map builder looks them up by key (Ambulance, Bus,
            // MilitaryTruck, FireEngine) and places them where they belong
            int statics = 0;
            foreach (var sv in StaticVehicles)
            {
                if (!File.Exists(Path.Combine(BlenderSrc, $"Car_{sv.style}.fbx"))) { Debug.LogWarning($"[Cars] big vehicle {sv.style} skipped: no FBX"); continue; }
                statics++;
                var s = save(BuildStaticVehicle(ctx, sv, State.Worn, sv.key));
                if (s) { register(sv.key, s, sv.list); made++; }
            }
            int expected = all.Sum(m => m.colours.Length + 1) + blenderBurnt + reals.Length + 2 + statics;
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

        /// <summary>Rework 3: rebuilds only the car prefabs (batch: -executeMethod ZS.EditorTools.CarImporter.BatchRebuildCars),
        /// after the Blender step re-exported cars, in an empty scene. The map keeps its cars: they are instances of these
        /// prefabs and pick the new ones up. A full BatchBuild does the same as part of the world.</summary>
        public static void BatchRebuildCars()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                MaterialLibrary.ClearCache();
                ClearCaches();
                var ctx = new BuildCtx { cat = ItemCatalogBuilder.Build(false) };
                int n = 0;
                bool ok = BuildAll(ctx, PrefabBaker.GenDir, (name, prefab, list) => n++);
                AssetDatabase.SaveAssets();
                Debug.Log($"[Cars] rebuild: {n} car prefabs {(ok ? "rebuilt" : "FAILED")}");
                EditorApplication.Exit(ok && n > 0 ? 0 : 1);
            }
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
            ClearCaches();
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
            ground.transform.localScale = new Vector3(110f, 1f, 6f);                // remaster: forty-odd cars in a row
            ground.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.42f, 0.42f, 0.41f) };
            var ctx = new BuildCtx { cat = ItemCatalogBuilder.Build(false) };
            var tiles = new List<Texture2D>();
            int k = 0;
            GameObject first = null;
            // a throwaway frame first: the first render comes out with a black ground and dark chrome (the sky
            // reflection isn't ready yet), which made the first car look different from run to run
            Object.DestroyImmediate(WeaponImporter.Render(new Vector3(0f, 1f, -5f), Vector3.forward, Vector3.up, 0f, 40f, 64, 36));
            // remaster: every real car (the police car too) in its four states, then the big vehicles
            var probeCars = RealCars.Where(RealAvailable).Concat(new[] { PoliceReal }.Where(RealAvailable)).ToArray();
            foreach (var rc in probeCars)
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
                    var vl = go.GetComponent<VehicleLights>();
                    var vd = go.GetComponent<VehicleDamage>();
                    Debug.Log($"[Cars] probe {go.name}: {go.GetComponentsInChildren<Renderer>().Length} renderers, " +
                              (v ? $"{v.displayName}, half {v.halfExtents}, wheel radius {v.wheelRadius:0.000}, wheelbase {v.wheelbase:0.00}" : "scenery") +
                              (vl ? $", lamps {vl.beams.Length} beams {vl.lenses.Length} lenses" : "") + (vd ? $", damage anchors {vd.front.Length}+{vd.windscreen.Length}" : ""));
                }
            foreach (var sv in StaticVehicles)
            {
                var go = BuildStaticVehicle(ctx, sv, State.Worn, "probe_" + sv.key);
                if (!go) continue;
                go.transform.position = new Vector3(k++ * 16f - 100f, 0f, 0f);
                var bc = go.GetComponent<BoxCollider>();
                float len = bc ? bc.size.z : 8f;
                var c = go.transform.position + Vector3.up * 1.3f;
                var d = new Vector3(-0.8f, -0.22f, -1f).normalized;
                tiles.Add(WeaponImporter.Render(c - d * (len * 1.25f + 3f), d, Vector3.up, 0f, 40f, 640, 360));
                Debug.Log($"[Cars] probe {go.name}: {go.GetComponentsInChildren<Renderer>().Length} renderers, box {(bc ? bc.size.ToString() : "-")}");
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

            // remaster: damage that builds up (blood on the front and the glass, the crack stages) on the first car you
            // can drive, from outside and from the seat
            var dmgTiles = new List<Texture2D>();
            var dmgCar = Object.FindObjectsByType<VehicleDamage>(FindObjectsSortMode.None).Where(x => x.name.EndsWith("_Good")).OrderBy(x => x.name).FirstOrDefault();
            if (dmgCar)
            {
                var ct = dmgCar.transform;
                Random.InitState(7);
                for (int i = 0; i < 7; i++) dmgCar.AddBlood(ct.TransformPoint(new Vector3(Random.Range(-0.6f, 0.6f), 0.7f, 2.2f)), 11f);
                dmgCar.AddCrack(); dmgCar.AddCrack();
                var front = ct.position + ct.forward * 4.2f + ct.right * 1.6f + Vector3.up * 1.5f;
                dmgTiles.Add(WeaponImporter.Render(front, (ct.position + Vector3.up * 0.8f - front).normalized, Vector3.up, 0f, 45f, 640, 360));
                var ckd = dmgCar.GetComponent<Cockpit>();
                if (ckd && ckd.eye)
                {
                    if (ckd.cabinLight) ckd.cabinLight.enabled = true;
                    dmgTiles.Add(WeaponImporter.Render(ckd.eye.position, (ct.forward - ct.up * 0.12f).normalized, Vector3.up, 0f, 70f, 640, 360));
                    dmgCar.AddCrack();
                    dmgTiles.Add(WeaponImporter.Render(ckd.eye.position, (ct.forward - ct.up * 0.12f).normalized, Vector3.up, 0f, 70f, 640, 360));
                    if (ckd.cabinLight) ckd.cabinLight.enabled = false;
                }
                Debug.Log($"[Cars] damage probe {dmgCar.name}: {dmgCar.Splats} splats, crack stage {dmgCar.CrackStage}");
                WeaponImporter.SaveSheetTo(Path.Combine(dir, "real_damage.png"), dmgTiles, 3);
            }

            // remaster: the lamps at night (headlights with the cookie, brake and tail lamps, hazards) on every car that
            // can be driven, from ahead and from behind
            var nightTiles = new List<Texture2D>();
            float sunWas = sun.intensity;
            var skyWas = RenderSettings.skybox;
            RenderSettings.skybox = null;
            sun.intensity = 0.03f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.03f, 0.035f, 0.05f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            foreach (var vl in Object.FindObjectsByType<VehicleLights>(FindObjectsSortMode.None).Where(x => x.name.EndsWith("_Good") && x.GetComponent<Vehicle>()).OrderBy(x => x.name))
            {
                vl.Preview(true, true, true);
                var t = vl.transform;
                var ahead = t.position + t.forward * 9f + t.right * 2.5f + Vector3.up * 1.6f;
                nightTiles.Add(WeaponImporter.Render(ahead, (t.position + t.forward * 2f - ahead).normalized, Vector3.up, 0f, 55f, 640, 360));
                var behind = t.position - t.forward * 7f - t.right * 2f + Vector3.up * 1.5f;
                nightTiles.Add(WeaponImporter.Render(behind, (t.position - behind).normalized, Vector3.up, 0f, 45f, 640, 360));
                vl.Preview(false, false, false);
            }
            sun.intensity = sunWas;
            RenderSettings.skybox = skyWas;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            if (nightTiles.Count > 0) WeaponImporter.SaveSheetTo(Path.Combine(dir, "real_cars_night.png"), nightTiles, 4);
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
