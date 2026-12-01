using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Wt = ZS.UIStyles.Weight;

namespace ZS
{
    /// <summary>
    /// The front end and the full-screen screens (remaster 2026-11-30): splash, one-page first-run setup, title screen
    /// over a slow cinematic camera at dusk, the opening card and loading screen of a new game, settings (display,
    /// graphics, audio, controls, interface, key list), pause, credits roll, death, the controls card, confirm
    /// dialogs and fades through black. All motion runs on unscaled time: the world is frozen behind every menu.
    /// </summary>
    public partial class HUD
    {
        enum MenuScreen { None, Splash, FirstRun, Title, Loading }
        MenuScreen menu = MenuScreen.None;
        float menuScreenAt;
        bool booted, sessionStarted, showCredits;
        float creditsAt, creditsWheel;
        int settingsTab;
        static bool newGameOnLoad, openingSeen;

        // fades through black
        float fadeAlpha = 1f, fadeTarget;
        System.Action fadeMid;

        // confirm dialog
        string confirmTitle, confirmBody, confirmYes;
        System.Action confirmAction;
        bool confirmFromPause;

        // loading
        float loadAt;
        int tipIndex;
        bool loadFinishing;
        const float OpeningLen = 7f, LoadMinRead = 6f;
        /// <summary>Seconds the loading bar takes to fill after the opening card.</summary>
        public const float LoadLen = 3.6f;

        // menu camera and sound
        Camera menuCam;
        AudioSource menuMusic, menuBed;
        float menuTime, menuAudioFade = 1f;
        float savedHour = -1f;
        struct Shot { public Vector3 p0, p1, l0, l1; public float fov; public string caption; }
        readonly List<Shot> shots = new List<Shot>();
        Shot loadShot;
        bool haveLoadShot;
        const float ShotLen = 15f;
        // just before sunset (20:20 with the current cycle): the sun is down to its last few degrees and the ambient
        // light is going blue, but still short of the night threshold, which sits at the middle of the sunset blend
        // (crossing it would fire the "night falls" announcement and its stinger, and "dawn" on the way back)
        static float MenuHour => DayNightCycle.I ? DayNightCycle.I.sunsetHour - 0.15f : 20.35f;

        float Now => Time.unscaledTime;

        /// <summary>Screens a dev tool can drive (UIAutoShot): 0 splash, 1 first run, 2 title, 3 loading.</summary>
        public void DevShowScreen(int s)
        {
            menu = s == 0 ? MenuScreen.Splash : s == 1 ? MenuScreen.FirstRun : s == 2 ? MenuScreen.Title : MenuScreen.Loading;
            menuScreenAt = Now;
            if (menu == MenuScreen.Loading) { loadAt = openingSeen ? Now - OpeningLen : Now; loadFinishing = false; tipIndex = UIContent.TipFor(0); }
            fadeAlpha = 0f; fadeTarget = 0f; fadeMid = null;
        }
        public void DevShowCredits(bool on) { showCredits = on; creditsAt = Now; creditsWheel = 0f; }
        public int DevSettingsTab { get => settingsTab; set => settingsTab = value; }
        public void DevConfirmQuitToMenu() => AskQuitToMenu();
        public void DevCloseConfirm() => CloseConfirm();
        public void DevFinishLoading() => FinishLoading();
        public void DevSkipOpening() { openingSeen = true; loadAt = Now - OpeningLen; }

        // =====================================================================================
        void UpdateMenuState()
        {
            if (!booted)
            {
                booted = true;
                GameSettings.Load();
                if (gm.InMenu)
                {
                    fadeAlpha = 1f;
                    if (newGameOnLoad) { newGameOnLoad = false; sessionStarted = false; EnterLoading(); }
                    else { menu = MenuScreen.Splash; menuScreenAt = Now; fadeTarget = 0f; }
                }
                else { menu = MenuScreen.None; fadeAlpha = 0f; }
            }
            if (gm.InMenu && menu == MenuScreen.None) { menu = MenuScreen.Title; menuScreenAt = Now; }
            if (!gm.InMenu && menu != MenuScreen.None) { menu = MenuScreen.None; showCredits = false; }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool any = (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;

            if (confirmAction != null && (esc || (confirmFromPause && !gm.Paused))) { CloseConfirm(); return; }
            if (menu == MenuScreen.Splash && fadeMid == null && (Now - menuScreenAt > 3.1f || (any && Now - menuScreenAt > 0.3f)))
                StartFade(() => { menu = GameSettings.FirstRunDone ? MenuScreen.Title : MenuScreen.FirstRun; menuScreenAt = Now; });
            if (menu == MenuScreen.Title && showCredits && esc) showCredits = false;
            if (menu == MenuScreen.Loading && fadeMid == null)
            {
                float t = Now - loadAt;
                if (!openingSeen)
                {
                    if (t > OpeningLen || (any && t > 0.4f)) { openingSeen = true; loadAt = Now - OpeningLen; }
                }
                else if (!loadFinishing && LoadDone && (Now - loadAt - OpeningLen > LoadMinRead || any)) FinishLoading();
            }
        }

        void StartFade(System.Action mid)
        {
            fadeMid = mid;
            fadeTarget = 1f;
        }

        void UpdateFade()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            if (fadeTarget > 0.5f)
            {
                fadeAlpha = Mathf.MoveTowards(fadeAlpha, 1f, dt / 0.35f);
                if (fadeAlpha >= 1f)
                {
                    var a = fadeMid;
                    fadeMid = null;
                    fadeTarget = 0f;
                    a?.Invoke();
                }
            }
            else fadeAlpha = Mathf.MoveTowards(fadeAlpha, 0f, dt / 0.7f);
        }

        void DrawFadeOverlay()
        {
            if (fadeAlpha > 0.001f) UIStyles.Rect(new Rect(-10, -10, W + 20, H + 20), new Color(0, 0, 0, fadeAlpha));
        }

        // =====================================================================================
        // flow actions
        void EnterLoading()
        {
            menu = MenuScreen.Loading;
            menuScreenAt = Now;
            loadAt = openingSeen ? Now - OpeningLen : Now;   // the opening card plays once per launch
            loadFinishing = false;
            tipIndex = UIContent.TipFor(Mathf.Max(0, UIContent.SectionAt(gm.firstSpawn ? gm.firstSpawn.position : gm.Player.transform.position)));
        }

        void NewGame()
        {
            if (sessionStarted)
                Confirm("Start a new game?", "Your current run ends here. The town, your kit and the clock all start again.", "New game", false, () =>
                {
                    newGameOnLoad = true;
                    StartFade(() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex));
                });
            else StartFade(EnterLoading);
        }

        void FinishLoading()
        {
            loadFinishing = true;
            StartFade(() =>
            {
                menu = MenuScreen.None;
                gm.InMenu = false;
                gm.ShowSettings = false;
                sessionStarted = true;
                ShowSectionCard(Mathf.Max(0, UIContent.SectionAt(gm.Player.transform.position)));
                ShowObjective("Find food, water and a weapon", "Start with the crate in the safehouse.", 75f);
                hotbarActive = Time.time;
            });
        }

        void ContinueGame() => StartFade(() => { gm.InMenu = false; gm.ShowSettings = false; menu = MenuScreen.None; });

        void AskQuitToMenu() => Confirm("Quit to the main menu?", "The world waits where you left it. Continue picks up from here.", "Quit to menu", true, () =>
            StartFade(() => { gm.Paused = false; gm.ShowSettings = false; gm.InMenu = true; sessionStarted = true; menu = MenuScreen.Title; menuScreenAt = Now; }));

        void AskQuitToDesktop(bool fromPause) => Confirm("Quit to desktop?", sessionStarted || fromPause ? "Anything not in your pack stays where it is. Your settings and weapon mastery are kept." : "See you in the valley.", "Quit", fromPause, Quit);

