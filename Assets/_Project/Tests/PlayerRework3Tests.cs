using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ZS.Tests
{
    /// <summary>
    /// Rework 3, player stream (ninth playtest items 5, 8 and 9): the torch is a tool you carry and switch on with
    /// anything in your hands (PLR004); dying hides the hands, equips nothing and drops the camera to the ground under a
    /// grey grade before the death screen (PLR005); the developer's infinite ammo stops the magazine and the reserve
    /// from being used and shows in the HUD's corner (PLR006). Photos go to Logs/Shots/rw3_*.png.
    /// </summary>
    public class PlayerRework3Tests
    {
        GameManager gm;

        /// <summary>The first test of a run pays for entering play mode and loading the scene: 150-170 s on an idle PC,
        /// 270 s with eight streams sharing it (rw3t1), over the 180 s default.</summary>
        const int FirstTestTimeout = 600000;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            DevOptions.InfiniteAmmo = false;
            Flashlight.DevAlwaysAvailable = false;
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
        public IEnumerator Restore()
        {
            DevOptions.InfiniteAmmo = false;
            if (gm && gm.Stats) gm.Stats.GodMode = true;
            yield return null;
        }

        ItemStack Give(string id, int amount = 1)
        {
            var def = gm.database.Get(id);
            Assert.IsNotNull(def, "missing item " + id);
            var s = new ItemStack(def, amount) { durability = 1f };
            if (def is WeaponDefinition w && w.IsFirearm) s.ammo = w.magSize;
            Assert.AreEqual(0, gm.Inventory.TryAdd(s), "no room for " + id);
            for (int i = gm.Inventory.Capacity - 1; i >= 0; i--)
                if (gm.Inventory.Get(i)?.def == def) return gm.Inventory.Get(i);
            Assert.Fail("item not found in inventory after adding");
            return null;
        }

        void ClearInventory()
        {
            gm.Weapons.Equip(-1);
            gm.Inventory.TakeAll();
            gm.Inventory.NotifyChanged();
        }

        /// <summary>The outdoor start on Woodfield Street, on its feet.</summary>
        IEnumerator ToTheStreet()
        {
            var sp = gm.StreetSpawn;
            gm.Player.Teleport(sp.position, sp.eulerAngles.y);
            yield return new WaitForSeconds(0.6f);
        }

        /// <summary>First-person renderers drawn now: the viewmodel under the lens and the procedural arms, both under the
        /// weapon handler's view root.</summary>
        int ViewmodelRenderers(out string names)
        {
            var root = gm.Weapons.viewRoot ? gm.Weapons.viewRoot : Camera.main.transform;
            var all = new List<Renderer>();
            if (gm.Weapons.Lens) all.AddRange(gm.Weapons.Lens.GetComponentsInChildren<Renderer>(false));
            foreach (Transform ch in root) if (ch.name.StartsWith("Arm")) all.AddRange(ch.GetComponentsInChildren<Renderer>(false));
            var shown = all.Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
            names = string.Join(", ", shown.Take(6).Select(r => r.name));
            return shown.Count;
        }

        // =============================================================================== item 5: the torch
        [UnityTest, Timeout(FirstTestTimeout)]
        public IEnumerator Torch_IsACarriedTool_NotAMeleeWeapon_AndOldReferencesLoadIt()
        {
            yield return null;
            var def = gm.database.Get("flashlight");
            Assert.IsNotNull(def, "the torch's id must not change (saves and tables find it by id)");
            Assert.IsInstanceOf<ToolDefinition>(def, "the torch is a tool now, not a weapon");
            Assert.AreEqual(ToolKind.Flashlight, ((ToolDefinition)def).kind);
            Assert.AreEqual(ItemCategory.Tool, def.category);
            Assert.IsFalse(gm.database.Weapons.Any(w => w.id == "flashlight" || w.model == WeaponModelKind.Flashlight), "the torch left the weapon list");

            // every reference made while it was a weapon (by GUID: loot tables, the Weapon Light recipe, the safehouse
            // crate) loads the same asset, now the tool
            int tables = 0;
            foreach (var c in Object.FindObjectsByType<LootContainer>(FindObjectsSortMode.None))
            {
                if (c.table) foreach (var e in c.table.entries) if (e.item && e.item.id == "flashlight") { Assert.AreSame(def, e.item, $"{c.table.name}: the torch entry"); tables++; }
                foreach (var a in c.alwaysContains) if (a && a.id == "flashlight") Assert.AreSame(def, a, $"{c.containerName}: the torch it always holds");
            }
            Debug.Log($"[Test] torch: {tables} loot-table entries in the scene's containers load the tool");
            Assert.Greater(tables, 0, "the loot tables should still hand out torches");
            var book = Resources.Load<RecipeBook>("RecipeBook");
            var light = book.recipes.Find(r => r && r.id == "r_mod_light");
            Assert.IsNotNull(light, "the Weapon Light recipe");
            Assert.IsTrue(light.ingredients.Any(i => i.item == def), "the Weapon Light is still made from a torch");
            foreach (var m in gm.database.items.OfType<ModDefinition>())
                Assert.IsFalse(m.compatibleWeapons.Any(w => w == null), $"{m.id}: a null in its weapon list (the old torch reference)");

            // it is not held: equipping it does nothing, the hands stay as they were
            ClearInventory();
            var torch = Give("flashlight");
            Assert.IsFalse(torch.IsWeapon);
            gm.Weapons.Equip(gm.Inventory.IndexOf(torch));
            Assert.IsNull(gm.Weapons.EquippedStack, "a torch is never held in the hands");
            Assert.AreEqual(WeaponClass.Unarmed, gm.Weapons.Current.weaponClass);
            yield return null;
        }

        [UnityTest, Timeout(FirstTestTimeout)]
        public IEnumerator Torch_SwitchesOnWithAnythingInHand_FromTheChest()
        {
            ClearInventory();
            yield return ToTheStreet();
            Flashlight.I.Toggle();
            Assert.IsFalse(Flashlight.I.On, "no torch, no light");

            var torch = Give("flashlight");
            var glock = Give("glock");
            var bat = Give("baseball_bat");
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            yield return new WaitForSeconds(0.5f);
            Flashlight.I.Toggle();
            Assert.IsTrue(Flashlight.I.On, "a carried torch switches on with a gun in the hands");
            Assert.AreEqual(Flashlight.Source.Torch, Flashlight.CurrentSource);

            // a handheld torch, not a searchlight: a soft warm spot from the chest, with shadows
            // the cone from the chest, and the throw light carried ahead along the line of sight (a spot pointing into
            // the view lights only what is near under this renderer: Flashlight.Awake)
            var beam = Flashlight.I.Spot;
            var thrown = Flashlight.I.Beam;
            Vector3 at = Camera.main.transform.InverseTransformPoint(beam.transform.position);
            yield return new WaitForSeconds(0.6f);
            Vector3 throwAt = Camera.main.transform.InverseTransformPoint(thrown.transform.position);
            Debug.Log($"[Test] torch: cone {beam.type}, range {beam.range:0.0} m, cone {beam.spotAngle:0}/{beam.innerSpotAngle:0} deg, intensity {beam.intensity:0.0}, colour {beam.color}, from {at} of the eye; " +
                      $"throw {thrown.type}, range {thrown.range:0.0} m, intensity {thrown.intensity:0.0}, shadows {thrown.shadows}, at {throwAt} of the eye");
            Assert.AreEqual(LightType.Spot, beam.type);
            Assert.IsTrue(beam.enabled && thrown.enabled, "both lights on");
            Assert.That(beam.range, Is.InRange(16f, 28f), "range: a torch's reach, not the street's end");
            Assert.That(Flashlight.I.ConeAngle, Is.InRange(45f, 75f));
            Assert.Less(beam.innerSpotAngle, beam.spotAngle * 0.7f, "a soft edge");
            Assert.AreEqual(LightType.Point, thrown.type);
            Assert.AreNotEqual(LightShadows.None, thrown.shadows, "the throw light stays on this side of a wall");
            Assert.That(throwAt.z, Is.InRange(0.3f, Flashlight.ThrowMetres + 0.01f), "carried ahead along the line of sight");
            Assert.Less(Mathf.Abs(throwAt.x), 0.05f);
            Assert.AreEqual(0f, Flashlight.Profile(1.05f, 0f), "nothing outside the cone");
            // (the pattern is the graphics remaster's: Mathf.SmoothStep lerps, so the centre reads 0.87, not 1)
            Assert.Greater(Flashlight.Profile(0f, 0f), 0.8f, "a bright core");
            Assert.Less(Flashlight.Profile(0.9f, 0f), 0.1f, "a soft edge");
            Assert.Greater(beam.color.r, beam.color.b * 1.3f, "warm white");
            Assert.Less(at.y, -0.2f, "the beam starts at the chest, under the eye");
            Assert.Less(at.x, 0f, "on the left, away from the gun hand");
            Vector3 aim = Camera.main.transform.InverseTransformDirection(beam.transform.forward);
            Assert.Greater(aim.z, 0.99f, "it points where you look");

            // the same with a melee weapon and with the fists
            gm.Weapons.Equip(gm.Inventory.IndexOf(bat));
            yield return null;
            Assert.IsTrue(Flashlight.I.On, "a bat in the hands keeps it on");
            gm.Weapons.Equip(-1);
            yield return null;
            Assert.IsTrue(Flashlight.I.On, "so do the fists");

            // the torch's quick-slot key or Use does what F does
            int slot = gm.Inventory.IndexOf(torch);
            ItemActions.Use(slot);
            Assert.IsFalse(Flashlight.I.On, "Use switches it off");
            ItemActions.Use(slot);
            Assert.IsTrue(Flashlight.I.On, "and on again");

            // at night with the pistol up: the photo, beam off and on
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            if (DayNightCycle.I) DayNightCycle.I.SetHour(23.5f);
            yield return new WaitForSeconds(1.0f);
            Flashlight.I.SwitchOff();
            yield return null;
            float off = Capture("rw3_torch_night_pistol_off");
            float edgeOff = RegionMean(0f, 0.06f, 0.25f, 0.55f);
            Flashlight.I.Toggle();
            yield return new WaitForSeconds(0.6f);     // the throw light reaches out from the hands
            float on = Capture("rw3_torch_night_pistol_on");
            float edgeOn = RegionMean(0f, 0.06f, 0.25f, 0.55f);
            // the left edge of the picture is about 48 degrees off the axis, outside the 30 degree half-cone
            Debug.Log($"[Test] torch at night: mean brightness of the road ahead {off:0.000} off, {on:0.000} on; the left edge, outside the cone, {edgeOff:0.000} off, {edgeOn:0.000} on");
            if (on <= off * 1.3f + 0.01f)
            {
                // the first run's beam added nothing: log what each setting changes before guessing (lessons index)
                var b = Flashlight.I.Spot;
                var keep = (b.shadows, b.cookie, b.transform.localPosition, b.intensity, b.renderingLayerMask, b.cullingMask);
                void Restore() { b.shadows = keep.Item1; b.cookie = keep.Item2; b.transform.localPosition = keep.Item3; b.intensity = keep.Item4; b.renderingLayerMask = keep.Item5; b.cullingMask = keep.Item6; }
                var probes = new (string name, System.Action set)[]
                {
                    ("no shadows", () => b.shadows = LightShadows.None),
                    ("no cookie", () => b.cookie = null),
                    ("at the gun", () => b.transform.localPosition = Flashlight.GunMount),
                    ("x10 intensity", () => b.intensity = keep.Item4 * 10f),
                    ("every rendering layer", () => b.renderingLayerMask = -1),
                    ("all of it", () => { b.shadows = LightShadows.None; b.cookie = null; b.transform.localPosition = Flashlight.GunMount; b.intensity = keep.Item4 * 10f; b.renderingLayerMask = -1; }),
                };
                foreach (var pr in probes)
                {
                    pr.set();
                    yield return null;
                    float v = Capture("rw3_torch_probe_" + pr.name.Replace(' ', '_'));
                    Debug.Log($"[Test] torch probe '{pr.name}': {v:0.000} (off {off:0.000}); light enabled {b.enabled}, active {b.isActiveAndEnabled}, lightmapping {b.bakingOutput.lightmapBakeType}, render mode {b.renderMode}");
                    Restore();
                }
                var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                Debug.Log($"[Test] torch probe: pipeline {(urp ? urp.name : "none")}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, pixel lights {QualitySettings.pixelLightCount}");
                // second round (rw3t2: even x10 at the gun changed nothing): too many lights for the pipeline to keep?
                var camPos = Camera.main.transform.position;
                var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l && l.isActiveAndEnabled && l.type != LightType.Directional && l != b).ToList();
                int inReach = lights.Count(l => Vector3.Distance(l.transform.position, camPos) < Camera.main.farClipPlane + l.range);
                Debug.Log($"[Test] torch probe: {lights.Count} other additional lights on, {inReach} within the view's reach; URP keeps {System.Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipeline, Unity.RenderPipelines.Universal.Runtime")?.GetProperty("maxVisibleAdditionalLights")?.GetValue(null)}");
                b.renderMode = LightRenderMode.ForcePixel;
                yield return null;
                Debug.Log($"[Test] torch probe 'important': {Capture("rw3_torch_probe_important"):0.000}");
                b.renderMode = LightRenderMode.Auto;
                foreach (var l in lights) l.enabled = false;
                yield return null;
                Debug.Log($"[Test] torch probe 'alone': {Capture("rw3_torch_probe_alone"):0.000} (every other additional light off)");
                foreach (var l in lights) l.enabled = true;
                var root = new GameObject("ProbeSpot").AddComponent<Light>();
                root.type = LightType.Spot; root.range = 30f; root.spotAngle = 60f; root.intensity = 50f;
                root.transform.SetPositionAndRotation(camPos + Camera.main.transform.forward * 0.5f, Camera.main.transform.rotation);
                yield return null;
                Debug.Log($"[Test] torch probe 'plain spot at the root, 50': {Capture("rw3_torch_probe_rootspot"):0.000}");
                // third round (rw3t3: every other light off made the frame darker, so point lights light this street,
                // but no spot did, not even a plain one at 50): spot or point, near the eye or far, with the torch off
                Flashlight.I.SwitchOff();
                yield return null;
                Debug.Log($"[Test] torch probe 'plain spot, torch off': {Capture("rw3_torch_probe_rootspot_torchoff"):0.000}");
                root.type = LightType.Point; root.range = 12f; root.intensity = 20f;
                yield return null;
                Debug.Log($"[Test] torch probe 'point at the root, 20': {Capture("rw3_torch_probe_rootpoint"):0.000}");
                root.type = LightType.Spot; root.range = 12f; root.intensity = 50f; root.spotAngle = 70f;
                root.transform.SetPositionAndRotation(camPos + Camera.main.transform.forward * 5f + Vector3.up * 2f, Quaternion.LookRotation(Vector3.down));
                yield return null;
                Debug.Log($"[Test] torch probe 'spot 5 m ahead pointing down, 50': {Capture("rw3_torch_probe_farspot"):0.000}");
                root.type = LightType.Spot; root.range = 30f; root.intensity = 50f; root.spotAngle = 60f;
                root.transform.SetPositionAndRotation(camPos - Camera.main.transform.forward * 2f, Quaternion.LookRotation(Camera.main.transform.forward + Vector3.down * 0.1f));
                yield return null;
                Debug.Log($"[Test] torch probe 'spot 2 m behind the eye, 50': {Capture("rw3_torch_probe_behindspot"):0.000}");
                root.enabled = false;
                Flashlight.I.Toggle();
                b.transform.localPosition = new Vector3(Flashlight.ChestMount.x, Flashlight.ChestMount.y, -0.25f);
                yield return null;
                Debug.Log($"[Test] torch probe 'beam behind the eye plane': {Capture("rw3_torch_probe_beamback"):0.000}");
                b.transform.localPosition = Flashlight.ChestMount;
                Flashlight.I.SwitchOff();
                root.enabled = true;
                // what the beam's centre falls on, and how that surface is drawn
                if (Physics.Raycast(camPos, Quaternion.AngleAxis(12f, Camera.main.transform.right) * Camera.main.transform.forward, out var hitG, 30f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    var r = hitG.collider.GetComponentInParent<Renderer>() ?? hitG.collider.GetComponentInChildren<Renderer>();
                    var mats = r ? string.Join(", ", r.sharedMaterials.Where(m => m).Select(m => m.name + " (" + m.shader.name + ")")) : "no renderer on the collider";
                    Debug.Log($"[Test] torch probe: the beam lands on '{hitG.collider.name}' {hitG.distance:0.0} m ahead; renderer '{(r ? r.name : "-")}', layer mask {(r ? r.renderingLayerMask : 0)}, materials {mats}");
                }
                Object.Destroy(root.gameObject);
                Flashlight.I.Toggle();
                yield return null;
                // is it the capture? the same frame from a fresh camera, and at the screen's own size
                var fresh = new GameObject("ProbeCamera").AddComponent<Camera>();
                fresh.CopyFrom(Camera.main);
                fresh.transform.SetPositionAndRotation(Camera.main.transform.position, Camera.main.transform.rotation);
                yield return null;
                Debug.Log($"[Test] torch probe 'fresh camera': {Capture("rw3_torch_probe_freshcam", fresh):0.000}");
                Object.Destroy(fresh.gameObject);
                // fourth round (rw3player-t5: a spot 5 m ahead pointing down lit the road through this camera, every spot
                // near the eye pointing along the view did not; a point light near the eye did): which condition is it?
                var cam = Camera.main;
                var keepRot = b.transform.localRotation;
                var keepNear = cam.nearClipPlane;
                var beamProbes = new (string name, System.Action set)[]
                {
                    ("chest beam pitched 12 down", () => b.transform.localRotation = Quaternion.Euler(12f, 0f, 0f)),
                    ("chest beam pitched 25 down", () => b.transform.localRotation = Quaternion.Euler(25f, 0f, 0f)),
                    ("chest beam yawed 20", () => b.transform.localRotation = Quaternion.Euler(2f, 20f, 0f)),
                    ("chest beam, near plane 0.1", () => cam.nearClipPlane = 0.1f),
                    ("chest beam, near plane 0.3", () => cam.nearClipPlane = 0.3f),
                    ("beam 1.5 m ahead", () => b.transform.localPosition = new Vector3(0f, -0.3f, 1.5f)),
                    ("beam 3 m ahead", () => b.transform.localPosition = new Vector3(0f, -0.3f, 3f)),
                };
                foreach (var pr in beamProbes)
                {
                    pr.set();
                    yield return null;
                    Debug.Log($"[Test] torch probe '{pr.name}': {Capture("rw3_torch_probe_" + pr.name.Replace(' ', '_').Replace(",", "")):0.000}");
                    b.transform.localRotation = keepRot; b.transform.localPosition = Flashlight.ChestMount; cam.nearClipPlane = keepNear;
                }
                var far = new GameObject("ProbeSpotAlong").AddComponent<Light>();
                far.type = LightType.Spot; far.range = 30f; far.intensity = 50f; far.spotAngle = 60f;
                far.transform.SetPositionAndRotation(camPos + cam.transform.forward * 5f + Vector3.up * 2f, cam.transform.rotation);
                Flashlight.I.SwitchOff();
                yield return null;
                Debug.Log($"[Test] torch probe 'spot 5 m ahead pointing along the view': {Capture("rw3_torch_probe_farspot_along"):0.000}");
                far.transform.rotation = Quaternion.LookRotation(cam.transform.forward + Vector3.down * 0.5f);
                yield return null;
                Debug.Log($"[Test] torch probe 'spot 5 m ahead pointing ahead and down': {Capture("rw3_torch_probe_farspot_ahead_down"):0.000}");
                Object.Destroy(far.gameObject);
                Flashlight.I.Toggle();
                yield return null;
            }

            // putting the torch down puts it out
            gm.Inventory.Remove(torch.def, 1);
            yield return null;
            Assert.IsFalse(Flashlight.I.On, "without the torch the beam goes out");
            Assert.Greater(on, off * 1.3f + 0.01f, "the beam should light the street ahead");
        }

        // =============================================================================== item 8: death
        [UnityTest, Timeout(FirstTestTimeout)]
        public IEnumerator Death_HandsGo_NothingEquips_CameraFallsToTheGround()
        {
            ClearInventory();
            if (DayNightCycle.I) DayNightCycle.I.SetHour(13f);
            yield return ToTheStreet();
            var glock = Give("glock");
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            yield return new WaitForSeconds(0.6f);
            int before = ViewmodelRenderers(out string beforeNames);
            Assert.Greater(before, 0, "the probe must see the gun in the hands before the death (" + beforeNames + ")");
            var cam = Camera.main;
            float eye = cam.transform.position.y - gm.Player.transform.position.y;
            Capture("rw3_death_0_before");
            float satBefore = Saturation();

            var s = gm.Stats;
            s.GodMode = false;
            s.TakeDamage(500f, gm.Player.transform.position + gm.Player.transform.forward * 1.5f, 0f);
            Assert.IsTrue(s.IsDead);
            yield return null;

            // at once: nothing in the hands, nothing drawn, and nothing can be equipped
            int after = ViewmodelRenderers(out string afterNames);
            Assert.AreEqual(0, after, "nothing first-person should be drawn once dead (was the fists): " + afterNames);
            Assert.IsNull(gm.Weapons.EquippedStack, "nothing held once dead");
            var bat = new ItemStack(gm.database.Get("baseball_bat")) { durability = 1f };
            gm.Inventory.TryAdd(bat);
            gm.Weapons.Equip(gm.Inventory.IndexOf(bat));
            gm.Weapons.Equip(-1);
            yield return null;
            Assert.IsNull(gm.Weapons.EquippedStack, "equipping while dead must do nothing");
            Assert.AreEqual(0, ViewmodelRenderers(out afterNames), "and draw nothing: " + afterNames);

            // the fall: about a second, never through the floor, ending near the ground on its side. Sampled by the
            // sequence's own progress, not the test's clock: batch frames are long and uneven (the first run read the
            // camera at "0.5 s" when the body was already down)
            float minClear = 99f, heightMid = -1f, fallenMid = -1f;
            bool tookFall = false;
            while (gm.Death.Elapsed < DeathSequence.ScreenDelay + 0.2f)
            {
                var p = cam.transform.position;
                if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var g, 4f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                    minClear = Mathf.Min(minClear, p.y - g.point.y);
                float f = gm.Death.Fallen;
                if (heightMid < 0f && f > 0.15f && f < 0.6f) { heightMid = p.y - gm.Death.RestGroundY; fallenMid = f; Capture("rw3_death_1_falling"); }
                if (!tookFall && f >= 1f) { tookFall = true; Capture("rw3_death_2_down"); }
                Assert.AreEqual(0, ViewmodelRenderers(out afterNames), "nothing first-person while falling: " + afterNames);
                yield return null;
            }
            var c = cam.transform;
            float height = c.position.y - gm.Death.RestGroundY;
            float roll = Vector3.Angle(c.up, Vector3.up);
            float grey = gm.Death.GradeWeight;
            Capture("rw3_death_3_grey");
            float satAfter = Saturation();
            Debug.Log($"[Test] death: eye {eye:0.00} m standing, {heightMid:0.00} m at {fallenMid:0.00} of the fall, {height:0.00} m at rest; tilted {roll:0} deg; " +
                      $"closest to the floor {minClear:0.00} m; grade {grey:0.00}; picture saturation {satBefore:0.000} -> {satAfter:0.000}");
            Assert.Less(height, 0.45f, "the camera should end near the ground (0.2 m expected)");
            // between 15% and 60% of the fall the curve keeps at least 0.25 m of the 1.46 m drop to go (1.1 m at 15%)
            Assert.Greater(heightMid, height + 0.2f, "it falls over time, not in one frame");
            Assert.Greater(minClear, 0.08f, "the camera must never go through the floor");
            Assert.Greater(roll, 50f, "the head lies on its side (78 deg expected)");
            Assert.Greater(grey, 0.95f, "the picture is drained and dark before the death screen");
            Assert.Less(satAfter, satBefore * 0.6f, "the photo should be greyer than before the death");
            Assert.IsTrue(gm.Death.Active);

            // getting up puts everything back
            gm.Respawn();
            yield return null;
            yield return new WaitForSeconds(0.6f);
            Assert.IsFalse(gm.Death.Active);
            Assert.AreEqual(0f, gm.Death.GradeWeight, 0.001f, "the grade is gone");
            float standing = cam.transform.position.y - gm.Player.transform.position.y;
            Assert.Greater(standing, 1.3f, "the eye is back at standing height");
            Assert.Less(Vector3.Angle(cam.transform.up, Vector3.up), 15f, "and level");
            Assert.Greater(ViewmodelRenderers(out string backNames), 0, "the hands are back (" + backNames + ")");
            Capture("rw3_death_4_respawned");
        }

        // =============================================================================== item 9: infinite ammo
        [UnityTest, Timeout(FirstTestTimeout)]
        public IEnumerator InfiniteAmmo_KeepsMagazineAndReserve_AndShowsOnTheHud()
        {
            ClearInventory();
            yield return ToTheStreet();
            var ammoDef = gm.database.Get("ammo_9mm");
            var glock = Give("glock");
            Give("ammo_9mm", 30);
            gm.Weapons.Equip(gm.Inventory.IndexOf(glock));
            yield return new WaitForSeconds(0.5f);
            int mag = glock.MagSize;

            // off: a shot uses a round (the measurement where the answer is known)
            gm.Weapons.Fire();
            Assert.AreEqual(mag - 1, glock.ammo, "a shot uses a round normally");
            Assert.AreEqual("GOD MODE", DevOptions.HudText(gm.Stats));

            DevOptions.ToggleInfiniteAmmo();
            Assert.IsTrue(DevOptions.InfiniteAmmo);
            StringAssert.Contains("INFINITE AMMO", DevOptions.HudText(gm.Stats), "the HUD's corner says so");
            StringAssert.Contains("GOD MODE", DevOptions.HudText(gm.Stats), "next to god mode");
            yield return null;
            Assert.AreEqual(mag, glock.ammo, "the magazine is full again without a reload");
            for (int i = 0; i < 12; i++) { gm.Weapons.Fire(); yield return null; }
            Assert.AreEqual(mag, glock.ammo, "twelve shots used nothing from the magazine");
            Assert.AreEqual(30, gm.Inventory.Count(ammoDef), "or the reserve");
            gm.Weapons.StartReload();
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(30, gm.Inventory.Count(ammoDef), "a reload has nothing to take");

            // a gun picked up nearly empty is full in the hands, and the reserve stays
            var uzi = Give("uzi");
            uzi.ammo = 3;
            gm.Weapons.Equip(gm.Inventory.IndexOf(uzi));
            yield return null;
            yield return null;
            Assert.AreEqual(uzi.MagSize, uzi.ammo, "the held gun's magazine is kept full");
            Assert.AreEqual(30, gm.Inventory.Count(ammoDef));

            gm.Stats.GodMode = false;
            Assert.AreEqual("INFINITE AMMO", DevOptions.HudText(gm.Stats), "alone in the corner without god mode");
            gm.Stats.GodMode = true;

            DevOptions.ToggleInfiniteAmmo();
            Assert.IsFalse(DevOptions.InfiniteAmmo);
            gm.Weapons.Fire();
            Assert.AreEqual(uzi.MagSize - 1, uzi.ammo, "off again: shots use rounds");
            Assert.AreEqual("GOD MODE", DevOptions.HudText(gm.Stats));
        }

        // =============================================================================== helpers
        /// <summary>Renders the main camera to Logs/Shots/&lt;name&gt;.png and returns the mean brightness of the lower
        /// middle of the picture (where a beam lands on the street). The pixels are kept for <see cref="Saturation"/>.</summary>
        static float Capture(string name, Camera cam = null, int w = 1280, int h = 720)
        {
            if (!cam) cam = Camera.main;
            if (!cam) return 0f;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = old;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            lastPixels = tex.GetPixels32();
            lastW = w; lastH = h;
            // the road ahead, left of the gun hand (the sleeve fills the lower right)
            float sum = 0f; int n = 0;
            for (int y = h / 8; y < h / 2; y += 4)
                for (int x = w / 4; x < w / 2; x += 4) { var p = lastPixels[y * w + x]; sum += (p.r + p.g + p.b) / (3f * 255f); n++; }
            Object.Destroy(rt);
            Object.Destroy(tex);
            return n > 0 ? sum / n : 0f;
        }

        static Color32[] lastPixels;
        static int lastW, lastH;

        /// <summary>Mean brightness of a region of the last captured picture, in fractions of its size (y from the bottom).</summary>
        static float RegionMean(float x0, float x1, float y0, float y1)
        {
            if (lastPixels == null) return 0f;
            float sum = 0f; int n = 0;
            for (int y = (int)(y0 * lastH); y < (int)(y1 * lastH); y += 2)
                for (int x = (int)(x0 * lastW); x < (int)(x1 * lastW); x += 2) { var p = lastPixels[y * lastW + x]; sum += (p.r + p.g + p.b) / (3f * 255f); n++; }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>Mean HSV saturation of the last captured picture (every 4th pixel).</summary>
        static float Saturation()
        {
            if (lastPixels == null) return 0f;
            float sum = 0f; int n = 0;
            for (int i = 0; i < lastPixels.Length; i += 4)
            {
                var p = lastPixels[i];
                Color.RGBToHSV(p, out _, out float sat, out float v);
                if (v < 0.04f) continue;     // black has no colour to lose
                sum += sat; n++;
            }
            return n > 0 ? sum / n : 0f;
        }
    }
}
