using System.Collections;
using System.IO;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Dev tool: start a build with "-autoshot" and it captures the HUD / inventory / mastery screens
    /// into a "Shots" folder next to the exe, then quits. Handy for checking UI changes without playing.
    /// </summary>
    public class DevAutoShot : MonoBehaviour
    {
        public static bool Requested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autoshot") >= 0;

        IEnumerator Start()
        {
            var gm = GameManager.I;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Shots");
            Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(3f);

            // title screen and settings
            gm.InMenu = true;
            yield return new WaitForSecondsRealtime(2.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "title.png"));
            yield return new WaitForSecondsRealtime(0.4f);
            gm.ShowSettings = true;
            yield return new WaitForSecondsRealtime(0.4f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "settings.png"));
            yield return new WaitForSecondsRealtime(0.4f);
            gm.ShowSettings = false;
            gm.InMenu = false;
            yield return new WaitForSeconds(1f);
            // where the game starts
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "safehouse.png"));
            yield return new WaitForSeconds(0.4f);
            if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
            yield return new WaitForSeconds(0.6f);

            gm.Mastery.saveToDisk = false;
            gm.GiveTestKit();
            var ak = gm.database.Get<WeaponDefinition>("ak47");
            gm.Mastery.SetLevel(ak, 7);
            gm.Mastery.AddXp(ak, 180, "Headshot kill");
            int akSlot = -1;
            for (int i = 0; i < gm.Inventory.Capacity; i++) if (gm.Inventory.Get(i)?.def == ak) { akSlot = i; break; }
            gm.Weapons.Equip(akSlot);
            akSlot = gm.Weapons.EquippedSlot;   // equipping from the backpack moves it to a quick slot
            gm.Stats.hunger = 64f; gm.Stats.thirst = 38f; gm.Stats.health = 72f;
            yield return new WaitForSeconds(1.2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_ingame.png"));
            yield return new WaitForSeconds(0.5f);

            var hud = FindFirstObjectByType<HUD>();
            gm.InventoryOpen = true;
            hud.SelectedSlot = akSlot;
            yield return new WaitForSeconds(0.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_inventory.png"));
            yield return new WaitForSeconds(0.5f);

            hud.MasteryTab = true;
            yield return new WaitForSeconds(0.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_mastery.png"));
            yield return new WaitForSeconds(0.5f);

            gm.InventoryOpen = false;
            gm.ShowHelp = true;
            yield return new WaitForSeconds(0.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_help.png"));
            yield return new WaitForSeconds(0.8f);
            gm.ShowHelp = false;

            // every weapon in first person: at the hip, and aimed for guns (the AK goes back in its slot afterwards)
            gm.Stats.GodMode = true;
            var vmDir = Path.Combine(dir, "viewmodels");
            Directory.CreateDirectory(vmDir);
            var saved = gm.Inventory.TakeAt(akSlot);
            foreach (var w in gm.database.Weapons)
            {
                if (!w || w.weaponClass == WeaponClass.Unarmed) continue;
                gm.Inventory.TryAdd(new ItemStack(w));
                int slot = -1;
                for (int i = 0; i < gm.Inventory.Capacity; i++) if (gm.Inventory.Get(i)?.def == w) { slot = i; break; }
                if (slot < 0) continue;
                gm.Weapons.Equip(slot);
                yield return new WaitForSeconds(0.9f);
                ScreenCapture.CaptureScreenshot(Path.Combine(vmDir, w.id + "_hip.png"));
                yield return null;
                if (w.IsFirearm)
                {
                    gm.Weapons.DevForceAim = true;
                    yield return new WaitForSeconds(Mathf.Max(0.6f, w.adsTime * 3f));
                    ScreenCapture.CaptureScreenshot(Path.Combine(vmDir, w.id + "_ads.png"));
                    yield return null;
                    gm.Weapons.DevForceAim = false;
                    yield return new WaitForSeconds(0.3f);
                }
                var held = gm.Weapons.EquippedStack;
                gm.Weapons.Equip(-1);
                int at = gm.Inventory.IndexOf(held);
                if (at >= 0) gm.Inventory.TakeAt(at);
            }
            if (saved != null) { gm.Inventory.TryAdd(saved); akSlot = gm.Inventory.IndexOf(saved); gm.Weapons.Equip(akSlot); }
            yield return new WaitForSeconds(0.5f);

            // storage tab: search the nearest cabinet
            gm.Stats.GodMode = true;
            LootContainer cab = null;
            float best = float.MaxValue;
            foreach (var c in FindObjectsByType<LootContainer>(FindObjectsSortMode.None))
            {
                if (c is CorpseLoot || c.containerName != "Kitchen Cabinet") continue;
                float d = (c.transform.position - gm.Player.transform.position).sqrMagnitude;
                if (d < best) { best = d; cab = c; }
            }
            if (cab)
            {
                cab.emptyChance = 0f; cab.minItems = 3; cab.maxItems = 4; cab.weaponPartsChance = 1f;
                var stand = cab.transform.position + cab.transform.forward * 1.3f;
                gm.Player.Teleport(stand, Quaternion.LookRotation(-cab.transform.forward).eulerAngles.y);
                yield return new WaitForSeconds(0.6f);
                cab.Interact(gm.Interactor);
                yield return new WaitForSeconds(0.6f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_container.png"));
                yield return new WaitForSeconds(0.5f);
                gm.InventoryOpen = false;
            }

            // crafting tab at the nearest workbench, with materials for a few recipes
            CraftingStation bench = null; float bd = float.MaxValue;
            foreach (var st in CraftingStation.All)
            {
                float d = (st.transform.position - gm.Player.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; bench = st; }
            }
            if (bench)
            {
                foreach (var id in new[] { "wood_planks", "nails", "scrap_metal", "duct_tape", "cloth", "gunpowder" })
                {
                    var def = gm.database.Get(id);
                    if (def) gm.Inventory.TryAdd(new ItemStack(def, 6));
                }
                gm.Player.Teleport(bench.transform.position + bench.transform.forward * 1.6f, Quaternion.LookRotation(-bench.transform.forward).eulerAngles.y);
                yield return new WaitForSeconds(0.8f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "workbench_world.png"));
                yield return new WaitForSeconds(0.4f);
                gm.OpenStation(bench);
                yield return new WaitForSeconds(0.6f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_crafting.png"));
                yield return new WaitForSeconds(0.4f);
                gm.InventoryOpen = false;
            }

            // night with the flashlight on
            if (DayNightCycle.I)
            {
                if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
                DayNightCycle.I.SetHour(23f);
                Flashlight.DevAlwaysAvailable = true;
                if (Flashlight.I && !Flashlight.I.On) Flashlight.I.Toggle();
                yield return new WaitForSeconds(1.5f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_night.png"));
                yield return new WaitForSeconds(0.5f);
                if (Flashlight.I && Flashlight.I.On) Flashlight.I.Toggle();
                DayNightCycle.I.SetHour(16.5f);
            }

            // behind the wheel of the nearest car that runs, one with a cockpit when there is one (VEH005, UI003):
            // getting in, the hand on the key, the cockpit on the move, the lever and pedals, the chase view's gauges
            {
                Vehicle car = null; float cd = float.MaxValue;
                foreach (var v in FindObjectsByType<Vehicle>(FindObjectsSortMode.None))
                {
                    float d = (v.transform.position - gm.Player.transform.position).sqrMagnitude * (v.Cockpit ? 0.001f : 1f);
                    if (d < cd) { cd = d; car = v; }
                }
                if (car)
                {
                    car.partsNeeded = 0; car.fuel = 0.8f; car.condition = 0.9f;
                    float side = car.Cockpit && car.Cockpit.rightHandDrive ? 2.2f : -2.2f;
                    gm.Player.Teleport(car.transform.position + car.transform.right * side, car.transform.eulerAngles.y - 90f * Mathf.Sign(side));
                    yield return new WaitForSeconds(0.5f);
                    car.SetCockpitView(true);
                    car.Interact(gm.Interactor);
                    if (car.Cockpit)
                    {
                        yield return new WaitForSeconds(0.45f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(dir, "car_getting_in.png"));
                        yield return new WaitForSeconds(Cockpit.KeyAt + 0.25f - 0.45f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(dir, "car_key.png"));
                        yield return new WaitForSeconds(Cockpit.DoneAt - Cockpit.KeyAt);
                    }
                    car.devThrottle = 1f;
                    yield return new WaitForSeconds(2.2f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, car.Cockpit ? "cockpit_driving.png" : "driving.png"));
                    yield return new WaitForSeconds(0.3f);
                    if (car.Cockpit)
                    {
                        car.DevLook(car.Cockpit.rightHandDrive ? -30f : 30f, 48f);
                        yield return new WaitForSeconds(0.3f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(dir, "cockpit_lever_pedals.png"));
                        yield return new WaitForSeconds(0.3f);
                        car.DevLook(0f, 0f);
                        car.SetCockpitView(false);
                        yield return new WaitForSeconds(1.2f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(dir, "driving.png"));
                        yield return new WaitForSeconds(0.3f);
                        car.SetCockpitView(true);
                    }
                    car.devThrottle = 0f;
                    car.Exit();
                    yield return new WaitForSeconds(0.4f);
                }
            }

            // performance at the spawn on Woodfield Street
            if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
            gm.ShowFps = true;
            // uncapped for the measurement (the game's default cap of 60 would hide the headroom)
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            yield return new WaitForSeconds(3f);
            float t = 0f, worst = 0f; int frames = 0;
            var dts = new System.Collections.Generic.List<float>(1024);
            while (t < 6f)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                t += dt; frames++; dts.Add(dt);
                worst = Mathf.Max(worst, dt);
            }
            dts.Sort();
            float p99 = dts[Mathf.Clamp(Mathf.CeilToInt(dts.Count * 0.99f) - 1, 0, dts.Count - 1)];
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "hud_fps.png"));
            File.WriteAllText(Path.Combine(dir, "perf.txt"),
                $"avg_fps={frames / t:0.0}\nlow1pct_fps={1f / p99:0.0}\nworst_frame_ms={worst * 1000f:0.0}\nzombies={Zombie.All.Count}\nresolution={Screen.width}x{Screen.height}\ngpu={SystemInfo.graphicsDeviceName}\nuncapped=true\n");
            GameSettings.Apply();
            yield return new WaitForSeconds(0.8f);
            Application.Quit();
        }
    }
}
