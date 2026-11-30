using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace ZS.EditorTools
{
    /// <summary>
    /// Human-proportioned zombies from Mixamo on Unity's Animator (ZOM002, ZOM003; research A1, A2, A5, A7, P6).
    ///
    /// Sources (private use, not redistributed; SourceAssets/Mixamo/README.md):
    ///   SourceAssets/Zombies/Zombie_Name.fbx   seven characters, made game-ready by Tools/Blender/zombie_prep.py:
    ///                                          three detail levels (Body_LOD0/1/2), bones renamed to "mixamorig:",
    ///                                          the soldier retextured as British (zombie_retexture.py)
    ///   SourceAssets/Mixamo/Animations          the downloaded clips (zombie packs, injured pack, crawls)
    ///   SourceAssets/Mixamo/clip_speeds.json   each clip's ground speed and attack timing, measured in Blender
    ///                                          (Tools/Blender/clip_speeds.py)
    ///
    /// Everything is Humanoid: each character gets its own avatar, the clips are retargeted from the X Bot avatar
    /// (the Mixamo skeleton they were made on). Each prefab gets its own Animator controller: a locomotion blend tree
    /// whose thresholds are the clips' measured speeds, attacks cropped and timed so the blow lands when Zombie.cs
    /// deals the damage (0.45 s into its 0.9 s attack), and hit reactions. ZombieMecanim drives it at runtime.
    /// </summary>
    public static class MixamoZombies
    {
        const string ModelSrc = "SourceAssets/Zombies";
        const string AnimSrc = "SourceAssets/Mixamo/Animations";
        const string SpeedsJson = "SourceAssets/Mixamo/clip_speeds.json";
        const string ArtDir = "Assets/_Project/Art/Zombies/Mixamo";
        const string AnimDir = ArtDir + "/Animations";
        const string TexDir = ArtDir + "/Maps";
        const string OldTexDir = ArtDir + "/Textures";     // textures extracted from the FBX by the first import: unused
        const string CtrlDir = "Assets/_Project/Generated/Animation";

        /// <summary>Zombie.cs deals the damage this long into an attack (AttackAnim 0.5 of a 0.9 s attack).</summary>
        const float DamageAt = 0.45f;

        public static bool Available =>
            File.Exists($"{ModelSrc}/Zombie_Zombiegirl.fbx") && File.Exists(SpeedsJson) && Directory.Exists(AnimSrc);

        // ------------------------------------------------------------------ clip catalogue
        class ClipSpec
        {
            public string key, file;
            public bool loop, crawl, pose;
            public string hitBy;          // attacks: "hand" or "head" (which reaches furthest at the blow)
            public float cropEnd;         // reactions: keep only the first seconds
            // filled from clip_speeds.json and the import
            public float speed, duration, hit = -1f, stateSpeed = 1f;
            public AnimationClip clip;
        }

        static readonly ClipSpec[] Catalogue =
        {
            new ClipSpec { key = "Idle1", file = "NotSoScaryZombiePack/zombie idle.fbx", loop = true },
            new ClipSpec { key = "Idle2", file = "NotSoScaryZombiePack/zombie idle (2).fbx", loop = true },
            new ClipSpec { key = "Idle3", file = "ScaryZombiePack/zombie idle.fbx", loop = true },
            new ClipSpec { key = "IdleScratch", file = "NotSoScaryZombiePack/zombie scratch idle.fbx", loop = true },
            new ClipSpec { key = "Agonize", file = "NotSoScaryZombiePack/zombie agonizing.fbx", loop = true },
            new ClipSpec { key = "WalkShamble", file = "ScaryZombiePack/zombie walk.fbx", loop = true },
            new ClipSpec { key = "WalkSlow", file = "NotSoScaryZombiePack/walking.fbx", loop = true },
            new ClipSpec { key = "WalkHeavy", file = "NotSoScaryZombiePack/walking (2).fbx", loop = true },
            new ClipSpec { key = "WalkInjured", file = "MaleInjuredPack/injured walk.fbx", loop = true },
            new ClipSpec { key = "RunInjured", file = "MaleInjuredPack/injured run.fbx", loop = true },
            new ClipSpec { key = "RunZombie", file = "NotSoScaryZombiePack/zombie running.fbx", loop = true },
            new ClipSpec { key = "Crawl", file = "ScaryZombiePack/zombie crawl.fbx", loop = true, crawl = true },
            new ClipSpec { key = "CrawlReach", file = "Crawl/Crawl Reach Left Hand (Male Action Pose).fbx", loop = true, crawl = true, pose = true },
            new ClipSpec { key = "Swipe", file = "ScaryZombiePack/zombie attack.fbx", hitBy = "hand" },
            new ClipSpec { key = "Punch", file = "NotSoScaryZombiePack/zombie punching.fbx", hitBy = "hand" },
            new ClipSpec { key = "Punch2", file = "NotSoScaryZombiePack/zombie punching (2).fbx", hitBy = "hand" },
            new ClipSpec { key = "Claw", file = "NotSoScaryZombiePack/zombie attack.fbx", hitBy = "hand" },
            new ClipSpec { key = "Headbutt", file = "NotSoScaryZombiePack/zombie headbutt.fbx", hitBy = "head" },
            new ClipSpec { key = "NeckBite", file = "ScaryZombiePack/zombie neck bite.fbx", hitBy = "head" },
            new ClipSpec { key = "Hit1", file = "NotSoScaryZombiePack/zombie reaction hit.fbx", cropEnd = 1.0f },
            new ClipSpec { key = "Hit2", file = "NotSoScaryZombiePack/zombie reaction hit (2).fbx", cropEnd = 1.1f },
        };
        static Dictionary<string, ClipSpec> clips;

        /// <summary>What one zombie does: idle, gaits from slow to fast, attacks and reactions (catalogue keys).</summary>
        class Moves
        {
            public string idle;
            public string[] gaits;
            public string[] attacks;
            public string[] hits = { "Hit1", "Hit2" };
            public float maxMul = 1.35f;
            public bool crawl;
        }

        static readonly Moves ShamblerA = new Moves { idle = "Idle1", gaits = new[] { "WalkSlow", "WalkInjured", "RunInjured", "RunZombie" }, attacks = new[] { "Swipe", "Claw", "Punch", "NeckBite" } };
        static readonly Moves ShamblerB = new Moves { idle = "Idle3", gaits = new[] { "WalkShamble", "WalkInjured", "RunInjured", "RunZombie" }, attacks = new[] { "Swipe", "Punch2", "Headbutt", "NeckBite" } };
        static readonly Moves ShamblerC = new Moves { idle = "IdleScratch", gaits = new[] { "WalkHeavy", "WalkInjured", "RunInjured", "RunZombie" }, attacks = new[] { "Claw", "Punch", "Punch2", "NeckBite" } };
        // runners chase at 5.7 m/s, past any Mixamo run (3.1 m/s): the run plays up to 1.75x, frantic on purpose
        static readonly Moves Sprinter = new Moves { idle = "Idle2", gaits = new[] { "WalkSlow", "RunZombie" }, attacks = new[] { "Punch", "Punch2", "Headbutt" }, maxMul = 1.75f };
        static readonly Moves Heavy = new Moves { idle = "Idle1", gaits = new[] { "WalkHeavy", "WalkInjured", "RunInjured" }, attacks = new[] { "Swipe", "Punch2" }, maxMul = 1.2f };
        static readonly Moves Blind = new Moves { idle = "Agonize", gaits = new[] { "WalkShamble", "RunZombie" }, attacks = new[] { "Swipe", "NeckBite" }, maxMul = 1.5f };
        static readonly Moves Crawler = new Moves { idle = "Crawl", gaits = new[] { "Crawl" }, attacks = new[] { "CrawlReach" }, hits = new string[0], crawl = true };

        // ------------------------------------------------------------------ measured clip data
        static Dictionary<string, Dictionary<string, float>> ReadSpeeds()
        {
            var all = new Dictionary<string, Dictionary<string, float>>();
            string json = File.ReadAllText(SpeedsJson);
            foreach (Match m in Regex.Matches(json, "\"([^\"]+\\.fbx)\"\\s*:\\s*\\{([^}]*)\\}"))
            {
                var d = new Dictionary<string, float>();
                foreach (Match f in Regex.Matches(m.Groups[2].Value, "\"(\\w+)\"\\s*:\\s*(-?[0-9.eE+-]+)"))
                    d[f.Groups[1].Value] = float.Parse(f.Groups[2].Value, CultureInfo.InvariantCulture);
                all[m.Groups[1].Value] = d;
            }
            return all;
        }

        // ------------------------------------------------------------------ import
        static string Safe(string s) => Regex.Replace(s, "[^A-Za-z0-9]+", "_").Trim('_');

        static bool CopyIfChanged(string from, string to)
        {
            if (File.Exists(to) && new FileInfo(from).Length == new FileInfo(to).Length && File.GetLastWriteTimeUtc(from) <= File.GetLastWriteTimeUtc(to)) return false;
            File.Copy(from, to, true);
            AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return true;
        }

        static Avatar xbotAvatar;
        static float xbotHips;

        /// <summary>The X Bot: the skeleton every Mixamo clip was made on. Its avatar is the clips' source.</summary>
        static bool ImportXBot()
        {
            string from = $"{AnimSrc}/ScaryZombiePack/X Bot.fbx", to = $"{AnimDir}/XBot.fbx";
            if (!File.Exists(from)) { Debug.LogError("[Mixamo] X Bot.fbx missing: no source avatar for the clips"); return false; }
            CopyIfChanged(from, to);
            var mi = (ModelImporter)AssetImporter.GetAtPath(to);
            if (mi.animationType != ModelImporterAnimationType.Human || mi.importAnimation || mi.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.SaveAndReimport();
            }
            xbotAvatar = AssetDatabase.LoadAllAssetsAtPath(to).OfType<Avatar>().FirstOrDefault();
            if (!xbotAvatar || !xbotAvatar.isHuman || !xbotAvatar.isValid) { Debug.LogError("[Mixamo] X Bot avatar is not a valid humanoid"); return false; }
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(to));
            var hips = RagdollProfile.Find(go.transform, "mixamorig:Hips");
            float floor = go.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r => WorldBounds(r).min.y).DefaultIfEmpty(0f).Min();
            xbotHips = hips ? hips.position.y - floor : 1f;
            Object.DestroyImmediate(go);
            return true;
        }

        static bool ImportClips()
        {
            var speeds = ReadSpeeds();
            clips = new Dictionary<string, ClipSpec>();
            foreach (var c in Catalogue)
            {
                string from = $"{AnimSrc}/{c.file}";
                if (!File.Exists(from)) { Debug.LogError($"[Mixamo] clip missing: {c.file}"); return false; }
                if (!speeds.TryGetValue(c.file, out var m)) { Debug.LogError($"[Mixamo] {c.file} is not in clip_speeds.json (run Tools/Blender/clip_speeds.py)"); return false; }
                c.speed = m["speed"]; c.duration = m["duration"];
                float start = 0f, end = c.duration;
                if (c.hitBy != null)
                {
                    // the blow: the frame where the hand (or head) is furthest out over the ground
                    c.hit = m[c.hitBy == "head" ? "headReachTime" : "handReachTime"];
                    start = Mathf.Max(0f, c.hit - 0.55f);
                    end = Mathf.Min(c.duration, c.hit + 0.5f);
                    c.stateSpeed = Mathf.Clamp((c.hit - start) / DamageAt, 0.6f, 2.2f);
                }
                else if (c.cropEnd > 0f) { end = Mathf.Min(c.duration, c.cropEnd); c.stateSpeed = 1.3f; }

                string to = $"{AnimDir}/{Safe(Path.GetDirectoryName(c.file))}_{Safe(Path.GetFileNameWithoutExtension(c.file))}.fbx";
                bool copied = CopyIfChanged(from, to);
                var mi = (ModelImporter)AssetImporter.GetAtPath(to);
                var take = mi.defaultClipAnimations.OrderByDescending(t => t.takeName == "mixamo.com").ThenByDescending(t => t.lastFrame - t.firstFrame).FirstOrDefault();
                if (take == null) { Debug.LogError($"[Mixamo] {c.file}: no animation take"); return false; }
                take.name = c.key;
                take.loopTime = c.loop;
                take.loopPose = c.loop && !c.pose;
                // the NavMeshAgent moves the zombie: every clip is baked in place, facing and height kept as authored
                take.lockRootRotation = true; take.keepOriginalOrientation = true;
                take.lockRootHeightY = true;
                // height from the feet for every clip, crawls too: "Original" put the crawlers' bodies 0.7 m in the
                // air (the humanoid root height is relative to the avatar, not the ground; 2026-11-29)
                take.keepOriginalPositionY = false;
                take.heightFromFeet = true;
                // Ground travel: a looping gait's is taken out of the pose as root motion, which the Animator drops (the
                // agent moves the zombie). Kept in the pose ("baked"), every walk, run and crawl carried the body 0.7-2.9 m
                // ahead of its agent and snapped it back at each loop: crawlers flew across the ground and the Blind's
                // walk went wrong (sixth playtest; measured by ZombieGaitProbe). Measured from the centre of mass: the
                // clips' own root node is the static armature, so "original" would take nothing out. One-shot clips
                // (attacks, hits, the reach pose) keep their few centimetres in the pose.
                bool gait = c.loop && !c.pose;
                take.lockRootPositionXZ = !gait; take.keepOriginalPositionXZ = !gait;
                if (start > 0f || end < c.duration - 0.01f)
                {
                    take.firstFrame = Mathf.Max(take.firstFrame, Mathf.Round(start * 30f));
                    take.lastFrame = Mathf.Min(take.lastFrame, Mathf.Round(end * 30f));
                }
                bool settings = mi.animationType != ModelImporterAnimationType.Human || mi.avatarSetup != ModelImporterAvatarSetup.CopyFromOther
                                || mi.sourceAvatar != xbotAvatar || mi.clipAnimations.Length != 1 || mi.clipAnimations[0].name != c.key
                                || mi.clipAnimations[0].firstFrame != take.firstFrame || mi.clipAnimations[0].lastFrame != take.lastFrame
                                || mi.clipAnimations[0].heightFromFeet != take.heightFromFeet || mi.clipAnimations[0].keepOriginalPositionY != take.keepOriginalPositionY
                                || mi.clipAnimations[0].loopTime != take.loopTime
                                || mi.clipAnimations[0].lockRootPositionXZ != take.lockRootPositionXZ || mi.clipAnimations[0].keepOriginalPositionXZ != take.keepOriginalPositionXZ;
                if (settings || copied)
                {
                    mi.animationType = ModelImporterAnimationType.Human;
                    mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    mi.sourceAvatar = xbotAvatar;
                    mi.importAnimation = true;
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.animationCompression = ModelImporterAnimationCompression.Optimal;
                    mi.clipAnimations = new[] { take };
                    mi.SaveAndReimport();
                }
                c.clip = AssetDatabase.LoadAllAssetsAtPath(to).OfType<AnimationClip>().FirstOrDefault(a => a.name == c.key);
                if (!c.clip) { Debug.LogError($"[Mixamo] {c.file}: clip {c.key} did not import"); return false; }
                clips[c.key] = c;
            }
            Debug.Log("[Mixamo] clips: " + string.Join(", ", Catalogue.Select(c => c.hitBy != null
                ? $"{c.key} (blow at {c.hit:0.00} s, x{c.stateSpeed:0.00})" : c.speed > 0.05f ? $"{c.key} {c.speed:0.00} m/s" : c.key)));
            return true;
        }

        class Slot { public Texture2D baseMap, normalMap; public bool alpha; public string material; }
        class Character { public string name; public GameObject asset; public Avatar avatar; public Slot[] slots; }
        static readonly Dictionary<string, Character> characters = new Dictionary<string, Character>();

        static Character ImportCharacter(string name)
        {
            if (characters.TryGetValue(name, out var cached) && cached.asset) return cached;
            string from = $"{ModelSrc}/Zombie_{name}.fbx", to = $"{ArtDir}/Zombie_{name}.fbx", list = $"{ModelSrc}/Zombie_{name}.textures.json";
            if (!File.Exists(from) || !File.Exists(list)) { Debug.LogError($"[Mixamo] {from} or its texture list missing (run Tools/Blender/zombie_prep.py)"); return null; }
            bool copied = CopyIfChanged(from, to);
            var mi = (ModelImporter)AssetImporter.GetAtPath(to);
            if (copied || mi.animationType != ModelImporterAnimationType.Human || mi.importAnimation || mi.optimizeGameObjects || mi.optimizeBones
                || mi.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = false;
                mi.optimizeGameObjects = false;          // the ragdoll, hit zones and limb tearing need the bone transforms
                // keep bones that move no vertex: the prisoner has lost his right forearm, and with "Strip Bones" its
                // bones went too, so his humanoid avatar had no right lower arm and was invalid (2026-11-29)
                mi.optimizeBones = false;
                mi.importBlendShapes = false;
                mi.importCameras = false; mi.importLights = false;
                // the FBX's own materials are imported only for their names: a detail level that lost every face
                // of one material has fewer submeshes, so slots are matched by name, not by position
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.SaveAndReimport();
            }
            var ch = new Character { name = name, asset = AssetDatabase.LoadAssetAtPath<GameObject>(to) };
            ch.avatar = AssetDatabase.LoadAllAssetsAtPath(to).OfType<Avatar>().FirstOrDefault();
            if (!ch.avatar || !ch.avatar.isHuman || !ch.avatar.isValid)
            {
                // Unity's automatic bone mapping refused the one-armed prisoner's right forearm even with the bone
                // present, kept and skinned. The Mixamo bone names are the same on every character, so map them
                // explicitly from the X Bot's avatar instead of letting the importer guess.
                Debug.LogWarning($"[Mixamo] {name}: the automatic humanoid mapping failed; mapping the bones from the X Bot's avatar");
                MapLikeXBot(mi, ch.asset);
                ch.asset = AssetDatabase.LoadAssetAtPath<GameObject>(to);
                ch.avatar = AssetDatabase.LoadAllAssetsAtPath(to).OfType<Avatar>().FirstOrDefault();
            }
            if (!ch.avatar || !ch.avatar.isHuman || !ch.avatar.isValid) { Debug.LogError($"[Mixamo] {name}: the humanoid avatar is not valid"); return null; }
            ch.slots = ImportTextures(name, list);
            if (ch.slots == null) return null;
            characters[name] = ch;
            return ch;
        }

        /// <summary>
        /// Gives the importer an explicit humanoid map: the X Bot's human-to-bone names (the same "mixamorig:" names),
        /// limited to bones this model has, with this model's own rest pose as the skeleton.
        /// </summary>
        static void MapLikeXBot(ModelImporter mi, GameObject asset)
        {
            var have = new Dictionary<string, Transform>();
            foreach (var t in asset.GetComponentsInChildren<Transform>(true)) have[t.name] = t;
            var human = xbotAvatar.humanDescription.human.Where(h => have.ContainsKey(h.boneName)).ToArray();
            var skeleton = asset.GetComponentsInChildren<Transform>(true)
                .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
            var hd = mi.humanDescription;
            hd.human = human;
            hd.skeleton = skeleton;
            mi.humanDescription = hd;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.SaveAndReimport();
            var missing = xbotAvatar.humanDescription.human.Where(h => !have.ContainsKey(h.boneName)).Select(h => h.humanName);
            Debug.Log($"[Mixamo] {asset.name}: mapped {human.Length} humanoid bones explicitly; not in this model: {string.Join(", ", missing)}");
        }

        /// <summary>
        /// The textures zombie_prep.py saved next to the FBX, bound by its list of which belongs to which material
        /// slot (Unity's FBX materials did not pick up extracted textures: every zombie came out white, 2026-11-29).
        /// </summary>
        static Slot[] ImportTextures(string name, string listPath)
        {
            string srcDir = $"{ModelSrc}/Textures/{name}", dstDir = $"{TexDir}/{name}";
            PrototypeBuilder.EnsureFolder(dstDir);
            string json = File.ReadAllText(listPath);
            var slots = new List<Slot>();
            foreach (Match m in Regex.Matches(json, "\\{\\s*\"slot\"\\s*:\\s*(\\d+)\\s*,\\s*\"material\"\\s*:\\s*\"([^\"]*)\"\\s*,\\s*\"base\"\\s*:\\s*\"([^\"]*)\"\\s*,\\s*\"normal\"\\s*:\\s*\"([^\"]*)\"\\s*,\\s*\"alpha\"\\s*:\\s*(true|false)"))
            {
                var s = new Slot { material = m.Groups[2].Value, alpha = m.Groups[5].Value == "true" };
                s.baseMap = ImportTexture(srcDir, dstDir, m.Groups[3].Value, false, s.alpha);
                s.normalMap = ImportTexture(srcDir, dstDir, m.Groups[4].Value, true, false);
                if (!s.baseMap) Debug.LogError($"[Mixamo] {name}: material {s.material} has no colour texture");
                slots.Add(s);
            }
            if (slots.Count == 0) { Debug.LogError($"[Mixamo] {name}: no material slots in {listPath}"); return null; }
            return slots.ToArray();
        }

        static Texture2D ImportTexture(string srcDir, string dstDir, string file, bool normal, bool alpha)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string from = $"{srcDir}/{file}", to = $"{dstDir}/{file}";
            if (!File.Exists(from)) { Debug.LogError($"[Mixamo] texture missing: {from}"); return null; }
            CopyIfChanged(from, to);
            var ti = AssetImporter.GetAtPath(to) as TextureImporter;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti && (ti.textureType != type || ti.maxTextureSize != 1024 || ti.alphaIsTransparency != alpha))
            {
                ti.textureType = type;
                ti.sRGBTexture = !normal;
                ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = alpha;
                ti.maxTextureSize = 1024;            // 7 characters at 1024: about 25 MB with normals (PERF001 budget)
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        // ------------------------------------------------------------------ materials
        static readonly Color[] Tints =
        {
            Color.white,
            new Color(0.9f, 0.95f, 0.88f),     // sickly green-grey
            new Color(1f, 0.93f, 0.88f),       // warm, fresher
            new Color(0.86f, 0.86f, 0.89f),    // grey, long dead
        };
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        /// <summary>The texture-list slot for an imported material (by its Blender name), else by position.</summary>
        static int SlotFor(Character ch, Material imported, int index)
        {
            string n = imported ? imported.name.Replace(" (Instance)", "") : "";
            for (int i = 0; i < ch.slots.Length; i++) if (ch.slots[i].material == n) return i;
            Debug.LogWarning($"[Mixamo] {ch.name}: material '{n}' is not in the texture list; using slot {index}");
            return Mathf.Clamp(index, 0, ch.slots.Length - 1);
        }

        static Material ZombieMaterial(Character ch, int slot, int tint)
        {
            string key = $"Mixamo_{ch.name}_{slot}_{tint}";
            if (materials.TryGetValue(key, out var mat) && mat) return mat;
            var src = slot < ch.slots.Length ? ch.slots[slot] : null;
            mat = new Material(MaterialLibrary.Toon(Color.white, 0f, 0.06f)) { name = key };
            if (src != null && src.baseMap) mat.SetTexture("_BaseMap", src.baseMap);
            if (src != null && src.normalMap) { mat.SetTexture("_BumpMap", src.normalMap); mat.SetFloat("_HasBumpMap", 1f); mat.SetFloat("_BumpScale", 1f); }
            if (src != null && src.alpha)
            {
                // hair cards and torn cloth: cut out, drawn from both sides, after the opaque geometry
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.SetFloat("_Cull", (float)CullMode.Off);
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            mat.SetColor("_BaseColor", Tints[tint % Tints.Length]);
            mat.SetFloat(MaterialLibrary.RimId, 0.06f);
            materials[key] = mat;
            return mat;
        }

        // ------------------------------------------------------------------ controller
        static AnimatorController MakeController(string prefabName, Moves mv, out float topSpeed)
        {
            PrototypeBuilder.EnsureFolder(CtrlDir);
            string path = $"{CtrlDir}/{prefabName}.controller";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("MoveMul", AnimatorControllerParameterType.Float);
            ac.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("AttackIndex", AnimatorControllerParameterType.Int);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("HitIndex", AnimatorControllerParameterType.Int);
            var ps = ac.parameters;
            foreach (var p in ps) if (p.name == "MoveMul") p.defaultFloat = 1f;
            ac.parameters = ps;
            var sm = ac.layers[0].stateMachine;

            AnimatorState loco;
            topSpeed = 0f;
            if (mv.crawl)
            {
                loco = sm.AddState("Crawl", new Vector3(300, 0, 0));
                loco.motion = clips[mv.idle].clip;
                topSpeed = clips[mv.idle].speed;
            }
            else
            {
                loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
                tree.blendType = BlendTreeType.Simple1D;
                tree.blendParameter = "Speed";
                tree.useAutomaticThresholds = false;
                tree.AddChild(clips[mv.idle].clip, 0f);
                foreach (var g in mv.gaits)
                {
                    tree.AddChild(clips[g].clip, clips[g].speed);
                    topSpeed = Mathf.Max(topSpeed, clips[g].speed);
                }
            }
            loco.speedParameterActive = true;
            loco.speedParameter = "MoveMul";
            sm.defaultState = loco;

            for (int i = 0; i < mv.attacks.Length; i++)
            {
                var c = clips[mv.attacks[i]];
                var st = sm.AddState("Attack_" + c.key, new Vector3(600, i * 60, 0));
                st.motion = c.clip;
                st.speed = c.stateSpeed;
                var t = sm.AddAnyStateTransition(st);
                t.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                t.AddCondition(AnimatorConditionMode.Equals, i, "AttackIndex");
                t.hasExitTime = false; t.hasFixedDuration = true; t.duration = c.pose ? 0.15f : 0.08f;
                t.canTransitionToSelf = true;
                var back = st.AddTransition(loco);
                back.hasExitTime = true; back.hasFixedDuration = true;
                // a pose clip (the crawler's reach) is one frame long and loops: hold it about a third of a second
                back.exitTime = c.pose ? 10f : 0.9f;
                back.duration = c.pose ? 0.3f : 0.18f;
            }
            for (int i = 0; i < mv.hits.Length; i++)
            {
                var c = clips[mv.hits[i]];
                var st = sm.AddState("Hit_" + c.key, new Vector3(600, -120 - i * 60, 0));
                st.motion = c.clip;
                st.speed = c.stateSpeed;
                var t = sm.AddAnyStateTransition(st);
                t.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
                t.AddCondition(AnimatorConditionMode.Equals, i, "HitIndex");
                t.hasExitTime = false; t.hasFixedDuration = true; t.duration = 0.06f;
                t.canTransitionToSelf = true;
                var back = st.AddTransition(loco);
                back.hasExitTime = true; back.hasFixedDuration = true; back.exitTime = 0.85f; back.duration = 0.2f;
            }
            EditorUtility.SetDirty(ac);
            return ac;
        }

        // ------------------------------------------------------------------ prefab
        static Bounds WorldBounds(SkinnedMeshRenderer r)
        {
            // the bind pose (T-pose) box from the mesh itself: an Animator-less, never-rendered renderer has no reliable bounds
            var mb = r.sharedMesh.bounds;
            var b = new Bounds(r.transform.TransformPoint(mb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(r.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return b;
        }

        static Transform HumanBone(Transform root, Avatar av, HumanBodyBones hb)
        {
            string human = HumanTrait.BoneName[(int)hb];
            foreach (var h in av.humanDescription.human)
                if (h.humanName == human) return RagdollProfile.Find(root, h.boneName);
            return null;
        }

        class Look { public string character; public float height; public int tint; public Moves moves; }

        static GameObject Build(ZombieVariant v, string prefabName, Look look)
        {
            var ch = ImportCharacter(look.character);
            if (ch == null) return null;          // a plain class: no Unity null check
            var go = new GameObject(prefabName) { layer = Layers.Zombie };
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(ch.asset);
            if (PrefabUtility.IsPartOfPrefabInstance(inst)) PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Model";
            inst.transform.SetParent(go.transform, false);
            bool crawl = look.moves.crawl;

            // renderers: the game's lit shader with the character's colour and normal maps, three detail levels
            var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var lods = new List<Renderer>[3] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
            foreach (var r in smrs)
            {
                var imported = r.sharedMaterials;
                var mats = new Material[imported.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = ZombieMaterial(ch, SlotFor(ch, imported[i], i), look.tint);
                r.sharedMaterials = mats;
                int lod = r.name.EndsWith("_LOD2") ? 2 : r.name.EndsWith("_LOD1") ? 1 : 0;
                lods[lod].Add(r);
                r.quality = lod == 0 ? SkinQuality.Bone4 : SkinQuality.Bone2;
                r.shadowCastingMode = lod == 2 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.skinnedMotionVectors = lod == 0;
                // a crawler lies outside its standing (T-pose) bounds: let it compute its own, or it vanishes at screen edges
                r.updateWhenOffscreen = crawl;
            }
            // the FBX importer adds a LODGroup itself for meshes named _LOD0/1/2, on whichever node holds them:
            // reuse it (a second group over the same renderers, or a second AddComponent, breaks; QA 2026-11-29)
            var lg = inst.GetComponentInChildren<LODGroup>(true);
            if (!lg) lg = inst.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.25f, lods[0].ToArray()), new LOD(0.08f, lods[1].ToArray()), new LOD(0.012f, lods[2].ToArray()) });
            lg.fadeMode = LODFadeMode.None;

            // size: feet on the ground, the given height (measured on the T-pose mesh, hair and hats included)
            var b = WorldBounds(lods[0].Count > 0 ? (SkinnedMeshRenderer)lods[0][0] : smrs[0]);
            foreach (var r in lods[0]) b.Encapsulate(WorldBounds((SkinnedMeshRenderer)r));
            float s = look.height / Mathf.Max(0.1f, b.size.y);
            inst.transform.localScale *= s;
            inst.transform.localPosition = new Vector3(0f, -b.min.y * s, 0f);
            float k = look.height / 1.8f;

            var animator = inst.GetComponent<Animator>();
            if (!animator) animator = inst.AddComponent<Animator>();
            animator.avatar = ch.avatar;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;     // research A1: off-screen zombies cost nothing
            animator.runtimeAnimatorController = MakeController(prefabName, look.moves, out float topSpeed);

            var hips = HumanBone(inst.transform, ch.avatar, HumanBodyBones.Hips);
            float hipsHeight = hips ? hips.position.y - go.transform.position.y : 0.95f * k;
            var drv = go.AddComponent<ZombieMecanim>();
            drv.animator = animator;
            drv.strideScale = hipsHeight / Mathf.Max(0.3f, xbotHips);
            drv.topSpeed = Mathf.Max(0.3f, topSpeed);
            drv.maxMul = look.moves.maxMul;
            drv.attackCount = look.moves.attacks.Length;
            drv.hitCount = look.moves.hits.Length;
            drv.crawling = crawl;
            drv.crawlReference = crawl ? clips[look.moves.idle].speed : 0.43f;
            if (crawl)
            {
                var touch = new List<Transform>();
                foreach (var hb in new[] { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
                                           HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                                           HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                {
                    var t = HumanBone(inst.transform, ch.avatar, hb);
                    if (t) touch.Add(t);
                }
                drv.groundBones = touch.ToArray();
                drv.groundClearance = 0.07f * k;
            }

            // gameplay components (as the Quaternius zombies have them)
            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = crawl ? 0.35f : 0.32f * k;
            agent.height = crawl ? 0.8f : 1.8f * k;
            agent.angularSpeed = 360f; agent.acceleration = 10f; agent.stoppingDistance = 1.1f; agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            var z = go.AddComponent<Zombie>();
            z.variant = v;
            z.ApplyVariantDefaults();
            drv.zombie = z;
            var body = go.AddComponent<CapsuleCollider>();
            if (crawl)
            {
                // the crawl clip keeps the hips over the agent and the body along its forward axis
                body.direction = 2; body.center = new Vector3(0f, 0.25f * k, 0.05f * k); body.height = 1.7f * k; body.radius = 0.28f * k;
            }
            else { body.center = new Vector3(0f, 0.8f * k, 0f); body.height = 1.55f * k; body.radius = 0.28f * k; }
            go.AddComponent<HitZone>().owner = z;
            var head = HumanBone(inst.transform, ch.avatar, HumanBodyBones.Head);
            if (head)
            {
                var hc = head.gameObject.AddComponent<SphereCollider>();
                hc.radius = 0.13f * k / Mathf.Max(0.0001f, head.lossyScale.x);
                // the head bone sits at the top of the neck; the skull's centre is about 10 cm above it
                hc.center = head.InverseTransformPoint(head.position + Vector3.up * 0.1f * k);
                var hz = head.gameObject.AddComponent<HitZone>();
                hz.owner = z; hz.isHead = true; hz.multiplier = 1f;
            }
            RagdollProfile.BuildFromHumanoid(inst.transform, hb => HumanBone(inst.transform, ch.avatar, hb), k);
            ModelBuilder.SetLayerRecursive(go, Layers.Zombie);
            return go;
        }

        static GameObject Make(ZombieVariant v, string prefabName, Look look)
        {
            var go = Build(v, prefabName, look);
            return go ? PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Zombies/{prefabName}.prefab", false) : null;
        }

        /// <summary>Imports the characters and clips. False (with an error logged) when anything is missing.</summary>
        public static bool Prepare()
        {
            if (!Available) { Debug.LogWarning("[Mixamo] zombie sources missing: using the Quaternius zombies"); return false; }
            characters.Clear(); materials.Clear();
            PrototypeBuilder.EnsureFolder(AnimDir);
            if (AssetDatabase.IsValidFolder(OldTexDir)) AssetDatabase.DeleteAsset(OldTexDir);
            PrototypeBuilder.EnsureFolder(TexDir);
            return ImportXBot() && ImportClips();
        }

        /// <summary>
        /// Fills every type that has a Mixamo body (ZOM003's cast). Firefighters and hounds are left to the caller.
        /// Returns how many prefabs were made.
        /// </summary>
        public static int BuildTypes(ZombieLibrary lib, ref int n)
        {
            int made = 0;
            int counter = n;
            void Add(List<GameObject> list, ZombieVariant v, string type, string character, float height, Moves mv)
            {
                counter++;
                var look = new Look { character = character, height = height * (1f + ((counter * 7) % 5 - 2) * 0.012f), tint = counter % Tints.Length, moves = mv };
                var p = Make(v, $"Zombie_{type}_{counter}", look);
                if (p) { list.Add(p); made++; }
            }
            // ordinary infected: the civilian woman and man and the prisoner, in three walking styles
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Zombiegirl", 1.66f, ShamblerA);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Zombiegirl", 1.7f, ShamblerB);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Romero", 1.76f, ShamblerB);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Romero", 1.8f, ShamblerC);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Romero", 1.78f, ShamblerA);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Prisoner", 1.8f, ShamblerC);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Prisoner", 1.84f, ShamblerA);
            Add(lib.walkers, ZombieVariant.Walker, "Walker", "Prisoner", 1.78f, ShamblerB);
            // runners: fresh, lean
            Add(lib.runners, ZombieVariant.Runner, "Runner", "Zombiegirl", 1.68f, Sprinter);
            Add(lib.runners, ZombieVariant.Runner, "Runner", "Romero", 1.74f, Sprinter);
            // the mutant: brutes, and scaled up as the giant (the Behemoth boss is a giant made bigger at runtime)
            Add(lib.brutes, ZombieVariant.Brute, "Brute", "Parasite", 2.0f, Heavy);
            Add(lib.brutes, ZombieVariant.Brute, "Brute", "Parasite", 2.06f, Heavy);
            Add(lib.giants, ZombieVariant.Giant, "Giant", "Parasite", 2.55f, Heavy);
            // the blind: skinless, long claws
            Add(lib.blind, ZombieVariant.Blind, "Blind", "Skeletonzombie", 1.78f, Blind);
            Add(lib.blind, ZombieVariant.Blind, "Blind", "Skeletonzombie", 1.84f, Blind);
            // crawlers drag themselves on their bellies
            Add(lib.crawlers, ZombieVariant.Crawler, "Crawler", "Romero", 1.78f, Crawler);
            Add(lib.crawlers, ZombieVariant.Crawler, "Crawler", "Prisoner", 1.8f, Crawler);
            // uniforms: British police, and the British army (the retextured officer)
            Add(lib.police, ZombieVariant.Police, "Police", "Copzombie", 1.8f, ShamblerA);
            Add(lib.police, ZombieVariant.Police, "Police", "Copzombie", 1.84f, ShamblerB);
            Add(lib.police, ZombieVariant.Police, "Police", "Copzombie", 1.78f, ShamblerC);
            Add(lib.soldiers, ZombieVariant.Soldier, "Soldier", "Warzombie", 1.82f, ShamblerA);
            Add(lib.soldiers, ZombieVariant.Soldier, "Soldier", "Warzombie", 1.86f, ShamblerB);
            Add(lib.soldiers, ZombieVariant.Soldier, "Soldier", "Warzombie", 1.8f, ShamblerC);
            n = counter;
            Debug.Log($"[Mixamo] {made} zombie prefabs on the Animator (strides measured against an X Bot hip height of {xbotHips:0.00} m)");
            if (made < 23) Debug.LogError($"[Mixamo] only {made} of 23 zombie prefabs were built");
            return made;
        }
    }
}
