using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ZS.EditorTools
{
    /// <summary>
    /// One-click generator for the whole prototype: items, loot tables, map, player, lighting, navmesh.
    /// Menu: Zombie Survival / Rebuild Prototype Scene
    /// </summary>
    public static class PrototypeBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Prototype.unity";
        public const string GenDir = "Assets/_Project/Generated";

        [MenuItem("Zombie Survival/Rebuild Prototype Scene (keeps item stats)", priority = 1)]
        static void MenuRebuild()
        {
            if (!EditorUtility.DisplayDialog("Rebuild prototype scene", "This regenerates the whole map and overwrites Prototype.unity. Item stats you tweaked in Assets/_Project/Data are kept.", "Rebuild", "Cancel")) return;
            Build(false);
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Zombie Survival/Reset Item Data To Defaults", priority = 20)]
        static void MenuResetItems()
        {
            if (!EditorUtility.DisplayDialog("Reset item data", "Overwrite every weapon/item/loot table value with the defaults from ItemCatalogBuilder.cs?", "Reset", "Cancel")) return;
            ItemCatalogBuilder.Build(true);
        }

        [MenuItem("Zombie Survival/Take Screenshots", priority = 40)]
        static void MenuShots() => Screenshots.CaptureAll();

        /// <summary>Entry point for batch mode: -executeMethod ZS.EditorTools.PrototypeBuilder.BatchBuild</summary>
        public static void BatchBuild()
        {
            try
            {
                Build(true);
                Screenshots.CaptureAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Windows build into Builds/Windows (batch: -executeMethod ZS.EditorTools.PrototypeBuilder.BatchPlayerBuild)</summary>
        [MenuItem("Zombie Survival/Build Windows Player", priority = 60)]
        public static void BuildWindowsPlayer()
        {
            ProjectSetup.Apply();
            // D3D11 first: noticeably cheaper per draw call than D3D12 for this many objects, runs on older GPUs,
            // and avoided a D3D12 driver crash on exit seen during testing. D3D12 stays as a fallback.
            PlayerSettings.productName = "Dead Valley";
            PlayerSettings.enableFrameTimingStats = true;   // lets -perfprobe split frame time into CPU and GPU   // window title; working title lives in GameInfo.Title
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, UnityEngine.Rendering.GraphicsDeviceType.Direct3D12 });
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Windows/ZombieSurvival.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[Builder] Player build: {report.summary.result}, {report.summary.totalSize / 1e6:0.0} MB, {report.summary.totalTime.TotalSeconds:0}s");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new Exception("Player build failed");
        }

        public static void BatchPlayerBuild()
        {
            try { BuildWindowsPlayer(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void BatchShots()
        {
            try
            {
                EditorSceneManager.OpenScene(ScenePath);
                Screenshots.CaptureAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build(bool resetItems)
        {
            var t0 = DateTime.Now;
            ProjectSetup.Apply();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            if (AssetDatabase.IsValidFolder(PrefabBaker.PrefabDir)) AssetDatabase.DeleteAsset(PrefabBaker.PrefabDir);
            EnsureFolder(GenDir);
            EnsureFolder("Assets/_Project/Scenes");
            EnsureBaseMaterials();
            MaterialLibrary.ClearCache();
            MeshFactory.ClearCache();

            // surface textures (brick, slate, wood...) for every merged building/prop mesh
            MeshCombiner.DetailArray = DetailTextures.BuildDetailArray(GenDir);
            MeshCombiner.DetailNormalArray = DetailTextures.BuildNormalArray(GenDir);
            var cat = ItemCatalogBuilder.Build(resetItems);
            SoundImporter.ImportAll();
            // weapons, items, zombies become editable prefabs; items get rendered icons
            PrefabBaker.BakeWeaponsAndItems(cat);
            PrefabBaker.BakeIcons(cat);
            var zombieLib = PrefabBaker.BakeZombies();
            Debug.Log("[Builder] Prefabs and icons baked");

            var ctx = new BuildCtx { cat = cat, font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") };
            var world = new GameObject("World").transform;
            Transform Child(string n) { var g = new GameObject(n); g.transform.SetParent(world, false); return g.transform; }
            ctx.roads = Child("Roads");
            ctx.buildings = Child("Buildings");
            ctx.props = Child("Props");
            ctx.vegetation = Child("Vegetation");
            ctx.loot = Child("LootSpawns");
            ctx.spawners = Child("Spawners");
            ctx.regions = Child("Regions");

            SetupLighting();
            // the town is built with single-step bevels (see MeshFactory.DefaultBevelSteps); it was the GPU's main cost
            MeshFactory.DefaultBevelSteps = 1;
            MorristonBuilder.InWorld = World.WorldBuilder.Enabled;
            try
            {
                MorristonBuilder.Build(ctx, world);
                // the remaster's 3 x 3 km open world round the town, and its sections (World/WorldBuilder.cs)
                World.WorldBuilder.Build(ctx, world);
            }
            finally { MeshFactory.DefaultBevelSteps = 2; }
            Debug.Log($"[Builder] Map laid out: {ctx.containers.Count} searchable containers (in prefabs), {ctx.lootPoints.Count} loot spawn points");

            var player = CreatePlayer(cat, MorristonBuilder.FirstSpawn);
            CreateGameManager(cat, player, zombieLib);
            CreatePostProcessing();

            SaveGeneratedAssets();
            BakeNavMesh();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"[Builder] Done in {(DateTime.Now - t0).TotalSeconds:0.0}s -> {ScenePath}");
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        static void EnsureBaseMaterials()
        {
            const string toonPath = "Assets/_Project/Resources/ZS_ToonBase.mat";
            const string unlitPath = "Assets/_Project/Resources/ZS_UnlitBase.mat";
            EnsureFolder("Assets/_Project/Resources");
            if (!AssetDatabase.LoadAssetAtPath<Material>(toonPath))
            {
                var sh = Shader.Find("ZS/Toon");
                if (!sh) throw new Exception("ZS/Toon shader not found or failed to compile");
                AssetDatabase.CreateAsset(new Material(sh) { enableInstancing = true }, toonPath);
            }
            var toonBase = AssetDatabase.LoadAssetAtPath<Material>(toonPath);
            toonBase.SetColor("_ShadowTint", new Color(0.55f, 0.58f, 0.68f));
            EditorUtility.SetDirty(toonBase);
            if (!AssetDatabase.LoadAssetAtPath<Material>(unlitPath))
                AssetDatabase.CreateAsset(new Material(Shader.Find("Universal Render Pipeline/Unlit")) { enableInstancing = true }, unlitPath);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ lighting & post
        // the remaster's region sandbox (World/RegionContract.cs) lights its test scene like the real map
        internal static void SetupLightingForSandbox() => SetupLighting();
        internal static void CreatePostProcessingForSandbox() => CreatePostProcessing();

        static void SetupLighting()
        {
            // Overhaul 2026-11-29 (ART004, art direction ART002): a damp British afternoon with the sun breaking
            // through. Stronger sun against a lower, cooler ambient for Left 4 Dead 2 contrast; SSAO and soft
            // shadows ground everything; exponential haze eats the distance; a muted Project Zomboid palette.
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.9f, 0.78f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.86f;
            sun.shadowBias = 0.05f; sun.shadowNormalBias = 0.35f;
            sunGo.transform.rotation = Quaternion.Euler(32f, -55f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.56f, 0.64f);
            RenderSettings.ambientEquatorColor = new Color(0.47f, 0.48f, 0.47f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.29f, 0.27f);   // 0.22 left shaded roads black
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.6f, 0.63f, 0.645f);
            RenderSettings.fogDensity = 0.0095f;               // ~96% clear at 20 m, ~40% at 100 m, ~10% at 160 m
            RenderSettings.fogStartDistance = 18f;             // kept for the linear fallback
            RenderSettings.fogEndDistance = 165f;

            // the overcast sky painted in Blender (Tools/Blender/sky_gen.py): clouds and haze instead of the empty
            // procedural gradient, and the source of every sky reflection on glass and paint
            Material sky;
            const string skySrc = "SourceAssets/Sky/Sky_Overcast.png", skyDir = "Assets/_Project/Art/Sky", skyPath = skyDir + "/Sky_Overcast.png";
            if (System.IO.File.Exists(skySrc))
            {
                EnsureFolder(skyDir);
                if (!System.IO.File.Exists(skyPath) || new System.IO.FileInfo(skySrc).Length != new System.IO.FileInfo(skyPath).Length)
                {
                    System.IO.File.Copy(skySrc, skyPath, true);
                    AssetDatabase.ImportAsset(skyPath, ImportAssetOptions.ForceSynchronousImport);
                }
                var ti = (TextureImporter)AssetImporter.GetAtPath(skyPath);
                ti.textureShape = TextureImporterShape.Texture2D;
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.mipmapEnabled = false;                         // mips make a seam at the panorama's wrap
                ti.maxTextureSize = 4096;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
                sky = new Material(Shader.Find("Skybox/Panoramic"));
                sky.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(skyPath));
                sky.SetFloat("_Mapping", 1f);                     // latitude-longitude
                sky.SetFloat("_ImageType", 0f);                   // 360 degrees
                sky.SetFloat("_Exposure", 0.95f);
                sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));  // 0.5 = unchanged
                sky.SetFloat("_Rotation", 0f);
            }
            else
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_AtmosphereThickness", 1.6f);         // hazier, paler sky
                sky.SetColor("_SkyTint", new Color(0.48f, 0.52f, 0.58f));
                sky.SetColor("_GroundColor", new Color(0.45f, 0.47f, 0.46f));
                sky.SetFloat("_Exposure", 1.1f);
            }
            AssetDatabase.CreateAsset(sky, GenDir + "/Sky.mat");
            RenderSettings.skybox = sky;

            var ls = new LightingSettings { name = "PrototypeLighting", bakedGI = false, realtimeGI = false, autoGenerate = false };
            AssetDatabase.CreateAsset(ls, GenDir + "/PrototypeLighting.lighting");
            Lightmapping.lightingSettings = ls;
            DynamicGI.UpdateEnvironment();
        }

        static void CreatePostProcessing()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, GenDir + "/PostFX.asset");
            // the grade (ART004): filmic ACES, cooler shadows and warmer highlights, muted colour, a little lens
            var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(0.95f); bloom.intensity.Override(0.4f); bloom.scatter.Override(0.65f);
            // first overhaul build: the asphalt crushed to black and the shadows went purple, so the contrast, the
            // black lift and the blue in the shadows were all eased (2026-11-29)
            var ca = profile.Add<ColorAdjustments>(true); ca.postExposure.Override(0.55f); ca.contrast.Override(10f); ca.saturation.Override(-24f); ca.colorFilter.Override(new Color(0.98f, 1f, 0.96f));
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(-3f); wb.tint.Override(1f);
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.99f, 1f, 1.03f, 0f));
            smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
            smh.highlights.Override(new Vector4(1.03f, 1.01f, 0.97f, 0f));
            var lgg = profile.Add<LiftGammaGain>(true); lgg.lift.Override(new Vector4(1f, 1f, 1.01f, 0f));
            var chroma = profile.Add<ChromaticAberration>(true); chroma.intensity.Override(0.07f);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Medium1); grain.intensity.Override(0.22f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.32f); vig.smoothness.Override(0.55f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("PostProcessing");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }

        // ------------------------------------------------------------------ player & manager
        static PlayerController CreatePlayer(Catalog cat, Transform spawn)
        {
            var p = new GameObject("Player");
            p.layer = Layers.Player;
            p.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var cc = p.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.45f; cc.slopeLimit = 50f; cc.skinWidth = 0.04f;
            p.AddComponent<PlayerStats>();
            p.AddComponent<Inventory>();
            var mastery = p.AddComponent<WeaponMastery>();
            mastery.config = cat.mastery;

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(p.transform, false);
            pivot.transform.localPosition = new Vector3(0, 1.66f, 0);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(pivot.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 175f;   // just past the fog end: everything further is invisible anyway
            cam.fieldOfView = 68f;
            camGo.AddComponent<AudioListener>();
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            var pc = p.AddComponent<PlayerController>();
            pc.cam = cam;
            pc.cameraPivot = pivot.transform;
            var wh = p.AddComponent<WeaponHandler>();
            wh.cam = cam;
            wh.viewRoot = camGo.transform;
            wh.fists = cat.db.fists;
            var pi = p.AddComponent<PlayerInteractor>();
            pi.cam = cam;
            p.AddComponent<ItemUser>();          // eating, drinking, bandaging take time and show it (ART001)
            return pc;
        }

        static void CreateGameManager(Catalog cat, PlayerController player, ZombieLibrary zombieLib)
        {
            var go = new GameObject("GameManager");
            var gm = go.AddComponent<GameManager>();
            gm.database = cat.db;
            gm.masteryConfig = cat.mastery;
            gm.zombieLoot = cat.L("lt_zombie");
            gm.zombieLibrary = zombieLib;
            gm.player = player;
            gm.firstSpawn = MorristonBuilder.FirstSpawn;
            gm.spawnPoints = MorristonBuilder.SpawnPoints.ToArray();
            // every named area in the scene: Morriston's, the countryside's and the sections'
            gm.regions = Object.FindObjectsByType<RegionZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).OrderBy(r => r.name).ToArray();
            go.AddComponent<HUD>();
        }

        // ------------------------------------------------------------------ assets
        static void SaveGeneratedAssets()
        {
            EnsureFolder(GenDir + "/Materials");
            int mats = 0;
            // only materials the scene actually uses (most per-colour materials were merged into vertex colours)
            var used = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                    if (m && !AssetDatabase.Contains(m)) used.Add(m);
            foreach (var m in used)
            {
                string path = $"{GenDir}/Materials/{m.name}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path)) path = $"{GenDir}/Materials/{m.name}_{System.Guid.NewGuid().ToString("N").Substring(0, 6)}.mat";
                AssetDatabase.CreateAsset(m, path);
                mats++;
            }

            var meshes = new HashSet<Mesh>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (mf.sharedMesh && !AssetDatabase.Contains(mf.sharedMesh)) meshes.Add(mf.sharedMesh);
            foreach (var mc in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (mc.sharedMesh && !AssetDatabase.Contains(mc.sharedMesh)) meshes.Add(mc.sharedMesh);
            var container = new Mesh { name = "GeneratedMeshes" };
            AssetDatabase.CreateAsset(container, GenDir + "/GeneratedMeshes.asset");
            foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Builder] Saved {mats} materials and {meshes.Count} meshes");
        }

        static void BakeNavMesh()
        {
            var go = new GameObject("NavMesh");
            var surf = go.AddComponent<NavMeshSurface>();
            surf.collectObjects = CollectObjects.All;
            surf.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surf.layerMask = 1 << Layers.Default;
            surf.overrideVoxelSize = true;
            surf.voxelSize = 0.1f;   // 0.15 closed most 1.1-1.2 m doorways once the 0.35 m agent radius was eroded
            surf.overrideTileSize = true;
            surf.tileSize = 256;
            surf.minRegionArea = 8f;
            var t0 = DateTime.Now;
            surf.BuildNavMesh();
            var data = surf.navMeshData;
            if (data)
            {
                AssetDatabase.CreateAsset(data, GenDir + "/NavMesh.asset");
                surf.navMeshData = data;
            }
            EditorUtility.SetDirty(surf);
            var tri = NavMesh.CalculateTriangulation();
            var b = data ? data.sourceBounds : default;
            Debug.Log($"[Builder] NavMesh baked in {(DateTime.Now - t0).TotalSeconds:0.0}s, {tri.indices.Length / 3} triangles over {b.size.x:0} x {b.size.z:0} m, agent radius {NavMesh.GetSettingsByID(0).agentRadius}");
        }
    }

    /// <summary>Project-wide settings the prototype relies on (layers, navmesh agent size, URP quality).</summary>
    public static class ProjectSetup
    {
        /// <summary>GPU occlusion culling for the GPU Resident Drawer (hides houses behind houses on the GPU).</summary>
        public static bool GpuOcclusion = System.Environment.GetEnvironmentVariable("ZS_GPU_OCCLUSION") == "1";

        public static void Apply()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            void SetLayer(int i, string n) { var p = layers.GetArrayElementAtIndex(i); if (p.stringValue != n) p.stringValue = n; }
            SetLayer(Layers.Player, "Player");
            SetLayer(Layers.Zombie, "Zombie");
            SetLayer(Layers.Interactable, "Interactable");
            tagManager.ApplyModifiedPropertiesWithoutUndo();

            // 64 real voices (Unity's default is 32): a rush of 60 zombies plus layered gunfire ran out (audio research)
            var audioAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset");
            if (audioAssets.Length > 0)
            {
                var audio = new SerializedObject(audioAssets[0]);
                var real = audio.FindProperty("m_RealVoiceCount");
                if (real != null && real.intValue < 64) { real.intValue = 64; audio.ApplyModifiedPropertiesWithoutUndo(); }
            }

            var nav = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
            if (nav.Length > 0)
            {
                var so = new SerializedObject(nav[0]);
                var settings = so.FindProperty("m_Settings");
                if (settings != null && settings.arraySize > 0)
                {
                    var s0 = settings.GetArrayElementAtIndex(0);
                    s0.FindPropertyRelative("agentRadius").floatValue = 0.35f;
                    s0.FindPropertyRelative("agentHeight").floatValue = 1.8f;
                    s0.FindPropertyRelative("agentClimb").floatValue = 0.45f;
                    s0.FindPropertyRelative("agentSlope").floatValue = 42f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // URP (overhaul 2026-11-29, ART004): four soft shadow cascades over 100 m at 4096 and screen-space ambient
            // occlusion, for the high-end light the art direction asks for. Measured against the 136 FPS baseline.
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (!asset) continue;
                bool mobile = asset.name.Contains("Mobile");
                asset.shadowDistance = mobile ? 60f : 100f;
                asset.shadowCascadeCount = mobile ? 2 : 4;
                if (!mobile) asset.cascade4Split = new Vector3(0.06f, 0.18f, 0.42f);
                asset.mainLightShadowmapResolution = mobile ? 2048 : 4096;
                asset.msaaSampleCount = 2;
                asset.supportsHDR = true;
                EditorUtility.SetDirty(asset);
            }
            // GPU Resident Drawer: the town is ~2,400 buildings made from ~74 prefabs, so the same meshes repeat
            // everywhere and can be drawn instanced. The frame was bound by the number of draw calls (house shells),
            // not by triangles. Needs Forward+ (already on), the SRP Batcher, the BRG shader variants and no static
            // batching. Measured in Logs and in the Obsidian note zs-todo-optimization.
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (!asset) continue;
                var so = new SerializedObject(asset);
                so.FindProperty("m_UseSRPBatcher").boolValue = true;
                so.FindProperty("m_GPUResidentDrawerMode").intValue = 1;   // Instanced Drawing
                so.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras").boolValue = GpuOcclusion;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }
            {
                // BatchRendererGroup variants: Keep All. Use the API: the raw serialized value is not the enum's
                // KeepAll (writing 1 made the drawer's validator refuse and strip the DOTS shader variants).
                var gs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
                gs.FindProperty("m_BrgStripping").intValue = (int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll;
                gs.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[Builder] BatchRendererGroup variants: {UnityEditor.Rendering.EditorGraphicsSettings.batchRendererGroupShaderStrippingMode} (value {(int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll} = KeepAll)");
                var ps = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
                var batching = ps.FindProperty("m_BuildTargetBatching");
                for (int i = 0; batching != null && i < batching.arraySize; i++)
                {
                    var e = batching.GetArrayElementAtIndex(i);
                    if (e.FindPropertyRelative("m_BuildTarget").stringValue == "Standalone")
                        e.FindPropertyRelative("m_StaticBatching").boolValue = false;   // the drawer replaces it
                }
                ps.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
            {
                var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                if (!rd) continue;
                foreach (var f in rd.rendererFeatures)
                {
                    if (!f || !f.GetType().Name.Contains("AmbientOcclusion")) continue;
                    // SSAO on (it was forced off until the overhaul): contact shadows under cars, in corners, under
                    // eaves and between bricks. Depth-normals source; ZS/Toon has a DepthNormals pass and reads both
                    // the indirect and the direct occlusion.
                    bool pc = !rd.name.Contains("Mobile");
                    f.SetActive(pc);
                    var so = new SerializedObject(f);
                    void Set(string prop, float v) { var p = so.FindProperty("m_Settings." + prop); if (p != null) { if (p.propertyType == SerializedPropertyType.Float) p.floatValue = v; else p.intValue = (int)v; } else Debug.LogWarning("[Builder] SSAO setting not found: " + prop); }
                    Set("Intensity", 0.85f);
                    Set("DirectLightingStrength", 0.3f);
                    Set("Radius", 0.4f);
                    Set("Falloff", 80f);
                    Set("Source", 1f);          // depth + normals
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(f);
                }
                EditorUtility.SetDirty(rd);
            }
            PlayerSettings.productName = "Dead Valley";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            AssetDatabase.SaveAssets();
        }
    }

    /// <summary>Merges many small renderers into a few big meshes per material (huge draw-call savings).</summary>
    public static class MeshCombiner
    {
        public static void CombineEachChild(Transform container)
        {
            var roots = new List<Transform>();
            foreach (Transform c in container) roots.Add(c);
            foreach (var r in roots) Combine(r, float.MaxValue, r.name);
        }

        public static void CombineCells(Transform root, float cell, string name) => Combine(root, cell, name);

        /// <summary>Combines everything under root except the given subtree (e.g. "Furniture").</summary>
        public static void CombineExcluding(Transform root, Transform exclude) => Combine(root, float.MaxValue, root.name, exclude);

        // ---------------------------------------------------------------- vertex-colour merging
        // Toon materials that differ only by colour are merged into one material with the colour baked
        // into the mesh's vertex colours, so a whole house is 1-3 draw calls instead of ~20.
        static readonly Dictionary<string, Material> vcCache = new Dictionary<string, Material>();
        /// <summary>Detail texture layers (brick, slate, wood...) given to every merged material; null = untextured.</summary>
        public static Texture2DArray DetailArray;
        /// <summary>The normal maps of the same layers (ART005); null = flat.</summary>
        public static Texture2DArray DetailNormalArray;
        /// <summary>"Buildings", "Props" or "Roads": picks the rules for which surface each part gets.</summary>
        public static string Context = "Buildings";
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int UseVcId = Shader.PropertyToID("_UseVertexColor");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        public static Material VertexColorTwin(Material src, out Color tint, out bool srcUsesVc)
        {
            tint = Color.white; srcUsesVc = false;
            if (!src || !src.shader || src.shader.name != "ZS/Toon") return null;
            if (src.HasProperty(BaseMapId) && src.GetTexture(BaseMapId)) return null;
            tint = src.GetColor(BaseColorId);
            srcUsesVc = src.GetFloat(UseVcId) > 0.5f;
            bool outlinePass = src.GetShaderPassEnabled("SRPDefaultUnlit");
            string key = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "ToonVC_w{0:0.00}_s{1:0.00}_e{2:0.00}_r{3:0.00}_{4:0.0}_o{5}",
                src.GetFloat("_OutlineWidth"), src.GetFloat("_SpecStrength"), src.GetFloat("_Emission"),
                src.GetFloat("_RimStrength"), src.GetFloat("_RimPower"), outlinePass ? 1 : 0);
            if (!vcCache.TryGetValue(key, out var vc) || !vc)
            {
                vc = new Material(src) { name = key, enableInstancing = true };
                vc.SetColor(BaseColorId, Color.white);
                vc.SetFloat(UseVcId, 1f);
                vc.SetShaderPassEnabled("SRPDefaultUnlit", outlinePass);
                vcCache[key] = vc;
            }
            if (DetailArray && vc.GetTexture("_DetailArray") != DetailArray)
            {
                vc.SetTexture("_DetailArray", DetailArray);
                vc.SetFloat("_HasDetail", 1f);
            }
            if (DetailNormalArray && vc.GetTexture("_DetailNormalArray") != DetailNormalArray)
            {
                vc.SetTexture("_DetailNormalArray", DetailNormalArray);
                vc.SetFloat("_HasDetailNormal", 1f);
            }
            return vc;
        }

        /// <summary>
        /// Copy of the mesh with one submesh's vertices coloured by tint (linear, since the project is linear).
        /// Vertex alpha carries the detail-texture layer for the shader (1 = none).
        /// </summary>
        static Mesh Tinted(Mesh src, int sub, Color tint, bool multiplyExisting, float detailAlpha)
        {
            var m = Object.Instantiate(src);
            var existing = src.colors;
            var cols = new Color[m.vertexCount];
            for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            Color lin = tint.linear;
            foreach (var idx in m.GetIndices(sub))
            {
                var c = (multiplyExisting && existing.Length == cols.Length ? existing[idx] : Color.white) * lin;
                c.a = detailAlpha;
                cols[idx] = c;
            }
            m.colors = cols;
            return m;
        }

        static void Combine(Transform root, float cell, string name, Transform exclude = null)
        {
            var groups = new Dictionary<(int, int, Material, ShadowCastingMode), List<CombineInstance>>();
            var used = new List<MeshFilter>();
            var temp = new List<Mesh>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (exclude && mf.transform.IsChildOf(exclude)) continue;
                if (mf.transform.parent && mf.transform.parent.name == "_Combined") continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (!mr || !mf.sharedMesh || mr.sharedMaterial == null) continue;
                Vector3 p = mf.transform.position;
                int cx = cell >= float.MaxValue ? 0 : Mathf.FloorToInt(p.x / cell);
                int cz = cell >= float.MaxValue ? 0 : Mathf.FloorToInt(p.z / cell);
                var mats = mr.sharedMaterials;
                var matrix = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                {
                    var mat = mats[Mathf.Min(s, mats.Length - 1)];
                    if (!mat) continue;
                    var mesh = mf.sharedMesh;
                    int subIndex = s;
                    var vc = VertexColorTwin(mat, out var tint, out bool srcVc);
                    if (vc)
                    {
                        // which surface texture this part gets, from its own and its parent's name (e.g. "Seat|Couch")
                        string partName = mf.name + "|" + (mf.transform.parent ? mf.transform.parent.name : "");
                        float detail = DetailArray ? DetailRules.Alpha(DetailRules.Index(partName, tint, Context)) : 1f;
                        mesh = Tinted(mf.sharedMesh, s, tint, srcVc, detail);
                        temp.Add(mesh);
                        mat = vc;
                    }
                    var key = (cx, cz, mat, mr.shadowCastingMode);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = subIndex, transform = matrix });
                }
                used.Add(mf);
            }
            if (groups.Count == 0) return;

            var holder = new GameObject("_Combined");
            holder.transform.SetParent(root, false);
            int i = 0;
            foreach (var kv in groups)
            {
                var mesh = new Mesh { name = $"{name}_{kv.Key.Item3.name}_{i++}", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject(kv.Key.Item3.name);
                go.transform.SetParent(holder.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key.Item3;
                mr.shadowCastingMode = kv.Key.Item4;
            }
            foreach (var m in temp) Object.DestroyImmediate(m);

            foreach (var mf in used)
            {
                var go = mf.gameObject;
                Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(mf);
            }
            // drop now-empty leaf objects
            foreach (var t in root.GetComponentsInChildren<Transform>(true).Reverse())
            {
                if (t == root || t.childCount > 0) continue;
                if (t.GetComponents<Component>().Length == 1) Object.DestroyImmediate(t.gameObject);
            }
        }
    }
}
