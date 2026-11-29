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
            var roads = onRoad ? GameObject.Find("Roads") : null;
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
            var roads = GameObject.Find("Roads");
            Assert.IsNotNull(buildings);
            int doors = 0, clear = 0, enterable = 0, walkIn = 0, logged = 0, walkInFails = 0;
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
            int shots = 0;
            float t = 0f;
            while (!z.IsDead && t < 6f)
            {
                gm.Player.LookAt(z.transform.position + Vector3.up * 1.1f);
                gm.Weapons.Fire();
                shots++;
                yield return new WaitForSeconds(ak.fireInterval + 0.05f);
                t += ak.fireInterval + 0.05f;
                if (akStack.ammo == 0) akStack.ammo = ak.magSize;
            }
            Assert.IsTrue(z.IsDead, $"zombie survived {shots} shots, hp {z.health:0}: " + Describe(z, gm.Player.transform.position));
            Vector3 diedAt = z.transform.position;
            Assert.Greater(gm.Mastery.GetXp(ak), gm.Mastery.config.xpPerKill - 1);
            Capture("play_ak_after_kill");
            // the body crumples where it stood: no part of it should be thrown across the street or into the air
            var ragStart = RagdollStart(z, "walker");
            Assert.Greater(ragStart.Count, 5, "the dead zombie did not become a ragdoll");
            yield return new WaitForSeconds(0.9f);
            AssertCrumpled(z, ragStart, diedAt, "walker");
            float hipsHeight = float.MaxValue;
            foreach (var kv in ragStart) if (kv.Key && kv.Key.name == "Hips") hipsHeight = kv.Key.worldCenterOfMass.y - diedAt.y;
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

        [UnityTest]
        public IEnumerator Flashlight_NeedsTheItem_OrAWeaponLight()
        {
            yield return null;
            Assert.IsFalse(Flashlight.Available, "bare hands have no light");
            Flashlight.I.Toggle();
            Assert.IsFalse(Flashlight.I.On, "the beam must not come on without a light");
            var torch = Give("flashlight");
            gm.Weapons.Equip(gm.Inventory.IndexOf(torch));
            Assert.IsTrue(Flashlight.Available);
            Flashlight.I.Toggle();
            Assert.IsTrue(Flashlight.I.On);
            // a gun without a light puts it out; taping one on brings it back
            var glock = Give("glock");
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            yield return null;
            Assert.IsFalse(Flashlight.I.On, "switching to a gun with no light should turn the beam off");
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
        public IEnumerator Car_ManualGears_Stall_AndDrift()
        {
            // fourth playtest: "make it manual with proper gears and clutch, realistic but arcade" and "power sliding
            // or drifting at high speeds"
            var p = Lane(45f, out var dir, true);
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            var car = cars[0];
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
        public IEnumerator Crawler_LiesOnTheGround_NotInIt()
        {
            // third playtest: crawlers sank half into kerbs and slopes
            var p = Lane(14f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var z = Zombie.Spawn(ZombieVariant.Crawler, p + dir * 12f, Quaternion.LookRotation(-dir), null);
            foreach (var an in z.GetComponentsInChildren<Animation>()) an.cullingType = AnimationCullingType.AlwaysAnimate;
            yield return new WaitForSeconds(0.5f);
            float worst = 0f; string where = "";
            for (int i = 0; i < 16; i++)
            {
                yield return new WaitForSeconds(0.25f);
                foreach (var bone in new[] { "Head", "Hips", "Foot.L", "Foot.R", "LowerArm.L" })
                {
                    var t = RagdollProfile.Find(z.transform, bone);
                    if (!t) continue;
                    if (!Physics.Raycast(t.position + Vector3.up * 1.5f, Vector3.down, out var g, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    float under = g.point.y - t.position.y;          // > 0: the bone is below the ground
                    if (under > worst) { worst = under; where = bone + " at " + t.position.ToString("0.0"); }
                }
            }
            Capture("play_crawler");
            Assert.Less(worst, 0.12f, "a crawler's " + where + " sank " + worst.ToString("0.00") + " m into the ground");
            z.Despawn();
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
            Assert.AreEqual(3, Progression.DaysToHorde(7));
            Assert.IsTrue(Progression.IsHordeDay(10));
            var plan5 = Progression.Plan(1); var plan10 = Progression.Plan(2);
            Assert.Greater(plan10.waves * plan10.waveSize, plan5.waves * plan5.waveSize, "each horde night should be bigger");
            Assert.IsFalse(plan5.boss); Assert.IsTrue(plan10.boss);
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
            d.StartHordeNight(2);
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
            Assert.IsNotNull(boss, "horde night 2 (day 10) ends with a boss");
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
            // third playtest: "all of them sound the same". Every firearm needs its crack, thump and both tails,
            // the loudness order has to hold, and the safehouse has to count as indoors while the street does not.
            var fx = AudioFX.Ensure();
            yield return null;
            var seen = new HashSet<string>();
            foreach (var w in gm.database.Weapons)
            {
                if (!w || !w.IsFirearm) continue;
                var p = GunSound.For(w);
                seen.Add(p.key);
                foreach (var g in new[] { "shot_" + p.key, "thump_" + p.key, "body_" + p.key, "tail_out_" + p.key, "tail_in_" + p.key })
                    Assert.IsNotNull(fx.Resolve(g, out _), $"{w.id}: no clip for {g}");
                if (p.mech != null) Assert.IsNotNull(fx.Resolve(p.mech, out _), $"{w.id}: no clip for {p.mech}");
                var tOut = fx.Resolve("tail_out_" + p.key, out _);
                var tIn = fx.Resolve("tail_in_" + p.key, out _);
                Assert.Greater(tOut.length, tIn.length, $"{w.id}: the outdoor tail should ring longer than the room");
            }
            Assert.GreaterOrEqual(seen.Count, 5, "each gun family should have its own sound set");
            WeaponDefinition W(string id) => gm.database.Get<WeaponDefinition>(id);
            Assert.Greater(GunSound.For(W("deagle")).gain, GunSound.For(W("glock")).gain, "a Desert Eagle is louder than a Glock");
            Assert.Greater(GunSound.For(W("pump_shotgun")).thump, GunSound.For(W("uzi")).thump);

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
            // fourth playtest: "make the melee tools swing instead of hitting a single target like in l4d2"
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
            // fourth playtest: L4D2-style hordes, "a LOT of zombies come all at once from everywhere"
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
            var roads = GameObject.Find("Roads");
            Assert.IsNotNull(roads, "no Roads object");
            int roadCols = roads.GetComponentsInChildren<MeshCollider>().Length;
            Assert.Greater(roadCols, 10, "roads need colliders");

            bool OnRoad(Vector3 at)
            {
                foreach (var h in Physics.RaycastAll(at + Vector3.up * 6f, Vector3.down, 14f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (h.collider is MeshCollider && h.collider.transform.IsChildOf(roads.transform)) return true;
                return false;
            }
            // lamps reach over the road
            int lamps = 0, overRoad = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("StreetLamp")) continue;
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
                var torsoBone = RagdollProfile.Find(z.transform, "Torso");
                var armBone = RagdollProfile.Find(z.transform, "UpperArm.L");
                var hipsBone = RagdollProfile.Find(z.transform, "Hips");
                var headBone = RagdollProfile.Find(z.transform, "Head");
                Quaternion torso0 = torsoBone ? torsoBone.localRotation : Quaternion.identity, arm0 = armBone ? armBone.localRotation : Quaternion.identity;
                for (int i = 0; i < 12; i++) yield return null;
                if (torsoBone && armBone && v != ZombieVariant.Hound)
                {
                    float torsoDrift = Quaternion.Angle(torso0, torsoBone.localRotation), armDrift = Quaternion.Angle(arm0, armBone.localRotation);
                    report.AppendLine($"   {v}: over 12 unrendered frames the torso turned {torsoDrift:0} deg, the arm {armDrift:0} deg; hips {hipsBone.position.y - z.transform.position.y:0.00} m, head {headBone.position.y - z.transform.position.y:0.00} m");
                    if (torsoDrift > 20f || armDrift > 40f) problems.Add($"{v}: its pose drifts while off screen (torso {torsoDrift:0} deg, arm {armDrift:0} deg in 12 frames)");
                    float hipsUp = hipsBone.position.y - z.transform.position.y, headUp = headBone.position.y - z.transform.position.y;
                    if (v == ZombieVariant.Crawler) { if (hipsUp < 0f || headUp < -0.1f || headUp > 0.6f) problems.Add($"Crawler: should lie on the ground, but its hips are at {hipsUp:0.00} m and its head at {headUp:0.00} m"); }
                    else if (headUp < hipsUp + 0.3f) problems.Add($"{v}: should stand upright, but its head ({headUp:0.00} m) is not above its hips ({hipsUp:0.00} m)");
                }
                foreach (var an in z.GetComponentsInChildren<Animation>()) an.cullingType = AnimationCullingType.AlwaysAnimate;   // from here on, animate as if it were on screen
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
                foreach (var bn in new[] { "Hips", "Head", "LowerLeg.L" }) { var bt = RagdollProfile.Find(z.transform, bn); if (bt) poseBones.Add(bt); }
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
