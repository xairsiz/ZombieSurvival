using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// The map audit (MAP009, ninth playtest items 17 and 18) over the whole built world: nothing standing in a
    /// carriageway or in a car's way, nothing floating or buried outdoors, no surfaces fighting for the same depth,
    /// no terrain through a road, no invisible walls and no walk-through solids. Writes Logs/map-audit-test.txt.
    /// The limits are the counts justified in the MAP009 note (Rework 3 - World); everything else must be zero.
    /// </summary>
    public class MapAuditTests
    {
        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsInactive.Exclude)) s.enabled = false;
            yield return null;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Map_Audit_IsClean()
        {
            yield return null;
            var rep = MapAudit.Run();
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/map-audit-test.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, rep.Text());
            Debug.Log("[Test] " + rep.Summary() + " -> " + path);
            // the owner's frame: a lamp column 0.6 m off the bog road's centre line
            Assert.AreEqual(0, rep.Count(MapAudit.Kind.InCarriageway), "nothing may stand in a carriageway: " + First(rep, MapAudit.Kind.InCarriageway));
            Assert.AreEqual(0, rep.Count(MapAudit.Kind.BlocksCar), "nothing solid in a car's way: " + First(rep, MapAudit.Kind.BlocksCar));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.ZFight), Limits.ZFight, "surfaces fighting for one depth: " + First(rep, MapAudit.Kind.ZFight));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.TerrainThroughRoad), Limits.TerrainThroughRoad, "terrain through a road: " + First(rep, MapAudit.Kind.TerrainThroughRoad));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.Floating), Limits.Floating, "floating outdoors: " + First(rep, MapAudit.Kind.Floating));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.Buried), Limits.Buried, "buried outdoors: " + First(rep, MapAudit.Kind.Buried));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.ColliderNoMesh), Limits.ColliderNoMesh, "invisible walls: " + First(rep, MapAudit.Kind.ColliderNoMesh));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.MeshNoCollider), Limits.MeshNoCollider, "walk-through solids: " + First(rep, MapAudit.Kind.MeshNoCollider));
        }

        /// <summary>Justified remainders (see the MAP009 note); zero where nothing is justified.</summary>
        static class Limits
        {
            public const int ZFight = 0, TerrainThroughRoad = 0, Floating = 0, Buried = 0, ColliderNoMesh = 0, MeshNoCollider = 0;
        }

        static string First(MapAudit.Report rep, MapAudit.Kind k)
        {
            var sb = new System.Text.StringBuilder();
            int n = 0;
            foreach (var f in rep.Of(k)) { if (f.deliberate) continue; sb.Append("\n  ").Append(f); if (++n >= 12) break; }
            return sb.ToString();
        }
    }
}
