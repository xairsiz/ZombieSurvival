using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// Rework 3 audio (ninth playtest; AUD005, AUD006, AUD007):
    ///  - item 1: walking on Morriston's pavements and roads played the metal footsteps (every merged street mesh is
    ///    called "_Combined", and the old rule found "bin" inside it); each surface now plays its own bank;
    ///  - items 15 and 19: no healthy person's scream in a zombie voice bank (measured: harmonics-to-noise ratio), and
    ///    a female body only speaks a female bank;
    ///  - item 20: the player's own shot is close and dry, with its own low end and no distant perspective under it.
    /// Each writes what it measured to Logs/rw3_*.txt.
    /// </summary>
    public class AudioRework3Tests
    {
        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static readonly List<string> report = new List<string>();
        static void Flush(string name)
        {
            Directory.CreateDirectory(Path.Combine(ProjectRoot, "Logs"));
            File.WriteAllLines(Path.Combine(ProjectRoot, "Logs", name), report);
            report.Clear();
        }

        static SoundManifest M
        {
            get
            {
                var fx = AudioFX.Ensure();
                Assert.IsNotNull(fx.Manifest, "Resources/SoundManifest is missing");
                return fx.Manifest;
            }
        }

        GameManager gm;

        IEnumerator LoadWorld()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            gm = GameManager.I;
            Assert.IsNotNull(gm, "GameManager missing");
            gm.Stats.GodMode = true;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            foreach (var s in UnityEngine.Object.FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None)) s.enabled = false;
            yield return null;
        }

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (int i = 0; i < 5 && t; i++, t = t.parent) parts.Add(t.name);
            return string.Join(" < ", parts);
        }

        /// <summary>The rework 2 rule, kept here to show what the same point used to resolve to.</summary>
        static string OldKind(Collider c)
        {
            if (c is TerrainCollider) return "Terrain";
            string n = "";
            var t = c.transform;
            for (int i = 0; i < 3 && t; i++, t = t.parent) n += t.name.ToLowerInvariant() + "|";
            if (n.Contains("glass") || n.Contains("window")) return "Glass";
            foreach (var w in new[] { "car", "bin", "lamp", "barrier", "container", "truck", "engine", "fridge", "rail", "pole", "van", "bus", "sign", "hydrant", "postbox", "phonebox", "workshop", "dumpster", "barrel", "locker" })
                if (n.Contains(w)) return "Metal ('" + w + "')";
            return "not metal";
        }

        // ================================================================== item 1: footsteps
        /// <summary>
        /// The owner walked Morriston's pavements and roads (v1 1:30-1:47, Clase Road) and heard metal: the capture holds
        /// step_metal_08 and step_metal_10 (normalised correlation 0.72 and 0.76, Tools/Audio/find_clip.js). Here the
        /// player stands on points of every merged road and pavement mesh of Morriston's road network; at each the
        /// footstep probe the player uses (Surface.StepKeyUnder) says what it stands on, and the step is played and read
        /// back from the play log. Before the fix every one of these points played step_metal.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Audio_Footsteps_MorristonPavementAndRoadAreNotMetal()
        {
            yield return LoadWorld();
            var roads = GameplayTests.MainRoads();
            Assert.IsNotNull(roads, "Morriston's road network not found");
            var cols = roads.GetComponentsInChildren<MeshCollider>().Where(c => c.enabled).OrderBy(c => PathOf(c.transform)).ToList();
            Assert.Greater(cols.Count, 5, "too few road colliders");
            var rnd = new System.Random(20261201);
            int points = 0, metal = 0, oldMetal = 0, wrong = 0;
            var byKey = new Dictionary<string, int>();
            report.Add("# rework 3 footsteps on Morriston's roads and pavements: point | collider | material | old rule | surface | key | clip played | why");
            foreach (var c in cols)
            {
                var r = c.GetComponent<Renderer>();
                string mat = r && r.sharedMaterial ? r.sharedMaterial.name : "-";
                var b = c.bounds;
                int got = 0;
                for (int attempt = 0; attempt < 40 && got < 2; attempt++)
                {
                    var p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (float)rnd.NextDouble()), b.max.y + 2f, Mathf.Lerp(b.min.z, b.max.z, (float)rnd.NextDouble()));
                    if (!Physics.Raycast(p, Vector3.down, out var hit, b.size.y + 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore) || hit.collider != c) continue;
                    if (Surface.Indoors(hit.point)) continue;       // under a bridge or a canopy: not the open street
                    got++;
                    gm.Player.Teleport(hit.point + Vector3.up * 0.05f, 0f);
                    // more than 30 ms between points: AudioFX merges the same clip played twice within 30 ms into the
                    // first voice (a shotgun's pellets) and logs nothing, so one frame apart a repeated random pick read
                    // as "(nothing)" (rw3b-tests1: 2 of 654 points, Graig Road and a yellow line)
                    yield return new WaitForSeconds(0.035f);
                    var feet = gm.Player.transform.position;
                    string key = Surface.StepKeyUnder(feet, out var ground, out var under);
                    // the expectation is the material drawn where the probe landed: the top-most collider under the feet.
                    // Merged kerb and road meshes overlap in places (coplanar faces), and after the physics step the
                    // probe can land on the other one (two runs: the same 2 of 654 points)
                    var top = under ? under : c;
                    var tr = top.GetComponent<Renderer>();
                    mat = tr && tr.sharedMaterial ? tr.sharedMaterial.name : "-";
                    if (tr && top is MeshCollider mc && mc.sharedMesh && tr.sharedMaterials.Length > 1 && top.Raycast(new Ray(feet + Vector3.up * 0.3f, Vector3.down), out var fh, 1.5f) && fh.triangleIndex >= 0)
                        for (int s = 0; s < mc.sharedMesh.subMeshCount && s < tr.sharedMaterials.Length; s++)
                        {
                            var sm = mc.sharedMesh.GetSubMesh(s);
                            if (fh.triangleIndex * 3 >= sm.indexStart && fh.triangleIndex * 3 < sm.indexStart + sm.indexCount) { mat = tr.sharedMaterials[s] ? tr.sharedMaterials[s].name : "-"; break; }
                        }
                    string why = Surface.LastReason;
                    AudioFX.Log.Clear();
                    AudioFX.Play2D(key, 0.7f, 1f, 0.12f);
                    string played = AudioFX.Log.Count > 0 ? AudioFX.Log[AudioFX.Log.Count - 1] : "(nothing)";
                    string old = OldKind(c);
                    points++;
                    if (old.StartsWith("Metal")) oldMetal++;
                    if (key == "step_metal") metal++;
                    byKey[key] = byKey.TryGetValue(key, out var n) ? n + 1 : 1;
                    // what the material says it should be (ground materials of the road builder)
                    string m = mat.ToLowerInvariant();
                    string want = m.Contains("asphalt") ? "step_asphalt" : m.Contains("granite") || m.Contains("pavement") || m.Contains("concrete") ? "step_concrete" : null;
                    bool ok = under && cols.Contains(under as MeshCollider) && played.StartsWith(key + "|") && (want == null || want == key);
                    if (!ok) wrong++;
                    string probe = under == c ? "" : " (probe landed on " + (under ? PathOf(under.transform) : "nothing") + ")";
                    report.Add($"{(ok ? "ok " : "BAD")} | {PathOf(c.transform)}{probe} | {mat} | old: {old} | {ground} | {key} | {played} | {why}");
                }
            }
            report.Add($"# {points} points on {cols.Count} colliders: step_metal {metal} (the old rule: metal at {oldMetal}); keys: {string.Join(", ", byKey.Select(kv => kv.Key + " " + kv.Value))}");
            Flush("rw3_footsteps_morriston.txt");
            Assert.Greater(points, 20, "too few points found on the roads");
            Assert.Greater(oldMetal, points / 2, "the old rule should have called these streets metal (the bug this test is for)");
            Assert.AreEqual(0, metal, "a Morriston street or pavement still plays the metal footsteps (Logs/rw3_footsteps_morriston.txt)");
            Assert.AreEqual(0, wrong, "a point played the wrong bank or not at all (Logs/rw3_footsteps_morriston.txt)");
            Assert.IsTrue(byKey.ContainsKey("step_asphalt") && byKey.ContainsKey("step_concrete"), "both the carriageway (asphalt) and the pavement (concrete) should be walked");
        }

        /// <summary>
        /// Every surface the map has plays its own recorded bank: the bog's boardwalk (wood), a shipping container's floor
        /// (metal), each terrain paint layer (grass, withered fen grass, dirt, leaf litter, mud, gravel, rubble, paving)
        /// by its own name, and interior floors by their material (carpet, tiles, boards) or a SurfaceTag.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Audio_Footsteps_EverySurfaceHasItsBank()
        {
            yield return LoadWorld();
            var fails = new List<string>();
            report.Add("# rework 3: each surface's footstep bank");
            // every bank exists, with real recordings
            foreach (Surface.Ground g in Enum.GetValues(typeof(Surface.Ground)))
            {
                string key = Surface.StepClip(g);
                var e = M.Find(key);
                int n = e != null ? e.clips.Count(c => c) : 0;
                report.Add($"[bank] {g} -> {key}: {n} clips");
                if (n < 3) fails.Add($"{g}: {key} has {n} clips");
            }
            // scene objects whose name says what they are
            void Probe(string label, Func<Collider, bool> pick, string want, int max = 3)
            {
                var found = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c.enabled && !c.isTrigger && pick(c)).OrderBy(c => PathOf(c.transform)).Take(max).ToList();
                if (found.Count == 0) { report.Add($"[{label}] none in this scene"); return; }
                foreach (var c in found)
                {
                    var top = new Vector3(c.bounds.center.x, c.bounds.max.y + 0.5f, c.bounds.center.z);
                    if (!c.Raycast(new Ray(top, Vector3.down), out var hit, c.bounds.size.y + 1f)) { report.Add($"[{label}] {PathOf(c.transform)}: no top"); continue; }
                    var g = Surface.GroundOf(c, hit.point);
                    string key = Surface.StepClip(g);
                    report.Add($"[{label}] {PathOf(c.transform)} -> {g} {key} ({Surface.LastReason})");
                    bool ok = want.StartsWith("!") ? key != want.Substring(1) : key == want;
                    if (!ok) fails.Add($"{label}: {PathOf(c.transform)} plays {key}, want {want}");
                }
            }
            Probe("boardwalk", c => c.name.IndexOf("boardwalk", StringComparison.OrdinalIgnoreCase) >= 0, "step_wood");
            Probe("container floor", c => c.name == "FloorCollider" && c.transform.parent && c.transform.parent.name.Contains("Container"), "step_metal", 2);
            Probe("cardboard box", c => c.name.StartsWith("Cardboard"), "!step_metal", 2);   // was metal ("car" in cardboard)
            Probe("kitchen unit", c => c.name.StartsWith("CabinetUnit"), "!step_metal", 2);   // was metal ("bin" in cabinet)
            // terrain paint: the dominant layer at a point, by the layer's own name (a test table, not the game's)
            var layerWant = new (string word, string key)[] { ("mud", "step_mud"), ("gravel", "step_gravel"), ("rubble", "step_gravel"), ("pebble", "step_gravel"), ("grass", "step_grass"), ("lawn", "step_grass"), ("fen", "step_grass"), ("dry", "step_grass"), ("dirt", "step_dirt"), ("litter", "step_dirt"), ("leaves", "step_dirt"), ("pavement", "step_concrete") };
            foreach (var t in Terrain.activeTerrains.OrderBy(t => t.name))
            {
                var d = t.terrainData;
                var tc = t.GetComponent<TerrainCollider>();
                if (!d || !tc || d.terrainLayers == null) continue;
                var seen = new HashSet<int>();
                for (int iz = 2; iz < 64; iz += 3)
                    for (int ix = 2; ix < 64; ix += 3)
                    {
                        int ax = ix * (d.alphamapWidth - 1) / 63, az = iz * (d.alphamapHeight - 1) / 63;
                        var a = d.GetAlphamaps(ax, az, 1, 1);
                        int best = 0;
                        for (int l = 1; l < a.GetLength(2); l++) if (a[0, 0, l] > a[0, 0, best]) best = l;
                        if (a[0, 0, best] < 0.7f || !seen.Add(best) || best >= d.terrainLayers.Length || !d.terrainLayers[best]) continue;
                        var p = t.transform.position + new Vector3((ax + 0.5f) / d.alphamapWidth * d.size.x, 0f, (az + 0.5f) / d.alphamapHeight * d.size.z);
                        p.y = t.SampleHeight(p) + t.transform.position.y;
                        var g = Surface.GroundOf(tc, p);
                        string key = Surface.StepClip(g), lname = d.terrainLayers[best].name.ToLowerInvariant();
                        string want = layerWant.Where(w => lname.Contains(w.word)).Select(w => w.key).FirstOrDefault();
                        report.Add($"[terrain] {t.name} layer {d.terrainLayers[best].name} -> {g} {key} ({Surface.LastReason}){(want == null ? " (no expectation)" : "")}");
                        if (want != null && want != key) fails.Add($"terrain {t.name} layer {d.terrainLayers[best].name} plays {key}, want {want}");
                    }
            }
            // interior floors by material, and a SurfaceTag
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            (string name, string material, Surface.Ground? tag, string want)[] floors =
            {
                ("LivingRoomFloor", "Floor_Carpet_Beige", null, "step_carpet"),
                ("KitchenFloor", "Kitchen_Tiles_White", null, "step_tile"),
                ("LandingFloor", "Oak_Floorboards", null, "step_wood"),
                ("WalkwayFloor", "Steel_TreadPlate", null, "step_metal"),
                ("PathFloor", "Plain", Surface.Ground.Mud, "step_mud"),
            };
            int i = 0;
            foreach (var f in floors)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = f.name;
                go.transform.position = new Vector3(5000f + i++ * 5f, 900f, 5000f);
                go.transform.localScale = new Vector3(3f, 0.2f, 3f);
                go.GetComponent<Renderer>().sharedMaterial = new Material(shader) { name = f.material };
                if (f.tag.HasValue) go.AddComponent<SurfaceTag>().ground = f.tag.Value;
                yield return new WaitForFixedUpdate();
                string key = Surface.StepKeyUnder(go.transform.position + Vector3.up * 0.1f, out var g, out var under);
                report.Add($"[floor] {f.name} ({f.material}{(f.tag.HasValue ? ", tag " + f.tag.Value : "")}) -> {g} {key} ({Surface.LastReason})");
                if (key != f.want) fails.Add($"{f.name}: {key}, want {f.want}");
                UnityEngine.Object.Destroy(go);
            }
            Flush("rw3_footsteps_surfaces.txt");
            CollectionAssert.IsEmpty(fails, string.Join("\n", fails));
        }

        // ================================================================== items 15 and 19: zombie voices
        /// <summary>
        /// Every zombie the library can spawn speaks every vocal (idle, alert, chase, attack, pain, death, the runner's
        /// shriek) through Zombie.ZombieVoice, the path the game uses; the key it played must be a female bank for a
        /// female body (the Mixamo "Zombiegirl" walkers and runner) and never a female bank for a male one. Before the
        /// fix the bank was chosen by type alone and every female walker spoke the common male bank.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Audio_ZombieVoice_BankMatchesBodySex()
        {
            yield return LoadWorld();
            var lib = gm.zombieLibrary;
            Assert.IsNotNull(lib, "zombie library missing");
            var prefabs = new List<GameObject>();
            foreach (var l in new[] { lib.walkers, lib.runners, lib.brutes, lib.soldiers, lib.police, lib.firefighters, lib.crawlers, lib.blind, lib.giants, lib.hounds })
                if (l != null) prefabs.AddRange(l.Where(p => p));
            var voice = typeof(Zombie).GetMethod("ZombieVoice", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(voice, "Zombie.ZombieVoice not found");
            var clips = new[] { "zombie_idle", "zombie_alert", "zombie_chase", "zombie_attack", "zombie_hurt", "zombie_die", "zombie_screech" };
            var fails = new List<string>();
            int females = 0, spoken = 0;
            var at = gm.firstSpawn ? gm.firstSpawn.position + Vector3.forward * 3f : Vector3.zero;
            report.Add("# rework 3: each zombie prefab's body and the banks it spoke");
            foreach (var prefab in prefabs.Distinct().OrderBy(p => p.name))
            {
                var go = UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
                var z = go.GetComponent<Zombie>();
                yield return null;
                // the body's sex from the model itself: the Mixamo character under the prefab
                bool girl = go.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Zombiegirl");
                var want = z.variant == ZombieVariant.Hound ? ZombieAudio.Sex.Animal : girl ? ZombieAudio.Sex.Female : z.variant == ZombieVariant.Blind ? ZombieAudio.Sex.Neutral : ZombieAudio.Sex.Male;
                if (want == ZombieAudio.Sex.Female) females++;
                var keys = new List<string>();
                foreach (var c in clips)
                {
                    AudioFX.Log.Clear();
                    yield return new WaitForSeconds(0.05f);    // AudioFX lifts a clip played twice within 30 ms instead of starting it
                    AudioFX.Log.Clear();
                    voice.Invoke(z, new object[] { c, 0.5f });
                    string key = z.LastVoiceKey;
                    string played = AudioFX.Log.Count > 0 ? AudioFX.Log[0] : "(nothing)";
                    keys.Add($"{c}->{played}");
                    spoken++;
                    var got = ZombieAudio.SexOfKey(key);
                    bool ok = want == ZombieAudio.Sex.Female ? got == ZombieAudio.Sex.Female : got != ZombieAudio.Sex.Female;
                    if (!played.StartsWith(key + "|")) ok = false;
                    if (!ok) fails.Add($"{prefab.name} ({want}) {c}: {key} ({got}), played {played}");
                }
                report.Add($"{prefab.name} | {z.variant} | body {want} (code: {ZombieAudio.SexOf(z)}) | {string.Join(" ; ", keys)}");
                UnityEngine.Object.Destroy(go);
                yield return null;
            }
            report.Add($"# {prefabs.Count} prefabs, {females} female bodies, {spoken} vocals, {fails.Count} wrong");
            Flush("rw3_zombie_voice_sex.txt");
            Assert.GreaterOrEqual(females, 4, "the roster has four Zombiegirl bodies (walkers 1-3, runner 9)");
            CollectionAssert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>
        /// No healthy person's scream in a zombie voice bank. A healthy scream or shout is a clean periodic tone; a
        /// zombie's voice is rough (rasp, gurgle, fry). Measured per clip: the median over its loud 40 ms frames of the
        /// best normalised autocorrelation at a pitch lag of 1.25-12.5 ms, as a harmonics-to-noise ratio (Tools/Audio/
        /// hnr.js is the offline twin). Zombie performances measure -7..+2 dB; the clips the owner heard as "healthy
        /// people" measured 3-17 dB (runner screams, the men's "screech", the brute's shout, the blind's woman scream).
        /// </summary>
        [Test]
        public void Audio_ZombieVoices_NoHealthyHumanScreams()
        {
            var fails = new List<string>();
            int n = 0;
            report.Add("# rework 3: harmonics-to-noise ratio of every zombie voice clip (limit 3 dB per clip, bank median 1 dB)");
            foreach (var e in M.entries.Where(e => e.bus == SoundManifest.Bus.ZombieVocals && !e.key.StartsWith("horde") && !e.key.StartsWith("hound_")).OrderBy(e => e.key))
            {
                var vals = new List<float>();
                foreach (var info in e.info)
                {
                    if (string.IsNullOrEmpty(info.file)) continue;
                    float h = Hnr(Path.Combine(ProjectRoot, info.file));
                    vals.Add(h);
                    n++;
                    if (h > 3f) fails.Add($"{e.key}/{Path.GetFileName(info.file)}: HNR {h:0.0} dB (a clean, healthy voice)");
                }
                if (vals.Count == 0) continue;
                vals.Sort();
                float med = vals[vals.Count / 2];
                report.Add($"{e.key}: median {med:0.0} dB, max {vals.Max():0.0} dB, {vals.Count} clips");
                if (med > 1f) fails.Add($"{e.key}: median HNR {med:0.0} dB");
            }
            report.Add($"# {n} clips, {fails.Count} failures");
            Flush("rw3_zombie_voice_hnr.txt");
            Assert.Greater(n, 60, "too few zombie voice clips measured");
            CollectionAssert.IsEmpty(fails, string.Join("\n", fails));
        }

        static float Hnr(string path)
        {
            var x48 = ReadMono(path, out int rate);
            int dec = Mathf.Max(1, rate / 16000);
            int sr = rate / dec;
            var x = new float[x48.Length / dec];
            for (int i = 0; i < x.Length; i++) { float s = 0; for (int k = 0; k < dec; k++) s += x48[i * dec + k]; x[i] = s / dec; }
            // 70 Hz high-pass (2nd order, twice), as the offline twin
            for (int pass = 0; pass < 2; pass++)
            {
                double w = 2 * Math.PI * 70 / sr, al = Math.Sin(w) / (2 * 0.7071), c = Math.Cos(w), a0 = 1 + al;
                double b0 = (1 + c) / 2 / a0, b1 = -(1 + c) / a0, b2 = (1 + c) / 2 / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0;
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (int i = 0; i < x.Length; i++) { double v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; x[i] = (float)v; }
            }
            int W = (int)(0.04 * sr), H = (int)(0.01 * sr), lo = (int)Math.Round(0.00125 * sr), hi = (int)Math.Round(0.0125 * sr);
            var energies = new List<(int s, double e)>();
            for (int s = 0; s + W + hi < x.Length; s += H) { double e = 0; for (int i = 0; i < W; i++) e += x[s + i] * x[s + i]; energies.Add((s, e)); }
            if (energies.Count == 0) return float.NaN;
            double emax = energies.Max(f => f.e);
            var rs = new List<double>();
            foreach (var (s, e) in energies)
            {
                if (e < emax * 0.01) continue;
                double best = 0;
                for (int lag = lo; lag <= hi; lag++)
                {
                    double cc = 0, e1 = 0, e2 = 0;
                    for (int i = 0; i < W; i++) { double a = x[s + i], d = x[s + i + lag]; cc += a * d; e1 += a * a; e2 += d * d; }
                    double r = cc / Math.Sqrt(e1 * e2 + 1e-12);
                    if (r > best) best = r;
                }
                rs.Add(Math.Min(best, 0.999));
            }
            rs.Sort();
            double rm = rs[rs.Count / 2];
            return (float)(10 * Math.Log10(rm / (1 - rm)));
        }

        // ================================================================== item 20: the player's own shot
        /// <summary>
        /// Every gun fires once in the open; the layers it played are read from the play log and the sources that play
        /// them, and the shot is rendered from the same WAV files at the same volumes. A first-person shot is all 2D and
        /// dry, carries its own low end (at least 18% of its first 150 ms below 150 Hz; rework 2: 3-12%, now 23-38% by
        /// Tools/Audio/gun_mix.js over every take), and its environment tail is a near-field one holding at least 12 dB
        /// less energy than the dry shot (rework 2's distant tails: 6-15 dB less outdoors; now 14-20).
        /// </summary>
        [UnityTest]
        public IEnumerator Audio_PlayerShot_IsCloseAndPunchy()
        {
            var head = new Vector3(0f, 500f, 0f);      // open air: no roof, no walls
            var fails = new List<string>();
            report.Add("# rework 3: the player's own shot, outdoors (rendered from the clips at the volumes the sources had)");
            var guns = new[] { WeaponModelKind.PumpShotgun, WeaponModelKind.Deagle, WeaponModelKind.Revolver, WeaponModelKind.AK47, WeaponModelKind.Glock, WeaponModelKind.Uzi };
            foreach (var k in guns)
            {
                var w = ScriptableObject.CreateInstance<WeaponDefinition>();
                w.model = k;
                w.weaponClass = k == WeaponModelKind.Uzi ? WeaponClass.SMG : k == WeaponModelKind.AK47 ? WeaponClass.Rifle : k == WeaponModelKind.PumpShotgun ? WeaponClass.Shotgun : WeaponClass.Pistol;
                w.id = k.ToString().ToLowerInvariant();
                string ctx = AudioFX.ContextOf(w);
                yield return new WaitForSeconds(0.4f);     // a single shot, not a streak
                AudioFX.Log.Clear();
                GunSound.Fire(w, false, head);
                yield return new WaitForSeconds(0.06f);     // the delayed mechanism
                var sources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Where(s => s.isPlaying && s.clip).ToList();
                var layers = new List<(string key, AudioClip clip, AudioSource src)>();
                foreach (var line in AudioFX.Log)
                {
                    var parts = line.Split('|');
                    var src = sources.Where(s => s.clip.name == parts[1]).OrderBy(s => s.time).FirstOrDefault();
                    if (src) layers.Add((parts[0], src.clip, src));
                    else fails.Add($"{k}: {line} has no playing source");
                }
                foreach (var l in layers)
                {
                    if (l.src.spatialBlend > 0.01f) fails.Add($"{k}: {l.key} is 3D (spatialBlend {l.src.spatialBlend:0.00})");
                    if (l.src.reverbZoneMix > 0.01f) fails.Add($"{k}: {l.key} takes the room reverb");
                }
                if (!layers.Any(l => l.key == "shot_" + ctx)) fails.Add($"{k}: no report");
                if (!layers.Any(l => l.key == "punch_" + ctx)) fails.Add($"{k}: no low-end layer");
                var tail = layers.FirstOrDefault(l => l.key == "tail_out_" + ctx);
                if (!tail.clip) { fails.Add($"{k}: no outdoor tail"); continue; }
                // render: every layer's file at its source's volume, placed by how long it has played
                var mix = new double[48000 * 2];
                var dry = new double[mix.Length];
                float now = layers.Max(l => l.src.time);
                foreach (var l in layers)
                {
                    var e = M.Find(l.key);
                    int idx = e.clips.IndexOf(l.clip);
                    if (idx < 0 || idx >= e.info.Count) { fails.Add($"{k}: {l.key} clip {l.clip.name} not in the manifest"); continue; }
                    var x = ReadMono(Path.Combine(ProjectRoot, e.info[idx].file), out _);
                    int offset = Mathf.Max(0, Mathf.RoundToInt((now - l.src.time) * 48000));
                    // the tail files start 80-100 ms after their shot: that is where they sit in time
                    if (l.key.StartsWith("tail_")) offset = Mathf.RoundToInt(0.09f * 48000);
                    for (int i = 0; i < x.Length && offset + i < mix.Length; i++)
                    {
                        mix[offset + i] += x[i] * l.src.volume;
                        if (!l.key.StartsWith("tail_")) dry[offset + i] += x[i] * l.src.volume;
                    }
                }
                double Late(double[] y) { double s = 0; for (int i = (int)(0.06 * 48000); i < (int)(1.5 * 48000); i++) s += y[i] * y[i]; return s; }
                double tailAdds = 10 * Math.Log10(Late(mix) / Math.Max(Late(dry), 1e-12));
                double et = 0, ed = 0;
                for (int i = 0; i < mix.Length; i++) { double tv = mix[i] - dry[i]; et += tv * tv; ed += dry[i] * dry[i]; }
                double tailVsDry = 10 * Math.Log10(Math.Max(et, 1e-12) / Math.Max(ed, 1e-12));
                // the low end of the first 150 ms (4th-order 150 Hz low-pass)
                int n150 = (int)(0.15 * 48000);
                var lowp = new double[n150];
                Array.Copy(mix, lowp, n150);
                for (int pass = 0; pass < 2; pass++)
                {
                    double ww = 2 * Math.PI * 150 / 48000, al = Math.Sin(ww) / (2 * 0.7071), c = Math.Cos(ww), a0 = 1 + al;
                    double b0 = (1 - c) / 2 / a0, b1 = (1 - c) / a0, b2 = (1 - c) / 2 / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0;
                    double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                    for (int i = 0; i < n150; i++) { double v = b0 * lowp[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = lowp[i]; y2 = y1; y1 = v; lowp[i] = v; }
                }
                double el = 0, ea = 0, pk = 0;
                for (int i = 0; i < n150; i++) { el += lowp[i] * lowp[i]; ea += mix[i] * mix[i]; }
                for (int i = 0; i < mix.Length; i++) pk = Math.Max(pk, Math.Abs(mix[i]));
                double lowShare = 100 * el / Math.Max(ea, 1e-12);
                var te = M.Find(tail.key);
                string tailFile = te.info[te.clips.IndexOf(tail.clip)].file;
                report.Add($"{k}: layers {string.Join(", ", layers.Select(l => $"{l.key} {l.clip.name} vol {l.src.volume:0.00}"))}; peak {20 * Math.Log10(pk):0.0} dBFS; low end {lowShare:0.0}% of the first 150 ms; the tail adds {tailAdds:0.0} dB after 60 ms and holds {tailVsDry:0.0} dB against the dry shot ({Path.GetFileName(tailFile)})");
                if (!tailFile.Contains("tail_out_near")) fails.Add($"{k}: outdoor tail {tailFile} is not a near-field tail");
                if (tailVsDry > -12) fails.Add($"{k}: the tail holds {tailVsDry:0.0} dB against the dry shot (want -12 or less: a far-away shot under the shot)");
                if (lowShare < 18) fails.Add($"{k}: low end {lowShare:0.0}% of the first 150 ms (want 18% or more)");
                if (!layers.Any(l => l.key == "punch_" + ctx && l.clip.name.EndsWith(layers.First(r => r.key == "shot_" + ctx).clip.name.Substring(layers.First(r => r.key == "shot_" + ctx).clip.name.LastIndexOf('_')))))
                    fails.Add($"{k}: the low end is not the report's own take");
                UnityEngine.Object.DestroyImmediate(w);
            }
            Flush("rw3_player_shot.txt");
            CollectionAssert.IsEmpty(fails, string.Join("\n", fails));
        }

        // ------------------------------------------------------------------ WAV
        static float[] ReadMono(string path, out int rate)
        {
            var b = File.ReadAllBytes(path);
            rate = 48000; int channels = 1;
            if (b.Length < 44 || b[0] != 'R' || b[8] != 'W') throw new InvalidDataException(path + " is not a WAV");
            int pos = 12, bits = 16, fmt = 1, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int len = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { fmt = BitConverter.ToInt16(b, pos + 8); channels = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            int bytes = bits / 8, frames = dataLen / (bytes * channels);
            var x = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float s = 0;
                for (int c = 0; c < channels; c++)
                {
                    int o = dataPos + (f * channels + c) * bytes;
                    s += bits == 16 ? BitConverter.ToInt16(b, o) / 32768f : bits == 24 ? ((b[o] | (b[o + 1] << 8) | (b[o + 2] << 16)) << 8 >> 8) / 8388608f : fmt == 3 ? BitConverter.ToSingle(b, o) : BitConverter.ToInt32(b, o) / 2147483648f;
                }
                x[f] = s / channels;
            }
            return x;
        }
    }
}
