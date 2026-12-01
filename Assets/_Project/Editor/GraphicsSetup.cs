using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ZS.EditorTools
{
    /// <summary>
    /// The graphics remaster's build steps (2026-11-30), called from PrototypeBuilder / ProjectSetup:
    ///  - <see cref="ApplyUrp"/>: URP asset and renderer settings for an RTX 2060 (art bible A5): shadows, SSAO, HDR
    ///    grading, the DBuffer decal feature (blood and bullet holes for the weapons and zombies streams) and the
    ///    height-fog full-screen pass.
    ///  - <see cref="SetupLighting"/>: the sun (with a drifting cloud cookie), three Poly Haven HDRI skies with their
    ///    exposure, ambient spherical harmonics, horizon colour and reflection cubemaps (<see cref="SkyRig"/>), fog.
    ///  - <see cref="CreatePostProcessing"/>: the global "Dead Valley look" volume (art bible A2, Morriston grade).
    /// </summary>
    public static class GraphicsSetup
    {
        public const string ArtDir = "Assets/_Project/Art/Remaster/graphics";
        public const string HeightFogMaterialPath = "Assets/Settings/DV_HeightFog.mat";
        const string SourceDir = "SourceAssets/Remaster/graphics";

        // ------------------------------------------------------------------ URP asset and renderer
        public static void ApplyUrp()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (!asset) continue;
                bool mobile = asset.name.Contains("Mobile");
                // main light: 4 cascades over 120 m (town); splits about 7, 20 and 50 m; last border 15 m
                asset.shadowDistance = mobile ? 60f : 120f;
                asset.shadowCascadeCount = mobile ? 2 : 4;
                if (!mobile) asset.cascade4Split = new Vector3(7f / 120f, 20f / 120f, 50f / 120f);
                asset.cascadeBorder = mobile ? 0.2f : 15f / 120f;
                asset.mainLightShadowmapResolution = mobile ? 2048 : 4096;
                asset.shadowDepthBias = 1f;
                asset.shadowNormalBias = 0.8f;
                asset.msaaSampleCount = 2;
                asset.supportsHDR = true;
                asset.colorGradingMode = ColorGradingMode.HighDynamicRange;
                asset.colorGradingLutSize = 32;
                var so = new SerializedObject(asset);
                void SetI(string p, int v) { var sp = so.FindProperty(p); if (sp != null) sp.intValue = v; else Debug.LogWarning("[Graphics] URP asset field not found: " + p); }
                void SetB(string p, bool v) { var sp = so.FindProperty(p); if (sp != null) sp.boolValue = v; else Debug.LogWarning("[Graphics] URP asset field not found: " + p); }
                SetI("m_SoftShadowQuality", 2);                      // Medium
                SetB("m_SoftShadowsSupported", true);
                SetB("m_ConservativeEnclosingSphere", true);
                // additional lights: a 4096 atlas, tiers 256 / 512 / 1024 (the flashlight takes the 1024 tile)
                SetB("m_AdditionalLightShadowsSupported", true);
                SetI("m_AdditionalLightsShadowmapResolution", mobile ? 1024 : 4096);
                SetI("m_AdditionalLightsShadowResolutionTierLow", 256);
                SetI("m_AdditionalLightsShadowResolutionTierMedium", 512);
                SetI("m_AdditionalLightsShadowResolutionTierHigh", 1024);
                SetB("m_SupportsLightCookies", true);
                SetI("m_AdditionalLightsCookieResolution", 2048);
                SetB("m_ReflectionProbeBlending", true);
                SetB("m_ReflectionProbeBoxProjection", true);
                // rework 2: dithered LOD cross-fade for the trees (no pop between levels)
                SetB("m_EnableLODCrossFade", true);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }

            // only the project's own renderers (FindAssets also returns URP's read-only default renderer in Packages)
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" }))
            {
                var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                if (!rd) continue;
                bool pc = !rd.name.Contains("Mobile");
                foreach (var f in rd.rendererFeatures)
                {
                    if (!f || !f.GetType().Name.Contains("AmbientOcclusion")) continue;
                    // SSAO (art bible A5): depth-normals source, interleaved gradient (no TAA), intensity 1.5 outdoors,
                    // radius 0.3 (darkens a kerb corner and under a parked car), falloff 60 m, medium samples and blur
                    f.SetActive(pc);
                    var so = new SerializedObject(f);
                    void Set(string prop, float v) { var p = so.FindProperty("m_Settings." + prop); if (p != null) { if (p.propertyType == SerializedPropertyType.Float) p.floatValue = v; else if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v > 0.5f; else p.intValue = (int)v; } else Debug.LogWarning("[Graphics] SSAO setting not found: " + prop); }
                    Set("Intensity", 1.5f);
                    Set("DirectLightingStrength", 0.25f);
                    Set("Radius", 0.3f);
                    Set("Falloff", 60f);
                    Set("Source", 1f);          // depth + normals
                    Set("AOMethod", 1f);        // interleaved gradient
                    Set("Samples", 1f);         // medium
                    Set("BlurQuality", 1f);     // medium
                    Set("Downsample", 0f);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(f);
                }
                if (pc)
                {
                    EnsureDecalFeature(rd);
                    EnsureHeightFogFeature(rd);
                }
                EditorUtility.SetDirty(rd);
            }
            AssetDatabase.SaveAssets();
        }

        static T AddFeature<T>(UniversalRendererData rd, string name) where T : ScriptableRendererFeature
        {
            var f = ScriptableObject.CreateInstance<T>();
            f.name = name;
            AssetDatabase.AddObjectToAsset(f, rd);
            rd.rendererFeatures.Add(f);
            var so = new SerializedObject(rd);
            var map = so.FindProperty("m_RendererFeatureMap");
            if (map != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out _, out long id))
            {
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            rd.SetDirty();
            Debug.Log($"[Graphics] renderer feature added to {rd.name}: {name}");
            return f;
        }

        /// <summary>URP decals, DBuffer with albedo + normal + MAOS (wet blood needs smoothness, holes need normals).</summary>
        static void EnsureDecalFeature(UniversalRendererData rd)
        {
            var f = rd.rendererFeatures.OfType<DecalRendererFeature>().FirstOrDefault() ?? AddFeature<DecalRendererFeature>(rd, "Decal");
            f.SetActive(true);
            var so = new SerializedObject(f);
            void SetI(string p, int v) { var sp = so.FindProperty(p); if (sp != null) sp.intValue = v; else Debug.LogWarning("[Graphics] decal setting not found: " + p); }
            SetI("m_Settings.technique", 1);                    // DBuffer
            SetI("m_Settings.dBufferSettings.surfaceData", 2);  // Albedo + Normal + MAOS
            var dist = so.FindProperty("m_Settings.maxDrawDistance"); if (dist != null) dist.floatValue = 60f;
            var layers = so.FindProperty("m_Settings.decalLayers"); if (layers != null) layers.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(f);
        }

        /// <summary>The valley mist: a full-screen pass before transparents (Shaders/HeightFog.shader).</summary>
        static void EnsureHeightFogFeature(UniversalRendererData rd)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(HeightFogMaterialPath);
            var sh = Shader.Find("Hidden/ZS/HeightFog");
            if (!sh) { Debug.LogError("[Graphics] Hidden/ZS/HeightFog shader missing or failed to compile: no height fog"); return; }
            if (!mat) { mat = new Material(sh) { name = "DV_HeightFog" }; AssetDatabase.CreateAsset(mat, HeightFogMaterialPath); }
            else if (mat.shader != sh) mat.shader = sh;
            var f = rd.rendererFeatures.OfType<FullScreenPassRendererFeature>().FirstOrDefault(x => x.name == "DV Height Fog")
                    ?? AddFeature<FullScreenPassRendererFeature>(rd, "DV Height Fog");
            f.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents;
            f.fetchColorBuffer = true;
            f.requirements = ScriptableRenderPassInput.Depth;
            f.passMaterial = mat;
            f.passIndex = 0;
            f.SetActive(true);
            EditorUtility.SetDirty(f);
        }

        // ------------------------------------------------------------------ sky, sun, fog
        // skyUp: how bright the panorama is shown (its exposure, as the remaster had it); targetUp: the ambient light it
        // gives. Rework 2 lowers the ambient for a readable key light but keeps the sky bright, so fog and skyline sit
        // darker than it.
        struct SkySpec { public string id, label; public float targetUp, skyUp; }

        // the light level each sky is exposed to: SampleSH(up) of a white floor under it (art bible: day key to
        // ambient about 2:1 against a ~1.6 sun; Morriston night ambient #1C2430)
        static readonly SkySpec[] Skies =
        {
            new SkySpec { id = "kloofendal_overcast_puresky", label = "day", targetUp = Look.AmbientDay, skyUp = Look.SkyDay },
            new SkySpec { id = "kloppenheim_01_puresky", label = "dusk", targetUp = Look.AmbientDusk, skyUp = Look.SkyDusk },
            new SkySpec { id = "kloppenheim_07_puresky", label = "night", targetUp = Look.AmbientNight, skyUp = Look.SkyNight },
        };

        public static void SetupLighting(string genDir)
        {
            // the sun: 6800 K, low (25-35 degrees) from the south-south-west by day (DayNightCycle moves it);
            // key to ambient about 2:1, shadow strength 0.6 (overcast), soft shadows, a drifting cloud cookie
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = DayNightCycle.Kelvin(6800f);
            sun.intensity = Look.SunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = Look.SunShadowDay;
            sunGo.transform.rotation = Quaternion.Euler(32f, 25f, 0f);
            var cookie = EnsureCloudCookie();
            if (cookie)
            {
                sun.cookie = cookie;
                var data = sun.GetUniversalAdditionalLightData();
                data.lightCookieSize = new Vector2(120f, 120f);
                data.lightCookieOffset = Vector2.zero;
            }
            RenderSettings.sun = sun;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color32(0x9A, 0xA3, 0xA8, 0xFF);
            RenderSettings.fogDensity = 1.73f / 320f;   // 95% at 320 m (DayNightCycle keeps it thick enough to hide the far plane)
            RenderSettings.fogStartDistance = 18f;      // kept for the linear fallback
            RenderSettings.fogEndDistance = 165f;

            var rigGo = new GameObject("SkyRig");
            var rig = rigGo.AddComponent<SkyRig>();
            var skyShader = Shader.Find("ZS/SkyBlend");
            bool ok = skyShader != null;
            for (int i = 0; i < Skies.Length && ok; i++)
            {
                var s = BuildSky(Skies[i], genDir);
                if (s == null) { ok = false; break; }
                if (i == 0) rig.day = s; else if (i == 1) rig.dusk = s; else rig.night = s;
            }
            if (ok)
            {
                var mat = new Material(skyShader) { name = "Sky" };
                mat.SetTexture("_SkyA", rig.day.panorama);
                mat.SetTexture("_SkyB", rig.dusk.panorama);
                mat.SetFloat("_ExposureA", rig.day.exposure);
                mat.SetFloat("_ExposureB", rig.dusk.exposure);
                mat.SetFloat("_Blend", 0f);
                // the horizon sinks fully into the fog colour (no line where fogged ground meets the sky)
                mat.SetFloat("_HorizonFog", 1f);
                mat.SetFloat("_HorizonFogHeight", 0.2f);
                AssetDatabase.CreateAsset(mat, genDir + "/Sky.mat");
                rig.skyMaterial = mat;
                RenderSettings.skybox = mat;
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.ambientProbe = rig.day.SH;
                if (rig.day.reflection)
                {
                    RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = rig.day.reflection;
                    RenderSettings.reflectionIntensity = Mathf.Clamp01(rig.day.exposure);
                }
            }
            else
            {
                Debug.LogError("[Graphics] HDRI skies or ZS/SkyBlend missing: falling back to a procedural sky");
                Object.DestroyImmediate(rigGo);
                var sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, genDir + "/Sky.mat");
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                rig = null;
            }
            if (rig)
            {
                rig.grimeMap = DetailTextures.EnsureGrimeMap();
                rig.heightFogBase = ValleyFloor();
                Shader.SetGlobalFloat("_DV_Wetness", rig.wetnessDay);
                Shader.SetGlobalFloat("_DV_Puddles", rig.puddles);
            }

            // rework 2: the look's fog, wetness and sky values on the rig (the same call a look refresh makes)
            ApplyLook();

            var ls = new LightingSettings { name = "PrototypeLighting", bakedGI = false, realtimeGI = false, autoGenerate = false };
            AssetDatabase.CreateAsset(ls, genDir + "/PrototypeLighting.lighting");
            Lightmapping.lightingSettings = ls;
        }

        /// <summary>The lowest ground of the active terrain (the valley floor the mist settles on), world metres.</summary>
        static float ValleyFloor()
        {
            var t = Terrain.activeTerrain;
            if (!t) return 0f;
            var size = t.terrainData.size;
            float min = float.MaxValue;
            for (int i = 0; i <= 32; i++)
                for (int j = 0; j <= 32; j++)
                {
                    var p = t.transform.position + new Vector3(size.x * i / 32f, 0f, size.z * j / 32f);
                    min = Mathf.Min(min, t.SampleHeight(p) + t.transform.position.y);
                }
            return min == float.MaxValue ? 0f : min;
        }

        /// <summary>Copies, imports and measures one HDRI: exposure, ambient SH, horizon colour, glow azimuth, cubemap.</summary>
        static SkyRig.Sky BuildSky(SkySpec spec, string genDir)
        {
            string src = Path.Combine(SourceDir, spec.id, spec.id + "_4k.hdr");
            string dir = ArtDir + "/Sky", dst = $"{dir}/{spec.id}.hdr";
            if (!File.Exists(src) && !File.Exists(dst)) { Debug.LogError("[Graphics] sky missing: " + src); return null; }
            PrototypeBuilder.EnsureFolder(dir);
            if (File.Exists(src) && (!File.Exists(dst) || new FileInfo(src).Length != new FileInfo(dst).Length))
            {
                File.Copy(src, dst, true);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            if (ti.textureShape != TextureImporterShape.Texture2D || ti.mipmapEnabled || ti.wrapModeV != TextureWrapMode.Clamp || ti.maxTextureSize != 4096)
            {
                ti.textureShape = TextureImporterShape.Texture2D;
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.mipmapEnabled = false;                  // mips make a seam where the panorama wraps
                ti.maxTextureSize = 4096;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.filterMode = FilterMode.Bilinear;
                ti.SaveAndReimport();
            }
            var pano = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);

            // read it back small: halve on the GPU (each step averages 2x2) down to 512 x 256, then box to 128 x 64
            const int W = 128, H = 64;
            var px = ReadSmall(pano, 512, 256);
            var small = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    Color c = Color.clear;
                    for (int dy = 0; dy < 4; dy++) for (int dx = 0; dx < 4; dx++) c += px[(y * 4 + dy) * 512 + x * 4 + dx];
                    small[y * W + x] = c / 16f;
                }

            var sky = new SkyRig.Sky { name = spec.label, panorama = pano };
            // dusk: find the glow (brightest column within 15 degrees of the horizon) so DayNightCycle can turn it to the sun
            if (spec.label == "dusk")
            {
                float best = -1f; int bx = 0;
                for (int x = 0; x < W; x++)
                {
                    float sum = 0f;
                    for (int y = H / 2; y < H / 2 + H / 12; y++) sum += Lum(small[y * W + x]);
                    if (sum > best) { best = sum; bx = x; }
                }
                sky.glowAzimuth = ((bx + 0.5f) / W - 0.5f) * 360f;
                // measured with the evening rotation (the glow in the west-north-west)
                sky.rotation = (SunYawEvening() + 180f) - sky.glowAzimuth;
            }

            // irradiance of the upper hemisphere on a horizontal floor (for the ground bounce) and the horizon colour
            double eUp = 0; Color horizon = Color.clear; int hn = 0;
            float dPhi = 2f * Mathf.PI / W, dTheta = Mathf.PI / H;
            for (int y = H / 2; y < H; y++)
            {
                float lat = ((y + 0.5f) / H - 0.5f) * Mathf.PI;
                float dw = dPhi * dTheta * Mathf.Cos(lat);
                for (int x = 0; x < W; x++)
                {
                    eUp += Lum(small[y * W + x]) * Mathf.Sin(lat) * dw;
                    if (lat < 8f * Mathf.Deg2Rad) { horizon += small[y * W + x]; hn++; }
                }
            }
            // the ground bounce: a 26% albedo ground lit by that sky (18% left ceilings and eaves black)
            float groundRad = (float)(eUp / Math.PI) * 0.26f;
            var groundCol = new Color(1f, 0.95f, 0.88f) * groundRad;
            horizon /= Mathf.Max(1, hn);

            var sh = new SphericalHarmonicsL2();
            for (int y = 0; y < H; y++)
            {
                float lat = ((y + 0.5f) / H - 0.5f) * Mathf.PI;
                float dw = dPhi * dTheta * Mathf.Cos(lat);
                for (int x = 0; x < W; x++)
                {
                    var d = SkyRig.LatLongDir((x + 0.5f) / W, (y + 0.5f) / H, sky.rotation);
                    var c = lat >= 0f ? small[y * W + x] : groundCol;
                    sh.AddDirectionalLight(d, c, dw / Mathf.PI);
                }
            }
            sh *= 1f / SkyRig.Calibration;
            var res = new Color[1];
            sh.Evaluate(new[] { Vector3.up }, res);
            float upNow = Mathf.Max(1e-5f, Lum(res[0]));
            sky.exposure = spec.skyUp / upNow;
            sky.ambientScale = spec.targetUp / spec.skyUp;
            sh *= sky.exposure * sky.ambientScale;
            sky.horizon = horizon * sky.exposure;
            sky.sh = new float[27];
            for (int c = 0; c < 3; c++) for (int k = 0; k < 9; k++) sky.sh[c * 9 + k] = sh[c, k];
            sky.reflection = BuildReflection(spec.id, px, 512, 256, sky.rotation, genDir);
            Debug.Log($"[Graphics] sky {spec.label} ({spec.id}): exposure {sky.exposure:0.000}, horizon {sky.horizon}, glow azimuth {sky.glowAzimuth:0}, rotation {sky.rotation:0}, SH calibration {SkyRig.Calibration:0.000}");
            return sky;
        }

        static float SunYawEvening() => 120f;   // DayNightCycle.SunYaw(1): the sun sets in the west-north-west

        static float Lum(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;

        static Color[] ReadSmall(Texture src, int w, int h)
        {
            RenderTexture prev = null;
            int cw = Mathf.Max(w, src.width / 2), ch = Mathf.Max(h, src.height / 2);
            var cur = RenderTexture.GetTemporary(cw, ch, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, cur);
            while (cw > w)
            {
                cw = Mathf.Max(w, cw / 2); ch = Mathf.Max(h, ch / 2);
                var next = RenderTexture.GetTemporary(cw, ch, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                Graphics.Blit(cur, next);
                RenderTexture.ReleaseTemporary(cur);
                cur = next;
            }
            prev = RenderTexture.active;
            RenderTexture.active = cur;
            var t = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(cur);
            var px = t.GetPixels();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>
        /// The sky as a pre-filtered (specular convolution) cubemap for reflections: the panorama written as EXR with
        /// its rotation baked in (and turned from ZS/SkyBlend's mapping to Unity's latitude-longitude one), imported as
        /// a cube. Raw radiance: DayNightCycle scales RenderSettings.reflectionIntensity by the sky's exposure.
        /// </summary>
        static Cubemap BuildReflection(string id, Color[] px, int w, int h, float rotation, string genDir)
        {
            string dir = genDir + "/Sky";
            PrototypeBuilder.EnsureFolder(dir);
            string path = $"{dir}/{id}_reflection.exr";
            var t = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
            int shift = Mathf.RoundToInt((0.25f - rotation / 360f) * w);
            var outPx = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sx = ((x + shift) % w + w) % w;
                    var c = px[y * w + sx];
                    c.a = 1f;
                    outPx[y * w + x] = c;
                }
            t.SetPixels(outPx);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat));
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.textureShape = TextureImporterShape.TextureCube;
            s.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            s.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            s.seamlessCubemap = true;
            s.mipmapEnabled = true;
            ti.SetTextureSettings(s);
            ti.maxTextureSize = 256;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        /// <summary>
        /// A 512 tiling cloud-shadow texture for the sun's cookie (art bible A5): bright gaps and darker cloud, about
        /// 4:1, drifting with the wind. Written only when its bytes change.
        /// </summary>
        static Texture2D EnsureCloudCookie()
        {
            string path = ArtDir + "/CloudCookie.png";
            const int n = 512;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float f = DetailTextures.TileableFbm(x / (float)n, y / (float)n, 3, 77);
                    float v = Mathf.Lerp(0.28f, 1f, Mathf.SmoothStep(0.38f, 0.62f, f));
                    byte b = (byte)Mathf.RoundToInt(v * 255f);
                    px[y * n + x] = new Color32(b, b, b, 255);
                }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            t.SetPixels32(px);
            t.Apply();
            var bytes = t.EncodeToPNG();
            Object.DestroyImmediate(t);
            PrototypeBuilder.EnsureFolder(ArtDir);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes))
            {
                File.WriteAllBytes(path, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti && (ti.sRGBTexture || ti.wrapMode != TextureWrapMode.Repeat))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ rework 2: the look (ART008)
        /// <summary>
        /// The one look, in numbers (research: the art-direction note's P0-3; art bible A1-A5). The remaster's frames
        /// measured 0% of pixels below 0.10 luma and saturation 0.04 by day: one grey band. The reference's rule is a
        /// readable key light (key to fill at least 3:1 when the sun is out), deep darks, a few bright islands and fog
        /// a little darker than the sky so roofs and trees stand out against it.
        /// Round 1 (after1) overshot: 46% of the street below 0.10, saturation 0.35, nights at mean 0.01; round 2 eases
        /// the fill, the contrast and the cool shadow tint.
        /// </summary>
        public static class Look
        {
            public const float SunIntensity = 2.5f;          // was 1.6: the key light
            public const float SunShadowDay = 0.82f;         // was 0.6 (shadows 40% sun-lit read as no shadow at all); 0.88 crushed shade
            public const float AmbientDay = 0.36f, AmbientDusk = 0.16f, AmbientNight = 0.022f;   // SH up (was 0.42/0.2/0.025)
            public const float SkyDay = 0.62f, SkyDusk = 0.22f, SkyNight = 0.025f;                 // the sky brighter than before: round 2 still had 0% of pixels above 0.85
            public static readonly Color FogDay = new Color32(0x7C, 0x86, 0x88, 0xFF);   // was #9AA3A8: ~15% darker than the sky's horizon
            public static readonly Color FogNight = new Color32(0x26, 0x2D, 0x36, 0xFF); // was #2E3640: still lighter than the night ambient
            public const float Fog95Day = 300f, Fog95Night = 130f;
            public const float WetDay = 0.5f, WetNight = 0.6f, Puddles = 0.35f;         // a washed-down set: sky highlights on the road, readable darks
            public const float HorizonFog = 0.75f;           // the sky keeps some value above the fogged skyline
            public const float NightExposure = 0.1f;         // was +0.3 EV: the milky night
            public const float PostExposure = 0.05f;         // was +0.15 (the key is brighter now)
        }

        /// <summary>Rescales one sky's exposure, ambient SH and horizon colour so its ambient (SH up) is target.</summary>
        static void ExposeSky(SkyRig.Sky s, float target, float skyUp)
        {
            if (s == null || s.sh == null || s.sh.Length < 27) return;
            var res = new Color[1];
            s.SH.Evaluate(new[] { Vector3.up }, res);
            float up = Lum(res[0]);
            if (up < 1e-6f) return;
            float a = Mathf.Max(1e-4f, s.ambientScale);
            float upPano = up / a;                       // the exposed panorama's own light
            float e = skyUp / upPano;                    // exposure change that shows the sky at skyUp
            float a2 = target / skyUp;
            float k = e * a2 / a;
            for (int i = 0; i < s.sh.Length; i++) s.sh[i] *= k;
            s.exposure *= e;
            s.horizon *= e;
            s.ambientScale = a2;
        }

        /// <summary>Puts the look on the scene's own sun, sky rig, sky material, clock and grade (build and refresh).</summary>
        public static void ApplyLook()
        {
            var sun = RenderSettings.sun;
            if (!sun) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun)
            {
                sun.intensity = Look.SunIntensity;
                sun.shadowStrength = Look.SunShadowDay;
                EditorUtility.SetDirty(sun);
            }
            else Debug.LogError("[Graphics] no sun in the scene: the look is not applied");
            var rig = Object.FindFirstObjectByType<SkyRig>();
            if (rig)
            {
                ExposeSky(rig.day, Look.AmbientDay, Look.SkyDay);
                ExposeSky(rig.dusk, Look.AmbientDusk, Look.SkyDusk);
                ExposeSky(rig.night, Look.AmbientNight, Look.SkyNight);
                rig.fogDay = Look.FogDay;
                rig.fogNight = Look.FogNight;
                rig.fogDistance95Day = Look.Fog95Day;
                rig.fogDistance95Night = Look.Fog95Night;
                rig.wetnessDay = Look.WetDay;
                rig.wetnessNight = Look.WetNight;
                rig.puddles = Look.Puddles;
                if (rig.skyMaterial)
                {
                    rig.skyMaterial.SetFloat("_HorizonFog", Look.HorizonFog);
                    rig.skyMaterial.SetFloat("_ExposureA", rig.day.exposure);
                    EditorUtility.SetDirty(rig.skyMaterial);
                }
                if (rig.day.reflection) RenderSettings.reflectionIntensity = Mathf.Clamp01(rig.day.exposure);
                RenderSettings.ambientProbe = rig.day.SH;
                EditorUtility.SetDirty(rig);
            }
            RenderSettings.fogColor = Look.FogDay;
            foreach (var dn in Object.FindObjectsByType<DayNightCycle>(FindObjectsSortMode.None))
            {
                dn.nightExposure = Look.NightExposure;
                EditorUtility.SetDirty(dn);
            }
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (v.isGlobal && v.name == "PostProcessing" && v.sharedProfile) ConfigureProfile(v.sharedProfile);
            Debug.Log($"[Graphics] look applied: sun {Look.SunIntensity} shadow {Look.SunShadowDay}, ambient {Look.AmbientDay}/{Look.AmbientDusk}/{Look.AmbientNight}, fog #{ColorUtility.ToHtmlStringRGB(Look.FogDay)}");
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (p.TryGet(out T c)) return c;
            c = p.Add<T>(true);
            if (AssetDatabase.Contains(p)) AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }

        /// <summary>
        /// The global "Dead Valley look" (art bible A2; rework 2 value targets): Neutral tonemapping, more contrast than
        /// the remaster, a saturation threshold softened so weak colours keep about 75% (blood, signs and paint stay
        /// strong), blacks that stay black without crushing the shade, a slightly warm daylight, grain and a
        /// top-weighted vignette. Round 2: contrast 24 -> 16, saturation +6 -> 0, lift -0.03 -> -0.005, the cool shadow
        /// tint halved (round 1 measured saturation 0.35, mostly blue in the darks).
        /// </summary>
        public static void ConfigureProfile(VolumeProfile profile)
        {
            var tm = Get<Tonemapping>(profile); tm.active = true; tm.mode.Override(TonemappingMode.Neutral);
            var ca = Get<ColorAdjustments>(profile); ca.active = true;
            ca.postExposure.Override(Look.PostExposure);
            ca.contrast.Override(16f);
            ca.saturation.Override(0f);
            ca.colorFilter.Override(Color.white);
            var wb = Get<WhiteBalance>(profile); wb.active = true; wb.temperature.Override(2f); wb.tint.Override(0f);
            var split = Get<SplitToning>(profile); split.active = true;
            split.shadows.Override(new Color32(0x4A, 0x58, 0x5E, 0xFF));
            split.highlights.Override(new Color32(0xCF, 0xC0, 0xA0, 0xFF));
            split.balance.Override(0f);
            var smh = Get<ShadowsMidtonesHighlights>(profile); smh.active = true;
            smh.shadows.Override(new Vector4(0.98f, 1.0f, 1.015f, -0.02f));   // a touch cool and deep, not blue
            smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
            smh.highlights.Override(new Vector4(1.02f, 1.0f, 0.97f, 0.02f));
            smh.shadowsStart.Override(0f); smh.shadowsEnd.Override(0.3f);
            smh.highlightsStart.Override(0.55f); smh.highlightsEnd.Override(1f);
            var curves = Get<ColorCurves>(profile); curves.active = true;
            curves.satVsSat.Override(new TextureCurve(new[]
            {
                new Keyframe(0f, 0.37f), new Keyframe(0.2f, 0.39f), new Keyframe(0.4f, 0.46f),
                new Keyframe(0.55f, 0.52f), new Keyframe(0.75f, 0.56f), new Keyframe(1f, 0.58f)
            }, 0.5f, false, new Vector2(0f, 1f)));
            curves.lumVsSat.Override(new TextureCurve(new[]
            {
                new Keyframe(0f, 0.36f), new Keyframe(0.12f, 0.44f), new Keyframe(0.3f, 0.5f), new Keyframe(1f, 0.5f)
            }, 0.5f, false, new Vector2(0f, 1f)));
            curves.hueVsSat.Override(new TextureCurve(new[]
            {
                new Keyframe(0f, 0.56f), new Keyframe(0.03f, 0.5f), new Keyframe(0.97f, 0.5f)
            }, 0.5f, true, new Vector2(0f, 1f)));
            var lgg = Get<LiftGammaGain>(profile); lgg.active = true;
            lgg.lift.Override(new Vector4(1f, 1f, 1.005f, -0.005f));  // blacks under cars and in doorways; -0.03 crushed the night to 0
            lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0f));
            lgg.gain.Override(new Vector4(1f, 1f, 1f, 0.04f));        // round 3: lets sky breaks and wet speculars reach the top
            var bloom = Get<Bloom>(profile); bloom.active = true;
            bloom.threshold.Override(1.0f); bloom.intensity.Override(0.2f); bloom.scatter.Override(0.65f); bloom.maxIterations.Override(5);
            var grain = Get<FilmGrain>(profile); grain.active = true;
            grain.type.Override(FilmGrainLookup.Thin2); grain.intensity.Override(0.22f); grain.response.Override(0.9f);
            var vig = Get<Vignette>(profile); vig.active = true;
            vig.color.Override(Color.black); vig.center.Override(new Vector2(0.5f, 0.42f));
            vig.intensity.Override(0.24f); vig.smoothness.Override(0.45f); vig.rounded.Override(false);
            var chroma = Get<ChromaticAberration>(profile); chroma.active = true; chroma.intensity.Override(0f);
            EditorUtility.SetDirty(profile);
        }

        // ------------------------------------------------------------------ the global look volume
        public static void CreatePostProcessing(string genDir)
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, genDir + "/PostFX.asset");
            // art bible A2 (global base layer) with the rework-2 value targets (ConfigureProfile); sections add local volumes
            ConfigureProfile(profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("PostProcessing");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 0f;
            vol.sharedProfile = profile;
        }
    }
}
