using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// Builds the in-game credits roll (Resources/UIRemaster/Credits.txt, read by UIContent.Credits) from every
    /// credits file in the repository: Credits/*.md (one per remaster stream) and SourceAssets/**/CREDITS.md.
    /// Runs before every player build, from the menu, or in batch:
    /// -executeMethod ZS.EditorTools.CreditsBuilder.Batch
    /// Output lines: "# Heading", "Name|Author · Licence", "&gt; note".
    /// </summary>
    public class CreditsBuilder : IPreprocessBuildWithReport
    {
        public const string OutPath = "Assets/_Project/Art/Remaster/ui/Resources/UIRemaster/Credits.txt";
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Build();

        [MenuItem("Zombie Survival/Build Credits", priority = 61)]
        public static void Build()
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            var sb = new StringBuilder();
            sb.Append("# Dead Valley\n");
            string company = PlayerSettings.companyName;
            if (!string.IsNullOrEmpty(company) && company != "DefaultCompany") sb.Append("Made by|").Append(company).Append('\n');
            sb.Append("Typeface|Barlow Condensed, The Barlow Project Authors (SIL OFL 1.1)\n");
            sb.Append("Map data|© OpenStreetMap contributors (ODbL); EU-DEM elevation\n");

            var files = new List<string>();
            string credits = Path.Combine(root, "Credits");
            if (Directory.Exists(credits)) files.AddRange(Directory.GetFiles(credits, "*.md").OrderBy(f => f, StringComparer.Ordinal));
            string source = Path.Combine(root, "SourceAssets");
            if (Directory.Exists(source)) files.AddRange(Directory.GetFiles(source, "CREDITS.md", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal));
            int entries = 0;
            foreach (var f in files) entries += Parse(File.ReadAllLines(f), sb);
            sb.Append("# Thank you for playing\n> Every asset author above made this possible. Their work is used under the licence shown.\n");

            string text = sb.ToString();
            string full = Path.Combine(root, OutPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            // write only when the bytes change, so the importer is not woken for nothing
            if (!File.Exists(full) || File.ReadAllText(full) != text)
            {
                File.WriteAllText(full, text, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(OutPath);
            }
            Debug.Log($"[Credits] {files.Count} credit files, {entries} entries -> {OutPath}");
        }

        public static void Batch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static readonly string[] NameCols = { "title", "asset", "pack", "model", "files", "file", "folder", "name", "use in the game" };
        static readonly Regex FreesoundFile = new Regex(@"^\d+__[^_]+__(.+)\.\w+$", RegexOptions.CultureInvariant);
        static readonly string[] AuthorCols = { "author", "authors", "creator", "by", "source" };
        static readonly string[] LicenceCols = { "licence", "license" };

        static int Parse(string[] lines, StringBuilder sb)
        {
            int count = 0;
            string[] header = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("|"))
                {
                    var cells = line.Trim('|').Split('|').Select(c => Clean(c)).ToArray();
                    if (cells.All(c => Regex.IsMatch(c, @"^:?-{2,}:?$") || c.Length == 0)) continue;   // the separator row
                    if (header == null) { header = cells.Select(c => c.ToLowerInvariant()).ToArray(); continue; }
                    string name = Pick(header, cells, NameCols), author = Pick(header, cells, AuthorCols), lic = Pick(header, cells, LicenceCols);
                    if (string.IsNullOrEmpty(name)) name = cells.FirstOrDefault(c => c.Length > 0) ?? "";
                    // freesound file names carry the sound's title: "427592__author__9mm-pistol-shot.wav"
                    var fm = FreesoundFile.Match(name);
                    if (fm.Success) name = fm.Groups[1].Value.Replace('-', ' ').Replace('_', ' ');
                    if (name.Length > 72) name = name.Substring(0, 69).TrimEnd(' ', ',') + "...";
                    string detail = string.Join(" · ", new[] { author, lic }.Where(x => !string.IsNullOrEmpty(x)));
                    if (detail.Length > 110) detail = detail.Substring(0, 107).TrimEnd(' ', ',') + "...";
                    if (name.Length == 0) continue;
                    sb.Append(name).Append('|').Append(detail).Append('\n');
                    count++;
                    continue;
                }
                header = null;
                if (line.StartsWith("#"))
                {
                    // headings lose their bracketed asides ("Sounds (SourceAssets/Sounds)", dates)
                    string h = Clean(Regex.Replace(line.TrimStart('#'), @"\([^)]*\)", ""));
                    if (h.Length > 0) sb.Append("# ").Append(h).Append('\n');
                }
                else if (line.StartsWith("- ") || line.StartsWith("* "))
                {
                    string b = Clean(line.Substring(2));
                    if (b.Length > 0 && b.Length < 160) { sb.Append(b).Append("|\n"); count++; }
                }
                // prose paragraphs are notes for developers, wrapped over several lines: not for the roll
            }
            return count;
        }

        static string Pick(string[] header, string[] cells, string[] names)
        {
            foreach (var n in names)
            {
                int i = Array.FindIndex(header, h => h == n || h.StartsWith(n + " "));
                if (i >= 0 && i < cells.Length && cells[i].Length > 0) return cells[i];
            }
            return "";
        }

        /// <summary>Markdown to plain text: links keep their words, bare URLs and emphasis marks go.</summary>
        static string Clean(string s)
        {
            s = Regex.Replace(s, @"\[([^\]]*)\]\([^)]*\)", "$1");
            s = Regex.Replace(s, @"https?://\S+", "");
            s = s.Replace("**", "").Replace("`", "").Replace("|", "/").Replace("\\", "");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            s = s.Trim(' ', '-', ',', ';');
            // a bracket opened and never closed (the URL inside it was removed): close it
            if (s.Count(ch => ch == '(') > s.Count(ch => ch == ')')) s += ")";
            return s.Replace("()", "").Replace(" )", ")").Trim();
        }
    }

    /// <summary>Import rules for the UI stream's textures: full quality, mipmapped (they are drawn scaled), clamped
    /// unless they are meant to tile (the grunge map).</summary>
    public class UITextureImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/Remaster/ui/", StringComparison.Ordinal)) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.wrapMode = assetPath.Contains("Grunge") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.maxTextureSize = 2048;
        }
    }
}
