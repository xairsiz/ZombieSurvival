using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS
{
    /// <summary>Name and version shown on the title screen. Change the working title here.</summary>
    public static class GameInfo
    {
        public const string Title = "DEAD VALLEY";
        public const string Subtitle = "MORRISTON  ·  SWANSEA";
        public const string Version = "0.3 PROTOTYPE";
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
        }

        public static void Save()
        {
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
            PlayerPrefs.Save();
        }

        /// <summary>View distance multiplier applied to fog and the camera far plane.</summary>
        public static float ViewScale => ViewDistance == 0 ? 0.7f : ViewDistance == 2 ? 1.35f : 1f;

        static float baseSensitivity = -1f;

        public static void Apply()
        {
            Load();
            if (AudioFX.I) AudioFX.I.masterVolume = MasterVolume;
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
                        if (data) data.renderShadows = Shadows;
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
            if (!Application.isEditor && Screen.fullScreen != Fullscreen)
                Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }
    }
}
