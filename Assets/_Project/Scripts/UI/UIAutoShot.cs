using System.Collections;
using System.IO;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Dev tool for the UI: start a player build with "-uishots" and it walks every screen (splash, first run, title,
    /// settings tabs, credits, opening card, loading, the HUD in several states, prompt, container, inventory, mastery,
    /// crafting, pause, confirm, section card, controls card, Immersed HUD, crescendo banner, death) and saves a
    /// screenshot of each into Shots/ui/&lt;resolution&gt; next to the exe, then quits. It never writes the player's
    /// settings, weapon mastery, skills or hitch log.
    /// </summary>
    public class UIAutoShot : MonoBehaviour
    {
        public static bool Requested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-uishots") >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindAnyObjectByType<UIAutoShot>()) return;
            GameSettings.NoSave = true;
            new GameObject("UIAutoShot").AddComponent<UIAutoShot>();
        }

        string dir;

        /// <summary>The capture happens at the end of the frame, so nothing may change until two frames later
        /// (the first run's shots each showed the next screen).</summary>
        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null;
            yield return null;
        }

        static WaitForSecondsRealtime Wait(float s) => new WaitForSecondsRealtime(s);

        /// <summary>Moves the player onto the navmesh near a point, with damage off until it has landed.</summary>
        static IEnumerator SafeTeleport(GameManager gm, Vector3 at, float yaw, Transform lookAt = null)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 30f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            bool god = gm.Stats.GodMode;
            gm.Stats.GodMode = true;
            gm.Player.Teleport(at, yaw);
            yield return Wait(1.2f);
            // face what the shot is about (the navmesh point can sit off to one side of the spot asked for)
            if (lookAt)
            {
                var c = lookAt.position + Vector3.up * 0.5f;
                foreach (var col in lookAt.GetComponentsInChildren<Collider>()) { c = col.bounds.center; break; }
                gm.Player.LookAt(c);
                yield return Wait(0.3f);
            }
            gm.Stats.GodMode = god;
        }

        IEnumerator Start()
        {
            dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Shots", "ui", $"{Screen.width}x{Screen.height}");
            Directory.CreateDirectory(dir);
            GameManager gm = null;
            HUD hud = null;
            while (!(gm = GameManager.I) || !(hud = HUD.I)) yield return null;
            // nothing this run does may touch the owner's saved progress
            if (gm.Mastery) gm.Mastery.saveToDisk = false;
            if (gm.Skills) gm.Skills.saveToDisk = false;
            yield return null;
            var hitches = gm.GetComponent<HitchLog>();   // the owner's hitch log is for real play sessions
            if (hitches) Destroy(hitches);
            Flashlight.DevAlwaysAvailable = true;
            // the tour shows the Survivor layout whatever the player's own choice is (NoSave: it is not written back)
            GameSettings.HudPreset = 0;

            // front end
            yield return Wait(1.3f);
            yield return Shot("01_splash");
            hud.DevShowScreen(1);
            yield return Wait(1.0f);
            yield return Shot("02_first_run");
            hud.DevShowScreen(2);
            yield return Wait(4.5f);
            yield return Shot("03_title");
            yield return Wait(13f);
            yield return Shot("03b_title_second_shot");
            gm.ShowSettings = true;
            for (int i = 0; i < 6; i++)
            {
                hud.DevSettingsTab = i;
                yield return Wait(0.5f);
                yield return Shot($"04_settings_{i}");
            }
            gm.ShowSettings = false;
            hud.DevShowCredits(true);
            yield return Wait(7f);
            yield return Shot("05_credits");
            hud.DevShowCredits(false);

            // a new game: opening card, loading, the start
            hud.DevShowScreen(3);
            yield return Wait(4.6f);
            yield return Shot("06_opening_card");
            hud.DevSkipOpening();
            yield return Wait(2.0f);
            yield return Shot("07_loading");
            yield return Wait(3.0f);
            yield return Shot("07b_loading_ready");
            hud.DevFinishLoading();
            yield return Wait(2.2f);
            yield return Shot("08_start_safehouse");
            yield return Wait(3f);

            // the HUD in a fight on the street (on the navmesh, with no fall damage while landing: a spawn point
            // left above a rebuilt street once killed the player before the first HUD shot)
            if (gm.StreetSpawn) yield return SafeTeleport(gm, gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
            gm.GiveTestKit();
            var ak = gm.database.Get<WeaponDefinition>("ak47");
            gm.Mastery.SetLevel(ak, 7);
            int akSlot = -1;
            for (int i = 0; i < gm.Inventory.Capacity; i++) if (gm.Inventory.Get(i)?.def == ak) { akSlot = i; break; }
            gm.Weapons.Equip(akSlot);
            gm.Stats.hunger = 64f; gm.Stats.thirst = 38f; gm.Stats.health = 78f;
            yield return Wait(1.2f);
            var beans = gm.database.Get("canned_beans");
            var water = gm.database.Get("water_bottle");
            if (beans) GameManager.Notify($"+ {beans.displayName} x2", UIStyles.Text);
            if (water) GameManager.Notify($"+ {water.displayName}", UIStyles.Text);
            GameManager.Notify("Something is moving in the shop behind you.", UIStyles.Accent);
            var p = gm.Player.transform;
            gm.Stats.TakeDamage(9f, p.position + p.right * 3f - p.forward * 1f, 1f);
            yield return Wait(0.35f);
            yield return Shot("09_hud_hit");
            yield return Wait(4f);
            yield return Shot("10_hud_calm");
            // what the full HUD costs on the main thread, every OnGUI pass of a frame added up
            File.WriteAllText(Path.Combine(dir, "hud_cost.txt"), $"ui_ms_per_frame={HUD.GuiMsPerFrame.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}\nfps={(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("0", System.Globalization.CultureInfo.InvariantCulture)}\n{HUD.SectionReport()}");
            // rework 2: the status icons in play, low on food and bleeding, and dire
            var s = gm.Stats;
            s.health = 72f; s.hunger = 52f; s.thirst = 30f; s.bleeding = false;
            yield return Wait(1.6f);
            yield return Shot("rw2_01_hud_play");
            s.hunger = 14f; s.thirst = 31f; s.bleeding = true; s.health = 44f;
            yield return Wait(0.45f);
            yield return Shot("rw2_02_hud_hungry_bleeding_change");
            yield return Wait(3.6f);
            yield return Shot("rw2_03_hud_hungry_bleeding");
            s.hunger = 0f; s.thirst = 6f; s.health = 18f;
            s.TrySpendStamina(s.stamina);
            yield return Wait(1.1f);
            yield return Shot("rw2_04_hud_dire");
            GameSettings.ChipSize = 3;   // the extra-large status icons (NoSave: not written to the player's prefs)
            yield return Wait(0.3f);
            yield return Shot("rw2_04b_hud_dire_xl_icons");
            GameSettings.ChipSize = 1;
            File.AppendAllText(Path.Combine(dir, "hud_cost.txt"), $"ui_ms_per_frame_five_status_icons={HUD.GuiMsPerFrame.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}\n{HUD.SectionReport()}");
            s.health = 80f; s.hunger = 70f; s.thirst = 66f; s.bleeding = false; s.stamina = s.maxStamina;
            yield return Wait(0.5f);

            var st = gm.Weapons.EquippedStack;
            if (st != null) st.ammo = 4;
            gm.Stats.health = 14f;
            yield return Wait(0.8f);
            yield return Shot("11_hud_critical_low_ammo");
            gm.Stats.health = 80f; gm.Stats.bleeding = false;
            if (st != null) st.ammo = st.MagSize;

            // a cupboard: the prompt, then the container
            LootContainer cab = null;
            float best = float.MaxValue;
            foreach (var c in FindObjectsByType<LootContainer>())
            {
                if (c is CorpseLoot || c.containerName != "Kitchen Cabinet") continue;
                float d = (c.transform.position - p.position).sqrMagnitude;
                if (d < best) { best = d; cab = c; }
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            IEnumerator Hover(int kind, int index)
            {
                if (mouse != null && hud.DevCellScreen(kind, index, out var sp)) mouse.WarpCursorPosition(sp);
                yield return Wait(0.5f);
            }
            int FindSlot(System.Func<ItemStack, bool> pick, int from = Inventory.HotbarSize)
            {
                for (int i = from; i < gm.Inventory.Capacity; i++) { var it = gm.Inventory.Get(i); if (it != null && pick(it)) return i; }
                return -1;
            }
            if (cab)
            {
                cab.emptyChance = 0f; cab.minItems = 5; cab.maxItems = 6;
                var stand = cab.transform.position + cab.transform.forward * 1.3f;
                yield return SafeTeleport(gm, stand, Quaternion.LookRotation(-cab.transform.forward).eulerAngles.y, cab.transform);
                yield return Shot("12_prompt");
                cab.Interact(gm.Interactor);
                hud.SelectedSlot = gm.Weapons.EquippedSlot;
                if (mouse != null) mouse.WarpCursorPosition(new Vector2(Screen.width * 0.5f, 8f));
                yield return Wait(0.8f);
                yield return Shot("rw2_05_inventory_container");
                yield return Hover(1, 0);
                yield return Shot("rw2_06_tooltip_container_item");
                int bagGun = FindSlot(it => it.IsFirearm);
                if (bagGun >= 0) { yield return Hover(0, bagGun); yield return Shot("rw2_07_tooltip_weapon"); }
                int food = FindSlot(it => it.def is ConsumableDefinition);
                if (food >= 0)
                {
                    hud.DevOpenMenu(food);
                    yield return Wait(0.4f);
                    yield return Shot("rw2_08_context_menu");
                    hud.DevCloseMenu();
                    hud.DevDrag(food);
                    yield return Hover(1, 3);
                    yield return Shot("rw2_09_drag_to_container");
                    hud.DevDragEnd();
                }
                gm.InventoryOpen = false;
                yield return Wait(0.3f);
            }

            // the inventory without a container: a few things on the ground, a food card, then the other pages
            for (int k = 0; k < 3; k++)
            {
                int drop = FindSlot(it => !it.IsWeapon && it.def is not BackpackDefinition);
                if (drop >= 0) ItemActions.Drop(drop);
            }
            yield return Wait(1.2f);
            gm.InventoryOpen = true;
            int beanSlot = FindSlot(it => it.def is ConsumableDefinition, 0);
            hud.SelectedSlot = beanSlot >= 0 ? beanSlot : gm.Weapons.EquippedSlot;
            if (mouse != null) mouse.WarpCursorPosition(new Vector2(Screen.width * 0.5f, 8f));
            yield return Wait(0.6f);
            yield return Shot("rw2_10_inventory_ground");
            yield return Hover(0, gm.Weapons.EquippedSlot);
            hud.SelectedSlot = gm.Weapons.EquippedSlot;
            yield return Wait(0.3f);
            yield return Shot("rw2_11_card_weapon_tooltip");
            if (mouse != null) mouse.WarpCursorPosition(new Vector2(Screen.width * 0.5f, 8f));
            hud.MasteryTab = true;
            yield return Wait(0.5f);
            yield return Shot("15_mastery");
            foreach (var id in new[] { "cloth", "duct_tape", "wood_planks", "nails", "scrap_metal" })
            {
                var d = gm.database.Get(id);
                if (d) gm.Inventory.TryAdd(new ItemStack(d, d.maxStack));
            }
            gm.CraftingTab = true;
            yield return Wait(0.6f);
            yield return Shot("rw2_12_crafting");
            gm.CraftingTab = false;
            hud.MasteryTab = false;
            gm.InventoryOpen = false;
            yield return Wait(0.4f);

            // pause, settings from the pause, a confirm dialog
            gm.Paused = true;
            yield return Wait(0.6f);
            yield return Shot("17_pause");
            gm.ShowSettings = true;
            hud.DevSettingsTab = 4;
            yield return Wait(0.5f);
            yield return Shot("18_pause_settings");
            gm.ShowSettings = false;
            hud.DevConfirmQuitToMenu();
            yield return Wait(0.5f);
            yield return Shot("19_confirm");
            hud.DevCloseConfirm();
            gm.Paused = false;
            yield return Wait(0.5f);

            // a section card, the controls card, the Immersed layout, a crescendo banner
            hud.ShowSectionCard(4);
            yield return Wait(1.6f);
            yield return Shot("20_section_card");
            yield return Wait(5f);
            gm.ShowHelp = true;
            yield return Wait(0.5f);
            yield return Shot("21_controls_card");
            gm.ShowHelp = false;
            GameSettings.HudPreset = 1;
            yield return Wait(5.5f);
            yield return Shot("22_hud_immersed");
            GameSettings.HudPreset = 0;
            if (ZombieDirector.I) ZombieDirector.I.AnnounceText("A HORDE IS COMING  ·  FIND COVER");
            yield return Wait(0.7f);
            yield return Shot("23_crescendo_banner");
            yield return Wait(4f);

            // death
            gm.Stats.GodMode = false;
            gm.Stats.TakeDamage(999f, p.position + p.forward * 2f, 0f);
            yield return Wait(2.6f);
            yield return Shot("24_death");
            yield return Wait(0.6f);
            Application.Quit();
        }
    }
}