        void Confirm(string title, string body, string yes, bool fromPause, System.Action action)
        {
            confirmTitle = title; confirmBody = body; confirmYes = yes; confirmAction = action; confirmFromPause = fromPause;
            AudioFX.Play2D("ui_click", 0.5f, 0.85f);
        }

        void CloseConfirm() { confirmAction = null; }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // =====================================================================================
        // menu camera: slow dolly shots of lit spots at dusk; the music and a wind bed run while the world is paused
        void UpdateMenuCamera()
        {
            if (gm.InMenu)
            {
                menuTime += Time.unscaledDeltaTime;
                menuAudioFade = 1f;
                if (menuCam && !menuCam.enabled)
                {
                    // back to the menu while the last one was still fading out: wake it up again
                    menuCam.enabled = true;
                    menuCam.tag = "MainCamera";
                    if (gm.Player.cam) gm.Player.cam.enabled = false;
                    if (DayNightCycle.I) { savedHour = DayNightCycle.I.Hour; DayNightCycle.I.SetHour(MenuHour); }
                    menuTime = 0f;
                }
                if (!menuCam)
                {
                    var go = new GameObject("MenuCamera") { tag = "MainCamera" };
                    menuCam = go.AddComponent<Camera>();
                    var main = gm.Player.cam;
                    if (main) { menuCam.CopyFrom(main); main.enabled = false; }
                    menuCam.farClipPlane = 600f;
                    var data = go.AddComponent<UniversalAdditionalCameraData>();
                    data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    menuMusic = go.AddComponent<AudioSource>();
                    menuBed = go.AddComponent<AudioSource>();
                    if (AudioFX.Ensure())
                    {
                        var clip = AudioFX.I.Resolve("music_menu", out _);
                        if (clip) { menuMusic.clip = clip; menuMusic.loop = true; menuMusic.ignoreListenerPause = true; menuMusic.volume = 0f; menuMusic.Play(); }
                        var bed = AudioFX.I.Resolve("amb_wind", out _);
                        if (bed) { menuBed.clip = bed; menuBed.loop = true; menuBed.ignoreListenerPause = true; menuBed.volume = 0f; menuBed.Play(); }
                    }
                    BuildShots();
                    // dusk for the menu: the low sun and long shadows; the real clock comes back when you play
                    if (DayNightCycle.I) { savedHour = DayNightCycle.I.Hour; DayNightCycle.I.SetHour(MenuHour); }
                    menuTime = 0f;
                }
                float vol = GameSettings.MasterVolume;
                // the music swells in after a few seconds of wind
                if (menuMusic) menuMusic.volume = Mathf.MoveTowards(menuMusic.volume, 0.5f * GameSettings.MusicVolume * vol * Mathf.Clamp01((menuTime - 2.5f) / 4f), Time.unscaledDeltaTime * 0.3f);
                if (menuBed) menuBed.volume = Mathf.MoveTowards(menuBed.volume, 0.35f * GameSettings.AmbienceVolume * vol, Time.unscaledDeltaTime * 0.3f);
                PlaceMenuCamera();
            }
            else if (menuCam)
            {
                // leaving the menu: the music fades rather than cuts
                menuAudioFade = Mathf.MoveTowards(menuAudioFade, 0f, Time.unscaledDeltaTime / 1.2f);
                if (menuMusic) menuMusic.volume *= menuAudioFade;
                if (menuBed) menuBed.volume *= menuAudioFade;
                if (gm.Player.cam && !gm.Player.cam.enabled)
                {
                    gm.Player.cam.enabled = true;
                    menuCam.enabled = false;
                    menuCam.tag = "Untagged";
                    if (DayNightCycle.I && savedHour >= 0f) { DayNightCycle.I.SetHour(savedHour); savedHour = -1f; }
                }
                if (menuAudioFade <= 0f) { Destroy(menuCam.gameObject); menuCam = null; }
            }
        }

