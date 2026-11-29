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

        /// <summary>Bakes every car prefab and hands each to <paramref name="register"/> with the list it belongs to ("carGood", "carWorn", "carWreck", "burnt", "police").</summary>
        public static bool BuildAll(BuildCtx ctx, string genDir, System.Action<string, GameObject, string> register)
        {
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
