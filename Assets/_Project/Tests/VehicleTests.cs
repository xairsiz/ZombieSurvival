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
    /// <summary>
    /// Rework 2, vehicles stream (2026-11-30): zombies round an occupied car (VEH007) and the
    /// heavy, realistic driving (VEH006). In the real Morriston scene, like GameplayTests. Photos in Logs/Shots/veh_*.png.
    /// </summary>
    public class VehicleTests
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

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Time.timeScale = 1f;
            if (Vehicle.Driven) Vehicle.Driven.Exit();
            Vehicle.PhysicsCars = true;                 // the default since the lead's 00:30 call (the physical car on)
            VehicleZombies.PullOutsEnabled = false;
            yield return null;
        }

        // ================================================================== VEH007: zombies round the car
        [UnityTest]
        public IEnumerator CarZombies_ParkedCar_RingAttacks_NothingEntersTheBody()
        {
            // eighth playtest: "zombies collide into the car when they hit it and when they're close". A ring of zombies
            // rushes a parked car with the player in the driver's seat; every frame, no bone of any zombie may be inside
            // the drawn body (or within 1.5 cm of it), no zombie collider may cut into it, and the car must not move.
            var car = SeatedCar(30f, out var lane, out var dir);
            yield return new WaitForSeconds(1.5f);                      // settle on the road first
            Vector3 carStart = car.transform.position;
            var crowd = Ring(car.transform.position, 6.5f, 11);
            var probe = new BodyProbe(car);
            var watch = new Watch();
            float t0 = Time.time, maxLean = 0f;
            bool shotIn = false, shotOut = false;
            var late = Every(() => { probe.Check(crowd, watch); watch.Sample(car); maxLean = Mathf.Max(maxLean, car.BodyLean.magnitude); });
            while (Time.time - t0 < 11f)
            {
                yield return null;
                if (!shotIn && Time.time - t0 > 7f && car.Zombies.AtSlots >= 3)
                {
                    shotIn = true;
                    car.DevLook(car.Cockpit.rightHandDrive ? 72f : -72f, 6f);
                    yield return null; yield return null;              // the camera turns in the car's LateUpdate
                    Debug.Log($"[Test] cockpit look: the camera is {Vector3.SignedAngle(car.transform.forward, Camera.main.transform.forward, car.transform.up):0} deg from the car's nose, in cockpit {car.InCockpit}");
                    yield return CaptureFromEye(car, car.Cockpit.rightHandDrive ? 70f : -70f, 6f, "veh_crowd_cockpit_window");
                    car.DevLook(0f, 2f);
                    yield return null; yield return null;
                    yield return CaptureLate("veh_crowd_cockpit_ahead");
                }
                if (!shotOut && Time.time - t0 > 8f)
                {
                    shotOut = true;
                    Vector3 c = car.transform.position + Vector3.up * 0.9f;
                    CaptureFrom(c + car.transform.right * 6f + car.transform.forward * 4f + Vector3.up * 2.6f, c, "veh_crowd_outside");
                }
            }
            Object.Destroy(late.gameObject);
            probe.Dispose();
            var vz = car.Zombies;
            Debug.Log($"[Test] parked car {car.name}: {crowd.Count} zombies, at their places up to {watch.maxAtSlots}, waiting {vz.Queued}, strikes {vz.Strikes}, " +
                      $"reach-ins {vz.ReachHits}, body lean up to {maxLean:0.00} deg; {probe.Report()}; system pushes: agents up to {watch.maxRootPush:0.000} m, bodies up to {watch.maxBodyPush:0.000} m; " +
                      $"car moved {Vector3.Distance(carStart, car.transform.position):0.000} m; broken-window cells {vz.BrokenCells(vz.DriverWindow)}");
            Assert.GreaterOrEqual(watch.maxAtSlots, 4, "the crowd should reach the car and take places at its panels");
            Assert.Greater(vz.Strikes, 3, "zombies at the car should beat on it");
            Assert.AreEqual(0, vz.ReachHits, "intact glass protects the driver (the exposure rule)");
            Assert.AreEqual(0, probe.Violations, "no zombie part may be inside the car: " + probe.Report());
            Vector3 shift = car.transform.position - carStart; shift.y = 0f;
            Assert.Less(shift.magnitude, 0.05f, "zombies must never move the car (one-way separation)");
            Assert.Greater(maxLean, 0.2f, "the blows should rock the body on its springs");
            car.Exit();
        }

        [UnityTest]
        public IEnumerator CarZombies_SlowDrive_ThroughACrowd_NothingEntersTheBody()
        {
            // the same check with the car crawling through a crowd at about 6 km/h: the bumper shoves them (no damage at
            // walking pace), the separation keeps every body outside, nobody dies
            var car = SeatedCar(45f, out var lane, out var dir);
            car.automatic = true; car.devManual = true; car.devHandbrake = false;
            var crowd = Ring(car.transform.position + dir * 9f, 4f, 12);
            var probe = new BodyProbe(car);
            var watch = new Watch();
            Vector3 from = car.transform.position;
            float t0 = Time.time, maxV = 0f;
            bool shot = false;
            var late = Every(() => { probe.Check(crowd, watch); watch.Sample(car); maxV = Mathf.Max(maxV, car.Velocity.magnitude); });
            while (Time.time - t0 < 11f)
            {
                float v = car.Velocity.magnitude;
                car.devGas = v < 1.5f ? 0.45f : v < 1.8f ? 0.15f : 0f;
                car.devBrake = v > 2.1f ? 0.4f : 0f;
                yield return null;
                if (!shot && Time.time - t0 > 6f)
                {
                    shot = true;
                    Vector3 c = car.transform.position + Vector3.up * 0.9f;
                    CaptureFrom(c - car.transform.right * 6f + car.transform.forward * 5f + Vector3.up * 2.4f, c, "veh_slowdrive_outside");
                    yield return CaptureLate("veh_slowdrive_cockpit");
                }
            }
            car.devGas = 0f; car.devBrake = 1f;
            Object.Destroy(late.gameObject);
            probe.Dispose();
            int dead = crowd.FindAll(z => !z || z.IsDead).Count;
            float moved = Vector3.Distance(from, car.transform.position);
            Debug.Log($"[Test] slow drive {car.name}: moved {moved:0.0} m, top {maxV * 3.6f:0.0} km/h, crowd drag up to {watch.maxDrag:0.00}, dead {dead}; " +
                      $"{probe.Report()}; system pushes: agents up to {watch.maxRootPush:0.000} m, bodies up to {watch.maxBodyPush:0.000} m");
            Assert.Greater(moved, 2f, "the car should crawl forward into the crowd");
            Assert.Less(maxV, 3f, "the test drives at walking pace");
            Assert.AreEqual(0, dead, "a walking-pace shove must not kill (no zombies dying from low-speed impacts)");
            Assert.AreEqual(0, probe.Violations, "no zombie part may be inside the car: " + probe.Report());
            car.devManual = false;
            car.Exit();
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator CarZombies_GlassCracksBreaks_ReachIn_GrabAndDragOut()
        {
            // the panels' damage states and the exposure rule: zombies at the driver's window crack it, then break it;
            // only then can they reach in; a grab can be shoved off; a lost struggle with two of them at that side and
            // the car stopped drags the driver out
            var car = SeatedCar(30f, out var lane, out var dir);
            var vz = car.Zombies;
            Vector3 side = car.transform.right * (car.Cockpit.rightHandDrive ? 1f : -1f);
            var crowd = Ring(car.transform.position + side * 4.5f, 1.2f, 4);
            var win = vz.DriverWindow;
            float t0 = Time.time;
            while (vz.PanelHp(win) > 99f && Time.time - t0 < 12f) yield return null;
            Assert.Less(vz.PanelHp(win), 99f, "zombies at the driver's side should beat on its window");
            Assert.AreEqual(0, vz.ReachHits, "nothing gets through intact glass");

            // cracked: shown on the glass, from the seat and from outside
            vz.SetPanelHp(win, 50f);
            Assert.AreEqual(VehicleZombies.Glass.Cracked, vz.WindowState(win));
            yield return null;
            car.DevLook(car.Cockpit.rightHandDrive ? 70f : -70f, 6f);
            yield return null; yield return null;
            yield return CaptureFromEye(car, car.Cockpit.rightHandDrive ? 70f : -70f, 6f, "veh_window_cracked_cockpit");
            Vector3 c = car.transform.position + Vector3.up * 1.1f;
            CaptureFrom(c + side * 3.2f + car.transform.forward * 1.2f + Vector3.up * 0.4f, c, "veh_window_cracked_outside");

            // the next blows break it
            vz.SetPanelHp(win, 6f);
            t0 = Time.time;
            while (vz.WindowState(win) != VehicleZombies.Glass.Shattered && Time.time - t0 < 8f) yield return null;
            Assert.AreEqual(VehicleZombies.Glass.Shattered, vz.WindowState(win), "the window should break");
            Debug.Log($"[Test] the broken {win}: {vz.BrokenCells(win)} glass cells of {car.name} opened");
            Assert.GreaterOrEqual(vz.BrokenCells(win), 20, "the hole should follow the measured window glass (at least 20 cells of 10 x 5 cm)");
            yield return new WaitForSeconds(0.3f);
            car.DevLook(car.Cockpit.rightHandDrive ? 70f : -70f, 6f);
            yield return null;
            yield return CaptureFromEye(car, car.Cockpit.rightHandDrive ? 70f : -70f, 6f, "veh_window_shattered_cockpit");
            CaptureFrom(c + side * 3.2f + car.transform.forward * 1.2f + Vector3.up * 0.4f, c, "veh_window_shattered_outside");

            // through the open frame: reach-ins hurt the driver; a forced grab is shoved off
            vz.devForceGrab = true;
            t0 = Time.time;
            while (vz.ReachHits == 0 && Time.time - t0 < 8f) yield return null;
            Assert.Greater(vz.ReachHits, 0, "with the window gone a zombie at it should reach in");
            yield return CaptureFromEye(car, car.Cockpit.rightHandDrive ? 62f : -62f, 4f, "veh_reach_in_cockpit");
            t0 = Time.time;
            while (!vz.Grabbed && Time.time - t0 < 6f) { vz.devForceGrab = true; yield return null; }
            Assert.IsTrue(vz.Grabbed, "a reach-in at a stopped car can become a grab");
            vz.devShove = true;
            yield return null;
            yield return null;
            Assert.AreEqual(1, vz.Shoves, "mashing F shoves the grabber off");
            Assert.IsFalse(vz.Grabbed);

            // the next grab is lost: with two at that side it drags the driver out of the driver's door (pull-outs are
            // switched off for the owner's build, master plan X43; the test switches them on to check the code)
            VehicleZombies.PullOutsEnabled = true;
            t0 = Time.time;
            while (vz.PullOuts == 0 && Time.time - t0 < 25f) { if (!vz.Grabbed) vz.devForceGrab = true; yield return null; }
            Debug.Log($"[Test] window {win}: strikes {vz.Strikes}, reach-ins {vz.ReachHits} ({vz.ReachDamage:0} damage), grabs {vz.Grabs}, shoves {vz.Shoves}, bites {vz.Bites}, pull-outs {vz.PullOuts}");
            Assert.Greater(vz.PullOuts, 0, "a lost struggle at a stopped car with two zombies at that side drags the driver out");
            Assert.IsNull(Vehicle.Driven, "the driver is out of the car");
            Vector3 lp = car.transform.InverseTransformPoint(gm.Player.transform.position);
            Assert.Greater(lp.x * (car.Cockpit.rightHandDrive ? 1f : -1f), 0.5f, "pulled out on the driver's side");
            yield return null;
            Capture("veh_dragged_out");
        }

        [UnityTest]
        public IEnumerator CarZombies_SiegeInterface_ClaimStrikeShoveRelease()
        {
            // the zombies stream's siege (rw2-zombies ZOM4: Zombie.CarSiege, ICarSiege) is answered by this car's
            // VehicleZombies: places outside the hull, the per-type glass numbers, a brute's door force, a giant's
            // condition loss and shove, and a released place is free again. The zombies have no brain here: the test
            // plays the zombie side (on this branch nothing else calls the interface until rw2-zombies is merged).
            Assert.IsInstanceOf<VehicleCarSiege>(Zombie.CarSiege, "VehicleZombies should be the registered siege, not the fallback");
            var siege = Zombie.CarSiege;
            var car = SeatedCar(30f, out var lane, out var dir);
            var vz = car.Zombies;
            yield return new WaitForSeconds(0.5f);
            Vector3 side = car.transform.right * (car.Cockpit.rightHandDrive ? 1f : -1f);
            Zombie Put(Vector3 at)
            {
                Assert.IsTrue(NavMesh.SamplePosition(at, out var h, 2.5f, NavMesh.AllAreas), "no navmesh beside the car");
                var z = Zombie.Spawn(ZombieVariant.Walker, h.position, Quaternion.LookRotation(car.transform.position - h.position), null);
                z.enabled = false;
                return z;
            }
            var a = Put(car.transform.position + side * 2.2f + car.transform.forward * 0.3f);
            var b = Put(car.transform.position + car.transform.forward * (car.halfExtents.z + 1.5f));
            yield return null;
            Assert.AreEqual(car, siege.CarFor(a), "the driven car is the one to besiege");
            Assert.IsTrue(siege.Claim(a, car, CarSlotWish.NearestToPlayer, out int sa, out var standA, out var faceA), "a place at the driver's side");
            Assert.IsTrue(siege.Claim(b, car, CarSlotWish.Bonnet, out int sb, out var standB, out _), "a place at the bonnet");
            Assert.AreNotEqual(sa, sb, "one zombie a place");
            Assert.AreEqual(VehicleZombies.Panel.Bonnet, vz.Slots[sb].panel, "a zombie that wants the bonnet gets it");
            var win = vz.Slots[sa].panel;
            Assert.LessOrEqual((int)win, (int)VehicleZombies.Panel.WindowRR, "the driver's side place is a window");
            foreach (var st in new[] { standA, standB })
                for (float y = 0.3f; y < 1.6f; y += 0.3f)
                    Assert.IsFalse(vz.InsideHull(st + Vector3.up * y, 0f), $"a place must be outside the body ({st})");
            Assert.Less(Vector3.Distance(faceA, car.transform.position), car.halfExtents.magnitude + 0.3f, "it faces the car");
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(sa, vz.SlotOf(a), "the 4 Hz assignment keeps a claimed place");
            Assert.AreEqual(sb, vz.SlotOf(b));

            // walker blows of 6: cracked after 7 (100 to 58), shattered by the 17th
            var walker = new CarBlow { glass = 6f, damage = 10f, slot = sa, from = standA };
            for (int i = 0; i < 7; i++) { siege.Strike(a, car, walker); yield return null; }
            Assert.AreEqual(VehicleZombies.Glass.Cracked, vz.WindowState(win), "seven walker blows crack the glass");
            for (int i = 0; i < 10; i++) { siege.Strike(a, car, walker); yield return null; }
            Assert.AreEqual(VehicleZombies.Glass.Shattered, vz.WindowState(win), "seventeen break it");

            // a brute's blow at the bonnet: door force counted; a giant's: 8% condition and, on its third punch, a shove
            siege.Strike(b, car, new CarBlow { glass = 18f, doorForce = 18f, rockDegrees = 2.5f, damage = 25f, slot = sb });
            Assert.AreEqual(18f, vz.DoorForce, 0.01f, "a brute's blows add up toward forcing a door");
            yield return new WaitForSeconds(1f);
            float cond = car.condition;
            Vector3 p0 = car.transform.position; float yaw0 = car.transform.eulerAngles.y;
            siege.Strike(a, car, new CarBlow { glass = 60f, condition = 0.08f, shove = true, rockDegrees = 4f, damage = 40f, slot = sa });
            Assert.AreEqual(cond - 0.08f, car.condition, 0.02f, "a giant's blow takes 8% condition");
            yield return new WaitForSeconds(2f);
            float moved = Vector3.Distance(p0, car.transform.position), turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, car.transform.eulerAngles.y));
            Debug.Log($"[Test] siege {car.name}: places {vz.Slots[sa].panel} and {vz.Slots[sb].panel}, blows {vz.Strikes}, door force {vz.DoorForce:0}, giant shove moved the car {moved:0.00} m and turned it {turned:0.0} deg");
            Assert.AreEqual(1, vz.CarShoves);
            Assert.That(moved, Is.InRange(0.7f, 3f), "a giant's shove moves the car about 1.5 m");
            Assert.Greater(turned, 4f, "and turns it");

            // released: the place is free for the next one
            siege.Release(a, car);
            Assert.Less(vz.SlotOf(a), 0, "released");
            var c = Put(car.transform.TransformPoint(vz.Slots[sa].local));
            yield return null;
            Assert.IsTrue(siege.Claim(c, car, CarSlotWish.NearestToPlayer, out int sc, out _, out _));
            Assert.AreEqual(sa, sc, "the released place is taken by the next zombie there");
            car.devManual = false;
            car.Exit();
        }

        [UnityTest]
        public IEnumerator CarZombies_RunDown_SlowKnocksDown_FastKills_DamageGrowsWithSpeed()
        {
            // hitting them: about 20 km/h knocks a walker down (it gets up); about 50 km/h kills it and throws it; the
            // car's damage grows with the square of the speed
            float loss20 = 0f, loss50 = 0f;
            bool down20 = false, dead20 = true, dead50 = false;
            int tier20 = -1, tier50 = -1;
            for (int run = 0; run < 2; run++)
            {
                float target = run == 0 ? 20f / 3.6f : 50f / 3.6f;
                var car = SeatedCar(60f, out var lane, out var dir, true);
                car.automatic = true; car.devManual = true; car.devHandbrake = false;
                float t0 = Time.time;
                while (car.Velocity.magnitude < target && Time.time - t0 < 10f) { car.devGas = 1f; yield return null; }
                Assert.Greater(car.Velocity.magnitude, target * 0.95f, $"the car should reach {target * 3.6f:0} km/h");
                var z = Zombie.Spawn(ZombieVariant.Walker, car.transform.position + car.transform.forward * (car.halfExtents.z + 7f), Quaternion.LookRotation(-car.transform.forward), null);
                AlwaysAnimate(z);
                float before = car.condition;
                t0 = Time.time;
                int impacts = car.Impacts;
                while (car.LastImpactSpeed <= 0f || car.Impacts == impacts)
                {
                    float v = car.Velocity.magnitude;
                    car.devGas = v < target ? 0.6f : 0.05f;
                    if (Time.time - t0 > 4f) break;
                    yield return null;
                }
                // what the car met first (integration, 2026-12-01: in the full fixture the 50 km/h run registered no hit
                // and lost 6-9% of its condition): the impact's kind and place, and where the zombie was, in car space
                Debug.Log($"[Test] run-down {target * 3.6f:0} km/h: impacts {car.Impacts - impacts}, last {car.LastImpactKind} strength {car.LastImpactStrength:0.00} at {car.transform.InverseTransformPoint(car.LastImpactPoint)}; " +
                          $"zombie {(z ? z.CurrentState.ToString() : "gone")} at {(z ? car.transform.InverseTransformPoint(z.transform.position) : Vector3.zero)}; speed {car.Velocity.magnitude * 3.6f:0} km/h, lane from {lane}");
                bool downed = false;
                for (int i = 0; i < 20; i++) { yield return null; downed |= z && (z.KnockedDown || z.IsDead); }
                if (run == 0) { loss20 = before - car.condition; down20 = downed; dead20 = z.IsDead; tier20 = car.LastImpactTier; Capture("veh_rundown_20"); }
                else { loss50 = before - car.condition; dead50 = z.IsDead; tier50 = car.LastImpactTier; Capture("veh_rundown_50"); }
                car.devGas = 0f; car.devBrake = 1f;
                yield return new WaitForSeconds(0.5f);
                car.devManual = false; car.devBrake = 0f;
                car.Exit();
                if (z && !z.IsDead) z.Despawn();
                // clear the lane for the next speed: the car is reused, and its NavMeshObstacle's carve only goes a frame
                // after it moves, so the next lane search still saw the hole where it stopped (integration, 2026-12-01)
                car.transform.position += Vector3.up * 400f;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
            }
            Debug.Log($"[Test] run-down: 20 km/h tier {tier20}, knocked down {down20}, dead {dead20}, car lost {loss20 * 100f:0.00}%; 50 km/h tier {tier50}, dead {dead50}, car lost {loss50 * 100f:0.00}%");
            Assert.AreEqual(1, tier20, "20 km/h is a knock-down hit");
            Assert.IsTrue(down20 && !dead20, "a walker hit at 20 km/h goes down and lives");
            Assert.AreEqual(2, tier50, "50 km/h is a launch");
            Assert.IsTrue(dead50, "a walker hit at 50 km/h dies");
            Assert.Greater(loss50, loss20 * 3f, "the car's damage should grow with the square of the speed");
            Assert.Less(loss50, 0.06f, "one walker should not wreck the car");
        }

        // ================================================================== VEH006: the handling protocol
        readonly Dictionary<Vehicle, (Vector3, Quaternion)> origin = new Dictionary<Vehicle, (Vector3, Quaternion)>();

        /// <summary>Puts a car that has gone to sleep back where it was parked (so it is not in the next car's way).</summary>
        void Park(Vehicle car)
        {
            if (!origin.TryGetValue(car, out var o)) return;
            car.transform.SetPositionAndRotation(o.Item1, o.Item2);
            Physics.SyncTransforms();
        }
        /// <summary>
        /// A flat test strip high above the map (a 2 km x 60 m slab), so every run measures the car, not the street:
        /// the research's test scene (Unity vehicle-physics note, section N; driving-feel note, H5).
        /// </summary>
        Vehicle CarOnStrip(string preferName, out GameObject strip)
        {
            strip = new GameObject("TestStrip") { layer = Layers.Default };
            strip.transform.position = new Vector3(0f, 600f, 0f);
            var bc = strip.AddComponent<BoxCollider>();
            bc.size = new Vector3(60f, 1f, 2400f);
            bc.center = new Vector3(0f, -0.5f, 0f);
            // a road surface to see in the photos (the map's own asphalt, tiled every 4 m)
            var roads = GameplayTests.MainRoads();
            var roadR = roads ? roads.GetComponentInChildren<MeshRenderer>() : null;
            if (roadR && roadR.sharedMaterial)
            {
                var vis = new GameObject("TestStripSurface");
                vis.transform.SetParent(strip.transform, false);
                vis.transform.localPosition = bc.center;
                vis.transform.localScale = bc.size;
                vis.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var m = new Material(roadR.sharedMaterial);
                m.SetTextureScale("_BaseMap", new Vector2(15f, 600f));
                vis.AddComponent<MeshRenderer>().sharedMaterial = m;
            }
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            var car = cars.Find(v => v.displayName.Contains(preferName)) ?? cars.Find(v => v.Cockpit && v.mass < 1800f);
            Assert.IsNotNull(car, "no test car");
            origin[car] = (car.transform.position, car.transform.rotation);
            Vehicle.PhysicsCars = true;                 // the handling protocol measures the physical car (RC24's switch)
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            Vector3 start = new Vector3(0f, 600.05f, -1150f);
            car.transform.SetPositionAndRotation(start, Quaternion.identity);
            Physics.SyncTransforms();
            gm.Player.Teleport(start + Vector3.right * 2.5f, 0f);
            Vehicle.PreferCockpit = true;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be in the car");
            car.devManual = true; car.devGas = 0f; car.devBrake = 0f; car.devSteer = 0f; car.devHandbrake = false;
            return car;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Handling_ZeroTo100_And_BrakingFrom100()
        {
            // T1 and T2 of the protocol: full throttle from rest to 100 km/h (automatic shifts at the limiter), then
            // full brakes from 100 km/h to rest. Targets for the E39-type saloon from the research: 0-100 km/h 7.5-10 s
            // (a 525i is about 8 s; the research note's heavy band 8.5-9.5 s), 100-0 km/h in 40-48 m with ABS.
            var car = CarOnStrip("525i", out var strip);
            yield return new WaitForSeconds(1f);                       // settle on the springs
            Assert.IsTrue(car.PhysicsLive, "the driven car should be a live physics body");
            float settleY = car.transform.position.y;
            float t0 = Time.time, tHit = -1f, maxSlip = 0f;
            int maxGear = 0;
            car.devGas = 1f;
            while (Time.time - t0 < 20f)
            {
                yield return new WaitForFixedUpdate();
                maxSlip = Mathf.Max(maxSlip, car.Wheels[2].slipRatio, car.Wheels[3].slipRatio);
                maxGear = Mathf.Max(maxGear, car.Gear);
                if (car.Velocity.magnitude >= 100f / 3.6f) { tHit = Time.time - t0; break; }
            }
            yield return CaptureLate("veh_handling_100kmh");
            // braking: full pedal, measure the distance to rest
            car.devGas = 0f; car.devBrake = 1f;
            Vector3 from = car.transform.position;
            float v0 = car.Velocity.magnitude, maxDive = 0f, maxDecel = 0f, b0 = Time.time;
            Vector3 lastV = car.Velocity;
            while (car.Velocity.magnitude > 0.3f && Time.time - b0 < 10f)
            {
                yield return new WaitForFixedUpdate();
                maxDive = Mathf.Max(maxDive, car.BodyLean.x);
                maxDecel = Mathf.Max(maxDecel, -car.AccelLocal.z / 9.81f);
            }
            float dist = Vector3.Distance(from, car.transform.position);
            // scale the distance to exactly 100 km/h (the pedal went down a frame after 100 was passed)
            float dist100 = dist * Mathf.Pow(100f / 3.6f / Mathf.Max(1f, v0), 2f);
            Debug.Log($"[Test] handling {car.displayName} ({car.handling.name}, {car.mass:0} kg): 0-100 km/h in {tHit:0.00} s (top gear {maxGear}, rear slip ratio up to {maxSlip:0.00}); " +
                      $"100-0 km/h in {dist100:0.0} m (from {v0 * 3.6f:0.0} km/h: {dist:0.0} m), peak {maxDecel:0.00} g, nose dive up to {maxDive:0.00} deg; ride height change {settleY - 600f:0.000} m");
            car.devBrake = 0f; car.devManual = false;
            car.Exit();
            Object.Destroy(strip);
            Assert.Greater(tHit, 0f, "the car should reach 100 km/h within 20 s");
            Assert.That(tHit, Is.InRange(8.0f, 9.0f), "0-100 km/h (master plan X36: 8.0-9.0 s for the E39-type)");
            Assert.That(dist100, Is.InRange(45f, 48f), "100-0 km/h braking distance (master plan X37: 45-48 m with ABS)");
            Assert.That(maxDive, Is.InRange(1.8f, 3.5f), "nose dive under full braking (research: 1.8-2.8 deg from 80 km/h, about 3 at 1 g)");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Handling_LaneChange_BodyRoll()
        {
            // T5/T7 of the protocol: a double lane change at about 70 km/h with the throttle lifted at the entry; the body
            // rolls visibly (about 6.5 deg per g) and the car stays catchable (no spin).
            var car = CarOnStrip("525i", out var strip);
            yield return new WaitForSeconds(1f);
            car.devGas = 1f;
            float t0 = Time.time;
            while (car.Velocity.magnitude < 72f / 3.6f && Time.time - t0 < 15f) yield return new WaitForFixedUpdate();
            car.devGas = 0f;
            float entry = car.Velocity.magnitude;
            Vector3 startPos = car.transform.position, startFwd = car.transform.forward;
            float maxRoll = 0f, maxLat = 0f, maxSlip = 0f, maxOffset = 0f;
            bool shot = false;
            // one lane change as a driver steers it on the ISO course: a smooth left-then-right sweep of 60% input over
            // 2 s, then straight (the first version's bang-bang full lock at 72 km/h is a panic swerve, not the protocol)
            float s0 = Time.time;
            while (Time.time - s0 < 3.2f)
            {
                float t = Time.time - s0;
                car.devSteer = t < 2f ? -0.6f * Mathf.Sin(t * Mathf.PI) : 0f;
                yield return new WaitForFixedUpdate();
                maxRoll = Mathf.Max(maxRoll, Mathf.Abs(car.BodyLean.y));
                maxLat = Mathf.Max(maxLat, Mathf.Abs(car.AccelLocal.x) / 9.81f);
                maxSlip = Mathf.Max(maxSlip, Mathf.Abs(car.SlipAngle));
                Vector3 off = car.transform.position - startPos;
                maxOffset = Mathf.Max(maxOffset, Vector3.Cross(startFwd, off).magnitude);
                if (!shot && t > 0.9f)
                {
                    shot = true;
                    Vector3 back = -car.transform.forward * 7.5f + car.transform.right * 1.5f;
                    CaptureFrom(car.transform.position + back + Vector3.up * 1.3f, car.transform.position + Vector3.up * 0.7f, "veh_handling_lanechange_roll");
                    yield return CaptureLate("veh_handling_lanechange_cockpit");
                }
            }
            Debug.Log($"[Test] lane change {car.displayName}: entry {entry * 3.6f:0} km/h, peak body roll {maxRoll:0.00} deg at up to {maxLat:0.00} g ({maxRoll / Mathf.Max(0.05f, maxLat):0.0} deg/g), " +
                      $"body slip up to {maxSlip:0.0} deg, sideways up to {maxOffset:0.0} m, exit {car.Velocity.magnitude * 3.6f:0} km/h");
            car.devSteer = 0f; car.devBrake = 1f;
            yield return new WaitForSeconds(0.5f);
            car.devBrake = 0f; car.devManual = false;
            car.Exit();
            Object.Destroy(strip);
            float gradient = maxRoll / Mathf.Max(0.05f, maxLat);
            Assert.That(maxRoll, Is.InRange(2.5f, 6.5f), "peak body roll in the lane change (master plan: 3.3 +/- 0.5 deg at 0.6 g, E39)");
            Assert.That(gradient, Is.InRange(4.5f, 7.5f), "roll per g (research note: 5.5 deg/g for the E39-type, 6.5 for the W212)");
            Assert.Less(maxSlip, 15f, "the car should stay catchable, not spin");
            Assert.Greater(maxOffset, 1.5f, "the car should actually change lanes");
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator Handling_EveryDrivableClass_PullsAwayAndStops()
        {
            // each drivable class (saloon, executive, hatchback, 4x4, van) pulls away on the automatic box, reaches a
            // town speed, brakes to rest and sits still; its telemetry is logged (the first physics run left two cars
            // crawling on the map with the traction control fighting a spinning first gear)
            string[] classes = { "525i", "350 Executive", "Pippa", "Ranger", "Courier" };
            var fails = new List<string>();
            foreach (var cls in classes)
            {
                var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
                if (!cars.Exists(v => v.displayName.Contains(cls))) { Debug.Log($"[Test] class {cls}: none on the map"); continue; }
                var car = CarOnStrip(cls, out var strip);
                yield return new WaitForSeconds(0.8f);
                car.devGas = 1f;
                float t0 = Time.time, v3 = 0f;
                while (Time.time - t0 < 4f) { yield return new WaitForFixedUpdate(); if (Time.time - t0 < 3f) v3 = car.Velocity.magnitude; }
                var w = car.Wheels;
                string tele = $"{car.displayName} ({car.handling.name}, {car.mass:0} kg): {v3 * 3.6f:0} km/h after 3 s, {car.Velocity.magnitude * 3.6f:0} after 4 s, gear {car.Gear}, {car.Rpm:0} rpm; " +
                              $"wheels grounded {(w[0].grounded ? 1 : 0)}{(w[1].grounded ? 1 : 0)}{(w[2].grounded ? 1 : 0)}{(w[3].grounded ? 1 : 0)}, loads {w[0].load:0}/{w[1].load:0}/{w[2].load:0}/{w[3].load:0} N, " +
                              $"slip ratios {w[0].slipRatio:0.00}/{w[1].slipRatio:0.00}/{w[2].slipRatio:0.00}/{w[3].slipRatio:0.00}, compression {w[0].compression:0.000}/{w[2].compression:0.000} m";
                car.devGas = 0f; car.devBrake = 1f;
                t0 = Time.time;
                while (car.Velocity.magnitude > 0.2f && Time.time - t0 < 8f) yield return new WaitForFixedUpdate();
                yield return new WaitForSeconds(0.5f);
                Vector3 rest = car.transform.position;
                yield return new WaitForSeconds(1f);
                float creep = Vector3.Distance(rest, car.transform.position);
                Debug.Log($"[Test] class {tele}; stopped, then crept {creep * 100f:0.0} cm in 1 s with the brake on");
                if (v3 < 20f / 3.6f) fails.Add($"{car.displayName} only {v3 * 3.6f:0} km/h after 3 s");
                if (creep > 0.02f) fails.Add($"{car.displayName} crept {creep * 100f:0} cm at rest");
                car.devBrake = 0f; car.devManual = false;
                car.Exit();
                yield return new WaitForSeconds(1f);        // it brakes to rest and sleeps before the strip goes
                Assert.IsFalse(car.PhysicsLive, $"{car.displayName} should be asleep (kinematic) a second after the driver got out");
                Park(car);
                Object.Destroy(strip);
                yield return null;
            }
            // and on the real terrain at the map's east edge (the map-edge test's start: its car never moved in the
            // first physics run)
            {
                var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                foreach (var tt in terrains) { lo = Vector3.Min(lo, tt.transform.position); hi = Vector3.Max(hi, tt.transform.position + tt.terrainData.size); }
                Vector3 start = new Vector3(hi.x - 45f, 0f, (lo.z + hi.z) * 0.5f);
                var terrain = WorldGround.TerrainAt(start);
                start.y = terrain.SampleHeight(start) + terrain.transform.position.y + 0.4f;
                var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
                cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
                var car = cars.Find(v => v.displayName.Contains("525i")) ?? cars[0];
                car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
                car.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.left));
                Physics.SyncTransforms();
                gm.Player.Teleport(start + Vector3.forward * 2.6f, 0f);
                car.Interact(gm.Interactor);
                car.devManual = true; car.devGas = 1f;
                float t0 = Time.time;
                while (Time.time - t0 < 3f) yield return new WaitForFixedUpdate();
                float moved = Vector3.Distance(start, car.transform.position);
                var w = car.Wheels;
                Debug.Log($"[Test] class on terrain {car.displayName}: moved {moved:0.0} m in 3 s, {car.Velocity.magnitude * 3.6f:0} km/h, gear {car.Gear}, {car.Rpm:0} rpm, grounded " +
                          $"{(w[0].grounded ? 1 : 0)}{(w[1].grounded ? 1 : 0)}{(w[2].grounded ? 1 : 0)}{(w[3].grounded ? 1 : 0)} on {(w[2].surface ? w[2].surface.name : "nothing")}, loads {w[0].load:0}/{w[2].load:0} N, slip {w[2].slipRatio:0.00}");
                if (moved < 8f) fails.Add($"{car.displayName} moved only {moved:0.0} m on the terrain");
                car.devGas = 0f; car.devManual = false;
                car.Exit();
            }
            Assert.IsEmpty(fails, string.Join("; ", fails));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Handling_Handbrake_Slides()
        {
            // the handbrake at 50 km/h locks the rear wheels: more than 25 deg of slip within a second (research H3)
            var car = CarOnStrip("525i", out var strip);
            yield return new WaitForSeconds(1f);
            car.devGas = 1f;
            float t0 = Time.time;
            while (car.Velocity.magnitude < 50f / 3.6f && Time.time - t0 < 12f) yield return new WaitForFixedUpdate();
            car.devGas = 0f; car.devHandbrake = true; car.devSteer = 0.6f;
            float maxSlip = 0f; float s0 = Time.time;
            while (Time.time - s0 < 1f) { yield return new WaitForFixedUpdate(); maxSlip = Mathf.Max(maxSlip, Mathf.Abs(car.SlipAngle)); }
            yield return CaptureLate("veh_handling_handbrake");
            Debug.Log($"[Test] handbrake {car.displayName}: rear slip ratio {car.Wheels[2].slipRatio:0.00}, body slip up to {maxSlip:0.0} deg in 1 s");
            car.devHandbrake = false; car.devSteer = 0f; car.devBrake = 1f;
            yield return new WaitForSeconds(1f);
            car.devBrake = 0f; car.devManual = false;
            car.Exit();
            Object.Destroy(strip);
            Assert.Greater(maxSlip, 25f, "the handbrake should slide the rear out");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Physics_Diagnostics_CockpitClutch_AndParkedCar()
        {
            // two physical-car failures in the existing tests, measured frame by frame: the cockpit's clutch pedal stayed
            // at 0, and the first unblocked parked car (a W212) moved 1 m in 2.5 s on full throttle
            Vehicle.PhysicsCars = true;
            var all = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            all.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            var car = all.Find(v => v.Cockpit);
            var p = Lane(45f, out var dir, true);
            car.partsNeeded = 0; car.fuel = 0.9f; car.condition = 1f; car.automatic = false;
            car.transform.SetPositionAndRotation(p + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            yield return null;
            Vehicle.PreferCockpit = true;
            car.Interact(gm.Interactor);
            float t0 = Time.time;
            while (car.StartSequence >= 0f && Time.time - t0 < 4f) yield return null;
            int fixedSteps = 0;
            var counter = Every(() => { });
            car.devManual = true; car.devClutch = true;
            var lines = new List<string>();
            float s0 = Time.time;
            while (Time.time - s0 < 0.3f)
            {
                yield return new WaitForFixedUpdate();
                fixedSteps++;
                lines.Add($"{Time.time - s0:0.00}s clutch {car.ClutchPedal:0.00} pedal {car.Cockpit.pedalDown[0]:0.00} live {car.PhysicsLive} driven {Vehicle.Driven == car} seq {car.StartSequence:0.0}");
            }
            Object.Destroy(counter.gameObject);
            Debug.Log($"[Test] diag clutch {car.name}: {fixedSteps} fixed steps in 0.3 s; " + string.Join(" | ", lines.GetRange(0, Mathf.Min(6, lines.Count))) + " ... " + lines[lines.Count - 1]);
            car.devManual = false; car.devClutch = false;
            car.Exit();
            yield return new WaitForSeconds(1f);

            // the parked car the parts-and-fuel test picks (sorted by x then z, the first with 9 m of clear road)
            Vehicle pick = null;
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x != b.transform.position.x ? a.transform.position.x.CompareTo(b.transform.position.x) : a.transform.position.z.CompareTo(b.transform.position.z));
            foreach (var v in cars)
            {
                var o = v.transform.position + Vector3.up * (v.halfExtents.y + 0.45f);
                bool blocked = false;
                foreach (var h in Physics.BoxCastAll(o, new Vector3(v.halfExtents.x, v.halfExtents.y * 0.6f, 0.2f), v.transform.forward, v.transform.rotation, v.halfExtents.z + 9f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(v.transform)) { blocked = true; break; }
                if (!blocked) { pick = v; break; }
            }
            Assert.IsNotNull(pick);
            pick.partsNeeded = 0; pick.fuel = 1f; pick.condition = 1f;
            var box = pick.GetComponent<BoxCollider>();
            var touching = new List<string>();
            foreach (var c in Physics.OverlapBox(box.bounds.center, box.size * 0.5f, pick.transform.rotation, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(pick.transform)) touching.Add($"{c.name} ({LayerMask.LayerToName(c.gameObject.layer)})");
            // what is ahead at bumper and wheel height (the selection's own check starts ~0.75 m up)
            foreach (var h in Physics.BoxCastAll(pick.transform.position + Vector3.up * 0.45f, new Vector3(pick.halfExtents.x, 0.25f, 0.2f), pick.transform.forward, pick.transform.rotation, pick.halfExtents.z + 9f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(pick.transform))
                    touching.Add($"low ahead {h.collider.name} at {h.distance:0.00} m, normal y {h.normal.y:0.00}");
            gm.Player.Teleport(pick.transform.position + pick.transform.right * 2.2f, 0f);
            yield return null;
            Vector3 from = pick.transform.position;
            pick.Interact(gm.Interactor);
            pick.devThrottle = 1f;
            var w = pick.Wheels;
            string Tele() => $"pos {pick.transform.position - from}, v {pick.Velocity.magnitude:0.0} m/s, gear {pick.Gear}, rpm {pick.Rpm:0}, wheels " +
                string.Join(" ", System.Array.ConvertAll(w, x => $"[{(x.grounded ? "g" : "-")} {x.load:0}N w{x.omega:0.0} s{x.slipRatio:0.00} on {(x.surface ? x.surface.name : "-")}]"));
            yield return new WaitForSeconds(0.5f);
            string a = Tele();
            yield return new WaitForSeconds(2f);
            Debug.Log($"[Test] diag parked {pick.name} ({pick.displayName}) at {from}: box overlaps [{string.Join(", ", touching)}]; after 0.5 s {a}; after 2.5 s {Tele()}");
            pick.devThrottle = 0f;
            pick.Exit();
        }

        // ================================================================== rework 3: the ninth playtest (VEH008, VEH009)
        [UnityTest, Timeout(300000)]
        public IEnumerator Car_AfterDriving_TheBodyStopsThePlayer()
        {
            // ninth playtest item 11 (VEH008): "after I drive my car I can walk through it" (v1 3:00-3:06: the W212 the owner
            // had just driven; the camera ends up inside the roof). The player walks at the car's flank, at mid-length:
            // before getting in, right after getting out (the body still settling on its springs) and once it sleeps as a
            // parked car. Each time the body must stop the player's capsule on its own side. 3.6 m of walking would carry
            // a player who is not stopped right through the car and 1.4 m out of the far side.
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            var car = cars.Find(v => v.Cockpit && v.displayName.Contains("350")) ?? cars.Find(v => v.Cockpit);
            Assert.IsNotNull(car, "no drivable car with a cockpit");
            car.transform.position += Vector3.up * 400f;
            Physics.SyncTransforms();
            var lane = Lane(40f, out var dir, true);
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            car.transform.SetPositionAndRotation(lane + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.3f);
            float before = WalkInto(car, 1), beforeL = WalkInto(car, -1);

            gm.Player.Teleport(lane + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            Vehicle.PreferCockpit = true;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be in the car");
            car.devManual = true; car.devGas = 0.5f; car.devSteer = 0.3f;
            yield return new WaitForSeconds(2f);
            Assert.IsTrue(car.PhysicsLive, "the driven car is a live body");
            car.devGas = 0f; car.devSteer = 0f; car.devBrake = 1f;
            float t0 = Time.time;
            while (car.Velocity.magnitude > 0.3f && Time.time - t0 < 6f) yield return null;
            float moved = Vector3.Distance(car.transform.position, lane);
            car.devManual = false; car.devBrake = 0f;
            car.Exit();
            Assert.IsNull(Vehicle.Driven, "got out");
            yield return new WaitForFixedUpdate();
            bool settlingWhenWalked = car.PhysicsLive;
            float settling = WalkInto(car, car.Cockpit.rightHandDrive ? 1 : -1);
            t0 = Time.time;
            while (car.PhysicsLive && Time.time - t0 < 8f) yield return null;
            Assert.IsFalse(car.PhysicsLive, "the car should sleep as a parked car again");
            yield return new WaitForFixedUpdate();
            float parked = WalkInto(car, 1), parkedL = WalkInto(car, -1);
            var body = car.GetComponent<Rigidbody>();
            Debug.Log($"[Test] walk into {car.name} ({car.displayName}): before driving {before:0.00} / {beforeL:0.00} m from the centre line; " +
                      $"drove {moved:0.0} m; right after getting out (live {settlingWhenWalked}) {settling:0.00} m; parked again {parked:0.00} / {parkedL:0.00} m; " +
                      $"body excludes layers {body.excludeLayers.value} (player layer {Layers.Player})");
            Assert.Greater(moved, 2f, "the car should have been driven");
            Assert.Greater(before, 0.6f, "before driving the body stops the player (control)");
            Assert.Greater(beforeL, 0.6f, "before driving the body stops the player (control, far side)");
            Assert.Greater(settling, 0.6f, "right after getting out, the body should stop the player");
            Assert.Greater(parked, 0.6f, "a car that was driven should stop the player like any parked car");
            Assert.Greater(parkedL, 0.6f, "a car that was driven should stop the player on its far side too");
        }

        /// <summary>The player walks 3.6 m straight at the car's flank (side +1 right, -1 left) at mid-length, by the same
        /// CharacterController.Move the walk uses; returns how far from the car's centre line the player stopped, on the
        /// side they came from (negative: they came out on the far side).</summary>
        float WalkInto(Vehicle car, int side)
        {
            var player = gm.Player;
            var cc = player.GetComponent<CharacterController>();
            Vector3 right = car.transform.right; right.y = 0f; right.Normalize();
            Vector3 start = car.transform.position + right * side * (car.halfExtents.x + 1.3f);
            if (Physics.Raycast(start + Vector3.up * 3f, Vector3.down, out var g, 6f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) start.y = g.point.y;
            player.Teleport(start + Vector3.up * 0.1f, 0f);
            Physics.SyncTransforms();
            Vector3 step = -right * side * 0.04f;
            for (int i = 0; i < 90; i++) cc.Move(step + Vector3.down * 0.02f);
            return Vector3.Dot(player.transform.position - car.transform.position, right) * side;
        }

        /// <summary>One car of every kind that has a cockpit (the E39-type, the W212-type, the 4x4, the van, ...).</summary>
        static List<Vehicle> CockpitCarsByKind()
        {
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            var seen = new HashSet<string>();
            var list = new List<Vehicle>();
            foreach (var v in cars) if (v.Cockpit && v.Cockpit.steer && v.Cockpit.eye && seen.Add(v.displayName)) list.Add(v);
            return list;
        }

        /// <summary>The steering wheel and the car round it as drawn, for rays. The car meshes cannot be read in play mode
        /// (they are not Read/Write), so each drawn mesh near the wheel gets a MeshCollider on its own object (layer 31)
        /// that copies the drawn pose, as the rework 2 BodyProbe does.</summary>
        class WheelRays : System.IDisposable
        {
            readonly List<MeshCollider> cols = new List<MeshCollider>();
            readonly List<Transform> drawn = new List<Transform>();
            readonly List<bool> onWheel = new List<bool>();
            public WheelRays(Vehicle v)
            {
                var ck = v.Cockpit;
                var arms = ck.Arms ? ck.Arms.transform : null;
                var near = new Bounds(ck.steer.position, Vector3.one * 1.2f);
                foreach (var mf in v.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || mf.name.EndsWith("_LOD1") || mf.name.EndsWith("_LOD2") || mf.name.StartsWith("Wheel_")) continue;
                    if (arms && mf.transform.IsChildOf(arms)) continue;
                    var r = mf.GetComponent<Renderer>();
                    if (!r || !r.bounds.Intersects(near)) continue;
                    var go = new GameObject("TestWheelRay_" + mf.name) { layer = 31 };
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    cols.Add(mc); drawn.Add(mf.transform); onWheel.Add(mf.transform.IsChildOf(ck.steer));
                }
                Sync();
            }
            public void Sync()
            {
                for (int i = 0; i < cols.Count; i++)
                {
                    cols[i].transform.SetPositionAndRotation(drawn[i].position, drawn[i].rotation);
                    cols[i].transform.localScale = drawn[i].lossyScale;
                }
                Physics.SyncTransforms();
            }
            /// <summary>The first drawn surface along a ray: how far, whether it is part of the steering wheel, its name.</summary>
            public bool First(Vector3 o, Vector3 d, float len, out float dist, out bool wheel, out string name)
            {
                dist = float.MaxValue; wheel = false; name = null;
                foreach (var h in Physics.RaycastAll(o, d, len, 1 << 31, QueryTriggerInteraction.Collide))
                {
                    int i = cols.IndexOf(h.collider as MeshCollider);
                    if (i < 0 || h.distance >= dist) continue;
                    dist = h.distance; wheel = onWheel[i]; name = drawn[i].name;
                }
                return name != null;
            }
            public void Dispose() { foreach (var c in cols) if (c) Object.Destroy(c.gameObject); }
        }

        /// <summary>The steering wheel as drawn, measured with rays from the driver's side along the column (world, at
        /// rest; independent of the Blender step's numbers): the ring's centre (a circle fitted to the rim's outer edge
        /// at 72 angles) and its distance off the pivot's column, the outer radius, the tube's radius (outer minus inner
        /// edge, the median over the angles without a spoke), the tube's centre line and where it lies along the column.</summary>
        struct WheelShape { public Vector3 pivot, axis, rimCentre; public float outerR, tube, rimR, offAxis, rimA; public int edges; }

        const float RayBack = 0.3f;     // rays start this far from the pivot on the driver's side

        static void WheelBasis(Cockpit ck, out Vector3 axis, out Vector3 up, out Vector3 right)
        {
            axis = ck.steer.parent.TransformDirection(ck.steerAxis).normalized;
            up = Vector3.ProjectOnPlane(ck.transform.up, axis).normalized;
            right = Vector3.Cross(up, axis).normalized;
            if (Vector3.Dot(right, ck.transform.right) < 0f) right = -right;
        }

        static WheelShape MeasureWheel(Cockpit ck, WheelRays rays)
        {
            WheelBasis(ck, out var axis, out var up, out var right);
            var s = new WheelShape { pivot = ck.steer.position, axis = axis };
            float R = ck.steerRadius;
            var outer = new List<Vector2>();
            var widths = new List<float>();
            var depths = new List<float>();
            for (int k = 0; k < 72; k++)
            {
                float phi = k * 5f * Mathf.Deg2Rad;
                Vector3 radial = right * Mathf.Sin(phi) + up * Mathf.Cos(phi);
                float rOut = -1f, rIn = -1f, aOut = 0f;
                for (float r = R * 1.25f; r > R * 0.5f; r -= 0.0015f)
                {
                    bool hit = rays.First(s.pivot + axis * RayBack + radial * r, -axis, 0.6f, out float dist, out bool wheel, out _);
                    bool onRim = hit && wheel;
                    if (rOut < 0f) { if (onRim) { rOut = r; aOut = RayBack - dist; } }
                    else if (!onRim) { rIn = r; break; }
                }
                if (rOut < 0f) continue;
                outer.Add(new Vector2(Mathf.Sin(phi), Mathf.Cos(phi)) * rOut);
                if (rIn > 0f && rOut - rIn < 0.06f) widths.Add(rOut - rIn);
            }
            s.edges = outer.Count;
            if (outer.Count < 12) return s;
            // circle through the outer edge (Kasa's least squares): x^2 + y^2 + D x + E y + F = 0
            double sxx = 0, sxy = 0, syy = 0, sx = 0, sy = 0, n = outer.Count, sxz = 0, syz = 0, sz = 0;
            foreach (var p in outer)
            {
                double z = p.x * p.x + p.y * p.y;
                sxx += p.x * p.x; sxy += p.x * p.y; syy += p.y * p.y; sx += p.x; sy += p.y; sxz += p.x * z; syz += p.y * z; sz += z;
            }
            // solve [[sxx sxy sx][sxy syy sy][sx sy n]] [D E F] = -[sxz syz sz]
            double[,] A = { { sxx, sxy, sx }, { sxy, syy, sy }, { sx, sy, n } };
            double[] b = { -sxz, -syz, -sz };
            double det(double[,] m) => m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
            double d0 = det(A);
            double[] sol = new double[3];
            for (int c = 0; c < 3; c++)
            {
                var m = (double[,])A.Clone();
                for (int r = 0; r < 3; r++) m[r, c] = b[r];
                sol[c] = det(m) / d0;
            }
            float cx = (float)(-sol[0] / 2), cy = (float)(-sol[1] / 2);
            s.outerR = Mathf.Sqrt(Mathf.Max(1e-6f, cx * cx + cy * cy - (float)sol[2]));
            s.offAxis = new Vector2(cx, cy).magnitude;
            widths.Sort();
            s.tube = widths.Count > 0 ? Mathf.Clamp(widths[widths.Count / 2] * 0.5f, 0.006f, 0.03f) : 0.015f;
            s.rimR = s.outerR - s.tube;
            // the tube's front surface on its centre line, then half a tube behind it
            Vector3 c0 = s.pivot + right * cx + up * cy;
            for (int k = 0; k < 72; k++)
            {
                float phi = k * 5f * Mathf.Deg2Rad;
                Vector3 radial = right * Mathf.Sin(phi) + up * Mathf.Cos(phi);
                if (rays.First(c0 + axis * RayBack + radial * s.rimR, -axis, 0.6f, out float dist, out bool wheel, out _) && wheel) depths.Add(RayBack - dist);
            }
            depths.Sort();
            float front = depths.Count > 0 ? depths[depths.Count / 2] : 0f;
            s.rimA = front - s.tube;
            s.rimCentre = c0 + axis * s.rimA;
            return s;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SteeringWheel_TurnsAsOnePiece_EveryCockpitCar()
        {
            // ninth playtest item 12 (VEH009): "the BMW's steering wheel does not turn properly: only the middle and the rim
            // move" (v2 0:39-1:27: the spokes with their buttons stand still while the rim and the hub turn). For every kind
            // of car you can drive, what is drawn, seen along the column from the driver's side (rays on a grid inside the
            // rim, every 4 degrees, 0.1-0.95 of its radius):
            //   - nothing in the wheel's face may belong to the body (a part of the wheel left on the body stands still): no
            //     first surface that is not the steering wheel's, in front of the back of the wheel's spokes and hub;
            //   - turned 90 degrees the way the cockpit turns it, the same grid turned with it sees the wheel at the same
            //     depths (one rigid piece about its column; nothing static in front of it);
            //   - the rim is centred on the column (an off-centre pivot swings the rim round it): a circle fitted to its outer
            //     edge, measured by rays, within 3 mm of the pivot's column.
            var kinds = CockpitCarsByKind();
            Assert.GreaterOrEqual(kinds.Count, 3, "cars with a cockpit on the map");
            var fails = new List<string>();
            foreach (var car in kinds)
            {
                var ck = car.Cockpit;
                // lift the car clear of everything else (the rays see only the copies of its own meshes, but the photos
                // see the street)
                Vector3 parked = car.transform.position;
                using (var rays = new WheelRays(car))
                {
                    var shape = MeasureWheel(ck, rays);
                    WheelBasis(ck, out var axis, out var up, out var right);
                    Vector3 piv = ck.steer.position;
                    float R = shape.outerR > 0.05f ? shape.outerR : ck.steerRadius;
                    var grid = new List<(float r, float phi)>();
                    for (float r = 0.1f; r <= 0.951f; r += 0.035f)
                        for (int k = 0; k < 90; k++) grid.Add((r * R, k * 4f));
                    float[] aRest = new float[grid.Count];
                    bool[] wRest = new bool[grid.Count];
                    string[] nRest = new string[grid.Count];
                    var wheelA = new List<float>();
                    for (int i = 0; i < grid.Count; i++)
                    {
                        float phi = grid[i].phi * Mathf.Deg2Rad;
                        Vector3 radial = right * Mathf.Sin(phi) + up * Mathf.Cos(phi);
                        if (rays.First(piv + axis * RayBack + radial * grid[i].r, -axis, 0.6f, out float dist, out bool wheel, out string name))
                        { aRest[i] = RayBack - dist; wRest[i] = wheel; nRest[i] = name; if (wheel && grid[i].r < 0.8f * R) wheelA.Add(aRest[i]); }
                        else aRest[i] = float.NegativeInfinity;
                    }
                    // the wheel's face: what the driver sees of a wheel part is in front of the back of the rim's tube (the
                    // E39's left-behind spokes, buttons and badge showed their faces 1-3 cm in front of it: Blender probe,
                    // Logs/rw3/steer); the dials, stalks and column shroud behind the wheel are further back (job rw3-a: a
                    // 5 cm zone caught the 4x4's dials and the van's shroud)
                    float faceBack = shape.rimA - shape.tube - 0.005f;
                    int still = 0;
                    float frontmost = float.NegativeInfinity;
                    var where = new Dictionary<string, int>();
                    for (int i = 0; i < grid.Count; i++)
                    {
                        if (nRest[i] == null || wRest[i]) continue;
                        frontmost = Mathf.Max(frontmost, aRest[i]);
                        if (aRest[i] > faceBack)
                        {
                            still++;
                            where.TryGetValue(nRest[i], out int c);
                            where[nRest[i]] = c + 1;
                        }
                    }
                    yield return null;
                    CaptureFrom(ck.eye.position, piv, $"veh_wheel_{car.displayName.Replace(" ", "")}_straight");
                    // turned 90 degrees, as the cockpit turns it
                    Quaternion was = ck.steer.localRotation;
                    ck.steer.localRotation = Quaternion.AngleAxis(90f, ck.steerAxis) * was;
                    rays.Sync();
                    int moved = 0, wheelRays = 0;
                    for (int i = 0; i < grid.Count; i++)
                    {
                        if (!wRest[i]) continue;
                        wheelRays++;
                        float phi = (grid[i].phi + 90f) * Mathf.Deg2Rad;          // + clockwise as the driver sees it
                        Vector3 radial = right * Mathf.Sin(phi) + up * Mathf.Cos(phi);
                        bool hit = rays.First(piv + axis * RayBack + radial * grid[i].r, -axis, 0.6f, out float dist, out bool wheel, out _);
                        if (!hit || !wheel || Mathf.Abs((RayBack - dist) - aRest[i]) > 0.003f) moved++;
                    }
                    // the renderers' transforms reach the GPU at the next frame (a render straight after the turn still drew
                    // the wheel straight in job rw3-a)
                    yield return null;
                    CaptureFrom(ck.eye.position, piv, $"veh_wheel_{car.displayName.Replace(" ", "")}_turned90");
                    ck.steer.localRotation = was;
                    string parts = string.Join(", ", System.Linq.Enumerable.Select(where, kv => $"{kv.Key} {kv.Value}"));
                    Debug.Log($"[Test] wheel {car.displayName} ({car.name}): rays see the rim's outer edge at {shape.edges}/72 angles, radius {shape.outerR:0.000} " +
                              $"(cockpit says {ck.steerRadius:0.000}), centred {shape.offAxis * 1000f:0.0} mm off the column; tube {shape.tube * 100f:0.0} cm, centre line {shape.rimR:0.000} m " +
                              $"(cockpit grips at {ck.GripRadius:0.000}), {shape.rimA * 100f:0.0} cm along the column from the pivot; {grid.Count} rays in the disc, " +
                              $"{wheelRays} on the wheel; {still} see a still part in the wheel's face{(still > 0 ? " (" + parts + ")" : "")} (the nearest still surface seen " +
                              $"inside the rim is {(frontmost - shape.rimA) * 100f:0.0} cm from the rim's plane, the face ends at {(faceBack - shape.rimA) * 100f:0.0}); turned 90: {moved} rays lost the wheel");
                    if (shape.edges < 36) fails.Add($"{car.displayName}: the rim's edge was found at only {shape.edges} of 72 angles");
                    if (still > 3) fails.Add($"{car.displayName}: {still} rays see a part standing still in the wheel's face ({parts})");
                    if (moved > wheelRays / 50) fails.Add($"{car.displayName}: turned 90 degrees, {moved} of {wheelRays} rays lost the wheel");
                    if (shape.offAxis > 0.003f) fails.Add($"{car.displayName}: the rim is centred {shape.offAxis * 1000f:0.0} mm off the column");
                }
                car.transform.position = parked;
            }
            Assert.IsEmpty(fails, string.Join("; ", fails));
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator DriverHands_HoldTheRim_LockToLock_EveryCockpitCar()
        {
            // ninth playtest item 12 (VEH009): "the hands don't hold the wheel" (the BMW, v2 0:39-1:27), and in the Mercedes
            // one arm reaches across the dashboard (v1 0:15-0:27, 2:39-2:42). In every kind of car the wheel is swept from
            // the centre to full lock right, to full lock left, back to full right and to the centre. Every frame, after
            // the arms are posed: each hand's grip (where the rim runs through the fist) within 2 cm of the rim's centre
            // line; each hand on its own half of the wheel (no arm across the column); the arm reaches where it is sent.
            Vehicle.PhysicsCars = true;
            var kinds = CockpitCarsByKind();
            Assert.GreaterOrEqual(kinds.Count, 3, "cars with a cockpit on the map");
            foreach (var c in kinds) c.transform.position += Vector3.up * 400f;
            Physics.SyncTransforms();
            var lane = Lane(30f, out var dir, true);
            var fails = new List<string>();
            foreach (var car in kinds)
            {
                car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
                car.transform.SetPositionAndRotation(lane + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
                Physics.SyncTransforms();
                gm.Player.Teleport(lane + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
                Vehicle.PreferCockpit = true;
                car.Interact(gm.Interactor);
                Assert.AreEqual(car, Vehicle.Driven, "should be in the car");
                car.devManual = true; car.devHandbrake = true; car.devBrake = 1f; car.devSteer = 0f;
                yield return new WaitForSeconds(0.4f);
                var ck = car.Cockpit;
                var arms = ck.Arms;
                Assert.IsTrue(arms && arms.Visible, $"{car.displayName}: the driver's arms should show");
                WheelShape shape;
                using (var rays = new WheelRays(car)) shape = MeasureWheel(ck, rays);
                Vector3 rimLocal = ck.steer.InverseTransformPoint(shape.rimCentre);      // the rim's centre rides with the wheel
                float worstGrip = 0f, worstSide = 999f, worstReach = 0f, wMin = 0f, wMax = 0f, tipNear = 9f, tipFar = 0f;
                int frames = 0, measured = 0;
                string worstAt = "", tipAt = "", tipWrap = "";
                var grips = new List<float>();
                float RimDistance(Vector3 p, Vector3 rimC, Vector3 axis, out float clock, Vector3 up, Vector3 rt)
                {
                    Vector3 d = p - rimC;
                    float a = Vector3.Dot(d, axis);
                    Vector3 radial = d - axis * a;
                    clock = Mathf.Atan2(Vector3.Dot(radial, rt), Vector3.Dot(radial, up)) * Mathf.Rad2Deg;   // 0 twelve, +90 three
                    return Mathf.Sqrt(a * a + (radial.magnitude - shape.rimR) * (radial.magnitude - shape.rimR));
                }
                var probe = Every(() =>
                {
                    if (!arms || !arms.Visible || Vehicle.Driven != car) return;
                    frames++;
                    wMin = Mathf.Min(wMin, ck.WheelAngle); wMax = Mathf.Max(wMax, ck.WheelAngle);
                    WheelBasis(ck, out var axis, out var up, out var rt);
                    Vector3 rimC = ck.steer.TransformPoint(rimLocal);
                    foreach (bool right in new[] { true, false })
                    {
                        if (arms.OffWheel(right) > 0.01f) continue;               // on the lever or the key this frame
                        measured++;
                        float toRim = RimDistance(right ? arms.GripR : arms.GripL, rimC, axis, out float clock, up, rt);
                        // how far inside its own half the hand is (degrees from twelve or six, whichever is nearer)
                        float side = right ? Mathf.Min(clock, 180f - clock) : Mathf.Min(-clock, 180f + clock);
                        grips.Add(toRim);
                        if (toRim > worstGrip) { worstGrip = toRim; worstAt = $"{(right ? "right" : "left")} hand {toRim * 100f:0.0} cm off the rim at {clock:0} deg, wheel {ck.WheelAngle:0}"; }
                        worstSide = Mathf.Min(worstSide, side);
                        // the finger tips close round the tube: on its surface, give or take a finger
                        var tips = arms.Tips(right);
                        for (int f = 0; f < tips.Length; f++)
                        {
                            float tt = RimDistance(tips[f], rimC, axis, out _, up, rt);
                            if (tt < tipNear) { tipNear = tt; }
                            if (tt > tipFar)
                            {
                                tipFar = tt;
                                tipAt = $"{(right ? "right" : "left")} finger {f} tip {tt * 100f:0.0} cm from the tube's centre line, wheel {ck.WheelAngle:0}";
                                tipWrap = arms.WrapReport(right);       // the frame's phalanges (rework 3 follow-up: the 4x4's 4.5 cm tip)
                            }
                        }
                    }
                    worstReach = Mathf.Max(worstReach, arms.ReachError);
                });
                float[] sweep = { 1f, -1f, 1f, 0f };
                float[] hold = { 1.2f, 1.6f, 1.6f, 1.0f };
                for (int k = 0; k < sweep.Length; k++)
                {
                    car.devSteer = sweep[k];
                    float t0 = Time.time;
                    while (Time.time - t0 < hold[k]) yield return null;
                    if (k == 0) yield return CaptureFromEye(car, 0f, 22f, $"veh_hands_{car.displayName.Replace(" ", "")}_right_lock");
                    if (k == 1) yield return CaptureFromEye(car, 0f, 22f, $"veh_hands_{car.displayName.Replace(" ", "")}_left_lock");
                }
                yield return CaptureFromEye(car, 0f, 22f, $"veh_hands_{car.displayName.Replace(" ", "")}_centre");
                Object.Destroy(probe.gameObject);
                grips.Sort();
                float medianGrip = grips.Count > 0 ? grips[grips.Count / 2] : 0f;
                Debug.Log($"[Test] hands {car.displayName}: {frames} frames ({measured} hand checks on the wheel), wheel {wMin:0}..{wMax:0} deg; grip median {medianGrip * 100f:0.0} cm, worst {worstGrip * 100f:0.0} cm ({worstAt}); " +
                          $"nearest a hand came to the other half {worstSide:0} deg; worst reach error {worstReach * 100f:0.0} cm; rim centre line {shape.rimR:0.000} m " +
                          $"(cockpit {ck.GripRadius:0.000}), tube {shape.tube * 100f:0.0} cm; finger tips {tipNear * 100f:0.0}..{tipFar * 100f:0.0} cm from the tube's centre line ({tipAt}); " +
                          $"that frame's wrap: {tipWrap}");
                if (wMax < 150f || wMin > -150f) fails.Add($"{car.displayName}: the sweep reached only {wMin:0}..{wMax:0} deg");
                if (measured < frames) fails.Add($"{car.displayName}: only {measured} hand checks in {frames} frames");
                if (worstGrip > 0.02f) fails.Add($"{car.displayName}: a hand {worstGrip * 100f:0.0} cm off the rim ({worstAt})");
                if (worstSide < 10f) fails.Add($"{car.displayName}: a hand crossed to the other half of the wheel ({worstSide:0} deg)");
                if (worstReach > 0.01f) fails.Add($"{car.displayName}: an arm {worstReach * 100f:0.0} cm short of its hand");
                if (tipFar > shape.tube + 0.03f || tipNear < shape.tube - 0.006f)
                    fails.Add($"{car.displayName}: finger tips {tipNear * 100f:0.0}..{tipFar * 100f:0.0} cm from the tube's centre line (tube {shape.tube * 100f:0.0} cm; {tipAt})");
                car.devManual = false;
                car.Exit();
                yield return null;
                car.transform.position += Vector3.up * 400f;
                Physics.SyncTransforms();
            }
            Assert.IsEmpty(fails, string.Join("; ", fails));
        }

        // ================================================================== helpers
        /// <summary>Runs a check after every other LateUpdate (the game's separation included), on the pose that is drawn.
        /// WaitForEndOfFrame would be the natural place, but it is never evoked in batch mode.</summary>
        [DefaultExecutionOrder(32000)]
        public class LateProbe : MonoBehaviour
        {
            public System.Action tick;
            void LateUpdate() => tick?.Invoke();
        }

        static LateProbe Every(System.Action tick)
        {
            var p = new GameObject("TestLateProbe").AddComponent<LateProbe>();
            p.tick = tick;
            return p;
        }

        /// <summary>A photo taken after every LateUpdate (the car places its camera in LateUpdate; a capture from the
        /// test's coroutine runs before that, and at 70 km/h the camera was then a frame, half a metre, behind the
        /// driver's eyes, in the back seat).</summary>
        static IEnumerator CaptureLate(string name)
        {
            bool done = false;
            LateProbe p = null;
            p = Every(() => { if (done) return; done = true; Capture(name); });
            while (!done) yield return null;
            Object.Destroy(p.gameObject);
        }

        /// <summary>A drivable car with a cockpit, put on a clear road lane, the player in the driver's seat with the
        /// engine running (the key sequence skipped).</summary>
        Vehicle SeatedCar(float laneLength, out Vector3 lane, out Vector3 dir, bool onRoad = true)
        {
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x != b.transform.position.x ? a.transform.position.x.CompareTo(b.transform.position.x) : a.transform.position.z.CompareTo(b.transform.position.z));
            var car = cars.Find(v => v.Cockpit && v.mass < 1800f && v.displayName != "Kessler 240 Diesel") ?? cars.Find(v => v.Cockpit);
            Assert.IsNotNull(car, "no drivable car with a cockpit");
            // the car itself must not block the lane it is about to be put on: a test that seats it twice (the run-down's
            // two speeds) left it parked on the only lane wide enough for a car (integration, 2026-12-01)
            if (car == Vehicle.Driven) car.Exit();
            car.transform.position += Vector3.up * 400f;
            Physics.SyncTransforms();
            lane = Lane(laneLength, out dir, onRoad);
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            car.transform.SetPositionAndRotation(lane + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(lane + Vector3.Cross(Vector3.up, dir) * 2.6f, 0f);
            Vehicle.PreferCockpit = true;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "should be in the car");
            // skips the key sequence, engine running; parked with the handbrake (a real body rolls down a sloped street)
            car.devManual = true; car.devHandbrake = true;
            return car;
        }

        /// <summary>Walkers (and two police) in a ring, rushing the player.</summary>
        static List<Zombie> Ring(Vector3 centre, float radius, int count)
        {
            var list = new List<Zombie>();
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                Vector3 p = centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
                if (!NavMesh.SamplePosition(p, out var h, 2.5f, NavMesh.AllAreas)) continue;
                var z = Zombie.Spawn(i % 5 == 4 ? ZombieVariant.Police : ZombieVariant.Walker, h.position, Quaternion.LookRotation(centre - h.position), null);
                AlwaysAnimate(z);
                z.Rush(60f);
                list.Add(z);
            }
            Assert.GreaterOrEqual(list.Count, count / 2, "could not place the crowd on the navmesh");
            return list;
        }

        class Watch
        {
            public int maxAtSlots;
            public float maxRootPush, maxBodyPush, maxDrag;
            public void Sample(Vehicle car)
            {
                var vz = car.Zombies;
                if (!vz) return;
                maxAtSlots = Mathf.Max(maxAtSlots, vz.AtSlots);
                maxRootPush = Mathf.Max(maxRootPush, vz.LastRootPush);
                maxBodyPush = Mathf.Max(maxBodyPush, vz.LastBodyPush);
                maxDrag = Mathf.Max(maxDrag, vz.CrowdDrag);
            }
        }

        /// <summary>
        /// The check, independent of the game's own hull grid: temporary mesh colliders on the drawn near body and
        /// wheels (enabled only while checking, so nothing else meets them). A bone is inside if no more than one of
        /// nine rays from it escapes the body (glass is part of the body mesh), or if it is within 1.5 cm of the
        /// surface; a zombie's collider is inside if Physics.ComputePenetration finds it cutting the body by over 1 cm.
        /// </summary>
        class BodyProbe
        {
            readonly List<MeshCollider> cols = new List<MeshCollider>();
            readonly List<Transform> drawn = new List<Transform>();
            readonly Transform car;
            readonly SphereCollider skin;
            readonly List<Renderer> rends = new List<Renderer>();
            Bounds near;
            bool backfaces;
            public int Violations, BonesChecked, Frames;
            public float WorstCollider;
            string first = "";

            public BodyProbe(Vehicle v)
            {
                car = v.transform;
                // the colliders live on their own objects that copy the drawn meshes' poses each check: under the car's
                // live (interpolated) Rigidbody they would sit at its physics pose, a step away from what is drawn
                foreach (var mf in v.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || !(mf.name == "Body_LOD0" || (mf.name.StartsWith("Wheel_") && mf.name.EndsWith("_LOD0")))) continue;
                    var go = new GameObject("TestBodyProbe_" + mf.name) { layer = 31 };
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.enabled = false;
                    cols.Add(mc);
                    drawn.Add(mf.transform);
                    rends.Add(mf.GetComponent<Renderer>());
                }
                Assert.Greater(cols.Count, 0, "the car's near body mesh");
                var g = new GameObject("TestSkinProbe") { layer = 31 };
                skin = g.AddComponent<SphereCollider>();
                skin.radius = 0.015f; skin.isTrigger = true; skin.enabled = false;
            }

            public void Dispose()
            {
                foreach (var c in cols) if (c) Object.Destroy(c.gameObject);
                if (skin) Object.Destroy(skin.gameObject);
            }

            bool Hits(Vector3 o, Vector3 d)
            {
                var r = new Ray(o, d);
                foreach (var c in cols) if (c.Raycast(r, out _, 8f)) return true;
                return false;
            }

            static readonly Vector3[] Dirs =
            {
                new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
                new Vector3(1, 1, 0), new Vector3(1, -1, 0), new Vector3(1, 0, 1), new Vector3(1, 0, -1),
            };

            bool Inside(Vector3 p)
            {
                Vector3 lp = car.InverseTransformPoint(p);
                float sx = lp.x >= 0f ? 1f : -1f;
                int esc = 0;
                foreach (var d in Dirs)
                {
                    Vector3 dl = new Vector3(d.x * sx, d.y, d.z).normalized;
                    if (!Hits(p, car.TransformDirection(dl)) && ++esc >= 2) return false;
                }
                return true;
            }

            bool Touching(Vector3 p)
            {
                foreach (var c in cols)
                    if (Physics.ComputePenetration(skin, p, Quaternion.identity, c, c.transform.position, c.transform.rotation, out _, out _)) return true;
                return false;
            }

            public void Check(List<Zombie> crowd, Watch w)
            {
                Frames++;
                // the car moves in the slow-drive test: the region worth checking follows its drawn body
                near = rends[0].bounds;
                foreach (var r in rends) near.Encapsulate(r.bounds);
                near.Expand(0.1f);
                backfaces = Physics.queriesHitBackfaces;
                Physics.queriesHitBackfaces = true;
                for (int k = 0; k < cols.Count; k++)
                {
                    var t = cols[k].transform;
                    t.SetPositionAndRotation(drawn[k].position, drawn[k].rotation);
                    t.localScale = drawn[k].lossyScale;
                }
                foreach (var c in cols) c.enabled = true;
                skin.enabled = true;
                Physics.SyncTransforms();
                try
                {
                    foreach (var z in crowd)
                    {
                        if (!z || z.IsDead) continue;
                        foreach (var t in z.GetComponentsInChildren<Transform>())
                        {
                            if (t.GetComponent<Renderer>() || !near.Contains(t.position)) continue;
                            BonesChecked++;
                            if (Touching(t.position) || Inside(t.position))
                                Fail($"{z.name}/{t.name} at {car.InverseTransformPoint(t.position)} (car space); zombie {z.CurrentState}{(z.KnockedDown ? " down" : "")}, " +
                                     $"root {car.InverseTransformPoint(z.transform.position)}, on navmesh {z.Agent && z.Agent.isOnNavMesh}, game hull says inside {(car.GetComponent<VehicleZombies>() ? car.GetComponent<VehicleZombies>().InsideHull(t.position, 0f) : false)}");
                        }
                        foreach (var zc in z.GetComponentsInChildren<Collider>())
                        {
                            if (!zc.enabled || zc.isTrigger || !near.Intersects(zc.bounds)) continue;
                            foreach (var c in cols)
                                if (Physics.ComputePenetration(zc, zc.transform.position, zc.transform.rotation, c, c.transform.position, c.transform.rotation, out _, out float dist))
                                {
                                    WorstCollider = Mathf.Max(WorstCollider, dist);
                                    if (dist > 0.01f) Fail($"{z.name} collider {zc.name} ({zc.GetType().Name}) cuts {dist * 100f:0.0} cm into {c.name}");
                                }
                        }
                    }
                }
                finally
                {
                    foreach (var c in cols) c.enabled = false;
                    skin.enabled = false;
                    Physics.queriesHitBackfaces = backfaces;
                }
            }

            void Fail(string what)
            {
                Violations++;
                if (Violations <= 6) { first += (first.Length > 0 ? "; " : "") + what; Debug.Log("[Test] inside the car: " + what); }
            }

            public string Report() => $"{Frames} frames, {BonesChecked} bone checks near the body, violations {Violations}{(first.Length > 0 ? " (" + first + ")" : "")}, deepest collider contact {WorstCollider * 100f:0.0} cm";
        }

        /// <summary>A stretch of open street with nothing blocking it (as in GameplayTests).</summary>
        Vector3 Lane(float dist, out Vector3 dir, bool onRoad = false)
        {
            var starts = new List<Transform>();
            if (gm.firstSpawn) starts.Add(gm.firstSpawn);
            if (gm.spawnPoints != null) starts.AddRange(gm.spawnPoints);
            var roads = onRoad ? GameplayTests.MainRoads() : null;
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
                    Vector3 flat = hb.position - ha.position; flat.y = 0f;
                    if (Physics.SphereCast(ha.position + Vector3.up * 0.75f, 0.45f, flat.normalized, out _, flat.magnitude, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    if (onRoad && (!OnRoad(ha.position) || !OnRoad(hb.position) || !OnRoad((ha.position + hb.position) * 0.5f))) continue;
                    if (onRoad && !GameplayTests.CarWidthClear(ha.position, hb.position, roads)) continue;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(hb.position, ha.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    return ha.position;
                }
            }
            Assert.Fail("no clear lane found on the map");
            dir = Vector3.forward;
            return Vector3.zero;
        }

        static void AlwaysAnimate(Zombie z)
        {
            foreach (var an in z.GetComponentsInChildren<Animation>()) an.cullingType = AnimationCullingType.AlwaysAnimate;
            foreach (var an in z.GetComponentsInChildren<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        /// <summary>A photo from the driver's eyes, turned this many degrees from the bonnet (+ right), after the late
        /// work of the frame.</summary>
        static IEnumerator CaptureFromEye(Vehicle car, float yawDeg, float downDeg, string name)
        {
            bool done = false;
            var p = Every(() =>
            {
                if (done || !car.Cockpit || !car.Cockpit.eye) { done = true; return; }
                done = true;
                Vector3 eye = car.Cockpit.eye.position;
                Vector3 dir = Quaternion.AngleAxis(yawDeg, car.transform.up) * Quaternion.AngleAxis(downDeg, car.transform.right) * car.transform.forward;
                CaptureFrom(eye, eye + dir * 3f, name);
            });
            while (!done) yield return null;
            Object.Destroy(p.gameObject);
        }

        static void CaptureFrom(Vector3 eye, Vector3 target, string name)
        {
            var main = Camera.main;
            if (!main) return;
            var go = new GameObject("TestCamera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.fieldOfView = 60f;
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
