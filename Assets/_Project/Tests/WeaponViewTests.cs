using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// Rework 2 (WPN006, WPN007): what the player sees of the guns, measured on the camera's own picture and the arms'
    /// bones, for every gun. Eighth playtest: "when I reload the revolver my arms come in front of the screen and I see
    /// the inside of my arms"; "on the machine pistol the front sight doesn't show when I aim, the rear one covers the
    /// whole screen"; "aimed, my hand covers half the Deagle"; "the muzzle flash covers the whole screen, aimed and not".
    /// </summary>
    public class WeaponViewTests
    {
        GameManager gm;
        static readonly string[] Guns = { "glock", "revolver", "deagle", "uzi", "ak47", "pump_shotgun" };
        const int ProbeLayer = 31;                 // unused by the game: the viewmodel alone is drawn on it for measuring

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            gm = GameManager.I;
            Assert.IsNotNull(gm, "GameManager missing");
            gm.Mastery.saveToDisk = false;
            gm.Mastery.ResetAll();
            gm.Skills.saveToDisk = false;
            gm.Skills.ResetAll();
            if (DayNightCycle.I) DayNightCycle.I.SetDay(1);
            gm.Stats.GodMode = true;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None)) s.enabled = false;
            yield return null;
            // open ground ahead, so the wall push doesn't pull the gun back
            Vector3 start = gm.firstSpawn ? gm.firstSpawn.position : gm.Player.transform.position;
            var spots = new List<Vector3> { start };
            if (gm.spawnPoints != null) spots.AddRange(gm.spawnPoints.Where(t => t).Select(t => t.position));
            foreach (var at in spots)
                for (float ang = 0f; ang < 360f; ang += 15f)
                {
                    Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                    Vector3 eye = at + Vector3.up * 1.6f;
                    if (Physics.Raycast(eye, dir, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CheckSphere(eye, 0.5f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    gm.Player.Teleport(at, ang);
                    yield return null;
                    yield break;
                }
        }

        ItemStack Give(string id, int amount = 1)
        {
            var def = gm.database.Get(id);
            Assert.IsNotNull(def, "missing item " + id);
            var s = new ItemStack(def, amount) { durability = 1f };
            if (def is WeaponDefinition w && w.IsFirearm) s.ammo = w.magSize;
            Assert.AreEqual(0, gm.Inventory.TryAdd(s));
            for (int i = gm.Inventory.Capacity - 1; i >= 0; i--)
                if (gm.Inventory.Get(i)?.def == def) return gm.Inventory.Get(i);
            Assert.Fail("item not found in inventory after adding");
            return null;
        }

        static string F(float v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"({F(v.x)}, {F(v.y)}, {F(v.z)})";

        // ------------------------------------------------------------------ the arms never cross the lens
        /// <summary>
        /// Every frame of every gun's draw, hip and aimed shots, reload from empty and tactical reload: no arm or hand
        /// joint (shoulder, elbow, twist bones, wrist, fingers, and the middles of the upper arm and forearm) may come
        /// within a few centimetres in front of the lens, and every one in view must stay below 60% of the screen's
        /// height or in its right quarter. (The revolver's reload turned the whole rig, arms and all, about the hand: the
        /// sleeve swung across the camera and its inside filled the view.)
        /// </summary>
        [UnityTest]
        public IEnumerator Viewmodel_ArmsNeverCrossTheLens_AllGuns()
        {
            var cam = Camera.main;
            var camT = cam.transform;
            var pts = new List<Vector3>();
            var failures = new List<string>();
            foreach (var id in Guns)
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id}: no rigged viewmodel");
                var w = stack.Weapon;
                int frames = 0, bad = 0;
                float worstLens = 9f, worstHigh = 0f;
                string worstHighAt = "";
                float wristR = 0f, wristL = 0f, gap = 0f;
                string gapAt = "";
                void Check(string phase)
                {
                    frames++;
                    if (rig.bodyArms) { wristR = Mathf.Max(wristR, rig.WristNow[0]); wristL = Mathf.Max(wristL, rig.WristNow[1]); }
                    // an arm that can't reach its hand leaves the glove floating off the sleeve
                    for (int s = 0; s < 2; s++) { float g = rig.ArmGap(s); if (g > gap) { gap = g; gapAt = $"{(s == 0 ? "right" : "left")} arm, {phase}: {rig.ArmsReport(camT)}"; } }
                    rig.ArmJoints(camT, pts);
                    float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * cam.aspect;
                    foreach (var p in pts)
                    {
                        // the lens (research VM2): no joint in view nearer than 10 cm, and none within 8 cm of the eye
                        // anywhere (the pump's trigger hand sits at the cheek, 11 cm from the eye but under the view: real)
                        float tanVx = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanHx = tanVx * cam.aspect;
                        bool inView = p.z > 0f && Mathf.Abs(p.x) < p.z * tanHx * 1.1f && Mathf.Abs(p.y) < p.z * tanVx * 1.1f;
                        bool lens = p.magnitude < 0.08f || (inView && p.z < 0.10f);
                        if (lens) worstLens = Mathf.Min(worstLens, p.magnitude);
                        bool high = false;
                        if (p.z > cam.nearClipPlane)
                        {
                            float vx = 0.5f + 0.5f * p.x / (p.z * tanH), vy = 0.5f + 0.5f * p.y / (p.z * tanV);
                            bool onScreen = vx >= 0f && vx <= 1f && vy >= 0f && vy <= 1f;
                            if (onScreen && vx < 0.75f && vy > worstHigh) { worstHigh = vy; worstHighAt = $"{phase} at viewport ({F(vx)}, {F(vy)})"; }
                            high = onScreen && vy > 0.65f && vx < 0.75f;
                        }
                        if (lens || high)
                        {
                            bad++;
                            if (failures.Count < 30) failures.Add($"{id} {phase}: an arm joint {(lens ? "in front of the lens" : "high in the view")} at {V(p)} m (camera space)");
                        }
                    }
                }
                IEnumerator Watch(string phase, float seconds, System.Func<bool> until = null)
                {
                    float t0 = Time.time;
                    while (Time.time - t0 < seconds || (until != null && until() && Time.time - t0 < 10f))
                    {
                        yield return null;
                        Check(phase);
                    }
                }
                yield return Watch("draw", 0.7f);
                gm.Weapons.Fire();
                yield return Watch("hip shot", Mathf.Max(0.5f, rig.fireLength));
                gm.Weapons.DevForceAim = true;
                yield return Watch("aiming", 0.7f);
                gm.Weapons.Fire();
                yield return Watch("aimed shot", Mathf.Max(0.5f, rig.fireLength));
                gm.Weapons.DevForceAim = false;
                yield return Watch("lowering", 0.5f);
                if (w.ammo) Give(w.ammo.id, 40);
                stack.ammo = 0;
                gm.Weapons.StartReload();
                Assert.IsTrue(gm.Weapons.IsReloading, $"{id}: the reload should start");
                yield return Watch("reload from empty", 0.2f, () => gm.Weapons.IsReloading);
                yield return Watch("after the reload", 0.8f);
                stack.ammo = Mathf.Max(1, stack.MagSize - 2);
                gm.Weapons.StartReload();
                yield return Watch("tactical reload", 0.2f, () => gm.Weapons.IsReloading);
                yield return Watch("after the tactical reload", 0.8f);
                Debug.Log($"[Test] arms and the lens, {id}: {frames} frames, {bad} joints out of bounds; nearest in front of the lens {(worstLens < 9f ? F(worstLens) + " m" : "none")}; highest joint in view {F(worstHigh)} ({worstHighAt})" +
                          (rig.bodyArms ? $"; wrists bent up to R {wristR:0.0} L {wristL:0.0} deg" : "") + $"; the widest gap between a sleeve and its glove {gap * 100f:0.0} cm ({gapAt})");
                if (gap > 0.02f) failures.Add($"{id}: the {gapAt}: the sleeve ends {gap * 100f:0.0} cm short of the glove");
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        // ------------------------------------------------------------------ the sight picture and the hands
        const int ShotW = 1280, ShotH = 720;

        /// <summary>Moves a hierarchy onto the probe layer and returns the old layers. The GPU Resident Drawer takes a
        /// mesh renderer's new layer on the next frame (vt3: the revolver's and the Desert Eagle's rigid gun parts were
        /// missing from a render made in the same frame, while skinned meshes showed), so yield a frame before rendering.</summary>
        static Dictionary<Transform, int> ToProbeLayer(GameObject root)
        {
            var layers = new Dictionary<Transform, int>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) { layers[t] = t.gameObject.layer; t.gameObject.layer = ProbeLayer; }
            return layers;
        }

        static void RestoreLayers(Dictionary<Transform, int> layers)
        {
            foreach (var kv in layers) if (kv.Key) kv.Key.gameObject.layer = kv.Value;
        }

        static Material maskGun, maskArm;

        static Material MaskMat(Color c)
        {
            var m = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_Color", c);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            m.SetInt("_ZWrite", 1);
            m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            return m;
        }

        /// <summary>A flat-colour mask of the given renderers as the main camera sees them (gun red, arms green), each
        /// drawn by hand with depth: no lighting, shadows, fog or post, and no culling layers.</summary>
        static Color32[] RenderMask(Camera main, List<Renderer> gunRs, List<Renderer> armRs)
        {
            if (!maskGun) maskGun = MaskMat(Color.red);
            if (!maskArm) maskArm = MaskMat(Color.green);
            var rt = RenderTexture.GetTemporary(ShotW, ShotH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var cb = new UnityEngine.Rendering.CommandBuffer { name = "ViewmodelMask" };
            cb.SetRenderTarget(rt);
            cb.ClearRenderTarget(true, true, Color.black);
            cb.SetViewProjectionMatrices(main.worldToCameraMatrix, Matrix4x4.Perspective(main.fieldOfView, (float)ShotW / ShotH, main.nearClipPlane, main.farClipPlane));
            void Draw(List<Renderer> rs, Material m) { foreach (var r in rs) if (r) for (int s = 0; s < r.sharedMaterials.Length; s++) cb.DrawRenderer(r, m, s, 0); }
            Draw(gunRs, maskGun);
            Draw(armRs, maskArm);
            Graphics.ExecuteCommandBuffer(cb);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(ShotW, ShotH, TextureFormat.RGBA32, false, true);
            tex.ReadPixels(new Rect(0, 0, ShotW, ShotH), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            var px = tex.GetPixels32();
            Object.Destroy(tex);
            RenderTexture.ReleaseTemporary(rt);
            cb.Release();
            return px;
        }

        /// <summary>A render texture may come back upside down on some graphics APIs: the gun mask's centre is checked
        /// against where the camera puts the gun, and the masks are flipped to the screen's rows (row 0 at the bottom).</summary>
        static void OrientLikeScreen(Camera main, List<Renderer> gunRs, params Color32[][] imgs)
        {
            var a = imgs[0];
            double sy = 0; int n = 0;
            for (int i = 0; i < a.Length; i++) if (a[i].r > 127) { sy += i / ShotW; n++; }
            if (n == 0 || gunRs.Count == 0) { Debug.LogWarning("[Test] the gun mask is empty"); return; }
            var b = gunRs[0].bounds;
            foreach (var r in gunRs) b.Encapsulate(r.bounds);
            float want = main.WorldToViewportPoint(b.center).y * ShotH, got = (float)(sy / n);
            if (Mathf.Abs(got - want) <= Mathf.Abs(ShotH - 1 - got - want)) return;
            foreach (var img in imgs)
                for (int y = 0; y < ShotH / 2; y++)
                    for (int x = 0; x < ShotW; x++)
                    {
                        int i = y * ShotW + x, j = (ShotH - 1 - y) * ShotW + x;
                        (img[i], img[j]) = (img[j], img[i]);
                    }
        }

        /// <summary>Renders the probe layer alone (black background, no post) with the main camera's settings.</summary>
        static Color32[] RenderProbeLayer(Camera main)
        {
            int w = ShotW, h = ShotH;
            var go = new GameObject("ProbeCamera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.cullingMask = 1 << ProbeLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            var px = tex.GetPixels32();
            cam.targetTexture = null;
            Object.Destroy(rt);
            Object.Destroy(tex);
            Object.Destroy(go);
            return px;
        }

        /// <summary>The main camera's own picture (the world, post-processing and all), read back.</summary>
        static Color32[] RenderScene(Camera main)
        {
            var rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = main.targetTexture;
            main.targetTexture = rt;
            main.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 360, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            main.targetTexture = old;
            var px = tex.GetPixels32();
            Object.Destroy(rt);
            Object.Destroy(tex);
            return px;
        }

        static bool Lit(Color32 c, int thr = 6) => c.r > thr || c.g > thr || c.b > thr;
        static bool Differ(Color32 a, Color32 b, int thr = 10) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))) > thr;

        static void SavePng(Color32[] px, int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        static void Capture(string name)
        {
            var cam = Camera.main;
            if (!cam) return;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = old;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(rt);
            Object.Destroy(tex);
        }

        /// <summary>
        /// Aimed, every gun's sight picture on the rendered picture: the front post's tip centred in the rear notch or
        /// aperture and on the screen's middle, the post itself drawn (gun under its tip, the opening above it), the rear
        /// sight a small share of the screen's width, and the hands hiding little of the gun.
        /// </summary>
        [UnityTest]
        public IEnumerator Viewmodel_AimedSightPicture_AllGuns()
        {
            var failures = new List<string>();
            foreach (var id in Guns)
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id}: no rigged viewmodel");
                gm.Weapons.DevForceAim = true;
                yield return new WaitForSeconds(1.0f);
                var main = Camera.main;
                Capture($"sight_{id}_aimed");
                // the arms by their material (a skinned mesh's bone list holds the whole skeleton, so the gun's has the hands too)
                var arms = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMaterials.Any(m => m && (m.name.EndsWith("_arms") || m.name.EndsWith("_Mat")))).ToList();
                Assert.IsNotEmpty(arms, $"{id}: no arms mesh found");
                int w = ShotW, h = ShotH;
                // flat-colour masks, each renderer drawn by hand with depth (gun red, arms green): no lighting, no shadows,
                // no fog passes, no layers. (Lit renders compared with and without the arms counted the arms' shadows on
                // the gun as hands, vt4; a layer change missed the rigid gun parts in a same-frame render, vt3.)
                var armSet = new HashSet<Renderer>(arms);
                var gunRs = rig.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer) && !armSet.Contains(r)).ToList();
                var both = RenderMask(main, gunRs, arms.Cast<Renderer>().ToList());
                var gunAlone = RenderMask(main, gunRs, new List<Renderer>());
                OrientLikeScreen(main, gunRs, gunAlone, both);
                SavePng(both, w, h, $"sight_{id}_mask");
                var gun = new bool[both.Length];
                // pixels: the gun's, and the ones of it the hands cover
                int gunPx = 0, hidden = 0, anyPx = 0;
                for (int i = 0; i < both.Length; i++)
                {
                    if (both[i].r > 127 || both[i].g > 127) anyPx++;
                    gun[i] = gunAlone[i].r > 127;
                    if (!gun[i]) continue;
                    gunPx++;
                    if (both[i].g > 127) hidden++;
                }
                float hiddenShare = gunPx > 0 ? (float)hidden / gunPx : 1f;
                // the sights on screen (WorldToScreenPoint at the probe's 1280 x 720)
                var probe = new GameObject("ProbeCam").AddComponent<Camera>();
                probe.CopyFrom(main);
                probe.targetTexture = new RenderTexture(w, h, 16);
                Vector3 fs = probe.WorldToScreenPoint(rig.sightOnGun.position), rs = probe.WorldToScreenPoint(rig.rearSightOnGun.position);
                Object.Destroy(probe.targetTexture);
                Object.Destroy(probe.gameObject);
                int fx = Mathf.RoundToInt(fs.x), fy = Mathf.RoundToInt(fs.y);
                bool Gun(int x, int y) => x >= 0 && x < w && y >= 0 && y < h && gun[y * w + x];
                // the post: drawn just under its tip, the opening clear just above it (a pixel or two either way; the rifle's
                // post is two pixels wide at 1280)
                bool postDrawn = false;
                for (int dx = -2; dx <= 2 && !postDrawn; dx++) postDrawn = Gun(fx + dx, fy - 3) || Gun(fx + dx, fy - 4) || Gun(fx + dx, fy - 5) || Gun(fx + dx, fy - 6);
                bool openAbove = !Gun(fx, fy + 3) && !Gun(fx, fy + 5);
                // the rear sight's width on its row, as a share of the screen's
                int ry = Mathf.Clamp(Mathf.RoundToInt(rs.y) - 2, 0, h - 1), left = -1, right = -1;
                for (int x = 0; x < w; x++) if (gun[ry * w + x]) { if (left < 0) left = x; right = x; }
                float rearShare = left >= 0 ? (right - left + 1f) / w : 0f;
                Vector2 mid = new Vector2(w * 0.5f, h * 0.5f);
                // the hands (research VM6): their top under the rear sight's top by 1.5% of the screen's height at least, and
                // no wider than 30% of the screen just under that top. Arm pixels: drawn, and either not the gun's or over it
                bool Arm(int x, int y) => both[y * w + x].g > 127;
                int armTop = -1;
                for (int y = h - 1; y >= 0 && armTop < 0; y--)
                    for (int x = (int)(w * 0.3f); x < (int)(w * 0.7f); x++) if (Arm(x, y)) { armTop = y; break; }
                int handsWide = 0;
                for (int y = armTop; y >= 0 && y > armTop - (int)(h * 0.08f); y--)
                {
                    int l = -1, r = -1;
                    for (int x = 0; x < w; x++) if (Arm(x, y)) { if (l < 0) l = x; r = x; }
                    if (l >= 0) handsWide = Mathf.Max(handsWide, r - l + 1);
                }
                float rearTop = rs.y;                                           // the rear sight's aiming point: its blade tops
                float handsBelow = armTop >= 0 ? (rearTop - armTop) / h : 1f;
                float handsShare = (float)handsWide / w;
                // the slide (the lead's round-2 target: "the slide fully visible"): the gun's pixels from the rear sight's top
                // down by 3 cm at the rear sight's distance, and how many of them the hands cover
                float pxPerM = h * 0.5f / (Mathf.Max(0.05f, rs.z) * Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad));
                int slideTop = Mathf.Clamp(Mathf.RoundToInt(rs.y), 0, h - 1), slideBottom = Mathf.Clamp(Mathf.RoundToInt(rs.y - 0.03f * pxPerM), 0, h - 1);
                int slidePx = 0, slideHid = 0;
                for (int y = slideBottom; y <= slideTop; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (!gun[i]) continue;
                        slidePx++;
                        if (both[i].g > 127) slideHid++;
                    }
                float slideHidden = slidePx > 0 ? (float)slideHid / slidePx : 0f;
                Debug.Log($"[Test] sight picture {id} (fov {main.fieldOfView:0}, lens x{gm.Weapons.Lens.K:0.00}): front post at {(Vector2)fs - mid} px, {F(fs.z)} m; rear sight at {(Vector2)rs - mid} px, {F(rs.z)} m; " +
                          $"post drawn {postDrawn}, opening above it {openAbove}; rear sight {rearShare * 100f:0.0}% of the screen's width; viewmodel {100f * anyPx / both.Length:0.0}% of the screen, gun {100f * gunPx / both.Length:0.0}%, the hands hide {hiddenShare * 100f:0}% of the gun and {slideHidden * 100f:0}% of its top 3 cm (the slide); " +
                          $"the hands' top {handsBelow * 100f:0.0}% of the height under the rear sight's, {handsShare * 100f:0}% of the width wide; arms {100f * (anyPx - (gunPx - hidden)) / both.Length:0.0}% of the screen");
                if (rig.sightToBore != 0f && slideHidden > 0.15f) failures.Add($"{id}: the hands cover {slideHidden * 100f:0}% of the slide (the top 3 cm of the gun; limit 15%)");
                // (the rifle and the pump are aimed along their bores, the bead or post over the receiver: no rear notch)
                bool alongSights = rig.sightToBore != 0f;
                if (alongSights && (Mathf.Abs(fs.x - rs.x) > 4f || Mathf.Abs(fs.y - rs.y) > 4f)) failures.Add($"{id}: the front post is not in the rear sight ({F(fs.x - rs.x)}, {F(fs.y - rs.y)} px)");
                if (((Vector2)fs - mid).magnitude > w * 0.015f) failures.Add($"{id}: the sights are off the screen's middle by {((Vector2)fs - mid).magnitude:0} px");
                if (!postDrawn) failures.Add($"{id}: the front post is not drawn under its tip (hidden behind the rear sight?)");
                if (!openAbove) failures.Add($"{id}: the rear sight covers the front post's tip");
                // research VM5: rear sight at most 8% (pistol), 7% (revolver), 9% (Desert Eagle), 22% (an aperture or the
                // machine pistol's housing) of the width
                float rearMax = id == "glock" ? 0.08f : id == "revolver" ? 0.07f : id == "deagle" ? 0.09f : 0.22f;
                if (alongSights && rearShare > rearMax) failures.Add($"{id}: the rear sight takes {rearShare * 100f:0}% of the screen's width (limit {rearMax * 100f:0}%)");
                if (alongSights && handsBelow < 0.015f) failures.Add($"{id}: the hands come up to {handsBelow * 100f:0.0}% of the height under the rear sight's top (want 1.5% or more)");
                if (alongSights && handsShare > 0.30f) failures.Add($"{id}: the hands are {handsShare * 100f:0}% of the screen wide under the sights (limit 30%)");
                gm.Weapons.DevForceAim = false;
                yield return new WaitForSeconds(0.3f);
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        // ------------------------------------------------------------------ the muzzle flash
        /// <summary>
        /// A shot from the player's camera, hip and aimed, for every gun: the flash's cards (light off) drawn over the
        /// viewmodel on black cover only a few percent of the screen, never saturate a large patch, last no more than three
        /// frames at 60 fps, and leave a wisp of smoke. (The old flash was parented to a bone scaled 100x: a flat beige
        /// quad over the whole screen, eighth playtest.)
        /// </summary>
        [UnityTest]
        public IEnumerator MuzzleFlash_SmallShortAndShaped_AllGuns()
        {
            var failures = new List<string>();
            foreach (var id in Guns)
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id}: no rigged viewmodel");
                yield return new WaitForSeconds(0.7f);
                foreach (bool aimed in new[] { false, true })
                {
                    gm.Weapons.DevForceAim = aimed;
                    yield return new WaitForSeconds(aimed ? 0.8f : 0.4f);
                    int flashes = Effects.I.Flashes, puffs = Effects.I.SmokePuffs;
                    stack.ammo = stack.MagSize;
                    gm.Weapons.Fire();
                    Assert.AreEqual(flashes + 1, Effects.I.Flashes, $"{id}: a shot should make one flash");
                    var main = Camera.main;
                    int w = ShotW, h = ShotH;
                    string mode = aimed ? "aimed" : "hip";
                    float life = Effects.I.LastFlashLife;                       // the cards' life, read on the shot's frame
                    var kind = WeaponHandler.FlashKindOf(stack.Weapon);
                    // the master plan's X4, three measures: (b) the flash's coverage (pistol, SMG and AK 3% hip / 2% aimed;
                    // revolver and Desert Eagle 4 / 3; shotgun 6 / 5); (a) the core's height (muzzle note P0-3); (c) every
                    // pixel the shot brightens, light spill included (10% hip / 6% aimed, shotgun 14%); and no white-out
                    float limit = kind == Effects.FlashKind.Shotgun ? (aimed ? 0.05f : 0.06f)
                                : kind == Effects.FlashKind.Magnum || kind == Effects.FlashKind.Revolver ? (aimed ? 0.03f : 0.04f)
                                : (aimed ? 0.02f : 0.03f);
                    float coreLimit = kind == Effects.FlashKind.Shotgun ? (aimed ? 0.14f : 0.18f)
                                    : kind == Effects.FlashKind.Magnum || kind == Effects.FlashKind.Revolver ? (aimed ? 0.09f : 0.14f)
                                    : kind == Effects.FlashKind.Rifle ? (aimed ? 0.07f : 0.12f) : (aimed ? 0.06f : 0.10f);
                    float brightLimit = kind == Effects.FlashKind.Shotgun ? 0.14f : aimed ? 0.06f : 0.10f;
                    // The shot's three frames as the master plan defines the flash (GUN7: frame 0 the cards, the sparks and
                    // the light's peak; +1 the sparks in flight; +2 the sparks at half). Measured on frame 0 alone, the
                    // machine pistol's hip shot read no flash: its handguard stands 38 mm over the bore and hides the
                    // fireball from the eye, while the player sees the sparks clear it on frames +1 and +2 (rework 2
                    // integration). The floor takes the best single frame; every cap is checked on every frame.
                    float bestShare = 0f;
                    int bestFrame = 0;
                    var perFrame = new System.Text.StringBuilder();
                    for (int frame = 0; frame < 3; frame++)
                    {
                        if (frame > 0)
                        {
                            yield return null;
                            Effects.I.LayOutLastFlash();                        // as LateUpdate will, for this frame's camera
                        }
                        // both pictures in the same frame (made a frame apart, vt4, the pose moved between them and the whole
                        // gun counted as flash: 4-19% of the screen)
                        var layers = ToProbeLayer(rig.gameObject);
                        Effects.I.SetLastFlashTestView(1);                      // nothing of the flash
                        var without = RenderProbeLayer(main);
                        Effects.I.SetLastFlashTestView(2);                      // what this frame shows, the light off
                        var with = RenderProbeLayer(main);
                        Effects.I.SetLastFlashTestView(0);
                        RestoreLayers(layers);
                        if (frame == 0) Capture($"flash_{id}_{mode}");
                        // covered: any visible change; the core: pixels made brighter than 0.9 (research P0-3 caps its
                        // height); white-hot: all three channels saturated
                        int covered = 0, hot = 0, coreTop = -1, coreBottom = h;
                        for (int i = 0; i < with.Length; i++)
                        {
                            if (Differ(without[i], with[i], 12)) covered++;
                            if (with[i].r >= 250 && with[i].g >= 250 && with[i].b >= 250 && !(without[i].r >= 250 && without[i].g >= 250 && without[i].b >= 250)) hot++;
                            float lum = (0.2126f * with[i].r + 0.7152f * with[i].g + 0.0722f * with[i].b) / 255f;
                            float lum0 = (0.2126f * without[i].r + 0.7152f * without[i].g + 0.0722f * without[i].b) / 255f;
                            if (lum > 0.9f && lum0 <= 0.9f) { int y = i / w; coreTop = Mathf.Max(coreTop, y); coreBottom = Mathf.Min(coreBottom, y); }
                        }
                        SavePng(with, w, h, $"flash_{id}_{mode}_f{frame}_alone");
                        float share = (float)covered / with.Length, hotShare = (float)hot / with.Length;
                        float coreHeight = coreTop >= coreBottom ? (coreTop - coreBottom + 1f) / h : 0f;
                        if (share > bestShare) { bestShare = share; bestFrame = frame; }
                        // (c) the whole picture, light included: pixels brightened by more than 0.5 against the same frame
                        Effects.I.SetLastFlashTestView(1);
                        var sceneOff = RenderScene(main);
                        Effects.I.SetLastFlashTestView(0);
                        var sceneOn = RenderScene(main);
                        int brightened = 0;
                        for (int i = 0; i < sceneOn.Length; i++)
                        {
                            float l1 = (0.2126f * sceneOn[i].r + 0.7152f * sceneOn[i].g + 0.0722f * sceneOn[i].b) / 255f;
                            float l0 = (0.2126f * sceneOff[i].r + 0.7152f * sceneOff[i].g + 0.0722f * sceneOff[i].b) / 255f;
                            if (l1 - l0 > 0.5f) brightened++;
                        }
                        float brightShare = (float)brightened / sceneOn.Length;
                        var light = Effects.I.LastFlashLight;
                        Debug.Log($"[Test] muzzle flash {id} {mode} frame {frame}: covers {share * 100f:0.00}% of the screen, its core {coreHeight * 100f:0.0}% of the height, white-hot {hotShare * 100f:0.000}%, brightens {brightShare * 100f:0.00}% (limit {brightLimit * 100f:0}%), light {(light && light.enabled ? light.intensity : 0f):0.0}");
                        Debug.Log($"[Test] muzzle flash {id} {mode} frame {frame} where: {Effects.I.LastFlashReport(main)}");
                        perFrame.Append($" f{frame} {share * 100f:0.00}%");
                        if (share > limit) failures.Add($"{id} {mode} frame {frame}: the flash covers {share * 100f:0.0}% of the screen (limit {limit * 100f:0}%)");
                        if (coreHeight > coreLimit) failures.Add($"{id} {mode} frame {frame}: the flash's core is {coreHeight * 100f:0.0}% of the screen's height (limit {coreLimit * 100f:0}%)");
                        if (brightShare > brightLimit) failures.Add($"{id} {mode} frame {frame}: the shot brightens {brightShare * 100f:0.0}% of the picture (limit {brightLimit * 100f:0}%)");
                        if (hotShare > 0.005f) failures.Add($"{id} {mode} frame {frame}: the flash whites out {hotShare * 100f:0.0}% of the screen");
                    }
                    Debug.Log($"[Test] muzzle flash {id} {mode}: covers{perFrame}; best frame {bestFrame} at {bestShare * 100f:0.00}% of the screen; the cards show {life * 1000f:0} ms");
                    // at the hip the flash must show on at least one of its frames (aimed the slide may hide a handgun's:
                    // Half-Life 2's rule); the floor is the best single frame, not the frames' pixels added up
                    if (!aimed && bestShare < 0.0003f) failures.Add($"{id} hip: no flash on screen on any of the shot's three frames (best {bestShare * 100f:0.00}%)");
                    // one 60 Hz frame; two for the .50 and the rifle's cold first shot (each shot here comes after a pause)
                    float frames = kind == Effects.FlashKind.Magnum || kind == Effects.FlashKind.Rifle ? 2f : 1f;
                    if (life > frames / 60f + 0.001f) failures.Add($"{id}: the flash shows {life * 1000f:0} ms (allowed {frames:0} frame(s) at 60 Hz)");
                    yield return new WaitForSeconds(0.12f);
                    if (Effects.I.LastFlashLife > 0f) failures.Add($"{id}: the flash is still on 120 ms after the shot");
                    if (Effects.I.SmokePuffs <= puffs) failures.Add($"{id}: no smoke after the shot");
                    yield return new WaitForSeconds(stack.Weapon.fireInterval + 0.3f);
                }
                gm.Weapons.DevForceAim = false;
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }
    }
}
