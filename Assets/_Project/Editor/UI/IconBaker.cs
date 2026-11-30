using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ZS.EditorTools
{
    /// <summary>
    /// Rework 2 (UI005/UI006): renders every item's own 3D model to a transparent icon, and bakes the UI's vector
    /// glyphs to PNGs. Must run with graphics (never -nographics: that once gave every icon 0xCD bytes).
    ///   -batchmode -executeMethod ZS.EditorTools.IconBaker.Batch
    /// Item icons (research S5: photograph each item's own model): an orthographic camera in an empty scene, a key light from the top
    /// left, a cool fill and a rim from behind; guns side-on with the muzzle to the right into a 2:1 picture, melee laid
    /// flat along its length and turned about it until its broad face shows (the old bake showed the machete edge-on
    /// as a hairline), everything else three-quarter from 20 degrees above. Rendered at twice the size and filtered
    /// down, framed on the drawn pixels in a second pass, 15% less saturated to sit with the muted world, with a dark
    /// 2 px outline. Silhouettes (flat ink with a 1 px dark edge) for the HUD's quick slots and toasts come from the same
    /// alpha. Output: Art/Rework2/ui/Resources/ItemIcons/&lt;id&gt;.png and &lt;id&gt;_sil.png; glyphs in .../Glyphs/.
    /// Contact sheets for review go to Logs/.
    /// </summary>
    public static class IconBaker
    {
        public const string Root = "Assets/_Project/Art/Rework2/ui";
        public const string IconDir = Root + "/Resources/ItemIcons";
        public const string GlyphDir = Root + "/Resources/Glyphs";
        const int Cell = 256;   // final pixels per icon cell; weapons are 2 cells wide

        public static void Batch()
        {
            try
            {
                BakeGlyphs();
                BakeItems();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Zombie Survival/UI/Bake Glyphs And Item Icons (Rework 2)", priority = 70)]
        static void Menu() { BakeGlyphs(); BakeItems(); }

        static void Ensure(string path)
        {
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) Ensure(parent);
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ glyphs
        public static void BakeGlyphs()
        {
            Ensure(GlyphDir);
            var sheet = new List<(string, Color32[], int, int)>();
            foreach (var id in Glyphs.Ids)
            {
                var px = Glyphs.PaintPixels(id, Glyphs.BakeSize);
                string path = $"{GlyphDir}/{id}.png";
                WritePng(path, px, Glyphs.BakeSize, Glyphs.BakeSize);
                sheet.Add((id, px, Glyphs.BakeSize, Glyphs.BakeSize));
            }
            AssetDatabase.Refresh();
            foreach (var id in Glyphs.Ids) Import($"{GlyphDir}/{id}.png");
            WriteSheet("Logs/rw2_glyph_sheet.png", sheet, 8, new Color32(14, 16, 18, 255), true);
            Debug.Log($"[IconBaker] {Glyphs.Ids.Length} glyphs baked");
        }

        // ------------------------------------------------------------------ items
        public static void BakeItems()
        {
            Ensure(IconDir);
            var defs = new List<ItemDefinition>();
            foreach (var guid in AssetDatabase.FindAssets("t:ItemDefinition"))
            {
                var d = AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (d && !string.IsNullOrEmpty(d.id) && !defs.Exists(x => x.id == d.id)) defs.Add(d);
            }
            defs.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            if (defs.Count == 0) throw new Exception("no item definitions found");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ShaderUtil.allowAsyncCompilation = false;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.34f, 0.34f, 0.37f);
            RenderSettings.skybox = null;
            DynamicGI.UpdateEnvironment();
            Light MakeLight(string name, Vector3 travel, float intensity, Color c)
            {
                var go = new GameObject(name);
                var l = go.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = intensity;
                l.color = c;
                l.shadows = LightShadows.None;
                go.transform.rotation = Quaternion.LookRotation(travel.normalized);
                return l;
            }
            // the camera looks along +z: key from the top left and in front, fill from the right, rim from behind
            MakeLight("Key", new Vector3(0.55f, -0.65f, 0.55f), 1.7f, new Color(1f, 0.96f, 0.9f));
            MakeLight("Fill", new Vector3(-0.8f, -0.15f, 0.55f), 0.45f, new Color(0.82f, 0.88f, 1f));
            MakeLight("Rim", new Vector3(-0.25f, -0.45f, -0.85f), 1.1f, new Color(1f, 1f, 1f));

            var camGo = new GameObject("IconCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 50f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = false;

            var sheet = new List<(string, Color32[], int, int)>();
            var report = new System.Text.StringBuilder();
            int made = 0;
            try
            {
                foreach (var def in defs)
                {
                    if (def.id == "fists") { made++; continue; }   // bare hands have no model; the UI draws the hand glyph
                    var inst = Instantiate(def);
                    if (!inst) { Debug.LogError("[IconBaker] no model for " + def.id); continue; }
                    bool wide = def is WeaponDefinition;
                    Pose(inst, def, cam);
                    int fw = wide ? Cell * 2 : Cell, fh = Cell;
                    var px = RenderFramed(cam, inst, fw, fh);
                    Object.DestroyImmediate(inst);
                    if (px == null) { Debug.LogError("[IconBaker] nothing drawn for " + def.id); continue; }
                    Grade(px);
                    var outlined = Outline(px, fw, fh, 2, new Color32(14, 16, 18, 180));
                    WritePng($"{IconDir}/{def.id}.png", outlined, fw, fh);
                    var sil = Silhouette(px, fw, fh);
                    WritePng($"{IconDir}/{def.id}_sil.png", sil, fw, fh);
                    sheet.Add((def.id, outlined, fw, fh));
                    report.AppendLine($"{def.id}\t{fw}x{fh}\tcoverage {Coverage(px):0.00}");
                    made++;
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
            AssetDatabase.Refresh();
            foreach (var def in defs)
            {
                Import($"{IconDir}/{def.id}.png");
                Import($"{IconDir}/{def.id}_sil.png");
            }
            WriteSheet("Logs/rw2_item_icon_sheet.png", sheet, 6, new Color32(24, 26, 29, 255), false);
            File.WriteAllText("Logs/rw2_item_icons.txt", report.ToString());
            Debug.Log($"[IconBaker] {made} of {defs.Count} item icons rendered");
            if (made < defs.Count) Debug.LogError($"[IconBaker] {defs.Count - made} item icons missing");
        }

        /// <summary>
        /// The model to photograph. Weapons use their first-person prefab with the arms hidden: its gun carries the
        /// real textures, while several ground models use a white vertex-colour material (the old bake drew a white
        /// pistol). Everything else uses its ground model, or the procedural one.
        /// </summary>
        static GameObject Instantiate(ItemDefinition def)
        {
            GameObject go = null;
            if (def is WeaponDefinition w && w.viewModelPrefab)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(w.viewModelPrefab);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                int kept = 0;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (IsArm(r)) Object.DestroyImmediate(r.gameObject.GetComponent<Renderer>());
                    else if (r.enabled && r.gameObject.activeInHierarchy) kept++;
                }
                if (kept == 0) { Object.DestroyImmediate(go); go = null; }
            }
            if (!go && def.modelPrefab) go = (GameObject)PrefabUtility.InstantiatePrefab(def.modelPrefab);
            if (!go) go = ItemModelFactory.Build(def, new ItemStack(def));
            if (!go) return null;
            // icons show the item, never its colliders, lights or particles
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var p in go.GetComponentsInChildren<ParticleSystem>(true)) p.gameObject.SetActive(false);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                if (r is LineRenderer || r is TrailRenderer) r.enabled = false;
            }
            go.transform.position = Vector3.zero;
            return go;
        }

        /// <summary>An arm or hand mesh of a first-person rig: named so, or skinned to arm and hand bones (read from the
        /// vertex weights: an SMR's bone list can be the whole skeleton).</summary>
        static bool IsArm(Renderer r)
        {
            string n = r.gameObject.name.ToLowerInvariant();
            if (n == "arms" || n.Contains("glove") || n.Contains("sleeve") || n.StartsWith("arm_") || n.Contains("hand")) return true;
            if (!(r is SkinnedMeshRenderer smr) || !smr.sharedMesh) return false;
            var bones = smr.bones;
            var used = new HashSet<int>();
            foreach (var bw in smr.sharedMesh.boneWeights)
            {
                if (bw.weight0 > 0.2f) used.Add(bw.boneIndex0);
                if (bw.weight1 > 0.2f) used.Add(bw.boneIndex1);
            }
            int arm = 0, other = 0;
            foreach (int i in used)
            {
                if (i < 0 || i >= bones.Length || !bones[i]) continue;
                string b = bones[i].name;
                if (b.StartsWith("Bone_L") || b.StartsWith("Bone_R") || b.StartsWith("BoneTwist") || b.StartsWith("Arm_") || b.Contains("Forearm") || b.Contains("Hand")) arm++;
                else other++;
            }
            return arm > other;
        }

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = new Bounds(go.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in rs)
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>Turns the model so its picture reads: see the class summary for the rules per kind.</summary>
        static void Pose(GameObject go, ItemDefinition def, Camera cam)
        {
            cam.transform.rotation = Quaternion.identity;   // looking along +z
            if (def is WeaponDefinition w && !w.IsMelee)
            {
                go.transform.rotation = Quaternion.identity;
                var muzzle = FindChild(go.transform, "Muzzle");
                if (!muzzle)
                {
                    // ground models point down +z: a quarter turn puts the muzzle to the right, seen from its side
                    go.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    return;
                }
                // a first-person rig: the gun points along the rig's forward, sights up; muzzle to the right
                var bc = RendererBounds(go).center;
                Vector3 f = go.transform.forward;
                if (Vector3.Dot(muzzle.position - bc, f) < 0f) f = -f;
                Vector3 u = Vector3.ProjectOnPlane(go.transform.up, f).normalized;
                var aligned = Quaternion.LookRotation(Vector3.right, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(f, u));
                // the rig holds the gun a little turned towards the eye: the true side view is the yaw that shows the
                // most of it (small angles only, so the muzzle stays on the right)
                float best = -1f; var pick = aligned;
                go.transform.rotation = aligned;
                float fixedSize = RendererBounds(go).extents.magnitude * 1.2f;
                for (int k = -6; k <= 6; k++)
                {
                    var q = Quaternion.AngleAxis(k * 5f, Vector3.up) * aligned;
                    go.transform.rotation = q;
                    float area = Area(cam, go, fixedSize);
                    if (area > best + 0.001f) { best = area; pick = q; }
                }
                go.transform.rotation = pick;
                return;
            }
            if (def is WeaponDefinition)
            {
                // melee: the long axis along screen x (head to the right when the rig marks it), then the roll about
                // it that shows the most of the weapon
                go.transform.rotation = Quaternion.identity;
                var b = RendererBounds(go);
                Vector3 s = b.size;
                Quaternion toX = s.y >= s.x && s.y >= s.z ? Quaternion.Euler(0f, 0f, -90f) : s.z >= s.x ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                var head = FindChild(go.transform, "HeadMount");
                var grip = FindChild(go.transform, "GripMount");
                if (head && grip && (head.position - grip.position).sqrMagnitude > 1e-4f)
                {
                    Vector3 f = (head.position - grip.position).normalized;
                    Vector3 u = Vector3.ProjectOnPlane(Vector3.up, f);
                    if (u.sqrMagnitude < 1e-4f) u = Vector3.ProjectOnPlane(Vector3.forward, f);
                    toX = Quaternion.LookRotation(Vector3.right, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(f, u.normalized));
                }
                float bestArea = -1f; Quaternion best = toX;
                go.transform.rotation = toX;
                float fixedSize = RendererBounds(go).extents.magnitude * 1.2f;
                for (int k = 0; k < 12; k++)
                {
                    var q = Quaternion.AngleAxis(k * 15f, Vector3.right) * toX;
                    go.transform.rotation = q;
                    float area = Area(cam, go, fixedSize);
                    if (area > bestArea + 0.002f) { bestArea = area; best = q; }
                }
                // a slight rise to the right reads as a weapon at rest, not a ruler
                go.transform.rotation = Quaternion.AngleAxis(8f, Vector3.forward) * best;
                return;
            }
            // everything else: three-quarter view from 20 degrees above
            go.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
            cam.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
        }

        /// <summary>Drawn area at a fixed frame size (comparable between poses; the bounds box changes as it turns).</summary>
        static float Area(Camera cam, GameObject go, float size)
        {
            var b = RendererBounds(go);
            cam.transform.position = b.center - cam.transform.forward * (size + 2f);
            cam.orthographicSize = size * 0.5f;
            return Coverage(Capture(cam, 128, 64));
        }

        static Transform FindChild(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindChild(c, name); if (f) return f; }
            return null;
        }

        /// <summary>Renders with a loose framing, finds the drawn pixels, renders again framed on them (6% margin).</summary>
        static Color32[] RenderFramed(Camera cam, GameObject go, int w, int h)
        {
            var loose = RenderRaw(cam, go, w, h, 1.3f);
            if (!AlphaBox(loose, w, h, out var box)) return null;
            // the box in view units: re-aim and resize the camera on it
            float size0 = cam.orthographicSize, aspect = (float)w / h;
            Vector3 c0 = cam.transform.position;
            float viewW = size0 * 2f * aspect, viewH = size0 * 2f;
            float cx = (box.center.x / w - 0.5f) * viewW, cy = (box.center.y / h - 0.5f) * viewH;
            float needW = box.width / w * viewW, needH = box.height / h * viewH;
            float margin = 1.12f;
            float size = Mathf.Max(needH * 0.5f, needW * 0.5f / aspect) * margin;
            cam.transform.position = c0 + cam.transform.right * cx + cam.transform.up * cy;
            cam.orthographicSize = size;
            var px = Capture(cam, w * 2, h * 2);
            return Downsample(px, w * 2, h * 2);
        }

        /// <summary>A quick render framed on the renderer bounds (fit = slack factor).</summary>
        static Color32[] RenderRaw(Camera cam, GameObject go, int w, int h, float fit)
        {
            var b = RendererBounds(go);
            float r = b.extents.magnitude;
            cam.transform.position = b.center - cam.transform.forward * (r + 2f);
            float aspect = (float)w / h;
            cam.orthographicSize = Mathf.Max(r, r / aspect) * fit;
            return Capture(cam, w, h);
        }

        static Color32[] Capture(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.aspect = (float)w / h;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            return px;
        }

        static Color32[] Downsample(Color32[] src, int w, int h)
        {
            int ow = w / 2, oh = h / 2;
            var o = new Color32[ow * oh];
            for (int y = 0; y < oh; y++)
                for (int x = 0; x < ow; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        var c = src[(y * 2 + k / 2) * w + x * 2 + k % 2];
                        float ca = c.a / 255f;
                        r += c.r * ca; g += c.g * ca; b += c.b * ca; a += ca;
                    }
                    // average colour weighted by coverage, so the clear background does not darken the edges
                    o[y * ow + x] = a > 0.0001f ? new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)(a / 4f * 255f)) : new Color32(0, 0, 0, 0);
                }
            return o;
        }

        static bool AlphaBox(Color32[] px, int w, int h, out Rect box)
        {
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[y * w + x].a > 8) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            box = x1 < 0 ? default : new Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            return x1 >= 0;
        }

        public static float Coverage(Color32[] px)
        {
            double s = 0;
            foreach (var c in px) s += c.a;
            return (float)(s / (255.0 * Mathf.Max(1, px.Length)));
        }

        /// <summary>15% less saturation, so the renders sit with the muted world.</summary>
        static void Grade(Color32[] px)
        {
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float l = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                px[i] = new Color32((byte)Mathf.Lerp(c.r, l, 0.15f), (byte)Mathf.Lerp(c.g, l, 0.15f), (byte)Mathf.Lerp(c.b, l, 0.15f), c.a);
            }
        }

        static float[] Dilate(Color32[] px, int w, int h, int radius)
        {
            var o = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float m = 0f;
                    for (int dy = -radius; dy <= radius; dy++)
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            if (dx * dx + dy * dy > radius * radius + 1) continue;
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            m = Mathf.Max(m, px[yy * w + xx].a / 255f);
                        }
                    o[y * w + x] = m;
                }
            return o;
        }

        /// <summary>The icon over a dark rim made by dilating its alpha.</summary>
        static Color32[] Outline(Color32[] px, int w, int h, int radius, Color32 edge)
        {
            var d = Dilate(px, w, h, radius);
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                float fa = px[i].a / 255f, ea = d[i] * edge.a / 255f;
                float a = fa + ea * (1f - fa);
                if (a <= 0.0001f) { o[i] = new Color32(0, 0, 0, 0); continue; }
                float r = (px[i].r * fa + edge.r * ea * (1f - fa)) / a;
                float g = (px[i].g * fa + edge.g * ea * (1f - fa)) / a;
                float b = (px[i].b * fa + edge.b * ea * (1f - fa)) / a;
                o[i] = new Color32((byte)r, (byte)g, (byte)b, (byte)(a * 255f));
            }
            return o;
        }

        /// <summary>Flat white from the alpha with a 1 px dark edge (tinted ink in the HUD).</summary>
        static Color32[] Silhouette(Color32[] px, int w, int h)
        {
            var white = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++) white[i] = new Color32(255, 255, 255, (byte)Mathf.Min(255, px[i].a * 1.3f));
            return Outline(white, w, h, 1, new Color32(14, 16, 18, 150));
        }

        static void WritePng(string path, Color32[] px, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            // only when the bytes change (an import racing a rewrite stopped map builds before)
            if (File.Exists(path) && Same(File.ReadAllBytes(path), bytes)) return;
            File.WriteAllBytes(path, bytes);
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static void Import(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) return;
            bool dirty = false;
            void Set<T>(T now, T want, Action<T> apply) { if (!EqualityComparer<T>.Default.Equals(now, want)) { apply(want); dirty = true; } }
            Set(ti.textureType, TextureImporterType.Default, v => ti.textureType = v);
            Set(ti.alphaIsTransparency, true, v => ti.alphaIsTransparency = v);
            Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v);
            Set(ti.wrapMode, TextureWrapMode.Clamp, v => ti.wrapMode = v);
            Set(ti.filterMode, FilterMode.Trilinear, v => ti.filterMode = v);
            Set(ti.textureCompression, TextureImporterCompression.Uncompressed, v => ti.textureCompression = v);
            Set(ti.npotScale, TextureImporterNPOTScale.None, v => ti.npotScale = v);
            if (dirty) ti.SaveAndReimport();
        }

        /// <summary>A contact sheet of the results on a dark ground, for review (Logs/ is not committed).</summary>
        static void WriteSheet(string path, List<(string id, Color32[] px, int w, int h)> items, int cols, Color32 bg, bool ink)
        {
            if (items.Count == 0) return;
            int cw = 0, ch = 0;
            foreach (var it in items) { cw = Mathf.Max(cw, it.w); ch = Mathf.Max(ch, it.h); }
            int pad = 12, rows = Mathf.CeilToInt(items.Count / (float)cols);
            int W = cols * (cw + pad) + pad, H = rows * (ch + pad) + pad;
            var o = new Color32[W * H];
            for (int i = 0; i < o.Length; i++) o[i] = new Color32(40, 42, 46, 255);
            for (int k = 0; k < items.Count; k++)
            {
                int ox = pad + (k % cols) * (cw + pad), oy = H - pad - ch - (k / cols) * (ch + pad);
                var it = items[k];
                for (int y = 0; y < ch; y++)
                    for (int x = 0; x < cw; x++)
                    {
                        Color32 c = bg;
                        if (x < it.w && y < it.h)
                        {
                            var s = it.px[y * it.w + x];
                            float a = s.a / 255f;
                            Color32 src = ink ? new Color32(242, 238, 230, 255) : s;
                            c = new Color32((byte)(bg.r + (src.r - bg.r) * a), (byte)(bg.g + (src.g - bg.g) * a), (byte)(bg.b + (src.b - bg.b) * a), 255);
                        }
                        o[(oy + y) * W + ox + x] = c;
                    }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.SetPixels32(o);
            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
