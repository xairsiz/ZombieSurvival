using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Crash-proof save writes (rework 2, the Steam-readiness research): write a temp file in the same folder, flush it
    /// to disk, then swap it over the save and keep the old one as .bak. A save cut off half-way never replaces a good
    /// one, and a damaged save falls back to the backup.
    /// </summary>
    public static class SaveFile
    {
        public static void WriteText(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            var bytes = Encoding.UTF8.GetBytes(text);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, path + ".bak"); }
            catch (Exception)
            {
                // some file systems refuse Replace: keep a backup by hand, then move
                File.Copy(path, path + ".bak", true);
                File.Delete(path);
                File.Move(tmp, path);
            }
        }

        /// <summary>The save's text, the backup's if the save is missing or damaged, or null.</summary>
        public static string ReadText(string path)
        {
            string main = TryRead(path);
            if (LooksWhole(main)) return main;
            string bak = TryRead(path + ".bak");
            if (LooksWhole(bak))
            {
                if (main != null) Debug.LogWarning($"[Save] {Path.GetFileName(path)} was damaged; loaded the backup");
                return bak;
            }
            return main;
        }

        static string TryRead(string p)
        {
            try { return File.Exists(p) ? File.ReadAllText(p) : null; }
            catch (Exception) { return null; }
        }

        /// <summary>A JSON object that was written to the end.</summary>
        static bool LooksWhole(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            return s.Length >= 2 && s[0] == '{' && s[s.Length - 1] == '}';
        }
    }
}
