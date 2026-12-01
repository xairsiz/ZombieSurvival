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
    /// Rework 2, melee stream (WPN008, WPN009): melee weapons and fists in the real Morriston scene. Each test also takes
    /// the photos the work is judged on (Logs/Shots/melee_*.png). Separate from GameplayTests.
    /// </summary>
    public class MeleeTests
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

        // ------------------------------------------------------------------ the white smear (eighth playtest item 8)
        /// <summary>
        /// "Something like a light shows when I hit" (eighth playtest, frame 2:49.8: a white glow over half the screen on
        /// a machete swing). Swings into the air and into a zombie a step away, and on every frame measures how much of
        /// the screen see-through things nearer than 1.5 m cover (every live particle as the disc it draws, transparent
        /// meshes by their bounds), and how much of the picture turned near-white against the frame before the swing.
        /// </summary>
        [UnityTest, Timeout(900000)]          // 48 photos and a scan of every renderer per frame: past the 3-minute default
        public IEnumerator Melee_Swing_NoScreenCoveringEffect()
        {
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var stack = Give("machete");
            gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
            yield return new WaitForSeconds(0.8f);
            var cam = Camera.main;
            LargestParticle = 0f;
            // the world's own see-through meshes (merged grime and floor decals, glass) exist before any swing; their
            // merged bounds can enclose the camera, which the bounds measure reads as the whole view (integration,
            // 2026-12-01: "Dress_Grime covers 100%"). Only what appears during the swing counts as a swing effect.
            worldSeeThrough = new HashSet<Renderer>();
            foreach (var r0 in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (!(r0 is ParticleSystemRenderer)) worldSeeThrough.Add(r0);
            float worst = 0f, worstWhite = 0f;
            string worstWhat = "";

            IEnumerator Swing(string tag)
            {
                var refTex = Grab(cam);
                for (int i = 0; i < 16; i++)
                {
                    if (i == 0) gm.Weapons.StartSwing();
                    yield return new WaitForSeconds(0.035f);
                    var log = new List<string>();
                    float cover = TransparentCover(cam, 1.5f, log);
                    var tex = Grab(cam);
                    float white = WhiterThan(refTex, tex);
                    Save(tex, $"melee_smear_{tag}_{i:00}");
                    Object.Destroy(tex);
                    Debug.Log($"[Test] smear {tag} frame {i} (+{(i + 1) * 0.035f:0.000} s): see-through cover {cover:P1}, near-white {white:P1}; {string.Join("; ", log)}");
                    if (cover > worst) { worst = cover; worstWhat = $"{tag} frame {i}: {string.Join("; ", log)}"; }
                    worstWhite = Mathf.Max(worstWhite, white);
                }
                Object.Destroy(refTex);
                yield return new WaitForSeconds(0.5f);
            }

            gm.Player.LookAt(p + dir * 5f + Vector3.up * 1.5f);
            yield return Swing("air");
            var z = Zombie.Spawn(ZombieVariant.Walker, p + dir * 1.4f, Quaternion.LookRotation(-dir), null);
            AlwaysAnimate(z);
            yield return new WaitForSeconds(0.3f);
            for (int s = 0; s < 2 && !z.IsDead; s++)
            {
                gm.Player.LookAt(z.transform.position + Vector3.up * 1.45f);
                yield return Swing($"hit{s + 1}");
            }
            Debug.Log($"[Test] smear: worst see-through cover {worst:P1} ({worstWhat}); largest single particle {LargestParticle:P2}; worst near-white {worstWhite:P1}");
            // before the fix: 67% of the view, a pale blot over half the screen. Now no single puff may draw a blot,
            // and all see-through things together stay under the master plan's 5% (MEL3 acceptance)
            Assert.Less(LargestParticle, 0.01f, $"one particle covers {LargestParticle:P1} of the view during a swing");
            Assert.Less(worst, 0.05f, $"see-through effects cover {worst:P0} of the screen during a swing ({worstWhat})");
            Assert.Less(worstWhite, 0.02f, $"{worstWhite:P1} of the picture turned near-white during a swing");
        }

        // ------------------------------------------------------------------ the fists (eighth playtest item 9)
        /// <summary>
        /// "My right wrist bends crooked: make proper fists." Every fists clip (idle, walk, run,
        /// jab, cross, inspect) keeps both wrists straight: measured on every frame (30 a second) of the clips the game
        /// plays, from the arms' bind poses (the forearm a straight wrist gives, carried by the hand, against the real
        /// forearm), and the importer's own numbers agree. Photos of several frames of each clip.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Fists_WristsStraight_InEveryClip()
        {
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            gm.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.7f);
            var rig = gm.Weapons.Rigged;
            var mv = gm.Weapons.MeleeArms;
            Assert.IsNotNull(rig, "the fists should be the gloved arms");
            Assert.IsNotNull(mv, "the fists should carry their inspect and hit-stop (MeleeViewModel)");
            var animator = rig.animator;
            var clips = animator.runtimeAnimatorController.animationClips;
            var names = new HashSet<string>();
            foreach (var c in clips) names.Add(c.name);
            foreach (var want in new[] { "Idle", "Walk", "Run", "PunchL", "PunchR", "Inspect" })
                Assert.IsTrue(names.Contains(want), $"the fists should have a {want} clip (have {string.Join(", ", names)})");
            for (int i = 0; i < mv.clipNames.Length; i++)
                Debug.Log($"[Test] fists importer: {mv.clipNames[i]} worst wrist R {mv.wristR[i]:0.0} L {mv.wristL[i]:0.0} deg");

            // measured here again, on the instance the game plays, every frame of every clip
            animator.enabled = false;
            var rigGo = animator.gameObject;
            float worst = 0f;
            string worstAt = "";
            foreach (var clip in clips)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt(clip.length * 30f));
                float cw = 0f;
                for (int i = 0; i <= n; i++)
                {
                    clip.SampleAnimation(rigGo, clip.length * i / n);
                    foreach (var side in new[] { "R", "L" })
                    {
                        float b = WristBend(rigGo.transform, side);
                        cw = Mathf.Max(cw, b);
                        if (b > worst) { worst = b; worstAt = $"{clip.name} frame {i} ({side})"; }
                    }
                }
                Debug.Log($"[Test] fists {clip.name}: {n + 1} frames, worst wrist bend {cw:0.0} deg");
            }
            Debug.Log($"[Test] fists: worst wrist bend over every clip {worst:0.0} deg at {worstAt}");
            Assert.Less(worst, 6f, $"a fist's wrist bends {worst:0.0} deg ({worstAt}); a straight wrist keeps the knuckles in line with the forearm");

            // photos: several frames of each clip as the game shows them
            foreach (var clip in clips)
                for (int k = 0; k < 4; k++)
                {
                    float t = clip.length * k / 3f;
                    clip.SampleAnimation(rigGo, Mathf.Min(t, clip.length - 0.001f));
                    yield return null;
                    clip.SampleAnimation(rigGo, Mathf.Min(t, clip.length - 0.001f));
                    Capture($"melee_fists_{clip.name}_{k}");
                }
            animator.enabled = true;

            // the inspect plays from R and goes back to the guard
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(mv.Inspect(), "the fists should inspect");
            yield return new WaitForSeconds(mv.inspectLength * 0.4f);
            Capture("melee_fists_inspect_live");
            Assert.IsTrue(mv.Inspecting, "the inspect should be playing");
        }

        /// <summary>
        /// Phase 2 (research: light punches alternate and reset; hit-stop by weapon): left jab, right
        /// cross, left jab while the button is kept up; after a pause the combo starts with the jab again. A punch that
        /// lands freezes the arms (hit-stop) and the zombie takes the damage.
        /// </summary>
        // the first test of a run also loads the scene: in rework 3's filtered run (mtests10, memory-gated with two
        // other Unity jobs) that load alone took about 160 s, and this test, first by name, ran past the 180 s
        // default before it logged a single punch
        [UnityTest, Timeout(600000)]
        public IEnumerator Fists_Combo_Alternates_Resets_AndHitStops()
        {
            var p = Lane(4f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            gm.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.6f);
            var rig = gm.Weapons.Rigged;
            var mv = gm.Weapons.MeleeArms;
            var fists = gm.database.Get("fists") as WeaponDefinition;
            var seen = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                gm.Weapons.StartSwing();
                yield return null;
                seen.Add(rig.State);
                yield return new WaitForSeconds(fists.swingTime + 0.02f);
            }
            yield return new WaitForSeconds(1.0f);
            gm.Weapons.StartSwing();
            yield return null;
            seen.Add(rig.State);
            Debug.Log($"[Test] fists combo: {string.Join(", ", seen)}");
            CollectionAssert.AreEqual(new[] { "PunchL", "PunchR", "PunchL", "PunchL" }, seen, "jab, cross, jab, then after a pause the jab again");
            yield return new WaitForSeconds(0.8f);

            var z = Zombie.Spawn(ZombieVariant.Walker, p + dir * 1.3f, Quaternion.LookRotation(-dir), null);
            AlwaysAnimate(z);
            yield return new WaitForSeconds(0.3f);
            int stopsBefore = mv.HitStops;
            float hp = z.health;
            // keep the aim on the zombie's head through the whole punch, so both punches are headshots. A punch is a
            // headshot (x1.5) when the head's centre sits within 14 degrees of the aim (WeaponHandler.MeleeTargets). The
            // zombie is alive: it walks in and lunges while the punch winds up, its head coming to 0.4 m. With the aim
            // fixed where it stood, either punch was a headshot at random (jab 6 or 9, hook 12 or 18, the ratio 1.33-3.0;
            // integration, 2026-12-01), and even an aim kept on its hips met the lunging head 11-13 degrees off the aim
            // (WeaponHandler.LastMeleeReport). The head is the one spot a tracked aim pins. The test compares the
            // punches, not where they land.
            gm.Player.LookAt(HeadOf(z));
            gm.Weapons.StartSwing();
            yield return TrackHead(z, fists.swingTime + 0.1f);
            float light = hp - z.health;
            Debug.Log($"[Test] fists hit: {light:0.0} damage, hit-stops {mv.HitStops - stopsBefore}; at the blow: {gm.Weapons.LastMeleeReport}after: {PunchReport(z)}");
            Assert.Greater(light, 0f, "the punch should land");
            Assert.Greater(mv.HitStops, stopsBefore, "a punch that lands should freeze the arms for a moment");

            // the heavy punch (MEL7, RC27): the right hook on the right mouse button, twice the light damage, its own clip
            Assert.IsTrue(mv.HasHook, "the fists should have the right hook");
            yield return new WaitForSeconds(1.0f);
            // a fresh zombie in the same state as the jab's (the jab leaves this one flinching and aware), so the hook
            // meets the same target the jab did
            var zPos = z.transform.position;
            Object.Destroy(z.gameObject);
            z = Zombie.Spawn(ZombieVariant.Walker, zPos, Quaternion.LookRotation(-dir), null);
            AlwaysAnimate(z);
            yield return new WaitForSeconds(0.3f);
            gm.Player.LookAt(HeadOf(z));
            int hooks = mv.Hooks;
            float stamina = gm.Stats.stamina, hp2 = z.health;
            gm.Weapons.StartSwing(true);
            yield return null;
            Assert.AreEqual(hooks + 1, mv.Hooks, "the heavy punch should play the hook clip");
            Assert.IsTrue(gm.Weapons.HeavySwing, "the swing should be the heavy one");
            Capture("melee_fists_hook_live_0");
            yield return TrackHead(z, mv.hookHit * 0.8f);
            Capture("melee_fists_hook_live_1");
            yield return TrackHead(z, mv.hookLength);
            float heavy = hp2 - z.health;
            Debug.Log($"[Test] fists hook: {heavy:0.0} damage against {light:0.0} for the jab ({heavy / Mathf.Max(0.01f, light):0.00} x); stamina {stamina:0.0} before; clip {mv.hookLength:0.00} s, blow at {mv.hookHit:0.00} s; at the blow: {gm.Weapons.LastMeleeReport}after: {PunchReport(z)}");
            Assert.That(heavy / Mathf.Max(0.01f, light), Is.InRange(1.6f, 2.4f), "the hook should hit about twice as hard as a jab");
            gm.Weapons.StartSwing();
            yield return null;
            Assert.AreEqual("PunchL", rig.State, "after the hook the next light punch is the jab");
        }

        // ------------------------------------------------------------------ idle framing (rework 3b, tenth playtest)
        /// <summary>
        /// Tenth playtest: "the melee weapons stand too high, half the model is off screen" and "with empty hands it
        /// looks like holding a gun: make a natural boxing guard". The picture, measured over 2 s of each idle:
        /// every melee weapon's drawn mesh at least 95% inside the screen with a 5% margin at the top, none of it
        /// over the crosshair box (the central 20% of the screen), and the empty hands in the lower 45% of the
        /// screen, clear of the crosshair box. Photos of each.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Melee_IdleFraming_WholeWeaponOnScreen_CrosshairClear()
        {
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var cam = Camera.main;
            bool InBox(Vector3 v) => v.z > 0f && v.x > 0.4f && v.x < 0.6f && v.y > 0.4f && v.y < 0.6f;
            var fails = new List<string>();
            foreach (var id in new[] { "machete", "crowbar", "wrench", "baseball_bat" })
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                yield return new WaitForSeconds(0.8f);
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id} should be held by the gloved arms");
                // the weapon is the rig's plain (not skinned) mesh in the fist
                var weapon = new List<(Transform t, Vector3[] v)>();
                foreach (var mf in rig.GetComponentsInChildren<MeshFilter>())
                {
                    var r = mf.GetComponent<MeshRenderer>();
                    if (!mf.sharedMesh || !r || !r.enabled || !mf.gameObject.activeInHierarchy) continue;
                    weapon.Add((mf.transform, mf.sharedMesh.vertices));
                }
                Assert.Greater(weapon.Count, 0, $"{id}: the weapon's mesh should be in the viewmodel");
                var mvw = gm.Weapons.MeleeArms;
                int all = 0, inside = 0, boxed = 0;
                float top = 0f, topX = 0.5f;
                Vector3 hand = Vector3.zero;
                for (float t = 0f; t < 2f; t += 0.25f)
                {
                    // the weapon from the right hand up (blade or head): the handle's end below the fist is cut by the
                    // screen's bottom edge as in any first-person hold, and the complaint was the top half off screen
                    // the fist as seen: its middle knuckle (the rig's Hand_R bone projected far off the visible fist, at x 1.58)
                    hand = mvw && mvw.knuckleR ? cam.WorldToViewportPoint(mvw.knuckleR.position) : Vector3.zero;
                    float handY = hand.y;
                    foreach (var (tr, verts) in weapon)
                        for (int i = 0; i < verts.Length; i += 3)
                        {
                            var v = cam.WorldToViewportPoint(tr.TransformPoint(verts[i]));
                            if (InBox(v)) boxed++;
                            if (v.y < handY) continue;
                            all++;
                            // the owner's complaint was the top half cut off: the part above the hand must stay inside
                            // the sides and under the 5% top margin (the hand itself may sit at the bottom edge)
                            if (v.z > 0f && v.x >= 0f && v.x <= 1f && v.y <= 0.95f) inside++;
                            if (v.z > 0f && v.y > top) { top = v.y; topX = v.x; }
                        }
                    yield return new WaitForSeconds(0.25f);
                }
                float share = all > 0 ? inside / (float)all : 0f;
                Capture($"frame_{id}_idle");
                Debug.Log($"[Test] framing {id}: {share:P1} of the weapon above the hand inside the screen with a 5% top margin, highest point at viewport y {top:0.00}, {boxed} samples over the crosshair box");
                if (share < 0.95f) fails.Add($"{id}: only {share:P0} of the weapon above the hand inside the sides and the top margin (top at {top:0.00})");
                if (boxed > 0) fails.Add($"{id}: the weapon crosses the crosshair box ({boxed} samples)");
                // the lean on screen, hand to the top, from vertical (+ = towards the upper left): the tenth playtest
                // showed the weapons standing upright. One-handed weapons lean 25-60 degrees to the upper left; the bat
                // is held up by the right shoulder (a batter's stance), but never upright either.
                float lean = Mathf.Atan2((hand.x - topX) * cam.aspect, Mathf.Max(1e-4f, top - hand.y)) * Mathf.Rad2Deg;
                Debug.Log($"[Test] framing {id}: leans {lean:0} deg from vertical (+ upper left), hand at viewport ({hand.x:0.00}, {hand.y:0.00}), top at ({topX:0.00}, {top:0.00})");
                if (id == "baseball_bat" ? Mathf.Abs(lean) < 10f : lean < 25f || lean > 60f)
                    fails.Add($"{id}: leans {lean:0} deg from vertical (wanted {(id == "baseball_bat" ? "at least 10 either way" : "25-60 to the upper left")})");
            }
            // the empty hands: a guard low on the screen, the crosshair clear
            gm.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.8f);
            var mv = gm.Weapons.MeleeArms;
            Assert.IsNotNull(mv, "the fists should carry the melee arms' extras");
            float hiFist = 0f;
            int fistBoxed = 0;
            for (float t = 0f; t < 2f; t += 0.25f)
            {
                foreach (var b in new[] { mv.knuckleR, mv.knuckleL, mv.handR, mv.handL })
                {
                    if (!b) continue;
                    var v = cam.WorldToViewportPoint(b.position);
                    hiFist = Mathf.Max(hiFist, v.y);
                    if (InBox(v)) fistBoxed++;
                }
                yield return new WaitForSeconds(0.25f);
            }
            Capture("frame_fists_idle");
            Debug.Log($"[Test] framing fists: the highest knuckle or hand at viewport y {hiFist:0.00} (limit 0.45), {fistBoxed} samples over the crosshair box");
            if (hiFist > 0.45f) fails.Add($"fists: a fist rises to viewport y {hiFist:0.00} (the guard stays in the lower 45%)");
            if (fistBoxed > 0) fails.Add($"fists: a fist crosses the crosshair box ({fistBoxed} samples)");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        // ------------------------------------------------------------------ both arms on melee weapons (item 8)
        /// <summary>
        /// "With melee weapons you still haven't raised the left arm." Every melee weapon: the left fist is on screen
        /// all through the idle (sampled over 2 s), no arm is folded away, the textured model is in the right fist,
        /// and a swing plays the rig's own clip (both arms animated) instead of turning the whole rig. Photos of the
        /// idle and of several frames of each swing.
        /// </summary>
        [UnityTest, Timeout(900000)]          // five weapons, 13 photos each
        public IEnumerator Melee_BothArms_LeftHandOnScreen()
        {
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var cam = Camera.main;
            // (the torch left this list in rework 3: it is a tool you carry now, PLR004)
            foreach (var id in new[] { "machete", "crowbar", "wrench", "baseball_bat" })
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                yield return new WaitForSeconds(0.8f);
                var rig = gm.Weapons.Rigged;
                var mv = gm.Weapons.MeleeArms;
                Assert.IsNotNull(rig, $"{id} should be held by the gloved arms");
                Assert.IsNotNull(mv, $"{id} should carry the melee arms' extras");
                Assert.AreEqual(0, rig.foldAway.Length, $"{id}: no arm should be folded away any more");
                Assert.Greater(rig.punchRLength, 0f, $"{id}: the forehand clip should be there");
                Assert.Greater(rig.punchLLength, 0f, $"{id}: the backhand clip should be there");
                float minX = 1f, maxX = 0f, minY = 1f, maxY = 0f;
                for (float t = 0f; t < 2f; t += 0.1f)
                {
                    Vector3 v = cam.WorldToViewportPoint(mv.knuckleL.position);
                    Assert.Greater(v.z, 0.05f, $"{id}: the left fist should be in front of the eye");
                    minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
                    yield return new WaitForSeconds(0.1f);
                }
                Debug.Log($"[Test] melee {id}: left fist over the idle at viewport x {minX:0.00}-{maxX:0.00}, y {minY:0.00}-{maxY:0.00}; right wrist {rig.wristBend:0.0} deg (limit {rig.wristLimit:0}); clips: {string.Join(", ", mv.clipNames)}");
                Assert.That(minX, Is.GreaterThan(0.02f), $"{id}: the left fist should stay on screen in the idle");
                Assert.That(maxX, Is.LessThan(0.98f), $"{id}: the left fist should stay on screen in the idle");
                Assert.That(minY, Is.GreaterThan(0.02f), $"{id}: the left fist should stay on screen in the idle");
                Assert.That(maxY, Is.LessThan(0.98f), $"{id}: the left fist should stay on screen in the idle");
                Capture($"melee_{id}_idle");
                // the swing clips frame by frame (Blender's frame numbers, 30 a second), to judge against the review renders
                if (id == "machete" || id == "baseball_bat")
                {
                    var anim = rig.animator;
                    anim.enabled = false;
                    foreach (var clip in anim.runtimeAnimatorController.animationClips)
                    {
                        if (!clip.name.StartsWith("Punch")) continue;
                        foreach (int f in new[] { 1, 5, 7, 8, 9, 10, 12, 16 })
                        {
                            float at = Mathf.Min((f - 1) / 30f, clip.length);
                            clip.SampleAnimation(anim.gameObject, at);
                            yield return null;
                            clip.SampleAnimation(anim.gameObject, at);
                            Capture($"melee_{id}_{clip.name}_f{f:00}");
                        }
                    }
                    anim.enabled = true;
                    yield return new WaitForSeconds(0.3f);
                }
                for (int s = 0; s < 2; s++)
                {
                    int before = rig.Punches;
                    gm.Weapons.StartSwing();
                    yield return null;
                    Assert.AreEqual(before + 1, rig.Punches, $"{id}: a swing should play the rig's swing clip");
                    float len = stack.Weapon.swingTime;
                    for (int k = 0; k < 6; k++)
                    {
                        yield return new WaitForSeconds(len / 7f);
                        Capture($"melee_{id}_swing{s + 1}_{k}");
                    }
                    yield return new WaitForSeconds(0.5f);
                }
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
                yield return null;
            }
        }

        // ------------------------------------------------------------------ the grip (ninth playtest item 4)
        /// <summary>
        /// "The baseball bat is not held in the hand, it sits in front of the fingers; the same for every melee weapon"
        /// (ninth playtest, v3 0:42-1:15: the machete's handle passes in front of the closed right fist). Every melee
        /// weapon, in the idle and at the middle and the moment of impact of both swings: the handle's axis (the held
        /// model's up through its grip point) runs through the hand between the palm and the fingers. Each finger goes
        /// round the handle from its knuckle to its tip (the angle it sweeps round the axis), none of its joints lies
        /// inside the handle, and its tip ends on the handle. Measured on the bones the game draws, in the weapon's own
        /// metric space. Rework 2's hand (a fixed 80-degree fist on the pistol grip's axis) swept 40-50 degrees with
        /// its middle joints 0.5-3 cm from the axis: the fingers curled through the handle.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Melee_Grip_HandleThroughPalm_FingersWrapped()
        {
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            var fails = new List<string>();
            foreach (var id in new[] { "machete", "crowbar", "wrench", "baseball_bat" })
            {
                var stack = Give(id);
                gm.Weapons.Equip(gm.Inventory.IndexOf(stack));
                yield return new WaitForSeconds(0.6f);
                var rig = gm.Weapons.Rigged;
                Assert.IsNotNull(rig, $"{id} should be held by the gloved arms");
                var anim = rig.animator;
                var root = anim.transform;
                var held = FindDeep(root, "Held");
                Assert.IsNotNull(held, $"{id}: no held weapon under the hand");
                float r = HandleRadius(held, out string rNote);
                var clips = new Dictionary<string, AnimationClip>();
                foreach (var c in anim.runtimeAnimatorController.animationClips) clips[c.name] = c;
                var samples = new List<(string label, string clip, float t)> { ("idle", "Idle", 0.5f) };
                foreach (var (clip, hit) in new[] { ("PunchR", rig.punchRHit), ("PunchL", rig.punchLHit) })
                    if (clips.ContainsKey(clip)) { samples.Add(($"{clip}_mid", clip, hit * 0.5f)); samples.Add(($"{clip}_impact", clip, hit)); }
                anim.enabled = false;
                bool twoHanded = false;
                foreach (var (label, clipName, t) in samples)
                {
                    var clip = clips[clipName];
                    clip.SampleAnimation(anim.gameObject, t);
                    yield return null;
                    clip.SampleAnimation(anim.gameObject, t);
                    foreach (var side in new[] { "R", "L" })
                    {
                        var g = MeasureGrip(root, held, r, side);
                        // the left hand counts when it is on the handle (the bat's two-handed hold); a guarding fist is not
                        if (side == "L") { if (g.knuckleOff > 0.06f) continue; twoHanded = true; }
                        Debug.Log($"[Test] grip {id} {label} {side} (handle radius {r * 100f:0.00} cm, {rNote}): {g.report}");
                        foreach (var f in g.fingers)
                        {
                            if (f.sweep < 120f) fails.Add($"{id} {label} {side} {f.name}: goes {f.sweep:0} deg round the handle (needs 120: it should wrap it)");
                            if (f.nearest < 0.005f) fails.Add($"{id} {label} {side} {f.name}: a joint {f.nearest * 100f:0.0} cm off the handle's surface (inside the handle or the glove through it)");
                            if (f.tip > 0.025f) fails.Add($"{id} {label} {side} {f.name}: the tip ends {f.tip * 100f:0.0} cm off the handle (should close on it)");
                        }
                        // the thumb closes over the handle: its tip on the handle, its bones outside it
                        if (g.thumbTip > 0.025f || g.thumbNearest < 0.0f) fails.Add($"{id} {label} {side} thumb: its tip {g.thumbTip * 100f:0.0} cm off the handle, its joints >= {g.thumbNearest * 100f:0.0} cm (should close over it, outside it)");
                    }
                    Capture($"grip_{id}_{label}");
                }
                if (id == "baseball_bat" && !twoHanded) Debug.LogWarning("[Test] grip: the bat is held one-handed (the left hand is not on the handle)");
                anim.enabled = true;
                gm.Weapons.Equip(-1);
                gm.Inventory.Remove(stack.def, 1);
                yield return null;
            }
            Assert.IsEmpty(fails, "the fingers should wrap every handle:\n" + string.Join("\n", fails));
        }

        struct FingerGrip { public string name; public float sweep, nearest, tip; }
        struct GripMeasure { public List<FingerGrip> fingers; public float knuckleOff, thumbTip, thumbNearest; public string report; }
        static readonly string[] FingerNames = { "index", "middle", "ring", "little" };
        static readonly int[][] FingerBones = { new[] { 5, 6, 7 }, new[] { 9, 10, 11 }, new[] { 13, 14, 15 }, new[] { 17, 18, 19 } };

        /// <summary>One hand round the held handle, in the weapon's own space (its up is the handle): for each finger,
        /// the angle its knuckle, middle and end joints and tip sweep round the axis, the nearest of its middle and end
        /// joints and tip to the handle's surface (a finger's bones run a centimetre or more inside its glove), and its
        /// tip's distance from the surface.</summary>
        static GripMeasure MeasureGrip(Transform root, Transform held, float r, string side)
        {
            Vector3 L(Vector3 w) => held.InverseTransformPoint(w);
            Vector3 Rad(Vector3 q) => new Vector3(q.x, 0f, q.z);
            var m = new GripMeasure { fingers = new List<FingerGrip>() };
            var sb = new System.Text.StringBuilder();
            var k5 = L(FingerBone(root, side, 5).position);
            var k17 = L(FingerBone(root, side, 17).position);
            m.knuckleOff = Mathf.Min(Rad(k5).magnitude, Rad(k17).magnitude) - r;
            for (int i = 0; i < 4; i++)
            {
                var b = FingerBones[i];
                var pts = new[] { L(FingerBone(root, side, b[0]).position), L(FingerBone(root, side, b[1]).position), L(FingerBone(root, side, b[2]).position), L(FingerTip(root, side, b[2])) };
                float sweep = 0f;
                for (int k = 1; k < pts.Length; k++) sweep += Vector3.SignedAngle(Rad(pts[k - 1]), Rad(pts[k]), Vector3.up);
                float nearest = 9f;
                for (int k = 1; k < pts.Length; k++) nearest = Mathf.Min(nearest, Rad(pts[k]).magnitude - r);
                float tip = Rad(pts[3]).magnitude - r;
                m.fingers.Add(new FingerGrip { name = FingerNames[i], sweep = Mathf.Abs(sweep), nearest = nearest, tip = tip });
                sb.Append($"{FingerNames[i]} sweeps {Mathf.Abs(sweep):0} deg, joints >= {nearest * 100f:0.0} cm off the handle, tip {tip * 100f:0.0} cm; ");
            }
            var th = new[] { L(FingerBone(root, side, 21).position), L(FingerBone(root, side, 22).position), L(FingerTip(root, side, 22)) };
            m.thumbTip = Rad(th[2]).magnitude - r;
            m.thumbNearest = Mathf.Min(Rad(th[0]).magnitude, Mathf.Min(Rad(th[1]).magnitude, Rad(th[2]).magnitude)) - r;
            sb.Append($"thumb tip {m.thumbTip * 100f:0.0} cm off the handle, its joints >= {m.thumbNearest * 100f:0.0} cm");
            m.report = sb.ToString();
            return m;
        }

        static Transform FingerBone(Transform root, string side, int n)
        {
            var t = FindDeep(root, $"Bone_{side}.{n:000}");
            Assert.IsNotNull(t, $"the arms should have Bone_{side}.{n:000}");
            return t;
        }

        /// <summary>A finger's tip: its end bone's leaf (Bone_x.007_end) or, without one, the end bone carried on 3.5 cm.</summary>
        static Vector3 FingerTip(Transform root, string side, int n)
        {
            var e = FindDeep(root, $"Bone_{side}.{n:000}_end");
            if (e) return e.position;
            var a = FingerBone(root, side, n - 1).position;
            var b = FingerBone(root, side, n).position;
            return b + (b - a).normalized * 0.035f;
        }

        /// <summary>The held handle's radius at the grip, in its own space: the median distance of its mesh's vertices
        /// within 3 cm of the grip point from its axis (1.4 cm when the mesh can't be read).</summary>
        static float HandleRadius(Transform held, out string note)
        {
            var ds = new List<float>();
            foreach (var mf in held.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                foreach (var v in mesh.vertices)
                {
                    var q = held.InverseTransformPoint(mf.transform.TransformPoint(v));
                    if (Mathf.Abs(q.y) < 0.03f) ds.Add(new Vector2(q.x, q.z).magnitude);
                }
            }
            if (ds.Count < 8) { note = "mesh not readable, 1.4 cm assumed"; return 0.014f; }
            ds.Sort();
            note = $"measured from {ds.Count} vertices";
            return ds[ds.Count / 2];
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var f = FindDeep(c, n); if (f) return f; }
            return null;
        }

        // ------------------------------------------------------------------ the fists' fingers (ninth playtest item 2)
        /// <summary>
        /// "The hands look as if they have no fingers; the fingers sit too far in" (ninth playtest, v1 3:00-3:42: the fists
        /// read as mitts). A fist is right when its knuckles form the front and each finger shows its segments: the
        /// bends between its bone lines (knuckle, middle and end joints) add up to a real fist's 250-270 degrees, not
        /// past 285 (the finger folding into the palm) nor under 225 (a claw), the end joint under 80, and the thumb's
        /// end segment lies across the index and middle fingers' middle segments. Measured on both fists in the guard,
        /// the jab's and the cross's blow, on the bones the game draws. Rework 2's fist read 105-122 / 109-140 / 89-105
        /// (303-354 in all) and left the thumb off to the side (its end 4.3-5.6 cm from those segments).
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Fists_FingersCurled_ThumbAcross()
        {
            var p = Lane(6f, out var dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            gm.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.7f);
            var rig = gm.Weapons.Rigged;
            Assert.IsNotNull(rig, "the fists should be the gloved arms");
            var anim = rig.animator;
            var root = anim.transform;
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var c in anim.runtimeAnimatorController.animationClips) clips[c.name] = c;
            var fails = new List<string>();
            anim.enabled = false;
            foreach (var (label, clipName, t) in new[] { ("guard", "Idle", 0.5f), ("jab", "PunchL", rig.punchLHit), ("cross", "PunchR", rig.punchRHit) })
            {
                var clip = clips[clipName];
                clip.SampleAnimation(anim.gameObject, t);
                yield return null;
                clip.SampleAnimation(anim.gameObject, t);
                foreach (var side in new[] { "R", "L" })
                {
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < 4; i++)
                    {
                        var b = FingerBones[i];
                        Vector3 meta = FingerBone(root, side, b[0] - 1).position, k = FingerBone(root, side, b[0]).position;
                        Vector3 pip = FingerBone(root, side, b[1]).position, dip = FingerBone(root, side, b[2]).position, tip = FingerTip(root, side, b[2]);
                        float mcp = Vector3.Angle(k - meta, pip - k), pipA = Vector3.Angle(pip - k, dip - pip), dipA = Vector3.Angle(dip - pip, tip - dip);
                        float curl = mcp + pipA + dipA;
                        sb.Append($"{FingerNames[i]} {mcp:0}/{pipA:0}/{dipA:0} (curl {curl:0}); ");
                        // a real fist bends its knuckle about 90 degrees, its middle joint about 100-110 and its end
                        // joint about 60-70: 250-270 in all. Past 285 the finger folds into the palm (rework 2: 303-354)
                        if (curl > 285f) fails.Add($"{label} {side} {FingerNames[i]}: curled {curl:0} deg in all (a fist's is 250-270; past 285 the finger folds into the palm)");
                        if (curl < 225f) fails.Add($"{label} {side} {FingerNames[i]}: curled only {curl:0} deg (an open claw, not a fist)");
                        if (dipA > 80f) fails.Add($"{label} {side} {FingerNames[i]}: end joint bent {dipA:0} deg (past 80 the pad folds into the palm)");
                    }
                    Vector3 t0 = FingerBone(root, side, 22).position, t1 = FingerTip(root, side, 22);
                    float toIndex = SegSeg(t0, t1, FingerBone(root, side, 6).position, FingerBone(root, side, 7).position);
                    float toMiddle = SegSeg(t0, t1, FingerBone(root, side, 10).position, FingerBone(root, side, 11).position);
                    Debug.Log($"[Test] fist {label} {side}: knuckle/middle/end joints {sb}thumb's end {toIndex * 100f:0.0} cm from the index's middle segment, {toMiddle * 100f:0.0} from the middle finger's");
                    if (Mathf.Min(toIndex, toMiddle) > 0.03f) fails.Add($"{label} {side}: the thumb's end is {Mathf.Min(toIndex, toMiddle) * 100f:0.0} cm from the index and middle fingers (it should lie across them, within 3 cm bone to bone)");
                }
                Capture($"fists_fingers_{label}");
            }
            anim.enabled = true;
            Assert.IsEmpty(fails, "the fist should be anatomical:\n" + string.Join("\n", fails));
        }

        /// <summary>The least distance between two segments (sampled along the first).</summary>
        static float SegSeg(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float best = 9f;
            for (int i = 0; i <= 8; i++)
            {
                var q = Vector3.Lerp(a, b, i / 8f);
                var cd = d - c;
                float s = Mathf.Clamp01(Vector3.Dot(q - c, cd) / Mathf.Max(1e-9f, cd.sqrMagnitude));
                best = Mathf.Min(best, Vector3.Distance(q, c + cd * s));
            }
            return best;
        }

        /// <summary>The wrist's bend from straight, degrees: the bind pose's forearm carried by the hand against the
        /// posed forearm (as the importer measures it), on the rig under root.</summary>
        static float WristBend(Transform root, string side)
        {
            Transform Find(Transform t, string n) { if (t.name == n) return t; foreach (Transform c in t) { var f = Find(c, n); if (f) return f; } return null; }
            var hand = Find(root, $"Hand_{side}");
            var fore = Find(root, $"Forearm_{side}");
            SkinnedMeshRenderer arms = null;
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (System.Array.IndexOf(s.bones, hand) >= 0) { arms = s; break; }
            Assert.IsTrue(hand && fore && arms, $"the rig should have Hand_{side}, Forearm_{side} and the arms mesh");
            int ih = System.Array.IndexOf(arms.bones, hand), ifo = System.Array.IndexOf(arms.bones, fore);
            var bp = arms.sharedMesh.bindposes;
            Vector3 handBind = bp[ih].inverse.GetColumn(3), foreBind = bp[ifo].inverse.GetColumn(3);
            Vector3 nLocal = bp[ih].MultiplyVector((handBind - foreBind).normalized).normalized;
            return Vector3.Angle(hand.position - fore.position, hand.rotation * nLocal);
        }

        // ------------------------------------------------------------------ helpers
        /// <summary>
        /// How much of the view see-through things nearer than <paramref name="near"/> metres cover (0..1, summed and
        /// capped): every live particle as the disc it draws (its renderer's on-screen size limit applied), and every
        /// transparent mesh renderer by its bounds' screen rectangle. The things found go to <paramref name="log"/>.
        /// </summary>
        /// <summary>The biggest share of the view one particle has drawn (since the test reset it).</summary>
        static float LargestParticle;
        static HashSet<Renderer> worldSeeThrough;

        static float TransparentCover(Camera cam, float near, List<string> log)
        {
            float total = 0f;
            var ct = cam.transform;
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = cam.aspect;
            var buf = new ParticleSystem.Particle[1024];
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                if (!pr || !pr.enabled || ps.particleCount == 0) continue;
                int n = ps.GetParticles(buf);
                float sum = 0f; int close = 0;
                bool world = ps.main.simulationSpace == ParticleSystemSimulationSpace.World;
                for (int i = 0; i < n; i++)
                {
                    Vector3 pos = world ? buf[i].position : ps.transform.TransformPoint(buf[i].position);
                    float d = Vector3.Dot(pos - ct.position, ct.forward);
                    if (d < 0.01f || d > near) continue;
                    Vector3 vp = cam.WorldToViewportPoint(pos);
                    if (vp.x < -0.2f || vp.x > 1.2f || vp.y < -0.2f || vp.y > 1.2f) continue;
                    // diameter as a share of the view's height, clamped as the renderer clamps it
                    float h = Mathf.Min(buf[i].GetCurrentSize(ps) / (2f * d * tanV), pr.maxParticleSize);
                    float a = buf[i].GetCurrentColor(ps).a / 255f;
                    float one = Mathf.PI * 0.25f * h * h / aspect * a;
                    sum += one;
                    LargestParticle = Mathf.Max(LargestParticle, one);
                    close++;
                }
                if (close > 0) { log.Add($"{ps.name} ({(pr.sharedMaterial ? pr.sharedMaterial.name : "-")}):{close} particles nearer than {near} m cover {sum:P1}"); total += sum; }
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer || !r.enabled || !r.isVisible && !Application.isBatchMode) continue;
                if (worldSeeThrough != null && worldSeeThrough.Contains(r)) continue;   // world dressing, not a swing effect
                var m = r.sharedMaterial;
                if (!m || m.renderQueue < 2501) continue;
                var b = r.bounds;
                // only what is near the eye (the first version counted far decals and lamp glows whose bounds lay
                // behind the camera as covering the whole view)
                if (b.SqrDistance(ct.position) > near * near) continue;
                if (Vector3.Dot(b.ClosestPoint(ct.position + ct.forward * near) - ct.position, ct.forward) < 0.01f) continue;
                Vector2 lo = new Vector2(1e9f, 1e9f), hi = -lo;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 vp = cam.WorldToViewportPoint(corner);
                    if (vp.z < 0.01f) { lo = Vector2.zero; hi = Vector2.one; break; }
                    lo = Vector2.Min(lo, vp); hi = Vector2.Max(hi, vp);
                }
                float area = Mathf.Max(0f, Mathf.Min(1f, hi.x) - Mathf.Max(0f, lo.x)) * Mathf.Max(0f, Mathf.Min(1f, hi.y) - Mathf.Max(0f, lo.y));
                if (area > 0.001f) { log.Add($"{r.name} ({m.name}, queue {m.renderQueue}) covers {area:P1}"); total += area; }
            }
            return Mathf.Min(1f, total);
        }

        /// <summary>The share of pixels that turned near-white (bright and grey) against the reference frame.</summary>
        static float WhiterThan(Texture2D before, Texture2D after)
        {
            var a = before.GetPixels32();
            var b = after.GetPixels32();
            int n = 0;
            for (int i = 0; i < b.Length; i += 3)
            {
                var c = b[i];
                int mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                int l0 = (a[i].r + a[i].g + a[i].b) / 3, l1 = (c.r + c.g + c.b) / 3;
                if (mx > 215 && mx - mn < 30 && l1 - l0 > 50) n++;
            }
            return n / (b.Length / 3f);
        }

        static Texture2D Grab(Camera cam)
        {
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
            Object.Destroy(rt);
            return tex;
        }

        static void Save(Texture2D tex, string name)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        }

        static void Capture(string name)
        {
            var tex = Grab(Camera.main);
            Save(tex, name);
            Object.Destroy(tex);
        }

        /// <summary>The centre of a zombie's head hit zone (the point the melee headshot cone is measured to).</summary>
        static Vector3 HeadOf(Zombie z)
        {
            foreach (var hz in z.GetComponentsInChildren<HitZone>())
            {
                if (!hz.isHead) continue;
                var c = hz.GetComponent<Collider>();
                if (c) return c.bounds.center;
            }
            return z.transform.position + Vector3.up * 1.55f;
        }

        /// <summary>Keeps the player's aim on a zombie's head every frame for a while, as a player tracks a target.</summary>
        IEnumerator TrackHead(Zombie z, float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                if (z && !z.IsDead) gm.Player.LookAt(HeadOf(z));
                yield return null;
            }
        }

        /// <summary>Where a punch landed and why: the region the zombie logged, its state, and how far the aim was from its head.</summary>
        string PunchReport(Zombie z)
        {
            var pivot = gm.Player.cameraPivot;
            string head = "no head zone";
            foreach (var hz in z.GetComponentsInChildren<HitZone>())
            {
                if (!hz.isHead) continue;
                var c = hz.GetComponent<Collider>();
                if (!c) continue;
                head = $"head {Vector3.Angle(pivot.forward, c.bounds.center - pivot.position):0.0} deg off the aim, {Vector3.Distance(pivot.position, c.bounds.center):0.00} m";
                break;
            }
            return $"region {(z.Reactions ? z.Reactions.LastRegion.ToString() : "?")}, state {z.CurrentState}, unaware {z.Unaware}, pitch {pivot.localEulerAngles.x:0.0}, {head}";
        }

        static void AlwaysAnimate(Zombie z)
        {
            foreach (var an in z.GetComponentsInChildren<Animation>()) an.cullingType = AnimationCullingType.AlwaysAnimate;
            foreach (var an in z.GetComponentsInChildren<Animator>()) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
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

        /// <summary>A stretch of open street with nothing blocking it at chest or knee height (GameplayTests.Lane).</summary>
        Vector3 Lane(float dist, out Vector3 dir)
        {
            var starts = new List<Transform>();
            if (gm.firstSpawn) starts.Add(gm.firstSpawn);
            if (gm.spawnPoints != null) starts.AddRange(gm.spawnPoints);
            foreach (var s in starts)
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
                        var path = new NavMeshPath();
                        if (!NavMesh.CalculatePath(hb.position, ha.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                        return ha.position;
                    }
            Assert.Fail("no clear lane found on the map");
            dir = Vector3.forward;
            return Vector3.zero;
        }
    }
}
