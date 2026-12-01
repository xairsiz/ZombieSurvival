using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// Rework 2 audio (AUD003, AUD004; eighth playtest items 2, 10, 11, 18, 19): no synthesized sound anywhere, every
    /// key the code plays resolves to real recordings with a source and a licence, each gun plays only its own
    /// recordings, the clips sit in their loudness ranges (measured from the files, BS.1770), nothing on the "zombie
    /// hits the player" path rings like a bell, and the engine ladder crossfades with constant power. These tests need
    /// no scene, so they run in seconds; they write their measurements to Logs/audio_report.txt.
    /// </summary>
    public class AudioTests
    {
        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string ScriptsDir => Path.Combine(Application.dataPath, "_Project", "Scripts");
        static string EditorDir => Path.Combine(Application.dataPath, "_Project", "Editor");
        static readonly List<string> report = new List<string>();

        static SoundManifest M
        {
            get
            {
                var fx = AudioFX.Ensure();
                Assert.IsNotNull(fx.Manifest, "Resources/SoundManifest is missing (Zombie Survival > Import Sounds)");
                return fx.Manifest;
            }
        }

        static void Flush()
        {
            if (report.Count == 0) return;
            Directory.CreateDirectory(Path.Combine(ProjectRoot, "Logs"));
            File.AppendAllLines(Path.Combine(ProjectRoot, "Logs", "audio_report.txt"), report);
            report.Clear();
        }

        // ------------------------------------------------------------------ no synthesis (R14, AUD1)
        [Test]
        public void Audio_NoSynthesizedSoundInCode()
        {
            var bad = new List<string>();
            foreach (var dir in new[] { ScriptsDir, EditorDir })
                foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    string text = File.ReadAllText(f);
                    foreach (var token in new[] { "AudioClip.Create", "OnAudioFilterRead", "PCMReaderCallback" })
                        if (text.Contains(token)) bad.Add($"{Path.GetFileName(f)}: {token}");
                }
            foreach (var gone in new[] { "ProceduralAudio.cs", "VehicleEngineSynth.cs", "SoundBank.cs" })
                Assert.IsFalse(Directory.GetFiles(ScriptsDir, gone, SearchOption.AllDirectories).Any(), gone + " should be gone");
            CollectionAssert.IsEmpty(bad, "audio generators in code: " + string.Join("; ", bad));
        }

        // ------------------------------------------------------------------ every key resolves (R14, R15)
        /// <summary>Every sound key the code can ask for: literals passed to AudioFX, the reload plans, the surface,
        /// container and crescendo names, and the keys GunSound, ZombieAudio and VehicleAudio build.</summary>
        static HashSet<string> KeysInCode()
        {
            var keys = new HashSet<string>();
            var patterns = new[]
            {
                new Regex(@"AudioFX\.(?:Play|Play2D|PlayVariant)\(\s*""([a-z0-9_@]+)"""),
                new Regex(@"Resolve\(\s*""([a-z0-9_]+)"""),
                new Regex(@"MakeLoop\([^""\)]*""([a-z0-9_]+)"""),
                new Regex(@"""(rl_[a-z_]+)"""),
                new Regex(@"return (?:open \? )?""((?:step|impact|open|close)_[a-z]+|search)"""),
                new Regex(@": ""((?:close|open)_[a-z]+)"""),
                new Regex(@"(?:klaxonClip|motorClip) = ""([a-z_]+)"""),
                new Regex(@"""(car_[a-z_]+|crescendo_[a-z_]+|chapel_[a-z_]+|stinger_[a-z_]+|bed_[a-z_]+|spot_[a-z_]+|player_[a-z_]+|heartbeat_[a-z]+|zombie_[a-z_]+)"""),
            };
            foreach (var f in Directory.GetFiles(ScriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                // the world and building audits match object and material NAMES ("car_park", "car_paint"), which the
                // car_ pattern below would read as sound keys (rework 3 integration, 2026-12-01)
                string file = Path.GetFileName(f);
                if (file == "MapAudit.cs" || file == "BuildingAudit.cs") continue;
                string text = File.ReadAllText(f);
                foreach (var p in patterns)
                    foreach (Match m in p.Matches(text)) keys.Add(m.Groups[1].Value);
            }
            // keys built from parts
            foreach (var ctx in new[] { "pistol", "deagle", "revolver", "smg", "rifle", "shotgun" })
            {
                keys.Add("shot_" + ctx); keys.Add("tail_out_" + ctx); keys.Add("tail_in_" + ctx);
                if (ctx != "shotgun") keys.Add("mech_" + ctx);
            }
            keys.Add("shot_suppressed");
            foreach (var s in new[] { "concrete", "wood", "dirt", "metal" }) { keys.Add("casing_" + s); keys.Add("hull_" + s == "hull_metal" ? "hull_concrete" : "hull_" + s); }
            foreach (var s in new[] { "car_impact_light", "car_impact_medium", "car_impact_heavy", "car_glass_break", "e39_stop", "w212_stop",
                                      "tyre_roll_asphalt", "tyre_roll_gravel", "tyre_skid_asphalt", "tyre_skid_gravel", "wind_car", "suspension_bump",
                                      "hitmarker", "hitmarker_head", "hitmarker_kill", "swing", "punch", "slash", "hit_flesh", "melee_wood", "melee_metal" })
                keys.Add(s);
            // keys not meant to be played directly by name (the zombie_ prefix catches field names like zombie_hurt too)
            // rework 3: "zombie_f" and "runner_f" in ZombieAudio are bank prefixes (zombie_f_idle...), not keys
            keys.RemoveWhere(k => k.EndsWith("_") || k == "zombie_" || k == "zombie_f" || k == "runner_f" || k.Contains("@"));
            return keys;
        }

        [Test]
        public void Audio_EveryKeyResolvesToRealRecordings()
        {
            var keys = KeysInCode();
            // the zombies' sound events (ZombieSounds.Play("zombie_thump_car", ...)) are event names that its table maps
            // to manifest keys: check what they play, not their names (integration, 2026-12-01)
            keys = new HashSet<string>(keys.Select(ZombieSounds.Key));
            foreach (var kv in ZombieSounds.Table) keys.Add(kv.Value);
            foreach (ZombieVariant v in Enum.GetValues(typeof(ZombieVariant)))
                foreach (var c in new[] { "zombie_idle", "zombie_attack", "zombie_hurt", "zombie_die" })
                    keys.Add(ZombieAudio.VoiceKey(c, v, out _));
            var missing = new List<string>();
            foreach (var k in keys.OrderBy(x => x))
            {
                var e = M.Find(k);
                if (e == null || (e.clips.Count == 0 && e.layers.Count == 0)) { missing.Add(k); continue; }
                foreach (var c in e.clips) Assert.IsNotNull(c, $"{k}: a null clip in the manifest");
                foreach (var l in e.layers) Assert.IsNotNull(M.Find(l.key), $"{k}: layer {l.key} has no entry");
            }
            report.Add($"[keys] {keys.Count} keys referenced by code, {M.entries.Count} in the manifest, {M.entries.Sum(e => e.clips.Count)} clip slots");
            Flush();
            CollectionAssert.IsEmpty(missing, "keys with no recording: " + string.Join(", ", missing));

            // every clip names what was recorded, where it came from and its licence; Freesound clips are flagged previews
            var allowed = new[] { "CC0 1.0", "CC BY 3.0", "CC BY 4.0", "Sonniss GDC licence (royalty-free, commercial use, no attribution)" };
            int previews = 0, sonniss = 0;
            foreach (var e in M.entries)
            {
                Assert.AreEqual(e.clips.Count, e.info.Count, e.key + ": clip info out of step");
                for (int i = 0; i < e.info.Count; i++)
                {
                    var info = e.info[i];
                    Assert.IsFalse(string.IsNullOrEmpty(info.subject), $"{e.key}/{e.clips[i].name}: no subject");
                    Assert.IsFalse(string.IsNullOrEmpty(info.source), $"{e.key}/{e.clips[i].name}: no source");
                    Assert.Contains(info.licence, allowed, $"{e.key}/{e.clips[i].name}: licence '{info.licence}'");
                    if (info.source.Contains("freesound.org")) { Assert.IsTrue(info.preview, $"{e.key}/{e.clips[i].name}: a Freesound preview must carry the preview flag"); previews++; }
                    if (info.licence.StartsWith("Sonniss")) sonniss++;
                    // only rework 2 clips (and the kept title music): no pre-rework weapon, punch, hit or engine clip
                    if (e.key != "music_menu")
                        StringAssert.StartsWith("Assets/_Project/Audio/Rework2/", info.file, $"{e.key}: {e.clips[i].name} is not a rework 2 recording");
                }
            }
            report.Add($"[sources] {sonniss} clip slots from Sonniss originals, {previews} from Freesound previews (flagged)");
            Flush();
        }

        // ------------------------------------------------------------------ guns (AUD5; eighth playtest item 2)
        static WeaponDefinition Gun(WeaponModelKind k)
        {
            var w = ScriptableObject.CreateInstance<WeaponDefinition>();
            w.model = k;
            w.weaponClass = k == WeaponModelKind.Uzi ? WeaponClass.SMG : k == WeaponModelKind.AK47 ? WeaponClass.Rifle : k == WeaponModelKind.PumpShotgun ? WeaponClass.Shotgun : WeaponClass.Pistol;
            w.id = k.ToString().ToLowerInvariant();
            return w;
        }

        static readonly WeaponModelKind[] Firearms = { WeaponModelKind.Glock, WeaponModelKind.Deagle, WeaponModelKind.Revolver, WeaponModelKind.Uzi, WeaponModelKind.AK47, WeaponModelKind.PumpShotgun };

        [UnityTest]
        public IEnumerator Audio_EveryGunPlaysOnlyItsOwnRecordings()
        {
            var head = new Vector3(0f, 500f, 0f);      // open air: no roof, no walls
            var owners = new Dictionary<AudioClip, string>();
            foreach (var e in M.entries) foreach (var c in e.clips) if (c && !owners.ContainsKey(c)) owners[c] = e.key;
            int missingBefore = AudioFX.Missing;
            foreach (var k in Firearms)
            {
                var w = Gun(k);
                string ctx = AudioFX.ContextOf(w);
                // rework 3: + the report's own low end (punch_), cut from that gun's recordings
                var allowed = new HashSet<string> { "shot_" + ctx, "punch_" + ctx, "mech_" + ctx, "tail_out_" + ctx, "tail_in_" + ctx, "shot_suppressed" };
                var allowedClips = new HashSet<AudioClip>();
                foreach (var key in allowed) { var e = M.Find(key); if (e != null) foreach (var c in e.clips) allowedClips.Add(c); }
                AudioFX.Log.Clear();
                for (int i = 0; i < 12; i++) { GunSound.Fire(w, i % 4 == 3, head); yield return null; }
                yield return new WaitForSeconds(0.15f);   // the delayed mechanism layer
                Assert.Greater(AudioFX.Log.Count, 12, $"{k}: too few sounds logged");
                foreach (var line in AudioFX.Log)
                {
                    var parts = line.Split('|');
                    Assert.IsTrue(allowed.Contains(parts[0]), $"{k} played '{parts[0]}', not one of its own keys");
                    var e = M.Find(parts[0]);
                    Assert.IsTrue(e.clips.Any(c => c.name == parts[1]), $"{k}: clip {parts[1]} is not in {parts[0]}");
                }
                Assert.IsTrue(AudioFX.Log.Any(l => l.StartsWith("shot_" + ctx + "|")), $"{k}: no report played");
                Assert.IsTrue(AudioFX.Log.Any(l => l.StartsWith("tail_out_" + ctx + "|")), $"{k}: no outdoor tail played");
                UnityEngine.Object.DestroyImmediate(w);
            }
            Assert.AreEqual(missingBefore, AudioFX.Missing, "a key was asked for that has no recording");

            // the loudness order (AUD5: 400 ms short-term vs the pump) holds within 1.5 dB, measured from the files
            var order = new (string key, float db)[] { ("shot_shotgun", 0f), ("shot_deagle", -0.5f), ("shot_revolver", -1.5f), ("shot_rifle", -2.5f), ("shot_pistol", -4f), ("shot_smg", -5f) };
            float pump = float.NaN;
            foreach (var (key, db) in order)
            {
                var e = M.Find(key);
                var ms = e.info.Select(i => Wav.Measure(Path.Combine(ProjectRoot, i.file))).ToList();
                float mmax = (float)ms.Average(m => m.mmax) + 20f * Mathf.Log10(e.volume);
                float cent = (float)ms.Average(m => m.centroid), peak = (float)ms.Max(m => m.peak), crest = (float)ms.Average(m => m.crest);
                if (float.IsNaN(pump)) pump = mmax;
                report.Add($"[gun] {key}: {e.clips.Count} takes, 400 ms loudness {mmax:0.0} LUFS ({mmax - pump:+0.0;-0.0} dB vs pump, target {db:0.0}), peak {peak:0.0} dBFS, crest {crest:0.0} dB, centroid {cent:0} Hz, gain {20f * Mathf.Log10(e.volume):0.0} dB");
            }
            Flush();
            pump = float.NaN;
            foreach (var (key, db) in order)
            {
                var e = M.Find(key);
                float mmax = (float)e.info.Average(i => Wav.Measure(Path.Combine(ProjectRoot, i.file)).mmax) + 20f * Mathf.Log10(e.volume);
                if (float.IsNaN(pump)) pump = mmax;
                Assert.AreEqual(db, mmax - pump, 1.5f, $"{key}: loudness against the pump");
            }
        }

        // ------------------------------------------------------------------ loudness by family (R17)
        [Test]
        public void Audio_ClipLoudnessInFamilyRanges()
        {
            var fails = new List<string>();
            int n = 0;
            var seen = new HashSet<string>();
            foreach (var e in M.entries)
                foreach (var info in e.info)
                {
                    if (string.IsNullOrEmpty(info.file) || !info.file.EndsWith(".wav") || !seen.Add(info.file)) continue;
                    var m = Wav.Measure(Path.Combine(ProjectRoot, info.file));
                    n++;
                    string fam = Family(e);
                    string why = Check(fam, m);
                    report.Add($"[clip] {e.key}\t{Path.GetFileName(info.file)}\t{fam}\t{m.seconds:0.00}s\tpeak {m.peak:0.0}\tMmax {m.mmax:0.0}\tI {m.integrated:0.0}\tcrest {m.crest:0.0}\tcentroid {m.centroid:0}");
                    if (why != null) fails.Add($"{e.key}/{Path.GetFileName(info.file)}: {why}");
                }
            report.Add($"[loudness] {n} clips measured, {fails.Count} outside their family range");
            Flush();
            Assert.Greater(n, 300, "too few clips measured");
            CollectionAssert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>The level family of a key (process.js targets): gun, tail, bed, engine, voice, step, ui, music, spot, hit.</summary>
        static string Family(SoundManifest.Entry e)
        {
            if (e.key.StartsWith("shot_")) return "gun";
            if (e.key.StartsWith("tail_")) return "tail";
            if (e.bus == SoundManifest.Bus.AmbienceBeds) return "bed";
            if (e.bus == SoundManifest.Bus.Music) return "music";
            if (e.key.StartsWith("e39_") || e.key.StartsWith("w212_") || e.key.StartsWith("tyre_") || e.key == "wind_car" || e.key == "pump_engine" || e.key == "car_scrape") return "engine";
            if (e.bus == SoundManifest.Bus.ZombieVocals || e.bus == SoundManifest.Bus.PlayerVoice) return "voice";
            if (e.key.StartsWith("step") || e.key == "zombie_step") return "step";
            if (e.bus == SoundManifest.Bus.UI) return "ui";
            if (e.bus == SoundManifest.Bus.AmbienceSpots) return "spot";
            return "hit";
        }

        /// <summary>Ranges: each family's level target from the processing (process.js) with room for recordings whose
        /// peak capped the gain. Null when inside.</summary>
        static string Check(string fam, Wav.Result m)
        {
            if (m.peak > -0.4f) return $"peak {m.peak:0.0} dBFS (over -0.5)";
            switch (fam)
            {
                case "gun": return m.peak < -2f ? $"report peak {m.peak:0.0} (want -1)" : null;
                case "tail": return m.peak > -8f ? $"tail peak {m.peak:0.0} (want under -8, below the report)" : null;
                case "bed": return m.integrated < -38f || m.integrated > -20f ? $"bed {m.integrated:0.0} LUFS (want -24, -38..-20)" : null;
                case "engine": return m.integrated < -30f || m.integrated > -14f ? $"loop {m.integrated:0.0} LUFS (want -18, -30..-14)" : null;
                case "music": return m.mmax < -28f || m.mmax > -10f ? $"music Mmax {m.mmax:0.0} (want -16)" : null;
                case "voice": return m.mmax < -28f || m.mmax > -10f ? $"voice Mmax {m.mmax:0.0} (want -16)" : null;
                case "step": return m.mmax < -34f || m.mmax > -14f ? $"step Mmax {m.mmax:0.0} (want -20)" : null;
                case "ui": return m.mmax < -36f || m.mmax > -16f ? $"ui Mmax {m.mmax:0.0} (want -22)" : null;
                case "spot": return m.mmax < -34f || m.mmax > -12f ? $"spot Mmax {m.mmax:0.0} (want -20)" : null;
                default: return m.mmax < -34f || m.mmax > -10f ? $"Mmax {m.mmax:0.0} (want -16 to -18)" : null;
            }
        }

        // ------------------------------------------------------------------ the bell (X20; eighth playtest item 18)
        [Test]
        public void Audio_ZombieHitOnPlayer_HasNoBellRing()
        {
            // every clip the incoming-damage path can play, except the pain voice (a voice is tonal by nature): flesh,
            // cloth and bone may not ring 100 ms (X20); zombie fists on a car's sheet metal may ring up to 400 ms
            // (AUD7: "metal on metal may ring <= 400 ms")
            var keys = new[] { ("hurt", 100f), ("zhit_attack", 100f), ("zombie_grab", 100f), ("zombie_bite", 100f), ("punch", 100f), ("hit_flesh", 100f), ("punch_wet", 100f), ("punch_bone", 100f), ("bullet_flesh", 100f), ("car_body_thump", 400f) };
            var fails = new List<string>();
            foreach (var (k, limit) in keys)
            {
                var e = M.Find(k);
                Assert.IsNotNull(e, k);
                foreach (var info in e.info)
                {
                    var r = Wav.Ring(Path.Combine(ProjectRoot, info.file));
                    report.Add($"[ring] {k}\t{Path.GetFileName(info.file)}\tlongest line {r.longestLineMs:0} ms at {r.lineHz:0} Hz\ttail {r.tail40:0.00} s");
                    if (r.longestLineMs >= limit) fails.Add($"{k}/{Path.GetFileName(info.file)}: a tonal line for {r.longestLineMs:0} ms at {r.lineHz:0} Hz (limit {limit:0})");
                }
            }
            Flush();
            // the old culprits are gone: the synthesized hit-marker "ding" and the arcade voice effects
            foreach (var e in M.entries)
                foreach (var c in e.clips)
                    Assert.IsFalse(c.name.StartsWith("humanYell") || c.name.Contains("Ding") || c.name.StartsWith("hitmarker"), $"{e.key}: {c.name} is an old clip");
            CollectionAssert.IsEmpty(fails, string.Join("\n", fails));
        }

        [UnityTest]
        public IEnumerator Audio_PlayerHurt_PlaysBodyClothAndPainOnly()
        {
            var go = new GameObject("TestPlayerStats");
            var stats = go.AddComponent<PlayerStats>();
            yield return null;
            AudioFX.Log.Clear();
            for (int i = 0; i < 8; i++)
            {
                AudioFX.PlayVariant("zhit_attack", go.transform.position + Vector3.up, 0.8f);   // what a zombie's claw plays
                stats.TakeDamage(5f, go.transform.position + Vector3.forward, 0f);
                yield return new WaitForSeconds(0.12f);
            }
            var keys = AudioFX.Log.Select(l => l.Split('|')[0]).ToList();
            report.Add("[hurt] " + string.Join(", ", keys.GroupBy(k => k).Select(g => g.Key + " x" + g.Count())));
            Flush();
            var allowed = new HashSet<string> { "hurt", "player_pain", "zhit_attack" };
            CollectionAssert.IsEmpty(keys.Where(k => !allowed.Contains(k)).ToList(), "the hurt path played something else");
            Assert.IsTrue(keys.Contains("hurt") && keys.Contains("zhit_attack"), "the body hit and the cloth layer should both play");
            UnityEngine.Object.Destroy(go);
        }

        // ------------------------------------------------------------------ engines (AUD8; eighth playtest item 11)
        [UnityTest]
        public IEnumerator VehicleAudio_LadderCrossfadesWithConstantPower()
        {
            foreach (var cls in new[] { "e39", "w212" })
            {
                int on = M.entries.Count(e => e.key.StartsWith(cls + "_on_") && e.clips.Count > 0);
                Assert.GreaterOrEqual(on, 2, cls + ": too few on-load loops");
                Assert.IsNotNull(M.Find(cls + "_idle"), cls + ": no idle loop");
                var go = new GameObject("TestEngine_" + cls);
                var va = go.AddComponent<VehicleAudio>();
                typeof(VehicleAudio).GetField("cls", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(va, cls);
                va.EngineOn();
                yield return null;
                float top = cls == "e39" ? 6300f : 4500f;
                float minP = 9f, maxP = 0f, worstPitch = 1f;
                var steps = new List<string>();
                for (float r = 750f; r <= top; r *= 1.06f)
                {
                    for (int i = 0; i < 12; i++) va.Tick(r, 1f, false, 0.05f);
                    minP = Mathf.Min(minP, va.LadderPower); maxP = Mathf.Max(maxP, va.LadderPower);
                    worstPitch = Mathf.Max(worstPitch, va.LastPitchMax, 1f / Mathf.Max(0.01f, va.LastPitchMin));
                    steps.Add($"{r:0}:{va.LadderPower:0.00}/{va.LastPitchMin:0.00}-{va.LastPitchMax:0.00}");
                }
                report.Add($"[engine] {cls}: on-load power {minP:0.00}..{maxP:0.00}, worst pitch ratio {worstPitch:0.00} ({12f * Mathf.Log(worstPitch, 2f):0.0} st)\n  {string.Join(" ", steps)}");
                Flush();
                // equal-power crossfade: the summed power of the playing loops stays at 1 (+-1 dB) from idle to the top
                Assert.Greater(minP, 0.79f, cls + ": the ladder dips in loudness between loops");
                Assert.Less(maxP, 1.26f, cls + ": the ladder swells between loops");
                for (int i = 0; i < 12; i++) va.Tick(1500f, 0f, false, 0.05f);
                Assert.Greater(va.LadderPower, 0.1f, cls + ": off load should still sound");
                va.EngineOff();
                UnityEngine.Object.Destroy(go);
                yield return null;
            }
        }

        // ------------------------------------------------------------------ measuring WAV files (BS.1770)
        static class Wav
        {
            public struct Result { public float seconds, peak, mmax, integrated, crest, centroid; }
            public struct RingResult { public float longestLineMs, lineHz, tail40; }

            public static float[] Read(string path, out int rate, out int channels)
            {
                var b = File.ReadAllBytes(path);
                rate = 48000; channels = 1;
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
                var x = new float[frames * channels];
                for (int i = 0; i < x.Length; i++)
                {
                    int o = dataPos + i * bytes;
                    x[i] = bits == 16 ? BitConverter.ToInt16(b, o) / 32768f : bits == 24 ? ((b[o] | (b[o + 1] << 8) | (b[o + 2] << 16)) << 8 >> 8) / 8388608f : fmt == 3 ? BitConverter.ToSingle(b, o) : BitConverter.ToInt32(b, o) / 2147483648f;
                }
                return x;
            }

            static void Biquad(double[] x, double b0, double b1, double b2, double a1, double a2)
            {
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (int i = 0; i < x.Length; i++) { double v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; x[i] = v; }
            }

            static double[] KWeight(float[] mono, int ch, int c, int rate)
            {
                int n = mono.Length / ch;
                var y = new double[n];
                for (int i = 0; i < n; i++) y[i] = mono[i * ch + c];
                double A = Math.Pow(10, 4.0 / 40), w0 = 2 * Math.PI * 1500 / rate, al = Math.Sin(w0) / Math.Sqrt(2), cs = Math.Cos(w0);
                double a0 = (A + 1) - (A - 1) * cs + 2 * Math.Sqrt(A) * al;
                Biquad(y, A * ((A + 1) + (A - 1) * cs + 2 * Math.Sqrt(A) * al) / a0, -2 * A * ((A - 1) + (A + 1) * cs) / a0, A * ((A + 1) + (A - 1) * cs - 2 * Math.Sqrt(A) * al) / a0,
                       2 * ((A - 1) - (A + 1) * cs) / a0, ((A + 1) - (A - 1) * cs - 2 * Math.Sqrt(A) * al) / a0);
                w0 = 2 * Math.PI * 38 / rate; al = Math.Sin(w0); cs = Math.Cos(w0); a0 = 1 + al;
                Biquad(y, (1 + cs) / 2 / a0, -(1 + cs) / a0, (1 + cs) / 2 / a0, -2 * cs / a0, (1 - al) / a0);
                return y;
            }

            public static Result Measure(string path)
            {
                var x = Read(path, out int rate, out int ch);
                int n = x.Length / ch;
                var r = new Result { seconds = n / (float)rate };
                float pk = 0f; foreach (var v in x) pk = Mathf.Max(pk, Mathf.Abs(v));
                r.peak = 20f * Mathf.Log10(pk + 1e-9f);
                var k = new double[ch][];
                for (int c = 0; c < ch; c++) k[c] = KWeight(x, ch, c, rate);
                int blk = (int)(0.4 * rate), hop = (int)(0.1 * rate);
                Func<double, double> L = z => -0.691 + 10 * Math.Log10(Math.Max(z, 1e-12));
                var blocks = new List<double>();
                if (n < blk) { double z = 0; for (int c = 0; c < ch; c++) { double s = 0; for (int i = 0; i < n; i++) s += k[c][i] * k[c][i]; z += s / Math.Max(1, n); } blocks.Add(z); }
                else for (int s0 = 0; s0 + blk <= n; s0 += hop) { double z = 0; for (int c = 0; c < ch; c++) { double s = 0; for (int i = s0; i < s0 + blk; i++) s += k[c][i] * k[c][i]; z += s / blk; } blocks.Add(z); }
                r.mmax = (float)blocks.Max(L);
                var abs = blocks.Where(z => L(z) > -70).ToList();
                if (abs.Count == 0) r.integrated = -70f;
                else { double rel = L(abs.Average()) - 10; var g = abs.Where(z => L(z) > rel).ToList(); r.integrated = (float)L(g.Average()); }
                // crest: peak over the RMS of the loudest 400 ms
                double best = 0, acc = 0; int bw = Math.Min(n, blk);
                for (int i = 0; i < n; i++) { double m = 0; for (int c = 0; c < ch; c++) m += x[i * ch + c] / ch; acc += m * m; if (i >= bw) { double o = 0; for (int c = 0; c < ch; c++) o += x[(i - bw) * ch + c] / ch; acc -= o * o; } if (i >= bw - 1) best = Math.Max(best, acc / bw); }
                r.crest = r.peak - (float)(10 * Math.Log10(best + 1e-12));
                r.centroid = Centroid(x, ch, rate);
                return r;
            }

            static float Centroid(float[] x, int ch, int rate)
            {
                const int N = 2048; int n = x.Length / ch; double num = 0, den = 0;
                var re = new double[N]; var im = new double[N];
                for (int s = 0; s + N <= Math.Max(n, N); s += N)
                {
                    for (int i = 0; i < N; i++) { int j = s + i; double m = 0; if (j < n) for (int c = 0; c < ch; c++) m += x[j * ch + c] / ch; re[i] = m * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1))); im[i] = 0; }
                    Fft(re, im);
                    for (int b = 1; b < N / 2; b++) { double p = re[b] * re[b] + im[b] * im[b]; num += p * b * rate / (double)N; den += p; }
                    if (n < N) break;
                }
                return den > 0 ? (float)(num / den) : 0f;
            }

            /// <summary>The X20 bell test: the longest run of 10 ms frames in which one narrow spectral line (15 dB over
            /// its frame's median, within 30 dB of the clip's strongest line, 150 Hz-12 kHz) holds its frequency.</summary>
            public static RingResult Ring(string path)
            {
                var x = Read(path, out int rate, out int ch);
                int n = x.Length / ch; const int N = 2048; int hop = rate / 100;
                var mono = new double[n];
                for (int i = 0; i < n; i++) for (int c = 0; c < ch; c++) mono[i] += x[i * ch + c] / ch;
                var frames = new List<double[]>();
                var re = new double[N]; var im = new double[N];
                for (int s = 0; s < n; s += hop)
                {
                    for (int i = 0; i < N; i++) { int j = s + i; re[i] = (j < n ? mono[j] : 0) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1))); im[i] = 0; }
                    Fft(re, im);
                    var p = new double[N / 2];
                    for (int b = 0; b < N / 2; b++) p[b] = re[b] * re[b] + im[b] * im[b];
                    frames.Add(p);
                }
                int lo = 150 * N / rate, hi = Math.Min(N / 2 - 2, 12000 * N / rate);
                double globalMax = 0; foreach (var p in frames) for (int b = lo; b <= hi; b++) globalMax = Math.Max(globalMax, p[b]);
                double floor = globalMax * 1e-3;     // within 30 dB of the strongest line
                var run = new int[N / 2]; int longest = 0, longestBin = 0;
                foreach (var p in frames)
                {
                    var sorted = new double[hi - lo + 1]; Array.Copy(p, lo, sorted, 0, sorted.Length); Array.Sort(sorted);
                    double med = sorted[sorted.Length / 2] + 1e-20;
                    var next = new int[N / 2];
                    for (int b = lo; b <= hi; b++)
                    {
                        bool line = p[b] > floor && p[b] > med * 31.6 && p[b] >= p[b - 1] && p[b] >= p[b + 1];
                        if (!line) continue;
                        int prev = Math.Max(run[b], Math.Max(run[b - 1], run[b + 1]));
                        next[b] = prev + 1;
                        if (next[b] > longest) { longest = next[b]; longestBin = b; }
                    }
                    run = next;
                }
                // the tail: from the loudest 10 ms to the last 10 ms above -40 dB of it
                var env = new List<double>();
                for (int s = 0; s + hop <= n; s += hop) { double a = 0; for (int i = s; i < s + hop; i++) a += mono[i] * mono[i]; env.Add(Math.Sqrt(a / hop)); }
                int pi = 0; for (int i = 1; i < env.Count; i++) if (env[i] > env[pi]) pi = i;
                int last = pi; for (int i = env.Count - 1; i > pi; i--) if (env[i] > env[pi] * 0.01) { last = i; break; }
                return new RingResult { longestLineMs = (longest - 1) * 1000f * hop / rate, lineHz = longestBin * rate / (float)N, tail40 = (last - pi) * hop / (float)rate };
            }

            static void Fft(double[] re, double[] im)
            {
                int n = re.Length;
                for (int i = 1, j = 0; i < n; i++)
                {
                    int bit = n >> 1;
                    for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                    j ^= bit;
                    if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
                }
                for (int len = 2; len <= n; len <<= 1)
                {
                    double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
                    for (int i = 0; i < n; i += len)
                    {
                        double cr = 1, ci = 0;
                        for (int k = 0; k < len / 2; k++)
                        {
                            int a = i + k, b = a + len / 2;
                            double vr = re[b] * cr - im[b] * ci, vi = re[b] * ci + im[b] * cr;
                            re[b] = re[a] - vr; im[b] = im[a] - vi; re[a] += vr; im[a] += vi;
                            double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                        }
                    }
                }
            }
        }
    }
}
