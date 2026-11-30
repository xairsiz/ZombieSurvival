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

            // the HUD in a fight on the street
            if (gm.StreetSpawn) gm.Player.Teleport(gm.StreetSpawn.position, gm.StreetSpawn.eulerAngles.y);
            yield return Wait(0.6f);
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
            File.WriteAllText(Path.Combine(dir, "hud_cost.txt"), $"ui_ms_per_frame={HUD.GuiMsPerFrame.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}\nfps={(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("0", System.Globalization.CultureInfo.InvariantCulture)}\n");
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
            if (cab)
            {
                cab.emptyChance = 0f; cab.minItems = 3; cab.maxItems = 4;
                var stand = cab.transform.position + cab.transform.forward * 1.3f;
                gm.Player.Teleport(stand, Quaternion.LookRotation(-cab.transform.forward).eulerAngles.y);
                yield return Wait(1.0f);
                yield return Shot("12_prompt");
                cab.Interact(gm.Interactor);
                yield return Wait(0.7f);
                yield return Shot("13_container");
                gm.InventoryOpen = false;
                yield return Wait(0.3f);
            }

            // the inventory and its tabs
            gm.InventoryOpen = true;
            hud.SelectedSlot = gm.Weapons.EquippedSlot;
            yield return Wait(0.6f);
            yield return Shot("14_inventory");
            hud.MasteryTab = true;
            yield return Wait(0.5f);
            yield return Shot("15_mastery");
            gm.CraftingTab = true;
            yield return Wait(0.5f);
            yield return Shot("16_crafting");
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
