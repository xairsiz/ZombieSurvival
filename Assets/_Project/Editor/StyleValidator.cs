using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The master plan's name for the style gate (ART2, wave 0): the same checks as <see cref="StyleAudit"/>, written
    /// to Logs/style-validator.txt and .json as well. Batch: -executeMethod ZS.EditorTools.StyleValidator.RunBatch
    /// (exits 1 on FAIL, so a merge job can gate on it). StyleAudit.Batch stays for review runs (exit 0 unless
    /// -styleAuditStrict).
    /// </summary>
    public static class StyleValidator
    {
        [MenuItem("Zombie Survival/Graphics/Validate Style (gate)")]
        public static void Menu() => Run();

        public static string Run()
        {
            if (!EditorSceneManager.GetActiveScene().path.EndsWith("Prototype.unity")) EditorSceneManager.OpenScene(PrototypeBuilder.ScenePath);
            string summary = StyleAudit.Run();
            foreach (var (from, to) in new[] { ("style-audit.txt", "style-validator.txt"), ("style-audit.json", "style-validator.json") })
                if (File.Exists("Logs/" + from)) File.Copy("Logs/" + from, "Logs/" + to, true);
            Debug.Log("[StyleValidator] " + summary);
            return summary;
        }

        public static void RunBatch()
        {
            try { EditorApplication.Exit(Run().StartsWith("PASS") ? 0 : 1); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(2); }
        }
    }
}
