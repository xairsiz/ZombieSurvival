using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Diagnostic for the melee and fist viewmodels (ART001): what the saved prefab's Animator and clips really do.
    /// For each VM prefab: the controller, the avatar, how many of the clip's curves bind to the rig, and the right
    /// hand's place and a finger's bend after the Idle clip is sampled. Writes Logs/viewmodel-probe.txt.
    /// Batch: -executeMethod ZS.EditorTools.ViewmodelProbe.Batch
    /// </summary>
    public static class ViewmodelProbe
    {
        public static void Batch()
        {
            var sb = new StringBuilder();
            foreach (var id in new[] { "fists", "crowbar", "glock" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabBaker.PrefabDir}/Weapons/VM_{id}.prefab");
                if (!prefab) { sb.AppendLine($"{id}: no prefab"); continue; }
                var go = Object.Instantiate(prefab);
                var vm = go.GetComponent<RiggedViewModel>();
                var an = vm ? vm.animator : go.GetComponentInChildren<Animator>();
                sb.AppendLine($"{id}: animator {(an ? an.name : "none")}, controller {(an && an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "none")}, avatar {(an && an.avatar ? an.avatar.name + (an.avatar.isValid ? "" : " (invalid)") : "none")}");
                Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var f = Find(c, n); if (f) return f; } return null; }
                var head = Find(go.transform, "Head_Cam");
                var hand = Find(go.transform, "Hand_R");
                var finger = Find(go.transform, "Bone_R.009");
                void Report(string when)
                {
                    Vector3 h = head && hand ? head.InverseTransformPoint(hand.position) : Vector3.zero;
                    Vector3 hw = hand && head ? hand.position - head.position : Vector3.zero;
                    sb.AppendLine($"  {when}: hand from the camera bone (world) {hw.ToString("0.00")}, finger .009 local {(finger ? finger.localRotation.eulerAngles.ToString("0") : "?")}");
                }
                Report("as saved");
                if (an && an.runtimeAnimatorController)
                {
                    foreach (var clip in an.runtimeAnimatorController.animationClips.Distinct())
                    {
                        var binds = AnimationUtility.GetCurveBindings(clip);
                        int bound = binds.Count(b => go.transform.Find(b.path) || (an.transform.Find(b.path) != null) || b.path == "");
                        var fingerBinds = binds.Where(b => b.path.EndsWith("Bone_R.009")).Select(b => b.propertyName).Distinct();
                        sb.AppendLine($"  clip {clip.name} {clip.length:0.00}s: {binds.Length} curves, {bound} find their bone from the Animator; finger .009 curves [{string.Join(",", fingerBinds)}]; sample path '{binds.FirstOrDefault().path}'");
                        clip.SampleAnimation(an.gameObject, clip.length * 0.5f);
                        Report($"after {clip.name} at half");
                    }
                }
                Object.DestroyImmediate(go);
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/viewmodel-probe.txt", sb.ToString());
            Debug.Log("[ViewmodelProbe]\n" + sb);
        }

        // ------------------------------------------------------------------ fixed-camera photos
        static readonly string[] PhotoIds = { "glock", "revolver", "deagle", "uzi", "ak47", "pump_shotgun", "baseball_bat", "crowbar", "machete", "wrench", "flashlight", "fists" };

        /// <summary>
        /// Every first-person weapon photographed from the same fixed camera in a neutral studio (no map, no post), so
        /// a before and an after can be laid side by side (WPN003; seventh playtest: "the right hand looks odd, it holds
        /// the hand too upright"). Each saved prefab is posed as WeaponHandler poses it: at the hip (its hip offset, the
        /// Idle clip's first frame), aimed (the ADS distance and turn, the aimed field of view) and on a shot (the Fire
        /// clip 0.06 s in). Also logs the right hand's place on screen. Writes Logs/Shots/vmprobe_TAG_id_pose.png.
        /// Batch: -executeMethod ZS.EditorTools.ViewmodelProbe.Photos -tag before
        /// </summary>
        /// <summary>
        /// The blood a hit leaves, photographed close (the lead's review of the old blood: "flat, bright-red, low-poly
        /// paper cut-outs"): a stand-in body 1 m in front of a plastered wall, shot along the view; the spray 30 ms,
        /// 110 ms and 300 ms after the hit, then after five more hits the splatters on the wall and the floor.
        /// Writes Logs/Shots/bloodprobe_N.png. Batch: -executeMethod ZS.EditorTools.ViewmodelProbe.BloodPhotos
        /// </summary>
        public static void BloodPhotos()
        {
            try
            {
                WeaponFxAssets.Ensure();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
                ShaderUtil.allowAsyncCompilation = false;
                var sun = new GameObject("Key").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.color = new Color(1f, 0.95f, 0.88f);
                sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.45f, 0.48f, 0.55f);
                RenderSettings.ambientEquatorColor = new Color(0.33f, 0.33f, 0.34f);
                RenderSettings.ambientGroundColor = new Color(0.16f, 0.15f, 0.14f);
                Material Lit(Color c, float smooth) { var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = c }; m.SetFloat("_Smoothness", smooth); return m; }
                var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
                wall.transform.SetPositionAndRotation(new Vector3(0f, 1.5f, 3f), Quaternion.identity);
                wall.transform.localScale = new Vector3(8f, 3f, 1f);
                wall.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.62f, 0.6f, 0.56f), 0.15f);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
                floor.transform.SetPositionAndRotation(new Vector3(0f, 0f, 1.5f), Quaternion.Euler(90f, 0f, 0f));
                floor.transform.localScale = new Vector3(8f, 6f, 1f);
                floor.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.38f, 0.37f, 0.36f), 0.35f);
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);      // a stand-in for the zombie
                body.transform.position = new Vector3(0f, 0.95f, 2.0f);
                body.transform.localScale = new Vector3(0.45f, 0.95f, 0.3f);
                body.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.28f, 0.27f, 0.25f), 0.2f);
                Object.DestroyImmediate(body.GetComponent<Collider>());
                Physics.SyncTransforms();

                var camGo = new GameObject("ProbeCamera");
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 55f;
                cam.nearClipPlane = 0.03f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.5f, 0.55f, 0.6f);
                camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = false;
                camGo.transform.SetPositionAndRotation(new Vector3(-0.9f, 1.55f, -0.2f), Quaternion.LookRotation(new Vector3(0f, 1.0f, 2.6f) - new Vector3(-0.9f, 1.55f, -0.2f)));
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
                Directory.CreateDirectory(dir);
                void Save(string name)
                {
                    var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.Render();
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(tex);
                }

                var fx = new GameObject("Effects").AddComponent<Effects>();
                fx.EnsureBlood();
                Vector3 hit = new Vector3(0.05f, 1.35f, 1.85f), shot = (hit - new Vector3(0f, 1.6f, -1f)).normalized;
                fx.BloodHit(hit, shot, true);
                // the spray lands behind and under: make sure of it even if the studio's quads aren't on a world layer
                fx.Splat(new Vector3(0.15f, 1.2f, 2.99f), Vector3.back, 0.8f);
                fx.Splat(new Vector3(-0.1f, 0.001f, 2.3f), Vector3.up, 0.7f);
                float[] steps = { 0.03f, 0.08f, 0.19f };
                for (int i = 0; i < steps.Length; i++) { fx.SimulateBlood(steps[i]); Save($"bloodprobe_{i + 1}"); }
                for (int i = 0; i < 5; i++)
                {
                    Vector3 h = hit + new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(-0.3f, 0.2f), 0f);
                    fx.BloodHit(h, (h - new Vector3(0f, 1.6f, -1f)).normalized, i % 2 == 0);
                    fx.Splat(new Vector3(Random.Range(-0.6f, 0.7f), Random.Range(0.6f, 1.8f), 2.99f), Vector3.back, Random.Range(0.4f, 0.9f));
                    fx.Splat(new Vector3(Random.Range(-0.7f, 0.6f), 0.001f, Random.Range(1.6f, 2.8f)), Vector3.up, Random.Range(0.4f, 0.8f));
                    fx.SimulateBlood(0.05f);
                }
                fx.SimulateBlood(1.5f);
                body.SetActive(false);
                Save("bloodprobe_4");
                Debug.Log($"[ViewmodelProbe] blood photos: textured {fx.HasRealBlood}, sprays {fx.BloodSprays}, splatter decals {fx.BloodSplatters}");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>Rebuilds every viewmodel (ViewmodelImporter.RebuildAll), then takes the photos, in one Unity session
        /// (the shared job queue was long). -executeMethod ZS.EditorTools.ViewmodelProbe.RebuildAndPhotos -tag after</summary>
        public static void RebuildAndPhotos()
        {
            int n = 0;
            try { n = ViewmodelImporter.RebuildAll(); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (n == 0) { EditorApplication.Exit(1); return; }
            Photos();
        }

        public static void Photos()
        {
            try
            {
                string tag = "now";
                var args = System.Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-tag") tag = args[i + 1];
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
                ShaderUtil.allowAsyncCompilation = false;
                // overcast studio: a soft key from above right, a cool sky fill, a mid-grey wall and floor
                var sun = new GameObject("Key").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.3f;
                sun.color = new Color(1f, 0.96f, 0.9f);
                sun.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.42f, 0.46f, 0.52f);
                RenderSettings.ambientEquatorColor = new Color(0.32f, 0.33f, 0.34f);
                RenderSettings.ambientGroundColor = new Color(0.16f, 0.15f, 0.14f);
                var wallMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.36f, 0.37f, 0.38f) };
                wallMat.SetFloat("_Smoothness", 0.2f);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
                wall.transform.position = new Vector3(0f, 0f, 4f);
                wall.transform.localScale = new Vector3(14f, 8f, 1f);
                wall.GetComponent<Renderer>().sharedMaterial = wallMat;
                var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
                floor.transform.SetPositionAndRotation(new Vector3(0f, -1.6f, 2f), Quaternion.Euler(90f, 0f, 0f));
                floor.transform.localScale = new Vector3(14f, 8f, 1f);
                floor.GetComponent<Renderer>().sharedMaterial = wallMat;

                var camGo = new GameObject("ProbeCamera");
                var cam = camGo.AddComponent<Camera>();
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 50f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.5f, 0.55f, 0.6f);
                var data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                data.renderPostProcessing = false;
                data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                // the viewmodel lens (rework 2): as in the game, the guns are drawn as if by a 50-degree camera (46 aimed),
                // the scale across the view put on only while rendering, after the arms are solved
                var lensT = new GameObject("ViewmodelLens").transform;
                lensT.SetParent(camGo.transform, false);
                var pivot = new GameObject("WeaponPivot").transform;
                pivot.SetParent(lensT, false);
                float lensK = 1f;
                void Lens(bool on) => lensT.localScale = on ? new Vector3(lensK, lensK, 1f) : Vector3.one;
                var db = AssetDatabase.LoadAssetAtPath<ItemDatabase>("Assets/_Project/Data/ItemDatabase.asset");
                var sb = new StringBuilder();
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
                Directory.CreateDirectory(dir);

                void Save(string name, int w = 1280, int h = 720)
                {
                    Lens(true);
                    var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.Render();                                                 // the first frame may miss a new shader
                    Lens(false);
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(tex);
                }

                // rework 2: measured pictures. Grab renders without saving; coverage compares two renders pixel by pixel
                Color32[] Grab(int w = 640, int h = 360)
                {
                    Lens(true);
                    var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.Render();
                    Lens(false);
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    var px = tex.GetPixels32();
                    cam.targetTexture = null;
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(tex);
                    return px;
                }
                bool[] Differs(Color32[] a, Color32[] b, int thr = 10)
                {
                    var m = new bool[a.Length];
                    for (int i = 0; i < a.Length; i++)
                        m[i] = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b))) > thr;
                    return m;
                }
                float Share(bool[] m) { int n = 0; foreach (var x in m) if (x) n++; return (float)n / m.Length; }
                camGo.tag = "MainCamera";                                              // the flash fades its side cards by the main camera
                var fx = new GameObject("Effects").AddComponent<Effects>();

                foreach (var id in PhotoIds)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabBaker.PrefabDir}/Weapons/VM_{id}.prefab");
                    if (!prefab) { sb.AppendLine($"{id}: no prefab"); continue; }
                    var def = db ? db.items.OfType<WeaponDefinition>().FirstOrDefault(x => x.id == id) : null;
                    var go = (GameObject)Object.Instantiate(prefab, pivot, false);
                    // in the editor a skinned mesh is skinned once per editor frame, not per Render: without this the
                    // shot and aimed photos showed the hip pose's skin moved rigidly (2026-11-30)
                    foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.forceMatrixRecalculationPerRender = true;
                    var vm = go.GetComponent<RiggedViewModel>();
                    var wm = go.GetComponent<WeaponModel>();
                    var an = vm ? vm.animator : go.GetComponentInChildren<Animator>();
                    AnimationClip Clip(string role) => an && an.runtimeAnimatorController ? an.runtimeAnimatorController.animationClips.FirstOrDefault(c => c.name == role) : null;
                    Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var f = Find(c, n); if (f) return f; } return null; }
                    var hand = Find(go.transform, "Hand_R");
                    void Pose(string role, float time)
                    {
                        var c = Clip(role);
                        if (c && an) c.SampleAnimation(an.gameObject, Mathf.Min(time, c.length));
                        if (vm) foreach (var b in vm.foldAway) if (b) b.localScale = Vector3.zero;
                    }
                    bool lensed = vm && def != null && def.IsFirearm;
                    void Hip()
                    {
                        cam.fieldOfView = 68f;
                        lensK = lensed ? ViewmodelLens.KFor(68f, ViewmodelLens.HipFov) : 1f;
                        pivot.localPosition = wm ? wm.hipOffset : Vector3.zero;
                        pivot.localRotation = Quaternion.Euler(wm ? wm.hipEuler : Vector3.zero);
                    }
                    string HandOnScreen()
                    {
                        if (!hand) return "no Hand_R";
                        Lens(true);
                        Vector3 v = cam.WorldToViewportPoint(hand.position);
                        Lens(false);
                        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "right wrist at viewport ({0:0.00}, {1:0.00}), {2:0.00} m ahead", v.x, v.y, v.z);
                    }
                    // the arms: from the body's shoulders (rework 2) or, aimed, re-reached from their hip places
                    void Arms(bool aimed)
                    {
                        if (!vm) return;
                        vm.aimWeight = aimed ? 1f : 0f;                              // as WeaponHandler sets it
                        vm.HandsDown(camGo.transform);
                        if (vm.bodyArms) vm.SolveBody(camGo.transform);
                        else if (aimed) vm.ReachAt(camGo.transform, 1f);
                    }
                    // which renderers are the arms and which the gun, by material (VM_id_arms, the pump's VM_.._Mat): a skinned
                    // mesh's bone list holds the whole skeleton, so the gun's "bones" include the hands too
                    var armR = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMaterials.Any(m => m && (m.name.EndsWith("_arms") || m.name.EndsWith("_Mat")))).Cast<Renderer>().ToArray();
                    var gunR = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && !armR.Contains(r)).ToArray();
                    string Measure(string pose)
                    {
                        // the share of the screen the gun and the arms take, and how much of the gun the hands hide
                        foreach (var r in armR) r.enabled = false;
                        foreach (var r in gunR) r.enabled = false;
                        var empty = Grab();
                        foreach (var r in gunR) r.enabled = true;
                        var gunOnly = Grab();
                        foreach (var r in armR) r.enabled = true;
                        var all = Grab();
                        var gunMask = Differs(empty, gunOnly);
                        var allMask = Differs(empty, all);
                        var hidden = Differs(gunOnly, all);
                        int gunPx = 0, gunHidden = 0;
                        for (int i = 0; i < gunMask.Length; i++) if (gunMask[i]) { gunPx++; if (hidden[i]) gunHidden++; }
                        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}: viewmodel covers {1:0.0}% of the screen, the gun {2:0.0}%, the hands hide {3:0}% of the gun",
                            pose, Share(allMask) * 100f, Share(gunMask) * 100f, gunPx > 0 ? 100f * gunHidden / gunPx : 0f);
                    }
                    string Flash(string name, float aim)
                    {
                        // the shot's flash: its cards' share of the screen (rendered with and without them, the light off)
                        if (!wm || !wm.muzzle) return "no muzzle";
                        var before = Grab();
                        fx.MuzzleFlash(wm.muzzle, WeaponHandler.FlashKindOf(def), aim, false, vm ? vm.cylinderGap : null);
                        fx.ShowLastFlash(true, false);
                        var cards = Grab();
                        fx.ShowLastFlash(true, true);
                        Save(name);
                        fx.ShowLastFlash(false, false);
                        var mask = Differs(before, cards, 12);
                        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "flash covers {0:0.00}% of the screen", Share(mask) * 100f);
                    }
                    Hip();
                    Pose("Idle", 0f);
                    if (vm) { vm.EnsureArms(); vm.CaptureHip(camGo.transform); }
                    Arms(false);
                    Save($"vmprobe_{tag}_{id}_hip");
                    sb.AppendLine($"{id}: hip {HandOnScreen()}" + (vm ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "; grip rule: wrist bend {0:0.0} deg (limit {1:0}), knuckle line {2:0.0} deg to the bore, forearm from the lower right {3}; wrists now R {4:0.0} L {5:0.0} deg", vm.wristBend, vm.wristLimit, vm.knuckleRake, vm.forearmFromLowerRight, vm.WristNow[0], vm.WristNow[1]) : ""));
                    sb.AppendLine("    " + Measure("hip"));
                    if (def != null && def.IsFirearm && wm && wm.sight)
                    {
                        Pose("Fire", 0.06f);
                        Arms(false);
                        Save($"vmprobe_{tag}_{id}_fire");
                        sb.AppendLine("    hip shot: " + Flash($"vmprobe_{tag}_{id}_fireflash", 0f));
                        Pose("Idle", 0f);
                        // aimed as WeaponHandler.AnimateViewModel aims: the sight on the view axis, the bore along the view
                        Quaternion adsRot = Quaternion.Euler(wm.adsEuler);
                        Vector3 sightLocal = go.transform.InverseTransformPoint(wm.sight.position);
                        pivot.localRotation = adsRot;
                        pivot.localPosition = new Vector3(0f, 0f, wm.adsDistance) - adsRot * sightLocal;
                        cam.fieldOfView = def.adsFov;
                        lensK = lensed ? ViewmodelLens.KFor(def.adsFov, ViewmodelLens.AimFov) : 1f;
                        string armsBefore = vm ? vm.ArmsReport(camGo.transform) : "";
                        Arms(true);                                                      // the shoulders stay, the arms raise the gun
                        Save($"vmprobe_{tag}_{id}_ads");
                        sb.AppendLine($"{id}: aimed {HandOnScreen()}" + (vm ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "; wrists R {0:0.0} L {1:0.0} deg", vm.WristNow[0], vm.WristNow[1]) : ""));
                        sb.AppendLine("    " + Measure("aimed"));
                        if (vm && vm.rearSightOnGun && vm.sightOnGun)
                        {
                            Lens(true);
                            Vector3 fs = cam.WorldToViewportPoint(vm.sightOnGun.position), rs = cam.WorldToViewportPoint(vm.rearSightOnGun.position);
                            Lens(false);
                            sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "    sight picture: front post at ({0:0.000}, {1:0.000}) {2:0.00} m, rear sight at ({3:0.000}, {4:0.000}) {5:0.00} m",
                                fs.x, fs.y, fs.z, rs.x, rs.y, rs.z));
                        }
                        sb.AppendLine("    aimed shot: " + Flash($"vmprobe_{tag}_{id}_adsflash", 1f));
                        if (vm) sb.AppendLine($"    arms aimed with the rig: {armsBefore}\n    arms re-reached: {vm.ArmsReport(camGo.transform)}");
                    }
                    Object.DestroyImmediate(go);
                }
                File.WriteAllText(Path.Combine(dir, $"vmprobe_{tag}.txt"), sb.ToString());
                Debug.Log($"[ViewmodelProbe] photos '{tag}':\n{sb}");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
