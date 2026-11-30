using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The parts of each gun's reload (WeaponHandler + ReloadPlans): single events cut from CC0 foley recordings in
    /// SoundSources. LFA's Equipment Clicks III is a real bolt-action rifle, a stapler and a tape measure; the event
    /// numbers below are its events as SplitEvents numbers them (low, longer ones = bolt and slide, short bright ones =
    /// release and latch clicks). BMacZero's files are single magazine and round clicks; zer0_sol's shotgun MP3s are
    /// decoded by Unity and cut into single shells.
    /// </summary>
    public static partial class SoundImporter
    {
        static void MakeReloadParts(System.Action<string, string> add)
        {
            string dir = OutDir + "/Reload";
            PrototypeBuilder.EnsureFolder(dir);
            void Save(string group, string name, float[] data)
            {
                string path = $"{dir}/{name}.wav";
                WriteWav(path, data, SR);
                add(group, path);
            }
            void Cut(string file, string group, params int[] events)
            {
                var src = Path.Combine(SrcDir, file);
                if (!File.Exists(src) || !ReadWav(src, out var mono, out int rate)) { Debug.LogWarning("[Sounds] missing or unreadable: " + file); return; }
                var ev = SplitEvents(mono, rate);
                foreach (int n in events)
                {
                    if (n < 1 || n > ev.Count) { Debug.LogWarning($"[Sounds] {file}: no event {n} (it has {ev.Count})"); continue; }
                    Save(group, $"{group}_{n}", Excerpt(mono, rate, ev[n - 1].x, ev[n - 1].y));
                }
            }
            void Whole(string file, string group)
            {
                var src = Path.Combine(SrcDir, file);
                if (!File.Exists(src) || !ReadWav(src, out var mono, out int rate)) { Debug.LogWarning("[Sounds] missing or unreadable: " + file); return; }
                Save(group, $"{group}_{Path.GetFileNameWithoutExtension(file)}", Excerpt(mono, rate, 0, mono.Length));
            }

            const string lfa = "clicks_lfa/equipment_clicks3.wav";
            Cut(lfa, "rl_click", 8, 11, 12, 14);
            Cut(lfa, "rl_mag_out", 1, 2, 4);
            Cut(lfa, "rl_slide", 3, 6);
            Cut(lfa, "rl_bolt", 5, 7, 30);
            Cut(lfa, "rl_cyl_close", 18, 33);
            Cut(lfa, "rl_eject", 9, 13, 19);
            Whole("reloads_bmaczero/clipload1.wav", "rl_mag_in");
            Whole("reloads_bmaczero/clipload2.wav", "rl_mag_in");
            Whole("reloads_bmaczero/singlebullet1.wav", "rl_round");

            // shotgun: single shells cut from "Subsequent Shells" and "First Shell"; the chamber load whole
            const string sg = "shotgun_zer0sol/x/ShotgunSounds/";
            int shells = 0;
            foreach (var f in new[] { "Subsequent Shells.mp3", "First Shell.mp3" })
            {
                var pcm = Decode(Path.Combine(SrcDir, sg + f), out int rate);
                if (pcm == null) continue;
                var ev = SplitEvents(pcm, rate);
                Debug.Log($"[Sounds] {f}: {ev.Count} events ({string.Join(", ", ev.ConvertAll(e => $"{e.x / (float)rate:0.00}s+{(e.y - e.x) / (float)rate:0.00}"))})");
                for (int i = 0; i < ev.Count && shells < 6; i++)
                {
                    if (ev[i].y - ev[i].x < rate / 16) continue;   // shorter than 60 ms: a tick, not a shell
                    Save("rl_shell", $"rl_shell_{++shells}", Excerpt(pcm, rate, ev[i].x, ev[i].y));
                }
            }
            var chamber = Decode(Path.Combine(SrcDir, sg + "Shell in Chamber.mp3"), out int crate);
            if (chamber != null) Save("rl_shell_chamber", "rl_shell_chamber", Excerpt(chamber, crate, 0, chamber.Length));
            if (shells == 0)
            {
                Debug.LogWarning("[Sounds] couldn't decode the shotgun MP3s; single shells fall back to a round click");
                Whole("reloads_bmaczero/singlebullet1.wav", "rl_shell");
            }
            if (chamber == null) Whole("reloads_bmaczero/clipload2.wav", "rl_shell_chamber");

            // real recordings (sixth playtest; SourceAssets/Sounds/freesound_real, credits there): a Remington 870
            // being racked (17 racks, each about 0.45 s), a 12 ga shell pushed into a magazine tube, and a revolver
            // reloaded (cylinder out at 0.5 s, cartridges, cylinder shut at 2.9 s)
            string realDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../SourceAssets/Sounds/freesound_real"));
            void RealCut(string file, string group, params int[] events)
            {
                var src = Path.Combine(realDir, file);
                if (!File.Exists(src) || !ReadWav(src, out var mono, out int rate)) { Debug.LogWarning("[Sounds] missing or unreadable: " + file); return; }
                if (rate != SR) { mono = Resample(mono, rate, SR); rate = SR; }
                var ev = SplitEvents(mono, rate);
                foreach (int n in events)
                {
                    if (n < 1 || n > ev.Count) { Debug.LogWarning($"[Sounds] {file}: no event {n} (it has {ev.Count})"); continue; }
                    Save(group, $"{group}_real_{n}", Excerpt(mono, rate, ev[n - 1].x, ev[n - 1].y));
                }
                Debug.Log($"[Sounds] {file}: {ev.Count} events, kept {string.Join(",", events)} as {group}");
            }
            RealCut("755495__totallyphilip__remington-870-pump-racking.wav", "rack", 2, 4, 6, 8);
            RealCut("500293__bratish__shotgun-shell-load.wav", "rl_shell", 1, 2, 3);
            RealCut("177863__dredile__clean-revolver-reload.wav", "rl_cyl_close", 7);
            RealCut("177863__dredile__clean-revolver-reload.wav", "rl_eject", 2);
            RealCut("177863__dredile__clean-revolver-reload.wav", "rl_round", 3, 5);
            AssetDatabase.DeleteAsset(OutDir + "/_decode");
            Debug.Log($"[Sounds] reload parts: {shells} shotgun shells");
        }

        /// <summary>
        /// Separate events in a foley recording: 5 ms windows louder than 4% of the file's peak; an event ends after
        /// 150 ms of quiet. Returns sample ranges.
        /// </summary>
        static List<Vector2Int> SplitEvents(float[] a, int rate)
        {
            int win = Mathf.Max(1, rate / 200), nw = a.Length / win;
            var env = new float[nw];
            float pk = 0f;
            for (int i = 0; i < nw; i++)
            {
                float m = 0f;
                for (int k = 0; k < win; k++) m = Mathf.Max(m, Mathf.Abs(a[i * win + k]));
                env[i] = m;
                pk = Mathf.Max(pk, m);
            }
            var list = new List<Vector2Int>();
            int s = -1, e = -1, quiet = 0;
            for (int i = 0; i < nw; i++)
            {
                if (env[i] >= pk * 0.04f) { if (s < 0) s = i; e = i; quiet = 0; }
                else if (s >= 0 && ++quiet >= 30) { list.Add(new Vector2Int(s * win, (e + 1) * win)); s = -1; }
            }
            if (s >= 0) list.Add(new Vector2Int(s * win, (e + 1) * win));
            return list;
        }

        /// <summary>One event as a clean 44.1 kHz clip: 10 ms before, 80 ms of ring after, short fades, peak 0.9.</summary>
        static float[] Excerpt(float[] src, int rate, int start, int end)
        {
            start = Mathf.Max(0, start - rate / 100);
            end = Mathf.Min(src.Length, end + rate * 8 / 100);
            int outLen = Mathf.Max(1, Mathf.RoundToInt((end - start) * (float)SR / rate));
            var o = new float[outLen];
            for (int i = 0; i < outLen; i++)
            {
                float sp = start + i * (float)rate / SR;
                int i0 = Mathf.Min((int)sp, src.Length - 2);
                o[i] = Mathf.Lerp(src[i0], src[i0 + 1], sp - i0);
            }
            int fin = Mathf.Min(outLen, SR / 500), fout = Mathf.Min(outLen, SR * 3 / 100);
            for (int i = 0; i < fin; i++) o[i] *= i / (float)fin;
            for (int i = 0; i < fout; i++) o[outLen - 1 - i] *= i / (float)fout;
            Scale(o, 0.9f / Peak(o));
            return o;
        }

        /// <summary>Decodes an MP3 (or any format Unity reads) to mono samples by importing a temporary copy.</summary>
        static float[] Decode(string srcFile, out int rate)
        {
            rate = SR;
            if (!File.Exists(srcFile)) { Debug.LogWarning("[Sounds] missing " + srcFile); return null; }
            string tmpDir = OutDir + "/_decode";
            PrototypeBuilder.EnsureFolder(tmpDir);
            string tmp = $"{tmpDir}/{Path.GetFileName(srcFile)}";
            File.Copy(srcFile, tmp, true);
            float[] mono = null;
            try
            {
                AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport);
                if (AssetImporter.GetAtPath(tmp) is AudioImporter imp)
                {
                    var st = imp.defaultSampleSettings;
                    st.loadType = AudioClipLoadType.DecompressOnLoad;
                    st.compressionFormat = AudioCompressionFormat.PCM;
                    imp.defaultSampleSettings = st;
                    imp.forceToMono = true;
                    imp.SaveAndReimport();
                }
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(tmp);
                if (clip && clip.LoadAudioData())
                {
                    var data = new float[clip.samples * clip.channels];
                    if (clip.GetData(data, 0) && Peak(data) > 0.001f)
                    {
                        rate = clip.frequency;
                        if (clip.channels == 1) mono = data;
                        else
                        {
                            mono = new float[clip.samples];
                            for (int i = 0; i < clip.samples; i++)
                            {
                                float sum = 0f;
                                for (int c = 0; c < clip.channels; c++) sum += data[i * clip.channels + c];
                                mono[i] = sum / clip.channels;
                            }
                        }
                    }
                }
            }
            finally { AssetDatabase.DeleteAsset(tmp); }
            return mono;
        }
    }
}
