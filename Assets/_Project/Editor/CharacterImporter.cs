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
    /// Builds the zombie prefabs from the HUMAN characters of the Quaternius "Zombie Apocalypse Kit" (CC0, glTF via
    /// glTFast). The kit's own zombies are green cartoon goblins, so instead its four survivors (and its dog) are
    /// "zombified": the palette colours are baked into vertex colours, skin turns corpse-pale, clothes get dirty and
    /// desaturated, and blood is painted around the mouth, hands and wounds. Outfits (police, soldier, firefighter)
    /// are recolours of the same people; brutes and giants are scaled-up, widened bodies.
    /// Source files: SourceAssets/Models/QuaterniusZombieKit/kit/*.glb (copied into Assets/_Project/Art/Zombies).
    /// </summary>
    public static class CharacterImporter
    {
        const string SourceDir = "SourceAssets/Models/QuaterniusZombieKit/kit";
        const string ArtDir = "Assets/_Project/Art/Zombies";

        public const string Matt = "Human_Matt.glb", Sam = "Human_Sam.glb", Shaun = "Human_Shaun.glb", Lis = "Human_Lis.glb", Dog = "Dog_Shepherd.glb";
        public static readonly string[] Humans = { Matt, Sam, Shaun, Lis };

        static readonly (string src, string dst)[] Models =
        {
            ("Characters Matt.glb", Matt),
            ("Characters Sam.glb", Sam),
            ("Characters Shaun.glb", Shaun),
            ("Lis.glb", Lis),
            ("German Shepard.glb", Dog),
        };

        public enum Outfit { Civilian, Police, Soldier, Firefighter }

        /// <summary>How one zombie prefab differs from the next.</summary>
        public class Look
        {
            public int seed;
            public Outfit outfit;
            [Tooltip("0 = normal corpse pallor, 1 = bone white")] public float pale;
            public bool eyeless;
            public float blood = 1f;
            public Color clothTint = Color.white;
            public float height = 1.78f;
            public float widen = 1f;
            public bool crawler;
            [Tooltip("Leg thickness (the skeleton stretches the legs at runtime; this keeps them from getting fat)")] public float legThin = 0.84f;
        }

        public static bool Available => File.Exists(Path.Combine(SourceDir, Models[0].src));

        /// <summary>Copies the models into the project and makes sure they import with Legacy animation clips.</summary>
        public static bool ImportModels()
        {
            if (!Available) { Debug.LogWarning("[Characters] Quaternius models missing: using procedural zombies only"); return false; }
            PrototypeBuilder.EnsureFolder(ArtDir);
            // the kit's cartoon zombies are no longer used
            foreach (var old in new[] { "Zombie_Basic.glb", "Zombie_Ribcage.glb", "Zombie_BigArm.glb" })
                if (File.Exists($"{ArtDir}/{old}")) AssetDatabase.DeleteAsset($"{ArtDir}/{old}");
            foreach (var (src, dst) in Models)
            {
                string from = Path.Combine(SourceDir, src), to = $"{ArtDir}/{dst}";
                if (!File.Exists(from)) continue;
                if (!File.Exists(to)) File.Copy(from, to);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
                SetLegacyAnimation(to);
            }
            return true;
        }

        /// <summary>glTFast importer: "Animation Method" = Legacy (1). Done through SerializedObject so it survives API changes.</summary>
        static void SetLegacyAnimation(string path)
        {
            var imp = AssetImporter.GetAtPath(path);
            if (!imp) { Debug.LogWarning("[Characters] no importer for " + path); return; }
            var so = new SerializedObject(imp);
            SerializedProperty prop = null;
            var it = so.GetIterator();
            while (it.Next(true))
                if (it.name == "animationMethod" && it.propertyType == SerializedPropertyType.Enum) { prop = it.Copy(); break; }
            if (prop == null) { Debug.LogWarning($"[Characters] {imp.GetType().Name} has no animationMethod setting"); return; }
            if (prop.enumValueIndex == 1) return;
            prop.enumValueIndex = 1; // None, Legacy, Mecanim
            so.ApplyModifiedPropertiesWithoutUndo();
            imp.SaveAndReimport();
        }

        // ------------------------------------------------------------------ zombification (vertex colours)
        static Material zombieMaterial;
        static Material ZombieMaterial()
        {
            if (zombieMaterial) return zombieMaterial;
            zombieMaterial = new Material(MaterialLibrary.VertexColorToon(0.7f)) { name = "ZombieVC" };
            zombieMaterial.SetColor(MaterialLibrary.OutlineColorId, new Color(0.05f, 0.04f, 0.04f));
            zombieMaterial.SetFloat(MaterialLibrary.RimId, 0.05f);
            zombieMaterial.SetFloat(MaterialLibrary.SpecId, 0f);
            return zombieMaterial;
        }

        static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 974634293);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        /// <summary>Smooth 3D value noise, 0..1.</summary>
        static float Noise(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float L(float a, float b, float t) => a + (b - a) * t;
            return L(L(L(Hash(x, y, z, seed), Hash(x + 1, y, z, seed), fx), L(Hash(x, y + 1, z, seed), Hash(x + 1, y + 1, z, seed), fx), fy),
                     L(L(Hash(x, y, z + 1, seed), Hash(x + 1, y, z + 1, seed), fx), L(Hash(x, y + 1, z + 1, seed), Hash(x + 1, y + 1, z + 1, seed), fx), fy), fz);
        }

        static bool IsSkin(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            float deg = h * 360f;
            return deg >= 8f && deg <= 46f && s >= 0.2f && s <= 0.7f && v >= 0.46f;
        }

        /// <summary>
        /// Copy of a skinned mesh with the "infected" paint job baked into its vertex colours.
        /// Regions come from the bone each vertex follows (head, hands, torso...), so the same rules work on every model.
        /// </summary>
        static Mesh Zombify(SkinnedMeshRenderer smr, Look look, string name, bool animal, bool log)
        {
            var src = smr.sharedMesh;
            var mesh = Object.Instantiate(src);
            mesh.name = name;
            var verts = src.vertices; var norms = src.normals; var uvs = src.uv; var bw = src.boneWeights;
            var bones = smr.bones; var binds = src.bindposes;
            int n = verts.Length;
            var baseCol = new Color[n];
            for (int i = 0; i < n; i++) baseCol[i] = Color.gray;
            var mats = smr.sharedMaterials;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                var mat = mats.Length > 0 ? mats[Mathf.Min(sub, mats.Length - 1)] : null;
                Color factor = WeaponImporter.BaseColor(mat);
                var tex = WeaponImporter.BaseTexture(mat);
                var rtex = tex ? WeaponImporter.Readable(tex) : null;
                foreach (int idx in src.GetTriangles(sub))
                {
                    Color c = factor;
                    if (rtex && uvs.Length == n)
                    {
                        int px = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uvs[idx].x, 1f) * rtex.width), 0, rtex.width - 1);
                        int py = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uvs[idx].y, 1f) * rtex.height), 0, rtex.height - 1);
                        c *= rtex.GetPixel(px, py);
                    }
                    baseCol[idx] = c;
                }
            }

            string BoneOf(int i) => bw.Length == n && bw[i].boneIndex0 < bones.Length && bones[bw[i].boneIndex0] ? bones[bw[i].boneIndex0].name : "";
            int headIndex = System.Array.FindIndex(bones, b => b && b.name == "Head");
            // height of each head vertex along the head bone (0 = chin, 1 = crown)
            float headMin = float.MaxValue, headMax = float.MinValue;
            if (headIndex >= 0)
                for (int i = 0; i < n; i++)
                {
                    if (BoneOf(i) != "Head") continue;
                    float y = binds[headIndex].MultiplyPoint3x4(verts[i]).y;
                    headMin = Mathf.Min(headMin, y); headMax = Mathf.Max(headMax, y);
                }
            var toRoot = smr.transform.root.worldToLocalMatrix * smr.transform.localToWorldMatrix;
            var rootBounds = new Bounds(toRoot.MultiplyPoint3x4(verts[0]), Vector3.zero);
            for (int i = 1; i < n; i++) rootBounds.Encapsulate(toRoot.MultiplyPoint3x4(verts[i]));
            float size = Mathf.Max(0.01f, rootBounds.size.y);

            var blood = new Color(0.20f, 0.02f, 0.018f);
            var dried = new Color(0.11f, 0.03f, 0.025f);
            var tally = log ? new Dictionary<Color32, (int count, bool skin)>() : null;
            var cols = new Color[n];
            for (int i = 0; i < n; i++)
            {
                Color c = baseCol[i];
                bool skin = !animal && IsSkin(c);
                if (tally != null) { Color32 k = c; tally.TryGetValue(k, out var t); tally[k] = (t.count + 1, skin); }
                Vector3 p = toRoot.MultiplyPoint3x4(verts[i]);
                Vector3 nr = toRoot.MultiplyVector(norms.Length == n ? norms[i] : Vector3.up).normalized;
                Vector3 q = (p - rootBounds.min) / size;          // 0..1-ish, independent of the model's scale
                string bone = BoneOf(i);
                Color.RGBToHSV(c, out float h, out float s, out float v);

                if (skin)
                {
                    // corpse pallor: grey with a hint of green, veined darker in patches
                    float mottled = Noise(q * 9f, look.seed + 5);
                    c = Color.HSVToRGB(Mathf.Lerp(h, 0.24f, 0.55f), s * Mathf.Lerp(0.32f, 0.08f, look.pale), Mathf.Lerp(v * 0.8f, 0.8f, look.pale) * Mathf.Lerp(0.86f, 1f, mottled));
                }
                else
                {
                    switch (look.outfit)
                    {
                        case Outfit.Police:
                            // UK police: black with a hi-vis jacket
                            bool torso = bone == "Torso" || bone == "Abdomen" || bone.StartsWith("Shoulder") || bone.StartsWith("UpperArm");
                            c = (torso ? new Color(0.70f, 0.76f, 0.12f) : new Color(0.10f, 0.11f, 0.15f)) * Mathf.Lerp(0.6f, 1.15f, v);
                            break;
                        case Outfit.Soldier:
                            c = new Color(0.33f, 0.36f, 0.22f) * Mathf.Lerp(0.55f, 1.2f, v) * Mathf.Lerp(0.8f, 1.1f, Noise(q * 7f, 77));
                            break;
                        case Outfit.Firefighter:
                            bool band = (bone.StartsWith("LowerLeg") || bone.StartsWith("LowerArm")) && Mathf.Repeat(q.y * 9f, 1f) < 0.3f;
                            c = (band ? new Color(0.78f, 0.80f, 0.20f) : new Color(0.60f, 0.46f, 0.20f)) * Mathf.Lerp(0.6f, 1.15f, v);
                            break;
                        default:
                            // worn, washed-out clothes
                            c = Color.HSVToRGB(h, s * (animal ? 0.55f : 0.6f), v * (animal ? 0.6f : 0.74f)) * look.clothTint;
                            break;
                    }
                }

                // filth: darker towards the ground, blotchy everywhere
                float grime = Mathf.Lerp(0.66f, 1f, Mathf.Clamp01(q.y * 1.6f)) * Mathf.Lerp(0.82f, 1f, Noise(q * 14f, look.seed + 11));
                c *= grime;

                // blood
                float bn = Noise(q * 11f, look.seed), bn2 = Noise(q * 5f, look.seed + 3);
                float bl = 0f;
                bool front = nr.z > 0.2f;
                if (!animal && bone == "Head" && headMax > headMin)
                {
                    float hh = Mathf.InverseLerp(headMin, headMax, binds[headIndex].MultiplyPoint3x4(verts[i]).y);
                    if (front && hh > 0.05f && hh < 0.33f && bn > 0.42f) bl = 0.9f;                    // mouth and chin
                    if (look.eyeless && nr.z > 0.45f && hh > 0.38f && hh < 0.56f) { c = new Color(0.04f, 0.008f, 0.008f); bl = 0f; }   // torn-out eyes
                    else if (look.eyeless && front && hh > 0.2f && hh <= 0.38f && bn2 > 0.45f) bl = 0.85f;      // ...and what ran down from them
                }
                else if (bone.StartsWith("Thumb") || bone.StartsWith("Index") || bone.StartsWith("Middle") || bone.StartsWith("Ring") || bone.StartsWith("Pinky") || bone.StartsWith("Hand") || bone.StartsWith("Wrist"))
                {
                    if (bn > 0.48f) bl = 0.85f;
                }
                else if (bone.StartsWith("LowerArm")) { if (bn > 0.7f) bl = 0.75f; }
                else if (animal) { if ((q.z > 0.86f && q.y > 0.45f && bn > 0.4f) || (bn2 > 0.74f && bn > 0.5f)) bl = 0.85f; }
                else if (bn2 > 0.7f && bn > 0.48f) bl = 0.8f;                                      // wounds and stains
                bl *= Mathf.Clamp01(look.blood);
                if (bl > 0f) c = Color.Lerp(c, bn2 > 0.5f ? blood : dried, bl);

                c.a = 1f;
                cols[i] = ((Color)c).linear;
                cols[i].a = 1f;
            }
            mesh.colors = cols;
            // Slim the legs in the mesh itself (in each leg bone's own space: Y runs along the bone). Doing this with a
            // non-uniform BONE scale skews the child bone, and a skewed ragdoll collider never leaves the ground:
            // the body is "pushed out" forever and floats away. Bone scales must stay uniform.
            if (!animal && !Mathf.Approximately(look.legThin, 1f) && bw.Length == n)
            {
                var slim = (Vector3[])verts.Clone();
                for (int i = 0; i < n; i++)
                {
                    string b = BoneOf(i);
                    if (!b.StartsWith("UpperLeg") && !b.StartsWith("LowerLeg")) continue;
                    var bind = binds[bw[i].boneIndex0];
                    var local = bind.MultiplyPoint3x4(verts[i]);
                    local.x *= look.legThin; local.z *= look.legThin;
                    slim[i] = bind.inverse.MultiplyPoint3x4(local);
                }
                mesh.vertices = slim;
                mesh.RecalculateBounds();
            }
            if (tally != null)
                Debug.Log($"[Characters] {name} palette: " + string.Join("  ", tally.OrderByDescending(kv => kv.Value.count).Take(14).Select(kv => $"#{kv.Key.r:X2}{kv.Key.g:X2}{kv.Key.b:X2}x{kv.Value.count}{(kv.Value.skin ? "S" : "")}")));
            return mesh;
        }

        // ------------------------------------------------------------------ prefab build
        /// <summary>Builds one zombie (not yet saved) from an imported model.</summary>
        public static GameObject BuildZombie(string model, ZombieVariant v, string prefabName, Look look, bool log = false)
        {
            string path = $"{ArtDir}/{model}";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!src) { Debug.LogWarning("[Characters] can't load " + path); return null; }
            bool animal = model == Dog;
            var go = new GameObject(prefabName) { layer = Layers.Zombie };
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            if (PrefabUtility.IsPartOfPrefabInstance(inst)) PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Model";
            inst.transform.SetParent(go.transform, false);
            // survivors carry props (a knife, a gun): zombies don't
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true)) Object.DestroyImmediate(mr.gameObject);

            var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            int part = 0;
            foreach (var r in smrs)
            {
                r.sharedMesh = Zombify(r, look, $"{prefabName}_{part++}", animal, log);
                r.sharedMaterials = Enumerable.Repeat(ZombieMaterial(), r.sharedMesh.subMeshCount).ToArray();
                r.updateWhenOffscreen = false;
                r.quality = SkinQuality.Bone2;
            }

            // the driver also reshapes the chibi skeleton (longer legs, smaller head), which changes the height
            var anim = inst.GetComponentInChildren<Animation>(true);
            var drv = go.AddComponent<ZombieModelAnimator>();
            drv.anim = anim;
            drv.crawling = look.crawler;
            drv.seed = look.seed;
            drv.legThin = 1f;        // thinned in the mesh instead (see Zombify)

            // size: feet on the ground, given height (animals: shoulder height), optional extra bulk
            var b = new Bounds();
            bool any = false;
            foreach (var r in smrs) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            float tall = any ? b.size.y : 1f;
            if (!animal && drv.HeadEnd && drv.LegL && drv.FootL && drv.SkeletonRoot)
            {
                var sr = drv.SkeletonRoot;
                Vector3 upLocal = sr.InverseTransformDirection(Vector3.up);
                drv.legDrop = Vector3.Dot(sr.InverseTransformPoint(drv.LegL.position) - drv.FootL.localPosition, upLocal);
                float crown = b.max.y - drv.HeadEnd.position.y;      // hair and hats above the skull
                drv.reshape = true;
                bool wasCrawling = drv.crawling; drv.crawling = false;
                drv.Reshape();
                tall = drv.HeadEnd.position.y + crown * drv.headScale - b.min.y;
                drv.Unshape();
                drv.crawling = wasCrawling;
            }
            float s = tall > 0.01f ? look.height / tall : 1f;
            inst.transform.localScale = Vector3.Scale(inst.transform.localScale, new Vector3(s * look.widen, s, s * look.widen));
            inst.transform.localPosition = new Vector3(0f, any ? -b.min.y * s : 0f, 0f);
            float k = animal ? 1f : look.height / 1.8f;
            bool low = look.crawler || animal;
            if (look.crawler)
            {
                // the pose is the end of the death clip (on its back, head behind): turned over so it lies face down, head first
                inst.transform.localRotation = Quaternion.Euler(180f, 0f, 0f) * inst.transform.localRotation;
                inst.transform.localPosition = new Vector3(0f, 0.3f * k, -0.75f * k);
            }

            // gameplay components (same as the procedural zombies)
            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = (animal ? 0.3f : 0.32f * k * look.widen);
            agent.height = low ? 0.8f : 1.8f * k;
            agent.angularSpeed = animal ? 600f : 360f; agent.acceleration = animal ? 22f : 10f; agent.stoppingDistance = 1.1f; agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            var z = go.AddComponent<Zombie>();
            z.variant = v;
            z.ApplyVariantDefaults();
            var body = go.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0, low ? 0.38f : 0.8f * k, 0);
            body.height = low ? (animal ? 1.1f : 1.5f * k) : 1.55f * k;
            body.radius = (low ? 0.3f : 0.28f * k * look.widen);
            if (low) body.direction = 2; // lying along Z
            go.AddComponent<HitZone>().owner = z;
            var head = RagdollProfile.Find(inst.transform, "Head");
            if (head)
            {
                var hc = head.gameObject.AddComponent<SphereCollider>();
                hc.radius = (animal ? 0.14f : 0.15f * k) / Mathf.Max(0.001f, head.lossyScale.x);
                hc.center = head.InverseTransformPoint(head.position + (animal ? head.up * 0.06f : Vector3.up * 0.11f * k));
                var hz = head.gameObject.AddComponent<HitZone>();
                hz.owner = z; hz.isHead = true; hz.multiplier = look.outfit == Outfit.Soldier || look.outfit == Outfit.Firefighter ? 0.7f : 1f; // helmets
            }

            // animation clips -> driver
            drv.zombie = z;
            string Clip(string suffix)
            {
                if (!anim) return "";
                string best = "";
                foreach (var clip in AnimationUtility.GetAnimationClips(anim.gameObject))
                {
                    if (!clip) continue;
                    if (clip.name == suffix) return clip.name;
                    if (clip.name.EndsWith("|" + suffix)) best = clip.name;
                }
                return best;
            }
            if (anim)
            {
                anim.playAutomatically = false;
                anim.cullingType = AnimationCullingType.BasedOnRenderers;
                drv.idle = Clip("Idle"); drv.walk = Clip("Walk"); drv.run = Clip("Run");
                drv.hit = animal ? Clip("HitReact_Left") : Clip("HitReact");
                drv.attack = animal ? Clip("Attack") : Clip("Punch");
                drv.runAttack = "";
                drv.death = Clip("Death");
                drv.crawl = "";
                if (animal) { drv.walkReference = 1.2f; drv.runReference = 6f; drv.runThreshold = 2.5f; drv.zombiePosture = false; }
                else
                {
                    // shamblers use the walk clip even at chase speed; only real runners use the run clip
                    drv.walkReference = 1.25f * k;
                    drv.runReference = 4.6f;
                    drv.runThreshold = 3.6f;
                    drv.zombiePosture = true;
                }
            }
            else Debug.LogWarning($"[Characters] {model} imported without an Animation component (check glTFast 'Animation Method')");

            if (!animal)
            {
                // measure the ragdoll on the reshaped skeleton, then put the rest pose back for the prefab
                bool crawl = drv.crawling; drv.crawling = false;
                drv.Reshape();
                RagdollProfile.BuildFromSkeleton(inst.transform, k);
                drv.Unshape();
                drv.crawling = crawl;
            }
            ModelBuilder.SetLayerRecursive(go, Layers.Zombie);
            return go;
        }

        /// <summary>Builds and saves one zombie prefab.</summary>
        public static GameObject MakeZombie(string model, ZombieVariant v, string prefabName, Look look)
        {
            var go = BuildZombie(model, v, prefabName, look);
            return go ? PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Zombies/{prefabName}.prefab", false) : null;
        }

        static readonly Color[] ClothTints =
        {
            new Color(1f, 1f, 1f), new Color(0.85f, 0.9f, 1f), new Color(1f, 0.9f, 0.82f), new Color(0.82f, 0.95f, 0.85f), new Color(0.95f, 0.85f, 0.95f), new Color(0.75f, 0.75f, 0.78f),
        };

        /// <summary>Fills the zombie library with every type. Returns false when the models are missing.</summary>
        public static bool BuildAll(ZombieLibrary lib)
        {
            bool quaternius = ImportModels();
            int n = 0;
            // ZOM003: human-proportioned Mixamo zombies on the Animator for every type that has a body; the
            // Quaternius survivors stay for firefighters and hounds (no Mixamo model yet), and as the fallback
            bool mixamo = MixamoZombies.Prepare() && MixamoZombies.BuildTypes(lib, ref n) > 0;
            if (!quaternius) return mixamo;
            Look L(Outfit outfit = Outfit.Civilian, float height = 1.78f, float widen = 1f) =>
                new Look { seed = 100 + n * 37, outfit = outfit, clothTint = ClothTints[n % ClothTints.Length], height = height * (1f + ((n * 7) % 5 - 2) * 0.012f), widen = widen };
            void Add(List<GameObject> list, string model, ZombieVariant v, string name, Look look)
            {
                var p = MakeZombie(model, v, $"{name}_{++n}", look);
                if (p) list.Add(p);
            }
            if (!mixamo)
            {
                // ordinary infected: every person in two states of decay
                foreach (var m in Humans)
                    for (int i = 0; i < 2; i++) { var l = L(); l.blood = i == 0 ? 0.7f : 1f; Add(lib.walkers, m, ZombieVariant.Walker, "Zombie_Walker", l); }
                // runners: lean, fresh
                foreach (var m in new[] { Sam, Lis }) { var l = L(Outfit.Civilian, 1.74f, 0.92f); l.blood = 1f; Add(lib.runners, m, ZombieVariant.Runner, "Zombie_Runner", l); }
                // brutes and the giant: big, heavy bodies
                foreach (var m in new[] { Shaun, Matt }) Add(lib.brutes, m, ZombieVariant.Brute, "Zombie_Brute", L(Outfit.Civilian, 2.02f, 1.28f));
                Add(lib.giants, Shaun, ZombieVariant.Giant, "Zombie_Giant", L(Outfit.Civilian, 2.55f, 1.34f));
                // the blind: bone white, eyes gone
                foreach (var m in new[] { Lis, Matt }) { var l = L(); l.pale = 1f; l.eyeless = true; Add(lib.blind, m, ZombieVariant.Blind, "Zombie_Blind", l); }
                // crawlers
                foreach (var m in new[] { Sam, Shaun }) { var l = L(); l.crawler = true; Add(lib.crawlers, m, ZombieVariant.Crawler, "Zombie_Crawler", l); }
                // uniforms
                foreach (var m in new[] { Matt, Shaun, Lis }) Add(lib.police, m, ZombieVariant.Police, "Zombie_Police", L(Outfit.Police));
                foreach (var m in new[] { Shaun, Sam, Matt }) Add(lib.soldiers, m, ZombieVariant.Soldier, "Zombie_Soldier", L(Outfit.Soldier, 1.82f, 1.05f));
            }
            foreach (var m in new[] { Matt, Sam }) Add(lib.firefighters, m, ZombieVariant.Firefighter, "Zombie_Firefighter", L(Outfit.Firefighter, 1.84f, 1.1f));
            // infected dogs
            if (File.Exists($"{ArtDir}/{Dog}"))
                for (int i = 0; i < 2; i++) Add(lib.hounds, Dog, ZombieVariant.Hound, "Zombie_Hound", new Look { seed = 900 + i * 31, height = 0.78f + i * 0.05f, clothTint = i == 0 ? Color.white : new Color(0.7f, 0.7f, 0.72f) });
            return true;
        }

        // ------------------------------------------------------------------ probe (batch: -executeMethod ZS.EditorTools.CharacterImporter.BatchProbe)
        public static void BatchProbe()
        {
            try { Probe(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>Renders every zombie type in a line-up (idle, walking, attacking) to Logs/Shots/zombies.</summary>
        [MenuItem("Zombie Survival/Zombies/Probe Zombie Models", priority = 81)]
        public static void Probe()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots/zombies"));
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MaterialLibrary.ClearCache();
            zombieMaterial = null;
            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.1f;
            lightGo.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.55f);
            if (!ImportModels()) return;

            var line = new (string model, ZombieVariant v, Look look, string clip, float t, float reach)[]
            {
                (Matt, ZombieVariant.Walker, new Look { seed = 1 }, "Idle", 0.3f, 0.2f),
                (Sam, ZombieVariant.Walker, new Look { seed = 2, clothTint = ClothTints[1] }, "Walk", 0.3f, 1f),
                (Shaun, ZombieVariant.Walker, new Look { seed = 3, clothTint = ClothTints[2] }, "Walk", 0.7f, 1f),
                (Lis, ZombieVariant.Walker, new Look { seed = 4 }, "Punch", 0.45f, 1f),
                (Sam, ZombieVariant.Runner, new Look { seed = 5, height = 1.74f, widen = 0.92f }, "Run", 0.3f, 0.6f),
                (Lis, ZombieVariant.Blind, new Look { seed = 6, pale = 1f, eyeless = true }, "Idle", 0.6f, 0.3f),
                (Shaun, ZombieVariant.Brute, new Look { seed = 7, height = 2.02f, widen = 1.28f }, "Walk", 0.2f, 1f),
                (Shaun, ZombieVariant.Giant, new Look { seed = 8, height = 2.55f, widen = 1.34f }, "Walk", 0.6f, 1f),
                (Matt, ZombieVariant.Police, new Look { seed = 9, outfit = Outfit.Police }, "Walk", 0.4f, 1f),
                (Shaun, ZombieVariant.Soldier, new Look { seed = 10, outfit = Outfit.Soldier, height = 1.82f, widen = 1.05f }, "Idle", 0.2f, 0.2f),
                (Sam, ZombieVariant.Firefighter, new Look { seed = 11, outfit = Outfit.Firefighter, height = 1.84f, widen = 1.1f }, "Walk", 0.5f, 1f),
                (Sam, ZombieVariant.Crawler, new Look { seed = 12, crawler = true }, "Death", 0.97f, 1f),
                (Dog, ZombieVariant.Hound, new Look { seed = 13, height = 0.8f }, "Run", 0.3f, 0f),
                (Matt, ZombieVariant.Walker, new Look { seed = 14, blood = 0f, clothTint = ClothTints[3] }, "Death", 0.98f, 0f),
            };
            var front = new List<Texture2D>(); var side = new List<Texture2D>();
            for (int i = 0; i < line.Length; i++)
            {
                var e = line[i];
                var go = BuildZombie(e.model, e.v, "probe" + i, e.look, i < 4 || e.model == Dog);
                if (!go) continue;
                go.transform.position = new Vector3(i * 40f, 0f, i * 40f);
                var drv = go.GetComponent<ZombieModelAnimator>();
                if (drv && drv.anim)
                {
                    AnimationClip clip = null;
                    foreach (var c in AnimationUtility.GetAnimationClips(drv.anim.gameObject)) if (c && (c.name == e.clip || c.name.EndsWith("|" + e.clip))) clip = c;
                    if (clip) clip.SampleAnimation(drv.anim.gameObject, clip.length * e.t);
                    if (drv.reshape) drv.Reshape();
                    if (drv.zombiePosture) drv.ApplyPosture(e.reach, 1.3f + i);
                }
                float h = Mathf.Max(1.2f, e.look.height) * 0.5f + 0.15f;
                var centre = go.transform.position + Vector3.up * (h - 0.1f);
                front.Add(WeaponImporter.Render(centre, new Vector3(-0.35f, -0.12f, -1f).normalized, Vector3.up, h, 0f, 360, 520));
                side.Add(WeaponImporter.Render(centre, Vector3.left, Vector3.up, h, 0f, 360, 520));
            }
            WeaponImporter.SaveSheetTo(Path.Combine(dir, "zombies_front.png"), front, 7);
            WeaponImporter.SaveSheetTo(Path.Combine(dir, "zombies_side.png"), side, 7);
            Debug.Log("[Characters] probe done → " + dir);
        }
    }
}