        void BuildShots()
        {
            shots.Clear();
            haveLoadShot = false;
            // section builders can mark their own: an empty "MenuShot_<caption>" looking where the camera should
            var marks = new List<Transform>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (t.name.StartsWith("MenuShot_")) marks.Add(t);
            marks.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var t in marks)
                {
                    var f = t.forward;
                    shots.Add(new Shot { p0 = t.position - f * 3f, p1 = t.position + f * 3f, l0 = t.position + f * 60f, l1 = t.position + f * 60f + t.right * 4f, fov = 52f, caption = t.name.Substring(9).Replace('_', ' ') });
                }
            var street = gm.StreetSpawn;
            if (street)
            {
                Vector3 f = street.forward, r = street.right, c = street.position;
                // low, just above head height, drifting down the middle of the high street towards the spire
                shots.Add(new Shot { p0 = c - f * 9f + r * 1.8f + Vector3.up * 2.6f, p1 = c + f * 4f + r * 1.2f + Vector3.up * 2.2f, l0 = c + f * 45f + Vector3.up * 3.6f, l1 = c + f * 45f - r * 3f + Vector3.up * 3.2f, fov = 54f, caption = "Woodfield Street, Morriston" });
            }
            // the objects keep their map names ("Tabernacle", "Saint John"); the captions use the world's invented
            // names, never a real building's (plan WLD4: the chapel is Bethel Chapel in the game)
            AddLandmarkShot("Tabernacle", 44f, 9f, 13f, "Bethel Chapel, Morriston");
            AddLandmarkShot("Saint John", 40f, 7f, 10f, "The church on Morriston Cross");
            // the loading poster: the chapel spire from street level, low and looking up (a landmark, not a wall)
            var tab = GameObject.Find("Tabernacle");
            if (tab)
            {
                var t = tab.transform;
                Vector3 c = t.position, f = t.forward, r = t.right;
                loadShot = new Shot { p0 = c + f * 52f - r * 18f + Vector3.up * 1.8f, p1 = c + f * 47f - r * 15f + Vector3.up * 1.8f, l0 = c + Vector3.up * 16f + r * 6f, l1 = c + Vector3.up * 15f + r * 5f, fov = 46f, caption = "Bethel Chapel, Morriston" };
                haveLoadShot = true;
            }
            if (shots.Count == 0)
            {
                var a = gm.firstSpawn ? gm.firstSpawn : gm.Player.transform;
                shots.Add(new Shot { p0 = a.position + Vector3.up * 6f - a.forward * 6f, p1 = a.position + Vector3.up * 5f, l0 = a.position + a.forward * 40f, l1 = a.position + a.forward * 40f + a.right * 3f, fov = 55f, caption = "Morriston" });
            }
            if (!haveLoadShot) { loadShot = shots[0]; haveLoadShot = true; }
        }

        void AddLandmarkShot(string name, float dist, float height, float look, string caption)
        {
            var go = GameObject.Find(name);
            if (!go) return;
            var t = go.transform;
            Vector3 c = t.position, f = t.forward, r = t.right;
            shots.Add(new Shot { p0 = c + f * dist + r * dist * 0.45f + Vector3.up * height, p1 = c + f * dist * 0.9f - r * dist * 0.2f + Vector3.up * (height * 0.8f), l0 = c + Vector3.up * look, l1 = c + Vector3.up * (look * 0.9f), fov = 50f, caption = caption });
        }

        string currentCaption;
        float shotBlack;

        void PlaceMenuCamera()
        {
            if (!menuCam || shots.Count == 0) return;
            Shot s;
            float k;
            if (menu == MenuScreen.Loading && haveLoadShot)
            {
                s = loadShot;
                k = Mathf.Clamp01((Now - loadAt) / 20f);
                shotBlack = 0f;
            }
            else
            {
                int i = Mathf.FloorToInt(menuTime / ShotLen) % shots.Count;
                float local = menuTime % ShotLen;
                s = shots[i];
                k = local / ShotLen;
                // through black between shots
                shotBlack = shots.Count > 1 ? Mathf.Max(1f - Mathf.Clamp01(local / 1.2f), 1f - Mathf.Clamp01((ShotLen - local) / 0.9f)) : 0f;
            }
            float e = Mathf.SmoothStep(0f, 1f, k);
            var pos = Vector3.Lerp(s.p0, s.p1, e);
            // never under the ground or inside a wall's foot
            if (Physics.Raycast(pos + Vector3.up * 60f, Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore) && pos.y < hit.point.y + 1.6f)
                pos.y = hit.point.y + 1.6f;
            menuCam.transform.position = pos;
            menuCam.transform.rotation = Quaternion.LookRotation(Vector3.Lerp(s.l0, s.l1, e) - pos);
            menuCam.fieldOfView = s.fov;
            currentCaption = s.caption;
        }

        // =====================================================================================
        // the menu layer
        void DrawMenuLayer()
        {
            switch (menu)
            {
                case MenuScreen.Splash: DrawSplash(); break;
                case MenuScreen.FirstRun: DrawFirstRun(); break;
                case MenuScreen.Loading: DrawLoading(); break;
                default:
                    if (gm.ShowSettings) DrawSettings();
                    else DrawTitleScreen();
                    break;
            }
            if (gm.ShowHelp && menu == MenuScreen.Title) DrawHelp();
            DrawConfirm();
        }

        /// <summary>Film grain and dust over full-screen pages: the grunge map, drifting a little each frame.</summary>
        void Grain(float alpha)
        {
            var off = new Vector2(Mathf.Floor(Now * 12f) * 0.137f % 1f, Mathf.Floor(Now * 12f) * 0.291f % 1f);
            UIStyles.Tiled(new Rect(0, 0, W, H), UIStyles.Grunge, new Color(0.8f, 0.78f, 0.72f, alpha), 1.1f, off);
        }

        void Letterbox(float h)
        {
            UIStyles.Rect(new Rect(0, 0, W, h), Color.black);
            UIStyles.Rect(new Rect(0, H - h, W, h), Color.black);
        }

        void DrawSplash()
        {
            UIStyles.Rect(new Rect(0, 0, W, H), Color.black);
            float t = Now - menuScreenAt;
            float a = Mathf.Clamp01((t - 0.3f) / 0.7f) * Mathf.Clamp01((2.8f - t) / 0.6f);
            string company = string.IsNullOrEmpty(Application.companyName) ? "" : Application.companyName.ToUpperInvariant();
            if (company.Length > 0)
                UIStyles.Tracked(new Rect(0, H * 0.5f - 40, W, 30), company, UIStyles.L, Wt.SemiBold, A(UIStyles.Text, a), 8f, TextAnchor.MiddleCenter, false);
            UIStyles.Tracked(new Rect(0, H * 0.5f, W, 24), "PRESENTS", UIStyles.XS, Wt.Bold, A(UIStyles.Faint, a), 6f, TextAnchor.MiddleCenter, false);
            UIStyles.Tracked(new Rect(0, H - 90, W, 24), "THIS GAME SHOWS GRAPHIC VIOLENCE AND FLASHING LIGHTS", UIStyles.XS, Wt.Bold, A(UIStyles.Faint, a * 0.8f), 3f, TextAnchor.MiddleCenter, false);
        }

        /// <summary>One page, first launch only: brightness, text size, HUD layout, then straight into a new game.</summary>
        void DrawFirstRun()
        {
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.02f, 0.022f, 0.025f, 1f));
            Grain(0.05f);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.8f));
            float t = Ease((Now - menuScreenAt) / 0.6f);
            float x = Mathf.Max(120f, (W - 1240f) * 0.5f), y = 110f + (1f - t) * 12f;
            UIStyles.Tracked(new Rect(x, y, 900, 30), "BEFORE YOU GO IN", UIStyles.XS, Wt.Bold, UIStyles.Accent, 5f, TextAnchor.UpperLeft);
            UIStyles.T(new Rect(x, y + 26, 1100, 60), "Set up the screen", 52, Wt.Bold, UIStyles.Text);
            UIStyles.T(new Rect(x, y + 92, 1000, 30), "Three choices, thirty seconds. Everything here is in Settings later.", UIStyles.M, Wt.Medium, UIStyles.Muted);
            y += 160;
            GUI.changed = false;

            // brightness with its reference marks
            var sheet = new Rect(x, y, 1240, 500);
            UIStyles.Sheet(sheet, 0.95f);
            float cx = sheet.x + 40, cw = sheet.width - 80, cy = sheet.y + 34;
            UIStyles.Header(new Rect(cx, cy, cw, 20), "1  ·  Brightness");
            cy += 32;
            float swatchW = 150f;
            float[] marks = { 0.035f, 0.07f, 0.11f };
            string[] markText = { "Barely visible", "Just visible", "Clearly visible" };
            for (int i = 0; i < 3; i++)
            {
                float g = Mathf.Clamp01(marks[i] * Mathf.Pow(2f, GameSettings.Brightness));
                var sw = new Rect(cx + i * (swatchW + 16), cy, swatchW, 86);
                UIStyles.Rect(sw, new Color(0.012f, 0.012f, 0.014f));
                UIStyles.Tex(new Rect(sw.x + 45, sw.y + 13, 60, 60), UIStyles.Drop, new Color(g, g, g * 1.04f));
                UIStyles.T(new Rect(sw.x, sw.yMax + 4, swatchW, 22), markText[i], UIStyles.S, Wt.SemiBold, UIStyles.Faint, TextAnchor.UpperCenter);
            }
            var sl = new Rect(cx + 3 * (swatchW + 16) + 20, cy + 20, cw - 3 * (swatchW + 16) - 20, 48);
            GameSettings.Brightness = UIStyles.Slider(sl, "Brightness", GameSettings.Brightness * 100f, -100f, 100f, "0", null) / 100f;
            UIStyles.T(new Rect(sl.x + 16, sl.yMax, sl.width, 40), "Raise it until the left mark is barely there.", UIStyles.M - 2, Wt.Medium, UIStyles.Faint);
            cy += 140;

            UIStyles.Header(new Rect(cx, cy, cw, 20), "2  ·  Text and HUD size");
            cy += 30;
            GameSettings.HudScale = UIStyles.Slider(new Rect(cx, cy, cw * 0.62f, 48), "HUD and text size", GameSettings.HudScale * 100f, 85f, 125f, "0'%'", null) / 100f;
            UIStyles.T(new Rect(cx + cw * 0.66f, cy, cw * 0.34f, 48), "Sample:  RELOAD  ·  Find fuel", Mathf.RoundToInt(UIStyles.M * GameSettings.HudScale), Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleLeft, false);
            cy += 76;

            UIStyles.Header(new Rect(cx, cy, cw, 20), "3  ·  HUD layout");
            cy += 32;
            for (int i = 0; i < 2; i++)
            {
                var card = new Rect(cx + i * (cw * 0.5f + 8), cy, cw * 0.5f - 8, 118);
                bool on = GameSettings.HudPreset == i;
                bool hov = card.Contains(Event.current.mousePosition);
                UIStyles.Panel(card, on ? A(UIStyles.Accent, 0.14f) : hov ? UIStyles.RowHover : new Color(1, 1, 1, 0.03f), true);
                UIStyles.Outline(card, on ? UIStyles.Accent : UIStyles.Hairline);
                UIStyles.Tracked(new Rect(card.x + 20, card.y + 14, card.width - 40, 30), GameSettings.HudPresetNames[i].ToUpperInvariant(), UIStyles.L, Wt.Bold, on ? UIStyles.Text : UIStyles.Muted, 3f, TextAnchor.UpperLeft);
                UIStyles.Text2(new Rect(card.x + 20, card.y + 50, card.width - 40, 64), i == 0
                    ? "Everything on screen, all the time: health, ammo, compass, clock and crosshair. The default."
                    : "The screen stays clear. Health and ammo appear when they change; the crosshair only while you aim.",
                    UIStyles.Style(UIStyles.M - 2, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hov) { GameSettings.HudPreset = i; GUI.changed = true; Event.current.Use(); AudioFX.Play2D("ui_click", 0.5f); }
            }
            if (GUI.changed) GameSettings.Apply();

            float by = sheet.yMax + 32;
            if (UIStyles.Btn(new Rect(sheet.xMax - 260, by, 260, 56), "Play", true, 3, UIStyles.L))
            {
                GameSettings.FirstRunDone = true;
                GameSettings.Save();
                StartFade(EnterLoading);
            }
            if (UIStyles.Btn(new Rect(sheet.xMax - 260 - 16 - 220, by, 220, 56), "Main menu", true, 2, UIStyles.M))
            {
                GameSettings.FirstRunDone = true;
                GameSettings.Save();
                StartFade(() => { menu = MenuScreen.Title; menuScreenAt = Now; });
            }
        }

        // ------------------------------------------------------------------ title
        void DrawTitleScreen()
        {
            float t = Now - menuScreenAt;
            // the scene behind: dark on the left where the words are (70% under the list), a vignette, grain, bars
            UIStyles.Shade(new Rect(0, 0, W * 0.6f, H), 0.92f, false);
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.12f));
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.75f));
            Grain(0.05f);
            if (shotBlack > 0.001f) UIStyles.Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, shotBlack));
            Letterbox(46f);

            float x = 120f;
            // the wordmark: worn bone-white letters over a dark smear
            var logo = UIStyles.Title;
            float lw = 760f, lh = logo ? lw * logo.height / logo.width : 125f;
            float ly = H - 300f - 5 * 58f - lh - 70f;
            float la = Ease((t - 0.2f) / 1.2f);
            float flicker = 0.96f + 0.04f * Mathf.PerlinNoise(Now * 3f, 0.3f);
            UIStyles.Tex(new Rect(x - 120, ly - 70, lw + 240, lh + 140), UIStyles.Radial, new Color(UIStyles.Blood.r, UIStyles.Blood.g, UIStyles.Blood.b, 0.28f * la));
            if (logo)
            {
                UIStyles.Tex(new Rect(x + 3, ly + 5, lw, lh), logo, new Color(0, 0, 0, 0.6f * la));
                UIStyles.Tex(new Rect(x, ly, lw, lh), logo, A(UIStyles.Text, la * flicker));
            }
            else UIStyles.Tracked(new Rect(x, ly, lw, lh), GameInfo.Title, UIStyles.Display, Wt.Bold, A(UIStyles.Text, la), 6f, TextAnchor.UpperLeft);
            UIStyles.Rect(new Rect(x + 4, ly + lh + 18, 72 * la, 3), UIStyles.Accent);
            UIStyles.Tracked(new Rect(x + 92, ly + lh + 8, 700, 24), GameInfo.Subtitle, UIStyles.S, Wt.Bold, A(UIStyles.Accent, la), 5f, TextAnchor.UpperLeft);

            if (showCredits) { DrawCredits(x); }
            else
            {
                // the list: bottom-aligned 300 px above the bottom edge
                var items = new List<(string label, System.Action act)>();
                if (sessionStarted) items.Add(("Continue", ContinueGame));
                items.Add(("New game", NewGame));
                items.Add(("Settings", () => { gm.ShowSettings = true; settingsTab = 0; }));
                items.Add(("Credits", () => { showCredits = true; creditsAt = Now; creditsWheel = 0f; }));
                items.Add(("Quit", () => AskQuitToDesktop(false)));
                float rowH = 58f;
                float y = H - 300f - items.Count * rowH;
                bool modal = confirmAction != null || fadeMid != null;
                for (int i = 0; i < items.Count; i++)
                {
                    float ia = Ease((t - 0.5f - i * 0.07f) / 0.5f);
                    var r = new Rect(x - 22 - (1f - ia) * 20f, y + i * rowH, 440, rowH - 6);
                    var old = GUI.color; GUI.color = new Color(1, 1, 1, ia);
                    if (UIStyles.Btn(r, items[i].label, !modal, 0, UIStyles.L + 4)) items[i].act();
                    GUI.color = old;
                    if (items[i].label == "Continue" && r.Contains(Event.current.mousePosition)) DrawContinueCard(new Rect(x + 470, y - 10, 440, 150));
                }
            }

            // corners: input legend bottom-left, version and the shot's place bottom-right
            float by = H - 46f - 40f;
            DrawFooterKeys(x, by, "LMB  SELECT   ·   ESC  BACK   ·   F1  CONTROLS");
            UIStyles.Tracked(new Rect(W - 120 - 600, by - 26, 600, 22), (currentCaption ?? "").ToUpperInvariant(), UIStyles.XS, Wt.Bold, UIStyles.Muted, 2.4f, TextAnchor.MiddleRight);
            UIStyles.Tracked(new Rect(W - 120 - 600, by, 600, 22), GameInfo.Version, UIStyles.XS, Wt.Bold, UIStyles.Faint, 2f, TextAnchor.MiddleRight);
        }

        /// <summary>What Continue takes you back to: day and place, time alive, kills.</summary>
        void DrawContinueCard(Rect r)
        {
            UIStyles.Sheet(r, 0.95f);
            var dn = DayNightCycle.I;
            UIStyles.Tracked(new Rect(r.x + 20, r.y + 16, r.width - 40, 20), "YOUR RUN", UIStyles.XS, Wt.Bold, UIStyles.Accent, 3f, TextAnchor.UpperLeft);
            string day = dn ? $"Day {dn.Day}" : "Day 1";
            string place = string.IsNullOrEmpty(gm.CurrentRegion) ? "Morriston" : gm.CurrentRegion;
            int sec = UIContent.SectionAt(gm.Player.transform.position);
            if (sec >= 0 && place != UIContent.Sections[sec].name) place += ", " + UIContent.Sections[sec].name;
            UIStyles.T(new Rect(r.x + 20, r.y + 42, r.width - 40, 30), day + "  ·  " + place, UIStyles.L, Wt.SemiBold, UIStyles.Text);
            UIStyles.T(new Rect(r.x + 20, r.y + 80, r.width - 40, 26), $"Alive for {FormatTime(gm.AliveTime)}  ·  {gm.Kills} kills", UIStyles.M, Wt.Medium, UIStyles.Muted);
            UIStyles.T(new Rect(r.x + 20, r.y + 108, r.width - 40, 26), gm.Inventory ? $"{CountItems()} items in your pack" : "", UIStyles.M - 2, Wt.Medium, UIStyles.Faint);
        }

        int CountItems()
        {
            int n = 0;
            for (int i = 0; i < gm.Inventory.Capacity; i++) if (gm.Inventory.Get(i) != null) n++;
            return n;
        }

        // ------------------------------------------------------------------ credits roll
        void DrawCredits(float x)
        {
            float t = Now - creditsAt;
            var box = new Rect(W * 0.5f - 40, 90, Mathf.Min(780f, W * 0.5f - 80), H - 240);
            UIStyles.Sheet(box, 1f);
            UIStyles.Tracked(new Rect(box.x + 36, box.y + 24, box.width - 72, 30), "CREDITS", UIStyles.L, Wt.Bold, UIStyles.Text, 4f, TextAnchor.UpperLeft);
            UIStyles.T(new Rect(box.x + 36, box.y + 24, box.width - 72, 30), "WHEEL TO SCROLL", UIStyles.XS, Wt.Bold, UIStyles.Faint, TextAnchor.MiddleRight);
            var view = new Rect(box.x + 36, box.y + 70, box.width - 72, box.height - 94);
            UIStyles.Rect(new Rect(view.x, view.y - 8, view.width, 1), UIStyles.Hairline);
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && box.Contains(e.mousePosition)) { creditsWheel += e.delta.y * 40f; e.Use(); }
            var lines = UIContent.Credits;
            // headings, then each entry as a name over its author and licence
            float HeightOf(UIContent.CreditLine l) => l.kind == 0 ? 62f : l.kind == 2 ? 30f : string.IsNullOrEmpty(l.b) ? 30f : 52f;
            float total = 0f;
            foreach (var l in lines) total += HeightOf(l);
            // starts at the top, rolls slowly, comes round again
            float scroll = Mathf.Repeat(Mathf.Max(0f, t - 1.5f) * 24f + creditsWheel, total + 40f);
            GUI.BeginGroup(view);
            float y = -scroll + 6f;
            for (int pass = 0; pass < 2; pass++, y += 40f)
                foreach (var l in lines)
                {
                    float h = HeightOf(l);
                    if (y + h > -40 && y < view.height + 40)
                    {
                        float edge = Mathf.Clamp01(Mathf.Min(y + 24f, view.height - y) / 50f);
                        if (l.kind == 0)
                        {
                            UIStyles.Rect(new Rect(0, y + 28, 3, 14), A(UIStyles.Accent, edge));
                            UIStyles.Tracked(new Rect(12, y + 22, view.width - 12, 24), l.a.ToUpperInvariant(), UIStyles.S, Wt.Bold, A(UIStyles.Accent, edge), 3f, TextAnchor.UpperLeft, false);
                        }
                        else if (l.kind == 2) UIStyles.T(new Rect(0, y, view.width, h), l.a, UIStyles.S, Wt.Medium, A(UIStyles.Faint, edge), TextAnchor.UpperLeft, false);
                        else
                        {
                            UIStyles.T(new Rect(0, y, view.width, 26), l.a, UIStyles.M - 1, Wt.SemiBold, A(UIStyles.Text, edge), TextAnchor.UpperLeft, false);
                            if (!string.IsNullOrEmpty(l.b)) UIStyles.T(new Rect(0, y + 24, view.width, 24), l.b, UIStyles.S, Wt.Medium, A(UIStyles.Muted, edge), TextAnchor.UpperLeft, false);
                        }
                    }
                    y += h;
                }
            GUI.EndGroup();
            float rowH = 58f;
            if (UIStyles.Btn(new Rect(x - 22, H - 300f - rowH, 440, rowH - 6), "Back", true, 0, UIStyles.L + 4)) showCredits = false;
        }

        // ------------------------------------------------------------------ opening card and loading
        float LoadProgress() => LoadProgressAt(Now - loadAt - OpeningLen);

        /// <summary>The loading bar's fill (0..1) <paramref name="t"/> seconds after the opening card. It holds back
        /// early, finishes briskly, and is exactly 1 from <see cref="LoadLen"/> on. The curve's own end came out at
        /// 0.9999999 in float arithmetic (0.48 + 0.4 / 0.4 * 0.52). The game waited for 1, so the screen sat on
        /// "100%, waking the dead" for good. That was the eighth playtest's stuck loading screen.</summary>
        public static float LoadProgressAt(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= LoadLen) return 1f;
            float k = t / LoadLen;
            return Mathf.Min(k < 0.6f ? k * 0.8f : 0.48f + (k - 0.6f) / 0.4f * 0.52f, 1f);
        }

        /// <summary>The loading is over: a time check, never a test of the bar's computed fill against 1.</summary>
        bool LoadDone => Now - loadAt - OpeningLen >= LoadLen;

        void DrawLoading()
        {
            float t = Now - loadAt;
            if (!openingSeen)
            {
                // the opening card: three beats on black
                UIStyles.Rect(new Rect(0, 0, W, H), Color.black);
                Grain(0.04f);
                string[] beats = { "Swansea fell in nine days.", "Morriston held out for six.", "Nobody is coming." };
                float x0 = W * 0.5f - 360f, y0 = H * 0.5f - 90f;
                for (int i = 0; i < beats.Length; i++)
                {
                    float a = Mathf.Clamp01((t - 0.6f - i * 1.7f) / 0.8f) * Mathf.Clamp01((OpeningLen - 0.3f - t) / 0.8f);
                    UIStyles.T(new Rect(x0, y0 + i * 60f, 900, 50), beats[i], 40, i == 2 ? Wt.Bold : Wt.Medium, A(i == 2 ? UIStyles.Text : UIStyles.Muted, a), TextAnchor.MiddleLeft, false);
                }
                DrawFooterKeys(W - 380f, H - 70f, "ANY KEY  SKIP");
                return;
            }

            // the poster: the live town behind, graded dark, with the section's name, a tip and the progress bar
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.02f, 0.015f, 0.02f, 0.35f));
            UIStyles.ShadeUp(new Rect(0, H * 0.35f, W, H * 0.65f), 0.95f);
            UIStyles.Shade(new Rect(0, 0, W * 0.55f, H), 0.6f, false);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.8f));
            Grain(0.06f);
            Letterbox(46f);
            int sec = Mathf.Max(0, UIContent.SectionAt(gm.firstSpawn ? gm.firstSpawn.position : gm.Player.transform.position));
            var s = UIContent.Sections[sec];
            float lt = Ease((t - OpeningLen) / 1.2f);
            float x = 120f, y = H - 46f - 330f;
            UIStyles.Tracked(new Rect(x, y, 900, 22), "DEAD VALLEY  ·  PART ONE", UIStyles.XS, Wt.Bold, A(UIStyles.Accent, lt), 5f, TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(x - 4, y + 22, W, 140), s.name.ToUpperInvariant(), UIStyles.Display, Wt.Bold, A(UIStyles.Text, lt), Mathf.Lerp(18f, 6f, lt), TextAnchor.UpperLeft);
            UIStyles.Tracked(new Rect(x, y + 150, 900, 30), s.welsh.ToUpperInvariant(), UIStyles.L, Wt.SemiBold, A(UIStyles.Muted, lt), 5f, TextAnchor.UpperLeft);
            UIStyles.T(new Rect(x, y + 190, 900, 40), s.line, 32, Wt.SemiBold, A(UIStyles.Accent, lt), TextAnchor.UpperLeft);

            // tip, bottom-right
            var tip = new Rect(W - 120 - 560, H - 46f - 250f, 560, 150);
            UIStyles.Tracked(new Rect(tip.x, tip.y, tip.width, 22), "SURVIVAL NOTE", UIStyles.XS, Wt.Bold, UIStyles.Accent, 4f, TextAnchor.UpperLeft);
            UIStyles.Rect(new Rect(tip.x, tip.y + 28, 40, 2), UIStyles.Accent);
            UIStyles.Text2(new Rect(tip.x, tip.y + 40, tip.width, 110), UIContent.Tips[tipIndex], UIStyles.Style(26, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Text);

            // progress: 24 segments with ribbing that drifts backwards, a named step, then "ready"
            float p = LoadProgress();
            bool done = LoadDone;
            var bar = new Rect(W - 120 - 560, H - 46f - 74f, 560, 8);
            int lit = Mathf.FloorToInt(p * 24f + 0.0001f);
            float cw = (bar.width - 23 * 3f) / 24f;
            for (int i = 0; i < 24; i++)
            {
                var c = new Rect(bar.x + i * (cw + 3f), bar.y, cw, bar.height);
                float rib = 0.5f + 0.5f * Mathf.Sin((i * 0.9f + Now * 3.5f));
                UIStyles.Rect(c, i < lit ? A(UIStyles.Accent, 0.85f + 0.15f * rib) : new Color(1, 1, 1, 0.08f + 0.04f * rib * (done ? 0f : 1f)));
            }
            string step = done ? "Ready" : p < 0.32f ? $"Streaming {s.name}" : p < 0.62f ? "Warming shaders" : "Waking the dead";
            UIStyles.Tracked(new Rect(bar.x, bar.yMax + 12, bar.width, 22), step.ToUpperInvariant(), UIStyles.XS, Wt.Bold, done ? UIStyles.Text : UIStyles.Muted, 2.4f, TextAnchor.UpperLeft);
            if (done) DrawFooterKeys(bar.xMax - 230, bar.yMax + 10, "ANY KEY  BEGIN");
            // rounded down: "100%" only ever shows as "Ready"
            else UIStyles.Tracked(new Rect(bar.x, bar.yMax + 12, bar.width, 22), $"{Mathf.FloorToInt(p * 100f)}%", UIStyles.XS, Wt.Bold, UIStyles.Faint, 2f, TextAnchor.UpperRight);
        }

        // =====================================================================================
        // settings
        static readonly string[] SettingsTabs = { "Display", "Graphics", "Audio", "Controls", "Interface", "Key list" };
        List<Vector2Int> resolutions;
        string[] resolutionNames;

        void EnsureResolutions()
        {
            if (resolutions != null) return;
            resolutions = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (v.y >= 720 && !resolutions.Contains(v)) resolutions.Add(v);
            }
            var cur = new Vector2Int(Screen.width, Screen.height);
            if (!resolutions.Contains(cur)) resolutions.Add(cur);
            resolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            resolutionNames = new string[resolutions.Count];
            for (int i = 0; i < resolutions.Count; i++) resolutionNames[i] = $"{resolutions[i].x} × {resolutions[i].y}";
        }

        void DrawSettings()
        {
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.02f, 0.022f, 0.025f, gm.InMenu ? 0.82f : 0.78f));
            Grain(0.05f);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.6f));
            float x = Mathf.Max(100f, (W - 1400f) * 0.5f), y = 96f;
            UIStyles.Tracked(new Rect(x, y, 600, 56), "SETTINGS", 48, Wt.Bold, UIStyles.Text, 5f, TextAnchor.UpperLeft);
            UIStyles.Rect(new Rect(x + 2, y + 62, 60, 3), UIStyles.Accent);
            y += 100;
            // tabs down the left
            for (int i = 0; i < SettingsTabs.Length; i++)
            {
                var r = new Rect(x - 22, y + i * 54, 300, 48);
                bool on = settingsTab == i;
                if (on) { UIStyles.FadeRight(r, A(UIStyles.Accent, 0.14f)); UIStyles.Rect(new Rect(r.x, r.y + 10, 3, r.height - 20), UIStyles.Accent); }
                if (UIStyles.Btn(r, SettingsTabs[i], !on, 0, UIStyles.L)) settingsTab = i;
                if (on) UIStyles.Tracked(new Rect(r.x + 22, r.y, r.width - 32, r.height), SettingsTabs[i].ToUpperInvariant(), UIStyles.L, Wt.SemiBold, UIStyles.Text, 2.2f);
            }
            var panel = new Rect(x + 330, y - 8, Mathf.Min(1070f, W - x - 330 - 100), H - y - 170);
            UIStyles.Sheet(panel, 0.94f);
            float rx = panel.x + 28, rw = panel.width - 56, ry = panel.y + 26, h = 48f;
            GUI.changed = false;
            bool graphicsChanged = false;
            switch (settingsTab)
            {
                case 0:
                {
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Screen"); ry += 32;
                    EnsureResolutions();
                    var cur = GameSettings.ResolutionWidth > 0 ? new Vector2Int(GameSettings.ResolutionWidth, GameSettings.ResolutionHeight) : new Vector2Int(Screen.width, Screen.height);
                    int ri = Mathf.Max(0, resolutions.IndexOf(cur));
                    int ni = UIStyles.Choice(new Rect(rx, ry, rw, h), "Resolution", ri, resolutionNames, "The game's render size. The HUD keeps its layout at every resolution."); ry += h;
                    if (ni != ri) { GameSettings.ResolutionWidth = resolutions[ni].x; GameSettings.ResolutionHeight = resolutions[ni].y; }
                    GameSettings.Fullscreen = UIStyles.Choice(new Rect(rx, ry, rw, h), "Display mode", GameSettings.Fullscreen ? 1 : 0, new[] { "Windowed", "Fullscreen" }, "Fullscreen uses a borderless window on the main monitor.") == 1; ry += h;
                    GameSettings.VSync = UIStyles.Toggle(new Rect(rx, ry, rw, h), "V-sync", GameSettings.VSync, "Locks the frame rate to the monitor. The frame limit only works with v-sync off."); ry += h;
                    GameSettings.FrameLimit = UIStyles.Choice(new Rect(rx, ry, rw, h), "Frame limit", GameSettings.FrameLimit, GameSettings.FrameLimitNames, "A steady 60 feels better than a frame rate that swings between 60 and 90."); ry += h + 16;
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Picture"); ry += 32;
                    GameSettings.Brightness = UIStyles.Slider(new Rect(rx, ry, rw, h), "Brightness", GameSettings.Brightness * 100f, -100f, 100f, "0", "Raises or lowers the whole picture. Nights should be dark but never black.") / 100f; ry += h;
                    break;
                }
                case 1:
                {
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Quality"); ry += 32;
                    int p = UIStyles.Choice(new Rect(rx, ry, rw, h), "Preset", GameSettings.Preset, GameSettings.PresetNames, "Sets everything below at once. Changing any one of them makes it Custom.");
                    if (p != GameSettings.Preset) { if (p < 4) GameSettings.ApplyPreset(p); else GameSettings.Preset = 4; }
                    ry += h + 12;
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Detail"); ry += 32;
                    int g = UIStyles.Choice(new Rect(rx, ry, rw, h), "Grass and trees", GameSettings.Grass, GameSettings.GrassNames, "The biggest frame-time cost on older cards. Off removes trees too."); ry += h;
                    int v = UIStyles.Choice(new Rect(rx, ry, rw, h), "View distance", GameSettings.ViewDistance, GameSettings.ViewNames, "How far the fog lets you see. Far costs frame time in the open."); ry += h;
                    bool sh = UIStyles.Toggle(new Rect(rx, ry, rw, h), "Shadows", GameSettings.Shadows, "Sun and torch shadows. They matter for reading the dark."); ry += h;
                    int aa = UIStyles.Choice(new Rect(rx, ry, rw, h), "Anti-aliasing", GameSettings.AntiAliasing, GameSettings.AntiAliasingNames, "Smooths jagged edges. SMAA is sharper, FXAA is cheaper."); ry += h;
                    if (g != GameSettings.Grass || v != GameSettings.ViewDistance || sh != GameSettings.Shadows || aa != GameSettings.AntiAliasing)
                    { GameSettings.Grass = g; GameSettings.ViewDistance = v; GameSettings.Shadows = sh; GameSettings.AntiAliasing = aa; graphicsChanged = true; }
                    ry += 16;
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Camera"); ry += 32;
                    GameSettings.Fov = UIStyles.Slider(new Rect(rx, ry, rw, h), "Field of view", GameSettings.Fov, 55f, 95f, "0", "Vertical degrees. Wider shows more, narrower feels closer."); ry += h;
                    break;
                }
                case 2:
                {
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Volume"); ry += 32;
                    GameSettings.MasterVolume = UIStyles.Slider(new Rect(rx, ry, rw, h), "Master", GameSettings.MasterVolume * 100f, 0f, 100f, "0", "Everything at once.") / 100f; ry += h;
                    GameSettings.MusicVolume = UIStyles.Slider(new Rect(rx, ry, rw, h), "Music", GameSettings.MusicVolume * 100f, 0f, 100f, "0", "The menu theme and the music of the night.") / 100f; ry += h;
                    GameSettings.SfxVolume = UIStyles.Slider(new Rect(rx, ry, rw, h), "Effects", GameSettings.SfxVolume * 100f, 0f, 100f, "0", "Weapons, zombies, footsteps and everything you touch.") / 100f; ry += h;
                    GameSettings.AmbienceVolume = UIStyles.Slider(new Rect(rx, ry, rw, h), "Ambience", GameSettings.AmbienceVolume * 100f, 0f, 100f, "0", "Wind, crickets, glass breaking in the distance.") / 100f; ry += h;
                    break;
                }
                case 3:
                {
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Mouse"); ry += 32;
                    GameSettings.Sensitivity = UIStyles.Slider(new Rect(rx, ry, rw, h), "Sensitivity", GameSettings.Sensitivity, 0.2f, 3f, "0.00", "How far the view turns for each movement of the mouse."); ry += h;
                    GameSettings.InvertY = UIStyles.Toggle(new Rect(rx, ry, rw, h), "Invert vertical look", GameSettings.InvertY, "Push the mouse forward to look down."); ry += h + 16;
                    UIStyles.Text2(new Rect(rx + 16, ry, rw - 32, 60), "Key bindings are fixed in this build. The full list is under Key list.", UIStyles.Style(UIStyles.M - 2, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Faint, false);
                    break;
                }
                case 4:
                {
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "HUD"); ry += 32;
                    GameSettings.HudPreset = UIStyles.Choice(new Rect(rx, ry, rw, h), "HUD layout", GameSettings.HudPreset, GameSettings.HudPresetNames,
                        GameSettings.HudPreset == 0 ? "Survivor: everything on screen, all the time." : "Immersed: health and ammo appear when they change, the crosshair only while you aim, no compass."); ry += h;
                    GameSettings.HudScale = UIStyles.Slider(new Rect(rx, ry, rw, h), "HUD and text size", GameSettings.HudScale * 100f, 85f, 125f, "0'%'", "Scales the in-game HUD. Menus follow the screen size.") / 100f; ry += h;
                    GameSettings.ChipSize = UIStyles.Choice(new Rect(rx, ry, rw, h), "Status icon size", GameSettings.ChipSize, GameSettings.ChipSizeNames,
                        "The hunger, thirst, bleeding and other status icons above your health."); ry += h;
                    gm.ShowFps = UIStyles.Toggle(new Rect(rx, ry, rw, h), "Frame counter", gm.ShowFps, "Shows frames per second in the top right (F7)."); ry += h + 16;
                    UIStyles.Header(new Rect(rx, ry, rw, 20), "Content"); ry += 32;
                    GameSettings.Gore = UIStyles.Choice(new Rect(rx, ry, rw, h), "Gore", GameSettings.Gore, GameSettings.GoreNames,
                        "How graphic the damage to the dead is: blood, wounds and what comes off."); ry += h;
                    break;
                }
                default:
                {
                    // the key list in two columns
                    float colW = (rw - 24f) * 0.5f, kh = 40f;
                    float cx = rx, cy = ry;
                    string group = null;
                    foreach (var k in UIContent.Keys)
                    {
                        if (k.group != group)
                        {
                            if (group != null && k.group == "Menus") { cx = rx + colW + 24f; cy = ry; }
                            group = k.group;
                            if (cy > ry) cy += 8;
                            UIStyles.Header(new Rect(cx, cy, colW, 20), group); cy += 30;
                        }
                        UIStyles.InfoRow(new Rect(cx, cy, colW, kh), k.action, k.keys); cy += kh;
                    }
                    break;
                }
            }
            if (graphicsChanged) GameSettings.Preset = 4;
            if (GUI.changed) { GameSettings.Apply(); GameSettings.Save(); }

            // the hovered row's description, then the buttons
            var hint = new Rect(panel.x + 28, panel.yMax - 64, panel.width - 56, 50);
            UIStyles.Rect(new Rect(hint.x, hint.y - 10, hint.width, 1), UIStyles.Hairline);
            if (!string.IsNullOrEmpty(UIStyles.HoverHint))
                UIStyles.Text2(hint, UIStyles.HoverHint, UIStyles.Style(UIStyles.M - 1, Wt.Medium, TextAnchor.MiddleLeft, true), UIStyles.Muted, false);
            float by = panel.yMax + 24;
            if (UIStyles.Btn(new Rect(panel.xMax - 200, by, 200, 50), "Back", true, 1, UIStyles.M)) gm.ShowSettings = false;
            if (UIStyles.Btn(new Rect(panel.xMax - 200 - 16 - 240, by, 240, 50), "Reset to defaults", true, 2, UIStyles.S)) ResetSettings();
            DrawFooterKeys(panel.x, by + 14, "ESC  BACK   ·   LMB / RMB  CHANGE");
        }

        static void ResetSettings()
        {
            GameSettings.MasterVolume = 0.8f; GameSettings.MusicVolume = 0.6f; GameSettings.AmbienceVolume = 0.7f; GameSettings.SfxVolume = 1f;
            GameSettings.Sensitivity = 1f; GameSettings.Fov = 68f; GameSettings.InvertY = false;
            GameSettings.ApplyPreset(2);
            GameSettings.VSync = false; GameSettings.FrameLimit = 1; GameSettings.Brightness = 0f;
            GameSettings.HudScale = 1f; GameSettings.HudPreset = 0; GameSettings.ChipSize = 1;
            GameSettings.Apply();
            GameSettings.Save();
            AudioFX.Play2D("ui_click", 0.6f, 0.9f);
        }

        // =====================================================================================
        // pause
        void DrawPause()
        {
            if (gm.ShowSettings) { DrawSettings(); return; }
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.01f, 0.012f, 0.015f, 0.7f));
            UIStyles.Shade(new Rect(0, 0, W * 0.5f, H), 0.6f, false);
            Grain(0.045f);
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.6f));
            float x = 120f, y = H * 0.22f;
            UIStyles.Tracked(new Rect(x, y, 700, 70), "PAUSED", 64, Wt.Bold, UIStyles.Text, 8f, TextAnchor.UpperLeft);
            UIStyles.Rect(new Rect(x + 2, y + 78, 60, 3), UIStyles.Accent);
            int sec = UIContent.SectionAt(gm.Player.transform.position);
            string where = (string.IsNullOrEmpty(gm.CurrentRegion) ? "" : gm.CurrentRegion) + (sec >= 0 ? "  ·  " + UIContent.Sections[sec].name + " · " + UIContent.Sections[sec].welsh : "");
            UIStyles.T(new Rect(x + 80, y + 66, 900, 28), where, UIStyles.M, Wt.SemiBold, UIStyles.Muted, TextAnchor.MiddleLeft);
            y += 130;
            bool modal = confirmAction != null;
            var items = new (string, System.Action)[]
            {
                ("Resume", () => gm.Paused = false),
                ("Settings", () => { gm.ShowSettings = true; settingsTab = 0; }),
                ("Controls", () => gm.ShowHelp = !gm.ShowHelp),
                ("Quit to menu", AskQuitToMenu),
                ("Quit to desktop", () => AskQuitToDesktop(true)),
            };
            for (int i = 0; i < items.Length; i++)
                if (UIStyles.Btn(new Rect(x - 22, y + i * 58, 440, 52), items[i].Item1, !modal, 0, UIStyles.L + 4)) items[i].Item2();

            // this run, on the right
            var card = new Rect(W - 120 - 480, H * 0.22f + 10, 480, 420);
            UIStyles.Sheet(card, 0.92f);
            float cx = card.x + 28, cy = card.y + 24, cw = card.width - 56;
            UIStyles.Header(new Rect(cx, cy, cw, 20), "This run"); cy += 36;
            var dn = DayNightCycle.I;
            void Stat(string label, string value)
            {
                UIStyles.T(new Rect(cx, cy, cw * 0.55f, 34), label, UIStyles.M, Wt.Medium, UIStyles.Muted, TextAnchor.MiddleLeft);
                UIStyles.T(new Rect(cx + cw * 0.5f, cy, cw * 0.5f, 34), value, UIStyles.L, Wt.SemiBold, UIStyles.Text, TextAnchor.MiddleRight);
                UIStyles.Rect(new Rect(cx, cy + 38, cw, 1), new Color(1, 1, 1, 0.06f));
                cy += 46;
            }
            if (dn) Stat("Day and time", dn.ClockText().Replace("DAY ", "Day ").Replace("  ·  ", ", "));
            Stat("Alive for", FormatTime(gm.AliveTime));
            Stat("Kills", gm.Kills.ToString());
            Stat("Deaths", gm.Deaths.ToString());
            cy += 10;
            UIStyles.Header(new Rect(cx, cy, cw, 20), "Objective"); cy += 30;
            string obj = ZombieDirector.I && ZombieDirector.I.HordeNightActive ? "Survive the horde until dawn" : !string.IsNullOrEmpty(objTitle) ? objTitle : "Stay alive. Find better kit.";
            UIStyles.T(new Rect(cx, cy, cw, 30), obj, UIStyles.L - 2, Wt.SemiBold, UIStyles.Text);
            if (ZombieDirector.I) UIStyles.Tracked(new Rect(cx, cy + 34, cw, 20), ZombieDirector.I.HordeStatus, UIStyles.XS, Wt.Bold, UIStyles.Faint, 1.6f, TextAnchor.UpperLeft);
            DrawFooterKeys(x, H - 80f, "ESC  RESUME   ·   F1  CONTROLS");
        }

        // =====================================================================================
        // death
        void DrawDeath()
        {
            // the body falls and the picture drains first (player stream, rework 3: DeathSequence); the screen fades in after
            if (gm.Death && gm.Death.Active && gm.Death.Elapsed < DeathSequence.ScreenDelay) { deathAt = Time.unscaledTime; return; }
            if (deathAt < 0f) deathAt = Time.unscaledTime;
            float t = Time.unscaledTime - deathAt;
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0.05f, 0.0f, 0.0f, 0.55f + 0.25f * Ease(t / 1.5f)));
            UIStyles.Tex(new Rect(0, 0, W, H), UIStyles.Vignette, new Color(0, 0, 0, 0.85f));
            Grain(0.06f);
            float a = Ease((t - 0.4f) / 1.2f);
            float y = H * 0.32f;
            UIStyles.Tex(new Rect(W * 0.5f - 520, y - 60, 1040, 260), UIStyles.Radial, new Color(UIStyles.Blood.r, UIStyles.Blood.g, UIStyles.Blood.b, 0.5f * a));
            UIStyles.Tracked(new Rect(0, y, W, 110), "YOU DIED", UIStyles.Display, Wt.Bold, A(UIStyles.Text, a), Mathf.Lerp(30f, 12f, a), TextAnchor.MiddleCenter);
            UIStyles.Rect(new Rect(W * 0.5f - 80 * a, y + 122, 160 * a, 3), A(UIStyles.Red, a));
            UIStyles.Tracked(new Rect(0, y + 140, W, 30), $"ALIVE FOR {FormatTime(gm.LastLifeTime)}   ·   {gm.LastLifeKills} KILLS", UIStyles.L, Wt.SemiBold, A(UIStyles.Text, a), 3f, TextAnchor.UpperCenter);
            // (rework 2 made the mastery loss a world rule, off by default; the line said 10% was lost regardless)
            string lost = WorldRules.Active.masteryLossOnDeath ? $" Weapon mastery lost {gm.Mastery.config.xpLossOnDeath * 100f:0}% XP." : "";
            UIStyles.T(new Rect(0, y + 182, W, 30), "Your gear lies where you fell." + lost, UIStyles.M, Wt.Medium, A(UIStyles.Muted, a), TextAnchor.UpperCenter);
            if (t > 1.2f && UIStyles.Btn(new Rect((W - 300) * 0.5f, y + 250, 300, 58), "Get up", true, 3, UIStyles.L)) { deathAt = -1f; gm.Respawn(); }
        }
        float deathAt = -1f;

        // =====================================================================================
        // controls card (F1)
        void DrawHelp()
        {
            var r = new Rect(W - 100 - 760, 90, 760, H - 180);
            UIStyles.Sheet(r, 0.96f);
            float x = r.x + 32, y = r.y + 24, w = r.width - 64;
            UIStyles.Tracked(new Rect(x, y, w, 40), "CONTROLS", UIStyles.XL, Wt.Bold, UIStyles.Text, 4f, TextAnchor.UpperLeft);
            UIStyles.T(new Rect(x, y, w, 40), "F1 TO CLOSE", UIStyles.XS, Wt.Bold, UIStyles.Faint, TextAnchor.MiddleRight);
            y += 56;
            float colW = (w - 24f) * 0.5f, kh = 34f;
            float cx = x, cy = y;
            string group = null;
            foreach (var k in UIContent.Keys)
            {
                if (k.group != group)
                {
                    if (group != null && k.group == "Menus") { cx = x + colW + 24f; cy = y; }
                    group = k.group;
                    if (cy > y) cy += 6;
                    UIStyles.Header(new Rect(cx, cy, colW, 20), group); cy += 26;
                }
                UIStyles.T(new Rect(cx, cy, colW * 0.5f, kh), k.action, UIStyles.M - 3, Wt.Medium, UIStyles.Muted, TextAnchor.MiddleLeft);
                UIStyles.KeyCaps(new Rect(cx + colW * 0.52f, cy, colW * 0.48f, kh), k.keys);
                cy += kh;
            }
            y = Mathf.Max(cy, y + 14 * kh + 40) + 10;
            UIStyles.Header(new Rect(x, y, w, 20), "Survival"); y += 28;
            string text =
                "Food and water drain over time; only a full stomach lets wounds heal. Bleeding drains health until you bandage it.\n" +
                "Gunfire carries for streets and pulls the dead in. A bat or a crowbar keeps things quiet.\n" +
                "Nights are dark and busy. Your torch shows you the way, and shows them where you are.";
            var st = UIStyles.Style(UIStyles.M - 3, Wt.Medium, TextAnchor.UpperLeft, true);
            float th = st.CalcHeight(new GUIContent(text), w);
            UIStyles.Text2(new Rect(x, y, w, th), text, st, UIStyles.Muted, false);
            y += th + 14;
            UIStyles.T(new Rect(x, Mathf.Min(y, r.yMax - 64), w, 50), "Debug  F2 mastery level · F3 zombies · F4 test kit · F5 god mode · Shift+F5 infinite ammo · F6 refill · F7 frame counter · F8 +2 hours · F9 reset mastery · F10 rush · Shift+F10 horde night · F12 next day · V noclip",
                UIStyles.S, Wt.Medium, UIStyles.Faint);
        }

        // =====================================================================================
        void DrawConfirm()
        {
            if (confirmAction == null) return;
            UIStyles.Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
            var r = new Rect((W - 680) * 0.5f, (H - 280) * 0.5f, 680, 280);
            UIStyles.Sheet(r, 1f);
            UIStyles.T(new Rect(r.x + 36, r.y + 30, r.width - 72, 44), confirmTitle, UIStyles.XL, Wt.Bold, UIStyles.Text);
            UIStyles.Text2(new Rect(r.x + 36, r.y + 86, r.width - 72, 80), confirmBody, UIStyles.Style(UIStyles.M, Wt.Medium, TextAnchor.UpperLeft, true), UIStyles.Muted, false);
            var yes = new Rect(r.xMax - 36 - 220, r.yMax - 36 - 54, 220, 54);
            var no = new Rect(yes.x - 16 - 180, yes.y, 180, 54);
            if (UIStyles.Btn(no, "Cancel", true, 2, UIStyles.M)) { CloseConfirm(); return; }
            if (UIStyles.Btn(yes, confirmYes, true, 3, UIStyles.M))
            {
                var a = confirmAction;
                CloseConfirm();
                a?.Invoke();
            }
        }

        // =====================================================================================
        // brightness: an exposure offset on the global grade (the day-night cycle rewrites the base every frame)
        ColorAdjustments brightGrade;
        float brightLastSet = float.NaN, brightBase;
        bool brightSearched;

        void ApplyBrightness()
        {
            if (!brightSearched)
            {
                brightSearched = true;
                foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                    if (v.isGlobal && v.profile && v.profile.TryGet(out brightGrade)) break;
            }
            if (!brightGrade) return;
            float cur = brightGrade.postExposure.value;
            // the cycle wrote a fresh base this frame unless the value is still the one we set
            if (float.IsNaN(brightLastSet) || !Mathf.Approximately(cur, brightLastSet)) brightBase = cur;
            float want = brightBase + GameSettings.Brightness;
            if (!Mathf.Approximately(cur, want)) { brightGrade.postExposure.overrideState = true; brightGrade.postExposure.value = want; }
            brightLastSet = want;
        }
    }
}
