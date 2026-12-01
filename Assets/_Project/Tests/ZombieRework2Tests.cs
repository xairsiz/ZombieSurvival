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
    /// Rework 2's zombies in the real Morriston scene (2026-11-30): senses (sight by light, stance and
    /// cover; hearing by radius and rolls; memory), the lunge, grab, escape and drag-down, thumping a door until it gives,
    /// vaulting a low wall, horde drift towards repeated gunfire, the crowd closing round the player instead of a queue,
    /// and hit reactions (stability, legs, limbs). Photos in Logs/Shots/rw2_*.png.
    /// </summary>
    public class ZombieRework2Tests
    {
        GameManager gm;
        readonly List<GameObject> built = new List<GameObject>();
        Random.State? savedRandom;          // a test that seeds Random puts the suite's sequence back afterwards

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
            if (DayNightCycle.I) { DayNightCycle.I.SetDay(1); DayNightCycle.I.SetHour(13f); }
            gm.Stats.GodMode = true;
            // the spawners first, and their fill too: by now each has started filling its area (the whole population
            // on arrival, one zombie every two frames), and switching a component off does not stop its coroutines,
            // so without StopAllCoroutines some 30 zombies kept arriving after this point
            StopSpawners();
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            PlayerGrab.ResetCounters();
            ZombieNoise.ClearHeat();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            PlayerGrab.DragDownEnabled = true;
            Zombie.FenceTumbleChance = 0.25f;
            if (savedRandom.HasValue) { Random.state = savedRandom.Value; savedRandom = null; }
            if (gm && gm.Player) gm.Player.Noclip = false;
            foreach (var go in built) if (go) Object.Destroy(go);
            built.Clear();
            yield return null;
        }

        // ------------------------------------------------------------------ senses
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_Senses_SightHearingAndMemory()
        {
            // the guns' noise radii from the research (1 tile = 1 m)
            Assert.AreEqual(100f, gm.database.Get<WeaponDefinition>("glock").noiseRadius, 0.01f, "pistol noise radius");
            Assert.AreEqual(150f, gm.database.Get<WeaponDefinition>("ak47").noiseRadius, 0.01f, "rifle noise radius");
            Assert.AreEqual(200f, gm.database.Get<WeaponDefinition>("pump_shotgun").noiseRadius, 0.01f, "shotgun noise radius");
            // the spot rate: crouching, cover and the dark all cut it
            float standing = Zombie.SpotRate(10f, 26f, 1f, false, true, true, 1f);
            Assert.Less(Zombie.SpotRate(10f, 26f, 1f, true, true, true, 1f), standing * 0.45f, "crouched");
            Assert.Less(Zombie.SpotRate(10f, 26f, 1f, false, true, false, 1f), standing * 0.4f, "only the head showing over cover");
            Assert.Less(Zombie.SpotRate(10f, 26f, 1f, false, true, true, 0.55f), standing * 0.7f, "at night without a torch");
            Assert.AreEqual(0f, Zombie.SpotRate(27f, 26f, 1f, false, true, true, 1f), "beyond its sight");

            var p = Lane(18f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return new WaitForSeconds(0.3f);

            // by day, a walker with ordinary eyes 15 m ahead notices you standing there within a second or two
            var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 15f), Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Normal, HearingSense.Normal, 30f);
            float dayRadius = z.SightRadius();
            float t0 = Time.time;
            while (!z.IsChasing && Time.time - t0 < 3f) yield return null;
            float noticed = Time.time - t0;
            Debug.Log($"[Test] senses: by day, sight radius {dayRadius:0.0} m, noticed at 15 m after {noticed:0.00} s");
            Assert.IsTrue(z.IsChasing, "by day a walker 15 m ahead should notice you: " + z.CurrentState);
            z.Despawn();

            // one facing away 6 m off doesn't see you
            var away = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 6f), Quaternion.LookRotation(dir), null);
            away.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            // held facing away: an idle look round would turn it to you, and this checks the cone, not the idle acts
            for (float held = 0f; held < 2f && !away.IsChasing; held += Time.deltaTime)
            {
                away.transform.rotation = Quaternion.LookRotation(dir);
                yield return null;
            }
            Assert.IsFalse(away.IsChasing, "a zombie facing away should not see a still player 6 m behind it");
            away.Despawn();

            // at night, without a torch, the same walker at 15 m doesn't see you
            DayNightCycle.I.SetHour(0.5f);
            yield return new WaitForSeconds(0.3f);
            var zn = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 15f), Quaternion.LookRotation(-dir), null);
            zn.SetSenses(SightSense.Normal, HearingSense.Normal, 30f);
            float nightRadius = zn.SightRadius();
            yield return new WaitForSeconds(2.5f);
            Debug.Log($"[Test] senses: at night, sight radius {nightRadius:0.0} m, chasing {zn.IsChasing}, awareness {zn.Awareness:0.00}");
            Assert.Less(nightRadius, dayRadius * 0.65f, "night should shorten its sight");
            Assert.IsFalse(zn.IsChasing, "at night without a torch a walker should not see you 15 m away");
            zn.Despawn();
            DayNightCycle.I.SetHour(13f);
            yield return new WaitForSeconds(0.3f);

            // hearing: a pistol shot (100 m) reaches an ordinary ear at 82-95 m, not a poor one (60 m) at 70-95 m, and
            // nobody beyond 104 m
            var near = Zombie.Spawn(ZombieVariant.Walker, Ring(p, 82f, 95f, 0f, true), Quaternion.identity, null);
            var poor = Zombie.Spawn(ZombieVariant.Walker, Ring(p, 70f, 95f, 120f, true), Quaternion.identity, null);
            var far = Zombie.Spawn(ZombieVariant.Walker, Ring(p, 104f, 125f, 240f, true), Quaternion.identity, null);
            near.SetSenses(SightSense.Normal, HearingSense.Normal, 30f);
            poor.SetSenses(SightSense.Normal, HearingSense.Poor, 30f);
            far.SetSenses(SightSense.Normal, HearingSense.Normal, 30f);
            yield return null;
            yield return null;
            NoiseSystem.Emit(p, 100f, NoiseKind.Gunshot);
            yield return null;
            Debug.Log($"[Test] hearing: normal ear {near.CurrentState} at {Flat(near.transform.position, p):0} m, poor ear {poor.CurrentState} at {Flat(poor.transform.position, p):0} m, normal ear {far.CurrentState} at {Flat(far.transform.position, p):0} m");
            Assert.AreEqual(Zombie.State.Investigate, near.CurrentState, "an ordinary ear hears a pistol inside 100 m");
            Assert.AreNotEqual(Zombie.State.Investigate, poor.CurrentState, "a poor ear doesn't hear a pistol beyond 60 m");
            Assert.AreNotEqual(Zombie.State.Investigate, far.CurrentState, "nobody hears a pistol beyond 100 m");
            near.Despawn(); poor.Despawn(); far.Despawn();

            // footsteps are rolls: about half of walking steps are heard, a quarter of sneaking ones
            var zf = Zombie.Spawn(ZombieVariant.Walker, Ground(p + side * 3f), Quaternion.LookRotation(side), null);
            zf.SetSenses(SightSense.Poor, HearingSense.Normal, 30f);
            yield return null;
            yield return null;
            int walkHeard = 0, sneakHeard = 0;
            for (int i = 0; i < 200; i++)
            {
                var walk = new NoiseEvent { position = zf.transform.position + side * 2f, radius = 7f, volume = 7f, kind = NoiseKind.Footstep, time = Time.time };
                if (zf.Hear(in walk)) walkHeard++;
            }
            // a second zombie for the sneaking steps (the first one now follows the louder walking steps: the loudest
            // sound of the last 2 s wins, so quieter ones are ignored, which is the rule)
            var zs = Zombie.Spawn(ZombieVariant.Walker, Ground(p - side * 3f), Quaternion.LookRotation(-side), null);
            zs.SetSenses(SightSense.Poor, HearingSense.Normal, 30f);
            yield return null;
            yield return null;
            for (int i = 0; i < 200; i++)
            {
                var sneak = new NoiseEvent { position = zs.transform.position - side * 2f, radius = 3.5f, volume = 3.5f, kind = NoiseKind.FootstepSneak, time = Time.time };
                if (zs.Hear(in sneak)) sneakHeard++;
            }
            zs.Despawn();
            Debug.Log($"[Test] footsteps: {walkHeard}/200 walking steps heard, {sneakHeard}/200 sneaking steps");
            Assert.That(walkHeard, Is.InRange(70, 130), "about half of walking footsteps");
            Assert.That(sneakHeard, Is.InRange(25, 75), "about a quarter of sneaking footsteps");
            zf.Despawn();

            // memory: lose it and it goes to where you were going, searches, then gives up
            var zm = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 8f), Quaternion.LookRotation(-dir), null);
            zm.SetSenses(SightSense.Eagle, HearingSense.Normal, 8f);
            t0 = Time.time;
            while (!zm.IsChasing && Time.time - t0 < 3f) yield return null;
            Assert.IsTrue(zm.IsChasing, "it should be after you");
            gm.Player.Noclip = true;           // gone from its senses
            yield return new WaitForSeconds(2.2f);
            Debug.Log($"[Test] memory: 2.2 s after losing you: {zm.CurrentState}, searching {zm.Searching}");
            Assert.IsTrue(zm.Searching, "having lost you it should be searching from memory");
            t0 = Time.time;
            while ((zm.Searching || zm.IsHunting) && Time.time - t0 < 30f) yield return null;
            Debug.Log($"[Test] memory: gave up after {Time.time - t0:0.0} s more ({zm.CurrentState})");
            Assert.IsFalse(zm.Searching || zm.IsHunting, "with 8 s of memory it should give up and go idle");
            gm.Player.Noclip = false;
            zm.Despawn();
        }

        // ------------------------------------------------------------------ lunge, grab, escape, bite, drag-down
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_LungeGrab_ShoveFree_Bite_DragDown()
        {
            var p = Lane(10f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return new WaitForSeconds(0.3f);
            var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 3.5f), Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            z.maxHealth = z.health = 2000f;
            AlwaysAnimate(z);
            float t0 = Time.time, nextLog = 0f;
            while (!PlayerGrab.Grabbed && Time.time - t0 < 8f)
            {
                if (Time.time - t0 > nextLog) { nextLog += 1f; Debug.Log($"[Test] grab: {Time.time - t0:0.0} s: {z.DebugLine}; crowd: chasers {HordeCrowd.ChasersNearPlayer}, places {HordeCrowd.SlotsHeld}, zombies {Zombie.All.Count}, enabled {z.enabled}"); }
                yield return null;
            }
            Assert.IsTrue(PlayerGrab.Grabbed, "the walker should lunge and grab you: " + z.DebugLine);
            Assert.AreEqual(Zombie.State.Grab, z.CurrentState);
            Assert.Greater(PlayerGrab.EscapeLeft, 0f, "there is a window to break free");
            Assert.IsTrue(PlayerGrab.BlocksJump, "held, Space is the shove, not a jump");
            gm.Player.LookAt(z.transform.position + Vector3.up * 1.4f);
            yield return null;
            Capture("rw2_grabbed");

            // a shove breaks it
            Assert.IsTrue(PlayerGrab.Shove(), "the shove should work");
            Assert.IsFalse(PlayerGrab.Grabbed, "the shove should break the grab");
            Assert.AreEqual(1, PlayerGrab.Escapes);
            Assert.IsTrue(z.CurrentState == Zombie.State.Stagger, "shoved off, it stumbles: " + z.CurrentState);

            // left alone it bites at the end of the window
            t0 = Time.time;
            while (!PlayerGrab.Grabbed && Time.time - t0 < 8f) yield return null;
            Assert.IsTrue(PlayerGrab.Grabbed, "it comes again and grabs");
            float held = Time.time;
            while (PlayerGrab.Grabbed && Time.time - held < 4f) yield return null;
            float window = Time.time - held;
            Debug.Log($"[Test] grab: escape window {window:0.00} s, bites {PlayerGrab.Bites}, grabs {PlayerGrab.Grabs}");
            Assert.AreEqual(1, PlayerGrab.Bites, "unbroken, the grab ends in a bite");
            Assert.That(window, Is.InRange(0.5f, 1.8f), "the escape window is short");

            // a melee blow on the one holding you breaks its grip
            t0 = Time.time;
            while (!PlayerGrab.Grabbed && Time.time - t0 < 8f) yield return null;
            Assert.IsTrue(PlayerGrab.Grabbed);
            var bat = gm.database.Get<WeaponDefinition>("baseball_bat");
            z.TakeDamage(new DamageInfo { amount = 10f, melee = true, knockback = bat ? bat.knockback : 1f, weapon = bat, direction = dir, point = z.transform.position + Vector3.up * 1.2f });
            Assert.IsFalse(PlayerGrab.Grabbed, "a melee hit on the grabber breaks the grab");
            z.Despawn();
            yield return new WaitForSeconds(0.5f);

            // three at once from different sides drag you down
            PlayerGrab.ResetCounters();
            var three = new List<Zombie>();
            foreach (var at in new[] { p + dir * 2.4f, p - dir * 2.4f, p + side * 2.4f })
            {
                var g = Zombie.Spawn(ZombieVariant.Walker, Ground(at), Quaternion.LookRotation(p - at), null);
                g.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
                g.maxHealth = g.health = 2000f;
                g.grabHold = 5f;            // they hold on long enough to overlap
                AlwaysAnimate(g);
                three.Add(g);
            }
            t0 = Time.time;
            int most = 0;
            while (PlayerGrab.DragDowns == 0 && Time.time - t0 < 14f) { most = Mathf.Max(most, PlayerGrab.Holders.Count); yield return null; }
            Debug.Log($"[Test] drag-down: {PlayerGrab.DragDowns} after {Time.time - t0:0.0} s, up to {most} holding at once");
            Capture("rw2_dragdown");
            Assert.GreaterOrEqual(PlayerGrab.DragDowns, 1, "three holding you from two sides or more should drag you down");
            foreach (var g in three) if (g) g.Despawn();
        }

        // ------------------------------------------------------------------ doors
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_DoorThumping_BreaksAndRecruits()
        {
            var p = Lane(16f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            // a closed 4 x 4 m room round the player, its door facing the street
            var door = Room(p, dir, side, 4f, 2.6f, out var room);
            var t = Thumpable.Make(door, Thumpable.Kind.FrontDoor);
            Assert.AreEqual(450f, t.maxHealth, "a uPVC front door (ZR5)");
            t.maxHealth = t.health = 20f;                // five walker thumps, for the test
            yield return new WaitForSeconds(1.2f);       // the carving lands in the navmesh (obstacles carve once stationary for 0.5 s)

            // the closed room must be closed on the navmesh too: no complete path from the street to the player
            var ob = door.GetComponent<NavMeshObstacle>();
            Vector3 street = Ground(p + dir * 9f);
            var into = new NavMeshPath();
            bool found = NavMesh.SamplePosition(p, out var inside, 1.5f, NavMesh.AllAreas);
            if (found) NavMesh.CalculatePath(street, inside.position, NavMesh.AllAreas, into);
            Debug.Log($"[Test] door: facing {Quaternion.LookRotation(dir).eulerAngles.y:0} deg; carve box {(ob ? Vector3.Scale(ob.size, door.transform.lossyScale).ToString("0.00") : "none")}; path from the street into the room {(found ? into.status.ToString() : "no navmesh inside (carved whole)")}");
            Assert.IsTrue(!found || into.status != NavMeshPathStatus.PathComplete, "the closed door should cut every path into the room (its carve)");

            // a sharp ear: this checks the door rule, not where an ordinary ear's 2-10 m guess happens to land (the
            // guess can fall outside the room, on ground it can walk to, and then it looks round there and moves on)
            var z = Zombie.Spawn(ZombieVariant.Walker, street, Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Normal, HearingSense.Pinpoint, 30f);
            var other = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 10f + side * 12f), Quaternion.LookRotation(-side), null);
            other.SetSenses(SightSense.Poor, HearingSense.Normal, 30f);
            AlwaysAnimate(z); AlwaysAnimate(other);
            yield return new WaitForSeconds(0.3f);
            bool blocked = Physics.Linecast(z.transform.position + Vector3.up * 1.6f, p + Vector3.up * 1.1f, out var wallHit, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            Debug.Log($"[Test] door: line of sight from the walker to you blocked by {(blocked ? wallHit.collider.name : "nothing")}; {z.DebugLine}");
            // something loud inside
            NoiseSystem.Emit(p, 30f, NoiseKind.Generic);
            float t0 = Time.time, nextLog = 0f;
            while (z.CurrentState != Zombie.State.Thump && Time.time - t0 < 15f)
            {
                if (Time.time - t0 > nextLog) { nextLog += 1f; Debug.Log($"[Test] door: {Time.time - t0:0.0} s: {z.DebugLine}, straight lines {z.StraightLines}"); }
                yield return null;
            }
            Debug.Log($"[Test] door: the walker went to thump after {Time.time - t0:0.0} s ({z.DebugLine})");
            Assert.AreEqual(Zombie.State.Thump, z.CurrentState, "a zombie that can't reach a noise behind a door should thump the door");
            Assert.AreEqual(t, z.ThumpTarget);
            t0 = Time.time;
            bool otherCame = false;
            while (!t.Broken && Time.time - t0 < 30f)
            {
                otherCame |= other && (other.ThumpTarget == t || other.HeardFrom == NoiseKind.Thump);
                yield return null;
            }
            CaptureFrom(t.WorldBounds.center + dir * 4f + side * 2.5f + Vector3.up * 1.6f, t.WorldBounds.center, "rw2_door_thump", 55f);
            Debug.Log($"[Test] door: broken {t.Broken} after {t.ThumpsTaken} thumps in {Time.time - t0:0.0} s; the other walker came to the thumping: {otherCame} ({other.CurrentState})");
            Assert.IsTrue(t.Broken, "the door should give way");
            Assert.IsTrue(otherCame, "the thumps (25 m) should bring the other walker");
            // through the broken door to you
            t0 = Time.time;
            while (Flat(z.transform.position, p) > 2.3f && Time.time - t0 < 12f) yield return null;
            Debug.Log($"[Test] door: the walker got to {Flat(z.transform.position, p):0.0} m of you ({z.CurrentState})");
            Assert.Less(Flat(z.transform.position, p), 2.4f, "through the broken door it should reach you");
            z.Despawn(); other.Despawn();
        }

        // ------------------------------------------------------------------ fences
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_LowWall_VaultTumbleAndCome()
        {
            Zombie.FenceTumbleChance = 1f;           // the tumble every time, for the test
            var p = Lane(14f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            Pen(p, dir, side, 4.4f, 1.0f);           // a garden wall all round you, 1 m high
            yield return new WaitForSeconds(1.2f);
            var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 7f), Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            z.maxHealth = z.health = 2000f;
            AlwaysAnimate(z);
            float t0 = Time.time, nextLog = 0f;
            bool shot = false;
            while (z.FenceFalls == 0 && Time.time - t0 < 20f)
            {
                if (Time.time - t0 > nextLog) { nextLog += 1f; Debug.Log($"[Test] wall: {Time.time - t0:0.0} s: {z.DebugLine}"); }
                if (!shot && z.CurrentState == Zombie.State.Vault && Time.time - t0 > 0.1f)
                {
                    yield return new WaitForSeconds(0.5f);
                    CaptureFrom(p + side * 5f + Vector3.up * 1.5f, p + dir * 2.2f + Vector3.up * 0.8f, "rw2_wall_vault", 55f);
                    shot = true;
                }
                yield return null;
            }
            Debug.Log($"[Test] wall: vaults {z.Vaults}, tumbles {z.FenceFalls} after {Time.time - t0:0.0} s ({z.CurrentState})");
            Assert.GreaterOrEqual(z.Vaults, 1, "the walker should climb the low wall to get to you");
            Assert.GreaterOrEqual(z.FenceFalls, 1, "over a 1 m wall it tumbles and lies a moment");
            yield return new WaitForSeconds(0.6f);
            CaptureFrom(p + side * 4f + Vector3.up * 1.4f, z.transform.position + Vector3.up * 0.3f, "rw2_wall_tumble", 55f);
            t0 = Time.time;
            while (!PlayerGrab.Grabbed && z.CurrentState != Zombie.State.Attack && Time.time - t0 < 10f) yield return null;
            Assert.IsTrue(PlayerGrab.Grabbed || z.CurrentState == Zombie.State.Attack || Flat(z.transform.position, p) < 2f, "up again, it comes for you: " + z.CurrentState);
            z.Despawn();
        }

        // ------------------------------------------------------------------ horde drift and groups
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_HordeDrift_TowardRepeatedGunfire()
        {
            // rework 3: the same random draws whatever ran before (the integrated suite seeds Random in an earlier test,
            // so this test drew one fixed sequence there and another alone: 5.8 m in one, 9-20 m in ten others)
            savedRandom = Random.state;
            Random.InitState(20261201);
            var p = Lane(10f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            gm.Player.Noclip = true;          // they don't notice the player; only the noise moves them
            yield return null;
            // two packs of three, 120-140 m out: beyond any gunshot's direct reach for an ordinary ear
            var pack = new List<Zombie>();
            foreach (float bearing in new[] { 60f, 250f })
            {
                Vector3 c = Ring(p, 115f, 145f, bearing, true);
                for (int i = 0; i < 3; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 3f;
                    var z = Zombie.Spawn(ZombieVariant.Walker, Ground(c + new Vector3(o.x, 0f, o.y)), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), null);
                    z.SetSenses(SightSense.Normal, HearingSense.Normal, 30f);
                    pack.Add(z);
                }
            }
            yield return new WaitForSeconds(2.5f);
            Debug.Log($"[Test] groups: {HordeCrowd.GroupCount} idle groups, the largest {HordeCrowd.LargestGroup}");
            Assert.GreaterOrEqual(HordeCrowd.GroupCount, 1, "idle zombies standing together form a group");
            // only the two packs and only this firefight: nothing left from the scene or earlier tests leads a pack
            // elsewhere (a stranger can become a pack's leader) or heats another cell (HotSpot takes the best one)
            int strangers = Quiet(pack);
            ZombieNoise.ClearHeat();
            var start = pack.ConvertAll(z => Flat(z.transform.position, p));
            // a firefight at the player's spot: eight pistol shots
            for (int i = 0; i < 8; i++) { NoiseSystem.Emit(p, 100f, NoiseKind.Gunshot); yield return new WaitForSeconds(0.4f); }
            float heat = ZombieNoise.HeatAt(p);
            Assert.GreaterOrEqual(heat, Zombie.DriftHeat, "repeated gunfire should heat the map");
            foreach (var z in pack) Assert.AreNotEqual(Zombie.State.Investigate, z.CurrentState, "they are too far to hear a shot directly");
            int drifted = 0;
            for (float t = 0f; t < 45f; t += 0.5f)
            {
                yield return new WaitForSeconds(0.5f);
                strangers += Quiet(pack);
                foreach (var z in pack) if (z && z.Drifting) { drifted++; break; }
            }
            var end = pack.ConvertAll(z => Flat(z.transform.position, p));
            float meanStart = 0f, meanEnd = 0f; int closer = 0;
            for (int i = 0; i < pack.Count; i++) { meanStart += start[i] / pack.Count; meanEnd += end[i] / pack.Count; if (end[i] < start[i] - 3f) closer++; }
            var states = new System.Text.StringBuilder();
            foreach (var z in pack) if (z) states.Append($"{z.CurrentState}{(z.Leader == z ? " leads" : z.Leader ? " follows" : "")} {Flat(z.transform.position, p):0}m (legs {z.DriftLegs}, missed {z.DriftMisses}); ");
            Debug.Log($"[Test] drift: heat {heat:0.0} (reach {ZombieNoise.HeatReach(heat):0} m); mean distance {meanStart:0.0} -> {meanEnd:0.0} m in 45 s, {closer} of {pack.Count} closer; strangers removed {strangers}; {states}");
            Assert.Greater(meanStart - meanEnd, 8f, "the dead should drift towards repeated gunfire");
            Assert.GreaterOrEqual(closer, 4, "most of them should come closer");
            gm.Player.Noclip = false;
            foreach (var z in pack) if (z) z.Despawn();
        }

        // ------------------------------------------------------------------ the crowd
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_Crowd_SurroundsInsteadOfQueueing()
        {
            PlayerGrab.DragDownEnabled = false;
            var p = Lane(30f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return new WaitForSeconds(0.3f);
            // a column coming down the street at you: the conga line it must not stay
            var crowd = new List<Zombie>();
            for (int i = 0; i < 12; i++)
            {
                var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * (14f + i * 1.4f) + side * ((i % 2) * 0.8f - 0.4f)), Quaternion.LookRotation(-dir), null);
                z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
                z.maxHealth = z.health = 2000f;
                AlwaysAnimate(z);
                crowd.Add(z);
            }
            int bestOct = 0, bestNear = 0, maxVoices = 0;
            for (float t = 0f; t < 20f; t += Time.deltaTime)
            {
                maxVoices = Mathf.Max(maxVoices, Zombie.VoicesNow);
                if (t > 6f)
                {
                    int mask = 0, near = 0;
                    foreach (var z in crowd)
                    {
                        Vector3 d = z.transform.position - p; d.y = 0f;
                        if (d.magnitude > 3.5f) continue;
                        near++;
                        float a = Vector3.SignedAngle(dir, d, Vector3.up);
                        mask |= 1 << Mathf.FloorToInt(Mathf.Repeat(a + 22.5f, 360f) / 45f);
                    }
                    int oct = 0; for (int k = 0; k < 8; k++) if ((mask & (1 << k)) != 0) oct++;
                    if (oct > bestOct || (oct == bestOct && near > bestNear)) { bestOct = oct; bestNear = near; }
                    if (bestOct >= 6 && bestNear >= 8) break;
                }
                yield return null;
            }
            gm.Player.LookAt(p + dir * 3f + Vector3.up * 1.2f);
            yield return null;
            Capture("rw2_crowd_view");
            CaptureFrom(p + Vector3.up * 11f - dir * 4f, p, "rw2_crowd_top", 60f);
            CaptureFrom(p + side * 7f + Vector3.up * 2.2f, p + Vector3.up * 0.9f, "rw2_crowd_side", 55f);
            Debug.Log($"[Test] crowd: up to {bestNear} within 3.5 m over {bestOct} of 8 sides; ring places held {HordeCrowd.SlotsHeld}, waiting {HordeCrowd.Waiting}; voices at once up to {maxVoices}");
            Assert.GreaterOrEqual(bestOct, 4, "a column should spread round the player, not queue on one side");
            Assert.GreaterOrEqual(bestNear, 6, "the crowd should close in");
            Assert.LessOrEqual(maxVoices, Zombie.MaxVoices, "at most twelve zombie voices at once");
            foreach (var z in crowd) if (z) z.Despawn();
        }

        // ------------------------------------------------------------------ hit reactions and limbs
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_HitReactions_StabilityLegsAndLimbs()
        {
            var p = Lane(10f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            yield return new WaitForSeconds(0.3f);
            var machete = gm.database.Get<WeaponDefinition>("machete");
            var bat = gm.database.Get<WeaponDefinition>("baseball_bat");
            var glock = gm.database.Get<WeaponDefinition>("glock");

            // three machete blows in two seconds: a stagger, a stagger, and down (Stability 60, Force 25 each)
            var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 4f), Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            z.maxHealth = z.health = 5000f;
            AlwaysAnimate(z);
            yield return new WaitForSeconds(0.4f);
            z.enabled = false;                        // it stands and takes it (no grab, no stability refill between blows)
            for (int i = 0; i < 3; i++)
            {
                var chest = ZombieMecanim.Bone(z, "Torso");
                z.TakeDamage(new DamageInfo { amount = machete.damage, melee = true, knockback = machete.knockback, weapon = machete, direction = dir, point = chest ? chest.position : z.transform.position + Vector3.up * 1.3f });
                Debug.Log($"[Test] reactions: machete blow {i + 1}: {z.CurrentState}, stability {z.Stability:0}, staggers {z.Staggers}, knockdowns {z.Knockdowns}");
                yield return new WaitForSeconds(0.5f);
            }
            Assert.GreaterOrEqual(z.Staggers, 1, "the blows should stagger it");
            Assert.AreEqual(1, z.Knockdowns, "the third blow empties its Stability and it goes down");
            z.Despawn();

            // leg shots: it limps, then the leg comes off and it crawls on
            var zl = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 9f), Quaternion.LookRotation(-dir), null);
            zl.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            zl.health = 400f;                         // its limbs keep a walker's 60, it just doesn't die of it
            AlwaysAnimate(zl);
            float t0 = Time.time;
            while (!zl.IsChasing && Time.time - t0 < 3f) yield return null;
            var thigh = ZombieMecanim.Bone(zl, HumanBodyBones.LeftUpperLeg);
            var knee = ZombieMecanim.Bone(zl, HumanBodyBones.LeftLowerLeg);
            Assert.IsNotNull(thigh, "the walker's thigh bone");
            Vector3 ThighPoint() => Vector3.Lerp(thigh.position, knee.position, 0.4f);
            for (int i = 0; i < 2; i++)
            {
                zl.TakeDamage(new DamageInfo { amount = glock.damage, weapon = glock, direction = dir, point = ThighPoint() });
                yield return null;
            }
            Debug.Log($"[Test] legs: after two thigh shots limp {zl.Limp:0.00}, leg zone {zl.Reactions.ZoneDamage(2):0}");
            Assert.Less(zl.Limp, 1f, "two pistol rounds in the thigh should make it limp");
            yield return new WaitForSeconds(0.4f);
            zl.TakeDamage(new DamageInfo { amount = glock.damage, weapon = glock, direction = dir, point = ThighPoint() });
            yield return null;
            var mec = zl.GetComponent<ZombieMecanim>();
            Debug.Log($"[Test] legs: third shot: legless {zl.Legless}, limbs lost {zl.Reactions.LimbsLost}, crawling {(mec ? mec.crawling : false)} (crawl states on this body: {(mec ? mec.hasLegless : false)})");
            Assert.IsTrue(zl.Legless, "a leg's damage reaching its zone health takes the leg off");
            t0 = Time.time;
            while (zl.CurrentState == Zombie.State.Stagger && Time.time - t0 < 6f) yield return null;
            yield return new WaitForSeconds(1.5f);
            CaptureFrom(zl.transform.position + side * 2.6f + Vector3.up * 1.3f, zl.transform.position + Vector3.up * 0.2f, "rw2_legless_crawler", 50f);
            Debug.Log($"[Test] legs: crawling at {zl.Agent.speed:0.00} m/s, {zl.CurrentState}");
            if (mec && mec.hasLegless) Assert.IsTrue(mec.crawling, "with the crawl states it crawls on");
            Assert.Less(zl.Agent.speed, 1.2f, "without a leg it is slow");
            zl.Despawn();

            // arms: a blade takes an arm off in two blows; a bat never cuts
            var za = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 3f + side * 2f), Quaternion.LookRotation(-dir), null);
            var zb = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 3f - side * 2f), Quaternion.LookRotation(-dir), null);
            za.health = zb.health = 600f;
            yield return new WaitForSeconds(0.3f);
            za.enabled = zb.enabled = false;          // standing still for the blows
            var forearmA = ZombieMecanim.Bone(za, HumanBodyBones.LeftLowerArm);
            var forearmB = ZombieMecanim.Bone(zb, HumanBodyBones.LeftLowerArm);
            for (int i = 0; i < 2; i++)
            {
                za.TakeDamage(new DamageInfo { amount = machete.damage, melee = true, knockback = machete.knockback, weapon = machete, direction = side, point = forearmA.position });
                yield return null;
            }
            for (int i = 0; i < 4; i++)
            {
                zb.TakeDamage(new DamageInfo { amount = bat.damage, melee = true, knockback = bat.knockback, weapon = bat, direction = -side, point = forearmB.position });
                yield return null;
            }
            Debug.Log($"[Test] arms: machete twice: arms lost {za.ArmsLost}, slashes {za.Reactions.Slashes}; bat four times: arms lost {zb.ArmsLost}");
            Assert.AreEqual(1, za.ArmsLost, "two machete blows on the forearm take it off");
            Assert.Greater(za.Reactions.Slashes, 0, "a blade leaves slash wounds");
            Assert.AreEqual(0, zb.ArmsLost, "blunt weapons never cut");
            za.Despawn(); zb.Despawn();
        }

        // ------------------------------------------------------------------ zombies at a car (ZOM4)
        [UnityTest, Timeout(600000)]       // the first test of a run also loads the 3x3 km scene (2-3 minutes)
        public IEnumerator Rework2_CarSiege_ThumpVehicle_NoClipping()
        {
            var p = Lane(16f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            var cars = new List<Vehicle>(Object.FindObjectsByType<Vehicle>(FindObjectsSortMode.None));
            cars.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            Assert.Greater(cars.Count, 0, "drivable cars on the map");
            var car = cars.Find(v => v.displayName != "Van" && v.displayName != "Police Car" && v.displayName != "Kessler 240 Diesel" && v.mass < 1800f) ?? cars[0];
            car.partsNeeded = 0; car.fuel = 1f; car.condition = 1f; car.automatic = true;
            car.transform.SetPositionAndRotation(p + dir * 2f + Vector3.up * 0.2f, Quaternion.LookRotation(dir));
            Physics.SyncTransforms();
            gm.Player.Teleport(p + dir * 2f + side * 2.6f, 0f);
            yield return null;
            car.Interact(gm.Interactor);
            Assert.AreEqual(car, Vehicle.Driven, "the player should be in the car");
            yield return new WaitForSeconds(1.5f);              // the car settles and its obstacle carves
            var ring = new List<Zombie>();
            for (int i = 0; i < 6; i++)
            {
                Vector3 at = Ground(car.transform.position + Quaternion.Euler(0f, i * 60f, 0f) * dir * 10f);
                var z = Zombie.Spawn(i == 5 ? ZombieVariant.Brute : ZombieVariant.Walker, at, Quaternion.LookRotation(car.transform.position - at), null);
                z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
                z.maxHealth = z.health = 2000f;
                AlwaysAnimate(z);
                ring.Add(z);
            }
            float worst = 0f, t0 = Time.time;
            var carCols = car.GetComponentsInChildren<Collider>();
            while (Time.time - t0 < 16f)
            {
                foreach (var z in ring)
                {
                    var body = z.GetComponent<CapsuleCollider>();
                    if (!body) continue;
                    foreach (var c in carCols)
                    {
                        if (!c || !c.enabled || c.isTrigger) continue;
                        if (Physics.ComputePenetration(body, body.transform.position, body.transform.rotation, c, c.transform.position, c.transform.rotation, out _, out float depth))
                            worst = Mathf.Max(worst, depth);
                    }
                }
                yield return null;
            }
            int sieging = ring.FindAll(z => z.CurrentState == Zombie.State.ThumpVehicle).Count;
            int striking = ring.FindAll(z => z.CarBlows > 0).Count;
            CaptureFrom(car.transform.position + side * 7f + dir * 3f + Vector3.up * 3.5f, car.transform.position, "rw2_car_siege", 55f);
            CaptureFrom(car.transform.position + Vector3.up * 10f - dir * 3f, car.transform.position, "rw2_car_siege_top", 60f);
            Debug.Log($"[Test] car siege: {sieging} of {ring.Count} at the car, {striking} striking (brute blows {ring[5].CarBlows}); deepest overlap with the car {worst * 100f:0.0} cm; car condition {car.condition:0.00}");
            foreach (var z in ring) Debug.Log($"[Test] car siege: {z.DebugLine}");
            Assert.GreaterOrEqual(sieging, 4, "the zombies should take places round the car");
            Assert.GreaterOrEqual(striking, 3, "and beat on it");
            Assert.Less(worst, 0.1f, "no zombie should stand inside the car's body");
            // out of the car: the siege ends and they come for you
            car.Exit();
            yield return new WaitForSeconds(1.5f);
            int after = ring.FindAll(z => z.CurrentState == Zombie.State.ThumpVehicle).Count;
            Debug.Log($"[Test] car siege: after getting out, {after} still at the car, grabs {PlayerGrab.Grabs}");
            Assert.AreEqual(0, after, "once you are out of the car they come after you");
            foreach (var z in ring) if (z) z.Despawn();
        }

        // ------------------------------------------------------------------ helpers
        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        static Vector3 Ground(Vector3 at) => NavMesh.SamplePosition(at, out var h, 2f, NavMesh.AllAreas) ? h.position : at;

        /// <summary>
        /// A navmesh point between <paramref name="rMin"/> and <paramref name="rMax"/> m (flat) from c, as near the bearing as
        /// can be found; optionally with a full path back to c. The ground is sampled from the terrain and from above (roads,
        /// pavements on colliders) at several heights.
        /// </summary>
        static Vector3 Ring(Vector3 c, float rMin, float rMax, float bearing, bool path = false)
        {
            for (int k = 0; k < 144; k++)
            {
                float a = (bearing + (k % 2 == 0 ? 1 : -1) * (k / 2) * 2.5f) * Mathf.Deg2Rad;
                for (int step = 0; step < 4; step++)
                {
                    float r = Mathf.Lerp(rMin, rMax, (step + 0.5f) / 4f);
                    Vector3 at = c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r;
                    if (Physics.Raycast(at + Vector3.up * 200f, Vector3.down, out var gh, 400f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) at.y = gh.point.y;
                    else { var terr = WorldGround.TerrainAt(at); if (terr) at.y = terr.SampleHeight(at) + terr.transform.position.y; }
                    if (!NavMesh.SamplePosition(at, out var h, 4f, NavMesh.AllAreas)) continue;
                    float d = Flat(h.position, c);
                    if (d < rMin || d > rMax) continue;
                    if (path)
                    {
                        var np = new NavMeshPath();
                        if (!NavMesh.CalculatePath(h.position, c, NavMesh.AllAreas, np) || np.status != NavMeshPathStatus.PathComplete) continue;
                    }
                    return h.position;
                }
            }
            Assert.Fail($"no navmesh point {rMin}-{rMax} m out");
            return c;
        }

        /// <summary>
        /// Keeps a test's own zombies alone in the world: despawns every other live one (the dead stay where they lie),
        /// keeps the spawners off and the director quiet (no rush, no wave). Returns how many it removed.
        /// </summary>
        static void StopSpawners()
        {
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                s.enabled = false;
                s.StopAllCoroutines();
            }
        }

        static int Quiet(List<Zombie> keep)
        {
            StopSpawners();
            if (ZombieDirector.I) ZombieDirector.I.enabled = false;
            int n = 0;
            foreach (var z in Zombie.All.ToArray())
                if (z && !z.IsDead && !keep.Contains(z)) { z.Despawn(); n++; }
            return n;
        }

        GameObject Box(string name, Vector3 centre, Quaternion rot, Vector3 size, bool carve)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = Layers.Default;
            go.transform.SetPositionAndRotation(centre, rot);
            go.transform.localScale = size;
            if (carve)
            {
                var ob = go.AddComponent<NavMeshObstacle>();
                ob.shape = NavMeshObstacleShape.Box;
                ob.size = Vector3.one;
                ob.carving = true;
            }
            built.Add(go);
            return go;
        }

        /// <summary>A closed room round p (walls carve the navmesh), with a door in the wall facing dir. Returns the door.</summary>
        GameObject Room(Vector3 p, Vector3 dir, Vector3 side, float size, float height, out GameObject root)
        {
            root = null;
            var rot = Quaternion.LookRotation(dir);
            float h = size * 0.5f, doorW = 1.1f;
            // the walls reach 0.4 m below the player's feet, so a kerb or a slope under them can't leave a gap in the carve
            float wallH = height + 0.4f;
            Vector3 b = p + Vector3.up * (height * 0.5f - 0.2f);
            Box("RoomBack", b - dir * h, rot, new Vector3(size, wallH, 0.2f), true);
            Box("RoomLeft", b - side * h, rot, new Vector3(0.2f, wallH, size), true);
            Box("RoomRight", b + side * h, rot, new Vector3(0.2f, wallH, size), true);
            float seg = (size - doorW) * 0.5f;
            Box("RoomFrontL", b + dir * h - side * (doorW * 0.5f + seg * 0.5f), rot, new Vector3(seg, wallH, 0.2f), true);
            Box("RoomFrontR", b + dir * h + side * (doorW * 0.5f + seg * 0.5f), rot, new Vector3(seg, wallH, 0.2f), true);
            Box("RoomLintel", p + Vector3.up * (2.15f + (height - 2.15f) * 0.5f) + dir * h, rot, new Vector3(doorW, height - 2.15f, 0.2f), false);
            return Box("RoomDoor", p + Vector3.up * 1.06f + dir * h, rot, new Vector3(doorW - 0.04f, 2.1f, 0.08f), false);
        }

        /// <summary>A low wall all round p (a garden pen): it carves the navmesh, so the only way in is over it.</summary>
        void Pen(Vector3 p, Vector3 dir, Vector3 side, float size, float height)
        {
            var rot = Quaternion.LookRotation(dir);
            float h = size * 0.5f;
            Vector3 b = p + Vector3.up * height * 0.5f;
            Box("PenFront", b + dir * h, rot, new Vector3(size + 0.25f, height, 0.25f), true);
            Box("PenBack", b - dir * h, rot, new Vector3(size + 0.25f, height, 0.25f), true);
            Box("PenLeft", b - side * h, rot, new Vector3(0.25f, height, size + 0.25f), true);
            Box("PenRight", b + side * h, rot, new Vector3(0.25f, height, size + 0.25f), true);
        }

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
                    // room either side (a room or a pen round the player, a crowd closing in)
                    Vector3 sd = Vector3.Cross(Vector3.up, dir).normalized;
                    bool roomy = true;
                    foreach (var o in new[] { sd * 4f, -sd * 4f, -dir * 4f, sd * 4f + dir * 4f, -sd * 4f + dir * 4f })
                        if (!NavMesh.SamplePosition(ha.position + o, out var ho, 0.8f, NavMesh.AllAreas) || Mathf.Abs(ho.position.y - ha.position.y) > 0.6f) { roomy = false; break; }
                    if (!roomy) continue;
                    if (Physics.CheckBox(ha.position + Vector3.up * 1.4f, new Vector3(3f, 1.1f, 3f), Quaternion.LookRotation(dir), Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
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
