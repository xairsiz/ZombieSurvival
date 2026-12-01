using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS
{
    /// <summary>Name and version shown on the title screen. Change the working title here.</summary>
    public static class GameInfo
    {
        public const string Title = "DEAD VALLEY";
        public const string Subtitle = "SWANSEA  ·  SOUTH WALES";
        public const string Version = "0.4 REMASTER PREVIEW";
    }

    /// <summary>
    /// Player options (saved in PlayerPrefs). Graphics options matter on low-end PCs: grass density,
    /// view distance and shadows are the big frame-time levers.
    /// </summary>
    public static class GameSettings
    {
        public static float MasterVolume = 0.8f;
        public static float MusicVolume = 0.6f;       // title screen music
        public static float AmbienceVolume = 0.7f;    // wind, crickets, distant sounds
        public static float Sensitivity = 1f;      // multiplier on the controller's base sensitivity
        public static float Fov = 68f;
        public static int Grass = 2;               // 0 off, 1 low, 2 medium, 3 high
        public static int ViewDistance = 1;        // 0 short, 1 normal, 2 far
        public static bool Shadows = true;
        public static bool VSync = false;
        public static int FrameLimit = 1;          // index into FrameLimits
        public static bool Fullscreen = true;
        // remaster settings screen (UI stream): additive, read by the UI and by Apply below
        public static float SfxVolume = 1f;        // weapons, zombies, foley, ambience
        public static bool InvertY;                // read by PlayerController's mouse look
        public static int Preset = 2;              // index into PresetNames; the last entry is "Custom"
        public static int AntiAliasing = 2;        // 0 off, 1 FXAA, 2 SMAA (per camera)
        public static int ResolutionWidth, ResolutionHeight;   // 0 = the desktop's own resolution
        public static float HudScale = 1f;         // 0.85 .. 1.25, scales every HUD and menu element
        public static int HudPreset;               // 0 Survivor (everything on), 1 Immersed (contextual HUD)
        public static float Brightness;            // -1 .. +1 EV on top of the grade (the HUD adds it to the global Volume)
        public static bool FirstRunDone;           // the one-page first-run setup has been seen

        public static readonly string[] HudPresetNames = { "Survivor", "Immersed" };
        /// <summary>Status icon size on the HUD (master plan UI3): 0 small 32, 1 medium 40 (default), 2 large 48,
        /// 3 extra large 56 HUD units.</summary>
        public static int ChipSize = 1;
        public static readonly string[] ChipSizeNames = { "Small", "Medium", "Large", "Extra large" };
        public static readonly float[] ChipSizes = { 32f, 40f, 48f, 56f };
        /// <summary>0 Full, 1 Reduced, 2 Off: the zombies' gore level (bound to ZombieGore.Level at integration).</summary>
        public static int Gore;
        public static readonly string[] GoreNames = { "Full", "Reduced", "Off" };

        public static readonly string[] PresetNames = { "Low", "Medium", "High", "Ultra", "Custom" };
        public static readonly string[] AntiAliasingNames = { "Off", "FXAA", "SMAA" };

        /// <summary>Sets the graphics options of a preset (0 low .. 3 ultra). Custom (4) leaves them alone.</summary>
        public static void ApplyPreset(int preset)
        {
            Preset = Mathf.Clamp(preset, 0, PresetNames.Length - 1);
            switch (Preset)
            {
                case 0: Grass = 1; ViewDistance = 0; Shadows = false; AntiAliasing = 1; break;
                case 1: Grass = 2; ViewDistance = 1; Shadows = true; AntiAliasing = 1; break;
                case 2: Grass = 3; ViewDistance = 1; Shadows = true; AntiAliasing = 2; break;
                case 3: Grass = 3; ViewDistance = 2; Shadows = true; AntiAliasing = 2; break;
            }
        }

        static int MatchingPreset()
        {
            int[] grass = { 1, 2, 3, 3 }, view = { 0, 1, 1, 2 };
            bool[] shadows = { false, true, true, true };
            for (int p = 0; p < 4; p++)
                if (Grass == grass[p] && ViewDistance == view[p] && Shadows == shadows[p]) return p;
            return 4;
        }

        public static readonly string[] GrassNames = { "Off", "Low", "Medium", "High" };
        public static readonly string[] ViewNames = { "Short", "Normal", "Far" };
        public static readonly int[] FrameLimits = { 0, 60, 75, 90, 120, 144 };
        public static readonly string[] FrameLimitNames = { "Unlimited", "60", "75", "90", "120", "144" };
        static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            MasterVolume = PlayerPrefs.GetFloat("zs.master", MasterVolume);
            MusicVolume = PlayerPrefs.GetFloat("zs.music", MusicVolume);
            AmbienceVolume = PlayerPrefs.GetFloat("zs.ambience", AmbienceVolume);
            Sensitivity = PlayerPrefs.GetFloat("zs.sens", Sensitivity);
            Fov = PlayerPrefs.GetFloat("zs.fov", Fov);
            Grass = PlayerPrefs.GetInt("zs.grass", Grass);
            ViewDistance = PlayerPrefs.GetInt("zs.view", ViewDistance);
            Shadows = PlayerPrefs.GetInt("zs.shadows", Shadows ? 1 : 0) == 1;
            VSync = PlayerPrefs.GetInt("zs.vsync2", VSync ? 1 : 0) == 1;
            FrameLimit = Mathf.Clamp(PlayerPrefs.GetInt("zs.framelimit", FrameLimit), 0, FrameLimits.Length - 1);
            Fullscreen = PlayerPrefs.GetInt("zs.fullscreen", Fullscreen ? 1 : 0) == 1;
            SfxVolume = PlayerPrefs.GetFloat("zs.sfx", SfxVolume);
            InvertY = PlayerPrefs.GetInt("zs.inverty", InvertY ? 1 : 0) == 1;
            // older saves have no preset: name the one their options match, or Custom
            Preset = PlayerPrefs.HasKey("zs.preset") ? Mathf.Clamp(PlayerPrefs.GetInt("zs.preset"), 0, PresetNames.Length - 1) : MatchingPreset();
            AntiAliasing = Mathf.Clamp(PlayerPrefs.GetInt("zs.aa", AntiAliasing), 0, AntiAliasingNames.Length - 1);
            ResolutionWidth = PlayerPrefs.GetInt("zs.resw", 0);
            ResolutionHeight = PlayerPrefs.GetInt("zs.resh", 0);
            HudScale = Mathf.Clamp(PlayerPrefs.GetFloat("zs.hudscale", HudScale), 0.85f, 1.25f);
            HudPreset = Mathf.Clamp(PlayerPrefs.GetInt("zs.hudpreset", HudPreset), 0, HudPresetNames.Length - 1);
            Brightness = Mathf.Clamp(PlayerPrefs.GetFloat("zs.brightness", Brightness), -1f, 1f);
            FirstRunDone = PlayerPrefs.GetInt("zs.firstrun", 0) == 1;
            Gore = Mathf.Clamp(PlayerPrefs.GetInt("zs.gore", Gore), 0, GoreNames.Length - 1);
            ChipSize = Mathf.Clamp(PlayerPrefs.GetInt("zs.chipsize", ChipSize), 0, ChipSizes.Length - 1);
        }

        /// <summary>Set by automated screenshot runs: settings changed on screen are never written to the player's prefs.</summary>
        public static bool NoSave;

        public static void Save()
        {
            if (NoSave) return;
            PlayerPrefs.SetFloat("zs.master", MasterVolume);
            PlayerPrefs.SetFloat("zs.music", MusicVolume);
            PlayerPrefs.SetFloat("zs.ambience", AmbienceVolume);
            PlayerPrefs.SetFloat("zs.sens", Sensitivity);
            PlayerPrefs.SetFloat("zs.fov", Fov);
            PlayerPrefs.SetInt("zs.grass", Grass);
            PlayerPrefs.SetInt("zs.view", ViewDistance);
            PlayerPrefs.SetInt("zs.shadows", Shadows ? 1 : 0);
            PlayerPrefs.SetInt("zs.vsync2", VSync ? 1 : 0);
            PlayerPrefs.SetInt("zs.framelimit", FrameLimit);
            PlayerPrefs.SetInt("zs.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetFloat("zs.sfx", SfxVolume);
            PlayerPrefs.SetInt("zs.inverty", InvertY ? 1 : 0);
            PlayerPrefs.SetInt("zs.preset", Preset);
            PlayerPrefs.SetInt("zs.aa", AntiAliasing);
            PlayerPrefs.SetInt("zs.resw", ResolutionWidth);
            PlayerPrefs.SetInt("zs.resh", ResolutionHeight);
            PlayerPrefs.SetFloat("zs.hudscale", HudScale);
            PlayerPrefs.SetInt("zs.hudpreset", HudPreset);
            PlayerPrefs.SetFloat("zs.brightness", Brightness);
            PlayerPrefs.SetInt("zs.firstrun", FirstRunDone ? 1 : 0);
            PlayerPrefs.SetInt("zs.gore", Gore);
            PlayerPrefs.SetInt("zs.chipsize", ChipSize);
            PlayerPrefs.Save();
        }

        /// <summary>View distance multiplier applied to fog and the camera far plane.</summary>
        public static float ViewScale => ViewDistance == 0 ? 0.7f : ViewDistance == 2 ? 1.35f : 1f;

        static float baseSensitivity = -1f;

        public static void Apply()
        {
            Load();
            if (AudioFX.I) AudioFX.I.masterVolume = MasterVolume * SfxVolume;
            // the settings list reads Full / Reduced / Off; the gore code's enum runs Off, Reduced, Full
            ZombieGore.Level = Gore == 0 ? GoreLevel.Full : Gore == 1 ? GoreLevel.Reduced : GoreLevel.Off;
            var gm = GameManager.I;
            if (gm)
            {
                var pc = gm.Player;
                if (pc)
                {
                    if (baseSensitivity < 0f) baseSensitivity = pc.mouseSensitivity;
                    pc.mouseSensitivity = baseSensitivity * Sensitivity;
                    pc.baseFov = Fov;
                    if (pc.cam)
                    {
                        pc.cam.farClipPlane = WorldGround.FarClip(ViewScale);
                        var data = pc.cam.GetComponent<UniversalAdditionalCameraData>();
                        if (data)
                        {
                            data.renderShadows = Shadows;
                            data.antialiasing = AntiAliasing == 0 ? AntialiasingMode.None : AntiAliasing == 1 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        }
                    }
                }
            }
            foreach (var t in Terrain.activeTerrains)   // the open world has nine terrain tiles
            {
                if (!t) continue;
                t.drawTreesAndFoliage = Grass > 0;
                t.detailObjectDensity = Grass == 1 ? 0.4f : Grass == 2 ? 0.75f : 1f;
                t.detailObjectDistance = Grass == 1 ? 40f : Grass == 2 ? 55f : 75f;
            }
            // The limiter only works with v-sync off. Default is a 60 fps cap: on mid-range cards the frame rate used to
            // swing between 60 and 90, which feels worse than a steady 60. Raise or remove it in the settings.
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = FrameLimits[FrameLimit] > 0 ? FrameLimits[FrameLimit] : -1;
            if (!Application.isEditor && !Application.isBatchMode)
            {
                var mode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                if (ResolutionWidth > 0 && ResolutionHeight > 0 && (Screen.width != ResolutionWidth || Screen.height != ResolutionHeight || Screen.fullScreenMode != mode))
                    Screen.SetResolution(ResolutionWidth, ResolutionHeight, mode);
                else if (Screen.fullScreen != Fullscreen)
                    Screen.fullScreenMode = mode;
            }
        }
    }
}
