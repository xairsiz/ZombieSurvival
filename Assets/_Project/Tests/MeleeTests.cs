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
        [UnityTest]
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
