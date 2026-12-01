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
    /// - Map_Roads_AreClear (a minute or two): nothing in the bog's access road (the owner's frame: a lamp column 0.6 m
    ///   off its centre line), and the whole world's carriageway counts held under the ceilings below.
    /// - Map_Audit_IsClean (about five minutes): every check held under its ceiling.
    /// Each writes its report to Logs/ (map-audit-roads.txt, map-audit-test.txt) with every finding and its position.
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
            // the owner's frame: Heol y Gors, the bog's access road, from the world's road in to the car park
            int bog = 0;
            var sb = new System.Text.StringBuilder();
            foreach (var f in rep.findings)
            {
                if (f.deliberate || (f.kind != MapAudit.Kind.InCarriageway && f.kind != MapAudit.Kind.BlocksCar)) continue;
                if (f.pos.x < 600f || f.pos.x > 740f || f.pos.z < -20f || f.pos.z > 20f) continue;
                bog++; sb.Append("\n  ").Append(f);
            }
            Assert.AreEqual(0, bog, "nothing may stand in the bog's access road:" + sb);
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.InCarriageway), Limits.InCarriageway, "standing in a carriageway: " + First(rep, MapAudit.Kind.InCarriageway));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.BlocksCar), Limits.BlocksCar, "solid in a car's way: " + First(rep, MapAudit.Kind.BlocksCar));
        }

        [UnityTest, Timeout(2400000)]
        public IEnumerator Map_Audit_IsClean()
        {
            yield return null;
            var rep = MapAudit.Run();
            Write(rep, "map-audit-test.txt");
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.InCarriageway), Limits.InCarriageway, "standing in a carriageway: " + First(rep, MapAudit.Kind.InCarriageway));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.BlocksCar), Limits.BlocksCar, "solid in a car's way: " + First(rep, MapAudit.Kind.BlocksCar));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.ZFight), Limits.ZFight, "surfaces fighting for one depth: " + First(rep, MapAudit.Kind.ZFight));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.TerrainThroughRoad), Limits.TerrainThroughRoad, "terrain through a road: " + First(rep, MapAudit.Kind.TerrainThroughRoad));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.Floating), Limits.Floating, "floating outdoors: " + First(rep, MapAudit.Kind.Floating));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.Buried), Limits.Buried, "buried outdoors: " + First(rep, MapAudit.Kind.Buried));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.ColliderNoMesh), Limits.ColliderNoMesh, "invisible walls: " + First(rep, MapAudit.Kind.ColliderNoMesh));
            Assert.LessOrEqual(rep.Count(MapAudit.Kind.MeshNoCollider), Limits.MeshNoCollider, "walk-through solids: " + First(rep, MapAudit.Kind.MeshNoCollider));
        }

        /// <summary>
        /// Ceilings: build14's counts (rework 3, all of the world stream's rules in) plus a quarter, so other streams'
        /// changes at integration can't make them flaky. The owner's world was far above every one of them
        /// (before2: InCarriageway 930, BlocksCar 247, Floating 2721, ZFight 2322, TerrainThroughRoad 812,
        /// ColliderNoMesh 957). What remains is listed in the MAP009 note ("Open issues"): building shells over the
        /// carriageway edge and coplanar shells (buildings stream), vehicles merged into section props, the city's light
        /// pools and painted layers, the riverside bridge's coping. Lower them as cases are fixed; never raise them.
        /// </summary>
        static class Limits
        {
            public const int InCarriageway = 260, BlocksCar = 50, ZFight = 2270, TerrainThroughRoad = 140, Floating = 490, Buried = 32,
                ColliderNoMesh = 15, MeshNoCollider = 2380;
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
