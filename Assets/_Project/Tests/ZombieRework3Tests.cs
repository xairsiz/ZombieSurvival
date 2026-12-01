using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// Rework 3 zombies (ninth playtest, 2026-12-01): crossing walls and ledges with real clips, hands on the top and
    /// a ballistic fall (item 14, ZOM006); wounds that read as fresh red blood and dry over minutes (item 3); blood that
    /// is only ever put on a world surface, and pools that are not grey squares (item 13, ZOM007).
    /// Photos in Logs/Shots/rw3_*.png, traces in Logs/rw3-*.txt.
    /// </summary>
    public class ZombieRework3Tests
    {
        GameManager gm;
        readonly List<GameObject> built = new List<GameObject>();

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
            StopSpawners();
            if (ZombieDirector.I) ZombieDirector.I.enabled = false;
            foreach (var z in Zombie.All.ToArray()) z.Despawn();
            PlayerGrab.ResetCounters();
            ZombieNoise.ClearHeat();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Zombie.FenceTumbleChance = 0.25f;
            Zombie.LongDropFallChance = 0.5f;
            ZombieGore.WoundAgeOffset = 0f;
            if (gm && gm.Player) gm.Player.Noclip = false;
            foreach (var go in built) if (go) Object.Destroy(go);
            built.Clear();
            yield return null;
        }

        // ------------------------------------------------------------------ item 14: vault, climb, drop
        /// <summary>One frame of a crossing, measured as it happens.</summary>
        struct Frame
        {
            public float t; public int seg; public bool air, inClip; public string state;
            public Vector3 root; public float handW, footW, handErrL, handErrR, footClear;
        }

        class Trace
        {
            public readonly List<Frame> frames = new List<Frame>();
            public TraverseKind kind;
            public float top;
        }

        /// <summary>
        /// Follows a zombie through one crossing: each frame the root, the Animator state, the hands' distance from the
        /// top under them, and the lowest foot's height over whatever is under it (ground or top).
        /// </summary>
        IEnumerator Follow(Zombie z, Trace tr, float timeout, string shot, Vector3 eye, Vector3 look)
        {
            float t0 = Time.time;
            while (z.Traversal == TraverseKind.None && Time.time - t0 < timeout) yield return null;
            Assert.AreNotEqual(TraverseKind.None, z.Traversal, $"the zombie never started to cross ({z.DebugLine})");
            tr.kind = z.Traversal;
            tr.top = z.TraverseTopY;
            var an = z.GetComponentInChildren<Animator>();
            var mec = z.GetComponent<ZombieMecanim>();
            Assert.IsTrue(an && an.isHuman, "the zombie should be a humanoid on the Animator");
            Transform hl = an.GetBoneTransform(HumanBodyBones.LeftHand), hr = an.GetBoneTransform(HumanBodyBones.RightHand);
            Transform fl = an.GetBoneTransform(HumanBodyBones.LeftFoot), fr = an.GetBoneTransform(HumanBodyBones.RightFoot);
            // each foot's lowest bone (ankle or toes: on tiptoe the ankle rises 0.2 m while the toes stay down)
            var footBones = new[] { fl, fr, an.GetBoneTransform(HumanBodyBones.LeftToes), an.GetBoneTransform(HumanBodyBones.RightToes) }.Where(b => b).ToArray();
            // the lowest bone's height over the sole, standing
            float ankle = footBones.Min(b => b.position.y) - z.transform.position.y;
            float start = Time.time;
            int shots = 0;
            // measured after the Animator and its IK have posed the body (LateUpdate), not in the middle of the frame
            var rec = z.gameObject.AddComponent<CrossingRecorder>();
            rec.Record = () =>
            {
                if (z.Traversal == TraverseKind.None) return;
                var f = new Frame
                {
                    t = Time.time - start, seg = z.TraverseSegment, air = z.TraverseAirborne, root = z.transform.position,
                    handW = z.HandWeight, footW = z.FootWeight,
                    handErrL = Vector3.Distance(hl.position, z.HandTargetL), handErrR = Vector3.Distance(hr.position, z.HandTargetR),
                };
                f.inClip = mec && mec.InTraverseState(out f.state);
                // each foot over the surface right under it (the zombie's own colliders are on the Zombie layer)
                float best = float.MaxValue;
                foreach (var ft in footBones)
                {
                    if (Physics.Raycast(ft.position + Vector3.up * 0.05f, Vector3.down, out var h, 6f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                        best = Mathf.Min(best, ft.position.y - h.point.y - ankle);
                }
                f.footClear = best;
                tr.frames.Add(f);
            };
            while (z.Traversal != TraverseKind.None && Time.time - start < 12f)
            {
                float tt = Time.time - start;
                if (shot != null && shots < 5 && tt > shots * 0.28f + 0.2f)
                {
                    CaptureFrom(eye, look, $"{shot}_{shots}", 50f);
                    shots++;
                }
                yield return null;
            }
            Object.Destroy(rec);
            var sb = new StringBuilder();
            sb.AppendLine($"{tr.kind} over a top at {tr.top - tr.frames[0].root.y:0.00} m, standing ankle {ankle:0.00} m");
            foreach (var f in tr.frames)
                sb.AppendLine($"{f.t:0.000} seg {f.seg} {(f.air ? "AIR" : "   ")} state {f.state ?? "-",-15} root {f.root:0.00} hands w {f.handW:0.00} err {f.handErrL:0.000}/{f.handErrR:0.000} foot w {f.footW:0.00} lowest foot over support {f.footClear:0.00}");
            Directory.CreateDirectory("Logs");
            File.WriteAllText($"Logs/rw3-{(shot ?? tr.kind.ToString().ToLowerInvariant())}.txt", sb.ToString());
        }

        /// <summary>The checks every crossing passes (see ZombieRework3Tests' summary and the ninth playtest's item 14).</summary>
        static void CheckCrossing(Trace tr, string clip, bool hands)
        {
            var fr = tr.frames;
            Assert.Greater(fr.Count, 10, "too few frames to judge the crossing");
            // the Animator plays the crossing's own clip (after its 0.12 s blend in)
            var after = fr.Where(f => f.t > 0.2f).ToList();
            float inClip = after.Count(f => f.inClip && f.state == clip) / (float)Mathf.Max(1, after.Count);
            Debug.Log($"[Test] {tr.kind}: {fr.Count} frames, {inClip:P0} in {clip}");
            Assert.Greater(inClip, 0.9f, $"the Animator should play {clip} through the crossing");
            // hands: on the top while they carry the body (IK weight full), within a few centimetres of their marks,
            // and the marks on the top itself
            if (hands)
            {
                var planted = fr.Where(f => f.handW > 0.97f).ToList();
                // judged in time, not frames (a slow batch frame rate gave 3 frames for the same 0.1 s)
                float plantedTime = planted.Count > 0 ? planted.Last().t - planted.First().t : 0f;
                Debug.Log($"[Test] {tr.kind}: hands planted for {plantedTime:0.00} s");
                Assert.GreaterOrEqual(planted.Count, 2, "the hands should be planted on the top");
                Assert.Greater(plantedTime, 0.06f, "the hands should stay planted on the top for a moment");
                float worst = planted.Max(f => Mathf.Max(f.handErrL, f.handErrR));
                Debug.Log($"[Test] {tr.kind}: hands planted {planted.Count} frames, worst distance from the top mark {worst:0.000} m");
                Assert.Less(worst, 0.05f, "both hands should be on the top while planted");
            }
            // feet: outside the airborne segments a foot stands within 0.3 m of what is under it, or both hands carry it
            var unsupported = fr.Where(f => !f.air && f.footClear > 0.3f && !(hands && f.handW > 0.9f && Mathf.Max(f.handErrL, f.handErrR) < 0.08f)).ToList();
            float worstFoot = fr.Where(f => !f.air).Max(f => f.footClear);
            Debug.Log($"[Test] {tr.kind}: highest lowest-foot off the air: {worstFoot:0.00} m; unsupported frames {unsupported.Count}" +
                      (unsupported.Count > 0 ? $" (first at {unsupported[0].t:0.00} s, seg {unsupported[0].seg}, {unsupported[0].footClear:0.00} m)" : ""));
            Assert.AreEqual(0, unsupported.Count, "outside the fall a foot (or both hands) should be on something");
            // the fall: ballistic (constant downward acceleration of about g), and short
            var air = fr.Where(f => f.air).ToList();
            Assert.GreaterOrEqual(air.Count, 3, "a crossing ends with a fall to the ground");
            // the longest single airborne stretch (a climb has two: the jump to the top and the fall off it)
            float airTime = 0f, runStart = -1f, last = -1f;
            foreach (var f in fr)
            {
                if (f.air) { if (runStart < 0f) runStart = f.t; last = f.t; airTime = Mathf.Max(airTime, last - runStart); }
                else runStart = -1f;
            }
            var acc = new List<float>();
            for (int i = 1; i < air.Count - 1; i++)
            {
                float d0 = air[i].t - air[i - 1].t, d1 = air[i + 1].t - air[i].t;
                if (d0 < 1e-3f || d1 < 1e-3f || air[i + 1].seg != air[i - 1].seg) continue;
                float v0 = (air[i].root.y - air[i - 1].root.y) / d0, v1 = (air[i + 1].root.y - air[i].root.y) / d1;
                acc.Add((v1 - v0) / (0.5f * (d0 + d1)));
            }
            acc.Sort();
            float g = acc.Count > 0 ? -acc[acc.Count / 2] : 0f;
            Debug.Log($"[Test] {tr.kind}: airborne {airTime:0.00} s, median vertical acceleration {-g:0.0} m/s2");
            Assert.Less(airTime, 1.0f, "the fall should be a fall, not a glide");
            if (acc.Count >= 2) Assert.AreEqual(9.81f, g, 1.5f, "the root should fall with gravity");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Rework3_Vault_HandsOnTheTop_FeetSupported_FallsWithGravity()
        {
            Zombie.FenceTumbleChance = 0f;                   // lands on its feet, for the measurement
            Zombie.LongDropFallChance = 0f;
            var p = Lane(14f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            Pen(p, dir, side, 4.4f, 1.0f);
            yield return new WaitForSeconds(1.2f);
            var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 7f), Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            z.maxHealth = z.health = 2000f;
            AlwaysAnimate(z);
            var tr = new Trace();
            Vector3 wall = p + dir * 2.2f;
            yield return Follow(z, tr, 20f, "rw3_vault", wall + side * 3.2f + Vector3.up * 1.3f + dir * 0.3f, wall + Vector3.up * 0.8f);
            CheckCrossing(tr, "Traverse_Vault", true);
            Assert.AreEqual(TraverseKind.Vault, tr.kind);
            Assert.Less(Flat(z.transform.position, p), 2.2f, "it should land inside the pen");
            z.Despawn();
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Rework3_Climb_HighWall_HandsOnTheTop_FeetSupported()
        {
            Zombie.FenceTumbleChance = 0f;
            Zombie.LongDropFallChance = 0f;
            var p = Lane(14f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            Pen(p, dir, side, 4.4f, 1.85f);                  // a high garden wall: only runners climb it (2 m)
            yield return new WaitForSeconds(1.2f);
            var z = Zombie.Spawn(ZombieVariant.Runner, Ground(p + dir * 7f), Quaternion.LookRotation(-dir), null);
            z.SetSenses(SightSense.Eagle, HearingSense.Normal, 30f);
            z.maxHealth = z.health = 2000f;
            AlwaysAnimate(z);
            var tr = new Trace();
            Vector3 wall = p + dir * 2.2f;
            // the wall hides you: it hears you instead (a shout every second until it starts over)
            float nextHear = 0f;
            for (float t0 = Time.time; z.Traversal == TraverseKind.None && Time.time - t0 < 20f; )
            {
                if (Time.time >= nextHear) { z.Hear(p, 30f); nextHear = Time.time + 1f; Debug.Log($"[Test] climb: {z.DebugLine}"); }
                yield return null;
            }
            // from outside the pen, to the side (the pen's corner hid the climber from just beside the wall)
            yield return Follow(z, tr, 2f, "rw3_climb", wall + side * 3.4f + Vector3.up * 2.2f + dir * 1.8f, wall + Vector3.up * 1.3f + dir * 0.2f);
            CheckCrossing(tr, "Traverse_Climb", true);
            Assert.AreEqual(TraverseKind.Climb, tr.kind);
            z.Despawn();
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Rework3_Drop_OffALedge_FallsAndLands()
        {
            Zombie.LongDropFallChance = 0f;
            var p = Lane(14f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p - dir * 3f, Quaternion.LookRotation(dir).eulerAngles.y);
            // a 2.2 m platform; the zombie steps off its edge towards you
            float hgt = 2.2f;
            Vector3 c = p + dir * 4f;
            Box("Ledge", c + Vector3.up * (hgt * 0.5f), Quaternion.LookRotation(dir), new Vector3(3f, hgt, 3f), false);
            yield return null;
            var z = Zombie.Spawn(ZombieVariant.Walker, Ground(p + dir * 1.2f), Quaternion.LookRotation(-dir), null);
            z.maxHealth = z.health = 2000f;
            AlwaysAnimate(z);
            yield return new WaitForSeconds(0.5f);
            Vector3 from = c + Vector3.up * hgt - dir * 0.6f;          // 0.9 m from the edge: the photos catch the fall
            Vector3 edge = c + Vector3.up * hgt - dir * 1.5f;
            Vector3 to = Ground(c - dir * 2.6f);
            var tr = new Trace();
            z.BeginTraverse(TraverseKind.Drop, from, edge, edge, to, false);
            yield return Follow(z, tr, 2f, "rw3_drop", c - dir * 3.2f + side * 5.5f + Vector3.up * 2.6f, c - dir * 1.8f + Vector3.up * 1.3f);
            CheckCrossing(tr, "Traverse_Drop", false);
            Assert.Less(Flat(z.transform.position, to), 0.3f, "it should land where it was going");
            z.Despawn();
        }

        // ------------------------------------------------------------------ item 3: wounds
        [UnityTest, Timeout(600000)]
        public IEnumerator Rework3_Wounds_FreshRedNotBlack_DryDarkerOverMinutes()
        {
            // where the owner punched them: inside the bog's Reserve Centre hut (v3 1:00-1:15), else a street
            var p = HutSpot(out var dir, out bool hut);
            if (!hut) p = Lane(10f, out dir);
            gm.Player.Teleport(p, Quaternion.LookRotation(dir).eulerAngles.y);
            // every walker body in turn, in name order (not Random: an earlier test seeds it, and the integrated suite drew
            // the same body three times). Each one is punched on the chest; its wound must sit on the side the punch came
            // from and be drawn, red. The last body carries on to the drying and the corpse checks.
            var bodies = gm.zombieLibrary.walkers.Where(b => b).OrderBy(b => b.name).ToList();
            Assert.Greater(bodies.Count, 0, "walker prefabs");
            Zombie z = null; Animator an = null; Transform chest = null; MeshRenderer w = null;
            Color fresh = default; float freshGloss = 0f;
            Vector3 eye = Vector3.zero; Color px = Color.black; int drawn = 0; float red = 0f;
            var unseen = new List<string>();
            for (int attempt = 0; attempt < bodies.Count; attempt++)
            {
                if (z) { an.enabled = true; z.Despawn(); yield return null; }
                z = Object.Instantiate(bodies[attempt], Ground(p + dir * 1.4f), Quaternion.LookRotation(-dir)).GetComponent<Zombie>();
                z.ApplyVariantDefaults();
                z.maxHealth = z.health = 5000f;
                z.SetSenses(SightSense.None, HearingSense.Poor, 0f);
                AlwaysAnimate(z);
                yield return new WaitForSeconds(0.5f);
                an = z.GetComponentInChildren<Animator>();
                chest = an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine);
                // a punch on the chest, as in the playtest (fists: melee, no blade)
                var info = new DamageInfo { amount = 8f, point = chest.position + z.transform.forward * 0.15f, direction = -z.transform.forward, melee = true };
                z.TakeDamage(info);
                yield return null;
                yield return null;
                var wounds = z.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Wound").ToList();
                Assert.Greater(wounds.Count, 0, "a punch should leave a mark");
                // the player's own view of it, as in the playtest
                gm.Player.LookAt(chest.position);
                yield return null;
                Capture((hut ? "rw3_wound_hut_view" : "rw3_wound_view") + "_" + bodies[attempt].name);
                w = wounds[0];
                // where it went, measured as it is made: in the zombie's own frame (x right, y up, z towards the punch)
                var rx = z.Reactions;
                Vector3 wl = z.transform.InverseTransformPoint(w.transform.position), cl = z.transform.InverseTransformPoint(chest.position);
                Vector3 hl = z.transform.InverseTransformPoint(info.point);
                Debug.Log($"[Test] wound: {bodies[attempt].name} punched in {(hut ? "the Reserve Centre hut" : "a street")}: region {(rx ? rx.LastRegion.ToString() : "?")}, " +
                          $"on {w.transform.parent.name}; wound at {wl:0.00}, chest bone {cl:0.00}, punch point {hl:0.00}");
                if (wl.z - cl.z < -0.02f) unseen.Add($"{bodies[attempt].name} wound behind the chest bone ({wl:0.00}, chest {cl:0.00})");
                Assert.IsTrue(ZombieGore.I.WoundNow(w, out fresh, out freshGloss), "the wound's look");
                Color fl = fresh.linear;
                Debug.Log($"[Test] wound fresh: sRGB {fresh} (linear R {fl.r:0.000}), gloss {freshGloss:0.00}, shader {w.sharedMaterial.shader.name}");
                Assert.Greater(fl.r, 0.1f, "fresh blood should be red, not black (linear red reflectance)");
                Assert.Greater(fresh.r, 4f * Mathf.Max(0.01f, fresh.g), "fresh blood should be red");
                Assert.Greater(freshGloss, 0.6f, "fresh blood is wet");
                // what is drawn, the pose held still: the wound's pixels are the ones that change when it is hidden.
                // From where you stand, and from every side round it; the view that sees most of it is kept
                an.enabled = false;
                Vector3 outward = w.transform.position - chest.position; outward.y = 0f;
                outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : z.transform.forward;
                var eyes = new List<Vector3>();
                if (Camera.main) eyes.Add(Camera.main.transform.position);
                foreach (var d in new[] { w.transform.up, outward, z.transform.forward, z.transform.forward - Vector3.up * 0.8f, -z.transform.forward,
                                          z.transform.right, -z.transform.right, Vector3.up, -Vector3.up })
                    eyes.Add(w.transform.position + d.normalized * 0.5f);
                eye = eyes[0]; drawn = 0;
                foreach (var e in eyes)
                {
                    // a view from inside the floor or a wall sees nothing of it
                    if (Physics.Linecast(w.transform.position + (e - w.transform.position).normalized * 0.05f, e, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    var c = Sample(e, w.transform.position, w, "rw3_wound_try", out int n, out float rd);
                    if (n > drawn) { drawn = n; px = c; red = rd; eye = e; }
                }
                Debug.Log($"[Test] wound {bodies[attempt].name}: seen over {drawn} pixels at best, {red:P0} red");
                if (drawn <= 100 || red < 0.5f) unseen.Add($"{bodies[attempt].name} ({drawn} px, {red:P0} red)");
            }
            Assert.AreEqual(0, unseen.Count, "every walker's chest-punch wound should be seen, red: not " + string.Join(", ", unseen));
            px = Sample(eye, w.transform.position, w, "rw3_wound_fresh", out drawn, out red);
            Debug.Log($"[Test] wound fresh on screen: {px} over {drawn} pixels, {red:P0} of them red");
            Assert.Greater(drawn, 100, "the wound should be seen in the close-up");
            // the old wound (sRGB 0.14 albedo, linear 0.017) drew under 0.1 on every channel: none of it reads as red
            Assert.Greater(red, 0.5f, "the wound should draw red, not black");
            // five minutes later: darker and duller, still blood-coloured
            ZombieGore.WoundAgeOffset = 300f;
            yield return null;
            yield return null;
            ZombieGore.I.WoundNow(w, out var dry, out var dryGloss);
            var pxDry = Sample(eye, w.transform.position, w, "rw3_wound_dry", out int drawnDry);
            Debug.Log($"[Test] wound after 5 min: {dry} gloss {dryGloss:0.00}; on screen {pxDry} over {drawnDry} pixels");
            an.enabled = true;
            Assert.Less(dry.r, fresh.r * 0.8f, "drying blood darkens");
            Assert.Less(dryGloss, freshGloss - 0.3f, "drying blood loses its shine");
            Assert.Greater(dry.linear.r, 0.04f, "dry blood is dark red-brown, not black");
            Assert.Greater(dry.r, 2.5f * dry.g, "dry blood keeps its red");
            // and not dry on the spot: a minute in, still mostly fresh
            Assert.Less(ZombieGore.Dryness(10f), 0.12f, "ten seconds in it is still wet");
            ZombieGore.WoundAgeOffset = 0f;
            // the playtest's other frame here (v3 1:33): the body on the floor and its pool, seen from where you stand
            z.TakeDamage(new DamageInfo { amount = 9000f, point = chest.position, direction = dir, melee = true });
            yield return new WaitForSeconds(11f);
            var pools = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.gameObject.activeInHierarchy && r.name == "BloodPool" && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh
                            && r.GetComponent<MeshFilter>().sharedMesh.name == "GoreQuad").ToList();
            Debug.Log($"[Test] corpse: {pools.Count} pools; {string.Join(", ", pools.Select(r => $"{r.transform.position:0.00} x {r.transform.lossyScale.x:0.00} m, src blend {(r.sharedMaterial.HasProperty("_SrcBlend") ? r.sharedMaterial.GetFloat("_SrcBlend") : -1f)}"))}");
            var body = an.GetBoneTransform(HumanBodyBones.Hips);
            gm.Player.LookAt(body ? body.position : p + dir * 1.4f);
            yield return null;
            Capture(hut ? "rw3_pool_hut_view" : "rw3_pool_view");
            foreach (var r in pools)
                Assert.AreEqual((int)BlendMode.SrcAlpha, (int)r.sharedMaterial.GetFloat("_SrcBlend"), "a pool blends plainly (no grey square)");
        }

        /// <summary>
        /// The colour a renderer draws (sRGB 0-1): the photo with it against the photo without it; the pixels that
        /// change are its own, whatever stands in front of the rest.
        /// </summary>
        static Color Sample(Vector3 eye, Vector3 target, Renderer only, string name, out int count) => Sample(eye, target, only, name, out count, out _);

        /// <summary>As above; red: the share of its pixels that read as red (R over 0.12 and over 1.6 times G).</summary>
        static Color Sample(Vector3 eye, Vector3 target, Renderer only, string name, out int count, out float red)
        {
            int reds = 0;
            var main = Camera.main;
            var go = new GameObject("TestCamera");
            var cam = go.AddComponent<Camera>();
            if (main) cam.CopyFrom(main);
            cam.fieldOfView = 25f; cam.nearClipPlane = 0.03f;
            go.transform.position = eye;
            go.transform.LookAt(target, Mathf.Abs(Vector3.Dot((target - eye).normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up);
            var with = Render(cam, name);
            only.enabled = false;
            var without = Render(cam, name + "_hidden");
            only.enabled = true;
            Color sum = Color.black; count = 0;
            var a = with.GetPixels(); var b = without.GetPixels();
            for (int i = 0; i < a.Length; i++)
            {
                if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) < 0.06f) continue;
                sum += a[i]; count++;
                if (a[i].r > 0.12f && a[i].r > 1.6f * a[i].g) reds++;
            }
            Object.Destroy(with); Object.Destroy(without);
            Object.Destroy(go);
            red = count > 0 ? reds / (float)count : 0f;
            return count > 0 ? sum / count : Color.black;
        }

        // ------------------------------------------------------------------ item 13: blood on world surfaces only
        [UnityTest, Timeout(600000)]
        public IEnumerator Rework3_Blood_OnlyOnWorldSurfaces_PoolsNotGreySquares()
        {
            var p = Lane(12f, out var dir);
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            gm.Player.Teleport(p - dir * 2f, Quaternion.LookRotation(dir).eulerAngles.y);
            Effects.Ensure();
            // a 0.5 m stage (a pool by its edge must not hang over it) and a "car" on the Vehicle layer
            Vector3 stage = p + dir * 5f;
            Box("Stage", stage + Vector3.up * 0.25f, Quaternion.LookRotation(dir), new Vector3(3f, 0.5f, 3f), false);
            var car = Box("CarStandIn", p + dir * 3f + side * 3f + Vector3.up * 0.8f, Quaternion.LookRotation(dir), new Vector3(1.8f, 1.4f, 4.2f), false);
            car.layer = Layers.Vehicle;
            yield return null;
            var gore = ZombieGore.I;
            // the pool's material blends plainly: no reflection where the pool's shape is clear
            gore.Pool(stage + Vector3.up * 0.6f - dir * 1.25f, 0.8f, null);
            gore.Pool(stage + Vector3.up * 0.6f, 0.8f, null);
            // splats aimed at the car, at the stage's edge, into the open
            for (int i = 0; i < 6; i++)
            {
                Effects.I.BloodHit(car.transform.position - side * 2.2f + Vector3.up * 0.2f * i, side, true);
                gore.Splat(car.transform.position - side * 0.9f, -side, 0.6f);       // on the car's flank: refused
                Effects.I.BloodHit(stage + Vector3.up * 1.2f - dir * 1.4f, dir * 0.2f + Vector3.down, true);
                Effects.I.BloodHit(p + Vector3.up * 1.4f + side * 0.5f * i, -dir + Vector3.up, false);
            }
            yield return new WaitForSeconds(9.5f);                 // the pools spread to their size
            var pools = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.gameObject.activeInHierarchy && r.name == "BloodPool" && Ours(r)).ToList();
            Assert.GreaterOrEqual(pools.Count, 1, "the pools should be laid");
            foreach (var r in pools)
            {
                var m = r.sharedMaterial;
                Assert.IsTrue(m, "pool material");
                if (m.HasProperty("_SrcBlend"))
                    Assert.AreEqual((int)BlendMode.SrcAlpha, (int)m.GetFloat("_SrcBlend"), "a pool blends plainly (premultiplied blending drew its gloss as a grey square)");
            }
            // every splat, decal and pool lies on the static world: under its centre and round its drawn rim
            int checkedN = 0, off = 0;
            var log = new StringBuilder();
            // the game's blood only (the world's dressing has its own flat "BloodPool" props under dead bodies)
            bool Ours(MeshRenderer r)
            {
                var mf = r.GetComponent<MeshFilter>();
                return (mf && mf.sharedMesh && mf.sharedMesh.name == "GoreQuad") || (r.transform.parent && r.transform.parent.GetComponent<Effects>());
            }
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.gameObject.activeInHierarchy && (r.name == "BloodPool" || r.name == "BloodSplat") && Ours(r)))
            {
                var t = r.transform;
                float rx = 0.5f * t.lossyScale.x * (r.name == "BloodSplat" && r.GetComponent<MeshFilter>().sharedMesh.name != "GoreQuad" ? 0.9f : 1f);
                float rz = 0.5f * t.lossyScale.z;
                int bad = 0;
                for (int i = 0; i <= 8; i++)
                {
                    Vector3 q = t.position;
                    if (i > 0) { float a = i * Mathf.PI / 4f; q += t.right * Mathf.Cos(a) * rx * 0.9f + t.forward * Mathf.Sin(a) * rz * 0.9f; }
                    if (!Physics.Raycast(q + t.up * 0.1f, -t.up, out var h, 0.15f, ZombieGore.BloodSurfaceMask, QueryTriggerInteraction.Ignore)) bad++;
                }
                checkedN++;
                if (bad > 0) { off++; log.AppendLine($"{r.name} at {t.position:0.00} scale {t.lossyScale:0.00}: {bad} of 9 points off any surface"); }
            }
            // the decal projectors (Effects' "BloodDecal" objects; their box is 8 cm deep, centred on the object)
            foreach (var d in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(d => d.gameObject.activeInHierarchy && d.name == "BloodDecal"))
            {
                var t = d.transform;
                checkedN++;
                // the projector looks into the surface: the surface is inside its box, never further than its depth
                bool ok = Physics.Raycast(t.position - t.forward * 0.05f, t.forward, out var h, 0.04f + 0.1f, ZombieGore.BloodSurfaceMask, QueryTriggerInteraction.Ignore)
                          && ZombieGore.OnBloodSurface(h);
                if (!ok) { off++; log.AppendLine($"decal at {t.position:0.00} has no world surface in its box"); }
                Assert.Greater(Vector3.Distance(t.position, car.GetComponent<Collider>().ClosestPoint(t.position)), 0.05f, "no blood on a car: it drives away and leaves the splat in the air");
            }
            CaptureFrom(stage - dir * 4.5f + side * 2.5f + Vector3.up * 2.4f, stage - dir * 1.2f + Vector3.up * 0.3f, "rw3_blood_pools", 55f);
            // a car's own blood: on its windscreen, a see-through smear (the opaque disc read as floating in the air)
            // the owner's car in the playtest frames (v1 2:39) was the Mercedes (W212): that one first if it is in the scene
            var dmg = Object.FindObjectsByType<VehicleDamage>(FindObjectsSortMode.None).Where(d => d.windscreen.Length > 0 && d.front.Length > 0)
                .OrderBy(d => d.name.Contains("W212") ? 0 : 1).ThenBy(d => d.name).FirstOrDefault();
            if (dmg)
            {
                for (int i = 0; i < 10; i++) dmg.AddBlood(dmg.front[0].position, 12f);
                var glass = dmg.GlassSplats().Where(r => r).ToList();
                Debug.Log($"[Test] car blood on {dmg.name}: {glass.Count} windscreen smears");
                Assert.Greater(glass.Count, 0, "fast hits should put blood on the windscreen");
                var block = new MaterialPropertyBlock();
                foreach (var r in glass)
                {
                    r.GetPropertyBlock(block);
                    var col = block.GetColor("_BaseColor");
                    Assert.IsTrue(col.a > 0.3f && col.a < 0.75f && col.r > 0.1f, $"windscreen blood should be a see-through red smear, is {col}");
                }
                var ck = dmg.GetComponentInChildren<Cockpit>(true);
                if (ck && ck.eye)
                {
                    CaptureFrom(ck.eye.position, ck.eye.position + dmg.transform.forward * 6f - dmg.transform.up * 0.3f, "rw3_car_glass_blood", 70f);
                }
            }
            else Debug.Log("[Test] car blood: no drivable car with damage in the scene");
            Debug.Log($"[Test] blood: {checkedN} splats, decals and pools checked, {off} off a surface\n{log}");
            Assert.Greater(checkedN, 5, "the blood should have been put down");
            Assert.AreEqual(0, off, "no blood should lie off a world surface:\n" + log);
        }

        /// <summary>A spot on the navmesh inside the bog's Reserve Centre hut with 1.4 m of floor ahead (the owner's place).</summary>
        static Vector3 HutSpot(out Vector3 dir, out bool found)
        {
            dir = Vector3.forward; found = false;
            var zones = Object.FindObjectsByType<RegionZone>(FindObjectsSortMode.None);
            var zone = zones.FirstOrDefault(r => r.regionName == "Reserve Centre safe room") ?? zones.FirstOrDefault(r => r.regionName == "Reserve Centre");
            if (!zone) { Debug.Log("[Test] hut: no Reserve Centre region in the scene"); return Vector3.zero; }
            Vector3 c = zone.transform.position;
            Debug.Log($"[Test] hut: region '{zone.regionName}' at {c:0.0}");
            foreach (float up in new[] { 0.5f, 1.5f, 3f })
            {
                if (!NavMesh.SamplePosition(c + Vector3.up * up, out var h, 3f, NavMesh.AllAreas)) { Debug.Log($"[Test] hut: no navmesh near {c + Vector3.up * up:0.0}"); continue; }
                Debug.Log($"[Test] hut: floor at {h.position:0.00}, roof {Physics.Raycast(h.position + Vector3.up * 1.2f, Vector3.up, 6f, Layers.WorldMask, QueryTriggerInteraction.Ignore)}");
                for (float a = 0; a < 360f; a += 30f)
                {
                    var d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    if (NavMesh.Raycast(h.position, h.position + d * 2f, out _, NavMesh.AllAreas)) continue;
                    if (Physics.Linecast(h.position + Vector3.up * 1.3f, h.position + d * 2f + Vector3.up * 1.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    dir = d; found = true;
                    return h.position;
                }
            }
            return Vector3.zero;
        }

        static void Capture(string name)
        {
            var cam = Camera.main;
            if (cam) Object.Destroy(Render(cam, name));
        }

        // ------------------------------------------------------------------ helpers (as ZombieRework2Tests)
        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        static Vector3 Ground(Vector3 at) => NavMesh.SamplePosition(at, out var h, 2f, NavMesh.AllAreas) ? h.position : at;

        static void StopSpawners()
        {
            foreach (var s in Object.FindObjectsByType<ZombieSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                s.enabled = false;
                s.StopAllCoroutines();
            }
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

        /// <summary>A wall all round p (a garden pen): it carves the navmesh, so the only way in is over it.</summary>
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
            Object.Destroy(Render(cam, name));
            Object.Destroy(go);
        }

        static Texture2D Render(Camera cam, string name)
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
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(rt);
            return tex;
        }
    }

    /// <summary>Calls the test's recorder once a frame after the animation and IK (LateUpdate).</summary>
    public class CrossingRecorder : MonoBehaviour
    {
        public System.Action Record;
        void LateUpdate() => Record?.Invoke();
    }
}
