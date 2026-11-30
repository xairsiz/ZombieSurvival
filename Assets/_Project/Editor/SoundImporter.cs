using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Builds Resources/SoundManifest.asset from Assets/_Project/Audio/Rework2/sound_manifest.json (rework 2, AUD1/AUD2).
    /// The JSON is made outside Unity by Tools/Audio/build_manifest.js from the sourcing manifests: every key, its real
    /// recordings (each naming its subject, source, author, licence and preview flag), its bus, gain, variance, voice cap,
    /// distances and layers. Nothing is generated here: the old importer cut gunshots, synthesized thumps, reverb tails,
    /// tyre squeals and gear grinds, and wrote a SoundBank whose missing keys fell back to synthesized beeps.
    /// The asset and the import settings are written only when they change (writing unchanged sound files on every
    /// build once raced Unity's import worker: "Win32 IO returned 1224").
    /// Menu: Zombie Survival > Import Sounds.
    /// </summary>
    public static class SoundImporter
    {
        public const string ManifestJson = "Assets/_Project/Audio/Rework2/sound_manifest.json";
        public const string ManifestAsset = "Assets/_Project/Resources/SoundManifest.asset";

        [Serializable] class JClip { public string path, subject, source, author, licence; public bool preview; public float rpm; }
        [Serializable] class JLayer { public string key; public float chance = 1f, delay, volumeDb; }
        [Serializable]
        class JEntry
        {
            public string key, bus, context, note;
            public float volumeDb, pitchVar = 0.04f, volumeVar = 0.1f, minDistance = 1.5f, maxDistance = 40f, duckDb, duckRelease;
            public int maxVoices = 4;
            public bool ignoreCallerPitch, loop, stream;
            public JClip[] clips = new JClip[0];
            public JLayer[] layers = new JLayer[0];
        }
        [Serializable] class JManifest { public JEntry[] entries = new JEntry[0]; }

        [MenuItem("Zombie Survival/Import Sounds", priority = 30)]
        public static void ImportAll()
        {
            if (!File.Exists(ManifestJson)) { Debug.LogError("[Sounds] " + ManifestJson + " is missing: run Tools/Audio/build_manifest.js"); return; }
            var j = JsonUtility.FromJson<JManifest>(File.ReadAllText(ManifestJson));
            if (j == null || j.entries == null || j.entries.Length == 0) { Debug.LogError("[Sounds] the sound manifest is empty"); return; }

            // import settings first (only where they differ), so the clips load with them
            int changed = 0;
            var settled = new HashSet<string>();
            foreach (var e in j.entries)
                foreach (var c in e.clips)
                    if (c != null && settled.Add(c.path) && Configure(c.path, e)) changed++;
            if (changed > 0) Debug.Log($"[Sounds] import settings changed on {changed} clips");

            var built = ScriptableObject.CreateInstance<SoundManifest>();
            built.name = "SoundManifest";
            int missing = 0, clips = 0;
            foreach (var e in j.entries)
            {
                var x = new SoundManifest.Entry
                {
                    key = e.key,
                    bus = Enum.TryParse<SoundManifest.Bus>(e.bus, out var b) ? b : SoundManifest.Bus.Impacts,
                    volume = Mathf.Pow(10f, e.volumeDb / 20f),
                    pitchVar = e.pitchVar,
                    volumeVar = e.volumeVar,
                    maxVoices = Mathf.Max(1, e.maxVoices),
                    minDistance = e.minDistance,
                    maxDistance = e.maxDistance,
                    ignoreCallerPitch = e.ignoreCallerPitch,
                    context = e.context ?? "",
                    duckDepth = e.duckDb < 0f ? Mathf.Pow(10f, e.duckDb / 20f) : 1f,
                    duckRelease = e.duckRelease,
                    loop = e.loop,
                    note = e.note ?? ""
                };
                foreach (var c in e.clips)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(c.path);
                    if (!clip) { missing++; Debug.LogError($"[Sounds] {e.key}: clip not found {c.path}"); continue; }
                    x.clips.Add(clip);
                    x.info.Add(new SoundManifest.ClipInfo { file = c.path, subject = c.subject, source = c.source, author = c.author, licence = c.licence, preview = c.preview, rpm = c.rpm });
                    clips++;
                }
                foreach (var l in e.layers)
                    x.layers.Add(new SoundManifest.Layer { key = l.key, chance = l.chance, delay = l.delay, volume = Mathf.Pow(10f, l.volumeDb / 20f) });
                built.entries.Add(x);
            }

            PrototypeBuilder.EnsureFolder("Assets/_Project/Resources");
            var existing = AssetDatabase.LoadAssetAtPath<SoundManifest>(ManifestAsset);
            if (existing && EditorJsonUtility.ToJson(existing) == EditorJsonUtility.ToJson(built))
            {
                Debug.Log($"[Sounds] sound manifest unchanged: {built.entries.Count} keys, {clips} clips");
                UnityEngine.Object.DestroyImmediate(built);
                return;
            }
            if (existing)
            {
                EditorUtility.CopySerialized(built, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(built);
            }
            else AssetDatabase.CreateAsset(built, ManifestAsset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Sounds] sound manifest: {j.entries.Length} keys, {clips} clips, {missing} missing");
        }

        /// <summary>Import settings by use: short one-shots decompress on load (Vorbis, high quality for gunshots), long
        /// beds and music stay compressed in memory. True when changed.</summary>
        static bool Configure(string path, JEntry e)
        {
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (!imp) return false;
            bool bed = e.stream || e.bus == "AmbienceBeds" || e.bus == "Music";
            var s = imp.defaultSampleSettings;
            var want = s;
            want.loadType = bed ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            want.compressionFormat = AudioCompressionFormat.Vorbis;
            want.quality = e.bus == "PlayerWeapons" ? 0.85f : bed ? 0.6f : 0.75f;
            want.preloadAudioData = true;
            // never "force to mono": the files are already mono (beds and music stereo by design), and Unity's
            // force-to-mono path normalizes the clip, which would undo the per-family levels set in processing
            bool mono = false;
            if (s.loadType == want.loadType && s.compressionFormat == want.compressionFormat && Mathf.Abs(s.quality - want.quality) < 0.001f &&
                s.preloadAudioData == want.preloadAudioData && imp.forceToMono == mono && !imp.loadInBackground) return false;
            imp.forceToMono = mono;
            imp.loadInBackground = false;
            imp.defaultSampleSettings = want;
            imp.SaveAndReimport();
            return true;
        }
    }
}
