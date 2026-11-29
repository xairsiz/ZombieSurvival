using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Turns the raw packs in &lt;project&gt;/SoundSources (see CREDITS.md there) into game sounds:
    /// gunshots are cut out of the long range recordings, everything else is copied, then
    /// Resources/SoundBank.asset is (re)built. Menu: Zombie Survival → Import Sounds.
    /// </summary>
    public static partial class SoundImporter
    {
        const string OutDir = "Assets/_Project/Audio";
        static string SrcDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../SoundSources"));

        [MenuItem("Zombie Survival/Import Sounds", priority = 30)]
        public static void ImportAll()
        {
            if (!Directory.Exists(SrcDir)) { Debug.LogWarning("No SoundSources folder; keeping synthesized sounds."); return; }
            PrototypeBuilder.EnsureFolder(OutDir);
            var groups = new Dictionary<string, List<string>>();
            void Add(string g, string assetPath) { if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<string>(); l.Add(assetPath); }

            // ---------------- gunshots: slice single shots
            PrototypeBuilder.EnsureFolder(OutDir + "/Guns");
            var firstShot = new Dictionary<string, float[]>();
            void Gun(string file, string group, int maxShots)
            {
                var src = Path.Combine(SrcDir, "guns", file);
                if (!File.Exists(src)) return;
                if (!ReadWav(src, out var mono, out int rate)) { Debug.LogWarning("Can't read " + file); return; }
                var shots = SliceShots(mono, rate, maxShots, group == "shot_shotgun" ? 1.8f : 1.4f);
                for (int i = 0; i < shots.Count; i++)
                {
                    string path = $"{OutDir}/Guns/{Path.GetFileNameWithoutExtension(file)}_{i + 1}.wav";
                    WriteWav(path, KickProcess(shots[i]), 44100);   // the raw slice feeds the body and tail layers
                    Add(group, path);
                    if (!firstShot.ContainsKey(group)) firstShot[group] = shots[i];
                }
            }
            Gun("ak47.wav", "shot_rifle", 3);
            Gun("pistol.wav", "shot_pistol", 2);
            Gun("pistol_b.wav", "shot_pistol", 2);
            Gun("revolver.wav", "shot_revolver", 3); // S&W 642 .38 Special
            Gun("deagle.wav", "shot_deagle", 3);
            Gun("smg.wav", "shot_smg", 3);
            Gun("shotgun.wav", "shot_shotgun", 2);
            Gun("shotgun_b.wav", "shot_shotgun", 2);
            // layers GunSound plays with each shot: thump, outdoor and indoor tails (SoundImporter.GunLayers.cs)
            MakeGunLayers(firstShot, (group, data) =>
            {
                string path = $"{OutDir}/Guns/{group}.wav";
                WriteWav(path, data, SR);
                Add(group, path);
            });
            // tyre squeal and gearbox grind for the car (SoundImporter.Car.cs)
            PrototypeBuilder.EnsureFolder(OutDir + "/Car");
            int carTake = 0;
            MakeCarSounds((group, data) =>
            {
                string path = $"{OutDir}/Car/{group}_{++carTake}.wav";
                WriteWav(path, data, SR);
                Add(group, path);
            });

            // ---------------- everything else: copy as-is
            void Copy(string folder, string pattern, string group, Func<string, bool> filter = null)
            {
                var dir = Path.Combine(SrcDir, folder);
                if (!Directory.Exists(dir)) return;
                string outFolder = $"{OutDir}/{folder}";
                PrototypeBuilder.EnsureFolder(outFolder);
                foreach (var f in Directory.GetFiles(dir, pattern))
                {
                    var name = Path.GetFileName(f);
                    if (filter != null && !filter(name)) continue;
                    var dst = $"{outFolder}/{name}";
                    if (!File.Exists(dst)) File.Copy(f, dst);
                    Add(group, dst);
                }
            }
            int Num(string n) { var digits = new string(Array.FindAll(n.ToCharArray(), char.IsDigit)); return digits.Length > 0 ? int.Parse(digits) : 0; }
            Copy("zombies", "zombie-*.wav", "zombie_idle", n => Num(n) <= 12);
            Copy("zombies", "zombie-*.wav", "zombie_chase", n => Num(n) > 12);
            Copy("creature", "grunt_*.ogg", "zombie_chase");
            Copy("creature", "grunt_*.ogg", "zombie_hurt");                 // pain when shot or hit
            Copy("voices", "zombieYell*.wav", "zombie_hurt", n => Num(n) == 2 || Num(n) == 4 || Num(n) == 7);
            Copy("voices", "zombieYell*.wav", "zombie_alert", n => Num(n) <= 5);
            Copy("voices", "zombieYell*.wav", "zombie_attack", n => Num(n) > 5);
            Copy("creature", "attack_*.ogg", "zombie_attack");
            Copy("voices", "zombieDeath*.wav", "zombie_die");
            Copy("creature", "die_*.ogg", "zombie_die");
            Copy("voices", "humanYell*.wav", "hurt");
            Copy("voices", "humanDeath*.wav", "player_die");
            Copy("kenney_rpg", "footstep*.ogg", "step");
            Copy("kenney_rpg", "cloth?.ogg", "bandage");
            Copy("kenney_rpg", "clothBelt*.ogg", "search");
            Copy("kenney_rpg", "handleSmallLeather*.ogg", "pickup");
            Copy("kenney_rpg", "beltHandle*.ogg", "pickup");
            Copy("kenney_rpg", "beltHandle*.ogg", "equip");
            Copy("kenney_rpg", "metalClick.ogg", "dry");
            // the gun's action under each shot (GunSound): slide, bolt, revolver cylinder
            Copy("kenney_rpg", "metalClick.ogg", "mech_slide");
            Copy("kenney_rpg", "metalLatch.ogg", "mech_bolt");
            Copy("kenney_rpg", "metalClick.ogg", "mech_cylinder");
            Copy("kenney_rpg", "metalLatch.ogg", "jam");
            Copy("ui", "*.ogg", "ui");
            Copy("crunch", "*.ogg", "eat");
            Copy("swishes", "swish-*.wav", "swing");
            Copy("fleshy", "hammer*.wav", "hit_flesh");
            Copy("fleshy", "punch*.wav", "punch");
            Copy("fleshy", "sword*.wav", "slash");
            Copy("fleshy", "gun*.wav", "bullet_flesh");
            Copy("reloads", "pistol_reload.wav", "reload_pistol");
            Copy("reloads", "rifle_reload.wav", "reload_rifle");
            Copy("reloads", "shotgun_shell.mp3", "reload_shotgun");
            Copy("reloads", "shotgun_rack.mp3", "rack");
            // each gun's reload, step by step (SoundImporter.Reload.cs)
            MakeReloadParts(Add);

            // ---------------- second wave of CC0 packs (SourceAssets/Sounds, see CREDITS.md there)
            string src2 = Path.GetFullPath(Path.Combine(Application.dataPath, "../SourceAssets/Sounds"));
            void Copy2(string folder, string pattern, string group, Func<string, bool> filter = null)
            {
                var dir = Path.Combine(src2, folder);
                if (!Directory.Exists(dir)) return;
                string outFolder = $"{OutDir}/{folder.Split('/')[0]}";
                PrototypeBuilder.EnsureFolder(outFolder);
                foreach (var f in Directory.GetFiles(dir, pattern, SearchOption.AllDirectories))
                {
                    var name = Path.GetFileName(f);
                    if (name.StartsWith("._")) continue; // macOS junk files inside some zips
                    if (filter != null && !filter(name)) continue;
                    var dst = $"{outFolder}/{name.Replace(' ', '_')}";
                    if (!File.Exists(dst)) File.Copy(f, dst);
                    Add(group, dst);
                }
            }
            // cars: GGBot "PSX Style Cars" sound effects (CC0)
            {
                string carDir = "SourceAssets/Models/GGBotPsxCars/x/Sound effects";
                void Car(string file, string group)
                {
                    string from = Path.Combine(carDir, file);
                    if (!File.Exists(from)) return;
                    PrototypeBuilder.EnsureFolder($"{OutDir}/cars");
                    string dst = $"{OutDir}/cars/{file}";
                    if (!File.Exists(dst)) File.Copy(from, dst);
                    Add(group, dst);
                }
                Car("Car_Engine_Loop.ogg", "car_engine");
                Car("Car_Engine_Start_Up.ogg", "car_start");
                Car("Car_Engine_Turning_Off.ogg", "car_off");
                Car("Car_Door_Open.ogg", "car_door");
                Car("Car_Door_Close.ogg", "car_door");
                Car("Car_Horn.ogg", "car_horn");
            }
            const string K = "kenney/x/Audio";
            // footsteps per surface
            Copy2(K, "footstep_concrete_*.ogg", "step_concrete");
            Copy2(K, "footstep_grass_*.ogg", "step_grass");
            Copy2(K, "footstep_wood_*.ogg", "step_wood");
            Copy2("rubberduck_sfx2/x", "sfx100v2_footstep_wood_*.ogg", "step_wood");
            // bullet and melee impacts per material
            Copy2(K, "impactGeneric_light_*.ogg", "impact_concrete");
            Copy2(K, "impactMining_*.ogg", "impact_concrete");
            Copy2(K, "impactMetal_light_*.ogg", "impact_metal");
            Copy2(K, "impactMetal_medium_*.ogg", "impact_metal");
            Copy2(K, "impactWood_light_*.ogg", "impact_wood");
            Copy2(K, "impactPlank_medium_*.ogg", "impact_wood");
            Copy2(K, "impactGlass_light_*.ogg", "impact_glass");
            Copy2(K, "impactSoft_medium_*.ogg", "impact_dirt");
            Copy2(K, "impactWood_heavy_*.ogg", "melee_wood");
            Copy2(K, "impactMetal_heavy_*.ogg", "melee_metal");
            Copy2(K, "impactMetal_heavy_*.ogg", "car_crash");
            Copy2("rubberduck_metal_wood/x", "metal_hit_*.ogg", "melee_metal");
            // bodies, gore, bones
            Copy2(K, "impactSoft_heavy_*.ogg", "body_fall");
            Copy2(K, "impactPunch_heavy_*.ogg", "body_fall");
            Copy2("zanelittle_bones/x", "*.wav", "bone_break");
            Copy2(K, "impactSoft_medium_*.ogg", "gore_dismember");
            Copy("fleshy", "gun*.wav", "gore_dismember");
            Copy2("rubberduck_breaking/x", "bfh1_glass_breaking_*.ogg", "glass_break");
            // containers and doors
            Copy2("rubberduck_sfx1/x", "door_open.ogg", "open_cabinet");
            Copy2("rubberduck_sfx1/x", "wooded_box_open.ogg", "open_cabinet");
            Copy2("rubberduck_metal_wood/x", "wood_close_*.ogg", "close_cabinet");
            Copy2("rubberduck_sfx1/x", "microwave_door_open.ogg", "open_fridge");
            Copy2("rubberduck_sfx1/x", "microwave_door_close.ogg", "close_fridge");
            Copy2("rubberduck_metal_wood/x", "metal_open_01.ogg", "open_metal");
            Copy2("rubberduck_metal_wood/x", "metal_sheet_*.ogg", "open_metal");
            Copy2("rubberduck_metal_wood/x", "metal_slam_01.ogg", "close_metal");
            Copy2("rubberduck_metal_wood/x", "metal_close_01.ogg", "close_metal");
            Copy2("rubberduck_sfx1/x", "door_0?.ogg", "door");
            // crafting
            Copy2("rubberduck_sfx1/x", "tools_0?.ogg", "craft_hands");
            Copy2("rubberduck_metal_wood/x", "hammer_*.ogg", "craft_bench");
            Copy2("rubberduck_metal_wood/x", "wood_hammer_*.ogg", "craft_bench");
            Copy2("rubberduck_metal_wood/x", "tools_*.ogg", "craft_bench");
            Copy2("rubberduck_metal_wood/x", "lock_open_01.ogg", "craft_done");
            Copy2("rubberduck_sfx1/x", "wooded_box_open.ogg", "craft_open");
            Copy2("rubberduck_metal_wood/x", "wood_falling_0?.ogg", "place_heavy");
            // player
            Copy2(K, "switch?.ogg", "flashlight");
            Copy2("rubberduck_sfx1/x", "plop_*.ogg", "drink");
            Copy2("rubberduck_sfx1/x", "splash_*.ogg", "drink");
            Copy2("bart_heartbeat", "heartbeat_slow_0.wav", "heartbeat_slow");
            Copy2("bart_heartbeat", "heartbeat_fast_0.wav", "heartbeat_fast");
            Copy2(K, "rollover*.ogg", "ui_hover");
            Copy2(K, "click*.ogg", "ui_click");
            // zombies
            Copy2("nocturnal_screech", "*.ogg", "zombie_screech");
            Copy2("emopreben_moans/x", "ZombieMoans*.wav", "zombie_idle");       // long, wet moans for the idle mix
            Copy2("starninjas_growls/x", "monster.*.ogg", "zombie_chase", n => Num(n) <= 8);
            Copy2("starninjas_growls/x", "monster.*.ogg", "zombie_attack", n => Num(n) > 8);
            Copy2("emopreben_moans/x", "ZombieMoans*.wav", "horde");
            Copy2("emopreben_moans/x", "*ZombieMoan1.wav", "stinger_night");
            Copy2("rubberduck_sfx1/x", "bell_0?.ogg", "stinger_dawn");
            // ambience and music (long files are streamed, see below)
            Copy2("wolfgang_crickets", "*.mp3", "amb_night");
            Copy2("rubberduck_breaking/x", "bfh1_glass_falling_*.ogg", "amb_distant");
            Copy2("rubberduck_breaking/x", "bfh1_metal_falling_*.ogg", "amb_distant");
            Copy2("centurion_menu", "*.ogg", "music_menu");

            AssetDatabase.Refresh();
            // mono + sensible import settings
            foreach (var kv in groups)
            foreach (var p in kv.Value)
            {
                var imp = AssetImporter.GetAtPath(p) as AudioImporter;
                if (!imp) continue;
                // music and ambience beds are long and stereo: stream them instead of decompressing into memory
                bool longBed = kv.Key.StartsWith("music_") || kv.Key.StartsWith("amb_");
                imp.forceToMono = !longBed;
                imp.loadInBackground = longBed;
                var s = imp.defaultSampleSettings;
                s.loadType = longBed ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = longBed ? 0.5f : 0.7f;
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
            }

            // ---------------- the bank
            PrototypeBuilder.EnsureFolder("Assets/_Project/Resources");
            const string bankPath = "Assets/_Project/Resources/SoundBank.asset";
            var bank = AssetDatabase.LoadAssetAtPath<SoundBank>(bankPath);
            if (!bank) { bank = ScriptableObject.CreateInstance<SoundBank>(); AssetDatabase.CreateAsset(bank, bankPath); }
            var volumes = new Dictionary<string, float>
            {
                ["step"] = 0.6f, ["hurt"] = 0.55f, ["ui"] = 0.6f, ["pickup"] = 0.8f, ["swing"] = 0.7f,
                ["zombie_idle"] = 0.85f, ["zombie_chase"] = 0.9f, ["bullet_flesh"] = 0.8f, ["shot_shotgun"] = 1.1f,
                ["step_concrete"] = 0.5f, ["step_grass"] = 0.45f, ["step_wood"] = 0.55f, ["impact_concrete"] = 0.55f, ["impact_metal"] = 0.6f,
                ["impact_wood"] = 0.55f, ["impact_dirt"] = 0.45f, ["impact_glass"] = 0.6f, ["ui_hover"] = 0.35f, ["ui_click"] = 0.5f,
                ["amb_day"] = 0.35f, ["amb_night"] = 0.45f, ["amb_drone"] = 0.35f, ["amb_distant"] = 0.5f, ["music_night"] = 0.32f, ["music_menu"] = 0.5f,
                ["heartbeat_slow"] = 0.6f, ["heartbeat_fast"] = 0.7f, ["craft_bench"] = 0.7f, ["flashlight"] = 0.6f
            };
            bank.groups.Clear();
            foreach (var kv in groups)
            {
                var g = new SoundBank.Group { name = kv.Key, volume = volumes.TryGetValue(kv.Key, out var v) ? v : 1f };
                foreach (var p in kv.Value)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                    if (clip) g.clips.Add(clip);
                }
                bank.groups.Add(g);
            }
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Sounds] Sound bank: {bank.groups.Count} groups, {groups.Values.Count} source groups imported");
        }

        // ------------------------------------------------------------------ WAV reading / writing
        public static bool ReadWav(string path, out float[] mono, out int rate)
        {
            mono = null; rate = 44100;
            var b = File.ReadAllBytes(path);
            if (b.Length < 44 || b[0] != 'R' || b[8] != 'W') return false;
            int pos = 12, fmt = 1, ch = 2, bits = 16, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int len = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ")
                {
                    fmt = BitConverter.ToInt16(b, pos + 8);
                    ch = BitConverter.ToInt16(b, pos + 10);
                    rate = BitConverter.ToInt32(b, pos + 12);
                    bits = BitConverter.ToInt16(b, pos + 22);
                    if (fmt == -2 && len >= 26) fmt = BitConverter.ToInt16(b, pos + 32); // WAVE_FORMAT_EXTENSIBLE
                }
                else if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0) return false;
            int bytes = bits / 8;
            int frames = dataLen / (bytes * ch);
            mono = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                for (int c = 0; c < ch; c++)
                {
                    int o = dataPos + (f * ch + c) * bytes;
                    float v;
                    if (fmt == 3 && bits == 32) v = BitConverter.ToSingle(b, o);
                    else if (bits == 16) v = BitConverter.ToInt16(b, o) / 32768f;
                    else if (bits == 24) v = ((b[o] | (b[o + 1] << 8) | (b[o + 2] << 16)) << 8 >> 8) / 8388608f;
                    else if (bits == 32) v = BitConverter.ToInt32(b, o) / 2147483648f;
                    else v = (b[o] - 128) / 128f;
                    sum += v;
                }
                mono[f] = sum / ch;
            }
            return true;
        }

        public static void WriteWav(string path, float[] data, int rate)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int len = data.Length * 2;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + len);
                w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(len);
                foreach (var s in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
            }
        }

        /// <summary>Finds separate shots in a range recording and returns each as a clean 44.1 kHz clip.</summary>
        static List<float[]> SliceShots(float[] src, int rate, int maxShots, float seconds)
        {
            // envelope in 5 ms windows
            int win = Mathf.Max(1, rate / 200);
            int nw = src.Length / win;
            var env = new float[nw];
            float peak = 0f;
            for (int i = 0; i < nw; i++)
            {
                float m = 0;
                for (int k = 0; k < win; k++) m = Mathf.Max(m, Mathf.Abs(src[i * win + k]));
                env[i] = m;
                peak = Mathf.Max(peak, m);
            }
            var onsets = new List<int>();
            int quiet = 0;
            int needQuiet = Mathf.RoundToInt(0.18f * 200);
            for (int i = 0; i < nw; i++)
            {
                if (env[i] < peak * 0.08f) quiet++;
                else if (env[i] > peak * 0.35f && (onsets.Count == 0 ? true : quiet >= needQuiet))
                {
                    onsets.Add(i * win);
                    quiet = 0;
                    if (onsets.Count >= maxShots) break;
                }
                else if (env[i] >= peak * 0.08f) quiet = 0;
            }
            var result = new List<float[]>();
            for (int s = 0; s < onsets.Count; s++)
            {
                int start = Mathf.Max(0, onsets[s] - rate / 250);
                int end = s + 1 < onsets.Count ? onsets[s + 1] - rate / 100 : src.Length;
                end = Mathf.Min(end, start + Mathf.RoundToInt(seconds * rate));
                if (end - start < rate / 10) continue;
                int outLen = Mathf.RoundToInt((end - start) * 44100f / rate);
                var o = new float[outLen];
                float mx = 0.0001f;
                for (int i = 0; i < outLen; i++)
                {
                    float sp = start + i * (float)rate / 44100f;
                    int i0 = Mathf.Min((int)sp, src.Length - 2);
                    float t = sp - i0;
                    o[i] = Mathf.Lerp(src[i0], src[i0 + 1], t);
                    mx = Mathf.Max(mx, Mathf.Abs(o[i]));
                }
                int fadeIn = 44100 / 200, fadeOut = Mathf.RoundToInt(outLen * 0.35f);
                for (int i = 0; i < outLen; i++)
                {
                    float g = 0.97f / mx;
                    if (i < fadeIn) g *= i / (float)fadeIn;
                    if (i > outLen - fadeOut) g *= (outLen - i) / (float)fadeOut;
                    o[i] *= g;
                }
                result.Add(o);
            }
            return result;
        }
    }
}
