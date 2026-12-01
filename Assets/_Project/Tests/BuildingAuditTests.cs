using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// MAP010 (ninth playtest items 13 and 16): the building audit over the built world. The owner saw flat green and
    /// white panels in the bog's reserve centre, one of them across the front door, the office partition standing in the
    /// veranda door, planks floating off the walls and pieces sticking out of walls. <see cref="BuildingAudit"/> measures
    /// all four over every building: Morriston's kit buildings (their drawn shells and front doors) and the sections'
    /// own buildings (their registered footprints and doorways).
    /// </summary>
    public class BuildingAuditTests
    {
        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
        }

        static List<Transform> Roots()
        {
            var roots = new List<Transform>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if ((t.name == "Buildings" || t.name.StartsWith("Region_")) && !roots.Contains(t)) roots.Add(t);
            roots.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return roots;
        }

        [UnityTest, Timeout(900000)]   // the whole town is probed: about two minutes in batch mode
        public IEnumerator Buildings_HaveNoFlatPanels_BlockedDoors_FloatingBoards_OrStrayColliders()
        {
            yield return null;
            // boards are checked on the sections' own buildings; the kit's are merged into one mesh per building, where
            // a piece's supports are in its own mesh and can't be told apart (sample 0)
            var rep = BuildingAudit.Run(Roots(), 0, 80);
            Debug.Log($"[Test] building audit: {rep.Summary()}");
            Debug.Log($"[Test] building audit, flat faces by holder:{rep.FlatList()}");
            Debug.Log($"[Test] building audit, floating boards by holder:{rep.FloatingList()}");
            foreach (var n in rep.notes) Debug.Log($"[Test] building audit: {n}");
            Assert.Greater(rep.buildings, 1000, "the kit buildings were not found");
            Assert.GreaterOrEqual(rep.footprints, 3, "the reserve centre and the two hides should register their shells");
            Assert.Greater(rep.doors, 900, "every enterable building's doorway should be audited");
            Assert.AreEqual(0, rep.flatFaces, "no flat untextured face of 0.5 m2 or more on a building (the reserve centre's green and white boards)");
            Assert.AreEqual(0, rep.doorsBlockedDrawn, "no drawn mesh may cross a doorway (the green board over the reserve centre's front door)");
            Assert.AreEqual(0, rep.doorsBlockedSolid, "no collider may stand in a doorway (the office partition in the veranda door)");
            Assert.Greater(rep.boards, 50, "the board check found too few boards to mean anything");
            Assert.AreEqual(0, rep.boardsFloating, "every plank and board must touch a surface at both ends (the planks off the reserve centre's east wall)");
            Assert.AreEqual(0, rep.collidersProtruding, "no collider may stand more than 5 cm outside its building's walls");
            Assert.Greater(rep.collidersFaceChecked, 50000, "the colliders' faces were not checked");
            // every searchable crate stood in an invisible 1 m cube (BuildKit.Container's default BoxCollider): 22 on
            // the world built before the fix
            Assert.AreEqual(0, rep.collidersInvisible, "no collider may have nothing drawn on any of its faces (an invisible wall you can hit)");
            // tenth playtest ("yellow rectangles floating inside the house"): the staff room's flat notice in front of every
            // shop's back window, the food shops' menu board over the staff door; 239 of 285 sheets on the world built
            // before the fix. Every sheet hung on an interior wall must have the wall behind its middle and its corners
            Assert.Greater(rep.panels, 100, "the wall-panel check found too few hung sheets to mean anything");
            Assert.AreEqual(0, rep.panelsOffWall, "every notice, poster, map and menu must hang on a wall, not over a window or a door or off the wall");
        }
    }
}
