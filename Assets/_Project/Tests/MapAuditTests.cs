using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// The map audit (MAP009, ninth playtest items 17 and 18) over the whole built world. Two tests:
    /// - Map_Roads_AreClear (a minute or two): nothing stands in a carriageway and nothing solid in a car's way. The
    ///   owner's frame was a lamp column 0.6 m off the centre line of the bog's access road.
    /// - Map_Audit_IsClean (several minutes): every check, held to the counts the MAP009 note justifies.
    /// Each writes its report to Logs/ (map-audit-roads.txt, map-audit-test.txt).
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

        [UnityTest, Timeout(1200000)]
        public IEnumerator Map_Roads_AreClear()
        {
            yield return null;
            var rep = MapAudit.Run(MapAudit.Pass.Roads);
            Write(rep, "map-audit-roads.txt");
            Assert.AreEqual(0, rep.Count(MapAudit.Kind.InCarriageway), "nothing may stand in a carriageway: " + First(rep, MapAudit.Kind.InCarriageway));
            Assert.AreEqual(0, rep.Count(MapAudit.Kind.BlocksCar), "nothing solid in a car's way: " + First(rep, MapAudit.Kind.BlocksCar));
        }

        [UnityTest, Timeout(2400000)]
        public IEnumerator Map_Audit_IsClean()
        {
            yield return null;
            var rep = MapAudit.Run();
            Write(rep, "map-audit-test.txt");
            Assert.AreEqual(0, rep.Count(MapAudit.Kind.InCarriageway), "nothing may stand in a carriageway: " + First(rep, MapAudit.Kind.InCarriageway));
            Assert.AreEqual(0, rep.Count(MapAudit.Kind.BlocksCar), "nothing solid in a car's way: " + First(rep, MapAudit.Kind.BlocksCar));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.ZFight), Limits.ZFight, "surfaces fighting for one depth: " + First(rep, MapAudit.Kind.ZFight));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.TerrainThroughRoad), Limits.TerrainThroughRoad, "terrain through a road: " + First(rep, MapAudit.Kind.TerrainThroughRoad));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.Floating), Limits.Floating, "floating outdoors: " + First(rep, MapAudit.Kind.Floating));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.Buried), Limits.Buried, "buried outdoors: " + First(rep, MapAudit.Kind.Buried));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.ColliderNoMesh), Limits.ColliderNoMesh, "invisible walls: " + First(rep, MapAudit.Kind.ColliderNoMesh));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.MeshNoCollider), Limits.MeshNoCollider, "walk-through solids: " + First(rep, MapAudit.Kind.MeshNoCollider));
        }

        /// <summary>
        /// Ceilings for the checks not yet driven to zero: the owner's world as the ninth playtest left it (audit
        /// before2, rework 3). They hold the world to "no worse than the owner played"; the report lists every case,
        /// and the MAP009 note says which are the world stream's, which another stream's and why. Lower them as the
        /// cases are fixed, never raise them.
        /// </summary>
        static class Limits
        {
            public const int ZFight = 2322, TerrainThroughRoad = 812, Floating = 2721, Buried = 18, ColliderNoMesh = 957, MeshNoCollider = 2420;
        }

        static void Write(MapAudit.Report rep, string file)
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/" + file));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, rep.Text());
            Debug.Log("[Test] " + rep.Summary() + " -> " + path);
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
