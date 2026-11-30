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
    /// The zombie remaster in the real Morriston scene (2026-11-30): looks, idle life, gore and reactions under fire,
    /// the director's pacing, crescendo, noise hordes, specials budget and the crowd ring round the player. Each test
    /// also takes the photos the remaster was judged on (Logs/Shots/zr_*.png). Separate from GameplayTests (the 40).
    /// </summary>
    public class ZombieRemasterTests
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

        // ------------------------------------------------------------------ looks and idle life
        [UnityTest]
        public IEnumerator Remaster_Looks_And_IdleLife()
        {
            var lib = gm.zombieLibrary;
            Assert.IsTrue(lib.goreDrops && lib.goreMist && lib.goreFlesh && lib.goreWound && lib.gorePool && lib.goreStump, "the gore kit materials should be in the zombie library");
            var p = Lane(18f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            gm.Player.Noclip = true;          // zombies ignore a noclipping player: they stay in their idle life
            yield return null;

            // a line-up of the cast across the street, each walker in another look
            var cast = new[] { ZombieVariant.Walker, ZombieVariant.Walker, ZombieVariant.Walker, ZombieVariant.Walker, ZombieVariant.Runner,
                               ZombieVariant.Police, ZombieVariant.Soldier, ZombieVariant.Brute, ZombieVariant.Blind };
            var line = new List<Zombie>();
            var mats = new HashSet<Material>();
            for (int i = 0; i < cast.Length; i++)
            {
                Vector3 at = p + dir * 7.5f + side * ((i - (cast.Length - 1) * 0.5f) * 1.25f);
                if (NavMesh.SamplePosition(at, out var h, 1.5f, NavMesh.AllAreas)) at = h.position;
                var z = Zombie.Spawn(cast[i], at, Quaternion.LookRotation(-dir), null);
                var look = z.GetComponent<ZombieLook>();
                Assert.IsNotNull(look, cast[i] + ": no ZombieLook (looks were not built)");
                if (cast[i] == ZombieVariant.Walker) look.Apply(i % look.looks);
                foreach (var r in z.GetComponentsInChildren<SkinnedMeshRenderer>()) mats.Add(r.sharedMaterial);
                AlwaysAnimate(z);
                line.Add(z);
            }
            Assert.Greater(mats.Count, 6, "the line-up should wear many different materials");
            yield return new WaitForSeconds(0.6f);
            foreach (var hour in new[] { 13f, 19.8f, 23.5f })
            {
                DayNightCycle.I.SetHour(hour);
                yield return new WaitForSeconds(0.7f);        // the night rim follows twice a second
                gm.Player.LookAt(p + dir * 7.5f + Vector3.up * 1.2f);
                yield return null;
                Capture($"zr_lineup_{hour:00}h");
            }
            // at night: the eye glints, close up and from the player's place
            int glints = 0;
            foreach (var z in line) foreach (var r in z.GetComponentsInChildren<MeshRenderer>()) if (r.name == "EyeGlint" && r.enabled) glints++;
            Debug.Log($"[Test] night: {glints} eye glints shining in the line-up");
            for (int i = 0; i < 2; i++)
            {
                var z = line[i * 3];
                var head = ZombieMecanim.Bone(z, "Head");
                Vector3 hp = head ? head.position + Vector3.up * 0.08f : z.transform.position + Vector3.up * 1.6f;
                CaptureFrom(hp - dir * 1.2f + side * 0.2f, hp - Vector3.up * 0.05f, $"zr_face_night_{i}", 35f);
            }
            Assert.Greater(glints, 0, "zombies' eyes should catch the light at night");
            DayNightCycle.I.SetHour(13f);
            yield return new WaitForSeconds(0.7f);
            // close-ups of three faces
            for (int i = 0; i < 4; i++)
            {
                var z = line[i * 2];
                var head = ZombieMecanim.Bone(z, "Head");
                Vector3 hp = head ? head.position + Vector3.up * 0.08f : z.transform.position + Vector3.up * 1.6f;
                CaptureFrom(hp - dir * 1.3f + side * 0.35f + Vector3.up * 0.05f, hp - Vector3.up * 0.15f, $"zr_face_{i}", 40f);
            }
            foreach (var z in line) z.Despawn();

            // idle life: a body on the street and walkers nearby that come and feed on it
            var dead = Zombie.Spawn(ZombieVariant.Walker, p + dir * 9f, Quaternion.LookRotation(side), null);
            yield return null;
            dead.LieDead(side);
            var feeders = new List<Zombie>();
            for (int i = 0; i < 6; i++)
            {
                Vector3 at = p + dir * 9f + Quaternion.Euler(0f, i * 60f, 0f) * Vector3.forward * 4f;
                if (!NavMesh.SamplePosition(at, out var h, 1.5f, NavMesh.AllAreas)) continue;
                var z = Zombie.Spawn(ZombieVariant.Walker, h.position, Quaternion.Euler(0f, i * 60f, 0f), null);
                AlwaysAnimate(z);
                feeders.Add(z);
            }
            int feeding = 0;
            for (float t = 0f; t < 30f && feeding < 2; t += 0.5f)
            {
                yield return new WaitForSeconds(0.5f);
                feeding = feeders.FindAll(z => z && z.Feeding).Count;
            }
            yield return new WaitForSeconds(1.2f);
            gm.Player.LookAt(p + dir * 9f + Vector3.up * 0.4f);
            yield return null;
            Capture("zr_feeding");
            CaptureFrom(p + dir * 9f + side * 3.2f + Vector3.up * 1.4f, p + dir * 9f + Vector3.up * 0.4f, "zr_feeding_side", 50f);
            Debug.Log($"[Test] idle life: {feeding} of {feeders.Count} walkers feeding on the body");
            Assert.GreaterOrEqual(feeding, 1, "walkers near a body should come and feed on it");
            gm.Player.Noclip = false;
            foreach (var z in feeders) if (z) z.Despawn();
            if (dead) Object.Destroy(dead.gameObject);
        }

        // ------------------------------------------------------------------ gore and reactions
        [UnityTest]
        public IEnumerator Remaster_ShotgunFight_Wounds_Knockdowns_HeadBursts()
        {
            var p = Lane(12f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var gunStack = Give("pump_shotgun");
            gm.Weapons.Equip(gm.Inventory.IndexOf(gunStack));
            var gun = gunStack.Weapon;
            DayNightCycle.I.SetHour(14f);
            yield return new WaitForSeconds(0.6f);

            // 1. a knockdown: a tough walker takes a blast at 3 m, goes down, gets up and comes again
            var tough = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 3.2f), Quaternion.LookRotation(-dir), null);
            yield return null;
            tough.maxHealth = tough.health = 2000f;
            AlwaysAnimate(tough);
            gm.Weapons.DevForceAim = true;
            for (int i = 0; i < 6 && tough.Knockdowns == 0; i++)
            {
                gunStack.ammo = gun.magSize;
                gm.Player.LookAt(tough.transform.position + Vector3.up * 1.1f);
                yield return null;
                gm.Weapons.Fire();
                yield return new WaitForSeconds(gun.fireInterval + 0.1f);
            }
            Assert.Greater(tough.Knockdowns, 0, "a close shotgun blast should knock an ordinary walker down");
            Assert.Greater(tough.Reactions.WoundCount, 0, "the pellets should leave wounds on the body");
            yield return new WaitForSeconds(0.55f);
            CaptureFrom(tough.transform.position + side * 3f + Vector3.up * 1.1f, tough.transform.position + Vector3.up * 0.4f, "zr_knockdown_fall", 50f);
            var hips = ZombieMecanim.Bone(tough, "Hips");
            float lowest = float.MaxValue;
            float t0 = Time.time;
            while (tough.KnockedDown && Time.time - t0 < 8f)
            {
                lowest = Mathf.Min(lowest, hips.position.y - tough.transform.position.y);
                if (Mathf.Abs(Time.time - t0 - 1.4f) < 0.02f) CaptureFrom(tough.transform.position + side * 3f + Vector3.up * 1.1f, tough.transform.position + Vector3.up * 0.4f, "zr_knockdown_getup", 50f);
                yield return null;
            }
            Debug.Log($"[Test] knockdown: down for {Time.time - t0:0.0} s, hips as low as {lowest:0.00} m");
            Assert.IsFalse(tough.KnockedDown, "it should get up again");
            Assert.Less(lowest, 0.6f, "knocked down, the body should be on the ground");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(tough.IsChasing || tough.CurrentState == Zombie.State.Attack, "back on its feet it comes again: " + tough.CurrentState);
            tough.Despawn();

            // 2. a head burst: a shotgun headshot kill. A pellet can reach the body first on a hunched walker (its
            // collider's top covers the chin), and then the kill is not a headshot: up to three walkers are tried
            bool burst = false;
            Zombie victim = null;
            for (int attempt = 0; attempt < 3 && !burst; attempt++)
            {
                if (victim) Object.Destroy(victim.gameObject);
                victim = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 4f), Quaternion.LookRotation(-dir), null);
                yield return null;
                AlwaysAnimate(victim);
                victim.maxHealth = victim.health = 1f;
                var head = ZombieMecanim.Bone(victim, "Head");
                float headScale = head.lossyScale.x;
                for (int i = 0; i < 4 && !victim.IsDead; i++)
                {
                    gunStack.ammo = gun.magSize;
                    gm.Player.LookAt(head.position + Vector3.up * 0.12f);
                    yield return null;
                    gm.Weapons.Fire();
                    yield return new WaitForSeconds(0.05f);
                }
                Assert.IsTrue(victim.IsDead, "the walker should die of a shotgun blast to the head");
                burst = head.lossyScale.x < headScale * 0.01f;
                Debug.Log($"[Test] head burst attempt {attempt + 1}: head scale {head.lossyScale.x:0.0000} (was {headScale:0.0000})");
            }
            yield return new WaitForSeconds(0.25f);
            Capture("zr_headburst_view");
            CaptureFrom(victim.transform.position + side * 2.4f + Vector3.up * 1.3f, victim.transform.position + Vector3.up * 0.6f, "zr_headburst_side", 50f);
            yield return new WaitForSeconds(2.2f);
            CaptureFrom(victim.transform.position + side * 2.2f + Vector3.up * 1.6f, victim.transform.position, "zr_corpse_pool", 55f);
            int pools = 0;
            foreach (var go in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (go.name == "BloodPool" && go.gameObject.activeInHierarchy) pools++;
            Assert.Greater(pools, 0, "a pool of blood should spread under the body");

            // 3. a fight: a group comes at you while you fire
            var group = new List<Zombie>();
            for (int i = 0; i < 7; i++)
            {
                var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * (8f + (i % 3) * 1.5f) + side * ((i - 3) * 1.1f)), Quaternion.LookRotation(-dir), null);
                AlwaysAnimate(z);
                group.Add(z);
            }
            yield return new WaitForSeconds(0.8f);
            int shot = 0;
            for (float t = 0f; t < 7f; t += gun.fireInterval + 0.05f)
            {
                Zombie target = null; float best = float.MaxValue;
                foreach (var z in group) if (z && !z.IsDead) { float d = Vector3.Distance(z.transform.position, p); if (d < best) { best = d; target = z; } }
                if (!target) break;
                gunStack.ammo = gun.magSize;
                var th = ZombieMecanim.Bone(target, shot % 3 == 2 ? "Head" : "Torso");
                gm.Player.LookAt(th ? th.position : target.transform.position + Vector3.up * 1.2f);
                yield return null;
                gm.Weapons.Fire();
                shot++;
                if (shot == 2 || shot == 4 || shot == 6) { yield return new WaitForSeconds(0.08f); Capture($"zr_fight_{shot / 2}"); }
                yield return new WaitForSeconds(gun.fireInterval + 0.05f);
            }
            gm.Weapons.DevForceAim = false;
            int dead = group.FindAll(z => z && z.IsDead).Count;
            Debug.Log($"[Test] fight: {shot} shots, {dead} of {group.Count} dead, head burst seen: {burst}");
            Capture("zr_fight_after");
            foreach (var z in group) if (z && !z.IsDead) z.Despawn();
            Assert.IsTrue(burst, "a shotgun headshot kill should blow the head apart");
        }

        // ------------------------------------------------------------------ director, crowd, budget
        [UnityTest]
        public IEnumerator Remaster_Director_Pacing_Crescendo_Ring()
        {
            var d = ZombieDirector.I;
            Assert.IsNotNull(d);
            Assert.AreEqual(ZombieDirector.Phase.Calm, d.CurrentPhase, "the game starts calm");
            var p = Lane(10f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return new WaitForSeconds(0.3f);

            // specials budget: two brutes alive, a third is refused
            var b1 = Zombie.Spawn(ZombieVariant.Brute, Ground(p + dir * 30f), Quaternion.identity, null);
            var b2 = Zombie.Spawn(ZombieVariant.Brute, Ground(p + dir * 32f), Quaternion.identity, null);
            d.specials.blockedUntil = 0f;
            Assert.AreEqual(ZombieVariant.Walker, d.specials.Filter(ZombieVariant.Brute), "a third brute should be refused (2 per type)");
            Assert.AreEqual(ZombieVariant.Blind, d.specials.Filter(ZombieVariant.Blind), "another type is still allowed");
            b1.Despawn(); b2.Despawn();

            // noise: a lot of loud gunfire brings a horde to look (normally none in the first minute of a game)
            d.AllowNoiseHordeNow();
            for (int i = 0; i < 14 && d.NoiseHordesSoFar == 0; i++)
            {
                NoiseSystem.Emit(p, 80f);
                yield return new WaitForSeconds(0.35f);
            }
            yield return new WaitForSeconds(0.4f);
            Debug.Log($"[Test] noise heat {d.NoiseHeat:0.0}, noise hordes {d.NoiseHordesSoFar}, last event '{d.LastEvent}'");
            Assert.GreaterOrEqual(d.NoiseHordesSoFar, 1, "sustained gunfire should bring a horde");
            foreach (var z in Zombie.All.ToArray()) z.Despawn();

            // a crescendo: waves out of sight, the director at its peak
            Assert.IsTrue(ZombieDirector.TriggerCrescendo(p + dir * 5f, 0.7f));
            Assert.IsTrue(d.CrescendoActive);
            Assert.AreEqual(ZombieDirector.Phase.Peak, d.CurrentPhase);
            int maxSwinging = 0, maxHeld = 0, maxWaiting = 0, shots = 0;
            float closest = float.MaxValue;
            var cam = Camera.main;
            for (float t = 0f; t < 45f && (d.CrescendoActive || t < 25f); t += Time.deltaTime)
            {
                int swinging = 0;
                var near = new List<Vector3>();
                foreach (var z in Zombie.All)
                {
                    if (!z || z.IsDead) continue;
                    if (z.CurrentState == Zombie.State.Attack) swinging++;
                    if (Vector3.Distance(z.transform.position, p) < 4f) near.Add(z.transform.position);
                }
                for (int i = 0; i < near.Count; i++)
                    for (int j = i + 1; j < near.Count; j++) closest = Mathf.Min(closest, Vector3.Distance(near[i], near[j]));
                maxSwinging = Mathf.Max(maxSwinging, swinging);
                maxHeld = Mathf.Max(maxHeld, HordeCrowd.SlotsHeld);
                maxWaiting = Mathf.Max(maxWaiting, HordeCrowd.Waiting);
                if (shots < 4 && t > 8f + shots * 6f)
                {
                    // look at the crowd round you
                    Zombie nearest = null; float nd = float.MaxValue;
                    foreach (var z in Zombie.All) if (z && !z.IsDead) { float dd = Vector3.Distance(z.transform.position, p); if (dd < nd) { nd = dd; nearest = z; } }
                    if (nearest) gm.Player.LookAt(nearest.transform.position + Vector3.up * 1.2f);
                    yield return null;
                    Capture($"zr_crescendo_{shots}");
                    if (cam) CaptureFrom(p + Vector3.up * 9f - dir * 6f, p, $"zr_crescendo_top_{shots}", 60f);
                    shots++;
                }
                yield return null;
            }
            Debug.Log($"[Test] crescendo: {d.LastCrescendo.Count} zombies in its waves, phase {d.CurrentPhase} ({d.PhaseReason}); ring: up to {maxHeld} placed, {maxWaiting} waiting, {maxSwinging} swinging at once; closest pair near the player {closest:0.00} m; spawn rejections: {string.Join(", ", RejectionSummary())}");
            Assert.GreaterOrEqual(d.LastCrescendo.Count, 12, "the crescendo's waves should bring a crowd");
            Assert.IsFalse(d.CrescendoActive, "the crescendo should end");
            Assert.LessOrEqual(maxSwinging, d.pacing.maxSwinging + 1, "only a few should swing at the player at once");
            Assert.GreaterOrEqual(maxHeld, 3, "the crowd should take places round the player");
            Assert.Greater(closest, 0.3f, "zombies round the player should not stand inside one another");
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
        }

        // ------------------------------------------------------------------ performance with a big rush
        [UnityTest]
        public IEnumerator Remaster_Perf_HundredZombieRush()
        {
            var d = ZombieDirector.I;
            var p = Lane(10f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            DayNightCycle.I.SetHour(14f);
            yield return new WaitForSeconds(0.5f);
            int oldSize = d.rushSize, oldMax = d.rushMax;
            d.rushSize = 100; d.rushMax = 100;
            Assert.IsTrue(d.StartRush(p));
            d.rushSize = oldSize; d.rushMax = oldMax;
            float t0 = Time.time;
            yield return null;
            while (d.RushInProgress && Time.time - t0 < 30f) yield return null;
            int alive = Zombie.All.Count;
            yield return new WaitForSeconds(2f);
            var main = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, "Main Thread", 1);
            var scripts = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "BehaviourUpdate", 1);
            var late = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "LateBehaviourUpdate", 1);
            var crowd = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "ZS.HordeCrowd", 1);
            var brains = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "ZS.Zombie.Update", 1);
            var bodies = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "ZS.ZombieReactions", 1);
            var mains = new List<double>();
            double sScripts = 0, sLate = 0, sCrowd = 0, sBrains = 0, sBodies = 0, sDt = 0;
            int frames = 0;
            for (int f = 0; f < 420; f++)
            {
                yield return null;
                if (f < 5) continue;
                frames++;
                sDt += Time.unscaledDeltaTime * 1000.0;
                if (main.Valid && main.LastValue > 0) mains.Add(main.LastValue * 1e-6);
                sScripts += scripts.Valid ? scripts.LastValue * 1e-6 : 0; sLate += late.Valid ? late.LastValue * 1e-6 : 0;
                sCrowd += crowd.Valid ? crowd.LastValue * 1e-6 : 0; sBrains += brains.Valid ? brains.LastValue * 1e-6 : 0; sBodies += bodies.Valid ? bodies.LastValue * 1e-6 : 0;
                if (f == 200) { gm.Player.LookAt(p - dir * 10f + Vector3.up * 1.2f); }
                if (f == 210) Capture("zr_perf_rush");
            }
            mains.Sort();
            double avgMain = 0; foreach (var m in mains) avgMain += m;
            avgMain = mains.Count > 0 ? avgMain / mains.Count : -1;
            double p95 = mains.Count > 0 ? mains[Mathf.Min(mains.Count - 1, Mathf.CeilToInt(mains.Count * 0.95f) - 1)] : -1;
            int chasing = Zombie.All.FindAll(z => z && z.IsChasing).Count;
            string line = $"[Test] perf: {alive} zombies from the rush, {Zombie.All.Count} alive, {chasing} chasing; frame {sDt / frames:0.0} ms; main thread avg {avgMain:0.0} ms, 95% {p95:0.0} ms " +
                          $"(recorder {(main.Valid ? "ok" : "n/a")}); scripts Update {sScripts / frames:0.00} ms, LateUpdate {sLate / frames:0.00} ms; zombie brains {sBrains / frames:0.00} ms, crowd {sCrowd / frames:0.00} ms, reactions {sBodies / frames:0.00} ms";
            Debug.Log(line);
            File.WriteAllText("Logs/zombie-perf.txt", line + "\n(editor PlayMode in batch mode: the editor's own work is in the main thread figure; a player build is lighter)\n");
            main.Dispose(); scripts.Dispose(); late.Dispose(); crowd.Dispose(); brains.Dispose(); bodies.Dispose();
            Assert.GreaterOrEqual(alive, 60, "the big rush should bring 60 or more zombies");
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
        }

        static IEnumerable<string> RejectionSummary()
        {
            foreach (var kv in SpawnValidator.Rejected) yield return $"{kv.Key} {kv.Value}";
        }

        // ------------------------------------------------------------------ helpers (as in GameplayTests)
        static Vector3 Ground(Vector3 at) => NavMesh.SamplePosition(at, out var h, 2f, NavMesh.AllAreas) ? h.position : at;

        Vector3 Lane(float dist, out Vector3 dir)
        {
            var starts = new List<Transform>();
            if (gm.firstSpawn) starts.Add(gm.firstSpawn);
            if (gm.spawnPoints != null) starts.AddRange(gm.spawnPoints);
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
                    // room either side for a line-up
                    Vector3 sd = Vector3.Cross(Vector3.up, dir).normalized;
                    Vector3 mid = ha.position + dir * dist * 0.5f;
                    if (!NavMesh.SamplePosition(mid + sd * 4f, out _, 1f, NavMesh.AllAreas) || !NavMesh.SamplePosition(mid - sd * 4f, out _, 1f, NavMesh.AllAreas)) continue;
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

        static void AlwaysAnimate(Zombie z)
        {
            foreach (var an in z.GetComponentsInChildren<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        static void CaptureFrom(Vector3 eye, Vector3 target, string name, float fov = -1f)
        {
            var main = Camera.main;
            if (!main) return;
            var go = new GameObject("TestCamera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            if (fov > 0f) cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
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
