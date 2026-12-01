using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>Smoke tests that load the real Morriston scene and exercise the core loop.</summary>
    public class GameplayTests
    {
        GameManager gm;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            gm = GameManager.I;
            Assert.IsNotNull(gm, "GameManager missing");
            gm.Mastery.saveToDisk = false;
            gm.Mastery.ResetAll();
            gm.Skills.saveToDisk = false;
            gm.Skills.ResetAll();
            if (DayNightCycle.I) DayNightCycle.I.SetDay(1);
            gm.Stats.GodMode = true;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsSortMode.None)) s.enabled = false;
            yield return null;
        }

        /// <summary>
        /// The town's road network. The scene holds several groups named "Roads" (Morriston's, the funfair seafront's,
        /// the riverside town's), and GameObject.Find returns whichever comes first: after the rework 2 merge that was
        /// one without colliders, and every car test failed with "no clear lane" (integration, 2026-12-01). The group
        /// with the most mesh colliders is Morriston's.
        /// </summary>
        public static GameObject MainRoads()
        {
            GameObject best = null;
            int bestN = -1;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Roads") continue;
                int n = t.GetComponentsInChildren<MeshCollider>().Length;
                if (n > bestN) { bestN = n; best = t.gameObject; }
            }
            return best;
        }

        /// <summary>
        /// A car is 1.9 m wide: a driving lane must be clear across that width at bumper height, not only for the 0.9 m
        /// probe a walking lane uses. Rework 2's streets have rows of parked cars, bollards and benches, and the run-down
        /// test's second car met one at 50 km/h (integration, 2026-12-01). Hits on the road surface itself (a rising
        /// street) don't count.
        /// </summary>
        public static bool CarWidthClear(Vector3 from, Vector3 to, GameObject roads)
        {
            Vector3 p0 = from + Vector3.up * 0.55f, p1 = to + Vector3.up * 0.55f;
            Vector3 d = p1 - p0;
            if (d.sqrMagnitude < 0.01f) return true;
            foreach (var h in Physics.BoxCastAll(p0, new Vector3(1.1f, 0.3f, 0.1f), d.normalized, Quaternion.LookRotation(d.normalized), d.magnitude, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                if (!(roads && h.collider.transform.IsChildOf(roads.transform))) return false;
            return true;
        }

        /// <summary>
        /// Finds a stretch of open street with nothing blocking it (cars, walls, bins...). The first version only
        /// looked at chest height, so a lane along a pavement with wheelie bins passed (a test zombie spawned on a
        /// bin, the test car was blocked by one): it now also sweeps at knee height. <paramref name="onRoad"/> also
        /// requires both ends to be on a road.
        /// </summary>
        Vector3 Lane(float dist, out Vector3 dir, bool onRoad = false)
        {
            var starts = new List<Transform>();
            if (gm.firstSpawn) starts.Add(gm.firstSpawn);
            if (gm.spawnPoints != null) starts.AddRange(gm.spawnPoints);
            var roads = onRoad ? MainRoads() : null;
            bool OnRoad(Vector3 at)
            {
                foreach (var h in Physics.RaycastAll(at + Vector3.up * 3f, Vector3.down, 6f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (roads && h.collider.transform.IsChildOf(roads.transform)) return true;
                return false;
            }
            foreach (var s in starts)
            {
                for (float ang = 0; ang < 360; ang += 20)
                for (float back = 0; back < 40; back += 8)
                {
                    dir = Quaternion.Euler(0, ang, 0) * Vector3.forward;
                    Vector3 a0 = s.position - dir * back;
                    if (!NavMesh.SamplePosition(a0, out var ha, 1.5f, NavMesh.AllAreas)) continue;
                    if (!NavMesh.SamplePosition(ha.position + dir * dist, out var hb, 1.5f, NavMesh.AllAreas)) continue;
                    if (Mathf.Abs(hb.position.y - ha.position.y) > 2.5f) continue;
                    if (Physics.Linecast(ha.position + Vector3.up * 1.5f, hb.position + Vector3.up * 1.4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CheckSphere(ha.position + Vector3.up * 1f, 0.6f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    // knee height too: bins, low walls, benches
                    Vector3 flat = hb.position - ha.position; flat.y = 0f;
                    if (Physics.SphereCast(ha.position + Vector3.up * 0.75f, 0.45f, flat.normalized, out _, flat.magnitude, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    if (onRoad && (!OnRoad(ha.position) || !OnRoad(hb.position) || !OnRoad((ha.position + hb.position) * 0.5f))) continue;
                    if (onRoad && !CarWidthClear(ha.position, hb.position, roads)) continue;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(hb.position, ha.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    return ha.position;
                }
            }
            Assert.Fail("no clear lane found on the map");
            dir = Vector3.forward;
            return Vector3.zero;
        }

        ItemStack Give(string id, int amount = 1)
        {
            var def = gm.database.Get(id);
            Assert.IsNotNull(def, "missing item " + id);
            var s = new ItemStack(def, amount) { durability = 1f };
            if (def is WeaponDefinition w && w.IsFirearm) s.ammo = w.magSize;
            Assert.AreEqual(0, gm.Inventory.TryAdd(s));
            for (int i = gm.Inventory.Capacity - 1; i >= 0; i--)
                if (gm.Inventory.Get(i)?.def == def) return gm.Inventory.Get(i);
            Assert.Fail("item not found in inventory after adding");
            return null;
        }

        static string Describe(Zombie z, Vector3 player)
        {
            Vector3 eye = z.transform.position + Vector3.up * 1.6f;
            bool blocked = Physics.Linecast(eye, player + Vector3.up * 1.4f, out var hit, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            return $"state={z.CurrentState} onNavMesh={z.Agent.isOnNavMesh} dist={Vector3.Distance(z.transform.position, player):0.0} losBlockedBy={(blocked ? hit.collider.name : "none")}";
        }

        [UnityTest]
        public IEnumerator Scene_HasLootPrefabsAndNavMesh()
        {
            Assert.IsNotNull(gm.Player);
            Assert.IsNotNull(Terrain.activeTerrain, "Unity terrain missing");
            Assert.IsNotNull(gm.zombieLibrary, "zombie prefabs missing");
            Assert.Greater(Object.FindObjectsByType<WorldItem>(FindObjectsSortMode.None).Length, 40, "loot should spawn around the map");
            Assert.Greater(Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None).Length, 100);
            Assert.IsNotNull(gm.database.Get("glock").icon, "item icons missing");
            // zombies can walk from the spawn into an open terraced house
            var open = GameObject.Find("Terraces")?.transform;
            Transform house = null;
            if (open) foreach (Transform t in open) if (t.name.StartsWith("Terrace_Open")) { house = t; break; }
            Assert.IsNotNull(house, "no enterable terraced house");
            Assert.IsTrue(NavMesh.SamplePosition(house.TransformPoint(new Vector3(0.5f, 0.1f, 1.6f)), out var inside, 1.0f, NavMesh.AllAreas), "no navmesh inside the house");
            NavMesh.SamplePosition(gm.firstSpawn.position, out var start, 3f, NavMesh.AllAreas);
            var path = new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(start.position, inside.position, NavMesh.AllAreas, path));
            if (path.status != NavMeshPathStatus.PathComplete)
            {
                // say where the walk stops and what solid things stand there (Doors_AreClearAndEnterable checks every door)
                var c = path.corners;
                var end = c.Length > 0 ? c[c.Length - 1] : start.position;
                Debug.Log($"[Test] nav: {house.name}, inside {inside.position}, start {start.position}, path stops at {end}, {Vector3.Distance(end, inside.position):0.0} m short");
                foreach (var col in Physics.OverlapSphere(end, 5f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    var t = col.transform; string chain = t.name;
                    for (int up = 0; up < 3 && t.parent; up++) { t = t.parent; chain = t.name + "/" + chain; }
                    Debug.Log($"[Test] nav: near the stop {chain} at {col.bounds.center}, size {col.bounds.size}");
                }
                CaptureFrom(end + Vector3.up * 14f + (end - start.position).normalized * 6f, end, "nav_partial_overhead");
            }
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "zombies can't walk into houses");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Doors_AreClearAndEnterable()
        {
            // a reshuffled map put a bus stop and a wheelie bin on the safehouse doorstep: the game would have started
            // with the player shut in. Every front door needs a clear lane out to the street, and every enterable
            // building (open terraces, shops, bungalows, the safehouse) must be walkable from the street through it.
            yield return null;
            Physics.SyncTransforms();
            var buildings = GameObject.Find("Buildings");
            var roads = MainRoads();
            Assert.IsNotNull(buildings);
            int doors = 0, clear = 0, enterable = 0, walkIn = 0, logged = 0, walkInFails = 0, bungalowShot = 0;
            bool safeFound = false, safeClear = false, safeWalk = false;
            foreach (var t in buildings.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "DoorMarker") continue;
                var house = t.parent;
                doors++;
                Vector3 fwd = house.forward;
                // the lane in front of the door: 1.8 m out, 1 m wide, knee to head height; anything solid there that is
                // not part of the house itself (or the ground) blocks it
                string by = null;
                foreach (var c in Physics.OverlapBox(t.position + fwd * 1.1f + Vector3.up * 1.05f, new Vector3(0.5f, 0.6f, 0.9f), house.rotation, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    if (c.transform.IsChildOf(house) || c is TerrainCollider || (roads && c.transform.IsChildOf(roads.transform))) continue;
                    by = c.name + " (" + (c.transform.parent ? c.transform.parent.name : "") + ")";
                    break;
                }
                if (by == null) clear++;
                else if (logged++ < 12) Debug.Log($"[Test] door of {house.name} at {t.position} blocked by {by}");

                string n = house.name;
                bool open = n.StartsWith("Terrace_Open") || n.StartsWith("Safehouse") || n.StartsWith("Shop_") || n.StartsWith("Bungalow");
                bool inOk = false;
                if (open)
                {
                    enterable++;
                    if (NavMesh.SamplePosition(t.position + fwd * 1.4f, out var o, 1.0f, NavMesh.AllAreas) &&
                        NavMesh.SamplePosition(t.position - fwd * 1.6f, out var i, 1.0f, NavMesh.AllAreas))
                    {
                        var path = new NavMeshPath();
                        inOk = NavMesh.CalculatePath(o.position, i.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                    }
                    if (inOk) walkIn++;
                    else
                    {
                        if (logged++ < 12) Debug.Log($"[Test] can't walk in through the door of {n} at {t.position}");
                        if (walkInFails++ == 0)
                        {
                            CaptureFrom(t.position + fwd * 5f + house.right * 2f + Vector3.up * 1.7f, t.position + Vector3.up * 0.8f, "door_not_walkable");
                            CaptureFrom(t.position + fwd * 3f + Vector3.up * 9f, t.position, "door_not_walkable_above");
                        }
                    }
                }
                if (n.StartsWith("Safehouse"))
                {
                    safeFound = true; safeClear = by == null; safeWalk = inOk;
                    CaptureFrom(t.position + fwd * 6f + house.right * 1.5f + Vector3.up * 1.7f, t.position + Vector3.up * 1.1f, "safehouse_front_door");
                }
                // a bungalow's front door: the brick band along its front ran straight across the doorway (sixth playtest)
                if (n.StartsWith("Bungalow") && bungalowShot++ == 0)
                    CaptureFrom(t.position + fwd * 4.5f + house.right * 0.8f + Vector3.up * 1.5f, t.position + Vector3.up * 0.7f, "bungalow_front_door");
            }
            Debug.Log($"[Test] doors {doors}, lane clear {clear}; enterable {enterable}, walkable in {walkIn}; safehouse clear {safeClear}, walkable {safeWalk}");

            // houses lifted to their pavement on steep streets: photograph the biggest lift from the street and from
            // the side, so a gap under a wall or a floating garden wall would show
            Transform most = null; float mostLift = 0f; int lifted = 0;
            foreach (var t in buildings.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("RaisedDoorstep ")) continue;
                lifted++;
                if (float.TryParse(t.name.Substring(15), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lift) && lift > mostLift) { mostLift = lift; most = t.parent; }
            }
            Debug.Log($"[Test] houses lifted to their pavement: {lifted}, most {mostLift:0.00} m{(most ? " (" + most.name + ")" : "")}");
            if (most)
            {
                CaptureFrom(most.position + most.forward * 9f + most.right * 3f + Vector3.up * 2f, most.position + Vector3.up * 1f, "raised_house_front");
                // terraces are joined at the sides, so the second view is from high in the back garden
                CaptureFrom(most.position - most.forward * 12f + most.right * 3f + Vector3.up * 6f, most.position + Vector3.up * 0.5f, "raised_house_back");
            }
            Assert.IsTrue(safeFound, "the safehouse has no door marker");
            Assert.IsTrue(safeClear && safeWalk, "the safehouse door must be clear and walkable: the game starts inside");
            Assert.Greater(doors, 200, "every house should have a door marker");
            Assert.GreaterOrEqual(clear, doors * 0.98f, "front doors should have a clear lane to the street");
            Assert.GreaterOrEqual(walkIn, enterable * 0.95f, "enterable buildings should be walkable from the street");
        }

        [UnityTest]
        public IEnumerator Houses_HaveRealDepth_AndDetailLevels()
        {
            // eighth playtest: "the models around still look like they were made from silly Unity polys": box houses with
            // dark panels laid on their faces. The building kit (MAP007) sets every window in a real reveal and gives
            // every building three detail levels. This probes the drawn mesh (not a collider): a ray from the street must
            // reach a front window's glass at least 14 cm behind the plain wall beside it.
            yield return null;
            var terraces = GameObject.Find("Terraces");
            Assert.IsNotNull(terraces, "no Terraces group");
            int kit = 0, lods = 0, probed = 0, recessed = 0;
            foreach (Transform h in terraces.transform)
            {
                // kit buildings: the LOD0/LOD1/LOD2 nodes (the empty "KitV2" marker does not survive the prefab merge)
                if (!h.Find("KitV2") && !h.Find("LOD0")) continue;
                kit++;
                var lg = h.GetComponent<LODGroup>();
                if (lg && lg.lodCount == 3) lods++;
                if (probed >= 16 || h.name.StartsWith("Terrace_Open") || !h.name.StartsWith("Terrace_") || !lg) continue;
                var temp = new List<MeshCollider>();
                foreach (var r in lg.GetLODs()[0].renderers)
                {
                    var mf = r ? r.GetComponent<MeshFilter>() : null;
                    if (!mf || !mf.sharedMesh) continue;
                    var mc = r.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    temp.Add(mc);
                }
                Physics.SyncTransforms();
                Vector3 fwd = h.forward;
                float Depth(Vector3 local)
                {
                    var o = h.TransformPoint(local) + fwd * 3f;
                    float best = float.MaxValue;
                    foreach (var mc in temp)
                        if (mc.Raycast(new Ray(o, -fwd), out var hit, 6f)) best = Mathf.Min(best, hit.distance);
                    return best - 3f;
                }
                // the first-floor window over the ground window (off its centre bar), and plain wall between door and window
                float win = Depth(new Vector3(1.15f, 4.0f, 4.3f)), wall = Depth(new Vector3(-0.42f, 1.4f, 4.3f));
                probed++;
                if (win - wall >= 0.14f && win < 1f) recessed++;
                else Debug.Log($"[Test] {h.name}: window glass {win:0.000} m, wall {wall:0.000} m behind the front line");
                foreach (var mc in temp) Object.Destroy(mc);
            }
            Debug.Log($"[Test] kit terraces {kit}, with three detail levels {lods}; windows probed {probed}, recessed {recessed}");
            Assert.Greater(kit, 200, "the terraced houses should be built from the building kit");
            Assert.GreaterOrEqual(lods, kit, "every kit house needs its three detail levels");
            Assert.GreaterOrEqual(probed, 8, "too few closed terraces to probe");
            // boarded windows (about one in ten upstairs) sit on the face: most, not all, must be recessed
            Assert.GreaterOrEqual(recessed, probed * 0.7f, "front windows should sit in real reveals, not on the wall");
        }

        [UnityTest]
        public IEnumerator Cabinet_OpensStorageTab_AndItemsCanBeTaken()
        {
            LootContainer cab = null;
            foreach (var c in Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None))
                if (c.containerName == "Kitchen Cabinet" && !(c is CorpseLoot)) { cab = c; break; }
            Assert.IsNotNull(cab, "no kitchen cabinet found");
            cab.emptyChance = 0f; cab.minItems = 2; cab.maxItems = 2; cab.weaponPartsChance = 1f;
            gm.Player.Teleport(cab.transform.position + cab.transform.forward * 1.2f, 0f);
            yield return null;
            cab.Interact(gm.Interactor);
            Assert.IsTrue(cab.Searched);
            Assert.AreEqual(cab, gm.OpenedContainer, "searching should open the storage tab");
            Assert.IsTrue(gm.InventoryOpen);
            Assert.GreaterOrEqual(cab.items.Count, 2);
            Assert.IsTrue(cab.items.Exists(s => s.def.id == "weapon_parts"), "bonus weapon parts roll missing");
            // each unit of a counter is its own container
            Assert.Greater(cab.transform.parent.GetComponentsInChildren<LootContainer>().Length, 1, "counter units should be separate cabinets");
            var first = cab.items[0];
            int before = gm.Inventory.Count(first.def);
            gm.Inventory.TryAdd(cab.TakeAt(0));
            Assert.Greater(gm.Inventory.Count(first.def), before);
            gm.InventoryOpen = false;
            Assert.IsNull(gm.OpenedContainer);
        }

        // (rework 3b) 136-158 s alone, and over the default 180 s with three Unity jobs on the PC (wpn-3b-t3)
        [UnityTest, Timeout(360000)]
        public IEnumerator Viewmodel_RiggedArms_DrawFireReload()
        {
            // fifth playtest: "I've told you for five prompts to change the hands; realistic hands, realistic gun
            // models" (ART001, WPN003). The AK, pistol, SMG and pump shotgun are animated arms-and-gun rigs (Cransh's
            // FPS packages): the clips follow the game's own timers, the procedural box arms are gone.
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var cants = new Dictionary<string, float>();
            foreach (var id in new[] { "ak47", "glock", "deagle", "revolver", "uzi", "pump_shotgun" })
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id} should be held as an animated arms-and-gun rig");
                cants[id] = rig.holdCant;
                Assert.IsNotNull(rig.animator, $"{id}: rig without an Animator");
                Assert.AreEqual(AnimatorCullingMode.AlwaysAnimate, rig.animator.cullingMode, $"{id}: the rig must animate even when nothing renders");
                yield return new WaitForSeconds(0.6f);
                foreach (var n in new[] { "ArmR", "ArmL", "ArmRHand", "ArmLHand" })
                {
                    var arm = GameObject.Find(n);
                    Assert.IsTrue(arm == null || !arm.activeInHierarchy, $"{id}: the procedural arm {n} should be hidden behind the rig");
                }
                // the hands are real meshes and are in front of the camera; the gun is skinned (Cransh's packages) or
                // plain meshes on the gun bone (the revolver and the Desert Eagle, fitted in Blender)
                int drawn = 0;
                foreach (var r in rig.GetComponentsInChildren<Renderer>())
                {
                    var mf = r.GetComponent<MeshFilter>();
                    Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : mf ? mf.sharedMesh : null;
                    if (r.enabled && mesh) drawn++;
                }
                Assert.Greater(drawn, 1, $"{id}: the rig should draw arms and a gun");
                // the muzzle (flash, tracers) is measured from the gun's mesh: it must be out in front of the eye
                // (the first import measured the guns as 0-0.25 m long and put the muzzle at the camera, 2026-11-29)
                var wm = rig.GetComponent<WeaponModel>();
                var camT = Camera.main.transform;
                float ahead = Vector3.Dot(wm.muzzle.position - camT.position, camT.forward);
                Debug.Log($"[Test] viewmodel {id}: muzzle {ahead:0.00} m ahead of the eye, ADS distance {wm.adsDistance:0.00}");
                Assert.That(ahead, Is.InRange(0.25f, 1.3f), $"{id}: the muzzle should be in front of the eye, at the end of the barrel");
                // the visible gun lies along the bore the aiming uses (the Desert Eagle was once fitted 18 degrees
                // nose-down against the hidden slide it aims with, and its hands covered the sights; a tall rear
                // sight tower reads a few degrees down on a sound gun, the SMG 5)
                Assert.Greater(rig.sightSlope, -10f, $"{id}: the sights run down the bore: the gun is pitched in the hands");
                // the grip-pose rule (seventh playtest: "the right hand looks odd, it holds the hand too upright"): the
                // back of the hand follows the grip's rake, the wrist is near straight, the forearm comes in from the
                // lower right; limits are data per weapon in the importer (the pistol read 90 deg and 43 deg before)
                Debug.Log($"[Test] viewmodel {id} grip: wrist bend {rig.wristBend:0.0} deg (limit {rig.wristLimit:0}), knuckle line {rig.knuckleRake:0.0} deg to the bore ({rig.rakeRange.x:0}-{rig.rakeRange.y:0}), forearm from the lower right {rig.forearmFromLowerRight}{(rig.handInView ? "" : " (hand never on screen)")}");
                // the re-held arms must not flicker: the first re-pose flipped the pistol's elbow between two answers 47
                // times in its idle (each 7-10 cm); normal idle motion moves it millimetres a frame
                Transform FindBone(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var f = FindBone(c, n); if (f) return f; } return null; }
                var elbowR = FindBone(rig.transform, "Forearm_R");
                if (elbowR)
                {
                    var camE = Camera.main.transform;
                    Vector3 lastE = camE.InverseTransformPoint(elbowR.position);
                    float leap = 0f;
                    for (float tE = 0f; tE < 0.6f; tE += Time.deltaTime)
                    {
                        yield return null;
                        Vector3 nowE = camE.InverseTransformPoint(elbowR.position);
                        leap = Mathf.Max(leap, (nowE - lastE).magnitude);
                        lastE = nowE;
                    }
                    Debug.Log($"[Test] viewmodel {id} idle: the right elbow's biggest step between frames {leap * 100f:0.0} cm");
                    Assert.Less(leap, 0.04f, $"{id}: the right elbow jumps between frames (the arm flips between two poses)");
                }
                if (rig.handInView)
                {
                    Assert.That(rig.wristBend, Is.InRange(0f, rig.wristLimit), $"{id}: the right wrist should be near straight");
                    Assert.That(rig.knuckleRake, Is.InRange(rig.rakeRange.x - 0.5f, rig.rakeRange.y + 0.5f), $"{id}: the back of the hand should follow the grip's rake, not stand square to the bore");
                    Assert.IsTrue(rig.forearmFromLowerRight, $"{id}: the forearm should come in from the lower right");
                }
                Capture($"viewmodel_{id}_idle");
                // props that wait for the reload clip (the shotgun's spare shell, spare magazines) are parked near the
                // camera between reloads; aiming once swung the shell into view
                if (id == "pump_shotgun") Assert.Greater(rig.reloadOnly.Length, 0, "the shotgun's spare shell should show only in reloads");
                foreach (var r in rig.reloadOnly) Assert.IsFalse(r.enabled, $"{id}: {r.name} waits for the reload and must not show now");

                // aiming squares the gun up: the bore along the view, the sights upright, the front sight on the
                // view axis (the bore was first taken from the mesh's long axis, 16-29 degrees off on the short guns)
                // the visible gun stands in the plane the aim is measured in: the revolver was fitted 19 degrees rolled
                // on its bone and aimed tilted while the bone read upright (sixth playtest)
                Assert.Less(Mathf.Abs(rig.meshRoll), 3f, $"{id}: the visible gun is rolled {rig.meshRoll:0.0} deg about its bore against the bone it's aimed by");
                gm.Weapons.DevForceAim = true;
                yield return new WaitForSeconds(0.8f);
                float boreOff = Vector3.Angle(wm.muzzle.forward, camT.forward);
                float cant = Vector3.Angle(Vector3.ProjectOnPlane(wm.muzzle.up, camT.forward), camT.up);
                // the front sight the gun carries, not the rigid anchor: the idle clip drifted the gun off the anchor and
                // the Desert Eagle's post stood beside its rear notch (sixth playtest)
                Assert.IsNotNull(rig.sightOnGun, $"{id}: no front sight on the gun bone");
                Vector3 fs = camT.InverseTransformPoint(rig.sightOnGun.position);
                Debug.Log($"[Test] viewmodel {id} aimed: bore {boreOff:0.0} deg off the view, cant {cant:0.0} deg, front sight {fs.x * 100f:0.0} cm right, {fs.y * 100f:0.0} cm up, {fs.z:0.00} m ahead");
                Debug.Log($"[Test] viewmodel {id} aimed arms (re-reach {rig.AimArms:0.00}, aim weight {rig.aimWeight:0.00}): {rig.ArmsReport(camT)}");
                Capture($"viewmodel_{id}_ads");
                // handguns are aimed along their sights (rear sight top to front sight top), long guns along the bore:
                // the Desert Eagle squared up on its bore hid its front post behind the rear sight (sixth playtest)
                float sightOff = Vector3.Angle(rig.sightOnGun.forward, camT.forward);
                // the sight picture on screen: the front sight's top and the rear sight's top, pixels from the middle
                var camC = Camera.main;
                Vector3 fsS = camC.WorldToScreenPoint(rig.sightOnGun.position), rsS = rig.rearSightOnGun ? camC.WorldToScreenPoint(rig.rearSightOnGun.position) : fsS;
                Vector2 mid = new Vector2(camC.pixelWidth * 0.5f, camC.pixelHeight * 0.5f);
                Debug.Log($"[Test] viewmodel {id} sight picture ({camC.pixelWidth}x{camC.pixelHeight}, fov {camC.fieldOfView:0}): front sight {(Vector2)fsS - mid} px at {fsS.z:0.00} m, rear sight {(Vector2)rsS - mid} px at {rsS.z:0.00} m");
                Debug.Log($"[Test] viewmodel {id} aimed along {(rig.sightToBore != 0f ? "its sights" : "its bore")}: {sightOff:0.0} deg off the view (sights {rig.sightToBore:0.0} deg to the bore)");
                Assert.Less(sightOff, 2f, $"{id}: aimed, the sight line should run along the view");
                Assert.Less(boreOff, 3f + Mathf.Abs(rig.sightToBore), $"{id}: aimed, the barrel should point where the eye looks");
                Assert.Less(cant, 4f, $"{id}: aimed, the sights should be upright");
                // as an angle: the aiming sway turns the gun about the eye, so a far sight moves more centimetres
                Assert.Less(Mathf.Atan2(new Vector2(fs.x, fs.y).magnitude, fs.z) * Mathf.Rad2Deg, 1.5f, $"{id}: aimed, the front sight should sit on the view axis");
                gm.Weapons.DevForceAim = false;
                yield return new WaitForSeconds(0.5f);
                if (id == "pump_shotgun") Assert.Greater(rig.slideStart, 0f, "the pump's moment in the shot clip should be measured (the rack sound waits for it)");

                int shots = rig.Shots;
                gm.Weapons.Fire();
                yield return null;
                Assert.AreEqual(shots + 1, rig.Shots, $"{id}: a shot should play the fire clip");
                yield return new WaitForSeconds(0.06f);
                Capture($"viewmodel_{id}_fire");
                yield return new WaitForSeconds(stack.Weapon.fireInterval + 0.3f);

                if (stack.Weapon.ammo) Give(stack.Weapon.ammo.id, 12);   // a reload needs rounds in the bag
                stack.ammo = 0;
                gm.Weapons.StartReload();
                Assert.IsTrue(gm.Weapons.IsReloading, $"{id}: reload should start");
                yield return null;
                // the revolver swings its cylinder out instead of the pistol rig's magazine clip (sixth playtest)
                if (id == "revolver") Assert.AreEqual("Locomotion", rig.State, "revolver: no pistol magazine clip");
                else Assert.IsTrue(rig.State.StartsWith("Reload"), $"{id}: the reload clip should play (state {rig.State})");
                yield return new WaitForSeconds(0.9f);
                if (id == "revolver") Assert.Greater(rig.CraneAngle, 60f, "revolver: the cylinder should be swung out on its crane");
                foreach (var r in rig.reloadOnly) Assert.IsTrue(r.enabled, $"{id}: {r.name} should show during the reload");
                Capture($"viewmodel_{id}_reload");
                float t0 = Time.time;
                while (gm.Weapons.IsReloading && Time.time - t0 < 9f) yield return null;
                // the pump: one loading cycle per shell the game put in ("as many as are missing, at the game's pace":
                // the one take pushed four shells in within a second, sixth playtest)
                if (id == "pump_shotgun") Assert.AreEqual(stack.ammo - 1, rig.ShellsLoaded, "pump: a loading cycle for every shell after the first");
                t0 = Time.time;
                while (rig.State != "Locomotion" && Time.time - t0 < 2.5f) yield return null;   // the pump turns back
                yield return new WaitForSeconds(0.25f);
                Assert.AreEqual("Locomotion", rig.State, $"{id}: after the reload the rig should go back to idle");
                if (id == "revolver") Assert.Less(rig.CraneAngle, 2f, "revolver: the cylinder should be shut after the reload");
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
            }
            // the pistol, the revolver and the Desert Eagle are the same hands on the same clips: the importer must
            // read the same roll for all three (the revolver once read 20 degrees off, from its wide cylinder, and
            // aimed tilted while its numbers looked perfect)
            var cantLine = new List<string>();
            foreach (var c in cants) cantLine.Add($"{c.Key} {c.Value:0.0}");
            Debug.Log($"[Test] hip cants: {string.Join(", ", cantLine)}");
            Assert.Less(Mathf.Abs(cants["revolver"] - cants["glock"]), 3f, "the revolver should be held at the pistol's roll (same hands, same clips)");
            Assert.Less(Mathf.Abs(cants["deagle"] - cants["glock"]), 3f, "the Desert Eagle should be held at the pistol's roll (same hands, same clips)");
        }

        [UnityTest]
        public IEnumerator Viewmodel_MeleeArms_HoldAndPunch()
        {
            // ART001: the bat, crowbar, machete, wrench and the fists had kept the old box hands. The same gloved arms
            // now hold the melee weapons in a ready pose (the game's swings move them) and throw real jabs and crosses.
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            Transform Find(Transform t, string n)
            {
                if (t.name == n) return t;
                foreach (Transform c in t) { var f = Find(c, n); if (f) return f; }
                return null;
            }
            // (the torch was held here too until rework 3 made it a tool you carry: PlayerRework3Tests)
            foreach (var id in new[] { "baseball_bat", "crowbar", "machete", "wrench" })
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id} should be held by the gloved arms");
                // rework 2 (melee stream, eighth playtest: "you still haven't raised the left arm"): both arms show, the
                // left fist guarding; the swing is the rig's own clip, so nothing is folded away any more (this check
                // used to require the left arm folded away; MeleeTests checks the left fist stays on screen)
                Assert.AreEqual(0, rig.foldAway.Length, $"{id}: no arm should be folded away");
                yield return new WaitForSeconds(0.6f);
                foreach (var n in new[] { "ArmR", "ArmL", "ArmRHand", "ArmLHand" })
                {
                    var arm = GameObject.Find(n);
                    Assert.IsTrue(arm == null || !arm.activeInHierarchy, $"{id}: the procedural arm {n} should be hidden behind the rig");
                }
                // the weapon is in the fist: its model sits on the grip marker, and it is in view
                var grip = Find(rig.transform, "Grip_R");
                var held = grip ? Find(grip, "Held") : null;
                Assert.IsNotNull(held, $"{id}: the weapon should hang on the right hand's grip");
                Assert.Less(Vector3.Distance(held.position, grip.position), 0.01f, $"{id}: the weapon's grip should be in the fist");
                var rends = held.GetComponentsInChildren<Renderer>();
                Assert.Greater(rends.Length, 0, $"{id}: the held weapon draws nothing");
                Bounds b = rends[0].bounds;
                foreach (var r in rends) b.Encapsulate(r.bounds);
                Vector3 vp = Camera.main.WorldToViewportPoint(b.center);
                Debug.Log($"[Test] melee {id}: held, its middle at viewport {vp}; right wrist bent {rig.wristBend:0.0} deg (limit {rig.wristLimit:0})");
                // the grip-pose rule for a fist round a handle (the torch was held with the wrist bent 93 deg)
                Assert.That(rig.wristBend, Is.InRange(0f, rig.wristLimit), $"{id}: the right wrist should be near straight round the handle");
                Assert.That(vp.z, Is.GreaterThan(0.1f), $"{id}: the weapon should be in front of the eye");
                Assert.That(vp.x, Is.InRange(0f, 1f), $"{id}: the weapon should be on screen");
                Assert.That(vp.y, Is.InRange(0f, 1f), $"{id}: the weapon should be on screen");
                Capture($"viewmodel_{id}_idle");
                gm.Weapons.StartSwing();
                yield return new WaitForSeconds(stack.Weapon.swingTime * 0.4f);
                Assert.IsTrue(rig.State.StartsWith("Punch"), $"{id}: the swing should play the rig's swing clip (state {rig.State})");
                Capture($"viewmodel_{id}_swing");
                yield return new WaitForSeconds(stack.Weapon.swingTime + 0.4f);
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
            }

            // fists
            gm.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.6f);
            var fists = gm.Weapons.Rigged;
            Assert.IsNotNull(fists, "the fists should be the gloved arms");
            Assert.Greater(fists.punchLLength, 0f, "the jab clip should be there");
            Assert.Greater(fists.punchRLength, 0f, "the cross clip should be there");
            // standing still, the guard rests: the boxer's bouncing idle pumped the hands as if running (sixth playtest).
            // Hand speed against the camera, both hands, over 1.5 s.
            var camT = Camera.main.transform;
            var hands = new[] { Find(fists.transform, "Hand_R"), Find(fists.transform, "Hand_L") };
            Assert.IsTrue(hands[0] && hands[1], "the fists rig should have both hands");
            // speed over 0.1 s windows: per frame, one batch-mode frame of a millisecond turned a sound guard into a
            // 0.86 m/s spike once (the same run's hands sat exactly where they had when it read 0.24)
            Vector3[] last = { camT.InverseTransformPoint(hands[0].position), camT.InverseTransformPoint(hands[1].position) };
            float fastest = 0f, window = 0f, jump = 0f, jumpDt = 0f;
            Vector3[] prevFrame = { last[0], last[1] };
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                yield return null;
                for (int h = 0; h < 2; h++)
                {
                    Vector3 now = camT.InverseTransformPoint(hands[h].position);
                    float d = (now - prevFrame[h]).magnitude;
                    if (d > jump) { jump = d; jumpDt = Time.deltaTime; }
                    prevFrame[h] = now;
                }
                window += Time.deltaTime;
                if (window < 0.1f) continue;
                for (int h = 0; h < 2; h++)
                {
                    Vector3 now = camT.InverseTransformPoint(hands[h].position);
                    fastest = Mathf.Max(fastest, (now - last[h]).magnitude / window);
                    last[h] = now;
                }
                window = 0f;
            }
            // where the guard sits: the fists in the lower part of the view, not over the middle (they filled the screen)
            Vector3 vr = Camera.main.WorldToViewportPoint(hands[0].position), vl = Camera.main.WorldToViewportPoint(hands[1].position);
            Debug.Log($"[Test] fists idle: hands move up to {fastest:0.00} m/s over 0.1 s; biggest single-frame step {jump * 1000f:0.0} mm in {jumpDt * 1000f:0.0} ms; right hand at viewport {vr}, left {vl}");
            Assert.Less(fastest, 0.3f, "standing still, the fists should rest in their guard, not bounce");
            Assert.Less(Mathf.Max(vr.y, vl.y), 0.3f, "the wrists should sit in the lower part of the view");
            Capture("viewmodel_fists_idle");
            for (int i = 0; i < 2; i++)
            {
                int before = fists.Punches;
                gm.Weapons.StartSwing();
                yield return null;
                Assert.AreEqual(before + 1, fists.Punches, "a punch should play a punch clip");
                Assert.IsTrue(fists.State.StartsWith("Punch"), $"the punch clip should play (state {fists.State})");
                yield return new WaitForSeconds(0.17f);
                Capture($"viewmodel_fists_punch{i + 1}");
                yield return new WaitForSeconds(0.9f);
            }
            Assert.AreEqual("Locomotion", fists.State, "after the punches the fists should go back to the guard");
        }

        [UnityTest]
        public IEnumerator Firearm_KillsZombie_LeavesSearchableBody()
        {
            var p = Lane(9f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var akStack = Give("ak47");
            gm.Weapons.Equip(gm.Inventory.IndexOf(akStack));
            var ak = akStack.Weapon;
            yield return new WaitForSeconds(0.5f);
            var z = Zombie.Spawn(ZombieVariant.Walker, p + dir * 9f, Quaternion.LookRotation(-dir), null);
            z.clothChance = 1f;
            yield return null;
            int freezesBefore = KillFreeze.Count, casesBefore = ShellCasing.Ejected;
            int shots = 0;
            float t = 0f;
            while (!z.IsDead && t < 6f)
            {
                gm.Player.LookAt(z.transform.position + Vector3.up * 1.1f);
                gm.Weapons.Fire();
                shots++;
                // the hit sequence for review: the spray a moment after the hit, the splatters behind and under
                if (shots <= 2) { yield return new WaitForSeconds(0.05f); Capture($"play_blood_hit_{shots}"); }
                yield return new WaitForSeconds(ak.fireInterval + 0.05f);
                t += ak.fireInterval + 0.05f;
                if (akStack.ammo == 0) akStack.ammo = ak.magSize;
            }
            Assert.IsTrue(z.IsDead, $"zombie survived {shots} shots, hp {z.health:0}: " + Describe(z, gm.Player.transform.position));
            // the remaster's hit feedback (WC2, WC4): every hit that doesn't kill moves the zombie where it lands, the
            // kill holds only that body still for a moment, the rifle throws out its cases
            var flinch = z.GetComponent<HitFlinch>();
            var zAnim = z.GetComponentInChildren<Animator>();
            Debug.Log($"[Test] hit feedback: {shots} shots, flinches {(flinch ? flinch.Count : 0)} (last zone {(flinch ? flinch.LastZone.ToString() : "-")}), kill holds {KillFreeze.Count - freezesBefore}, cases {ShellCasing.Ejected - casesBefore}; blood: textured {(Effects.I && Effects.I.HasRealBlood)}, sprays {(Effects.I ? Effects.I.BloodSprays : 0)}, splatter decals {(Effects.I ? Effects.I.BloodSplatters : 0)}");
            // the blood is the textured spray and decals, not the old flat meshes (the lead's review, remaster)
            if (Effects.I && Effects.I.HasRealBlood) Assert.Greater(Effects.I.BloodSplatters, 0, "the hits should leave splatter decals");
            if (shots > 1 && zAnim && zAnim.isHuman) Assert.IsTrue(flinch && flinch.Count > 0, "the hits before the kill should make the zombie flinch");
            Assert.Greater(KillFreeze.Count, freezesBefore, "the kill should hold the body still for a moment");
            Assert.GreaterOrEqual(ShellCasing.Ejected - casesBefore, shots, "the AK should throw out a case per shot");
            Vector3 diedAt = z.transform.position;
            Assert.Greater(gm.Mastery.GetXp(ak), gm.Mastery.config.xpPerKill - 1);
            Capture("play_ak_after_kill");
            // the body crumples where it stood: no part of it should be thrown across the street or into the air
            var ragStart = RagdollStart(z, "walker");
            Assert.Greater(ragStart.Count, 5, "the dead zombie did not become a ragdoll");
            yield return new WaitForSeconds(0.9f);
            AssertCrumpled(z, ragStart, diedAt, "walker");
            // the view kick and the shake are cosmetic and gone: the camera sits square in its pivot again
            Assert.Less(Quaternion.Angle(gm.Player.cam.transform.localRotation, Quaternion.identity), 0.05f, "the view kick and shake should settle back to nothing");
            float hipsHeight = float.MaxValue;
            var hipsT = ZombieMecanim.Bone(z, "Hips");      // Quaternius "Hips" or the Mixamo avatar's hips
            foreach (var kv in ragStart) if (kv.Key && kv.Key.transform == hipsT) hipsHeight = kv.Key.worldCenterOfMass.y - diedAt.y;
            Assert.Less(hipsHeight, 0.75f, "the body should be lying down 0.9 s after death, but its hips are still " + hipsHeight.ToString("0.00") + " m up");
            Capture("play_corpse");
            var body = z.GetComponentInChildren<CorpseLoot>();
            Assert.IsNotNull(body, "dead zombie should be searchable");
            body.Interact(gm.Interactor);
            Assert.IsTrue(body.items.Exists(s => s.def.id == "cloth"), "cloth expected with 100% cloth chance");
            Capture("play_body_search");
        }

        [UnityTest]
        public IEnumerator Fists_AreWeak_BatIsStrong()
        {
            var p = Lane(2f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return new WaitForSeconds(0.5f);
            var z = Zombie.Spawn(ZombieVariant.Walker, p + dir * 1.9f, Quaternion.LookRotation(-dir), null);
            yield return null;
            float before = z.health;
            gm.Player.LookAt(z.transform.position + Vector3.up * 1.2f);
            gm.Weapons.StartSwing();
            yield return new WaitForSeconds(0.6f);
            float fistDamage = before - z.health;
            Assert.Greater(fistDamage, 0f, "punch should land");
            Assert.Less(fistDamage, 12f, "fists should be weak");
            var bat = Give("baseball_bat");
            gm.Weapons.Equip(gm.Inventory.IndexOf(bat));
            yield return new WaitForSeconds(0.5f);
            before = z.health;
            gm.Player.LookAt(z.transform.position + Vector3.up * 1.2f);
            gm.Weapons.StartSwing();
            yield return new WaitForSeconds(0.8f);
            Assert.Greater(before - z.health, fistDamage * 3f, "bat should hit much harder than fists");
            Capture("play_bat_swing");
        }

        [UnityTest]
        public IEnumerator MixamoZombie_WalksAndAttacks_OnTheAnimator()
        {
            // ZOM002/ZOM003: walkers are human-proportioned Mixamo bodies on the Animator. The blend tree gets the
            // agent's speed, the legs really move, and an attack clip plays when Zombie.cs attacks.
            // First the whole cast: built, and textured (the first import made every one of them white, and every
            // test still passed; four one-armed prisoners were missing too).
            var lib = gm.zombieLibrary;
            int mixamo = 0, mats = 0;
            var untextured = new List<string>();
            foreach (var list in new[] { lib.walkers, lib.runners, lib.brutes, lib.giants, lib.blind, lib.crawlers, lib.police, lib.soldiers })
                foreach (var pf in list)
                {
                    if (!pf || !pf.GetComponent<ZombieMecanim>()) continue;
                    mixamo++;
                    foreach (var r in pf.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        foreach (var m in r.sharedMaterials)
                        {
                            mats++;
                            if (!m || !m.HasProperty("_BaseMap") || !m.GetTexture("_BaseMap")) untextured.Add($"{pf.name}/{r.name}/{(m ? m.name : "none")}");
                        }
                }
            Debug.Log($"[Test] Mixamo cast: {mixamo} prefabs, {mats} materials checked, {untextured.Count} without a colour texture");
            Assert.GreaterOrEqual(mixamo, 23, "every Mixamo zombie of ZOM003's cast should be built");
            Assert.AreEqual(0, untextured.Count, "zombie materials without a colour texture: " + string.Join(", ", untextured.GetRange(0, Mathf.Min(5, untextured.Count))));
            var p = Lane(16f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var z = Zombie.Spawn(ZombieVariant.Walker, p + dir * 9f, Quaternion.LookRotation(-dir), null);
            var mec = z.GetComponent<ZombieMecanim>();
            Assert.IsNotNull(mec, "walkers should be Mixamo zombies driven by ZombieMecanim");
            Assert.IsTrue(mec.animator && mec.animator.avatar && mec.animator.avatar.isHuman && mec.animator.avatar.isValid, "the walker needs a valid humanoid avatar");
            var lg = z.GetComponentInChildren<LODGroup>();
            Assert.IsNotNull(lg, "the zombie should have detail levels");
            Assert.AreEqual(3, lg.lodCount, "three detail levels (9k, 3k, 1k triangles)");
            AlwaysAnimate(z);
            var foot = ZombieMecanim.Bone(z, "Foot.L");
            var hand = ZombieMecanim.Bone(z, "Hand.R");
            Assert.IsNotNull(foot, "left foot bone");
            Assert.IsNotNull(hand, "right hand bone");
            float footTravel = 0f, maxSpeed = 0f;
            Vector3 lastFoot = z.transform.InverseTransformPoint(foot.position);
            float t0 = Time.time;
            while (Time.time - t0 < 6f && mec.Attacks == 0)
            {
                yield return null;
                var lf = z.transform.InverseTransformPoint(foot.position);
                footTravel += Vector3.Distance(lf, lastFoot);
                lastFoot = lf;
                maxSpeed = Mathf.Max(maxSpeed, mec.SpeedShown);
            }
            Debug.Log($"[Test] Mixamo walker: speed given to the Animator up to {maxSpeed:0.00}, left foot moved {footTravel:0.00} m in the body's own space, attacks {mec.Attacks}, stride scale {mec.strideScale:0.00}");
            Assert.Greater(maxSpeed, 1f, "the Animator should be given the chase speed: " + Describe(z, gm.Player.transform.position));
            Assert.Greater(footTravel, 0.5f, "the legs should move while it walks (a frozen or T-posed body slides)");
            Assert.Greater(mec.Attacks, 0, "it should reach the player and attack: " + Describe(z, gm.Player.transform.position));
            yield return new WaitForSeconds(0.25f);
            bool attacking = false;
            foreach (var ci in mec.animator.GetCurrentAnimatorClipInfo(0))
                if (ci.clip && !ci.clip.name.StartsWith("Walk") && !ci.clip.name.StartsWith("Run") && !ci.clip.name.StartsWith("Idle")) attacking = true;
            gm.Player.LookAt(z.transform.position + Vector3.up * 1.2f);
            yield return null;
            Capture("mixamo_walker_attack");
            Assert.IsTrue(attacking, "an attack clip should be playing a quarter of a second into the attack");
            z.Despawn();
        }

        [UnityTest]
        public IEnumerator Zombie_ChasesPlayer()
        {
            var p = Lane(14f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var z = Zombie.Spawn(ZombieVariant.Walker, p + dir * 14f, Quaternion.LookRotation(-dir), null);
            yield return null;
            float d0 = Vector3.Distance(z.transform.position, p);
            yield return new WaitForSeconds(3f);
            float d1 = Vector3.Distance(z.transform.position, gm.Player.transform.position);
            Assert.IsTrue(z.IsChasing, "zombie should notice the player 14m ahead: " + Describe(z, gm.Player.transform.position));
            Assert.Less(d1, d0 - 3f, "zombie should close the distance");
            gm.Player.LookAt(z.transform.position + Vector3.up);
            yield return null;
            Capture("play_zombie_chase");
        }

        [UnityTest]
        public IEnumerator Gunshot_AttractsDistantZombie()
        {
            var p = Lane(30f, out var dir);
            gm.Player.Teleport(p + dir * 30f, Quaternion.LookRotation(dir).eulerAngles.y);
            // behind the player, facing away
            var z = Zombie.Spawn(ZombieVariant.Walker, p, Quaternion.LookRotation(-dir), null);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(z.IsChasing);
            var g = Give("glock");
            gm.Weapons.Equip(gm.Inventory.IndexOf(g));
            yield return new WaitForSeconds(0.4f);
            gm.Player.LookAt(gm.Player.transform.position + dir * 20f + Vector3.up * 1.5f);
            gm.Weapons.Fire();
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(z.CurrentState == Zombie.State.Investigate || z.IsChasing, "gunshot noise should make the zombie investigate: " + Describe(z, gm.Player.transform.position));
        }

        [UnityTest]
        public IEnumerator Mastery_LevelsUnlockAndImproveHandling()
        {
            var ak = gm.database.Get<WeaponDefinition>("ak47");
            var m = gm.Mastery;
            Assert.AreEqual(1, m.GetLevel(ak));
            Assert.IsFalse(m.CanRepair(ak));
            float recoil1 = m.RecoilMultiplier(ak);
            m.SetLevel(ak, 4);
            Assert.IsTrue(m.CanRepair(ak));
            Assert.IsFalse(m.CanModify(ak));
            m.SetLevel(ak, 10);
            Assert.IsTrue(m.CanModify(ak));
            Assert.Less(m.RecoilMultiplier(ak), recoil1);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Bullet_PiercesZombiesInLine()
        {
            var p = Lane(9f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var z1 = Zombie.Spawn(ZombieVariant.Walker, p + dir * 5f, Quaternion.LookRotation(-dir), null);
            var z2 = Zombie.Spawn(ZombieVariant.Walker, p + dir * 6.3f, Quaternion.LookRotation(-dir), null);
            yield return null;
            // stand still and take it
            foreach (var z in new[] { z1, z2 }) { z.enabled = false; z.maxHealth = z.health = 5000f; if (z.Agent.isOnNavMesh) z.Agent.isStopped = true; }
            var ak = Give("ak47");
            gm.Weapons.Equip(gm.Inventory.IndexOf(ak));
            gm.Weapons.DevForceAim = true;
            yield return new WaitForSeconds(0.8f);
            gm.Player.LookAt(z1.transform.position + Vector3.up * 1.0f);
            yield return null;
            // what lies along the shot (for diagnosing a round that stops early)
            var eye = gm.Player.cam.transform;
            var line = Physics.RaycastAll(eye.position, eye.forward, 12f, Layers.BulletMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(line, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in line) Debug.Log($"[Test] shot line: {h.collider.name} (layer {h.collider.gameObject.layer}, {h.collider.GetType().Name}) at {h.distance:0.00} m, owner {(h.collider.GetComponentInParent<Zombie>() == z1 ? "z1" : h.collider.GetComponentInParent<Zombie>() == z2 ? "z2" : "-")}");
            gm.Weapons.Fire();
            Assert.Less(z1.health, 5000f, "the first zombie should be hit");
            Assert.Less(z2.health, 5000f, "a rifle round should carry on into the zombie behind");
            Assert.Greater(5000f - z1.health, 5000f - z2.health, "the second hit should be weaker");
            // a 9 mm pistol stops in the first body
            z1.health = z2.health = 5000f;
            var glock = Give("glock");
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            yield return new WaitForSeconds(0.8f);
            gm.Player.LookAt(z1.transform.position + Vector3.up * 1.0f);
            yield return null;
            gm.Weapons.Fire();
            Assert.Less(z1.health, 5000f, "the pistol should hit the first zombie");
            Assert.AreEqual(5000f, z2.health, "a pistol round should not pierce");
            gm.Weapons.DevForceAim = false;
        }

        [UnityTest]
        public IEnumerator BlindZombie_IgnoresSilentPlayer_ButHearsNoise()
        {
            var p = Lane(12f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var z = Zombie.Spawn(ZombieVariant.Blind, p + dir * 10f, Quaternion.LookRotation(-dir), null);
            Assert.IsTrue(z.blind, "the blind variant should be blind");
            yield return new WaitForSeconds(1.5f);
            Assert.IsFalse(z.IsChasing, "a blind zombie should not notice a silent player standing 10 m in front of it");
            NoiseSystem.Emit(p, 5f);           // an ordinary footstep: only its sharp hearing reaches that far
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(Zombie.State.Investigate, z.CurrentState, "it should head for the noise");
            yield return new WaitForSeconds(1.2f);
            Assert.Less(Vector3.Distance(z.transform.position, p), 9f, "it should be closing on the noise");
            Capture("play_blind_zombie");
        }

        [UnityTest, Timeout(600000)]   // first in a filtered run it also pays for the scene load (270 s on 2026-12-01)
        public IEnumerator Flashlight_NeedsTheItem_OrAWeaponLight()
        {
            yield return null;
            Assert.IsFalse(Flashlight.Available, "bare hands have no light");
            Flashlight.I.Toggle();
            Assert.IsFalse(Flashlight.I.On, "the beam must not come on without a light");
            // rework 3 (PLR004): a torch you carry is enough; it is not held, and a gun in the hands keeps it on
            var torch = Give("flashlight");
            Assert.IsTrue(Flashlight.Available, "a torch in the inventory gives light");
            Flashlight.I.Toggle();
            Assert.IsTrue(Flashlight.I.On);
            var glock = Give("glock");
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            yield return null;
            Assert.IsTrue(Flashlight.I.On, "a gun in the hands keeps the clipped torch on");
            // without the torch it goes out; a Weapon Light on the gun brings it back
            gm.Inventory.Remove(torch.def, 1);
            yield return null;
            Assert.IsFalse(Flashlight.I.On, "dropping the torch should turn the beam off");
            var mod = Give("mod_light");
            Assert.IsTrue(ItemActions.CanInstall(glock, (ModDefinition)mod.def, out string why), why);
            ItemActions.InstallMod(gm.Inventory.IndexOf(glock), gm.Inventory.IndexOf(mod));
            Assert.IsTrue(Flashlight.Available, "the weapon light should count");
        }

        [UnityTest]
        public IEnumerator Car_NeedsPartsAndFuel_ThenDrives()
        {
            // a driveable car with clear road in front of it
            // sorted, so every run picks the same car; the road check also sees other parked cars (Vehicle layer),
            // which the first version ignored, so it could pick a car parked nose to tail with another
            Vehicle car = null;
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x != b.transform.position.x ? a.transform.position.x.CompareTo(b.transform.position.x) : a.transform.position.z.CompareTo(b.transform.position.z));
            foreach (var v in cars)
            {
                var o = v.transform.position + Vector3.up * (v.halfExtents.y + 0.45f);
                bool blocked = false;
                foreach (var h in Physics.BoxCastAll(o, new Vector3(v.halfExtents.x, v.halfExtents.y * 0.6f, 0.2f), v.transform.forward, v.transform.rotation, v.halfExtents.z + 9f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(v.transform)) { blocked = true; break; }
                // (rework 2, physical cars) and at bumper and wheel height: the first check starts ~0.75 m up, so it
                // picked a W212 nosed against something low that the old car glided over and the physical one can't
                // climb. Rising ground is not a wall: a hit facing up is the road ahead.
                if (!blocked)
                    foreach (var h in Physics.BoxCastAll(v.transform.position + Vector3.up * 0.45f, new Vector3(v.halfExtents.x, 0.25f, 0.2f), v.transform.forward, v.transform.rotation, v.halfExtents.z + 9f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                        if (!h.collider.transform.IsChildOf(v.transform) && h.normal.y < 0.7f && h.distance > 0f) { blocked = true; break; }
                if (blocked) continue;
                car = v; break;
            }
            Assert.IsNotNull(car, "no driveable car with room to move on the map");
            car.partsNeeded = 2; car.fuel = 0f; car.condition = 0.5f;
            gm.Player.Teleport(car.transform.position + car.transform.right * 2.2f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(2, car.partsNeeded, "it should not repair without engine parts");
            Give("engine_parts", 2);
            car.Interact(gm.Interactor);
            Assert.AreEqual(0, car.partsNeeded, "engine parts should repair it");
            car.Interact(gm.Interactor);
            Assert.IsNull(Vehicle.Driven, "an empty tank should not start");
            Give("fuel_can");
            car.Interact(gm.Interactor);
            Assert.Greater(car.fuel, 0.4f, "a jerry can should half fill the tank");
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "now it should drive");
            Assert.IsFalse(gm.GameplayInputEnabled, "on-foot controls are off while driving");
            Vector3 from = car.transform.position;
            car.devThrottle = 1f;
            yield return new WaitForSeconds(2.5f);
            car.devThrottle = 0f;
            float moved = Vector3.Distance(from, car.transform.position);
            Assert.Greater(moved, 4f, $"the car ({car.name} at {from}) should have driven off");
            Assert.Less(Mathf.Abs(car.transform.position.y - from.y), 3f, "the car should follow the ground");
            Assert.Less(car.fuel, 0.5f, "driving should use fuel");
            yield return null;
            Capture("play_driving");
            car.Exit();
            Assert.IsNull(Vehicle.Driven);
            yield return null;
            Assert.Less(Vector3.Distance(gm.Player.transform.position, car.transform.position), 6f, "the driver should get out beside the car");
            Assert.IsTrue(gm.GameplayInputEnabled);
        }

        [UnityTest]
        public IEnumerator Car_WheelsTurnSteerAndBodyLeans()
        {
            // playtest 2026-11-29: "the car's wheels don't turn while the car is running" (VEH002). The Blender cars
            // have separate wheels on pivots; driving rolls them, steering turns the front pair, and the body pitches
            // and rolls on a spring (research action C1).
            var p = Lane(45f, out var dir, true);
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            int all = cars.Count;
            var styles = new HashSet<string>();
            foreach (var v in cars) styles.Add(v.displayName);
            cars.RemoveAll(v => !v.wheelFL || !v.wheelFR || !v.wheelRL || !v.wheelRR || !v.bodyPivot);
            Debug.Log($"[Test] cars: {cars.Count} of {all} drivable cars have separate wheels; styles {string.Join(", ", styles)}");
            Assert.AreEqual(all, cars.Count, "every drivable car should be from the Blender set, with separate wheels and a body pivot");
            // the cars with a modelled cabin and cockpit, the E39 and the W212, are the drivable ones since the sixth
            // playtest ("some cars drive in first person, others only in third"); one style alone would mean a build
            // lost one (only the hatchback was built once, when the FBX part names clashed)
            Assert.GreaterOrEqual(styles.Count, 2, "both cars with a cockpit should be driveable");
            // every wheel must sit on its axle: the first Blender import put the wheel meshes ~1.8 m off their
            // pivots, so parked cars showed wheels in the cabin and rolling swung them round the car (2026-11-29)
            float worst = 0f; string worstName = "";
            void CheckAxles(Vehicle v)
            {
                foreach (var piv in new[] { v.wheelFL, v.wheelFR, v.wheelRL, v.wheelRR })
                    foreach (var r in piv.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        float d = Vector3.Distance(r.bounds.center, piv.position);
                        if (d > worst) { worst = d; worstName = $"{v.name}/{r.name}"; }
                    }
            }
            foreach (var v in cars) CheckAxles(v);
            Debug.Log($"[Test] car wheels on their axles: worst {worst:0.000} m ({worstName})");
            Assert.Less(worst, 0.05f, $"a wheel mesh is off its axle: {worstName}");
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            var car = cars[0];
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            car.transform.SetPositionAndRotation(p + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be driving");
            car.devManual = true;
            car.devGas = 1f;
            yield return new WaitForSeconds(1.2f);

            // rolling: add up how far the front wheels turn over half a second
            // The rear wheel's turn is added up frame by frame too. Comparing its orientation at the start and the end
            // can't tell 720.8 degrees from 0.8: a real car's rear wheels did just over two turns in the half second
            // and failed "should roll" (2026-11-29). A frame moves a wheel well under 180 degrees, so steps don't alias.
            float rolled = 0f, rearRolled = 0f, last = car.WheelSpinShown;
            Quaternion lastRear = car.wheelRL.localRotation;
            float t0 = Time.time;
            while (Time.time - t0 < 0.5f)
            {
                yield return null;
                rolled += Mathf.Abs(Mathf.DeltaAngle(last, car.WheelSpinShown)); last = car.WheelSpinShown;
                rearRolled += Quaternion.Angle(lastRear, car.wheelRL.localRotation); lastRear = car.wheelRL.localRotation;
            }
            Debug.Log($"[Test] car wheels: {car.name} at {car.Velocity.magnitude:0.0} m/s rolled {rolled:0} degrees in 0.5 s (rear {rearRolled:0})");
            Assert.Greater(rolled, 90f, "the wheels should roll while the car moves");
            Assert.Greater(rearRolled, 90f, "the rear wheels should roll too");
            worst = 0f;
            CheckAxles(car);
            Assert.Less(worst, 0.05f, $"a rolling wheel left its axle: {worstName}");

            // steering turns the front wheels about the car's up axis, and the body leans out of the bend
            car.devSteer = 1f;
            float maxRoll = 0f;
            t0 = Time.time;
            while (Time.time - t0 < 0.9f) { yield return null; maxRoll = Mathf.Max(maxRoll, Mathf.Abs(car.BodyLean.y)); }
            Vector3 up = car.transform.up;
            float axle = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.transform.right, up), Vector3.ProjectOnPlane(car.wheelFL.right, up), up);
            Capture("car_wheels_steer");
            Debug.Log($"[Test] car steering: wheels show {car.WheelSteerShown:0.0} degrees, front-left axle turned {axle:0.0}, body roll up to {maxRoll:0.00}");
            Assert.Greater(Mathf.Abs(axle), 5f, "the front wheels should turn with the steering");
            Assert.Less(Vector3.Angle(car.transform.right, car.wheelRL.right), 1f, "the rear wheels should not steer");
            Assert.Greater(maxRoll, 0.5f, "the body should roll in a bend");

            // braking dips the nose
            car.devSteer = 0f; car.devGas = 0f; car.devBrake = 1f;
            float maxPitch = 0f;
            t0 = Time.time;
            while (Time.time - t0 < 0.7f) { yield return null; maxPitch = Mathf.Max(maxPitch, car.BodyLean.x); }
            Debug.Log($"[Test] car braking: nose dive up to {maxPitch:0.00} degrees");
            Assert.Greater(maxPitch, 0.5f, "braking should dip the nose");
            Assert.Less(maxPitch, car.maxPitch * 1.5f, "the nose dive should stay near its limit (once it blew up to 17 degrees)");
            car.devBrake = 0f; car.devManual = false;
            car.Exit();
            yield return null;
            Assert.Less(car.BodyLean.magnitude, 0.01f, "the body should settle when the driver gets out");
        }

        [UnityTest]
        public IEnumerator Map_Edge_RoadsEndInside_AndCarsStayIn()
        {
            // fifth playtest: "the map went wrong: the car goes under the road" (MAP006). OSM roads ran on past the
            // terrain, and the border walls were on a layer the car's movement ignores: the car drove off the world.
            // the remaster's open world has nine terrain tiles: the map's edge is the edge of all of them together
            var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
            Assert.Greater(terrains.Length, 0, "no terrain");
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (var tt in terrains) { lo = Vector3.Min(lo, tt.transform.position); hi = Vector3.Max(hi, tt.transform.position + tt.terrainData.size); }
            Vector3 t0p = lo, size = hi - lo;
            var terrain = WorldGround.TerrainAt(new Vector3(hi.x - 45f, 0f, (lo.z + hi.z) * 0.5f));
            int outside = 0; Vector3 example = default;
            foreach (var mf in MainRoads().GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var w = mf.transform.TransformPoint(v);
                    if (w.x < t0p.x + 1f || w.x > t0p.x + size.x - 1f || w.z < t0p.z + 1f || w.z > t0p.z + size.z - 1f) { outside++; example = w; }
                }
            }
            Assert.AreEqual(0, outside, $"road vertices beyond the terrain's edge, e.g. at {example}");

            // a car driven flat out at the east edge stops inside it
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            var car = OrdinaryCar(cars);
            float edgeX = t0p.x + size.x;
            Vector3 start = new Vector3(edgeX - 45f, 0f, t0p.z + size.z * 0.5f);
            start.y = terrain.SampleHeight(start) + terrain.transform.position.y + 0.4f;
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            car.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            gm.Player.Teleport(start + Vector3.forward * 2.6f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be driving");
            car.devManual = true; car.devGas = 1f;
            float maxX = start.x, tStart = Time.time;
            while (Time.time - tStart < 5f) { yield return null; maxX = Mathf.Max(maxX, car.transform.position.x); }
            car.devGas = 0f; car.devManual = false;
            Capture("map_edge_car");
            car.Exit();
            Debug.Log($"[Test] map edge: the car got to {edgeX - maxX:0.0} m from the terrain's edge");
            Assert.Less(maxX, edgeX - 2f, "the car should stop at the border wall, inside the map");
        }

        [UnityTest]
        public IEnumerator Car_PowerSlide_ScrubsSpeed()
        {
            // fifth playtest: "when power sliding the car doesn't slow down, it slides as if on ice" (VEH003). Handbrake,
            // full lock and full throttle at about 60 km/h: the old model kept the speed (the drive pushed through the
            // slide); real tyres can't push and hold the car sideways at once, and a slide scrubs speed.
            var p = Lane(60f, out var dir, true);
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            var car = OrdinaryCar(cars);
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            // Lane gives the start of a clear, straight 60 m: about 45 m to reach speed, then the slide
            car.transform.SetPositionAndRotation(p + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be driving");
            car.devManual = true;
            car.devGas = 1f;
            float t0 = Time.time;
            while (car.Velocity.magnitude < 16f && Time.time - t0 < 8f) yield return null;
            float v0 = car.Velocity.magnitude;
            Assert.Greater(v0, 14f, "the car should reach about 60 km/h first");
            car.devHandbrake = true; car.devSteer = 1f;          // gas stays flat out: a power slide
            float maxSlip = 0f;
            t0 = Time.time;
            while (Time.time - t0 < 1.5f) { maxSlip = Mathf.Max(maxSlip, Mathf.Abs(car.SlipAngle)); yield return null; }
            float v1 = car.Velocity.magnitude;
            Capture("car_power_slide");
            Debug.Log($"[Test] power slide: {v0 * 3.6f:0} km/h to {v1 * 3.6f:0} km/h in 1.5 s, slip up to {maxSlip:0} degrees");
            car.devHandbrake = false; car.devSteer = 0f; car.devGas = 0f; car.devManual = false;
            car.Exit();
            Assert.Greater(maxSlip, 15f, "it should be sliding");
            Assert.Less(v1, v0 * 0.7f, "a power slide should lose at least 30% of its speed in 1.5 s, not glide on as if on ice");
        }

        [UnityTest]
        public IEnumerator Car_ManualGears_Stall_AndDrift()
        {
            // fourth playtest: "make it manual with proper gears and clutch, realistic but arcade" and "power sliding
            // or drifting at high speeds"
            var p = Lane(45f, out var dir, true);
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            // an ordinary car: the heavy, weak van (1.6 t) is slower off the line than this test's thresholds,
            // and the first car by position turned out to be a van once the Blender cars came in
            var car = OrdinaryCar(cars);
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = false;
            car.transform.SetPositionAndRotation(p + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be driving");
            car.devManual = true;

            // neutral: revving goes nowhere
            car.devGas = 1f;
            yield return new WaitForSeconds(1f);
            Assert.Less(car.Velocity.magnitude, 0.5f, "in neutral the car should not move");
            Assert.Greater(car.Rpm, 3000f, "in neutral the engine should rev freely");
            car.devGas = 0f;
            yield return new WaitForSeconds(0.5f);

            // no clutch: it grinds and stays out of gear
            car.ShiftUp();
            Assert.AreEqual(0, car.Gear, "without the clutch it should not go into gear");

            // clutch down, first, ease off the clutch with gas: it pulls away
            car.devClutch = true;
            yield return new WaitForSeconds(0.25f);
            car.ShiftUp();
            Assert.AreEqual(1, car.Gear);
            car.devClutch = false;
            car.devGas = 1f;
            yield return new WaitForSeconds(2f);
            float v1 = car.Velocity.magnitude;
            if (v1 < 4f)
                foreach (var h in Physics.BoxCastAll(car.transform.position + Vector3.up * 1f, new Vector3(0.8f, 0.4f, 0.2f), car.transform.forward, car.transform.rotation, car.halfExtents.z + 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    Debug.Log($"[Test] car: in front at {h.distance:0.00} m: {h.collider.name} ({h.collider.GetType().Name}, own {h.collider.transform.IsChildOf(car.transform)})");
            Debug.Log($"[Test] car: first gear {v1:0.0} m/s at {car.Rpm:0} rpm");
            Assert.Greater(v1, 4f, "first gear should pull away");

            // second gear carries on faster
            car.devGas = 0f; car.devClutch = true;
            yield return new WaitForSeconds(0.25f);
            car.ShiftUp();
            Assert.AreEqual(2, car.Gear);
            car.devClutch = false; car.devGas = 1f;
            yield return new WaitForSeconds(1.8f);
            Debug.Log($"[Test] car: second gear {car.Velocity.magnitude:0.0} m/s at {car.Rpm:0} rpm");
            Assert.Greater(car.Velocity.magnitude, v1, "second gear should carry on faster");

            // handbrake and full lock at speed: the back steps out
            float maxSlip = 0f;
            car.devHandbrake = true; car.devSteer = 1f;
            float t0 = Time.time;
            while (Time.time - t0 < 0.9f) { maxSlip = Mathf.Max(maxSlip, Mathf.Abs(car.SlipAngle)); yield return null; }
            Capture("car_drift");
            car.devHandbrake = false; car.devSteer = 0f;
            Debug.Log($"[Test] car: handbrake slide up to {maxSlip:0} degrees");
            Assert.Greater(maxSlip, 15f, "a handbrake turn at speed should slide");

            // stopping in gear without the clutch stalls it; clutch down and R starts it again
            car.devGas = 0f; car.devBrake = 1f;
            t0 = Time.time;
            while (car.Velocity.magnitude > 0.3f && Time.time - t0 < 6f) yield return null;
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(car.Stalled, "stopping in gear without the clutch should stall");
            car.devBrake = 0f; car.devClutch = true;
            yield return new WaitForSeconds(0.3f);
            car.Restart();
            Assert.IsFalse(car.Stalled, "clutch down and R should start it");
            car.devManual = false;
            car.Exit();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Car_RealModels_OnTheMapWithTheirOwnLook()
        {
            // fifth playtest (VEH004): "araba modelleri gercek araba olsun". The real-car lookalikes (Sketchfab models
            // prepared by Tools/Blender/car_prep.py) are parked around the map, drivable ones and wrecks, in URP Lit
            // materials made from each model's own (the toon slots of the Blender set read as toys).
            string[] models = { "W124", "E39", "W212", "W123" };
            var found = new Dictionary<string, List<Transform>>();
            foreach (var lg in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                foreach (var r in lg.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string style = null;
                    foreach (var m in r.sharedMaterials)
                        if (m) foreach (var s in models) if (m.name.StartsWith(s + "_")) { style = s; break; }
                    if (style == null) continue;
                    if (!found.TryGetValue(style, out var list)) found[style] = list = new List<Transform>();
                    list.Add(lg.transform);
                    break;
                }
            }
            var summary = new List<string>();
            foreach (var kv in found) summary.Add($"{kv.Key} x{kv.Value.Count}");
            Debug.Log("[Test] real cars on the map: " + string.Join(", ", summary));
            Assert.AreEqual(models.Length, found.Count, "every real car model (W124, E39, W212, W123) should be parked somewhere on the map");

            var drivable = new List<Vehicle>();
            foreach (var v in Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None))
                if (v.displayName.StartsWith("Kessler") || v.displayName.StartsWith("Brenner")) drivable.Add(v);
            drivable.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            Assert.Greater(drivable.Count, 0, "at least one real car should be drivable");
            var car = drivable[0];
            int lit = 0, textured = 0;
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, $"{car.name}/{r.name} has an empty material slot");
                    Assert.AreEqual("Universal Render Pipeline/Lit", m.shader.name, $"{car.name}/{r.name}: {m.name}");
                    lit++;
                    if (m.GetTexture("_BaseMap") || m.GetTexture("_BumpMap")) textured++;
                }
            Debug.Log($"[Test] real car {car.name} ({car.displayName}): {lit} material slots, {textured} with the model's textures, wheel radius {car.wheelRadius:0.000}, wheelbase {car.wheelbase:0.00}");
            Assert.Greater(car.wheelbase, 2.5f, "a real car's wheelbase (W124 coupe 2.715 m, E39 2.83 m, W212 2.87 m, W123 2.80 m)");
            // the low-poly saloon, estate and hatchback are off the streets now; only the van and the police car remain
            foreach (var v in Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None))
                Assert.IsFalse(v.displayName == "Saloon" || v.displayName == "Estate" || v.displayName == "Hatchback", $"{v.name}: a low-poly car is still parked on the map");

            // photos: the drivable one from ahead and from the side, and a wreck
            var c = car.transform.position + Vector3.up * 0.8f;
            CaptureFrom(c + car.transform.forward * 5.5f + car.transform.right * 3.5f + Vector3.up * 0.9f, c, "real_car_front");
            CaptureFrom(c + car.transform.right * 6.5f + Vector3.up * 0.4f, c, "real_car_side");
            bool shotWreck = false;
            foreach (var kv in found)
                foreach (var t in kv.Value)
                    if (!shotWreck && !t.GetComponent<Vehicle>())
                    {
                        var w = t.position + Vector3.up * 0.8f;
                        CaptureFrom(w + t.forward * 5f - t.right * 4f + Vector3.up * 1.2f, w, $"real_car_wreck_{kv.Key}");
                        shotWreck = true;
                    }
            yield return null;
        }

        [UnityTest, Timeout(600000)]   // first in a filtered run it pays for the scene load (rw3-g: 184 s, before its first line)
        public IEnumerator Car_Cockpit_GetInKeyWheelPedalsLeverHands()
        {
            // fifth playtest (VEH005): "make first-person driving possible; I should see it when I shift gear, press the
            // gas, brake and clutch; a getting-in animation and turning the key". A real car with a modelled cabin:
            // the camera goes into the seat, a hand turns the key and the engine catches; then the wheel turns with
            // the steering, the pedals with the feet, the lever through the gate with a hand on it, and the needles move.
            Vehicle car = null;
            var all = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            all.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            foreach (var v in all) if (v.Cockpit) { car = v; break; }
            Assert.IsNotNull(car, "no drivable car with a cockpit on the map (the E39 and W212 have one)");
            // every car you can drive is driven from its seat (sixth playtest: "some cars drive in first person, others
            // only in third"); cars without an interior to sit in stay parked
            var thirdOnly = all.FindAll(v => !v.Cockpit || !v.Cockpit.eye);
            Debug.Log($"[Test] drivable cars {all.Count}, without a cockpit {thirdOnly.Count}");
            Assert.AreEqual(0, thirdOnly.Count, $"drivable cars without a cockpit: {string.Join(", ", thirdOnly.ConvertAll(v => v.name))}");
            Assert.Greater(all.Count, 20, "there should still be plenty of cars to drive");
            var ck = car.Cockpit;
            Assert.IsTrue(ck.eye && ck.steer && ck.lever && ck.knob && ck.key && ck.pedals.Length == 3 && ck.needles.Length >= 2, $"{car.name}: cockpit parts missing");
            var p = Lane(45f, out var dir, true);
            car.partsNeeded = 0; car.fuel = 0.9f; car.condition = 1f; car.automatic = false;
            car.transform.SetPositionAndRotation(p + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            yield return null;
            Vehicle.PreferCockpit = true;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven);
            Assert.IsTrue(car.InCockpit, "a car with a cockpit starts in the first-person view");
            Assert.GreaterOrEqual(car.StartSequence, 0f, "getting in starts the door and key sequence");
            var cam = Camera.main.transform;

            // into the seat, then the key
            float t0 = Time.time, maxKey = 0f;
            bool armsSeenOnKey = false;
            while (Time.time - t0 < Cockpit.SeatedAt + 0.05f) yield return null;
            Assert.Less(Vector3.Distance(cam.position, ck.eye.position), 0.05f, "the camera should be at the driver's eyes once seated");
            Assert.Less(car.Rpm, 50f, "the engine must not run before the key turns");
            while (car.StartSequence >= 0f && Time.time - t0 < 4f)
            {
                yield return null;
                maxKey = Mathf.Max(maxKey, ck.KeyAngle);
                if (!armsSeenOnKey && car.StartSequence > Cockpit.KeyAt + 0.1f && car.StartSequence < Cockpit.EngineAt && ck.Arms)
                {
                    // rework 3 (VEH009): the fist (where it closes), not the wrist bone: since the fists were placed with
                    // the rig's scale the wrist sits its real distance behind the fist, about 15 cm
                    var keyHand = ck.rightHandDrive ? ck.Arms.GripR : ck.Arms.GripL;
                    if (Vector3.Distance(keyHand, ck.key.position) < 0.08f) { armsSeenOnKey = true; Capture("cockpit_key"); }
                }
            }
            Debug.Log($"[Test] cockpit {car.name}: key turned to {maxKey:0} degrees, rpm {car.Rpm:0} after the sequence, hand on the key: {armsSeenOnKey}");
            Assert.Greater(maxKey, 60f, "the key should turn to start");
            Assert.Greater(car.Rpm, 500f, "the engine should run once the key has turned");
            Assert.IsTrue(ck.Arms && ck.Arms.Visible, "the driver's arms should show in the cockpit");
            Assert.IsTrue(armsSeenOnKey, "a hand should go to the key while it turns");
            Capture("cockpit_seated");

            // first gear: clutch down, shift, the lever goes up-left with a hand on it
            car.devManual = true; car.devClutch = true;
            yield return new WaitForSeconds(0.25f);
            Assert.Greater(ck.pedalDown[0], 0.8f, "the clutch pedal should go down");
            car.ShiftUp();
            float handToKnob = 9f;
            float s0 = Time.time;
            while (Time.time - s0 < 0.45f)
            {
                yield return null;
                var lh = ck.rightHandDrive ? ck.Arms.GripL : ck.Arms.GripR;     // the fist (rework 3), not the wrist
                handToKnob = Mathf.Min(handToKnob, Vector3.Distance(lh, ck.knob.position));
            }
            Debug.Log($"[Test] cockpit shift: lever at {ck.LeverShown}, the hand came to {handToKnob:0.000} m of the knob");
            Assert.AreEqual(1, car.Gear);
            Assert.Less(ck.LeverShown.x, -0.8f, "first gear: the lever goes across to the left of the gate");
            Assert.Greater(ck.LeverShown.y, 0.8f, "first gear: the lever goes forward");
            Assert.Less(handToKnob, 0.06f, "a hand should close on the gear knob for the change");

            // gas, steering: the gas pedal, the wheel, the speed needle
            car.devClutch = false; car.devGas = 1f;
            yield return new WaitForSeconds(1.2f);
            Assert.Greater(ck.pedalDown[2], 0.8f, "the gas pedal should go down");
            car.devSteer = 1f;
            yield return new WaitForSeconds(0.6f);
            float wheel = ck.WheelAngle;
            Capture("cockpit_turning");
            Cockpit.Needle speedNeedle = null;
            foreach (var n in ck.needles) if (n.kind == "speed") speedNeedle = n;
            Debug.Log($"[Test] cockpit driving: {car.Velocity.magnitude:0.0} m/s, steering wheel {wheel:0} degrees, speed needle {(speedNeedle != null ? speedNeedle.shown : -1f):0.00}, arms reach error {ck.Arms.ReachError:0.000} m");
            Assert.Greater(wheel, 30f, "the steering wheel should turn right with the steering");
            Assert.IsNotNull(speedNeedle, "a speed needle");
            Assert.Greater(speedNeedle.shown, 0.02f, "the speed needle should move off zero");
            Assert.Less(ck.Arms.ReachError, 0.03f, "the hands should reach the wheel");

            // the brake
            car.devGas = 0f; car.devSteer = 0f; car.devBrake = 1f;
            yield return new WaitForSeconds(0.3f);
            Assert.Greater(ck.pedalDown[1], 0.8f, "the brake pedal should go down");
            car.DevLook(ck.rightHandDrive ? -30f : 30f, 48f);
            yield return null;
            Capture("cockpit_lever_pedals");
            car.DevLook(0f, 0f);

            // V: the chase camera and back
            car.SetCockpitView(false);
            yield return null;
            Assert.IsFalse(car.InCockpit);
            Assert.IsFalse(ck.Arms.Visible, "the arms hide in the chase view");
            car.SetCockpitView(true);
            car.devManual = false; car.devBrake = 0f;
            car.Exit();
            Assert.IsNull(Vehicle.Driven);
            Assert.IsFalse(ck.Arms && ck.Arms.gameObject.activeSelf, "the arms go when the driver gets out");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Car_GetInWithE_StaysIn()
        {
            // third playtest: the E press that got you in also threw you straight out (both scripts read the key)
            Vehicle car = null;
            foreach (var v in Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None)) { car = v; break; }
            Assert.IsNotNull(car);
            car.partsNeeded = 0; car.fuel = 0.8f; car.condition = 0.9f;
            gm.Player.Teleport(car.transform.position + car.transform.right * 2.2f, 0f);
            yield return null;
            car.Interact(gm.Interactor);                       // E: get in
            Assert.AreEqual(car, Vehicle.Driven);
            Assert.IsFalse(car.TryExitByKey(), "the same E press must not get you out again");
            Assert.AreEqual(car, Vehicle.Driven, "still driving after the frame you got in");
            yield return null;
            Assert.IsTrue(car.TryExitByKey(), "a later E press gets you out");
            Assert.IsNull(Vehicle.Driven);
            car.Interact(gm.Interactor);                       // the interaction script sees that same press
            Assert.IsNull(Vehicle.Driven, "the E press that got you out must not put you back in");
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "a new press gets you in again");
            car.Exit();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Car_ZombieImpact_LightsAndDamage()
        {
            // vehicles remaster (research VD1/VD2): a zombie hit at speed is a launch (the body thrown with the car's
            // speed, past the ragdoll's 5 m/s crumple cap), it leaves blood on the car and kicks the camera; the
            // brake lights and the headlights light the car's own lens slots and beams
            var p = Lane(60f, out var dir, true);
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            var car = OrdinaryCar(cars);
            Assert.IsNotNull(car.Lights, $"{car.name}: no VehicleLights");
            Assert.IsNotNull(car.Damage, $"{car.name}: no VehicleDamage");
            Debug.Log($"[Test] car lamps {car.name}: {car.Lights.beams.Length} beams, {car.Lights.lenses.Length} lens slots; damage anchors front {car.Damage.front.Length}, windscreen {car.Damage.windscreen.Length}");
            Assert.Greater(car.Lights.beams.Length, 0, "headlamp beams");
            Assert.Greater(car.Lights.lenses.Length, 0, "lamp lens slots");
            Assert.GreaterOrEqual(car.Damage.front.Length, 4, "blood anchors on the front");
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            car.transform.SetPositionAndRotation(p + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be driving");
            car.devManual = true; car.devGas = 1f;
            float t0 = Time.time;
            while (car.Velocity.magnitude < 11f && Time.time - t0 < 8f) yield return null;
            Assert.Greater(car.Velocity.magnitude, 9f, "the car should get up to about 40 km/h");
            var z = Zombie.Spawn(ZombieVariant.Walker, car.transform.position + car.transform.forward * (car.halfExtents.z + 11f), Quaternion.LookRotation(-car.transform.forward), null);
            AlwaysAnimate(z);
            float maxTrauma = 0f, maxBody = 0f;
            t0 = Time.time;
            while (car.LastImpactTier < 0 && Time.time - t0 < 4f) yield return null;
            for (int i = 0; i < 6; i++)
            {
                yield return null;
                maxTrauma = Mathf.Max(maxTrauma, car.Trauma);
                foreach (var rb in z.GetComponentsInChildren<Rigidbody>()) maxBody = Mathf.Max(maxBody, rb.linearVelocity.magnitude);
            }
            Capture("car_zombie_launch");
            Debug.Log($"[Test] car impact: tier {car.LastImpactTier} at {car.LastImpactSpeed * 3.6f:0} km/h, zombie dead {z.IsDead}, ragdoll up to {maxBody:0.0} m/s, trauma {maxTrauma:0.00}, blood splats {car.Damage.Splats}");
            Assert.AreEqual(2, car.LastImpactTier, "over 25 km/h a zombie hit is a launch");
            Assert.IsTrue(z.IsDead, "a launch at that speed kills a walker");
            Assert.Greater(maxBody, 5.5f, "the body should be thrown with the car's speed, not crumple");
            Assert.Greater(maxTrauma, 0.05f, "the camera should feel the hit");
            Assert.Greater(car.Damage.Splats, 0, "blood on the car");

            // brake lights, then headlights
            car.devGas = 0f; car.devBrake = 1f;
            yield return new WaitForSeconds(0.25f);
            Assert.IsTrue(car.Lights.Braking, $"braking lights the brake lamps (driven {Vehicle.Driven == car}, brake pedal {car.BrakePedal:0.00}, " +
                $"lights enabled {car.Lights.enabled}, active {car.Lights.gameObject.activeInHierarchy}, speed {car.Velocity.magnitude:0.0}, condition {car.condition:0.00}, " +
                $"player dead {gm.Stats && gm.Stats.IsDead})");
            // the lens materials must keep their emission keyword through Unity's material check (it strips _EMISSION
            // from materials whose emission is black: the first run's lamps stayed dark)
            foreach (var lens in car.Lights.lenses)
            {
                var m = lens.renderer ? lens.renderer.sharedMaterials[lens.index] : null;
                Assert.IsTrue(m && m.IsKeywordEnabled("_EMISSION"), $"{car.name}: lamp material {(m ? m.name : "none")} lost its emission keyword");
            }
            car.Lights.ToggleHeadlights();
            yield return null;
            yield return null;
            Assert.IsTrue(car.Lights.HeadlightsOn, "L turns the headlights on");
            // the launch may already have smashed a lamp (8% per hard zombie hit, more on a wall), so check the first
            // unbroken beam: it is lit and it carries the shadows
            int lit = car.Lights.BrokenHeads;
            if (lit < car.Lights.beams.Length)
            {
                Assert.IsTrue(car.Lights.beams[lit].enabled, $"L turns the remaining headlight on ({lit} smashed)");
                Assert.AreEqual(LightShadows.Soft, car.Lights.beams[lit].shadows, "the first working beam casts shadows");
            }
            Capture("car_headlights_brake");
            car.devBrake = 0f; car.devManual = false;
            car.Exit();
            yield return null;
            Assert.IsFalse(car.Lights.beams[0].enabled, "the lamps go out with the driver gone");
        }

        [UnityTest]
        public IEnumerator Crawler_LiesOnTheGround_NotInIt()
        {
            // third playtest: crawlers sank half into kerbs and slopes
            var p = Lane(14f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var z = Zombie.Spawn(ZombieVariant.Crawler, p + dir * 12f, Quaternion.LookRotation(-dir), null);
            AlwaysAnimate(z);
            yield return new WaitForSeconds(0.5f);
            float worst = 0f; string where = "";
            float floating = 0f;     // the worst sample's lowest bone above the ground (logged)
            var lows = new List<float>();
            int found = 0;
            for (int i = 0; i < 16; i++)
            {
                yield return new WaitForSeconds(0.25f);
                float lowest = float.MaxValue;
                // every limb that can rest on the ground: reaching forward, the hand is the lowest point and the
                // chest is lifted 0.3 m by the arm (2026-11-29), which is the crawl, not floating
                foreach (var bone in new[] { "Head", "Hips", "Foot.L", "Foot.R", "LowerArm.L", "Hand.L", "Hand.R", "LowerLeg.L", "LowerLeg.R" })
                {
                    var t = ZombieMecanim.Bone(z, bone);
                    if (!t) continue;
                    found++;
                    if (!Physics.Raycast(t.position + Vector3.up * 1.5f, Vector3.down, out var g, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    float under = g.point.y - t.position.y;          // > 0: the bone is below the ground
                    if (under > worst) { worst = under; where = bone + " at " + t.position.ToString("0.0"); }
                    lowest = Mathf.Min(lowest, -under);
                }
                if (lowest < float.MaxValue) { floating = Mathf.Max(floating, lowest); lows.Add(lowest); }
            }
            Capture("play_crawler");
            lows.Sort();
            float typical = lows.Count > 0 ? lows[lows.Count / 2] : 0f;
            Debug.Log($"[Test] crawler: deepest bone {worst:0.00} m into the ground, lowest bone {typical:0.00} m above it typically, up to {floating:0.00} " +
                      $"(samples {string.Join(" ", lows.ConvertAll(v => v.ToString("0.00")))})");
            // a missing bone used to be skipped silently: after a rig change the test would have passed checking nothing
            Assert.Greater(found, 16 * 8, "the crawler's head, hips, hands, legs, feet and forearm bones were not found");
            Assert.Less(worst, 0.12f, "a crawler's " + where + " sank " + worst.ToString("0.00") + " m into the ground");
            // and not in the air: the first Mixamo crawlers lay flat 0.7 m up and this test passed (2026-11-29). Judged on
            // the typical sample: a crawl stroke lifts the whole body about 0.3 m for a moment, and one such moment
            // (0.31 m) failed the worst-sample check on a sound crawler
            Assert.Less(typical, 0.25f, "the crawler floats: its lowest bone is typically " + typical.ToString("0.00") + " m above the ground");
            Assert.Less(floating, 0.45f, "the crawler floats: its lowest bone rose " + floating.ToString("0.00") + " m above the ground");
            z.Despawn();
        }

        [UnityTest]
        public IEnumerator Items_EatDrinkBandage_TakeTimeAndShowTheArms()
        {
            // sixth playtest: "add an eating animation to food, drinking to drinks, and a bandaging one to bandages and
            // healing items". Using one lowers the weapon, the gloved arms bring the item to the mouth (or wind the
            // bandage round the left forearm), and it works when the motion ends.
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var user = ItemUser.Local;
            Assert.IsNotNull(user, "the player should have an ItemUser");
            var gun = Give("glock");
            gm.Weapons.Equip(gm.Inventory.IndexOf(gun));
            yield return new WaitForSeconds(0.5f);
            foreach (var id in new[] { "canned_beans", "water_bottle", "bandage" })
            {
                var stack = Give(id);
                var c = (ConsumableDefinition)stack.def;
                Assert.IsNotNull(c.useViewModel, $"{id}: no use arms");
                gm.Stats.hunger = 30f; gm.Stats.thirst = 30f;
                if (c.stopsBleeding) gm.Stats.bleeding = true;
                int before = gm.Inventory.Count(c);
                float hunger = gm.Stats.hunger, thirst = gm.Stats.thirst;
                ItemActions.Use(gm.Inventory.IndexOf(stack));
                Assert.IsTrue(user.Busy, $"{id}: using it should take time");
                Assert.AreEqual(before, gm.Inventory.Count(c), $"{id}: used up only when the motion ends");
                var arms = user.Arms;
                Assert.IsNotNull(arms, $"{id}: the arms should be in front of the camera");
                Assert.IsNotNull(arms.grip ? arms.grip.Find("Held") : null, $"{id}: the item should be in the right fist");
                Assert.IsFalse(gm.Weapons.Rigged && gm.Weapons.Rigged.gameObject.activeInHierarchy, $"{id}: the gun should be put down while using it");
                yield return new WaitForSeconds(c.UseTime * 0.38f);
                Capture($"use_{id}");
                float t0 = Time.time;
                while (user.Busy && Time.time - t0 < 6f) yield return null;
                Assert.IsFalse(user.Busy, $"{id}: the use never finished");
                Assert.AreEqual(before - 1, gm.Inventory.Count(c), $"{id}: one should be used up");
                if (c.hunger > 0f) Assert.Greater(gm.Stats.hunger, hunger, $"{id}: food should feed");
                if (c.thirst > 0f) Assert.Greater(gm.Stats.thirst, thirst, $"{id}: a drink should quench");
                if (c.stopsBleeding) Assert.IsFalse(gm.Stats.bleeding, $"{id}: a bandage should stop the bleeding");
                yield return null;
                Assert.IsTrue(gm.Weapons.Rigged && gm.Weapons.Rigged.gameObject.activeInHierarchy, $"{id}: the gun should come back up");
            }
        }

        [UnityTest]
        public IEnumerator Zombies_BodyStaysOverItsAgent_WhileMoving()
        {
            // sixth playtest: "crawling zombies fly left and right along the ground", "this zombie's walk goes wrong" (the
            // Blind). Every gait clip kept its ground travel in the pose: the body went 0.7-2.9 m ahead of the agent and
            // snapped back at each loop. Now the agent alone moves the zombie: the hips stay over it, without jumps.
            var p = Lane(16f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            var list = new List<Zombie>();
            foreach (var v in new[] { ZombieVariant.Crawler, ZombieVariant.Blind, ZombieVariant.Walker, ZombieVariant.Runner })
            {
                var z = Zombie.Spawn(v, p + dir * 14f + side * (list.Count * 2.5f - 4f), Quaternion.LookRotation(side), null);
                AlwaysAnimate(z);
                list.Add(z);
            }
            yield return new WaitForSeconds(0.3f);
            var hips = list.ConvertAll(z => ZombieMecanim.Bone(z, "Hips"));
            var last = new Vector3[list.Count];
            var far = new float[list.Count];
            var jump = new float[list.Count];
            var moved = new float[list.Count];
            var start = list.ConvertAll(z => z.transform.position);
            for (float t = 0f; t < 5f; t += Time.deltaTime)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var z = list[i];
                    var ag = z.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    // walk across the view, a few metres each way
                    if (ag && ag.enabled && ag.isOnNavMesh) ag.SetDestination(start[i] + side * (Mathf.Repeat(t, 4f) < 2f ? 6f : -6f));
                    Vector3 local = z.transform.InverseTransformPoint(hips[i].position);
                    Vector2 flat = new Vector2(local.x, local.z);
                    far[i] = Mathf.Max(far[i], flat.magnitude);
                    if (t > 0f) jump[i] = Mathf.Max(jump[i], (flat - new Vector2(last[i].x, last[i].z)).magnitude);
                    last[i] = local;
                    moved[i] = Mathf.Max(moved[i], Vector3.Distance(z.transform.position, start[i]));
                }
                yield return null;
            }
            Capture("play_zombies_moving");
            for (int i = 0; i < list.Count; i++)
            {
                Debug.Log($"[Test] {list[i].variant} moving: hips up to {far[i]:0.00} m from the agent's centre, biggest jump {jump[i] * 100f:0.0} cm in a frame, moved {moved[i]:0.0} m");
                Assert.Greater(moved[i], 0.8f, $"{list[i].variant}: the zombie should have moved");
                // a crawler's hips lie behind its middle (the body is along the ground); a standing body's are over it
                Assert.Less(far[i], list[i].variant == ZombieVariant.Crawler ? 0.6f : 0.35f, $"{list[i].variant}: the body wandered off its agent");
                Assert.Less(jump[i], 0.15f, $"{list[i].variant}: the body jumped {jump[i]:0.00} m in one frame");
            }
            foreach (var z in list) z.Despawn();
        }

        [UnityTest]
        public IEnumerator Days_GetHarder_AndUnlockTypes()
        {
            Assert.IsFalse(Progression.Unlocked(ZombieVariant.Blind, 1));
            Assert.IsTrue(Progression.Unlocked(ZombieVariant.Blind, 2));
            Assert.IsFalse(Progression.Unlocked(ZombieVariant.Giant, 5));
            Assert.IsTrue(Progression.Unlocked(ZombieVariant.Giant, 6));
            var p = Lane(12f, out var dir);
            var z1 = Zombie.Spawn(ZombieVariant.Walker, p + dir * 30f, Quaternion.identity, null);
            float hp1 = z1.maxHealth;
            DayNightCycle.I.SetDay(8);
            var z8 = Zombie.Spawn(ZombieVariant.Walker, p + dir * 32f, Quaternion.identity, null);
            Assert.Greater(z8.maxHealth, hp1 * 1.3f, "a walker on day 8 should be clearly tougher than on day 1");
            // rework 2 (master plan RC4): a reduced horde on night 2, then every 4 days; the Behemoth on day 10
            Assert.AreEqual(3, Progression.DaysToHorde(7));
            Assert.IsTrue(Progression.IsHordeDay(10));
            var first = Progression.Plan(1); var plan10 = Progression.Plan(Progression.HordeNumber(10));
            Assert.Greater(plan10.waves * plan10.waveSize, first.waves * first.waveSize, "each horde night should be bigger");
            Assert.IsFalse(first.boss); Assert.IsTrue(plan10.boss);
            z1.Despawn(); z8.Despawn();
            yield return null;
        }

        [UnityTest]
        public IEnumerator HordeNight_SendsWaves_AndABoss()
        {
            var p = Lane(12f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            DayNightCycle.I.SetDay(10);
            var d = ZombieDirector.I;
            d.StartHordeNight(Progression.HordeNumber(10));   // rework 2 (RC4): day 10 is the Behemoth's night
            Assert.IsTrue(d.HordeNightActive);
            int before = Zombie.All.Count;
            Zombie boss = null;
            for (int w = 0; w < d.WavesTotal && !boss; w++)
            {
                Assert.IsTrue(d.SpawnWave(gm.Player.transform.position), "wave " + (w + 1) + " found no room");
                boss = Zombie.Boss;
                yield return null;
            }
            Assert.Greater(Zombie.All.Count, before + 20, "the waves should bring a crowd");
            Assert.IsNotNull(boss, "the horde night on day 10 ends with a boss");
            Assert.Greater(boss.maxHealth, 1500f);
            int xpBefore = gm.Skills.Xp + gm.Skills.Level * 100000;
            boss.TakeDamage(new DamageInfo { amount = 1e6f, point = boss.transform.position + Vector3.up, direction = dir });
            Assert.IsNull(Zombie.Boss, "the boss should be gone from the HUD when it dies");
            Assert.Greater(gm.Skills.Xp + gm.Skills.Level * 100000, xpBefore, "killing the boss gives XP");
            yield return new WaitForSeconds(0.3f);
            int drops = 0;
            foreach (var wi in Object.FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                if (Vector3.Distance(wi.transform.position, boss.transform.position) < 6f) drops++;
            Assert.GreaterOrEqual(drops, 3, "the boss should drop its loot");
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
        }

        [UnityTest]
        public IEnumerator Skills_LevelUp_AndPerksWork()
        {
            yield return null;
            var s = gm.Skills;
            Assert.AreEqual(0, s.Points);
            s.AddXp(s.XpToNext);
            Assert.AreEqual(2, s.Level);
            Assert.AreEqual(1, s.Points, "a level gives a point");
            Assert.IsTrue(s.Buy(SkillId.Maintenance));
            Assert.Less(s.WearMultiplier, 1f, "Maintenance: weapons wear slower");
            Assert.IsFalse(s.Buy(SkillId.PackMule), "no points left");
            int cap = gm.Inventory.Capacity;
            s.AddXp(s.XpToNext);
            Assert.IsTrue(s.Buy(SkillId.PackMule));
            Assert.AreEqual(cap + 2, gm.Inventory.Capacity, "Pack Mule adds two slots");
            s.AddXp(s.XpToNext);
            Assert.IsTrue(s.Buy(SkillId.IronLungs));
            Assert.AreEqual(115f, gm.Stats.maxStamina, 0.01f, "Iron Lungs raises max stamina");
            yield return null;
        }

        [UnityTest]
        public IEnumerator EquipFromBackpack_MovesToAQuickSlot()
        {
            // weapons are held from the quick slots: equipping one from the backpack brings it to the hotbar,
            // swapping with the weapon in hand when the quick slots are full
            var inv = gm.Inventory;
            var bat = gm.database.Get("baseball_bat");
            for (int q = 0; q < Inventory.HotbarSize; q++) if (inv.Get(q) == null) inv.slots[q] = new ItemStack(bat) { durability = 1f };
            inv.NotifyChanged();
            int held = 2;
            gm.Weapons.Equip(held);
            var inHand = inv.Get(held);
            var ak = Give("ak47");
            int from = inv.IndexOf(ak);
            Assert.GreaterOrEqual(from, Inventory.HotbarSize, "with full quick slots the AK should land in the backpack");
            gm.Weapons.Equip(from);
            yield return null;
            Assert.AreSame(ak, gm.Weapons.EquippedStack);
            Assert.AreEqual(held, inv.IndexOf(ak), "the AK should take the place of the weapon in hand");
            Assert.AreEqual(held, gm.Weapons.EquippedSlot);
            Assert.AreEqual(from, inv.IndexOf(inHand), "the weapon that was in hand goes where the AK was");

            // with a free quick slot it goes there instead
            var glock = Give("glock");
            inv.slots[4] = null;
            inv.NotifyChanged();
            Assert.GreaterOrEqual(inv.IndexOf(glock), Inventory.HotbarSize);
            gm.Weapons.Equip(inv.IndexOf(glock));
            yield return null;
            Assert.AreEqual(4, inv.IndexOf(glock));
            Assert.AreEqual(4, gm.Weapons.EquippedSlot);
        }

        [UnityTest]
        public IEnumerator GunSounds_EachGunHasItsOwnLayers_AndRoomsSoundDifferent()
        {
            // third playtest: "all of them sound the same". Every firearm needs its own report, mechanism and both
            // tails, the loudness order has to hold, and the safehouse has to count as indoors while the street does not.
            // (Rework 2 audio: the synthesized thump and body layers are gone; tails are recordings, compared on average
            // length per set because each set holds several takes.)
            var fx = AudioFX.Ensure();
            yield return null;
            var seen = new HashSet<string>();
            foreach (var w in gm.database.Weapons)
            {
                if (!w || !w.IsFirearm) continue;
                var p = GunSound.For(w);
                seen.Add(p.key);
                foreach (var g in new[] { "shot_" + p.key, "tail_out_" + p.key, "tail_in_" + p.key })
                    Assert.IsNotNull(fx.Resolve(g, out _), $"{w.id}: no clip for {g}");
                if (p.mechGain > 0f) Assert.IsNotNull(fx.Resolve("mech_" + p.key, out _), $"{w.id}: no clip for mech_{p.key}");
                float Mean(string key) { var e = fx.Manifest.Find(key); float s = 0f; foreach (var c in e.clips) s += c.length; return s / e.clips.Count; }
                Assert.Greater(Mean("tail_out_" + p.key), Mean("tail_in_" + p.key), $"{w.id}: the outdoor tails should ring longer than the room's");
            }
            Assert.GreaterOrEqual(seen.Count, 5, "each gun family should have its own sound set");
            WeaponDefinition W(string id) => gm.database.Get<WeaponDefinition>(id);
            Assert.Greater(GunSound.For(W("deagle")).gain, GunSound.For(W("glock")).gain, "a Desert Eagle is louder than a Glock");
            Assert.Greater(GunSound.For(W("pump_shotgun")).gain, GunSound.For(W("uzi")).gain);

            var inside = gm.firstSpawn.position + Vector3.up * 1.6f;
            Assert.IsTrue(GunSound.Indoors(inside), "the safehouse should sound like a room");
            var street = Lane(10f, out _) + Vector3.up * 1.6f;
            Assert.IsFalse(GunSound.Indoors(street), "the open street should not");
            foreach (var w in gm.database.Weapons)
                if (w && w.IsFirearm) { GunSound.Fire(w, false, street); GunSound.Fire(w, true, inside); }
            yield return null;
            // a shot dips the world for a moment (contrast duck), then it comes back
            GunSound.Fire(W("deagle"), false, street);
            Assert.Less(AudioFX.DuckGain, 0.7f, "a shot should duck the world");
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.AreEqual(1f, AudioFX.DuckGain, 0.001f, "the world should come back after the shot");
        }

        [UnityTest]
        public IEnumerator Reload_EachGunHasItsOwnSequence()
        {
            // third playtest: "accurate reload animations". Each gun plays its own steps in order: from empty with the
            // slide or bolt, without it when rounds are left. The shotgun loads one shell at a time and the trigger
            // stops it. Photographs each gun at four moments of an empty reload.
            var p = Lane(8f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return null;
            var fx = AudioFX.Ensure();
            var inv = gm.Inventory;
            foreach (var id in new[] { "glock", "deagle", "uzi", "ak47", "revolver" })
            {
                var g = Give(id);
                var w = (WeaponDefinition)g.def;
                Give(w.ammo.id, Mathf.Min(w.ammo.maxStack, g.MagSize * 2));
                foreach (var e in ReloadPlans.Expected(w.model, true)) Assert.IsNotNull(fx.Resolve(e, out _), $"{id}: no sound for {e}");
                foreach (bool empty in new[] { true, false })
                {
                    if (inv.Count(w.ammo) < g.MagSize) Give(w.ammo.id, g.MagSize);
                    g.ammo = empty ? 0 : 1;
                    gm.Weapons.Equip(inv.IndexOf(g));
                    yield return new WaitForSeconds(0.6f);
                    gm.Weapons.StartReload();
                    Assert.IsTrue(gm.Weapons.IsReloading, $"{id}: the reload did not start");
                    float t0 = Time.time;
                    var moments = empty ? new[] { 0.2f, 0.36f, 0.5f, 0.76f } : new float[0];
                    int shot = 0;
                    while (gm.Weapons.IsReloading && Time.time - t0 < 8f)
                    {
                        if (shot < moments.Length && gm.Weapons.ReloadProgress >= moments[shot]) { Capture($"reload_{id}_{shot}"); shot++; }
                        yield return null;
                    }
                    string how = empty ? "from empty" : "with rounds left";
                    Assert.IsFalse(gm.Weapons.IsReloading, $"{id} {how}: the reload never finished");
                    Assert.AreEqual(g.MagSize, g.ammo, $"{id} {how}: magazine not full");
                    CollectionAssert.AreEqual(ReloadPlans.Expected(w.model, empty), gm.Weapons.ReloadLog,
                        $"{id} {how}: heard {string.Join(", ", gm.Weapons.ReloadLog)}");
                }
                gm.Weapons.Equip(-1);
                inv.TakeAt(inv.IndexOf(g));
                inv.Remove(w.ammo, inv.Count(w.ammo));
            }

            // shotgun: one shell at a time, the first one from empty straight into the chamber
            var sg = Give("pump_shotgun");
            var sw = (WeaponDefinition)sg.def;
            Give(sw.ammo.id, Mathf.Min(sw.ammo.maxStack, sg.MagSize * 2));
            sg.ammo = 0;
            gm.Weapons.Equip(inv.IndexOf(sg));
            yield return new WaitForSeconds(0.6f);
            gm.Weapons.StartReload();
            float s0 = Time.time;
            int last = 0, steps = 0, photo = 0;
            while (gm.Weapons.IsReloading && Time.time - s0 < 10f)
            {
                if (sg.ammo != last) { Assert.AreEqual(last + 1, sg.ammo, "shells go in one at a time"); last = sg.ammo; steps++; }
                if (photo < 4 && gm.Weapons.ReloadProgress >= 0.1f + photo * 0.25f) { Capture($"reload_pump_shotgun_{photo}"); photo++; }
                yield return null;
            }
            // the last shell goes in on the frame the reload ends
            if (sg.ammo != last) { Assert.AreEqual(last + 1, sg.ammo, "shells go in one at a time"); steps++; }
            Assert.AreEqual(sg.MagSize, sg.ammo);
            Assert.AreEqual(sg.MagSize, steps);
            Assert.AreEqual("rl_shell_chamber", gm.Weapons.ReloadLog[0]);
            Assert.AreEqual(sg.MagSize, gm.Weapons.ReloadLog.Count);
            Assert.IsNotNull(fx.Resolve("rl_shell", out _));

            // pulling the trigger stops it with what is loaded so far
            sg.ammo = 0;
            gm.Weapons.StartReload();
            s0 = Time.time;
            while (sg.ammo < 2 && Time.time - s0 < 5f) yield return null;
            Assert.IsTrue(gm.Weapons.InterruptReload(), "the trigger should stop a shell reload");
            Assert.IsFalse(gm.Weapons.IsReloading);
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(2, sg.ammo, "no more shells go in after the trigger");
        }

        [UnityTest]
        public IEnumerator Melee_SwingHitsEveryoneInTheArc()
        {
            // fourth playtest: "make the melee tools swing instead of hitting a single target"
            var p = Lane(10f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return null;
            var bat = Give("baseball_bat");
            gm.Weapons.Equip(gm.Inventory.IndexOf(bat));
            yield return new WaitForSeconds(0.6f);
            var zs = new List<Zombie>();
            foreach (float ang in new[] { -38f, 0f, 38f })
            {
                Vector3 at = p + Quaternion.Euler(0f, ang, 0f) * dir * 1.7f;
                if (NavMesh.SamplePosition(at, out var h, 1f, NavMesh.AllAreas)) at = h.position;
                zs.Add(Zombie.Spawn(ZombieVariant.Walker, at, Quaternion.LookRotation(-dir), null));
            }
            yield return null;
            foreach (var z in zs) { z.maxHealth = z.health = 500f; }
            gm.Stats.stamina = gm.Stats.maxStamina;
            gm.Weapons.StartSwing();
            yield return new WaitForSeconds(0.9f);
            int hit = 0;
            foreach (var z in zs) if (z.health < 500f) hit++;
            Assert.AreEqual(3, hit, "one bat swing should hit all three zombies in front");
            foreach (var z in zs) if (z) z.Despawn();

            // fists still hit one
            gm.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.4f);
            zs.Clear();
            foreach (float ang in new[] { -10f, 10f })
            {
                Vector3 at = p + Quaternion.Euler(0f, ang, 0f) * dir * 1.2f;
                if (NavMesh.SamplePosition(at, out var h, 1f, NavMesh.AllAreas)) at = h.position;
                zs.Add(Zombie.Spawn(ZombieVariant.Walker, at, Quaternion.LookRotation(-dir), null));
            }
            yield return null;
            foreach (var z in zs) { z.maxHealth = z.health = 500f; }
            gm.Stats.stamina = gm.Stats.maxStamina;
            gm.Weapons.StartSwing();
            yield return new WaitForSeconds(0.7f);
            hit = 0;
            foreach (var z in zs) if (z.health < 500f) hit++;
            Assert.AreEqual(1, hit, "a punch hits one zombie");
        }

        [UnityTest]
        public IEnumerator Rush_ComesFromEverySide_AndKnowsWhereYouAre()
        {
            // fourth playtest: big hordes, "a LOT of zombies come all at once from everywhere"
            var p = Lane(10f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return null;
            var director = ZombieDirector.I;
            Assert.IsNotNull(director);
            // no random rush right after the game starts: the first roll used to happen on the first frame, which
            // could drop a rush on the player in the safehouse (and made this test fail now and then)
            Assert.IsFalse(director.RushInProgress, "a rush started by itself right after the game began");
            Assert.Greater(director.NextRushRollAt - Time.time, 60f, "the first random rush roll should wait about 90 s after the start");
            Assert.IsTrue(director.StartRush(p));
            float t0 = Time.time;
            yield return null;
            while (director.RushInProgress && Time.time - t0 < 15f) yield return null;
            var mob = director.LastRush.FindAll(z => z);
            Debug.Log($"[Test] rush: {mob.Count} zombies");
            Assert.GreaterOrEqual(mob.Count, 24, "a day-one rush should be about 30 zombies");
            var sectors = new HashSet<int>();
            foreach (var z in mob)
            {
                var d = z.transform.position - p;
                sectors.Add(Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f) / 90f));
                Assert.IsTrue(z.Rushing && z.IsChasing, "everyone in a rush comes for you");
            }
            Assert.GreaterOrEqual(sectors.Count, 3, "they should come from at least three sides");
        }

        [UnityTest]
        public IEnumerator MapDressing_SitsOnTheGround()
        {
            // fourth playtest: lamps faced the houses, bins hovered, graffiti hung off walls, bodies sank under the
            // road and the dead bodies used the old models
            yield return null;
            Physics.SyncTransforms();
            // roads are solid
            var roads = MainRoads();
            Assert.IsNotNull(roads, "no Roads object");
            int roadCols = roads.GetComponentsInChildren<MeshCollider>().Length;
            Assert.Greater(roadCols, 10, "roads need colliders");

            bool OnRoad(Vector3 at)
            {
                foreach (var h in Physics.RaycastAll(at + Vector3.up * 6f, Vector3.down, 14f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    if (!(h.collider is MeshCollider) || !h.collider.transform.IsChildOf(roads.transform)) continue;
                    // the raised pavements and kerbs (rework 2, MAP008) are in the Roads group too, in their "Ground_"
                    // materials: only the carriageway counts as road (with the pavement counted, no lamp could pass)
                    var mr = h.collider.GetComponent<MeshRenderer>();
                    if (h.collider.name.StartsWith("Ground_") || (mr && mr.sharedMaterial && mr.sharedMaterial.name.StartsWith("Ground_"))) continue;
                    return true;
                }
                return false;
            }
            // lamps reach over the road
            int lamps = 0, overRoad = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("StreetLamp")) continue;
                // this guards Morriston's kerbside lamps (fourth playtest: they faced the houses); the remaster's open
                // world adds quay lamps on the docks apron and section lamps over the sections' own road meshes, which
                // are not part of Morriston's "Roads" group
                if (Mathf.Abs(t.position.x) > 512f || Mathf.Abs(t.position.z) > 512f) continue;
                lamps++;
                if (OnRoad(t.position + t.forward * 3.2f) && !OnRoad(t.position - t.forward * 3.2f)) overRoad++;
            }
            Debug.Log($"[Test] lamps {lamps}, arm over the road {overRoad}");
            Assert.Greater(lamps, 20);
            Assert.GreaterOrEqual(overRoad, lamps * 0.8f, "street lamps should reach over the road");

            // wheelie bins stand on the ground
            int bins = 0, grounded = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("WheelieBin")) continue;
                bins++;
                float best = float.MinValue;
                foreach (var h in Physics.RaycastAll(t.position + Vector3.up * 0.6f, Vector3.down, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(t) && h.point.y > best) best = h.point.y;
                if (best > float.MinValue && Mathf.Abs(best - t.position.y) < 0.05f) grounded++;
            }
            Debug.Log($"[Test] bins {bins}, on the ground {grounded}");
            Assert.Greater(bins, 10);
            Assert.GreaterOrEqual(grounded, bins * 0.95f, "bins should stand on the ground");

            // graffiti lies on a wall. Each building's tags are merged into one "Graffiti" mesh when its prefab is
            // saved, four vertices per tag, so every quad is checked: wall right behind each of its corners.
            int tags = 0, onWall = 0, odd = 0, buildingsChecked = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.name.StartsWith("Graffiti") || !mf.sharedMesh || !mf.gameObject.activeInHierarchy) continue;
                if (buildingsChecked++ > 400) break;   // a big sample is enough; the whole map would take minutes
                var v = mf.sharedMesh.vertices;
                if (v.Length % 4 != 0) { odd++; continue; }
                for (int q = 0; q < v.Length; q += 4)
                {
                    tags++;
                    Vector3 c = Vector3.zero;
                    var w = new Vector3[4];
                    for (int k = 0; k < 4; k++) { w[k] = mf.transform.TransformPoint(v[q + k]); c += w[k] * 0.25f; }
                    Vector3 n = Vector3.Cross(w[1] - w[0], w[2] - w[0]).normalized;
                    bool all = true;
                    string why = null;
                    for (int k = 0; k < 4 && all; k++)
                    {
                        Vector3 wp = Vector3.Lerp(c, w[k], 0.85f);
                        // either side may face the wall (the quad's winding doesn't say which); a thin wall's far
                        // face or a bin in front must not count, so a point passes if EITHER ray finds a surface at the tag
                        bool fromFront = Physics.Raycast(wp + n * 0.3f, -n, out var h1, 0.6f) && Mathf.Abs(Vector3.Dot(h1.point - wp, n)) <= 0.15f;
                        bool fromBack = Physics.Raycast(wp - n * 0.3f, n, out var h2, 0.6f) && Mathf.Abs(Vector3.Dot(h2.point - wp, n)) <= 0.15f;
                        if (!fromFront && !fromBack) { all = false; why = $"corner {k}: no surface at the tag (front ray {(h1.collider ? h1.collider.name : "-")}, back ray {(h2.collider ? h2.collider.name : "-")})"; }
                    }
                    if (all) onWall++;
                    else if (tags - onWall <= 12)
                    {
                        var b = mf.transform; string chain = b.name; for (int up = 0; up < 3 && b.parent; up++) { b = b.parent; chain = b.name + "/" + chain; }
                        Debug.Log($"[Test] graffiti off the wall: {chain} at {c} size {(w[0] - w[2]).magnitude:0.0} m, {why}");
                        if (tags - onWall <= 3 && Camera.main)
                        {
                            // photograph it from the side, so a gap between tag and wall shows
                            var cam = Camera.main.transform;
                            Vector3 side = Vector3.Cross(Vector3.up, n).normalized;
                            cam.position = c + n * 1.6f + side * 1.4f + Vector3.up * 0.2f;
                            cam.rotation = Quaternion.LookRotation(c - cam.position);
                            Capture($"graffiti_fail_{tags - onWall}");
                        }
                    }
                }
            }
            Debug.Log($"[Test] graffiti: {buildingsChecked} buildings, {tags} tags, flat on a wall {onWall}, meshes not in quads {odd}");
            Assert.Greater(tags, 20, "expected graffiti on the map");
            Assert.GreaterOrEqual(onWall, tags * 0.97f, "graffiti should lie flat on a wall");

            // dead bodies are real zombie models dropped as ragdolls
            var corpses = Object.FindObjectsByType<CorpseProp>(FindObjectsSortMode.None);
            Assert.Greater(corpses.Length, 5, "the map should have dead bodies");
            var cp = corpses[0];
            gm.Player.Teleport(cp.transform.position + Vector3.right * 4f, 0f);
            float t0 = Time.time;
            Zombie body = null;
            while (!body && Time.time - t0 < 4f)
            {
                yield return null;
                foreach (var z in Object.FindObjectsByType<Zombie>(FindObjectsSortMode.None))
                    if (z.IsDead && (z.transform.position - cp.transform.position).sqrMagnitude < 9f) { body = z; break; }
            }
            Assert.IsNotNull(body, "a body marker should drop a real zombie corpse when you come near");
            Assert.IsFalse(Zombie.All.Contains(body), "a placed body is not a live zombie");
            yield return new WaitForSeconds(2.5f);
            Assert.IsTrue(body.Ragdolled, "the body should be a ragdoll");
            Capture("map_dead_body");
        }

        [UnityTest]
        public IEnumerator StreetKit_RealModels_AndDressingDensity()
        {
            // eighth playtest (MAP008): "the models around still look like silly Unity polys" - a flat red postbox,
            // primitive bins and bollards, bare pavements, empty streets. Every piece of street furniture must be a
            // textured kit model, and the dressing must reach the research's density (per 100 m of street).
            yield return null;
            // the world's own group (a section has a "Props" node of its own, which Find("Props") returned first)
            var props = GameObject.Find("/World/Props");
            Assert.IsNotNull(props, "no World/Props group");
            int furniture = 0, textured = 0;
            var flat = new List<string>();
            string[] kinds = { "StreetLamp", "PostBox", "LitterBin", "WheelieBin", "BusStop", "Bench", "Skip", "BinBag", "Gully", "Bollard", "TrafficCone" };
            foreach (var r in props.GetComponentsInChildren<MeshRenderer>(true))
            {
                // street furniture only: walk up to the named root
                Transform t = r.transform; string kind = null;
                for (int up = 0; up < 4 && t && kind == null; up++, t = t.parent)
                    foreach (var k in kinds) if (t.name.StartsWith(k)) { kind = k; break; }
                if (kind == null) continue;
                furniture++;
                var m = r.sharedMaterial;
                if (m && m.mainTexture) textured++;
                else if (flat.Count < 10) flat.Add($"{kind}/{r.name} ({(m ? m.name : "no material")})");
            }
            Debug.Log($"[Test] street furniture renderers {furniture}, textured {textured}; flat: {string.Join(", ", flat)}");
            Assert.Greater(furniture, 300, "expected the street kit on the map");
            Assert.GreaterOrEqual(textured, furniture * 0.98f, "street furniture must be textured models, not flat-coloured boxes");

            // the dressing layer: decals in batched meshes, Swansea's bags, drains, poles, stories
            int Count(string prefix) { int n = 0; foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name.StartsWith(prefix)) n++; return n; }
            int decalMeshes = Count("Dress_"), bags = Count("BinBag"), gullies = Count("Gully"), bodies = Count("CoveredBody");
            int poles = Count("TelegraphPole"), wheelies = Count("WheelieBin");
            Debug.Log($"[Test] dressing: decal meshes {decalMeshes}, bags {bags}, gullies {gullies}, covered bodies {bodies}, telegraph poles {poles}, wheelie bins {wheelies}");
            Assert.Greater(decalMeshes, 40, "litter, leaves, stains and posters should be laid along the streets");
            Assert.Greater(bags, 150, "Swansea's kerbside is bags: expected bag piles along the terraces");
            Assert.Greater(gullies, 60, "a drain gully every 20-28 m of kerb");
            Assert.Greater(bodies, 3, "covered bodies tell the outbreak's story");
            Assert.Greater(poles, 10, "telegraph poles and drop wires on the terraced streets");
            Assert.Less(wheelies, bags, "bags, not wheelie bins (research W6)");

            // no kit prop of the dressing stands in a doorway: the spot just outside every front door is clear
            int doors = 0, blocked = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "DoorMarker" || !t.parent) continue;
                doors++;
                Vector3 outside = t.position + t.parent.forward * 1.2f + Vector3.up * 0.5f;
                foreach (var c in Physics.OverlapSphere(outside, 0.35f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    Transform p = c.transform; bool dressing = false;
                    for (int up = 0; up < 5 && p; up++, p = p.parent) if (p.name == "Dressing") dressing = true;
                    if (dressing) { blocked++; if (blocked <= 5) Debug.Log($"[Test] dressing at a door: {c.name} by {t.parent.name}"); break; }
                }
            }
            Debug.Log($"[Test] doors {doors}, dressing in front of one {blocked}");
            Assert.AreEqual(0, blocked, "street dressing must keep every doorway clear");
        }

        [UnityTest]
        public IEnumerator Trees_AreRealSizedAndClear()
        {
            // fourth playtest: "make the trees bigger and proper" (MAP002). Real species 9-17 m tall with three LODs,
            // trunks standing on the ground, crowns kept out of the houses, and only the trunk is solid
            yield return null;
            Physics.SyncTransforms();
            var buildings = GameObject.Find("Buildings");
            var trees = new List<LODGroup>();
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                if (g.name.StartsWith("Tree_")) trees.Add(g);
            Assert.Greater(trees.Count, 300, "the map should have its trees");

            var species = new HashSet<string>();
            int tall = 0, lods = 0, grounded = 0, trunkOnly = 0, inRoof = 0;
            LODGroup broadleaf = null, conifer = null;
            foreach (var g in trees)
            {
                var t = g.transform;
                var parts = g.name.Split('_');
                if (parts.Length > 1) species.Add(parts[1]);
                if (g.lodCount == 3) lods++;
                var lod0 = g.GetLODs()[0].renderers[0];
                var b = lod0.bounds;
                if (b.size.y >= 8f) tall++;
                var cols = t.GetComponentsInChildren<Collider>();
                if (cols.Length == 1 && cols[0] is CapsuleCollider) trunkOnly++;
                float best = float.MinValue;
                foreach (var h in Physics.RaycastAll(t.position + Vector3.up * 1f, Vector3.down, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(t) && h.point.y > best) best = h.point.y;
                if (best > float.MinValue && Mathf.Abs(best - t.position.y) < 0.35f) grounded++;
                // the core of the crown (above head height, inner part of the leaves) must not sit inside a building
                float lowY = b.min.y + 4f;
                var core = new Vector3(b.extents.x * 0.5f, Mathf.Max(0.5f, (b.max.y - lowY) * 0.4f), b.extents.z * 0.5f);
                var centre = new Vector3(b.center.x, (lowY + b.max.y) * 0.5f, b.center.z);
                foreach (var c in Physics.OverlapBox(centre, core, Quaternion.identity, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (buildings && c.transform.IsChildOf(buildings.transform)) { inRoof++; break; }
                if (!broadleaf && (g.name.Contains("Oak") || g.name.Contains("Sycamore"))) broadleaf = g;
                if (!conifer && (g.name.Contains("Spruce") || g.name.Contains("Pine"))) conifer = g;
            }
            Debug.Log($"[Test] trees {trees.Count}: species {string.Join(",", species)}, >=8 m {tall}, 3 LODs {lods}, on the ground {grounded}, trunk collider only {trunkOnly}, crown in a building {inRoof}");
            Assert.GreaterOrEqual(species.Count, 5, "oak, sycamore, ash, birch, spruce and pine");
            Assert.AreEqual(trees.Count, lods, "every tree has three LODs");
            Assert.GreaterOrEqual(tall, trees.Count * 0.95f, "trees should be real size (8 m and up)");
            Assert.AreEqual(trees.Count, trunkOnly, "only the trunk is solid; leaves never stop the player or a bullet");
            Assert.GreaterOrEqual(grounded, trees.Count * 0.97f, "trunks should stand on the ground");
            Assert.LessOrEqual(inRoof, trees.Count * 0.03f, "crowns should not grow through houses");

            // shrubs from the same generator: no collider (you push through), standing on the ground
            int shrubs = 0, shrubGrounded = 0, shrubSolid = 0;
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!g.name.StartsWith("Shrub_")) continue;
                shrubs++;
                if (g.GetComponentsInChildren<Collider>().Length > 0) shrubSolid++;
                float best = float.MinValue;
                foreach (var h in Physics.RaycastAll(g.transform.position + Vector3.up * 1f, Vector3.down, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (h.point.y > best) best = h.point.y;
                if (best > float.MinValue && Mathf.Abs(best - g.transform.position.y) < 0.35f) shrubGrounded++;
            }
            Debug.Log($"[Test] shrubs {shrubs}, on the ground {shrubGrounded}, with a collider {shrubSolid}");
            Assert.Greater(shrubs, 50, "the new shrubs should replace the old bushes");
            Assert.AreEqual(0, shrubSolid, "shrubs are not solid");
            Assert.GreaterOrEqual(shrubGrounded, shrubs * 0.95f, "shrubs should stand on the ground");

            // photographs from eye height, 22 m away
            foreach (var g in new[] { broadleaf, conifer })
            {
                if (!g) continue;
                var p = g.transform.position;
                CaptureFrom(p + new Vector3(16f, 1.7f, -15f), p + Vector3.up * 6f, "tree_" + g.name);
            }
        }

        [UnityTest]
        public IEnumerator Trees_ArePhotoTexturedAndMoveInTheWind()
        {
            // rework 2, eighth playtest (ART008): "the models around still look like silly Unity polys ... follow ONE
            // style". The trees were faceted vertex-coloured blobs next to photo-textured houses. Every tree and shrub
            // must now be drawn by the vegetation shader with photo bark and alpha-cut photo leaf cards, cross-fade
            // between its levels, carry the wind channel, and visibly move.
            yield return null;
            int groups = 0, foliage = 0, textured = 0, crossFade = 0, windy = 0;
            string firstBad = null;
            LODGroup sample = null;
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!g.name.StartsWith("Tree_") && !g.name.StartsWith("Shrub_")) continue;
                groups++;
                if (g.fadeMode == LODFadeMode.CrossFade) crossFade++;
                bool allFoliage = true, allTextured = true;
                foreach (var lod in g.GetLODs())
                    foreach (var r in lod.renderers)
                    {
                        if (!r) continue;
                        foreach (var m in r.sharedMaterials)
                        {
                            if (!m || m.shader.name != "DV/Foliage") { allFoliage = false; continue; }
                            if (!m.GetTexture("_BaseMap") || !m.GetTexture("_BumpMap")) allTextured = false;
                        }
                    }
                if (allFoliage) foliage++; else if (firstBad == null) firstBad = g.name;
                if (allTextured && allFoliage) textured++;
                var mf = g.GetLODs()[0].renderers[0].GetComponent<MeshFilter>();
                var uv2 = new List<Vector2>();
                if (mf && mf.sharedMesh) mf.sharedMesh.GetUVs(1, uv2);
                if (uv2.Count > 0 && uv2.Exists(w => w.x > 0.5f) && mf.sharedMesh.subMeshCount == 2) windy++;
                if (!sample && g.name.StartsWith("Tree_Oak") && g.transform.position.magnitude < 600f) sample = g;
            }
            Debug.Log($"[Test] vegetation {groups}: DV/Foliage {foliage}, photo-textured {textured}, cross-fade {crossFade}, wind channel {windy}{(firstBad != null ? ", first other: " + firstBad : "")}");
            Assert.Greater(groups, 300, "the map should have its trees and shrubs");
            Assert.AreEqual(groups, foliage, "every tree and shrub uses the vegetation shader (no vertex-colour blobs)");
            Assert.AreEqual(groups, textured, "bark and leaves carry photo albedo and normal maps");
            Assert.AreEqual(groups, crossFade, "levels cross-fade instead of popping");
            Assert.AreEqual(groups, windy, "every model has bark and leaf submeshes and the wind channel");

            // the crown moves: two renders of the same oak 0.6 s apart must differ (wind sway and leaf flutter)
            if (sample)
            {
                var b = sample.GetLODs()[0].renderers[0].bounds;
                var go = new GameObject("WindCam");
                var cam = go.AddComponent<Camera>();
                // a plain camera (no post-processing, so no film grain) under the crown, looking up at it against the
                // sky; the drifting cloud cookie is switched off so only the tree can change between the two frames
                cam.enabled = false;
                cam.fieldOfView = 60f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 200f;
                var foot = sample.transform.position;
                go.transform.position = foot + new Vector3(4f, 1.7f, -4f);
                go.transform.LookAt(new Vector3(b.center.x, b.center.y + b.extents.y * 0.2f, b.center.z));
                var sun = RenderSettings.sun;
                var cookie = sun ? sun.cookie : null;
                if (sun) sun.cookie = null;
                var rt = new RenderTexture(256, 256, 24);
                cam.targetTexture = rt;
                Color[] Grab()
                {
                    cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    var t = new Texture2D(256, 256, TextureFormat.RGB24, false);
                    t.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); t.Apply();
                    RenderTexture.active = prev;
                    var px = t.GetPixels(); Object.Destroy(t); return px;
                }
                var a = Grab();
                float t0 = Time.time;
                while (Time.time - t0 < 0.6f) yield return null;
                var c = Grab();
                double diff = 0, lum = 0;
                for (int i = 0; i < a.Length; i++) { diff += Mathf.Abs(a[i].g - c[i].g); lum += a[i].g; }
                diff /= a.Length; lum /= a.Length;
                Debug.Log($"[Test] wind: mean change {diff:0.0000} over 0.6 s (frame mean {lum:0.000})");
                cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(go);
                if (sun) sun.cookie = cookie;
                if (lum > 0.01) Assert.Greater(diff, 0.0015, "the crown should sway and its leaves flutter");
            }
        }

        [UnityTest]
        public IEnumerator Melee_EachWeaponSwingsItsOwnWay()
        {
            // third playtest: proper swing animations for melee tools. Photographs wind-up, strike and follow-through.
            var p = Lane(12f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return null;
            foreach (var id in new[] { "baseball_bat", "machete", "crowbar" })
            {
                var stack = Give(id);
                int slot = -1;
                for (int i = 0; i < gm.Inventory.Capacity; i++) if (gm.Inventory.Get(i) == stack) slot = i;
                Assert.GreaterOrEqual(slot, 0);
                gm.Weapons.Equip(slot);
                yield return new WaitForSeconds(0.7f);
                var w = (WeaponDefinition)stack.def;
                for (int swing = 0; swing < 2; swing++)
                {
                    gm.Stats.stamina = gm.Stats.maxStamina;
                    gm.Weapons.StartSwing();
                    float t0 = Time.time;
                    foreach (var (frac, tag) in new[] { (0.22f, "a_windup"), (0.42f, "b_strike"), (0.62f, "c_follow") })
                    {
                        while (Time.time - t0 < w.swingTime * frac) yield return null;
                        Capture($"swing_{id}_{swing}_{tag}");
                    }
                    while (Time.time - t0 < w.swingTime + 0.1f) yield return null;
                }
            }
        }

        [UnityTest]
        public IEnumerator Game_StartsInTheSafehouse_WithALight()
        {
            yield return null;
            Assert.IsNotNull(gm.firstSpawn.GetComponentInParent<Transform>(), "no first spawn");
            Assert.IsTrue(Surface.Indoors(gm.firstSpawn.position), "the game should start indoors, in the safehouse");
            LootContainer crate = null;
            foreach (var c in Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None)) if (c.containerName == "Safehouse Crate") crate = c;
            Assert.IsNotNull(crate, "the safehouse crate is missing");
            Assert.Less(Vector3.Distance(crate.transform.position, gm.firstSpawn.position), 6f);
            crate.Interact(gm.Interactor);
            Assert.IsTrue(crate.items.Exists(i => i.def.id == "flashlight"), "the crate should always hold a flashlight");
            gm.InventoryOpen = false;
            Assert.AreEqual(0, Object.FindObjectsByType<CraftingStation>(FindObjectsSortMode.None).Length, "no crafting station should be pre-placed: they are built from kits");
            gm.Player.Teleport(gm.firstSpawn.position, gm.firstSpawn.eulerAngles.y);
            yield return new WaitForSeconds(0.3f);
            Capture("play_safehouse");
        }

        /// <summary>
        /// A new game's loading screen must hand over to the game on its own clock. The remaster's bar ended at
        /// 0.9999999 in float arithmetic, the gate waited for 1, and the eighth playtest sat on "100%, waking the dead"
        /// for minutes. Every other test runs with the menu off (batch mode) and the photo tool skips the gate with
        /// DevFinishLoading, so nothing had ever walked this path. This test walks it: no shortcut past the gate.
        /// </summary>
        [UnityTest]
        public IEnumerator LoadingScreen_ReachesReady_AndStartsTheGame()
        {
            Assert.AreEqual(0f, HUD.LoadProgressAt(0f));
            Assert.AreEqual(1f, HUD.LoadProgressAt(HUD.LoadLen), "the bar must be exactly full when the loading time is up");
            Assert.AreEqual(1f, HUD.LoadProgressAt(HUD.LoadLen + 60f));
            float last = 0f;
            for (float t = 0f; t <= HUD.LoadLen + 0.5f; t += 0.01f)
            {
                float p = HUD.LoadProgressAt(t);
                Assert.GreaterOrEqual(p, last, $"the bar went backwards at {t:0.00} s");
                Assert.LessOrEqual(p, 1f);
                last = p;
            }

            var hud = HUD.I;
            Assert.IsNotNull(hud, "no HUD in the scene");
            gm.InMenu = true;
            hud.DevShowScreen(3);       // the loading screen, as New Game opens it
            hud.DevSkipOpening();       // as a key press on the opening card does
            float start = Time.realtimeSinceStartup;
            while (gm.InMenu && Time.realtimeSinceStartup - start < 15f) yield return null;
            float took = Time.realtimeSinceStartup - start;
            Debug.Log($"[Test] loading screen handed over to the game after {took:0.0} s");
            Assert.IsFalse(gm.InMenu, $"the loading screen never handed over to the game ({took:0.0} s)");
        }

        [UnityTest]
        public IEnumerator EveryZombieType_SpawnsWalksAndDies()
        {
            // any exception or error logged by a type's animation, reshape, ragdoll or death clip fails this test
            var p = Lane(12f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var glock = gm.database.Get<WeaponDefinition>("glock");
            var report = new System.Text.StringBuilder();
            var problems = new List<string>();
            foreach (ZombieVariant v in System.Enum.GetValues(typeof(ZombieVariant)))
            {
                var z = Zombie.Spawn(v, p + dir * 5.5f, Quaternion.LookRotation(-dir), null);
                Assert.AreEqual(v, z.variant, "the library has no prefab for " + v);
                // The pose must be sane from the first frame and must not drift while nothing is rendering it
                // (in batch mode nothing is, which is exactly the off-screen case in the real game).
                yield return null;
                var torsoBone = ZombieMecanim.Bone(z, "Torso");
                var armBone = ZombieMecanim.Bone(z, "UpperArm.L");
                var hipsBone = ZombieMecanim.Bone(z, "Hips");
                var headBone = ZombieMecanim.Bone(z, "Head");
                if (v != ZombieVariant.Hound && (!torsoBone || !armBone || !hipsBone || !headBone)) problems.Add($"{v}: its torso, arm, hips or head bone was not found (the pose checks would pass on nothing)");
                Quaternion torso0 = torsoBone ? torsoBone.localRotation : Quaternion.identity, arm0 = armBone ? armBone.localRotation : Quaternion.identity;
                for (int i = 0; i < 12; i++) yield return null;
                if (torsoBone && armBone && v != ZombieVariant.Hound)
                {
                    float torsoDrift = Quaternion.Angle(torso0, torsoBone.localRotation), armDrift = Quaternion.Angle(arm0, armBone.localRotation);
                    report.AppendLine($"   {v}: over 12 unrendered frames the torso turned {torsoDrift:0} deg, the arm {armDrift:0} deg; hips {hipsBone.position.y - z.transform.position.y:0.00} m, head {headBone.position.y - z.transform.position.y:0.00} m");
                    if (torsoDrift > 20f || armDrift > 40f) problems.Add($"{v}: its pose drifts while off screen (torso {torsoDrift:0} deg, arm {armDrift:0} deg in 12 frames)");
                    float hipsUp = hipsBone.position.y - z.transform.position.y, headUp = headBone.position.y - z.transform.position.y;
                    if (v == ZombieVariant.Crawler)
                    {
                        // Unrendered, the pose holds still at whatever phase of the crawl the zombie spawned in (12
                        // frames, all the same), and a stroke props the body up on its arms: head 0.58-0.65 m in
                        // two runs, against a 0.6 m limit that failed one of them (2026-11-29). The limits cover the
                        // whole crawl; a crawler that floats or kneels (the first Mixamo ones lay 0.7 m up, head over
                        // 1 m) still fails.
                        if (hipsUp < 0f || hipsUp > 0.45f || headUp < -0.1f || headUp > 0.8f)
                            problems.Add($"Crawler: should lie on the ground, but its hips are at {hipsUp:0.00} m and its head at {headUp:0.00} m");
                    }
                    // 0.12 m: a hunched pose (the blind's agonised idle puts the head 0.18 m over the hips) is a pose,
                    // a body lying down or upside down is a broken rig
                    else if (headUp < hipsUp + 0.12f) problems.Add($"{v}: should stand upright, but its head ({headUp:0.00} m) is not above its hips ({hipsUp:0.00} m)");
                }
                AlwaysAnimate(z);   // from here on, animate as if it were on screen
                yield return new WaitForSeconds(0.7f);
                Assert.IsTrue(z.Agent.isOnNavMesh, v + " is not on the navmesh");
                gm.Player.LookAt(z.transform.position + Vector3.up * 0.8f);
                yield return null;
                Capture("type_" + v + "_alive");
                Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                CaptureFrom(z.transform.position + side * 3.4f + Vector3.up * 0.9f, z.transform.position + Vector3.up * 0.7f, "type_" + v + "_alive_side");
                Vector3 at = z.transform.position;
                // where the body is while alive: dying must not snap it into another pose
                var poseBones = new List<Transform>();
                foreach (var bn in new[] { "Hips", "Head", "LowerLeg.L" }) { var bt = ZombieMecanim.Bone(z, bn); if (bt) poseBones.Add(bt); }
                var alive = poseBones.ConvertAll(t => t.position);
                var aliveScale = poseBones.ConvertAll(t => t.lossyScale.x);
                bool killed = z.TakeDamage(new DamageInfo { amount = 5000f, point = at + Vector3.up, direction = dir, headshot = v == ZombieVariant.Walker, weapon = glock });
                Assert.IsTrue(killed && z.IsDead, v + " did not die");
                for (int b = 0; b < poseBones.Count; b++)
                {
                    if (!poseBones[b] || poseBones[b].lossyScale.x < aliveScale[b] * 0.5f) continue;     // torn off: that limb is shrunk away on the body
                    float moved = Vector3.Distance(alive[b], poseBones[b].position);
                    report.AppendLine($"   {v} {poseBones[b].name}: alive at {alive[b].y - at.y:0.00} m, at death {poseBones[b].position.y - at.y:0.00} m (moved {moved:0.00})");
                    if (moved > 0.15f) problems.Add($"{v}: {poseBones[b].name} jumped {moved:0.00} m at the moment of death (from {alive[b].y - at.y:0.00} m to {poseBones[b].position.y - at.y:0.00} m above the ground)");
                }
                var ragStart = RagdollStart(z, v.ToString());
                if (v != ZombieVariant.Hound) Assert.Greater(ragStart.Count, 5, v + " did not become a ragdoll");
                float ground = at.y;
                if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var gh, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) ground = gh.point.y;
                yield return new WaitForSeconds(0.9f);
                CaptureFrom(at + side * 3.4f + Vector3.up * 0.9f, at + Vector3.up * 0.3f, "type_" + v + "_dead_side");
                report.AppendLine(v + " (root " + (at.y - ground).ToString("0.00") + " m above ground): " + Settled(ragStart, ground));
                AssertCrumpled(z, ragStart, at, v.ToString(), problems);
                z.Despawn();
                yield return null;
            }
            Debug.Log("RAGDOLL REPORT\n" + report);
            File.WriteAllText("Logs/ragdoll-report.txt", report.ToString());
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [UnityTest]
        public IEnumerator Pause_SilencesTheWorld_AndNoclipToggles()
        {
            yield return null;
            gm.Paused = true;
            yield return null;
            yield return null;
            Assert.IsTrue(AudioListener.pause, "pausing should pause every world sound");
            gm.Paused = false;
            yield return null;
            yield return null;
            Assert.IsFalse(AudioListener.pause);
            gm.Player.Noclip = true;
            Vector3 before = gm.Player.transform.position;
            yield return new WaitForSeconds(0.3f);
            Assert.Less(Vector3.Distance(before, gm.Player.transform.position), 0.05f, "noclip should hover in place, not fall");
            gm.Player.Noclip = false;
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(gm.Player.IsGrounded || gm.Player.transform.position.y < before.y + 0.01f);
        }

        [UnityTest]
        public IEnumerator ShelfLoot_StaysOnTheShelf()
        {
            // the playtest bug: items lay on the floor under shelves or poked out of them
            yield return new WaitForSeconds(0.5f);
            int looked = 0;
            float worst = 0f;
            var problems = new List<string>();
            foreach (var item in Object.FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
            {
                var lp = item.origin;
                if (!lp || !lp.exact) continue;
                // the shelf this spot belongs to: its walk-blocking box is the only collider on the "ignore raycast" layer here
                BoxCollider shelf = null;
                foreach (var c in Physics.OverlapSphere(lp.transform.position, 0.15f, 1 << Layers.IgnoreRaycast, QueryTriggerInteraction.Ignore))
                    if (c is BoxCollider bc) { shelf = bc; break; }
                if (!shelf) continue;
                looked++;
                string what = item.name + " at " + item.transform.position.ToString("0.0");
                if (Vector3.Distance(item.transform.position, lp.transform.position) > 0.08f) { problems.Add(what + " moved off its shelf spot"); continue; }
                float outside = 0f;
                foreach (var mf in item.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue;
                    var b = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        Vector3 l = shelf.transform.InverseTransformPoint(mf.transform.TransformPoint(corner)) - shelf.center;
                        outside = Mathf.Max(outside, Mathf.Abs(l.x) - shelf.size.x * 0.5f, Mathf.Abs(l.z) - shelf.size.z * 0.5f);
                    }
                }
                worst = Mathf.Max(worst, outside);
                if (outside > 0.06f) problems.Add($"{what} sticks {outside:0.00} m out of its shelf");
            }
            Debug.Log($"SHELF LOOT: {looked} items on shelves checked, worst overhang {worst:0.00} m, {problems.Count} problems");
            File.WriteAllText("Logs/shelf-report.txt", $"{looked} items on shelves checked, worst overhang {worst:0.00} m, {problems.Count} problems\n" + string.Join("\n", problems));
            Assert.Greater(looked, 15, "expected to find loot lying on shop shelves");
            Assert.IsEmpty(problems, problems.Count + " of " + looked + ": " + string.Join("; ", problems.GetRange(0, Mathf.Min(6, problems.Count))));
        }

        /// <summary>Right after a kill: no ragdoll part may be bigger than a body, and each part's height is noted.</summary>
        static Dictionary<Rigidbody, float> RagdollStart(Zombie z, string label)
        {
            var start = new Dictionary<Rigidbody, float>();
            foreach (var part in z.GetComponentsInChildren<Rigidbody>())
            {
                if (part.gameObject == z.gameObject) continue;
                start[part] = part.worldCenterOfMass.y;
                foreach (var c in part.GetComponents<Collider>())
                {
                    if (!c.enabled || c.isTrigger) continue;
                    Vector3 size = c.bounds.size;
                    Assert.Less(Mathf.Max(size.x, size.y, size.z), 1.6f, $"{label}: the ragdoll collider on {part.name} is {size} m, bigger than the body it belongs to");
                }
            }
            return start;
        }

        /// <summary>A moment later: the body has gone down and stayed where it died. Problems are thrown, or collected if a list is given.</summary>
        static void AssertCrumpled(Zombie z, Dictionary<Rigidbody, float> start, Vector3 diedAt, string label, List<string> collect = null)
        {
            foreach (var kv in start)
            {
                var part = kv.Key;
                if (!part) continue;
                Vector3 off = part.worldCenterOfMass - diedAt;
                float flat = new Vector2(off.x, off.z).magnitude, rise = part.worldCenterOfMass.y - kv.Value;
                string problem = null;
                if (flat > 3f) problem = $"{label}: {part.name} ended {flat:0.0} m from where the zombie died";
                // a part may be pushed up out of the ground it was lying in, but nothing may go up into the air
                else if (rise > 0.25f && off.y > 0.6f) problem = $"{label}: {part.name} rose {rise:0.00} m after death and is {off.y:0.00} m above the ground";
                if (problem == null) continue;
                if (collect != null) collect.Add(problem); else Assert.Fail(problem);
            }
        }

        /// <summary>One line per body: how high each part started and ended, relative to the ground.</summary>
        static string Settled(Dictionary<Rigidbody, float> start, float ground)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in start)
                if (kv.Key) sb.Append($"{kv.Key.name} {kv.Value - ground:0.00}>{kv.Key.worldCenterOfMass.y - ground:0.00}  ");
            return sb.ToString();
        }

        /// <summary>Renders the scene from any point (a side view of a zombie, say) into Logs/Shots.</summary>
        static void CaptureFrom(Vector3 eye, Vector3 target, string name)
        {
            var main = Camera.main;
            if (!main) return;
            var go = new GameObject("TestCamera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            go.transform.position = eye;
            go.transform.LookAt(target);
            Capture(name, cam);
            Object.Destroy(go);
        }

        /// <summary>
        /// Batch mode renders nothing, so culled animation never plays: animate this zombie as if it were on screen
        /// (legacy Animation for the Quaternius bodies, the Animator for the Mixamo ones).
        /// </summary>
        static void AlwaysAnimate(Zombie z)
        {
            foreach (var an in z.GetComponentsInChildren<Animation>()) an.cullingType = AnimationCullingType.AlwaysAnimate;
            foreach (var an in z.GetComponentsInChildren<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        /// <summary>An ordinary car for the driving tests: not the heavy, weak van, the police car or the slow old diesel
        /// (the tests' thresholds are set for an ordinary saloon; the low-poly saloon, estate and hatchback they used
        /// to pick by name left the streets when the real cars came, VEH004).</summary>
        static Vehicle OrdinaryCar(List<Vehicle> cars) =>
            // (vehicles remaster: the drivable 4x4 and minibus, 1.85 t and more, are not ordinary cars either)
            cars.Find(v => v.displayName != "Van" && v.displayName != "Police Car" && v.displayName != "Kessler 240 Diesel" && v.mass < 1800f) ?? cars[0];

        static void Capture(string name) => Capture(name, Camera.main);

        static void Capture(string name, Camera cam)
        {
            if (!cam) return;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = old;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
